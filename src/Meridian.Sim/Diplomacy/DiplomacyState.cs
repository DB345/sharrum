namespace Meridian.Sim.Diplomacy;

/// <summary>A treaty between two nations. For directed kinds A is the guarantor (guarantee) or the nation given access (access); B is the other side.</summary>
public sealed class Treaty
{
    public string Kind { get; set; } = "";
    public int A { get; set; }
    public int B { get; set; }
    public int Since { get; set; }
    /// <summary>Day the treaty lapses (0 = open-ended).</summary>
    public int Until { get; set; }

    public bool Involves(int n) => A == n || B == n;
    public int Other(int n) => A == n ? B : A;
}

/// <summary>A change in how <see cref="From"/> sees <see cref="To"/> that fades by <see cref="Decay"/> points a month.</summary>
public sealed class OpinionModifier
{
    public int From { get; set; }
    public int To { get; set; }
    public string Kind { get; set; } = "";
    public double Value { get; set; }
    public double Decay { get; set; }
}

/// <summary>A 1999 grudge or friendship that fades with a half-life.</summary>
public sealed class HistoricOpinion
{
    public int A { get; set; }
    public int B { get; set; }
    public double Opinion { get; set; }
}

/// <summary>An envoy improving <see cref="From"/>'s standing with <see cref="To"/> (raises To's opinion of From).</summary>
public sealed class Envoy
{
    public int From { get; set; }
    public int To { get; set; }
}

public sealed class BlocState
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Short { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Color { get; set; } = "#808080";
    public string Description { get; set; } = "";
    /// <summary>Member nation ids, sorted.</summary>
    public List<int> Members { get; set; } = new();
    public int Leader { get; set; }
    public List<string> Continents { get; set; } = new();
    public List<string> Subregions { get; set; } = new();
    public bool MutualDefense { get; set; }
    public bool CommonMarket { get; set; }
    public bool DemocracyOnly { get; set; }
    public bool Unanimous { get; set; }
    public double Opinion { get; set; }
    public double Research { get; set; }
    public int Founded { get; set; }
    public bool Exists { get; set; } = true;
    /// <summary>Months each member has broken the bloc's rules (democracy only), by nation id.</summary>
    public SortedDictionary<int, int> Violations { get; set; } = new();
}

public sealed class CouncilResolution
{
    public int Id { get; set; }
    public string Kind { get; set; } = "";
    public int Target { get; set; }
    public int Proposer { get; set; }
    public int ProposedDay { get; set; }
    /// <summary>Day of the session that decided it (0 while pending).</summary>
    public int DecidedDay { get; set; }
    /// <summary>pending, passed, failed or vetoed.</summary>
    public string Status { get; set; } = "pending";
    public int Yes { get; set; }
    public int No { get; set; }
    public int Abstain { get; set; }
    public List<int> YesVoters { get; set; } = new();
    public List<int> Vetoes { get; set; } = new();
}

public sealed class CouncilSanction
{
    public int Target { get; set; }
    public int Since { get; set; }
    public int Until { get; set; }
    /// <summary>Nations that voted for the sanctions and embargo the target.</summary>
    public List<int> By { get; set; } = new();
}

public sealed class CouncilState
{
    /// <summary>Permanent seats with a veto, by nation id (in seat order).</summary>
    public List<int> Permanent { get; set; } = new();
    public List<CouncilResolution> Pending { get; set; } = new();
    /// <summary>Decided resolutions, oldest first (capped).</summary>
    public List<CouncilResolution> History { get; set; } = new();
    public List<CouncilSanction> Sanctions { get; set; } = new();
    public int NextSessionDay { get; set; }
}

/// <summary>An AI proposal to the player awaiting an answer.</summary>
public sealed class DiplomaticOffer
{
    public int Id { get; set; }
    /// <summary>A treaty kind, or bloc_invite.</summary>
    public string Kind { get; set; } = "";
    public int From { get; set; }
    public int To { get; set; }
    public int Bloc { get; set; }
    public int Expires { get; set; }
}

public sealed class DiplomaticEvent
{
    public int Day { get; set; }
    public string Kind { get; set; } = "";
    public int A { get; set; }
    public int B { get; set; }
    public string Text { get; set; } = "";
}

public sealed class NationDiplomacy
{
    public double Influence { get; set; }
    public double InfluenceIncome { get; set; }
    public double InfluenceUpkeep { get; set; }
    public bool Recognized { get; set; } = true;
    /// <summary>Kind of each rivalry in the nation's Rivals: military, economic or technology (a rival missing here is military).</summary>
    public SortedDictionary<int, string> RivalKinds { get; set; } = new();
    /// <summary>The nation this one broke away from (0 if none).</summary>
    public int Parent { get; set; }
    public int Born { get; set; }
    /// <summary>For an unrecognized nation: who recognizes it, sorted.</summary>
    public List<int> RecognizedBy { get; set; } = new();
    public int RivalsChangedDay { get; set; }
    /// <summary>The player's votes on pending resolutions: resolution id → 1 yes, -1 no (absent = abstain).</summary>
    public SortedDictionary<int, int> Votes { get; set; } = new();
    public int LastSeatBidYear { get; set; }
}

public sealed class DiplomacyWorld
{
    public List<Treaty> Treaties { get; set; } = new();
    public List<OpinionModifier> Modifiers { get; set; } = new();
    public List<HistoricOpinion> History { get; set; } = new();
    public List<Envoy> Envoys { get; set; } = new();
    public List<BlocState> Blocs { get; set; } = new();
    public CouncilState Council { get; set; } = new();
    public List<DiplomaticOffer> Offers { get; set; } = new();
    public List<DiplomaticEvent> Events { get; set; } = new();
    public int NextId { get; set; } = 1;
    /// <summary>Day the game started (historic opinions fade from here).</summary>
    public int StartDay { get; set; }
    /// <summary>Bumped on every structural change (treaties, blocs, modifiers added or removed, rivals) so derived indexes rebuild.</summary>
    public long Revision { get; set; }

    public int AlliancesSigned { get; set; }
    public int TreatiesSigned { get; set; }
    public int BlocJoins { get; set; }
    public int BlocLeaves { get; set; }
    public int BlocExpulsions { get; set; }
    public int BlocsFounded { get; set; }
    public int BlocsDissolved { get; set; }
    public int ResolutionsPassed { get; set; }
    public int ResolutionsFailed { get; set; }
    public int Vetoes { get; set; }
    public int Insults { get; set; }
    public int RivalChanges { get; set; }
    public int Recognitions { get; set; }
}
