using Godot;
using System.Diagnostics;
using System.Text.Json;

namespace Meridian.Client;

/// <summary>Isolated, wall-clock camera replay. Each sample closes the preceding frame.</summary>
public partial class Main
{
    private static bool _benchRequested;
    private bool _benchmark, _benchSmoke, _benchDone, _sampling;
    private static readonly string[] Scenes =
    {
        "Political overview", "Europe pan", "Wheel zoom", "Date line", "Tokyo close",
        "Western Europe close", "Map modes", "Budget panel", "Speed 5"
    };
    private readonly List<object> _reports = new();
    private readonly List<(string Scene, double P95)> _slow = new();
    private readonly List<double> _intervals = new();
    private Label _benchLabel = null!;
    private int _sceneIndex = -1, _actionIndex, _gc0, _gc1, _gc2, _peakCalls;
    private long _startStamp, _lastStamp, _firstTick, _allocated, _callTotal;
    private double _pumpMs, _motionMs, _worstPump, _worstMotion;
    private double Duration => _benchSmoke ? 0.65 : 8;

    private void BeginBenchmark()
    {
        _runner.ConfigureAlerts(false, false);
        _runner.ConfigureBriefings(false, false);
        var layer = new CanvasLayer { Layer = 110 };
        AddChild(layer);
        var panel = new PanelContainer { Position = new Vector2(18, 106) };
        layer.AddChild(panel);
        _benchLabel = new Label();
        panel.AddChild(_benchLabel);
        _intervals.Capacity = 8192;
        NextBenchmark();
    }

    private void NextBenchmark()
    {
        _sampling = false;
        if (_budget.Visible) ToggleBudget();
        if (++_sceneIndex == Scenes.Length) { EndBenchmark(); return; }
        _actionIndex = -1;
        if (_map.Mode != MapMode.Political) SetMapMode(MapMode.Political);
        var geo = _map.Geometry;
        _camera.Position = _sceneIndex switch
        {
            3 => geo.Project(179, 35),
            4 => geo.Project(139.69, 35.68),
            8 => geo.Project(-77.04, 38.9),
            _ => geo.Project(7, 48)
        };
        SetZoom(_sceneIndex switch { 4 or 5 => 19f, 1 or 3 or 8 => 6f, _ => 2f });
        if (_sceneIndex == 8) { _runner.Speed = 5; _runner.Paused = false; }
        _benchLabel.Text = $"  Meridian 6.9   •   {_sceneIndex+1}/{Scenes.Length}   {Scenes[_sceneIndex]}   •   Esc exits  ";
        _startStamp = Stopwatch.GetTimestamp();
    }

    private void BenchmarkFrame(double delta)
    {
        if (_benchDone) return;
        if (_runner.Error != null)
        {
            _benchDone = true;
            _benchLabel.Text = "Simulation stopped. Benchmark incomplete.";
            if (_benchSmoke) GetTree().Quit(1);
            return;
        }
        long now = Stopwatch.GetTimestamp();
        double elapsed = (now - _startStamp) / (double)Stopwatch.Frequency;
        if (!_sampling)
        {
            PumpCampaign(delta);
            if (elapsed < (_benchSmoke ? .25 : 2)) return;
            _intervals.Clear();
            _callTotal = _peakCalls = 0;
            _pumpMs = _motionMs = _worstPump = _worstMotion = 0;
            _firstTick = _runner.TicksRun;
            _gc0 = GC.CollectionCount(0);
            _gc1 = GC.CollectionCount(1);
            _gc2 = GC.CollectionCount(2);
            _allocated = GC.GetTotalAllocatedBytes(true);
            _sampling = true;
            _startStamp = now = Stopwatch.GetTimestamp();
            elapsed = 0;
        }
        else
        {
            _intervals.Add(1000.0 * (now - _lastStamp) / Stopwatch.Frequency);
            int calls = (int)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
            _callTotal += calls;
            _peakCalls = Math.Max(_peakCalls, calls);
            if (elapsed >= Duration && _intervals.Count >= 3)
            {
                RecordBenchmark(elapsed);
                NextBenchmark();
                return;
            }
        }
        _lastStamp = now;
        double t = elapsed / Duration;
        int action = (int)(t * 8);
        switch (_sceneIndex)
        {
            case 1:
                _camera.Position = _map.Geometry.Project(7 + 15 * Math.Sin(t * Math.Tau), 48);
                break;
            case 2:
                _zoomOffset = Vector2.Zero;
                _zoomGoal = (float)(2 * Math.Pow(9, .5 - .5 * Math.Cos(t * 3 * Math.Tau)));
                StepWheel(delta);
                break;
            case 3:
                var geo = _map.Geometry;
                var point = geo.Project(179, 35);
                point.X = Mathf.PosMod(point.X + geo.Width * (float)(.035 * Math.Sin(t * Math.Tau * 2)), geo.Width);
                _camera.Position = point;
                break;
            case 6 when action != _actionIndex:
                SetMapMode((action % 4) switch { 0 => MapMode.Economy, 1 => MapMode.Terrain, 2 => MapMode.Supply, _ => MapMode.Political });
                break;
            case 7 when action != _actionIndex:
                ToggleBudget();
                break;
        }
        _actionIndex = action;
        long moved = Stopwatch.GetTimestamp();
        PumpCampaign(delta);
        LayoutPanels();
        double cost = (moved-now)*1000.0/Stopwatch.Frequency;
        _motionMs += cost;
        _worstMotion = Math.Max(_worstMotion, cost);
        cost = Stopwatch.GetElapsedTime(moved).TotalMilliseconds;
        _pumpMs += cost;
        _worstPump = Math.Max(_worstPump, cost);
    }

