using Meridian.Sim.Commands;
using Meridian.Sim.Persistence;
using Meridian.Sim.Politics;

namespace Meridian.Sim.Tests;

public class PoliticsTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static PoliticsCatalog Cat => PoliticsCatalog.For(TestContent.Load());
    private static PoliticsParams P => PoliticsParams.For(TestContent.Load());

    private static void StepMonths(Simulation sim, int months)
    {
        for (int i = 0; i < months; i++)
            do sim.Step(); while (sim.State.Clock.Date.Day != 1);
    }

    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;
    private static string Gov(Simulation sim, int nation) => Cat.Governments[sim.State.Nation(nation).Politics.Government].Id;

    [Fact]
    public void StartGovernmentsFactionsAndLeadersComeFromContent()
    {
        var sim = NewSim();
        Assert.Equal("one_party", Gov(sim, Nation(sim, "CHN")));
        Assert.Equal("theocracy", Gov(sim, Nation(sim, "IRN")));
        Assert.Equal("democracy", Gov(sim, Nation(sim, "USA")));
        Assert.Equal("autocracy", Gov(sim, Nation(sim, "SAU")));
        int today = sim.State.Clock.Date.DayNumber;
        foreach (var n in sim.State.Nations.Where(n => n.Exists))
        {
            var np = n.Politics;
            Assert.InRange(np.Factions.Count, (int)P.FactionCount[0], (int)P.FactionCount[1]);
            Assert.InRange(np.Factions.Sum(f => f.Influence), 99.9, 100.1);
            Assert.False(string.IsNullOrWhiteSpace(np.Leader.Name));
            Assert.NotEmpty(np.Leader.Traits);
            var g = Cat.Governments[np.Government];
            if (g.Elections) Assert.InRange(np.NextElectionDay, today + 1, today + 365 * g.TermYears[1] + 1);
            else Assert.Equal(0, np.NextElectionDay);
            // Effects count relative to the 1999 government, so the start calibration is unchanged.
            Assert.Equal(0, n.Economy.GovernmentStability);
            Assert.Equal(1, n.Economy.PoliticsOutput);
        }
        var iran = sim.State.Nation(Nation(sim, "IRN")).Politics;
        Assert.Contains(iran.Factions, f => Cat.Factions[f.Faction].Id == "religious");
        Assert.True(sim.State.Nation(Nation(sim, "CHN")).Politics.Plan.Count == 0 || sim.State.Nation(Nation(sim, "CHN")).Politics.PlanEndDay > today);
    }

    [Fact]
    public void DemocraciesHoldElectionsOnSchedule()
    {
        var sim = NewSim(2);
        var demo = sim.State.Nations.Where(n => n.Exists && Gov(sim, n.Id) == "democracy").Select(n => n.Id).ToList();
        StepMonths(sim, 12 * 6);
        Assert.Equal(0, sim.State.Politics.LateElections);
        foreach (var id in demo)
        {
            var np = sim.State.Nation(id).Politics;
            if (Gov(sim, id) != "democracy" || np.MonthsSinceChange < 12 * 6) continue; // changed government on the way
            Assert.True(np.Elections >= 1, $"{sim.State.Nation(id).Name} held no election in six years");
            Assert.True(np.NextElectionDay > sim.State.Clock.Date.DayNumber);
        }
        Assert.Contains(sim.State.Politics.Events, e => e.Kind == "election");
    }

    [Fact]
    public void UnhappyElitesRaiseCoupRiskAndChaosBringsDownTheGovernment()
    {
        var sim = NewSim(3);
        var n = sim.State.Nation(Nation(sim, "SAU"));
        var (calm, _) = PoliticsModel.CoupRisk(Cat, P, n);
        foreach (var f in n.Politics.Factions) if (Cat.Factions[f.Faction].Elite) f.Satisfaction = 0;
        n.Economy.Stability = -2;
        n.Politics.Legitimacy = 10;
        var (angry, _) = PoliticsModel.CoupRisk(Cat, P, n);
        Assert.True(angry > 3 * calm);

        bool Fell() => sim.State.Politics.Events.Any(e => e.Nation == n.Id && e.Kind is "coup" or "revolution" or "collapse");
        for (int m = 0; m < 30 && !Fell(); m++)
        {
            n.Economy.Stability = -3;
            n.Politics.Approval = 5;
            n.Politics.Legitimacy = 5;
            foreach (var f in n.Politics.Factions) f.Satisfaction = 0;
            StepMonths(sim, 1);
        }
        Assert.True(Fell());
        Assert.True(n.Politics.MonthsSinceChange < 30);
    }

    [Fact]
    public void SecessionCreatesANationThatRunsAndSaves()
    {
        var sim = NewSim(4);
        StepMonths(sim, 3);
        var parent = sim.State.Nation(Nation(sim, "RUS"));
        // The provinces of the parent's region farthest from the capital (not the capital itself).
        var owned = sim.State.Provinces.Where(p => p.Owner == parent.Id && p.Id != parent.Capital).ToList();
        int far = owned.OrderByDescending(p => PoliticsModel.DistanceKm(sim.Map, p.Id, parent.Capital)).First().Id;
        int region = sim.Map.RegionOf(sim.Map.Province(far)).Id;
        var ids = owned.Where(p => sim.Map.RegionOf(sim.Map.Province(p.Id)).Id == region).Select(p => p.Id).Take(6).ToList();
        int count = sim.State.Nations.Count;
        double gdp = parent.Economy.Gdp;
        Finance.Ledger.Post(parent.Economy, "War reconstruction", -0.5); // the parent's open entries are not the child's

        var child = NationFactory.Secede(sim, parent, ids, sim.State.Rng);

        Assert.Equal(count + 1, sim.State.Nations.Count);
        Assert.Equal(count + 1, child.Id);
        Assert.All(ids, id => Assert.Equal(child.Id, sim.State.Province(id).Owner));
        Assert.Contains(child.Capital, ids);
        Assert.False(child.Diplomacy.Recognized); // the world has to recognize it first
        Assert.Equal(parent.Id, child.Diplomacy.Parent);
        Assert.True(Meridian.Sim.Diplomacy.DiplomacyModel.Opinion(sim, child.Id, parent.Id) < 0);
        Assert.Equal("transitional", Gov(sim, child.Id));
        Assert.True(child.Economy.Gdp > 0);
        Assert.InRange(child.Economy.Gdp + parent.Economy.Gdp, gdp * 0.9, gdp * 1.1);
        Assert.Equal(parent.Tech.KnownCount, child.Tech.KnownCount);
        Assert.Contains(sim.State.Politics.Events, e => e.Kind == "independence" && e.Nation == child.Id);
        Assert.DoesNotContain(sim.Map.Countries, c => c.Name == child.Name);

        StepMonths(sim, 1);
        Assert.Equal(0, child.Economy.Ledger.Unexplained);
        Assert.Equal(0, parent.Economy.Ledger.Unexplained);
        StepMonths(sim, 2);
        Assert.True(child.Exists && child.Economy.Gdp > 0 && double.IsFinite(child.Economy.Gdp));
        Assert.True(child.Trade.Production.Length > 0);

        var bytes = SaveGame.Serialize(sim.State, sim.Content.ContentHash);
        var resumed = Simulation.FromState(SaveGame.Deserialize(bytes).State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        StepMonths(sim, 4);
        StepMonths(resumed, 4);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

    [Fact]
    public void ClosedBordersKeepMigrantsOut()
    {
        double Arrivals(int policy)
        {
            var sim = NewSim(5);
            StepMonths(sim, 2);
            var usa = sim.State.Nation(Nation(sim, "USA"));
            usa.Politics.ImmigrationPolicy = policy;
            Migration.Run(sim);
            return usa.Politics.Immigrants;
        }
        double open = Arrivals(0), closed = Arrivals(2);
        Assert.True(open > 0);
        Assert.True(closed < open * 0.2);
    }

    [Fact]
    public void AiAcceptsDemandsAndTheBudgetFollows()
    {
        var sim = NewSim(6);
        var n = sim.State.Nation(Nation(sim, "BRA"));
        var d = Cat.Demands[Cat.Demand("military_up")];
        double before = n.Economy.Military;
        int until = sim.State.Clock.Date.DayNumber + 600;
        Assert.True(PoliticsAiSystem.Accept(sim, n, d, until));
        Assert.Contains(n.Politics.Offsets, o => o.Kind == "military");
        StepMonths(sim, 12);
        Assert.True(n.Economy.Military >= before + d.Amount * 0.9, $"military {before} -> {n.Economy.Military}");

        var ban = Cat.Demands[Cat.Demand("ban_coal")];
        var rich = sim.State.Nation(Nation(sim, "DEU"));
        Assert.True(PoliticsAiSystem.Accept(sim, rich, ban, until));
        Assert.True(rich.Politics.CoalBan);
        Assert.True(PoliticsModel.DemandMet(ban, 0, PoliticsModel.DemandMeasure(EnergyCatalogLookup.For(sim.Content), rich, ban)));
    }

    [Fact]
    public void CommandsValidateAndApply()
    {
        var sim = NewSim(7);
        int usa = Nation(sim, "USA"), chn = Nation(sim, "CHN"), irn = Nation(sim, "IRN");
        Assert.NotNull(new SetMediaCommand { Nation = usa, Level = 3 }.Validate(sim));
        Assert.NotNull(new SetImmigrationCommand { Nation = 9999, Level = 1 }.Validate(sim));
        Assert.NotNull(new ReformCommand { Nation = usa, Government = "transitional" }.Validate(sim));
        Assert.NotNull(new ReformCommand { Nation = usa, Government = "democracy" }.Validate(sim));
        Assert.NotNull(new SetPlanCommand { Nation = usa, Targets = new() { "growth", "science", "power" } }.Validate(sim));
        Assert.NotNull(new SetEconomicModelCommand { Nation = usa, Model = "nonsense" }.Validate(sim));

        // A theocracy's council must be content.
        var iran = sim.State.Nation(irn);
        var council = iran.Politics.Factions.Single(f => Cat.Factions[f.Faction].Id == "religious");
        council.Satisfaction = 10;
        Assert.Contains("council", new SetEconomicModelCommand { Nation = irn, Model = "free_market" }.Validate(sim));
        council.Satisfaction = 90;
        Assert.Null(new SetEconomicModelCommand { Nation = irn, Model = "free_market" }.Validate(sim));

        // Reform: a stable one-party state that has not changed recently may become a democracy.
        var china = sim.State.Nation(chn);
        china.Politics.MonthsSinceChange = 120;
        china.Economy.Stability = 1;
        Assert.Null(new ReformCommand { Nation = chn, Government = "democracy" }.Validate(sim));
        sim.Enqueue(new ReformCommand { Nation = chn, Government = "democracy" });
        sim.Enqueue(new SetMediaCommand { Nation = usa, Level = 2 });
        sim.Enqueue(new SetImmigrationCommand { Nation = usa, Level = 0 });
        sim.Step();
        Assert.Equal("democracy", Gov(sim, chn));
        Assert.True(china.Politics.NextElectionDay > sim.State.Clock.Date.DayNumber);
        Assert.Equal(1, sim.State.Politics.Reforms);
        Assert.Equal(2, sim.State.Nation(usa).Politics.MediaControl);
        Assert.Equal(0, sim.State.Nation(usa).Politics.ImmigrationPolicy);
        Assert.NotNull(new ReformCommand { Nation = chn, Government = "autocracy" }.Validate(sim)); // changed too recently
    }

    [Fact]
    public void OnePartyStatesRunPlansAndThePlayerCanSetThem()
    {
        var sim = NewSim(8);
        int chn = Nation(sim, "CHN");
        StepMonths(sim, 1);
        var np = sim.State.Nation(chn).Politics;
        Assert.Equal(P.AiPlanCount, np.Plan.Count);
        sim.Enqueue(new SetPlayerNationCommand { Nation = chn });
        sim.Enqueue(new SetPlanCommand { Nation = chn, Targets = new() { "science", "power", "finances" } });
        int end = np.PlanEndDay;
        sim.Step();
        Assert.Equal(new[] { Cat.PlanTarget("science"), Cat.PlanTarget("power"), Cat.PlanTarget("finances") }.OrderBy(x => x), np.Plan.Select(x => x.Target).OrderBy(x => x));
        Assert.Equal(end, np.PlanEndDay);
        // keep the regime secure, so a chance coup does not cut the plan short (that is not what this test is about)
        for (int m = 0; m < 12 * 5 + 1; m++)
        {
            np.Legitimacy = 100;
            sim.State.Nation(chn).Economy.Stability = 3;
            StepMonths(sim, 1);
        }
        Assert.Equal("one_party", Cat.Governments[np.Government].Id);
        Assert.Equal(P.AiPlanCount, np.PlansMet + np.PlansFailed);
    }

    [Fact]
    public void PlayerSnapshotDescribesPolitics()
    {
        var sim = NewSim(9);
        int usa = Nation(sim, "USA");
        sim.Enqueue(new SetPlayerNationCommand { Nation = usa });
        StepMonths(sim, 2);
        var snap = new Presentation.SnapshotBuilder(sim).Build(true, 1);
        var pp = snap.PlayerPolitics!;
        Assert.Equal("democracy", pp.GovernmentId);
        Assert.NotEmpty(pp.Factions);
        Assert.True(pp.Elections);
        Assert.Contains(snap.TopBar, t => t.Key == "approval");
        Assert.InRange(pp.ApprovalBreakdown.Lines.Sum(l => l.Value), pp.ApprovalBreakdown.Total - 1e-6, 1e9);
        var w = snap.PoliticsWorld!;
        Assert.Equal(sim.State.Nations.Count + 1, w.Government.Length);
        Assert.Equal(sim.Map.Provinces.Count, w.Separatism.Length);
    }

    [Fact]
    public void WeakDemocraciesWithStrongmenBackslideMoreOften()
    {
        var sim = NewSim();
        var n = sim.State.Nation(Nation(sim, "USA"));
        var np = n.Politics;
        np.MonthsSinceChange = 0;
        Assert.Equal(0, PoliticsModel.BackslideRisk(Cat, P, n)); // too young
        np.MonthsSinceChange = P.BackslideMinMonths;
        np.Legitimacy = 80;
        np.Leader.Traits = new() { Cat.Trait("technocrat") };
        double healthy = PoliticsModel.BackslideRisk(Cat, P, n);
        Assert.InRange(healthy * 12, 0.0001, 0.01);
        np.Legitimacy = 20;
        double weak = PoliticsModel.BackslideRisk(Cat, P, n);
        np.Leader.Traits = new() { Cat.Trait("populist") };
        double strongman = PoliticsModel.BackslideRisk(Cat, P, n);
        Assert.True(weak > 2 * healthy && strongman > 1.5 * weak, $"{healthy} {weak} {strongman}");
        Assert.Equal(0, PoliticsModel.BackslideRisk(Cat, P, sim.State.Nation(Nation(sim, "SAU")))); // only democracies
    }

    [Fact]
    public void ANewGovernmentGetsAGraceBeforeTheNextRevolutionOrCollapse()
    {
        var sim = NewSim();
        var n = sim.State.Nation(Nation(sim, "SAU"));
        Assert.Equal(0, n.Politics.RegimeGrace); // the regimes of 1999 are old ones
        PoliticsActions.ChangeGovernment(sim, n, Cat.Government("autocracy"), -1, "revolution", "test", sim.State.Rng);
        Assert.Equal(P.RegimeGraceMonths, n.Politics.RegimeGrace);
        int revolutions = 0, months = 0;
        void Crisis()
        {
            n.Economy.Stability = -3;
            n.Politics.Approval = 0;
            n.Politics.CoupCooldown = 12; // leave the army out of it
            StepMonths(sim, 1);
            months++;
        }
        while (n.Politics.RegimeGrace > 1)
        {
            Crisis();
            revolutions += n.Politics.RevolutionMonths + n.Politics.CollapseMonths;
        }
        Assert.Equal(0, revolutions);
        Assert.Equal(P.RegimeGraceMonths - 1, months);
        Crisis();
        Crisis();
        Assert.True(n.Politics.RevolutionMonths > 0); // then a lasting crisis counts again
    }
}
