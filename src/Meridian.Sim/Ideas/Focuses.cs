using System.Collections.Immutable;
using System.Text.Json;
using Meridian.Sim.Commands;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Politics;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Ideas;

// ---------------------------------------------------------------- content

public sealed record FocusDef(int Index, string Id, string Name, string Theme, ImmutableArray<string> Requires, ImmutableArray<string> Excludes, int Years, string Why,
    ImmutableArray<TechEffect> Effects, int Claims, double Influence, double Legitimacy, double Goodwill, bool Repeat);
public sealed record FocusBranch(string Id, string Name, ImmutableArray<FocusDef> Focuses);

/// <summary>content/focuses.json, parsed and checked once per content set.</summary>
public sealed class FocusCatalog
{
    public sealed record RulesJson(int ClaimYears, double ClaimOpinion, double ClaimResent, double ClaimDecay, double ClaimMaxShare, double ClaimPower, double GoodwillDecay,
        double Breadth, double AiAmbitionWar, double AiClaimWar);
    private sealed record Row(string Id, string Name, string[] Requires, string[]? Excludes, int Years, string Why, Dictionary<string, double>? Effects,
        int? Claims, double? Influence, double? Legitimacy, double? Goodwill, bool? Repeat);
    private sealed record BranchJson(string Id, string Name, Row[] Focuses);
    private sealed record FileJson(RulesJson Rules, BranchJson[] Branches);

    public RulesJson Rules { get; }
    public IReadOnlyList<FocusBranch> Branches { get; }
    public IReadOnlyList<FocusDef> All { get; }
    private readonly Dictionary<string, FocusDef> _byId = new(StringComparer.Ordinal);

    private static readonly WeakCache<ContentDatabase, FocusCatalog> Cache = new();
    public static FocusCatalog For(ContentDatabase content) => Cache.Get(content, c => new FocusCatalog(c));

    private FocusCatalog(ContentDatabase content)
    {
        const string file = "focuses.json";
        if (!content.Documents.TryGetValue(file, out var doc))
        {
            (Rules, Branches, All) = (new(0, 0, 0, 0, 0, 0, 0, 1, 1, 1), [], []);
            return;
        }
        var f = doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var tech = TechCatalog.For(content);
        var errors = new List<ContentError>();
        var all = new List<FocusDef>();
        var branches = new List<FocusBranch>();
        foreach (var b in f.Branches)
        {
            var list = new List<FocusDef>();
            foreach (var r in b.Focuses)
            {
                var d = new FocusDef(all.Count, r.Id, r.Name, b.Id, [.. r.Requires], [.. r.Excludes ?? []], r.Years, r.Why,
                    [.. tech.ParseEffects(r.Effects ?? new(), file, r.Id, errors)], r.Claims ?? 0, r.Influence ?? 0, r.Legitimacy ?? 0, r.Goodwill ?? 0, r.Repeat ?? false);
                // Requirements come earlier in the file, so the tree cannot loop.
                foreach (var x in d.Requires) if (!_byId.ContainsKey(x)) errors.Add(new(file, r.Id, $"'{x}' must be listed earlier."));
                if (d.Repeat && d.Effects.Length > 0) errors.Add(new(file, r.Id, "A focus that repeats cannot have lasting effects."));
                if (!_byId.TryAdd(d.Id, d)) errors.Add(new(file, r.Id, "Duplicate focus."));
                all.Add(d);
                list.Add(d);
            }
            branches.Add(new(b.Id, b.Name, [.. list]));
        }
        foreach (var d in all)
            foreach (var x in d.Excludes)
                if (!_byId.TryGetValue(x, out var o) || !o.Excludes.Contains(d.Id)) errors.Add(new(file, d.Id, $"'{x}' must exclude this focus too."));
        if (errors.Count > 0) throw new ContentValidationException(errors);
        (Rules, Branches, All) = (f.Rules, branches, all);
    }

    public FocusDef? Get(string id) => _byId.GetValueOrDefault(id);
}

// ---------------------------------------------------------------- state

/// <summary>Land another nation holds that we have publicly claimed.</summary>
public sealed class LandClaim
{
    public int Province { get; set; }
    public int UntilDay { get; set; }
}

