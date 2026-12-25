using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Commands;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Presentation;
using Meridian.Sim.Systems;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Ideas;

// ---------------------------------------------------------------- content

public sealed record IdeaDef(string Name, ImmutableArray<TechEffect> Effects);
public sealed record ReformDef(int Index, string Id, string Name, ImmutableArray<TechEffect> Effects);
public sealed record ProjectDef(string Name, string Goal, double Amount, ImmutableArray<TechEffect> Effects);

/// <summary>A nation's set of ideas: a heritage, three tiers of two reforms, and a national project.</summary>
public sealed record IdeaSetDef(string Id, string Name, string Nation, string Formation, string Region, string Profile,
    IdeaDef Heritage, ImmutableArray<ImmutableArray<int>> Reforms, ProjectDef Project);

/// <summary>content/national_ideas.json, parsed and checked once per content set.</summary>
public sealed class IdeasCatalog
{
    public static readonly string[] Profiles = { "resources", "agrarian", "industry", "services" };

    public IReadOnlyList<ReformDef> Reforms { get; }
    public IReadOnlyList<IdeaSetDef> Sets { get; }
    private readonly Dictionary<string, IdeaSetDef> _byId, _byNation, _byFormation;
    private readonly Dictionary<(string, string), IdeaSetDef> _byTemplate;
    private readonly Dictionary<string, string> _regions;
    public IReadOnlyList<int> ReformTechs { get; }
    public double LegacyScale { get; }
    public double StableLevel { get; }
    public double AiNeedWeight { get; }

    private static readonly Meridian.Sim.Core.WeakCache<ContentDatabase, IdeasCatalog> Cache = new();
    public static IdeasCatalog For(ContentDatabase content) { return Cache.Get(content, c => new IdeasCatalog(c)); }

    private sealed record NamedJson(string Name, Dictionary<string, double> Effects);
    private sealed record ReformJson(string Id, string Name, Dictionary<string, double> Effects);
    private sealed record ProjectJson(string Name, string Goal, double Amount, Dictionary<string, double> Effects);
    private sealed record SetJson(string Id, string? Nation, string? Formation, string? Region, string? Profile, string Name, NamedJson Heritage, string[][] Reforms, ProjectJson Project);
    private sealed record FileJson(ReformJson[] Reforms, Dictionary<string, string> Regions, SetJson[] Sets);

    private IdeasCatalog(ContentDatabase content)
    {
        var d = content.Defines;
        ReformTechs = d.GetDoubleList("ideas.reform_techs").Select(x => (int)x).ToArray();
        LegacyScale = d.GetDouble("ideas.legacy_scale");
        StableLevel = d.GetDouble("ideas.stable_level");
        AiNeedWeight = d.GetDouble("ideas.ai_need_weight");
        var errors = new List<ContentError>();
        var tech = TechCatalog.For(content);
        _byId = new(StringComparer.Ordinal); _byNation = new(StringComparer.Ordinal); _byFormation = new(StringComparer.Ordinal);
        _byTemplate = new();
        if (!content.Documents.TryGetValue("national_ideas.json", out var doc))
        {
            Reforms = Array.Empty<ReformDef>(); Sets = Array.Empty<IdeaSetDef>(); _regions = new();
            return;
        }
        var f = doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        const string file = "national_ideas.json";
        ImmutableArray<TechEffect> Fx(Dictionary<string, double> fx, string where) => tech.ParseEffects(fx, file, where, errors).ToImmutableArray();
        var reformIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        var reforms = new List<ReformDef>();
        foreach (var r in f.Reforms)
        {
            if (!reformIndex.TryAdd(r.Id, reforms.Count)) errors.Add(new(file, r.Id, "Duplicate reform."));
            reforms.Add(new ReformDef(reforms.Count, r.Id, r.Name, Fx(r.Effects, r.Id)));
        }
        Reforms = reforms;
        _regions = new Dictionary<string, string>(f.Regions, StringComparer.Ordinal);
        var map = Simulation.MapFor(content);
        var refs = map.Countries.Select(c => c.RealRef).ToHashSet(StringComparer.Ordinal);
        var sets = new List<IdeaSetDef>();
        foreach (var x in f.Sets)
        {
            var tiers = x.Reforms.Select(t => t.Select(id =>
            {
                if (reformIndex.TryGetValue(id, out var i)) return i;
                errors.Add(new(file, x.Id, $"Unknown reform '{id}'."));
                return 0;
            }).ToImmutableArray()).ToImmutableArray();
            var set = new IdeaSetDef(x.Id, x.Name, x.Nation ?? "", x.Formation ?? "", x.Region ?? "", x.Profile ?? "",
                new IdeaDef(x.Heritage.Name, Fx(x.Heritage.Effects, x.Id)), tiers,
                new ProjectDef(x.Project.Name, x.Project.Goal, x.Project.Amount, Fx(x.Project.Effects, x.Id)));
            if (!_byId.TryAdd(set.Id, set)) errors.Add(new(file, x.Id, "Duplicate set."));
            if (set.Nation.Length > 0 && (!refs.Contains(set.Nation) || !_byNation.TryAdd(set.Nation, set))) errors.Add(new(file, x.Id, $"Bad or repeated nation '{set.Nation}'."));
            if (set.Formation.Length > 0 && !_byFormation.TryAdd(set.Formation, set)) errors.Add(new(file, x.Id, $"Repeated formation '{set.Formation}'."));
            if (set.Region.Length > 0 && !_byTemplate.TryAdd((set.Region, set.Profile), set)) errors.Add(new(file, x.Id, "Repeated template."));
            sets.Add(set);
        }
        Sets = sets;
        foreach (var c in map.Countries)
            if (!_byNation.ContainsKey(c.RealRef) && (!_regions.TryGetValue(c.Subregion, out var reg) || Profiles.Any(pf => !_byTemplate.ContainsKey((reg, pf)))))
                errors.Add(new(file, c.RealRef, $"No set or regional template for subregion '{c.Subregion}'."));
        if (errors.Count > 0) throw new ContentValidationException(errors);
    }

