using Meridian.Sim.Economy;
using Meridian.Sim.World;

namespace Meridian.Sim.Trade;

/// <summary>Trade agreements and mine expansion: rules shared by player commands, the AI and the UI.</summary>
public static class TradeActions
{
    public static int MaxAgreements(TradeParams p, NationEconomy e) => (int)Math.Round(p.MaxAgreements.At(e.Modernization));

    public static int AgreementCount(MarketState m, int nation) => m.Agreements.Count(a => a.Involves(nation));

    public static bool HasAgreement(MarketState m, int a, int b)
    {
        var (x, y) = a < b ? (a, b) : (b, a);
        return m.Agreements.Any(t => t.A == x && t.B == y);
    }

    public static IEnumerable<int> Partners(MarketState m, int nation)
        => m.Agreements.Where(a => a.Involves(nation)).Select(a => a.Other(nation)).OrderBy(x => x);

    /// <summary>Hostile rivals: a military rivalry either way. Economic and technology rivals still trade, link grids and sign treaties.</summary>
    public static bool AreRivals(GameState s, int a, int b) => Diplomacy.DiplomacyModel.MilitaryRivals(s, a, b);

    public static void Sign(GameState s, int a, int b)
    {
        if (a == b || HasAgreement(s.Market, a, b)) return;
        var (x, y) = a < b ? (a, b) : (b, a);
        s.Market.Agreements.Add(new TradeAgreement { A = x, B = y, Since = s.Clock.Date.DayNumber });
        s.Market.Agreements.Sort((p, q) => p.A != q.A ? p.A.CompareTo(q.A) : p.B.CompareTo(q.B));
        s.EconomyRevision++;
    }

    public static void Cancel(GameState s, int a, int b)
    {
        var (x, y) = a < b ? (a, b) : (b, a);
        if (s.Market.Agreements.RemoveAll(t => t.A == x && t.B == y) > 0) s.EconomyRevision++;
    }

    // A nation born this month has no market data until the next clearing.
    public static double Surplus(NationTrade t, int g) => g < t.Capacity.Length ? Math.Max(0, t.Capacity[g] - t.Demand[g]) : 0;
    public static double Need(NationTrade t, int g) => g < t.Capacity.Length ? Math.Max(0, t.Demand[g] - t.Capacity[g]) + t.Demand[g] * t.Shortage[g] : 0;

    /// <summary>Yearly trade value the two nations could exchange (each one's surplus against the other's need).</summary>
    public static double TradePotential(GameState s, int a, int b)
    {
        var ta = s.Nation(a).Trade;
        var tb = s.Nation(b).Trade;
        var price = s.Market.Price;
        double v = 0;
        for (int g = 0; g < price.Length && g < ta.Demand.Length && g < tb.Demand.Length; g++)
            v += (Math.Min(Surplus(ta, g), Need(tb, g)) + Math.Min(Surplus(tb, g), Need(ta, g))) * price[g];
        return v;
    }

    /// <summary>Why <paramref name="to"/> would or would not sign an agreement offered by <paramref name="from"/>: lines add up to a score; it accepts above 0.</summary>
    public static List<(string Label, double Value)> Acceptance(Simulation sim, int from, int to)
    {
        var p = TradeParams.For(sim.Content);
        var s = sim.State;
        var lines = new List<(string, double)> { ("Reluctance to new commitments", p.AcceptBase) };
        var gdp = s.Nation(to).Economy.Gdp;
        double gain = gdp > 0 ? Math.Min(2, p.AcceptValueWeight * TradePotential(s, from, to) / gdp) : 0;
        lines.Add(("Trade they could gain", gain));
        double op = Diplomacy.DiplomacyModel.Opinion(sim, to, from);
        if (op != 0) lines.Add(("Opinion of them", Math.Round(p.AcceptOpinionWeight * op / 100, 2)));
        if (AreRivals(s, from, to)) lines.Add(("Rivals", p.RivalPenalty));
        else if (Diplomacy.DiplomacyModel.Rivalry(s, from, to, "economic"))
            lines.Add(("Economic rivals", Diplomacy.DiplomacyParams.For(sim.Content).EconomicRivalTradePenalty));
        if (AgreementCount(s.Market, to) >= MaxAgreements(p, s.Nation(to).Economy)) lines.Add(("No free agreement slots", p.FullPenalty));
        if (!double.IsFinite(TradeRoutes.For(sim).CostBetween(from, to))) lines.Add(("No trade route", -10));
        return lines;
    }

    public static bool Accepts(Simulation sim, int from, int to) => Acceptance(sim, from, to).Sum(l => l.Value) > 0;

    /// <summary>Owned deposits of a good: (province, deposit, potential now).</summary>
    public static IEnumerable<(int Province, DepositState Deposit, double Potential)> Deposits(Simulation sim, int nation, int good)
    {
        var cat = GoodsCatalog.For(sim.Content);
        double pf = sim.State.Market.PotentialFactor * Technology.TechModel.Extraction(sim.State.Nation(nation).Tech);
        foreach (var def in cat.Deposits)
        {
            if (def.Good != good) continue;
            var ps = sim.State.Province(def.Province);
            if (ps.Flooded) continue;
            if (ps.Owner != nation) continue;
            foreach (var d in ps.Deposits)
                if (d.Good == good) yield return (ps.Id, d, def.Potential * pf);
        }
    }

    /// <summary>Units a mine expansion adds now, and its cost (billions). Zero when there is no unused potential.</summary>
    public static (double Units, double Cost) ExpandQuote(Simulation sim, int nation, int good)
    {
        var p = TradeParams.For(sim.Content);
        double cap = 0, pot = 0;
        foreach (var (_, d, potential) in Deposits(sim, nation, good))
        {
            cap += d.Capacity;
            pot += Math.Max(potential, d.Capacity);
        }
        double headroom = pot - cap;
        if (headroom <= 1e-9) return (0, 0);
        double units = Math.Min(headroom, p.ExpandStep * Math.Max(cap, p.ExpandMinShare * pot));
        return (units, units * sim.State.Market.BasePrice[good] * p.ExpandCostYears);
    }

    /// <summary>Pays for and adds a mine expansion, spread over the nation's deposits by unused potential.</summary>
    public static void Expand(Simulation sim, int nation, int good)
    {
        var (units, cost) = ExpandQuote(sim, nation, good);
        if (units <= 0) return;
        var list = Deposits(sim, nation, good).ToList();
        double headroom = list.Sum(x => Math.Max(0, x.Potential - x.Deposit.Capacity));
        foreach (var (_, d, potential) in list)
        {
            double room = Math.Max(0, potential - d.Capacity);
            d.Capacity = Math.Min(potential, d.Capacity + units * room / headroom);
        }
        var e = sim.State.Nation(nation).Economy;
        Meridian.Sim.Finance.Ledger.Post(e, "Trade actions", -(cost));
        sim.State.EconomyRevision++;
    }
}
