using Meridian.Sim.Commands;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Map;
using Meridian.Sim.World;
using System.Runtime.CompilerServices;
using Meridian.Sim.Persistence;
using Meridian.Sim.Systems;

namespace Meridian.Sim;

/// <summary>
/// Runs a campaign: owns the state, the content, the event bus and the systems.
/// One call to <see cref="Step"/> simulates one day:
/// 1. apply queued commands (sequence order);
/// 2. hourly sub-steps, if any hourly system has active engagements;
/// 3. daily systems;
/// 4. advance the date; on entering the 1st of a month run monthly systems, on 1 January then yearly systems;
/// events are flushed after each stage.
/// </summary>
public sealed class Simulation
{
    public GameState State { get; }
    public StrategicAi Ai { get; }
    public ContentDatabase Content { get; }
    public MapData Map { get; }
    public EventBus Events { get; } = new();
    public IReadOnlyList<ISimSystem> Systems { get; }
    public ISimView View { get; }

    private readonly IHourlySystem[] _hourly;
    private readonly double[] _monthlyMs;

    /// <summary>Wall-clock milliseconds spent in each system's monthly pulse since this object was created (diagnostics only; not game state).</summary>
    public IReadOnlyList<(string System, double Ms)> MonthlyTimings() => Systems.Select((s, i) => (s.Name, _monthlyMs[i])).ToList();

    private Simulation(GameState state, ContentDatabase content, IEnumerable<ISimSystem>? extraSystems)
    {
        State = state;
        Content = content;
        Ai = new StrategicAi(this);
        Map = MapFor(content);
        if (state.Provinces.Count != Map.Provinces.Count)
            throw new InvalidOperationException($"State has {state.Provinces.Count} provinces but the map has {Map.Provinces.Count}; the save does not match this content.");
        Systems = DefaultSystems().Concat(extraSystems ?? Array.Empty<ISimSystem>()).ToList();
        _hourly = Systems.OfType<IHourlySystem>().ToArray();
        _monthlyMs = new double[Systems.Count];
        View = new SimView(this);
        foreach (var s in Systems) s.Initialize(this);
    }

    /// <summary>The standard systems, in run order.</summary>
    public static IEnumerable<ISimSystem> DefaultSystems()
    {
        yield return new Politics.PoliticsAiSystem();
        yield return new Diplomacy.DiplomacyAiSystem();
        yield return new Military.MilitaryAiSystem();
        yield return new Economy.EconomyAiSystem();
        yield return new Trade.TradeAiSystem();
        yield return new Technology.TechAiSystem();
        yield return new Energy.EnergyAiSystem();
        yield return new Corporations.CorporationAiSystem();
        yield return new Industry.IndustryAiSystem();
        yield return new Finance.FinanceAiSystem();
        yield return new EnvironmentModel.ClimateSystem();
        yield return new EnvironmentModel.CrisisSystem();
        yield return new Affairs.WorldMarkets();
        yield return new Trade.WorkforceSystem();
        yield return new Affairs.Governance();
        yield return new Industry.IndustrySystem();
        yield return new Logistics.LogisticsSystem.Mobilizing();
        yield return new Economy.EconomySystem();
        yield return new Finance.FinanceSystem();
        yield return new Energy.EnergySystem();
        yield return new Trade.TradeSystem();
        yield return new Technology.TechSystem();
        yield return new Ideas.IdeasSystem();
        yield return new Politics.PoliticsSystem();
        yield return new Diplomacy.DiplomacySystem();
        yield return new Military.MilitarySystem();
        yield return new Logistics.LogisticsSystem();
        yield return new Corporations.CorporationSystem();
        yield return new Intelligence.IntelligenceSystem();
        yield return new Deterrence.DeterrenceSystem();
        yield return new Ages.AgeSystem();
        yield return new Cabinet.CabinetSystem();
    }

