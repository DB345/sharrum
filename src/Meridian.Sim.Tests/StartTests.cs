using Meridian.Sim.Content;
using Meridian.Sim.Ideas;
using Meridian.Sim.Military;

namespace Meridian.Sim.Tests;

public class StartTests
{
    [Fact]
    public void ThreeStartsRunFromEasyToHardAndHaveTheirOwnAmbitions()
    {
        var content = TestContent.Load();
        var starts = RecommendedStarts.For(content);
        Assert.Equal(new[] { "Easy", "Medium", "Hard" }, starts.Select(x => x.Level));
        Assert.All(starts, x => Assert.Equal(3, AmbitionCatalog.For(content).Start(x.Nation).Count));
    }

    [Fact]
    public void EthiopiaCanEndItsWarWithinTwoYears()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        int id = sim.Map.Countries.Single(c => c.RealRef == "ETH").Id;
        sim.State.PlayerNation = id;
        Assert.True(MilitaryModel.AtWar(sim.State, id));
        for (int day = 0; day < 730 && MilitaryModel.AtWar(sim.State, id); day++)
        {
            sim.Step();
            if (sim.State.Military.Offers.FirstOrDefault(o => o.To == id && o.Terms.All(t => t.Kind == "white")) is { } offer)
                new AnswerPeaceCommand { Nation = id, Offer = offer.Id, Accept = true }.Apply(sim);
        }
        Assert.False(MilitaryModel.AtWar(sim.State, id));
    }
}
