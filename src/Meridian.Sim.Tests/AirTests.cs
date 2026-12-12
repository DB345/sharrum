using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;

namespace Meridian.Sim.Tests;

public class AirTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static MilitaryCatalog Cat => MilitaryCatalog.For(TestContent.Load());
    private static MilitaryParams P => MilitaryParams.For(TestContent.Load());
    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;

    private static void Play(Simulation sim, int nation)
    {
        sim.Enqueue(new SetPlayerNationCommand { Nation = nation });
        sim.Step();
    }

    /// <summary>Removes a nation's air wings, navy and squadrons in the works, and stops it building more (no military budget).</summary>
    private static void Disarm(Simulation sim, int nation)
    {
        foreach (var w in sim.State.Military.AirWings.Where(w => w.Owner == nation).ToList()) Air.RemoveWing(sim, w);
        foreach (var f in sim.State.Military.Fleets.Where(f => f.Owner == nation).ToList()) Naval.RemoveFleet(sim, f);
        foreach (var a in sim.State.Military.Armies.Where(a => a.Owner == nation).ToList()) MilitaryActions.RemoveArmy(sim, a);
        var n = sim.State.Nation(nation);
        n.Military.Hangar.Clear();
        n.Military.Shipyard.Clear();
        n.Military.Training.Clear();
        n.Economy.Military = 0;
    }

    private static AirWingState WingAt(Simulation sim, int nation, string type, int size, int baseProvince, string mission = "none", int region = 0)
    {
        var w = Air.NewWing(sim, nation, Cat.AirType(type), baseProvince, size);
        w.Mission = mission;
        w.Region = region;
        MilitaryModel.Touch(sim.State);
        return w;
    }

    private static ArmyState ArmyAt(Simulation sim, int nation, int province, int infantry)
    {
        var a = MilitaryActions.NewArmy(sim, nation, province);
        for (int i = 0; i < infantry; i++) a.Units.Add(MilitaryActions.NewUnit(sim, sim.State.Nation(nation), Cat.Unit("infantry")));
        MilitaryModel.Touch(sim.State);
        return a;
    }

    /// <summary>The US (played by the test, so its wings take no AI orders) at war with a disarmed Cuba; returns a Florida base and Cuba's air region.</summary>
    private static (Simulation Sim, int Usa, int Cuba, int Florida, int Region) UsaCuba(ulong seed = 1)
    {
        var sim = NewSim(seed);
        int usa = Nation(sim, "USA"), cub = Nation(sim, "CUB");
        Play(sim, usa);
        Disarm(sim, cub);
        MilitaryActions.DeclareWar(sim, usa, cub, "none");
        int cap = sim.State.Nation(cub).Capital;
        int fl = sim.State.Provinces.Where(p => p.Owner == usa).OrderBy(p => Politics.PoliticsModel.DistanceKm(sim.Map, p.Id, cap)).First().Id;
        return (sim, usa, cub, fl, Air.RegionOf(sim, cap));
    }

    [Fact]
    public void NationsStartWithAirForcesAndFightersOnPatrol()
    {
        var sim = NewSim();
        var s = sim.State;
        foreach (var code in new[] { "USA", "CHN", "IND", "GBR", "RUS" })
        {
            int n = Nation(sim, code);
            var wings = s.Military.AirWings.Where(w => w.Owner == n).ToList();
            Assert.NotEmpty(wings);
            Assert.Contains(wings, w => Cat.Air[w.Type].Role == "fighter" && w.Mission == "superiority" && w.Region == Air.RegionOf(sim, s.Nation(n).Capital));
            Assert.All(wings, w => Assert.Equal(n, s.Province(w.Base).Controller));
        }
        // Unarmed 1999 reconnaissance drones are not built.
        Assert.DoesNotContain(s.Military.AirWings, w => Cat.Air[w.Type].Role == "drone");
        Assert.True(s.Military.AirWings.Select(w => w.Owner).Distinct().Count() >= P.AiAirFrontRegions);
    }

    [Fact]
    public void FightersWinTheSkyAndShootDownTheEnemy()
    {
        var (sim, usa, cub, fl, region) = UsaCuba();
        var s = sim.State;
        int cap = s.Nation(cub).Capital;
        var ours = WingAt(sim, usa, "fighter", 6, fl, "superiority", region);
        var theirs = WingAt(sim, cub, "fighter", 2, cap, "superiority", region);
        var w = MilitaryModel.WarBetween(s, usa, cub)!;
        double score = w.BattleScore;
        for (int d = 0; d < 10; d++) sim.Step();
        Assert.True(Air.Superiority(s, region, usa) > 0.6, $"US superiority {Air.Superiority(s, region, usa)}");
        Assert.True((Air.Contest(s, region, cub)?.Superiority ?? 0) < 0.4); // no contest once Cuba has nothing left in the air
        Assert.True(theirs.Strength < 0.7 || !s.Military.AirWings.Contains(theirs), "the outnumbered wing is shot up");
        Assert.True(ours.Strength > 0.8, "six squadrons beat two with light losses");
        Assert.True(s.Military.AircraftLost > 0);
        Assert.True(s.Military.AirWarDays > 0);
        Assert.True(w.BattleScore > score, "shooting down aircraft adds warscore to the attacker");
    }

    [Fact]
    public void SuperiorityAndCloseSupportHelpLandBattles()
    {
        var (sim, usa, cub, fl, region) = UsaCuba();
        var s = sim.State;
        int cap = s.Nation(cub).Capital;
        var us = ArmyAt(sim, usa, cap, 4);
        var them = ArmyAt(sim, cub, cap, 4);
        Assert.Equal(1, Air.BattleMultiplier(sim, new List<ArmyState> { us }, cap, 4), 6);
        WingAt(sim, usa, "fighter", 4, fl, "superiority", region);
        WingAt(sim, usa, "cas", 4, fl, "cas", region);
        Air.Daily(sim);
        double ours = Air.BattleMultiplier(sim, new List<ArmyState> { us }, cap, 4);
        double theirs = Air.BattleMultiplier(sim, new List<ArmyState> { them }, cap, 4);
        Assert.True(ours > 1.2, $"air superiority and close air support: x{ours}");
        Assert.True(ours <= (1 + P.AirSuperiorityBonus) * (1 + P.AirCasMax) + 1e-9);
        Assert.Equal(1, theirs, 6);
    }

    [Fact]
    public void UnescortedDroneStackLosesHeavilyAgainstAnArmy()
    {
        var (sim, usa, cub, fl, region) = UsaCuba();
        var s = sim.State;
        var cat = Cat;
        int cap = s.Nation(cub).Capital;
        var army = ArmyAt(sim, cub, cap, 4);
        // A drone stack alone in the province (its army lost, flying home), and the same drones flying with an army under our fighters.
        var alone = WingAt(sim, usa, "drone", 4, fl);
        alone.Location = cap;
        alone.ReadyDay = s.Clock.Date.DayNumber + 30;
        var escortArmy = ArmyAt(sim, usa, cap, 4);
        var escorted = WingAt(sim, usa, "drone", 4, fl);
        Air.Attach(sim, escorted, escortArmy);
        escorted.ReadyDay = 0;
        WingAt(sim, usa, "fighter", 4, fl, "superiority", region);
        double armyBefore = army.Units.Sum(u => u.Strength);
        for (int d = 0; d < 7; d++)
        {
            Air.Daily(sim);
            s.Military.AirWings.RemoveAll(w => w.Size == 0);
        }
        Assert.True(!s.Military.AirWings.Contains(alone) || alone.Strength < 0.3, $"alone: {alone.Strength}");
        Assert.True(s.Military.DronesLost >= 4 * 0.7);
        Assert.Contains(escorted, s.Military.AirWings);
        Assert.True(escorted.Strength > 0.8, $"escorted: {escorted.Strength}");
        Assert.True(army.Units.Sum(u => u.Strength) >= armyBefore - 1e-9, "the drones never hurt the army that hunted them");
        Assert.True(escortArmy.DroneStrike > 0);
        Assert.Equal("drone", cat.Air[escorted.Type].Role);
    }

    [Fact]
    public void BombingWrecksEnemyIndustryAndHeals()
    {
        var (sim, usa, cub, fl, region) = UsaCuba();
        var s = sim.State;
        int cap = s.Nation(cub).Capital;
        double supplyBefore = MilitaryModel.SupplyLimit(sim, cub, cap);
        var bombers = WingAt(sim, usa, "bomber", 4, fl, "bombing", region);
        Air.Daily(sim);
        Air.Bombing(sim);
        Assert.True(s.Province(cap).BombDamage > 0);
        Assert.True(s.Nation(cub).Military.Bombed > 0);
        Assert.True(MilitaryModel.SupplyLimit(sim, cub, cap) < supplyBefore);
        Assert.DoesNotContain(s.Provinces, p => p.BombDamage > 0 && !MilitaryModel.AtWar(s, usa, p.Controller));
        double hit = s.Province(cap).BombDamage;
        Air.Assign(sim, bombers, "none", 0);
        Air.Bombing(sim);
        Assert.True(s.Province(cap).BombDamage < hit, "damage heals once the bombing stops");
        Assert.True(s.Military.BombingMonths >= 1);
    }

    [Fact]
    public void InterdictionSlowsEnemyArmiesAndAirTransportsSupplyOurs()
    {
        var (sim, usa, cub, fl, region) = UsaCuba();
        var s = sim.State;
        int cap = s.Nation(cub).Capital;
        var them = ArmyAt(sim, cub, cap, 4);
        var us = ArmyAt(sim, usa, cap, 4);
        double speed = MilitaryModel.SpeedKm(sim, them, cap);
        double supply = MilitaryModel.SupplyLimit(sim, usa, cap);
        WingAt(sim, usa, "cas", 4, fl, "interdiction", region);
        WingAt(sim, usa, "transport", 3, fl, "supply", region);
        Air.Daily(sim);
        Assert.True(Air.InterdictionOn(sim, cub, cap) > 0);
        Assert.True(Air.InterdictionOn(sim, cub, cap) <= P.AirInterdictionMax);
        Assert.Equal(0, Air.InterdictionOn(sim, usa, cap));
        Assert.True(MilitaryModel.SpeedKm(sim, them, cap) < speed);
        Assert.Contains(MilitaryModel.Attrition(sim, them, cap).Lines, l => l.Label.Contains("interdiction"));
        Assert.True(MilitaryModel.SupplyLimit(sim, usa, cap) > supply);
        Assert.True(MilitaryModel.SpeedKm(sim, us, cap) > 0);
    }

    [Fact]
    public void OrdersAreCheckedForRangeTypeAndOwner()
    {
        var (sim, usa, cub, fl, region) = UsaCuba();
        var s = sim.State;
        var fighter = WingAt(sim, usa, "fighter", 2, fl);
        int far = Air.RegionOf(sim, s.Nation(Nation(sim, "AUS")).Capital);
        Assert.Null(new AirMissionCommand { Nation = usa, Wing = fighter.Id, Mission = "superiority", Region = region }.Validate(sim));
        Assert.NotNull(new AirMissionCommand { Nation = usa, Wing = fighter.Id, Mission = "superiority", Region = far }.Validate(sim)); // out of range
        Assert.NotNull(new AirMissionCommand { Nation = usa, Wing = fighter.Id, Mission = "bombing", Region = region }.Validate(sim)); // fighters do not bomb
        Assert.NotNull(new AirMissionCommand { Nation = cub, Wing = fighter.Id, Mission = "none" }.Validate(sim)); // not theirs
        var army = ArmyAt(sim, usa, fl, 2);
        Assert.NotNull(new AttachDronesCommand { Nation = usa, Wing = fighter.Id, Army = army.Id }.Validate(sim)); // only drones
        var drones = WingAt(sim, usa, "drone", 2, fl);
        Assert.Null(new AttachDronesCommand { Nation = usa, Wing = drones.Id, Army = army.Id }.Validate(sim));
        Assert.NotNull(new BuildAirCommand { Nation = usa, Type = "zeppelin" }.Validate(sim));
        Assert.NotNull(new BuildAirCommand { Nation = usa, Type = "fighter", Count = 0 }.Validate(sim));
        // Sending a wing beyond its base's reach rebases it nearer, and it flies nothing until it arrives.
        int west = s.Provinces.Where(p => p.Controller == usa).OrderBy(p => sim.Map.Province(p.Id).Lon).First().Id;
        var far1 = WingAt(sim, usa, "cas", 1, west);
        sim.Enqueue(new AirMissionCommand { Nation = usa, Wing = far1.Id, Mission = "cas", Region = region });
        sim.Step();
        Assert.NotEqual(west, far1.Base);
        Assert.True(far1.ReadyDay > s.Clock.Date.DayNumber);
        Assert.False(Air.Active(s, far1));
    }

    [Fact]
    public void DronesLeftWithoutTheirArmyFlyHome()
    {
        var (sim, usa, cub, fl, region) = UsaCuba();
        var s = sim.State;
        int cap = s.Nation(cub).Capital;
        var army = ArmyAt(sim, usa, cap, 2);
        var drones = WingAt(sim, usa, "drone", 2, fl);
        sim.Enqueue(new AttachDronesCommand { Nation = usa, Wing = drones.Id, Army = army.Id });
        sim.Step();
        Assert.Equal("attach", drones.Mission);
        Assert.Equal(cap, drones.Location);
        MilitaryActions.RemoveArmy(sim, army);
        sim.Step();
        Assert.Equal("none", drones.Mission);
        Assert.Equal(cap, drones.Location); // left behind, alone
        for (int d = 0; d < 10; d++) sim.Step();
        Assert.Equal(drones.Base, drones.Location);
    }

    [Fact]
    public void SquadronsAreBuiltAndJoinAWingAtTheCapital()
    {
        var sim = NewSim();
        var s = sim.State;
        int usa = Nation(sim, "USA");
        Play(sim, usa);
        s.Nation(usa).Economy.Treasury = 1000;
        int before = s.Military.AirWings.Where(w => w.Owner == usa).Sum(w => w.Size);
        sim.Enqueue(new BuildAirCommand { Nation = usa, Type = "fighter", Count = 2 });
        sim.Step();
        Assert.Equal(2, s.Nation(usa).Military.Hangar.Count);
        for (int d = 0; d <= Cat.Air[Cat.AirType("fighter")].BuildDays + 1; d++) sim.Step();
        Assert.Empty(s.Nation(usa).Military.Hangar);
        Assert.Equal(before + 2, s.Military.AirWings.Where(w => w.Owner == usa).Sum(w => w.Size));
        Assert.All(s.Military.AirWings.Where(w => w.Owner == usa), w => Assert.True(w.Size <= P.AirWingSize));
    }

    [Fact]
    public void AiKeepsItsAirForceWithinBudgetAndFightsInTheAir()
    {
        var sim = NewSim(2);
        sim.RunUntil(new GameDate(2003, 1, 1));
        var s = sim.State;
        foreach (var n in s.Nations.Where(n => n.Exists && n.Military.AirBudget > 0 && !MilitaryModel.AtWar(s, n.Id)))
            Assert.True(n.Military.AirUpkeep <= n.Military.AirBudget * P.AiAirDisbandOver + 1e-6, $"{n.Name}: upkeep {n.Military.AirUpkeep} over budget {n.Military.AirBudget}");
        Assert.True(s.Military.AirWings.Count > 50);
        Assert.True(s.Military.AirWarDays > 0);
    }

    [Fact]
    public void SaveRoundTripDuringAnAirWar()
    {
        var (sim, usa, cub, fl, region) = UsaCuba(3);
        var s = sim.State;
        int cap = s.Nation(cub).Capital;
        WingAt(sim, usa, "fighter", 3, fl, "superiority", region);
        WingAt(sim, cub, "fighter", 2, cap, "superiority", region);
        var army = ArmyAt(sim, usa, cap, 3);
        var drones = WingAt(sim, usa, "drone", 2, fl);
        Air.Attach(sim, drones, army);
        WingAt(sim, usa, "bomber", 2, fl, "bombing", region);
        sim.RunUntil(new GameDate(1999, 2, 3));
        Assert.NotEmpty(s.Military.AirContests);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        sim.RunUntil(new GameDate(1999, 5, 1));
        resumed.RunUntil(new GameDate(1999, 5, 1));
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

    [Fact]
    public void PresentationShowsTheAirForce()
    {
        var (sim, usa, cub, fl, region) = UsaCuba();
        WingAt(sim, usa, "fighter", 3, fl, "superiority", region);
        WingAt(sim, usa, "bomber", 2, fl, "bombing", region);
        sim.RunUntil(new GameDate(1999, 3, 2));
        var snap = new Presentation.SnapshotBuilder(sim).Build(true, 1);
        var air = snap.PlayerMilitary!.Air!;
        Assert.Equal(Cat.Air.Count, air.AirTypes.Length);
        Assert.Contains(air.Wings, w => w.Mission == "superiority" && w.Region == region && w.Superiority >= 0);
        Assert.Equal(sim.Map.Regions.Count, air.RegionSuperiority.Length);
        Assert.True(air.RegionSuperiority[region - 1] > 0.5);
        Assert.Equal(0, air.RegionReachKm[Air.RegionOf(sim, fl) - 1]);
        Assert.False(snap.MilitaryWorld!.AirWings.IsDefaultOrEmpty);
        Assert.False(snap.MilitaryWorld.Bombed.IsDefaultOrEmpty);
        Assert.Contains(snap.Outliner, o => o.Key == "air");
    }
}
