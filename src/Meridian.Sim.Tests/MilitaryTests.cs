using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Economy;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Tests;

public class MilitaryTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static MilitaryCatalog Cat => MilitaryCatalog.For(TestContent.Load());
    private static MilitaryParams P => MilitaryParams.For(TestContent.Load());
    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;

    private static void StepDays(Simulation sim, int days)
    {
        for (int i = 0; i < days; i++) sim.Step();
    }

    /// <summary>Makes a nation the player's, so the military AI leaves its armies where a test puts them.</summary>
    private static void Play(Simulation sim, int nation)
    {
        sim.Enqueue(new SetPlayerNationCommand { Nation = nation });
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

    /// <summary>A province of <paramref name="owner"/> bordering <paramref name="other"/>'s land, not the capital.</summary>
    private static (int Theirs, int Ours) BorderPair(Simulation sim, int owner, int other)
    {
        var s = sim.State;
        foreach (var pr in s.Provinces.Where(x => x.Owner == owner && x.Id != s.Nation(owner).Capital).OrderBy(x => x.Id))
            foreach (var nb in sim.Map.Province(pr.Id).Neighbors)
                if (s.Provinces[nb - 1].Owner == other) return (pr.Id, nb);
        throw new InvalidOperationException("no border");
    }

    [Fact]
    public void StartingArmiesAndTheWarUnderWay()
    {
        var sim = NewSim();
        var s = sim.State;
        int infantry = Cat.Units[Cat.Unit("infantry")].Manpower;
        // Every nation with the manpower for a unit fields one; the big ones field many.
        foreach (var n in s.Nations.Where(n => n.Exists && n.Military.ManpowerMax >= 2 * infantry && n.Economy.Gdp > 5))
            Assert.True(MilitaryModel.UnitCount(s, n.Id) > 0, $"{n.Name} has no army");
        Assert.True(MilitaryModel.UnitCount(s, Nation(sim, "USA")) >= 20);
        Assert.True(MilitaryModel.AtWar(s, Nation(sim, "ERI"), Nation(sim, "ETH")));
        // Funding never starts short.
        Assert.All(s.Nations.Where(n => n.Exists), n => Assert.True(n.Military.Funding >= 0.99, n.Name));
    }

    [Fact]
    public void SaveRoundTripWithArmiesAndWars()
    {
        var sim = NewSim(3);
        sim.RunUntil(new GameDate(1999, 9, 1));
        Assert.NotEmpty(sim.State.Military.Armies);
        Assert.NotEmpty(sim.State.Military.Wars.Concat<object>(sim.State.Military.History));
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        sim.RunUntil(new GameDate(2000, 3, 1));
        resumed.RunUntil(new GameDate(2000, 3, 1));
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

    [Fact]
    public void WarIsDeterministic()
    {
        var a = NewSim(4);
        var b = NewSim(4);
        a.RunUntil(new GameDate(2001, 1, 1));
        b.RunUntil(new GameDate(2001, 1, 1));
        Assert.Equal(a.StateHash(), b.StateHash());
        Assert.Equal(a.State.Military.BattleLog.Count, b.State.Military.BattleLog.Count);
    }

    [Fact]
    public void BattlesResolveAndTheLoserRetreats()
    {
        var sim = NewSim();
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        Play(sim, eri);
        RemoveArmies(sim, eri);
        RemoveArmies(sim, eth);
        var (theirs, _) = BorderPair(sim, eth, eri);
        var attacker = ArmyAt(sim, eri, theirs, 6);
        var defender = ArmyAt(sim, eth, theirs, 2);
        int log = s.Military.BattleLog.Count;
        for (int d = 0; d < 30 && s.Military.BattleLog.Count == log; d++) sim.Step();
        Assert.True(s.Military.BattleLog.Count > log, "no battle was fought");
        var r = s.Military.BattleLog[^1];
        Assert.Equal(eri, r.Winner);
        Assert.True(r.LoserLosses > 0);
        // The loser left the province (retreated or was destroyed).
        var d2 = MilitaryModel.Army(s, defender.Id);
        Assert.True(d2 is null || d2.Location != theirs || d2.Retreating);
        Assert.NotNull(MilitaryModel.Army(s, attacker.Id));
    }

    [Fact]
    public void OccupationFlipsControlAndCountsInWarscore()
    {
        var sim = NewSim();
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        Play(sim, eri);
        RemoveArmies(sim, eth);
        var (theirs, _) = BorderPair(sim, eth, eri);
        ArmyAt(sim, eri, theirs, 4);
        var w = MilitaryModel.WarBetween(s, eri, eth)!;
        double before = MilitaryModel.Warscore(sim, w).Total;
        for (int d = 0; d < 120 && s.Provinces[theirs - 1].Controller != eri; d++) sim.Step();
        Assert.Equal(eri, s.Provinces[theirs - 1].Controller);
        Assert.Equal(eth, s.Provinces[theirs - 1].Owner);
        Assert.True(MilitaryModel.Warscore(sim, w).Total > before);
    }

    [Fact]
    public void DeclaringWarCallsTheDefendersAllies()
    {
        var sim = NewSim();
        var s = sim.State;
        var land = Diplomacy.DiplomacyActions.LandSet(sim);
        foreach (var t in s.Diplomacy.Treaties.Where(t => t.Kind == "alliance").ToList())
        {
            int target = t.A, ally = t.B;
            var attacker = s.Nations.FirstOrDefault(n => n.Exists && n.Id != target && n.Id != ally && Diplomacy.DiplomacyActions.Touching(land, n.Id, target)
                && !Diplomacy.DiplomacyModel.Allied(s, n.Id, target) && !Diplomacy.DiplomacyModel.Allied(s, n.Id, ally)
                && !MilitaryModel.AtWar(s, n.Id) && !MilitaryModel.AtWar(s, target) && !MilitaryModel.AtWar(s, ally));
            if (attacker is null) continue;
            double legitimacy = attacker.Politics.Legitimacy;
            var w = MilitaryActions.DeclareWar(sim, attacker.Id, target, "none");
            Assert.Contains(target, w.Defenders);
            Assert.Contains(attacker.Id, w.Attackers);
            Assert.True(w.Defenders.Contains(ally) || s.Military.Events.Any(e => e.Kind == "declined" && e.A == ally));
            Assert.True(attacker.Politics.Legitimacy < legitimacy, "a war without cause costs legitimacy");
            Assert.NotNull(MilitaryModel.WarProblem(sim, attacker.Id, target, "none")); // already at war
            return;
        }
        Assert.Fail("no alliance to test");
    }

    [Fact]
    public void PeaceCedesProvincesWithTruceAndAggressiveExpansion()
    {
        var sim = NewSim();
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        var (theirs, _) = BorderPair(sim, eth, eri);
        s.Provinces[theirs - 1].Controller = eri;
        MilitaryModel.Touch(s);
        var w = MilitaryModel.WarBetween(s, eri, eth)!;
        var terms = new List<PeaceTerm> { new() { Kind = "province", Province = theirs } };
        Assert.Null(MilitaryModel.TermsProblem(sim, w, eri, terms));
        // The capital can never be demanded.
        Assert.NotNull(MilitaryModel.TermsProblem(sim, w, eri, new List<PeaceTerm> { new() { Kind = "province", Province = s.Nation(eth).Capital } }));
        // Ceded land carries its part of the loser's debt, by output.
        var (loser, winner) = (s.Nation(eth).Economy, s.Nation(eri).Economy);
        double carried = loser.Debt * s.Provinces[theirs - 1].Gdp / s.Provinces.Where(x => x.Owner == eth).Sum(x => x.Gdp);
        double left = loser.Debt - carried, taken = winner.Debt + carried;
        Assert.True(carried > 0);
        MilitaryActions.MakePeace(sim, w, eri, terms);
        Assert.Equal(eri, s.Provinces[theirs - 1].Owner);
        Assert.Equal(left, loser.Debt, 6);
        Assert.Equal(taken, winner.Debt, 6);
        Assert.False(MilitaryModel.AtWar(s, eri, eth));
        Assert.True(MilitaryModel.HasTruce(s, eri, eth));
        Assert.NotNull(MilitaryModel.WarProblem(sim, eri, eth, "rival"));
        Assert.Contains(s.Diplomacy.Modifiers, m => m.To == eri && m.Kind == "aggression" && m.Value < 0);
        Assert.Single(s.Military.History, h => h.Attacker == eri && h.Defender == eth);
    }

    [Fact]
    public void DisarmamentCapsTheMilitaryBudget()
    {
        var sim = NewSim();
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        var w = MilitaryModel.WarBetween(s, eri, eth)!;
        MilitaryActions.MakePeace(sim, w, eri, new List<PeaceTerm> { new() { Kind = "disarm" } });
        var e = s.Nation(eth).Economy;
        var cmd = new SetBudgetCommand { Nation = eth, TaxRate = e.TaxRate, Military = P.DisarmCap * 3, Development = e.Development, Research = e.Research, Social = e.Social };
        Assert.NotNull(cmd.Validate(sim));
        cmd.Military = P.DisarmCap;
        Assert.Null(cmd.Validate(sim));
    }

    [Fact]
    public void AiKeepsItsArmyWithinBudget()
    {
        var sim = NewSim(2);
        // A nation may lose its last army in combat before the budget sample.
        // Require evidence it actually fielded troops before allowing that exception.
        var fielded = new HashSet<int>();
        while (sim.State.Clock.Date < new GameDate(2001, 1, 1))
        {
            if (sim.State.Clock.Date.Day == 1)
                foreach (var army in sim.State.Military.Armies)
                    if (army.Units.Count > 0) fielded.Add(army.Owner);
            sim.Step();
        }
        foreach (var n in sim.State.Nations.Where(n => n.Exists && n.Id != sim.State.PlayerNation && n.Military.Budget > 5 && n.Military.ManpowerMax > 50000))
        {
            Assert.True(n.Military.Upkeep <= n.Military.Budget * P.AiDisbandOver + 1e-9, $"{n.Name} upkeep {n.Military.Upkeep} budget {n.Military.Budget}");
            Assert.True(MilitaryModel.UnitCount(sim.State, n.Id) > 0 ||
                (fielded.Contains(n.Id) && n.Military.LossesTotal > 0), n.Name);
        }
    }

    [Fact]
    public void RecruitsTrainAndJoinAtTheCapital()
    {
        var sim = NewSim();
        var s = sim.State;
        int usa = Nation(sim, "USA");
        Play(sim, usa);
        int before = MilitaryModel.UnitCount(s, usa);
        var cmd = new RecruitCommand { Nation = usa, Type = "infantry", Count = 2 };
        Assert.Null(cmd.Validate(sim));
        sim.Enqueue(cmd);
        sim.Step();
        Assert.Equal(2, s.Nation(usa).Military.Training.Count);
        StepDays(sim, P.TrainingDays + 1);
        Assert.Empty(s.Nation(usa).Military.Training);
        Assert.Equal(before + 2, MilitaryModel.UnitCount(s, usa));
        Assert.Contains(s.Military.Armies, a => a.Owner == usa && a.Location == s.Nation(usa).Capital);
    }

    [Fact]
    public void CommandsValidate()
    {
        var sim = NewSim();
        var s = sim.State;
        int usa = Nation(sim, "USA"), eri = Nation(sim, "ERI");
        var foreign = s.Military.Armies.First(a => a.Owner != usa);
        var mine = s.Military.Armies.First(a => a.Owner == usa);
        Assert.NotNull(new MoveArmyCommand { Nation = usa, Army = foreign.Id, Province = mine.Location }.Validate(sim));
        Assert.NotNull(new RecruitCommand { Nation = usa, Type = "infantry", Count = 100000 }.Validate(sim));
        Assert.NotNull(new RecruitCommand { Nation = usa, Type = "dragoons", Count = 1 }.Validate(sim));
        Assert.NotNull(new DeclareWarCommand { Nation = usa, Target = usa, Cb = "none" }.Validate(sim));
        Assert.NotNull(new OfferPeaceCommand { Nation = usa, War = 999, Terms = { new PeaceTerm { Kind = "white" } } }.Validate(sim));
        Assert.NotNull(new LeaveWarCommand { Nation = usa, War = MilitaryModel.WarsOf(s, eri)[0] }.Validate(sim));
        Assert.NotNull(new SplitArmyCommand { Nation = usa, Army = foreign.Id }.Validate(sim));
        // Moving across the sea is refused without a fleet to carry the army.
        s.Military.Fleets.RemoveAll(f => f.Owner == usa);
        MilitaryModel.Touch(s);
        int overseas = s.Provinces.First(p => p.Owner == Nation(sim, "AUS")).Id;
        Assert.NotNull(new MoveArmyCommand { Nation = usa, Army = mine.Id, Province = overseas }.Validate(sim));
        int home = s.Provinces.First(p => p.Owner == usa && p.Id != mine.Location && MilitaryModel.Path(sim, usa, mine.Location, p.Id) is not null).Id;
        Assert.Null(new MoveArmyCommand { Nation = usa, Army = mine.Id, Province = home }.Validate(sim));
    }

    [Fact]
    public void PresentationShowsArmiesWarsAndThePeaceScreen()
    {
        var sim = NewSim();
        int eri = Nation(sim, "ERI");
        Play(sim, eri);
        var snap = new SnapshotBuilder(sim).Build(true, 1);
        Assert.NotNull(snap.MilitaryWorld);
        Assert.NotEmpty(snap.MilitaryWorld!.Armies);
        Assert.NotEmpty(snap.MilitaryWorld.Wars);
        Assert.Equal(sim.State.Provinces.Count, snap.MilitaryWorld.Supply.Length);
        // The bulk supply map matches the per-province rule.
        foreach (var pr in sim.State.Provinces.Where((_, i) => i % 37 == 0))
            Assert.Equal(MilitaryModel.SupplyLimit(sim, eri, pr.Id), snap.MilitaryWorld.Supply[pr.Id - 1], 9);
        var pm = snap.PlayerMilitary!;
        var war = Assert.Single(pm.Wars);
        Assert.True(war.Leader);
        Assert.NotEmpty(war.Terms);
        Assert.Contains(snap.TopBar, t => t.Key == "army");
        Assert.NotEmpty(pm.UnitTypes);
    }

    [Fact]
    public void GlobalWarPeruWithoutCause()
    {
        var sim = NewSim();
        int usa = Nation(sim, "USA"), peru = Nation(sim, "PER");
        Play(sim, usa);
        var rows = MilitaryPresentation.Targets(sim, usa);
        Assert.Equal(sim.State.Nations.Count(n => n.Exists && n.Id != usa), rows.Length);
        var row = rows.Single(t => t.Nation == peru);
        Assert.Null(row.Problem);
        Assert.NotNull(row.ConflictProblem);
        Assert.Contains("none", row.Cbs);
        var command = new DeclareWarCommand { Nation = usa, Target = peru, Cb = "none" };
        Assert.Null(command.Validate(sim));
        var before = sim.State.Nation(usa).Politics.Legitimacy;
        command.Apply(sim);
        Assert.True(MilitaryModel.AtWar(sim.State, usa, peru));
        Assert.Equal(Math.Max(0, before + Cat.Cb("none")!.Legitimacy), sim.State.Nation(usa).Politics.Legitimacy, 6);
        Assert.NotNull(command.Validate(sim));
        Assert.NotNull(MilitaryPresentation.Targets(sim, usa).Single(t => t.Nation == peru).Problem);
    }

    [Fact]
    public void GlobalWarPeruTemporaryClaim()
    {
        var sim = NewSim();
        int usa = Nation(sim, "USA"), peru = Nation(sim, "PER");
        Play(sim, usa);
        var cmd = new DeclareWarCommand { Nation = usa, Target = peru, Cb = "claim" };
        Assert.NotNull(cmd.Validate(sim));
        var us = sim.State.Nation(usa);
        var builder = new SnapshotBuilder(sim);
        var first = builder.Build(true, 1);
        Assert.Contains(first.PlayerDiplomacy!.Nations, n => n.Id == peru);
        Assert.False(first.Intelligence[peru].NetworkReady);
        var network = new Meridian.Sim.Intelligence.IntelligenceCommand { Nation = usa, Target = peru, Action = Meridian.Sim.Intelligence.Mission.Network };
        Assert.Null(network.Validate(sim));
        network.Apply(sim);
        Assert.Equal(peru, us.Agency.Focus);
        var desk = new Meridian.Sim.Intelligence.Desk(sim, usa, peru);
        // Seed a mature network to isolate the declaration path from monthly AI actions.
        us.Agency.Networks[peru] = desk.Required;
        Assert.True(builder.Build(true, 1).Intelligence[peru].NetworkReady);
        us.Agency.Claims[peru] = sim.State.Clock.Date.DayNumber + 1;
        sim.State.Diplomacy.Revision++;
        Assert.Contains("claim", builder.Build(true, 1).PlayerMilitary!.Targets.Single(t => t.Nation == peru).Cbs);
        Assert.Null(cmd.Validate(sim));
        sim.Step();
        Assert.DoesNotContain("claim", builder.Build(true, 1).PlayerMilitary!.Targets.Single(t => t.Nation == peru).Cbs);
        Assert.NotNull(cmd.Validate(sim));
        us.Agency.Claims[peru] = sim.State.Clock.Date.DayNumber + 30;
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        Assert.True(MilitaryModel.AtWar(sim.State, usa, peru));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GlobalWarCapitalSettlement(bool all)
    {
        var sim = NewSim();
        var s = sim.State;
        // Only a small nation can be taken whole, and one that is not already at war.
        int usa = Nation(sim, "USA"), peru = Nation(sim, all ? "URY" : "PER");
        Play(sim, usa);
        var w = MilitaryActions.DeclareWar(sim, usa, peru, "none");
        var cap = s.Nation(peru).Capital;
        var terms = new List<PeaceTerm>();
        foreach (var p in s.Provinces.Where(p => p.Owner == peru && (all || p.Id == cap)))
        {
            p.Controller = usa;
            terms.Add(new PeaceTerm { Kind = "province", Province = p.Id });
        }
        w.Warscore = 100;
        Assert.Null(MilitaryModel.TermsProblem(sim, w, usa, terms));
        Assert.True(MilitaryModel.PeaceAcceptance(sim, w, usa, terms).Accept);
        MilitaryActions.MakePeace(sim, w, usa, terms);
        Assert.Equal(usa, s.Province(cap).Owner);
        Assert.Equal(!all, s.Nation(peru).Exists);
        if (!all) Assert.Equal(peru, s.Province(s.Nation(peru).Capital).Owner);
        else Assert.DoesNotContain(s.Provinces, p => p.Owner == peru);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(s, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        StepDays(sim, 35);
        StepDays(resumed, 35);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

}
