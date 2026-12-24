using Meridian.Sim.Economy;
using Meridian.Sim.Persistence;
using Meridian.Sim.Technology;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Tests;

public class TechTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static TechCatalog Cat => TechCatalog.For(TestContent.Load());
    private static TechParams P => TechParams.For(TestContent.Load());

    private static void StepMonths(Simulation sim, int months)
    {
        for (int i = 0; i < months; i++)
            do sim.Step(); while (sim.State.Clock.Date.Day != 1);
    }

    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;
    private static int Tech(string id) => Cat.IndexOf(id);

    /// <summary>Learns a tech and every missing prerequisite (test helper).</summary>
    private static void Teach(Simulation sim, int nation, int tech)
    {
        if (sim.State.Nation(nation).Tech.Known[tech]) return;
        foreach (var r in Cat.Techs[tech].Requires) Teach(sim, nation, r);
        TechModel.Learn(sim, nation, tech, TechSource.Research);
    }

    [Fact]
    public void CatalogCoversSixBranchesFourErasAndEightProjects()
    {
        var cat = Cat;
        Assert.Equal(new[] { "energy", "military", "digital", "biotech", "industry", "space" }, cat.Branches.Select(b => b.Id));
        Assert.Equal(4, cat.Eras.Count);
        Assert.Equal(8, cat.Projects.Count);
        Assert.True(cat.Count >= 90);
        Assert.Contains(cat.Techs, t => t.Year >= 2180);
        foreach (var t in cat.Techs)
            foreach (var r in t.Requires) Assert.True(cat.Techs[r].Year <= t.Year, $"{t.Id} requires later {cat.Techs[r].Id}");
        Assert.Contains(cat.Techs, t => t.Effects.Any(e => e.Kind == EffectKind.UnlockAutomation));
        foreach (var b in cat.Branches) Assert.All(cat.Techs.Where(t => t.Branch == b.Index), t => Assert.Contains(t.Index, b.Techs));
    }

    [Fact]
    public void RichNationsStartWithMoreTechsAndGdpIsUnchanged()
    {
        var sim = NewSim();
        var s = sim.State;
        var usa = s.Nation(Nation(sim, "USA"));
        var poor = s.Nations.Where(n => n.Exists && n.Economy.Gdp > 0).OrderBy(n => n.Economy.Modernization).First();
        Assert.True(usa.Tech.KnownCount > poor.Tech.KnownCount);
        Assert.True(poor.Tech.KnownCount > 0);
        // Effects are measured against each nation's 1999 techs, so techs leave the start economy untouched; only the
        // national heritage (a few percent at most) moves output on day one.
        foreach (var n in s.Nations.Where(n => n.Exists))
        {
            for (int k = 0; k < 4; k++) Assert.InRange(TechModel.OutputFactor(n.Tech, k), 1.0, 1.06);
            n.Ideas = new Meridian.Sim.Ideas.NationIdeas();
            TechModel.Recompute(Cat, GoodsCatalog.For(sim.Content).Count, s, n);
            for (int k = 0; k < 4; k++) Assert.Equal(1, TechModel.OutputFactor(n.Tech, k), 9);
            Assert.Equal(0, TechModel.Transition(n.Tech), 9);
            Assert.Equal(1, TechModel.Extraction(n.Tech), 9);
        }
        Assert.Equal(0, s.Tech.EraReached[0] == 0 ? 1 : 0); // the Information Age is reached at the start
    }

    [Fact]
    public void CostFallsWhenLateAndWithAdoptionAndRisesWhenEarly()
    {
        var p = P;
        var w = new TechWorld { Adoption = new double[Cat.Count] };
        var t = Cat.Techs.First(x => x.Year >= 2040);
        double onTime = TechModel.CostValue(p, w, t, t.Year);
        Assert.Equal(TechModel.AnchorCost(p, t), onTime, 6);
        Assert.True(TechModel.CostValue(p, w, t, t.Year - 10) > onTime * 2);
        double late = TechModel.CostValue(p, w, t, t.Year + p.BehindYears);
        Assert.Equal(onTime * (1 - p.BehindMax), late, 6);
        w.Adoption[t.Index] = 0.5;
        Assert.Equal(onTime * (1 - p.CatchupMax * 0.5), TechModel.CostValue(p, w, t, t.Year), 6);
    }

    [Fact]
    public void ResearchFollowsSpendingAndHumanCapital()
    {
        var sim = NewSim();
        var p = P;
        var n = sim.State.Nation(Nation(sim, "USA"));
        var (pts, lines) = TechModel.ResearchPoints(p, n);
        Assert.True(pts > 0);
        Assert.NotEmpty(lines);
        double research = n.Economy.Research;
        n.Economy.Research = 0;
        Assert.Equal(0, TechModel.ResearchPoints(p, n).Points);
        n.Economy.Research = research * 2;
        Assert.True(TechModel.ResearchPoints(p, n).Points > pts);
    }

    [Fact]
    public void NationsResearchAndEnterLaterErasOverTime()
    {
        var sim = NewSim();
        int usa = Nation(sim, "USA");
        int before = sim.State.Nation(usa).Tech.KnownCount;
        StepMonths(sim, 12 * 30);
        var nt = sim.State.Nation(usa).Tech;
        Assert.True(nt.KnownCount > before + 10, $"{before} -> {nt.KnownCount}");
        Assert.Contains(nt.Recent, e => e.Source == TechSource.Research);
        // Match TechReport.leaderEra. The US can gain technologies without leading the world.
        int leaderEra = sim.State.Nations.Where(n => n.Exists).Max(n => n.Tech.Era);
        Assert.True(leaderEra >= 1, "the leader should reach the AI Age by 2029");
        Assert.True(sim.State.Tech.EraReached[1] > 0);
        Assert.InRange(sim.State.Tech.Adoption.Max(), 0, 1);
    }

    [Fact]
    public void PlayerTargetIsResearchedFirst()
    {
        var sim = NewSim();
        int usa = Nation(sim, "USA");
        sim.State.PlayerNation = usa;
        var nt = sim.State.Nation(usa).Tech;
        int branch = Cat.Branches.Single(b => b.Id == "digital").Index;
        var target = Cat.Branches[branch].Techs.Select(i => Cat.Techs[i]).Where(t => !nt.Known[t.Index] && TechModel.Available(t, nt)).MaxBy(t => t.Year)!;
        sim.Enqueue(new SetResearchTargetCommand { Nation = usa, Tech = target.Id });
        sim.Step();
        Assert.Equal(target.Index, nt.Target[branch]);
        Assert.Equal(target.Index, TechModel.CurrentTarget(Cat, P, sim.State.Tech, nt, branch, TechModel.Year(sim.State)));
        sim.Enqueue(new SetResearchFocusCommand { Nation = usa, Focus = new double[] { 0, 0, 1, 0, 0, 0 } });
        sim.Step();
        Assert.Equal(1, nt.Focus[branch], 9);
        for (int i = 0; i < 120 && !nt.Known[target.Index]; i++) StepMonths(sim, 1);
        Assert.True(nt.Known[target.Index]);
        Assert.Equal(-1, nt.Target[branch]); // back to automatic
    }

    [Fact]
    public void LicencesMoveMoneyAndRefuseRivalsAndMilitary()
    {
        var sim = NewSim();
        var s = sim.State;
        var buyer = s.Nations.Where(n => n.Exists && n.Economy.Gdp > 50).OrderBy(n => n.Tech.KnownCount).First();
        var civilian = Cat.Techs.First(t => !t.Military && !buyer.Tech.Known[t.Index] && TechModel.Available(t, buyer.Tech)
                                            && s.Nations.Any(n => n.Id != buyer.Id && n.Tech.Known[t.Index]));
        var (seller, price) = TechActions.LicenseQuote(sim, buyer.Id, civilian.Index);
        Assert.NotEqual(0, seller);
        Assert.True(price >= P.LicenseMinPrice);
        double tb = buyer.Economy.Treasury, ts = s.Nation(seller).Economy.Treasury;
        TechActions.License(sim, buyer.Id, civilian.Index);
        Assert.True(buyer.Tech.Known[civilian.Index]);
        Assert.Equal(tb - price, buyer.Economy.Treasury, 6);
        Assert.Equal(ts + price, s.Nation(seller).Economy.Treasury, 6);
        Assert.Equal(TechSource.License, buyer.Tech.Recent[^1].Source);

        var military = Cat.Techs.First(t => t.Military && !buyer.Tech.Known[t.Index] && TechModel.Available(t, buyer.Tech));
        Assert.Equal(0, TechActions.LicenseQuote(sim, buyer.Id, military.Index).Seller);

        // When every nation that knows a tech is a rival, nobody sells.
        var other = Cat.Techs.First(t => !t.Military && !buyer.Tech.Known[t.Index] && TechModel.Available(t, buyer.Tech)
                                         && s.Nations.Any(n => n.Id != buyer.Id && n.Tech.Known[t.Index]));
        foreach (var n in s.Nations.Where(n => n.Id != buyer.Id && n.Tech.Known[other.Index])) buyer.Rivals.Add(n.Id);
        Assert.Equal(0, TechActions.LicenseQuote(sim, buyer.Id, other.Index).Seller);
    }

    [Fact]
    public void GiftsNeedKnowledgePrerequisitesAndNoRivalry()
    {
        var sim = NewSim();
        var s = sim.State;
        int usa = Nation(sim, "USA");
        var target = s.Nations.Where(n => n.Exists && n.Id != usa).OrderBy(n => n.Tech.KnownCount).First();
        var t = Cat.Techs.First(x => s.Nation(usa).Tech.Known[x.Index] && !target.Tech.Known[x.Index] && TechModel.Available(x, target.Tech));
        Assert.Null(TechActions.GiftProblem(sim, usa, target.Id, t.Index));
        Assert.NotNull(TechActions.GiftProblem(sim, target.Id, usa, t.Index)); // the target does not know it
        Assert.NotNull(TechActions.GiftProblem(sim, usa, usa, t.Index));
        target.Rivals.Add(usa);
        Assert.NotNull(TechActions.GiftProblem(sim, usa, target.Id, t.Index));
        target.Rivals.Remove(usa);
        TechActions.Gift(sim, usa, target.Id, t.Index);
        Assert.True(target.Tech.Known[t.Index]);
        Assert.Equal(TechSource.Gift, target.Tech.Recent[^1].Source);
        Assert.Equal(usa, target.Tech.Recent[^1].Other);
    }

    [Fact]
    public void ProjectsCollectContributionsCompleteAndGrant()
    {
        var sim = NewSim();
        var s = sim.State;
        int usa = Nation(sim, "USA"), jpn = Nation(sim, "JPN");
        s.PlayerNation = usa; // keep the AI from joining on its own
        int fusion = Cat.ProjectIndex("fusion_power");
        var def = Cat.Projects[fusion];
        Assert.NotNull(TechActions.StartProblem(sim, usa, fusion)); // fusion research is not known in 1999
        Teach(sim, usa, def.Unlock);
        Assert.Null(TechActions.StartProblem(sim, usa, fusion));
        sim.Enqueue(new StartProjectCommand { Nation = usa, Project = "fusion_power" });
        sim.Enqueue(new JoinProjectCommand { Nation = jpn, Project = "fusion_power" });
        sim.Step();
        var inst = TechActions.Instance(s, fusion)!;
        Assert.Equal(new[] { Math.Min(usa, jpn), Math.Max(usa, jpn) }, inst.Members);
        Assert.Equal(def.Contribution, s.Nation(usa).Economy.ProjectShare, 9);
        StepMonths(sim, 2);
        Assert.True(inst.Invested > 0);
        Assert.True(s.Nation(usa).Economy.SpendProjects > 0);

        // Fund it and let the minimum time pass.
        inst.Invested = def.Cost;
        inst.StartDay -= (int)(def.MinYears * 366);
        StepMonths(sim, 1);
        Assert.True(inst.Completed);
        foreach (var g in def.Grants)
        {
            Assert.True(s.Nation(usa).Tech.Known[g]);
            Assert.True(s.Nation(jpn).Tech.Known[g]);
        }
        Assert.Equal(0, s.Nation(usa).Economy.ProjectShare);
        Assert.True(TechModel.Transition(s.Nation(jpn).Tech) > 0);
        Assert.NotNull(TechActions.JoinProblem(sim, usa, fusion));
    }

    [Fact]
    public void LeavingTheLastMemberAbandonsAProjectAndFlagsAreSet()
    {
        var sim = NewSim();
        var s = sim.State;
        int usa = Nation(sim, "USA");
        s.PlayerNation = usa;
        int vax = Cat.ProjectIndex("global_vaccine_platform");
        Teach(sim, usa, Cat.Projects[vax].Unlock);
        TechActions.Start(sim, usa, vax);
        sim.Enqueue(new LeaveProjectCommand { Nation = usa, Project = "global_vaccine_platform" });
        sim.Step();
        Assert.Null(TechActions.Instance(s, vax));
        Assert.Equal(0, s.Nation(usa).Economy.ProjectShare);

        TechActions.Start(sim, usa, vax);
        var inst = TechActions.Instance(s, vax)!;
        inst.Invested = Cat.Projects[vax].Cost;
        inst.StartDay -= 3000;
        StepMonths(sim, 1);
        Assert.Contains("vaccine_platform", s.Tech.Flags);
        Assert.True(s.Nation(usa).Tech.Effects.Mortality > s.Nation(usa).Tech.Start.Mortality);
    }

    [Fact]
    public void AutomatedTierNeedsTheAiWorkforceTech()
    {
        var p = EconomyParams.For(TestContent.Load());
        Assert.NotEqual(4, EconomyModel.Tier(p, 1e5, 1e6));
        Assert.Equal(4, EconomyModel.Tier(p, 1e5, 1e6, automation: true));

        var sim = NewSim();
        int usa = Nation(sim, "USA");
        Assert.False(sim.State.Nation(usa).Economy.Automation);
        Teach(sim, usa, Tech("d_ai_workforce"));
        Assert.True(sim.State.Nation(usa).Economy.Automation);
    }

    [Fact]
    public void CommandsValidate()
    {
        var sim = NewSim();
        int usa = Nation(sim, "USA");
        var nt = sim.State.Nation(usa).Tech;
        var known = Cat.Techs.First(t => nt.Known[t.Index]);
        var locked = Cat.Techs.First(t => !TechModel.Available(t, nt) && !nt.Known[t.Index]);
        var military = Cat.Techs.First(t => t.Military && !nt.Known[t.Index]);
        foreach (var r in military.Requires) Teach(sim, usa, r);
        Assert.NotNull(new SetResearchFocusCommand { Nation = usa, Focus = new double[6] }.Validate(sim));
        Assert.NotNull(new SetResearchFocusCommand { Nation = usa, Focus = new double[] { 1, 1 } }.Validate(sim));
        Assert.Null(new SetResearchFocusCommand { Nation = usa, Focus = new double[] { 1, 0, 0, 0, 0, 0 } }.Validate(sim));
        Assert.NotNull(new SetResearchTargetCommand { Nation = usa, Tech = known.Id }.Validate(sim));
        Assert.NotNull(new SetResearchTargetCommand { Nation = usa, Tech = locked.Id }.Validate(sim));
        Assert.NotNull(new SetResearchTargetCommand { Nation = usa, Tech = "nope" }.Validate(sim));
        Assert.Null(new SetResearchTargetCommand { Nation = usa, Branch = "space" }.Validate(sim));
        Assert.NotNull(new LicenseTechCommand { Nation = usa, Tech = military.Id }.Validate(sim));
        Assert.NotNull(new LicenseTechCommand { Nation = usa, Tech = known.Id }.Validate(sim));
        Assert.NotNull(new GiftTechCommand { Nation = usa, Target = usa, Tech = known.Id }.Validate(sim));
        Assert.NotNull(new StartProjectCommand { Nation = usa, Project = "nope" }.Validate(sim));
        Assert.NotNull(new JoinProjectCommand { Nation = usa, Project = "space_elevator" }.Validate(sim));
        Assert.NotNull(new LeaveProjectCommand { Nation = usa, Project = "space_elevator" }.Validate(sim));
    }

    [Fact]
    public void AiUsesEveryChannelOverDecades()
    {
        var sim = NewSim(3);
        var s = sim.State;
        bool sawProject = false;
        for (int month = 0; month < 12 * 25; month++)
        {
            StepMonths(sim, 1);
            sawProject |= s.Tech.Projects.Count > 0;
        }
        Assert.Contains(s.Nations.SelectMany(n => n.Tech.Recent), e => e.Source is TechSource.License or TechSource.Gift);
        Assert.All(s.Nations.Where(n => n.Exists), n => Assert.Equal(1, n.Tech.Focus.Sum(), 6));
        Assert.Contains(s.Nations.Where(n => n.Exists).SelectMany(n => n.Tech.Recent), e => e.Source == TechSource.Research);

        // Projects require an unlock and a healthy sponsor. Check the observer horizon,
        // including projects abandoned before the final snapshot.
        while (!sawProject && s.Clock.Date.Year < 2050)
        {
            StepMonths(sim, 1);
            sawProject = s.Tech.Projects.Count > 0;
        }
        Assert.True(sawProject, "the AI should start a world project by 2050");
    }

    [Fact]
    public void TechStateRoundTripsThroughSaves()
    {
        var sim = NewSim(5);
        StepMonths(sim, 12 * 12);
        int usa = Nation(sim, "USA");
        int vax = Cat.ProjectIndex("global_vaccine_platform");
        if (TechActions.Instance(sim.State, vax) is null)
        {
            Teach(sim, usa, Cat.Projects[vax].Unlock);
            TechActions.Start(sim, usa, vax);
        }
        var bytes = SaveGame.Serialize(sim.State, sim.Content.ContentHash);
        var resumed = Simulation.FromState(SaveGame.Deserialize(bytes).State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        var a = sim.State.Nation(usa).Tech;
        var b = resumed.State.Nation(usa).Tech;
        Assert.Equal(a.KnownCount, b.KnownCount);
        Assert.Equal(a.Effects.Research, b.Effects.Research, 12);
        Assert.Equal(sim.State.Nation(usa).Economy.TechFactor.Tech, resumed.State.Nation(usa).Economy.TechFactor.Tech, 12);
        StepMonths(sim, 14);
        StepMonths(resumed, 14);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }
}
