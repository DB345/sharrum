using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;

namespace Meridian.Sim.Tests;

public class ConflictTests
{
    private static MilitaryParams P => MilitaryParams.For(TestContent.Load());
    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;

    /// <summary>A new game without its starting wars, and the first pair of neighbours that could fight a border conflict (the target with allies, if any).</summary>
    private static (Simulation Sim, int A, int B) Pair(ulong seed = 1)
    {
        var sim = Simulation.NewGame(TestContent.Load(), seed);
        var s = sim.State;
        s.Military.Wars.Clear();
        MilitaryModel.Touch(s);
        var land = DiplomacyActions.LandSet(sim);
        var pairs = from a in s.Nations
                    from b in s.Nations
                    where a.Exists && b.Exists && a.Id != b.Id && DiplomacyActions.Touching(land, a.Id, b.Id) && Conflicts.StartProblem(sim, a.Id, b.Id) is null
                    orderby DiplomacyModel.Allies(s, b.Id).Count > 0 ? 0 : 1, a.Id, b.Id
                    select (a.Id, b.Id);
        var (x, y) = pairs.First();
        return (sim, x, y);
    }

    [Fact]
    public void ABorderConflictStaysLimited()
    {
        var (sim, a, b) = Pair();
        var s = sim.State;
        var owners = s.Provinces.Select(p => p.Owner).ToArray();
        double manA = s.Nation(a).Military.Manpower, manB = s.Nation(b).Military.Manpower;
        var c = Conflicts.Start(sim, a, b);
        Assert.NotEmpty(c.Zone);
        Assert.True(c.Zone.Count <= P.ConflictZoneMax);
        Assert.All(c.Zone, z => Assert.Equal(b, s.Province(z).Owner));
        Assert.NotNull(Conflicts.StartProblem(sim, a, b));
        Assert.NotNull(Conflicts.StartProblem(sim, b, a));
        for (int m = 0; m < 3; m++) Conflicts.Monthly(sim);
        Assert.Contains(c, s.Military.Conflicts);
        Assert.Equal(3, c.Months);
        Assert.True(c.LossesA > 0 && c.LossesB > 0);
        Assert.True(s.Nation(a).Military.Manpower < manA && s.Nation(b).Military.Manpower < manB);
        Assert.NotEqual(0, c.Score);
        Assert.All(c.Zone, z => Assert.True(s.Province(z).Contested));
        // no war, no allies drawn in, no land taken
        Assert.Empty(s.Military.Wars);
        Assert.False(MilitaryModel.AtWar(s, a, b));
        Assert.Equal(owners, s.Provinces.Select(p => p.Owner).ToArray());
        Assert.DoesNotContain(s.Provinces, p => p.Controller != p.Owner);
    }

    [Fact]
    public void EscalationTurnsTheConflictIntoAWarWithTheSameSides()
    {
        var (sim, a, b) = Pair();
        var s = sim.State;
        var c = Conflicts.Start(sim, a, b);
        c.Score = 40;
        int wars = s.Military.WarYears.Count;
        var w = Conflicts.Escalate(sim, c, a);
        Assert.Empty(s.Military.Conflicts);
        Assert.Contains(s.Military.ConflictHistory, h => h.Name == c.Name && h.Outcome == "escalated");
        Assert.Equal(a, w.AttackerLeader);
        Assert.Equal(b, w.DefenderLeader);
        Assert.True(MilitaryModel.AtWar(s, a, b));
        Assert.Equal(wars + 1, s.Military.WarYears.Count);
        Assert.Equal(P.ConflictEscalateScoreCarry * 40, w.BattleScore, 6);
        Assert.Contains(s.Military.Events, e => e.Kind == "escalated");
    }

    [Fact]
    public void HeavyLossesEscalateOnlyWithAJustifiedCause()
    {
        var (sim, a, b) = Pair();
        var s = sim.State;
        s.Nation(b).Strategic.Tier = Deterrence.Tier.None;
        s.Nation(a).Strategic.Tier = Deterrence.Tier.None;
        var c = Conflicts.Start(sim, a, b);
        c.LossesB = s.Nation(b).Military.ManpowerMax;
        Conflicts.Monthly(sim);
        Assert.Empty(s.Military.Conflicts);
        // without a justified cause on either side, exhaustion forces a ceasefire instead
        Assert.False(MilitaryModel.AtWar(s, a, b));
        Assert.True(Conflicts.InCeasefire(s, a, b));
    }

