using Meridian.Sim.Cabinet;
using Meridian.Sim.Commands;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;

namespace Meridian.Sim.Finance;

/// <summary>State changes shared by the commands and the AI.</summary>
public static class FinanceActions
{
    public static string? Common(Simulation sim, int nation)
    {
        if (!FinanceSystem.Active(sim)) return "Finance is not modelled.";
        if (!DiplomacyActions.Valid(sim.State, nation)) return "No active government.";
        return FinanceSystem.Get(sim, nation) == null ? "No finance records." : null;
    }

    /// <summary>
    /// Voluntary restructuring: market creditors take a smaller haircut than in a default and maturities are extended;
    /// official lenders take a smaller cut, the facility none. The rating carries a shorter default mark and stability falls.
    /// </summary>
    public static void Restructure(Simulation sim, int nation)
    {
        var s = sim.State;
        var r = FinanceCatalog.For(sim.Content).Rules;
        var p = EconomyParams.For(sim.Content);
        var n = s.Nation(nation);
        var e = n.Economy;
        var f = FinanceSystem.Get(sim, nation)!;
        int now = CabinetSystem.Month(s);
        double cut = 0;
        foreach (var t in f.Ladder)
        {
            double k = t.Holder == 0 ? r.RestructureHaircut : t.Holder > 0 ? r.RestructureLenderHaircut : 0;
            double loss = t.Principal * k;
            if (loss <= 0) continue;
            t.Principal -= loss;
            cut += loss;
            if (t.Holder == 0) t.Due = Math.Max(t.Due, now) + 12 * r.RestructureExtendYears;
            else if (s.Nation(t.Holder).Exists) DiplomacyActions.AddModifier(s, t.Holder, nation, "restructured_on_us", r.LoanDefaultOpinion / 2, r.LoanOpinionDecay);
        }
        Ledger.Debt(e, "Restructuring", -cut);
        e.DefaultNotchMonthsLeft = Math.Max(e.DefaultNotchMonthsLeft, r.RestructureNotchMonths);
        e.Stability = Math.Clamp(e.Stability + r.RestructureStability, p.StabMin, p.StabMax);
        e.Rating = EconomyModel.Rating(p, e);
        f.Restructurings++;
        f.LastRestructure = now;
        double sum = f.Ladder.Sum(t => t.Principal);
        if (sum > 0) e.InterestRate = f.Ladder.Sum(t => t.Principal * t.Rate) / sum;
        CabinetSystem.Log(sim, nation, "Finance", "Debt restructured", $"Creditors accepted a ${cut:N1}bn reduction and longer maturities. The rating carries the mark for {r.RestructureNotchMonths / 12} years.");
        s.Finance.Revision++;
        s.EconomyRevision++;
    }

    /// <summary>Opens a facility programme: monthly disbursements while military and social spending stay capped and taxes are not cut.</summary>
    public static void OpenProgramme(Simulation sim, int nation)
    {
        var s = sim.State;
        var r = FinanceCatalog.For(sim.Content).Rules;
        var e = s.Nation(nation).Economy;
        var f = FinanceSystem.Get(sim, nation)!;
        double amount = FinanceModel.FundAmount(sim, nation);
        f.Programme = new FundProgramme { Amount = amount, MonthsLeft = r.FundMonths, Caps = [e.Military, e.Social, e.TaxRate], Start = CabinetSystem.Month(s) };
        s.Finance.Fund.Programmes++;
        f.LastProgramme = CabinetSystem.Month(s);
        CabinetSystem.Log(sim, nation, "Finance", "Facility programme", $"The {r.FundName} will lend ${amount:N1}bn over {r.FundMonths} months at {r.FundRate:P1}, if military and social spending do not rise and taxes are not cut.");
        s.Finance.Revision++;
    }

