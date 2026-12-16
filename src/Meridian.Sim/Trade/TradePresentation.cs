using System.Collections.Immutable;
using System.Globalization;
using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Trade;

/// <summary>What the client shows about trade: the oil price and trade balance in the top bar, shortage and dependency alerts, agreements in the outliner, and the trade panel's data.</summary>
public sealed class TradePresentation : IPresentationSource
{
    private (int Nation, long Revision) _cachedFor = (-1, -1);
    private TopBarItem[] _topBar = Array.Empty<TopBarItem>();
    private Alert[] _alerts = Array.Empty<Alert>();
    private OutlinerSection[] _outliner = Array.Empty<OutlinerSection>();

    private static string Pct(double v) => v.ToString("P0", CultureInfo.InvariantCulture);
    private static string Money(double bn) => EconomyPresentation.Money(bn);

    public IEnumerable<TopBarItem> TopBar(PresentationContext ctx) { Refresh(ctx); return _topBar; }
    public IEnumerable<Alert> Alerts(PresentationContext ctx) { Refresh(ctx); return _alerts; }
    public IEnumerable<OutlinerSection> Outliner(PresentationContext ctx) { Refresh(ctx); return _outliner; }

    private void Refresh(PresentationContext ctx)
    {
        if (_cachedFor == (ctx.Nation, ctx.EconomyRevision)) return;
        _cachedFor = (ctx.Nation, ctx.EconomyRevision);
        var sim = ctx.Sim;
        if (sim.State.Market.Price.Length == 0) return;
        _topBar = TopBarItems(sim, ctx.Nation).ToArray();
        _alerts = ctx.Nation == 0 ? Array.Empty<Alert>() : NationAlerts(sim, ctx.Nation).ToArray();
        _outliner = ctx.Nation == 0 ? Array.Empty<OutlinerSection>() : new[] { AgreementsSection(sim, ctx.Nation) };
    }

    private static IEnumerable<TopBarItem> TopBarItems(Simulation sim, int nation)
    {
        var cat = GoodsCatalog.For(sim.Content);
        var m = sim.State.Market;
        int oil = cat.IndexOf("oil");
        if (oil >= 0)
        {
            var lines = cat.Goods.Select(g => new BreakdownLine($"{g.Name} (1999 = 100)", 100 * m.Price[g.Index] / g.BasePrice)).ToImmutableArray();
            double idx = 100 * m.Price[oil] / cat.Goods[oil].BasePrice;
            yield return new TopBarItem("oil", "Oil", idx, new Breakdown("World prices (1999 = 100)", idx, "N0", lines, Additive: false),
                Hint: "World oil price, 1999 = 100. Hover for every good.");
        }
        if (nation == 0) yield break;
        var t = sim.State.Nation(nation).Trade;
        var e = sim.State.Nation(nation).Economy;
        double balance = t.ExportValue - t.ImportValue;
        var shortages = t.Shortage;
        var p = TradeParams.For(sim.Content);
        var missing = cat.Goods.Where(g => shortages[g.Index] > p.ShortageAlert)
            .Select(g => new BreakdownLine(g.Name, shortages[g.Index])).ToImmutableArray();
        yield return new TopBarItem("shortages", "Shortages", missing.Length,
            new Breakdown("Unmet share of demand", missing.Length, "P1", missing, false),
            Hint: missing.Length == 0 ? "No major shortages." : "Open Trade to review suppliers and agreements.");
        yield return new TopBarItem("trade", "Trade", balance, TradeEffect(t, e), Text: (balance >= 0 ? "+" : "") + Money(balance),
            Hint: "Goods exports minus imports per year. Open the trade panel (X).");
    }

    /// <summary>How trade moves GDP: terms of trade minus import costs, with exports and imports for context.</summary>
    public static Breakdown TradeEffect(NationTrade t, NationEconomy e) => new("Trade's effect on GDP (billions per year)", t.TermsOfTrade - t.ImportCosts + e.Workforce.Savings, "N1",
        ImmutableArray.Create(
            new BreakdownLine("Offshoring savings", e.Workforce.Savings),
            new BreakdownLine("Prices above 1999 on what we sell net", t.TermsOfTrade),
            new BreakdownLine("Spot premiums and shipping on imports", -t.ImportCosts)));