    [Theory]
    [InlineData(Deterrence.Tier.None, false, true)]
    [InlineData(Deterrence.Tier.Strategic, false, false)]
    [InlineData(Deterrence.Tier.Strategic, true, true)]
    public void JustifiedEscalationRespectsDeterrence(Deterrence.Tier tier, bool gap, bool escalates)
    {
        var (sim, a, b) = Pair();
        var s = sim.State;
        s.Nation(b).Strategic.Tier = tier;
        if (gap) s.Nation(b).Agency.GapUntil = s.Clock.Date.DayNumber + 1;
        s.Provinces.First(p => p.Owner == b).Cores.Add(a);
        MilitaryActions.AddOrMerge(s, a, b, "war", -200, 0);
        DiplomacyModel.Touch(s);
        Assert.True(Conflicts.Justification(sim, a, b) >= P.AiWarJustified);
        var conflict = Conflicts.Start(sim, a, b);
        conflict.LossesB = s.Nation(b).Military.ManpowerMax;
        Conflicts.Monthly(sim);
        Assert.Equal(escalates, MilitaryModel.AtWar(s, a, b));
        if (escalates)
            Assert.Equal(a, s.Military.Wars.Single(w => w.Involves(a) && w.Involves(b)).AttackerLeader);
        else
            Assert.True(Conflicts.InCeasefire(s, a, b));
    }

    [Fact]
    public void AWorldAlreadyAtWarSlowsEscalationButCalmNeverSpeedsIt()
    {
        var (sim, _, _) = Pair();
        var s = sim.State;
        s.Military.StartYear = s.Clock.Date.Year - 20;
        s.Military.WarYears.Clear();
        Assert.True(MilitaryAiSystem.Tension(s, P) > 1);
        Assert.Equal(1, MilitaryAiSystem.EscalationTension(s, P));
        for (int i = 0; i < 4 * P.AiWarTargetDecade; i++) s.Military.WarYears.Add(s.Clock.Date.Year);
        Assert.InRange(MilitaryAiSystem.EscalationTension(s, P), P.AiConflictEscalateMinTension, 0.99);
    }

    [Fact]
    public void AWarSettlesARivalryUntilTheYearsPass()
    {
        var (sim, a, b) = Pair();
        var s = sim.State;
        int years = DiplomacyParams.For(sim.Content).RivalSettleYears;
        Assert.True(years > P.TruceYears, "the cooling must outlast the truce, or old rivals fight again as soon as it ends");
        DiplomacyActions.AssignRivals(s, a, [("military", b)]);
        Assert.True(DiplomacyActions.StillFits(sim, a, b, "military"));
        int today = s.Clock.Date.DayNumber;
        var war = new WarRecord { Attacker = b, Defender = a, StartDay = today - 100, EndDay = today };
        s.Military.History.Add(war);
        Assert.False(DiplomacyActions.StillFits(sim, a, b, "military"));
        Assert.False(DiplomacyActions.StillFits(sim, b, a, "military"));
        war.EndDay = today - (int)(years * 365.25) - 1;
        Assert.True(DiplomacyActions.StillFits(sim, a, b, "military"));
    }

    [Fact]
    public void AClearResultEndsInACeasefireThatHolds()
    {
        var (sim, a, b) = Pair();
        var s = sim.State;
        var c = Conflicts.Start(sim, a, b);
        c.Score = -95;
        Conflicts.Monthly(sim);
        Assert.Empty(s.Military.Conflicts);
        Assert.False(MilitaryModel.AtWar(s, a, b));
        Assert.Contains(s.Military.ConflictHistory, h => h.Outcome == "ceasefire");
        Assert.True(Conflicts.InCeasefire(s, a, b));
        Assert.Equal("We are under a ceasefire with them.", Conflicts.StartProblem(sim, b, a));
        Assert.DoesNotContain(s.Provinces, p => p.Contested);
    }

    [Fact]
    public void ALongStalemateEndsInACeasefire()
    {
        var (sim, a, b) = Pair();
        var s = sim.State;
        var c = Conflicts.Start(sim, a, b);
        c.Months = P.ConflictMaxMonths - 1;
        Conflicts.Monthly(sim);
        Assert.Empty(s.Military.Conflicts);
        Assert.True(Conflicts.InCeasefire(s, a, b));
    }