    /// <summary>Starts a new campaign at time.start_date.</summary>
    public static Simulation NewGame(ContentDatabase content, ulong seed, IEnumerable<ISimSystem>? extraSystems = null)
    {
        var d = content.Defines;
        var state = new GameState
        {
            Seed = seed,
            Rng = new Rng(seed),
            Clock = new Clock(d.GetDate("time.start_date"), d.GetDate("time.end_date"), d.GetInt("time.hours_per_day")),
        };
        WorldSetup.Populate(state, MapFor(content));
        Economy.EconomySetup.Initialize(state, MapFor(content), content);
        var sim = new Simulation(state, content, extraSystems);
        Technology.TechSetup.Initialize(sim);
        Energy.EnergySetup.Initialize(sim);
        Trade.TradeSetup.Initialize(sim);
        Energy.EnergySetup.Finish(sim);
        EnvironmentModel.ClimateSystem.Measure(sim);
        Politics.PoliticsSetup.Initialize(sim);
        Deterrence.Strategy.Initialize(sim);
        Diplomacy.DiplomacySetup.Initialize(sim);
        Military.MilitarySetup.Initialize(sim);
        Corporations.Corp.Initialize(sim);
        Ideas.NationalIdeas.Initialize(sim);
        Industry.IndustrySystem.Initialize(sim);
        Logistics.LogisticsSystem.Initialize(sim);
        Finance.FinanceSystem.Initialize(sim);
        Ideas.Ambitions.Initialize(sim);
        Ideas.NationalDrive.Initialize(sim);
        Ages.AgeSystem.Initialize(sim);
        return sim;
    }

    private static readonly ConditionalWeakTable<ContentDatabase, MapData> MapCache = new();

    /// <summary>The map for a content set, loaded and cross-checked once.</summary>
    public static MapData MapFor(ContentDatabase content)
    {
        lock (MapCache) return MapCache.GetValue(content, MapData.Load);
    }

    /// <summary>Resumes from a loaded state.</summary>
    public static Simulation FromState(GameState state, ContentDatabase content, IEnumerable<ISimSystem>? extraSystems = null)
    {
        bool preClimate = state.Climate.Temperature == 0;
        var sim = new Simulation(state, content, extraSystems);
        if (preClimate) EnvironmentModel.ClimateSystem.Measure(sim);
        if (state.NeedsStrategicSetup)
        {
            Deterrence.Strategy.Initialize(sim);
            state.NeedsStrategicSetup = false;
        }
        // Saves before format 11 have no industrial records: build them from the loaded economy.
        if (state.Industry.Nations.Count == 0) Industry.IndustrySystem.Initialize(sim);
        if (state.Logistics.Nations.Count == 0) Logistics.LogisticsSystem.Initialize(sim);
        if (state.Finance.Nations.Count == 0) Finance.FinanceSystem.Initialize(sim);
        return sim;
    }

    public static Simulation Load(string path, ContentDatabase content, IEnumerable<ISimSystem>? extraSystems = null)
    {
        var loaded = SaveGame.Read(path);
        return FromState(loaded.State, content, extraSystems);
    }

    public void Save(string path) => SaveGame.Write(path, State, Content.ContentHash);

    public string StateHash() => StateHasher.Hash(State);

    /// <summary>Queues a command for the next tick. Returns its sequence number.</summary>
    public long Enqueue(ICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var seq = State.NextCommandSequence++;
        State.PendingCommands.Add(new QueuedCommand { Sequence = seq, Command = command });
        return seq;
    }

