namespace Meridian.Sim.Corporations;

/// <summary>A corporation's footing in one nation: its share of the sector's market there, its influence and how the government treats it.</summary>
public sealed class PresenceState
{
    public double Share { get; set; }
    /// <summary>0..100.</summary>
    public double Influence { get; set; }
    public bool Regulated { get; set; }
    /// <summary>Courted (tax breaks) until this day: it invests and grows faster here.</summary>
    public int CourtedUntil { get; set; }
    /// <summary>Lobbies abroad for this nation until this day (court, contract or national champion).</summary>
    public int PatronUntil { get; set; }
    /// <summary>Private military contractors guard its concessions here.</summary>
    public bool Pmc { get; set; }
    /// <summary>Withholding goods and services from this nation (market manipulation) until this day.</summary>
    public int WithholdUntil { get; set; }
}

public sealed class CorporationState
{
    public int Id { get; set; }
    /// <summary>Content id for 1999 corporations, empty for later ones.</summary>
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public int Sector { get; set; }
    /// <summary>Nation of the headquarters.</summary>
    public int Home { get; set; }
    /// <summary>aggressive, political or cautious.</summary>
    public string Personality { get; set; } = "";
    public double Wealth { get; set; }
    public double PeakWealth { get; set; }
    public int FoundedDay { get; set; }
    /// <summary>Months in a row below the bankruptcy floor.</summary>
    public int LowMonths { get; set; }
    public double Revenue { get; set; }
    public double Profit { get; set; }
    public SortedDictionary<int, PresenceState> Presence { get; set; } = new();
    /// <summary>Relationship with each government, -100..100 (missing = neutral, home starts warm).</summary>
    public SortedDictionary<int, double> Relations { get; set; } = new();
}

/// <summary>A deposit worked by a corporation under contract.</summary>
public sealed class ConcessionState
{
    public int Province { get; set; }
    /// <summary>The nation that awarded it; voided if the province changes hands.</summary>
    public int Nation { get; set; }
    public int Good { get; set; }
    public int Corp { get; set; }
    public int SinceDay { get; set; }
    public double Paid { get; set; }
}

public sealed class CartelState
{
    public int Id { get; set; }
    public int Sector { get; set; }
    public List<int> Members { get; set; } = new();
    public int SinceDay { get; set; }
}

/// <summary>A state captured by a corporation: it follows the corporation's agenda.</summary>
public sealed class CaptureState
{
    public int Nation { get; set; }
    public int Corp { get; set; }
    public int SinceDay { get; set; }
    /// <summary>A client state: the corporation took over a failed state, installed a government and garrisons it.</summary>
    public bool Client { get; set; }
    public int ClientSinceDay { get; set; }
}

/// <summary>A government's contract with a security corporation: an army of contractors it commands and pays for monthly.</summary>
public sealed class ContractorHire
{
    public int Nation { get; set; }
    public int Corp { get; set; }
    public int Army { get; set; }
    public int Units { get; set; }
    public int SinceDay { get; set; }
    public int CreditMonths { get; set; }
    /// <summary>Monthly fee, billions.</summary>
    public double Fee { get; set; }
}

public sealed class NationalizationState
{
    public int Nation { get; set; }
    public int Corp { get; set; }
    public int Day { get; set; }
    /// <summary>The corporation may not return before this day.</summary>
    public int BanUntil { get; set; }
    /// <summary>Foreign investment shies away until this day.</summary>
    public int ClimateUntil { get; set; }
    /// <summary>An aggressive corporation covertly funds insurgents until this day.</summary>
    public int InsurgentUntil { get; set; }
}

public sealed class CorporationEvent
{
    public int Day { get; set; }
    public string Kind { get; set; } = "";
    public int Corp { get; set; }
    public int Nation { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>A corporation that is gone: merged into another or bankrupt.</summary>
public sealed class CorporationRecord
{
    public string Name { get; set; } = "";
    public int Sector { get; set; }
    public int Home { get; set; }
    public int FoundedDay { get; set; }
    public int EndDay { get; set; }
    public string Outcome { get; set; } = "";
}

public sealed class CorporationWorld
{
    public List<CorporationState> Corporations { get; set; } = new();
    public List<CorporationRecord> Defunct { get; set; } = new();
    public List<ConcessionState> Concessions { get; set; } = new();
    public List<CartelState> Cartels { get; set; } = new();
    public List<CaptureState> Captures { get; set; } = new();
    public List<ContractorHire> Hires { get; set; } = new();
    public List<NationalizationState> Nationalizations { get; set; } = new();
    /// <summary>National champion by nation.</summary>
    public SortedDictionary<int, int> Champions { get; set; } = new();
    public List<CorporationEvent> Events { get; set; } = new();
    public int NextCorp { get; set; } = 1;
    public int NextCartel { get; set; } = 1;
    public List<int> MergerYears { get; set; } = new();
    public List<int> BankruptcyYears { get; set; } = new();
    public int Founded { get; set; }
    public int CapturesTotal { get; set; }
    public int HiresTotal { get; set; }
    public int ClientsTotal { get; set; }
    public int NationalizationsTotal { get; set; }
    public int CartelsFormed { get; set; }
    public int Relocations { get; set; }
    public int ConcessionsAwarded { get; set; }
    public int Manipulations { get; set; }
    /// <summary>Bumped on every corporate event, so the presentation knows to rebuild.</summary>
    public long Revision { get; set; }
}
