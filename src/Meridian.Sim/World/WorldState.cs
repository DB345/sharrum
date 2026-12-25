using Meridian.Sim.Core;
using Meridian.Sim.Map;

namespace Meridian.Sim.World;

/// <summary>The changing part of a province (the static part is <see cref="ProvinceDef"/>).</summary>
public sealed class ProvinceState
{
    public EnvironmentModel.WeatherImpact Weather { get; set; } = new();
    public double Harvest(double crisisLoss) => HarvestFactor * (1 - Math.Max(crisisLoss, Weather.CropLoss));
    [System.Text.Json.Serialization.JsonIgnore] public double HeatFactor { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore] public double HarvestFactor { get; set; } = 1;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Flooded { get; set; }
    public int Id { get; set; }
    /// <summary>Owning nation id (0 = none).</summary>
    public int Owner { get; set; }
    /// <summary>Controlling (occupying) nation id; equals <see cref="Owner"/> in peacetime.</summary>
    public int Controller { get; set; }
    /// <summary>Nations that consider this province rightfully theirs, sorted by id.</summary>
    public List<int> Cores { get; set; } = new();

    // Population by age cohort (people): 0-14, 15-64, 65+.
    public double Young { get; set; }
    public double Working { get; set; }
    public double Old { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public double Population => Young + Working + Old;

    // Development tracks (level 1 and up).
    public double Infrastructure { get; set; } = 1;
    public double Industry { get; set; } = 1;
    public double HumanCapital { get; set; } = 1;

    /// <summary>GDP of this province, billions of 1999 US$ per year, as of the last monthly pulse (or investment).</summary>
    public double Gdp { get; set; }

    /// <summary>Deposits worked here, sorted by good.</summary>
    public List<Trade.DepositState> Deposits { get; set; } = new();

    /// <summary>How distinct the people here feel from the capital (0..1), rolled at game start.</summary>
    public double Identity { get; set; }
    /// <summary>Support for independence, 0..100.</summary>
    public double Separatism { get; set; }
    /// <summary>Consecutive months at or above the rebellion threshold.</summary>
    public int RebellionMonths { get; set; }
    /// <summary>An enemy fleet blockades this port (set monthly): its output falls.</summary>
    public bool Blockaded { get; set; }
    /// <summary>In the zone of an undeclared border conflict (set monthly): its output falls.</summary>
    public bool Contested { get; set; }
    /// <summary>Annexed and not yet recognized by the world (set monthly): its output falls.</summary>
    public bool Unrecognized { get; set; }
    /// <summary>Insurgents are active here (set monthly): its output falls and its holder loses manpower.</summary>
    public bool Insurgent { get; set; }
    /// <summary>0..max: strategic bombing damage to industry and infrastructure; output and supply fall, and it heals monthly.</summary>
    public double BombDamage { get; set; }
    /// <summary>0..max: ground war damage (battles fought here, occupation): output falls and people flee; it is rebuilt monthly at peace.</summary>
    public double WarDamage { get; set; }
}

/// <summary>A nation in play. Names live here (not only in content) because new nations can appear during a campaign.</summary>
public sealed class NationState
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Adjective { get; set; } = "";
    public string Color { get; set; } = "#808080";
    public FlagDef Flag { get; set; } = new();
    public int Capital { get; set; }
    public string Status { get; set; } = "sovereign";
    /// <summary>False once a nation has lost all its provinces.</summary>
    public bool Exists { get; set; } = true;
    /// <summary>The 1999 country this nation started as (0 for nations created later). Internal only.</summary>
    public int StartCountry { get; set; }

    public Economy.NationEconomy Economy { get; set; } = new();
    public Trade.NationTrade Trade { get; set; } = new();
    public Technology.NationTech Tech { get; set; } = new();
    public Energy.NationEnergy Energy { get; set; } = new();
    public EnvironmentModel.ClimatePolicy Climate { get; set; } = new();
    public EnvironmentModel.CrisisState Crises { get; set; } = new();
    public Politics.NationPolitics Politics { get; set; } = new();
    public Diplomacy.NationDiplomacy Diplomacy { get; set; } = new();
    public Deterrence.StrategicState Strategic { get; set; } = new();
    public Intelligence.Agency Agency { get; set; } = new();
    public Military.NationMilitary Military { get; set; } = new();
    /// <summary>National ideas: heritage, reforms and the national project.</summary>
    public Ideas.NationIdeas Ideas { get; set; } = new();
    /// <summary>The nation's 10 to 20 year goal, the goals on offer and the rewards of past ones.</summary>
    public Ideas.NationAmbitions Ambitions { get; set; } = new();
    /// <summary>The national focus: long efforts taken one at a time, and the land it claims.</summary>
    public Ideas.NationFocus Focus { get; set; } = new();
    /// <summary>Whether the nation is going anywhere: low drive means stagnation.</summary>
    public Ideas.DriveState Drive { get; set; } = new();
    public Ages.NationAge Age { get; set; } = new();
    public Affairs.NationDepartments Departments { get; set; } = new();
    public Ideas.FirstYearState FirstYear { get; set; } = new();
    /// <summary>Up to three rival nations, sorted by id (set at game start; diplomacy can change them later).</summary>
    public List<int> Rivals { get; set; } = new();
}

/// <summary>Creates the 1999 world from the map content.</summary>
public static class WorldSetup
{
    public static void Populate(GameState state, MapData map)
    {
        state.Nations.Clear();
        state.Provinces.Clear();
        foreach (var c in map.Countries)
        {
            var id = state.Ids.Next(EntityKinds.Nation);
            if (id.Value != c.Id) throw new InvalidOperationException($"Nation id {id} does not match country id {c.Id}.");
            state.Nations.Add(new NationState
            {
                Id = c.Id, Name = c.Name, Adjective = c.Adjective, Color = c.Color, Flag = c.Flag ?? new FlagDef(),
                Capital = c.Capital, Status = c.Status, StartCountry = c.Id,
            });
        }
        foreach (var p in map.Provinces)
        {
            var id = state.Ids.Next(EntityKinds.Province);
            if (id.Value != p.Id) throw new InvalidOperationException($"Province id {id} does not match {p.Id}.");
            state.Provinces.Add(new ProvinceState { Id = p.Id, Owner = p.StartOwner, Controller = p.StartOwner, Cores = new List<int> { p.StartOwner } });
        }
    }

    /// <summary>Ids of the provinces each nation owns, in id order (index = nation id; index 0 = unowned).</summary>
    public static List<int>[] ProvincesByOwner(GameState state)
    {
        var lists = new List<int>[state.Nations.Count + 1];
        for (int i = 0; i < lists.Length; i++) lists[i] = new List<int>();
        foreach (var p in state.Provinces) lists[p.Owner].Add(p.Id);
        return lists;
    }
}
