using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;
using Meridian.Sim.Military;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Finance;

/// <summary>Pure formulas of the finance system (no state changes).</summary>
public static class FinanceModel
{
    /// <summary>
    /// Tax bases as shares of GDP: income (wages: services, tech, most of manufacturing and half of farming), corporate
    /// (profits: resources, the rest of manufacturing and part of tech), consumption (household spending, rising in booms)
    /// and customs (imports).
    /// </summary>
    public static double[] Bases(NationState n)
    {
        var e = n.Economy;
        double g = Math.Max(e.Gdp, 1e-9);
        double income = (e.Services + 0.7 * e.TechSector + 0.6 * e.Manufacturing + 0.5 * e.Agriculture) / g;
        double corporate = (e.Resources + 0.4 * e.Manufacturing + 0.3 * e.TechSector + 0.15 * e.Services) / g;
        double consumption = 0.6;
        double customs = n.Trade.ImportValue / g;
        return [Math.Max(0.01, income), Math.Max(0.01, corporate), consumption, Math.Max(0.005, customs)];
    }

    /// <summary>Trade balance as a share of GDP.</summary>
    public static double TradeBalance(NationState n)
        => n.Economy.Gdp > 0 ? Math.Clamp((n.Trade.ExportValue - n.Trade.ImportValue) / n.Economy.Gdp, -0.5, 0.5) : 0;

    /// <summary>Real policy rate above neutral: positive is tight money, negative is loose.</summary>
    public static double RealGap(FinanceRules r, NationFinance f) => f.PolicyRate - f.Expected - r.NeutralReal;

    /// <summary>Yearly rate on new bonds: the rating's market rate plus the pass-through of tight or loose money.</summary>
    public static double IssueRate(EconomyParams p, FinanceRules r, NationEconomy e, NationFinance f)
        => Math.Max(0.005, EconomyModel.MarketRate(p, Math.Min(e.Rating, p.RatingRates.Length - 1)) + r.RatePassThrough * RealGap(r, f) + e.Path.Borrowing);

    /// <summary>Maturity of new bonds in years: long for good ratings, short for poor ones.</summary>
    public static int IssueYears(FinanceRules r, int rating) => Math.Max(1, r.IssueYears[Math.Clamp(rating, 0, r.IssueYears.Length - 1)]);

    /// <summary>World price index of oil, gas and food against their base prices.</summary>
    public static double Basket(Simulation sim)
    {
        var s = sim.State;
        if (s.Market.Price.Length == 0) return 0;
        double basket = 0;
        foreach (var g in GoodsCatalog.For(sim.Content).Goods)
            if (g.Id is "oil" or "gas" or "food" && g.Index < s.Market.Price.Length)
                basket += s.Market.Price[g.Index] / Math.Max(double.Epsilon, g.BasePrice);
        return basket;
    }

    /// <summary>Debt falling due within the given number of months (billions), market and official.</summary>
    public static double DueWithin(NationFinance f, int now, int months) => f.Ladder.Where(t => t.Due <= now + months).Sum(t => t.Principal);

    /// <summary>Why a nation may not restructure now (null when it may).</summary>
    public static string? RestructureBlock(Simulation sim, int nation)
    {
        var r = FinanceCatalog.For(sim.Content).Rules;
        var f = FinanceSystem.Get(sim, nation);
        var e = sim.State.Nation(nation).Economy;
        if (f == null) return "No finance records.";
        if (e.DefaultMonthsLeft > 0) return "Already in default.";
        if (Cabinet.CabinetSystem.Month(sim.State) - f.LastRestructure < 12 * r.RestructureCooldownYears) return "Restructured too recently.";
        double share = e.Revenue > 0 ? e.Interest / e.Revenue : 0;
        if (e.DebtRatio < r.RestructureDebtRatio && share < r.RestructureInterestShare)
            return $"Creditors refuse: debt {e.DebtRatio:P0} of GDP (needs {r.RestructureDebtRatio:P0}) or interest {share:P0} of revenue (needs {r.RestructureInterestShare:P0}).";
        return null;
    }

