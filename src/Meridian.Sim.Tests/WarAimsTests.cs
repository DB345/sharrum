using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Tests;

/// <summary>War causes, lasting peace terms, annexation, ceasefire offers, fronts and the after-action report (Milestone 4).</summary>
public class WarAimsTests
{
    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;

    private static Simulation Quiet(ulong seed = 1)
    {
        var sim = Simulation.NewGame(TestContent.Load(), seed);
        sim.State.Military.Wars.Clear();
        sim.State.Military.Truces.Clear();
        MilitaryModel.Touch(sim.State);
        return sim;
    }

    /// <summary>A war the attacker has all but won: it holds every province of the defender.</summary>
    private static WarState Won(Simulation sim, int a, int d, string cb = "rival")
    {
        var s = sim.State;
        var w = MilitaryActions.DeclareWar(sim, a, d, cb);
        foreach (var x in w.Attackers.Where(x => x != a).ToList()) w.Attackers.Remove(x);
        foreach (var x in w.Defenders.Where(x => x != d).ToList()) w.Defenders.Remove(x);
        foreach (var p in s.Provinces.Where(p => p.Owner == d)) p.Controller = a;
        s.Military.Armies.RemoveAll(x => x.Owner == d);
        w.BattleScore = 40;
        w.TickScore = 40;
        MilitaryModel.Touch(s);
        return w;
    }

    private static List<PeaceTerm> T(params string[] kinds) => kinds.Select(k => new PeaceTerm { Kind = k }).ToList();

    [Fact]
    public void APuppetPaysTributeAndCannotStartWarsUntilItBreaksFree()
    {
        var sim = Quiet();
        var s = sim.State;
        int eth = Nation(sim, "ETH"), eri = Nation(sim, "ERI"), sdn = Nation(sim, "SDN");
        var w = Won(sim, eth, eri);
        Assert.Null(WarAims.Problem(sim, w, eth, eri, "puppet"));
        MilitaryActions.MakePeace(sim, w, eth, T("puppet"));
        Assert.Equal(eth, WarAims.Overlord(s, eri));
        Assert.Contains("puppet", MilitaryModel.WarBlocker(sim, eri, sdn));
        Assert.Contains("puppet", MilitaryModel.WarBlocker(sim, eth, eri));
        for (int i = 0; i < 40; i++) sim.Step();
        Assert.NotNull(WarAims.Find(s, "puppet", eri, eth));

        s.PlayerNation = eri;
        var cmd = new BreakSettlementCommand { Nation = eri, Target = eth, Kind = "puppet" };
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        Assert.Equal(0, WarAims.Overlord(s, eri));
        Assert.NotNull(cmd.Validate(sim));
    }

    [Fact]
    public void ADemilitarizedBorderKeepsTheLosersArmiesOutInPeaceOnly()
    {
        var sim = Quiet();
        var s = sim.State;
        int eth = Nation(sim, "ETH"), eri = Nation(sim, "ERI"), sdn = Nation(sim, "SDN");
        MilitaryActions.MakePeace(sim, Won(sim, eth, eri), eth, T("demilitarize"));
        var x = WarAims.Find(s, "demilitarize", eri, eth)!;
        Assert.NotEmpty(x.Provinces);
        Assert.All(x.Provinces, p => Assert.False(MilitaryModel.CanEnter(s, eri, p)));
        MilitaryActions.DeclareWar(sim, sdn, eri, "none");
        Assert.All(x.Provinces, p => Assert.True(MilitaryModel.CanEnter(s, eri, p)));
    }

