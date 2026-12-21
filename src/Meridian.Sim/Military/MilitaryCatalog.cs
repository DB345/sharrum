using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Map;
using Meridian.Sim.Technology;

namespace Meridian.Sim.Military;

/// <summary>A generation of a unit type: unlocked by a technology ("" = from the start), it adds to attack and defence.</summary>
public sealed record GenerationDef(string Name, int Tech, double Bonus);

public sealed record UnitTypeDef(int Index, string Id, string Name, double Attack, double Defense, double Morale, double SpeedKm, double Upkeep,
    double RecruitCost, int Manpower, double AiWeight, bool Backline, double RoughTerrain, double AntiAir, string Description, IReadOnlyList<GenerationDef> Generations);

/// <summary>A ship type. Role: carrier, escort, submarine, transport or patrol. Capacity is army units carried; air is carrier aircraft.</summary>
public sealed record ShipTypeDef(int Index, string Id, string Name, string Role, double Attack, double Defense, double Air, int Capacity, double Blockade,
    double SpeedKm, double Upkeep, double BuildCost, int BuildDays, int Manpower, double AiWeight, string Description, IReadOnlyList<GenerationDef> Generations);

/// <summary>An air wing type. Air is air-to-air power, Ground close support, Bombing strategic damage, Supply air-lifted supply.</summary>
public sealed record AirTypeDef(int Index, string Id, string Name, string Role, double Air, double Defense, double Ground, double Bombing, double Supply,
    double RangeKm, double Upkeep, double BuildCost, int BuildDays, int Manpower, double AiWeight, string Description, IReadOnlyList<GenerationDef> Generations);

public sealed record TerrainDef(double Defense, double Movement, double Attrition, double Width, double Supply);
public sealed record CasusBelliDef(int Index, string Id, string Name, string Goal, double Aggression, double Legitimacy, double WorldOpinion, string Description);
public sealed record PeaceTermDef(string Id, string Name, string Description);
public sealed record GeneralTraitDef(int Index, string Id, string Name, double Attack, double Defense, double Morale, double Attrition, double Speed, double Control);
public sealed record StartWarDef(string Attacker, string Defender, string Cb);

/// <summary>Unit types, ship types, terrain, climate, casus belli, peace terms, general traits and 1999 wars (content/military.json).</summary>
public sealed class MilitaryCatalog
{
    private static readonly Meridian.Sim.Core.WeakCache<ContentDatabase, MilitaryCatalog> Cache = new();

    public static MilitaryCatalog For(ContentDatabase content)
    {
        return Cache.Get(content, c => new MilitaryCatalog(c));
    }

    public IReadOnlyList<UnitTypeDef> Units { get; }
    public IReadOnlyList<ShipTypeDef> Ships { get; }
    public IReadOnlyList<AirTypeDef> Air { get; }
    /// <summary>By <see cref="Map.Terrain"/> value.</summary>
    public IReadOnlyList<TerrainDef> Terrain { get; }
    /// <summary>Extra attrition (% per month) by <see cref="Map.Climate"/> value.</summary>
    public IReadOnlyList<double> ClimateAttrition { get; }
    public IReadOnlyList<CasusBelliDef> CasusBelli { get; }
    public IReadOnlyList<PeaceTermDef> PeaceTerms { get; }
    public IReadOnlyList<GeneralTraitDef> Traits { get; }
    public IReadOnlyList<StartWarDef> StartWars { get; }
    /// <summary>1999 military spending as a share of GDP, by 1999 reference; nations not listed use the economy default.</summary>
    public IReadOnlyDictionary<string, double> StartSpending { get; }

    public int Unit(string id)
    {
        for (int i = 0; i < Units.Count; i++) if (Units[i].Id == id) return i;
        return -1;
    }

    public int Ship(string id)
    {
        for (int i = 0; i < Ships.Count; i++) if (Ships[i].Id == id) return i;
        return -1;
    }

    public int AirType(string id)
    {
        for (int i = 0; i < Air.Count; i++) if (Air[i].Id == id) return i;
        return -1;
    }

    public CasusBelliDef? Cb(string id) => CasusBelli.FirstOrDefault(c => c.Id == id);

