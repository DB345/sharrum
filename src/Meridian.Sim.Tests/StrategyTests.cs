using Meridian.Sim.Core;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Tests;

public class StrategyTests
{
    [Fact]
    public void ReviewIsSpreadAcrossFebruaryAndSkipsPlayer()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 17);
        var s = sim.State;
        s.PlayerNation = 183;
        var days = new HashSet<int>();
        var reviewed = new List<int>();
        for (int day = 1; day <= 29; day++)
        {
            s.Clock.Date = new GameDate(2000, 2, day);
            foreach (var n in sim.Ai.Review(1)) { reviewed.Add(n.Id); days.Add(day); }
        }
        Assert.True(days.Count > 1);
        Assert.Equal(s.Nations.Where(n => n.Exists && n.Id != s.PlayerNation && n.Economy.Gdp > 0)
            .Select(n => n.Id).OrderBy(x => x), reviewed.OrderBy(x => x));
    }

    [Fact]
    public void RiskOpportunityAndDiagnosticsAreIndependentOfGameState()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 17);
        var living = sim.State.Nations.Where(n => n.Exists).Take(2).ToArray();
        var home = living[0];
        var other = living[1];
        var normal = sim.Ai.Foreign(home, other, 1);
        other.Military.WarExhaustion = 1;
        Assert.True(sim.Ai.Foreign(home, other, 1).Score > normal.Score);
        Assert.True(sim.Ai.Foreign(home, other, 1, 2).Score < normal.Score);
        var hash = sim.StateHash();
        sim.Ai.Record(home.Id, "Test", "First", "Reason", normal);
        var snap = new SnapshotBuilder(sim).Build(true, 1);
        sim.Ai.Record(home.Id, "Test", "Second", "Reason", normal);
        Assert.Equal("First", snap.Decisions[(home.Id, "Test")].Action);
        Assert.Equal(hash, sim.StateHash());
    }

    [Fact]
    public void RankingIsCompleteOrderedAndUsesWorldShares()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 17);
        var rows = PowerRanking.Calculate(sim);
        Assert.Equal(sim.State.Nations.Count(n => n.Exists), rows.Length);
        Assert.Equal(1d, rows.Sum(x => x.GdpShare), 8);
        Assert.Equal(rows.OrderByDescending(x => x.Score).ThenBy(x => x.Nation), rows);
    }
}
