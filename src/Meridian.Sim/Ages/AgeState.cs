namespace Meridian.Sim.Ages;

/// <summary>What the ages have changed in one nation.</summary>
public sealed class NationAge
{
    /// <summary>Index of the regime in ages.json: who decides.</summary>
    public int Regime { get; set; }
    public int RegimeDay { get; set; }
    public int Failures { get; set; }
    public int FailureDay { get; set; }
    /// <summary>Yearly targets for legitimacy and approval from the regime and from water.</summary>
    public double Legitimacy { get; set; }
    public double Approval { get; set; }
    /// <summary>Share of the water the nation needs that it has (1 = enough).</summary>
    public double Water { get; set; } = 1;
    public int Works { get; set; }
    /// <summary>Months until the water works being built are finished (0 = none).</summary>
    public int Building { get; set; }
    /// <summary>Output lost to dry taps, 0..1.</summary>
    public double WaterLoss { get; set; }
    /// <summary>The day the Automation Age began here (0 = not yet).</summary>
    public int AutomationDay { get; set; }
    public int LandDay { get; set; }
}

/// <summary>A place in orbit held by one nation.</summary>
public sealed class Stake
{
    public string Kind { get; set; } = "";
    public int Owner { get; set; }
    public int SinceDay { get; set; }
}

/// <summary>An attempt to take a place in orbit: for some years it gives the target a cause for war.</summary>
public sealed class OrbitQuarrel
{
    public int By { get; set; }
    public int Against { get; set; }
    public int UntilDay { get; set; }
}

public sealed record AgeEvent(int Day, string Kind, int A, int B, string Text);

public sealed record ReviewPower(int Nation, string Name, string Color, double Share, int Rank, int StartRank);

/// <summary>The world as it stood at a review year. Words and numbers are fixed then, so later years cannot change them.</summary>
public sealed class CenturyReview
{
    public int Year { get; set; }
    public List<ReviewPower> Powers { get; set; } = new();
    public List<string> Lines { get; set; } = new();
    /// <summary>The player's own story, by nation id (one entry a seat).</summary>
    public SortedDictionary<int, List<string>> Ours { get; set; } = new();
    /// <summary>Owner of every province, by province id - 1.</summary>
    public int[] Owners { get; set; } = [];
    public double BordersMoved { get; set; }
    public int Wars { get; set; }
    public int Nations { get; set; }
    public double Warming { get; set; }
    public int Flooded { get; set; }
    public double Output { get; set; }
}

public sealed class AgeWorld
{
    public List<Stake> Stakes { get; set; } = new();
    public List<OrbitQuarrel> Quarrels { get; set; } = new();
    public List<AgeEvent> Events { get; set; } = new();
    public List<CenturyReview> Reviews { get; set; } = new();
    /// <summary>World output and rank by nation at the start of the campaign.</summary>
    public double StartOutput { get; set; }
    public SortedDictionary<int, int> StartRank { get; set; } = new();
    public SortedDictionary<int, double> StartGdp { get; set; } = new();
    public int WarsAtLastReview { get; set; }
}
