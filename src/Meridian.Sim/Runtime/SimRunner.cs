using System.Collections.Concurrent;
using System.Diagnostics;
using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Runtime;

public enum AutosaveInterval { Off, Monthly, Yearly }
public sealed record AutosaveStatus(GameDate Date, string? Error);

/// <summary>
/// Runs a <see cref="Simulation"/> in real time on its own thread. The client never touches the simulation:
/// it reads the latest immutable <see cref="WorldSnapshot"/> and sends commands and requests, which the sim
/// thread handles between ticks. Speeds 1-5 map to runner.speed_days_per_second. Timing decides only how
/// fast days pass, never what happens in them, so outcomes stay deterministic for a given command stream.
/// </summary>
public sealed class SimRunner : IDisposable
{
    private readonly Simulation _sim;
    private readonly SnapshotBuilder _builder;
    private readonly double[] _speeds;
    private readonly double _maxCatchup;
    private readonly int _idleWaitMs;
    private readonly ConcurrentQueue<Request> _requests = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private sealed record SavePlan(AutosaveInterval Interval, string Path);
    private volatile SavePlan? _plan;
    private volatile AutosaveStatus? _lastSave;
    public AutosaveStatus? LastAutosave => _lastSave;

    public void ConfigureAutosave(AutosaveInterval interval, string path)
    {
        if (!Enum.IsDefined(interval)) throw new ArgumentOutOfRangeException(nameof(interval));
        _plan = interval == AutosaveInterval.Off ? null : new(interval, Path.GetFullPath(path));
    }

    // Local presentation preferences. Stop on the issuing tick even if a slow
    // renderer skips snapshots. Explicit fast-forward and multiplayer don't use this loop.
    private volatile bool _pauseContact, _pauseWorld;
    public void ConfigureAlerts(bool contact,bool world){_pauseContact=contact;_pauseWorld=world;}
    private volatile bool _pauseDecision, _pauseReport;
    public void ConfigureBriefings(bool decisions, bool reports)
    {
        _pauseDecision = decisions;
        _pauseReport = reports;
    }

    private volatile bool _stop;
    private volatile bool _paused;
    private volatile int _speed;
    private WorldSnapshot _snapshot;
    private long _ticks;
    private double _maxTickMs, _totalTickMs, _maxSnapshotMs, _totalSnapshotMs;
    private long _snapshots;

    /// <summary>Creates the runner and starts its thread (paused at speed <paramref name="speed"/>).</summary>
    public SimRunner(Simulation sim, int speed = 1, bool paused = true)
    {
        _sim = sim;
        var d = sim.Content.Defines;
        _speeds = d.GetDoubleList("runner.speed_days_per_second").ToArray();
        _maxCatchup = d.GetInt("runner.max_catchup_days");
        _idleWaitMs = d.GetInt("runner.idle_wait_ms");
        _speed = Math.Clamp(speed, 1, _speeds.Length);
        _paused = paused;
        _builder = new SnapshotBuilder(sim);
        _snapshot = _builder.Build(_paused, _speed);
        _thread = new Thread(Loop) { IsBackground = true, Name = "Meridian sim" };
        _thread.Start();
    }

    public static int SpeedCount => 5;

    /// <summary>The latest published picture of the world. Safe to read from any thread.</summary>
    public WorldSnapshot Snapshot => Volatile.Read(ref _snapshot);

    /// <summary>The static map; immutable, so safe to read from any thread.</summary>
    public Map.MapData Map => _sim.Map;

    /// <summary>Set if the simulation threw; the runner stops ticking.</summary>
    public Exception? Error { get; private set; }

    public long TicksRun => Interlocked.Read(ref _ticks);

    public bool Paused
    {
        get => _paused;
        set { _paused = value; _wake.Set(); }
    }

    public int Speed
    {
        get => _speed;
        set { _speed = Math.Clamp(value, 1, _speeds.Length); _wake.Set(); }
    }

    public double DaysPerSecond(int speed) => _speeds[Math.Clamp(speed, 1, _speeds.Length) - 1];

    /// <summary>Queues a command. It is applied before the next tick, or at once while paused.</summary>
    public void Enqueue(ICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        Post(new Request(sim => sim.Enqueue(command), null, CommandOnly: true));
    }

