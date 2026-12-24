using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Tests;

public class AlertRankingTests
{
    private static (Simulation Sim, int Nation) Start(string code)
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        int id = sim.Map.Countries.Single(c => c.RealRef == code).Id;
        sim.State.PlayerNation = id;
        return (sim, id);
    }

    private static Alert A(string key) => new(key, AlertSeverity.Warning, key, "Text.");

    [Fact]
    public void OnlyTheMostCostlyInterruptAndAnswersAlwaysDo()
    {
        var (sim, id) = Start("ITA");
        var ranked = AlertRanking.Rank(sim, id, [A("tech_x"), A("econ_strain"), A("econ_default"), A("coup_risk"), A("blockade"), A("research_none"), A("war_3"), A("bloc_rules_1"), A("offer_9"), A("dip_x")]);
        int show = AlertRanking.For(sim.Content)!.Show;
        Assert.Equal("offer_9", ranked[0].Key);
        Assert.Equal("econ_default", ranked[1].Key);
        Assert.Equal(show, ranked.Count(a => a.Now));
        Assert.True(ranked.Skip(1).Zip(ranked.Skip(2)).All(p => p.First.Cost >= p.Second.Cost));
        Assert.All(ranked.Where(a => a.Key is "tech_x" or "dip_x"), a => Assert.False(a.Now));
        // Offers never lose their place, however many there are.
        Assert.All(AlertRanking.Rank(sim, id, Enumerable.Range(0, 9).Select(i => A($"offer_{i}"))), a => Assert.True(a.Now));
    }

    [Fact]
    public void ALargeShortageInterruptsAndASmallOneWaits()
    {
        var (sim, id) = Start("JPN");
        for (int i = 0; i < 40; i++) sim.Step();
        var n = sim.State.Nation(id);
        var steel = GoodsCatalog.For(sim.Content).Goods.Single(g => g.Id == "steel");
        n.Trade.Shortage[steel.Index] = 0.03;
        var small = AlertRanking.Rank(sim, id, [A("trade_short_steel")])[0];
        n.Trade.Shortage[steel.Index] = 0.6;
        var large = AlertRanking.Rank(sim, id, [A("trade_short_steel")])[0];
        Assert.False(small.Now);
        Assert.True(large.Now, $"cost {large.Cost}");
        Assert.Contains("Cost: about", large.Description);
        Assert.Equal("Industry", large.Topic);
    }

    /// <summary>Every alert the code can raise has its own rule, so a new one cannot slip in unranked.</summary>
    [Fact]
    public void EveryAlertHasARule()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "content", "alerts.json"))) root = root.Parent;
        var ranking = AlertRanking.For(TestContent.Load())!;
        var keys = Directory.EnumerateFiles(Path.Combine(root!.FullName, "src", "Meridian.Sim"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "new Alert\\(\\$?\"([^\"{]+)").Select(m => m.Groups[1].Value)).Distinct().ToList();
        Assert.True(keys.Count > 50);
        Assert.Empty(keys.Where(k => ranking.Rule(k) is null));
    }

    /// <summary>A nation born today has no trade routes until tomorrow; proposing to it used to crash the game.</summary>
    [Fact]
    public void TradingWithANationBornTodayIsRefusedNotACrash()
    {
        var (sim, id) = Start("ITA");
        for (int i = 0; i < 33; i++) sim.Step();
        Assert.False(TradeActions.Accepts(sim, id, 1) && double.IsInfinity(TradeRoutes.For(sim).CostBetween(id, 1))); // fills today's route table
        var parent = sim.State.Nation(sim.Map.Countries.Single(c => c.RealRef == "IND").Id);
        var land = sim.State.Provinces.Where(p => p.Owner == parent.Id && p.Id != parent.Capital).Take(5).Select(p => p.Id).ToList();
        var born = Politics.NationFactory.Secede(sim, parent, land, sim.State.Rng);
        Assert.NotNull(new ProposeAgreementCommand { Nation = id, Target = born.Id }.Validate(sim));
        for (int g = 0; g < GoodsCatalog.For(sim.Content).Count; g++) Assert.NotEqual(born.Id, TradeAiSystem.BestSeller(sim, id, g).Nation);
    }
}
