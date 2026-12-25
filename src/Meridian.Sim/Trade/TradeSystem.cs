using Meridian.Sim.Affairs;
using Meridian.Sim.Economy;
using Meridian.Sim.Systems;

namespace Meridian.Sim.Trade;

/// <summary>Monthly, after the economy pulse: clears the world market (see <see cref="TradeModel"/>).</summary>
public sealed class TradeSystem : ISimSystem
{
    public string Name => "trade";

    public void OnMonth(Simulation sim)
    {
        TradeModel.For(sim).Clear(sim, dynamics: true);
        sim.State.EconomyRevision++;
    }
}

/// <summary>
/// Trade AI for every nation except the player's, every ai_trade.interval_months (staggered by nation id):
/// drops agreements with rivals; signs an agreement with the best non-rival supplier of its most pressing need
/// (shortages, then open-market imports, then strategic goods bought from rivals), dropping its weakest agreement
/// if all slots are used; and expands its own mines when short of a good it can dig.
/// The AI never offers agreements to the player (offers to the player arrive with diplomacy, Phase 7).
/// </summary>
public sealed class TradeAiSystem : ISimSystem
{
    public string Name => "trade_ai";

    public void OnDay(Simulation sim)
    {
        var s = sim.State;
        if (s.Market.Price.Length == 0) return;
        var p = TradeParams.For(sim.Content);
        foreach (var n in sim.Ai.Review(p.AiInterval, department: Departments.Trade))
        {
            Decide(sim, n.Id);
        }
    }

    /// <summary>One round of trade decisions for a nation.</summary>
    public static void Decide(Simulation sim, int nation)
    {
        var s = sim.State;
        var p = TradeParams.For(sim.Content);
        var cat = GoodsCatalog.For(sim.Content);
        var me = s.Nation(nation);
        var t = me.Trade;
        var price = s.Market.Price;

        // Never trade on agreement terms with a rival.
        foreach (var other in TradeActions.Partners(s.Market, nation).ToList())
            if (TradeActions.AreRivals(s, nation, other)) TradeActions.Cancel(s, nation, other);

        // Most pressing need.
        int need = -1;
        double needValue = 0;
        foreach (var g in cat.Goods)
        {
            int i = g.Index;
            double d = t.Demand[i];
            if (d <= 0) continue;
            double v = 0;
            if (t.Shortage[i] > p.AiShortageTrigger) v += 3 * d * t.Shortage[i] * price[i];
            double open = t.Imports[i] - t.AgreementImports[i];
            if (open / d > p.AiImportShareTrigger) v += open * price[i];
            if (g.Strategic && t.RivalShare[i] > p.AiMaxRivalShare) v += 2 * t.RivalShare[i] * d * price[i];
            if (g.Strategic && Departments.Arming(me, Departments.Trade)) v *= DepartmentParams.For(sim.Content).WarStrategic;
            v = new Utility(v, Weight: sim.Ai.Weight(me, g.Strategic ? me.Politics.Bias.Military : me.Politics.Bias.Agreements)).Score;
            if (v > needValue) { needValue = v; need = i; }
        }
        // Isolationist leaders keep fewer agreements; globalists and doves sign whenever there is a need.
        bool room = TradeActions.AgreementCount(s.Market, nation) < Math.Round(TradeActions.MaxAgreements(p, me.Economy) * Math.Min(1, me.Politics.Bias.Agreements));
        if (need >= 0 && room) TrySign(sim, p, nation, need);

        // Open mines when short of something the nation can dig.
        var e = me.Economy;
        if (e.DefaultMonthsLeft > 0 || e.Austerity > 0 || Departments.Saving(me, Departments.Trade)) return;
        double reserve = p.AiExpandTreasuryMonths * Departments.Reserve(sim, me, Departments.Trade);
        foreach (var g in cat.Goods)
        {
            if (g.Source != GoodSource.Deposits) continue;
            int i = g.Index;
            double d = t.Demand[i];
            if (d <= 0) continue;
            bool short_ = t.Shortage[i] > p.AiShortageTrigger || t.Imports[i] / d > p.AiExpandTrigger || price[i] > g.BasePrice * (1 + 2 * p.ExpandThreshold);
            if (!short_) continue;
            var (units, cost) = TradeActions.ExpandQuote(sim, nation, i);
            if (units <= 0) continue;
            if (e.Treasury - cost < reserve * Math.Max(0, e.Expenses)) continue;
            TradeActions.Expand(sim, nation, i);
            Departments.Note(sim, me, Departments.Trade, $"Opened new {g.Name} extraction.");
            break;
        }
    }

