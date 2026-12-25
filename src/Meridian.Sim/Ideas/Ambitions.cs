using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Meridian.Sim.Commands;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Ideas;

// ---------------------------------------------------------------- content

/// <summary>
/// A goal of 10 to 20 years. <paramref name="Change"/> says how the target follows from the figure at the start: "to" the amount,
/// "add" the amount or "times" the amount, going no further than <paramref name="Limit"/>. <paramref name="Hold"/> is how many years in a row the target must then be kept.
/// </summary>
public sealed record AmbitionDef(int Index, string Id, string Name, string Theme, string Why, string Hint, string Goal, string Change,
    double Amount, double? Limit, double Hold, int Years, ImmutableArray<TechEffect> Effects)
{
    public int HoldMonths => (int)Math.Round(Hold * 12);
}

/// <summary>content/ambitions.json, parsed and checked once per content set.</summary>
public sealed class AmbitionCatalog
{
    public static readonly string[] Goals =
    {
        "income", "development", "food", "sea_route", "bloc", "debt", "social", "power", "science", "trade", "stability", "defence",
        "allies", "rank", "lead", "reclaim", "transition", "legitimacy", "neighbours",
        "land", "puppets",
    };

    public IReadOnlyList<AmbitionDef> All { get; }
    private readonly Dictionary<string, AmbitionDef> _byId;
    private readonly Dictionary<string, string[]> _starts;
    public int Offers { get; }
    public int RepeatMonths { get; }
    public double RewardDecay { get; }
    public double Legitimacy { get; }
    public double Influence { get; }
    public double FailLegitimacy { get; }
    /// <summary>Lowest Power Ranking place that is offered the goal of pulling ahead.</summary>
    public int LeadMaxRank { get; }
    /// <summary>How far an AI bends its budget toward its ambition.</summary>
    public double AiPush { get; }

    private static readonly WeakCache<ContentDatabase, AmbitionCatalog> Cache = new();
    public static AmbitionCatalog For(ContentDatabase content) => Cache.Get(content, c => new AmbitionCatalog(c));

    private sealed record Row(string Id, string Name, string Theme, string Why, string Hint, string Goal, string Change, double Amount, double? Limit, double Hold, int Years,
        Dictionary<string, double> Effects);
    private sealed record FileJson(Row[] Ambitions, Dictionary<string, string[]> Starts);

    private AmbitionCatalog(ContentDatabase content)
    {
        var d = content.Defines;
        Offers = d.GetInt("ambitions.offers");
        RepeatMonths = 12 * d.GetInt("ambitions.repeat_years");
        RewardDecay = d.GetDouble("ambitions.reward_decay");
        Legitimacy = d.GetDouble("ambitions.legitimacy");
        Influence = d.GetDouble("ambitions.influence");
        FailLegitimacy = d.GetDouble("ambitions.fail_legitimacy");
        AiPush = d.GetDouble("ambitions.ai_push");
        LeadMaxRank = d.GetInt("ambitions.lead_max_rank");
        _byId = new(StringComparer.Ordinal);
        _starts = new(StringComparer.Ordinal);
        if (!content.Documents.TryGetValue("ambitions.json", out var doc)) { All = []; return; }
        const string file = "ambitions.json";
        var f = doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var tech = TechCatalog.For(content);
        var errors = new List<ContentError>();
        var all = new List<AmbitionDef>();
        foreach (var r in f.Ambitions)
        {
            var a = new AmbitionDef(all.Count, r.Id, r.Name, r.Theme, r.Why, r.Hint, r.Goal, r.Change, r.Amount, r.Limit, r.Hold, r.Years,
                tech.ParseEffects(r.Effects, file, r.Id, errors).ToImmutableArray());
            if (!_byId.TryAdd(a.Id, a)) errors.Add(new(file, a.Id, "Duplicate ambition."));
            if (!Goals.Contains(a.Goal)) errors.Add(new(file, a.Id, $"Unknown goal '{a.Goal}'."));
            if (a.Hold >= a.Years) errors.Add(new(file, a.Id, "The time to hold must be shorter than the deadline."));
            all.Add(a);
        }
        All = all;
        var refs = Simulation.MapFor(content).Countries.Select(c => c.RealRef).ToHashSet(StringComparer.Ordinal);
        foreach (var (nation, ids) in f.Starts)
        {
            if (!refs.Contains(nation)) errors.Add(new(file, nation, "Unknown nation."));
            foreach (var id in ids) if (!_byId.ContainsKey(id)) errors.Add(new(file, nation, $"Unknown ambition '{id}'."));
            _starts[nation] = ids;
        }
        if (errors.Count > 0) throw new ContentValidationException(errors);
    }