    /// <summary>Pays out a bilateral loan: cash moves, the borrower owes the lender, and the borrower's opinion of the lender improves.</summary>
    public static void Lend(Simulation sim, int lender, int borrower, double amount, int years, double rate)
    {
        var s = sim.State;
        var r = FinanceCatalog.For(sim.Content).Rules;
        var le = s.Nation(lender).Economy;
        var be = s.Nation(borrower).Economy;
        Ledger.Post(le, "Loans extended", -amount);
        Ledger.Post(be, "Loans received", amount);
        Ledger.Debt(be, "Bilateral loans", amount);
        var f = FinanceSystem.Get(sim, borrower)!;
        f.Ladder.Add(new Tranche { Id = s.Finance.NextTranche++, Holder = lender, Principal = amount, Rate = rate, Due = CabinetSystem.Month(s) + 12 * years });
        DiplomacyActions.AddModifier(s, borrower, lender, "lent_to_us", r.LoanOpinion, r.LoanOpinionDecay);
        CabinetSystem.Log(sim, lender, "Finance", "Loan agreed", $"Lent ${amount:N1}bn to {s.Nation(borrower).Name} for {years} years at {rate:P1}.");
        CabinetSystem.Log(sim, borrower, "Finance", "Loan received", $"{s.Nation(lender).Name} lent ${amount:N1}bn for {years} years at {rate:P1}.");
        s.Finance.Revision++;
        s.EconomyRevision++;
        DiplomacyModel.Touch(s);
    }

    /// <summary>Money a nation has lent to other governments (billions outstanding).</summary>
    public static double Claims(GameState s, int nation)
    {
        double c = 0;
        foreach (var (_, f) in s.Finance.Nations)
            foreach (var t in f.Ladder)
                if (t.Holder == nation) c += t.Principal;
        return c;
    }
}

/// <summary>
/// Central bank: "auto" follows the inflation-targeting rule (with the cabinet's tighten/loosen stance as a bias);
/// "manual" moves the policy rate toward <see cref="Rate"/> (yearly, 0 to the content maximum).
/// </summary>
[CommandType("finance.rate")]
public sealed class SetRateCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Mode { get; set; } = "auto";
    public double Rate { get; set; }

    public string? Validate(Simulation sim)
    {
        var err = FinanceActions.Common(sim, Nation);
        if (err != null) return err;
        if (Mode is not ("auto" or "manual")) return "Mode is auto or manual.";
        var r = FinanceCatalog.For(sim.Content).Rules;
        if (Mode == "manual" && (double.IsNaN(Rate) || Rate < r.RateMin || Rate > r.RateMax)) return $"Rate must be between {r.RateMin:P0} and {r.RateMax:P0}.";
        return null;
    }

    public void Apply(Simulation sim)
    {
        var f = FinanceSystem.Get(sim, Nation)!;
        f.Mode = Mode == "manual" ? BankMode.Manual : BankMode.Auto;
        if (f.Mode == BankMode.Manual) f.ManualRate = Rate;
        sim.State.Finance.Revision++;
    }
}

/// <summary>
/// Sets the shares of income, corporate, consumption and customs taxes in the tax take (each 0..1, adding to 1; any
/// share may move by at most the content's mixStep from the current mix, once a month). The overall tax rate stays the
/// budget slider; the mix changes collection, investment, prices, output and stability.
/// </summary>
[CommandType("finance.taxmix")]
public sealed class TaxMixCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public double Income { get; set; }
    public double Corporate { get; set; }
    public double Consumption { get; set; }
    public double Customs { get; set; }

    public double[] Shares => [Income, Corporate, Consumption, Customs];

    public string? Validate(Simulation sim)
    {
        var err = FinanceActions.Common(sim, Nation);
        if (err != null) return err;
        var shares = Shares;
        if (shares.Any(x => double.IsNaN(x) || x < 0 || x > 1)) return "Each share must be between 0 and 1.";
        if (Math.Abs(shares.Sum() - 1) > 1e-6) return "Shares must add up to 1.";
        var f = FinanceSystem.Get(sim, Nation)!;
        var r = FinanceCatalog.For(sim.Content).Rules;
        if (f.LastMixChange >= CabinetSystem.Month(sim.State)) return "The tax code can change once a month.";
        for (int i = 0; i < FinanceCatalog.Kinds; i++)
            if (Math.Abs(shares[i] - f.Mix[i]) > r.MixStep + 1e-9) return $"Each share can move by at most {r.MixStep:P0} at a time.";
        return null;
    }

    public void Apply(Simulation sim)
    {
        var f = FinanceSystem.Get(sim, Nation)!;
        f.Mix = Shares;
        f.LastMixChange = CabinetSystem.Month(sim.State);
        sim.State.Finance.Revision++;
    }
}

