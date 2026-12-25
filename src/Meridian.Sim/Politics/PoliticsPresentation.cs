using System.Collections.Immutable;
using System.Globalization;
using Meridian.Sim.Core;
using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;
using Meridian.Sim.World;

namespace Meridian.Sim.Politics;

/// <summary>Politics for the UI: the approval top bar item, alerts, the agenda and demands outliner, and the politics panel data.</summary>
public sealed class PoliticsPresentation : IPresentationSource
{
    private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
    private static string DemandLabel(DemandDef d, FactionState f, NationState n)
    {
        if (d.Kind is not ("military" or "tax" or "social" or "research" or "development")) return d.Text;
        double now = PoliticsModel.DemandMeasure(new EnergyCatalogLookup(-1), n, d);
        return $"{d.Text} {(d.Amount < 0 ? "≤" : "≥")}{F((f.DemandBaseline + d.Amount) * 100, "0.##")}% (now {F(now * 100, "0.##")}%)";
    }
    private static GameDate Date(int day) => GameDate.FromDayNumber(Math.Max(1, day));
    private static ImmutableArray<BreakdownLine> Lines(IEnumerable<(string Label, double Value)> l) => l.Select(x => new BreakdownLine(x.Label, x.Value)).ToImmutableArray();

    private static bool Ready(Simulation sim, int nation)
        => nation > 0 && nation <= sim.State.Nations.Count && sim.State.Nation(nation).Exists && sim.State.Nation(nation).Politics.Factions.Count > 0;

    public IEnumerable<TopBarItem> TopBar(PresentationContext ctx)
    {
        var sim = ctx.Sim;
        if (!Ready(sim, ctx.Nation)) yield break;
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var n = sim.State.Nation(ctx.Nation);
        var np = n.Politics;
        var lines = PoliticsModel.ApprovalTarget(cat, p, EconomyParams.For(sim.Content), n);
        yield return new TopBarItem("approval", "Approval", np.Approval,
            new Breakdown("Approval moves toward (0-100)", PoliticsModel.Clamp100(PoliticsModel.Sum(lines)), "N0", Lines(lines)), "N0",
            Text: $"{cat.Governments[np.Government].Name} · {F(np.Approval, "0")}%",
            Hint: $"Legitimacy {F(np.Legitimacy, "0")}. Leader: {np.Leader.Name}. Open politics (I).");
    }

    public IEnumerable<Alert> Alerts(PresentationContext ctx)
    {
        var sim = ctx.Sim;
        if (!Ready(sim, ctx.Nation)) yield break;
        var s = sim.State;
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var n = s.Nation(ctx.Nation);
        var np = n.Politics;
        int today = s.Clock.Date.DayNumber;
        foreach (var f in np.Factions)
        {
            var def = cat.Factions[f.Faction];
            if (f.Demand >= 0)
                yield return new Alert($"demand_{def.Id}", AlertSeverity.Warning, $"{def.Name} demand",
                    $"The {def.Name.ToLowerInvariant()} want us to: {DemandLabel(cat.Demands[f.Demand], f, n).ToLowerInvariant()}, by {Date(f.DemandDeadline)}. Meeting it pleases them; ignoring it angers them (I).", TargetNation: ctx.Nation);
            if (f.Satisfaction < p.FactionProtestSatisfaction)
                yield return new Alert($"protest_{def.Id}", AlertSeverity.Danger, $"{def.Name} protest",
                    $"The {def.Name.ToLowerInvariant()} are furious (satisfaction {F(f.Satisfaction, "0")}). Unhappy factions cost stability{(def.Elite ? " and could back a coup" : "")} (I).", TargetNation: ctx.Nation);
        }
        if (np.NextElectionDay > 0 && np.NextElectionDay - today <= p.ElectionAlertDays)
            yield return new Alert("election", AlertSeverity.Info, "Election coming",
                $"Voters go to the polls on {Date(np.NextElectionDay)}. Our approval is {F(np.Approval, "0")}% (I).", TargetNation: ctx.Nation);
        var (coup, _) = PoliticsModel.CoupRisk(cat, p, n);
        if (coup * 12 > 0.05)
            yield return new Alert("coup_risk", AlertSeverity.Danger, "Coup risk",
                $"A {F(coup * 1200, "0")}% yearly chance the army takes over. Keep the military and security services content (I).", TargetNation: ctx.Nation);
        if (np.RevolutionMonths > 0)
            yield return new Alert("revolution_risk", AlertSeverity.Danger, "Revolutionary mood",
                $"Approval and stability are low enough for revolution ({np.RevolutionMonths} of {p.RevolutionMonths} months). Raise approval or stability.", TargetNation: ctx.Nation);
        int rebelling = s.Provinces.Count(x => x.Owner == n.Id && x.Separatism >= p.SepRebellionThreshold);
        if (rebelling > 0)
            yield return new Alert("separatism", AlertSeverity.Warning, "Separatist rebellion",
                $"{rebelling} provinces want independence (separatism {F(p.SepRebellionThreshold, "0")}+). Stability, legitimacy and prosperity calm them (map mode B).");
        foreach (var a in np.Agenda)
            if (a.DeadlineDay - today < 180)
            {
                var g = cat.Goals[a.Goal];
                yield return new Alert($"agenda_{g.Id}", AlertSeverity.Warning, "Agenda deadline",
                    $"{np.Leader.Name} promised to {g.Name.ToLowerInvariant()} by {Date(a.DeadlineDay)}. Failing costs legitimacy and approval (I).");
            }
        foreach (var e in s.Politics.Events)
            if (e.Nation == n.Id && today - e.Day <= p.EventAlertDays && e.Kind is "coup" or "backslide" or "revolution" or "collapse" or "independence" or "reform" or "settled")
                yield return new Alert($"event_{e.Kind}_{e.Day}", AlertSeverity.Info, Title(e.Kind), CampaignReport.Narrative(sim.Content, e.Kind, e.Text), TargetNation: n.Id);
        foreach (var e in s.Politics.Events)
            if (e.Nation != n.Id && e.Kind == "independence" && today - e.Day <= p.EventAlertDays)
                yield return new Alert($"event_{e.Kind}_{e.Day}_{e.Nation}", AlertSeverity.Info, "A new nation", CampaignReport.Narrative(sim.Content, e.Kind, e.Text), TargetNation: e.Nation);
    }

