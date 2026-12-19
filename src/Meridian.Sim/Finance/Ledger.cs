using Meridian.Sim.Economy;

namespace Meridian.Sim.Finance;

/// <summary>
/// A nation's treasury accounts between two finance passes. Every change to the treasury outside the monthly budget
/// goes through <see cref="Ledger.Post"/> with a category; the finance pass closes the period after the budget and
/// reconciles: opening + postings + budget balance + borrowing − repayment + written-off arrears = closing.
/// Anything left over is reported as <see cref="Unexplained"/> (tests require it to be zero).
/// </summary>
public sealed class LedgerBook
{
    /// <summary>Treasury when the period opened (after the last finance pass).</summary>
    public double Opening { get; set; }
    /// <summary>One-time postings this period by category (billions; positive adds to the treasury).</summary>
    public SortedDictionary<string, double> Postings { get; set; } = new(StringComparer.Ordinal);
    /// <summary>The last closed period's postings.</summary>
    public SortedDictionary<string, double> LastPostings { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Debt movements of the last closed period by cause (billions; positive adds to debt).</summary>
    public SortedDictionary<string, double> DebtMoves { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Debt movements accumulating this period.</summary>
    public SortedDictionary<string, double> PendingDebt { get; set; } = new(StringComparer.Ordinal);
    public double OpeningDebt { get; set; }
    /// <summary>Treasury change the ledger could not attribute in the last closed period.</summary>
    public double Unexplained { get; set; }
    /// <summary>Debt change the ledger could not attribute in the last closed period.</summary>
    public double UnexplainedDebt { get; set; }
    public bool Open { get; set; }
    /// <summary>The last closed period's budget flows.</summary>
    public BudgetFlow LastFlow { get; set; } = new();
}

public static class Ledger
{
    /// <summary>Adds <paramref name="amount"/> (billions, may be negative) to the treasury and records it under <paramref name="category"/>.</summary>
    public static void Post(NationEconomy e, string category, double amount)
    {
        if (amount == 0 || double.IsNaN(amount)) return;
        e.Treasury += amount;
        var d = e.Ledger.Postings;
        d[category] = d.GetValueOrDefault(category) + amount;
    }

    /// <summary>Moves money between two treasuries under one category.</summary>
    public static void Transfer(NationEconomy from, NationEconomy to, string category, double amount)
    {
        Post(from, category, -amount);
        Post(to, category, amount);
    }

    /// <summary>Records a debt movement that does not pass through the budget (bond issues, loans, haircuts, erosion).</summary>
    public static void Debt(NationEconomy e, string cause, double amount)
    {
        if (amount == 0 || double.IsNaN(amount)) return;
        e.Debt += amount;
        var d = e.Ledger.PendingDebt;
        d[cause] = d.GetValueOrDefault(cause) + amount;
    }

    /// <summary>Closes the period after the budget: reconciles treasury and debt and opens the next period.</summary>
    public static void Close(NationEconomy e)
    {
        var l = e.Ledger;
        var f = e.Flow;
        if (l.Open)
        {
            double expected = l.Opening + l.Postings.Values.Sum() + f.Balance + f.Borrowed - f.Repaid + f.WrittenOff;
            l.Unexplained = Near(e.Treasury, expected) ? 0 : e.Treasury - expected;
            double expectedDebt = l.OpeningDebt + l.PendingDebt.Values.Sum() + f.Borrowed - f.Repaid - f.Haircut;
            l.UnexplainedDebt = Near(e.Debt, expectedDebt) ? 0 : e.Debt - expectedDebt;
        }
        l.LastPostings = l.Postings;
        l.Postings = new(StringComparer.Ordinal);
        var moves = l.PendingDebt;
        void Add(string k, double v) { if (v != 0) moves[k] = moves.GetValueOrDefault(k) + v; }
        Add("Market borrowing", f.Borrowed);
        Add("Repayment from surplus", -f.Repaid);
        Add("Default haircut", -f.Haircut);
        l.DebtMoves = moves;
        l.PendingDebt = new(StringComparer.Ordinal);
        l.LastFlow = f;
        e.Flow = new BudgetFlow();
        l.Opening = e.Treasury;
        l.OpeningDebt = e.Debt;
        l.Open = true;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-7 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
}

/// <summary>What the monthly budget did to the treasury and debt this period (reset when the finance pass closes the period).</summary>
public sealed class BudgetFlow
{
    public double Balance { get; set; }
    public double Borrowed { get; set; }
    public double Repaid { get; set; }
    /// <summary>Negative treasury written back to zero during default (unpaid bills).</summary>
    public double WrittenOff { get; set; }
    public double Haircut { get; set; }
}