    [Fact]
    public void TheContestedZoneProducesLess()
    {
        var (sim, a, b) = Pair();
        var s = sim.State;
        var c = Conflicts.Start(sim, a, b);
        var z = s.Province(c.Zone[0]);
        var ep = Economy.EconomyParams.For(sim.Content);
        double Out() => Economy.EconomyModel.Output(ep, sim.Map.Province(z.Id), z, s.Nation(z.Owner).Economy).Total;
        double before = Out();
        z.Contested = false;
        double free = Out();
        z.Contested = true;
        Assert.True(before < free);
    }

    [Fact]
    public void PlayerCommandsAreChecked()
    {
        var (sim, a, b) = Pair();
        var s = sim.State;
        sim.Enqueue(new SetPlayerNationCommand { Nation = a });
        sim.Step();
        int far = s.Nations.First(n => n.Exists && n.Id != a && Conflicts.Zone(sim, a, n.Id).Count == 0).Id;
        Assert.Equal("We share no land border with them.", new StartConflictCommand { Nation = a, Target = far }.Validate(sim));
        Assert.Null(new StartConflictCommand { Nation = a, Target = b }.Validate(sim));
        sim.Enqueue(new StartConflictCommand { Nation = a, Target = b });
        sim.Step();
        var c = Assert.Single(s.Military.Conflicts, x => x.A == a);
        Assert.NotNull(new EscalateConflictCommand { Nation = far, Conflict = c.Id }.Validate(sim));
        Assert.Null(new EscalateConflictCommand { Nation = a, Conflict = c.Id }.Validate(sim));
        // the AI side, clearly winning a young conflict, refuses a ceasefire; losing, it accepts
        c.Score = -40;
        sim.Enqueue(new OfferCeasefireCommand { Nation = a, Conflict = c.Id });
        sim.Step();
        Assert.Contains(c, s.Military.Conflicts);
        c.Score = 40;
        sim.Enqueue(new OfferCeasefireCommand { Nation = a, Conflict = c.Id });
        sim.Step();
        Assert.DoesNotContain(c, s.Military.Conflicts);
        var snap = new Presentation.SnapshotBuilder(sim).Build(true, 1);
        Assert.Contains(snap.MilitaryWorld!.ConflictHistory, h => h.Name == c.Name && h.Outcome == "ceasefire");
    }

    [Fact]
    public void PresentationShowsOurConflict()
    {
        var (sim, a, b) = Pair();
        sim.Enqueue(new SetPlayerNationCommand { Nation = a });
        sim.Step();
        var c = Conflicts.Start(sim, a, b);
        var snap = new Presentation.SnapshotBuilder(sim).Build(true, 1);
        var row = Assert.Single(snap.PlayerMilitary!.Conflicts, r => r.Id == c.Id);
        Assert.True(row.Instigator);
        Assert.Equal(b, row.Other);
        Assert.Null(row.EscalateProblem);
        Assert.Contains(snap.MilitaryWorld!.Conflicts, r => r.Id == c.Id && r.Zone.SequenceEqual(c.Zone));
        Assert.Contains(snap.Alerts, x => x.Key == $"conflict_{c.Id}");
        Assert.Contains(snap.PlayerMilitary.Targets, t => t.Nation == b && t.ConflictProblem == "Already in a conflict with them.");
    }

    [Fact]
    public void TheAiFightsBorderConflictsAndSomeEscalate()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        sim.RunUntil(new GameDate(2012, 1, 1));
        var s = sim.State;
        Assert.True(s.Military.ConflictYears.Count >= 5, $"{s.Military.ConflictYears.Count} conflicts");
        Assert.Contains(s.Military.ConflictHistory, h => h.Outcome == "ceasefire");
        Assert.True(s.Military.ConflictHistory.Count(h => h.Outcome == "escalated") < s.Military.ConflictHistory.Count);
    }

    [Fact]
    public void SaveRoundTripWithAConflict()
    {
        var (sim, a, b) = Pair(4);
        Conflicts.Start(sim, a, b);
        sim.RunUntil(new GameDate(1999, 3, 2));
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        sim.RunUntil(new GameDate(1999, 9, 1));
        resumed.RunUntil(new GameDate(1999, 9, 1));
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }
}