    public IdeaSetDef? Set(string id) => _byId.TryGetValue(id, out var s) ? s : null;
    public IdeaSetDef? ForFormation(string formation) => _byFormation.TryGetValue(formation, out var s) ? s : null;

    /// <summary>The set a nation is born with: its own if hand-written, else its region's template for its economic profile.</summary>
    public IdeaSetDef? ForCountry(string realRef, string subregion, string profile)
    {
        if (_byNation.TryGetValue(realRef, out var s)) return s;
        return _regions.TryGetValue(subregion, out var reg) && _byTemplate.TryGetValue((reg, profile), out var t) ? t : null;
    }
}

// ---------------------------------------------------------------- state

/// <summary>A nation's ideas. Set ids are frozen at birth (and changed only by forming a nation).</summary>
public sealed class NationIdeas
{
    public string Set { get; set; } = "";
    /// <summary>The founder's set whose heritage it keeps at reduced strength after forming a nation ("" = none).</summary>
    public string Legacy { get; set; } = "";
    /// <summary>The option adopted in each reform tier (-1 = not yet).</summary>
    public int[] Reforms { get; set; } = { -1, -1, -1 };
    /// <summary>Technologies known when the set was taken up: reforms unlock by techs gained since.</summary>
    public int StartTechs { get; set; }
    /// <summary>Reform tiers already unlocked when the set was taken up (completed reforms carried over as slots).</summary>
    public int CarriedSlots { get; set; }
    public bool ProjectStarted { get; set; }
    public bool ProjectDone { get; set; }
    public int ProjectDoneDay { get; set; }
    /// <summary>The figure the project goal is measured against (GDP, development, techs...) when it began.</summary>
    public double ProjectBase { get; set; }
    /// <summary>Months in a row the stability goal has been met.</summary>
    public int ProjectMonths { get; set; }

    // The Automated tier's path (AutomatedPaths).
    /// <summary>The chosen path's id ("" = none).</summary>
    public string Path { get; set; } = "";
    /// <summary>Whether a path was ever chosen: every later choice needs a transition.</summary>
    public bool PathTaken { get; set; }
    /// <summary>Whether the path's effects count now. Saved, so a load mid-month matches the running game.</summary>
    public bool PathActive { get; set; }
    /// <summary>Months since the path was chosen, months of transition left, and months in a row its needs were missed.</summary>
    public int PathMonths { get; set; }
    public int PathTransition { get; set; }
    public int PathMissed { get; set; }
}

// ---------------------------------------------------------------- rules

public static class NationalIdeas
{
    public static int Tiers => 3;