    /// <summary>Why a nation may not apply to the facility now (null when it may).</summary>
    public static string? FundBlock(Simulation sim, int nation)
    {
        var r = FinanceCatalog.For(sim.Content).Rules;
        var f = FinanceSystem.Get(sim, nation);
        var e = sim.State.Nation(nation).Economy;
        if (f == null) return "No finance records.";
        if (f.Programme != null) return "A programme is already running.";
        if (Cabinet.CabinetSystem.Month(sim.State) - f.LastProgramme < 12 * r.FundCooldownYears) return $"Programmes are at most once every {r.FundCooldownYears} years.";
        double share = e.Revenue > 0 ? e.Interest / e.Revenue : 0;
        if (e.DefaultMonthsLeft == 0 && e.Rating < r.FundEligibleRating && share < r.FundEligibleInterest)
            return "Only nations in distress qualify (rating B or worse, default, or heavy interest).";
        if (sim.State.Finance.Fund.Available < FundAmount(sim, nation) * 0.25 || FundAmount(sim, nation) <= 0) return "The facility has no funds to lend.";
        return null;
    }

    public static double FundAmount(Simulation sim, int nation)
    {
        var r = FinanceCatalog.For(sim.Content).Rules;
        return Math.Min(r.FundAccess * Math.Max(0, sim.State.Nation(nation).Economy.Gdp), sim.State.Finance.Fund.Available);
    }

    /// <summary>The yearly rate a lender charges: its own market rate plus a spread.</summary>
    public static double LoanRate(Simulation sim, int lender)
    {
        var p = EconomyParams.For(sim.Content);
        var r = FinanceCatalog.For(sim.Content).Rules;
        var e = sim.State.Nation(lender).Economy;
        return EconomyModel.MarketRate(p, Math.Min(e.Rating, p.RatingRates.Length - 1)) + r.LoanSpread;
    }

    /// <summary>Why a loan offer is invalid (null when valid).</summary>
    public static string? LoanBlock(Simulation sim, int lender, int borrower, double amount, int years)
    {
        var s = sim.State;
        var r = FinanceCatalog.For(sim.Content).Rules;
        if (!DiplomacyActions.Valid(s, lender) || !DiplomacyActions.Valid(s, borrower) || lender == borrower) return "Select another country.";
        if (FinanceSystem.Get(sim, lender) == null || FinanceSystem.Get(sim, borrower) == null) return "No finance records.";
        if (years < 1 || years > 15) return "Loans run 1 to 15 years.";
        var e = s.Nation(lender).Economy;
        if (!double.IsFinite(amount) || amount <= 0 || amount > r.LoanMaxShare * e.Gdp) return $"Loans are limited to {r.LoanMaxShare:P0} of GDP (${r.LoanMaxShare * e.Gdp:N1}bn).";
        if (amount > e.Treasury) return "Not enough money in the treasury.";
        if (e.DefaultMonthsLeft > 0) return "A defaulting government cannot lend.";
        if (s.Nation(borrower).Economy.DefaultMonthsLeft > 0) return "The borrower is in default.";
        if (s.Military.Wars.Any(w => w.Attackers.Contains(lender) && w.Defenders.Contains(borrower) || w.Defenders.Contains(lender) && w.Attackers.Contains(borrower))) return "At war.";
        return null;
    }

    /// <summary>Why <paramref name="borrower"/> would or would not take the loan, as lines that add to the decision (positive accepts).</summary>
    public static List<BreakdownLine> LoanAcceptance(Simulation sim, int lender, int borrower, double amount, double rate)
    {
        var s = sim.State;
        var p = EconomyParams.For(sim.Content);
        var e = s.Nation(borrower).Economy;
        double own = EconomyModel.MarketRate(p, Math.Min(e.Rating, p.RatingRates.Length - 1));
        var lines = new List<BreakdownLine>
        {
            new("Saving against own market rate", Math.Round((own - rate) * 1000, 1)),
            new("Opinion of the lender", Math.Round(DiplomacyModel.Opinion(sim, borrower, lender) / 5, 1)),
        };
        if (e.Treasury < Math.Max(0, e.Expenses)) lines.Add(new("Short of cash", 10));
        if (e.Balance < 0) lines.Add(new("Running a deficit", 5));
        if (e.DebtRatio > 1.2) lines.Add(new("Debt already high", -10));
        if (DiplomacyModel.Rivalry(s, borrower, lender, "military") || DiplomacyModel.Rivalry(s, borrower, lender, "economic")) lines.Add(new("Rival lender", -50));
        if (amount > 0.1 * Math.Max(e.Gdp, 1e-9)) lines.Add(new("Loan too large for the economy", -20));
        return lines;
    }

    public static bool Accepts(Simulation sim, int lender, int borrower, double amount, double rate)
        => LoanAcceptance(sim, lender, borrower, amount, rate).Sum(l => l.Value) > 0;
}
