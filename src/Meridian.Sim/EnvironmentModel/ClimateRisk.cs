using System.Collections.Immutable;
using Meridian.Sim.Map;

namespace Meridian.Sim.EnvironmentModel;

[Flags]
public enum Exposure { None = 0, Heat = 1, Drought = 2, Coast = 4, Walls = 8, Flooded = 16 }

public readonly record struct ClimateRisk(Exposure Hazards, double HeatFactor, double HarvestFactor,
    WeatherEvent Event = WeatherEvent.None, double Damage = 0, double DroughtLoss = 0,
    Terrain? Cover = null, double Heating = 0)
{
    public string Impact()
    {
        if (Hazards == Exposure.Flooded) return "Permanently inundated";
        var lines = new List<string>();
        if (Event != WeatherEvent.None)
            lines.Add($"{(Event == WeatherEvent.FlashFlood ? "Flash flood" : Event)} · infrastructure −{Damage:P1}");
        if (DroughtLoss > 0) lines.Add($"Drought · local crop loss {DroughtLoss:P1}");
        if (Cover.HasValue) lines.Add($"Land cover changed to {Cover}");
        if (Heating > 0) lines.Add($"National heating demand +{Heating:P1}");
        return string.Join("\n", lines);
    }

    public static ImmutableArray<ClimateRisk> Build(Simulation sim)
    {
        var rows = new ClimateRisk[sim.State.Provinces.Count];
        foreach (var p in sim.Map.Provinces)
        {
            var x = sim.State.Province(p.Id);
            var hazards = p.Climate switch
            {
                Climate.Arid or Climate.Subtropical => Exposure.Heat | Exposure.Drought,
                Climate.Tropical => Exposure.Heat,
                _ => Exposure.None
            };
            if (ClimateResponse.Coastal(p))
            {
                hazards |= Exposure.Coast;
                if (x.Owner > 0 && sim.State.Nation(x.Owner).Climate.Active(Response.SeaWalls))
                    hazards |= Exposure.Walls;
            }
            var n = x.Owner > 0 ? sim.State.Nation(x.Owner) : null;
            var w = x.Weather;
            rows[p.Id - 1] = new(x.Flooded ? Exposure.Flooded : hazards, x.HeatFactor,
                x.Flooded ? 0 : x.Harvest(n?.Economy.CropLoss ?? 0), w.Event, w.Damage,
                w.CropLoss, w.Cover, n?.Energy.WinterDemand ?? 0);
        }
        return rows.ToImmutableArray();
    }
}