    [Fact]
    public void AForcedAgreementCannotBeCancelledAndAConcessionMovesOutput()
    {
        var sim = Quiet();
        var s = sim.State;
        int usa = Nation(sim, "USA"), irq = Nation(sim, "IRQ");
        for (int i = 0; i < 40; i++) sim.Step();
        MilitaryActions.MakePeace(sim, Won(sim, usa, irq), usa, T("concession", "trade_access"));
        Assert.True(TradeActions.HasAgreement(s.Market, usa, irq));
        s.PlayerNation = irq;
        Assert.NotNull(new CancelAgreementCommand { Nation = irq, Target = usa }.Validate(sim));
        var before = (double[])s.Nation(irq).Trade.Capacity.Clone();
        for (int i = 0; i < 65; i++) sim.Step();
        int oil = Array.IndexOf(before, before.Max());
        Assert.True(s.Nation(irq).Trade.Capacity[oil] < 0.9 * before[oil], $"{s.Nation(irq).Trade.Capacity[oil]} of {before[oil]}");
    }

    [Fact]
    public void OnlyASmallFullyOccupiedStateCanBeAnnexedAndTheWorldIsOutraged()
    {
        var sim = Quiet();
        var s = sim.State;
        int eth = Nation(sim, "ETH"), eri = Nation(sim, "ERI"), sdn = Nation(sim, "SDN");
        var w = Won(sim, eth, eri);
        var land = s.Provinces.Where(p => p.Owner == eri).Select(p => p.Id).ToList();
        s.Province(land[0]).Controller = eri;
        Assert.Contains("every province", WarAims.AnnexProblem(sim, w, eth, eri));
        s.Province(land[0]).Controller = eth;
        s.Nation(eri).Economy.Gdp = 0.1 * s.Nation(eth).Economy.Gdp;
        Assert.Null(MilitaryModel.TermsProblem(sim, w, eth, T("annex")));
        Assert.NotNull(MilitaryModel.TermsProblem(sim, w, eth, T("annex", "humiliate")));
        double liked = DiplomacyModel.Opinion(sim, sdn, eth);
        MilitaryActions.MakePeace(sim, w, eth, T("annex"));
        Assert.False(s.Nation(eri).Exists);
        Assert.All(land, p => Assert.Equal(eth, s.Province(p).Owner));
        Assert.True(DiplomacyModel.Opinion(sim, sdn, eth) < liked - 15);
        Assert.Contains(land, p => s.Province(p).Separatism >= WarAimParams.For(sim.Content).AnnexSeparatism);
    }

    [Fact]
    public void AWarForIndependenceFreesTheRestlessRegion()
    {
        var sim = Quiet();
        var s = sim.State;
        int eth = Nation(sim, "ETH"), sdn = Nation(sim, "SDN");
        foreach (var p in s.Provinces.Where(p => p.Owner == sdn)) p.Separatism = 80;
        var region = WarAims.Restless(sim, eth, sdn);
        Assert.NotEmpty(region);
        Assert.Contains(region, p => MilitaryModel.Neighbours(sim.Map, p).Any(n => s.Province(n).Owner == eth));
        var w = Won(sim, eth, sdn, "independence");
        Assert.Equal(region, w.Goal);
        int nations = s.Nations.Count(n => n.Exists);
        MilitaryActions.MakePeace(sim, w, eth, T("independence"));
        Assert.Single(s.Military.Births);
        for (int i = 0; i < 32; i++) sim.Step();
        Assert.Empty(s.Military.Births);
        Assert.Equal(nations + 1, s.Nations.Count(n => n.Exists));
        int born = s.Province(region[0]).Owner;
        Assert.NotEqual(sdn, born);
        Assert.NotEqual(eth, born);
        for (int i = 0; i < 40; i++) sim.Step();
        Assert.True(s.Nation(born).Exists);
    }

    [Fact]
    public void ACollapsedStateInvitesInterventionButAStableOneDoesNot()
    {
        var sim = Quiet();
        var s = sim.State;
        int eth = Nation(sim, "ETH"), sdn = Nation(sim, "SDN");
        s.Nation(eth).Economy.Stability = 1;
        s.Nation(sdn).Economy.Stability = 1;
        s.Nation(sdn).Politics.Legitimacy = 60;
        s.Military.Refugees.Clear();
        Assert.False(WarAims.Humanitarian(sim, eth, sdn));
        s.Nation(sdn).Economy.Stability = -2.5;
        s.Nation(sdn).Politics.Legitimacy = 10;
        Assert.True(WarAims.Humanitarian(sim, eth, sdn));
        Assert.Contains("humanitarian", MilitaryModel.CasusBelli(sim, eth, sdn));
    }

