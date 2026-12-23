using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Meridian.Sim.Commands;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Ideas;

/// <summary>What a nation must meet to take and keep a path. Resources and research are shares of GDP; null = no such need.</summary>
public sealed record PathNeeds(double? Resources = null, double? Research = null, double? Stability = null, double? MaxDebt = null);

/// <summary>
/// One path of the Automated tier (content/automated_paths.json). Effects are typed multipliers rather than technology effects,
/// because technology bonuses add up to large late-game sums that would swallow another +20%.
/// </summary>
public sealed record AutomatedPathDef(string Id, string Name, string Description, PathNeeds Needs, double[] Output,
    bool EndsOnDefault = false, double Research = 1, double Extraction = 1, double Royalty = 1, double Borrowing = 0, double TaxEfficiency = 0,
    double RecessionDrag = 0, double RecessionStability = 1, double PowerDemand = 0, double JobUnrest = 1,
    double MachineCapacity = 0, double Stability = 0, double SocialNeed = 0, double Migration = 1)
{
    /// <summary>No path: changes nothing.</summary>
    public static readonly AutomatedPathDef None = new("", "", "", new PathNeeds(), [1, 1, 1, 1]);
}

public sealed class AutomatedPathCatalog
{
    public IReadOnlyList<AutomatedPathDef> Paths { get; }
    /// <summary>Months a path must be held before a switch, months without a bonus after one, and months a missed need is tolerated.</summary>
    public int SwitchMonths { get; }
    public int TransitionMonths { get; }
    public int WarningMonths { get; }
    /// <summary>How much better another path must score before the AI switches.</summary>
    public double AiSwitchMargin { get; }
    /// <summary>How strongly the AI's standing personality (thrift, science, generosity) sways its choice.</summary>
    public double AiPersonality { get; }

    /// <summary>What meeting a path's needs adds to its score: a path few can take is worth more to those who can.</summary>
    public double AiNeedsMet { get; }

    private static readonly WeakCache<ContentDatabase, AutomatedPathCatalog> Cache = new();
    public static AutomatedPathCatalog For(ContentDatabase content) => Cache.Get(content, c => new AutomatedPathCatalog(c));

    private sealed record FileJson(AutomatedPathDef[] Paths);

    private AutomatedPathCatalog(ContentDatabase content)
    {
        var d = content.Defines;
        SwitchMonths = 12 * d.GetInt("ideas.path_switch_years");
        TransitionMonths = 12 * d.GetInt("ideas.path_transition_years");
        WarningMonths = 12 * d.GetInt("ideas.path_warning_years");
        AiSwitchMargin = d.GetDouble("ideas.path_ai_switch_margin");
        AiNeedsMet = d.GetDouble("ideas.path_ai_needs_met");
        AiPersonality = d.GetDouble("ideas.path_ai_personality");
        Paths = content.Documents.TryGetValue("automated_paths.json", out var doc)
            ? doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Paths : [];
        if (Paths.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != Paths.Count)
            throw new ContentValidationException([new ContentError("automated_paths.json", "paths", "Duplicate path id.")]);
    }

    public AutomatedPathDef? Get(string id) => Paths.FirstOrDefault(p => p.Id == id);
}

/// <summary>
/// The choice a nation makes at the Automated tier. Without one it gets no bonus. A nation may switch after 20 years, at the price of
/// a five-year transition, and loses a path whose needs it misses for two years running.
/// </summary>
public static class AutomatedPaths
{
    private const int AutomatedTier = 4;

    public static bool Reached(NationEconomy e) => e.Tier >= AutomatedTier && e.Automation;

    /// <summary>The path whose effects count now (none while in transition or below the tier).</summary>
    public static AutomatedPathDef Active(AutomatedPathCatalog cat, NationState n)
        => n.Ideas.PathActive && cat.Get(n.Ideas.Path) is { } p ? p : AutomatedPathDef.None;

    /// <summary>The first need the nation misses, in words, or null.</summary>
    public static string? MissedNeed(AutomatedPathDef p, NationEconomy e)
    {
        if (p.Needs.Resources is { } r && e.Resources < r * e.Gdp) return $"Needs resources worth {Pct(r)} of GDP (now {Pct(e.Resources / Math.Max(1e-9, e.Gdp))}).";
        if (p.Needs.Research is { } k && e.Research < k - 1e-9) return $"Needs a research budget of {Pct(k)} of GDP (now {Pct(e.Research)}).";
        if (p.Needs.Stability is { } s && e.Stability < s) return $"Needs stability of {s:+0.0;-0.0} (now {e.Stability:+0.0;-0.0;0}).";
        if (p.Needs.MaxDebt is { } m && e.DebtRatio > m) return $"Needs debt below {Pct(m)} of GDP (now {Pct(e.DebtRatio)}).";
        if (p.EndsOnDefault && e.DefaultMonthsLeft > 0) return "Not possible while in default.";
        return null;
    }

