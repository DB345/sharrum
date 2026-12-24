using Meridian.Sim.Diplomacy;
using Meridian.Sim.Ideas;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class FirstYearTests
{
    private static (Simulation Sim, NationState Nation) Start(string code)
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var n = sim.State.Nation(sim.Map.Countries.Single(c => c.RealRef == code).Id);
        sim.State.PlayerNation = n.Id;
        Try(sim, new FirstYearCommand { Nation = n.Id });
        return (sim, n);
    }

    private static bool Try(Simulation sim, Commands.ICommand command)
    {
        if (command.Validate(sim) is not null) return false;
        command.Apply(sim);
        return true;
    }

    private static string Name(Simulation sim, int id) => sim.State.Nation(id).Name;

    [Fact]
    public void TasksFitTheNation()
    {
        var (ethiopia, e) = Start("ETH");
        Assert.Equal(("peace", "Eritrea"), (e.FirstYear.Test, Name(ethiopia, e.FirstYear.Foe)));
        Assert.Equal(("access", "Djibouti"), (e.FirstYear.Treaty, Name(ethiopia, e.FirstYear.Partner)));
        var (iran, i) = Start("IRN");
        Assert.Equal(("conflict", "Iraq"), (i.FirstYear.Test, Name(iran, i.FirstYear.Foe)));
        // No hostile neighbour of the United States can be fought safely: Russia has a deterrent.
        var (_, u) = Start("USA");
        Assert.Equal("sanction", u.FirstYear.Test);
        Assert.False(u.FirstYear.Signed);
        var (_, c) = Start("ITA");
        Assert.Equal("envoy", c.FirstYear.Test);
    }

    [Theory]
    [InlineData("ETH")]
    [InlineData("IRN")]
    [InlineData("USA")]
    public void FollowingTheGuideFinishesItWithinEighteenMonths(string code)
    {
        var (sim, n) = Start(code);
        var s = sim.State;
        var g = n.FirstYear;
        for (int day = 0; day < 548 && g.On; day++)
        {
            sim.Step();
            if (s.Clock.Date.Day != 5) continue;
            if (!g.Fixed && g.Seller > 0) Try(sim, new ProposeAgreementCommand { Nation = n.Id, Target = g.Seller });
            if (!g.Signed && g.Treaty == "access") Try(sim, new ProposeAgreementCommand { Nation = n.Id, Target = g.Partner });
            if (!g.Signed && g.Partner > 0) Try(sim, new OfferTreatyCommand { Nation = n.Id, Target = g.Partner, Kind = g.Treaty });
            if (g.Passed) continue;
            if (g.Test == "sanction") Try(sim, new ImposeSanctionCommand { Nation = n.Id, Target = g.Foe, Kind = "embargo" });
            if (g.Test == "peace" && s.Military.Offers.FirstOrDefault(o => o.To == n.Id) is { } offer)
                Try(sim, new AnswerPeaceCommand { Nation = n.Id, Offer = offer.Id, Accept = true });
            if (g.Test != "conflict") continue;
            if (Conflicts.Between(s, n.Id, g.Foe) is not { } c) Try(sim, new StartConflictCommand { Nation = n.Id, Target = g.Foe });
            else if ((c.A == n.Id ? c.Score : -c.Score) >= FirstYearParams.For(sim.Content).WinScore) Try(sim, new OfferCeasefireCommand { Nation = n.Id, Conflict = c.Id });
        }
        Assert.True(g.Done, string.Join("; ", FirstYear.Tasks(sim, n).Where(t => !t.Done).Select(t => t.Text)));
        Assert.All(FirstYear.Tasks(sim, n), t => Assert.True(t.Done));
    }

    [Fact]
    public void WithoutAGuideNothingIsTrackedAndASaveKeepsTheGuide()
    {
        var (sim, n) = Start("ETH");
        Assert.All(sim.State.Nations.Where(x => x != n), x => Assert.False(x.FirstYear.On));
        for (int i = 0; i < 40; i++) sim.Step();
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".sav");
        sim.Save(path);
        var again = Simulation.Load(path, sim.Content);
        File.Delete(path);
        for (int i = 0; i < 40; i++) { sim.Step(); again.Step(); }
        Assert.Equal(StateHasher.Hash(sim.State), StateHasher.Hash(again.State));
        Assert.True(Try(sim, new FirstYearCommand { Nation = n.Id, On = false }));
        Assert.NotNull(new FirstYearCommand { Nation = n.Id, On = false }.Validate(sim));
    }
}
