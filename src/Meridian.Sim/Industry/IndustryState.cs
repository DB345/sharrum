namespace Meridian.Sim.Industry;

/// <summary>Saved industrial state of the whole world. Nations are keyed by id so iteration is stable.</summary>
public sealed class IndustryWorld
{
    public SortedDictionary<int, NationIndustry> Nations { get; set; } = new();
    public int NextProject { get; set; } = 1;
    /// <summary>Bumped whenever industrial figures change; the client rebuilds industry views on change.</summary>
    public long Revision { get; set; }
}

/// <summary>Industrial policy of a government.</summary>
public enum IndustrialPolicy { Market = 0, Targeted = 1, StateLed = 2 }

/// <summary>A nation's industries (index = content order of industry.json) and its construction pipeline.</summary>
public sealed class NationIndustry
{
    public List<IndustryLine> Lines { get; set; } = new();
    public List<IndustryProject> Projects { get; set; } = new();
    public IndustrialPolicy Policy { get; set; }
    /// <summary>Weighted fill of requirements at setup: the factor that leaves 1999 output unchanged.</summary>
    public double BaselineFill { get; set; } = 1;
    /// <summary>Industrial workers employed last month (people).</summary>
    public double Employment { get; set; }
    /// <summary>Industrial labour pool available last month (people).</summary>
    public double LaborPool { get; set; }
    /// <summary>Average annual industrial wage (US$ of 1999 per worker).</summary>
    public double Wage { get; set; }
    /// <summary>Private capital committed to new plants last month (billions).</summary>
    public double PrivateInvestment { get; set; }
    /// <summary>Public money paid last month: instalments, maintenance and subsidies (billions per month).</summary>
    public double PublicSpending { get; set; }
    /// <summary>Dividends from state-owned plants last month (billions per month).</summary>
    public double Dividends { get; set; }
    /// <summary>Capacity destroyed by war since the start (billions of value added per year).</summary>
    public double Destroyed { get; set; }
    /// <summary>Share of all industry closing a year, smoothed; it unsettles the country.</summary>
    public double Closing { get; set; }
    /// <summary>Capacity closed for lack of business since the start (billions of value added per year).</summary>
    public double Closed { get; set; }
    public int AiNextReview { get; set; }
}

/// <summary>One industry in one nation. Money is billions of 1999 US$ per year.</summary>
public sealed class IndustryLine
{
    /// <summary>Installed capacity (value added per year at full use).</summary>
    public double Capacity { get; set; }
    /// <summary>Capacity / requirement at the start (or on first load): the reference coverage for traded goods.</summary>
    public double Baseline { get; set; }
    /// <summary>Capacity from public or corporate plants built on purpose (part of <see cref="Capacity"/>); it is not crowded out by private capital and can make traded goods beyond domestic needs.</summary>
    public double Directed { get; set; }
    /// <summary>Private capital committed but not yet producing; a twelfth of the build time's share matures each month.</summary>
    public double Pipeline { get; set; }
    /// <summary>Share owned by the state (0..1). The state pays its maintenance and receives its dividends.</summary>
    public double StateShare { get; set; }
    /// <summary>Capacity the economy calls for at current output.</summary>
    public double Required { get; set; }
    /// <summary>Share of capacity that could actually run: inputs, labour, energy, infrastructure and damage (0..1).</summary>
    public double Availability { get; set; } = 1;
    /// <summary>Output / capacity (0..1).</summary>
    public double Utilization { get; set; } = 1;
    /// <summary>Output / requirement, capped at 1.</summary>
    public double Fill { get; set; } = 1;
    /// <summary>Profit margin on output (share).</summary>
    public double Margin { get; set; }
    /// <summary>Share of market inputs bought abroad (0..1).</summary>
    public double ImportShare { get; set; }
    /// <summary>Largest foreign supplier of the most important imported input (0 = none).</summary>
    public int Supplier { get; set; }
    /// <summary>The factor limiting output most: inputs, labour, energy, infrastructure, damage or demand.</summary>
    public string Bottleneck { get; set; } = "";
    public double Inputs { get; set; } = 1;
    public double Labor { get; set; } = 1;
    public double Power { get; set; } = 1;
    public double Infrastructure { get; set; } = 1;
    public double Damage { get; set; }
    /// <summary>How hard it is to stay open: 0 (sound) to 1 (ruined). Plants close above rules.closeFrom.</summary>
    public double Distress { get; set; }
    /// <summary>Whether plants are closing now, and whether the state pays to keep them open.</summary>
    public bool Closing { get; set; }
    public bool Rescue { get; set; }
}

/// <summary>A plant under construction. Public projects are paid in equal monthly instalments.</summary>
public sealed class IndustryProject
{
    public int Id { get; set; }
    public int Industry { get; set; }
    /// <summary>Capacity added on completion.</summary>
    public double Capacity { get; set; }
    /// <summary>Total cost (billions).</summary>
    public double Cost { get; set; }
    public double Paid { get; set; }
    public int MonthsLeft { get; set; }
    /// <summary>True for public projects (treasury instalments, state-owned on completion); false for private capital.</summary>
    public bool Public { get; set; }
    /// <summary>Corporation paying for it (0 = state or domestic private capital).</summary>
    public int Corporation { get; set; }
}
