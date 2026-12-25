using Meridian.Sim.Economy;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Industry;

/// <summary>
/// Pure formulas of the industrial economy, shared by the system, the AI and the presentation so explanations match
/// what the simulation computes. Money is billions of 1999 US$ per year unless a name says otherwise.
/// </summary>
public static class IndustryModel
{
    public static double Lerp(double a, double b, double t) => a + (b - a) * Math.Clamp(t, 0, 1);

    /// <summary>How much of each industry an economy calls for: content weight, tilted by development and by domestic supply of its inputs.</summary>
    public static double Weight(IndustryDef d, NationState n)
    {
        double w = d.Weight * Math.Exp(d.TechTilt * (n.Economy.Modernization - 0.5));
        if (d.InputTilt > 0 && d.Goods.Length > 0)
        {
            double self = 0, total = 0;
            foreach (var (g, weight) in d.Goods)
            {
                double demand = n.Trade.Demand.Length > g ? n.Trade.Demand[g] : 0;
                double production = n.Trade.Production.Length > g ? n.Trade.Production[g] : 0;
                self += weight * Math.Min(2, demand > 0 ? production / demand : production > 0 ? 2 : 0);
                total += weight;
            }
            w *= 1 + d.InputTilt * (total > 0 ? self / total : 0);
        }
        return w;
    }

    /// <summary>Manufacturing before the industrial factor, so requirements do not feed back on themselves.</summary>
    public static double RawManufacturing(NationEconomy e) => Math.Max(0, e.Manufacturing) / Math.Max(0.25, e.IndustryOutput);

    /// <summary>Workers per billion of value added fall as productivity rises with development.</summary>
    public static double Productivity(IndustryRules r, NationEconomy e) => Lerp(r.ProductivityLow, r.ProductivityHigh, e.Modernization);

    public static double LaborShare(IndustryRules r, NationEconomy e) => Lerp(r.LaborShareLow, r.LaborShareHigh, e.Modernization);

    /// <summary>Share of a good's demand bought abroad (0..1).</summary>
    public static double ImportShare(NationTrade t, int good)
    {
        double d = t.Demand.Length > good ? t.Demand[good] : 0;
        return d > 0 ? Math.Clamp(t.Imports[good] / d, 0, 1) : 0;
    }

    /// <summary>Availability of the input mix: half the weighted average, half the scarcest input, so one missing input hurts without stopping everything.</summary>
    public static double Inputs(IndustryDef d, NationTrade t, IReadOnlyList<IndustryLine> lines)
    {
        double sum = 0, weights = 0, min = 1;
        foreach (var (g, w) in d.Goods)
        {
            double a = 1 - Math.Clamp(t.Shortage.Length > g ? t.Shortage[g] : 0, 0, 1);
            sum += w * a; weights += w; min = Math.Min(min, a);
        }
        foreach (var (i, w) in d.Industries)
        {
            double a = lines.Count > i ? lines[i].Fill : 1;
            sum += w * a; weights += w; min = Math.Min(min, a);
        }
        return weights > 0 ? 0.5 * sum / weights + 0.5 * min : 1;
    }

    /// <summary>Electricity: an energy-hungry industry suffers more from the national manufacturing power factor.</summary>
    public static double Power(IndustryDef d, NationEconomy e)
    {
        double f = e.EnergyFactor.Length > 2 ? e.EnergyFactor[2] : 1;
        return Math.Clamp(1 - d.Energy * (1 - f), 0, 1);
    }

    /// <summary>Margin on output: base margin, scarcity, input prices and the price of the good made.</summary>
    public static double Margin(IndustryRules r, IndustryDef d, IndustryLine l, MarketState m)
    {
        double effective = l.Capacity * l.Availability;
        double scarcity = effective > 0 ? Math.Clamp(l.Required / effective - 1, -1, 1) : 1;
        double cost = 0, weights = 0;
        foreach (var (g, w) in d.Goods)
        {
            if (m.BasePrice.Length <= g || m.BasePrice[g] <= 0) continue;
            cost += w * (m.Price[g] / m.BasePrice[g] - 1); weights += w;
        }
        double price = d.Good >= 0 && m.BasePrice.Length > d.Good && m.BasePrice[d.Good] > 0 ? m.Price[d.Good] / m.BasePrice[d.Good] - 1 : 0;
        double margin = d.Margin + r.ScarcityMargin * scarcity - r.InputCostPass * (weights > 0 ? cost / weights : 0) + r.InputCostPass * price;
        return Math.Clamp(margin, r.MinMargin, r.MaxMargin);
    }

    public static double Output(IndustryLine l) => Math.Min(l.Capacity * l.Availability, l.Required);

    /// <summary>Weighted fill of requirements across industries (0..1).</summary>
    public static double Fill(IndustryCatalog cat, NationIndustry ni)
    {
        double sum = 0, w = 0;
        for (int i = 0; i < cat.Count && i < ni.Lines.Count; i++)
        {
            double r = ni.Lines[i].Required;
            sum += r * ni.Lines[i].Fill; w += r;
        }
        return w > 0 ? sum / w : 1;
    }

    /// <summary>Manufacturing multiplier: the tracked share of manufacturing moves with the fill relative to the start.</summary>
    public static double OutputFactor(IndustryRules r, double fill, double baselineFill)
        => Math.Clamp(1 + r.Coverage * (fill / Math.Max(0.05, baselineFill) - 1), 1 - r.MaxEffect, 1 + r.MaxEffect);

