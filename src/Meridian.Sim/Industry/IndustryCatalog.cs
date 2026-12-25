using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Industry;

/// <summary>The military stores fed by industries (same order as <see cref="Affairs.Governance.EquipmentTypes"/>).</summary>
public static class EquipmentKinds
{
    public static readonly string[] Ids = ["fuel", "ammunition", "armour", "aircraft", "missiles"];
    public static int IndexOf(string id) => Array.IndexOf(Ids, id);
}

/// <summary>One industry from content/industry.json, with references resolved to indices.</summary>
public sealed record IndustryDef(
    int Index, string Id, string Name,
    /// <summary>Tradeable good whose national capacity this industry scales (-1 = none).</summary>
    int Good,
    /// <summary>Market goods used, as (good index, weight). Weights of goods and industries together describe the input mix.</summary>
    (int Good, double Weight)[] Goods,
    /// <summary>Earlier industries used, as (industry index, weight).</summary>
    (int Industry, double Weight)[] Industries,
    double Weight, double TechTilt, double InputTilt, double Energy, double WorkersPerBn, double CapitalPerBn,
    int BuildMonths, double Margin, bool Strategic,
    /// <summary>Military store index (<see cref="EquipmentKinds"/>), -1 = none.</summary>
    int Equipment);

/// <summary>Balance values for the industrial economy (content/industry.json "rules").</summary>
public sealed class IndustryRules
{
    public double Coverage { get; init; }
    public double MaxEffect { get; init; }
    public double Headroom { get; init; }
    public double Depreciation { get; init; }
    public double Maintenance { get; init; }
    public double UnderfundedDepreciation { get; init; }
    public double UnprofitableReplacement { get; init; }
    public double Destruction { get; init; }
    public double OccupiedLoss { get; init; }
    public double InfraWeight { get; init; }
    public double LaborShareLow { get; init; }
    public double LaborShareHigh { get; init; }
    public double ProductivityLow { get; init; }
    public double ProductivityHigh { get; init; }
    public double WageShare { get; init; }
    public double PrivateRate { get; init; }
    public double PrivateStability { get; init; }
    public double PrivateRateSensitivity { get; init; }
    public double ScarcityMargin { get; init; }
    public double MinMargin { get; init; }
    public double MaxMargin { get; init; }
    public double InputCostPass { get; init; }
    public double DividendShare { get; init; }
    public double StartStateShareLow { get; init; }
    public double StartStateShareHigh { get; init; }
    public double DependenceThreshold { get; init; }
    public double[] ProjectSteps { get; init; } = [];
    public int ProjectLimit { get; init; }
    public double SubsidyRate { get; init; }
    public double SubsidyPull { get; init; }
    public double StatePrivatePenalty { get; init; }
    public double StateBuildDiscount { get; init; }
    /// <summary>How much deliberately built capacity a traded good can sell abroad, as a share of home needs.</summary>
    public double ExportRoom { get; init; }
    /// <summary>Distress from idle plants, from losses, from a recession, from dear credit and from missing inputs or power.</summary>
    public double DistressIdle { get; init; }
    public double DistressLoss { get; init; }
    public double DistressBreakEven { get; init; }
    public double DistressSlump { get; init; }
    public double DistressRecovery { get; init; }
    public double DistressRates { get; init; }
    public double DistressRateFrom { get; init; }
    public double DistressSupply { get; init; }
    public double DistressSupplySlack { get; init; }
    /// <summary>Monthly step toward the distress the times call for.</summary>
    public double DistressAdjust { get; init; }
    /// <summary>Distress above which plants close, the yearly share closed at full distress, and the share of home needs that always survives.</summary>
    public double CloseFrom { get; init; }
    public double CloseRate { get; init; }
    public double CloseFloor { get; init; }
    /// <summary>Stability lost per yearly share of industry closed, and the most it can cost.</summary>
    public double CloseStability { get; init; }
    public double CloseStabilityMax { get; init; }
    /// <summary>Yearly cost of keeping an industry open, as a share of its capital at full distress; how much it slows closures; and when it ends.</summary>
    public double RescueCost { get; init; }
    public double RescueSlows { get; init; }
    public double RescueEnds { get; init; }
    /// <summary>The most an AI pays a year for rescues, as a share of GDP.</summary>
    public double AiRescueShare { get; init; }
    public double TradeFactorMin { get; init; }
    public double TradeFactorMax { get; init; }
    public double AiTreasuryBuffer { get; init; }
    public double AiDebtLimit { get; init; }
    public double AiSpendShare { get; init; }
    public double AiStrategicWeight { get; init; }
    public double AiGapWeight { get; init; }
    public double AiWarWeight { get; init; }
    public double AiProfitWeight { get; init; }
    public int AiReviewMonths { get; init; }
    public double AiMinScore { get; init; }
}

