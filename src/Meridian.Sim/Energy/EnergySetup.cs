using Meridian.Sim.Economy;
using Meridian.Sim.Map;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Energy;

/// <summary>
/// The 1999 power sector. <see cref="Initialize"/> (before trade): electricity use and generation mix per nation
/// (start-data overrides for the largest producers; others by GDP, with a mix from their deposits and terrain) and
/// the fleet that produces it. <see cref="FuelUse"/> (inside the trade setup): fuel per TWh so that 1999 power-plant
/// demand for each fuel equals the market's. <see cref="Finish"/> (after trade): 1999 links, prices and references.
/// </summary>
public static class EnergySetup
{
    public static void Initialize(Simulation sim)
    {
        var s = sim.State;
        var map = sim.Map;
        var cat = EnergyCatalog.For(sim.Content);
        var p = EnergyParams.For(sim.Content);
        var goods = GoodsCatalog.For(sim.Content);
        int P = cat.Count, G = goods.Count;
        double T = p.TwhPerGwYear;
        s.Energy.Built = new double[P];
        s.Energy.FuelPerTwh = new double[P];
        s.Energy.Links.Clear();

        var owned = WorldSetup.ProvincesByOwner(s);
        var refOf = map.Countries.ToDictionary(c => c.Id, c => c.RealRef);
        // Deposit presence by nation and good (from content: province deposits are placed by the trade setup).
        var hasDeposit = new HashSet<(int, int)>();
        foreach (var d in goods.Deposits)
        {
            int owner = s.Province(d.Province).Owner;
            if (owner != 0 && d.Output > 0) hasDeposit.Add((owner, d.Good));
        }

        double overrideTwh = 0, restGdp = 0;
        foreach (var n in s.Nations)
        {
            if (owned[n.Id].Count == 0 || n.Economy.Gdp <= 0) continue;
            if (refOf.TryGetValue(n.StartCountry, out var code) && cat.Overrides.TryGetValue(code, out var o)) overrideTwh += o.Twh;
            else restGdp += n.Economy.Gdp;
        }
        double perGdp = restGdp > 0 ? Math.Max(0, cat.StartWorldTwh - overrideTwh) / restGdp : 0;

        int coal = cat.IndexOf("coal"), gas = cat.IndexOf("gas"), oil = cat.IndexOf("oil"), hydro = cat.IndexOf("hydro"), nuclear = cat.IndexOf("nuclear");
        foreach (var n in s.Nations)
        {
            var ne = n.Energy;
            ne.Capacity = new double[P];
            ne.BookCapex = cat.Plants.Select(x => x.Capex).ToArray();
            ne.Generation = new double[P];
            ne.Policy = Enumerable.Repeat(1.0, P).ToArray();
            ne.FuelBurn = new double[G];
            ne.Construction.Clear();
            var rng = s.Rng.Derive(0xE7E0_0000UL + (ulong)n.Id);
            ne.Green = rng.NextDouble();
            var ids = owned[n.Id];
            if (ids.Count == 0 || n.Economy.Gdp <= 0) continue;

            double twh;
            double[] mix;
            double hilly = ids.Select(map.Province).Where(x => x.Terrain is Terrain.Hills or Terrain.Mountains or Terrain.Jungle).Sum(x => (double)x.AreaKm2);
            double area = Math.Max(1, ids.Sum(id => (double)map.Province(id).AreaKm2));
            if (refOf.TryGetValue(n.StartCountry, out var code) && cat.Overrides.TryGetValue(code, out var o))
            {
                twh = o.Twh;
                mix = (double[])o.Mix.Clone();
            }
            else
            {
                twh = n.Economy.Gdp * perGdp;
                mix = new double[P];
                int Good(string id) => goods.IndexOf(id);
                bool Has(string g) => Good(g) >= 0 && hasDeposit.Contains((n.Id, Good(g)));
                if (coal >= 0) mix[coal] = p.MixCoal + (Has("coal") ? p.MixCoalDeposits : 0);
                if (gas >= 0) mix[gas] = p.MixGas + (Has("gas") ? p.MixGasDeposits : 0);
                if (oil >= 0) mix[oil] = p.MixOil + (Has("oil") ? p.MixOilDeposits : 0);
                if (hydro >= 0) mix[hydro] = p.MixHydro + p.MixHydroTerrain * hilly / area;
                if (nuclear >= 0 && n.Economy.Modernization >= p.MixNuclearMinModernization) mix[nuclear] = p.MixNuclearRich;
                double sum = mix.Sum();
                for (int i = 0; i < P; i++) mix[i] /= sum;
            }
            ne.Demand1999 = ne.Demand = twh;
            for (int i = 0; i < P; i++)
            {
                ne.Generation[i] = twh * mix[i];
                ne.Capacity[i] = ne.Generation[i] / (cat.Plants[i].Cf * T);
            }
            ne.HydroPotential = hydro >= 0 ? ne.Capacity[hydro] * p.HydroPotentialMultiple + p.HydroGwPerKm2 * hilly : 0;
            // Each nation's 1999 fleet just meets the target margin at its own peak (no blackouts at the start).
            double firm = 0;
            for (int i = 0; i < P; i++) firm += ne.Capacity[i] * cat.Plants[i].Firm;
            double avgLoad = twh / T;
            ne.PeakFactor = avgLoad > 0 ? Math.Clamp(firm / avgLoad / p.TargetMargin, 1.05, p.PeakFactor) : p.PeakFactor;
        }
    }

