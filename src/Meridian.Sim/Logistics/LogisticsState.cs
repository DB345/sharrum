namespace Meridian.Sim.Logistics;

/// <summary>Saved logistics of every nation, keyed by id.</summary>
public sealed class LogisticsWorld
{
    public SortedDictionary<int, NationLogistics> Nations { get; set; } = new();
    public long Revision { get; set; }
}

/// <summary>Mobilization levels: peace, partial and full.</summary>
public static class Mobilization
{
    public const int Peace = 0, Partial = 1, Full = 2;
    public static readonly string[] Names = ["Peacetime", "Partial mobilization", "Full mobilization"];
}

/// <summary>
/// A nation's military supplies (index = supply kind: fuel, ammunition, armour, aircraft, missiles), mobilization and the
/// war-exhaustion breakdown. Quantities are in each kind's unit; flows are per month.
/// </summary>
public sealed class NationLogistics
{
    public double[] Inventory { get; set; } = new double[LogisticsCatalog.Kinds];
    /// <summary>Stock the forces call for: consumables for the stock period, durables as a depot reserve plus replacement needs.</summary>
    public double[] Requirement { get; set; } = new double[LogisticsCatalog.Kinds];
    public double[] Produced { get; set; } = new double[LogisticsCatalog.Kinds];
    public double[] Used { get; set; } = new double[LogisticsCatalog.Kinds];
    /// <summary>Supplies sunk on raided sea lanes last month.</summary>
    public double[] Sunk { get; set; } = new double[LogisticsCatalog.Kinds];
    /// <summary>Wartime use per month at the current force size and posture (for forecasts).</summary>
    public double[] Burn { get; set; } = new double[LogisticsCatalog.Kinds];
    /// <summary>Procurement paid last month (billions, already part of military spending).</summary>
    public double Procurement { get; set; }
    public int Level { get; set; }
    /// <summary>Months of demobilization remaining (output drag fades over this time).</summary>
    public int DemobilizeLeft { get; set; }
    /// <summary>Output drag from mobilization this month (share).</summary>
    public double Drag { get; set; }
    /// <summary>Monthly cost of keeping reservists called up (billions).</summary>
    public double MobilizationCost { get; set; }
    /// <summary>GDP and industrial capacity when the current war began (0 at peace).</summary>
    public double PreWarGdp { get; set; }
    public double PreWarIndustry { get; set; }
    public int PreWarProvinces { get; set; }
    /// <summary>Exhaustion added last month by cause: duration, casualties, occupation, blockade and bombing, economy, industry and territory.</summary>
    public double[] Exhaustion { get; set; } = new double[7];
    /// <summary>0..1: how long the war effort can continue (supplies, money, manpower and exhaustion).</summary>
    public double Sustainability { get; set; } = 1;
    /// <summary>The binding limit on sustainability.</summary>
    public string Limit { get; set; } = "";
    /// <summary>Sea lift (army-units supplied overseas) and the overseas demand on it last day.</summary>
    public double Lift { get; set; }
    public double Overseas { get; set; }
    public int PeaceMonths { get; set; }
}