    [Fact]
    public void ALosingAiAsksThePlayerForACeasefire()
    {
        var sim = Quiet();
        var s = sim.State;
        int eth = Nation(sim, "ETH"), eri = Nation(sim, "ERI");
        s.PlayerNation = eth;
        var c = new ConflictState { Id = 9001, Name = "Test Clash", A = eth, B = eri, Cb = "rival", StartDay = s.Clock.Date.DayNumber, Score = 45 };
        c.Zone.AddRange(Conflicts.Zone(sim, eth, eri));
        s.Military.Conflicts.Add(c);
        for (int i = 0; i < 45 && c.OfferTo == 0; i++) { c.Score = 45; sim.Step(); }
        Assert.Equal(eth, c.OfferTo);
        Assert.Contains(c, s.Military.Conflicts);
        Assert.Contains(new MilitaryPresentation().Alerts(new PresentationContext(sim, eth, 0, 0)), a => a.Key == $"ceasefire_offer_{c.Id}");
        var no = new AnswerCeasefireCommand { Nation = eth, Conflict = c.Id, Accept = false };
        Assert.Null(no.Validate(sim));
        no.Apply(sim);
        Assert.Equal(0, c.OfferTo);
        Assert.NotNull(no.Validate(sim));
        c.OfferTo = eth;
        c.OfferUntil = s.Clock.Date.DayNumber + 30;
        new AnswerCeasefireCommand { Nation = eth, Conflict = c.Id, Accept = true }.Apply(sim);
        Assert.DoesNotContain(s.Military.Conflicts, x => x.Id == c.Id);
    }

    /// <summary>Three armies of three each cannot beat five alone, but together they gather and win.</summary>
    private static (Simulation Sim, int Target, List<ArmyState> Force) Standoff(bool human)
    {
        var sim = Quiet();
        var s = sim.State;
        int eth = Nation(sim, "ETH"), sdn = Nation(sim, "SDN");
        if (human) s.PlayerNation = eth;
        s.Military.Armies.Clear();
        var w = MilitaryActions.DeclareWar(sim, eth, sdn, "none");
        w.Attackers.RemoveAll(x => x != eth);
        w.Defenders.RemoveAll(x => x != sdn);
        MilitaryModel.Touch(s);
        int target = s.Provinces.First(p => p.Owner == sdn && p.Id != s.Nation(sdn).Capital && MilitaryModel.Neighbours(sim.Map, p.Id).Any(n => s.Province(n).Owner == eth)).Id;
        int home = MilitaryModel.Neighbours(sim.Map, target).First(n => s.Province(n).Owner == eth);
        var back = MilitaryModel.Neighbours(sim.Map, home).Where(n => s.Province(n).Owner == eth).Append(home).Take(3).ToList();
        ArmyState Make(int owner, int at, int units)
        {
            var a = MilitaryActions.NewArmy(sim, owner, at);
            for (int i = 0; i < units; i++) a.Units.Add(MilitaryActions.NewUnit(sim, s.Nation(owner), MilitaryCatalog.For(sim.Content).Unit("infantry")));
            return a;
        }
        // The enemy stands on every province we could take alone.
        foreach (var x in s.Provinces.Where(p => p.Owner == sdn && MilitaryModel.Neighbours(sim.Map, p.Id).Any(n => s.Province(n).Owner == eth)).Select(p => p.Id).ToList()) Make(sdn, x, 5);
        var force = Enumerable.Range(0, 3).Select(i => Make(eth, back[i % back.Count], 4)).ToList();
        MilitaryModel.Touch(s);
        return (sim, target, force);
    }

