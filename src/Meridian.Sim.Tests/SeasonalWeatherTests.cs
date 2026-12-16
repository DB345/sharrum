using Meridian.Sim.Core;
using Meridian.Sim.Map;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Tests;

public class SeasonalWeatherTests
{
    [Theory]
    [InlineData(55, 1, 7)]
    [InlineData(-55, 7, 1)]
    public void SeasonsReverseAcrossTheEquator(double latitude, int cold, int hot)
    {
        var p = new ProvinceDef { Lat = latitude, Climate = Climate.Temperate };
        var winter = new SeasonalWeather(new GameDate(2000, cold, 19), 1).At(p);
        var summer = new SeasonalWeather(new GameDate(2000, hot, 19), 1).At(p);
        Assert.True(winter.Celsius < 0 && summer.Celsius > 0);
        Assert.True(winter.SnowCover > 0.5);
        Assert.Equal(0, summer.SnowCover);
    }

    [Fact]
    public void ElevationAndWarmingUseTheSameLocalFront()
    {
        var date = new GameDate(2000, 2, 29);
        var mountain = new ProvinceDef { Lat = 43, Terrain = Terrain.Mountains, Elevation = Elevation.Highland };
        var weather = new SeasonalWeather(date, 1);
        var high = weather.At(mountain);
        Assert.True(high.Celsius < weather.At(new ProvinceDef { Lat = 43 }).Celsius);
        var warmer = new SeasonalWeather(date, 3).At(mountain);
        Assert.Equal(high.Celsius + 2, warmer.Celsius, 8);
        Assert.True(warmer.SnowCover <= high.SnowCover);
        Assert.Equal(high, new SeasonalWeather(GameDate.Parse("2000-02-29"), 1).At(mountain));
    }

    [Fact]
    public void FrontsChangeAcrossDaysAndWrapAtDateLine()
    {
        var p = new ProvinceDef { Lat = 7, Lon = 180, Climate = Climate.Tropical };
        var other = new ProvinceDef { Lat = 7, Lon = -180, Climate = Climate.Tropical };
        var start = new GameDate(1999, 12, 20);
        var days = Enumerable.Range(0, 90).Select(i => new SeasonalWeather(start.AddDays(i), 1)).ToArray();
        Assert.Contains(days, d => d.At(p).Condition is "Rain" or "Storms");
        Assert.Contains(days, d => d.At(p).Condition == "Clear");
        foreach (var day in days)
        {
            var reading = day.At(p);
            Assert.Equal(reading.Celsius, day.At(other).Celsius, 6);
            Assert.InRange(reading.Wetness, 0, 1);
            Assert.Equal(0, reading.SnowCover);
        }
    }
}