    public static string? ChooseProblem(Simulation sim, int nation, string path)
    {
        var s = sim.State;
        if (nation <= 0 || nation > s.Nations.Count || !s.Nation(nation).Exists) return "No such nation.";
        var n = s.Nation(nation);
        var cat = AutomatedPathCatalog.For(sim.Content);
        if (cat.Get(path) is not { } p) return "No such path.";
        if (!Reached(n.Economy)) return "Opens at the Automated tier.";
        if (n.Ideas.Path == path) return "Already our path.";
        if (n.Ideas.Path.Length > 0 && n.Ideas.PathMonths < cat.SwitchMonths)
            return $"We can change path in {Years(cat.SwitchMonths - n.Ideas.PathMonths)}.";
        return MissedNeed(p, n.Economy);
    }

    public static void Choose(Simulation sim, NationState n, string path)
    {
        var ni = n.Ideas;
        // The first path works at once. Any later one has to rebuild the economy around it first.
        ni.PathTransition = ni.PathTaken ? AutomatedPathCatalog.For(sim.Content).TransitionMonths : 0;
        ni.PathTaken = true;
        ni.Path = path;
        ni.PathMonths = 0;
        ni.PathMissed = 0;
        ni.PathActive = ni.PathTransition == 0;
        NationalIdeas.Refresh(sim, n);
    }

    private static void Lose(Simulation sim, NationState n, AutomatedPathDef p, string why)
    {
        var ni = n.Ideas;
        ni.Path = "";
        ni.PathActive = false;
        ni.PathMonths = ni.PathMissed = ni.PathTransition = 0;
        Cabinet.CabinetSystem.Log(sim, n.Id, "Economy", $"{p.Name} lost", why + " Choose a new path in Politics (I), Path tab.");
        NationalIdeas.Refresh(sim, n);
    }

    public static void Monthly(Simulation sim, NationState n)
    {
        var cat = AutomatedPathCatalog.For(sim.Content);
        var ni = n.Ideas;
        var e = n.Economy;
        bool human = sim.State.IsHuman(n.Id);
        if (cat.Get(ni.Path) is { } p)
        {
            ni.PathMonths++;
            if (ni.PathTransition > 0) ni.PathTransition--;
            string? missed = Reached(e) ? MissedNeed(p, e) : null;
            ni.PathMissed = missed is null ? 0 : ni.PathMissed + 1;
            if (p.EndsOnDefault && e.DefaultMonthsLeft > 0) Lose(sim, n, p, "A default ended our standing with lenders.");
            else if (ni.PathMissed >= cat.WarningMonths) Lose(sim, n, p, missed!);
            else
            {
                bool active = ni.PathTransition == 0 && Reached(e);
                if (active != ni.PathActive)
                {
                    ni.PathActive = active;
                    NationalIdeas.Refresh(sim, n);
                }
            }
        }
        if (!human && Reached(e)) AiChoose(sim, cat, n);
    }

    /// <summary>The AI takes the best-fitting path it qualifies for, and later switches only for a clearly better one.</summary>
    public static void AiChoose(Simulation sim, AutomatedPathCatalog cat, NationState n)
    {
        var ni = n.Ideas;
        if (ni.Path.Length > 0 && ni.PathMonths < cat.SwitchMonths) return;
        AutomatedPathDef? best = null;
        double top = cat.Get(ni.Path) is { } now ? Score(cat, now, n.Economy) + cat.AiSwitchMargin : double.NegativeInfinity;
        foreach (var p in cat.Paths)
        {
            if (ChooseProblem(sim, n.Id, p.Id) is not null) continue;
            double score = Score(cat, p, n.Economy);
            if (score > top) (best, top) = (p, score);
        }
        if (best is null) return;
        Choose(sim, n, best.Id);
        sim.Ai.Record(n.Id, "Path", best.Name, best.Description, new Utility(top));
    }

