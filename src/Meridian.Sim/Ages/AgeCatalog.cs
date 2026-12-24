using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Technology;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Ages;

public sealed record RegimeDef(string Id, string Name, string Description, Dictionary<string, double> Effects, double Legitimacy, double Approval, double Risk);
public sealed record StakeDef(string Id, string Name, int Count, string Description, Dictionary<string, double> Effects);
public sealed record JobRules(string[] Technologies, double Monthly, double SettledShare, double AiPolicyAt);
public sealed record PowerRules(string Technology, Dictionary<string, double> Effects);
public sealed record WaterRules(double NeedPerHead, double Growth, double Usable, double StageLoss, double Floor, Dictionary<string, double> Rain, double OutputLoss, double Approval,
    double WorksGain, double WorksCost, double WorksFusion, int WorksMax, int WorksMonths, double GridGain);
public sealed record OrbitRules(string Technology, double Cost, int Limit, double LimitPerShare, double ContestInfluence, double ContestOpinion, int ContestYears, double ContestChance,
    double TermCost, double AiClaim, double AiContest);
public sealed record LandRules(int Stage, double Opinion, double Price, double MaxDensity, double Influence, int Years, double AiChance);

/// <summary>content/ages.json, parsed and checked once per content set.</summary>
public sealed class AgeCatalog
{
    private sealed record FileJson(RegimeDef[] Regimes, int RegimeYears, double FailureLegitimacy, JobRules Jobs, Dictionary<string, double> Demand, double DemandYears,
        PowerRules Power, WaterRules Water, StakeDef[] Stakes, OrbitRules Orbit, LandRules Land, int[] Reviews);

    private static readonly WeakCache<ContentDatabase, AgeCatalog> Cache = new();
    public static AgeCatalog For(ContentDatabase content) => Cache.Get(content, c => new AgeCatalog(c));

    /// <summary>False for content sets without ages (small test sets): every rule is then off.</summary>
    public bool On { get; }
    public IReadOnlyList<RegimeDef> Regimes { get; } = [];
    public TechEffect[][] RegimeEffects { get; } = [];
    public int RegimeYears { get; }
    public double FailureLegitimacy { get; }
    public JobRules Jobs { get; } = null!;
    public int[] JobTechs { get; } = [];
    /// <summary>Demand factor by good once the change is complete (1 = none).</summary>
    public double[] Demand { get; } = [];
    public double DemandYears { get; }
    public int PowerTech { get; } = -1;
    public TechEffect[] PowerEffects { get; } = [];
    public WaterRules Water { get; } = null!;
    public double[] Rain { get; } = [];
    public IReadOnlyList<StakeDef> Stakes { get; } = [];
    public TechEffect[][] StakeEffects { get; } = [];
    public OrbitRules Orbit { get; } = null!;
    public int OrbitTech { get; } = -1;
    public LandRules Land { get; } = null!;
    public int[] Reviews { get; } = [];

    private AgeCatalog(ContentDatabase content)
    {
        const string file = "ages.json";
        if (!content.Documents.TryGetValue(file, out var doc)) return;
        var f = doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var tech = TechCatalog.For(content);
        var goods = GoodsCatalog.For(content);
        var errors = new List<ContentError>();
        int Tech(string id)
        {
            int i = tech.IndexOf(id);
            if (i < 0) errors.Add(new(file, id, "Unknown technology."));
            return i;
        }
        On = true;
        Regimes = f.Regimes;
        RegimeEffects = f.Regimes.Select(r => tech.ParseEffects(r.Effects, file, r.Id, errors)).ToArray();
        RegimeYears = f.RegimeYears;
        FailureLegitimacy = f.FailureLegitimacy;
        Jobs = f.Jobs;
        JobTechs = f.Jobs.Technologies.Select(Tech).ToArray();
        Demand = Enumerable.Repeat(1.0, goods.Count).ToArray();
        foreach (var (id, v) in f.Demand)
        {
            int i = goods.Goods.FirstOrDefault(g => g.Id == id)?.Index ?? -1;
            if (i < 0) errors.Add(new(file, id, "Unknown good."));
            else Demand[i] = v;
        }
        DemandYears = f.DemandYears;
        PowerTech = Tech(f.Power.Technology);
        PowerEffects = tech.ParseEffects(f.Power.Effects, file, "power", errors);
        Water = f.Water;
        Rain = Enum.GetNames<Map.Climate>().Select(c => f.Water.Rain.GetValueOrDefault(c.ToLowerInvariant(), 0.5)).ToArray();
        Stakes = f.Stakes;
        StakeEffects = f.Stakes.Select(x => tech.ParseEffects(x.Effects, file, x.Id, errors)).ToArray();
        Orbit = f.Orbit;
        OrbitTech = Tech(f.Orbit.Technology);
        Land = f.Land;
        Reviews = f.Reviews;
        if (errors.Count > 0) throw new ContentValidationException(errors);
    }

    public int StakeIndex(string id) { for (int i = 0; i < Stakes.Count; i++) if (Stakes[i].Id == id) return i; return -1; }
}
