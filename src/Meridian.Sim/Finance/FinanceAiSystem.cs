using Meridian.Sim.Cabinet;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;
using Meridian.Sim.Politics;
using Meridian.Sim.Systems;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Finance;

/// <summary>
/// AI finance ministers. Every month an AI nation in a facility programme keeps to its conditions. On a staggered
/// review it: leaves the central bank on its rule; shifts the tax mix toward efficient consumption taxes when
/// deficits and debt are high, and back when unrest grows; asks the facility for help when cash runs out or markets
/// close; restructures when debt service becomes crushing; prints money only as an authoritarian last resort and stops
/// once inflation runs away; and lends surplus cash to friendly governments that need it, preferring partners of its
/// rivals' rivals. Every action is recorded with its reason.
/// </summary>
public sealed class FinanceAiSystem : ISimSystem
{
    public string Name => "finance_ai";

    public void OnMonth(Simulation sim)
    {
        if (!FinanceSystem.Active(sim)) return;
        var s = sim.State;
        var cat = FinanceCatalog.For(sim.Content);
        var r = cat.Rules;
        int now = CabinetSystem.Month(s);
        var pc = PoliticsCatalog.For(sim.Content);
        foreach (var n in s.Nations)
        {
            if (!n.Exists || s.IsHuman(n.Id)) continue;
            var f = FinanceSystem.Get(sim, n.Id);
            if (f == null) continue;
            var e = n.Economy;
            if (f.Programme is { Suspended: false } pr)
            {
                e.Military = Math.Min(e.Military, pr.Caps[0]);
                e.Social = Math.Min(e.Social, pr.Caps[1]);
                e.TaxRate = Math.Max(e.TaxRate, pr.Caps[2]);
            }
            if (now < f.AiNextReview) continue;
            f.AiNextReview = now + Math.Max(1, r.AiReviewMonths);
            if (f.Mode != BankMode.Auto) f.Mode = BankMode.Auto;
            Mix(sim, cat, n, f, now);
            Distress(sim, r, n, f, pc);
            Lend(sim, r, n);
        }
    }

    private static void Mix(Simulation sim, FinanceCatalog cat, NationState n, NationFinance f, int now)
    {
        var r = cat.Rules;
        var e = n.Economy;
        double step = r.MixStep / 2;
        double[]? next = null;
        string reason = "";
        if (e.Balance < 0 && e.DebtRatio > 0.8 && f.Mix[FinanceCatalog.Consumption] < f.BaseMix[FinanceCatalog.Consumption] + r.MixStep && e.Stability > -1)
        {
            // Efficient, broad consumption taxes raise more per point of tax rate.
            next = Shift(f.Mix, FinanceCatalog.Consumption, step);
            reason = $"Deficit with debt at {e.DebtRatio:P0} of GDP: broaden consumption taxes.";
        }
        else if (e.Stability < -1 && f.Mix[FinanceCatalog.Consumption] > f.BaseMix[FinanceCatalog.Consumption] + 1e-9)
        {
            next = Toward(f.Mix, f.BaseMix, step);
            reason = "Unrest: return to the established tax mix.";
        }
        else if (e.InvestmentClimate < 0.95 && f.Mix[FinanceCatalog.Corporate] > f.BaseMix[FinanceCatalog.Corporate] + 1e-9)
        {
            next = Toward(f.Mix, f.BaseMix, step);
            reason = "Private investment is weak: lower corporate taxes.";
        }
        if (next == null) return;
        var cmd = new TaxMixCommand { Nation = n.Id, Income = next[0], Corporate = next[1], Consumption = next[2], Customs = next[3] };
        if (cmd.Validate(sim) != null) return;
        cmd.Apply(sim);
        sim.Ai.Record(n.Id, "finance", "tax mix", reason, new Utility(step));
    }

    private static double[] Shift(double[] mix, int to, double step)
    {
        var next = (double[])mix.Clone();
        double others = 0;
        for (int i = 0; i < next.Length; i++) if (i != to) others += next[i];
        double take = Math.Min(step, others);
        for (int i = 0; i < next.Length; i++)
            if (i != to && others > 0) next[i] -= take * mix[i] / others;
        next[to] += take;
        return next;
    }

    private static double[] Toward(double[] mix, double[] goal, double step)
    {
        var next = new double[mix.Length];
        double dist = 0;
        for (int i = 0; i < mix.Length; i++) dist = Math.Max(dist, Math.Abs(goal[i] - mix[i]));
        double k = dist > step ? step / dist : 1;
        for (int i = 0; i < mix.Length; i++) next[i] = mix[i] + (goal[i] - mix[i]) * k;
        double sum = next.Sum();
        for (int i = 0; i < next.Length; i++) next[i] /= sum;
        return next;
    }

