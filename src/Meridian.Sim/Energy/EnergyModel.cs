using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Energy;

/// <summary>
/// Electricity formulas: demand, plant costs (learning and technology), dispatch, cross-border trade, prices and the
/// economy factors. Pure functions of state and parameters, shared by the system, the AI and the presentation layer.
/// </summary>
public static class EnergyModel
{
    /// <summary>Capital recovery factor: yearly payment per unit of capital over a plant's life.</summary>
    public static double Crf(double rate, double life) => rate <= 0 ? 1 / life : rate / (1 - Math.Pow(1 + rate, -life));

    /// <summary>The plant may be built: no tech needed, the tech is known, or the nation already runs some.</summary>
    public static bool Unlocked(PlantDef d, NationState n)
        => d.Unlock < 0 || (n.Tech.Effects.PlantUnlocked.Length > d.Index && n.Tech.Effects.PlantUnlocked[d.Index]) || n.Energy.Capacity[d.Index] > 0;

    /// <summary>Why the nation cannot build this plant type now, or null.</summary>
    public static string? BuildProblem(EnergyCatalog cat, NationState n, PlantDef d, double gw = 0)
    {
        if (!Unlocked(d, n)) return $"{d.Name} plants need {(d.Unlock >= 0 ? "a technology we lack" : "")}.".Replace(" .", ".");
        if (n.Energy.Policy[d.Index] <= 0) return $"Our policy bans new {d.Name.ToLowerInvariant()} plants.";
        if (d.Sited && n.Energy.Capacity[d.Index] + Building(n.Energy, d.Index) + gw > n.Energy.HydroPotential + 1e-9)
            return "No suitable rivers left for more dams.";
        return null;
    }

    public static double Building(NationEnergy ne, int plant) => ne.Construction.Where(b => b.Plant == plant).Sum(b => b.Gw);

    private static double Rel(double now, double start) => (1 - Math.Min(0.9, now)) / (1 - Math.Min(0.9, start));

    /// <summary>Cost to build a GW today: 1999 cost × time trend × learning from world build-out × this nation's technology.</summary>
    public static double Capex(EnergyWorld w, PlantDef d, NationTech nt, double years)
    {
        double tech = nt.Effects.PlantCost.Length > d.Index ? Rel(nt.Effects.PlantCost[d.Index], nt.Start.PlantCost.Length > d.Index ? nt.Start.PlantCost[d.Index] : 0) : 1;
        return WorldCapex(w, d, years) * tech;
    }

    /// <summary>Cost to build a GW before national technology: 1999 cost × time trend × learning from world build-out.</summary>
    public static double WorldCapex(EnergyWorld w, PlantDef d, double years)
    {
        double learning = d.Learning > 0 ? Math.Pow((d.StartWorldGw + w.Built[d.Index]) / d.StartWorldGw, -d.Learning) : 1;
        return d.Capex * Math.Max(d.CostFloor, learning * Math.Pow(1 - d.CostTrend, Math.Max(0, years)));
    }

    /// <summary>
    /// Cost per firm GW-year for a reserve need: fixed cost plus the fuel it would burn running at energy.firm_run_cf
    /// (or its own capacity factor if lower), per GW of firm capacity.
    /// </summary>
    public static double FirmCost(EnergyParams p, PlantDef d, double capex, double fuelCost)
        => (capex * Crf(p.DiscountRate, d.LifeYears) + d.Om + fuelCost * Math.Min(d.Cf, p.FirmRunCf) * p.TwhPerGwYear) / d.Firm;

    /// <summary>Fuel cost per TWh at today's world price (billions), after fuel-efficiency technology.</summary>
    public static double FuelCost(EnergyWorld w, MarketState m, PlantDef d, NationTech nt)
        => d.Fuel < 0 ? 0 : w.FuelPerTwh[d.Index] * TechModel.Efficiency(nt, d.Fuel) * m.Price[d.Fuel];

    /// <summary>Fuel cost per TWh at 1999 base prices (the reference for dispatch shifts).</summary>
    public static double BaseFuelCost(EnergyWorld w, MarketState m, PlantDef d)
        => d.Fuel < 0 ? 0 : w.FuelPerTwh[d.Index] * m.BasePrice[d.Fuel];

