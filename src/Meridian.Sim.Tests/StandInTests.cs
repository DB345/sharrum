namespace Meridian.Sim.Tests;

public class StandInTests
{
    private static StandInResult R(string nation, string strategy, double power, double end = 0.01) =>
        new(nation, strategy, 1, 20, power, 1000, 50, 0.5, 0.01, 0.01, end, 10, 10, 0, 0, 0, true);

    private static bool Passes(string check, IEnumerable<StandInResult> results) => StandIns.Judge(TestContent.Load(), results).Checks.Single(c => c.Name == check).Pass;

    [Fact]
    public void JudgeCatchesOneBestStrategyIdlePlayAndSnowballs()
    {
        IEnumerable<StandInResult> World(Func<string, string, double> power, double end = 0.01) =>
            StandIns.Starts.SelectMany(n => StandIns.Strategies.Select(s => R(n, s, power(n, s), s == "conqueror" ? end : 0.01)));
        Assert.False(Passes("standins.no_single_best", World((_, s) => s == "trader" ? 1 : 0.5)));
        Assert.True(Passes("standins.no_single_best", World((n, s) => s == (n == "USA" ? "builder" : "trader") ? 1 : 0.5)));
        Assert.False(Passes("standins.passive_never_best", World((n, s) => s == (n == "USA" ? "passive" : "trader") ? 1 : 0.5)));
        Assert.False(Passes("standins.no_snowball", World((_, _) => 1, 0.2)));
        Assert.True(Passes("standins.no_snowball", World((_, _) => 1, 0.02)));
    }

    [Theory]
    [InlineData("conqueror")]
    [InlineData("trader")]
    public void ScriptedPlayersFinishAndAreDeterministic(string strategy)
    {
        var content = TestContent.Load();
        var first = StandIns.Play(content, "IRN", strategy, 1, 2);
        Assert.True(first.Alive);
        Assert.Equal(first, StandIns.Play(content, "IRN", strategy, 1, 2));
    }
}
