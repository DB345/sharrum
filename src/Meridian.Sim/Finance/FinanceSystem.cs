using Meridian.Sim.Cabinet;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.Finance;

/// <summary>
/// Monthly, straight after the budget: closes the treasury ledger, keeps the debt ladder in step with the debt (new
/// issues, repayments, maturities, rollover crises, surprise-inflation erosion), pays lenders, runs the central bank,
/// inflation, the currency and the business cycle, collects facility quotas and disburses programmes, and sets the
/// effects the economy reads next month (tax yield, monetary drag, investment climate, currency and stability).
/// Nations are processed in id order.
/// </summary>
public sealed class FinanceSystem : ISimSystem
{
    public string Name => "finance";

    public static bool Active(Simulation sim) => FinanceCatalog.For(sim.Content).Present && sim.State.Finance.Nations.Count > 0;

    public static NationFinance? Get(Simulation sim, int nation) => sim.State.Finance.Nations.GetValueOrDefault(nation);

    public static void Initialize(Simulation sim)
    {
        var cat = FinanceCatalog.For(sim.Content);
        if (!cat.Present) return;
        var w = sim.State.Finance;
        w.Nations.Clear();
        foreach (var n in sim.State.Nations)
            if (n.Exists) Setup(sim, cat, n);
        w.Revision++;
    }

    public static NationFinance Setup(Simulation sim, FinanceCatalog cat, NationState n)
    {
        var r = cat.Rules;
        var e = n.Economy;
        var w = sim.State.Finance;
        var f = new NationFinance();
        double m = e.Modernization;
        f.Mix = cat.DefaultMix(n.Politics.EconomicModel, m);
        f.BaseMix = (double[])f.Mix.Clone();
        f.BaseShare = FinanceModel.Bases(n);
        f.Target = Lerp(r.TargetInflation, m);
        f.Inflation = f.Expected = f.Target;
        f.PolicyRate = f.ManualRate = r.NeutralReal + f.Target;
        f.Potential = Math.Max(e.Gdp, 1e-9);
        f.TrendGrowth = Lerp(r.PotentialTrend, m);
        f.BaseTrade = FinanceModel.TradeBalance(n);
        f.AiNextReview = n.Id % Math.Max(1, r.AiReviewMonths);
        // Spread the 1999 debt evenly over the ladder at the nation's average rate.
        int now = CabinetSystem.Month(sim.State);
        int years = Math.Max(1, r.LadderYears);
        if (e.Debt > 0)
            for (int y = 0; y < years; y++)
                f.Ladder.Add(new Tranche { Id = w.NextTranche++, Holder = 0, Principal = e.Debt / years, Rate = e.InterestRate, Due = now + 12 * y + 1 + n.Id % 12 });
        // A new nation starts with a clean book, not with its parent's open entries.
        e.Ledger.Postings.Clear();
        e.Ledger.PendingDebt.Clear();
        e.Ledger.Opening = e.Treasury;
        e.Ledger.OpeningDebt = e.Debt;
        e.Ledger.Open = true;
        e.Flow = new BudgetFlow();
        w.Nations[n.Id] = f;
        return f;
    }

    internal static double Lerp(double[] v, double m) => v[0] + (v[1] - v[0]) * Math.Clamp(m, 0, 1);

