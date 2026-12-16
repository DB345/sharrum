using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Technology;

/// <summary>What an effect changes. Sector, good and military kinds carry an index (see <see cref="TechEffect.Index"/>).</summary>
public enum EffectKind { Output, Research, Extraction, Transition, Efficiency, Mortality, Stability, TaxEfficiency, Military, UnlockAutomation, UnlockProject,
    PowerDemand, PlantCost, GridFlex, Transmission, UnlockPlant }

/// <summary>
/// One effect of a technology or world project. Index is the sector (0 agriculture, 1 manufacturing, 2 services, 3 tech)
/// for Output, the good for Efficiency, the military kind for Military and the project for UnlockProject.
/// </summary>
public readonly record struct TechEffect(EffectKind Kind, int Index, double Value, string Key);

public sealed class BranchDef
{
    public required int Index { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Color { get; init; }
    /// <summary>Technologies of the branch, by anchor year then id.</summary>
    public required int[] Techs { get; init; }
}

public sealed class EraDef
{
    public required int Index { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int Start { get; init; }
}

public sealed class TechDef
{
    public required int Index { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int Branch { get; init; }
    public required int Year { get; init; }
    public required int Era { get; init; }
    public required double Cost { get; init; }
    public required bool Military { get; init; }
    public required int[] Requires { get; init; }
    public required TechEffect[] Effects { get; init; }
    public required string Description { get; init; }
}

public sealed class ProjectDef
{
    public required int Index { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int Unlock { get; init; }
    public required double Cost { get; init; }
    public required double MinYears { get; init; }
    public required double Contribution { get; init; }
    public required TechEffect[] Effects { get; init; }
    public required int[] Grants { get; init; }
    public required string? Flag { get; init; }
    public required string Description { get; init; }
}

/// <summary>The technology tree and world projects (content/technologies.json, content/world_projects.json), validated once per content set.</summary>
public sealed class TechCatalog
{
    public static readonly string[] Sectors = { "agriculture", "manufacturing", "services", "tech" };

    public IReadOnlyList<BranchDef> Branches { get; }
    public IReadOnlyList<EraDef> Eras { get; }
    /// <summary>Technologies in content order (index = position).</summary>
    public IReadOnlyList<TechDef> Techs { get; }
    public IReadOnlyList<ProjectDef> Projects { get; }
    /// <summary>Military effect kinds, sorted (index = <see cref="TechEffect.Index"/> for Military effects).</summary>
    public IReadOnlyList<string> MilitaryKinds { get; }
    /// <summary>Power plant ids from energy.json, in content order (the index of plant_cost and unlock.plant effects).</summary>
    public IReadOnlyList<string> PlantIds { get; }
    private readonly Dictionary<string, int> _tech, _project;

    public int Count => Techs.Count;
    public int IndexOf(string id) => _tech.TryGetValue(id, out var i) ? i : -1;
    public int ProjectIndex(string id) => _project.TryGetValue(id, out var i) ? i : -1;

    /// <summary>The era a year falls in.</summary>
    public int EraOf(int year)
    {
        int e = 0;
        for (int i = 0; i < Eras.Count; i++) if (year >= Eras[i].Start) e = i;
        return e;
    }

    private static readonly ConditionalWeakTable<ContentDatabase, TechCatalog> Cache = new();

    public static TechCatalog For(ContentDatabase content)
    {
        lock (Cache) return Cache.GetValue(content, c => new TechCatalog(c));
    }

    private sealed record BranchJson(string Id, string Name, string Color);
    private sealed record EraJson(string Id, string Name, int Start);
    private sealed record TechJson(string Id, string Name, string Branch, int Year, double? Cost, bool? Military, string[] Requires, Dictionary<string, double> Effects, string Description);
    private sealed record TechFile(BranchJson[] Branches, EraJson[] Eras, TechJson[] Technologies);
    private sealed record ProjectJson(string Id, string Name, string Unlock, double Cost, double MinYears, double Contribution, Dictionary<string, double> Effects, string[] Grants, string? Flag, string Description);
    private sealed record ProjectFile(ProjectJson[] Projects);

