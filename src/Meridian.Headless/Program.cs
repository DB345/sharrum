using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Content;
using Meridian.Sim.Core;

namespace Meridian.Headless;

/// <summary>
/// Runs the simulation with no graphics.
///   --seed N              RNG seed (default 1)
///   --until YYYY-MM-DD    stop date (default: campaign end)
///   --report PATH         write a JSON report
///   --snapshot-every P    save a snapshot every period: 30d, 6m, 1y (default off)
///   --snapshot-dir DIR    where snapshots go (default saves/)
///   --load PATH           resume from a save instead of starting a new game
///   --content DIR         content directory (default: nearest ./content upward)
///   --bench               benchmark mode; with --years N (default 10)
///   --enforce             with --bench: exit 3 if the performance budget is exceeded beyond tolerance
///   --stand-ins S1 S2 ...  play four scripted strategies from three nations for each seed (--years N; --enforce: exit 4 on a failed check)
///   --sanity R1 R2 ...    check observer reports across seeds (writes --report, default reports/sanity.json)
/// Exit codes: 0 ok, 1 runtime error, 2 bad arguments or content, 3 budget exceeded, 4 sanity check failed.
/// </summary>
public static class Program
{
    private const string Usage =
        "usage: Meridian.Headless [--seed N] [--no-climate-solutions] [--until YYYY-MM-DD] [--report PATH] [--snapshot-every 30d|6m|1y] " +
        "[--snapshot-dir DIR] [--load SAVE] [--content DIR] [--bench [--years N] [--enforce]] [--sanity REPORT...] [--stand-ins SEED... [--years N] [--enforce]]";