    private static void Distress(Simulation sim, FinanceRules r, NationState n, NationFinance f, PoliticsCatalog pc)
    {
        var e = n.Economy;
        double share = e.Revenue > 0 ? e.Interest / e.Revenue : 0;
        bool shortOfCash = e.Treasury < Math.Max(0, e.Expenses);
        if ((e.DefaultMonthsLeft > 0 || shortOfCash && e.Balance < 0 && (share > 0.15 || e.Rating >= r.FundEligibleRating)) && FinanceModel.FundBlock(sim, n.Id) == null)
        {
            new FundCommand { Nation = n.Id }.Apply(sim);
            sim.Ai.Record(n.Id, "finance", "facility programme", $"Cash {e.Treasury:N1}bn against monthly spending {e.Expenses:N1}bn, rating {e.Rating}.", new Utility(1));
        }
        if (e.DebtRatio > r.AiRestructureDebtRatio && share > r.RestructureInterestShare && FinanceModel.RestructureBlock(sim, n.Id) == null)
        {
            FinanceActions.Restructure(sim, n.Id);
            sim.Ai.Record(n.Id, "finance", "restructure", $"Interest takes {share:P0} of revenue with debt at {e.DebtRatio:P0} of GDP.", new Utility(share));
        }
        string gov = pc.Governments[n.Politics.Government].Id;
        bool authoritarian = gov is not ("democracy" or "transitional");
        bool closed = e.DefaultMonthsLeft > 0 || e.Rating >= r.RolloverClosedRating;
        if (f.Printing == 0 && authoritarian && closed && e.Balance < 0 && e.DebtRatio > r.AiPrintDebtRatio && f.Inflation < 0.3)
        {
            f.Printing = Math.Min(r.PrintMax, 0.02);
            sim.Ai.Record(n.Id, "finance", "print money", "Shut out of markets with a deficit: the central bank finances the budget.", new Utility(0.5));
        }
        else if (f.Printing > 0 && (f.Inflation > 0.4 || !closed && e.Balance >= 0))
        {
            f.Printing = 0;
            sim.Ai.Record(n.Id, "finance", "stop printing", f.Inflation > 0.4 ? $"Inflation reached {f.Inflation:P0}." : "Market access restored.", new Utility(0.5));
        }
    }

    private static void Lend(Simulation sim, FinanceRules r, NationState n)
    {
        var s = sim.State;
        var e = n.Economy;
        if (e.Rating > 2 || e.DefaultMonthsLeft > 0 || e.Treasury < r.AiLendTreasuryMonths * Math.Max(0, e.Expenses)) return;
        double amount = Math.Min(r.AiLendShare * e.Gdp, e.Treasury - r.AiLendTreasuryMonths * Math.Max(0, e.Expenses));
        if (amount <= 0.05) return;
        double rate = FinanceModel.LoanRate(sim, n.Id);
        var rivals = n.Rivals.ToHashSet();
        int best = 0; double bestScore = double.NegativeInfinity;
        foreach (var other in TradeActions.Partners(s.Market, n.Id).Concat(DiplomacyModel.Allies(s, n.Id)).Distinct().OrderBy(x => x))
        {
            if (!DiplomacyActions.Valid(s, other) || s.IsHuman(other) || rivals.Contains(other)) continue;
            var oe = s.Nation(other).Economy;
            if (oe.Balance >= 0 && oe.Treasury > oe.Expenses) continue; // they do not need money
            double opinion = DiplomacyModel.Opinion(sim, n.Id, other);
            if (opinion < r.AiLendOpinion) continue;
            if (FinanceModel.LoanBlock(sim, n.Id, other, amount, 5) != null || !FinanceModel.Accepts(sim, n.Id, other, amount, rate)) continue;
            // Influence: a borrower that our rivals court is worth more.
            double courted = s.Nation(other).Rivals.Count(x => rivals.Contains(x)) > 0 ? 20 : 0;
            double score = opinion + courted - oe.DebtRatio * 10;
            if (score > bestScore) { bestScore = score; best = other; }
        }
        if (best == 0) return;
        FinanceActions.Lend(sim, n.Id, best, amount, 5, rate);
        sim.Ai.Record(n.Id, "finance", "lend", $"Lent ${amount:N1}bn to {s.Nation(best).Name} from surplus cash to win goodwill.", new Utility(bestScore / 100));
    }
}
