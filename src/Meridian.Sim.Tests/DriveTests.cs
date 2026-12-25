using Meridian.Sim.Core;
using Meridian.Sim.Economy;
using Meridian.Sim.Ideas;
using Meridian.Sim.Industry;
using Meridian.Sim.Persistence;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class DriveTests
{
    private static Simulation NewSim() => Simulation.NewGame(TestContent.Load(), 1);
    private static NationState Nation(Simulation sim, string code) => sim.State.Nation(sim.Map.Countries.Single(c => c.RealRef == code).Id);
    private static void Months(Simulation sim, int months) { for (int i = 0; i < months; i++) NationalDrive.Monthly(sim); }

    [Theory]
    [InlineData("USA")]
    [InlineData("NGA")]
    public void DoingNothingMeansStagnation(string code)
    {
        var sim = NewSim();
        var n = Nation(sim, code);
        sim.State.PlayerNation = n.Id;
        var ep = EconomyParams.For(sim.Content);
        double growth = EconomyModel.DriftRate(ep, n.Economy);
        Months(sim, 3);
        Assert.Equal(0, n.Economy.Aimless); // a new government gets time
        Months(sim, 57);
        Assert.True(n.Economy.Aimless > 0.6);
        Assert.True(EconomyModel.DriftRate(ep, n.Economy) < 0.8 * growth);
        Assert.Contains(EconomyModel.StabilityTarget(ep, n), l => l.Label == "No national direction" && l.Value < 0);
        Assert.Contains(Focuses.Alerts(sim, n), a => a.Key == "drive_low");
    }

    [Fact]
    public void BuildingAtHomeIsEnough()
    {
        var sim = NewSim();
        var n = Nation(sim, "ITA");
        sim.State.PlayerNation = n.Id;
        Months(sim, 60);
        Assert.True(n.Economy.Aimless > 0);
        // No war, no treaty, no new land: a focus, an ambition and a plant.
        new ChooseFocusCommand { Nation = n.Id, Focus = "national_plan" }.Apply(sim);
        new ChooseAmbitionCommand { Nation = n.Id, Ambition = n.Ambitions.Offers[0] }.Apply(sim);
        n.Economy.Treasury = 100;
        new IndustryInvestCommand { Nation = n.Id, Industry = "machinery", Size = 0 }.Apply(sim);
        n.Economy.Development += 0.005;
        Months(sim, 60);
        Assert.Equal(0, n.Economy.Aimless);
    }

    [Fact]
    public void MoreInvestmentCountsButTheOldBudgetDoesNot()
    {
        var sim = NewSim();
        var n = Nation(sim, "JPN");
        Months(sim, 1);
        double Invested() => NationalDrive.Sources(sim, n).Single(x => x.Label.StartsWith("More development")).Value;
        Assert.Equal(0, Invested());
        n.Economy.Development += 0.01;
        Assert.Equal(DriveParams.For(sim.Content).Investment, Invested(), 6);
        n.Economy.Development += 0.5;
        Assert.Equal(DriveParams.For(sim.Content).InvestmentMax, Invested(), 6);
    }

    [Fact]
    public void DecisionsFadeAndAreSaved()
    {
        var sim = NewSim();
        var n = Nation(sim, "BRA");
        Months(sim, 1);
        NationalDrive.Act(sim, n.Id, p => p.DecisionReform);
        Assert.True(n.Drive.Decisions >= DriveParams.For(sim.Content).DecisionReform);
        double before = n.Drive.Decisions;
        var loaded = Simulation.FromState(SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash)).State, sim.Content);
        Assert.Equal(before, Nation(loaded, "BRA").Drive.Decisions);
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        Months(sim, 24);
        Assert.True(n.Drive.Decisions < 0.5 * before);
    }

    [Fact]
    public void AiNationsKeepMoving()
    {
        var sim = NewSim();
        sim.RunUntil(new GameDate(2001, 1, 1));
        var living = sim.State.Nations.Where(n => n.Exists).ToList();
        Assert.True(living.Average(n => n.Economy.Aimless) < 0.1);
    }
}
