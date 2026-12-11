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

/// <summary>A value shown in the top bar. Value is null when the system behind it does not exist yet.</summary>
public sealed record TopBarItem(string Key, string Label, double? Value, Breakdown? Breakdown);

public enum AlertSeverity { Info, Opportunity, Warning, Danger }

/// <summary>An alert icon in the top bar. <see cref="Key"/> is stable so the client can track dismissals.</summary>
public sealed record Alert(string Key, AlertSeverity Severity, string Title, string Description, int TargetProvince = 0, int TargetNation = 0);

/// <summary>One section of the outliner (armies, fleets, ...).</summary>
public sealed record OutlinerSection(string Key, string Title, ImmutableArray<OutlinerEntry> Entries);
public sealed record OutlinerEntry(string Label, string Detail, int TargetProvince = 0);

/// <summary>A row of the nations ledger.</summary>
public sealed record LedgerNationRow(int Nation, string Name, int Provinces, long AreaKm2, int CoastalProvinces, string Capital, string Continent);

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
    public required ImmutableArray<NationSnapshot> Nations { get; init; }
    public required ImmutableArray<TopBarItem> TopBar { get; init; }
    public required ImmutableArray<Alert> Alerts { get; init; }
    public required ImmutableArray<OutlinerSection> Outliner { get; init; }
    public required ImmutableArray<LedgerNationRow> Ledger { get; init; }

    public NationSnapshot Nation(int id) => Nations[id - 1];
}