    /// <summary>Levelised cost of a new plant (billions per TWh): capital charge and upkeep over its typical output, plus fuel.</summary>
    public static double Lcoe(EnergyParams p, PlantDef d, double capex, double fuelCost)
        => (capex * Crf(p.DiscountRate, d.LifeYears) + d.Om) / (d.Cf * p.TwhPerGwYear) + fuelCost;

    /// <summary>Wind and solar share the grid can take before integration costs and curtailment.</summary>
    public static double FlexCap(EnergyParams p, NationTech nt) => p.VreBaseCap + Math.Max(0, nt.Effects.GridFlex - nt.Start.GridFlex);

    public static double PowerDemandGain(NationTech nt) => Math.Max(0, nt.Effects.PowerDemand - nt.Start.PowerDemand) + nt.Path.PowerDemand;

    /// <summary>Electricity demand (TWh/yr) with its factors, for the system and the tooltip.</summary>
    public static (double Twh, List<BreakdownLine> Lines) Demand(EnergyParams p, NationState n, double years)
    {
        var ne = n.Energy;
        var e = n.Economy;
        var lines = new List<BreakdownLine>();
        if (ne.Demand1999 <= 0 || ne.Gdp1999 <= 0) return (0, lines);
        double income = Math.Pow(Math.Max(e.Gdp, 1e-9) / ne.Gdp1999, p.DemandIncomeElasticity);
        double eff = Math.Exp(-p.DemandEfficiency * years);
        double elec = 1 + p.Electrification * TechModel.Transition(n.Tech);
        double ai = 1 + PowerDemandGain(n.Tech);
        double price = ne.Price1999 > 0 && ne.ConsumerPrice > 0 ? Math.Clamp(Math.Pow(ne.ConsumerPrice / ne.Price1999, -p.PriceElasticity), 0.5, 1.5) : 1;
        double d = ne.Demand1999 * income * eff * elec * ai * price * (1 + ne.WinterDemand);
        lines.Add(new("1999 use", ne.Demand1999));
        lines.Add(new("Economic growth ×", income));
        lines.Add(new("Efficiency ×", eff));
        lines.Add(new("Electrification (EVs, heat pumps) ×", elec));
        lines.Add(new("Data centres, AI, automation ×", ai));
        lines.Add(new("Price response ×", price));
        if (ne.WinterDemand > 0) lines.Add(new("Winter heating ×", 1 + ne.WinterDemand));
        return (d, lines);
    }

    /// <summary>Scratch dispatch result for one nation and month.</summary>
    public sealed class Dispatch
    {
        public double[] Avail = Array.Empty<double>(), Gen = Array.Empty<double>(), Cost = Array.Empty<double>();
        public double Demand, Unserved, ImportCost, ExportRevenue, Imports, Exports, Curtailed;
        /// <summary>Cost of the last unit produced (0 when only fuel-free plants run).</summary>
        public double Marginal;
    }

