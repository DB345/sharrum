using Meridian.Sim.Ages;
using Meridian.Sim.Core;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class AgeTests
{
    private static Simulation Start()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 17);
        sim.State.PlayerNation = Id(sim, "USA");
        return sim;
    }
    private static int Id(Simulation sim, string code) => sim.Map.Countries.Single(c => c.RealRef == code).Id;

    /// <summary>Puts a nation in an age by teaching it everything up to that year.</summary>
    private static NationState Advance(Simulation sim, int nation, int year)
    {
        var cat = TechCatalog.For(sim.Content);
        var n = sim.State.Nation(nation);
        for (int i = 0; i < cat.Count; i++) if (cat.Techs[i].Year <= year) n.Tech.Known[i] = true;
        n.Tech.Era = TechModel.Era(cat, TechParams.For(sim.Content), n.Tech);
        TechModel.Recompute(cat, Trade.GoodsCatalog.For(sim.Content).Count, sim.State, n);
        return n;
    }

    private static void SameAfterReload(Simulation sim)
    {
        var other = Simulation.FromState(SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash)).State, sim.Content);
        Assert.Equal(sim.StateHash(), other.StateHash());
        for (int i = 0; i < 40; i++) { sim.Step(); other.Step(); }
        Assert.Equal(sim.StateHash(), other.StateHash());
    }

    [Fact]
    public void NothingChangesInTheFirstAge()
    {
        var sim = Start();
        sim.RunUntil(new GameDate(1999, 4, 2));
        var s = sim.State;
        Assert.All(s.Nations.Where(n => n.Exists), n => { Assert.Equal(0, n.Age.WaterLoss); Assert.Equal(0, n.Age.Regime); });
        Assert.Empty(s.Ages.Stakes);
        Assert.NotNull(new SetRegimeCommand { Nation = s.PlayerNation, Regime = 1 }.Validate(sim));
        Assert.NotNull(new OrbitCommand { Nation = s.PlayerNation, Kind = "moon" }.Validate(sim));
        Assert.NotNull(new BuildWaterCommand { Nation = s.PlayerNation }.Validate(sim));
        Assert.Equal(1, s.Ages.StartRank[s.PlayerNation]);
    }

    [Fact]
    public void AlgorithmsRaiseOutputAndCostTrust()
    {
        var sim = Start();
        var n = Advance(sim, sim.State.PlayerNation, 2070);
        Assert.True(n.Tech.Era >= AgeRules.Ai);
        double output = n.Economy.TechFactor.Services;
        var cmd = new SetRegimeCommand { Nation = n.Id, Regime = 2 };
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        Assert.True(n.Economy.TechFactor.Services > output);
        Assert.NotNull(new SetRegimeCommand { Nation = n.Id, Regime = 0 }.Validate(sim)); // not again for five years
        sim.RunUntil(new GameDate(1999, 2, 2));
        Assert.True(n.Age.Legitimacy < 0);
        Assert.True(n.Economy.Workforce.Unemployment > 0);
        Assert.Equal(3, new SnapshotBuilder(sim).Build(true, 1).Ages!.Regimes.Length);
        SameAfterReload(sim);
    }

    [Fact]
    public void WaterRunsShortUntilWorksAreBuilt()
    {
        var sim = Start();
        var s = sim.State;
        var dry = Advance(sim, Id(sim, "EGY"), 2090);
        sim.RunUntil(new GameDate(1999, 2, 2));
        Assert.True(dry.Age.Water < 0.9);
        Assert.True(dry.Age.WaterLoss > 0);
        dry.Economy.Treasury = dry.Economy.Gdp;
        s.PlayerNation = dry.Id;
        double before = dry.Age.Water;
        var cmd = new BuildWaterCommand { Nation = dry.Id };
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        Assert.NotNull(cmd.Validate(sim));
        dry.Age.Building = 1;
        sim.RunUntil(new GameDate(1999, 3, 2));
        Assert.Equal(1, dry.Age.Works);
        Assert.True(dry.Age.Water > before + 0.05);
        // Twenty years on, fuel matters less and rare earths more.
        var cat = AgeCatalog.For(sim.Content);
        var goods = Trade.GoodsCatalog.For(sim.Content).Goods;
        int later = dry.Age.AutomationDay + 7400;
        Assert.True(AgeRules.Demand(cat, dry, goods.Single(g => g.Id == "oil").Index, later) < 0.7);
        Assert.True(AgeRules.Demand(cat, dry, goods.Single(g => g.Id == "rare_earths").Index, later) > 2);
    }

    [Fact]
    public void OrbitIsLimitedAndWorthFightingOver()
    {
        var sim = Start();
        var s = sim.State;
        var cat = AgeCatalog.For(sim.Content);
        int usa = s.PlayerNation, chn = Id(sim, "CHN");
        var a = Advance(sim, usa, 2130);
        var b = Advance(sim, chn, 2130);
        a.Economy.Treasury = b.Economy.Treasury = 1e6;
        a.Diplomacy.Influence = b.Diplomacy.Influence = 80;
        var claim = new OrbitCommand { Nation = usa, Kind = "belt" };
        Assert.Null(claim.Validate(sim));
        claim.Apply(sim);
        Assert.Equal(1, AgeRules.Held(s, usa));
        // Fill the belt with the other side's places: now one can only be taken.
        while (AgeRules.Free(cat, s, cat.StakeIndex("belt")) > 0) s.Ages.Stakes.Add(new Stake { Kind = "belt", Owner = chn });
        Assert.NotNull(claim.Validate(sim));
        var contest = new OrbitCommand { Nation = usa, Kind = "belt", Target = chn };
        Assert.Null(contest.Validate(sim));
        contest.Apply(sim);
        Assert.NotNull(contest.Validate(sim));
        Assert.Contains("orbit", MilitaryModel.CasusBelli(sim, chn, usa));
        // The peace can hand places over.
        var war = MilitaryActions.DeclareWar(sim, chn, usa, "orbit");
        int held = AgeRules.Held(s, usa), theirs = AgeRules.Held(s, chn);
        WarAims.Apply(sim, war, chn, usa, "orbit_rights");
        Assert.Equal(held - Math.Min(2, held), AgeRules.Held(s, usa));
        Assert.Equal(theirs + Math.Min(2, held), AgeRules.Held(s, chn));
        SameAfterReload(sim);
    }

    [Fact]
    public void ADrownedNationCanBuyEmptyLandAndNobodyResentsIt()
    {
        var sim = Start();
        var s = sim.State;
        int usa = s.PlayerNation, can = Id(sim, "CAN");
        s.Provinces.First(p => p.Owner == usa && p.Id != s.Nation(usa).Capital).Flooded = true;
        s.Climate.Stage = 3;
        s.Nation(usa).Economy.Treasury = 1e6;
        s.Nation(usa).Diplomacy.Influence = 80;
        Diplomacy.DiplomacyActions.AddModifier(s, can, usa, "improved", 60, 0);
        int land = s.Provinces.First(p => p.Owner == can && AgeRules.LandProblem(sim, usa, p.Id) is null).Id;
        int mexico = Id(sim, "MEX");
        double before = Diplomacy.DiplomacyModel.Opinion(sim, mexico, usa);
        new BuyLandCommand { Nation = usa, Province = land }.Apply(sim);
        Assert.Equal(usa, s.Province(land).Owner);
        Assert.False(s.Province(land).Unrecognized);
        Assert.Equal(before, Diplomacy.DiplomacyModel.Opinion(sim, mexico, usa), 1);
        Assert.NotNull(new BuyLandCommand { Nation = usa, Province = land }.Validate(sim));
    }

    [Fact]
    public void TheBiggestPayerLeadsAWorldProjectAndGainsMore()
    {
        var sim = Start();
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        int usa = s.PlayerNation, jpn = Id(sim, "JPN"), project = cat.ProjectIndex("first_starship");
        foreach (int id in new[] { usa, jpn }) Advance(sim, id, 2170);
        TechActions.Start(sim, usa, project);
        TechActions.Join(sim, jpn, project);
        double share = s.Nation(usa).Economy.ProjectShare;
        var push = new PushProjectCommand { Nation = usa, Project = "first_starship", Enabled = true };
        Assert.Null(push.Validate(sim));
        push.Apply(sim);
        Assert.True(s.Nation(usa).Economy.ProjectShare > 2 * share);
        sim.RunUntil(new GameDate(1999, 3, 2));
        var inst = TechActions.Instance(s, project)!;
        Assert.Equal(usa, TechActions.Leading(inst));
        inst.Invested = cat.Projects[project].Cost;
        inst.StartDay -= 20000;
        double a = s.Nation(usa).Tech.Effects.Research, b = s.Nation(jpn).Tech.Effects.Research;
        TechActions.Progress(sim);
        Assert.Equal(usa, inst.Leader);
        Assert.True(s.Nation(usa).Tech.Effects.Research - a > 1.3 * (s.Nation(jpn).Tech.Effects.Research - b));
        SameAfterReload(sim);
    }

    [Fact]
    public void ReviewsAreWrittenOnceAndKept()
    {
        var sim = Start();
        var r = Reviews.Write(sim);
        sim.State.Ages.Reviews.Add(r);
        Assert.True(r.Lines.Count >= 5);
        Assert.Equal(6, r.Powers.Count);
        Assert.NotEmpty(r.Ours[sim.State.PlayerNation]);
        Assert.Equal(sim.State.Provinces.Count, r.Owners.Length);
        Assert.Equal(0, r.BordersMoved, 3);
        var view = new SnapshotBuilder(sim).Build(true, 1).Ages!;
        Assert.Single(view.Reviews);
        SameAfterReload(sim);
    }

    [Fact]
    public void TheClimateRestorationGivesTheCoastBack()
    {
        var sim = Start();
        var s = sim.State;
        var x = s.Provinces.First(p => p.Owner == s.PlayerNation && p.Id != s.Nation(p.Owner).Capital);
        x.Flooded = true;
        s.Climate.Floods = 1;
        s.Tech.Flags.Add("restoration");
        sim.RunUntil(new GameDate(2000, 1, 2));
        Assert.False(x.Flooded);
        Assert.Equal(1, s.Climate.Recovered);
        Assert.True(s.Climate.Cooling > 0);
    }
}