    public static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--host") return MultiplayerHost.Run(args, FindContentDir());
        Options opt;
        try { opt = Options.Parse(args); }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine("error: " + ex.Message);
            Console.Error.WriteLine(Usage);
            return 2;
        }
        if (opt.Help)
        {
            Console.WriteLine(Usage);
            return 0;
        }

        ContentDatabase content;
        try { content = ContentLoader.Load(opt.ContentDir ?? FindContentDir()); }
        catch (ContentValidationException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }

        try
        {
            if (opt.StandInSeeds.Count > 0) return StandInRun.Run(content, opt.Years, opt.StandInSeeds, opt.ReportPath, opt.Enforce);
            if (opt.SanityReports.Count > 0) return Sanity.Run(opt.SanityReports, opt.ReportPath ?? "reports/sanity.json", content.Defines);
            return opt.Bench ? Bench.Run(opt, content) : Observe(opt, content);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FATAL: " + ex);
            return 1;
        }
    }

    private static int Observe(Options opt, ContentDatabase content)
    {
        var sim = opt.LoadPath is null ? Simulation.NewGame(content, opt.Seed) : Simulation.Load(opt.LoadPath, content);
        if (opt.NoSolutions)
        {
            if (opt.LoadPath != null) throw new ArgumentException("The no-solutions scenario requires a new game.");
            sim.State.Climate.NoSolutions = true;
            foreach (var n in sim.State.Nations) n.Tech.NoClimateSolutions = true;
        }
        var until = opt.Until ?? sim.State.Clock.EndDate;
        if (until > sim.State.Clock.EndDate) until = sim.State.Clock.EndDate;

        var eventCounts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        sim.Events.SubscribeAll(e =>
        {
            var name = e.GetType().Name;
            eventCounts[name] = eventCounts.GetValueOrDefault(name) + 1;
        });

        var snapshots = new List<string>();
        GameDate? nextSnapshot = opt.SnapshotEvery is { } p ? p.Next(sim.State.Clock.Date) : null;
        var timing = new TickTiming();
        var start = sim.State.Clock.Date;
        Console.WriteLine($"Observer: seed {sim.State.Seed}, {start} -> {until}");

        var strategy = opt.LoadPath is null && start.Year == 1999 && until.Year >= content.Defines.GetInt("strategy.ranking_year")
            ? new StrategyReport(sim) : null;
        var econ = new EconomyReport(sim);
        var trade = new TradeReport(sim);
        var tech = new TechReport(sim);
        var energy = new EnergyReport(sim);
        var politics = new PoliticsReport(sim);
        var diplomacy = new DiplomacyReport(sim);
        var war = new WarReport(sim);
        var falls = new FallReport(sim);
        var corp = new CorpReport(sim);
        var deterrence = new DeterrenceReport(sim);
        var depth = new DepthReport(sim);
        deterrence.RecordYear();
        var wall = Stopwatch.StartNew();
        while (sim.State.Clock.Date < until)
        {
            long t0 = Stopwatch.GetTimestamp();
            var pulses = sim.Step();
            timing.Record(pulses, Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
            war.Observe();
            falls.Observe((pulses & PulseKind.Monthly) != 0);

            if ((pulses & PulseKind.Monthly) != 0) strategy?.Observe();
            var date = sim.State.Clock.Date;
            if (nextSnapshot is { } ns && date >= ns)
            {
                var path = Path.Combine(opt.SnapshotDir, $"seed{sim.State.Seed}_{date}.sav");
                sim.Save(path);
                snapshots.Add(path);
                nextSnapshot = opt.SnapshotEvery!.Value.Next(date);
            }
            if ((pulses & PulseKind.Yearly) != 0) { econ.RecordYear(); trade.RecordYear(); tech.RecordYear(); energy.RecordYear(); politics.RecordYear(); diplomacy.RecordYear(); war.RecordYear(); corp.RecordYear(); deterrence.RecordYear(); depth.RecordYear(); }
            if ((pulses & PulseKind.Yearly) != 0 && date.Year % 10 == 0)
                Console.WriteLine($"  {date}  hash {sim.StateHash()}  {wall.Elapsed.TotalSeconds:F1}s");
        }
        wall.Stop();
        if (opt.ReportPath is not null && opt.LoadPath is null) war.AggressorScenario(content, opt.Seed);

        var hash = sim.StateHash();
        Console.WriteLine($"Done: {sim.State.Clock.Date}, {timing.Days} days in {wall.Elapsed.TotalSeconds:F2}s, hash {hash}");
        Console.WriteLine(econ.Summary());
        Console.WriteLine(trade.Summary());
        Console.WriteLine(tech.Summary());
        Console.WriteLine(energy.Summary());
        Console.WriteLine(politics.Summary());
        Console.WriteLine(diplomacy.Summary());
        Console.WriteLine(war.Summary());
        Console.WriteLine(corp.Summary());
        Console.WriteLine(depth.Summary());
        Console.WriteLine("Monthly systems: " + string.Join(", ", sim.MonthlyTimings().Select(t => $"{t.System} {t.Ms / 1000:F2}s")));

        if (opt.ReportPath is not null)
        {
            var report = new JsonObject
            {
                ["kind"] = "observer",
                ["seed"] = sim.State.Seed,
                ["start"] = start.ToString(),
                ["strategy"] = strategy?.Finish(),
                ["end"] = sim.State.Clock.Date.ToString(),
                ["daysSimulated"] = timing.Days,
                ["monthlyPulses"] = timing.Months,
                ["yearlyPulses"] = timing.Years,
                ["stateHash"] = hash,
                ["contentHash"] = content.ContentHash,
                ["world"] = new JsonObject
                {
                    ["provinces"] = sim.Map.Provinces.Count,
                    ["seaZones"] = sim.Map.SeaZones.Count,
                    ["areas"] = sim.Map.Areas.Count,
                    ["regions"] = sim.Map.Regions.Count,
                    ["nations"] = sim.State.Nations.Count(n => n.Exists),
                },
                ["wallSeconds"] = Math.Round(wall.Elapsed.TotalSeconds, 3),
                ["timing"] = timing.ToJson(),
                ["commandsApplied"] = sim.State.CommandsApplied,
                ["commandsRejected"] = sim.State.CommandsRejected,
                ["events"] = new JsonObject(eventCounts.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
                ["variables"] = new JsonObject(sim.State.Variables.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
                ["snapshots"] = new JsonArray(snapshots.Select(s => (JsonNode?)s).ToArray()),
                ["economy"] = econ.ToJson(content.Defines),
                ["trade"] = trade.ToJson(content.Defines),
                ["tech"] = tech.ToJson(content.Defines),
                ["energy"] = energy.ToJson(content.Defines),
                ["politics"] = politics.ToJson(content.Defines),
                ["diplomacy"] = diplomacy.ToJson(content.Defines),
                ["war"] = war.ToJson(content.Defines),
                ["falls"] = falls.ToJson(),
                ["corporations"] = corp.ToJson(content.Defines),
                ["intelligence"] = IntelligenceReport.Collect(sim),
                ["deterrence"] = deterrence.Collect(),
                ["depth"] = depth.Collect(),
                ["climateResponse"] = new JsonObject
                {
                    ["members"] = sim.State.Nations.Count(n => n.Exists && n.Climate.Member),
                    ["meetingTarget"] = sim.State.Nations.Count(n => n.Exists && n.Climate.Member && n.Climate.OpinionLoss == 0),
                    ["adaptations"] = sim.State.Nations.Sum(n => n.Climate.Completed.Count),
                    ["capture"] = sim.State.Nations.Count(n => n.Exists && n.Climate.Capture),
                    ["relocated"] = sim.State.Nations.Sum(n => n.Climate.Relocated),
                    ["fusion"] = sim.State.Nations.Count(n => n.Exists && n.Tech.Known[Meridian.Sim.Technology.TechCatalog.For(sim.Content).IndexOf("e_commercial_fusion")]),
                    ["coordinated"] = sim.State.Tech.Flags.Contains("geoengineering")
                },
                ["crises"] = JsonSerializer.SerializeToNode(sim.State.Crises, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }),
                ["climate"] = JsonSerializer.SerializeToNode(sim.State.Climate, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }),
                ["workforce"] = Workforce(sim),
            };
            WriteJson(opt.ReportPath, report);
            Console.WriteLine($"Report: {opt.ReportPath}");
        }
        return 0;
    }

    internal static void WriteJson(string path, JsonNode node)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    /// <summary>Walks up from the current directory to find a "content" folder with defines.json.</summary>
    private static string FindContentDir()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            var c = Path.Combine(dir.FullName, "content");
            if (File.Exists(Path.Combine(c, "defines.json"))) return c;
            dir = dir.Parent;
        }
        throw new ContentValidationException(new[] { new ContentError("content/", "", "Could not find a content directory; pass --content DIR.") });
    }
    private static JsonObject Workforce(Simulation sim)
    {
        var states = sim.State.Nations.Select(n => n.Economy.Workforce).ToArray();
        return new JsonObject
        {
            ["opened"] = states.Sum(w => w.Opened),
            ["returned"] = states.Sum(w => w.Returned),
            ["automatedReturns"] = states.Sum(w => w.AutomatedReturns),
            ["firstAutomation"] = states.Where(w => w.AutomationYear > 0).Select(w => w.AutomationYear).DefaultIfEmpty().Min(),
            ["automatedTier"] = sim.State.Nations.Count(n => n.Exists && n.Economy.Tier == 4),
            ["year"] = sim.State.Clock.Date.Year
        };
    }
}