    [Fact]
    public void ArmiesTooWeakAloneGatherAndAttackTogether()
    {
        var (sim, _, force) = Standoff(human: false);
        var s = sim.State;
        int me = force[0].Owner;
        var p = MilitaryParams.For(sim.Content);
        foreach (var a in force) a.SupplyQuality = 1;
        MilitaryAiSystem.WarOrders(sim, s.Nation(me), force, p.AiAttackRatio, null);
        var f = Assert.Single(s.Military.Fronts);
        Assert.Equal("gather", f.Phase);
        Assert.True(f.Armies.Count >= 2);
        double enemy = MilitaryAiSystem.EnemyPower(sim, me, f.Target);
        Assert.All(force, a => Assert.True(MilitaryModel.ArmyPower(sim, a) < p.AiAttackRatio * enemy));
        // Once gathered they go at once.
        foreach (var a in force) { a.Location = f.Staging; a.Path.Clear(); }
        MilitaryModel.Touch(s);
        MilitaryAiSystem.WarOrders(sim, s.Nation(me), force, p.AiAttackRatio, null);
        Assert.Equal("attack", f.Phase);
        Assert.All(force.Where(a => f.Armies.Contains(a.Id)), a => Assert.Equal(f.Target, a.Path[0]));
    }

    [Fact]
    public void APlayersFrontFollowsItsStanceAndSurvivesASave()
    {
        var (sim, target, force) = Standoff(human: true);
        var s = sim.State;
        int me = force[0].Owner, foe = s.Province(target).Owner;
        var open = new FrontCommand { Nation = me, Enemy = foe, Stance = "advance", Objective = target, Armies = force.Select(a => a.Id).ToList() };
        Assert.Null(open.Validate(sim));
        open.Apply(sim);
        Assert.NotNull(open.Validate(sim)); // one front per enemy
        for (int i = 0; i < 6; i++) sim.Step();
        var f = Assert.Single(s.Military.Fronts, x => x.Stance == "advance");
        Assert.Contains(f.Phase, new[] { "gather", "attack", "exploit" });

        var data = SaveGame.Serialize(s, sim.Content.ContentHash);
        var again = Simulation.FromState(SaveGame.Deserialize(data).State, TestContent.Load());
        for (int i = 0; i < 20; i++) { sim.Step(); again.Step(); }
        Assert.Equal(sim.StateHash(), again.StateHash());

        new FrontCommand { Nation = me, Front = f.Id, Enemy = foe, Stance = "hold", Armies = f.Armies.ToList() }.Apply(sim);
        for (int i = 0; i < 6; i++) sim.Step();
        Assert.Equal("hold", f.Phase);
        // Moving an army by hand takes it off the front.
        var a = MilitaryModel.Army(s, f.Armies.FirstOrDefault());
        if (a is not null)
        {
            new MoveArmyCommand { Nation = me, Army = a.Id, Province = a.Location }.Apply(sim);
            Assert.DoesNotContain(a.Id, f.Armies);
        }
    }

    [Fact]
    public void TheAfterActionReportNamesWhatDecidedTheWar()
    {
        var w = new WarState();
        // Twice the numbers, but attacking into the hills.
        WarAnalysis.Add(w, new double[] { 20, 1, 1, 0.8, 1, 1 }, new double[] { 5, 1, 1, 1, 1, 1 }, attackerIsWarAttacker: true);
        var r = new WarRecord { Outcome = "attacker", Battles = 1, Edge = w.Edge };
        Assert.StartsWith("Decided by numbers", WarAnalysis.Verdict(r));
        Assert.Equal(1, WarAnalysis.Factors(w.Edge).Sum(f => Math.Abs(f.Share)), 6);
        r.Outcome = "defender";
        Assert.Contains("despite the loser's edge in numbers", WarAnalysis.Verdict(r));
        Assert.StartsWith("No battle", WarAnalysis.Verdict(new WarRecord { Outcome = "attacker" }));
    }
}
