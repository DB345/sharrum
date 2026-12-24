using Meridian.Sim.Affairs;
using Meridian.Sim.Systems;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Energy;

/// <summary>
/// Monthly electricity, before the world market clears (so fuel burned by power plants is part of this month's demand):
/// demand, domestic dispatch, trade over power links, prices and effects; construction, retirement and private
/// investment (staggered every ai_energy.interval_months, for every nation including the player's). Nations in id order.
/// </summary>
public sealed class EnergySystem : ISimSystem
{
    public string Name => "energy";

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var cat = EnergyCatalog.For(sim.Content);
        var p = EnergyParams.For(sim.Content);
        if (s.Energy.FuelPerTwh.Length != cat.Count) return; // not set up (tests with bare states)
        int today = s.Clock.Date.DayNumber;
        double years = TradeModel.YearsSince1999(s.Clock.Date);

        Construct(sim, cat, p, today);

        var runs = new EnergyModel.Dispatch?[s.Nations.Count + 1];
        foreach (var n in s.Nations)
        {
            if (!Active(n)) continue;
            double demand = EnergyModel.Demand(p, n, years).Twh;
            runs[n.Id] = EnergyModel.Run(cat, p, s.Energy, s.Market, n, demand);
        }
        EnergyModel.Interconnect(cat, p, s, runs);
        foreach (var n in s.Nations)
            if (runs[n.Id] is { } r) EnergyModel.Settle(cat, p, s.Energy, n, r, today);

