using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Map;
using Meridian.Sim.Persistence;
using Meridian.Sim.Politics;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class ClimateResponseTests
{
    private static (Simulation Sim, NationState Nation) Setup()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 162);
        int id = sim.Map.Countries.Single(x => x.RealRef == "USA").Id;
        sim.State.PlayerNation = id;
        return (sim, sim.State.Nation(id));
    }

    private static ClimateCommand Order(Simulation sim, Response r, bool enable = true) =>
        new() { Nation = sim.State.PlayerNation, Action = r, Enable = enable };

    private static void Apply(Simulation sim, Response r, bool enable = true)
    {
        var cmd = Order(sim, r, enable);
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        Assert.NotNull(cmd.Validate(sim));
    }

    private static void Teach(Simulation sim, NationState n, string id) =>
        TechModel.Learn(sim, n.Id, TechCatalog.For(sim.Content).IndexOf(id), TechSource.Research);

    [Fact]
    public void SigningLocksTargetAndTaxTradesBudgetForCompliance()
    {
        var (sim, n) = Setup();
        var s = sim.State;
        Assert.NotNull(Order(sim, Response.Accord).Validate(sim));
        s.Clock.Date = new GameDate(2030, 1, 1);
        var other = s.Nations.First(x => x.Exists && x.Id != n.Id);
        other.Climate.Member = true;
        Apply(sim, Response.Accord);
        double? target = n.Climate.Target;
        var climate = new ClimateSystem();
        climate.OnMonth(sim);
        Assert.True(n.Climate.OpinionLoss > 0);
        var missed = DiplomacyModel.Opinion(sim, other.Id, n.Id);
        Apply(sim, Response.CarbonTax);
        climate.OnMonth(sim);
        Assert.True(n.Economy.SpendClimate > 0 && n.Climate.Intensity <= target);
        Assert.True(DiplomacyModel.Opinion(sim, other.Id, n.Id) > missed);
        Apply(sim, Response.Accord, false);
        Apply(sim, Response.Accord);
        Assert.Equal(target, n.Climate.Target);
        Assert.True(new SnapshotBuilder(sim).Build(true, 1).ClimateResponse!.Member);
    }

    [Fact]
    public void LobbyingAndPersonalityChangeAiPolicy()
    {
        var (sim, n) = Setup();
        sim.State.PlayerNation = 0;
        sim.State.Clock.Date = new GameDate(2030, n.Id % 12 + 1, 1);
        var climate = new ClimateSystem();
        n.Politics.Leader.Traits.Clear();
        n.Energy.Green = 0.5;
        n.Politics.Lobby["green"] = -0.4;
        PoliticsSystem.ApplyEffects(sim, n);
        climate.OnMonth(sim);
        Assert.False(n.Climate.Member);
        n.Politics.Lobby["green"] = 0.4;
        PoliticsSystem.ApplyEffects(sim, n);
        climate.OnMonth(sim);
        Assert.True(n.Climate.Member && n.Climate.Tax);
        n.Energy.Green = 0;
        climate.OnMonth(sim);
        Assert.False(n.Climate.Member || n.Climate.Tax);
        Assert.True(n.Climate.OpinionLoss > 0);
    }

    [Fact]
    public void ProjectsPauseDuringDefaultAndPreserveProgressOnLoad()
    {
        var (sim, n) = Setup();
        var pulse = new ClimateSystem();
        Apply(sim, Response.SeaWalls);
        Assert.NotNull(Order(sim, Response.Relocation).Validate(sim));
        n.Economy.DefaultMonthsLeft = 1;
        pulse.OnMonth(sim);
        Assert.Equal(0, n.Climate.Months);
        Assert.Equal(0, n.Economy.SpendClimate);
        n.Economy.DefaultMonthsLeft = 0;
        pulse.OnMonth(sim);
        Assert.Equal(1, n.Climate.Months);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        int duration = sim.Content.Defines.GetInt("response.project_months");
        for (int i = 1; i < duration; i++) pulse.OnMonth(sim);
        Assert.True(n.Climate.Active(Response.SeaWalls));
        var coast = sim.Map.Provinces.First(p => p.Coastal && p.Elevation == Elevation.Lowland && sim.State.Province(p.Id).Owner == n.Id);
        var x = sim.State.Province(coast.Id);
        x.Infrastructure = 10;
        sim.State.Climate.CumulativeGt = 1200;
        pulse.OnMonth(sim);
        Assert.True(x.Infrastructure > 10 * (1 - sim.Content.Defines.GetDouble("climate.coastal_loss")));
    }

    [Fact]
    public void WaterProjectsReduceCropLossAndRelocationConservesPopulation()
    {
        var (sim, n) = Setup();
        var s = sim.State;
        var pulse = new ClimateSystem();
        s.Climate.CumulativeGt = 1200;
        pulse.OnMonth(sim);
        var arid = s.Province(sim.Map.Provinces.First(p => p.Climate == Climate.Arid && s.Province(p.Id).Owner == n.Id).Id);
        double harvest = arid.HarvestFactor;
        foreach (var r in new[] { Response.Desalination, Response.DroughtFarming, Response.Relocation })
        {
            double before = s.Provinces.Sum(x => x.Population);
            Apply(sim, r);
            n.Climate.Months = sim.Content.Defines.GetInt("response.project_months") - 1;
            pulse.OnMonth(sim);
            Assert.InRange(Math.Abs(before - s.Provinces.Sum(x => x.Population)), 0, 0.001);
            if (r != Response.Relocation) Assert.True(arid.HarvestFactor > harvest);
            harvest = arid.HarvestFactor;
        }
        Assert.True(n.Climate.Relocated > 0);
    }

    [Fact]
    public void FusionCaptureAndShadingHaveSeparateEffects()
    {
        var (sim, n) = Setup();
        var s = sim.State;
        Assert.NotNull(Order(sim, Response.Capture).Validate(sim));
        double original = s.Climate.PowerMt;
        Teach(sim, n, "e_commercial_fusion");
        ClimateSystem.Measure(sim);
        Assert.Equal(original - n.Energy.Emissions, s.Climate.PowerMt, 6);
        Teach(sim, n, "e_carbon_capture");
        Apply(sim, Response.Capture);
        Apply(sim, Response.Shading);
        s.Climate.CumulativeGt = 1100;
        var pulse = new ClimateSystem();
        for (int year = 1999; year < 2100 && s.Climate.Incidents == 0; year++)
        {
            s.Clock.Date = new GameDate(year, 1, 1);
            pulse.OnMonth(sim);
        }
        Assert.True(s.Climate.RemovedMt > 0 && s.Climate.Cooling > 0);
        Assert.Contains(s.Diplomacy.Modifiers, m => m.Kind == "climate_incident" && m.To == n.Id);
        s.Tech.Flags.Add("geoengineering");
        pulse.OnMonth(sim);
        Assert.False(n.Climate.Shading);
        Assert.True(s.Climate.Cooling > 0);
        Assert.NotNull(Order(sim, Response.Shading).Validate(sim));
    }

    [Fact]
    public void NoSolutionsScenarioBlocksBothResearchPaths()
    {
        var (sim, n) = Setup();
        var catalog = TechCatalog.For(sim.Content);
        foreach (string id in new[] { "e_carbon_capture", "e_fusion_research", "e_commercial_fusion" })
        {
            var tech = catalog.Techs[catalog.IndexOf(id)];
            foreach (int prereq in tech.Requires) n.Tech.Known[prereq] = true;
            n.Tech.NoClimateSolutions = false;
            Assert.True(TechModel.Available(tech, n.Tech));
            n.Tech.NoClimateSolutions = true;
            Assert.False(TechModel.Available(tech, n.Tech));
        }
    }

    [Fact]
    public void CoolingAndReboundDoNotRepeatCoastalDamage()
    {
        var (sim, n) = Setup();
        var s = sim.State;
        var pulse = new ClimateSystem();
        var coast = sim.Map.Provinces.First(p => p.Coastal && p.Elevation == Elevation.Lowland);
        var x = s.Province(coast.Id);
        x.Infrastructure = 10;
        // Just above the first stage (1.5 degrees), within reach of shading.
        s.Climate.CumulativeGt = 0.54 / sim.Content.Defines.GetDouble("climate.degrees_per_gt");
        pulse.OnMonth(sim);
        double damaged = x.Infrastructure;
        Assert.Equal(1, s.Climate.Stage);
        Teach(sim, n, "e_carbon_capture");
        Apply(sim, Response.Shading);
        pulse.OnMonth(sim);
        Assert.Equal(0, s.Climate.Stage);
        Apply(sim, Response.Shading, false);
        pulse.OnMonth(sim);
        Assert.Equal(1, s.Climate.Stage);
        Assert.Equal(damaged, x.Infrastructure);
    }
}