    public AmbitionDef? Get(string id) => _byId.GetValueOrDefault(id);
    /// <summary>Ambitions written for a nation's first choice in 1999 (empty for most).</summary>
    public IReadOnlyList<string> Start(string realRef) => _starts.GetValueOrDefault(realRef) ?? [];
}

// ---------------------------------------------------------------- state

/// <summary>An ambition that ended: achieved with a reward at this strength, or missed (strength 0).</summary>
public sealed class PastAmbition
{
    public string Id { get; set; } = "";
    public int Day { get; set; }
    public double Reward { get; set; }
    /// <summary>How far it got, 0..1.</summary>
    public double Progress { get; set; }
}

public sealed class NationAmbitions
{
    /// <summary>The ambition pursued now ("" = none).</summary>
    public string Current { get; set; } = "";
    public double Base { get; set; }
    public double Target { get; set; }
    /// <summary>Months since it was chosen, and months in a row the target has been met.</summary>
    public int Months { get; set; }
    public int Held { get; set; }
    /// <summary>What the nation can choose from now.</summary>
    public List<string> Offers { get; set; } = new();
    public List<PastAmbition> Past { get; set; } = new();
    public int Achieved { get; set; }
    public int Missed { get; set; }
}

// ---------------------------------------------------------------- rules

/// <summary>World figures ambitions compare against, worked out once per use and only when asked for.</summary>
public sealed class AmbitionWorld(Simulation sim)
{
    public Simulation Sim { get; } = sim;
    public AmbitionCatalog Catalog { get; } = AmbitionCatalog.For(sim.Content);
    private PowerRank[]? _ranks;
    private double? _income, _development;
    private int? _known;
    private double[]? _power;
    private Dictionary<int, List<int>>? _land;

    private IEnumerable<NationState> Living => Sim.State.Nations.Where(n => n.Exists);
    public PowerRank[] Ranks => _ranks ??= PowerRanking.Calculate(Sim);
    public double Income => _income ??= Living.Sum(n => n.Economy.Gdp) * 1e9 / Math.Max(1, Living.Sum(n => n.Economy.Population));
    public double Development => _development ??= Math.Max(1e-9, Living.Average(n => n.Economy.AverageDevelopment));
    public int MedianKnown => _known ??= Living.Select(n => n.Tech.KnownCount).Order().ElementAt(Living.Count() / 2);

    public double Power(int nation)
    {
        if (_power is null)
        {
            _power = new double[Sim.State.Nations.Count + 1];
            foreach (var a in Sim.State.Military.Armies) _power[a.Owner] += Military.MilitaryModel.ArmyPower(Sim, a);
        }
        return _power[nation];
    }

    /// <summary>Living nations that share a land border or strait.</summary>
    public IReadOnlyList<int> LandNeighbours(int nation)
    {
        if (_land is null)
        {
            _land = new();
            foreach (var (a, b, sea) in Energy.EnergyModel.Neighbours(Sim))
            {
                if (sea) continue;
                (_land.TryGetValue(a, out var x) ? x : _land[a] = new()).Add(b);
                (_land.TryGetValue(b, out var y) ? y : _land[b] = new()).Add(a);
            }
        }
        return _land.TryGetValue(nation, out var list) ? list : [];
    }

    private readonly Dictionary<int, bool> _coastal = new();
    /// <summary>Whether the nation both owns and controls a province on the sea.</summary>
    public bool Coastal(int nation)
    {
        if (!_coastal.TryGetValue(nation, out var c))
            _coastal[nation] = c = Sim.State.Provinces.Any(p => p.Owner == nation && p.Controller == nation && !p.Flooded && Sim.Map.Province(p.Id).SeaNeighbors.Count > 0);
        return c;
    }
}