    public static int Gained(NationState n) => Math.Max(0, n.Tech.KnownCount - n.Ideas.StartTechs);

    /// <summary>Reform tiers open to the nation now.</summary>
    public static int Unlocked(IdeasCatalog cat, NationState n)
    {
        int g = Gained(n), k = 0;
        for (int i = 0; i < cat.ReformTechs.Count; i++) if (g >= cat.ReformTechs[i]) k = i + 1;
        return Math.Clamp(Math.Max(k, n.Ideas.CarriedSlots), 0, Tiers);
    }

    /// <summary>Adds the nation's idea effects to its modifiers: heritage, legacy heritage at reduced strength, adopted reforms and a finished project.</summary>
    public static void AddEffects(IdeasCatalog cat, NationState n, TechModifiers m)
    {
        var ni = n.Ideas;
        if (cat.Set(ni.Set) is not { } set) return;
        foreach (var e in set.Heritage.Effects) m.Add(e);
        if (ni.Legacy.Length > 0 && cat.Set(ni.Legacy) is { } legacy)
            foreach (var e in legacy.Heritage.Effects) m.Add(e, cat.LegacyScale);
        for (int t = 0; t < Tiers && t < ni.Reforms.Length; t++)
            if (ni.Reforms[t] is int o and >= 0 && o < set.Reforms[t].Length)
                foreach (var e in cat.Reforms[set.Reforms[t][o]].Effects) m.Add(e);
        if (ni.ProjectDone) foreach (var e in set.Project.Effects) m.Add(e);
    }

    /// <summary>1999 economic profile: what the economy leans on most, relative to the world.</summary>
    public static string Profile(NationState n)
    {
        var e = n.Economy;
        double gdp = Math.Max(1e-9, e.Gdp);
        double res = e.Resources / gdp, agr = e.Agriculture / gdp, man = e.Manufacturing / gdp;
        if (res >= 0.15) return "resources";
        if (agr >= 0.2) return "agrarian";
        if (man >= 0.22) return "industry";
        return "services";
    }

    /// <summary>Gives every 1999 nation its set. Runs after the technology setup, so heritages count from day one.</summary>
    public static void Initialize(Simulation sim)
    {
        var cat = IdeasCatalog.For(sim.Content);
        foreach (var n in sim.State.Nations)
        {
            if (n.StartCountry <= 0) continue;
            var c = sim.Map.Country(n.StartCountry);
            var set = cat.ForCountry(c.RealRef, c.Subregion, Profile(n));
            Begin(sim, n, set?.Id ?? "");
        }
    }

    /// <summary>A seceding nation draws its region's template by its own profile, frozen at independence.</summary>
    public static void OnSecession(Simulation sim, NationState parent, NationState n)
    {
        var cat = IdeasCatalog.For(sim.Content);
        n.Ideas = new NationIdeas();
        string subregion = parent.StartCountry > 0 ? sim.Map.Country(parent.StartCountry).Subregion : "";
        var set = cat.ForCountry("", subregion, Profile(n));
        if (set is null && cat.Set(parent.Ideas.Set) is { Region.Length: > 0 } ps) set = cat.Set($"t_{ps.Region}_{Profile(n)}");
        Begin(sim, n, set?.Id ?? "");
    }

    private static void Begin(Simulation sim, NationState n, string set)
    {
        n.Ideas.Set = set;
        n.Ideas.StartTechs = n.Tech.KnownCount;
        Refresh(sim, n);
    }

    /// <summary>
    /// Forming a nation: the new nation takes its own set. The founder's heritage is kept at reduced strength as a legacy, and
    /// reform tiers the founder had adopted carry over as unlocked slots, to fill from the new set. The old project retires.
    /// </summary>
    public static void OnFormation(Simulation sim, NationState n, string formation)
    {
        var cat = IdeasCatalog.For(sim.Content);
        if (cat.ForFormation(formation) is not { } set || set.Id == n.Ideas.Set) return;
        var old = n.Ideas;
        int carried = old.Reforms.Count(r => r >= 0);
        n.Ideas = new NationIdeas
        {
            Set = set.Id,
            Legacy = old.Set,
            StartTechs = n.Tech.KnownCount,
            CarriedSlots = carried,
            Path = old.Path, PathTaken = old.PathTaken, PathActive = old.PathActive,
            PathMonths = old.PathMonths, PathTransition = old.PathTransition, PathMissed = old.PathMissed,
        };
        if (!sim.State.IsHuman(n.Id)) AiChoose(sim, n);
        Refresh(sim, n);
    }