    /// <summary>Simulates one day. Returns the pulses that fired.</summary>
    public PulseKind Step()
    {
        ApplyCommands();

        if (_hourly.Length > 0)
        {
            bool any = false;
            foreach (var h in _hourly) any |= h.HasActiveWork(this);
            if (any)
            {
                State.Clock.RunSubSteps(hour =>
                {
                    foreach (var h in _hourly)
                        if (h.HasActiveWork(this)) h.OnHour(this, hour);
                    Events.Flush();
                });
            }
        }

        foreach (var s in Systems) s.OnDay(this);
        Events.Flush();

        var pulses = State.Clock.AdvanceDay();
        Events.Publish(new DayStartedEvent(State.Clock.Date));
        if ((pulses & PulseKind.Monthly) != 0)
        {
            for (int i = 0; i < Systems.Count; i++)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Systems[i].OnMonth(this);
                _monthlyMs[i] += System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            }
            Events.Publish(new MonthStartedEvent(State.Clock.Date));
        }
        if ((pulses & PulseKind.Yearly) != 0)
        {
            foreach (var s in Systems) s.OnYear(this);
            Events.Publish(new YearStartedEvent(State.Clock.Date));
        }
        Events.Flush();
        return pulses;
    }

    /// <summary>Steps until the given date (exclusive of further days) or the campaign end, whichever is first.</summary>
    public void RunUntil(GameDate date)
    {
        while (State.Clock.Date < date && !State.Clock.IsFinished) Step();
    }

    /// <summary>
    /// Applies queued commands now, without advancing time. Used while paused so orders take effect at once.
    /// Equivalent to the first stage of <see cref="Step"/>, so replays stay deterministic.
    /// </summary>
    public void ApplyPendingCommands() => ApplyCommands();

    private void ApplyCommands()
    {
        if (State.PendingCommands.Count == 0) return;
        var batch = State.PendingCommands.OrderBy(c => c.Sequence).ToList();
        State.PendingCommands.Clear();
        foreach (var q in batch)
        {
            var reason = q.Command.Validate(this);
            if (reason is null)
            {
                q.Command.Apply(this);
                State.CommandsApplied++;
            }
            else
            {
                State.CommandsRejected++;
                Events.Publish(new CommandRejectedEvent(q.Sequence, CommandRegistry.NameOf(q.Command), reason));
            }
        }
        Events.Flush();
    }
}

/// <summary>Read-only view of the simulation for the client and tools. Never exposes mutable state.</summary>
public interface ISimView
{
    ulong Seed { get; }
    GameDate Date { get; }
    GameDate StartDate { get; }
    GameDate EndDate { get; }
    bool IsFinished { get; }
    long DaysElapsed { get; }
    int PendingCommandCount { get; }
    int PlayerNation { get; }
    double GetVariable(string name);

    /// <summary>The static map (provinces, sea zones, areas, regions, continents, 1999 countries). Immutable.</summary>
    MapData Map { get; }
    int NationCount { get; }
    NationView Nation(int id);
    int ProvinceOwner(int provinceId);
    int ProvinceController(int provinceId);
    IReadOnlyList<int> ProvinceCores(int provinceId);
    IReadOnlyList<KeyValuePair<string, double>> Variables { get; }
    string StateHash();
}

internal sealed class SimView(Simulation sim) : ISimView
{
    private GameState S => sim.State;
    public ulong Seed => S.Seed;
    public GameDate Date => S.Clock.Date;
    public GameDate StartDate => S.Clock.StartDate;
    public GameDate EndDate => S.Clock.EndDate;
    public bool IsFinished => S.Clock.IsFinished;
    public long DaysElapsed => S.Clock.DaysElapsed;
    public int PendingCommandCount => S.PendingCommands.Count;
    public int PlayerNation => S.PlayerNation;
    public double GetVariable(string name) => S.Variables.TryGetValue(name, out var v) ? v : 0.0;
    public IReadOnlyList<KeyValuePair<string, double>> Variables => S.Variables.ToList();
    public string StateHash() => sim.StateHash();
    public MapData Map => sim.Map;
    public int NationCount => S.Nations.Count;
    public NationView Nation(int id)
    {
        var n = S.Nation(id);
        return new NationView(n.Id, n.Name, n.Adjective, n.Color, n.Flag, n.Capital, n.Status, n.Exists);
    }
    public int ProvinceOwner(int provinceId) => S.Province(provinceId).Owner;
    public int ProvinceController(int provinceId) => S.Province(provinceId).Controller;
    public IReadOnlyList<int> ProvinceCores(int provinceId) => S.Province(provinceId).Cores.ToArray();
}

/// <summary>Read-only snapshot of a nation for the client.</summary>
public sealed record NationView(int Id, string Name, string Adjective, string Color, FlagDef Flag, int Capital, string Status, bool Exists);
