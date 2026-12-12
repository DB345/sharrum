using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;

namespace Meridian.Sim.Politics;

public sealed record GovernmentDef(int Index, string Id, string Name, string Color, bool Elections, int[] TermYears, int TermLimit,
    double LegitimacyTarget, double Stability, double Research, double Drift, double Output, double CoupRisk, double RevolutionRisk,
    double Separatism, int Media, bool Plans, int Council, string Description);

public sealed record EconomicModelDef(int Index, string Id, string Name, double Drift, double Research, double TaxEfficiency, double Royalty, string Description);

public sealed record TraitDef(int Index, string Id, string Name, double Military, double Research, double Social, double Subsidy, double Agreements,
    double Green, double Drift, double ResearchPoints, double Coup, double Approval, double Legitimacy, double Leak, int[] Goals, string Description);

public sealed record GoalDef(int Index, string Id, string Name, string Kind, double Amount, int Faction, string Description);

public sealed record FactionDef(int Index, string Id, string Name, string Color, bool Always, double MinModernization, string[] Cultures, int[] Governments,
    bool Elite, string Driver, double[] Weight, int[] Demands, int[] Traits, string[] Parties, int Revolution);

public sealed record DemandDef(int Index, string Id, string Text, string Kind, double Amount, int Months);

public sealed record PlanTargetDef(int Index, string Id, string Name, string Kind, double Amount);

/// <summary>Governments, economic models, leader traits, agenda goals, factions, demands and plan targets (content/politics.json).</summary>
public sealed class PoliticsCatalog
{
    private static readonly ConditionalWeakTable<ContentDatabase, PoliticsCatalog> Cache = new();

    public static PoliticsCatalog For(ContentDatabase content)
    {
        lock (Cache) return Cache.GetValue(content, c => new PoliticsCatalog(c));
    }

    public IReadOnlyList<GovernmentDef> Governments { get; }
    public IReadOnlyList<EconomicModelDef> EconomicModels { get; }
    public IReadOnlyList<TraitDef> Traits { get; }
    public IReadOnlyList<GoalDef> Goals { get; }
    public IReadOnlyList<FactionDef> Factions { get; }
    public IReadOnlyList<DemandDef> Demands { get; }
    public IReadOnlyList<PlanTargetDef> PlanTargets { get; }
    public int DefaultGovernment { get; }
    public int DefaultEconomy { get; }
    /// <summary>1999 government and economic model by data-import code (internal only).</summary>
    public IReadOnlyDictionary<string, (int Government, int Economy)> Start { get; }

    public int Government(string id) => Find(Governments, g => g.Id, id);
    public int Faction(string id) => Find(Factions, f => f.Id, id);
    public int Trait(string id) => Find(Traits, t => t.Id, id);
    public int Goal(string id) => Find(Goals, g => g.Id, id);
    public int Demand(string id) => Find(Demands, d => d.Id, id);
    public int EconomicModel(string id) => Find(EconomicModels, e => e.Id, id);
    public int PlanTarget(string id) => Find(PlanTargets, e => e.Id, id);

    private static int Find<T>(IReadOnlyList<T> list, Func<T, string> id, string key)
    {
        for (int i = 0; i < list.Count; i++) if (id(list[i]) == key) return i;
        return -1;
    }

    private sealed record GovJson(string Id, string Name, string Color, bool Elections, int[] TermYears, int TermLimit, double LegitimacyTarget, double Stability,
        double Research, double Drift, double Output, double CoupRisk, double RevolutionRisk, double Separatism, int Media, bool? Plans, string? Council, string Description);
    private sealed record EconJson(string Id, string Name, double Drift, double Research, double TaxEfficiency, double Royalty, string Description);
    private sealed record TraitJson(string Id, string Name, double Military, double Research, double Social, double Subsidy, double Agreements, double Green,
        double Drift, double ResearchPoints, double Coup, double Approval, double Legitimacy, double Leak, string[] Goals, string Description);
    private sealed record GoalJson(string Id, string Name, string Kind, double Amount, string? Faction, string Description);
    private sealed record FactionJson(string Id, string Name, string Color, bool Always, double MinModernization, string[] Cultures, string[] Governments,
        bool Elite, string Driver, Dictionary<string, double> Weight, string[] Demands, string[] Traits, string[] Parties, string Revolution);
    private sealed record DemandJson(string Id, string Text, string Kind, double Amount, int? Months);
    private sealed record PlanJson(string Id, string Name, string Kind, double Amount);
    private sealed record StartJson(string Government, string Economy);
    private sealed record PoliticsFile(GovJson[] Governments, EconJson[] EconomicModels, TraitJson[] Traits, GoalJson[] Goals, FactionJson[] Factions,
        DemandJson[] Demands, PlanJson[] PlanTargets, string DefaultGovernment, string DefaultEconomy, Dictionary<string, StartJson> Start);