public static class Ambitions
{
    /// <summary>Goals met by a lower figure.</summary>
    private static bool LowerIsBetter(string goal) => goal is "debt" or "rank" or "reclaim";

    /// <summary>The figure a goal tracks.</summary>
    public static double Measure(AmbitionWorld w, NationState n, string goal)
    {
        var s = w.Sim.State;
        var e = n.Economy;
        switch (goal)
        {
            case "income": return w.Income > 0 ? e.GdpPerCapita / w.Income : 0;
            case "development": return e.AverageDevelopment / w.Development;
            case "food":
            {
                int g = Trade.GoodsCatalog.For(w.Sim.Content).IndexOf("food");
                return n.Trade.Demand.Length > g && n.Trade.Demand[g] > 0 ? n.Trade.Production[g] / n.Trade.Demand[g] : 1;
            }
            case "sea_route": return SeaRoute(w, n);
            case "bloc": return DiplomacyModel.BlocsOf(s, n.Id).Where(b => b.Leader == n.Id).Select(b => b.Members.Count).DefaultIfEmpty().Max();
            case "debt": return e.DebtRatio;
            case "social": return EconomyModel.SocialAdequacy(e);
            case "power": return n.Energy.Shortfall > 0.01 ? Math.Min(n.Energy.Margin, 1 - n.Energy.Shortfall) : n.Energy.Margin;
            case "science": return n.Tech.KnownCount - w.MedianKnown;
            case "trade": return Trade.TradeActions.AgreementCount(s.Market, n.Id);
            case "stability": return e.Stability;
            case "defence":
            {
                double strongest = w.LandNeighbours(n.Id).Select(w.Power).DefaultIfEmpty().Max();
                return strongest > 0 ? w.Power(n.Id) / strongest : 1;
            }
            case "allies": return DiplomacyModel.Allies(s, n.Id).Count;
            case "rank": return 1 + Math.Max(0, Array.FindIndex(w.Ranks, r => r.Nation == n.Id));
            case "lead":
            {
                double rival = w.Ranks.FirstOrDefault(r => r.Nation != n.Id)?.Score ?? 0;
                return rival > 0 ? (w.Ranks.FirstOrDefault(r => r.Nation == n.Id)?.Score ?? 0) / rival : 1;
            }
            case "reclaim": return s.Provinces.Count(p => p.Owner != n.Id && p.Owner > 0 && p.Cores.Contains(n.Id));
            case "land": return s.Provinces.Count(p => p.Owner == n.Id);
            case "puppets": return s.Military.Settlements.Count(x => x.Kind == "puppet" && x.To == n.Id);
            case "transition": return TechModel.Transition(n.Tech);
            case "legitimacy": return n.Politics.Legitimacy;
            case "neighbours": return w.LandNeighbours(n.Id).Select(o => DiplomacyModel.Opinion(w.Sim, o, n.Id)).DefaultIfEmpty(100).Min();
            default: return 0;
        }
    }

    /// <summary>
    /// 1 = our own coast, or a coastal land neighbour that trades with us by agreement and lets us through by treaty.
    /// Half of that counts half.
    /// </summary>
    private static double SeaRoute(AmbitionWorld w, NationState n)
    {
        if (w.Coastal(n.Id)) return 1;
        var s = w.Sim.State;
        double best = 0;
        foreach (var o in w.LandNeighbours(n.Id))
        {
            if (!w.Coastal(o) || Military.MilitaryModel.AtWar(s, n.Id, o)) continue;
            bool trade = Trade.TradeActions.HasAgreement(s.Market, n.Id, o) || DiplomacyModel.SharedBlocs(s, n.Id, o).Any(b => b.CommonMarket);
            bool passage = DiplomacyModel.Allied(s, n.Id, o) || DiplomacyModel.TreatiesOf(s, n.Id).Any(t => t.Kind == "access" && t.A == n.Id && t.B == o);
            best = Math.Max(best, (trade ? 0.5 : 0) + (passage ? 0.5 : 0));
        }
        return best;
    }