    public static string? ChooseProblem(Simulation sim, int nation, int tier, int option)
    {
        var s = sim.State;
        if (nation <= 0 || nation > s.Nations.Count || !s.Nation(nation).Exists) return "No such nation.";
        var n = s.Nation(nation);
        var cat = IdeasCatalog.For(sim.Content);
        if (cat.Set(n.Ideas.Set) is null) return "No national ideas.";
        if (tier < 0 || tier >= Tiers || option < 0 || option > 1) return "No such reform.";
        if (n.Ideas.Reforms[tier] >= 0) return "Already decided: reforms are permanent.";
        if (tier >= Unlocked(cat, n)) return $"Unlocks after {cat.ReformTechs[tier]} technologies gained this campaign.";
        if (tier > 0 && n.Ideas.Reforms[tier - 1] < 0) return "Decide the earlier reform first.";
        return null;
    }

    public static void Choose(Simulation sim, NationState n, int tier, int option)
    {
        n.Ideas.Reforms[tier] = option;
        NationalDrive.Act(sim, n.Id, p => p.DecisionReform);
        if (n.Ideas.Reforms.All(r => r >= 0) && !n.Ideas.ProjectStarted) StartProject(sim, n);
        Refresh(sim, n);
    }

    private static void StartProject(Simulation sim, NationState n)
    {
        var cat = IdeasCatalog.For(sim.Content);
        if (cat.Set(n.Ideas.Set) is not { } set) return;
        n.Ideas.ProjectStarted = true;
        n.Ideas.ProjectBase = Measure(sim, n, set.Project.Goal);
        n.Ideas.ProjectMonths = 0;
    }

    internal static void Refresh(Simulation sim, NationState n)
    {
        TechModel.Recompute(TechCatalog.For(sim.Content), Trade.GoodsCatalog.For(sim.Content).Count, sim.State, n);
        sim.State.EconomyRevision++;
    }

    /// <summary>The figure a project goal tracks.</summary>
    public static double Measure(Simulation sim, NationState n, string goal) => goal switch
    {
        "gdp" => n.Economy.Gdp,
        "gdp_per_capita" => n.Economy.GdpPerCapita,
        "development" => n.Economy.AverageDevelopment,
        "research" => n.Tech.KnownCount,
        "transition" => TechModel.Transition(n.Tech),
        "debt" => n.Economy.Gdp > 0 ? n.Economy.Debt / n.Economy.Gdp : 0,
        "military" => sim.State.Military.Armies.Where(a => a.Owner == n.Id).Sum(a => Military.MilitaryModel.ArmyPower(sim, a)),
        "stability_years" => n.Economy.Stability,
        _ => 0,
    };

    /// <summary>Progress toward the project goal, 0..1.</summary>
    public static double Progress(Simulation sim, NationState n, ProjectDef p)
    {
        var ni = n.Ideas;
        if (ni.ProjectDone) return 1;
        if (!ni.ProjectStarted) return 0;
        double now = Measure(sim, n, p.Goal), b = ni.ProjectBase;
        double v = p.Goal switch
        {
            "gdp" or "gdp_per_capita" or "military" => b > 0 ? (now / b - 1) / Math.Max(1e-9, p.Amount - 1) : 0,
            "development" => (now - b) / p.Amount,
            "research" => (now - b) / p.Amount,
            "transition" => now / p.Amount,
            "debt" => now <= p.Amount ? 1 : b > p.Amount ? (b - now) / (b - p.Amount) : 0,
            "stability_years" => ni.ProjectMonths / (12 * p.Amount),
            _ => 0,
        };
        return Math.Clamp(v, 0, 1);
    }

    public static string GoalText(ProjectDef p) => p.Goal switch
    {
        "gdp" => $"Grow GDP by {Pct(p.Amount - 1)}",
        "gdp_per_capita" => $"Raise income per person by {Pct(p.Amount - 1)}",
        "development" => $"Raise average development by {Pct(p.Amount)}",
        "research" => $"Gain {p.Amount:0} more technologies",
        "transition" => $"Reach {Pct(p.Amount)} of the energy transition",
        "debt" => $"Bring debt below {Pct(p.Amount)} of GDP",
        "military" => $"Grow army power by {Pct(p.Amount - 1)}",
        "stability_years" => $"Stay stable for {p.Amount:0} years in a row",
        _ => p.Goal,
    };

