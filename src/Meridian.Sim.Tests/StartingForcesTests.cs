using Meridian.Sim.Military;

namespace Meridian.Sim.Tests;

/// <summary>Alpha 6.8 (Claude): 1999 forces follow real military spending, and ships and aircraft are priced near world prices.</summary>
public class StartingForcesTests
{
    private static int Nation(Simulation sim, string realRef)
        => sim.State.Nations.First(n => n.Exists && n.StartCountry > 0 && sim.Map.Country(n.StartCountry).RealRef == realRef).Id;

    [Fact]
    public void ListedNationsStartAtTheir1999Spending()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var cat = MilitaryCatalog.For(sim.Content);
        foreach (var tag in new[] { "USA", "CHN", "RUS", "ISR", "JPN" })
            Assert.Equal(cat.StartSpending[tag], sim.State.Nation(Nation(sim, tag)).Economy.Military, 9);
    }

    [Fact]
    public void TheBalanceOf1999IsRecognizable()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var f = MilitaryAiSystem.Forces.Of(sim);
        int usa = Nation(sim, "USA"), chn = Nation(sim, "CHN"), ind = Nation(sim, "IND"), rus = Nation(sim, "RUS"), jpn = Nation(sim, "JPN");
        var others = sim.State.Nations.Where(n => n.Exists && n.Id != usa).Select(n => n.Id).ToList();
        // The US has the strongest navy and air force by a wide margin.
        Assert.True(f.Naval[usa] > 2 * others.Max(x => f.Naval[x]), $"US navy {f.Naval[usa]:F1}");
        Assert.True(f.Air[usa] > 2 * others.Max(x => f.Air[x]), $"US air {f.Air[usa]:F1}");
        // China fields the largest army, ahead of India; Russia's is larger than any European army.
        Assert.True(f.Land[chn] > f.Land[ind] && f.Land[chn] > f.Land[usa]);
        foreach (var tag in new[] { "FRA", "GBR", "DEU", "ITA" }) Assert.True(f.Land[rus] > f.Land[Nation(sim, tag)], tag);
        // A rich nation's warships cost less than a wage-based index would make them: Japan out-builds India at sea.
        var p = MilitaryParams.For(sim.Content);
        var jn = sim.State.Nation(jpn);
        Assert.True(MilitaryModel.EquipmentCostIndex(p, sim.State, jn) < MilitaryModel.CostIndex(p, sim.State, jn));
        Assert.True(f.Naval[jpn] > f.Naval[ind]);
    }
}