    /// <summary>How much a nation has to gain from a goal, 0 (nothing, or not possible) to 1.</summary>
    public static double Need(AmbitionWorld w, NationState n, AmbitionDef a)
    {
        var s = w.Sim.State;
        var e = n.Economy;
        double v = Measure(w, n, a.Goal), target = TargetFor(a, v);
        // Already there: only a goal that has to be kept up can still be worth having, and those only when below target.
        if (Met(a, v, target)) return 0;
        var land = w.LandNeighbours(n.Id);
        double need = a.Goal switch
        {
            "income" => 0.9 - 0.7 * v,
            "development" => 0.8 - 0.6 * v,
            "food" => 0.2 + (a.Limit ?? 1) - v,
            "sea_route" => land.Any(w.Coastal) ? 0.9 : 0,
            "bloc" => v > 0 ? 0.6 : land.Count > 0 && land.All(o => s.Nation(o).Economy.Gdp < e.Gdp) ? 0.55 : 0.15,
            "debt" => 0.3 + (v - target) / 2,
            "social" => 0.3 + 2 * (target - v),
            "power" => 0.3 + 3 * (target - v),
            "science" => v > 0 ? 0.5 : 0.25,
            "trade" => target > Trade.TradeActions.MaxAgreements(Trade.TradeParams.For(w.Sim.Content), e) ? 0 : 0.4,
            "stability" => 0.3 + (target - v) / 3,
            "defence" => land.Count == 0 ? 0 : land.Any(o => DiplomacyModel.MilitaryRivals(s, n.Id, o) || Military.MilitaryModel.AtWar(s, n.Id, o)) ? 0.75 : 0.2,
            "allies" => n.Rivals.Count > 0 && v < 1 ? 0.45 : 0.2,
            "rank" => 0.45,
            "lead" => w.Ranks.Take(w.Catalog.LeadMaxRank).Any(r => r.Nation == n.Id) ? 0.85 : 0,
            "reclaim" => LostLand(s, n.Id).Any(o => w.Power(o) < 0.8 * w.Power(n.Id)) ? 0.7 : 0.1,
            // Only the strong dream of more land, and only next to the weak.
            "land" => land.Any(o => w.Power(o) < 0.7 * w.Power(n.Id) && !DiplomacyModel.Allied(s, n.Id, o)) ? 0.35 : 0,
            "puppets" => land.Any(o => w.Power(o) < 0.4 * w.Power(n.Id) && !DiplomacyModel.Allied(s, n.Id, o)) ? 0.3 : 0,
            "transition" => target > 1 ? 0 : 0.5 * e.Modernization,
            "legitimacy" => 0.2 + (target - v) / 100,
            "neighbours" => land.Count == 0 || v < -40 ? 0 : 0.25 + (target - v) / 150, // hatred this deep is not mended in a term
            _ => 0,
        };
        return Math.Clamp(need, 0, 1);
    }

    /// <summary>Need as the leader sees it: their character and dream pull some goals forward.</summary>
    public static double Wanted(AmbitionWorld w, NationState n, AmbitionDef a) => Need(w, n, a) * Politics.Leaders.Pull(w.Sim, n, a.Theme);

    /// <summary>Owners of provinces the nation counts as its own.</summary>
    private static IEnumerable<int> LostLand(GameState s, int nation)
        => s.Provinces.Where(p => p.Owner != nation && p.Owner > 0 && p.Cores.Contains(nation)).Select(p => p.Owner).Distinct();

    public static double TargetFor(AmbitionDef a, double from)
    {
        double t = a.Change switch { "add" => from + a.Amount, "times" => from * a.Amount, _ => a.Amount };
        if (a.Goal == "rank") return Math.Max(1, Math.Floor(t));
        return a.Limit is not { } limit ? t : LowerIsBetter(a.Goal) ? Math.Max(limit, t) : Math.Min(limit, t);
    }

    public static bool Met(AmbitionDef a, double value, double target)
        => LowerIsBetter(a.Goal) ? value <= target + 1e-9 : value >= target - 1e-9;

