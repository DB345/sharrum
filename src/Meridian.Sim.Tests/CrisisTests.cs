using Meridian.Sim.Core;
using Meridian.Sim.Corporations;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class CrisisTests
{
    private static (Simulation Sim, NationState Home) Game()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 163);
        var s = sim.State;
        s.Clock.Date = new GameDate(2000, 2, 1);
        s.PlayerNation = sim.Map.Countries.Single(x => x.RealRef == "USA").Id;
        return (sim, s.Nation(s.PlayerNation));
    }

    [Fact]
    public void PandemicRespondsToCareBiotechAndWorldProjectAndPharmaDemandExpires()
    {
        var (sim, n) = Game();
        var pulse = new CrisisSystem();
        var e = n.Economy;
        var cat = CorporationCatalog.For(sim.Content);
        int sector = cat.Sectors.Single(x => x.Id == "pharma").Index;
        double normal = Corp.Market(cat, sim.State, n.Id, sector);
        n.Crises.Begin(Emergency.Pandemic, 5);
        e.Social = 0;
        pulse.OnMonth(sim);
        Assert.True(Corp.Market(cat, sim.State, n.Id, sector) > normal);
        double loss = e.CrisisLoss;
        e.Social = e.SocialRequired;
        pulse.OnMonth(sim);
        Assert.InRange(e.CrisisLoss, double.Epsilon, loss - 1e-9);
        loss = e.CrisisLoss;
        foreach (int i in TechCatalog.For(sim.Content).Branches.Single(x => x.Id == "biotech").Techs)
            n.Tech.Known[i] = true;
        pulse.OnMonth(sim);
        Assert.True(e.CrisisLoss < loss);
        loss = e.CrisisLoss;
        sim.State.Tech.Flags.Add("vaccine_platform");
        pulse.OnMonth(sim);
        Assert.True(e.CrisisLoss < loss);
        pulse.OnMonth(sim);
        Assert.Equal(0, e.CrisisLoss);
        Assert.Equal(normal, Corp.Market(cat, sim.State, n.Id, sector));
    }

    [Fact]
    public void EmergencyBudgetCoversOverlappingEventsAndPausesInDefault()
    {
        var (sim, n) = Game();
        var pulse = new CrisisSystem();
        var e = n.Economy;
        n.Crises.Begin(Emergency.FinancialCrash, 8);
        n.Crises.Begin(Emergency.WaterShortage, 7);
        pulse.OnMonth(sim);
        var view = new SnapshotBuilder(sim).Build(true, 1).Crises!;
        Assert.Equal(2, view.Active.Length);
        Assert.Equal(2 * view.MonthlyCost, e.SpendRelief, 8);
        double protectedLoss = e.CrisisLoss, protectedCrop = e.CropLoss;
        var cmd = new ReliefCommand { Nation = n.Id, Enabled = false };
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        pulse.OnMonth(sim);
        Assert.True(e.CrisisLoss > protectedLoss && e.CropLoss > protectedCrop);
        Assert.Equal(0, e.SpendRelief);
        cmd.Enabled = true;
        cmd.Apply(sim);
        e.DefaultMonthsLeft = 2;
        pulse.OnMonth(sim);
        Assert.Equal(0, e.SpendRelief);
        Assert.True(e.CrisisLoss > protectedLoss);
        Assert.NotNull(new ReliefCommand { Nation = 0 }.Validate(sim));
    }

    [Fact]
    public void WaterDisputesAffectOpinionUntilRecoveryAndFarmingReducesLoss()
    {
        var (sim, n) = Game();
        int other = sim.Map.Countries.Single(x => x.RealRef == "CAN").Id;
        var pulse = new CrisisSystem();
        double before = DiplomacyModel.Opinion(sim, n.Id, other);
        n.Crises.Begin(Emergency.WaterShortage, 3);
        n.Crises.WaterDispute = other;
        pulse.OnMonth(sim);
        double crop = n.Economy.CropLoss;
        Assert.True(DiplomacyModel.Opinion(sim, n.Id, other) < before);
        n.Climate.Completed.Add(Response.DroughtFarming);
        pulse.OnMonth(sim);
        Assert.True(n.Economy.CropLoss < crop);
        pulse.OnMonth(sim);
        Assert.Equal(0, n.Economy.CropLoss);
        Assert.Equal(before, DiplomacyModel.Opinion(sim, n.Id, other));
    }

    [Theory]
    [InlineData(FlightCause.War)]
    [InlineData(FlightCause.Flood)]
    [InlineData(FlightCause.Collapse)]
    public void RefugeesPreserveEveryAgeGroupAndArrivalsReceiveAiRelief(FlightCause cause)
    {
        var (sim, n) = Game();
        var s = sim.State;
        s.Clock.Date = new GameDate(2001, 1, 1);
        if (cause == FlightCause.Collapse) n.Economy.Stability = -3;
        else if (cause == FlightCause.Flood) n.Crises.FloodDisplaced = 10000;
        else
        {
            int other = sim.Map.Countries.Single(x => x.RealRef == "CAN").Id;
            s.Military.Wars.Add(new WarState { Id = 1, Attackers = new() { n.Id }, Defenders = new() { other } });
            MilitaryModel.Touch(s);
        }
        double[] Cohorts() => new[] { s.Provinces.Sum(x => x.Young), s.Provinces.Sum(x => x.Working), s.Provinces.Sum(x => x.Old) };
        var before = Cohorts();
        new CrisisSystem().OnMonth(sim);
        Assert.Equal(cause, n.Crises.Cause);
        var host = s.Nation(n.Crises.Destination);
        Assert.True(host.Crises.Arrivals >= n.Crises.Departures && n.Crises.Departures > 0);
        Assert.True(host.Crises.Active(Emergency.Refugees) && host.Economy.SpendRelief > 0);
        Assert.Equal(0, n.Crises.FloodDisplaced);
        foreach (var pair in before.Zip(Cohorts())) Assert.InRange(Math.Abs(pair.First - pair.Second), 0, 0.001);
    }

    [Fact]
    public void DebtDrivenCrashesRespectTheSelectedRegion()
    {
        var (sim, _) = Game();
        var s = sim.State;
        var pulse = new CrisisSystem();
        var alive = s.Nations.Where(n => n.Exists && n.Economy.Gdp > 0).ToList();
        foreach (var n in alive) n.Economy.Debt = 100 * n.Economy.Gdp;
        for (int year = 2000; year < 2030; year++)
        {
            foreach (var n in alive) n.Crises.Months.Remove(Emergency.FinancialCrash);
            int global = s.Crises.GlobalCrashes;
            s.Clock.Date = new GameDate(year, 1, 1);
            pulse.OnMonth(sim);
            var affected = alive.Where(n => n.Crises.Active(Emergency.FinancialCrash)).ToList();
            if (global != s.Crises.GlobalCrashes) Assert.Equal(alive.Count, affected.Count);
            else Assert.Single(affected.Select(n => DiplomacyActions.CountryOf(sim, n.Id).Continent).Distinct());
            if (s.Crises.RegionalCrashes > 0 && s.Crises.GlobalCrashes > 0) return;
        }
        Assert.True(s.Crises.RegionalCrashes > 0 && s.Crises.GlobalCrashes > 0);
    }

    [Fact]
    public void CrisisSequenceSurvivesSaveAndRestoresActivePolicies()
    {
        var (sim, n) = Game();
        n.Crises.Relief = false;
        n.Crises.Begin(Emergency.Pandemic, 7);
        n.Crises.LastPandemic = sim.State.Crises.Pandemics = 1;
        sim.State.Crises.SpreadMonths = 12;
        var pulse = new CrisisSystem();
        pulse.OnMonth(sim);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        for (int i = 0; i < 12; i++)
        {
            sim.State.Clock.Date = resumed.State.Clock.Date = new GameDate(2001, i + 1, 1);
            pulse.OnMonth(sim);
            pulse.OnMonth(resumed);
        }
        Assert.True(sim.State.Crises.CountriesAffected > 0);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

    [Fact]
    public void CrisisAlertsFollowThePlayerAndExpire()
    {
        var (sim, n) = Game();
        var builder = new SnapshotBuilder(sim);
        n.Crises.Begin(Emergency.Pandemic, 2);
        n.Crises.Begin(Emergency.WaterShortage, 1);
        Alert[] Alerts() => builder.Build(true, 1).Alerts.Where(a => a.Key.StartsWith("crisis:")).ToArray();
        Assert.Equal(2, Alerts().Length);
        sim.State.PlayerNation = 0;
        Assert.Empty(Alerts());
        sim.State.PlayerNation = n.Id;
        var pulse = new CrisisSystem();
        pulse.OnMonth(sim);
        var remaining = Assert.Single(Alerts());
        Assert.Equal("Pandemic", remaining.Title);
        Assert.Contains("1 month", remaining.Description);
        pulse.OnMonth(sim);
        Assert.Empty(Alerts());
    }

    [Fact]
    public void ExposureTracksProtectionAndFloodingWithoutChangingEarlierSnapshots()
    {
        var (sim, n) = Game();
        var builder = new SnapshotBuilder(sim);
        var coast = sim.Map.Provinces.First(p => sim.State.Province(p.Id).Owner == n.Id && p.Coastal && p.Elevation == Meridian.Sim.Map.Elevation.Lowland);
        var first = builder.Build(true, 1).ClimateRisks;
        Assert.True(first[coast.Id - 1].Hazards.HasFlag(Exposure.Coast));
        Assert.Equal(first, builder.Build(true, 1).ClimateRisks);
        n.Climate.Completed.Add(Response.SeaWalls);
        sim.State.EconomyRevision++;
        Assert.True(builder.Build(true, 1).ClimateRisks[coast.Id - 1].Hazards.HasFlag(Exposure.Walls));
        sim.State.Province(coast.Id).Flooded = true;
        sim.State.EconomyRevision++;
        Assert.Equal(Exposure.Flooded, builder.Build(true, 1).ClimateRisks[coast.Id - 1].Hazards);
        Assert.False(first[coast.Id - 1].Hazards.HasFlag(Exposure.Walls));
    }
}
