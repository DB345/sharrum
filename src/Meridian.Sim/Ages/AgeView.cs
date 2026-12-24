using System.Collections.Immutable;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Ages;

public sealed record RegimeRow(int Index, string Name, string Description, ImmutableArray<string> Effects, double Legitimacy, double Approval, double Risk, bool Current, string? Problem);
public sealed record StakeHolder(int Nation, string Name, int Count, double Chance, string? Problem);
public sealed record StakeRow(string Id, string Name, string Description, ImmutableArray<string> Effects, int Free, int Total, int Ours, string? Problem, ImmutableArray<StakeHolder> Holders);
public sealed record LandRow(int Province, string Name, string Seller, double Price, string? Problem);
public sealed record AgeProjectRow(int Project, string Id, string Name, string Status, double Progress, bool Member, bool Pushing, string Leader, double LeaderShare, double OurShare, string? JoinProblem, string? StartProblem, string? PushProblem);
public sealed record ReviewView(int Year, ImmutableArray<ReviewPower> Powers, ImmutableArray<string> Lines, ImmutableArray<string> Ours, ImmutableArray<int> Owners);

/// <summary>Everything the Ages page shows.</summary>
public sealed record AgeDesk(int Era, string EraName, string Rule, ImmutableArray<RegimeRow> Regimes, int Failures,
    double Unemployment, bool Automation, double Water, double WaterLoss, int Works, int WorksMax, int Building, double WorksPrice, string? WorksProblem,
    int Held, int Limit, double OrbitPrice, ImmutableArray<StakeRow> Stakes, int LostLand, ImmutableArray<LandRow> Land,
    ImmutableArray<AgeProjectRow> Projects, ImmutableArray<ReviewView> Reviews, ImmutableArray<string> News)
{
    public static readonly string[] Rules =
    [
        "Decisions belong to people, and power and materials are scarce.",
        "Algorithms can take over decisions, and machines take jobs. Choose who decides, and look after the people who lose their work.",
        "Fusion makes energy plentiful. Rare earths and water are what nations now run short of.",
        "Places in orbit are limited. Claim them while they are free, and expect rivals to come for yours.",
    ];

    public static AgeDesk? Build(Simulation sim, int nation, IReadOnlyList<int> land)
    {
        var cat = AgeCatalog.For(sim.Content);
        var s = sim.State;
        if (!cat.On || s.Tech.EraReached.Length == 0 || nation <= 0 && s.Ages.Reviews.Count == 0) return null;
        var tech = TechCatalog.For(sim.Content);
        var goods = GoodsCatalog.For(sim.Content);
        ImmutableArray<string> Words(TechEffect[] fx) => fx.Select(e => tech.Describe(e, goods)).ToImmutableArray();
        var reviews = s.Ages.Reviews.Select(r => new ReviewView(r.Year, r.Powers.ToImmutableArray(), r.Lines.ToImmutableArray(),
            r.Ours.TryGetValue(nation, out var ours) ? ours.ToImmutableArray() : [], r.Owners.ToImmutableArray())).ToImmutableArray();
        var news = s.Ages.Events.TakeLast(12).Reverse().Select(e => $"{GameDate.FromDayNumber(e.Day).Year}   {e.Text}").ToImmutableArray();
        if (nation <= 0) return new(0, "", "", [], 0, 0, false, 1, 0, 0, 0, 0, 0, null, 0, 0, 0, [], 0, [], [], reviews, news);
        var n = s.Nation(nation);
        int era = n.Tech.Era;
        bool orbit = era >= AgeRules.Orbital || cat.OrbitTech < n.Tech.Known.Length && n.Tech.Known[cat.OrbitTech] || s.Ages.Stakes.Count > 0;
        var regimes = era < AgeRules.Ai ? [] : cat.Regimes.Select((r, i) => new RegimeRow(i, r.Name, r.Description, Words(cat.RegimeEffects[i]), r.Legitimacy, r.Approval, r.Risk,
            n.Age.Regime == i, AgeRules.RegimeProblem(sim, nation, i))).ToImmutableArray();
        var stakes = !orbit ? [] : cat.Stakes.Select((k, i) => new StakeRow(k.Id, k.Name, k.Description, Words(cat.StakeEffects[i]), AgeRules.Free(cat, s, i), k.Count,
            s.Ages.Stakes.Count(x => x.Kind == k.Id && x.Owner == nation), AgeRules.ClaimProblem(sim, nation, k.Id),
            s.Ages.Stakes.Where(x => x.Kind == k.Id && x.Owner != nation).GroupBy(x => x.Owner).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Take(6)
                .Select(g => new StakeHolder(g.Key, s.Nation(g.Key).Name, g.Count(), AgeRules.ContestChance(sim, nation, g.Key), AgeRules.ContestProblem(sim, nation, g.Key, k.Id))).ToImmutableArray())).ToImmutableArray();
        int lost = AgeRules.Lost(sim, nation);
        var offers = lost == 0 ? [] : land.Select(x => new LandRow(x, sim.Map.Province(x).Name, s.Nation(s.Province(x).Owner).Name, AgeRules.LandPrice(sim, x), AgeRules.LandProblem(sim, nation, x))).ToImmutableArray();
        var projects = tech.Projects.Select(d =>
        {
            var inst = TechActions.Instance(s, d.Index);
            int lead = inst is null ? 0 : inst.Completed ? inst.Leader : TechActions.Leading(inst);
            double paid = inst is null ? 0 : Math.Max(1e-9, inst.Paid.Values.Sum());
            return new AgeProjectRow(d.Index, d.Id, d.Name, inst is null ? "unstarted" : inst.Completed ? "complete" : "building", inst is null ? 0 : Math.Min(1, inst.Invested / d.Cost),
                inst?.Members.Contains(nation) == true, inst?.Pushing.Contains(nation) == true, lead > 0 ? s.Nation(lead).Name : "", lead > 0 ? inst!.Paid.GetValueOrDefault(lead) / paid : 0,
                inst is null ? 0 : inst.Paid.GetValueOrDefault(nation) / paid, TechActions.JoinProblem(sim, nation, d.Index), TechActions.StartProblem(sim, nation, d.Index), TechActions.PushProblem(sim, nation, d.Index));
        }).ToImmutableArray();
        return new(era, tech.Eras[era].Name, Rules[Math.Min(era, Rules.Length - 1)], regimes, n.Age.Failures, n.Economy.Workforce.Unemployment, n.Economy.Automation,
            n.Age.Water, n.Age.WaterLoss, n.Age.Works, cat.Water.WorksMax, n.Age.Building, AgeRules.WorksPrice(sim, n), era < AgeRules.Automation ? "early" : AgeRules.WorksProblem(sim, nation),
            AgeRules.Held(s, nation), AgeRules.OrbitLimit(sim, nation), AgeRules.OrbitPrice(sim, n), stakes, lost, offers, projects, reviews, news);
    }

    /// <summary>Empty land near us that could be bought, thinnest settled first.</summary>
    public static List<int> LandNearby(Simulation sim, int nation)
    {
        var s = sim.State;
        if (nation <= 0 || AgeRules.Lost(sim, nation) == 0) return [];
        double Density(int q) => s.Province(q).Population / Math.Max(1, sim.Map.Province(q).AreaKm2);
        return s.Provinces.Where(x => x.Owner == nation).SelectMany(x => Military.MilitaryModel.Neighbours(sim.Map, x.Id)).Distinct()
            .Where(q => s.Province(q).Owner > 0 && s.Province(q).Owner != nation && !s.Province(q).Flooded && s.Nation(s.Province(q).Owner).Capital != q)
            .OrderBy(Density).ThenBy(q => q).Take(4).ToList();
    }
}