    /// <summary>
    /// The ambitions offered: the best suited, one per theme. In 1999 a nation's own start comes first. One pursued in the last
    /// years is not offered again.
    /// </summary>
    public static List<string> Suggest(AmbitionWorld w, NationState n)
    {
        var cat = w.Catalog;
        int day = w.Sim.State.Clock.Date.DayNumber;
        var past = n.Ambitions.Past;
        bool Rested(AmbitionDef a) => !past.Any(p => p.Id == a.Id && day - p.Day < cat.RepeatMonths * 30.44);
        var picks = new List<AmbitionDef>();
        if (past.Count == 0 && n.StartCountry > 0)
            foreach (var id in cat.Start(w.Sim.Map.Country(n.StartCountry).RealRef))
                if (cat.Get(id) is { } a && picks.Count < cat.Offers && Need(w, n, a) > 0) picks.Add(a);
        var ranked = cat.All.Where(a => Rested(a) && !picks.Contains(a)).Select(a => (Def: a, Need: Wanted(w, n, a))).Where(x => x.Need > 0)
            .OrderByDescending(x => x.Need).ThenBy(x => x.Def.Index).Select(x => x.Def).ToList();
        foreach (var a in ranked) if (picks.Count < cat.Offers && picks.All(p => p.Theme != a.Theme)) picks.Add(a);
        foreach (var a in ranked) if (picks.Count < cat.Offers && !picks.Contains(a)) picks.Add(a);
        return picks.Select(a => a.Id).ToList();
    }

    public static string? ChooseProblem(Simulation sim, int nation, string id)
    {
        var s = sim.State;
        if (nation <= 0 || nation > s.Nations.Count || !s.Nation(nation).Exists) return "No such nation.";
        var a = s.Nation(nation).Ambitions;
        if (AmbitionCatalog.For(sim.Content).Get(id) is null) return "No such ambition.";
        if (a.Current.Length > 0) return "We already pursue an ambition.";
        return a.Offers.Contains(id) ? null : "This ambition is not on offer.";
    }

    public static void Choose(AmbitionWorld w, NationState n, string id)
    {
        var def = w.Catalog.Get(id)!;
        var a = n.Ambitions;
        a.Current = id;
        a.Base = Measure(w, n, def.Goal);
        a.Target = TargetFor(def, a.Base);
        a.Months = a.Held = 0;
        a.Offers.Clear();
    }

    /// <summary>Progress, 0..1. Where a target must be kept for years, reaching it is worth half and keeping it the other half.</summary>
    public static double Progress(AmbitionDef def, NationAmbitions a, double value)
    {
        double span = a.Target - a.Base;
        double reach = Met(def, value, a.Target) ? 1 : Math.Abs(span) < 1e-9 ? 0 : Math.Clamp((value - a.Base) / span, 0, 1);
        return def.HoldMonths == 0 ? reach : 0.5 * reach + 0.5 * Math.Min(1, a.Held / (double)def.HoldMonths);
    }

    /// <summary>Gives a new game its first offers, so the player can choose on day one.</summary>
    public static void Initialize(Simulation sim)
    {
        var w = new AmbitionWorld(sim);
        foreach (var n in sim.State.Nations) if (n.Exists) n.Ambitions.Offers = Suggest(w, n);
    }

    /// <summary>Monthly: ambitions advance, succeed or run out of time. AI nations choose the best suited; the player's offers follow the times.</summary>
    public static void Monthly(Simulation sim)
    {
        var w = new AmbitionWorld(sim);
        if (w.Catalog.All.Count == 0) return;
        foreach (var n in sim.State.Nations)
        {
            if (!n.Exists) continue;
            if (w.Catalog.Get(n.Ambitions.Current) is { } def) Advance(w, n, def);
            else if (sim.State.IsHuman(n.Id)) Refresh(w, n);
            else AiChoose(w, n);
        }
    }

    private static void Advance(AmbitionWorld w, NationState n, AmbitionDef def)
    {
        var a = n.Ambitions;
        a.Months++;
        a.Held = Met(def, Measure(w, n, def.Goal), a.Target) ? a.Held + 1 : 0;
        if (a.Held > 0 && a.Held >= def.HoldMonths) Finish(w, n, def, achieved: true);
        else if (a.Months >= 12 * def.Years) Finish(w, n, def, achieved: false);
    }