    private static string Pct(double v) => (v * 100).ToString("0", CultureInfo.InvariantCulture) + "%";

    /// <summary>Monthly: AI nations adopt unlocked reforms; projects advance and complete.</summary>
    public static void Monthly(Simulation sim)
    {
        var s = sim.State;
        var cat = IdeasCatalog.For(sim.Content);
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            AutomatedPaths.Monthly(sim, n);
            if (cat.Set(n.Ideas.Set) is not { } set) continue;
            var ni = n.Ideas;
            if (!s.IsHuman(n.Id) && ni.Reforms.Any(r => r < 0)) AiChoose(sim, n);
            if (!ni.ProjectStarted || ni.ProjectDone) continue;
            if (set.Project.Goal == "stability_years") ni.ProjectMonths = n.Economy.Stability >= cat.StableLevel ? ni.ProjectMonths + 1 : 0;
            if (Progress(sim, n, set.Project) >= 1)
            {
                ni.ProjectDone = true;
                ni.ProjectDoneDay = s.Clock.Date.DayNumber;
                Refresh(sim, n);
            }
        }
    }

    /// <summary>
    /// The AI adopts each unlocked reform in turn, scoring the options against measurable needs: weak stability, war or threat,
    /// power shortages, poor health, and otherwise plain output and research.
    /// </summary>
    public static void AiChoose(Simulation sim, NationState n)
    {
        var cat = IdeasCatalog.For(sim.Content);
        if (cat.Set(n.Ideas.Set) is not { } set) return;
        var tech = TechCatalog.For(sim.Content);
        bool changed = false;
        for (int t = 0; t < Tiers; t++)
        {
            if (n.Ideas.Reforms[t] >= 0) continue;
            if (ChooseProblem(sim, n.Id, t, 0) is not null) break;
            double a = Score(sim, cat, tech, n, cat.Reforms[set.Reforms[t][0]]), b = Score(sim, cat, tech, n, cat.Reforms[set.Reforms[t][1]]);
            n.Ideas.Reforms[t] = b > a ? 1 : 0;
            changed = true;
            NationalDrive.Act(sim, n.Id, p => p.DecisionReform);
        }
        if (!changed) return;
        if (n.Ideas.Reforms.All(r => r >= 0) && !n.Ideas.ProjectStarted) StartProject(sim, n);
        Refresh(sim, n);
    }

    private static double Score(Simulation sim, IdeasCatalog cat, TechCatalog tech, NationState n, ReformDef r)
    {
        var e = n.Economy;
        var s = sim.State;
        bool threatened = Military.MilitaryModel.AtWar(s, n.Id);
        if (!threatened && n.Rivals.Count > 0)
        {
            double Power(int id) => s.Military.Armies.Where(a => a.Owner == id).Sum(a => Military.MilitaryModel.ArmyPower(sim, a));
            double mine = Power(n.Id);
            threatened = n.Rivals.Any(r => r <= s.Nations.Count && s.Nation(r).Exists && Power(r) > 1.5 * mine);
        }
        bool shortage = n.Energy.Shortfall > 0.02;
        double w = cat.AiNeedWeight;
        double score = 0;
        double gdp = Math.Max(1e-9, e.Gdp);
        foreach (var x in r.Effects)
        {
            double v = x.Value;
            score += x.Kind switch
            {
                EffectKind.Output => v * (1 + (x.Index switch { 0 => e.Agriculture, 1 => e.Manufacturing, 2 => e.Services, _ => e.TechSector }) / gdp * 4),
                EffectKind.Research => v * 1.2,
                EffectKind.Extraction => v * (0.3 + 3 * e.Resources / gdp),
                EffectKind.Stability => v * (e.Stability < 0 ? w * 2 : 1),
                EffectKind.TaxEfficiency => v * 3,
                EffectKind.Mortality => v * (e.Modernization < 0.5 ? w : 0.5),
                EffectKind.Military => v * (threatened ? w * 0.5 : 0.1),
                EffectKind.PowerDemand => -v * (shortage ? w : 0.5),
                EffectKind.PlantCost or EffectKind.GridFlex or EffectKind.Transmission => v * (shortage ? 0.3 * w : 0.1),
                EffectKind.Transition => v * 0.5,
                EffectKind.Efficiency => v * 0.2,
                _ => 0,
            };
        }
        return score;
    }
}

