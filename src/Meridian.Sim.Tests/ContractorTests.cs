using Meridian.Sim.Core;
using Meridian.Sim.Corporations;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;

namespace Meridian.Sim.Tests;

public class ContractorTests
{
    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;
    private static CorporationParams P(Simulation sim) => CorporationParams.For(sim.Content);

    private static Simulation Quiet(ulong seed = 1)
    {
        var sim = Simulation.NewGame(TestContent.Load(), seed);
        sim.State.Military.Wars.Clear();
        MilitaryModel.Touch(sim.State);
        return sim;
    }

    private static CorporationState Security(Simulation sim) =>
        sim.State.Corporations.Corporations.Where(c => Contractors.Security(sim, c)).OrderByDescending(c => c.Wealth).First();

    [Fact]
    public void HiredContractorsArriveAtTheCapitalAndArePaidMonthly()
    {
        var sim = Quiet();
        var s = sim.State;
        int me = Nation(sim, "POL");
        sim.Enqueue(new Commands.SetPlayerNationCommand { Nation = me });
        sim.Step();
        var n = s.Nation(me);
        n.Economy.Treasury = 50;
        var c = Security(sim);
        Assert.Null(Contractors.HireProblem(sim, me, c.Id, 3));
        double upkeep = MilitaryModel.Upkeep(MilitaryCatalog.For(sim.Content), MilitaryParams.For(sim.Content), s, n, 1);
        double wealth = c.Wealth;
        Contractors.Hire(sim, me, c.Id, 3);
        var a = Assert.Single(s.Military.Armies.Where(x => x.Contractor == c.Id));
        Assert.Equal(me, a.Owner);
        Assert.Equal(n.Capital, a.Location);
        Assert.False(a.Guard);
        Assert.Equal(3, a.Units.Count);
        Assert.All(a.Units, u => Assert.True(u.Experience >= P(sim).ContractorExperience - 1e-9));
        double fee = Contractors.Fee(P(sim), 3);
        Assert.Equal(50 - fee, n.Economy.Treasury, 9);
        Assert.Equal(wealth + fee, c.Wealth, 9);
        // No manpower or upkeep: the corporation pays its soldiers.
        Assert.Equal(upkeep, MilitaryModel.Upkeep(MilitaryCatalog.For(sim.Content), MilitaryParams.For(sim.Content), s, n, 1), 9);
        Assert.NotNull(Contractors.HireProblem(sim, me, c.Id, 3));
        Contractors.Monthly(sim);
        Assert.Equal(50 - 2 * fee, n.Economy.Treasury, 9);
        // They take orders, but stay a unit apart.
        int dest = sim.Map.Province(a.Location).Neighbors.First(nb => s.Province(nb).Owner == me);
        Assert.Equal(MilitaryActions.MoveProblem(sim, a, dest), new MoveArmyCommand { Nation = me, Army = a.Id, Province = dest }.Validate(sim));
        Assert.NotNull(new SplitArmyCommand { Nation = me, Army = a.Id }.Validate(sim));
        Assert.NotNull(new DisbandArmyCommand { Nation = me, Army = a.Id }.Validate(sim));
        // Without cash or a free deposit, they go home.
        foreach (var province in s.Provinces.Where(x => x.Owner == me)) province.Deposits.Clear();
        n.Economy.Treasury = 0;
        Contractors.Monthly(sim);
        Assert.DoesNotContain(s.Military.Armies, x => x.Contractor == c.Id);
        Assert.Empty(s.Corporations.Hires);
    }

    [Fact]
    public void EndingTheContractSendsThemHomeAndOnlySecurityFirmsHire()
    {
        var sim = Quiet();
        var s = sim.State;
        int me = Nation(sim, "POL");
        s.Nation(me).Economy.Treasury = 50;
        var c = Security(sim);
        var other = s.Corporations.Corporations.First(x => !Contractors.Security(sim, x));
        Assert.NotNull(Contractors.HireProblem(sim, me, other.Id, 3));
        Assert.NotNull(Contractors.HireProblem(sim, me, c.Id, 0));
        Assert.NotNull(Contractors.HireProblem(sim, me, c.Id, P(sim).ContractorMaxUnits + 1));
        sim.Enqueue(new Commands.SetPlayerNationCommand { Nation = me });
        sim.Enqueue(new HireContractorsCommand { Nation = me, Corp = c.Id, Units = 2 });
        sim.Step();
        Assert.Single(s.Corporations.Hires);
        sim.Enqueue(new EndContractorsCommand { Nation = me, Corp = c.Id });
        sim.Step();
        Assert.Empty(s.Corporations.Hires);
        Assert.DoesNotContain(s.Military.Armies, x => x.Contractor == c.Id);
    }