/// <summary>Central bank financing of the deficit: <see cref="Share"/> of GDP per year printed into the treasury (0 stops it). Adds inflation and weakens the currency.</summary>
[CommandType("finance.print")]
public sealed class PrintCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public double Share { get; set; }

    public string? Validate(Simulation sim)
    {
        var err = FinanceActions.Common(sim, Nation);
        if (err != null) return err;
        var r = FinanceCatalog.For(sim.Content).Rules;
        return double.IsNaN(Share) || Share < 0 || Share > r.PrintMax ? $"Share must be between 0 and {r.PrintMax:P0} of GDP." : null;
    }

    public void Apply(Simulation sim)
    {
        FinanceSystem.Get(sim, Nation)!.Printing = Share;
        sim.State.Finance.Revision++;
    }
}

/// <summary>Asks creditors for a voluntary restructuring (see <see cref="FinanceActions.Restructure"/>).</summary>
[CommandType("finance.restructure")]
public sealed class RestructureCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string? Validate(Simulation sim) => FinanceActions.Common(sim, Nation) ?? FinanceModel.RestructureBlock(sim, Nation);
    public void Apply(Simulation sim) => FinanceActions.Restructure(sim, Nation);
}

/// <summary>Applies to the stabilization facility for a programme (see <see cref="FinanceActions.OpenProgramme"/>).</summary>
[CommandType("finance.fund")]
public sealed class FundCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string? Validate(Simulation sim) => FinanceActions.Common(sim, Nation) ?? FinanceModel.FundBlock(sim, Nation);
    public void Apply(Simulation sim) => FinanceActions.OpenProgramme(sim, Nation);
}

/// <summary>
/// Offers a government-to-government loan of <see cref="Amount"/> billions for <see cref="Years"/> years at the lender's
/// market rate plus a spread. An AI borrower answers at once (see <see cref="FinanceModel.LoanAcceptance"/>); a human
/// borrower receives an offer to answer with finance.answer.
/// </summary>
[CommandType("finance.lend")]
public sealed class LendCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Borrower { get; set; }
    public double Amount { get; set; }
    public int Years { get; set; } = 5;

    public string? Validate(Simulation sim)
    {
        var err = FinanceActions.Common(sim, Nation) ?? FinanceModel.LoanBlock(sim, Nation, Borrower, Amount, Years);
        if (err != null) return err;
        if (sim.State.IsHuman(Borrower)) return sim.State.Finance.Offers.Any(o => o.Lender == Nation && o.Borrower == Borrower) ? "An offer is already waiting." : null;
        return FinanceModel.Accepts(sim, Nation, Borrower, Amount, FinanceModel.LoanRate(sim, Nation)) ? null : "They decline the loan.";
    }

    public void Apply(Simulation sim)
    {
        var s = sim.State;
        double rate = FinanceModel.LoanRate(sim, Nation);
        if (s.IsHuman(Borrower))
        {
            var r = FinanceCatalog.For(sim.Content).Rules;
            s.Finance.Offers.Add(new LoanOffer { Id = s.Finance.NextOffer++, Lender = Nation, Borrower = Borrower, Amount = Amount, Years = Years, Rate = rate, Expires = CabinetSystem.Month(s) + r.OfferMonths });
            CabinetSystem.Log(sim, Borrower, "Finance", "Loan offered", $"{s.Nation(Nation).Name} offers ${Amount:N1}bn for {Years} years at {rate:P1}.");
            s.Finance.Revision++;
            return;
        }
        FinanceActions.Lend(sim, Nation, Borrower, Amount, Years, rate);
    }
}

/// <summary>Accepts or declines a loan offered to this nation.</summary>
[CommandType("finance.answer")]
public sealed class AnswerLoanCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Offer { get; set; }
    public bool Accept { get; set; }

    public string? Validate(Simulation sim)
    {
        var err = FinanceActions.Common(sim, Nation);
        if (err != null) return err;
        var o = sim.State.Finance.Offers.FirstOrDefault(x => x.Id == Offer && x.Borrower == Nation);
        if (o == null) return "No such offer.";
        return Accept ? FinanceModel.LoanBlock(sim, o.Lender, o.Borrower, o.Amount, o.Years) : null;
    }

    public void Apply(Simulation sim)
    {
        var s = sim.State;
        var o = s.Finance.Offers.First(x => x.Id == Offer && x.Borrower == Nation);
        s.Finance.Offers.Remove(o);
        if (Accept) FinanceActions.Lend(sim, o.Lender, o.Borrower, o.Amount, o.Years, o.Rate);
        s.Finance.Revision++;
    }
}
