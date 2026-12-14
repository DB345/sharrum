using System.Collections.Immutable;
using System.Globalization;
using Meridian.Sim.Core;
using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Technology;

/// <summary>Technology for the UI: the research top bar item, alerts, outliner sections, the tree and the tech panel data.</summary>
public sealed class TechPresentation : IPresentationSource
{
    private static string Money(double bn) => EconomyPresentation.Money(bn);
    private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);

    public IEnumerable<TopBarItem> TopBar(PresentationContext ctx)
    {
        var sim = ctx.Sim;
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        if (s.Tech.EraReached.Length == 0) yield break;
        if (ctx.Nation == 0)
        {
            int top = 0;
            for (int e = 0; e < s.Tech.EraReached.Length; e++) if (s.Tech.EraReached[e] > 0) top = e;
            var alive = s.Nations.Where(n => n.Exists).ToList();
            var lines = cat.Eras.Select(e => new BreakdownLine(e.Name, alive.Count(n => n.Tech.Era == e.Index))).ToImmutableArray();
            yield return new TopBarItem("era", "Era", top, new Breakdown("Nations by era", alive.Count, "N0", lines),
                Text: cat.Eras[top].Name, Hint: "The most advanced era any nation has reached.");
            yield break;
        }
        var n = s.Nation(ctx.Nation);
        var p = TechParams.For(sim.Content);
        var (pts, why) = TechModel.ResearchPoints(p, n);
        yield return new TopBarItem("research", "Research", pts, new Breakdown("Research points per year", pts, "N2", why.ToImmutableArray(), Additive: false),
            Text: $"{F(pts, "0.0")} RP · {cat.Eras[n.Tech.Era].Name}", Hint: $"{n.Tech.KnownCount} of {cat.Count} technologies known. Open the technology panel (K).");
    }

    public IEnumerable<Alert> Alerts(PresentationContext ctx)
    {
        var sim = ctx.Sim;
        var s = sim.State;
        if (ctx.Nation == 0 || s.Tech.EraReached.Length == 0) yield break;
        var cat = TechCatalog.For(sim.Content);
        var p = TechParams.For(sim.Content);
        var n = s.Nation(ctx.Nation);
        var nt = n.Tech;
        int today = s.Clock.Date.DayNumber;
        foreach (var ev in nt.Recent)
        {
            if (ev.Source == TechSource.Start || today - ev.Day > p.TechAlertDays) continue;
            var t = cat.Techs[ev.Tech];
            yield return new Alert($"tech_{t.Id}", AlertSeverity.Info, $"New technology: {t.Name}", How(s, ev) + ". " + t.Description, TargetNation: ctx.Nation);
        }
        if (nt.Era > 0 && today - nt.EraDay <= p.EraAlertDays)
            yield return new Alert($"era_{cat.Eras[nt.Era].Id}", AlertSeverity.Opportunity, $"We have entered the {cat.Eras[nt.Era].Name}",
                $"We know most of the technologies of the age before. Open the technology panel (K).");
        if (TechModel.ResearchSpending(n.Economy) <= 0)
            yield return new Alert("research_none", AlertSeverity.Warning, "No research", "Our research budget is zero, so we fall behind. Raise it in the budget (F).");
        foreach (var def in cat.Projects)
        {
            var inst = TechActions.Instance(s, def.Index);
            if (inst is { Completed: true } && today - inst.CompletedDay <= p.ProjectAlertDays)
                yield return new Alert($"project_done_{def.Id}", AlertSeverity.Info, $"{def.Name} complete",
                    inst.Members.Contains(ctx.Nation) ? $"Our joint project is finished; its benefits now apply to us. {def.Description}"
                                                       : $"Built by {inst.Members.Count} nations; we were not among them.");
            else if (inst is null && TechActions.StartProblem(sim, ctx.Nation, def.Index) is null)
                yield return new Alert($"project_start_{def.Id}", AlertSeverity.Opportunity, $"We can start {def.Name}",
                    $"{def.Description} Open the technology panel (K), World projects.");
            else if (inst is not null && TechActions.JoinProblem(sim, ctx.Nation, def.Index) is null && nt.Known[def.Unlock])
                yield return new Alert($"project_join_{def.Id}", AlertSeverity.Opportunity, $"{def.Name} is looking for partners",
                    $"{inst.Members.Count} nations are building it. Joining costs {F(def.Contribution * 100, "0.0#")}% of GDP a year. Open the technology panel (K), World projects.");
        }
    }

    public IEnumerable<OutlinerSection> Outliner(PresentationContext ctx)
    {
        var sim = ctx.Sim;
        var s = sim.State;
        if (s.Tech.EraReached.Length == 0) yield break;
        var cat = TechCatalog.For(sim.Content);
        if (ctx.Nation > 0)
        {
            var p = TechParams.For(sim.Content);
            var nt = s.Nation(ctx.Nation).Tech;
            double year = TechModel.Year(s);
            var rows = new List<OutlinerEntry>();
            for (int b = 0; b < cat.Branches.Count; b++)
            {
                int t = TechModel.CurrentTarget(cat, p, s.Tech, nt, b, year);
                if (t < 0 || nt.Focus[b] <= 0) continue;
                double cost = TechModel.CostValue(p, s.Tech, cat.Techs[t], year);
                rows.Add(new OutlinerEntry($"{cat.Branches[b].Name}: {cat.Techs[t].Name}", F(Math.Min(1, nt.Progress[b] / cost), "P0")));
            }
            yield return new OutlinerSection("research", "Research", rows.ToImmutableArray());
        }
        var projects = s.Tech.Projects.Where(x => !x.Completed)
            .Select(x => new OutlinerEntry(cat.Projects[x.Project].Name, $"{F(Math.Min(1, x.Invested / cat.Projects[x.Project].Cost), "P0")} · {x.Members.Count} nations"))
            .ToImmutableArray();
        yield return new OutlinerSection("projects", "World projects", projects);
    }

    private static string How(GameState s, TechEvent ev) => ev.Source switch
    {
        TechSource.Research => "Researched",
        TechSource.License => $"Licensed from {s.Nation(ev.Other).Name}",
        TechSource.Gift => $"A gift from {s.Nation(ev.Other).Name}",
        TechSource.Project => "From a world project",
        TechSource.Espionage => $"Stolen from {s.Nation(ev.Other).Name}",
        _ => "Known in 1999",
    };

    // ------------------------------------------------------------------ snapshot data

    public static TechTree Tree(Simulation sim)
    {
        var cat = TechCatalog.For(sim.Content);
        var goods = GoodsCatalog.For(sim.Content);
        return new TechTree(
            cat.Branches.Select(b => new BranchInfo(b.Id, b.Name, b.Color, b.Techs.ToImmutableArray())).ToImmutableArray(),
            cat.Eras.Select(e => new EraInfo(e.Id, e.Name, e.Start)).ToImmutableArray(),
            cat.Techs.Select(t => new TechInfo(t.Index, t.Id, t.Name, t.Branch, t.Year, t.Era, t.Military, t.Requires.ToImmutableArray(),
                t.Effects.Select(e => cat.Describe(e, goods)).ToImmutableArray(), t.Description)).ToImmutableArray(),
            cat.Projects.Select(p => new ProjectInfo(p.Index, p.Id, p.Name, p.Unlock, p.Cost, p.MinYears, p.Contribution,
                p.Effects.Select(e => cat.Describe(e, goods)).Concat(p.Grants.Select(g => $"Members get {cat.Techs[g].Name}")).ToImmutableArray(),
                p.Grants.ToImmutableArray(), p.Description)).ToImmutableArray());
    }

    public static TechWorldSnapshot? World(Simulation sim, int player)
    {
        var s = sim.State;
        if (s.Tech.EraReached.Length == 0) return null;
        var cat = TechCatalog.For(sim.Content);
        var rows = cat.Projects.Select(def =>
        {
            var inst = TechActions.Instance(s, def.Index);
            string? start = player > 0 ? TechActions.StartProblem(sim, player, def.Index) : "Observing.";
            string? join = player > 0 ? TechActions.JoinProblem(sim, player, def.Index) : "Observing.";
            if (inst is null)
                return new WorldProjectRow(def.Index, "unstarted", "", ImmutableArray<string>.Empty, 0, def.Cost, 0, 0, false, start, join, 0);
            string status = inst.Completed ? "complete" : inst.Invested >= def.Cost ? "funded" : "building";
            bool member = inst.Members.Contains(player);
            double ours = member && status == "building" && player > 0 ? def.Contribution * s.Nation(player).Economy.Gdp : 0;
            return new WorldProjectRow(def.Index, status, s.Nation(inst.Founder).Name, inst.Members.Select(m => s.Nation(m).Name).ToImmutableArray(),
                inst.Invested, def.Cost, GameDate.FromDayNumber(inst.StartDay).Year, inst.Completed ? GameDate.FromDayNumber(inst.CompletedDay).Year : 0,
                member, start, join, ours);
        }).ToImmutableArray();
        return new TechWorldSnapshot(
            s.Nations.Select(n => n.Tech.Era).Prepend(0).ToImmutableArray(),
            s.Nations.Select(n => n.Tech.KnownCount).Prepend(0).ToImmutableArray(),
            s.Tech.EraReached.ToImmutableArray(), rows, s.Tech.Flags.ToImmutableArray());
    }

    public static PlayerTech? Player(Simulation sim, int nation)
    {
        var s = sim.State;
        if (nation <= 0 || s.Tech.EraReached.Length == 0) return null;
        var cat = TechCatalog.For(sim.Content);
        var p = TechParams.For(sim.Content);
        var n = s.Nation(nation);
        var nt = n.Tech;
        double year = TechModel.Year(s);
        var (pts, why) = TechModel.ResearchPoints(p, n);

        var focus = TechModel.EffectiveFocus(cat, p, s.Tech, nt, year);
        var branches = new List<BranchResearch>();
        for (int b = 0; b < cat.Branches.Count; b++)
        {
            int t = TechModel.CurrentTarget(cat, p, s.Tech, nt, b, year);
            if (t < 0) { branches.Add(new BranchResearch(b, -1, false, nt.Progress[b], 0, null, nt.Focus[b], double.PositiveInfinity)); continue; }
            var (cost, lines) = TechModel.Cost(p, s.Tech, cat.Techs[t], year);
            double perMonth = pts / 12 * focus[b];
            double left = Math.Max(0, cost - nt.Progress[b]);
            branches.Add(new BranchResearch(b, t, nt.Target[b] == t, nt.Progress[b], cost,
                new Breakdown($"Cost of {cat.Techs[t].Name} (research points)", cost, "N1", lines.ToImmutableArray(), Additive: false),
                nt.Focus[b], perMonth > 0 ? left / perMonth : double.PositiveInfinity));
        }

        var options = new List<TechOption>();
        foreach (var t in cat.Techs)
        {
            if (!TechModel.Available(t, nt)) continue;
            var (cost, lines) = TechModel.Cost(p, s.Tech, t, year);
            var (seller, price) = TechActions.LicenseQuote(sim, nation, t.Index);
            options.Add(new TechOption(t.Index, cost, new Breakdown($"Cost of {t.Name} (research points)", cost, "N1", lines.ToImmutableArray(), Additive: false),
                seller, seller > 0 ? s.Nation(seller).Name : "", price));
        }

        // Gift candidates: trade agreement partners and largest trade partners.
        var targets = TradeActions.Partners(s.Market, nation).Concat(n.Trade.Partners.Select(x => x.Nation)).Distinct().OrderBy(x => x).ToList();
        var gifts = new List<GiftOption>();
        foreach (var other in targets)
        {
            if (!s.Nation(other).Exists) continue;
            var techs = cat.Techs.Where(t => TechActions.GiftProblem(sim, nation, other, t.Index) is null).Select(t => t.Index).ToImmutableArray();
            if (techs.Length > 0) gifts.Add(new GiftOption(other, s.Nation(other).Name, techs));
        }

        var recent = nt.Recent.AsEnumerable().Reverse()
            .Select(ev => new TechEventRow(ev.Tech, cat.Techs[ev.Tech].Name, GameDate.FromDayNumber(ev.Day), How(s, ev))).ToImmutableArray();
        return new PlayerTech(nation, nt.Era, pts, new Breakdown("Research points per year", pts, "N2", why.ToImmutableArray(), Additive: false),
            TechModel.YearsBehind(cat, nt, year), nt.Known.ToImmutableArray(), branches.ToImmutableArray(), options.ToImmutableArray(),
            gifts.ToImmutableArray(), recent);
    }
}
