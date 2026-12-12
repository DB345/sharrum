using Meridian.Sim.Content;
using Meridian.Sim.Economy;
using Meridian.Sim.World;

namespace Meridian.Sim.Trade;

/// <summary>
/// Creates the 1999 market after the economy: deposits at their 1999 output, rivals, demand and production
/// normalisers (so 1999 world demand equals world output for every good), then re-calibrates each nation so its
/// 1999 GDP, now including the resources sector and import costs, still matches the start data.
/// </summary>
public static class TradeSetup
{
    public static void Initialize(Simulation sim)
    {
        var state = sim.State;
        var map = sim.Map;
        var content = sim.Content;
        var cat = GoodsCatalog.For(content);
        var ep = EconomyParams.For(content);
        var tp = TradeParams.For(content);
        var m = state.Market;
        int G = cat.Count, U = cat.UserCount;
        var start = StartData.Load(content, map);
        var owned = WorldSetup.ProvincesByOwner(state);

        m.BasePrice = cat.Goods.Select(g => g.BasePrice).ToArray();
        m.Price = (double[])m.BasePrice.Clone();
        m.Supply = new double[G];
        m.Demand = new double[G];
        m.Traded = new double[G];
        m.Unmet = new double[G];
        m.Adaptation = new double[G];
        m.ChokepointTraffic = new double[map.Chokepoints.Count];
        m.PotentialFactor = 1;
        foreach (var n in state.Nations) n.Trade.Resize(G, U, map.Chokepoints.Count);

        foreach (var d in cat.Deposits)
            state.Province(d.Province).Deposits.Add(new DepositState { Good = d.Good, Capacity = d.Output });

        AssignRivals(sim, tp);

        // Calibrate GDP with the resources sector (import costs are not known yet), then the market, then again with them.
        Calibrate(sim, ep, tp, start, owned);
        Normalise(sim, cat, owned);
        var model = TradeModel.For(sim);
        model.Clear(sim, dynamics: false);
        Calibrate(sim, ep, tp, start, owned);
        Normalise(sim, cat, owned);
        model.Clear(sim, dynamics: false);
        Calibrate(sim, ep, tp, start, owned);
        // Opening budgets follow the calibrated economy (the economy setup sized them before trade existed).
        foreach (var n in state.Nations)
        {
            var e = n.Economy;
            if (owned[n.Id].Count == 0) continue;
            e.GdpLastYear = e.Gdp;
            e.Social = e.SocialRequired;
        }
        state.EconomyRevision++;
    }

    private static void Calibrate(Simulation sim, EconomyParams ep, TradeParams tp, StartData start, List<int>[] owned)
    {
        var state = sim.State;
        foreach (var n in state.Nations)
        {
            var ids = owned[n.Id];
            if (ids.Count == 0) continue;
            var e = n.Economy;
            var t = n.Trade;
            double raw = ids.Sum(id => EconomyModel.RawOutput(ep, sim.Map.Province(id), state.Province(id)).Total) * e.Productivity;
            double resources = 0;
            foreach (var id in ids)
                foreach (var d in state.Province(id).Deposits) resources += d.Capacity * t.Utilization[d.Good] * state.Market.BasePrice[d.Good];
            double target = start.NationGdp[n.Id];
            // Where the deposit data says mining alone exceeds the economy, trim the 1999 output so the rest of
            // the economy keeps at least calibration_floor of GDP (keeps 1999 GDP exact).
            double maxResources = (1 - tp.CalibrationFloor) * target;
            if (resources > maxResources && resources > 0)
            {
                double k = maxResources / resources;
                foreach (var id in ids)
                    foreach (var d in state.Province(id).Deposits) d.Capacity *= k;
                resources = maxResources;
            }
            double rest = Math.Max(1e-9, target - resources + t.ImportCosts - t.TermsOfTrade);
            e.Calibration = raw > 0 ? rest / raw : 1;
            EconomySystem.Aggregate(ep, sim.Map, state, n, ids);
        }
    }

    /// <summary>Sets the 1999 normalisers: world totals per user and good, final demand and production scales.</summary>
    public static void Normalise(Simulation sim, GoodsCatalog cat, List<int>[] owned)
    {
        var state = sim.State;
        var m = state.Market;
        int G = cat.Count, U = cat.UserCount;
        m.UserTotals1999 = new double[G * U];
        m.FinalDemand1999 = new double[G];
        m.ProductionScale = new double[G];
        var x = new double[U];
        var basis = new double[G];
        foreach (var n in state.Nations)
        {
            if (owned[n.Id].Count == 0) continue;
            foreach (var g in cat.Goods)
            {
                TradeModel.Users(n.Economy, g, x);
                for (int u = 0; u < U; u++) m.UserTotals1999[g.Index * U + u] += x[u];
                basis[g.Index] += TradeModel.ProductionBasis(n.Economy, g);
            }
        }
        // World output of every good is 1,000 units in 1999: deposits by content, made goods by scale.
        foreach (var g in cat.Goods)
            if (g.Source != GoodSource.Deposits) m.ProductionScale[g.Index] = basis[g.Index] > 0 ? 1000 / basis[g.Index] : 0;
        var inputs = new double[G];
        foreach (var g in cat.Goods)
            if (g.Source != GoodSource.Deposits)
                foreach (var (input, amount) in g.Inputs) inputs[input] += amount * 1000;
        double spare = TradeParams.For(sim.Content).StartSpareCapacity;
        var world = new double[G];
        foreach (var ps in state.Provinces)
            foreach (var d in ps.Deposits) world[d.Good] += d.Capacity;
        foreach (var g in cat.Goods)
        {
            double output = g.Source == GoodSource.Deposits ? world[g.Index] : 1000;
            m.FinalDemand1999[g.Index] = Math.Max(0, output * (1 - spare) - inputs[g.Index]);
        }
        Energy.EnergySetup.FuelUse(sim);
    }

    /// <summary>
    /// Up to ai_trade.rivals_max rivals per nation: nations with a capital within rival_max_km and GDP within a
    /// factor of rival_gdp_ratio, the closest in power and distance first. A stand-in until diplomacy (Phase 7).
    /// </summary>
    public static void AssignRivals(Simulation sim, TradeParams tp)
    {
        var state = sim.State;
        var map = sim.Map;
        foreach (var a in state.Nations)
        {
            a.Rivals.Clear();
            if (!a.Exists || a.Capital == 0 || a.Economy.Gdp <= 0) continue;
            var ca = map.Province(a.Capital);
            var cands = new List<(double Score, int Id)>();
            foreach (var b in state.Nations)
            {
                if (b.Id == a.Id || !b.Exists || b.Capital == 0 || b.Economy.Gdp <= 0) continue;
                var cb = map.Province(b.Capital);
                double km = TradeRoutes.Km(ca.Lon, ca.Lat, cb.Lon, cb.Lat);
                double ratio = b.Economy.Gdp / a.Economy.Gdp;
                if (km > tp.RivalMaxKm || ratio > tp.RivalGdpRatio || ratio < 1 / tp.RivalGdpRatio) continue;
                cands.Add((Math.Abs(Math.Log(ratio)) / Math.Log(tp.RivalGdpRatio) + km / tp.RivalMaxKm, b.Id));
            }
            cands.Sort((x, y) => x.Score != y.Score ? x.Score.CompareTo(y.Score) : x.Id.CompareTo(y.Id));
            a.Rivals = cands.Take(tp.AiRivalsMax).Select(c => c.Id).OrderBy(id => id).ToList();
        }
    }
}
