namespace Meridian.Sim.Finance;

/// <summary>Saved finance and monetary state of every nation plus the international facility and pending loan offers.</summary>
public sealed class FinanceWorld
{
    public SortedDictionary<int, NationFinance> Nations { get; set; } = new();
    public StabilizationFund Fund { get; set; } = new();
    public List<LoanOffer> Offers { get; set; } = new();
    public int NextTranche { get; set; } = 1;
    public int NextOffer { get; set; } = 1;
    public long Revision { get; set; }
}

public enum BankMode { Auto, Manual }

/// <summary>Business cycle phase from the output gap, its direction and inflation.</summary>
public static class Cycle
{
    public const int Expansion = 0, Overheating = 1, Recession = 2, Recovery = 3;
    public static readonly string[] Names = ["Expansion", "Overheating", "Recession", "Recovery"];
}

/// <summary>
/// One nation's money: the tax mix, the central bank, inflation, the currency, the business cycle, the debt ladder and
/// programmes with the stabilization facility. Rates are yearly.
/// </summary>
public sealed class NationFinance
{
    /// <summary>Shares of income, corporate, consumption and customs taxes in the tax take (sum 1).</summary>
    public double[] Mix { get; set; } = new double[FinanceCatalog.Kinds];
    /// <summary>The 1999 mix: effects are measured against it so the start is unchanged.</summary>
    public double[] BaseMix { get; set; } = new double[FinanceCatalog.Kinds];
    /// <summary>Tax bases as shares of GDP at the start (income, corporate, consumption, customs).</summary>
    public double[] BaseShare { get; set; } = new double[FinanceCatalog.Kinds];
    /// <summary>Revenue by tax kind last month (billions).</summary>
    public double[] Collected { get; set; } = new double[FinanceCatalog.Kinds];
    public int LastMixChange { get; set; } = -999;

    public BankMode Mode { get; set; }
    /// <summary>Central bank policy rate (nominal, yearly).</summary>
    public double PolicyRate { get; set; }
    /// <summary>Rate the player asked for in manual mode.</summary>
    public double ManualRate { get; set; }
    public double Target { get; set; }
    public double Inflation { get; set; }
    public double Expected { get; set; }
    /// <summary>Price level, 1999 = 1.</summary>
    public double PriceLevel { get; set; } = 1;
    /// <summary>Real effective exchange rate, 1999 = 1 (higher = stronger; import purchasing power).</summary>
    public double Currency { get; set; } = 1;
    public double LastBasket { get; set; }
    public double ImportShock { get; set; }
    /// <summary>Trend output and the gap between GDP and it.</summary>
    public double Potential { get; set; }
    public double Gap { get; set; }
    /// <summary>Learned trend growth of potential output (yearly).</summary>
    public double TrendGrowth { get; set; }
    /// <summary>Trade balance as a share of GDP at the start (the currency responds to changes from it).</summary>
    public double BaseTrade { get; set; }
    /// <summary>Smoothed yearly rate of currency depreciation (feeds import prices).</summary>
    public double DepreciationShock { get; set; }
    /// <summary>Rate added to floating-rate debt from the real policy rate (set here, applied by the cabinet pass).</summary>
    public double FloatingShift { get; set; }
    /// <summary>Output drag from customs duties above the 1999 mix.</summary>
    public double MixDrag { get; set; }
    public double LastGap { get; set; }
    public int Phase { get; set; }
    public int PhaseMonths { get; set; }
    /// <summary>Consecutive months with output below trend and falling (Alpha 6.8); a recession needs <c>recessionMonths</c> of them.</summary>
    public int Slump { get; set; }
    /// <summary>Central bank financing of the deficit (share of GDP per year).</summary>
    public double Printing { get; set; }
    public double Printed { get; set; }
    /// <summary>Months in a row with forced spending cuts (unpaid bills).</summary>
    public int ArrearsMonths { get; set; }
    public List<Tranche> Ladder { get; set; } = new();
    public int Restructurings { get; set; }
    public int LastRestructure { get; set; } = -9999;
    public FundProgramme? Programme { get; set; }
    public int LastProgramme { get; set; } = -9999;
    public int AiNextReview { get; set; }
    /// <summary>Interest earned on loans to others and the facility last period (billions).</summary>
    public double LoanIncome { get; set; }
}

/// <summary>A block of debt: who holds it, its principal, yearly rate and the month it falls due.</summary>
public sealed class Tranche
{
    public int Id { get; set; }
    /// <summary>0 = bond market, -1 = stabilization facility, otherwise the lending nation.</summary>
    public int Holder { get; set; }
    public double Principal { get; set; }
    public double Rate { get; set; }
    public int Due { get; set; }
}

/// <summary>The facility: quota contributions from creditworthy members, lent to nations in distress at a concessional rate.</summary>
public sealed class StabilizationFund
{
    public double Capital { get; set; }
    public double Lent { get; set; }
    public SortedDictionary<int, double> Quotas { get; set; } = new();
    public int Programmes { get; set; }
    public double Available => Math.Max(0, Capital - Lent);
}

/// <summary>An active facility programme: disbursed monthly while the borrower does not raise spending.</summary>
public sealed class FundProgramme
{
    public double Amount { get; set; }
    public double Disbursed { get; set; }
    public int MonthsLeft { get; set; }
    public double[] Caps { get; set; } = new double[3];
    public bool Suspended { get; set; }
    public int Start { get; set; }
}

/// <summary>A bilateral loan offered to a human-governed borrower, waiting for an answer.</summary>
public sealed class LoanOffer
{
    public int Id { get; set; }
    public int Lender { get; set; }
    public int Borrower { get; set; }
    public double Amount { get; set; }
    public int Years { get; set; }
    public double Rate { get; set; }
    public int Expires { get; set; }
}
