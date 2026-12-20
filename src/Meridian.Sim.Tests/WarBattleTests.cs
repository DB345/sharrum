using Meridian.Sim.Core;
using Meridian.Sim.Logistics;
using Meridian.Sim.Military;

namespace Meridian.Sim.Tests;

/// <summary>
/// Alpha 6.8 regression: wars must turn into fighting. In Alpha 6.6 an observer campaign recorded 76 declarations and one land battle,
/// because the logistics AI judged every war unsustainable on the day it began (sustainability counted last month's depot top-up as
/// production, so a full depot could never look sustainable) and sued for a white peace before any army moved.
/// </summary>
public class WarBattleTests
{
    private const int Usa = IndustryTests.Usa, Iraq = 81;

    [Fact]
    public void AWellFundedNationCanSustainTheOpeningOfAWar()
    {
        var sim = IndustryTests.Game();
        MilitaryActions.DeclareWar(sim, Usa, Iraq, "none");
        sim.RunUntil(new GameDate(1999, 2, 1));
        var cat = LogisticsCatalog.For(sim.Content);
        var l = LogisticsSystem.Get(sim, Usa)!;
        Assert.True(l.Sustainability >= cat.Rules.AiPeaceSustainability, $"{l.Limit} {l.Sustainability:0.00}");
        // Purchasing capacity, not last month's top-up, is what keeps a war going.
        var cap = LogisticsSystem.Capacity(sim, cat, sim.State.Nation(Usa), l);
        Assert.True(cap[LogisticsCatalog.Ammunition] > 0 && cap[LogisticsCatalog.Fuel] > 0);
    }

    [Fact]
    public void AnUnsustainableWarIsStillFoughtThroughTheGracePeriod()
    {
        var sim = IndustryTests.Game();
        var s = sim.State;
        MilitaryActions.DeclareWar(sim, Usa, Iraq, "none");
        var war = s.Military.Wars.Single(w => w.Involves(Iraq) && w.Involves(Usa));
        var l = LogisticsSystem.Get(sim, Iraq)!;
        var grace = LogisticsCatalog.For(sim.Content).Rules.AiPeaceGraceMonths;
        Assert.True(grace > 0);
        // Empty depots from the first day: the defender must still fight rather than leave with a white peace.
        for (int i = 0; i < grace - 1; i++)
        {
            Array.Clear(l.Inventory);
            sim.RunUntil(s.Clock.Date.AddDays(28));
        }
        Assert.Contains(war, s.Military.Wars);
    }

    [Fact]
    public void DeclaredWarsTurnIntoLandBattles()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        sim.State.PlayerNation = 0;
        sim.RunUntil(new GameDate(2006, 1, 1));
        var s = sim.State;
        int declared = s.Military.History.Count(h => h.Outcome != "merged") + s.Military.Wars.Count;
        Assert.True(declared >= 5, $"only {declared} wars");
        // Alpha 6.6: ~1 battle per 40 wars. Every war should now average at least one land battle.
        Assert.True(s.Military.BattlesFought >= declared, $"{s.Military.BattlesFought} battles in {declared} wars");
        // No war ends in a white peace within its first month.
        Assert.DoesNotContain(s.Military.History, h => h.Outcome == "white" && h.EndDay - h.StartDay < 30);
    }

    [Fact]
    public void TheCampaignOpensAtNormalTension()
    {
        // Alpha 6.6 counted the decade before 1999 as calm, so tension opened at its cap and every hotspot fought in early 1999.
        var sim = IndustryTests.Game();
        var p = MilitaryParams.For(sim.Content);
        Assert.InRange(MilitaryAiSystem.Tension(sim.State, p), 0.9, 1.1);
    }

    [Fact]
    public void ReserveForcesUseLessThanForcesInTheField()
    {
        var sim = IndustryTests.Game();
        var cat = LogisticsCatalog.For(sim.Content);
        var (_, burn, _) = LogisticsSystem.Tally(sim, cat, Usa);
        var op = LogisticsSystem.OperationalBurn(sim, cat, Usa);
        // At the start nearly everything is at home and idle.
        Assert.True(op[LogisticsCatalog.Ammunition] < burn[LogisticsCatalog.Ammunition]);
        Assert.True(op[LogisticsCatalog.Ammunition] >= cat.Rules.WarReserveUse * burn[LogisticsCatalog.Ammunition] - 1e-9);
    }
}