    private static IEnumerable<Alert> NationAlerts(Simulation sim, int nation)
    {
        var p = TradeParams.For(sim.Content);
        var cat = GoodsCatalog.For(sim.Content);
        var s = sim.State;
        var t = s.Nation(nation).Trade;
        var n = s.Nation(nation);
        foreach (var f in n.Economy.Workforce.Abroad)
            if (f.Sector != IndustrySector.ConsumerGoods && WorkforceSystem.Rival(n, s.Nation(f.Host)))
                yield return new Alert($"factory_{f.Sector}", AlertSeverity.Warning, $"{f.Sector} production in a rival",
                    $"An embargo by {s.Nation(f.Host).Name} would interrupt production. Reshore in Trade → Workforce.");
        foreach (var g in cat.Goods)
        {
            int i = g.Index;
            if (t.Shortage[i] > p.ShortageAlert)
            {
                bool food = g.Stability < 0;
                yield return new Alert($"trade_short_{g.Id}", food || t.Shortage[i] > 0.15 ? AlertSeverity.Danger : AlertSeverity.Warning,
                    $"{g.Name} shortage", $"We are {Pct(t.Shortage[i])} short of {g.Name.ToLowerInvariant()}. " +
                    (food ? "Hunger is hurting stability. " : "Output that needs it is falling. ") +
                    "Sign trade agreements with exporters (they serve partners first) or expand our own production.");
            }
            if (g.Strategic && t.RivalShare[i] > p.AiMaxRivalShare)
                yield return new Alert($"trade_rival_{g.Id}", AlertSeverity.Warning, $"{g.Name} from a rival",
                    $"{Pct(t.RivalShare[i])} of our {g.Name.ToLowerInvariant()} comes from rivals. A war or embargo would cut it off.");
        }
        int max = TradeActions.MaxAgreements(p, s.Nation(nation).Economy);
        int used = TradeActions.AgreementCount(s.Market, nation);
        double open = 0, total = 0;
        foreach (var g in cat.Goods) { open += (t.Imports[g.Index] - t.AgreementImports[g.Index]) * s.Market.Price[g.Index]; total += t.Imports[g.Index] * s.Market.Price[g.Index]; }
        if (used < max && total > 0 && open > 0.3 * total)
            yield return new Alert("trade_slots", AlertSeverity.Opportunity, "Trade agreements available",
                $"{max - used} of {max} agreement slots are free and {Pct(open / total)} of our imports pay spot-market premiums. Open the trade panel (X).");
    }

    private static OutlinerSection AgreementsSection(Simulation sim, int nation)
    {
        var s = sim.State;
        var t = s.Nation(nation).Trade;
        var entries = TradeActions.Partners(s.Market, nation).Select(o =>
        {
            var v = t.Partners.FirstOrDefault(x => x.Nation == o);
            return new OutlinerEntry(s.Nation(o).Name, v is null ? "little trade" : $"{Money(v.Total)} a year", s.Nation(o).Capital);
        }).ToImmutableArray();
        return new OutlinerSection("trade", "Trade agreements", entries);
    }