    /// <summary>A concession of the security firm's in a shaky nation, its PMCs out.</summary>
    private static (int Nation, int Province) GuardedConcession(Simulation sim, CorporationState c)
    {
        var s = sim.State;
        foreach (var n in s.Nations.Where(n => n.Exists && n.Id != c.Home).OrderBy(n => n.Id))
        {
            var d = Corp.OpenDeposits(sim, n.Id).FirstOrDefault();
            if (d.Province == 0) continue;
            s.Corporations.Concessions.Add(new ConcessionState { Province = d.Province, Nation = n.Id, Good = d.Good, Corp = c.Id, SinceDay = Corp.Today(s), Paid = 1 });
            if (!c.Presence.TryGetValue(n.Id, out var x)) c.Presence[n.Id] = x = new PresenceState { Share = 0.01, Influence = 5 };
            x.Pmc = true;
            return (n.Id, d.Province);
        }
        throw new InvalidOperationException("no deposit");
    }

    [Fact]
    public void PmcsGuardConcessionsAndLeaveWhenNationalized()
    {
        var sim = Quiet();
        var s = sim.State;
        var c = Security(sim);
        var (nation, prov) = GuardedConcession(sim, c);
        Contractors.Monthly(sim);
        var g = Assert.Single(s.Military.Armies.Where(a => a.Contractor == c.Id && a.Guard));
        Assert.Equal(nation, g.Owner);
        Assert.Equal(prov, g.Location);
        Assert.NotNull(new MoveArmyCommand { Nation = nation, Army = g.Id, Province = sim.Map.Province(prov).Neighbors.First() }.Validate(sim));
        // Every month the post stays manned, not doubled.
        c.Presence[nation].Pmc = true;
        Contractors.Monthly(sim);
        Assert.Single(s.Military.Armies.Where(a => a.Contractor == c.Id && a.Guard));
        Corp.Nationalize(sim, nation, c.Id);
        Assert.DoesNotContain(s.Military.Armies, a => a.Contractor == c.Id && a.Owner == nation);
    }

    [Fact]
    public void ACorporationTakesOverAFailedStateAndTheWorldRecoils()
    {
        var sim = Quiet();
        var s = sim.State;
        var p = P(sim);
        var c = Security(sim);
        int victim = Nation(sim, "SOM");
        var n = s.Nation(victim);
        n.Economy.Stability = -3;
        n.Politics.Legitimacy = 5;
        c.Wealth = Math.Max(c.Wealth, p.ClientWealth * 2);
        var k = new CaptureState { Nation = victim, Corp = c.Id, SinceDay = Corp.Today(s) };
        s.Corporations.Captures.Add(k);
        Contractors.Install(sim, p, k, c, n);
        Assert.True(k.Client);
        Assert.Equal(p.ClientInstallLegitimacy, n.Politics.Legitimacy);
        var garrison = Assert.Single(s.Military.Armies.Where(a => a.Contractor == c.Id && a.Owner == victim && a.Guard));
        Assert.Equal(n.Capital, garrison.Location);
        Assert.Equal(p.ClientGarrison, garrison.Units.Count);
        int third = Nation(sim, "FRA");
        Assert.Contains(s.Diplomacy.Modifiers, m => m.From == third && m.To == victim && m.Kind == "corporate_client" && m.Value < 0);
        Assert.Contains(s.Diplomacy.Modifiers, m => m.From == third && m.To == c.Home && m.Kind == "corporate_client_home" && m.Value < 0);
        // The installed government will not turn on its master.
        c.Presence.TryAdd(victim, new PresenceState { Share = 0.05, Influence = 90 });
        Assert.NotNull(Corp.NationalizeProblem(sim, victim, c.Id));
        Assert.NotNull(Corp.RegulateProblem(sim, victim, c.Id, true));
        // Tribute flows.
        n.Economy.Treasury = 10;
        double wealth = c.Wealth;
        Contractors.Monthly(sim);
        Assert.True(c.Wealth > wealth);
        Assert.True(n.Economy.Treasury < 10);
        // Destroy the garrison and the client government falls.
        MilitaryActions.RemoveArmy(sim, garrison);
        Contractors.Monthly(sim);
        Assert.DoesNotContain(s.Corporations.Captures, x => x.Nation == victim);
    }