    /// <summary>Ends the current ambition. Each later reward is weaker than the last, so rewards cannot pile up for two centuries.</summary>
    public static void Finish(AmbitionWorld w, NationState n, AmbitionDef def, bool achieved)
    {
        var cat = w.Catalog;
        var a = n.Ambitions;
        a.Past.Add(new PastAmbition { Id = def.Id, Day = w.Sim.State.Clock.Date.DayNumber, Reward = achieved ? Math.Pow(cat.RewardDecay, a.Achieved) : 0,
            Progress = achieved ? 1 : Math.Round(Progress(def, a, Measure(w, n, def.Goal)), 3) });
        a.Current = "";
        a.Months = a.Held = 0;
        if (achieved)
        {
            a.Achieved++;
            n.Politics.Legitimacy = Math.Min(100, n.Politics.Legitimacy + cat.Legitimacy);
            n.Diplomacy.Influence += cat.Influence;
            Politics.Leaders.Fulfil(w.Sim, n, def.Theme);
            NationalIdeas.Refresh(w.Sim, n);
            Cabinet.CabinetSystem.Log(w.Sim, n.Id, "Politics", $"Ambition achieved: {def.Name}",
                $"Permanent reward: {PlayerIdeas.Describe(w.Sim, def.Effects, a.Past[^1].Reward)}. Legitimacy +{cat.Legitimacy:0}, influence +{cat.Influence:0}. Choose the next one in Politics (I), Ambitions tab.");
        }
        else
        {
            a.Missed++;
            n.Politics.Legitimacy = Math.Max(0, n.Politics.Legitimacy - cat.FailLegitimacy);
            Cabinet.CabinetSystem.Log(w.Sim, n.Id, "Politics", $"Ambition not reached: {def.Name}",
                $"We got {a.Past[^1].Progress * 100:0}% of the way. Legitimacy −{cat.FailLegitimacy:0}. Choose another in Politics (I), Ambitions tab.");
        }
        a.Offers = Suggest(w, n);
    }

    /// <summary>The player's offers are renewed each January, and at once when one of them no longer makes sense.</summary>
    private static void Refresh(AmbitionWorld w, NationState n)
    {
        var a = n.Ambitions;
        if (a.Offers.Count == 0 || w.Sim.State.Clock.Date.Month == 1 || a.Offers.Any(id => w.Catalog.Get(id) is not { } d || Need(w, n, d) <= 0))
            a.Offers = Suggest(w, n);
    }

    /// <summary>The AI takes the offer that answers its greatest need.</summary>
    public static void AiChoose(AmbitionWorld w, NationState n)
    {
        var a = n.Ambitions;
        a.Offers = Suggest(w, n);
        AmbitionDef? best = null;
        double top = 0;
        foreach (var def in a.Offers.Select(w.Catalog.Get))
            if (Wanted(w, n, def!) is var need && need > top) (best, top) = (def, need);
        if (best is null) return;
        Choose(w, n, best.Id);
        w.Sim.Ai.Record(n.Id, "Ambition", best.Name, best.Why, new Utility(top));
    }

    /// <summary>The goal an AI nation works toward now ("" = none).</summary>
    public static string AiGoal(Simulation sim, NationState n) => AmbitionCatalog.For(sim.Content).Get(n.Ambitions.Current)?.Goal ?? "";

    /// <summary>
    /// How an AI's ambition bends its budget: multipliers on military, research and development spending, whether social needs
    /// are met in full, and a debt target.
    /// </summary>
    public static (double Military, double Research, double Development, bool Social, double DebtTarget) AiBudget(Simulation sim, NationState n)
    {
        double push = 1 + AmbitionCatalog.For(sim.Content).AiPush;
        return AiGoal(sim, n) switch
        {
            "defence" or "reclaim" or "land" or "puppets" => (push, 1, 1, false, double.PositiveInfinity),
            "science" or "transition" or "lead" => (1, push, 1, false, double.PositiveInfinity),
            "income" or "development" or "food" => (1, 1, push, false, double.PositiveInfinity),
            "rank" => (1, push, push, false, double.PositiveInfinity),
            "social" or "stability" or "legitimacy" => (1, 1, 1, true, double.PositiveInfinity),
            "debt" => (1, 1, 1, false, 0.95 * n.Ambitions.Target),
            _ => (1, 1, 1, false, double.PositiveInfinity),
        };
    }

