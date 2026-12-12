using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;

namespace Meridian.Sim.Tests;

public class NavalTests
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

    /// <summary>Removes a nation's fleets and shipyard and stops it building more (no naval budget).</summary>
    private static void NoNavy(Simulation sim, int nation)
    {
        foreach (var f in sim.State.Military.Fleets.Where(f => f.Owner == nation).ToList()) Naval.RemoveFleet(sim, f);
        var n = sim.State.Nation(nation);
        n.Military.Shipyard.Clear();
        n.Economy.Military = 0;
    }

    private static FleetState FleetAt(Simulation sim, int nation, int zone, string type, int count)
    {
        var f = Naval.NewFleet(sim, nation, zone);
        for (int i = 0; i < count; i++) f.Ships.Add(Naval.NewShip(sim, Cat.Ship(type)));
        MilitaryModel.Touch(sim.State);
        return f;
    }

    private static ArmyState ArmyAt(Simulation sim, int nation, int province, int infantry)
    {
        var a = MilitaryActions.NewArmy(sim, nation, province);
        for (int i = 0; i < infantry; i++) a.Units.Add(MilitaryActions.NewUnit(sim, sim.State.Nation(nation), Cat.Unit("infantry")));
        MilitaryModel.Touch(sim.State);
        return a;
    }

    /// <summary>The US at war with Cuba, played by the test; Cuba has no navy and no armies.</summary>
    private static (Simulation Sim, int Usa, int Cuba) UsaCuba(ulong seed = 1)
    {
        var sim = NewSim(seed);
        int usa = Nation(sim, "USA"), cub = Nation(sim, "CUB");
        Play(sim, usa);
        NoNavy(sim, cub);
        foreach (var a in sim.State.Military.Armies.Where(a => a.Owner == cub).ToList()) MilitaryActions.RemoveArmy(sim, a);
        sim.State.Nation(cub).Military.Training.Clear();
        MilitaryActions.DeclareWar(sim, usa, cub, "none");
        return (sim, usa, cub);
    }

    /// <summary>The US coastal province nearest Cuba's capital.</summary>
    private static int Florida(Simulation sim, int usa, int cub)
    {
        int cap = sim.State.Nation(cub).Capital;
        return sim.State.Provinces.Where(p => p.Owner == usa && sim.Map.Province(p.Id).SeaNeighbors.Count > 0)
            .OrderBy(p => Politics.PoliticsModel.DistanceKm(sim.Map, p.Id, cap)).First().Id;
    }

    [Fact]
    public void CoastalNationsStartWithNaviesAndLandlockedOnesWithout()
    {
        var sim = NewSim();
        var s = sim.State;
        foreach (var code in new[] { "USA", "CHN", "GBR", "IND", "JPN" })
        {
            int n = Nation(sim, code);
            Assert.True(s.Military.Fleets.Where(f => f.Owner == n).Sum(f => f.Ships.Count) >= 5, $"{code} has no navy");
        }
        foreach (var code in new[] { "CHE", "AUT", "BOL" })
        {
            int n = Nation(sim, code);
            Assert.Equal(0, Naval.HomeZone(sim, s.Nation(n)));
            Assert.DoesNotContain(s.Military.Fleets, f => f.Owner == n);
        }
        // Funding never starts short, and every fleet stands in a real sea zone.
        Assert.All(s.Nations.Where(n => n.Exists), n => Assert.True(n.Military.NavyFunding >= 0.99, n.Name));
        Assert.All(s.Military.Fleets, f => Assert.InRange(f.Location, 1, sim.Map.SeaZones.Count));
    }

    [Fact]
    public void SeaRoutesConnectTheOceans()
    {
        var sim = NewSim();
        var geo = SeaGeometry.For(sim.Map);
        int a = Naval.HomeZone(sim, sim.State.Nation(Nation(sim, "USA")));
        int b = Naval.HomeZone(sim, sim.State.Nation(Nation(sim, "JPN")));
        var r = geo.Route(a, b);
        Assert.NotNull(r);
        Assert.Equal(b, r![^1]);
        Assert.True(geo.Km(a, b) > 5000 && geo.Km(a, b) < 25000);
        for (int i = 1; i < r.Count; i++) Assert.Contains(r[i], geo.Adjacent(r[i - 1]));
    }

    [Fact]
    public void FleetsSailToTheirOrders()
    {
        var sim = NewSim();
        int usa = Nation(sim, "USA");
        Play(sim, usa);
        var f = sim.State.Military.Fleets.First(x => x.Owner == usa);
        int target = SeaGeometry.For(sim.Map).Adjacent(SeaGeometry.For(sim.Map).Adjacent(f.Location)[0]).First(z => z != f.Location);
        Assert.NotNull(new MoveFleetCommand { Nation = usa, Fleet = f.Id, Zone = 0 }.Validate(sim));
        Assert.NotNull(new MoveFleetCommand { Nation = Nation(sim, "GBR"), Fleet = f.Id, Zone = target }.Validate(sim));
        sim.Enqueue(new MoveFleetCommand { Nation = usa, Fleet = f.Id, Zone = target });
        for (int d = 0; d < 30 && f.Location != target; d++) sim.Step();
        Assert.Equal(target, f.Location);
        Assert.Empty(f.Path);
    }

    [Fact]
    public void SeaBattleSinksShipsAndTheLoserRetreats()
    {
        var (sim, usa, cub) = UsaCuba();
        var s = sim.State;
        int zone = sim.Map.Province(s.Nation(cub).Capital).SeaNeighbors.Min();
        var ours = FleetAt(sim, usa, zone, "destroyer", 6);
        var theirs = FleetAt(sim, cub, zone, "patrol", 3);
        var w = MilitaryModel.WarBetween(s, usa, cub)!;
        double before = w.BattleScore;
        for (int d = 0; d < 5 && theirs.Ships.Count > 0 && !theirs.Retreating; d++) sim.Step();
        Assert.True(theirs.Ships.Count < 3 || theirs.Retreating, "the weaker fleet lost ships or retreated");
        Assert.True(s.Military.ShipsSunk > 0 || theirs.Retreating);
        Assert.True(ours.Ships.Count == 6, "six destroyers beat three patrol boats without loss");
        if (s.Military.ShipsSunk > 0) Assert.True(w.BattleScore > before);
    }

    [Fact]
    public void EnemyFleetsBlockadePortsAndCutTrade()
    {
        var (sim, usa, cub) = UsaCuba();
        var s = sim.State;
        int cap = s.Nation(cub).Capital;
        int zone = sim.Map.Province(cap).SeaNeighbors.Min();
        FleetAt(sim, usa, zone, "destroyer", 4);
        Naval.Blockades(sim);
        Assert.True(s.Province(cap).Blockaded || sim.Map.SeaZone(zone).CoastalProvinces.Any(p => s.Province(p).Blockaded));
        Assert.True(s.Nation(cub).Military.Blockade > 0);
        Assert.Equal(0, s.Nation(usa).Military.Blockade);

        // The same game without the blockade trades more.
        var (free, _, _) = UsaCuba();
        sim.RunUntil(new GameDate(1999, 4, 1));
        free.RunUntil(new GameDate(1999, 4, 1));
        var blocked = s.Nation(cub).Trade;
        var open = free.State.Nation(cub).Trade;
        Assert.True(blocked.ImportValue + blocked.ExportValue < open.ImportValue + open.ExportValue,
            $"blockaded trade {blocked.ImportValue + blocked.ExportValue:0.000} vs free {open.ImportValue + open.ExportValue:0.000}");
        // A contesting fleet lifts the blockade.
        FleetAt(sim, cub, zone, "destroyer", 4);
        Naval.Blockades(sim);
        Assert.Equal(0, s.Nation(cub).Military.Blockade);
    }

    [Fact]
    public void AFleetInAStraitClosesTheChokepointToItsEnemies()
    {
        var sim = NewSim();
        var s = sim.State;
        int usa = Nation(sim, "USA"), irn = Nation(sim, "IRN"), jpn = Nation(sim, "JPN");
        Play(sim, usa);
        NoNavy(sim, irn);
        MilitaryActions.DeclareWar(sim, usa, irn, "none");
        int ci = sim.Map.Chokepoints.ToList().FindIndex(c => c.Id == "hormuz");
        FleetAt(sim, usa, sim.Map.Chokepoints[ci].SeaZones[0], "destroyer", 3);
        Naval.Blockades(sim);
        Assert.Contains(s.Military.ChokepointBlocks, b => b.Chokepoint == ci && b.Nation == usa);
        var masks = Naval.ChokepointMasks(s);
        Assert.NotEqual(0, masks[irn - 1] & (1 << ci));
        if (!MilitaryModel.AtWar(s, jpn, usa)) Assert.Equal(0, masks[jpn - 1] & (1 << ci));
    }

    [Fact]
    public void ArmiesCrossTheSeaWithTransportsAndLand()
    {
        var (sim, usa, cub) = UsaCuba();
        var s = sim.State;
        int fl = Florida(sim, usa, cub);
        FleetAt(sim, usa, sim.Map.Province(fl).SeaNeighbors.Min(), "transport", 2);
        var army = ArmyAt(sim, usa, fl, 3);
        int target = s.Nation(cub).Capital;
        Assert.Null(MilitaryModel.Path(sim, usa, fl, target)); // no land route
        Assert.Null(new MoveArmyCommand { Nation = usa, Army = army.Id, Province = target }.Validate(sim));
        sim.Enqueue(new MoveArmyCommand { Nation = usa, Army = army.Id, Province = target });
        Assert.Contains(MilitaryActions.MoveProblem(sim, army, target) is null ? Naval.Route(sim, army, target)! : new List<int>(), x => x < 0);
        for (int d = 0; d < 60 && s.Military.Landings == 0; d++) sim.Step();
        Assert.Equal(1, s.Military.Landings);
        Assert.False(army.AtSea);
        Assert.Equal(cub, s.Province(army.Location).Owner);
        Assert.True(army.LandedDay > 0);
        // While at sea the army is in no province.
        Assert.DoesNotContain(MilitaryModel.ArmiesIn(s, fl), x => x.AtSea);
    }

    [Fact]
    public void TooFewTransportsMeansNoCrossing()
    {
        var (sim, usa, cub) = UsaCuba();
        foreach (var f in sim.State.Military.Fleets.Where(f => f.Owner == usa)) f.Ships.RemoveAll(sh => Cat.Ships[sh.Type].Capacity > 0);
        MilitaryModel.Touch(sim.State);
        int fl = Florida(sim, usa, cub);
        var army = ArmyAt(sim, usa, fl, 3);
        Assert.NotNull(new MoveArmyCommand { Nation = usa, Army = army.Id, Province = sim.State.Nation(cub).Capital }.Validate(sim));
    }

    [Fact]
    public void EnemyFleetsCatchArmiesAtSea()
    {
        var (sim, usa, cub) = UsaCuba();
        var s = sim.State;
        int fl = Florida(sim, usa, cub);
        FleetAt(sim, usa, sim.Map.Province(fl).SeaNeighbors.Min(), "transport", 2);
        int target = s.Nation(cub).Capital;
        // Cuban warships hold every zone of the crossing (the US warships are elsewhere).
        foreach (int z in Naval.LegZones(sim, fl, target).Distinct())
        {
            foreach (var f in s.Military.Fleets.Where(f => f.Location == z && f.Owner == usa)) f.Ships.RemoveAll(sh => Cat.Ships[sh.Type].Attack > 0);
            FleetAt(sim, cub, z, "destroyer", 2);
        }
        var army = ArmyAt(sim, usa, fl, 3);
        sim.Enqueue(new MoveArmyCommand { Nation = usa, Army = army.Id, Province = target });
        for (int d = 0; d < 60 && s.Military.Intercepted == 0 && s.Military.Landings == 0; d++) sim.Step();
        Assert.Equal(1, s.Military.Intercepted);
        Assert.Equal(0, s.Military.Landings);
        Assert.False(army.AtSea);
        Assert.Equal(fl, army.Location);
        Assert.True(army.Units.Sum(u => u.Strength) < 3 * 0.6);
    }

    [Fact]
    public void CarriersSupportCoastalBattles()
    {
        var (sim, usa, cub) = UsaCuba();
        int fl = Florida(sim, usa, cub);
        Assert.Equal(0, Naval.AirSupport(sim, new[] { cub }, fl));
        FleetAt(sim, usa, sim.Map.Province(fl).SeaNeighbors.Min(), "carrier", 1);
        Assert.True(Naval.AirSupport(sim, new[] { usa }, fl) > 0);
        Assert.Equal(0, Naval.AirSupport(sim, new[] { cub }, fl));
    }

    [Fact]
    public void ShipsAreBuiltAndJoinTheHomeFleet()
    {
        var sim = NewSim();
        var s = sim.State;
        int usa = Nation(sim, "USA"), che = Nation(sim, "CHE");
        Play(sim, usa);
        s.Nation(usa).Economy.Treasury = 1000;
        Assert.NotNull(new BuildShipCommand { Nation = che, Type = "destroyer" }.Validate(sim)); // no coast
        Assert.NotNull(new BuildShipCommand { Nation = usa, Type = "battleship" }.Validate(sim));
        Assert.NotNull(new BuildShipCommand { Nation = usa, Type = "destroyer", Count = 0 }.Validate(sim));
        int before = s.Military.Fleets.Where(f => f.Owner == usa).Sum(f => f.Ships.Count);
        double treasury = s.Nation(usa).Economy.Treasury;
        sim.Enqueue(new BuildShipCommand { Nation = usa, Type = "destroyer", Count = 2 });
        sim.Step();
        Assert.Equal(2, s.Nation(usa).Military.Shipyard.Count);
        Assert.True(s.Nation(usa).Economy.Treasury < treasury);
        for (int d = 0; d <= Cat.Ships[Cat.Ship("destroyer")].BuildDays + 1; d++) sim.Step();
        Assert.Empty(s.Nation(usa).Military.Shipyard);
        Assert.Equal(before + 2, s.Military.Fleets.Where(f => f.Owner == usa).Sum(f => f.Ships.Count));
    }

    [Fact]
    public void AiKeepsItsNavyWithinBudget()
    {
        var sim = NewSim(2);
        sim.RunUntil(new GameDate(2001, 1, 1));
        var s = sim.State;
        foreach (var n in s.Nations.Where(n => n.Exists && n.Military.NavyBudget > 0 && !MilitaryModel.AtWar(s, n.Id)))
            Assert.True(n.Military.NavyUpkeep <= n.Military.NavyBudget * P.AiNavalDisbandOver + 1e-6, $"{n.Name}: upkeep {n.Military.NavyUpkeep} over budget {n.Military.NavyBudget}");
        Assert.True(s.Military.Fleets.Count > 50);
    }

    [Fact]
    public void SaveRoundTripWithFleetsAndArmiesAtSea()
    {
        var (sim, usa, cub) = UsaCuba(4);
        // A long crossing, so the army is still at sea when the game is saved: the mainland to Hawaii.
        var s = sim.State;
        int hawaii = s.Provinces.Where(p => p.Owner == usa && sim.Map.Province(p.Id).Lon < -150 && sim.Map.Province(p.Id).Lat < 30).First().Id;
        int coast = s.Provinces.Where(p => p.Owner == usa && sim.Map.Province(p.Id).SeaNeighbors.Count > 0 && sim.Map.Province(p.Id).Lon > -125 && sim.Map.Province(p.Id).Lon < -115)
            .OrderBy(p => Politics.PoliticsModel.DistanceKm(sim.Map, p.Id, hawaii)).First().Id;
        FleetAt(sim, usa, sim.Map.Province(coast).SeaNeighbors.Min(), "transport", 2);
        var army = ArmyAt(sim, usa, coast, 2);
        sim.Enqueue(new MoveArmyCommand { Nation = usa, Army = army.Id, Province = hawaii });
        for (int d = 0; d < 30 && !army.AtSea; d++) sim.Step();
        Assert.True(army.AtSea);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        Assert.Contains(resumed.State.Military.Armies, a => a.AtSea);
        sim.RunUntil(new GameDate(1999, 6, 1));
        resumed.RunUntil(new GameDate(1999, 6, 1));
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

    [Fact]
    public void PresentationShowsFleetsAndTheNavy()
    {
        var (sim, usa, cub) = UsaCuba();
        int zone = sim.Map.Province(sim.State.Nation(cub).Capital).SeaNeighbors.Min();
        FleetAt(sim, usa, zone, "destroyer", 4);
        sim.RunUntil(new GameDate(1999, 3, 2));
        var snap = new Presentation.SnapshotBuilder(sim).Build(true, 1);
        Assert.NotNull(snap.MilitaryWorld);
        Assert.False(snap.MilitaryWorld!.Fleets.IsDefaultOrEmpty);
        Assert.NotEmpty(snap.MilitaryWorld.Blockaded);
        var navy = snap.PlayerMilitary!.Navy!;
        Assert.Equal(Cat.Ships.Count, navy.ShipTypes.Length);
        Assert.NotEmpty(navy.Fleets);
        Assert.Contains(navy.Fleets, f => f.Blockading > 0);
        Assert.True(navy.Capacity > 0);
        Assert.Contains(snap.Outliner, o => o.Key == "fleets");
    }
}