// ---------------------------------------------------------------- system, commands, presentation

public sealed class IdeasSystem : ISimSystem, IPresentationSource
{
    public string Name => "ideas";

    public void Initialize(Simulation sim)
    {
        // Saves from before national ideas: give everyone their set now.
        // (A new game runs this before the technology setup, with no techs yet: NewGame gives the sets itself afterwards.)
        var s = sim.State;
        if (s.Nations.Count > 0 && s.Nations.All(n => n.Ideas.Set.Length == 0) && s.Nations.Any(n => n.Tech.Known.Length > 0)) NationalIdeas.Initialize(sim);
        NationalDrive.Initialize(sim); // saves from before drive
    }

    public void OnMonth(Simulation sim)
    {
        NationalIdeas.Monthly(sim);
        Ambitions.Monthly(sim);
        Focuses.Monthly(sim);
        NationalDrive.Monthly(sim);
        FirstYear.Monthly(sim);
    }

    public void OnDay(Simulation sim) => FirstYear.Daily(sim);

    public IEnumerable<OutlinerSection> Outliner(PresentationContext ctx)
    {
        if (ctx.Nation > 0 && ctx.Sim.State.Nation(ctx.Nation) is { FirstYear.On: true } me)
            yield return new OutlinerSection("first_year", "First year",
                FirstYear.Tasks(ctx.Sim, me).Select(t => new OutlinerEntry(t.Title, t.Done ? "done" : "to do")).ToImmutableArray());
        if (ctx.Nation <= 0 || PlayerAmbitions.Build(ctx.Sim, ctx.Nation) is not { Current: { } c }) yield break;
        yield return new OutlinerSection("ambition", "Ambition",
            [new OutlinerEntry($"{(c.Progress * 100).ToString("0", CultureInfo.InvariantCulture)}%", $"{c.Line.Name}, {AutomatedPaths.Years(c.MonthsLeft)} left")]);
    }

    public IEnumerable<Alert> Alerts(PresentationContext ctx)
    {
        var s = ctx.Sim.State;
        if (ctx.Nation <= 0) yield break;
        var cat = IdeasCatalog.For(ctx.Sim.Content);
        var n = s.Nation(ctx.Nation);
        foreach (var a in AutomatedPaths.Alerts(ctx.Sim, n)) yield return a;
        foreach (var a in Ambitions.Alerts(ctx.Sim, n)) yield return a;
        foreach (var a in Focuses.Alerts(ctx.Sim, n)) yield return a;
        if (cat.Set(n.Ideas.Set) is not { } set) yield break;
        int open = NationalIdeas.Unlocked(cat, n);
        for (int t = 0; t < open; t++)
            if (n.Ideas.Reforms[t] < 0)
            {
                yield return new Alert($"ideas_reform_{t}", AlertSeverity.Opportunity, "A national reform is ready",
                    $"{set.Name}: choose between {cat.Reforms[set.Reforms[t][0]].Name} and {cat.Reforms[set.Reforms[t][1]].Name} in Politics (I), Ideas tab. The choice is permanent.",
                    TargetNation: ctx.Nation);
                break;
            }
        if (n.Ideas.ProjectDone && s.Clock.Date.DayNumber - n.Ideas.ProjectDoneDay <= 60)
            yield return new Alert("ideas_project_done", AlertSeverity.Info, $"National project complete: {set.Project.Name}", "Its benefit is now permanent.", TargetNation: ctx.Nation);
    }
}

[CommandType("ideas.choose_reform")]
public sealed class ChooseReformCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Tier { get; set; }
    public int Option { get; set; }
    public string? Validate(Simulation sim) => NationalIdeas.ChooseProblem(sim, Nation, Tier, Option);
    public void Apply(Simulation sim) => NationalIdeas.Choose(sim, sim.State.Nation(Nation), Tier, Option);
}

/// <summary>An idea for the UI: name, effects as text, and its state.</summary>
public sealed record IdeaLine(string Name, string Effects, bool Active);
public sealed record ReformTierView(int Tier, int UnlockTechs, bool Unlocked, int Chosen, ImmutableArray<IdeaLine> Options, string? Problem);

