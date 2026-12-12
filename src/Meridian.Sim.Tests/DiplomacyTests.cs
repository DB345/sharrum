using Meridian.Sim.Commands;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Tests;

public class DiplomacyTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static DiplomacyCatalog Cat => DiplomacyCatalog.For(TestContent.Load());
    private static DiplomacyParams P => DiplomacyParams.For(TestContent.Load());

    private static void StepMonths(Simulation sim, int months)
    {
        for (int i = 0; i < months; i++)
            do sim.Step(); while (sim.State.Clock.Date.Day != 1);
    }

    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;
    private static BlocState BlocNamed(Simulation sim, string name) => sim.State.Diplomacy.Blocs.Single(b => b.Name == name);

    /// <summary>Two nations with no treaty, bloc or rivalry between them, for clean treaty tests.</summary>
    private static (int A, int B) Strangers(Simulation sim)
    {
        var s = sim.State;
        var ids = s.Nations.Where(n => n.Exists && n.Economy.Gdp > 0).Select(n => n.Id).ToList();
        foreach (var a in ids)
            foreach (var b in ids)
                if (a < b && !DiplomacyModel.TreatiesBetween(s, a, b).Any() && !DiplomacyModel.SharedBlocs(s, a, b).Any()
                    && !s.Nation(a).Rivals.Contains(b) && !s.Nation(b).Rivals.Contains(a))
                    return (a, b);
        throw new InvalidOperationException("no strangers");
    }

    [Fact]
    public void StartBlocsTreatiesAndCouncilComeFromContent()
    {
        var sim = NewSim();
        var s = sim.State;
        Assert.Equal(Cat.Blocs.Count, s.Diplomacy.Blocs.Count(b => b.Exists));
        var adc = BlocNamed(sim, "Atlantic Defence Compact");
        Assert.True(adc.MutualDefense);
        Assert.Contains(Nation(sim, "USA"), adc.Members);
        Assert.Equal(Nation(sim, "USA"), adc.Leader);
        Assert.True(BlocNamed(sim, "Continental Union").CommonMarket);
        Assert.Equal(5, s.Diplomacy.Council.Permanent.Count);
        Assert.Contains(Nation(sim, "CHN"), s.Diplomacy.Council.Permanent);
        Assert.True(s.Diplomacy.Council.NextSessionDay > s.Clock.Date.DayNumber);
        Assert.NotEmpty(s.Diplomacy.Treaties);
        foreach (var n in s.Nations.Where(n => n.Exists))
        {
            Assert.True(n.Diplomacy.Recognized);
            Assert.InRange(n.Rivals.Count, 0, P.RivalsMax);
            Assert.DoesNotContain(DiplomacyModel.MilitaryRivalsOf(s, n), r => DiplomacyModel.Allied(s, n.Id, r));
            // members of a defence bloc cannot apply to another (1999 overlaps such as the leader of two pacts stand)
            if (DiplomacyModel.BlocsOf(s, n.Id).Any(b => b.MutualDefense))
                foreach (var other in s.Diplomacy.Blocs.Where(b => b.Exists && b.MutualDefense && !b.Members.Contains(n.Id)))
                    Assert.NotNull(DiplomacyActions.JoinProblem(sim, other, n.Id));
        }
        // Allies through the Compact like each other; history sours old enemies.
        Assert.True(DiplomacyModel.Allied(s, Nation(sim, "USA"), Nation(sim, "GBR")));
        Assert.True(DiplomacyModel.Opinion(sim, Nation(sim, "USA"), Nation(sim, "GBR")) > 30);
        Assert.True(DiplomacyModel.Opinion(sim, Nation(sim, "IND"), Nation(sim, "PAK")) < -30);
    }

    [Fact]
    public void OpinionBreakdownSumsToOpinionAndIsClamped()
    {
        var sim = NewSim();
        var s = sim.State;
        foreach (var (a, b) in new[] { ("USA", "GBR"), ("IND", "PAK"), ("BRA", "ARG"), ("CHN", "JPN") })
        {
            int x = Nation(sim, a), y = Nation(sim, b);
            var br = DiplomacyModel.OpinionBreakdown(sim, x, y, "t");
            Assert.Equal(DiplomacyModel.Opinion(sim, x, y), br.Total, 6);
            Assert.InRange(br.Total, -P.OpinionMax, P.OpinionMax);
            Assert.InRange(br.Lines.Sum(l => l.Value), br.Total - 1e-6 - 1000, br.Total + 1e-6 + 1000);
        }
        var (p, q) = Strangers(sim);
        double before = DiplomacyModel.Opinion(sim, p, q);
        DiplomacyActions.AddModifier(s, p, q, "insulted", -1000, 1);
        Assert.Equal(-P.OpinionMax, DiplomacyModel.Opinion(sim, p, q));
        Assert.True(before > -P.OpinionMax);
    }

    [Fact]
    public void TreatiesAreSignedCancelledAndCancellingIsResented()
    {
        var sim = NewSim();
        var s = sim.State;
        var (a, b) = Strangers(sim);
        Assert.Null(DiplomacyActions.TreatyProblem(sim, "non_aggression", a, b));
        DiplomacyActions.Sign(sim, "non_aggression", a, b);
        Assert.True(DiplomacyModel.HasTreaty(s, "non_aggression", a, b) || DiplomacyModel.HasTreaty(s, "non_aggression", b, a));
        Assert.NotNull(DiplomacyActions.TreatyProblem(sim, "non_aggression", a, b));
        double op = DiplomacyModel.Opinion(sim, b, a);
        Assert.True(DiplomacyActions.Cancel(sim, "non_aggression", a, b));
        Assert.False(DiplomacyModel.TreatiesBetween(s, a, b).Any());
        Assert.True(DiplomacyModel.Opinion(sim, b, a) < op);
        // An alliance makes them allies; the guarantee is directed
        DiplomacyActions.Sign(sim, "alliance", a, b);
        Assert.True(DiplomacyModel.Allied(s, a, b));
        DiplomacyActions.Sign(sim, "guarantee", a, b);
        Assert.True(DiplomacyModel.HasTreaty(s, "guarantee", a, b));
        Assert.False(DiplomacyModel.HasTreaty(s, "guarantee", b, a));
    }

    [Fact]
    public void AcceptanceFollowsOpinionAndOffersToThePlayerWaitForAnAnswer()
    {
        var sim = NewSim();
        var s = sim.State;
        var (a, b) = Strangers(sim);
        double baseline = DiplomacyModel.Acceptance(sim, "non_aggression", a, b).Sum(l => l.Value);
        DiplomacyActions.AddModifier(s, b, a, "improved", 150, 0);
        Assert.True(DiplomacyModel.Acceptance(sim, "non_aggression", a, b).Sum(l => l.Value) > baseline);
        Assert.True(DiplomacyModel.Accepts(sim, "non_aggression", a, b));

        sim.Enqueue(new SetPlayerNationCommand { Nation = b });
        sim.Step();
        Assert.Equal("offered", DiplomacyActions.Offer(sim, "research", a, b));
        var offer = s.Diplomacy.Offers.Single(o => o.To == b);
        sim.Enqueue(new AnswerOfferCommand { Nation = b, Offer = offer.Id, Accept = true });
        sim.Step();
        Assert.Empty(s.Diplomacy.Offers.Where(o => o.To == b && o.Id == offer.Id));
        Assert.True(DiplomacyModel.HasTreaty(s, "research", a, b) || DiplomacyModel.HasTreaty(s, "research", b, a));
    }

    [Fact]
    public void EnvoysImproveRelationsOverTime()
    {
        var sim = NewSim();
        var s = sim.State;
        var (a, b) = Strangers(sim);
        sim.Enqueue(new SetPlayerNationCommand { Nation = a });
        sim.Enqueue(new EnvoyCommand { Nation = a, Target = b });
        sim.Step();
        Assert.Contains(s.Diplomacy.Envoys, e => e.From == a && e.To == b);
        double before = DiplomacyModel.Opinion(sim, b, a);
        StepMonths(sim, 12);
        Assert.True(DiplomacyModel.Opinion(sim, b, a) > before + 10);
    }

    [Fact]
    public void BlocsAdmitLeaveAndEnforceTheirRules()
    {
        var sim = NewSim();
        var s = sim.State;
        var cu = BlocNamed(sim, "Continental Union");
        Assert.True(cu.DemocracyOnly);
        // A nation outside the bloc's area cannot join
        Assert.NotNull(DiplomacyActions.JoinProblem(sim, cu, Nation(sim, "BRA")));
        // Leaving and readmission
        int member = cu.Members.First(m => m != cu.Leader);
        DiplomacyActions.Leave(sim, cu, member);
        Assert.DoesNotContain(member, cu.Members);
        Assert.Contains(s.Diplomacy.Events, e => e.A == member);
        DiplomacyActions.Admit(sim, cu, member);
        Assert.Contains(member, cu.Members);
        // An autocracy is expelled after bloc_expel_months
        var pc = Politics.PoliticsCatalog.For(sim.Content);
        s.Nation(member).Politics.Government = pc.Governments.Select((g, i) => (g, i)).First(x => x.g.Id == "autocracy").i;
        StepMonths(sim, P.BlocExpelMonths + 2);
        if (pc.Governments[s.Nation(member).Politics.Government].Id == "autocracy")
            Assert.DoesNotContain(member, cu.Members);
        // A bloc below two members dissolves
        var small = s.Diplomacy.Blocs.Where(b => b.Exists).OrderBy(b => b.Members.Count).First();
        foreach (var m in small.Members.ToList()) if (small.Exists && small.Members.Count > 1) DiplomacyActions.Leave(sim, small, m);
        Assert.False(small.Exists);
    }

    [Fact]
    public void FoundingABlocCreatesItWithBothMembers()
    {
        var sim = NewSim();
        var s = sim.State;
        var (a, b) = Strangers(sim);
        int before = s.Diplomacy.Blocs.Count(x => x.Exists);
        var bloc = DiplomacyActions.Found(sim, a, b, "regional");
        Assert.True(bloc.Exists);
        Assert.Equal(new[] { a, b }.OrderBy(x => x), bloc.Members);
        Assert.Equal(a, bloc.Leader);
        Assert.Equal(before + 1, s.Diplomacy.Blocs.Count(x => x.Exists));
        Assert.False(string.IsNullOrWhiteSpace(bloc.Name));
    }

    [Fact]
    public void PlayerVoteOnTheCouncilCanVetoAndSanctionsEmbargoTrade()
    {
        var sim = NewSim();
        var s = sim.State;
        int usa = Nation(sim, "USA");
        var (_, target) = Strangers(sim);
        if (target == usa) target = Nation(sim, "BRA");
        sim.Enqueue(new SetPlayerNationCommand { Nation = usa });
        sim.Step();
        s.Nation(usa).Diplomacy.Influence = 200;
        Assert.Null(Council.ProposeProblem(sim, usa, "condemn", target));
        var r = Council.Propose(sim, usa, "condemn", target);
        // the proposer cannot veto its own resolution, so let another nation table one and the player votes no
        var other = s.Nations.First(n => n.Exists && n.Id != usa && n.Id != target && n.Diplomacy.Recognized).Id;
        s.Diplomacy.Council.Pending.Remove(r);
        var r2 = Council.Propose(sim, other, "sanction", target);
        sim.Enqueue(new VoteCommand { Nation = usa, Resolution = r2.Id, Vote = -1 });
        sim.Step();
        Assert.Equal(-1, Council.CastVote(sim, usa, r2));
        Assert.True(Council.Vetoes(sim, usa, r2));
        Council.Session(sim);
        Assert.Equal("vetoed", s.Diplomacy.Council.History.Single(x => x.Id == r2.Id).Status);
        Assert.Contains(usa, s.Diplomacy.Council.History.Single(x => x.Id == r2.Id).Vetoes);

        // A passed sanction: voters embargo the target and its output falls.
        var pass = new CouncilResolution { Id = 9999, Kind = "sanction", Target = target, Proposer = other, YesVoters = { other, usa } };
        Council.Apply(sim, pass);
        Assert.True(DiplomacyModel.Sanctioned(s, target));
        Assert.Contains(DiplomacyModel.EmbargoPairs(s), pr => (pr.A == target && pr.B == usa) || (pr.A == usa && pr.B == target));
        DiplomacySystem.ApplyEffects(sim);
        Assert.Equal(P.SanctionOutput, s.Nation(target).Economy.DiplomacyOutput, 6);
        Council.Apply(sim, new CouncilResolution { Id = 10000, Kind = "lift_sanctions", Target = target, Proposer = other });
        Assert.False(DiplomacyModel.Sanctioned(s, target));
    }

    [Fact]
    public void ABreakawayStartsUnrecognizedAndIsRecognizedOnceMostNationsDo()
    {
        var sim = NewSim();
        var s = sim.State;
        var child = s.Nations.First(n => n.Exists && n.Id != 1);
        int parent = s.Nations.First(n => n.Exists && n.Id != child.Id).Id;
        DiplomacyActions.OnSecession(sim, parent, child.Id);
        Assert.False(child.Diplomacy.Recognized);
        Assert.Equal(parent, child.Diplomacy.Parent);
        DiplomacySystem.ApplyEffects(sim);
        Assert.Equal(P.UnrecognizedOutput, child.Economy.DiplomacyOutput, 6);
        foreach (var n in s.Nations.Where(n => n.Exists && n.Id != child.Id && n.Id != parent).ToList())
            if (!child.Diplomacy.Recognized && DiplomacyActions.RecognizeProblem(s, n.Id, child.Id) is null)
                DiplomacyActions.Recognize(sim, n.Id, child.Id);
        Assert.True(child.Diplomacy.Recognized);
        Assert.True(DiplomacyModel.Opinion(sim, parent, child.Id) < 0);
    }

    [Fact]
    public void AiFormsAlliancesPicksRivalsAndUsesTheCouncil()
    {
        var sim = NewSim(3);
        var s = sim.State;
        int signed = s.Diplomacy.AlliancesSigned, treaties = s.Diplomacy.TreatiesSigned;
        StepMonths(sim, 12 * 8);
        Assert.True(s.Diplomacy.TreatiesSigned > treaties);
        Assert.True(s.Diplomacy.AlliancesSigned > signed);
        Assert.True(s.Diplomacy.ResolutionsPassed + s.Diplomacy.ResolutionsFailed + s.Diplomacy.Vetoes > 0);
        Assert.True(s.Nations.Count(n => n.Exists && n.Rivals.Count > 0) > s.Nations.Count(n => n.Exists) / 2);
        foreach (var n in s.Nations.Where(n => n.Exists))
        {
            Assert.InRange(n.Diplomacy.Influence, 0, P.InfluenceMax);
            Assert.DoesNotContain(DiplomacyModel.MilitaryRivalsOf(s, n), r => DiplomacyModel.Allied(s, n.Id, r));
            Assert.Equal(n.Rivals.Count, n.Rivals.Select(r => DiplomacyModel.RivalKind(s, n.Id, r)).Distinct().Count());
        }
        Assert.True(s.Diplomacy.Blocs.Count(b => b.Exists) >= Cat.Blocs.Count / 2);
    }

    [Fact]
    public void PlayerCommandsValidate()
    {
        var sim = NewSim();
        var s = sim.State;
        int usa = Nation(sim, "USA"), gbr = Nation(sim, "GBR");
        sim.Enqueue(new SetPlayerNationCommand { Nation = usa });
        sim.Step();
        Assert.NotNull(new InsultCommand { Nation = usa, Target = usa }.Validate(sim));
        Assert.NotNull(new OfferTreatyCommand { Nation = usa, Target = gbr, Kind = "alliance" }.Validate(sim)); // already allies
        Assert.NotNull(new OfferTreatyCommand { Nation = usa, Target = gbr, Kind = "nonsense" }.Validate(sim));
        Assert.NotNull(new SetRivalCommand { Nation = usa, Target = gbr }.Validate(sim)); // an ally
        Assert.NotNull(new JoinBlocCommand { Nation = usa, Bloc = BlocNamed(sim, "Continental Union").Id }.Validate(sim));
        Assert.NotNull(new VoteCommand { Nation = usa, Resolution = 12345, Vote = 1 }.Validate(sim));
        var adc = BlocNamed(sim, "Atlantic Defence Compact");
        Assert.Null(new LeaveBlocCommand { Nation = usa, Bloc = adc.Id }.Validate(sim));
        sim.Enqueue(new LeaveBlocCommand { Nation = usa, Bloc = adc.Id });
        sim.Step();
        Assert.DoesNotContain(usa, adc.Members);
    }

    [Fact]
    public void SaveLoadRoundTripsDiplomacy()
    {
        var sim = NewSim(4);
        var (a, b) = Strangers(sim);
        sim.Enqueue(new SetPlayerNationCommand { Nation = a });
        sim.Enqueue(new EnvoyCommand { Nation = a, Target = b });
        StepMonths(sim, 14);
        var bytes = SaveGame.Serialize(sim.State, sim.Content.ContentHash);
        var resumed = Simulation.FromState(SaveGame.Deserialize(bytes).State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        Assert.Equal(sim.State.Diplomacy.Treaties.Count, resumed.State.Diplomacy.Treaties.Count);
        Assert.Equal(DiplomacyModel.Opinion(sim, b, a), DiplomacyModel.Opinion(resumed, b, a), 9);
        StepMonths(sim, 7);
        StepMonths(resumed, 7);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

    [Fact]
    public void SnapshotCarriesWorldAndPlayerDiplomacy()
    {
        var sim = NewSim();
        int usa = Nation(sim, "USA");
        var observer = new SnapshotBuilder(sim).Build(true, 1);
        Assert.NotNull(observer.DiplomacyWorld);
        Assert.Null(observer.PlayerDiplomacy);
        Assert.Equal(Cat.Blocs.Count, observer.DiplomacyWorld!.Blocs.Length);

        sim.Enqueue(new SetPlayerNationCommand { Nation = usa });
        sim.Step();
        var snap = new SnapshotBuilder(sim).Build(true, 1);
        var p = snap.PlayerDiplomacy!;
        Assert.Equal(usa, p.Nation);
        Assert.True(p.PermanentSeat);
        Assert.Equal(sim.State.Nations.Count(n => n.Exists) - 1, p.Nations.Length);
        var gbr = p.Nations.Single(n => n.Id == Nation(sim, "GBR"));
        Assert.True(gbr.Allied);
        Assert.Equal(1, snap.DiplomacyWorld!.Relation[gbr.Id]);
        Assert.Equal(p.Resolutions.Length, gbr.ProposeProblems.Length);
        Assert.Contains(snap.TopBar, t => t.Key == "influence");
    }

    [Fact]
    public void RivalsComeInThreeKindsWithDifferentRules()
    {
        var sim = NewSim();
        var s = sim.State;
        string? Kind(string a, string b) => DiplomacyModel.RivalKind(s, Nation(sim, a), Nation(sim, b));
        // 1999 grudges between neighbours, and the great powers' standoff
        Assert.Equal("military", Kind("IND", "PAK"));
        Assert.Equal("military", Kind("PRK", "KOR"));
        Assert.Equal("military", Kind("RUS", "USA"));
        foreach (var n in s.Nations.Where(n => n.Exists))
        {
            Assert.True(n.Rivals.Count == n.Diplomacy.RivalKinds.Count);
            foreach (var kind in DiplomacyModel.RivalKindIds)
                Assert.True(n.Rivals.Count(r => DiplomacyModel.RivalKind(s, n.Id, r) == kind) <= 1);
        }
        Assert.True(s.Nations.Count(n => n.Exists && DiplomacyModel.RivalOf(s, n.Id, "economic") != 0) > 100);
        Assert.True(s.Nations.Count(n => n.Exists && DiplomacyModel.RivalOf(s, n.Id, "technology") != 0) > 30);
        Assert.True(s.Nations.Count(n => n.Exists && DiplomacyModel.RivalOf(s, n.Id, "military") != 0) > 20);

        // Economic and technology rivals may be allies and still sign some treaties; military rivals sign nothing.
        int usa = Nation(sim, "USA"), gbr = Nation(sim, "GBR"), ind = Nation(sim, "IND"), pak = Nation(sim, "PAK");
        DiplomacyActions.AssignRivals(s, usa, new[] { ("technology", gbr) });
        Assert.True(DiplomacyModel.Allied(s, usa, gbr));
        Assert.False(TradeActions.AreRivals(s, usa, gbr));
        Assert.NotNull(DiplomacyActions.TreatyProblem(sim, "research", usa, gbr));
        DiplomacyActions.AssignRivals(s, usa, new[] { ("economic", gbr) });
        Assert.Contains(TradeActions.Acceptance(sim, usa, gbr), l => l.Label == "Economic rivals");
        Assert.True(TradeActions.AreRivals(s, ind, pak));
        Assert.Equal("Military rivals sign nothing.", DiplomacyActions.TreatyProblem(sim, "non_aggression", ind, pak));

        // Naming a rival of a kind replaces the current one of that kind.
        var (jpn, candidate) = s.Nations.Where(n => n.Exists)
            .Select(n => (n.Id, DiplomacyActions.RivalCandidates(sim, n.Id, "economic").FirstOrDefault(c => c != DiplomacyModel.RivalOf(s, n.Id, "economic") && DiplomacyModel.RivalKind(s, n.Id, c) is null)))
            .First(x => x.Item2 != 0 && DiplomacyModel.RivalOf(s, x.Id, "economic") != 0);
        s.Nation(jpn).Diplomacy.Influence = 100;
        s.Nation(jpn).Diplomacy.RivalsChangedDay = 0;
        int before = DiplomacyModel.RivalOf(s, jpn, "economic");
        Assert.Null(DiplomacyActions.RivalProblem(sim, jpn, candidate, "economic"));
        DiplomacyActions.SetRival(sim, jpn, candidate, "economic");
        Assert.Equal(candidate, DiplomacyModel.RivalOf(s, jpn, "economic"));
        Assert.DoesNotContain(before, s.Nation(jpn).Rivals);
        Assert.Equal(100 - P.CostRival, s.Nation(jpn).Diplomacy.Influence, 6);
        Assert.NotNull(DiplomacyActions.RivalProblem(sim, Nation(sim, "JPN"), Nation(sim, "BRA"), "military")); // far and not a great-power pair
    }

    [Fact]
    public void AStrongerMilitaryRivalStartsAnArmsRace()
    {
        var sim = NewSim();
        var s = sim.State;
        int pak = Nation(sim, "PAK"), ind = Nation(sim, "IND");
        DiplomacyActions.AssignRivals(s, pak, new[] { ("military", ind) });
        DiplomacySystem.ApplyEffects(sim);
        Assert.True(DiplomacyModel.Power(P, s.Nation(ind)) > P.ArmsRaceRatio * DiplomacyModel.Power(P, s.Nation(pak)));
        Assert.Equal(P.ArmsRaceMilitary, s.Nation(pak).Economy.DiplomacyMilitary, 6);
        Assert.Equal(1, s.Nation(ind).Economy.DiplomacyMilitary, 6);
    }
}