    private static string Title(string kind) => kind switch
    {
        "coup" => "Coup d'état", "backslide" => "Democracy suspended", "revolution" => "Revolution", "collapse" => "Government collapse", "independence" => "Independence",
        "reform" => "Reform", "settled" => "New government", _ => "Politics",
    };

    public IEnumerable<OutlinerSection> Outliner(PresentationContext ctx)
    {
        var sim = ctx.Sim;
        if (!Ready(sim, ctx.Nation)) yield break;
        var cat = PoliticsCatalog.For(sim.Content);
        var n = sim.State.Nation(ctx.Nation);
        var np = n.Politics;
        var rows = np.Agenda.Select(a =>
        {
            var g = cat.Goals[a.Goal];
            double prog = PoliticsModel.Progress(g.Kind, g.Amount, a.Baseline, PoliticsModel.Measure(sim, n, g.Kind, g.Faction));
            return new OutlinerEntry(g.Name, F(prog, "P0"));
        }).Concat(np.Factions.Where(f => f.Demand >= 0).Select(f => new OutlinerEntry($"{cat.Factions[f.Faction].Name}: {DemandLabel(cat.Demands[f.Demand], f, n)}", Date(f.DemandDeadline).ToString())))
            .ToImmutableArray();
        yield return new OutlinerSection("politics", "Agenda and demands", rows);
    }

    // ------------------------------------------------------------------ snapshot data

    public static PoliticsWorldSnapshot? World(Simulation sim)
    {
        var s = sim.State;
        if (s.Nations.All(n => n.Politics.Factions.Count == 0)) return null;
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var govs = cat.Governments.Select(g => new GovernmentInfo(g.Index, g.Id, g.Name, g.Color, g.Elections, g.Description)).ToImmutableArray();
        return new PoliticsWorldSnapshot(govs,
            s.Nations.Select(n => n.Exists ? n.Politics.Government : -1).Prepend(-1).ToImmutableArray(),
            s.Nations.Select(n => n.Exists ? n.Politics.Leader.Name : "").Prepend("").ToImmutableArray(),
            s.Nations.Select(n => n.Exists ? n.Politics.Approval : 0).Prepend(0).ToImmutableArray(),
            s.Nations.Select(n => n.Exists ? n.Politics.Legitimacy : 0).Prepend(0).ToImmutableArray(),
            s.Provinces.Select(x => x.Separatism).ToImmutableArray(),
            s.Politics.Events.AsEnumerable().Reverse().Select(e => new PoliticalEventRow(Date(e.Day), e.Nation, e.Kind, CampaignReport.Narrative(sim.Content, e.Kind, e.Text))).ToImmutableArray(),
            p.SepRebellionThreshold,
            s.Nations.Select(n => n.Exists && Leaders.Temperament(LeaderCatalog.For(sim.Content), n.Politics.Leader) is { } t ? t.Name.ToLowerInvariant() : "").Prepend("").ToImmutableArray());
    }

