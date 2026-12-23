using Meridian.Sim.Economy;
using Meridian.Sim.Ideas;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class AutomatedPathTests
{
    private const string Welfare = "welfare_state", Finance = "finance_hub", Research = "research_power", Resource = "resource_state";

    private static Simulation NewSim() => Simulation.NewGame(TestContent.Load(), 1);
    private static AutomatedPathCatalog Cat(Simulation sim) => AutomatedPathCatalog.For(sim.Content);

    /// <summary>Italy, raised to the Automated tier with sound books, a funded research budget and some resources.</summary>
    private static NationState Automated(Simulation sim, bool player = false)
    {
        int id = sim.Map.Countries.Single(c => c.RealRef == "ITA").Id;
        var n = sim.State.Nation(id);
        if (player) sim.State.PlayerNation = id;
        n.Tech.Known[TechCatalog.For(sim.Content).IndexOf("d_ai_workforce")] = true;
        Recompute(sim, n);
        var e = n.Economy;
        e.Tier = 4;
        e.Stability = 1.5;
        e.Debt = 0.4 * e.Gdp;
        e.Research = 0.03;
        e.Resources = 0.05 * e.Gdp;
        return n;
    }

    private static void Recompute(Simulation sim, NationState n)
        => TechModel.Recompute(TechCatalog.For(sim.Content), Trade.GoodsCatalog.For(sim.Content).Count, sim.State, n);

    private static void Months(Simulation sim, NationState n, int months)
    {
        for (int i = 0; i < months; i++) AutomatedPaths.Monthly(sim, n);
    }

    [Fact]
    public void PathsOpenAtTheAutomatedTierForThoseWhoQualify()
    {
        var sim = NewSim();
        var n = Automated(sim, player: true);
        var e = n.Economy;
        Assert.All(Cat(sim).Paths, p => Assert.Null(AutomatedPaths.ChooseProblem(sim, n.Id, p.Id)));
        e.Tier = 3;
        Assert.All(Cat(sim).Paths, p => Assert.NotNull(AutomatedPaths.ChooseProblem(sim, n.Id, p.Id)));
        e.Tier = 4;
        Assert.NotNull(AutomatedPaths.ChooseProblem(sim, n.Id, "nonsense"));

        e.Resources = 0;
        Assert.NotNull(AutomatedPaths.ChooseProblem(sim, n.Id, Resource));
        e.Research = 0.02;
        Assert.NotNull(AutomatedPaths.ChooseProblem(sim, n.Id, Research));
        e.Stability = 0.4;
        Assert.NotNull(AutomatedPaths.ChooseProblem(sim, n.Id, Finance));
        e.Stability = 1.5;
        e.Debt = e.Gdp;
        Assert.NotNull(AutomatedPaths.ChooseProblem(sim, n.Id, Finance));
        Assert.Null(AutomatedPaths.ChooseProblem(sim, n.Id, Welfare)); // open to anyone
    }

    [Fact]
    public void EachPathChangesTheEconomyAsDescribed()
    {
        var sim = NewSim();
        var n = Automated(sim, player: true);
        var (e, nt) = (n.Economy, n.Tech);
        var p = EconomyParams.For(sim.Content);
        var fp = sim.Map.Provinces.First(x => sim.State.Province(x.Id).Owner == n.Id && sim.State.Province(x.Id).Old > 0);
        var ps = sim.State.Province(fp.Id);
        var tech = e.TechFactor;
        double points = TechModel.ResearchPoints(TechParams.For(sim.Content), n).Points, extraction = TechModel.Extraction(nt);
        double stability = EconomyModel.StabilityTargetValue(p, n), output = EconomyModel.Output(p, fp, ps, e).Total, power = Energy.EnergyModel.PowerDemandGain(nt);
        void Take(string id)
        {
            n.Ideas.PathTaken = false;
            AutomatedPaths.Choose(sim, n, id);
        }

        Take(Resource);
        Assert.Equal(extraction * 1.4, TechModel.Extraction(nt), 1e-9);
        Assert.True(e.Path.Royalty > 1 && TechModel.ResearchPoints(TechParams.For(sim.Content), n).Points < points);
        Take(Finance);
        Assert.Equal(tech.Services * 1.2, e.TechFactor.Services, 1e-9);
        Assert.Equal(tech.Manufacturing * 0.85, e.TechFactor.Manufacturing, 1e-9);
        Assert.Equal(extraction, TechModel.Extraction(nt), 1e-9); // the old path's effects are gone
        Take(Research);
        Assert.Equal(points * 1.2, TechModel.ResearchPoints(TechParams.For(sim.Content), n).Points, 1e-9);
        Assert.Equal(power + 0.1, Energy.EnergyModel.PowerDemandGain(nt), 1e-9);
        Take(Welfare);
        Assert.Equal(Math.Min(p.StabMax, stability + 0.5), EconomyModel.StabilityTargetValue(p, n), 1e-9);
        Assert.True(EconomyModel.Output(p, fp, ps, e).Total > output); // the old keep producing
        EconomySystem.Aggregate(p, sim.Map, sim.State, n, sim.State.Provinces.Where(x => x.Owner == n.Id).Select(x => x.Id).ToList());
        Assert.Equal(EconomyModel.SocialRequired(p, e.Old / e.Population, e.Modernization) + 0.03, e.SocialRequired, 1e-9);
    }

    [Fact]
    public void APlayerWithoutAPathGetsNothingAndIsTold()
    {
        var sim = NewSim();
        var n = Automated(sim, player: true);
        Months(sim, n, 24);
        Assert.Equal("", n.Ideas.Path);
        Assert.Same(AutomatedPathDef.None, n.Economy.Path);
        Assert.Contains(AutomatedPaths.Alerts(sim, n), a => a.Key == "ideas_path");
        Assert.Contains("Choose a path", PlayerIdeas.Build(sim, n.Id)!.Paths.Status);

        var order = new ChoosePathCommand { Nation = n.Id, Path = Finance };
        Assert.Null(order.Validate(sim));
        order.Apply(sim);
        Assert.Equal(Finance, n.Economy.Path.Id);
        Assert.Empty(AutomatedPaths.Alerts(sim, n));
        Assert.Equal("Automated: Finance hub", AutomatedPaths.TierName(EconomyParams.For(sim.Content), n, sim.Content));
    }

    [Fact]
    public void SwitchingTakesTwentyYearsAndATransition()
    {
        var sim = NewSim();
        var cat = Cat(sim);
        var n = Automated(sim, player: true);
        AutomatedPaths.Choose(sim, n, Welfare);
        Assert.True(n.Ideas.PathActive);
        Months(sim, n, cat.SwitchMonths - 1);
        Assert.NotNull(AutomatedPaths.ChooseProblem(sim, n.Id, Research));
        Months(sim, n, 1);
        Assert.Null(AutomatedPaths.ChooseProblem(sim, n.Id, Research));
        AutomatedPaths.Choose(sim, n, Research);
        Assert.Same(AutomatedPathDef.None, n.Economy.Path);
        Months(sim, n, cat.TransitionMonths - 1);
        Assert.Same(AutomatedPathDef.None, n.Economy.Path);
        Months(sim, n, 1);
        Assert.Equal(Research, n.Economy.Path.Id);
    }

    [Fact]
    public void AMissedNeedWarnsThenEndsThePathAndADefaultEndsAFinanceHubAtOnce()
    {
        var sim = NewSim();
        var cat = Cat(sim);
        var n = Automated(sim, player: true);
        AutomatedPaths.Choose(sim, n, Research);
        n.Economy.Research = 0.01;
        Months(sim, n, cat.WarningMonths - 1);
        Assert.Equal(Research, n.Economy.Path.Id);
        Assert.Contains(AutomatedPaths.Alerts(sim, n), a => a.Key == "ideas_path_risk");
        n.Economy.Research = 0.03; // back in time: the count starts over
        Months(sim, n, 1);
        Assert.Empty(AutomatedPaths.Alerts(sim, n));
        n.Economy.Research = 0.01;
        Months(sim, n, cat.WarningMonths);
        Assert.Equal("", n.Ideas.Path);
        Assert.Same(AutomatedPathDef.None, n.Economy.Path);

        AutomatedPaths.Choose(sim, n, Finance); // a later path needs a transition, even after a loss
        Assert.False(n.Ideas.PathActive);
        n.Economy.DefaultMonthsLeft = 12;
        Months(sim, n, 1);
        Assert.Equal("", n.Ideas.Path);
    }

    [Fact]
    public void AiTakesTheFittingPathAndProtectsIt()
    {
        var sim = NewSim();
        var n = Automated(sim);
        var e = n.Economy;
        e.AiResearch = e.AiThrift = e.AiSocial = 1;
        e.Resources = 0;
        e.Research = 0.035;
        e.Stability = 0.2;
        AutomatedPaths.Monthly(sim, n);
        Assert.Equal(Research, n.Ideas.Path);
        // Its usual budget would be lower. It keeps the path's floor, even through a debt crisis.
        e.AiResearch = 0.5;
        e.Debt = 2 * e.Gdp;
        for (int i = 0; i < 24; i++) EconomyAiSystem.Decide(EconomyParams.For(sim.Content), e, null, sim, n.Id);
        Assert.Null(AutomatedPaths.MissedNeed(Cat(sim).Get(Research)!, e));

        // Held for less than 20 years, it stays, however well another path would fit.
        e.Resources = 0.4 * e.Gdp;
        AutomatedPaths.AiChoose(sim, Cat(sim), n);
        Assert.Equal(Research, n.Ideas.Path);
        n.Ideas.PathMonths = Cat(sim).SwitchMonths;
        AutomatedPaths.AiChoose(sim, Cat(sim), n);
        Assert.Equal(Resource, n.Ideas.Path);
    }

    [Fact]
    public void PathsSurviveSavingAndReplayTheSame()
    {
        var sim = NewSim();
        var n = Automated(sim, player: true);
        AutomatedPaths.Choose(sim, n, Finance);
        n.Ideas.PathMonths = 7;
        n.Ideas.PathMissed = 3;
        var loaded = Simulation.FromState(SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash)).State, sim.Content);
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        var copy = loaded.State.Nation(n.Id);
        Assert.Equal(Finance, copy.Economy.Path.Id);
        Assert.Equal(n.Economy.TechFactor, copy.Economy.TechFactor);
        for (int i = 0; i < 65; i++) { sim.Step(); loaded.Step(); }
        Assert.Equal(sim.StateHash(), loaded.StateHash());
    }

    [Fact]
    public void AFormedNationKeepsItsPath()
    {
        var sim = NewSim();
        var n = Automated(sim, player: true);
        AutomatedPaths.Choose(sim, n, Welfare);
        NationalIdeas.OnFormation(sim, n, "rome");
        Assert.Equal(Welfare, n.Economy.Path.Id);
    }
}