    private void RecordBenchmark(double seconds)
    {
        long bytes = GC.GetTotalAllocatedBytes(true) - _allocated;
        int[] collections = { GC.CollectionCount(0)-_gc0, GC.CollectionCount(1)-_gc1, GC.CollectionCount(2)-_gc2 };
        long ticks = _runner.TicksRun - _firstTick;
        int frames = _intervals.Count;
        var ordered = _intervals.Order().ToArray();
        double P(double percentile) => ordered[(int)Math.Ceiling(frames * percentile)-1];
        _slow.Add((Scenes[_sceneIndex], P(.95)));
        _reports.Add(new {
            name = Scenes[_sceneIndex], seconds, frames, fps = frames / seconds,
            medianMs = P(.5), p95Ms = P(.95), p99Ms = P(.99), maxMs = ordered[^1],
            over16_67 = ordered.Count(x => x > 1000.0/60), over33_33 = ordered.Count(x => x > 1000.0/30),
            over50 = ordered.Count(x => x > 50), ticks, daysPerSecond = ticks / seconds,
            meanCalls = (double)_callTotal/frames, peakCalls = _peakCalls,
            managedAllocatedBytes = bytes, collections, managedHeapBytes = GC.GetTotalMemory(false),
            meanActionMs = _motionMs/frames, maxActionMs = _worstMotion,
            meanPumpAndLayoutMs = _pumpMs/frames, maxPumpAndLayoutMs = _worstPump,
            frameMs = _intervals.Select(x => Math.Round(x, 4)).ToArray()
        });
    }

    /// <summary>The result in words. Judged on the slowest twentieth of frames in each scene, which is what feels like stutter.</summary>
    private string Verdict()
    {
        if (_slow.Count == 0) return "";
        var worst = _slow.MaxBy(x => x.P95);
        int smooth = _slow.Count(x => x.P95 <= 17.5), fair = _slow.Count(x => x.P95 <= 34);
        string preset = _quality.GetItemText(_quality.Selected);
        string slowest = $"Slowest: {worst.Scene}, {1000 / worst.P95:0} frames a second.";
        if (smooth >= _slow.Count - 1) return $"Smooth at {preset}: 60 frames a second in {smooth} of {_slow.Count} scenes. {slowest}";
        if (fair == _slow.Count) return $"Playable at {preset}: above 30 frames a second everywhere. {slowest}";
        return _quality.Selected > 0 ? $"Too slow at {preset}. Choose {_quality.GetItemText(_quality.Selected - 1)} in Game (F10) and run this again. {slowest}"
            : $"This PC is below what the game needs. {slowest}";
    }

    private void EndBenchmark()
    {
        _benchDone = true;
        _runner.Paused = true;
        try
        {
            var timings = _runner.Timings();
            string dir = ProjectSettings.GlobalizePath("user://benchmarks");
            string file = _benchSmoke ? "benchmark-smoke.json" :
                System.IO.Path.Combine(dir, $"Meridian-6.9-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.json");
            if (!_benchSmoke) System.IO.Directory.CreateDirectory(dir);
            var report = new {
                version = "6.9", smoke = _benchSmoke, seed = 1, nation = 183,
                display = DisplayServer.GetName(), gpu = RenderingServer.GetVideoAdapterName(),
                window = DisplayServer.WindowGetSize().ToString(), viewport = GetViewportRect().Size.ToString(),
                vsync = DisplayServer.WindowGetVsyncMode().ToString(), fpsCap = Engine.MaxFps,
                preset = _quality.Selected, modelSetting = _models.Selected, cities = _cities.Selected, warEffects = _warFx.Selected, animatedUnits = _map.AnimateUnits,
                timings.AvgTick, timings.MaxTick, timings.AvgSnapshot, timings.MaxSnapshot,
                verdict = Verdict(), scenarios = _reports
            };
            System.IO.File.WriteAllText(file, JsonSerializer.Serialize(report));
            GD.Print("Benchmark saved to " + file);
            _benchLabel.Text = "  " + Verdict() + "  \n  Benchmark complete   •   F11 opens folder   •   Esc exits  \n  " + file + "  ";
            if (_benchSmoke) GetTree().Quit();
        }
        catch (Exception ex)
        {
            _benchLabel.Text = "Report failed: " + ex.Message;
            GD.PushError(ex.ToString());
            if (_benchSmoke) GetTree().Quit(1);
        }
    }
}
