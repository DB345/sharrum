using Meridian.Sim.Core;
using Meridian.Sim.Map;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.EnvironmentModel;

public enum WeatherEvent { None, FlashFlood, Storm, Hurricane }

/// <summary>Persist the last settled month so loading never replays a landfall.</summary>
public sealed class WeatherImpact
{
    public int DryMonths { get; set; }
    public int CoverTrend { get; set; }
    public Terrain? Cover { get; set; }
    public double CropLoss { get; set; }
    public WeatherEvent Event { get; set; }
    public double Damage { get; set; }
}

internal static class WeatherEffects
{
    public static void Settle(Simulation sim)
    {
        var s = sim.State;
        var d = sim.Content.Defines;
        double D(string key) => d.GetDouble("climate." + key);
        var date = s.Clock.Date;
        double cycloneTemp = D("cyclone_temp"), stormWetness = D("storm_wetness");
        var rng = new Rng(s.Seed).Derive((ulong)date.DayNumber);
        var response = ResponseParams.For(sim);
        double warming = s.Climate.Temperature - d.GetDoubleList("climate.stages")[0];
        var samples = new SeasonalWeather[4];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = new SeasonalWeather(date.AddDays(-1 - 7 * i), s.Climate.Temperature);

        // Pick a regional centre in stable map order. Tropical landfalls require a
        // warm coastal province during its hemisphere's cyclone season.
        ProvinceDef? center = null;
        bool hurricane = false;
        if (rng.Chance(D("storm_base") + s.Climate.Stage * D("weather_chance")))
        {
            hurricane = rng.Chance(D("hurricane_share"));
            double low = D("hurricane_min_lat"), high = D("hurricane_max_lat");
            int candidates = 0;
            foreach (var p in sim.Map.Provinces)
            {
                var x = s.Province(p.Id);
                if (x.Owner == 0 || x.Flooded || p.Neighbors.Count == 0) continue;
                bool northernSeason = date.Month is >= 6 and <= 11;
                if (hurricane && (!p.Coastal || Math.Abs(p.Lat) < low || Math.Abs(p.Lat) > high ||
                    (p.Lat > 0) != northernSeason)) continue;
                var current = samples[0].At(p);
                if (hurricane ? current.Celsius < cycloneTemp : current.Wetness < stormWetness) continue;
                if (rng.NextInt(++candidates) == 0) center = p;
            }
            if (center != null) s.Climate.Storms++;
        }

        var people = new double[s.Nations.Count + 1];
        var heating = new double[people.Length];
        double cold = D("heating_threshold"), rate = D("heating_rate"), cap = D("heating_cap");
        double flash = D("flash_wetness"), chance = D("flash_chance"), floodLoss = D("flash_loss");
        double heat = D("dry_heat"), dry = D("dry_wetness"), loss = D("dry_loss");
        double stormLoss = D("weather_loss"), edge = D("storm_edge"), shift = D("cover_warming");
        int months = d.GetInt("climate.cover_months"), drought = d.GetInt("climate.dry_months");
        // Freeze last month's frontier so new deserts cannot spread again in ID order.
        var deserts = new bool[s.Provinces.Count + 1];
        if (warming >= shift)
            foreach (var p in sim.Map.Provinces)
                deserts[p.Id] = (s.Province(p.Id).Weather.Cover ?? p.Terrain) == Terrain.Desert;
        double evaporation = warming * D("edge_evaporation");
        foreach (var p in sim.Map.Provinces)
        {
            var x = s.Province(p.Id);
            var w = x.Weather;
            w.Event = WeatherEvent.None;
            w.Damage = w.CropLoss = 0;
            if (x.Owner == 0 || x.Flooded) continue;
            var policy = s.Nation(x.Owner).Climate;
            double wet = 0, temp = 0, load = 0;
            foreach (var sample in samples)
            {
                var day = sample.At(p);
                temp += day.Celsius;
                wet += day.Wetness;
                load += Math.Clamp((cold - day.Celsius) * rate, 0, cap);
            }
            temp /= samples.Length;
            wet /= samples.Length;
            people[x.Owner] += x.Population;
            heating[x.Owner] += load / samples.Length * x.Population;

            // One damage calculation per province. A storm supersedes a local flash flood.
            bool core = center?.Id == p.Id;
            if (center != null && (core || center.Neighbors.Contains(p.Id)))
            {
                w.Event = hurricane ? WeatherEvent.Hurricane : WeatherEvent.Storm;
                w.Damage = stormLoss * (core ? 1 : edge) * (hurricane ? 1 : edge);
                wet = 1;
            }
            else if (p.Elevation == Elevation.Lowland && temp > 0 && wet >= flash && rng.Chance(chance))
            {
                w.Event = WeatherEvent.FlashFlood;
                w.Damage = floodLoss;
            }
            if (w.Damage > 0)
            {
                if (p.Coastal && policy.Active(Response.SeaWalls)) w.Damage *= 1 - response.WallProtection;
                double before = x.Infrastructure;
                x.Infrastructure = Math.Max(1, before * (1 - w.Damage));
                w.Damage = before > 1 ? 1 - x.Infrastructure / before : 0;
            }

            bool parched = temp >= heat && wet < dry;
            w.DryMonths = parched ? w.DryMonths + 1 : 0;
            if (w.DryMonths >= drought)
            {
                w.CropLoss = loss;
                if (policy.Active(Response.DroughtFarming)) w.CropLoss *= 1 - response.CropProtection;
                if (policy.Active(Response.Desalination)) w.CropLoss *= 1 - response.Desalination;
            }

            // Climate stress accumulates slowly. Recovery reverses the trend before
            // vegetation returns. Only the land-cover overlay changes, never map topology.
            if (p.Terrain is Terrain.Urban or Terrain.Mountains or Terrain.Marsh) continue;
            bool drying = parched;
            if (warming >= shift && temp >= heat && wet < dry + evaporation)
                foreach (int id in p.Neighbors)
                    if (deserts[id]) { drying = true; break; }
            bool greening = temp > 0 && wet > dry && (p.Climate == Climate.Boreal || p.Terrain == Terrain.Tundra);
            int change = warming < shift ? -Math.Sign(w.CoverTrend)
                : drying ? -1 : greening || wet >= flash ? 1 : 0;
            w.CoverTrend = Math.Clamp(w.CoverTrend + change, -months, months);
            if (w.CoverTrend == 0) w.Cover = null;
            if (w.CoverTrend == -months && p.Terrain != Terrain.Desert)
                w.Cover = p.Terrain is Terrain.Forest or Terrain.Jungle ? Terrain.Plains : Terrain.Desert;
            if (w.CoverTrend == months && p.Terrain is Terrain.Tundra or Terrain.Desert or Terrain.Plains)
                w.Cover = p.Terrain == Terrain.Plains ? Terrain.Forest : Terrain.Plains;
        }
        foreach (var n in s.Nations)
            n.Energy.WinterDemand = people[n.Id] > 0 ? heating[n.Id] / people[n.Id] : 0;
    }
}