    /// <summary>Parses effect keys (technologies, world projects, national ideas); unknown keys are reported to <paramref name="errors"/>.</summary>
    public TechEffect[] ParseEffects(IReadOnlyDictionary<string, double> fx, string file, string where, List<ContentError> errors)
    {
        var list = new List<TechEffect>();
        foreach (var (key, v) in fx.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var parts = key.Split('.', 2);
            string rest = parts.Length > 1 ? parts[1] : "";
            TechEffect? e = parts[0] switch
            {
                "output" when Array.IndexOf(Sectors, rest) >= 0 => new TechEffect(EffectKind.Output, Array.IndexOf(Sectors, rest), v, key),
                "research" => new TechEffect(EffectKind.Research, 0, v, key),
                "extraction" => new TechEffect(EffectKind.Extraction, 0, v, key),
                "transition" => new TechEffect(EffectKind.Transition, 0, v, key),
                "efficiency" when _goods.IndexOf(rest) >= 0 => new TechEffect(EffectKind.Efficiency, _goods.IndexOf(rest), v, key),
                "mortality" => new TechEffect(EffectKind.Mortality, 0, v, key),
                "stability" => new TechEffect(EffectKind.Stability, 0, v, key),
                "tax_efficiency" => new TechEffect(EffectKind.TaxEfficiency, 0, v, key),
                "military" => new TechEffect(EffectKind.Military, MilitaryKinds.ToList().IndexOf(rest), v, key),
                "unlock" when rest == "automation" => new TechEffect(EffectKind.UnlockAutomation, 0, v, key),
                "unlock" when rest.StartsWith("project.", StringComparison.Ordinal) && _project.ContainsKey(rest["project.".Length..])
                    => new TechEffect(EffectKind.UnlockProject, _project[rest["project.".Length..]], v, key),
                "power_demand" => new TechEffect(EffectKind.PowerDemand, 0, v, key),
                "grid_flex" => new TechEffect(EffectKind.GridFlex, 0, v, key),
                "transmission" => new TechEffect(EffectKind.Transmission, 0, v, key),
                "plant_cost" when PlantIdIndex(rest) >= 0 => new TechEffect(EffectKind.PlantCost, PlantIdIndex(rest), v, key),
                "unlock" when rest.StartsWith("plant.", StringComparison.Ordinal) && PlantIdIndex(rest["plant.".Length..]) >= 0
                    => new TechEffect(EffectKind.UnlockPlant, PlantIdIndex(rest["plant.".Length..]), v, key),
                _ => null,
            };
            if (e is null) errors.Add(new(file, where, $"Unknown effect '{key}'."));
            else list.Add(e.Value);
        }
        return list.ToArray();
    }

    private readonly GoodsCatalog _goods;
    private int PlantIdIndex(string id) { for (int i = 0; i < PlantIds.Count; i++) if (PlantIds[i] == id) return i; return -1; }
    /// <summary>The content this catalog was built from (national ideas add their effects through it).</summary>
    public ContentDatabase Content { get; }

    private TechCatalog(ContentDatabase content)
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var errors = new List<ContentError>();
        if (!content.Documents.TryGetValue("technologies.json", out var tdoc))
            throw new ContentValidationException(new[] { new ContentError("technologies.json", "", "Missing.") });
        var tf = tdoc.Deserialize<TechFile>(opts)!;
        var pf = content.Documents.TryGetValue("world_projects.json", out var pdoc) ? pdoc.Deserialize<ProjectFile>(opts)! : new ProjectFile(Array.Empty<ProjectJson>());
        var goods = GoodsCatalog.For(content);
        _goods = goods;
        Content = content;