    /// <summary>Fuel units per TWh by plant, so that 1999 power-plant burn of each fuel equals its 'power' share of world demand.</summary>
    public static void FuelUse(Simulation sim)
    {
        var s = sim.State;
        var cat = EnergyCatalog.For(sim.Content);
        var goods = GoodsCatalog.For(sim.Content);
        if (s.Energy.FuelPerTwh.Length != cat.Count) return; // bare states in tests
        var m = s.Market;
        var genByFuel = new double[goods.Count];
        foreach (var n in s.Nations)
            if (n.Energy.Generation.Length == cat.Count)
                foreach (var d in cat.Plants)
                    if (d.Fuel >= 0) genByFuel[d.Fuel] += n.Energy.Generation[d.Index];
        foreach (var d in cat.Plants)
            s.Energy.FuelPerTwh[d.Index] = d.Fuel >= 0 && genByFuel[d.Fuel] > 0
                ? m.FinalDemand1999[d.Fuel] * goods.Goods[d.Fuel].Demand[(int)GoodUser.Power] / genByFuel[d.Fuel] : 0;
        foreach (var n in s.Nations)
        {
            var ne = n.Energy;
            if (ne.Generation.Length != cat.Count) continue;
            Array.Clear(ne.FuelBurn);
            foreach (var d in cat.Plants)
                if (d.Fuel >= 0) ne.FuelBurn[d.Fuel] += ne.Generation[d.Index] * s.Energy.FuelPerTwh[d.Index];
        }
    }

    /// <summary>After the trade setup: 1999 links between richer neighbours, then 1999 prices (the reference for the price index).</summary>
    public static void Finish(Simulation sim)
    {
        var s = sim.State;
        var cat = EnergyCatalog.For(sim.Content);
        var p = EnergyParams.For(sim.Content);
        double T = p.TwhPerGwYear;
        foreach (var (a, b, sea) in EnergyModel.Neighbours(sim))
        {
            if (sea) continue;
            var na = s.Nation(a);
            var nb = s.Nation(b);
            if (na.Energy.Demand1999 <= 0 || nb.Energy.Demand1999 <= 0) continue;
            if (na.Economy.Modernization < p.StartLinkMinModernization || nb.Economy.Modernization < p.StartLinkMinModernization) continue;
            if (TradeActions.AreRivals(s, a, b)) continue;
            double peak = Math.Min(na.Energy.Demand1999, nb.Energy.Demand1999) / T * p.PeakFactor;
            s.Energy.Links.Add(new PowerLink { A = a, B = b, Gw = p.StartLinkShare * peak });
        }
        int today = s.Clock.Date.DayNumber;
        foreach (var n in s.Nations)
        {
            var ne = n.Energy;
            var e = n.Economy;
            if (ne.Demand1999 <= 0) continue;
            ne.Gdp1999 = e.Gdp;
            ne.Subsidy = ne.Subsidy1999 = EnergyAiSystem.TargetSubsidy(p, n);
            // 1999 settles at the start mix, with no trade.
            var r = new EnergyModel.Dispatch
            {
                Demand = ne.Demand1999,
                Gen = (double[])ne.Generation.Clone(),
                Avail = (double[])ne.Generation.Clone(),
                Cost = cat.Plants.Select(d => EnergyModel.FuelCost(s.Energy, s.Market, d, n.Tech)).ToArray(),
            };
            ne.Price1999 = 1; // placeholder so Settle's factors are neutral, replaced below
            EnergyModel.Settle(cat, p, s.Energy, n, r, today);
            ne.Price1999 = ne.ConsumerPrice;
            EnergyModel.Factors(p, n);
            ne.BlackoutDay = 0;
        }
        EnergySystem.RefreshPublicSpending(sim);
        s.EconomyRevision++;
    }
}
