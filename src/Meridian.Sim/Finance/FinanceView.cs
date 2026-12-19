using Meridian.Sim.Cabinet;
using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Finance;

/// <summary>One tax kind: its share of the take, revenue last month (billions) and collection efficiency.</summary>
public sealed record TaxRow(string Id, string Name, double Share, double BaseShare, double Revenue, double Efficiency);
/// <summary>Debt falling due in one year bucket by holder (billions).</summary>
public sealed record MaturityRow(int Year, double Market, double Official, double Facility, double AverageRate);
/// <summary>A government-to-government loan (billions; yearly rate; due as months from now).</summary>
public sealed record LoanRow(int Counterparty, string Name, double Principal, double Rate, int DueInMonths, bool Owed);
public sealed record LoanOfferRow(int Id, int Lender, string Name, double Amount, int Years, double Rate, int ExpiresInMonths, BreakdownLine[] Assessment);
public sealed record LedgerRow(string Label, double Amount, bool Recurring);
public sealed record FacilityView(string Name, double Capital, double Lent, double Available, double Quota, bool InProgramme,
    double ProgrammeAmount, double Disbursed, int MonthsLeft, bool Suspended, double MilitaryCap, double SocialCap, double TaxFloor, double Offer, string? Block);

/// <summary>
/// The player's finance desk: monetary conditions, the business cycle, the tax mix, the debt ladder, loans, the facility,
/// the restructuring option and the last closed treasury ledger (which must reconcile: <see cref="Unexplained"/> = 0).
/// </summary>
public sealed record FinanceDesk(
    long Revision,
    string BankMode, double PolicyRate, double ManualRate, double NeutralRate, double RealRate,
    double Inflation, double Expected, double Target, double PriceLevel,
    double Currency, double ImportPower, double CurrencyAdjustment,
    double OutputGap, double TrendGrowth, string Phase, int PhaseMonths, double MonetaryDrag,
    double TaxYield, double InvestmentClimate, double CustomsDrag, double FinanceStability,
    TaxRow[] Taxes, double MixStep, bool CanChangeMix,
    double Printing, double PrintMax, double Printed, int ArrearsMonths,
    double Debt, double AverageRate, double FloatingShift, int Rating, string RatingName,
    double Due12, double Due24, MaturityRow[] Maturities, int IssueYears, double IssueRate,
    LoanRow[] Loans, double Claims, double LoanIncome, LoanOfferRow[] Offers,
    FacilityView Facility,
    string? RestructureBlock, double RestructureHaircut, int Restructurings,
    LedgerRow[] Ledger, double Opening, double Closing, double Unexplained, double UnexplainedDebt, LedgerRow[] DebtMoves, double LendingLimit, double LendingRate, double AnnualBalance)
{
    public static FinanceDesk? Build(Simulation sim, int nation)
    {
        var s = sim.State;
        var f = FinanceSystem.Get(sim, nation);
        if (f == null || !FinanceSystem.Active(sim) || nation < 1 || nation > s.Nations.Count) return null;
        var cat = FinanceCatalog.For(sim.Content);
        var r = cat.Rules;
        var p = EconomyParams.For(sim.Content);
        var n = s.Nation(nation);
        var e = n.Economy;
        int now = CabinetSystem.Month(s);
        var taxes = Enumerable.Range(0, FinanceCatalog.Kinds).Select(i => new TaxRow(cat.Taxes[i].Id, cat.Taxes[i].Name, f.Mix[i], f.BaseMix[i], f.Collected[i], cat.Taxes[i].EfficiencyAt(e.Modernization))).ToArray();
        var buckets = f.Ladder.GroupBy(t => Math.Max(0, (t.Due - now - 1) / 12)).OrderBy(g => g.Key).Select(g =>
        {
            double sum = g.Sum(t => t.Principal);
            return new MaturityRow(g.Key + 1, g.Where(t => t.Holder == 0).Sum(t => t.Principal), g.Where(t => t.Holder > 0).Sum(t => t.Principal),
                g.Where(t => t.Holder == -1).Sum(t => t.Principal), sum > 0 ? g.Sum(t => t.Principal * t.Rate) / sum : 0);
        }).ToArray();
        var loans = new List<LoanRow>();
        foreach (var t in f.Ladder.Where(t => t.Holder > 0))
            loans.Add(new LoanRow(t.Holder, s.Nation(t.Holder).Name, t.Principal, t.Rate, t.Due - now, true));
        foreach (var (id, other) in s.Finance.Nations)
            foreach (var t in other.Ladder.Where(t => t.Holder == nation))
                loans.Add(new LoanRow(id, s.Nation(id).Name, t.Principal, t.Rate, t.Due - now, false));
        var offers = s.Finance.Offers.Where(o => o.Borrower == nation).OrderBy(o => o.Id)
            .Select(o => new LoanOfferRow(o.Id, o.Lender, s.Nation(o.Lender).Name, o.Amount, o.Years, o.Rate, o.Expires - now, FinanceModel.LoanAcceptance(sim, o.Lender, nation, o.Amount, o.Rate).ToArray())).ToArray();
        var fund = s.Finance.Fund;
        var pr = f.Programme;
        var facility = new FacilityView(r.FundName, fund.Capital, fund.Lent, fund.Available, fund.Quotas.GetValueOrDefault(nation), pr != null,
            pr?.Amount ?? 0, pr?.Disbursed ?? 0, pr?.MonthsLeft ?? 0, pr?.Suspended ?? false, pr?.Caps[0] ?? 0, pr?.Caps[1] ?? 0, pr?.Caps[2] ?? 0,
            FinanceModel.FundAmount(sim, nation), FinanceModel.FundBlock(sim, nation));
        var l = e.Ledger;
        var fl = l.LastFlow;
        var ledger = new List<LedgerRow>
        {
            new("Revenue", e.Revenue, true),
            new("Spending", -e.Expenses, true),
            new("Market borrowing", fl.Borrowed, true),
            new("Repayment from surplus", -fl.Repaid, true),
        };
        if (fl.WrittenOff != 0) ledger.Add(new("Unpaid bills written off", fl.WrittenOff, true));
        ledger.AddRange(l.LastPostings.Select(kv => new LedgerRow(kv.Key, kv.Value, false)));
        double neutral = r.NeutralReal + f.Expected;
        int rating = Math.Min(e.Rating, p.RatingNames.Length - 1);
        return new FinanceDesk(s.Finance.Revision,
            f.Mode == Meridian.Sim.Finance.BankMode.Manual ? "manual" : "auto", f.PolicyRate, f.ManualRate, neutral, f.PolicyRate - f.Expected,
            f.Inflation, f.Expected, f.Target, f.PriceLevel,
            f.Currency, f.Currency, e.CurrencyAdjustment,
            f.Gap, f.TrendGrowth, Cycle.Names[f.Phase], f.PhaseMonths, e.MonetaryDrag,
            e.TaxYield, e.InvestmentClimate, f.MixDrag, e.FinanceStability,
            taxes, r.MixStep, f.LastMixChange < now,
            f.Printing, r.PrintMax, f.Printed, f.ArrearsMonths,
            e.Debt, e.InterestRate, f.FloatingShift, rating, p.RatingNames[rating],
            FinanceModel.DueWithin(f, now, 12), FinanceModel.DueWithin(f, now, 24), buckets, FinanceModel.IssueYears(r, e.Rating), FinanceModel.IssueRate(p, r, e, f),
            loans.ToArray(), FinanceActions.Claims(s, nation), f.LoanIncome, offers,
            facility,
            FinanceModel.RestructureBlock(sim, nation), r.RestructureHaircut, f.Restructurings,
            ledger.ToArray(), l.Opening - ledger.Sum(x => x.Amount), l.Opening, l.Unexplained, l.UnexplainedDebt,
            l.DebtMoves.Select(kv => new LedgerRow(kv.Key, kv.Value, false)).ToArray(),
            e.DefaultMonthsLeft>0 ? 0 : Math.Max(0,Math.Min(e.Treasury,r.LoanMaxShare*e.Gdp)),FinanceModel.LoanRate(sim,nation),12*e.Balance);
    }
}
