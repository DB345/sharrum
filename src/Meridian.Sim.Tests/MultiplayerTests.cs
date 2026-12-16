using Meridian.Sim.Commands;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Tests;

public class MultiplayerTests
{
    [Fact]
    public void SeatLimitsAndOwnershipSurviveSave()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 17);
        var s = sim.State;
        var ids = s.Nations.Where(n => n.Exists).Take(9).Select(n => n.Id).ToArray();
        Assert.Throws<ArgumentException>(() => new MultiplayerSession(sim, ids));
        Assert.Throws<ArgumentException>(() => new MultiplayerSession(sim, ids[0]));
        Assert.Throws<ArgumentException>(() => new MultiplayerSession(sim, ids[0], ids[0]));
        Assert.Throws<ArgumentException>(() => new MultiplayerSession(sim, ids[0], 0));
        var game = new MultiplayerSession(sim, ids[..8]);
        Assert.Throws<UnauthorizedAccessException>(() => game.Visit(ids[8]));
        Assert.NotNull(new SetPlayerNationCommand().Validate(sim));
        var saved = SaveGame.Deserialize(SaveGame.Serialize(s, "test")).State;
        Assert.Equal(ids[..8], saved.HumanNations);
        Assert.False(saved.IsHuman(ids[8]));
        Assert.All(ids[..8], id => Assert.True(saved.IsHuman(id)));
        var date = s.Clock.Date;
        for (int i = 0; i < 8; i++)
        {
            Assert.Equal(date, s.Clock.Date);
            Assert.Null(game.Visit(ids[i], new("ready", 0)).Error);
        }
        Assert.NotEqual(date.Month, s.Clock.Date.Month);
        Assert.NotNull(game.Visit(ids[0], new("ready", 0)).Error);
        Assert.All(game.Visit(ids[0]).Seats, seat => Assert.False(seat.Ready));
    }

    [Fact]
    public void OrdersAndViewsAreBoundToTheSeat()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 17);
        const int a = 183, b = 1;
        var game = new MultiplayerSession(sim, a, b);
        foreach (int id in new[] { a, b })
            Assert.Equal(id, new SnapshotBuilder(sim, id).Build(true, 1).PlayerNation);
        Assert.Equal(0, sim.State.PlayerNation);
        var before = game.Visit(b);
        Assert.NotNull(game.Visit(a, new("tax", 0, b, 2)).Error);
        Assert.Null(game.Visit(a, new("tax", 0, b, .25)).Error);
        Assert.Equal(.25, game.Visit(a).TaxRate);
        Assert.Equal(before.TaxRate, game.Visit(b).TaxRate);
        Assert.NotNull(game.Visit(a, new("ready", 0)).Error);
        Assert.Null(game.Visit(a, new("pact", 1, b)).Error);
        var offer = Assert.Single(game.Visit(b).Offers);
        Assert.Empty(game.Visit(a).Offers);
        Assert.NotNull(game.Visit(a, new("accept", 2, offer.Id)).Error);
        Assert.Null(game.Visit(b, new("accept", 2, offer.Id)).Error);
        Assert.Empty(game.Visit(b).Offers);
    }
}