/// <summary>Per-tick timings, split by the heaviest pulse in each tick.</summary>
internal sealed class TickTiming
{
    public long Days, Months, Years;
    public double TotalMs, DailyOnlyMs, MonthlyMs, YearlyMs, MaxDailyMs, MaxMonthlyMs, MaxYearlyMs;

    public void Record(PulseKind p, double ms)
    {
        Days++;
        TotalMs += ms;
        if ((p & PulseKind.Yearly) != 0) { Years++; Months++; YearlyMs += ms; MaxYearlyMs = Math.Max(MaxYearlyMs, ms); }
        else if ((p & PulseKind.Monthly) != 0) { Months++; MonthlyMs += ms; MaxMonthlyMs = Math.Max(MaxMonthlyMs, ms); }
        else { DailyOnlyMs += ms; MaxDailyMs = Math.Max(MaxDailyMs, ms); }
    }

    public double AvgDailyMs => Days - Months > 0 ? DailyOnlyMs / (Days - Months) : 0;
    public double AvgMonthlyMs => Months > 0 ? (MonthlyMs + YearlyMs) / Months : 0;
    public double AvgYearlyMs => Years > 0 ? YearlyMs / Years : 0;

    public JsonObject ToJson() => new()
    {
        ["avgDailyTickMs"] = Math.Round(AvgDailyMs, 4),
        ["maxDailyTickMs"] = Math.Round(MaxDailyMs, 4),
        ["avgMonthlyPulseMs"] = Math.Round(AvgMonthlyMs, 4),
        ["maxMonthlyPulseMs"] = Math.Round(MaxMonthlyMs, 4),
        ["avgYearlyPulseMs"] = Math.Round(AvgYearlyMs, 4),
        ["maxYearlyPulseMs"] = Math.Round(MaxYearlyMs, 4),
        ["totalSimMs"] = Math.Round(TotalMs, 3),
    };
}

