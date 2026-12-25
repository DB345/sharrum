using System.Collections.Immutable;
using Meridian.Sim.Core;
using Meridian.Sim.Map;

namespace Meridian.Sim.Presentation;

/// <summary>One line of a tooltip breakdown: "Coastal provinces +12".</summary>
public sealed record BreakdownLine(string Label, double Value);

/// <summary>
/// A number with the reasons behind it (EU4-style tooltip). <see cref="Lines"/> sum to <see cref="Total"/>
/// unless <see cref="Additive"/> is false (then they are informational).
/// </summary>
public sealed record Breakdown(string Title, double Total, string Format, ImmutableArray<BreakdownLine> Lines, bool Additive = true)
{
    public string FormatValue(double v) => v.ToString(Format, System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// A value shown in the top bar. Value is null when the system behind it does not exist yet. Text, when set,
/// is shown instead of the formatted value (e.g. a tier name). Format is a .NET numeric format.
/// </summary>
public sealed record TopBarItem(string Key, string Label, double? Value, Breakdown? Breakdown, string Format = "N0", string? Text = null, string? Hint = null);

public enum AlertSeverity { Info, Opportunity, Warning, Danger }

/// <summary>Something the player should know. <see cref="Key"/> is stable so the client can track dismissals.</summary>
public sealed record Alert(string Key, AlertSeverity Severity, string Title, string Description, int TargetProvince = 0, int TargetNation = 0)
{
    /// <summary>What it costs us, in points (see <see cref="AlertRanking"/>); alerts come sorted by it.</summary>
    public double Cost { get; init; }
    /// <summary>Whether it is worth an icon and a sound now. The rest wait in the monthly briefing.</summary>
    public bool Now { get; init; } = true;
    /// <summary>The briefing section it belongs to.</summary>
    public string Topic { get; init; } = "Politics";
}

/// <summary>One section of the outliner (armies, fleets, ...).</summary>
public sealed record OutlinerSection(string Key, string Title, ImmutableArray<OutlinerEntry> Entries);
public sealed record OutlinerEntry(string Label, string Detail, int TargetProvince = 0);

/// <summary>A row of the nations ledger.</summary>
public sealed record LedgerNationRow(int Nation, string Name, int Provinces, long AreaKm2, int CoastalProvinces, string Capital, string Continent,
    double Population, double Gdp, double GdpPerCapita, int Tier, string TierName, double Stability, string Rating, int RatingRank,
    int Era = 0, string EraName = "", int Techs = 0);

/// <summary>Economic figures per province (index = province id - 1), for map modes and the province panel.</summary>
public sealed record ProvinceEconomy(ImmutableArray<double> Population, ImmutableArray<double> Gdp,
    ImmutableArray<double> Infrastructure, ImmutableArray<double> Industry, ImmutableArray<double> HumanCapital);

/// <summary>A budget slider: current share of GDP, its limits, and what one point of GDP is worth per month.</summary>
public sealed record BudgetSlider(string Key, string Label, double Value, double Min, double Max, double MonthlyAmount, string Tooltip);

/// <summary>The player's economy, for the budget panel and province investment. InvestCosts: billions for +1 level, index (province id - 1) * 3 + track; NaN where the player does not own the province.</summary>
public sealed record PlayerEconomy(
    int Nation,
    string TierName, double Gdp, double GdpPerCapita, double Growth, double Population, double AverageDevelopment,
    double Treasury, double Debt, double DebtRatio, string Rating, double InterestRate, double MarketRate,
    double DevelopmentFund, bool AutoInvest, int DefaultMonthsLeft, double Austerity,
    double Stability, Breakdown StabilityBreakdown,
    Breakdown Income, Breakdown Expenses, double Balance,
    Breakdown Sectors, Breakdown AgeGroups,
    double MonthlyGdp, double TaxEfficiency, double SocialRequired,
    ImmutableArray<BudgetSlider> Sliders,
    ImmutableArray<double> InvestCosts,
    double Strain, bool Declining, double DeclineAt, double RecoverAt, Breakdown StrainBreakdown)
{
    public double InvestCost(int province, int track) => InvestCosts[(province - 1) * 3 + track];
}

/// <summary>A good on the world market. Price and base are billions per unit; volumes are units per year.</summary>
public sealed record MarketGood(int Index, string Id, string Name, string Color, bool Strategic, bool Mined,
    double Price, double BasePrice, double Supply, double Demand, double Traded, double Unmet, int NationsShort)
{
    public double PriceIndex => BasePrice > 0 ? Price / BasePrice : 0;
}

/// <summary>A chokepoint, its trade traffic (billions per year), whether it is closed and who holds its shores.</summary>
public sealed record ChokepointRow(string Id, string Name, double Traffic, bool Closed, string Controllers, double PlayerExposure);

/// <summary>The world market (prices, volumes, chokepoints) and every deposit (for the resource map mode).</summary>
public sealed record MarketSnapshot(ImmutableArray<MarketGood> Goods, ImmutableArray<ChokepointRow> Chokepoints,
    ImmutableArray<ProvinceDeposit> Deposits, int Agreements);

/// <summary>A worked deposit: capacity and potential in units per year.</summary>
public sealed record ProvinceDeposit(int Province, int Good, double Capacity, double Potential);

/// <summary>The player's position in one good. Expand* is the next mine expansion (0 units when none is possible).</summary>
public sealed record PlayerGood(int Good, double Capacity, double Production, double Demand, double Imports, double Exports,
    double AgreementImports, double Shortage, int TopSupplier, string TopSupplierName, double TopSupplierShare, double RivalShare,
    double ExpandUnits, double ExpandCost);

/// <summary>A trade partner: trade value both ways (billions per year), whether there is an agreement, and the route.</summary>
public sealed record PlayerPartner(int Nation, string Name, double Exports, double Imports, bool Agreement, bool Rival, double RouteKm,
    ImmutableArray<(double Lon, double Lat)> Route);

/// <summary>A nation the player could sign with: its yearly trade potential and how it would answer.</summary>
public sealed record AgreementCandidate(int Nation, string Name, double Potential, bool Accepts, Breakdown Acceptance);

/// <summary>The player's trade, for the trade panel.</summary>
public sealed record PlayerTrade(int Nation, ImmutableArray<PlayerGood> Goods, ImmutableArray<PlayerPartner> Partners,
    ImmutableArray<AgreementCandidate> Candidates, int Agreements, int MaxAgreements, ImmutableArray<string> Rivals,
    double ExportValue, double ImportValue, double Openness, Breakdown TradeEffect);

/// <summary>A technology (static content). Effects are plain-language lines.</summary>
public sealed record TechInfo(int Index, string Id, string Name, int Branch, int Year, int Era, bool Military, ImmutableArray<int> Requires,
    ImmutableArray<string> Effects, string Description);

public sealed record BranchInfo(string Id, string Name, string Color, ImmutableArray<int> Techs);
public sealed record EraInfo(string Id, string Name, int Start);
public sealed record ProjectInfo(int Index, string Id, string Name, int Unlock, double Cost, double MinYears, double Contribution,
    ImmutableArray<string> Effects, ImmutableArray<int> Grants, string Description);

/// <summary>The technology tree and world projects (static; built once and shared by every snapshot).</summary>
public sealed record TechTree(ImmutableArray<BranchInfo> Branches, ImmutableArray<EraInfo> Eras, ImmutableArray<TechInfo> Techs, ImmutableArray<ProjectInfo> Projects);

/// <summary>
/// A world project as seen by the viewing nation. Status: "unstarted", "building", "funded" (waiting for its minimum
/// time) or "complete". The problems say why the viewer cannot start or join it (null = it can).
/// </summary>
public sealed record WorldProjectRow(int Project, string Status, string Founder, ImmutableArray<string> Members, double Invested, double Cost,
    int StartYear, int CompletedYear, bool Member, string? StartProblem, string? JoinProblem, double OurContribution);

/// <summary>World technology: era and tech count per nation (indexed by nation id; entry 0 unused), first year each era was reached, and world projects.</summary>
public sealed record TechWorldSnapshot(ImmutableArray<int> NationEra, ImmutableArray<int> NationTechs, ImmutableArray<int> EraReached,
    ImmutableArray<WorldProjectRow> Projects, ImmutableArray<string> Flags);

/// <summary>One branch of the player's research: its target (-1 when the branch is finished), progress and the target's cost.</summary>
public sealed record BranchResearch(int Branch, int Target, bool Chosen, double Progress, double Cost, Breakdown? CostBreakdown, double Focus, double MonthsLeft);

/// <summary>A tech the player can research now, its cost, and a licence offer (seller 0 = none).</summary>
public sealed record TechOption(int Tech, double Cost, Breakdown CostBreakdown, int LicenseSeller, string LicenseSellerName, double LicensePrice);

/// <summary>A nation the player could give technology to, and which known techs it could receive.</summary>
public sealed record GiftOption(int Nation, string Name, ImmutableArray<int> Techs);

public sealed record TechEventRow(int Tech, string Name, GameDate Date, string How);

/// <summary>The player's technology, for the tech panel.</summary>
public sealed record PlayerTech(int Nation, int Era, double ResearchPoints, Breakdown Points, double YearsBehind, ImmutableArray<bool> Known,
    ImmutableArray<BranchResearch> Branches, ImmutableArray<TechOption> Options, ImmutableArray<GiftOption> Gifts, ImmutableArray<TechEventRow> Recent);

/// <summary>A nation as seen by the client.</summary>
/// <summary>A power plant type (static).</summary>
public sealed record PlantInfo(int Index, string Id, string Name, string Color, bool Variable, bool Dispatchable, double Cf, double Firm,
    double BuildYears, double LifeYears, double Co2, string Unlock, string Description);

/// <summary>A power link between two nations (A &lt; B). Flow is TWh a year, positive from A to B.</summary>
public sealed record PowerLinkRow(int A, int B, double Gw, double BuildingGw, bool Sea, double Flow);

public sealed record ClimateReading(double PowerMt, double IndustryMt, double Temperature, double Stage, double? NextStage,
    int Storms, int Floods, double Displaced, double RemovedMt, double Cooling, int Incidents, int Level = 0);

/// <summary>World electricity: plant types, per-nation price index, price and shortfall (index = nation id, entry 0 unused), links.</summary>
public sealed record EnergyWorldSnapshot(ImmutableArray<PlantInfo> Plants, ImmutableArray<double> PriceIndex, ImmutableArray<double> PricePerMwh,
    ImmutableArray<double> Shortfall, ImmutableArray<PowerLinkRow> Links, ClimateReading Climate);

/// <summary>One plant type in the player's grid: fleet, output, today's build cost, levelised cost, policy and why it cannot be built.</summary>
public sealed record PlayerPlant(int Plant, double Capacity, double Building, double Generation, double CapexPerGw, double LcoePerMwh,
    double Policy, string? BuildProblem);

/// <summary>A plant under construction.</summary>
public sealed record PlantBuildRow(int Plant, string Name, double Gw, double Progress, bool Public, double MonthlyCost, int MonthsLeft);

/// <summary>A neighbour the player could trade power with.</summary>
public sealed record PlayerLink(int Nation, string Name, double Gw, double BuildingGw, bool Sea, double FlowIn, double PricePerMwh,
    double PriceIndex, double CostPerGw, string? Problem, double PartnerMaxGw);

/// <summary>The player's electricity (null while observing).</summary>
public sealed record PlayerEnergy(int Nation, double Demand, Breakdown DemandBreakdown, double PricePerMwh, double ConsumerPerMwh, Breakdown Price,
    double PriceIndex, double Shortfall, double Margin, double TargetMargin, double VariableShare, double FlexCap, double Imports, double Exports,
    double EmissionsMt, double Subsidy, double SubsidyMax, double SubsidyCostPerYear, double PublicBuildPerMonth,
    ImmutableArray<PlayerPlant> Plants, ImmutableArray<PlantBuildRow> Construction, ImmutableArray<PlayerLink> Links);

/// <summary>A form of government (static).</summary>
public sealed record GovernmentInfo(int Index, string Id, string Name, string Color, bool Elections, string Description);

/// <summary>A political headline.</summary>
public sealed record PoliticalEventRow(GameDate Date, int Nation, string Kind, string Text);

/// <summary>World politics: governments, per-nation government index, leader, approval and legitimacy (index = nation id, entry 0 unused),
/// separatism per province (index = province id - 1) and recent headlines (newest first).</summary>
public sealed record PoliticsWorldSnapshot(ImmutableArray<GovernmentInfo> Governments, ImmutableArray<int> Government, ImmutableArray<string> Leader,
    ImmutableArray<double> Approval, ImmutableArray<double> Legitimacy, ImmutableArray<double> Separatism, ImmutableArray<PoliticalEventRow> Events,
    double RebellionThreshold, ImmutableArray<string> Character);

/// <summary>A leader trait.</summary>
public sealed record TraitRow(string Name, string Description);

/// <summary>A goal on the leader's agenda or a five-year plan target.</summary>
public sealed record GoalRow(string Name, string Description, double Progress, GameDate Deadline);

/// <summary>A faction in the player's nation.</summary>
public sealed record FactionRow(string Id, string Name, string Color, double Influence, double Satisfaction, Breakdown SatisfactionBreakdown,
    string? Demand, GameDate DemandDeadline, string Party, double VoteShare, bool Ruling, bool Partner, bool Elite);

/// <summary>An option (government, economic model or plan target) with why it cannot be chosen now.</summary>
public sealed record PoliticsOption(string Id, string Name, string Description, string? Problem, bool Current);

/// <summary>The player's politics (null while observing).</summary>
public sealed record PlayerPolitics(int Nation, string GovernmentId, string Government, string GovernmentDescription, string EconomicModel,
    double Legitimacy, Breakdown LegitimacyBreakdown, double Approval, Breakdown ApprovalBreakdown,
    int MediaControl, int ImmigrationPolicy, double ImmigrantShare, double Immigrants, double Emigrants,
    string Leader, int LeaderAge, string LeaderFaction, int Terms, int TermLimit, ImmutableArray<TraitRow> Traits, ImmutableArray<GoalRow> Agenda,
    ImmutableArray<FactionRow> Factions, bool Elections, GameDate NextElection, GameDate LastElection,
    double CoupRiskYearly, Breakdown CoupBreakdown, int RevolutionMonths, int RevolutionMonthsNeeded,
    ImmutableArray<GoalRow> Plan, GameDate PlanEnd, bool Plans,
    ImmutableArray<PoliticsOption> Reforms, ImmutableArray<PoliticsOption> EconomicModels, ImmutableArray<PoliticsOption> PlanTargets,
    string? Council, int RebellingProvinces, double AverageSeparatism);

// ---- Diplomacy (Phase 7) ----

public sealed record BlocRow(int Id, string Name, string Short, string Kind, string Color, string Description, ImmutableArray<int> Members,
    ImmutableArray<string> MemberNames, int Leader, string LeaderName, bool MutualDefense, bool CommonMarket, bool DemocracyOnly, bool Unanimous,
    double Opinion, double Research, string Area, GameDate Founded, bool PlayerMember, string? JoinProblem, ImmutableArray<string> WouldRefuse);

/// <summary>A Council resolution. For pending ones Yes/No/Abstain and Vetoes are a forecast at today's interests.</summary>
public sealed record ResolutionRow(int Id, string Kind, string Name, string Description, int Target, string TargetName, int Proposer, string ProposerName,
    GameDate Proposed, string Status, int Yes, int No, int Abstain, ImmutableArray<string> Vetoes, GameDate Decided,
    int PlayerVote, int PlayerInterest, Breakdown? PlayerReasons);

public sealed record SanctionRow(int Target, string TargetName, int Supporters, GameDate Until);
public sealed record DiplomaticEventRow(GameDate Date, string Kind, string Text, bool Player);

/// <summary>
/// World diplomacy for map modes and the bloc and Council screens. Nation-indexed arrays have entry 0 unused.
/// Relation (the player's view): 0 none, 1 ally, 2 rival, 3 they rival us, 4 guarantee, 5 same bloc, 6 non-aggression, 7 the player.
/// </summary>
public sealed record DiplomacyWorldSnapshot(ImmutableArray<BlocRow> Blocs, ImmutableArray<int> AllianceBloc, ImmutableArray<int> EconomicBloc,
    ImmutableArray<int> RegionalBloc, ImmutableArray<int> Relation, ImmutableArray<double> OpinionOfPlayer, ImmutableArray<double> PlayerOpinion,
    ImmutableArray<bool> Unrecognized, ImmutableArray<bool> Sanctioned, string CouncilName, ImmutableArray<int> Permanent,
    ImmutableArray<string> PermanentNames, ImmutableArray<ResolutionRow> Pending, ImmutableArray<ResolutionRow> Recent,
    ImmutableArray<SanctionRow> Sanctions, GameDate NextSession, ImmutableArray<DiplomaticEventRow> Events);

/// <summary>A treaty with one nation: in force, or what stands in the way, or how they would answer.</summary>
public sealed record TreatyOption(string Kind, string Name, bool Active, string? Problem, Breakdown? Acceptance, double Cost);

public sealed record DiplomacyNationRow(int Id, string Name, string Color, string Government, double Power, double DistanceKm,
    double Opinion, Breakdown OpinionBreakdown, double TheirOpinion, Breakdown TheirBreakdown,
    bool Allied, bool Rival, bool TheyRivalUs, string? RivalKind, string? TheirRivalKind, bool Recognized, bool Envoy, string? EnvoyProblem, string? InsultProblem,
    ImmutableArray<string?> RivalProblems,
    string? RecognizeProblem, ImmutableArray<string> Blocs, ImmutableArray<TreatyOption> Treaties,
    ImmutableArray<string?> ProposeProblems, ImmutableArray<string?> FoundProblems);

public sealed record OfferRow(int Id, string Kind, string Text, int From, string FromName, GameDate Expires);
public sealed record ResolutionOption(string Kind, string Name, string Description, double Cost);

/// <summary>The player's diplomacy (null while observing). ProposeProblems in each nation row follow <see cref="Resolutions"/>; FoundProblems follow alliance, economic, regional;
/// RivalProblems follow military, economic, technology (as do <see cref="RivalKinds"/> for <see cref="Rivals"/>).</summary>
public sealed record PlayerDiplomacy(int Nation, double Influence, double InfluenceMax, Breakdown Income, double Net, int EnvoysUsed, int EnvoysMax,
    ImmutableArray<int> Rivals, ImmutableArray<string> RivalNames, ImmutableArray<string> RivalKinds, int RivalsMax, bool Recognized, bool PermanentSeat, double Power,
    ImmutableArray<DiplomacyNationRow> Nations, ImmutableArray<OfferRow> Offers, ImmutableArray<ResolutionOption> Resolutions);

public sealed record NationSnapshot(int Id, string Name, string Adjective, string Color, FlagDef Flag, int Capital, string Status, bool Exists, int Provinces, long AreaKm2);

/// <summary>
/// An immutable picture of the world after a tick, published by <see cref="Runtime.SimRunner"/> for the client.
/// Everything the UI shows comes from here, never from the live simulation, so the sim can run on its own thread.
/// Arrays are copied (or shared with an earlier snapshot when unchanged) and never mutated after publication.
/// </summary>
public sealed class WorldSnapshot
{
    public Politics.FormationOption? Formation { get; init; }
    public required long Tick { get; init; }
    public ImmutableDictionary<(int, string), Decision> Decisions { get; init; } = ImmutableDictionary<(int, string), Decision>.Empty;
    public Affairs.Folio? Strategy { get; init; }
    /// <summary>Alpha 6.6 industrial economy of the viewer (null for observers).</summary>
    public Industry.IndustryDesk? Industry { get; init; }
    /// <summary>Alpha 6.6 military supplies, mobilization and war sustainability of the viewer.</summary>
    public Logistics.LogisticsDesk? Logistics { get; init; }
    /// <summary>Monetary policy, taxes, debt ladder, loans, facility and the reconciled treasury ledger (Alpha 6.6).</summary>
    public Finance.FinanceDesk? Finance { get; init; }
    public Cabinet.Briefing? Cabinet { get; init; }
    /// <summary>The rules of the age, places in orbit, world projects and past reviews.</summary>
    public Ages.AgeDesk? Ages { get; init; }
    public required GameDate Date { get; init; }
    public required bool Paused { get; init; }
    public required int Speed { get; init; }
    public required bool Finished { get; init; }
    public required int PlayerNation { get; init; }
    /// <summary>Owner per province, index = province id - 1.</summary>
    public required ImmutableArray<int> ProvinceOwner { get; init; }
    public required ImmutableArray<int> ProvinceController { get; init; }
    /// <summary>Changes whenever any province's owner or controller changes (cheap "redraw the map" check).</summary>
    public required long MapVersion { get; init; }
    /// <summary>World market and deposits (rebuilt with the economy).</summary>
    public MarketSnapshot? Market { get; init; }
    /// <summary>The player's trade (null while observing).</summary>
    public PlayerTrade? PlayerTrade { get; init; }
    public Trade.WorkforceView? Workforce { get; init; }
    /// <summary>The technology tree (static).</summary>
    public TechTree? TechTree { get; init; }
    /// <summary>World technology and projects (rebuilt with the economy).</summary>
    public TechWorldSnapshot? TechWorld { get; init; }
    /// <summary>The player's technology (null while observing).</summary>
    public PlayerTech? PlayerTech { get; init; }
    /// <summary>World electricity (rebuilt with the economy).</summary>
    public EnergyWorldSnapshot? EnergyWorld { get; init; }
    /// <summary>The player's electricity (null while observing).</summary>
    public PlayerEnergy? PlayerEnergy { get; init; }
    public EnvironmentModel.ResponseView? ClimateResponse { get; init; }
    /// <summary>World politics (rebuilt with the economy).</summary>
    public PoliticsWorldSnapshot? PoliticsWorld { get; init; }
    /// <summary>The player's politics (null while observing).</summary>
    public PlayerPolitics? PlayerPolitics { get; init; }
    /// <summary>World diplomacy (rebuilt with the economy or any diplomatic change).</summary>
    public DiplomacyWorldSnapshot? DiplomacyWorld { get; init; }
    /// <summary>The player's diplomacy (null while observing).</summary>
    public PlayerDiplomacy? PlayerDiplomacy { get; init; }
    public ImmutableDictionary<int, Intelligence.IntelView> Intelligence { get; init; } = ImmutableDictionary<int, Intelligence.IntelView>.Empty;
    public Deterrence.StrategicView? Strategic { get; init; }
    public string IntelReport { get; init; } = "";
    /// <summary>Networks, claims, disruptions and domestic movements for the intelligence map mode.</summary>
    public Intelligence.IntelMap? IntelMap { get; init; }
    /// <summary>Armies, battles and wars (rebuilt whenever an army moves or fights).</summary>
    public MilitaryWorldSnapshot? MilitaryWorld { get; init; }
    /// <summary>The player's armies and wars (null while observing).</summary>
    public PlayerMilitary? PlayerMilitary { get; init; }
    /// <summary>Corporations, captures and the corporate influence map (rebuilt monthly or after any corporate event).</summary>
    public CorporationsWorldSnapshot? CorporationsWorld { get; init; }
    /// <summary>The player's corporations, concessions and bids (null while observing).</summary>
    public PlayerCorporations? PlayerCorporations { get; init; }
    public Ideas.PlayerIdeas? PlayerIdeas { get; init; }
    public Ideas.PlayerAmbitions? PlayerAmbitions { get; init; }
    public Ideas.PlayerFocus? PlayerFocus { get; init; }
    /// <summary>The guided first year (empty when never started).</summary>
    public ImmutableArray<Ideas.GuideTask> FirstYear { get; init; } = [];
    public required ImmutableArray<NationSnapshot> Nations { get; init; }
    public required ImmutableArray<TopBarItem> TopBar { get; init; }
    public required ImmutableArray<Alert> Alerts { get; init; }
    public required ImmutableArray<OutlinerSection> Outliner { get; init; }
    public required ImmutableArray<LedgerNationRow> Ledger { get; init; }
    /// <summary>Changes whenever economic figures change (monthly, or after a budget or investment order).</summary>
    public required long EconomyRevision { get; init; }
    public required ProvinceEconomy ProvinceEconomy { get; init; }
    /// <summary>City footprints, industrial districts, transport corridors and night lights (rebuilt with the economy).</summary>
    public UrbanView? Urban { get; init; }
    /// <summary>Null while observing.</summary>
    public required PlayerEconomy? PlayerEconomy { get; init; }
    public ImmutableArray<EnvironmentModel.ClimateRisk> ClimateRisks { get; init; }
    public EnvironmentModel.CrisisView? Crises { get; init; }

    public NationSnapshot Nation(int id) => Nations[id - 1];
}