    /// <summary>
    /// How well a path suits a nation, around 1: the margin by which it beats the path's needs, how much the path would soothe or add
    /// to its problems, and the leaning rolled for the nation at the start of the game.
    /// </summary>
    public static double Score(AutomatedPathCatalog cat, AutomatedPathDef p, NationEconomy e)
    {
        double score = 1, needs = 0, margin = 0;
        double gdp = Math.Max(1e-9, e.Gdp);
        void Margin(double v) { needs++; margin += Math.Clamp(v, -1, 1); }
        if (p.Needs.Resources is { } r && r > 0) Margin((e.Resources / gdp / r - 1) / 2);
        if (p.Needs.Research is { } k && k > 0) Margin(4 * (e.Research / k - 1));
        if (p.Needs.Stability is { } s) Margin((e.Stability - s) / 2);
        if (p.Needs.MaxDebt is { } m) Margin(1 - e.DebtRatio / m);
        if (needs > 0) score += cat.AiNeedsMet + margin / needs;
        score += p.Stability * Math.Max(0, 1 - e.Stability);
        score += p.MachineCapacity * (e.Population > 0 ? e.Old / e.Population : 0);
        return score + cat.AiPersonality * Leaning(p, e);
    }

    /// <summary>How far the nation's standing character (science, thrift, generosity) draws it to a path; 0 = indifferent.</summary>
    private static double Leaning(AutomatedPathDef p, NationEconomy e)
        => (p.Needs.Research is not null ? e.AiResearch - 1 : 0) + (p.Needs.MaxDebt is not null ? e.AiThrift - 1 : 0)
            + (p.SocialNeed > 0 ? 2 * (e.AiSocial - 1) : 0);

    /// <summary>
    /// The research budget an AI holds for its path. One that has the path keeps it up through a debt crisis; only a default breaks it.
    /// One drawn to science above all prepares from the tier before, and again when it is free to switch, but not in a crisis.
    /// </summary>
    public static double AiResearchFloor(Simulation sim, NationState n, bool crisis)
    {
        var e = n.Economy;
        if (e.DefaultMonthsLeft > 0) return 0;
        var cat = AutomatedPathCatalog.For(sim.Content);
        if (cat.Get(n.Ideas.Path) is { } held && (held.Needs.Research is not null || n.Ideas.PathMonths < cat.SwitchMonths)) return held.Needs.Research ?? 0;
        if (crisis || e.Tier < AutomatedTier - 1) return 0;
        var drawn = cat.Paths.MaxBy(p => Leaning(p, e));
        return drawn is not null && Leaning(drawn, e) > 0 ? drawn.Needs.Research ?? 0 : 0;
    }

    /// <summary>The tier's name with the path, e.g. "Automated: Finance hub".</summary>
    public static string TierName(EconomyParams p, NationState n, ContentDatabase content)
    {
        string tier = p.TierNames[n.Economy.Tier];
        return Reached(n.Economy) && AutomatedPathCatalog.For(content).Get(n.Ideas.Path) is { } path ? $"{tier}: {path.Name}" : tier;
    }

    public static string Gains(AutomatedPathDef p) => Lines(p, gains: true);
    public static string Costs(AutomatedPathDef p)
    {
        string costs = Lines(p, gains: false);
        return p.EndsOnDefault ? costs + ", lost on default" : costs;
    }

    private static string Lines(AutomatedPathDef p, bool gains)
    {
        var list = new List<string>();
        void Mult(double v, string label, bool higherIsBetter = true)
        {
            if (v != 1 && v > 1 == higherIsBetter == gains) list.Add($"{(v - 1) * 100:+0.#;-0.#}% {label}");
        }
        void Add(double v, string text, bool higherIsBetter = true)
        {
            if (v != 0 && v > 0 == higherIsBetter == gains) list.Add(text);
        }
        for (int i = 0; i < p.Output.Length; i++) Mult(p.Output[i], TechCatalog.Sectors[i] + " output");
        Mult(p.Research, "research");
        Mult(p.Extraction, "mine potential");
        Mult(p.Royalty, "resource revenue");
        Add(p.Borrowing, string.Create(CultureInfo.InvariantCulture, $"{p.Borrowing * 100:+0.##;-0.##} points on new borrowing"), false);
        Add(p.TaxEfficiency, string.Create(CultureInfo.InvariantCulture, $"{p.TaxEfficiency * 100:+0.#;-0.#}% tax collection"));
        Add(p.MachineCapacity, string.Create(CultureInfo.InvariantCulture, $"{p.MachineCapacity * 100:0}% more of retired workers' output replaced"));
        Add(p.Stability, string.Create(CultureInfo.InvariantCulture, $"{p.Stability:+0.0#;-0.0#} stability"));
        Mult(p.Migration, "pull on migrants");
        Add(p.SocialNeed, string.Create(CultureInfo.InvariantCulture, $"{p.SocialNeed * 100:0.#}% of GDP more social needs"), false);
        Add(p.PowerDemand, string.Create(CultureInfo.InvariantCulture, $"{p.PowerDemand * 100:+0.#}% power demand"), false);
        Mult(p.JobUnrest, "unrest from lost jobs", false);
        Add(p.RecessionDrag, string.Create(CultureInfo.InvariantCulture, $"recessions cost {p.RecessionDrag * 100:0.#}% more output"), false);
        Mult(p.RecessionStability, "unrest in recessions", false);
        return string.Join(", ", list);
    }