    [Fact]
    public void ClientStatesAreHeldForYearsBeforeTheyCanBreakFree()
    {
        var sim = Quiet();
        var s = sim.State;
        var p = P(sim);
        var c = Security(sim);
        int victim = Nation(sim, "SOM");
        var n = s.Nation(victim);
        var k = new CaptureState { Nation = victim, Corp = c.Id, SinceDay = Corp.Today(s) };
        s.Corporations.Captures.Add(k);
        Contractors.Install(sim, p, k, c, n);
        Assert.True(Contractors.HeldAsClient(s, p, k));
        k.ClientSinceDay -= p.ClientMinYears * 365 + 1;
        Assert.False(Contractors.HeldAsClient(s, p, k));
    }

    [Fact]
    public void PoorStateGrantsItsMostValuableDepositAndGetsGuards()
    {
        var sim = Quiet();
        var s = sim.State;
        int me = Nation(sim, "ETH");
        var n = s.Nation(me);
        var c = Security(sim);
        sim.Enqueue(new Commands.SetPlayerNationCommand { Nation = me });
        sim.Step();
        n.Economy.Treasury = 0;
        n.Politics.Legitimacy = 50;
        var best = Corp.OpenDeposits(sim, me, includeUndeveloped: true).OrderByDescending(d => Corp.ConcessionIncome(P(sim), s, d.Good, d.Capacity))
            .ThenBy(d => d.Province).ThenBy(d => d.Good).First();
        Assert.NotNull(Contractors.HireProblem(sim, me, c.Id, 3));
        sim.Enqueue(new HireContractorsCommand { Nation = me, Corp = c.Id, ByConcession = true });
        sim.Step();
        var k = Assert.Single(s.Corporations.Concessions.Where(k => k.Nation == me));
        Assert.Equal((best.Province, best.Good, c.Id), (k.Province, k.Good, k.Corp));
        Assert.True(s.Province(k.Province).Deposits.Single(d => d.Good == k.Good).Capacity > 0);
        Assert.Equal(0, n.Economy.Treasury);
        Assert.Equal(50 - P(sim).ContractorConcessionLegitimacyLoss, n.Politics.Legitimacy);
        n.Economy.Stability = -3;
        new CorporationSystem().OnMonth(sim);
        Assert.Contains(s.Military.Armies, a => a.Contractor == c.Id && a.Guard && a.Location == k.Province);
    }

    [Fact]
    public void PoorStateWithoutDepositsCannotHire()
    {
        var sim = Quiet();
        int me = Nation(sim, "POL");
        sim.State.Nation(me).Economy.Treasury = 0;
        foreach (var province in sim.State.Provinces.Where(x => x.Owner == me)) province.Deposits.Clear();
        var cmd = new HireContractorsCommand { Nation = me, Corp = Security(sim).Id };
        Assert.NotNull(cmd.Validate(sim));
        cmd.ByConcession = true;
        Assert.NotNull(cmd.Validate(sim));
    }

