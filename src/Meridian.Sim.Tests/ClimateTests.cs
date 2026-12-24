using Meridian.Sim.Core;
using Meridian.Sim.Economy;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Map;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Tests;

public class ClimateTests
{
    private static Simulation Game() => Simulation.NewGame(TestContent.Load(), 161);

    private static void Warm(Simulation sim, double temperature)
    {
        var d = sim.Content.Defines;
        sim.State.Climate.CumulativeGt = (temperature - d.GetDoubleList("climate.stages")[0]) /
            d.GetDouble("climate.degrees_per_gt");
        new ClimateSystem().OnMonth(sim);
    }

    [Fact]
    public void MeterCountsPowerAndIndustryOncePerMonth()
    {
        var sim = Game();
        var s = sim.State;
        var c = s.Climate;
        var snapshot = new SnapshotBuilder(sim).Build(true, 1);
        var meter = snapshot.EnergyWorld!.Climate;
        Assert.Equal(1, meter.Temperature);
        Assert.Equal(1.5, meter.NextStage);
        Assert.True(meter.PowerMt > 0 && meter.IndustryMt > 0);
        var active = s.Nations.Where(n => n.Exists);
        double rate = active.Sum(n => n.Energy.Emissions) + active.Sum(n => n.Economy.Manufacturing) *
            sim.Content.Defines.GetDouble("climate.industry_mt_per_bn");
        new ClimateSystem().OnMonth(sim);
        Assert.Equal(rate / 12000, c.CumulativeGt, 9);
        Assert.Equal(0, c.Stage);
        Assert.Null(c.TargetYearTemperature);
        s.Clock.Date = new GameDate(2100, 1, 1);
        new ClimateSystem().OnMonth(sim);
        Assert.Equal(c.Temperature, c.TargetYearTemperature);
        Assert.Equal(1, meter.Temperature);
    }

    [Fact]
    public void WarmingChangesCropsProductivityCoastAndArcticRoutes()
    {
        var sim = Game();
        var s = sim.State;
        var coast = s.Province(sim.Map.Provinces.First(p => p.Coastal && p.Elevation == Elevation.Lowland).Id);
        coast.Infrastructure = 10;
        var routes = TradeRoutes.For(sim);
        Warm(sim, 1.9);
        Assert.Equal(0, s.Climate.Floods); // the sea takes land from two degrees
        Warm(sim, 2.51);
        Assert.Equal(3, s.Climate.Stage);
        Assert.InRange(coast.Infrastructure, 1, 9.99);
        var arid = sim.Map.Provinces.First(p => p.Climate == Climate.Arid && s.Province(p.Id).Working > 0);
        var x = s.Province(arid.Id);
        Assert.True(x.HarvestFactor < 1 && x.HeatFactor < 1);
        Assert.True(s.Province(sim.Map.Provinces.First(p => p.Lat > 0 && p.Climate == Climate.Boreal).Id).HarvestFactor > 1);
        Assert.Contains(routes.Cost.Zip(TradeRoutes.For(sim).Cost), pair => pair.First > pair.Second);
    }

    [Fact]
    public void FloodingPreservesCohortsAndBlocksReinvestment()
    {
        var sim = Game();
        var s = sim.State;
        var before = s.Provinces.Sum(x => x.Population);
        for (int year = 2150; year < 2170 && s.Climate.Floods == 0; year++)
        {
            s.Clock.Date = new GameDate(year, 1, 1);
            Warm(sim, 4.1);
        }
        Assert.Equal(5, s.Climate.Stage);
        Assert.True(s.Climate.Floods > 0 && s.Climate.Displaced > 0);
        Assert.InRange(Math.Abs(before - s.Provinces.Sum(x => x.Population)), 0, 0.001);
        foreach (var x in s.Provinces.Where(x => x.Flooded))
        {
            Assert.True(sim.Map.Province(x.Id).Coastal);
            Assert.Equal(Elevation.Lowland, sim.Map.Province(x.Id).Elevation);
            Assert.Equal(0, x.Population);
            Assert.NotEqual(s.Nation(x.Owner).Capital, x.Id);
            Assert.Contains("Flooded", new InvestCommand { Nation = x.Owner, Province = x.Id }.Validate(sim));
        }
    }

    [Fact]
    public void WeatherAndDamageResumeWithoutReplayingStageTransitions()
    {
        var sim = Game();
        Warm(sim, 4.1);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        Assert.Equal(sim.State.Provinces.Select(p => p.HeatFactor), resumed.State.Provinces.Select(p => p.HeatFactor));
        var climate = new ClimateSystem();
        for (int month = 1; month <= 12; month++)
        {
            sim.State.Clock.Date = resumed.State.Clock.Date = new GameDate(2151, month, 1);
            climate.OnMonth(sim);
            climate.OnMonth(resumed);
        }
        Assert.True(resumed.State.Climate.Storms > 0);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }
}
