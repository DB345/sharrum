using Meridian.Sim.Core;
using Meridian.Sim.Energy;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Map;
using Meridian.Sim.Persistence;

namespace Meridian.Sim.Tests;

public class WeatherEffectsTests
{
    [Fact]
    public void MonthlyWeatherChangesDemandAndHarvestWithoutStackingWaterLoss()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 71);
        var climate = new ClimateSystem();
        var s = sim.State;
        s.Clock.Date = new GameDate(1999, 2, 1);
        climate.OnMonth(sim);
        var n = s.Nations.MaxBy(n => n.Energy.WinterDemand)!;
        double cold = n.Energy.WinterDemand;
        Assert.InRange(cold, 0.001, sim.Content.Defines.GetDouble("climate.heating_cap"));
        var p = EnergyParams.For(sim.Content);
        double heated = EnergyModel.Demand(p, n, 0).Twh;
        n.Energy.WinterDemand = 0;
        Assert.Equal(heated, EnergyModel.Demand(p, n, 0).Twh * (1 + cold), 8);
        Assert.True(heated > 0);
        for (int month = 3; month <= 8; month++)
        {
            s.Clock.Date = new GameDate(1999, month, 1);
            climate.OnMonth(sim);
        }
        var dry = s.Provinces.First(x => x.Weather.CropLoss > 0);
        Assert.True(dry.Harvest(0) < dry.HarvestFactor);
        Assert.Equal(dry.Harvest(0), dry.Harvest(dry.Weather.CropLoss));
        Assert.True(n.Energy.WinterDemand < cold);
    }

    [Fact]
    public void RegionalLandfallsAndFloodsDamageInfrastructureAndResume()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 42);
        var s = sim.State;
        var climate = new ClimateSystem();
        foreach (var x in s.Provinces) x.Infrastructure = 10;
        bool hurricane = false, flood = false, storm = false;
        for (int i = 0; i < 48 && !(hurricane && flood && storm); i++)
        {
            s.Clock.Date = new GameDate(2000 + i / 12, 1 + i % 12, 1);
            var before = s.Provinces.Select(x => x.Infrastructure).ToArray();
            climate.OnMonth(sim);
            foreach (var x in s.Provinces.Where(x => x.Weather.Event != WeatherEvent.None))
            {
                Assert.True(x.Infrastructure < before[x.Id - 1]);
                Assert.Equal(x.Infrastructure, before[x.Id - 1] * (1 - x.Weather.Damage), 8);
                Assert.False(x.Flooded);
                if (x.Weather.Event == WeatherEvent.FlashFlood) flood = true;
                else
                {
                    if (x.Weather.Event == WeatherEvent.Hurricane) hurricane = true;
                    else storm = true;
                    Assert.Contains(sim.Map.Province(x.Id).Neighbors, id => s.Province(id).Weather.Event == x.Weather.Event);
                }
            }
        }
        Assert.True(hurricane && flood && storm);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(s, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, sim.Content);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        s.Clock.Date = resumed.State.Clock.Date = new GameDate(2005, 1, 1);
        climate.OnMonth(sim);
        climate.OnMonth(resumed);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

    [Fact]
    public void SustainedWarmingMovesBothVegetationBoundaries()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 19);
        var climate = new ClimateSystem();
        var s = sim.State;
        s.Climate.CumulativeGt = 4000;
        for (int i = 0; i < 120; i++)
        {
            s.Clock.Date = new GameDate(2090 + i / 12, 1 + i % 12, 1);
            climate.OnMonth(sim);
        }
        Assert.Contains(s.Provinces, x => x.Weather.Cover == Terrain.Desert && x.HarvestFactor < 1);
        Assert.Contains(s.Provinces, x => x.Weather.Cover == Terrain.Forest);
        var risks = ClimateRisk.Build(sim);
        Assert.All(s.Provinces, x => Assert.Equal(x.Weather.Cover, risks[x.Id - 1].Cover));
    }
}
