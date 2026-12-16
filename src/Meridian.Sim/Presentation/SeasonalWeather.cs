using Meridian.Sim.Core;
using Meridian.Sim.Map;

namespace Meridian.Sim.Presentation;

/// <summary>Illustrative local weather. No mutable history or simulation RNG is needed.</summary>
public readonly record struct LocalWeather(double Celsius, double SnowCover, double Wetness, double Autumn)
{
    public string Condition => Wetness switch
    {
        >= 0.78 => Celsius <= 0 ? "Heavy snow" : "Storms",
        >= 0.42 => Celsius <= 0 ? "Snow" : "Rain",
        >= 0.22 => "Cloudy",
        _ => Celsius >= 34 ? "Hot and dry" : Celsius <= -8 ? "Hard frost" : "Clear"
    };
    public string Description => $"{Condition}  ·  {Celsius:0} °C" +
        (SnowCover >= 0.1 ? $"  ·  Snow cover {SnowCover:P0}" : "");
}

public readonly struct SeasonalWeather
{
    private readonly double _day, _phase, _warming;

    public SeasonalWeather(GameDate date, double warming)
    {
        int year = date.Year;
        _day = date.DayNumber;
        _phase = Math.Tau * (_day - new GameDate(year, 1, 1).DayNumber - 19)
            / (GameDate.IsLeapYear(year) ? 366 : 365);
        _warming = warming - 1; // The atlas baseline is 1999, about 1 °C above preindustrial.
    }

    public LocalWeather At(ProvinceDef p)
    {
        double lat = Math.Abs(p.Lat);
        double phase = p.Lat < 0 ? _phase + Math.PI : _phase;
        double summer = -Math.Cos(phase);
        double altitude = p.Elevation switch { Elevation.Highland => 7, Elevation.Upland => 3, _ => 0 };
        if (p.Terrain == Terrain.Mountains) altitude += 4;
        double mean = 28 - 0.0065 * lat * lat - altitude + _warming;
        if (p.Climate == Climate.Arid) mean += 3;
        if (p.Terrain == Terrain.Urban) mean += 1;
        double swing = Math.Min(20, lat * 0.32) * (p.Coastal ? 0.72 : 1);
        // Longitude-periodic travelling fronts cross the date line without a seam.
        double x = p.Lon * Math.PI / 180;
        double front = Math.Sin(9 * x + p.Lat * 0.15 - _day * 0.54)
            + 0.65 * Math.Cos(17 * x - p.Lat * 0.27 - _day * 0.87);
        double normal = mean + swing * summer;
        double temp = normal + 2.6 * Math.Sin(5 * x + p.Lat * 0.12 - _day * 0.29) - front;
        double moisture = p.Climate switch
        {
            Climate.Arid => -0.45,
            Climate.Tropical => 0.38 + 0.23 * summer,
            Climate.Subtropical => 0.15 + 0.15 * summer,
            _ => 0.15
        };
        if (p.Terrain == Terrain.Desert) moisture -= 0.3;
        if (p.Terrain is Terrain.Forest or Terrain.Jungle or Terrain.Marsh) moisture += 0.12;
        double wet = Math.Clamp(moisture + 0.47 * front, 0, 1);
        double snow = Math.Clamp((3 - 0.65 * normal - 0.35 * temp) / 10, 0, 1);
        if (p.Climate == Climate.Arid) snow *= 0.4;
        double autumn = Math.Clamp((-Math.Sin(phase) - 0.55) / 0.45, 0, 1) * Math.Clamp((lat - 20) / 20, 0, 1);
        return new(temp, snow, wet, autumn);
    }
}