/// <summary>The player's national ideas.</summary>
public sealed record PlayerIdeas(string SetName, IdeaLine Heritage, IdeaLine? Legacy, ImmutableArray<ReformTierView> Tiers, int Gained,
    string ProjectName, string ProjectGoal, IdeaLine ProjectReward, bool ProjectStarted, bool ProjectDone, double ProjectProgress, PlayerPaths Paths)
{
    public static PlayerIdeas? Build(Simulation sim, int nation)
    {
        var s = sim.State;
        if (nation <= 0 || nation > s.Nations.Count) return null;
        var n = s.Nation(nation);
        var cat = IdeasCatalog.For(sim.Content);
        if (cat.Set(n.Ideas.Set) is not { } set) return null;
        string Adj(string text) => text.Replace("{adj}", n.Adjective, StringComparison.Ordinal);
        int open = NationalIdeas.Unlocked(cat, n);
        var tiers = Enumerable.Range(0, NationalIdeas.Tiers).Select(t => new ReformTierView(t, cat.ReformTechs[t], t < open, n.Ideas.Reforms[t],
            set.Reforms[t].Select((r, i) => new IdeaLine(cat.Reforms[r].Name, Describe(sim, cat.Reforms[r].Effects), n.Ideas.Reforms[t] == i)).ToImmutableArray(),
            NationalIdeas.ChooseProblem(sim, nation, t, 0))).ToImmutableArray();
        IdeaLine? legacy = n.Ideas.Legacy.Length > 0 && cat.Set(n.Ideas.Legacy) is { } l
            ? new IdeaLine(Adj(l.Heritage.Name) + " (legacy)", Describe(sim, l.Heritage.Effects, cat.LegacyScale), true) : null;
        return new PlayerIdeas(Adj(set.Name), new IdeaLine(Adj(set.Heritage.Name), Describe(sim, set.Heritage.Effects), true), legacy, tiers,
            NationalIdeas.Gained(n), set.Project.Name, NationalIdeas.GoalText(set.Project),
            new IdeaLine(set.Project.Name, Describe(sim, set.Project.Effects), n.Ideas.ProjectDone),
            n.Ideas.ProjectStarted, n.Ideas.ProjectDone, NationalIdeas.Progress(sim, n, set.Project), PlayerPaths.Build(sim, n));
    }

    /// <summary>Effects in words, e.g. "+3% manufacturing output, +5% research".</summary>
    public static string Describe(Simulation sim, IEnumerable<TechEffect> effects, double scale = 1)
    {
        var tech = TechCatalog.For(sim.Content);
        var goods = Trade.GoodsCatalog.For(sim.Content);
        string P(double v) => (v * scale * 100).ToString("+0.#;-0.#", CultureInfo.InvariantCulture) + "%";
        return string.Join(", ", effects.Select(e => e.Kind switch
        {
            EffectKind.Output => $"{P(e.Value)} {TechCatalog.Sectors[e.Index]} output",
            EffectKind.Research => $"{P(e.Value)} research",
            EffectKind.Extraction => $"{P(e.Value)} resource extraction",
            EffectKind.Transition => $"{P(e.Value)} energy transition",
            EffectKind.Efficiency => $"{P(e.Value)} less {goods.Goods[e.Index].Name.ToLowerInvariant()} needed",
            EffectKind.Mortality => $"{P(e.Value)} lower mortality",
            EffectKind.Stability => $"+{(e.Value * scale).ToString("0.###", CultureInfo.InvariantCulture)} stability",
            EffectKind.TaxEfficiency => $"{P(e.Value)} tax efficiency",
            EffectKind.Military => $"{P(e.Value)} military {tech.MilitaryKinds[e.Index].Replace('_', ' ')}",
            EffectKind.PowerDemand => e.Value < 0 ? $"{P(-e.Value).Replace("+", "")} less power demand" : $"{P(e.Value)} power demand",
            EffectKind.GridFlex => $"{P(e.Value)} grid flexibility",
            EffectKind.Transmission => $"{P(e.Value)} cheaper transmission",
            EffectKind.PlantCost => $"{P(e.Value).Replace("+", "")} cheaper {tech.PlantIds[e.Index].Replace('_', ' ')} plants",
            _ => e.Key,
        }));
    }
}
