using Meridian.Sim.Map;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.EnvironmentModel;

public sealed class ClimateState
{
    public double PowerMt { get; set; }
    public double IndustryMt { get; set; }
    public double CumulativeGt { get; set; }
    public double Temperature { get; set; }
    public int Stage { get; set; }
    public int Storms { get; set; }
    public int Floods { get; set; }
    public double Displaced { get; set; }
    public double? TargetYearTemperature { get; set; }
}

/// <summary>Integrate the last settled annual rates over one month before the next harvest and budget.</summary>
public sealed class ClimateSystem : ISimSystem
{
    public string Name => "climate";

    public void Initialize(Simulation sim)
    {
        var stages = sim.Content.Defines.GetDoubleList("climate.stages");
        for (int i = 1; i < stages.Count; i++)
            if (stages[i] <= stages[i - 1]) throw new InvalidDataException("Climate stages must increase.");
        if (sim.State.Climate.Temperature == 0) sim.State.Climate.Temperature = stages[0];
        SetFactors(sim);
    }

    public static void Measure(Simulation sim)
    {
        var c = sim.State.Climate;
        double intensity = sim.Content.Defines.GetDouble("climate.industry_mt_per_bn");
        c.PowerMt = c.IndustryMt = 0;
        foreach (var n in sim.State.Nations)
        {
            if (!n.Exists) continue;
            c.PowerMt += n.Energy.Emissions;
            c.IndustryMt += n.Economy.Manufacturing * intensity;
        }
    }

    private static bool Exposed(ProvinceDef p) => p.Coastal && p.Elevation == Elevation.Lowland;

    // Derived factors are rebuilt on load, without repeating any damage or consuming randomness.
    private static void SetFactors(Simulation sim)
    {
        int stage = sim.State.Climate.Stage;
        double heat = stage * sim.Content.Defines.GetDouble("climate.heat");
        double drought = stage * sim.Content.Defines.GetDouble("climate.drought");
        double north = stage * sim.Content.Defines.GetDouble("climate.northern_yield");
        foreach (var p in sim.Map.Provinces)
        {
            var x = sim.State.Province(p.Id);
            x.HeatFactor = p.Climate is Climate.Tropical or Climate.Arid or Climate.Subtropical ? 1 - heat : 1;
            x.HarvestFactor = p.Climate switch
            {
                Climate.Arid or Climate.Subtropical => 1 - drought,
                Climate.Boreal or Climate.Polar when p.Lat > 0 => 1 + north,
                _ => 1
            };
        }
    }

    private static void Damage(ProvinceState x, double loss)
    {
        x.Infrastructure = Math.Max(1, x.Infrastructure * (1 - loss));
        x.Industry = Math.Max(1, x.Industry * (1 - loss));
    }

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var c = s.Climate;
        var d = sim.Content.Defines;
        Measure(sim);
        c.CumulativeGt += (c.PowerMt + c.IndustryMt) / 12000;
        var stages = d.GetDoubleList("climate.stages");
        c.Temperature = stages[0] + c.CumulativeGt * d.GetDouble("climate.degrees_per_gt");
        if (s.Clock.Date.Year == d.GetInt("climate.target_year") && s.Clock.Date.Month == 1)
            c.TargetYearTemperature = c.Temperature;
        int previous = c.Stage;
        while (c.Stage + 1 < stages.Count && c.Temperature >= stages[c.Stage + 1]) c.Stage++;
        if (c.Stage == 0) return;
        if (previous != c.Stage)
        {
            SetFactors(sim);
            Trade.TradeRoutes.Invalidate(sim);
            double loss = d.GetDouble("climate.coastal_loss");
            foreach (var p in sim.Map.Provinces)
                if (Exposed(p))
                    for (int i = previous; i < c.Stage; i++) Damage(s.Province(p.Id), loss);
        }

        var rng = s.Rng.Derive((ulong)s.Clock.Date.DayNumber);
        if (rng.Chance(c.Stage * d.GetDouble("climate.weather_chance")))
        {
            var hit = rng.Pick(s.Provinces);
            if (hit.Owner > 0 && !hit.Flooded)
            {
                Damage(hit, d.GetDouble("climate.weather_loss"));
                c.Storms++;
            }
        }
        if (s.Clock.Date.Month != 1 || stages[c.Stage] < d.GetDouble("climate.flood_start")) return;
        double risk = d.GetDouble("climate.flood_chance");
        foreach (var p in sim.Map.Provinces)
        {
            if (!Exposed(p)) continue;
            var x = s.Province(p.Id);
            if (x.Flooded || x.Owner == 0 || !rng.Chance(risk)) continue;
            // Preserve the capital as a refuge, including for single-province nations.
            int capital = s.Nation(x.Owner).Capital;
            if (capital <= 0 || capital == x.Id) continue;
            var refuge = s.Province(capital);
            if (refuge.Flooded || refuge.Owner != x.Owner) continue;
            c.Displaced += x.Population;
            refuge.Young += x.Young;
            refuge.Working += x.Working;
            refuge.Old += x.Old;
            x.Young = x.Working = x.Old = 0;
            x.Infrastructure = x.Industry = x.HumanCapital = 1;
            foreach (var deposit in x.Deposits) deposit.Capacity = 0;
            x.Flooded = true;
            c.Floods++;
        }
    }
}
