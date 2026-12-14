using Meridian.Sim.Intelligence;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Tests;

public class IntelligenceTests
{
    private static Simulation Start()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 13);
        sim.State.PlayerNation = 1;
        sim.State.Nation(1).Economy.Treasury = 1000;
        return sim;
    }

    [Fact]
    public void OrdersNeedPaidPreparationAndAreVisibleInDiplomacy()
    {
        var sim = Start();
        var s = sim.State;
        var n = s.Nation(1);
        var desk = new Desk(sim, 1, 2);
        var cmd = new IntelligenceCommand { Nation = 1, Target = 2, Action = Mission.Network };
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        var system = new IntelligenceSystem();
        var before = n.Economy.Treasury;
        for (int i = 0; i < desk.Required; i++)
        {
            Assert.NotNull(desk.Problem(Mission.Propaganda));
            system.OnMonth(sim);
        }
        Assert.Equal(before - desk.Required * desk.Cost(Mission.Network), n.Economy.Treasury, 7);
        var view = new SnapshotBuilder(sim).Build(true, 1).Intelligence[2];
        var order = view.Orders.Single(o => o.Action == Mission.Propaganda);
        Assert.Null(order.Problem);
        Assert.Contains($"{desk.Cost(Mission.Propaganda):0.####}", order.Cost);
        desk.Execute(Mission.Propaganda);
        Assert.Equal(0, desk.Months);
        Assert.NotEmpty(n.Agency.Report);
    }

    [Fact]
    public void ExposureGrantsTemporaryCauseEvenOnFailure()
    {
        var sim = Start();
        var s = sim.State;
        var desk = new Desk(sim, 1, 2);
        double success = desk.Success, detection = desk.Detection(Mission.Discredit);
        var victim = s.Nation(2);
        victim.Agency.Defense = true;
        Assert.True(desk.Success < success);
        Assert.True(desk.Detection(Mission.Discredit) > detection);
        Assert.True(desk.Detection(Mission.Discredit) > desk.Detection(Mission.Claim));
        for (int i = 0; i < 100; i++)
        {
            s.Nation(1).Agency.Networks[2] = desk.Required;
            victim.Agency.Claims.Clear();
            desk.Execute(Mission.Discredit);
            if (s.Nation(1).Agency.Report.Contains("failed, exposed")) break;
        }
        Assert.Contains("failed, exposed", s.Nation(1).Agency.Report);
        Assert.True(victim.Agency.Claims[1] > s.Clock.Date.DayNumber);
        Assert.Contains("claim", MilitaryModel.CasusBelli(sim, 2, 1));
        victim.Agency.Claims[1] = s.Clock.Date.DayNumber;
        new IntelligenceSystem().OnMonth(sim);
        Assert.False(victim.Agency.Claims.ContainsKey(1));
    }

    [Fact]
    public void ProxySupportTransfersResourcesWithoutEnteringWar()
    {
        var sim = Start();
        var s = sim.State;
        var desk = new Desk(sim, 1, 2);
        s.Military.Wars.Clear();
        Assert.NotNull(desk.Problem(Mission.Fund));
        var war = new WarState { Attackers = new() { 2 }, Defenders = new() { 3 } };
        s.Military.Wars.Add(war);
        var balance = s.Nation(2).Economy.Treasury;
        var view = IntelView.Build(sim, 1);
        Assert.Null(view[2].Orders.Single(o => o.Action == Mission.Fund).Problem);
        Assert.NotNull(view[4].Orders.Single(o => o.Action == Mission.Fund).Problem);
        Assert.Null(desk.Problem(Mission.Fund));
        desk.Execute(Mission.Fund);
        Assert.Equal(balance + desk.Cost(Mission.Fund), s.Nation(2).Economy.Treasury);
        s.Nation(1).Military.Manpower = s.Nation(2).Military.ManpowerMax = 5000;
        s.Nation(2).Military.Manpower = 0;
        Assert.Null(desk.Problem(Mission.Volunteers));
        desk.Execute(Mission.Volunteers);
        Assert.Equal(5000, s.Nation(1).Military.Manpower + s.Nation(2).Military.Manpower);
        Assert.False(war.Involves(1));
        war.Defenders.Add(1);
        Assert.NotNull(desk.Problem(Mission.Fund));
    }

    [Fact]
    public void MovementAndAgencySurviveSaveAndNegotiationEndsPressure()
    {
        var sim = Start();
        var n = sim.State.Nation(1);
        n.Agency.Focus = 2;
        n.Agency.Defense = true;
        n.Agency.Claims[2] = sim.State.Clock.Date.DayNumber + 90;
        n.Agency.Group = new Movement { Kind = "Separatists", Province = n.Capital, Units = 2, Funding = 5 };
        var p = sim.State.Province(n.Capital);
        p.Separatism = 10;
        new IntelligenceSystem().OnMonth(sim);
        Assert.True(p.Separatism > 10);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        var desk = new Desk(resumed, 1, 2);
        Assert.Null(desk.Problem(Mission.Negotiate));
        desk.Execute(Mission.Negotiate);
        Assert.Null(resumed.State.Nation(1).Agency.Group);
        Assert.True(resumed.State.Province(p.Id).Separatism < 10);
    }

    [Fact]
    public void UnfundedAgencySuspendsDefenseAndCannotPrepareOrSpend()
    {
        var sim = Start();
        var n = sim.State.Nation(1);
        n.Economy.Treasury = -1;
        n.Agency.Focus = 2;
        n.Agency.Defense = true;
        new IntelligenceSystem().OnMonth(sim);
        Assert.False(n.Agency.Defense);
        Assert.Empty(n.Agency.Networks);
        var order = new IntelligenceCommand { Nation = 1, Target = 2, Action = Mission.Network };
        Assert.NotNull(order.Validate(sim));
        order.Action = Mission.StandDown;
        Assert.Null(order.Validate(sim));
        order.Target = 1;
        Assert.NotNull(order.Validate(sim));
        order.Target = 0;
        Assert.NotNull(order.Validate(sim));
        order.Target = 2;
        order.Action = (Mission)999;
        Assert.NotNull(order.Validate(sim));
    }

    [Fact]
    public void CovertSupportAndDisruptionHavePersistentEffects()
    {
        var sim = Start();
        var s = sim.State;
        var a = s.Nation(1).Agency;
        var victim = s.Nation(2);
        var desk = new Desk(sim, 1, 2);
        void Resolve(Mission action)
        {
            for (int i = 0; i < 100; i++)
            {
                a.Networks[2] = desk.Required;
                Assert.Null(desk.Problem(action));
                desk.Execute(action);
                if (a.Report.Contains("succeeded")) return;
            }
            throw new InvalidOperationException($"No successful {action} in the fixed seed.");
        }
        Resolve(Mission.Separatists);
        var g = Assert.IsType<Movement>(victim.Agency.Group);
        Assert.True(g.Units > 0 && g.Funding > 0);
        Assert.True(s.Province(g.Province).Separatism > 0);
        Resolve(Mission.Industry);
        Assert.True(s.Province(victim.Capital).BombDamage > 0);
        Resolve(Mission.Claim);
        Assert.True(a.Claims[2] > s.Clock.Date.DayNumber);
        victim.Strategic.Tier = Deterrence.Tier.Minimal;
        Resolve(Mission.NuclearCommand);
        int until = victim.Agency.GapUntil;
        Assert.True(until > s.Clock.Date.DayNumber);
        s.Clock.Date = Core.GameDate.FromDayNumber(until);
        new IntelligenceSystem().OnMonth(sim);
        Assert.Equal(0, victim.Agency.GapUntil);
    }

    [Fact]
    public void RivalAiBuildsANetworkAndBacksAnOpponentWithoutJoining()
    {
        var sim = Start();
        var s = sim.State;
        var ai = s.Nation(2);
        ai.Rivals = new() { 3 };
        ai.Economy.Treasury = 1000;
        s.Military.Wars.Clear();
        var w = new WarState { Attackers = new() { 3 }, Defenders = new() { 1 } };
        s.Military.Wars.Add(w);
        var system = new IntelligenceSystem();
        int interval = IntelligenceParams.For(sim.Content).AiMonths;
        for (int i = 0; i < interval * 2; i++)
        {
            s.Clock.Date = new Core.GameDate(1999 + i / 12, i % 12 + 1, 1);
            system.OnMonth(sim);
        }
        Assert.True(ai.Agency.Operations > 0);
        Assert.True(ai.Agency.AidPackages > 0);
        Assert.False(w.Involves(2));
    }
}
