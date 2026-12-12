using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;

namespace Meridian.Sim.Tests;

public class WarMergeTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static MilitaryParams P => MilitaryParams.For(TestContent.Load());
    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;

    /// <summary>A new game without the wars it starts with, so the test's wars meet nothing else.</summary>
    private static Simulation Quiet()
    {
        var sim = NewSim();
        sim.State.Military.Wars.Clear();
        MilitaryModel.Touch(sim.State);
        return sim;
    }

    private static WarState ManualWar(Simulation sim, int[] attackers, int[] defenders, double battleScore = 0)
    {
        var s = sim.State;
        var w = new WarState
        {
            Id = s.Military.NextWar++, Name = $"Test War {s.Military.NextWar}", Cb = "none", StartDay = s.Clock.Date.DayNumber, BattleScore = battleScore,
        };
        w.Attackers.AddRange(attackers);
        w.Defenders.AddRange(defenders);
        s.Military.Wars.Add(w);
        MilitaryModel.Touch(s);
        return w;
    }

    /// <summary>A nation not yet in any war that could declare war on the target without a cause.</summary>
    private static int Bystander(Simulation sim, int target, params int[] not)
    {
        var s = sim.State;
        return s.Nations.First(n => n.Exists && !not.Contains(n.Id) && !s.Military.Wars.Any(w => w.Involves(n.Id))
            && MilitaryModel.WarProblem(sim, n.Id, target, "none") is null && MilitaryActions.JoinableWar(sim, n.Id, target) is not null).Id;
    }

    [Fact]
    public void JustificationGrowsWithTheCause()
    {
        var p = P;
        Assert.Equal(1, MilitaryModel.Justification(p, "rival", p.AiWarOpinion), 9);
        Assert.Equal(2, MilitaryModel.Justification(p, "rival", p.AiWarOpinion * 3), 9);
        Assert.True(MilitaryModel.Justification(p, "rival", p.AiWarOpinion / 2.0) < p.AiWarJustified);
        Assert.True(MilitaryModel.Justification(p, "claim", -1) >= p.AiWarJustified);
        Assert.True(MilitaryModel.Justification(p, "council", -1) >= p.AiWarJustified);
        Assert.Equal(0, MilitaryModel.Justification(p, "claim", 10));
        Assert.True(MilitaryModel.Justification(p, "none", -500) < p.AiWarJustified, "a war without cause is never justified");
        Assert.Equal(0, MilitaryModel.Justification(p, "none", 20));
    }

    [Fact]
    public void DeclaringOnANationAtWarJoinsThatWar()
    {
        var sim = NewSim();
        var s = sim.State;
        int usa = Nation(sim, "USA"), cub = Nation(sim, "CUB");
        var war = MilitaryActions.DeclareWar(sim, usa, cub, "none");
        int wars = s.Military.Wars.Count, started = s.Military.WarYears.Count;
        int x = Bystander(sim, cub, usa);
        var joined = MilitaryActions.DeclareWar(sim, x, cub, "none");
        Assert.Same(war, joined);
        Assert.Contains(x, war.Attackers);
        Assert.Equal(usa, war.AttackerLeader);
        Assert.Equal(wars, s.Military.Wars.Count);
        Assert.Equal(started, s.Military.WarYears.Count);
        Assert.True(MilitaryModel.AtWar(s, x, cub));
        Assert.Contains(s.Military.Events, e => e.Kind == "joined" && e.A == x);
    }

    [Fact]
    public void WarsSharingAFactionMerge()
    {
        var sim = Quiet();
        var s = sim.State;
        int usa = Nation(sim, "USA"), cub = Nation(sim, "CUB"), mex = Nation(sim, "MEX"), gtm = Nation(sim, "GTM");
        var a = ManualWar(sim, new[] { usa }, new[] { cub }, battleScore: 20);
        // Cuba also attacks Guatemala: Cuba is the shared enemy, so Guatemala joins the US side.
        var b = ManualWar(sim, new[] { cub }, new[] { gtm }, battleScore: 10);
        MilitaryActions.MergeWars(sim);
        Assert.Single(s.Military.Wars);
        Assert.Same(a, s.Military.Wars[0]);
        Assert.Equal(new[] { usa, gtm }, a.Attackers);
        Assert.Equal(new[] { cub }, a.Defenders);
        // flipped: Cuba's +10 against Guatemala counts as −10 for the US side; weights 2 and 2
        Assert.Equal(5, a.BattleScore, 9);
        Assert.Contains(s.Military.History, h => h.Name == b.Name && h.Outcome == "merged");
        Assert.Empty(s.Military.WarYears); // the manual wars were never counted, and the merged one is taken off
        Assert.Contains(s.Military.Events, e => e.Kind == "merged");
        Assert.True(MilitaryModel.AtWar(s, gtm, cub));
        Assert.False(MilitaryModel.AtWar(s, mex, cub));
    }

    [Fact]
    public void WarsDoNotMergeWhenSomeoneWouldFightOnBothSides()
    {
        var sim = Quiet();
        var s = sim.State;
        int usa = Nation(sim, "USA"), cub = Nation(sim, "CUB"), gtm = Nation(sim, "GTM");
        ManualWar(sim, new[] { usa }, new[] { cub });
        // the US and Cuba side together against Guatemala: merging would put Cuba on both sides
        ManualWar(sim, new[] { usa, cub }, new[] { gtm });
        MilitaryActions.MergeWars(sim);
        Assert.Equal(2, s.Military.Wars.Count);
    }

    [Fact]
    public void MergedWarsRespectTheSizeLimit()
    {
        var sim = Quiet();
        var s = sim.State;
        int cub = Nation(sim, "CUB");
        var others = s.Nations.Where(n => n.Exists && n.Id != cub && !DiplomacyModel.Allied(s, n.Id, cub)).Select(n => n.Id).Take(P.WarMergeMax).ToArray();
        ManualWar(sim, others.Take(P.WarMergeMax - 1).ToArray(), new[] { cub });
        ManualWar(sim, new[] { others[^1] }, new[] { cub });
        MilitaryActions.MergeWars(sim);
        Assert.Equal(2, s.Military.Wars.Count);
    }

    [Fact]
    public void TheAiStillDeclaresJustifiedWarsInBusyTimes()
    {
        // tension at its floor (many recent wars) still leaves justified wars possible
        var p = P;
        var sim = NewSim();
        var s = sim.State;
        for (int i = 0; i < 200; i++) s.Military.WarYears.Add(s.Clock.Date.Year);
        double t = MilitaryAiSystem.Tension(s, p);
        Assert.Equal(p.AiWarTensionMin, t, 9);
        Assert.True(p.AiWarJustifiedMinTension > t);
    }
}
