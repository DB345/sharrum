using Meridian.Sim.Systems;

namespace Meridian.Sim.Economy;

/// <summary>
/// Economy AI for every nation except the player's. Monthly, before the economy pulse, it nudges the budget:
/// fund social needs (to its personality), hold military and research spending, close deficits by raising
/// taxes up to what the public tolerates and then cutting development, and spend surpluses on development
/// and lower taxes. Development money is spent by auto-invest (always on for AI nations).
/// </summary>
public sealed class EconomyAiSystem : ISimSystem
{
    public string Name => "economy_ai";

    public void OnMonth(Simulation sim)
    {
        var p = EconomyParams.For(sim.Content);
        foreach (var n in sim.State.Nations)
        {
            if (!n.Exists || n.Id == sim.State.PlayerNation || n.Economy.Gdp <= 0) continue;
            Decide(p, n.Economy);
        }
    }

    public static void Decide(EconomyParams p, NationEconomy e)
    {
        double m = e.Modernization;
        e.AutoInvest = true;
        double step = p.AiTaxStep;

        double debtTarget = p.AiDebtTarget.At(m) / e.AiThrift;
        // In a debt crisis the AI trims guns and labs before it lets the country default.
        bool crisis = e.DefaultMonthsLeft > 0 || e.DebtRatio > debtTarget + 0.3 || e.Interest > 0.6 * p.DefaultInterestShare * e.Revenue;
        e.Social = Toward(e.Social, Math.Min(p.SliderMax, e.SocialRequired * e.AiSocial * (crisis ? 0.9 : 1)), step);
        e.Military = Toward(e.Military, crisis ? p.AiMilitaryMin : e.AiMilitary, step);
        e.Research = Toward(e.Research, Math.Min(p.SliderMax, p.ResearchInitial.At(m) * e.AiResearch * (crisis ? 0.5 : 1)), step);

        double normalTax = p.TaxNormal.At(m);
        double taxCap = Math.Min(p.TaxMax, normalTax + 0.06 * e.AiThrift);
        double balanceShare = (e.Revenue - e.Expenses) * 12 / e.Gdp;
        double deficitAllowed = p.AiDeficitTarget / e.AiThrift;
        bool tighten = e.DefaultMonthsLeft > 0 || -balanceShare > deficitAllowed || e.DebtRatio > debtTarget + 0.15;
        bool loosen = balanceShare > 0 && e.DebtRatio < debtTarget;

        if (tighten)
        {
            if (e.TaxRate + step <= taxCap) e.TaxRate += step;
            else if (e.Development - p.AiDevStep >= p.AiDevMin) e.Development -= p.AiDevStep;
        }
        else if (loosen)
        {
            if (e.Development + p.AiDevStep <= p.AiDevMax) e.Development += p.AiDevStep;
            else if (e.TaxRate - step >= Math.Max(p.TaxMin, normalTax)) e.TaxRate -= step;
        }
        // Unrest: ease an above-normal tax burden unless the books are in crisis.
        if (e.Stability < -1 && e.TaxRate > normalTax && e.DefaultMonthsLeft == 0 && e.DebtRatio < debtTarget + 0.3)
            e.TaxRate = Math.Max(normalTax, e.TaxRate - step);
        e.TaxRate = Math.Clamp(e.TaxRate, p.TaxMin, p.TaxMax);
    }

    private static double Toward(double value, double target, double step)
        => value < target ? Math.Min(target, value + step) : Math.Max(target, value - step);
}