public sealed class NationFocus
{
    /// <summary>The focus worked on now ("" = none) and the months spent on it.</summary>
    public string Current { get; set; } = "";
    public int Months { get; set; }
    /// <summary>Focuses completed, in order. A focus that repeats is listed once.</summary>
    public List<string> Done { get; set; } = new();
    public int Completed { get; set; }
    public List<LandClaim> Claims { get; set; } = new();
}

// ---------------------------------------------------------------- rules

/// <summary>The national focus tree: one long effort at a time, chosen by the player or by the AI leader's character (docs/FOCUSES.md).</summary>
public static class Focuses
{
    public static string? Problem(FocusCatalog cat, NationState n, FocusDef d)
    {
        var f = n.Focus;
        if (f.Done.Contains(d.Id) && !d.Repeat) return "Completed.";
        foreach (var x in d.Excludes) if (f.Done.Contains(x)) return $"Closed by {cat.Get(x)!.Name}.";
        var missing = d.Requires.Where(x => !f.Done.Contains(x)).Select(x => cat.Get(x)!.Name).ToList();
        return missing.Count > 0 ? $"First: {string.Join(" and ", missing)}." : null;
    }

    public static string? ChooseProblem(Simulation sim, int nation, string id)
    {
        var s = sim.State;
        if (nation <= 0 || nation > s.Nations.Count || !s.Nation(nation).Exists) return "No such nation.";
        var cat = FocusCatalog.For(sim.Content);
        if (cat.Get(id) is not { } d) return "No such focus.";
        var n = s.Nation(nation);
        if (n.Focus.Current.Length > 0) return "We already work on a focus.";
        if (Problem(cat, n, d) is { } p) return p;
        return d.Claims > 0 && Target(sim, new AmbitionWorld(sim), n) == 0 ? "No neighbour we could claim land from." : null;
    }

    public static void Choose(Simulation sim, NationState n, string id)
    {
        n.Focus.Current = id;
        n.Focus.Months = 0;
    }

    public static void AddEffects(FocusCatalog cat, NationState n, TechModifiers m)
    {
        foreach (var id in n.Focus.Done)
            if (cat.Get(id) is { } d)
                foreach (var e in d.Effects) m.Add(e);
    }