    /// <summary>
    /// Domestic dispatch: fuel-free plants run at their capacity factor (wind and solar beyond the grid's flexibility
    /// are partly curtailed); fossil plants share the rest in proportion to capacity × typical load, shifted away from
    /// fuels whose price rose since 1999, capped by fuel shortages and their maximum load.
    /// </summary>
    public static Dispatch Run(EnergyCatalog cat, EnergyParams p, EnergyWorld w, MarketState m, NationState n, double demand)
    {
        var ne = n.Energy;
        int P = cat.Count;
        var r = new Dispatch { Avail = new double[P], Gen = new double[P], Cost = new double[P], Demand = demand };
        double T = p.TwhPerGwYear;
        double vre = 0, must = 0;
        for (int i = 0; i < P; i++)
        {
            var d = cat.Plants[i];
            r.Cost[i] = FuelCost(w, m, d, n.Tech);
            if (d.Dispatchable)
            {
                double fuelOk = d.Fuel >= 0 && n.Trade.Shortage.Length > d.Fuel ? 1 - n.Trade.Shortage[d.Fuel] : 1;
                r.Avail[i] = ne.Capacity[i] * d.MaxCf * T * Math.Clamp(fuelOk, 0, 1);
            }
            else
            {
                r.Avail[i] = ne.Capacity[i] * d.Cf * T;
                if (d.Variable) vre += r.Avail[i];
            }
        }
        double cap = FlexCap(p, n.Tech) * demand;
        if (vre > cap && vre > 0)
        {
            double usable = cap + (vre - cap) * (1 - p.VreCurtailment);
            double k = usable / vre;
            for (int i = 0; i < P; i++) if (cat.Plants[i].Variable) r.Avail[i] *= k;
            r.Curtailed = vre - usable;
        }
        for (int i = 0; i < P; i++) if (!cat.Plants[i].Dispatchable) must += r.Avail[i];
        if (must >= demand)
        {
            double k = demand > 0 ? demand / must : 0;
            for (int i = 0; i < P; i++) if (!cat.Plants[i].Dispatchable) r.Gen[i] = r.Avail[i] * k;
            r.Marginal = 0;
            return r;
        }
        for (int i = 0; i < P; i++) if (!cat.Plants[i].Dispatchable) r.Gen[i] = r.Avail[i];
        double rest = demand - must;
        var weight = new double[P];
        for (int i = 0; i < P; i++)
        {
            var d = cat.Plants[i];
            if (!d.Dispatchable || r.Avail[i] <= 0) continue;
            double baseCost = BaseFuelCost(w, m, d);
            double shift = baseCost > 0 && r.Cost[i] > 0 ? Math.Pow(r.Cost[i] / baseCost, -p.DispatchPriceResponse) : 1;
            weight[i] = ne.Capacity[i] * d.Cf * shift;
        }
        // Fossil plants up to their typical load, shared by capacity (shifted by fuel prices)...
        double typical = 0;
        var typ = new double[P];
        for (int i = 0; i < P; i++)
            if (weight[i] > 0) { typ[i] = Math.Min(r.Avail[i], ne.Capacity[i] * cat.Plants[i].Cf * T); typical += typ[i]; }
        if (rest <= typical)
        {
            for (int pass = 0; pass < P && rest > 1e-12; pass++)
            {
                double W = 0;
                for (int i = 0; i < P; i++) if (weight[i] > 0 && r.Gen[i] < r.Avail[i] - 1e-12) W += weight[i];
                if (W <= 0) break;
                double given = 0;
                for (int i = 0; i < P; i++)
                {
                    if (weight[i] <= 0 || r.Gen[i] >= r.Avail[i] - 1e-12) continue;
                    double add = Math.Min(rest * weight[i] / W, r.Avail[i] - r.Gen[i]);
                    r.Gen[i] += add;
                    given += add;
                }
                rest -= given;
            }
        }
        else
        {
            // ...and beyond it, the cheapest fuel runs harder first.
            for (int i = 0; i < P; i++) r.Gen[i] += typ[i];
            rest -= typical;
            foreach (int i in Enumerable.Range(0, P).Where(i => weight[i] > 0).OrderBy(i => r.Cost[i]).ThenBy(i => i))
            {
                double add = Math.Min(rest, r.Avail[i] - r.Gen[i]);
                if (add <= 0) continue;
                r.Gen[i] += add;
                rest -= add;
            }
        }
        r.Unserved = Math.Max(0, rest);
        for (int i = 0; i < P; i++)
            if (cat.Plants[i].Dispatchable && r.Gen[i] > 0) r.Marginal = Math.Max(r.Marginal, r.Cost[i]);
        return r;
    }

    /// <summary>Spare output a nation could sell, costing less than <paramref name="below"/> per TWh.</summary>
    private static double Spare(EnergyCatalog cat, Dispatch r, double below)
    {
        double s = 0;
        for (int i = 0; i < cat.Count; i++)
            if (cat.Plants[i].Dispatchable && r.Cost[i] < below) s += Math.Max(0, r.Avail[i] - r.Gen[i]);
            else if (!cat.Plants[i].Dispatchable) s += Math.Max(0, r.Avail[i] - r.Gen[i]);
        return s;
    }

    /// <summary>Cost per TWh of the cheapest output a nation could still add (0 for idle wind, solar or hydro).</summary>
    private static double CheapestSpare(EnergyCatalog cat, Dispatch r)
    {
        double c = double.PositiveInfinity;
        for (int i = 0; i < cat.Count; i++)
            if (r.Avail[i] - r.Gen[i] > 1e-9) c = Math.Min(c, cat.Plants[i].Dispatchable ? r.Cost[i] : 0);
        return c;
    }

