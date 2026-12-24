using Meridian.Sim.Map;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.EnvironmentModel;

public sealed class ClimateState
{
    public double RemovedMt { get; set; }
    public double Cooling { get; set; }
    public int Incidents { get; set; }
    public int PeakStage { get; set; }
    public int? FloodsAtTarget { get; set; }
    public bool NoSolutions { get; set; }
    public double PowerMt { get; set; }
    public double IndustryMt { get; set; }
    public double CumulativeGt { get; set; }
    public double Temperature { get; set; }
    public int Stage { get; set; }
    /// <summary>The day the climate last passed into another stage (0 = never).</summary>
    public int StageDay { get; set; }
    public int Storms { get; set; }
    public int Floods { get; set; }
    public double Displaced { get; set; }
    /// <summary>Drowned provinces the climate restoration has given back.</summary>
    public int Recovered { get; set; }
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
        var p = ResponseParams.For(sim);
        c.PowerMt = c.IndustryMt = c.RemovedMt = 0;
        foreach (var n in sim.State.Nations)
        {
            if (!n.Exists) continue;
            var a = n.Climate;
            var e = n.Economy;
            bool funded = e.DefaultMonthsLeft == 0 && e.Gdp > 0;
            double factor = funded && a.Tax ? 1 - p.TaxReduction : 1;
            double power = ClimateResponse.PowerMt(sim, n, factor);
            double industry = e.Manufacturing * intensity * factor;
            double removed = funded && a.Capture ? e.Gdp * p.CaptureMtPerBn : 0;
            c.PowerMt += power;
            c.IndustryMt += industry;
            c.RemovedMt += removed;
            a.Intensity = e.Gdp > 0 ? (power + industry - removed) / e.Gdp : 0;
            a.OpinionLoss = sim.State.Clock.Date.Year >= p.AccordYear && (!a.Member || a.Intensity > a.Target) ? p.Opinion : 0;
        }
    }


    // Derived factors are rebuilt on load, without repeating any damage or consuming randomness.
    private static void SetFactors(Simulation sim)
    {
        int stage = sim.State.Climate.Stage;
        double heat = stage * sim.Content.Defines.GetDouble("climate.heat");
        double drought = stage * sim.Content.Defines.GetDouble("climate.drought");
        double desert = sim.Content.Defines.GetDouble("climate.desert_loss");
        double green = sim.Content.Defines.GetDouble("climate.forest_yield");
        double north = stage * sim.Content.Defines.GetDouble("climate.northern_yield");
        var rules = ResponseParams.For(sim);
        foreach (var p in sim.Map.Provinces)
        {
            var x = sim.State.Province(p.Id);
            x.HeatFactor = p.Climate is Climate.Tropical or Climate.Arid or Climate.Subtropical ? 1 - heat : 1;
            var projects = x.Owner > 0 ? sim.State.Nation(x.Owner).Climate.Completed : null;
            double loss = drought;
            if (projects?.Contains(Response.Desalination) == true) loss *= 1 - rules.Desalination;
            if (projects?.Contains(Response.DroughtFarming) == true) loss *= 1 - rules.CropProtection;
            x.HarvestFactor = p.Climate switch
            {
                Climate.Arid or Climate.Subtropical => 1 - loss,
                Climate.Boreal or Climate.Polar when p.Lat > 0 => 1 + north,
                _ => 1
            };
            if (x.Weather.Cover == Terrain.Desert) x.HarvestFactor *= 1 - desert;
            else if (x.Weather.Cover == Terrain.Forest ||
                (x.Weather.Cover == Terrain.Plains && p.Terrain is Terrain.Tundra or Terrain.Desert))
                x.HarvestFactor *= 1 + green;
        }
    }

    internal static void Damage(ProvinceState x, double loss)
    {
        x.Infrastructure = Math.Max(1, x.Infrastructure * (1 - loss));
        x.Industry = Math.Max(1, x.Industry * (1 - loss));
    }

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var c = s.Climate;
        var d = sim.Content.Defines;
        ClimateResponse.Fund(sim);
        Measure(sim);
        c.CumulativeGt = Math.Max(0, c.CumulativeGt + (c.PowerMt + c.IndustryMt - c.RemovedMt) / 12000);
        var stages = d.GetDoubleList("climate.stages");
        c.Temperature = stages[0] + Math.Max(0, c.CumulativeGt * d.GetDouble("climate.degrees_per_gt") - c.Cooling);
        if (s.Clock.Date.Year == d.GetInt("climate.target_year") && s.Clock.Date.Month == 1)
            c.TargetYearTemperature = c.Temperature;
        int previous = c.Stage;
        c.Stage = 0;
        while (c.Stage + 1 < stages.Count && c.Temperature >= stages[c.Stage + 1]) c.Stage++;
        if (previous != c.Stage) { Trade.TradeRoutes.Invalidate(sim); c.StageDay = s.Clock.Date.DayNumber; }
        CoastalChanges(sim, stages);
        Restore(sim);
        Thaw(sim);
        WeatherEffects.Settle(sim);
        SetFactors(sim);
    }

    /// <summary>A finished climate restoration cools the planet a little every month and, once a year, gives back the coast it took first.</summary>
    private static void Restore(Simulation sim)
    {
        var s = sim.State;
        if (!s.Tech.Flags.Contains("restoration")) return;
        var d = sim.Content.Defines;
        s.Climate.Cooling += d.GetDouble("climate.restoration_cooling") / 12;
        if (s.Clock.Date.Month != 1) return;
        int count = d.GetInt("climate.restoration_provinces");
        foreach (var x in s.Provinces)
        {
            if (count == 0) break;
            if (!x.Flooded || x.Owner == 0) continue;
            x.Flooded = false;
            s.Climate.Recovered++;
            var capital = s.Province(s.Nation(x.Owner).Capital);
            if (capital.Owner == x.Owner) ClimateResponse.Transfer(capital, x, 0.02);
            Cabinet.CabinetSystem.Log(sim, x.Owner, "Climate", $"The sea gives back {sim.Map.Province(x.Id).Name}", "Our people can return and rebuild.", x.Id);
            count--;
        }
    }

    /// <summary>The far north opens as it warms: ports, mines and towns grow where ice was.</summary>
    private static void Thaw(Simulation sim)
    {
        var s = sim.State;
        if (s.Climate.Stage == 0) return;
        double k = 1 + s.Climate.Stage * sim.Content.Defines.GetDouble("climate.thaw_growth") / 12;
        foreach (var p in sim.Map.Provinces)
        {
            if (p.Climate is not (Climate.Boreal or Climate.Polar) || p.Lat < 0) continue;
            var x = s.Province(p.Id);
            if (x.Owner == 0 || x.Flooded) continue;
            x.Infrastructure = Math.Min(100, x.Infrastructure * k);
            x.Industry = Math.Min(100, x.Industry * k);
        }
    }

    private static void CoastalChanges(Simulation sim, IReadOnlyList<double> stages)
    {
        var s = sim.State;
        var c = s.Climate;
        var d = sim.Content.Defines;
        var rules = ResponseParams.For(sim);
        if (s.Clock.Date.Year == rules.FloodYear && s.Clock.Date.Month == 1) c.FloodsAtTarget = c.Floods;
        if (c.Stage == 0) return;
        double Exposure(ProvinceState x) => x.Owner > 0 && s.Nation(x.Owner).Climate.Completed.Contains(Response.SeaWalls)
            ? 1 - rules.WallProtection : 1;
        // Cooling and subsequent rebound must not repeat a coastal loss.
        if (c.Stage > c.PeakStage)
        {
            double loss = d.GetDouble("climate.coastal_loss");
            foreach (var p in sim.Map.Provinces)
            {
                if (!ClimateResponse.Coastal(p)) continue;
                var x = s.Province(p.Id);
                for (int i = c.PeakStage; i < c.Stage; i++) Damage(x, loss * Exposure(x));
            }
            c.PeakStage = c.Stage;
        }

        var rng = s.Rng.Derive((ulong)s.Clock.Date.DayNumber);
        if (s.Clock.Date.Month != 1 || stages[c.Stage] < d.GetDouble("climate.flood_start")) return;
        double risk = d.GetDouble("climate.flood_chance") * (1 + c.Temperature - d.GetDouble("climate.flood_start"));
        foreach (var p in sim.Map.Provinces)
        {
            if (!ClimateResponse.Coastal(p)) continue;
            var x = s.Province(p.Id);
            if (x.Flooded || x.Owner == 0 || !rng.Chance(risk * Exposure(x))) continue;
            // Preserve the capital as a refuge, including for single-province nations.
            int capital = s.Nation(x.Owner).Capital;
            if (capital <= 0 || capital == x.Id) continue;
            var refuge = s.Province(capital);
            if (refuge.Flooded || refuge.Owner != x.Owner) continue;
            c.Displaced += x.Population;
            s.Nation(x.Owner).Crises.FloodDisplaced += x.Population;
            ClimateResponse.Transfer(x, refuge, 1);
            x.Infrastructure = x.Industry = x.HumanCapital = 1;
            foreach (var deposit in x.Deposits) deposit.Capacity = 0;
            x.Flooded = true;
            c.Floods++;
            if (s.Clock.Date.Year == rules.FloodYear) c.FloodsAtTarget = c.Floods;
        }
    }
}
