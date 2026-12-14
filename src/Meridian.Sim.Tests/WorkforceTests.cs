using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class WorkforceTests
{
    private static (Simulation Sim, NationState Home, NationState Host, RelocateCommand Move) Setup()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 15);
        var home = sim.State.Nations.First(n => n.Exists && WorkforceView.Build(sim, n.Id)!.Offers.Any(o => !o.Rival));
        sim.State.PlayerNation = home.Id;
        var host = sim.State.Nation(WorkforceView.Build(sim, home.Id)!.Offers.First(o => !o.Rival).Id);
        return (sim, home, host, new RelocateCommand { Nation = home.Id, Host = host.Id, Sector = IndustrySector.Medicine });
    }

    [Fact]
    public void MovesSettleOnceAndRoundTrip()
    {
        var (sim, home, host, move) = Setup();
        var w = home.Economy.Workforce;
        var pulse = new WorkforceSystem();
        Assert.Null(move.Validate(sim));
        move.Apply(sim);
        Assert.NotNull(move.Validate(sim));
        double cost = w.Pending;
        Assert.True(cost > 0);
        var industry = sim.State.Province(host.Capital).Industry;
        pulse.OnMonth(sim);
        Assert.Equal(cost, w.Spending);
        Assert.True(w.Savings > 0 && w.Labor < 0);
        Assert.True(host.Economy.Workforce.Investment > 0);
        Assert.True(sim.State.Province(host.Capital).Industry > industry);
        pulse.OnMonth(sim);
        Assert.Equal(0, w.Spending);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        Assert.Equal(sim.StateHash(), Simulation.FromState(loaded.State, TestContent.Load()).StateHash());
        move.Host = 0;
        Assert.Null(move.Validate(sim));
        move.Apply(sim);
        Assert.True(w.Pending > cost);
        pulse.OnMonth(sim);
        Assert.Equal(0, w.Savings);
        Assert.Equal(0, w.Labor);
    }

    [Fact]
    public void RivalDependencyWarnsAndAiReshores()
    {
        var (sim, home, host, move) = Setup();
        move.Apply(sim);
        host.Rivals.Add(home.Id);
        var snap = new SnapshotBuilder(sim).Build(true, 1);
        Assert.True(snap.Workforce!.Abroad.Single().StrategicRisk);
        Assert.Contains(snap.Alerts, a => a.Key == "factory_Medicine");
        sim.State.PlayerNation = 0;
        new WorkforceSystem().OnMonth(sim);
        Assert.Empty(home.Economy.Workforce.Abroad);
    }

    [Fact]
    public void AutomationLowersReturnCostAndPoliciesTradeReliefForRecovery()
    {
        var (sim, home, host, move) = Setup();
        move.Apply(sim);
        var pulse = new WorkforceSystem();
        pulse.OnMonth(sim);
        double cost = WorkforceView.Build(sim, home.Id)!.Abroad.Single().Cost;
        TechModel.Learn(sim, home.Id, TechCatalog.For(sim.Content).IndexOf("d_ai_workforce"), TechSource.Research);
        move.Host = 0;
        move.Apply(sim);
        var w = home.Economy.Workforce;
        Assert.InRange(w.Pending, double.Epsilon, cost / 2);
        pulse.OnMonth(sim);
        Assert.True(host.Economy.Workforce.GrowthPenalty > 0);
        double initial = w.Unemployment, unrest = w.Unrest;
        Assert.True(initial > 0 && unrest > 0);
        new EmploymentCommand { Nation = home.Id, Policy = EmploymentPolicy.BasicIncome }.Apply(sim);
        pulse.OnMonth(sim);
        Assert.True(w.Unrest < unrest / 2 && w.Spending > 0);
        double income = w.Unemployment;
        new EmploymentCommand { Nation = home.Id, Policy = EmploymentPolicy.Retraining }.Apply(sim);
        pulse.OnMonth(sim);
        Assert.True(w.Spending > 0 && income - w.Unemployment > initial - income);
    }

    [Fact]
    public void EmbargoStopsSavingsAndDefaultDefersBills()
    {
        var (sim, home, host, move) = Setup();
        move.Apply(sim);
        var w = home.Economy.Workforce;
        double bill = w.Pending;
        var pulse = new WorkforceSystem();
        sim.State.Military.Sanctions.Add(new() { By = host.Id, Target = home.Id, Kind = "embargo" });
        home.Economy.DefaultMonthsLeft = 1;
        w.Policy = EmploymentPolicy.BasicIncome;
        w.Unemployment = 0.08;
        pulse.OnMonth(sim);
        Assert.Equal(0, w.Savings);
        Assert.Equal(0, w.Spending);
        Assert.Equal(bill, w.Pending);
        double unrest = w.Unrest;
        home.Economy.DefaultMonthsLeft = 0;
        sim.State.Military.Sanctions.Clear();
        pulse.OnMonth(sim);
        Assert.True(w.Savings > 0 && w.Spending > bill && w.Unrest < unrest / 2);
        Assert.Equal(0, w.Pending);
    }

    [Fact]
    public void InvalidMovesAreRejected()
    {
        var (sim, home, host, move) = Setup();
        move.Host = home.Id;
        Assert.NotNull(move.Validate(sim));
        move.Host = host.Id;
        host.Economy.Tier = 2;
        Assert.NotNull(move.Validate(sim));
        host.Economy.Tier = 1;
        home.Economy.Tier = 1;
        Assert.NotNull(move.Validate(sim));
        Assert.NotNull(new EmploymentCommand { Nation = home.Id, Policy = (EmploymentPolicy)999 }.Validate(sim));
    }
}