    public static void Monthly(Simulation sim)
    {
        var cat = FocusCatalog.For(sim.Content);
        if (cat.All.Count == 0) return;
        var s = sim.State;
        int today = s.Clock.Date.DayNumber;
        var w = new AmbitionWorld(sim);
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            var f = n.Focus;
            if (n.Politics.Leader.Temperament < 0) Leaders.Shape(sim, n.Politics.Leader, s.Rng); // a leader from an older save
            // Claims lapse with time, and land we took is ours.
            if (f.Claims.Count > 0) f.Claims.RemoveAll(c => c.UntilDay <= today || s.Province(c.Province).Owner == n.Id);
            if (cat.Get(f.Current) is { } d)
            {
                if (++f.Months >= 12 * d.Years) Finish(sim, w, n, d);
            }
            else if (!s.IsHuman(n.Id)) AiChoose(sim, w, n);
        }
    }

    public static void Finish(Simulation sim, AmbitionWorld w, NationState n, FocusDef d)
    {
        var cat = FocusCatalog.For(sim.Content);
        var s = sim.State;
        var f = n.Focus;
        f.Current = "";
        f.Months = 0;
        f.Completed++;
        if (!f.Done.Contains(d.Id)) f.Done.Add(d.Id);
        n.Politics.Legitimacy = Math.Clamp(n.Politics.Legitimacy + d.Legitimacy, 0, 100);
        n.Diplomacy.Influence += d.Influence;
        if (d.Goodwill > 0)
        {
            foreach (var o in w.LandNeighbours(n.Id)) DiplomacyActions.AddModifier(s, o, n.Id, "goodwill", d.Goodwill, cat.Rules.GoodwillDecay);
            DiplomacyModel.Touch(s);
        }
        string claimed = d.Claims > 0 ? Claim(sim, w, n, d.Claims) : "";
        Leaders.Fulfil(sim, n, d.Theme);
        if (d.Effects.Length > 0) NationalIdeas.Refresh(sim, n);
        if (!s.IsHuman(n.Id)) return;
        string gain = Gains(sim, d);
        Cabinet.CabinetSystem.Log(sim, n.Id, "Politics", $"Focus complete: {d.Name}",
            $"{(gain.Length > 0 ? $"Gained: {gain}. " : "")}{claimed}{(claimed.Length > 0 ? " " : "")}Choose the next one in Politics (I), Focus tab.");
    }

    // ------------------------------------------------------------ claims

    /// <summary>Whether a neighbour can be claimed from: not a friend, and not under our protection or that of deterrence.</summary>
    private static bool Claimable(Simulation sim, NationState n, int other)
    {
        var s = sim.State;
        return s.Nation(other).Exists && !DiplomacyModel.Allied(s, n.Id, other) && !DiplomacyModel.HasTreaty(s, "guarantee", n.Id, other)
            && WarAims.Overlord(s, other) != n.Id && WarAims.Overlord(s, n.Id) == 0 && s.Provinces.Any(p => p.Owner == other && p.Id != s.Nation(other).Capital);
    }

    /// <summary>The neighbour whose land we would claim: one weaker than us that we like least (0 = none).</summary>
    public static int Target(Simulation sim, AmbitionWorld w, NationState n)
    {
        var r = FocusCatalog.For(sim.Content).Rules;
        var able = w.LandNeighbours(n.Id).Where(o => Claimable(sim, n, o)).ToList();
        if (able.Count == 0) return 0;
        double ours = w.Power(n.Id);
        // Land already claimed is not claimed again while another neighbour remains.
        return able.OrderBy(o => w.Power(o) * r.ClaimPower <= ours ? 0 : 1)
            .ThenBy(o => MilitaryModel.Claims(sim.State, n.Id, o).Count > 0 ? 1 : 0)
            .ThenBy(o => DiplomacyModel.Opinion(sim, n.Id, o)).ThenBy(o => o).First();
    }

    /// <summary>The provinces a claim would cover: from our border inward, never the capital, at most a share of the country.</summary>
    public static List<int> Land(Simulation sim, NationState n, int target, int count)
    {
        var s = sim.State;
        var r = FocusCatalog.For(sim.Content).Rules;
        var theirs = s.Provinces.Where(p => p.Owner == target).Select(p => p.Id).ToHashSet();
        int most = Math.Min(count, Math.Max(1, (int)(r.ClaimMaxShare * theirs.Count)));
        var reach = s.Provinces.Where(p => p.Owner == n.Id).Select(p => p.Id).ToHashSet();
        var list = new List<int>();
        while (list.Count < most)
        {
            int next = theirs.Where(x => x != s.Nation(target).Capital && !reach.Contains(x) && MilitaryModel.Neighbours(sim.Map, x).Any(reach.Contains))
                .OrderByDescending(x => s.Province(x).Gdp).ThenBy(x => x).FirstOrDefault();
            if (next == 0) break;
            list.Add(next);
            reach.Add(next);
        }
        return list;
    }

    private static string Claim(Simulation sim, AmbitionWorld w, NationState n, int count)
    {
        var s = sim.State;
        var r = FocusCatalog.For(sim.Content).Rules;
        int target = Target(sim, w, n);
        if (target == 0) return "No neighbour was left to claim land from.";
        var land = Land(sim, n, target, count);
        if (land.Count == 0) return "No land could be claimed.";
        int until = s.Clock.Date.DayNumber + (int)(r.ClaimYears * 365.25);
        n.Focus.Claims.RemoveAll(c => land.Contains(c.Province));
        n.Focus.Claims.AddRange(land.Select(p => new LandClaim { Province = p, UntilDay = until }));
        n.Focus.Claims.Sort((a, b) => a.Province.CompareTo(b.Province));
        DiplomacyActions.AddModifier(s, n.Id, target, "our_claim", r.ClaimOpinion, r.ClaimDecay);
        DiplomacyActions.AddModifier(s, target, n.Id, "claims_our_land", r.ClaimResent, r.ClaimDecay);
        DiplomacyModel.Touch(s);
        MilitaryModel.Touch(s);
        if (s.IsHuman(target)) Cabinet.CabinetSystem.Log(sim, target, "Diplomacy", $"{n.Name} claims our land", $"They claim {land.Count} of our provinces and may go to war for them.");
        return $"We claim {land.Count} province{(land.Count == 1 ? "" : "s")} of {s.Nation(target).Name} for {r.ClaimYears} years, a just cause for war.";
    }

    // ------------------------------------------------------------ AI

    /// <summary>What the state of the nation asks for, by theme (about 1 each).</summary>
    private static double Need(Simulation sim, AmbitionWorld w, NationState n, string theme)
    {
        var e = n.Economy;
        switch (theme)
        {
            case "economy": return Math.Clamp(1.3 - 0.3 * (w.Income > 0 ? e.GdpPerCapita / w.Income : 1), 0.7, 1.3);
            case "people": return e.Stability < 0 ? 1.3 : 0.9;
            case "world": return n.Rivals.Count > 0 ? 0.9 : 0.8;
            default:
                double strongest = w.LandNeighbours(n.Id).Select(w.Power).DefaultIfEmpty().Max();
                return w.LandNeighbours(n.Id).Count == 0 ? 0.5 : MilitaryModel.AtWar(sim.State, n.Id) || strongest > 1.5 * w.Power(n.Id) ? 1.2 : 0.85;
        }
    }

    public static void AiChoose(Simulation sim, AmbitionWorld w, NationState n)
    {
        var cat = FocusCatalog.For(sim.Content);
        double war = Leaders.Temperament(LeaderCatalog.For(sim.Content), n.Politics.Leader)?.War ?? 1;
        FocusDef? best = null;
        double top = 0;
        bool target = Target(sim, w, n) != 0;
        foreach (var b in cat.Branches)
        {
            // Having done much in one branch makes the others more tempting.
            double score = Need(sim, w, n, b.Id) * Leaders.Pull(sim, n, b.Id) * Math.Pow(cat.Rules.Breadth, b.Focuses.Count(d => n.Focus.Done.Contains(d.Id)));
            foreach (var d in b.Focuses)
            {
                if (Problem(cat, n, d) is not null || d.Claims > 0 && !target) continue;
                double v = score * (d.Claims > 0 ? war : 1) * (d.Repeat ? 0.6 : 1);
                if (v > top) (best, top) = (d, v);
            }
        }
        if (best is null) return;
        Choose(sim, n, best.Id);
        sim.Ai.Record(n.Id, "Focus", best.Name, best.Why, new Utility(top));
    }

    // ------------------------------------------------------------ words

    public static string Gains(Simulation sim, FocusDef d)
    {
        var parts = new List<string>();
        if (d.Effects.Length > 0) parts.Add(PlayerIdeas.Describe(sim, d.Effects));
        if (d.Claims > 0) parts.Add($"claims on up to {d.Claims} provinces of a neighbour");
        if (d.Legitimacy != 0) parts.Add($"{d.Legitimacy:+0;-0} legitimacy");
        if (d.Influence != 0) parts.Add($"{d.Influence:+0;-0} influence");
        if (d.Goodwill != 0) parts.Add($"{d.Goodwill:+0;-0} opinion with land neighbours");
        return string.Join(", ", parts);
    }

    public static IEnumerable<Alert> Alerts(Simulation sim, NationState n)
    {
        if (n.Economy.Aimless >= 0.25)
        {
            var e = n.Economy;
            yield return new Alert("drive_low", AlertSeverity.Warning, "The nation is stagnating",
                $"The government has no direction: development grows {e.DriveGrowthLoss * 100:0}% more slowly, stability {e.DriveStability:0.0}, strain +{e.DriveStrain:0}. Set a focus and an ambition, build plants, invest or make decisions (I, Focus tab).", TargetNation: n.Id);
        }
        var cat = FocusCatalog.For(sim.Content);
        if (cat.All.Count > 0 && n.Focus.Current.Length == 0)
            yield return new Alert("focus_choose", AlertSeverity.Opportunity, "Choose a national focus", "The nation has no focus. Choose one in Politics (I), Focus tab.", TargetNation: n.Id);
    }
}

