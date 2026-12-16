using System.Collections.Immutable;
using Meridian.Sim.Content;
using Meridian.Sim.Map;

namespace Meridian.Sim.Presentation;

/// <summary>A transport corridor between two neighbouring land provinces. Grade 1 is a road network, grade 2 a highway and rail trunk.</summary>
public sealed record UrbanLink(int A, int B, int Grade);

/// <summary>
/// The built-up world derived from population, development and electricity (index = province id - 1).
/// Pure presentation: it reads economic state, consumes no randomness and stores nothing in saves,
/// so cities grow and dim as the economy they reflect changes.
/// </summary>
public sealed record UrbanView(
    ImmutableArray<double> Share,
    ImmutableArray<double> UrbanPopulation,
    ImmutableArray<double> FootprintKm2,
    ImmutableArray<double> IndustrialKm2,
    ImmutableArray<double> Lights,
    ImmutableArray<UrbanLink> Links)
{
    /// <param name="owner">Owner nation by province index (0 = unowned).</param>
    /// <param name="shortfall">Unserved share of electricity by nation id, or null when unknown.</param>
    public static UrbanView Build(MapData map, ProvinceEconomy e, IReadOnlyList<int> owner, IReadOnlyList<double>? shortfall, Defines d)
    {
        int n = map.Provinces.Count;
        var devRange = d.GetDoubleList("urban.development_range");
        var densRange = d.GetDoubleList("urban.density_range");
        var indRange = d.GetDoubleList("urban.industry_range");
        var infRange = d.GetDoubleList("urban.infrastructure_range");
        var lightRange = d.GetDoubleList("urban.light_range");
        double shareMin = d.GetDouble("urban.share_min"), shareMax = d.GetDouble("urban.share_max");
        double devWeight = d.GetDouble("urban.development_weight");
        double denseCore = d.GetDouble("urban.core_density"), denseSprawl = d.GetDouble("urban.sprawl_density");
        double lightFloor = d.GetDouble("urban.light_floor"), industrialMax = d.GetDouble("urban.industrial_share_max");
        double minCity = d.GetDouble("urban.min_city_population");
        double roadAt = d.GetDouble("urban.road_threshold"), trunkAt = d.GetDouble("urban.trunk_threshold");

        var share = new double[n];
        var urban = new double[n];
        var footprint = new double[n];
        var industrial = new double[n];
        var lights = new double[n];
        var transport = new double[n];
        for (int i = 0; i < n; i++)
        {
            var p = map.Provinces[i];
            double pop = Math.Max(0, e.Population[i]);
            double area = Math.Max(1, p.AreaKm2);
            double dev = LogT((e.Infrastructure[i] + e.Industry[i] + e.HumanCapital[i]) / 3, devRange);
            double dens = LogT(pop / area, densRange);
            share[i] = shareMin + (shareMax - shareMin) * (devWeight * dev + (1 - devWeight) * dens);
            urban[i] = pop * share[i];
            transport[i] = LogT(e.Infrastructure[i], infRange);
            if (urban[i] < minCity) continue;
            // Richer cities sprawl: fewer people per built-up square kilometre. Large cities may spill
            // past a small province's outline, as real metropolitan areas do.
            double perKm2 = denseCore + (denseSprawl - denseCore) * dev;
            footprint[i] = urban[i] / perKm2;
            industrial[i] = footprint[i] * industrialMax * LogT(e.Industry[i], indRange);
            int o = i < owner.Count ? owner[i] : 0;
            double unserved = shortfall is not null && o > 0 && o < shortfall.Count ? Math.Clamp(shortfall[o], 0, 1) : 0;
            // Size sets how far the glow reaches (the footprint); brightness per person rises with
            // development, and blackouts cut it directly.
            lights[i] = LogT(urban[i], lightRange) * (lightFloor + (1 - lightFloor) * dev) * (1 - unserved);
        }

        var links = ImmutableArray.CreateBuilder<UrbanLink>();
        foreach (var p in map.Provinces)
            foreach (int q in p.Neighbors)
            {
                if (q <= p.Id) continue;
                int a = p.Id - 1, b = q - 1;
                if (urban[a] < minCity || urban[b] < minCity) continue;
                double strength = Math.Sqrt(transport[a] * transport[b]);
                if (strength >= trunkAt) links.Add(new(p.Id, q, 2));
                else if (strength >= roadAt) links.Add(new(p.Id, q, 1));
            }

        return new(ImmutableArray.Create(share), ImmutableArray.Create(urban), ImmutableArray.Create(footprint),
            ImmutableArray.Create(industrial), ImmutableArray.Create(lights), links.ToImmutable());
    }

    /// <summary>Position of v between the two values of a range on a log scale, clamped to 0..1.</summary>
    private static double LogT(double v, IReadOnlyList<double> range)
    {
        double t = (Math.Log(Math.Max(v, 1e-9)) - Math.Log(range[0])) / (Math.Log(range[1]) - Math.Log(range[0]));
        return Math.Clamp(t, 0, 1);
    }
}