    /// <summary>Generation (and unserved demand) a nation would replace with imports costing <paramref name="above"/> per TWh.</summary>
    private static double Displaceable(EnergyCatalog cat, Dispatch r, double above)
    {
        double s = r.Unserved;
        for (int i = 0; i < cat.Count; i++)
            if (cat.Plants[i].Dispatchable && r.Cost[i] > above) s += r.Gen[i];
        return s;
    }

    /// <summary>Raises output by <paramref name="amount"/>, cheapest spare first; returns its cost.</summary>
    private static double TakeSpare(EnergyCatalog cat, Dispatch r, double amount)
    {
        double cost = 0;
        // Fuel-free spare (curtailed or idle) first, then fossil plants by fuel cost.
        for (int i = 0; i < cat.Count && amount > 1e-12; i++)
        {
            if (cat.Plants[i].Dispatchable) continue;
            double add = Math.Min(amount, Math.Max(0, r.Avail[i] - r.Gen[i]));
            r.Gen[i] += add;
            amount -= add;
        }
        foreach (int i in Enumerable.Range(0, cat.Count).Where(i => cat.Plants[i].Dispatchable).OrderBy(i => r.Cost[i]).ThenBy(i => i))
        {
            if (amount <= 1e-12) break;
            double add = Math.Min(amount, Math.Max(0, r.Avail[i] - r.Gen[i]));
            r.Gen[i] += add;
            cost += add * r.Cost[i];
            amount -= add;
        }
        return cost;
    }

    /// <summary>Cuts unserved demand first, then the dearest fossil output, by <paramref name="amount"/>; returns the fuel saved.</summary>
    private static double Displace(EnergyCatalog cat, Dispatch r, double amount)
    {
        double saved = 0;
        double u = Math.Min(amount, r.Unserved);
        r.Unserved -= u;
        amount -= u;
        foreach (int i in Enumerable.Range(0, cat.Count).Where(i => cat.Plants[i].Dispatchable).OrderByDescending(i => r.Cost[i]).ThenBy(i => i))
        {
            if (amount <= 1e-12) break;
            double cut = Math.Min(amount, r.Gen[i]);
            r.Gen[i] -= cut;
            saved += cut * r.Cost[i];
            amount -= cut;
        }
        return saved;
    }

    /// <summary>
    /// Trade over power links, largest price gaps first: the dearer side (or the one short of power) imports the
    /// cheaper side's spare output up to the link's capacity. The price splits the gap (energy.export_margin).
    /// </summary>
    public static void Interconnect(EnergyCatalog cat, EnergyParams p, GameState s, Dispatch?[] r)
    {
        // What a TWh of imports is worth to a nation: three times its price while short of power, else its dearest running plant.
        double Value(int id) => r[id] is { } d ? (d.Unserved > 1e-9 ? Math.Max(3 * s.Nation(id).Energy.Price, d.Marginal) : d.Marginal) : 0;
        // Gain per TWh sent from exp to imp, judged on last month's dispatch before any trade.
        double Gain(int exp, int imp) => Value(imp) - CheapestSpare(cat, r[exp]!);
        var order = s.Energy.Links
            .Where(l => l.Gw > 0 && r[l.A] is not null && r[l.B] is not null)
            .Select(l => (Link: l, Gain: Math.Max(Gain(l.A, l.B), Gain(l.B, l.A))))
            .Where(x => x.Gain > 1e-9)
            .OrderByDescending(x => x.Gain).ThenBy(x => x.Link.A).ThenBy(x => x.Link.B).Select(x => x.Link).ToList();
        foreach (var l in s.Energy.Links) l.Flow = 0;
        foreach (var l in order)
        {
            bool toB = Gain(l.A, l.B) >= Gain(l.B, l.A);
            int imp = toB ? l.B : l.A, exp = toB ? l.A : l.B;
            var ri = r[imp]!;
            var re = r[exp]!;
            double capTwh = l.Gw * p.TwhPerGwYear * p.LinkUtilization;
            double flow = Math.Min(capTwh, Math.Min(Spare(cat, re, Value(imp)), Displaceable(cat, ri, CheapestSpare(cat, re))));
            if (flow <= 1e-9) continue;
            double cost = TakeSpare(cat, re, flow);
            double unservedBefore = ri.Unserved;
            double saved = Displace(cat, ri, flow);
            double served = unservedBefore - ri.Unserved;
            double expCost = cost / flow;
            double impValue = (saved + served * s.Nation(imp).Energy.Price) / flow;
            double price = expCost + p.ExportMargin * Math.Max(0, impValue - expCost);
            re.ExportRevenue += flow * price;
            re.Exports += flow;
            ri.ImportCost += flow * price;
            ri.Imports += flow;
            l.Flow = imp == l.B ? flow : -flow;
        }
    }