    public void OnMonth(Simulation sim)
    {
        var cat = FinanceCatalog.For(sim.Content);
        if (!cat.Present) return;
        var s = sim.State;
        var w = s.Finance;
        var p = EconomyParams.For(sim.Content);
        var r = cat.Rules;
        int now = CabinetSystem.Month(s);
        var owned = WorldSetup.ProvincesByOwner(s);
        foreach (var (_, fx) in w.Nations) fx.LoanIncome = 0;
        double worldGdp = 0, worldReal = 0;
        foreach (var n in s.Nations)
            if (n.Exists && w.Nations.TryGetValue(n.Id, out var f0))
            {
                worldGdp += Math.Max(0, n.Economy.Gdp);
                worldReal += Math.Max(0, n.Economy.Gdp) * FinanceModel.RealGap(r, f0);
            }
        worldReal = worldGdp > 0 ? worldReal / worldGdp : 0;
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            if (!w.Nations.TryGetValue(n.Id, out var f)) f = Setup(sim, cat, n);
            var e = n.Economy;
            Ladder(sim, p, r, n, f, now);
            Monetary(sim, r, n, f, worldReal);
            Taxes(cat, n, f);
            Maintain(s, r, e, owned[n.Id]);
            Quota(sim, r, n, worldGdp);
            Programme(sim, r, n, f, now);
            if (f.Printing > 0 && e.Gdp > 0)
            {
                double printed = f.Printing * e.Gdp / 12;
                Ledger.Post(e, "Central bank financing", printed);
                f.Printed += printed;
            }
            Ledger.Close(e);
        }
        RecountFund(s);
        w.Offers.RemoveAll(o => o.Expires < now || !s.Nation(o.Borrower).Exists || !s.Nation(o.Lender).Exists);
        w.Revision++;
    }

    // ---- Debt ladder ----

    private static void Ladder(Simulation sim, EconomyParams p, FinanceRules r, NationState n, NationFinance f, int now)
    {
        var s = sim.State;
        var e = n.Economy;
        var w = s.Finance;
        double total = f.Ladder.Sum(t => t.Principal);
        double diff = e.Debt - total;
        bool haircut = e.Ledger.LastFlow.Haircut > 0 || e.Flow.Haircut > 0;
        if (haircut && total > 0)
        {
            // Default: every creditor but the facility takes the same loss.
            double senior = f.Ladder.Where(t => t.Holder == -1).Sum(t => t.Principal);
            double k = total - senior > 0 ? Math.Max(0, e.Debt - senior) / (total - senior) : 1;
            foreach (var t in f.Ladder.Where(t => t.Holder != -1))
            {
                double loss = t.Principal * (1 - k);
                if (t.Holder > 0 && loss > 0 && s.Nation(t.Holder).Exists)
                    DiplomacyActions.AddModifier(s, t.Holder, n.Id, "defaulted_on_us", FinanceCatalog.For(sim.Content).Rules.LoanDefaultOpinion, r.LoanOpinionDecay);
                t.Principal *= k;
            }
            SwapBonds(w, r, p, f, now);
            diff = e.Debt - f.Ladder.Sum(t => t.Principal);
        }
        if (diff > 1e-9)
            f.Ladder.Add(new Tranche { Id = w.NextTranche++, Holder = 0, Principal = diff, Rate = FinanceModel.IssueRate(p, r, e, f), Due = now + 12 * FinanceModel.IssueYears(r, e.Rating) });
        else if (diff < -1e-9)
        {
            double cut = -diff;
            foreach (var t in f.Ladder.Where(t => t.Holder == 0).OrderBy(t => t.Due).ThenBy(t => t.Id))
            {
                double x = Math.Min(cut, t.Principal);
                t.Principal -= x; cut -= x;
                if (cut <= 0) break;
            }
            if (cut > 1e-9)
            {
                double rest = f.Ladder.Sum(t => t.Principal);
                double k = rest > 0 ? Math.Max(0, rest - cut) / rest : 0;
                foreach (var t in f.Ladder) t.Principal *= k;
            }
        }
        f.Ladder.RemoveAll(t => t.Principal <= 1e-9);

        // Surprise inflation erodes local-currency market debt; surprise deflation adds to it.
        double surprise = Math.Clamp(f.Inflation - f.Expected, -0.2, 1.0);
        double market = f.Ladder.Where(t => t.Holder == 0).Sum(t => t.Principal);
        if (market > 0 && Math.Abs(surprise) > 1e-6)
        {
            double change = -market * Lerp(r.DomesticShare, e.Modernization) * surprise * r.SurpriseErosion / 12;
            change = Math.Max(change, -market * 0.5);
            double k = (market + change) / market;
            foreach (var t in f.Ladder.Where(t => t.Holder == 0)) t.Principal *= k;
            Ledger.Debt(e, "Inflation erosion", change);
        }

        // Maturities.
        bool inDefault = e.DefaultMonthsLeft > 0;
        foreach (var t in f.Ladder.Where(t => t.Due <= now).OrderBy(t => t.Due).ThenBy(t => t.Id).ToList())
        {
            if (inDefault) { t.Due = now + 12; continue; }
            if (t.Holder == 0)
            {
                if (e.Rating >= r.RolloverClosedRating)
                {
                    if (e.Treasury >= t.Principal)
                    {
                        Ledger.Post(e, "Bond redemption", -t.Principal);
                        Ledger.Debt(e, "Bond redemption", -t.Principal);
                        t.Principal = 0;
                        continue;
                    }
                    // Rollover crisis: nobody will refinance and the treasury cannot pay.
                    EconomySystem.Default(p, e);
                    CabinetSystem.Log(sim, n.Id, "Finance", "Rollover crisis", $"${t.Principal:N1}bn of bonds fell due and markets refused to refinance them. The government defaulted.");
                    Ladder(sim, p, r, n, f, now);
                    return;
                }
                t.Rate = FinanceModel.IssueRate(p, r, e, f);
                t.Due = now + 12 * FinanceModel.IssueYears(r, e.Rating);
                continue;
            }
            // Official loans: repay from cash, otherwise refinance the principal on the market.
            double pay = Math.Min(t.Principal, Math.Max(0, e.Treasury));
            if (pay > 0)
            {
                Ledger.Post(e, "Official loan repayments", -pay);
                Ledger.Debt(e, "Official loan repayments", -pay);
            }
            double rest = t.Principal - pay;
            if (rest > 0)
                f.Ladder.Add(new Tranche { Id = s.Finance.NextTranche++, Holder = 0, Principal = rest, Rate = FinanceModel.IssueRate(p, r, e, f), Due = now + 12 * FinanceModel.IssueYears(r, e.Rating) });
            Repaid(s, t.Holder, t.Principal);
            t.Principal = 0;
        }
        f.Ladder.RemoveAll(t => t.Principal <= 1e-9);
        f.Ladder.Sort((a, b) => a.Due != b.Due ? a.Due.CompareTo(b.Due) : a.Id.CompareTo(b.Id));
        MergeBonds(f.Ladder);

        // Interest to official lenders (paid by the borrower as part of debt service).
        if (!inDefault)
            foreach (var t in f.Ladder.Where(t => t.Holder != 0))
            {
                double interest = t.Principal * t.Rate / 12;
                if (t.Holder == -1) s.Finance.Fund.Capital += interest;
                else if (s.Nation(t.Holder).Exists)
                {
                    Ledger.Post(s.Nation(t.Holder).Economy, "Loan interest received", interest);
                    if (s.Finance.Nations.TryGetValue(t.Holder, out var lf)) lf.LoanIncome += interest;
                }
            }
        double sum = f.Ladder.Sum(t => t.Principal);
        if (sum > 0) e.InterestRate = f.Ladder.Sum(t => t.Principal * t.Rate) / sum;
    }

    /// <summary>
    /// The settlement of a default: market bonds are exchanged for new ones at the same average rate, falling due evenly over the
    /// ladder once the exclusion ends. Without it every bond that matured in default came due at once on the way out, before
    /// markets reopened, and forced the next default.
    /// </summary>
    private static void SwapBonds(FinanceWorld w, FinanceRules r, EconomyParams p, NationFinance f, int now)
    {
        var old = f.Ladder.Where(t => t.Holder == 0 && t.Principal > 0).ToList();
        double sum = old.Sum(t => t.Principal);
        if (sum <= 0) return;
        double rate = old.Sum(t => t.Principal * t.Rate) / sum;
        f.Ladder.RemoveAll(t => t.Holder == 0);
        int years = Math.Max(1, r.LadderYears);
        for (int y = 1; y <= years; y++)
            f.Ladder.Add(new Tranche { Id = w.NextTranche++, Holder = 0, Principal = sum / years, Rate = rate, Due = now + p.DefaultExclusionMonths + 12 * y });
    }

    /// <summary>
    /// Combines market bonds that fall due in the same month at the principal-weighted rate, so total debt and yearly
    /// interest are unchanged. The earliest tranche in list order survives. Facility and bilateral loans stay separate.
    /// </summary>
    public static void MergeBonds(List<Tranche> ladder)
    {
        var byDue = new Dictionary<int, Tranche>();
        foreach (var t in ladder)
        {
            if (t.Holder != 0 || t.Principal <= 0) continue;
            if (byDue.TryAdd(t.Due, t)) continue;
            var kept = byDue[t.Due];
            double sum = kept.Principal + t.Principal;
            kept.Rate = (kept.Principal * kept.Rate + t.Principal * t.Rate) / sum;
            kept.Principal = sum;
            t.Principal = 0;
        }
        ladder.RemoveAll(t => t.Holder == 0 && t.Principal <= 0);
    }

    private static void Repaid(GameState s, int holder, double principal)
    {
        if (holder == -1) s.Finance.Fund.Lent = Math.Max(0, s.Finance.Fund.Lent - principal);
        else if (holder > 0 && s.Nation(holder).Exists) Ledger.Post(s.Nation(holder).Economy, "Loan principal received", principal);
    }

    internal static void RecountFund(GameState s)
    {
        double lent = 0;
        foreach (var (_, f) in s.Finance.Nations)
            foreach (var t in f.Ladder)
                if (t.Holder == -1) lent += t.Principal;
        var fund = s.Finance.Fund;
        if (lent < fund.Lent - 1e-9) fund.Capital = Math.Max(0, fund.Capital - (fund.Lent - lent));
        fund.Lent = lent;
    }

    /// <summary>
    /// Business cycle phase. A recession is output below trend and still falling for <c>recessionMonths</c> consecutive months,
    /// not a one-month dip: single-month input shortages used to put a third of the world into recession for a month at a time.
    /// Updates the slump counter.
    /// </summary>
    public static int CyclePhase(FinanceRules r, NationFinance f, double gdp, double priorOutput)
    {
        bool slumping = f.Gap < r.RecessionGap && gdp < priorOutput && f.Gap <= f.LastGap;
        f.Slump = slumping ? f.Slump + 1 : 0;
        return f.Gap > r.OverheatGap || f.Gap > 0 && f.Inflation > f.Target + r.OverheatInflation ? Cycle.Overheating
            : slumping && (f.Slump >= r.RecessionMonths || f.Phase == Cycle.Recession) ? Cycle.Recession
            : f.Gap < 0 && (f.Phase == Cycle.Recession || f.Phase == Cycle.Recovery) ? Cycle.Recovery
            : Cycle.Expansion;
    }

    // ---- Central bank, inflation, currency and the cycle ----

    private static void Monetary(Simulation sim, FinanceRules r, NationState n, NationFinance f, double worldReal)
    {
        var s = sim.State;
        var e = n.Economy;
        double m = e.Modernization;
        // Commodity basket (oil, gas, food) and currency moves feed import prices.
        double basket = FinanceModel.Basket(sim);
        double shock = f.LastBasket > 0 ? Math.Clamp(basket / f.LastBasket - 1, -0.5, 0.5) : 0;
        f.LastBasket = basket;
        f.ImportShock = f.ImportShock * 0.9 + 0.1 * 12 * shock;

        // Trend output learns the economy's growth rate; the gap is GDP against it.
        double priorOutput = f.Potential * (1 + f.Gap);
        f.LastGap = f.Gap;
        f.TrendGrowth += (Math.Clamp(e.Growth, -0.1, 0.15) - f.TrendGrowth) * 0.02;
        f.Potential *= 1 + f.TrendGrowth / 12;
        if (e.Gdp > 0) f.Potential += (e.Gdp - f.Potential) * r.PotentialAdjust;
        f.Gap = f.Potential > 0 && e.Gdp > 0 ? Math.Clamp(e.Gdp / f.Potential - 1, -0.5, 0.5) : 0;

        var cat = FinanceCatalog.For(sim.Content);
        double mixInflation = 0;
        for (int i = 0; i < FinanceCatalog.Kinds; i++) mixInflation += (f.Mix[i] - f.BaseMix[i]) * cat.Taxes[i].Inflation * r.MixEffectScale;
        double anchor = Lerp(r.Anchoring, m);
        double pressure = anchor * f.Target + (1 - anchor) * f.Expected
            + r.GapInflation * f.Gap
            + r.ImportInflation * f.ImportShock
            + r.DepreciationInflation * f.DepreciationShock
            + r.PrintingInflation * f.Printing
            + mixInflation
            - r.RateInflation * FinanceModel.RealGap(r, f);
        f.Inflation = Math.Clamp(f.Inflation + (pressure - f.Inflation) * r.InflationPass, r.InflationMin, r.InflationMax);
        f.Expected += (f.Inflation - f.Expected) * r.ExpectationsPass;
        f.PriceLevel *= 1 + f.Inflation / 12;

        // Policy rate: a Taylor rule (with the cabinet's tighten/loosen stance) or the rate the player set.
        int stance = s.Affairs.Governments.TryGetValue(n.Id, out var ministry) ? ministry.Rate : 0;
        double desired = f.Mode == BankMode.Manual ? f.ManualRate
            : r.NeutralReal + f.Inflation + r.TaylorInflation * (f.Inflation - f.Target) + r.TaylorGap * f.Gap + stance * r.BiasStep;
        desired = Math.Clamp(desired, r.RateMin, r.RateMax);
        f.PolicyRate += (desired - f.PolicyRate) * r.RateSmoothing;
        double real = FinanceModel.RealGap(r, f);
        e.MonetaryDrag = Math.Clamp(r.DemandSensitivity * real, r.DemandMin, r.DemandMax);

        // Currency: rate differential, trade balance, inflation above target, excess debt and default.
        double last = f.Currency;
        double log = r.CurrencyRate * (real - worldReal)
            + r.CurrencyTrade * (FinanceModel.TradeBalance(n) - f.BaseTrade)
            - r.CurrencyInflation * Math.Max(0, f.Inflation - f.Target)
            - r.CurrencyDebt * Math.Max(0, e.DebtRatio - 1)
            - (e.DefaultMonthsLeft > 0 ? r.CurrencyDefault : 0);
        double target = Math.Clamp(Math.Exp(log), r.CurrencyMin, r.CurrencyMax);
        f.Currency = Math.Clamp(f.Currency + (target - f.Currency) * r.CurrencyAdjust, r.CurrencyMin, r.CurrencyMax);
        f.DepreciationShock = f.DepreciationShock * 0.9 + 0.1 * 12 * Math.Clamp(last / f.Currency - 1, -0.5, 0.5);
        double weak = 1 / f.Currency - 1;
        e.CurrencyAdjustment = -n.Trade.ImportValue * r.ImportPassThrough * weak + n.Trade.ExportValue * r.ExportBoost * weak;

        int phase = CyclePhase(r, f, e.Gdp, priorOutput);
        if (phase != f.Phase)
        {
            if (phase == Cycle.Recession && s.IsHuman(n.Id))
                CabinetSystem.Log(sim, n.Id, "Finance", "Recession", $"Output is {-f.Gap:P1} below trend. Revenue falls and unemployment rises.");
            f.Phase = phase; f.PhaseMonths = 0;
        }
        else f.PhaseMonths++;
        if (f.Phase == Cycle.Recession) e.MonetaryDrag += e.Path.RecessionDrag;

        f.ArrearsMonths = e.Austerity > 0 ? f.ArrearsMonths + 1 : Math.Max(0, f.ArrearsMonths - 1);
        double inflationLine = Math.Clamp(-r.InflationStability * Math.Max(0, f.Inflation - f.Target - r.InflationTolerance), r.InflationStabilityMin, 0);
        double cycleLine = Math.Clamp(r.RecessionStability * Math.Min(0, f.Gap - r.RecessionGap / 2), r.RecessionStabilityMin, 0) * e.Path.RecessionStability;
        double mixLine = 0;
        for (int i = 0; i < FinanceCatalog.Kinds; i++) mixLine += (f.Mix[i] - f.BaseMix[i]) * cat.Taxes[i].Stability * r.MixEffectScale;
        e.FinanceStability = inflationLine + cycleLine + mixLine;
        // Rate shift the budget applies to the floating part of the debt (read by the cabinet's pass next month).
        f.FloatingShift = r.FloatingShare * r.RatePassThrough * real;
    }

    // ---- Taxes ----

    private static void Taxes(FinanceCatalog cat, NationState n, NationFinance f)
    {
        var r = cat.Rules;
        var e = n.Economy;
        var bases = FinanceModel.Bases(n);
        double m = e.Modernization;
        double yield = 0, baseline = 0, climate = 1, drag = 0;
        var part = new double[FinanceCatalog.Kinds];
        for (int i = 0; i < FinanceCatalog.Kinds; i++)
        {
            var t = cat.Taxes[i];
            double eff = t.EfficiencyAt(m);
            double factor = f.BaseShare[i] > 0 ? Math.Clamp(bases[i] / f.BaseShare[i], 0.2, 3) : 1;
            part[i] = f.Mix[i] * eff * factor;
            yield += part[i];
            // Compare the statutory mixes on the same current tax bases. GDP already
            // scales receipts, so a common change in bases must not compound it.
            baseline += f.BaseMix[i] * eff * factor;
            double d = (f.Mix[i] - f.BaseMix[i]) * r.MixEffectScale;
            climate += d * t.Investment;
            drag += Math.Max(0, d) * t.Output;
        }
        double tanzi = 1 / (1 + r.Tanzi * Math.Max(0, f.Inflation - r.TanziThreshold));
        double arrears = 1 - Math.Min(r.ArrearsMax, r.ArrearsYield * f.ArrearsMonths);
        e.TaxYield = (baseline > 0 ? yield / baseline : 1) * tanzi * arrears;
        e.InvestmentClimate = Math.Clamp(climate, 0.3, 1.5);
        f.MixDrag = drag;
        e.MonetaryDrag += drag;
        double taxes = Math.Max(0, e.Revenue - e.Royalties - e.PolicyRevenue - e.IndustryRevenue);
        for (int i = 0; i < FinanceCatalog.Kinds; i++) f.Collected[i] = yield > 0 ? taxes * part[i] / yield : 0;
    }

    // ---- Infrastructure maintenance ----

    private static void Maintain(GameState s, FinanceRules r, NationEconomy e, List<int> ids)
    {
        if (r.MaintenanceShare <= 0 || e.Development >= r.MaintenanceShare) return;
        double shortfall = 1 - Math.Max(0, e.Development) / r.MaintenanceShare;
        double k = 1 - r.MaintenanceDecay / 12 * shortfall;
        foreach (var id in ids) s.Province(id).Infrastructure *= k;
    }

    // ---- Stabilization facility ----

    private static void Quota(Simulation sim, FinanceRules r, NationState n, double worldGdp)
    {
        var fund = sim.State.Finance.Fund;
        var e = n.Economy;
        if (fund.Capital >= r.FundTarget * worldGdp || e.Rating > r.FundMinRating || e.DefaultMonthsLeft > 0 || e.Gdp <= 0) return;
        double quota = e.Gdp * r.FundQuota / 12;
        Ledger.Post(e, "Stabilization facility quota", -quota);
        fund.Capital += quota;
        fund.Quotas[n.Id] = fund.Quotas.GetValueOrDefault(n.Id) + quota;
    }

    private static void Programme(Simulation sim, FinanceRules r, NationState n, NationFinance f, int now)
    {
        var pr = f.Programme;
        if (pr == null) return;
        var e = n.Economy;
        if (!pr.Suspended && (e.Military > pr.Caps[0] + 1e-9 || e.Social > pr.Caps[1] + 1e-9 || e.TaxRate < pr.Caps[2] - 1e-9))
        {
            pr.Suspended = true;
            CabinetSystem.Log(sim, n.Id, "Finance", "Programme suspended", $"The {r.FundName} stopped disbursing: spending rose or taxes fell against the programme's conditions.");
        }
        if (!pr.Suspended && pr.MonthsLeft > 0)
        {
            var fund = sim.State.Finance.Fund;
            double x = Math.Min(pr.Amount / Math.Max(1, r.FundMonths), Math.Min(pr.Amount - pr.Disbursed, fund.Available));
            if (x > 0)
            {
                Ledger.Post(e, "Stabilization facility loans", x);
                Ledger.Debt(e, "Stabilization facility loans", x);
                f.Ladder.Add(new Tranche { Id = sim.State.Finance.NextTranche++, Holder = -1, Principal = x, Rate = r.FundRate, Due = now + 12 * r.FundYears });
                fund.Lent += x;
                pr.Disbursed += x;
            }
            pr.MonthsLeft--;
        }
        if (pr.MonthsLeft <= 0 || pr.Suspended && now - pr.Start > r.FundMonths) f.Programme = null;
    }
}