internal static class Bench
{
    public static int Run(Options opt, ContentDatabase content)
    {
        var d = content.Defines;
        var sim = Simulation.NewGame(content, opt.Seed);
        var clock = sim.State.Clock;
        var start = clock.Date;
        int years = Math.Min(opt.Years, clock.EndDate.Year - start.Year);
        var target = new GameDate(start.Year + years, start.Month, start.Day);

        // Warm-up so JIT time is not billed to the first ticks.
        var warm = Simulation.NewGame(content, opt.Seed);
        for (int i = 0; i < 400; i++) warm.Step();

        var timing = new TickTiming();
        var wall = Stopwatch.StartNew();
        while (sim.State.Clock.Date < target)
        {
            long t0 = Stopwatch.GetTimestamp();
            var p = sim.Step();
            timing.Record(p, Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        }
        wall.Stop();

        // Snapshot cost: what the sim thread spends publishing state to the client after each tick.
        var builder = new Meridian.Sim.Presentation.SnapshotBuilder(sim);
        for (int i = 0; i < 50; i++) builder.Build(false, 5);
        var snapWatch = Stopwatch.StartNew();
        const int snapRuns = 500;
        for (int i = 0; i < snapRuns; i++) builder.Build(false, 5);
        double snapshotMs = snapWatch.Elapsed.TotalMilliseconds / snapRuns;
        // A monthly snapshot rebuilds the economy views; measure it with the largest nation as the player.
        sim.State.PlayerNation = sim.State.Nations.OrderByDescending(n => n.Economy.Gdp).ThenBy(n => n.Id).First().Id;
        var monthWatch = Stopwatch.StartNew();
        const int monthRuns = 50;
        for (int i = 0; i < monthRuns; i++) { sim.State.EconomyRevision++; builder.Build(false, 5); }
        double monthlySnapshotMs = monthWatch.Elapsed.TotalMilliseconds / monthRuns;

        // Speed 5 in real time on the runner thread (GDD 3: a game year in under 60 s).
        double speed5YearSeconds;
        using (var runner = new Meridian.Sim.Runtime.SimRunner(Simulation.NewGame(content, opt.Seed), speed: 5, paused: false))
        {
            Thread.Sleep(200);
            long r0 = runner.TicksRun;
            var rw = Stopwatch.StartNew();
            Thread.Sleep(2000);
            double rate = (runner.TicksRun - r0) / rw.Elapsed.TotalSeconds;
            speed5YearSeconds = rate > 0 ? 365.0 / rate : double.PositiveInfinity;
        }

        double perYear = years > 0 ? wall.Elapsed.TotalSeconds / years : 0;
        double projectedFullMin = perYear * (clock.EndDate.Year - clock.StartDate.Year) / 60.0;
        double tol = 1.0 + d.GetDouble("perf.tolerance");

        var checks = new (string Name, double Value, double Budget)[]
        {
            ("avg daily tick (ms)", timing.AvgDailyMs, d.GetDouble("perf.daily_tick_ms")),
            ("avg monthly pulse (ms)", timing.AvgMonthlyMs, d.GetDouble("perf.monthly_pulse_ms")),
            ("one game year (s)", perYear, d.GetDouble("perf.year_seconds")),
            ("projected 1999-2200 run (min)", projectedFullMin, d.GetDouble("perf.full_run_minutes")),
            ("snapshot build (ms)", snapshotMs, d.GetDouble("perf.snapshot_ms")),
            ("monthly snapshot build (ms)", monthlySnapshotMs, d.GetDouble("perf.monthly_snapshot_ms")),
            ("speed 5 game year, real time (s)", speed5YearSeconds, d.GetDouble("perf.speed5_year_seconds")),
        };

        Console.WriteLine($"Benchmark: seed {opt.Seed}, {years} years ({timing.Days} days) in {wall.Elapsed.TotalSeconds:F3}s");
        bool ok = true;
        var arr = new JsonArray();
        foreach (var (name, value, budget) in checks)
        {
            bool pass = value <= budget * tol;
            ok &= pass;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {name,-32} {value,12:F4}   budget {budget,8:F2}   {(pass ? "OK" : "OVER")}"));
            arr.Add(new JsonObject { ["metric"] = name, ["value"] = Math.Round(value, 5), ["budget"] = budget, ["pass"] = pass });
        }

        if (opt.ReportPath is not null)
        {
            Program.WriteJson(opt.ReportPath, new JsonObject
            {
                ["kind"] = "bench",
                ["seed"] = opt.Seed,
                ["years"] = years,
                ["wallSeconds"] = Math.Round(wall.Elapsed.TotalSeconds, 3),
                ["timing"] = timing.ToJson(),
                ["checks"] = arr,
                ["withinBudget"] = ok,
            });
        }
        if (!ok && opt.Enforce)
        {
            Console.Error.WriteLine("Performance budget exceeded.");
            return 3;
        }
        return 0;
    }
}

/// <summary>A snapshot period such as 30d, 6m or 1y.</summary>
internal readonly record struct Period(int Amount, char Unit)
{
    public static Period Parse(string s)
    {
        s = s.Trim().ToLowerInvariant();
        if (s.Length >= 2 && "dmy".Contains(s[^1]) && int.TryParse(s[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0)
            return new Period(n, s[^1]);
        if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int days) && days > 0) return new Period(days, 'd');
        throw new ArgumentException($"Invalid period '{s}'. Use e.g. 30d, 6m or 1y.");
    }

    /// <summary>The next snapshot date: N days later, or the 1st of the month N months/years later.</summary>
    public GameDate Next(GameDate from)
    {
        if (Unit == 'd') return from.AddDays(Amount);
        from.Decompose(out int y, out int m, out _);
        int months = Unit == 'm' ? Amount : Amount * 12;
        int total = y * 12 + (m - 1) + months;
        return new GameDate(total / 12, total % 12 + 1, 1);
    }
}

internal sealed class Options
{
    public bool NoSolutions;
    public ulong Seed = 1;
    public GameDate? Until;
    public string? ReportPath;
    public Period? SnapshotEvery;
    public string SnapshotDir = "saves";
    public string? LoadPath;
    public string? ContentDir;
    public bool Bench;
    public int Years = 10;
    public bool Enforce;
    public bool Help;
    public List<string> SanityReports = new();
    public List<ulong> StandInSeeds = new();

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value.");
            switch (args[i])
            {
                case "--no-climate-solutions": o.NoSolutions = true; break;
                case "--seed":
                    var s = Next();
                    if (!ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out o.Seed)) throw new ArgumentException($"Invalid seed '{s}'.");
                    break;
                case "--until":
                    var u = Next();
                    if (!GameDate.TryParse(u, out var d)) throw new ArgumentException($"Invalid date '{u}'. Use YYYY-MM-DD.");
                    o.Until = d;
                    break;
                case "--report": o.ReportPath = Next(); break;
                case "--snapshot-every": o.SnapshotEvery = Period.Parse(Next()); break;
                case "--snapshot-dir": o.SnapshotDir = Next(); break;
                case "--load": o.LoadPath = Next(); break;
                case "--content": o.ContentDir = Next(); break;
                case "--bench": o.Bench = true; break;
                case "--enforce": o.Enforce = true; break;
                case "--years":
                    var y = Next();
                    if (!int.TryParse(y, NumberStyles.None, CultureInfo.InvariantCulture, out o.Years) || o.Years < 1) throw new ArgumentException($"Invalid years '{y}'.");
                    break;
                case "--stand-ins":
                    while (i + 1 < args.Length && ulong.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var one)) { o.StandInSeeds.Add(one); i++; }
                    if (o.StandInSeeds.Count == 0) o.StandInSeeds.Add(1);
                    break;
                case "--sanity":
                    while (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) o.SanityReports.Add(args[++i]);
                    if (o.SanityReports.Count == 0) throw new ArgumentException("--sanity needs report files.");
                    break;
                case "-h": case "--help": o.Help = true; break;
                default: throw new ArgumentException($"Unknown argument '{args[i]}'.");
            }
        }
        return o;
    }
}