    /// <summary>Firm capacity (fossil plants derated by fuel shortages) over peak demand.</summary>
    public static double Margin(EnergyCatalog cat, EnergyParams p, NationState n, double demand)
    {
        var ne = n.Energy;
        double firm = 0;
        for (int i = 0; i < cat.Count; i++)
        {
            var d = cat.Plants[i];
            double ok = d.Fuel >= 0 && n.Trade.Shortage.Length > d.Fuel ? 1 - n.Trade.Shortage[d.Fuel] : 1;
            firm += ne.Capacity[i] * d.Firm * Math.Clamp(ok, 0, 1);
        }
        double peak = demand / p.TwhPerGwYear * ne.PeakFactor;
        return peak > 0 ? firm / peak : 10;
    }

    /// <summary>Yearly fixed cost of the standing fleet (capital charge and upkeep), billions.</summary>
    public static double FixedCost(EnergyCatalog cat, EnergyParams p, NationEnergy ne)
    {
        double c = 0;
        for (int i = 0; i < cat.Count; i++)
            c += ne.Capacity[i] * (ne.BookCapex[i] * Crf(p.DiscountRate, cat.Plants[i].LifeYears) + cat.Plants[i].Om);
        return c;
    }

    /// <summary>Applies a month's dispatch to the nation: generation, prices, shortfall, fuel burn, emissions and the economy factors.</summary>
    public static void Settle(EnergyCatalog cat, EnergyParams p, EnergyWorld w, NationState n, Dispatch r, int today)
    {
        var ne = n.Energy;
        var e = n.Economy;
        int P = cat.Count;
        ne.Demand = r.Demand;
        ne.Generation = (double[])r.Gen.Clone();
        ne.Imports = r.Imports;
        ne.Exports = r.Exports;
        double fuel = 0, gen = 0, vre = 0, co2 = 0;
        Array.Clear(ne.FuelBurn);
        for (int i = 0; i < P; i++)
        {
            var d = cat.Plants[i];
            fuel += r.Gen[i] * r.Cost[i];
            gen += r.Gen[i];
            if (d.Variable) vre += r.Gen[i];
            co2 += r.Gen[i] * d.Co2;
            if (d.Fuel >= 0) ne.FuelBurn[d.Fuel] += r.Gen[i] * w.FuelPerTwh[i] * TechModel.Efficiency(n.Tech, d.Fuel);
        }
        ne.VariableShare = gen > 0 ? vre / gen : 0;
        ne.Emissions = co2;
        ne.Margin = Margin(cat, p, n, r.Demand);
        double peakCut = ne.Margin < 1 ? p.PeakBlackout * (1 - ne.Margin) : 0;
        double served = Math.Max(1e-9, r.Demand - r.Unserved);
        ne.Shortfall = r.Demand > 0 ? Math.Clamp(r.Unserved / r.Demand + peakCut, 0, 1) : 0;
        if (ne.Shortfall > 0.01) ne.BlackoutDay = today;
        double fixedCost = FixedCost(cat, p, ne);
        double cost = fixedCost + fuel + r.ImportCost - r.ExportRevenue;
        double scarcity = 1 + p.ScarcityPremium * Math.Max(0, 1 - ne.Margin);
        ne.Price = Math.Max(0, cost) / served * scarcity;
        if (ne.Price1999 > 0) ne.Price = Math.Min(ne.Price, p.PriceCap * ne.Price1999); // the state caps tariffs in a near-total blackout
        ne.PriceParts = new[] { fixedCost / served, fuel / served, r.ImportCost / served, -r.ExportRevenue / served, ne.Price - Math.Max(0, cost) / served };
        ne.Marginal = r.Marginal;
        ne.ConsumerPrice = ne.Price * (1 - ne.Subsidy);
        e.EnergySubsidyCost = ne.Subsidy * ne.Price * served;
        Factors(p, n);
    }