/// <summary>Industries and rules of a content set, loaded and cross-checked once.</summary>
public sealed class IndustryCatalog
{
    public IReadOnlyList<IndustryDef> Industries { get; }
    public IndustryRules Rules { get; }
    public int Count => Industries.Count;
    /// <summary>Industry index by good index (-1 = no industry makes that good).</summary>
    public int[] ByGood { get; }
    private readonly Dictionary<string, int> _index;

    public int IndexOf(string id) => _index.TryGetValue(id, out var i) ? i : -1;
    public bool Present { get; }

    private static readonly Meridian.Sim.Core.WeakCache<ContentDatabase, IndustryCatalog> Cache = new();

    public static IndustryCatalog For(ContentDatabase content)
    {
        return Cache.Get(content, c => new IndustryCatalog(c));
    }

    private sealed record IndustryJson(string Id, string Name, string Good, Dictionary<string, double> Goods, Dictionary<string, double> Industries,
        double Weight, double TechTilt, double InputTilt, double Energy, double WorkersPerBn, double CapitalPerBn, int BuildMonths,
        double Margin, bool Strategic, string Equipment);
    private sealed record FileJson(IndustryJson[] Industries, IndustryRules Rules);

    private IndustryCatalog(ContentDatabase content)
    {
        var goods = GoodsCatalog.For(content);
        ByGood = Enumerable.Repeat(-1, goods.Count).ToArray();
        _index = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!content.Documents.TryGetValue("industry.json", out var doc))
        {
            Industries = Array.Empty<IndustryDef>();
            Rules = new IndustryRules();
            return;
        }
        Present = true;
        var file = doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var errors = new List<ContentError>();
        var list = new List<IndustryDef>();
        for (int i = 0; i < file.Industries.Length; i++)
        {
            var j = file.Industries[i];
            if (!_index.TryAdd(j.Id, i)) errors.Add(new("industry.json", $"industries[{i}]", $"Duplicate id '{j.Id}'."));
            int good = j.Good == "" ? -1 : goods.IndexOf(j.Good);
            if (j.Good != "" && good < 0) errors.Add(new("industry.json", j.Id, $"Unknown good '{j.Good}'."));
            if (good >= 0)
            {
                if (ByGood[good] >= 0) errors.Add(new("industry.json", j.Id, $"Good '{j.Good}' already has an industry."));
                else ByGood[good] = i;
            }
            var g = new List<(int, double)>();
            foreach (var (k, v) in j.Goods.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                int gi = goods.IndexOf(k);
                if (gi < 0) errors.Add(new("industry.json", j.Id, $"Unknown input good '{k}'."));
                else g.Add((gi, v));
            }
            var ind = new List<(int, double)>();
            foreach (var (k, v) in j.Industries.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                // Earlier industries only, so one pass in content order settles every chain.
                if (!_index.TryGetValue(k, out var ii) || ii >= i) errors.Add(new("industry.json", j.Id, $"Input industry '{k}' must be listed earlier."));
                else ind.Add((ii, v));
            }
            if (g.Count + ind.Count == 0) errors.Add(new("industry.json", j.Id, "An industry needs at least one input."));
            list.Add(new IndustryDef(i, j.Id, j.Name, good, g.ToArray(), ind.ToArray(), j.Weight, j.TechTilt, j.InputTilt, j.Energy,
                j.WorkersPerBn, j.CapitalPerBn, j.BuildMonths, j.Margin, j.Strategic, j.Equipment == "" ? -1 : EquipmentKinds.IndexOf(j.Equipment)));
        }
        if (file.Rules.ProjectSteps.Length == 0) errors.Add(new("industry.json", "rules.projectSteps", "At least one project size is required."));
        if (errors.Count > 0) throw new ContentValidationException(errors);
        Industries = list;
        Rules = file.Rules;
    }
}
