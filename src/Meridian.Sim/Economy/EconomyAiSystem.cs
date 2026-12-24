using Meridian.Sim.Systems;

namespace Meridian.Sim.Economy;

/// <summary>
/// Economy AI for every nation except the player's. Monthly, before the economy pulse, it nudges the budget:
/// fund social needs (to its personality), hold military and research spending, close deficits by raising
/// taxes up to what the public tolerates, then cutting development and finally trimming social spending, and spend surpluses on development
/// and lower taxes. Development money is spent by auto-invest (always on for AI nations).
/// </summary>
public sealed class EconomyAiSystem : ISimSystem
{
    public string Name => "economy_ai";

    public void OnDay(Simulation sim)
    {
        var p = EconomyParams.For(sim.Content);
        foreach (var n in sim.Ai.Review(1))
        {
            Decide(p, n.Economy, n.Politics.Bias, sim, n.Id);
        }
    }

    public static void Decide(EconomyParams p, NationEconomy e) => Decide(p, e, null);

    /// <param name="b">Leader traits and accepted faction demands (null = none).</param>
    public static void Decide(EconomyParams p, NationEconomy e, Politics.AiBias? b, Simulation? sim = null, int nation = 0)
    {
        b ??= NoBias;
        double m = e.Modernization;
        e.AutoInvest = true;
        double step = p.AiTaxStep;

        // A nation in decline reforms: lighter armed forces in peacetime and less debt.
        var reform = sim is null ? (Military: double.PositiveInfinity, DebtCut: 0.0) : Decline.AiReform(sim, sim.State.Nation(nation));
        var aim = sim is null ? (Military: 1.0, Research: 1.0, Development: 1.0, Social: false, DebtTarget: double.PositiveInfinity) : Ideas.Ambitions.AiBudget(sim, sim.State.Nation(nation));
        double debtTarget = Math.Min(p.AiDebtTarget.At(m) / e.AiThrift - reform.DebtCut, aim.DebtTarget);
        // In a debt crisis the AI trims guns and labs before it lets the country default.
        bool crisis = e.DefaultMonthsLeft > 0 || e.DebtRatio > debtTarget + 0.3 || e.Interest > 0.6 * p.DefaultInterestShare * e.Revenue;
        e.Military = Toward(e.Military, crisis ? p.AiMilitaryMin : Math.Min(Math.Min(p.SliderMax, reform.Military), e.AiMilitary * b.Military * e.DiplomacyMilitary * aim.Military + b.MilitaryOffset), step);
        double research = Math.Max(0, p.ResearchInitial.At(m) * e.AiResearch * b.Research * aim.Research + b.ResearchOffset) * (crisis ? 0.5 : 1);
        if (sim is not null) research = Math.Max(research, Ideas.AutomatedPaths.AiResearchFloor(sim, sim.State.Nation(nation), crisis));
        e.Research = Toward(e.Research, Math.Min(p.SliderMax, research), step);

        // A promised or lobbied tax cut would undo every rise below and hide that the nation is cornered, so a debt crisis suspends it.
        double promisedCut = b.TaxOffset < 0 && crisis ? b.TaxOffset * p.AiCrisisPromises : b.TaxOffset;
        double normalTax = EconomyModel.NormalTax(p, e) + promisedCut;
        double taxCap = Math.Min(p.TaxMax, normalTax + 0.06 * e.AiThrift);
        double balanceShare = (e.Revenue - e.Expenses) * 12 / e.Gdp;
        double deficitAllowed = p.AiDeficitTarget / e.AiThrift;
        var repair = new Utility(Math.Max(-balanceShare - deficitAllowed, e.DebtRatio - debtTarget - 0.15));
        var growth = new Utility(Math.Min(balanceShare, debtTarget - e.DebtRatio));
        bool tighten = e.DefaultMonthsLeft > 0 || repair.Score > 0;
        bool loosen = growth.Score > 0;
        // Cornered: taxes at the cap and development at the floor while the books still need repair. Social spending is the last lever.
        bool cornered = tighten && e.TaxRate + step > taxCap && e.Development - p.AiDevStep < p.AiDevMin + b.DevelopmentOffset;
        double socialCut = cornered ? p.AiSocialAusterity : crisis ? p.AiSocialCrisis : 1;
        // Even the last lever stops where neglect starts to cost growth and approval.
        double social = Math.Max(e.SocialRequired * (1 - p.NeglectGrace), e.SocialRequired * e.AiSocial * b.Social * socialCut + b.SocialOffset);
        if (aim.Social && !tighten) social = Math.Max(social, e.SocialRequired);
        e.Social = Toward(e.Social, Math.Min(Math.Min(p.SocialSliderMax, p.SliderMax + e.Path.SocialNeed), social), step);
        sim?.Ai.Record(nation, "Budget", tighten ? "Consolidate" : loosen ? "Invest surplus" : "Hold",
            $"Balance {balanceShare:P1}, debt {e.DebtRatio:P1}, target {debtTarget:P1}", tighten ? repair : growth);

        if (tighten)
        {
            if (e.TaxRate + step <= taxCap) e.TaxRate += step;
            else if (e.Development - p.AiDevStep >= p.AiDevMin + b.DevelopmentOffset) e.Development -= p.AiDevStep;
        }
        else if (loosen)
        {
            if (e.Development + p.AiDevStep <= p.AiDevMax * aim.Development + b.DevelopmentOffset) e.Development += p.AiDevStep;
            else if (e.TaxRate - step >= Math.Max(p.TaxMin, normalTax)) e.TaxRate -= step;
        }
        // Unrest: ease an above-normal tax burden unless the books need repair.
        if (e.Stability < -1 && !tighten && e.TaxRate > normalTax && e.DefaultMonthsLeft == 0 && e.DebtRatio < debtTarget + 0.3)
            e.TaxRate = Math.Max(normalTax, e.TaxRate - step);
        // A promised development push is kept even when the books are tight.
        if (b.DevelopmentOffset > 0 && e.Development < p.AiDevMin + b.DevelopmentOffset) e.Development = Math.Min(p.AiDevMax + b.DevelopmentOffset, e.Development + p.AiDevStep);
        // A promised tax cut is kept outside a debt crisis.
        if (promisedCut < 0 && e.DefaultMonthsLeft == 0 && e.TaxRate > normalTax) e.TaxRate = Math.Max(normalTax, e.TaxRate - step);
        e.TaxRate = Math.Clamp(e.TaxRate, p.TaxMin, p.TaxMax);
    }

    private static readonly Politics.AiBias NoBias = new();

    private static double Toward(double value, double target, double step)
        => value < target ? Math.Min(target, value + step) : Math.Max(target, value - step);
}