    /// <summary>Electricity's effect on each sector's output (price relative to 1999, blackouts) and on stability.</summary>
    public static void Factors(EnergyParams p, NationState n)
    {
        var ne = n.Energy;
        var e = n.Economy;
        double index = ne.Price1999 > 0 ? ne.ConsumerPrice / ne.Price1999 : 1;
        var f = new double[EnergyParams.Sectors.Length];
        for (int k = 0; k < f.Length; k++)
        {
            double share = p.SectorCostShare[k] + (k == 4 ? p.TechCostSharePerPowerDemand * PowerDemandGain(n.Tech) : 0);
            f[k] = Math.Clamp(1 - share * (index - 1) - ne.Shortfall * p.BlackoutSensitivity[k], p.FactorMin, p.FactorMax);
        }
        e.EnergyFactor = f;
        e.EnergyStability = p.BlackoutStability * ne.Shortfall + p.PriceStability * Math.Max(0, index - p.PriceStabilityThreshold)
                            + p.SubsidyStability * (ne.Subsidy - ne.Subsidy1999);
    }

    public static double PriceIndex(NationEnergy ne) => ne.Price1999 > 0 ? ne.ConsumerPrice / ne.Price1999 : 1;

    /// <summary>US$ per MWh from billions per TWh.</summary>
    public static double PerMwh(double bnPerTwh) => bnPerTwh * 1000;

    /// <summary>
    /// Nations that could be linked: (a, b, sea) with a &lt; b. Land: a border or strait between their provinces.
    /// Sea: coasts on the same sea zone. Sorted.
    /// </summary>
    public static List<(int A, int B, bool Sea)> Neighbours(Simulation sim)
    {
        var s = sim.State;
        var map = sim.Map;
        // Cached until any province changes hands (checked by a cheap signature of all owners).
        ulong key = 1469598103934665603UL;
        foreach (var ps in s.Provinces) key = (key ^ (ulong)ps.Owner) * 1099511628211UL;
        lock (NeighbourCache)
            if (NeighbourCache.TryGetValue(sim, out var hit) && hit.Key == key) return hit.List;
        var list = ComputeNeighbours(sim);
        lock (NeighbourCache) NeighbourCache.AddOrUpdate(sim, new NeighbourEntry(key, list));
        return list;
    }

    private sealed record NeighbourEntry(ulong Key, List<(int A, int B, bool Sea)> List);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Simulation, NeighbourEntry> NeighbourCache = new();

    private static List<(int A, int B, bool Sea)> ComputeNeighbours(Simulation sim)
    {
        var s = sim.State;
        var map = sim.Map;
        var land = new SortedSet<(int, int)>();
        var sea = new SortedSet<(int, int)>();
        foreach (var pd in map.Provinces)
        {
            int a = s.Province(pd.Id).Owner;
            if (a == 0) continue;
            foreach (var q in pd.Neighbors.Concat(pd.Straits))
            {
                int b = s.Province(q).Owner;
                if (b != 0 && b != a) land.Add(a < b ? (a, b) : (b, a));
            }
        }
        foreach (var z in map.SeaZones)
        {
            var owners = z.CoastalProvinces.Select(id => s.Province(id).Owner).Where(o => o != 0).Distinct().OrderBy(o => o).ToList();
            for (int i = 0; i < owners.Count; i++)
                for (int j = i + 1; j < owners.Count; j++)
                    if (!land.Contains((owners[i], owners[j]))) sea.Add((owners[i], owners[j]));
        }
        return land.Select(x => (x.Item1, x.Item2, false)).Concat(sea.Select(x => (x.Item1, x.Item2, true)))
            .OrderBy(x => x.Item1).ThenBy(x => x.Item2).ToList();
    }

    public static PowerLink? Link(EnergyWorld w, int a, int b)
    {
        var (x, y) = a < b ? (a, b) : (b, a);
        return w.Links.FirstOrDefault(l => l.A == x && l.B == y);
    }
}