    /// <summary>Nations whose goodwill the AI's ambition depends on, for its envoys.</summary>
    public static bool AiCourts(AmbitionWorld w, NationState n, string goal, int other) => goal switch
    {
        "neighbours" or "bloc" or "allies" => w.LandNeighbours(n.Id).Contains(other),
        "sea_route" => w.LandNeighbours(n.Id).Contains(other) && w.Coastal(other),
        _ => false,
    };

    /// <summary>Adds the rewards of achieved ambitions to a nation's modifiers.</summary>
    public static void AddEffects(AmbitionCatalog cat, NationState n, TechModifiers m)
    {
        foreach (var p in n.Ambitions.Past)
            if (p.Reward > 0 && cat.Get(p.Id) is { } def)
                foreach (var e in def.Effects) m.Add(e, p.Reward);
    }

    // ------------------------------------------------------------ words

    /// <summary>A goal's figure in words.</summary>
    public static string Value(string goal, double v)
    {
        string F(string format) => v.ToString(format, CultureInfo.InvariantCulture);
        return goal switch
        {
            "income" or "development" => F("P0") + " of the world average",
            "food" => F("P0") + " of our food",
            "sea_route" => v >= 1 ? "a secure route" : v > 0 ? "half a route" : "no route",
            "bloc" => v < 1 ? "no bloc" : F("0") + " members",
            "debt" => F("P0") + " of GDP",
            "social" => F("P0") + " of social needs",
            "power" => F("P0") + " of peak demand",
            "science" => F("+0;-0;0") + " technologies against the typical nation",
            "trade" => F("0") + " agreements",
            "stability" => F("+0.0;-0.0;0"),
            "defence" => F("0.0") + "× the strongest neighbour",
            "allies" => F("0") + (Math.Round(v) == 1 ? " ally" : " allies"),
            "rank" => "rank " + F("0"),
            "lead" => F("0.00") + "× the next power",
            "reclaim" => F("0") + " lost provinces",
            "land" => F("0") + " provinces",
            "puppets" => F("0") + (Math.Round(v) == 1 ? " puppet state" : " puppet states"),
            "transition" => F("P0") + " of the way",
            "legitimacy" => F("0"),
            "neighbours" => "lowest opinion " + F("+0;-0;0"),
            _ => F("0.##"),
        };
    }

    public static string GoalText(AmbitionDef a, double from)
    {
        string target = Value(a.Goal, TargetFor(a, from));
        string goal = a.Goal switch
        {
            "income" => "Raise income per person to ", "development" => "Raise development to ", "food" => "Grow ",
            "sea_route" => "Hold ", "bloc" => "Lead a bloc of ", "debt" => "Bring debt down to ", "social" => "Fund ",
            "power" => "Bring power supply to ", "science" => "Reach ", "trade" => "Have ", "stability" => "Reach stability of ",
            "defence" => "Field an army ", "allies" => "Have ", "rank" => "Climb to ", "lead" => "Grow our power to ",
            "land" => "Hold ", "puppets" => "Control ",
            "reclaim" => "Be down to ", "transition" => "Take the energy transition ", "legitimacy" => "Reach legitimacy of ",
            "neighbours" => "Win over every land neighbour: ", _ => "Reach ",
        };
        return goal + target + (a.HoldMonths > 0 ? $" for {a.Hold:0} years in a row" : "");
    }

    public static IEnumerable<Alert> Alerts(Simulation sim, NationState n)
    {
        var cat = AmbitionCatalog.For(sim.Content);
        var a = n.Ambitions;
        if (cat.Get(a.Current) is { } def)
        {
            int left = 12 * def.Years - a.Months;
            if (left <= 24 && a.Held == 0)
                yield return new Alert("ambition_late", AlertSeverity.Warning, $"{def.Name}: {AutomatedPaths.Years(left)} left",
                    $"{def.Hint} Missing the deadline costs {cat.FailLegitimacy:0} legitimacy.", TargetNation: n.Id);
        }
        else if (a.Offers.Count > 0)
            yield return new Alert("ambition_choose", AlertSeverity.Opportunity, "Choose our next ambition",
                $"Goals that suit us now: {string.Join(", ", a.Offers.Select(id => cat.Get(id)?.Name))}. Choose one in Politics (I), Ambitions tab.", TargetNation: n.Id);
    }
}