    /// <summary>Capacity multiplier on a traded good: coverage of requirements relative to the start, so ordinary growth does not count twice.</summary>
    public static double TradeFactor(Simulation sim, int nation, int good)
    {
        var w = sim.State.Industry;
        if (w.Nations.Count == 0 || !w.Nations.TryGetValue(nation, out var ni)) return 1;
        var cat = IndustryCatalog.For(sim.Content);
        if (good < 0 || good >= cat.ByGood.Length) return 1;
        int i = cat.ByGood[good];
        if (i < 0 || i >= ni.Lines.Count) return 1;
        var l = ni.Lines[i];
        if (l.Baseline <= 0 || l.Required <= 0) return 1;
        // Ordinary capacity counts up to the normal headroom, so a shrinking economy with idle plants does not export more;
        // directed plants add on top.
        double ordinary = Math.Min(cat.Rules.Headroom, Math.Max(0, l.Capacity - l.Directed) / l.Required);
        double now = (ordinary + l.Directed / l.Required) * (1 - l.Damage);
        return Math.Clamp(now / Math.Min(cat.Rules.Headroom, l.Baseline), cat.Rules.TradeFactorMin, cat.Rules.TradeFactorMax);
    }

    /// <summary>Cost of one public project of a given size step for an industry, and the capacity it adds.</summary>
    public static (double Capacity, double Cost) ProjectTerms(IndustryRules r, IndustryDef d, IndustryLine l, int size, IndustrialPolicy policy)
    {
        double step = r.ProjectSteps[Math.Clamp(size, 0, r.ProjectSteps.Length - 1)];
        double capacity = Math.Max(l.Required, l.Capacity) * step;
        double cost = capacity * d.CapitalPerBn * (policy == IndustrialPolicy.StateLed ? r.StateBuildDiscount : 1);
        return (capacity, cost);
    }

    /// <summary>Deliberately built capacity of a traded good that can find buyers abroad.</summary>
    public static double Exports(IndustryRules r, IndustryDef d, IndustryLine l) => d.Good >= 0 ? Math.Min(l.Directed, r.ExportRoom * l.Required) : 0;

    /// <summary>Capacity with no use at home or abroad, beyond the normal headroom.</summary>
    public static double Idle(IndustryRules r, IndustryDef d, IndustryLine l) => Math.Max(0, l.Capacity - l.Required * r.Headroom - Exports(r, d, l));

    /// <summary>What makes it hard for an industry to stay open. Distress moves toward the sum.</summary>
    public static (string Cause, double Value)[] Troubles(IndustryRules r, IndustryDef d, IndustryLine l, NationEconomy e, int cycle) =>
    [
        ("idle plants", l.Capacity > 0 ? r.DistressIdle * Idle(r, d, l) / l.Capacity : 0),
        ("losses", r.DistressLoss * Math.Max(0, r.DistressBreakEven - l.Margin)),
        ("recession", cycle == Finance.Cycle.Recession ? r.DistressSlump : cycle == Finance.Cycle.Recovery ? r.DistressRecovery : 0),
        ("dear credit", Math.Min(0.4, r.DistressRates * Math.Max(0, e.InterestRate + e.RateShift - r.DistressRateFrom))),
        ("missing inputs, workers or power", r.DistressSupply * Math.Max(0, 1 - l.Availability - r.DistressSupplySlack)),
    ];

    /// <summary>Monthly cost of keeping a troubled industry open.</summary>
    public static double RescueCost(IndustryRules r, IndustryDef d, IndustryLine l) => r.RescueCost * l.Capacity * d.CapitalPerBn * l.Distress / 12;

    /// <summary>Monthly private capital committed to an industry, before the build delay.</summary>
    public static double PrivateCommitment(IndustryRules r, IndustryDef d, IndustryLine l, NationState n, IndustrialPolicy policy)
    {
        var e = n.Economy;
        // Plants built on purpose count too, except those that sell abroad: owners do not build what already stands idle.
        double gap = l.Required * r.Headroom - (l.Capacity - Exports(r, d, l)) - l.Pipeline;
        if (gap <= 0 || l.Margin <= 0 || e.DefaultMonthsLeft > 0) return 0;
        double rate = r.PrivateRate * Math.Clamp(1 + r.PrivateStability * e.Stability, 0.1, 2.5);
        rate /= 1 + r.PrivateRateSensitivity * Math.Max(0, e.InterestRate + e.RateShift - 0.05);
        rate *= Math.Clamp(l.Margin / Math.Max(0.02, d.Margin), 0, 2);
        rate *= e.InvestmentClimate;
        if (policy == IndustrialPolicy.StateLed) rate *= r.StatePrivatePenalty;
        if (policy == IndustrialPolicy.Targeted && d.Strategic) rate *= r.SubsidyPull;
        return gap * Math.Min(1, rate);
    }

    /// <summary>Monthly upkeep the state pays for its share of an industry.</summary>
    public static double Maintenance(IndustryRules r, IndustryDef d, IndustryLine l) => l.StateShare * l.Capacity * d.CapitalPerBn * r.Maintenance / 12;

    /// <summary>Monthly subsidy under a targeted policy (strategic industries only).</summary>
    public static double Subsidy(IndustryRules r, IndustryDef d, IndustryLine l, IndustrialPolicy policy)
        => policy == IndustrialPolicy.Targeted && d.Strategic ? r.SubsidyRate * Output(l) / 12 : 0;
}