    public static PlayerPolitics? Player(Simulation sim, int nation)
    {
        if (!Ready(sim, nation)) return null;
        var s = sim.State;
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var ep = EconomyParams.For(sim.Content);
        var n = s.Nation(nation);
        var np = n.Politics;
        var g = cat.Governments[np.Government];
        var appr = PoliticsModel.ApprovalTarget(cat, p, ep, n);
        var legit = PoliticsModel.LegitimacyTarget(cat, p, n);
        double avgSep = PoliticsActions.AverageSeparatism(s, n.Id);
        var factions = np.Factions.Select((f, i) =>
        {
            var def = cat.Factions[f.Faction];
            var sat = PoliticsModel.SatisfactionTarget(cat, ep, s, n, f, avgSep);
            return new FactionRow(def.Id, def.Name, def.Color, f.Influence, f.Satisfaction,
                new Breakdown($"{def.Name} satisfaction moves toward", PoliticsModel.Clamp100(PoliticsModel.Sum(sat)), "N0", Lines(sat)),
                f.Demand >= 0 ? DemandLabel(cat.Demands[f.Demand], f, n) : null, Date(f.DemandDeadline), f.Party, f.VoteShare, i == np.Ruling, i == np.Partner, def.Elite);
        }).ToImmutableArray();
        var agenda = np.Agenda.Select(a =>
        {
            var gd = cat.Goals[a.Goal];
            return new GoalRow(gd.Name, gd.Description, PoliticsModel.Progress(gd.Kind, gd.Amount, a.Baseline, PoliticsModel.Measure(sim, n, gd.Kind, gd.Faction)), Date(a.DeadlineDay));
        }).ToImmutableArray();
        var plan = np.Plan.Select(x =>
        {
            var t = cat.PlanTargets[x.Target];
            return new GoalRow(t.Name, PlanText(t), PoliticsModel.Progress(t.Kind, t.Amount, x.Baseline, PoliticsModel.Measure(sim, n, t.Kind)), Date(np.PlanEndDay));
        }).ToImmutableArray();
        var (coup, coupLines) = PoliticsModel.CoupRisk(cat, p, n);
        var reforms = cat.Governments.Select(x => new PoliticsOption(x.Id, x.Name, x.Description,
            x.Index == np.Government ? null : PoliticsCommands.ReformBlocked(sim, n, x.Index), x.Index == np.Government)).ToImmutableArray();
        var council = PoliticsCommands.Council(sim, n);
        var models = cat.EconomicModels.Select(m => new PoliticsOption(m.Id, m.Name, m.Description,
            m.Index == np.EconomicModel ? null : council, m.Index == np.EconomicModel)).ToImmutableArray();
        string? planProblem = !g.Plans ? "Only one-party states run five-year plans."
            : s.Clock.Date.DayNumber - (np.PlanEndDay - p.PlanYears * 365) > 365 ? "The plan can only be changed in its first year." : null;
        var targets = cat.PlanTargets.Select(t => new PoliticsOption(t.Id, t.Name, PlanText(t), planProblem, np.Plan.Any(x => x.Target == t.Index))).ToImmutableArray();
        var leaderTraits = PoliticsModel.Traits(cat, np).Select(t => new TraitRow(t.Name, t.Description)).ToImmutableArray();
        return new PlayerPolitics(nation, g.Id, g.Name, g.Description, cat.EconomicModels[np.EconomicModel].Name,
            np.Legitimacy, new Breakdown("Legitimacy moves toward (0-100)", PoliticsModel.Clamp100(PoliticsModel.Sum(legit)), "N0", Lines(legit)),
            np.Approval, new Breakdown("Approval moves toward (0-100)", PoliticsModel.Clamp100(PoliticsModel.Sum(appr)), "N0", Lines(appr)),
            np.MediaControl, np.ImmigrationPolicy, np.ImmigrantShare, np.Immigrants, np.Emigrants,
            np.Leader.Name, s.Clock.Date.Year - np.Leader.BirthYear, np.Leader.Faction >= 0 ? cat.Factions[np.Leader.Faction].Name : "Independent",
            np.Leader.Terms, g.TermLimit, leaderTraits, agenda, factions, g.Elections, Date(np.NextElectionDay), Date(np.LastElectionDay),
            coup * 12, new Breakdown("Coup chance this month (factors)", coup, "P2", Lines(coupLines), Additive: false),
            np.RevolutionMonths, p.RevolutionMonths, plan, Date(np.PlanEndDay), g.Plans, reforms, models, targets,
            council, s.Provinces.Count(x => x.Owner == nation && x.Separatism >= p.SepRebellionThreshold), avgSep);
    }

    private static string PlanText(PlanTargetDef t) => t.Kind switch
    {
        "techs_learned" => $"Learn {t.Amount:0} technologies.",
        "debt_cut" => $"Cut debt by {t.Amount * 100:0}% of GDP.",
        _ => $"Raise it by {t.Amount * 100:0}% within the plan.",
    };
}
