using Meridian.Sim.Economy;
using Meridian.Sim.Persistence;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class DeclineTests
{
    private static Simulation NewSim() => Simulation.NewGame(TestContent.Load(), 1);
    private static NationState Leader(Simulation sim) => sim.State.Nations.MaxBy(n => n.Economy.Gdp)!;

    /// <summary>Every pressure at its worst.</summary>
    private static void Burden(NationState n)
    {
        var e = n.Economy;
        e.Old = e.Working;
        e.Debt = 2 * e.Gdp;
        e.SpendMilitary = 0.1 * e.Gdp / 12;
        e.Manufacturing = 0;
    }

    [Fact]
    public void EachPressureAddsStrainAndRelievingItRemovesIt()
    {
        var sim = NewSim();
        var d = DeclineParams.For(sim.Content);
        var e = Leader(sim).Economy;
        double At(int i) => Decline.Pressures(d, e, 0.2)[i].Value;
        (e.Old, e.Debt, e.SpendMilitary, e.SpendStrategic, e.SpendMobilization, e.Manufacturing) = (0, 0, 0, 0, 0, 0.3 * e.Gdp);
        Assert.All(Decline.Pressures(d, e, 0.2), x => Assert.Equal(0, x.Value));
        e.Old = 0.3 * e.Working;
        Assert.True(At(0) > 0);
        e.SpendMilitary = 0.05 * e.Gdp / 12;
        Assert.True(At(1) > 0);
        e.Debt = 0.9 * e.Gdp;
        Assert.True(At(2) > 0);
        e.Manufacturing = 0.08 * e.Gdp;
        Assert.True(At(3) > 0);
        // No single pressure is enough on its own: decline needs several at once.
        Assert.All(new[] { d.Ageing.Max, d.Overreach.Max, d.Debt.Max, d.Industry.Max }, max => Assert.True(max < d.Enter));
    }

    [Fact]
    public void StrainBuildsSlowlyAndDeclineLastsUntilItIsWellRelieved()
    {
        var sim = NewSim();
        var d = DeclineParams.For(sim.Content);
        var n = Leader(sim);
        var e = n.Economy;
        Burden(n);
        int months = 0;
        while (!e.Declining && months < 600) { Decline.Monthly(sim, n, 0.2); months++; }
        Assert.InRange(months, 36, 240);
        (e.Old, e.Debt, e.SpendMilitary, e.Manufacturing) = (0, 0, 0, 0.3 * e.Gdp);
        while (e.Strain > d.Exit + 1) Decline.Monthly(sim, n, 0.2);
        Assert.True(e.Declining && e.Strain < d.Enter);
        for (int i = 0; i < 24; i++) Decline.Monthly(sim, n, 0.2);
        Assert.False(e.Declining);
    }

    [Fact]
    public void DeclineWearsDownAdvancedNationsMoreThanPoorOnes()
    {
        var sim = NewSim();
        var (d, p) = (DeclineParams.For(sim.Content), EconomyParams.For(sim.Content));
        var e = Leader(sim).Economy;
        Assert.Equal(0, Decline.WearRate(d, p, e, 100));
        e.Declining = true;
        Assert.Equal(d.Wear, Decline.WearRate(d, p, e, 100), 1e-12);
        Assert.True(Decline.WearRate(d, p, e, 5) < 0.1 * d.Wear);
        // At the top, decline outpaces growth.
        Assert.True(Decline.WearRate(d, p, e, 110) > EconomyModel.DriftRate(p, e) * EconomyModel.DriftSlowdown(p, 110));
    }

    [Fact]
    public void AiInDeclineCutsArmsInPeacetimeAndAimsForLessDebt()
    {
        var sim = NewSim();
        var d = DeclineParams.For(sim.Content);
        var n = Leader(sim);
        n.Economy.AiMilitary = 0.06;
        for (int i = 0; i < 60; i++) EconomyAiSystem.Decide(EconomyParams.For(sim.Content), n.Economy, null, sim, n.Id);
        double before = n.Economy.Military;
        n.Economy.Declining = true;
        for (int i = 0; i < 60; i++) EconomyAiSystem.Decide(EconomyParams.For(sim.Content), n.Economy, null, sim, n.Id);
        Assert.True(before > d.Overreach.From);
        Assert.True(n.Economy.Military <= d.Overreach.From + 1e-9);
        Assert.Equal(d.AiDebtCut, Decline.AiReform(sim, n).DebtCut);
    }

    [Fact]
    public void ThePlayerSeesStrainItsCausesAndTheTurn()
    {
        var sim = NewSim();
        var n = Leader(sim);
        sim.State.PlayerNation = n.Id;
        Burden(n);
        var view = EconomyPresentation.Player(sim, n.Id);
        Assert.Equal(4, view!.StrainBreakdown.Lines.Length);
        for (int i = 0; i < 300; i++) Decline.Monthly(sim, n, 0.2);
        Assert.True(EconomyPresentation.Player(sim, n.Id)!.Declining);
        Assert.Contains("debt", Decline.Causes(DeclineParams.For(sim.Content), n.Economy, 0.2));
        var ctx = new Presentation.PresentationContext(sim, n.Id, 1, 1);
        Assert.Contains(new EconomyPresentation().Alerts(ctx), a => a.Key == "econ_decline");
    }

    [Fact]
    public void DeclineSurvivesSavingAndReplaysTheSame()
    {
        var sim = NewSim();
        var n = Leader(sim);
        n.Economy.Strain = 60;
        n.Economy.Declining = true;
        var loaded = Simulation.FromState(SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash)).State, sim.Content);
        Assert.True(loaded.State.Nation(n.Id).Economy.Declining);
        for (int i = 0; i < 65; i++) { sim.Step(); loaded.Step(); }
        Assert.Equal(sim.StateHash(), loaded.StateHash());
    }
}