    public static string NeedsText(AutomatedPathDef p)
    {
        var list = new List<string>();
        if (p.Needs.Resources is { } r) list.Add($"resources {Pct(r)} of GDP");
        if (p.Needs.Research is { } k) list.Add($"research budget {Pct(k)} of GDP");
        if (p.Needs.Stability is { } s) list.Add(string.Create(CultureInfo.InvariantCulture, $"stability {s:+0.#;-0.#}"));
        if (p.Needs.MaxDebt is { } m) list.Add($"debt below {Pct(m)}");
        return list.Count == 0 ? "none" : string.Join(", ", list);
    }

    private static string Pct(double v) => (v * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%";
    internal static string Years(int months) => months >= 12 ? $"{(months + 11) / 12} year{(months > 12 ? "s" : "")}" : $"{months} month{(months == 1 ? "" : "s")}";

    public static IEnumerable<Alert> Alerts(Simulation sim, NationState n)
    {
        var cat = AutomatedPathCatalog.For(sim.Content);
        if (!Reached(n.Economy)) yield break;
        if (cat.Get(n.Ideas.Path) is not { } p)
            yield return new Alert("ideas_path", AlertSeverity.Opportunity, "Choose our Automated path",
                "Until we choose a path in Politics (I), Path tab, we get no bonus from the Automated tier's paths.", TargetNation: n.Id);
        else if (n.Ideas.PathMissed > 0 && MissedNeed(p, n.Economy) is { } why)
            yield return new Alert("ideas_path_risk", AlertSeverity.Warning, $"{p.Name} at risk",
                $"{why} We lose the path in {Years(Math.Max(1, cat.WarningMonths - n.Ideas.PathMissed))} unless this is met.", TargetNation: n.Id);
    }
}

[CommandType("ideas.choose_path")]
public sealed class ChoosePathCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Path { get; set; } = "";
    public string? Validate(Simulation sim) => AutomatedPaths.ChooseProblem(sim, Nation, Path);
    public void Apply(Simulation sim) => AutomatedPaths.Choose(sim, sim.State.Nation(Nation), Path);
}

/// <summary>A path for the UI.</summary>
public sealed record PathLine(string Id, string Name, string Description, string Gains, string Costs, string Needs, bool Chosen, string? Problem);

/// <summary>The player's Automated paths: whether the choice is open and where the chosen path stands.</summary>
public sealed record PlayerPaths(bool Reached, string Status, ImmutableArray<PathLine> Paths)
{
    public static PlayerPaths Build(Simulation sim, NationState n)
    {
        var cat = AutomatedPathCatalog.For(sim.Content);
        var ni = n.Ideas;
        bool reached = AutomatedPaths.Reached(n.Economy);
        string status = !reached ? "Opens at the Automated tier."
            : cat.Get(ni.Path) is not { } p ? "Choose a path. Until then we get no bonus. The choice can change after " + AutomatedPaths.Years(cat.SwitchMonths) + "."
            : ni.PathTransition > 0 ? $"{p.Name}: takes effect in {AutomatedPaths.Years(ni.PathTransition)}."
            : ni.PathMissed > 0 ? $"{p.Name}: AT RISK. {AutomatedPaths.MissedNeed(p, n.Economy)} Lost in {AutomatedPaths.Years(Math.Max(1, cat.WarningMonths - ni.PathMissed))}."
            : ni.PathMonths < cat.SwitchMonths ? $"{p.Name}: active. We can switch in {AutomatedPaths.Years(cat.SwitchMonths - ni.PathMonths)}."
            : $"{p.Name}: active. We can switch now, with {AutomatedPaths.Years(cat.TransitionMonths)} of no bonus.";
        return new PlayerPaths(reached, status, cat.Paths.Select(x => new PathLine(x.Id, x.Name, x.Description, AutomatedPaths.Gains(x), AutomatedPaths.Costs(x),
            AutomatedPaths.NeedsText(x), ni.Path == x.Id, AutomatedPaths.ChooseProblem(sim, n.Id, x.Id))).ToImmutableArray());
    }
}
