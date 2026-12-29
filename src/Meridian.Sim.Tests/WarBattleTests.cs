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

    [Fact]
    public void DevelopedProvincesTakeLongerButNotMostOfAYearToControl()
    {
        var sim = IndustryTests.Game();
        var s = sim.State;
        int cap = s.Nation(Iraq).Capital;
        var pr = s.Province(cap);
        pr.Infrastructure = 1;
        double plain = MilitaryModel.ControlDays(sim, cap);
        pr.Infrastructure = 30;
        double developed = MilitaryModel.ControlDays(sim, cap);
        Assert.True(developed > plain);
        Assert.True(developed < 2.5 * plain, $"{developed:0} days against {plain:0}");
    }

    [Fact]
    public void AWinnerPressesForItsGoalBeforeSettling()
    {
        var sim = IndustryTests.Game();
        var s = sim.State;
        MilitaryActions.DeclareWar(sim, Usa, Iraq, "none");
        var w = s.Military.Wars.Single(x => x.Involves(Iraq) && x.Involves(Usa));
        var p = MilitaryParams.For(sim.Content);
        double ws = p.AiPeaceMinWarscore + 5;
        // Winning on battles alone, the capital not yet taken: keep fighting.
        Assert.False(MilitaryModel.GoalHeld(s, w));
        Assert.True(MilitaryAiSystem.Pressing(sim, w, Usa, ws, 0.25));
        // But not forever, not when the score is overwhelming and not when tired.
        Assert.False(MilitaryAiSystem.Pressing(sim, w, Usa, ws, p.AiPeacePressMonths / 12.0));
        Assert.False(MilitaryAiSystem.Pressing(sim, w, Usa, p.AiPeacePressWarscore, 0.25));
        s.Nation(Usa).Military.WarExhaustion = p.AiPeacePressExhaustion;
        Assert.False(MilitaryAiSystem.Pressing(sim, w, Usa, ws, 0.25));
        s.Nation(Usa).Military.WarExhaustion = 0;
        // Holding the enemy capital is the goal of a war without claims.
        s.Province(s.Nation(Iraq).Capital).Controller = Usa;
        Assert.False(MilitaryAiSystem.Pressing(sim, w, Usa, ws, 0.25));
        // A war for claimed land goes on until most of it is held, not just one province.
        w.Goal = s.Provinces.Where(x => x.Owner == Iraq && x.Controller == Iraq).Take(4).Select(x => x.Id).ToList();
        s.Province(w.Goal[0]).Controller = Usa;
        Assert.True(MilitaryAiSystem.Pressing(sim, w, Usa, ws, 0.25));
        s.Province(w.Goal[1]).Controller = s.Province(w.Goal[2]).Controller = Usa;
        Assert.False(MilitaryAiSystem.Pressing(sim, w, Usa, ws, 0.25));
    }

    [Fact]
    public void OldClaimsFadeOnceTheHolderHasMadeTheLandItsOwn()
    {
        var sim = IndustryTests.Game();
        var s = sim.State;
        var land = s.Provinces.Where(x => x.Owner == Iraq && x.Id != s.Nation(Iraq).Capital).Take(6).ToList();
        foreach (var x in land) { x.Owner = x.Controller = Usa; x.Cores = [Iraq, Usa]; x.Cores.Sort(); x.Separatism = 10; }
        var restless = land[0];
        restless.Separatism = 100;
        var fresh = land[1];
        fresh.Cores = [Iraq]; // conquered too recently to be a core of ours
        var p = MilitaryParams.For(sim.Content);
        for (int m = 0; m < 12 * p.CoreFadeYears * 6; m++) MilitarySystem.FadeClaims(sim);
        Assert.Contains(Iraq, restless.Cores);
        Assert.Contains(Iraq, fresh.Cores);
        Assert.All(land.Skip(2), x => Assert.Equal([Usa], x.Cores));
    }

    [Fact]
    public void TakingClaimedLandIsResentedLess()
    {
        double Resentment(bool claimed)
        {
            var sim = IndustryTests.Game();
            var s = sim.State;
            var x = s.Provinces.First(x => x.Owner == Iraq && x.Id != s.Nation(Iraq).Capital && x.Gdp > 0);
            if (claimed) s.Nation(Usa).Focus.Claims.Add(new Ideas.LandClaim { Province = x.Id, UntilDay = s.Clock.Date.DayNumber + 999 });
            MilitaryActions.Cede(sim, Iraq, Usa, [x.Id]);
            return Brakes.Aggression(s, Iraq, Usa);
        }
        double plain = Resentment(false), just = Resentment(true);
        Assert.True(plain < 0);
        Assert.Equal(plain * MilitaryParams.For(IndustryTests.Game().Content).AeClaimed, just, 6);
    }
}