/// <summary>Alerts for the rules of the age.</summary>
public sealed class AgePresentation : IPresentationSource
{
    public IEnumerable<Alert> Alerts(PresentationContext ctx)
    {
        var s = ctx.Sim.State;
        var cat = AgeCatalog.For(ctx.Sim.Content);
        if (ctx.Nation == 0 || !cat.On || s.Tech.EraReached.Length == 0) yield break;
        var n = s.Nation(ctx.Nation);
        int today = s.Clock.Date.DayNumber;
        var a = n.Age;
        if (a.FailureDay > 0 && today - a.FailureDay <= 60)
            yield return new Alert("age_failure", AlertSeverity.Warning, "The algorithms failed in public", $"It cost {cat.FailureLegitimacy:0} legitimacy. Ages (World F2) sets who decides.");
        if (s.Climate.StageDay > 0 && today - s.Climate.StageDay <= 90)
            yield return new Alert("age_climate", AlertSeverity.Warning, $"The world is {s.Climate.Temperature:0.0} degrees warmer", $"Climate stage {s.Climate.Stage}: Arctic sea lanes are {s.Climate.Stage * ctx.Sim.Content.Defines.GetDouble("climate.arctic_discount"):P0} cheaper to sail, the far north is opening, and low coasts and dry fields lose more.");
        if (a.AutomationDay > 0 && a.Water < 0.9)
            yield return new Alert("age_water", AlertSeverity.Warning, $"We have {a.Water:P0} of the water we need", $"It costs {a.WaterLoss:P1} of farm output and {(1 - a.Water) * cat.Water.Approval:0} approval. Build water works under Ages (World F2).");
        if (n.Economy.Workforce.Unemployment > cat.Jobs.AiPolicyAt && n.Economy.Workforce.Policy == Trade.EmploymentPolicy.None)
            yield return new Alert("age_jobs", AlertSeverity.Warning, $"Machines have taken {n.Economy.Workforce.Unemployment:P0} of all jobs", "Unrest grows until we retrain people or pay a basic income (Trade X, Workforce).");
        foreach (var q in s.Ages.Quarrels.Where(q => q.Against == ctx.Nation))
            yield return new Alert($"age_orbit_{q.By}", AlertSeverity.Warning, $"{s.Nation(q.By).Name} wants our place in orbit", "We now have a cause for war against them, until the quarrel is forgotten.", TargetNation: q.By);
        var free = Enumerable.Range(0, cat.Stakes.Count).Where(i => AgeRules.ClaimProblem(ctx.Sim, ctx.Nation, cat.Stakes[i].Id) is null).ToList();
        if (free.Count > 0) yield return new Alert("age_claim", AlertSeverity.Opportunity, "Places in orbit are free", $"We can still claim {string.Join(", ", free.Select(i => cat.Stakes[i].Name))}. Open Ages (World F2).");
        if (s.Ages.Reviews.Count > 0 && s.Ages.Reviews[^1].Year == s.Clock.Date.Year && s.Clock.Date.Month <= 2)
            yield return new Alert("age_review", AlertSeverity.Info, $"The world in {s.Ages.Reviews[^1].Year}", "A look back at the last decades is ready under Ages (World F2).");
    }
}
