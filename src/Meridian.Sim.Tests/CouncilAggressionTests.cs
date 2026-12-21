using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Xunit.Abstractions;

namespace Meridian.Sim.Tests;

/// <summary>Alpha 6.8 (Claude, item 6): the International Council reacts to conquest; condemnations do not spread hostility; only involved great powers veto.</summary>
public class CouncilAggressionTests
{
    private readonly ITestOutputHelper _out;
    public CouncilAggressionTests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void VotersCountConquestAgainstTheConqueror()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        int target = s.Nations.Where(n => n.Exists).OrderBy(n => n.Economy.Gdp).ElementAt(50).Id;
        int voter = s.Nations.First(n => n.Exists && n.Id != target && !DiplomacyModel.Allied(s, n.Id, target)
                                         && !DiplomacyModel.SharedBlocs(s, n.Id, target).Any()).Id;
        var r = new CouncilResolution { Kind = "condemn", Target = target, Proposer = 0 };
        Assert.DoesNotContain(Council.Vote(sim, voter, r).Lines, l => l.Label == "Conquest and aggression");

        int prov = s.Provinces.First(pr => pr.Owner != target).Id;
        s.Military.Annexations.Add(new AnnexationState { Province = prov, From = s.Province(prov).Owner, To = target, Day = s.Clock.Date.DayNumber });
        Assert.Contains(target, Brakes.Aggressors(s));
        Assert.Contains(target, Brakes.FreshAggressors(s, p.AiProposeAggressionDays));
        var line = Assert.Single(Council.Vote(sim, voter, r).Lines, l => l.Label == "Conquest and aggression");
        Assert.Equal(p.VoteAggression, line.Value, 1e-9);
        // Lifting sanctions on a conqueror is voted down for the same reason.
        var lift = new CouncilResolution { Kind = "lift_sanctions", Target = target, Proposer = 0 };
        Assert.Equal(-p.VoteAggression, Assert.Single(Council.Vote(sim, voter, lift).Lines, l => l.Label == "Conquest and aggression").Value, 1e-9);
    }

    [Fact]
    public void AConquerorIsTakenToTheCouncil()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var s = sim.State;
        int g = Scenarios.Aggressor(sim);
        int days = 0;
        bool tabled = false;
        while (days < 2 * 365 && !tabled)
        {
            sim.Step();
            days++;
            var c = s.Diplomacy.Council;
            tabled = c.Pending.Any(x => x.Kind == "condemn" && x.Target == g) || c.History.Any(x => x.Kind == "condemn" && x.Target == g);
        }
        _out.WriteLine($"{s.Nation(g).Name}: condemnation tabled after {days} days");
        Assert.True(tabled);
    }

    [Fact]
    public void ACondemnationOnlyMakesTheTargetResentItsSponsor()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var s = sim.State;
        var ids = s.Nations.Where(n => n.Exists).Select(n => n.Id).Take(4).ToArray();
        int target = ids[0], proposer = ids[1], voterA = ids[2], voterB = ids[3];
        var r = new CouncilResolution { Id = 9999, Kind = "condemn", Target = target, Proposer = proposer, YesVoters = { proposer, voterA, voterB } };
        Council.Apply(sim, r);
        Assert.NotNull(DiplomacyModel.Modifier(s, target, proposer, "condemned_us"));
        Assert.Null(DiplomacyModel.Modifier(s, target, voterA, "condemned_us"));
        Assert.Null(DiplomacyModel.Modifier(s, voterA, target, "condemned"));
        Assert.Null(DiplomacyModel.Modifier(s, proposer, target, "condemned"));
    }

    [Fact]
    public void OnlyAnInvolvedGreatPowerVetoes()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var s = sim.State;
        int perm = s.Diplomacy.Council.Permanent.First();
        // a target the permanent member has no stake in, and one it is allied with
        int stranger = s.Nations.First(n => n.Exists && n.Id != perm && !Council.Involved(s, perm, n.Id)).Id;
        Assert.False(Council.Involved(s, perm, stranger));
        var r = new CouncilResolution { Kind = "sanction", Target = stranger, Proposer = 0 };
        // even a strong dislike of the proposal is not enough without a stake
        DiplomacyActions.AddModifier(s, perm, stranger, "test_friend", 100, 0);
        Assert.False(Council.Vetoes(sim, perm, r));
        int ally = s.Nations.FirstOrDefault(n => n.Exists && n.Id != perm && DiplomacyModel.Allied(s, perm, n.Id))?.Id ?? 0;
        if (ally != 0)
        {
            Assert.True(Council.Involved(s, perm, ally));
            DiplomacyActions.AddModifier(s, perm, ally, "test_friend", 100, 0);
            Assert.True(Council.Vetoes(sim, perm, new CouncilResolution { Kind = "sanction", Target = ally, Proposer = 0 }));
        }
    }
}
