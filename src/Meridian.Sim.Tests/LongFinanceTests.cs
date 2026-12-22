using Meridian.Sim.Core;

namespace Meridian.Sim.Tests;

/// <summary>A 60-year campaign, in its own class so it runs alongside the rest of the suite.</summary>
public class LongFinanceTests
{
    [Fact]
    public void NoNationHoldsMoreThan200BondsAfter60Years()
    {
        var sim = IndustryTests.Game(0, 1);
        sim.RunUntil(new GameDate(2059, 1, 1));
        var worst = sim.State.Nations.Where(n => n.Exists).MaxBy(n => sim.State.Finance.Nations[n.Id].Ladder.Count)!;
        Assert.True(sim.State.Finance.Nations[worst.Id].Ladder.Count <= 200, $"{worst.Name}: {sim.State.Finance.Nations[worst.Id].Ladder.Count} bonds");
        foreach (var n in sim.State.Nations.Where(n => n.Exists))
        {
            var bonds = sim.State.Finance.Nations[n.Id].Ladder.Where(t => t.Holder == 0).ToList();
            Assert.Equal(bonds.Count, bonds.Select(t => t.Due).Distinct().Count());
        }
        Assert.Equal(sim.StateHash(), IndustryTests.Restore(sim).StateHash());
    }
}