        var branchIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < tf.Branches.Length; i++)
            if (!branchIndex.TryAdd(tf.Branches[i].Id, i)) errors.Add(new("technologies.json", $"branches[{i}]", $"Duplicate branch '{tf.Branches[i].Id}'."));
        var eras = tf.Eras.Select((e, i) => new EraDef { Index = i, Id = e.Id, Name = e.Name, Start = e.Start }).ToList();
        for (int i = 1; i < eras.Count; i++)
            if (eras[i].Start <= eras[i - 1].Start) errors.Add(new("technologies.json", $"eras[{i}]", "Eras must start in increasing years."));
        Eras = eras;

        _tech = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < tf.Technologies.Length; i++)
            if (!_tech.TryAdd(tf.Technologies[i].Id, i)) errors.Add(new("technologies.json", $"technologies[{i}]", $"Duplicate id '{tf.Technologies[i].Id}'."));
        _project = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < pf.Projects.Length; i++)
            if (!_project.TryAdd(pf.Projects[i].Id, i)) errors.Add(new("world_projects.json", $"projects[{i}]", $"Duplicate id '{pf.Projects[i].Id}'."));

        var military = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var t in tf.Technologies)
            foreach (var k in t.Effects.Keys)
                if (k.StartsWith("military.", StringComparison.Ordinal)) military.Add(k["military.".Length..]);
        foreach (var p in pf.Projects)
            foreach (var k in p.Effects.Keys)
                if (k.StartsWith("military.", StringComparison.Ordinal)) military.Add(k["military.".Length..]);
        MilitaryKinds = military.ToList();
        var plantIds = new List<string>();
        if (content.Documents.TryGetValue("energy.json", out var edoc) && edoc.TryGetProperty("plants", out var plants))
            foreach (var pl in plants.EnumerateArray()) plantIds.Add(pl.GetProperty("id").GetString() ?? "");
        PlantIds = plantIds;

        TechEffect[] Effects(Dictionary<string, double> fx, string file, string where) => ParseEffects(fx, file, where, errors);

        var techs = new List<TechDef>();
        for (int i = 0; i < tf.Technologies.Length; i++)
        {
            var t = tf.Technologies[i];
            if (!branchIndex.TryGetValue(t.Branch, out var b)) { errors.Add(new("technologies.json", t.Id, $"Unknown branch '{t.Branch}'.")); b = 0; }
            var req = new List<int>();
            foreach (var r in t.Requires)
            {
                if (!_tech.TryGetValue(r, out var ri)) { errors.Add(new("technologies.json", t.Id, $"Unknown prerequisite '{r}'.")); continue; }
                if (tf.Technologies[ri].Year > t.Year) errors.Add(new("technologies.json", t.Id, $"Prerequisite '{r}' is anchored later ({tf.Technologies[ri].Year}) than the tech ({t.Year})."));
                req.Add(ri);
            }
            techs.Add(new TechDef
            {
                Index = i, Id = t.Id, Name = t.Name, Branch = b, Year = t.Year, Era = 0, Cost = t.Cost ?? 1, Military = t.Military ?? false,
                Requires = req.ToArray(), Effects = Effects(t.Effects, "technologies.json", t.Id), Description = t.Description,
            });
        }
        Techs = techs.Select(t => new TechDef
        {
            Index = t.Index, Id = t.Id, Name = t.Name, Branch = t.Branch, Year = t.Year, Era = EraOf(t.Year), Cost = t.Cost, Military = t.Military,
            Requires = t.Requires, Effects = t.Effects, Description = t.Description,
        }).ToList();
        Branches = tf.Branches.Select((b, i) => new BranchDef
        {
            Index = i, Id = b.Id, Name = b.Name, Color = b.Color,
            Techs = Techs.Where(t => t.Branch == i).OrderBy(t => t.Year).ThenBy(t => t.Id, StringComparer.Ordinal).Select(t => t.Index).ToArray(),
        }).ToList();

