using Meridian.Sim.Core;
using Meridian.Sim.Map;

namespace Meridian.Sim.World;

/// <summary>The changing part of a province (the static part is <see cref="ProvinceDef"/>).</summary>
public sealed class ProvinceState
{
    public int Id { get; set; }
    /// <summary>Owning nation id (0 = none).</summary>
    public int Owner { get; set; }
    /// <summary>Controlling (occupying) nation id; equals <see cref="Owner"/> in peacetime.</summary>
    public int Controller { get; set; }
    /// <summary>Nations that consider this province rightfully theirs, sorted by id.</summary>
    public List<int> Cores { get; set; } = new();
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
}