    private sealed record GenJson(string Name, string Tech, double Bonus);
    private sealed record UnitJson(string Id, string Name, double Attack, double Defense, double Morale, double SpeedKm, double Upkeep, double RecruitCost,
        int Manpower, double AiWeight, bool Backline, double RoughTerrain, double AntiAir, string Description, GenJson[] Generations);
    private sealed record ShipJson(string Id, string Name, string Role, double Attack, double Defense, double Air, int Capacity, double Blockade,
        double SpeedKm, double Upkeep, double BuildCost, int BuildDays, int Manpower, double AiWeight, string Description, GenJson[] Generations);
    private sealed record AirJson(string Id, string Name, string Role, double Air, double Defense, double Ground, double Bombing, double Supply,
        double RangeKm, double Upkeep, double BuildCost, int BuildDays, int Manpower, double AiWeight, string Description, GenJson[] Generations);
    private sealed record TerrainJson(string Id, double Defense, double Movement, double Attrition, double Width, double Supply);
    private sealed record ClimateJson(string Id, double Attrition);
    private sealed record CbJson(string Id, string Name, string Goal, double Aggression, double Legitimacy, double WorldOpinion, string Description);
    private sealed record TermJson(string Id, string Name, string Description);
    private sealed record TraitJson(string Id, string Name, double Attack, double Defense, double Morale, double Attrition, double Speed, double Control);
    private sealed record WarJson(string Attacker, string Defender, string Cb);
    private sealed record SpendingJson(string Country, double Share);
    private sealed record MilitaryFile(UnitJson[] UnitTypes, ShipJson[] ShipTypes, AirJson[] AirTypes, TerrainJson[] Terrain, ClimateJson[] Climate, CbJson[] CasusBelli, TermJson[] PeaceTerms,
        TraitJson[] GeneralTraits, WarJson[] StartWars, SpendingJson[]? StartSpending);

