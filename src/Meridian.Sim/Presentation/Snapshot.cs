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

/// <summary>An alert icon in the top bar. <see cref="Key"/> is stable so the client can track dismissals.</summary>
public sealed record Alert(string Key, AlertSeverity Severity, string Title, string Description, int TargetProvince = 0, int TargetNation = 0);

/// <summary>One section of the outliner (armies, fleets, ...).</summary>
public sealed record OutlinerSection(string Key, string Title, ImmutableArray<OutlinerEntry> Entries);
public sealed record OutlinerEntry(string Label, string Detail, int TargetProvince = 0);

/// <summary>A row of the nations ledger.</summary>
public sealed record LedgerNationRow(int Nation, string Name, int Provinces, long AreaKm2, int CoastalProvinces, string Capital, string Continent,
    double Population, double Gdp, double GdpPerCapita, int Tier, string TierName, double Stability, string Rating, int RatingRank);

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
    ImmutableArray<double> InvestCosts)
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

/// <summary>A nation as seen by the client.</summary>
public sealed record NationSnapshot(int Id, string Name, string Adjective, string Color, FlagDef Flag, int Capital, string Status, bool Exists, int Provinces, long AreaKm2);

/// <summary>
/// An immutable picture of the world after a tick, published by <see cref="Runtime.SimRunner"/> for the client.
/// Everything the UI shows comes from here, never from the live simulation, so the sim can run on its own thread.
/// Arrays are copied (or shared with an earlier snapshot when unchanged) and never mutated after publication.
/// </summary>
public sealed class WorldSnapshot
{
    public required long Tick { get; init; }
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
    public required ImmutableArray<NationSnapshot> Nations { get; init; }
    public required ImmutableArray<TopBarItem> TopBar { get; init; }
    public required ImmutableArray<Alert> Alerts { get; init; }
    public required ImmutableArray<OutlinerSection> Outliner { get; init; }
    public required ImmutableArray<LedgerNationRow> Ledger { get; init; }
    /// <summary>Changes whenever economic figures change (monthly, or after a budget or investment order).</summary>
    public required long EconomyRevision { get; init; }
    public required ProvinceEconomy ProvinceEconomy { get; init; }
    /// <summary>Null while observing.</summary>
    public required PlayerEconomy? PlayerEconomy { get; init; }

    public NationSnapshot Nation(int id) => Nations[id - 1];
}
