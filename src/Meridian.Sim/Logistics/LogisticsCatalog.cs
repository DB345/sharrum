using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Industry;
using Meridian.Sim.Military;

namespace Meridian.Sim.Logistics;

/// <summary>One kind of military supply (same order as <see cref="EquipmentKinds"/> and Governance.EquipmentTypes).</summary>
public sealed record SupplyKind(int Index, string Id, string Name, string Unit, double Price, bool Durable, string Budget);

/// <summary>Balance values of military logistics (content/logistics.json "rules").</summary>
public sealed class LogisticsRules
{
    public double StockMonths { get; init; }
    public double ReserveShare { get; init; }
    public double StartStock { get; init; }
    public double TrainingUse { get; init; }
    public double PostureUse { get; init; }
    public double WarReserveUse { get; init; }
    public double BattleUse { get; init; }
    public double ProcurementShare { get; init; }
    public double PriorityShare { get; init; }
    public double[] MilitaryIndustryShare { get; init; } = [];
    public double[] ProcurementSurge { get; init; } = [];
    public double[] CivilianConversion { get; init; } = [];
    public double[] ManpowerFactor { get; init; } = [];
    public double[] MobilizationDrag { get; init; } = [];
    public double[] MobilizationCost { get; init; } = [];
    public int DemobilizeMonths { get; init; }
    public double StockPremium { get; init; }
    public double ShortRequirement { get; init; }
    public double ConvoyLoss { get; init; }
    public double EscortShield { get; init; }
    public double MerchantLift { get; init; }
    public double PortLift { get; init; }
    public double TransportLift { get; init; }
    public double OverseasPenalty { get; init; }
    public double ExhaustionEconomy { get; init; }
    public double ExhaustionIndustry { get; init; }
    public double ExhaustionTerritory { get; init; }
    public double EmergencyBorrowing { get; init; }
    public double AiUnsustainableMonths { get; init; }
    public double AiMobilizeExhaustion { get; init; }
    public int AiDemobilizeMonths { get; init; }
    public double AiPeaceSustainability { get; init; }
    public int AiPeaceGraceMonths { get; init; }
    public double AiMobilizeWarscore { get; init; }
    public double AiSupplyPeaceExhaustion { get; init; }
}

/// <summary>Supply kinds, per-formation use and rules of a content set, resolved against the military catalogue once.</summary>
public sealed class LogisticsCatalog
{
    public const int Kinds = 5;
    public const int Fuel = 0, Ammunition = 1, Armour = 2, Aircraft = 3, Missiles = 4;

    public IReadOnlyList<SupplyKind> Supplies { get; }
    /// <summary>Per land unit type (military catalogue index): use of each kind (durables = equipment at full strength).</summary>
    public double[][] Land { get; }
    public double[][] Air { get; }
    public double[][] Naval { get; }
    public LogisticsRules Rules { get; }
    public bool Present { get; }

    private static readonly ConditionalWeakTable<ContentDatabase, LogisticsCatalog> Cache = new();
    public static LogisticsCatalog For(ContentDatabase content)
    {
        lock (Cache) return Cache.GetValue(content, c => new LogisticsCatalog(c));
    }

    private sealed record KindJson(string Id, string Name, string Unit, double Price, bool Durable, string Budget);
    private sealed record FileJson(KindJson[] Kinds, Dictionary<string, Dictionary<string, double>> Land,
        Dictionary<string, Dictionary<string, double>> Air, Dictionary<string, Dictionary<string, double>> Naval, LogisticsRules Rules);

    private LogisticsCatalog(ContentDatabase content)
    {
        var mil = MilitaryCatalog.For(content);
        if (!content.Documents.TryGetValue("logistics.json", out var doc))
        {
            Supplies = Array.Empty<SupplyKind>();
            Land = Air = Naval = Array.Empty<double[]>();
            Rules = new LogisticsRules();
            return;
        }
        Present = true;
        var f = doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var errors = new List<ContentError>();
        if (f.Kinds.Length != Kinds || f.Kinds.Select(k => k.Id).Where((id, i) => id != EquipmentKinds.Ids[i]).Any())
            errors.Add(new("logistics.json", "kinds", "Kinds must be " + string.Join(", ", EquipmentKinds.Ids) + " in that order."));
        Supplies = f.Kinds.Select((k, i) => new SupplyKind(i, k.Id, k.Name, k.Unit, k.Price, k.Durable, k.Budget)).ToArray();
        double[][] Table(Dictionary<string, Dictionary<string, double>> src, IReadOnlyList<string> ids, string where)
        {
            var t = new double[ids.Count][];
            for (int i = 0; i < ids.Count; i++)
            {
                t[i] = new double[Kinds];
                if (!src.TryGetValue(ids[i], out var use)) { errors.Add(new("logistics.json", where, $"No supply use for '{ids[i]}'.")); continue; }
                foreach (var (k, v) in use)
                {
                    int ki = EquipmentKinds.IndexOf(k);
                    if (ki < 0) errors.Add(new("logistics.json", $"{where}.{ids[i]}", $"Unknown supply '{k}'."));
                    else t[i][ki] = v;
                }
            }
            return t;
        }
        Land = Table(f.Land, mil.Units.Select(u => u.Id).ToList(), "land");
        Air = Table(f.Air, mil.Air.Select(u => u.Id).ToList(), "air");
        Naval = Table(f.Naval, mil.Ships.Select(u => u.Id).ToList(), "naval");
        var r = f.Rules;
        foreach (var (name, a) in new[] { ("militaryIndustryShare", r.MilitaryIndustryShare), ("procurementSurge", r.ProcurementSurge), ("civilianConversion", r.CivilianConversion),
            ("manpowerFactor", r.ManpowerFactor), ("mobilizationDrag", r.MobilizationDrag), ("mobilizationCost", r.MobilizationCost) })
            if (a.Length != 3) errors.Add(new("logistics.json", "rules." + name, "Needs one value per mobilization level (peace, partial, full)."));
        if (errors.Count > 0) throw new ContentValidationException(errors);
        Rules = r;
    }
}
