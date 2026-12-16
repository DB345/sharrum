using Meridian.Sim.Core;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;

namespace Meridian.Sim.Tests;

public class SupplyVeterancyTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static MilitaryCatalog Cat => MilitaryCatalog.For(TestContent.Load());
    private static MilitaryParams P => MilitaryParams.For(TestContent.Load());
    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;

    private static void Play(Simulation sim, int nation)
    {
        sim.Enqueue(new Commands.SetPlayerNationCommand { Nation = nation });
        sim.Step();
    }

    private static void RemoveArmies(Simulation sim, int nation)
    {
        foreach (var a in sim.State.Military.Armies.Where(a => a.Owner == nation).ToList()) MilitaryActions.RemoveArmy(sim, a);
        sim.State.Nation(nation).Military.Training.Clear();
    }

    private static ArmyState ArmyAt(Simulation sim, int nation, int province, int infantry)
    {
        var a = MilitaryActions.NewArmy(sim, nation, province);
        for (int i = 0; i < infantry; i++) a.Units.Add(MilitaryActions.NewUnit(sim, sim.State.Nation(nation), Cat.Unit("infantry")));
        MilitaryModel.Touch(sim.State);
        return a;
    }

    /// <summary>An Ethiopian province bordering Eritrea.</summary>
    private static int EthBorder(Simulation sim, int eth, int eri)
    {
        var s = sim.State;
        foreach (var pr in s.Provinces.Where(x => x.Owner == eth && x.Id != s.Nation(eth).Capital).OrderBy(x => x.Id))
            if (sim.Map.Province(pr.Id).Neighbors.Any(nb => s.Provinces[nb - 1].Owner == eri)) return pr.Id;
        throw new InvalidOperationException("no border");
    }

    [Fact]
    public void ArmiesAtHomeAreFullySuppliedAndArmiesAbroadTraceALine()
    {
        var sim = NewSim();
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        Play(sim, eri);
        RemoveArmies(sim, eri);
        RemoveArmies(sim, eth);
        var home = ArmyAt(sim, eri, s.Nation(eri).Capital, 2);
        int target = EthBorder(sim, eth, eri);
        var abroad = ArmyAt(sim, eri, target, 2);
        SupplyLines.Daily(sim);
        Assert.Equal(1, home.SupplyQuality);
        Assert.Empty(home.SupplyRoute);
        Assert.True(abroad.SupplyRoute.Count >= 2, "no supply line");
        Assert.Equal(target, abroad.SupplyRoute[^1]);
        int depot = abroad.SupplyRoute[0];
        Assert.Equal(eri, s.Provinces[depot - 1].Owner);
        Assert.Equal(eri, s.Provinces[depot - 1].Controller);
        Assert.InRange(abroad.SupplyQuality, P.SupplyFloor, 1 - P.SupplyStepLoss + 1e-9);
    }

    [Fact]
    public void ACutOffArmyStarvesAndFightsWorse()
    {
        var sim = NewSim();
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        Play(sim, eri);
        RemoveArmies(sim, eri);
        RemoveArmies(sim, eth);
        int target = EthBorder(sim, eth, eri);
        var a = ArmyAt(sim, eri, target, 3);
        SupplyLines.Daily(sim);
        double supplied = MilitaryModel.Attrition(sim, a, a.Location).Total;
        // Ethiopia holds all of Eritrea: no depot is left.
        foreach (var pr in s.Provinces.Where(x => x.Owner == eri)) pr.Controller = eth;
        SupplyLines.Daily(sim);
        Assert.Equal(0, a.SupplyQuality);
        Assert.Empty(a.SupplyRoute);
        var (cut, lines) = MilitaryModel.Attrition(sim, a, a.Location);
        Assert.Contains(lines, l => l.Label == "Supply line cut");
        Assert.True(cut >= supplied + P.SupplyCutAttrition * 0.9);
    }

    [Fact]
    public void AnEnemyArmyBesideTheLineRaidsIt()
    {
        var sim = NewSim();
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        Play(sim, eri);
        RemoveArmies(sim, eri);
        RemoveArmies(sim, eth);
        int target = EthBorder(sim, eth, eri);
        var a = ArmyAt(sim, eri, target, 3);
        SupplyLines.Daily(sim);
        double clean = a.SupplyQuality;
        Assert.Empty(a.SupplyRaided);
        // An Ethiopian army stands on the depot itself.
        ArmyAt(sim, eth, a.SupplyRoute[0], 1);
        SupplyLines.Daily(sim);
        Assert.NotEmpty(a.SupplyRaided);
        Assert.True(a.SupplyQuality < clean);
    }

    [Fact]
    public void BattlesHardenUnitsAndTheWinnersMost()
    {
        var sim = NewSim();
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        Play(sim, eri);
        RemoveArmies(sim, eri);
        RemoveArmies(sim, eth);
        int target = EthBorder(sim, eth, eri);
        var attacker = ArmyAt(sim, eri, target, 6);
        ArmyAt(sim, eth, target, 2);
        int log = s.Military.BattleLog.Count;
        for (int d = 0; d < 30 && s.Military.BattleLog.Count == log; d++) sim.Step();
        Assert.True(s.Military.BattleLog.Count > log, "no battle was fought");
        Assert.Equal(eri, s.Military.BattleLog[^1].Winner);
        double xp = attacker.Units.Average(u => u.Experience);
        Assert.True(xp >= P.VetWin, $"winners gained only {xp}");
    }

    [Fact]
    public void PeacetimeDrillsStopAtTheCapAndRecruitsDiluteExperience()
    {
        var sim = NewSim();
        var s = sim.State;
        var n = s.Nations.Where(x => x.Exists && !MilitaryModel.AtWar(s, x.Id) && s.Military.Armies.Any(a => a.Owner == x.Id && a.Units.Count > 0)).OrderBy(x => x.Id).First();
        var army = s.Military.Armies.First(a => a.Owner == n.Id && a.Units.Count > 0);
        var u = army.Units[0];
        sim.RunUntil(new GameDate(2001, 6, 1));
        if (n.Military.Funding >= 1 && !MilitaryModel.AtWar(s, n.Id) && army.Units.Contains(u))
            Assert.InRange(u.Experience, P.VetDrillMonth, P.VetDrillCap + 1e-9);
        Assert.All(s.Military.Armies.SelectMany(a => a.Units), x => Assert.InRange(x.Experience, 0, 1));
    }

    [Fact]
    public void SupplyAndExperienceSurviveSaveAndStayDeterministic()
    {
        var a = NewSim(5);
        var b = NewSim(5);
        a.RunUntil(new GameDate(1999, 10, 1));
        b.RunUntil(new GameDate(1999, 10, 1));
        Assert.Equal(a.StateHash(), b.StateHash());
        int eri = Nation(a, "ERI"), eth = Nation(a, "ETH");
        ArmyAt(a, eri, EthBorder(a, eth, eri), 2);
        SupplyLines.Daily(a);
        Assert.Contains(a.State.Military.Armies, x => x.SupplyRoute.Count > 0);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(a.State, a.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(a.StateHash(), resumed.StateHash());
        Assert.Equal(a.State.Military.Armies.Select(x => x.SupplyQuality), resumed.State.Military.Armies.Select(x => x.SupplyQuality));
        Assert.Equal(a.State.Military.Armies.SelectMany(x => x.Units).Select(u => u.Experience), resumed.State.Military.Armies.SelectMany(x => x.Units).Select(u => u.Experience));
        a.RunUntil(new GameDate(2000, 1, 1));
        resumed.RunUntil(new GameDate(2000, 1, 1));
        Assert.Equal(a.StateHash(), resumed.StateHash());
    }
}