    /// <summary>The world market and every deposit.</summary>
    public static MarketSnapshot Market(Simulation sim, int player)
    {
        var cat = GoodsCatalog.For(sim.Content);
        var s = sim.State;
        var m = s.Market;
        var goods = cat.Goods.Select(g => new MarketGood(g.Index, g.Id, g.Name, g.Color, g.Strategic, g.Source == GoodSource.Deposits,
            m.Price[g.Index], g.BasePrice, m.Supply[g.Index], m.Demand[g.Index], m.Traded[g.Index], m.Unmet[g.Index],
            s.Nations.Count(n => n.Exists && n.Trade.Shortage.Length > g.Index && n.Trade.Shortage[g.Index] > 0.02))).ToImmutableArray();
        var chokes = sim.Map.Chokepoints.Select((c, i) =>
        {
            var owners = c.ControllingProvinces.Select(pid => s.Province(pid).Owner).Where(o => o > 0).Distinct().OrderBy(o => o)
                .Select(o => s.Nation(o).Name);
            double exposure = player > 0 && s.Nation(player).Trade.ChokepointExposure.Length > i ? s.Nation(player).Trade.ChokepointExposure[i] : 0;
            return new ChokepointRow(c.Id, c.Name, m.ChokepointTraffic.Length > i ? m.ChokepointTraffic[i] : 0,
                m.ClosedChokepoints.Contains(c.Id), string.Join(", ", owners), exposure);
        }).ToImmutableArray();
        var deposits = new List<ProvinceDeposit>();
        foreach (var ps in s.Provinces)
            foreach (var d in ps.Deposits)
                deposits.Add(new ProvinceDeposit(ps.Id, d.Good, d.Capacity, (cat.Deposit(ps.Id, d.Good)?.Potential ?? d.Capacity) * m.PotentialFactor
                    * (ps.Owner > 0 ? Technology.TechModel.Extraction(s.Nation(ps.Owner).Tech) : 1)));
        return new MarketSnapshot(goods, chokes, deposits.ToImmutableArray(), m.Agreements.Count);
    }

    /// <summary>The player's trade view; null while observing.</summary>
    public static PlayerTrade? Player(Simulation sim, int nation)
    {
        if (nation == 0 || sim.State.Market.Price.Length == 0) return null;
        var s = sim.State;
        var p = TradeParams.For(sim.Content);
        var cat = GoodsCatalog.For(sim.Content);
        var me = s.Nation(nation);
        var t = me.Trade;
        var routes = TradeRoutes.For(sim);

        var goods = cat.Goods.Select(g =>
        {
            int i = g.Index;
            var (units, cost) = g.Source == GoodSource.Deposits ? TradeActions.ExpandQuote(sim, nation, i) : (0, 0);
            int top = t.TopSupplier[i];
            return new PlayerGood(i, t.Capacity[i], t.Production[i], t.Demand[i], t.Imports[i], t.Exports[i], t.AgreementImports[i], t.Shortage[i],
                top, top > 0 ? s.Nation(top).Name : "", t.TopSupplierShare[i], t.RivalShare[i], units, cost);
        }).ToImmutableArray();

        var agreed = TradeActions.Partners(s.Market, nation).ToHashSet();
        var partnerIds = t.Partners.Select(x => x.Nation).Concat(agreed).Distinct().ToList();
        var paths = routes.PathsFrom(nation, partnerIds);
        var partners = partnerIds.Select(o =>
        {
            var v = t.Partners.FirstOrDefault(x => x.Nation == o);
            return new PlayerPartner(o, s.Nation(o).Name, v?.Exports ?? 0, v?.Imports ?? 0, agreed.Contains(o), TradeActions.AreRivals(s, nation, o),
                routes.CostBetween(nation, o), paths[o].ToImmutableArray());
        }).OrderByDescending(x => x.Exports + x.Imports).ThenBy(x => x.Nation).ToImmutableArray();

        var candidates = s.Nations.Where(b => b.Exists && b.Id != nation && b.Economy.Gdp > 0 && !agreed.Contains(b.Id))
            .Select(b => (b, pot: TradeActions.TradePotential(s, nation, b.Id)))
            .Where(x => x.pot > 0)
            .OrderByDescending(x => x.pot).ThenBy(x => x.b.Id).Take(12)
            .Select(x =>
            {
                var lines = TradeActions.Acceptance(sim, nation, x.b.Id);
                double score = lines.Sum(l => l.Value);
                return new AgreementCandidate(x.b.Id, x.b.Name, x.pot, score > 0,
                    new Breakdown($"{x.b.Name} would {(score > 0 ? "accept" : "refuse")} (needs more than 0)", score, "+0.00;-0.00;0.00",
                        lines.Select(l => new BreakdownLine(l.Label, l.Value)).ToImmutableArray()));
            }).ToImmutableArray();

        return new PlayerTrade(nation, goods, partners, candidates, agreed.Count, TradeActions.MaxAgreements(p, me.Economy),
            me.Rivals.Select(r => s.Nation(r).Name).ToImmutableArray(), t.ExportValue, t.ImportValue, t.Openness(me.Economy.Gdp), TradeEffect(t, me.Economy));
    }
}