// ---------------------------------------------------------------- commands, presentation

[CommandType("ideas.choose_ambition")]
public sealed class ChooseAmbitionCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Ambition { get; set; } = "";
    public string? Validate(Simulation sim) => Ambitions.ChooseProblem(sim, Nation, Ambition);
    public void Apply(Simulation sim)
    {
        Ambitions.Choose(new AmbitionWorld(sim), sim.State.Nation(Nation), Ambition);
        sim.State.EconomyRevision++;
    }
}

/// <summary>Gives up the current ambition at the price of missing it.</summary>
[CommandType("ideas.drop_ambition")]
public sealed class DropAmbitionCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string? Validate(Simulation sim)
        => Nation <= 0 || Nation > sim.State.Nations.Count || !sim.State.Nation(Nation).Exists ? "No such nation."
            : sim.State.Nation(Nation).Ambitions.Current.Length == 0 ? "We pursue no ambition." : null;
    public void Apply(Simulation sim)
    {
        var w = new AmbitionWorld(sim);
        var n = sim.State.Nation(Nation);
        if (w.Catalog.Get(n.Ambitions.Current) is { } def) Ambitions.Finish(w, n, def, achieved: false);
        sim.State.EconomyRevision++;
    }
}

/// <summary>An ambition on offer, for the UI.</summary>
public sealed record AmbitionLine(string Id, string Name, string Why, string Goal, string Now, string Hint, string Reward, int Years);
/// <summary>The ambition pursued now.</summary>
public sealed record AmbitionStatus(AmbitionLine Line, double Progress, string Held, int MonthsLeft);
public sealed record PastAmbitionLine(string Name, GameDate Date, bool Achieved, double Progress, string Reward);

public sealed record PlayerAmbitions(int Nation, AmbitionStatus? Current, ImmutableArray<AmbitionLine> Offers, ImmutableArray<PastAmbitionLine> Past, string Stakes)
{
    public static PlayerAmbitions? Build(Simulation sim, int nation)
    {
        var s = sim.State;
        if (nation <= 0 || nation > s.Nations.Count || !s.Nation(nation).Exists) return null;
        var n = s.Nation(nation);
        var a = n.Ambitions;
        var w = new AmbitionWorld(sim);
        var cat = w.Catalog;
        double scale = Math.Pow(cat.RewardDecay, a.Achieved);
        AmbitionLine Line(AmbitionDef d, double from, double now) => new(d.Id, d.Name, d.Why, Ambitions.GoalText(d, from),
            Ambitions.Value(d.Goal, now), d.Hint, PlayerIdeas.Describe(sim, d.Effects, scale), d.Years);
        AmbitionStatus? current = null;
        if (cat.Get(a.Current) is { } def)
        {
            double now = Ambitions.Measure(w, n, def.Goal);
            string held = def.HoldMonths == 0 ? "" : a.Held == 0 ? "The target is not met now." : $"Held for {AutomatedPaths.Years(a.Held)} of {def.Hold:0} years.";
            current = new(Line(def, a.Base, now), Ambitions.Progress(def, a, now), held, 12 * def.Years - a.Months);
        }
        return new(nation, current,
            a.Offers.Select(cat.Get).Where(d => d is not null).Select(d => { double v = Ambitions.Measure(w, n, d!.Goal); return Line(d, v, v); }).ToImmutableArray(),
            a.Past.AsEnumerable().Reverse().Select(p => new PastAmbitionLine(cat.Get(p.Id)?.Name ?? p.Id, GameDate.FromDayNumber(p.Day), p.Reward > 0, p.Progress,
                cat.Get(p.Id) is { } d && p.Reward > 0 ? PlayerIdeas.Describe(sim, d.Effects, p.Reward) : "")).ToImmutableArray(),
            $"Success: a permanent reward, +{cat.Legitimacy:0} legitimacy and +{cat.Influence:0} influence. Missing the deadline or giving up: −{cat.FailLegitimacy:0} legitimacy.");
    }
}
