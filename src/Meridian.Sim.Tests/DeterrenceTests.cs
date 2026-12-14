using Meridian.Sim.Core;
using Meridian.Sim.Deterrence;
using Meridian.Sim.Intelligence;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class DeterrenceTests
{
    private static Simulation Game() => Simulation.NewGame(TestContent.Load(), 14);
    private static NationState Country(Simulation sim, string code) =>
        sim.State.Nation(sim.Map.Countries.Single(c => c.RealRef == code).Id);
    private static WarState War(int attacker, int defender) =>
        new() { Attackers = new() { attacker }, Defenders = new() { defender }, Cb = "none" };

    [Fact]
    public void StartingStatusAndMapMatchTheScenario()
    {
        var sim = Game();
        Assert.False(sim.Content.Defines.GetBool("deterrence.NUKE_LAST_RESORT_ENABLED"));
        Assert.Equal(8, sim.State.Nations.Count(n => n.Strategic.Tier != Tier.None));
        Assert.Equal(Tier.Strategic, Country(sim, "USA").Strategic.Tier);
        Assert.Equal(Tier.Regional, Country(sim, "GBR").Strategic.Tier);
        Assert.Equal(Tier.Minimal, Country(sim, "IND").Strategic.Tier);
        Assert.Equal(Tier.None, Country(sim, "JPN").Strategic.Tier);
        var view = new SnapshotBuilder(sim).Build(true, 1).Strategic!;
        Assert.Equal(8, view.Rows.Length);
        Assert.Empty(view.Options);
    }

    [Fact]
    public void CoreAndRegimeAreProtectedButOtherTerritoryCanBeCeded()
    {
        var sim = Game();
        var s = sim.State;
        var a = Country(sim, "JPN");
        var b = Country(sim, "USA");
        var w = War(a.Id, b.Id);
        var pr = s.Provinces.First(p => p.Owner == b.Id && p.Id != b.Capital);
        pr.Controller = a.Id;
        var terms = new[] { new PeaceTerm { Kind = "province", Province = pr.Id } };
        var regime = new[] { new PeaceTerm { Kind = "regime_change" } };
        Assert.NotNull(MilitaryModel.TermsProblem(sim, w, a.Id, terms));
        Assert.NotNull(MilitaryModel.TermsProblem(sim, w, a.Id, regime));
        MilitaryActions.MakePeace(sim, w, a.Id, terms);
        Assert.Equal(b.Id, pr.Owner);
        pr.Cores.Remove(b.Id);
        Assert.Null(MilitaryModel.TermsProblem(sim, w, a.Id, terms));
        pr.Cores.Add(b.Id);
        b.Agency.GapUntil = s.Clock.Date.DayNumber + 2;
        Assert.Null(MilitaryModel.TermsProblem(sim, w, a.Id, terms));
        Assert.Null(MilitaryModel.TermsProblem(sim, w, a.Id, regime));
        sim.Step();
        sim.Step();
        MilitaryActions.MakePeace(sim, w, a.Id, terms);
        Assert.Equal(b.Id, pr.Owner);
    }

    [Fact]
    public void SabotageExpiresOnTheExactDayAcrossSaveAndReload()
    {
        var sim = Game();
        var s = sim.State;
        var a = Country(sim, "FRA");
        var b = Country(sim, "RUS");
        s.PlayerNation = b.Id;
        a.Economy.Treasury = 1000;
        var desk = new Desk(sim, a.Id, b.Id);
        for (int i = 0; i < 100 && !Strategy.Gap(s, b); i++)
        {
            a.Agency.Networks[b.Id] = desk.Required;
            Assert.Null(desk.Problem(Mission.NuclearCommand));
            desk.Execute(Mission.NuclearCommand);
        }
        int duration = sim.Content.Defines.GetInt("intelligence.gap_days");
        Assert.InRange(duration, 180, 365);
        Assert.Equal(s.Clock.Date.DayNumber + duration, b.Agency.GapUntil);
        var snapshot = new SnapshotBuilder(sim).Build(true, 1);
        Assert.Contains(snapshot.Alerts, x => x.Key == $"gap.{b.Id}");
        Assert.Equal("!", snapshot.Strategic!.Rows.Single(x => x.Nation == b.Id).Marker);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(s, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        resumed.State.Clock.Date = GameDate.FromDayNumber(b.Agency.GapUntil - 1);
        Assert.False(Strategy.Protected(resumed.State, b.Id, a.Id));
        resumed.Step();
        Assert.True(Strategy.Protected(resumed.State, b.Id, a.Id));
        Assert.Equal(0, resumed.State.Nation(b.Id).Agency.GapUntil);
    }

    [Fact]
    public void OnlyCoreOccupationIsCappedBetweenPowers()
    {
        var sim = Game();
        var s = sim.State;
        var a = Country(sim, "USA");
        var b = Country(sim, "IND");
        var w = War(a.Id, b.Id);
        var land = s.Provinces.Where(p => p.Owner == b.Id).ToList();
        foreach (var p in land) p.Controller = a.Id;
        double cap = sim.Content.Defines.GetDouble("deterrence.occupation_cap") * 100;
        Assert.Equal(cap, MilitaryModel.Warscore(sim, w).Total, 6);
        land[0].Cores.Remove(b.Id);
        Assert.True(MilitaryModel.Warscore(sim, w).Total > cap);
        a.Strategic.Defense = Tier.Minimal;
        Assert.False(Strategy.Protected(s, b.Id, a.Id));
        Assert.Equal(100, MilitaryModel.Warscore(sim, w).Total, 6);
        b.Strategic.Tier = Tier.Regional;
        Assert.True(Strategy.Protected(s, b.Id, a.Id));
    }

    [Fact]
    public void ProgramsNeedFundingAndAccessAndCanBeEndedByPeace()
    {
        var sim = Game();
        var s = sim.State;
        var n = Country(sim, "JPN");
        s.PlayerNation = n.Id;
        n.Economy.Treasury = 10000;
        Array.Fill(n.Tech.Known, true);
        int good = GoodsCatalog.For(sim.Content).IndexOf("uranium");
        n.Trade.Production[good] = n.Trade.Imports[good] = n.Trade.Exports[good] = 0;
        var order = new PolicyCommand { Nation = n.Id, Action = Policy.Expand };
        Assert.NotNull(order.Validate(sim));
        n.Trade.Imports[good] = 1;
        Assert.Null(order.Validate(sim));
        order.Apply(sim);
        var system = new DeterrenceSystem();
        n.Economy.Treasury = 0;
        Strategy.Allocate(sim, n);
        Assert.Equal(Strategy.Cost(sim, n, "program"), n.Economy.SpendStrategic);
        system.OnMonth(sim);
        Assert.Equal(1, n.Strategic.Months);
        n.Trade.Imports[good] = 0;
        Strategy.Allocate(sim, n);
        system.OnMonth(sim);
        Assert.Equal(1, n.Strategic.Months);
        n.Trade.Imports[good] = 1;
        n.Military.Bombed = 0.1;
        Strategy.Allocate(sim, n);
        system.OnMonth(sim);
        Assert.Equal(1, n.Strategic.Months);
        n.Military.Bombed = 0;
        Strategy.Allocate(sim, n);
        n.Strategic.Months = Strategy.Duration(sim, Project.Acquisition) - 1;
        system.OnMonth(sim);
        Assert.Equal(Tier.Minimal, n.Strategic.Tier);
        Assert.Equal(Project.None, n.Strategic.Project);
        order.Apply(sim);
        var a = Country(sim, "USA");
        var w = War(a.Id, n.Id);
        s.Military.Wars.Add(w);
        var terms = new[] { new PeaceTerm { Kind = "end_program" } };
        Assert.Null(MilitaryModel.TermsProblem(sim, w, a.Id, terms));
        MilitaryActions.MakePeace(sim, w, a.Id, terms);
        Assert.Equal(Project.None, n.Strategic.Project);
        Assert.NotNull(order.Validate(sim));
    }

    [Fact]
    public void UpkeepTreatyAndRepairChangeStatusWithoutFreeUpgrades()
    {
        var sim = Game();
        var s = sim.State;
        var n = Country(sim, "USA");
        s.PlayerNation = n.Id;
        var system = new DeterrenceSystem();
        n.Strategic.Arrears = sim.Content.Defines.GetInt("deterrence.arrears_months") - 1;
        n.Economy.DefaultMonthsLeft = 1;
        Strategy.Allocate(sim, n);
        system.OnMonth(sim);
        Assert.Equal(Tier.Regional, n.Strategic.Tier);
        n.Economy.Treasury = 1000;
        n.Economy.DefaultMonthsLeft = 0;
        Strategy.Allocate(sim, n);
        n.Politics.CoupCooldown = 2;
        system.OnMonth(sim);
        Assert.True(Strategy.Gap(s, n));
        var deadline = n.Agency.GapUntil;
        Assert.Null(Strategy.Problem(sim, n, Policy.Repair));
        Strategy.Apply(sim, n, Policy.Repair);
        Assert.True(n.Agency.GapUntil < deadline);
        Assert.NotNull(Strategy.Problem(sim, n, Policy.Repair));
        s.Military.Sanctions.Add(new SanctionState { By = Country(sim, "FRA").Id, Target = n.Id, Kind = "freeze" });
        Assert.Null(Strategy.Problem(sim, n, Policy.Treaty));
        Strategy.Apply(sim, n, Policy.Treaty);
        Assert.Equal(Tier.Minimal, n.Strategic.Tier);
        Assert.DoesNotContain(s.Military.Sanctions, x => x.Target == n.Id);
        Assert.NotNull(Strategy.Problem(sim, n, Policy.Expand));
    }

    [Fact]
    public void DefenseProjectHasATierLimitAndDoesNotExemptStrongerPowers()
    {
        var sim = Game();
        var s = sim.State;
        var n = Country(sim, "JPN");
        s.PlayerNation = n.Id;
        Array.Fill(n.Tech.Known, true);
        n.Economy.Treasury = 1000;
        var system = new DeterrenceSystem();
        var order = new PolicyCommand { Nation = n.Id, Action = Policy.Defense };
        for (int i = 0; i < 2; i++)
        {
            Assert.Null(order.Validate(sim));
            order.Apply(sim);
            Assert.NotNull(order.Validate(sim));
            Strategy.Allocate(sim, n);
            n.Strategic.Months = Strategy.Duration(sim, Project.Defense) - 1;
            system.OnMonth(sim);
        }
        Assert.NotNull(order.Validate(sim));
        Assert.False(Strategy.Protected(s, Country(sim, "GBR").Id, n.Id));
        Assert.True(Strategy.Protected(s, Country(sim, "USA").Id, n.Id));
    }

    [Fact]
    public void ZeroCashDoesNotEraseFundedStatus()
    {
        var sim = Game();
        var n = Country(sim, "USA");
        var e = n.Economy;
        e.Treasury = 0;
        e.DefaultMonthsLeft = 0;
        e.Military = 0.03;
        Strategy.Allocate(sim, n);
        Assert.True(n.Strategic.UpkeepPaid);
        double amount = Strategy.Cost(sim, n, "upkeep") * (int)n.Strategic.Tier;
        Assert.Equal(amount, e.SpendStrategic);
        double total = e.Expenses;
        e.Military = 0;
        Strategy.Allocate(sim, n);
        Assert.False(n.Strategic.UpkeepPaid);
        Assert.Equal(total - amount, e.Expenses, 7);
    }

    [Fact]
    public void AiPaysToShortenItsGap()
    {
        var sim = Game();
        var n = Country(sim, "GBR");
        n.Economy.Treasury = 1000;
        n.Agency.GapUntil = sim.State.Clock.Date.DayNumber + 270;
        new DeterrenceSystem().OnMonth(sim);
        Assert.Equal(sim.Content.Defines.GetInt("deterrence.repair_days"), n.Agency.GapUntil - sim.State.Clock.Date.DayNumber);
    }
}
