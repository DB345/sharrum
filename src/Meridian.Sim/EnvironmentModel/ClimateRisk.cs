using System.Collections.Immutable;
using Meridian.Sim.Map;

namespace Meridian.Sim.EnvironmentModel;

[Flags]
public enum Exposure { None = 0, Heat = 1, Drought = 2, Coast = 4, Walls = 8, Flooded = 16 }

public readonly record struct ClimateRisk(Exposure Hazards, double HeatFactor, double HarvestFactor)
{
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
            rows[p.Id - 1] = new(x.Flooded ? Exposure.Flooded : hazards, x.HeatFactor, x.HarvestFactor);
        }
        return rows.ToImmutableArray();
    }
}