    private static void TrySign(Simulation sim, TradeParams p, int nation, int good)
    {
        var s = sim.State;
        var t = s.Nation(nation).Trade;
        var (best, bestScore) = BestSeller(sim, nation, good);
        if (best == 0) return;
        int max = TradeActions.MaxAgreements(p, s.Nation(nation).Economy);
        if (TradeActions.AgreementCount(s.Market, nation) >= max)
        {
            // Replace the weakest agreement if the new one is clearly worth more.
            double candidate = TradeActions.TradePotential(s, nation, best);
            int weakest = 0;
            double weakestValue = double.MaxValue;
            foreach (var other in TradeActions.Partners(s.Market, nation))
            {
                double v = t.Partners.FirstOrDefault(x => x.Nation == other)?.Total ?? 0;
                if (v < weakestValue) { weakestValue = v; weakest = other; }
            }
            if (weakest == 0 || weakestValue >= p.AiDropRatio * candidate) return;
            TradeActions.Cancel(s, nation, weakest);
            Departments.Note(sim, s.Nation(nation), Departments.Trade, $"Ended our agreement with {s.Nation(weakest).Name} to make room for a better one.");
        }
        TradeActions.Sign(s, nation, best);
        Ideas.NationalDrive.Act(sim, nation, x => x.DecisionTrade);
        Departments.Note(sim, s.Nation(nation), Departments.Trade, $"Signed a trade agreement with {s.Nation(best).Name} for {GoodsCatalog.For(sim.Content).Goods[good].Name}.");
        sim.Ai.Record(nation, "Trade", $"Sign with {s.Nation(best).Name}",
            $"Available supply of {GoodsCatalog.For(sim.Content).Goods[good].Name} after distance and concentration costs", new(bestScore));
    }

    /// <summary>The willing nation with the most to sell us of a good, counting distance and dependence on one partner (0 = none).</summary>
    public static (int Nation, double Score) BestSeller(Simulation sim, int nation, int good)
    {
        var s = sim.State;
        var p = TradeParams.For(sim.Content);
        var routes = TradeRoutes.For(sim);
        var t = s.Nation(nation).Trade;
        if (good >= t.Imports.Length) return (0, 0); // born this month
        double want = Math.Max(TradeActions.Need(t, good), t.Imports[good] - t.AgreementImports[good]);
        if (want <= 0) return (0, 0);
        int best = 0;
        double bestScore = 0;
        var current = new HashSet<int>(TradeActions.Partners(s.Market, nation));
        foreach (var b in s.Nations)
        {
            // The player answers proposals themselves.
            if (b.Id == nation || s.IsHuman(b.Id) || !b.Exists || b.Economy.Gdp <= 0) continue;
            if (current.Contains(b.Id) || TradeActions.AreRivals(s, nation, b.Id)) continue;
            double surplus = TradeActions.Surplus(b.Trade, good);
            if (surplus <= 0) continue;
            double km = routes.CostBetween(b.Id, nation);
            if (!double.IsFinite(km)) continue;
            double score = Math.Min(surplus, want) * Math.Exp(-km / p.GravityKm);
            // Do not lean on one partner for most of a good.
            if (t.TopSupplier[good] == b.Id && t.TopSupplierShare[good] > p.AiMaxPartnerShare) score *= 0.25;
            if (score <= bestScore) continue;
            if (Diplomacy.DiplomacyModel.SharedBlocs(s, nation, b.Id).Any(x => x.CommonMarket)) continue; // already trade freely
            if (TradeActions.Accepts(sim, nation, b.Id)) { bestScore = score; best = b.Id; }
        }
        return (best, bestScore);
    }
}