        var projects = new List<ProjectDef>();
        for (int i = 0; i < pf.Projects.Length; i++)
        {
            var p = pf.Projects[i];
            int unlock = IndexOf(p.Unlock);
            if (unlock < 0) errors.Add(new("world_projects.json", p.Id, $"Unknown unlocking tech '{p.Unlock}'."));
            else if (!Techs[unlock].Effects.Any(e => e.Kind == EffectKind.UnlockProject && e.Index == i))
                errors.Add(new("world_projects.json", p.Id, $"'{p.Unlock}' must have the effect unlock.project.{p.Id}."));
            var grants = new List<int>();
            foreach (var g in p.Grants)
            {
                int gi = IndexOf(g);
                if (gi < 0) errors.Add(new("world_projects.json", p.Id, $"Unknown granted tech '{g}'."));
                else grants.Add(gi);
            }
            projects.Add(new ProjectDef
            {
                Index = i, Id = p.Id, Name = p.Name, Unlock = Math.Max(0, unlock), Cost = p.Cost, MinYears = p.MinYears, Contribution = p.Contribution,
                Effects = Effects(p.Effects, "world_projects.json", p.Id), Grants = grants.ToArray(), Flag = p.Flag, Description = p.Description,
            });
        }
        Projects = projects;
        foreach (var t in Techs)
            foreach (var e in t.Effects)
                if (e.Kind == EffectKind.UnlockProject && projects[e.Index].Unlock != t.Index)
                    errors.Add(new("technologies.json", t.Id, $"Unlocks project '{projects[e.Index].Id}', whose unlock is another tech."));
        if (errors.Count > 0) throw new ContentValidationException(errors);
    }

    /// <summary>Plain-language text of an effect, for tooltips.</summary>
    public string Describe(TechEffect e, GoodsCatalog goods) => e.Kind switch
    {
        EffectKind.Output => $"{Sectors[e.Index][..1].ToUpperInvariant()}{Sectors[e.Index][1..]} output {Pct(e.Value)}",
        EffectKind.Research => $"Research {Pct(e.Value)}",
        EffectKind.Extraction => $"Mine and well potential {Pct(e.Value)}",
        EffectKind.Transition => $"Energy transition {Pct(e.Value)} (less oil, gas and coal; more lithium, cobalt, uranium)",
        EffectKind.Efficiency => $"{goods.Goods[e.Index].Name} needed {Pct(-e.Value)}",
        EffectKind.Mortality => $"Old-age death rate {Pct(-e.Value)}",
        EffectKind.Stability => $"Stability {(e.Value >= 0 ? "+" : "")}{e.Value:0.00}",
        EffectKind.TaxEfficiency => $"Tax collection {Pct(e.Value)}",
        EffectKind.Military => $"Military: {MilitaryKinds[e.Index].Replace('_', ' ')} {Pct(e.Value)} (used once armies exist)",
        EffectKind.UnlockAutomation => "Unlocks the Automated development tier",
        EffectKind.UnlockProject => $"Unlocks the {Projects[e.Index].Name} world project",
        EffectKind.PowerDemand => $"Electricity demand {Pct(e.Value)} (data centres, automation)",
        EffectKind.GridFlex => $"Grid flexibility {Pct(e.Value)} (more wind and solar before integration costs)",
        EffectKind.Transmission => $"Transmission {Pct(e.Value)} (cheaper power links{(e.Value >= 0.25 ? "; undersea links" : "")})",
        EffectKind.PlantCost => $"{Cap(PlantIds[e.Index])} plants cost {Pct(-e.Value)} to build",
        EffectKind.UnlockPlant => $"Can build {PlantIds[e.Index].Replace('_', ' ')} power plants",
        _ => e.Key,
    };

    private static string Pct(double v) => (v >= 0 ? "+" : "") + (v * 100).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%";
    private static string Cap(string id) => id.Length == 0 ? id : char.ToUpperInvariant(id[0]) + id[1..].Replace('_', ' ');
}