        var d = s.Clock.Date;
        int month = (d.Year - 1999) * 12 + d.Month;
        foreach (var n in s.Nations)
            if (Active(n) && (month + n.Id) % p.AiInterval == 0) Invest(sim, n);
        RefreshPublicSpending(sim);
        s.EconomyRevision++;
    }

    public static bool Active(NationState n) => n.Exists && n.Economy.Gdp > 0 && n.Energy.Demand1999 > 0;

    /// <summary>Monthly instalments of every nation's public builds, charged by next month's budget.</summary>
    public static void RefreshPublicSpending(Simulation sim)
    {
        foreach (var n in sim.State.Nations)
            n.Economy.PowerBuildMonthly = n.Energy.Construction.Where(b => b.Public && b.Progress < b.Months).Sum(b => b.MonthlyCost);
    }

    /// <summary>Construction progress (public builds only in months the budget paid), completions, retirements and links.</summary>
    private static void Construct(Simulation sim, EnergyCatalog cat, EnergyParams p, int today)
    {
        var s = sim.State;
        foreach (var n in s.Nations)
        {
            var ne = n.Energy;
            if (ne.Capacity.Length != cat.Count) continue;
            var e = n.Economy;
            double funded = e.PowerBuildMonthly > 0 ? Math.Clamp(e.SpendPower / e.PowerBuildMonthly, 0, 1) : 1;
            for (int k = 0; k < ne.Construction.Count; k++)
            {
                var b = ne.Construction[k];
                if (!n.Exists) continue;
                b.Progress += b.Public ? (funded >= 0.999 ? 1 : 0) : 1;
                if (b.Progress < b.Months) continue;
                int i = b.Plant;
                double cap = ne.Capacity[i];
                ne.BookCapex[i] = cap + b.Gw > 0 ? (ne.BookCapex[i] * cap + b.Capex * b.Gw) / (cap + b.Gw) : b.Capex;
                ne.Capacity[i] = cap + b.Gw;
                s.Energy.Built[i] += b.Gw;
            }
            ne.Construction.RemoveAll(b => b.Progress >= b.Months);
            for (int i = 0; i < cat.Count; i++)
            {
                double life = ne.Policy[i] <= 0 ? Math.Min(cat.Plants[i].LifeYears, p.BannedRetireYears) : cat.Plants[i].LifeYears;
                ne.Capacity[i] *= 1 - 1 / (life * 12);
            }
        }
        foreach (var l in s.Energy.Links)
        {
            if (l.DoneDay == 0 || today < l.DoneDay) continue;
            l.Gw += l.BuildingGw;
            l.BuildingGw = 0;
            l.DoneDay = 0;
        }
    }

    /// <summary>
    /// Private investment: looking energy.planning_years ahead at recent growth, investors build the cheapest plants for
    /// missing energy (plus some extra when clean power undercuts the fuel bill of existing fossil plants), then firm
    /// plants for a missing reserve margin; spending is capped at energy.private_invest_share of GDP a year.
    /// </summary>
    public static void Invest(Simulation sim, NationState n)
    {
        var cat = EnergyCatalog.For(sim.Content);
        var p = EnergyParams.For(sim.Content);
        var s = sim.State;
        var ne = n.Energy;
        var e = n.Economy;
        double T = p.TwhPerGwYear;
        double g = Math.Clamp(e.Growth, p.GrowthMin, p.GrowthMax);
        double future = ne.Demand * Math.Pow(1 + g, p.PlanningYears);
        double energy = 0, firm = 0, fossilGen = 0, fossilFuel = 0;
        for (int i = 0; i < cat.Count; i++)
        {
            var d = cat.Plants[i];
            double life = ne.Policy[i] <= 0 ? Math.Min(d.LifeYears, p.BannedRetireYears) : d.LifeYears;
            double gw = ne.Capacity[i] * Math.Max(0, 1 - p.PlanningYears / life) + EnergyModel.Building(ne, i);
            energy += gw * d.Cf * T;
            firm += gw * d.Firm;
            if (d.Fuel >= 0 && ne.Generation.Length > i)
            {
                fossilGen += ne.Generation[i];
                fossilFuel += ne.Generation[i] * EnergyModel.FuelCost(s.Energy, s.Market, d, n.Tech);
            }
        }
        double needEnergy = future - energy;
        double needFirm = future / T * ne.PeakFactor * p.TargetMargin - firm;
        double budget = p.PrivateInvestShare * e.Gdp * p.AiInterval / 12 * 3;

        int clean = EnergyActions.Choose(sim, n, firm: false, out var cleanScore);
        if (clean >= 0 && cat.Plants[clean].Fuel < 0 && fossilGen > 0 && cleanScore < 0.9 * fossilFuel / fossilGen)
            needEnergy = Math.Max(needEnergy, 0) + 0.04 * fossilGen; // cheaper than the fuel alone: replace some fossil output

        if (needEnergy > 0)
        {
            // Investors split new energy among the near-cheapest options (energy.build_spread: higher = more winner-takes-all).
            var options = EnergyActions.Options(sim, n, firm: false);
            if (options.Count > 0)
            {
                double min = options.Min(o => o.Score);
                var w = options.Select(o => Math.Exp(-p.BuildSpread * (o.Score / min - 1))).ToArray();
                double W = w.Sum();
                for (int k = 0; k < options.Count; k++)
                {
                    if (w[k] / W < 0.05) continue;
                    var d = cat.Plants[options[k].Plant];
                    needFirm -= Add(sim, n, d.Index, needEnergy * w[k] / W / (d.Cf * T), ref budget) * d.Firm;
                }
            }
        }
        if (needFirm > 0)
        {
            int f = EnergyActions.Choose(sim, n, firm: true, out _);
            if (f >= 0) Add(sim, n, f, needFirm / cat.Plants[f].Firm, ref budget);
        }
    }

    private static double Add(Simulation sim, NationState n, int plant, double gw, ref double budget)
    {
        var d = EnergyCatalog.For(sim.Content).Plants[plant];
        if (d.Sited) gw = Math.Min(gw, n.Energy.HydroPotential - n.Energy.Capacity[plant] - EnergyModel.Building(n.Energy, plant));
        double capex = EnergyModel.Capex(sim.State.Energy, d, n.Tech, TradeModel.YearsSince1999(sim.State.Clock.Date));
        if (capex <= 0 || budget <= 0) return 0;
        gw = Math.Min(gw, budget / capex);
        if (gw <= 1e-3) return 0;
        budget -= gw * capex;
        EnergyActions.Build(sim, n.Id, plant, gw, isPublic: false);
        return gw;
    }
}

