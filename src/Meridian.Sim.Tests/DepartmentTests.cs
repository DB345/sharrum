using Meridian.Sim.Affairs;
using Meridian.Sim.Persistence;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class DepartmentTests
{
    private static (Simulation Sim, NationState Nation) Start(string code, string order)
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var n = sim.State.Nation(sim.Map.Countries.Single(c => c.RealRef == code).Id);
        sim.State.PlayerNation = n.Id;
        if (order != "") foreach (var d in Departments.All) Hand(sim, n, d.Id, order);
        return (sim, n);
    }

    private static void Hand(Simulation sim, NationState n, string department, string order)
    {
        var command = new SetDepartmentCommand { Nation = n.Id, Department = department, Order = order };
        Assert.Null(command.Validate(sim));
        command.Apply(sim);
    }

    private static void Years(Simulation sim, int years)
    {
        int until = sim.State.Clock.Date.Year + years;
        while (sim.State.Clock.Date.Year < until) sim.Step();
    }

    [Fact]
    public void NothingHappensInADepartmentThePlayerKeeps()
    {
        var (sim, n) = Start("FRA", "");
        double subsidy = n.Energy.Subsidy;
        Years(sim, 2);
        Assert.Empty(TradeActions.Partners(sim.State.Market, n.Id));
        Assert.Equal(subsidy, n.Energy.Subsidy);
        Assert.Empty(n.Military.Shipyard);
        Assert.Empty(n.Departments.Log);
    }

    [Fact]
    public void MinistersActAndReport()
    {
        var (sim, n) = Start("FRA", "war");
        int ships = Ships(sim, n);
        Years(sim, 3);
        Assert.NotEmpty(TradeActions.Partners(sim.State.Market, n.Id));
        Assert.True(Ships(sim, n) + n.Military.Shipyard.Count > ships);
        Assert.Contains(n.Departments.Log, x => x.Department == Departments.Trade);
        Assert.Contains(n.Departments.Log, x => x.Department == Departments.Navy);
        Assert.All(n.Departments.Log.GroupBy(x => x.Department), g => Assert.True(g.Count() <= DepartmentParams.For(sim.Content).Notes));
        var line = Departments.Lines(n).Single(x => x.Id == Departments.Trade);
        Assert.Equal("war", line.Order);
        Assert.NotEmpty(line.Notes);
    }

    [Fact]
    public void SavingStartsNothingThatCostsTheTreasury()
    {
        var (sim, n) = Start("FRA", "save");
        int ships = Ships(sim, n);
        n.Economy.Treasury += n.Economy.Gdp;
        Years(sim, 2);
        Assert.NotEmpty(TradeActions.Partners(sim.State.Market, n.Id)); // agreements are free
        Assert.DoesNotContain(n.Energy.Construction, x => x.Public);
        Assert.Empty(n.Military.Shipyard);
        Assert.True(Ships(sim, n) <= ships);
        Assert.DoesNotContain(n.Departments.Log, x => x.Text.StartsWith("Ordered") || x.Text.StartsWith("Opened"));
    }

    [Fact]
    public void ADepartmentCanBeTakenBackAndBadOrdersAreRefused()
    {
        var (sim, n) = Start("FRA", "balanced");
        Hand(sim, n, Departments.Trade, "");
        Assert.False(Departments.Runs(sim.State, n, Departments.Trade));
        Assert.True(Departments.Runs(sim.State, n, Departments.Energy));
        Assert.NotNull(new SetDepartmentCommand { Nation = n.Id, Department = "circus", Order = "save" }.Validate(sim));
        Assert.NotNull(new SetDepartmentCommand { Nation = n.Id, Department = Departments.Navy, Order = "party" }.Validate(sim));
        Assert.NotNull(new SetDepartmentCommand { Nation = n.Id, Department = Departments.Trade, Order = "" }.Validate(sim));
    }

    [Fact]
    public void OrdersAndReportsSurviveASave()
    {
        var (sim, n) = Start("FRA", "war");
        Years(sim, 1);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".sav");
        sim.Save(path);
        var again = Simulation.Load(path, sim.Content);
        File.Delete(path);
        Assert.Equal(sim.State.Nation(n.Id).Departments.Orders, again.State.Nation(n.Id).Departments.Orders);
        for (int i = 0; i < 60; i++) { sim.Step(); again.Step(); }
        Assert.Equal(StateHasher.Hash(sim.State), StateHasher.Hash(again.State));
    }

    private static int Ships(Simulation sim, NationState n) => sim.State.Military.Fleets.Where(f => f.Owner == n.Id).Sum(f => f.Ships.Count);
}