// ---------------------------------------------------------------- commands, presentation

[CommandType("focus.choose")]
public sealed class ChooseFocusCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Focus { get; set; } = "";
    public string? Validate(Simulation sim) => Focuses.ChooseProblem(sim, Nation, Focus);
    public void Apply(Simulation sim)
    {
        Focuses.Choose(sim, sim.State.Nation(Nation), Focus);
        sim.State.EconomyRevision++;
    }
}

/// <summary>Stops the current focus. The months spent on it are lost.</summary>
[CommandType("focus.drop")]
public sealed class DropFocusCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string? Validate(Simulation sim)
        => Nation <= 0 || Nation > sim.State.Nations.Count || !sim.State.Nation(Nation).Exists ? "No such nation."
            : sim.State.Nation(Nation).Focus.Current.Length == 0 ? "We work on no focus." : null;
    public void Apply(Simulation sim)
    {
        Focuses.Choose(sim, sim.State.Nation(Nation), "");
        sim.State.EconomyRevision++;
    }
}

public sealed record FocusRow(string Id, string Name, string Why, string Gains, int Years, bool Done, bool Current, string? Problem, string Closes, bool Repeat);
public sealed record FocusColumn(string Id, string Name, ImmutableArray<FocusRow> Rows);

/// <summary>The focus tree, the leader's wishes and our claims, for the player's nation.</summary>
public sealed record PlayerFocus(int Nation, string Current, double Progress, int MonthsLeft, ImmutableArray<FocusColumn> Columns, string Leader, string Claims, double Drive, double DriveEnough, Breakdown DriveSources)
{
    public static PlayerFocus? Build(Simulation sim, int nation)
    {
        var s = sim.State;
        var cat = FocusCatalog.For(sim.Content);
        if (nation <= 0 || nation > s.Nations.Count || !s.Nation(nation).Exists || cat.All.Count == 0) return null;
        var n = s.Nation(nation);
        var f = n.Focus;
        var now = cat.Get(f.Current);
        int target = Focuses.Target(sim, new AmbitionWorld(sim), n);
        var columns = cat.Branches.Select(b => new FocusColumn(b.Id, b.Name, b.Focuses.Select(d => new FocusRow(d.Id, d.Name, d.Why, Focuses.Gains(sim, d), d.Years,
            f.Done.Contains(d.Id), d == now, Focuses.Problem(cat, n, d) ?? (d.Claims > 0 && target == 0 ? "No neighbour we could claim land from." : null),
            string.Join(", ", d.Excludes.Select(x => cat.Get(x)!.Name)), d.Repeat)).ToImmutableArray())).ToImmutableArray();
        var sources = NationalDrive.Sources(sim, n);
        var claims = f.Claims.GroupBy(c => s.Province(c.Province).Owner).Where(g => g.Key > 0).OrderBy(g => g.Key).Select(g => $"{g.Count()} of {s.Nation(g.Key).Name} until {GameDate.FromDayNumber(g.Max(c => c.UntilDay)).Year}");
        return new PlayerFocus(nation, now?.Name ?? "", now is null ? 0 : f.Months / (12.0 * now.Years), now is null ? 0 : 12 * now.Years - f.Months, columns,
            LeaderText(sim, n), string.Join(", ", claims), Math.Max(0, n.Drive.Value), DriveParams.For(sim.Content).Enough,
            new Breakdown("Drive is moving toward", Math.Min(100, sources.Sum(x => x.Value)), "0", sources.Where(x => x.Value > 0).Select(x => new BreakdownLine(x.Label, x.Value)).ToImmutableArray()));
    }

    public static string LeaderText(Simulation sim, NationState n)
    {
        var c = LeaderCatalog.For(sim.Content);
        var l = n.Politics.Leader;
        if (Leaders.Temperament(c, l) is not { } t || Leaders.Dream(c, l) is not { } d) return "";
        string branch = FocusCatalog.For(sim.Content).Branches.FirstOrDefault(b => b.Id == d.Theme)?.Name ?? d.Theme;
        return $"{l.Name} is {t.Name.ToLowerInvariant()} and {d.Text}. Work on {branch} pleases them: +{c.Rules.DreamLegitimacy:0} legitimacy and +{c.Rules.DreamApproval:0} approval when done.";
    }
}