    /// <summary>Saves between ticks. Completes when the file is written.</summary>
    public Task SaveAsync(string path) => Post(new Request(sim => sim.Save(path), new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)));

    /// <summary>Advances exactly <paramref name="days"/> days on the sim thread, whatever the pause state (tests, tools).</summary>
    public Task AdvanceAsync(int days) => Post(new Request(sim =>
    {
        for (int i = 0; i < days && !sim.State.Clock.IsFinished; i++) TimedStep();
    }, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)));

    /// <summary>Runs <paramref name="read"/> on the sim thread between ticks and returns its result (debug, hashes).</summary>
    public Task<T> QueryAsync<T>(Func<Simulation, T> read)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(new Request(sim => tcs.SetResult(read(sim)), null, OnError: ex => tcs.TrySetException(ex)));
        return tcs.Task;
    }

    /// <summary>Average and worst time spent in a tick and in building a snapshot, in ms.</summary>
    public (double AvgTick, double MaxTick, double AvgSnapshot, double MaxSnapshot) Timings()
    {
        lock (_requests)
            return (_ticks == 0 ? 0 : _totalTickMs / _ticks, _maxTickMs, _snapshots == 0 ? 0 : _totalSnapshotMs / _snapshots, _maxSnapshotMs);
    }

    private Task Post(Request r)
    {
        if (_stop) throw new ObjectDisposedException(nameof(SimRunner));
        _requests.Enqueue(r);
        _wake.Set();
        return r.Done?.Task ?? Task.CompletedTask;
    }

    private void Loop()
    {
        var clock = Stopwatch.StartNew();
        double last = clock.Elapsed.TotalSeconds;
        double owed = 0; // days the runner is behind the requested speed
        while (!_stop)
        {
            try
            {
                bool changed = DrainRequests();
                bool idle = _paused || _sim.State.Clock.IsFinished || Error is not null;
                var snap = Snapshot;
                if (idle)
                {
                    if (changed && Error is null) _sim.ApplyPendingCommands();
                    if (changed || snap.Paused != _paused || snap.Speed != _speed || snap.Date != _sim.State.Clock.Date) Publish();
                    owed = 0;
                    _wake.WaitOne(_idleWaitMs);
                    last = clock.Elapsed.TotalSeconds;
                    continue;
                }
                if (snap.Paused != _paused || snap.Speed != _speed) Publish();

                double now = clock.Elapsed.TotalSeconds;
                double rate = _speeds[_speed - 1];
                owed = Math.Min(owed + (now - last) * rate, _maxCatchup);
                last = now;
                if (owed >= 1)
                {
                    var state = _sim.State;
                    int first=state.Military.NextBattle, serial=state.Affairs.Serial;
                    TimedStep();
                    if(state.PlayerNation>0 && ((_pauseWorld && serial!=state.Affairs.Serial) ||
                        (_pauseContact && Affairs.Governance.Contact(state,state.PlayerNation,first))))
                        _paused=true;
                    if ((_pauseDecision || _pauseReport) && state.PlayerNation > 0 &&
                        state.Cabinet.Offices.TryGetValue(state.PlayerNation, out var office) &&
                        ((_pauseDecision && office.Pending is { } c && c.Id != snap.Cabinet?.Pending?.Id) ||
                         (_pauseReport && office.ReportDay > 0 && office.ReportDay != snap.Cabinet?.Day)))
                        _paused = true;
                    owed -= 1;
                    Publish();
                }
                else
                {
                    int ms = (int)Math.Ceiling((1 - owed) / rate * 1000);
                    _wake.WaitOne(Math.Clamp(ms, 1, _idleWaitMs));
                }
            }
            catch (Exception ex)
            {
                Error = ex;
                Publish();
            }
        }
    }

    private bool DrainRequests()
    {
        bool any = false;
        while (_requests.TryDequeue(out var r))
        {
            any = true;
            try
            {
                if (Error is not null && !r.CommandOnly) throw new InvalidOperationException("The simulation stopped after an error.", Error);
                r.Action(_sim);
                r.Done?.TrySetResult();
            }
            catch (Exception ex)
            {
                r.Done?.TrySetException(ex);
                r.OnError?.Invoke(ex);
            }
        }
        return any;
    }

    private void TimedStep()
    {
        long t0 = Stopwatch.GetTimestamp();
        var pulse = _sim.Step();
        var plan = _plan;
        if (plan != null && _sim.State.HumanNations.Length == 0 &&
            (pulse & (plan.Interval == AutosaveInterval.Monthly ? PulseKind.Monthly : PulseKind.Yearly)) != 0)
        {
            try
            {
                _sim.Save(plan.Path);
                _lastSave = new(_sim.State.Clock.Date, null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _lastSave = new(_sim.State.Clock.Date, ex.Message);
            }
        }
        double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        lock (_requests)
        {
            _ticks++;
            _totalTickMs += ms;
            _maxTickMs = Math.Max(_maxTickMs, ms);
        }
    }

    private void Publish()
    {
        long t0 = Stopwatch.GetTimestamp();
        var snap = _builder.Build(_paused, _speed);
        double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        lock (_requests)
        {
            _snapshots++;
            _totalSnapshotMs += ms;
            _maxSnapshotMs = Math.Max(_maxSnapshotMs, ms);
        }
        Volatile.Write(ref _snapshot, snap);
    }

    public void Dispose()
    {
        if (_stop) return;
        _stop = true;
        _wake.Set();
        _thread.Join();
        _wake.Dispose();
        while (_requests.TryDequeue(out var r)) r.Done?.TrySetCanceled();
    }

    private sealed record Request(Action<Simulation> Action, TaskCompletionSource? Done, bool CommandOnly = false, Action<Exception>? OnError = null);
}