    private MilitaryCatalog(ContentDatabase content)
    {
        const string F = "military.json";
        var errors = new List<ContentError>();
        if (!content.Documents.TryGetValue(F, out var doc))
            throw new ContentValidationException(new[] { new ContentError(F, "", "Missing.") });
        var f = doc.Deserialize<MilitaryFile>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var tech = TechCatalog.For(content);

        var units = new List<UnitTypeDef>();
        foreach (var u in f.UnitTypes)
        {
            if (units.Any(x => x.Id == u.Id)) errors.Add(new(F, "unitTypes", $"Duplicate id '{u.Id}'."));
            var gens = new List<GenerationDef>();
            foreach (var g in u.Generations)
            {
                int t = -1;
                if (g.Tech != "")
                {
                    t = tech.IndexOf(g.Tech);
                    if (t < 0) errors.Add(new(F, $"unitTypes.{u.Id}", $"Unknown technology '{g.Tech}'."));
                }
                gens.Add(new GenerationDef(g.Name, t, g.Bonus));
            }
            if (gens.Count == 0 || gens[0].Tech >= 0) errors.Add(new(F, $"unitTypes.{u.Id}", "The first generation must need no technology."));
            if (u.Attack < 0 || u.Defense <= 0 || u.Morale <= 0 || u.SpeedKm <= 0 || u.Upkeep <= 0) errors.Add(new(F, $"unitTypes.{u.Id}", "Stats must be positive."));
            units.Add(new UnitTypeDef(units.Count, u.Id, u.Name, u.Attack, u.Defense, u.Morale, u.SpeedKm, u.Upkeep, u.RecruitCost, u.Manpower, u.AiWeight,
                u.Backline, u.RoughTerrain, u.AntiAir, u.Description, gens));
        }
        Units = units;

        var ships = new List<ShipTypeDef>();
        foreach (var u in f.ShipTypes)
        {
            if (ships.Any(x => x.Id == u.Id)) errors.Add(new(F, "shipTypes", $"Duplicate id '{u.Id}'."));
            var gens = new List<GenerationDef>();
            foreach (var g in u.Generations)
            {
                int t = -1;
                if (g.Tech != "")
                {
                    t = tech.IndexOf(g.Tech);
                    if (t < 0) errors.Add(new(F, $"shipTypes.{u.Id}", $"Unknown technology '{g.Tech}'."));
                }
                gens.Add(new GenerationDef(g.Name, t, g.Bonus));
            }
            if (gens.Count == 0 || gens[0].Tech >= 0) errors.Add(new(F, $"shipTypes.{u.Id}", "The first generation must need no technology."));
            if (u.Attack < 0 || u.Defense <= 0 || u.SpeedKm <= 0 || u.Upkeep <= 0 || u.BuildDays < 1) errors.Add(new(F, $"shipTypes.{u.Id}", "Stats must be positive."));
            ships.Add(new ShipTypeDef(ships.Count, u.Id, u.Name, u.Role, u.Attack, u.Defense, u.Air, u.Capacity, u.Blockade, u.SpeedKm, u.Upkeep, u.BuildCost,
                u.BuildDays, u.Manpower, u.AiWeight, u.Description, gens));
        }
        Ships = ships;

        var air = new List<AirTypeDef>();
        foreach (var u in f.AirTypes)
        {
            if (air.Any(x => x.Id == u.Id)) errors.Add(new(F, "airTypes", $"Duplicate id '{u.Id}'."));
            var gens = new List<GenerationDef>();
            foreach (var g in u.Generations)
            {
                int t = -1;
                if (g.Tech != "")
                {
                    t = tech.IndexOf(g.Tech);
                    if (t < 0) errors.Add(new(F, $"airTypes.{u.Id}", $"Unknown technology '{g.Tech}'."));
                }
                gens.Add(new GenerationDef(g.Name, t, g.Bonus));
            }
            if (gens.Count == 0 || gens[0].Tech >= 0) errors.Add(new(F, $"airTypes.{u.Id}", "The first generation must need no technology."));
            if (u.Defense <= 0 || u.RangeKm <= 0 || u.Upkeep <= 0 || u.BuildDays < 1) errors.Add(new(F, $"airTypes.{u.Id}", "Stats must be positive."));
            air.Add(new AirTypeDef(air.Count, u.Id, u.Name, u.Role, u.Air, u.Defense, u.Ground, u.Bombing, u.Supply, u.RangeKm, u.Upkeep, u.BuildCost,
                u.BuildDays, u.Manpower, u.AiWeight, u.Description, gens));
        }
        foreach (var role in new[] { "fighter", "drone" })
            if (!air.Any(a => a.Role == role)) errors.Add(new(F, "airTypes", $"An air type with role '{role}' is required."));
        Air = air;

        var terrain = new TerrainDef[Enum.GetValues<Terrain>().Length];
        foreach (var t in f.Terrain)
            if (Enum.TryParse<Terrain>(t.Id, true, out var k)) terrain[(int)k] = new TerrainDef(t.Defense, t.Movement, t.Attrition, t.Width, t.Supply);
        for (int i = 0; i < terrain.Length; i++)
            if (terrain[i] is null) errors.Add(new(F, "terrain", $"Missing terrain '{(Terrain)i}'."));
        Terrain = terrain;

        var climate = new double[Enum.GetValues<Climate>().Length];
        var seen = new bool[climate.Length];
        foreach (var c in f.Climate)
            if (Enum.TryParse<Climate>(c.Id, true, out var k)) { climate[(int)k] = c.Attrition; seen[(int)k] = true; }
        for (int i = 0; i < seen.Length; i++)
            if (!seen[i]) errors.Add(new(F, "climate", $"Missing climate '{(Climate)i}'."));
        ClimateAttrition = climate;

        CasusBelli = f.CasusBelli.Select((c, i) => new CasusBelliDef(i, c.Id, c.Name, c.Goal, c.Aggression, c.Legitimacy, c.WorldOpinion, c.Description)).ToList();
        foreach (var need in new[] { "claim", "rival", "council", "none" })
            if (CasusBelli.All(c => c.Id != need)) errors.Add(new(F, "casusBelli", $"Missing '{need}'."));
        PeaceTerms = f.PeaceTerms.Select(t => new PeaceTermDef(t.Id, t.Name, t.Description)).ToList();
        Traits = f.GeneralTraits.Select((t, i) => new GeneralTraitDef(i, t.Id, t.Name, t.Attack, t.Defense, t.Morale, t.Attrition, t.Speed, t.Control)).ToList();
        if (Traits.Count == 0) errors.Add(new(F, "generalTraits", "Need at least one trait."));
        StartWars = f.StartWars.Select(w => new StartWarDef(w.Attacker, w.Defender, w.Cb)).ToList();
        foreach (var w in StartWars)
            if (Cb(w.Cb) is null) errors.Add(new(F, "startWars", $"Unknown casus belli '{w.Cb}'."));
        var spending = new Dictionary<string, double>();
        foreach (var x in f.StartSpending ?? Array.Empty<SpendingJson>())
            if (!spending.TryAdd(x.Country, x.Share)) errors.Add(new(F, "startSpending", $"'{x.Country}' is listed twice."));
        StartSpending = spending;
        if (errors.Count > 0) throw new ContentValidationException(errors);
    }
}