    private PoliticsCatalog(ContentDatabase content)
    {
        const string F = "politics.json";
        var errors = new List<ContentError>();
        if (!content.Documents.TryGetValue(F, out var doc))
            throw new ContentValidationException(new[] { new ContentError(F, "", "Missing.") });
        var f = doc.Deserialize<PoliticsFile>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        void Unique(IEnumerable<string> ids, string what)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in ids) if (!seen.Add(id)) errors.Add(new(F, what, $"Duplicate id '{id}'."));
        }
        Unique(f.Governments.Select(g => g.Id), "governments");
        Unique(f.Traits.Select(g => g.Id), "traits");
        Unique(f.Goals.Select(g => g.Id), "goals");
        Unique(f.Factions.Select(g => g.Id), "factions");
        Unique(f.Demands.Select(g => g.Id), "demands");

        int Ref(string[] ids, string key, string where)
        {
            int i = Array.IndexOf(ids, key);
            if (i < 0) errors.Add(new(F, where, $"Unknown id '{key}'."));
            return i;
        }
        var govIds = f.Governments.Select(g => g.Id).ToArray();
        var facIds = f.Factions.Select(g => g.Id).ToArray();
        var goalIds = f.Goals.Select(g => g.Id).ToArray();
        var demIds = f.Demands.Select(g => g.Id).ToArray();
        var traitIds = f.Traits.Select(g => g.Id).ToArray();
        var econIds = f.EconomicModels.Select(g => g.Id).ToArray();

        Governments = f.Governments.Select((g, i) => new GovernmentDef(i, g.Id, g.Name, g.Color, g.Elections, g.TermYears, g.TermLimit, g.LegitimacyTarget,
            g.Stability, g.Research, g.Drift, g.Output, g.CoupRisk, g.RevolutionRisk, g.Separatism, Math.Clamp(g.Media, 0, 2), g.Plans ?? false,
            g.Council is null ? -1 : Ref(facIds, g.Council, $"governments.{g.Id}.council"), g.Description)).ToList();
        foreach (var g in Governments)
            if (g.Elections && (g.TermYears.Length != 2 || g.TermYears[0] < 1 || g.TermYears[1] < g.TermYears[0]))
                errors.Add(new(F, $"governments.{g.Id}", "termYears must be [min, max] with min >= 1 when elections are held."));
        EconomicModels = f.EconomicModels.Select((e, i) => new EconomicModelDef(i, e.Id, e.Name, e.Drift, e.Research, e.TaxEfficiency, e.Royalty, e.Description)).ToList();
        Traits = f.Traits.Select((t, i) => new TraitDef(i, t.Id, t.Name, t.Military, t.Research, t.Social, t.Subsidy, t.Agreements, t.Green, t.Drift,
            t.ResearchPoints, t.Coup, t.Approval, t.Legitimacy, t.Leak, t.Goals.Select(x => Ref(goalIds, x, $"traits.{t.Id}.goals")).ToArray(), t.Description)).ToList();
        Goals = f.Goals.Select((g, i) => new GoalDef(i, g.Id, g.Name, g.Kind, g.Amount,
            g.Faction is null ? -1 : Ref(facIds, g.Faction, $"goals.{g.Id}.faction"), g.Description)).ToList();
        Factions = f.Factions.Select((x, i) =>
        {
            var w = new double[govIds.Length];
            foreach (var (k, v) in x.Weight) { int gi = Ref(govIds, k, $"factions.{x.Id}.weight"); if (gi >= 0) w[gi] = v; }
            if (x.Parties.Length == 0) errors.Add(new(F, $"factions.{x.Id}", "Needs at least one party name."));
            return new FactionDef(i, x.Id, x.Name, x.Color, x.Always, x.MinModernization, x.Cultures,
                x.Governments.Select(g => Ref(govIds, g, $"factions.{x.Id}.governments")).ToArray(), x.Elite, x.Driver, w,
                x.Demands.Select(d => Ref(demIds, d, $"factions.{x.Id}.demands")).ToArray(),
                x.Traits.Select(d => Ref(traitIds, d, $"factions.{x.Id}.traits")).ToArray(), x.Parties,
                Ref(govIds, x.Revolution, $"factions.{x.Id}.revolution"));
        }).ToList();
        Demands = f.Demands.Select((d, i) => new DemandDef(i, d.Id, d.Text, d.Kind, d.Amount, d.Months ?? 18)).ToList();
        PlanTargets = f.PlanTargets.Select((p, i) => new PlanTargetDef(i, p.Id, p.Name, p.Kind, p.Amount)).ToList();
        DefaultGovernment = Ref(govIds, f.DefaultGovernment, "defaultGovernment");
        DefaultEconomy = Ref(econIds, f.DefaultEconomy, "defaultEconomy");
        var start = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
        foreach (var (code, s) in f.Start.OrderBy(x => x.Key, StringComparer.Ordinal))
            start[code] = (Ref(govIds, s.Government, $"start.{code}"), Ref(econIds, s.Economy, $"start.{code}"));
        Start = start;
        if (!Governments.Any(g => g.Id == "transitional")) errors.Add(new(F, "governments", "A 'transitional' government is required."));
        if (!Governments.Any(g => g.Id == "autocracy")) errors.Add(new(F, "governments", "An 'autocracy' government is required (coups)."));
        if (!Governments.Any(g => g.Id == "democracy")) errors.Add(new(F, "governments", "A 'democracy' government is required (reform)."));
        if (errors.Count > 0) throw new ContentValidationException(errors);
    }
}