/// <summary>
/// Energy AI for every nation except the player's (every ai_energy.interval_months, staggered): subsidy by wealth and
/// oil wealth (none in a budget crisis), plant policy by its green personality and the energy transition, public
/// plants when the reserve margin is short and the treasury allows, and power links to cheaper neighbours.
/// </summary>
public sealed class EnergyAiSystem : ISimSystem
{
    public string Name => "energy_ai";

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var p = EnergyParams.For(sim.Content);
        if (s.Energy.FuelPerTwh.Length == 0) return;
        var d = s.Clock.Date;
        int month = (d.Year - 1999) * 12 + d.Month;
        List<(int A, int B, bool Sea)>? neighbours = null;
        foreach (var n in s.Nations)
        {
            if (!EnergySystem.Active(n) || !Departments.Runs(s, n, Departments.Energy)) continue;
            if ((month + n.Id + 1) % p.AiInterval != 0) continue;
            neighbours ??= EnergyModel.Neighbours(sim);
            Decide(sim, n, neighbours);
        }
    }

    /// <summary>The subsidy an AI aims for: poor nations and oil states subsidise power; rich ones don't.</summary>
    public static double TargetSubsidy(EnergyParams p, NationState n)
    {
        var e = n.Economy;
        if (e.Austerity > 0 || e.DefaultMonthsLeft > 0) return 0;
        double m = e.Modernization;
        double t = p.AiSubsidyPoor + (p.AiSubsidyRich - p.AiSubsidyPoor) * m;
        if (e.Gdp > 0 && e.Resources / e.Gdp > p.AiOilStateShare) t = Math.Max(t, p.AiSubsidyOilState);
        t += p.AiSubsidySpread * (0.5 - n.Energy.Green);
        t = t * n.Politics.Bias.Subsidy + n.Politics.Bias.SubsidyOffset;
        return Math.Clamp(t, 0, p.SubsidyMax);
    }

    public static void Decide(Simulation sim, NationState n, List<(int A, int B, bool Sea)> neighbours)
    {
        var s = sim.State;
        var cat = EnergyCatalog.For(sim.Content);
        var p = EnergyParams.For(sim.Content);
        var ne = n.Energy;
        var e = n.Economy;

        // Subsidy moves a little each decision.
        // The policy target already includes leader preferences. Avoid compounding a faction
        // concession with another discretionary rise while power is cheaper than at setup.
        var orders = DepartmentParams.For(sim.Content);
        bool saving = Departments.Saving(n, Departments.Energy), arming = Departments.Arming(n, Departments.Energy);
        double desired = TargetSubsidy(p, n) * (saving ? orders.SaveSubsidy : 1);
        if (ne.Subsidy > ne.Subsidy1999 && EnergyModel.PriceIndex(ne) < 1)
            desired = Math.Min(desired, ne.Subsidy);
        var subsidy = new Utility(desired, ne.Subsidy);
        double target = Math.Clamp(ne.Subsidy + subsidy.Score, 0, p.SubsidyMax);
        sim.Ai.Record(n.Id, "Energy", $"Target subsidy {target:P1}", "Affordability target less current support", subsidy);
        ne.Subsidy += Math.Clamp(target - ne.Subsidy, -0.03, 0.03);

        // Policy: greener nations turn against coal and oil as the transition advances.
        double transition = Technology.TechModel.Transition(n.Tech);
        double green = Math.Clamp(ne.Green * n.Politics.Bias.Green * p.AiGreenPerTransition * transition * (0.5 + e.Modernization), 0, 1);
        if (arming) green = 0; // every plant counts
        foreach (var d in cat.Plants)
        {
            double w = d.Id switch
            {
                "coal" => 1 - 1.0 * green,
                // Mature grids prefer alternatives to new oil capacity even under fossil-friendly leaders.
                "oil" => (1 - 0.9 * green) * (1 - p.AiOilRetirement * transition * transition),
                "gas" => 1 - 0.4 * green,
                "wind" or "solar" => 1 + 0.6 * green,
                "nuclear" => 0.7 + 0.6 * (1 - Math.Abs(ne.Green - 0.5) * 2),
                _ => 1,
            };
            if (w < 0.15 && e.Tier >= 2 && d.Fuel >= 0) w = 0; // phase out
            if (d.Id == "coal" && n.Politics.CoalBan) w = 0; // a faction demand the government accepted
            ne.Policy[d.Index] = Math.Round(Math.Max(w, 0) * 20) / 20;
        }

        // Public builds when private investment leaves the reserve short.
        double wanted = p.AiPublicBuildMinMargin + (arming ? orders.WarMargin : 0);
        bool healthy = !saving && e.Treasury >= p.AiPublicBuildTreasuryMonths * Departments.Reserve(sim, n, Departments.Energy) * Math.Max(0, e.Expenses) && e.Austerity <= 0 && e.DefaultMonthsLeft == 0;
        if (healthy && ne.Margin < wanted && !ne.Construction.Any(b => b.Public))
        {
            int f = EnergyActions.Choose(sim, n, firm: true, out _);
            if (f >= 0)
            {
                double gw = (1 - ne.Margin + 0.05 + (arming ? orders.WarMargin : 0)) * ne.Demand / p.TwhPerGwYear * ne.PeakFactor / cat.Plants[f].Firm;
                if (cat.Plants[f].Sited) gw = Math.Min(gw, ne.HydroPotential - ne.Capacity[f] - EnergyModel.Building(ne, f));
                if (gw > 0.05)
                {
                    EnergyActions.Build(sim, n.Id, f, gw, isPublic: true);
                    Departments.Note(sim, n, Departments.Energy, $"Ordered {gw.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} GW of public {cat.Plants[f].Name}.");
                }
            }
        }

        // One power link per decision, to the neighbour whose power is cheapest relative to ours (or along a congested link).
        if (s.Energy.Links.Count(l => (l.A == n.Id || l.B == n.Id) && l.Gw + l.BuildingGw > 0) >= p.AiLinksMax) return;
        double peak = ne.Demand / p.TwhPerGwYear * ne.PeakFactor;
        int bestOther = 0;
        double bestGap = 0, size = 0;
        foreach (var (a, b, _) in neighbours)
        {
            if (a != n.Id && b != n.Id) continue;
            int o = a == n.Id ? b : a;
            if (s.IsHuman(o)) continue; // no diplomacy inbox for the player yet
            var on = s.Nation(o);
            if (!EnergySystem.Active(on) || EnergyActions.LinkProblem(sim, n.Id, o, out bool sea) is not null) continue;
            var link = EnergyModel.Link(s.Energy, n.Id, o);
            // A link is sized to the smaller of the two grids.
            double step = p.AiLinkSizeShare * Math.Min(peak, on.Energy.Demand / p.TwhPerGwYear * on.Energy.PeakFactor);
            if (step <= 0 || (link is not null && link.Gw >= step * 4)) continue; // up to four steps per neighbour
            double gap = ne.Price > 0 ? (ne.Price - on.Energy.Price) / ne.Price : 0;
            if (ne.Shortfall > 0.01 && on.Energy.Margin > 1.1) gap = Math.Max(gap, 1);
            // A link that runs full all month is worth widening, whichever way it flows.
            if (link is not null && link.Gw > 0 && Math.Abs(link.Flow) >= 0.95 * link.Gw * p.TwhPerGwYear * p.LinkUtilization)
                gap = Math.Max(gap, p.AiLinkMinPriceGap + 0.01);
            if (gap > p.AiLinkMinPriceGap && gap > bestGap && EnergyActions.CanPayLink(sim, n, on, sea, step)) { bestGap = gap; bestOther = o; size = step; }
        }
        if (bestOther == 0) return;
        EnergyActions.LinkProblem(sim, n.Id, bestOther, out var undersea);
        if (healthy && EnergyActions.CanPayLink(sim, n, n, undersea, size))
        {
            EnergyActions.BuildLink(sim, n.Id, bestOther, size);
            Departments.Note(sim, n, Departments.Energy, $"Started a power link with {s.Nation(bestOther).Name}.");
        }
    }
}