    [Fact]
    public void CashShortfallBuysExactlyOneTermPerAvailableDeposit()
    {
        var sim = Quiet();
        var s = sim.State;
        int me = Nation(sim, "POL");
        sim.Enqueue(new Commands.SetPlayerNationCommand { Nation = me });
        sim.Step();
        var n = s.Nation(me);
        var d = Corp.OpenDeposits(sim, me).First();
        foreach (var pr in s.Provinces.Where(x => x.Owner == me))
            pr.Deposits.RemoveAll(x => pr.Id != d.Province || x.Good != d.Good);
        n.Economy.Treasury = 50;
        Contractors.Hire(sim, me, Security(sim).Id, 3);
        n.Economy.Treasury = 0;
        for (int remaining = P(sim).ContractorConcessionMonths - 1; remaining >= 0; remaining--)
        {
            Contractors.Monthly(sim);
            Assert.Equal(remaining, Assert.Single(s.Corporations.Hires).CreditMonths);
        }
        Contractors.Monthly(sim);
        Assert.Empty(s.Corporations.Hires);
        Assert.Single(s.Corporations.Concessions.Where(k => k.Nation == me));
    }

    [Fact]
    public void ConcessionAndCreditSurviveSaveAndLoad()
    {
        var sim = Quiet();
        int me = Nation(sim, "POL");
        sim.State.Nation(me).Economy.Treasury = 0;
        Contractors.Hire(sim, me, Security(sim).Id, 3, byConcession: true);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        Assert.Equal(P(sim).ContractorConcessionMonths - 1, Assert.Single(resumed.State.Corporations.Hires).CreditMonths);
        Assert.Single(resumed.State.Corporations.Concessions.Where(k => k.Nation == me));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OutgunnedAiGovernmentsHireContractorsAndLetThemGoInPeace(bool poor)
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        Assert.True(MilitaryModel.AtWar(s, eri, eth));
        int weak = s.Military.Armies.Where(a => a.Owner == eri).Sum(a => MilitaryModel.ArmyPower(sim, a))
                   < s.Military.Armies.Where(a => a.Owner == eth).Sum(a => MilitaryModel.ArmyPower(sim, a)) ? eri : eth;
        s.Nation(weak).Economy.Treasury = poor ? 0 : 100;
        if (poor && Corp.OpenDeposits(sim, weak).Count == 0)
        {
            var d = Corp.OpenDeposits(sim, Nation(sim, "POL")).First();
            s.Province(s.Nation(weak).Capital).Deposits.Add(new Trade.DepositState { Good = d.Good, Capacity = d.Capacity });
        }
        foreach (var c in s.Corporations.Corporations) c.Relations[weak] = 50;
        Contractors.Monthly(sim);
        var h = Assert.Single(s.Corporations.Hires.Where(x => x.Nation == weak));
        Assert.Contains(s.Military.Armies, a => a.Id == h.Army && a.Contractor == h.Corp);
        if (poor)
        {
            Assert.Contains(s.Corporations.Concessions, k => k.Corp == h.Corp && k.Nation == weak);
            Contractors.Monthly(sim);
            Assert.Contains(h, s.Corporations.Hires);
            Assert.Equal(P(sim).ContractorConcessionMonths - 2, h.CreditMonths);
        }
        s.Military.Wars.Clear();
        MilitaryModel.Touch(s);
        Contractors.Monthly(sim);
        Assert.DoesNotContain(s.Corporations.Hires, x => x.Nation == weak);
    }

    [Fact]
    public void ContractorsSurviveSaveAndLoad()
    {
        var sim = Quiet();
        var s = sim.State;
        int me = Nation(sim, "POL");
        s.Nation(me).Economy.Treasury = 50;
        var c = Security(sim);
        Contractors.Hire(sim, me, c.Id, 2);
        var k = new CaptureState { Nation = Nation(sim, "SOM"), Corp = c.Id, SinceDay = Corp.Today(s) };
        s.Corporations.Captures.Add(k);
        Contractors.Install(sim, P(sim), k, c, s.Nation(k.Nation));
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(s, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        Assert.Single(resumed.State.Corporations.Hires);
        Assert.Contains(resumed.State.Corporations.Captures, x => x.Client);
        Assert.Equal(2, resumed.State.Military.Armies.Where(a => a.Contractor == c.Id && !a.Guard).Sum(a => a.Units.Count));
        sim.RunUntil(new GameDate(1999, 4, 1));
        resumed.RunUntil(new GameDate(1999, 4, 1));
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }
}
