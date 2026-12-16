using System.Text.Json;
using Meridian.Sim.Core;
using Meridian.Sim.Ideas;
using Meridian.Sim.Persistence;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class NationalIdeasTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;
    private static IdeasCatalog Cat(Simulation sim) => IdeasCatalog.For(sim.Content);

    /// <summary>Pretends the nation has gained this many technologies during the campaign.</summary>
    private static void Gain(NationState n, int techs) => n.Ideas.StartTechs = n.Tech.KnownCount - techs;

    [Fact]
    public void EveryNationStartsWithASetMajorsTheirOwn()
    {
        var sim = NewSim();
        var cat = Cat(sim);
        foreach (var n in sim.State.Nations) Assert.NotNull(cat.Set(n.Ideas.Set));
        Assert.Equal("ita", sim.State.Nation(Nation(sim, "ITA")).Ideas.Set);
        Assert.Equal("usa", sim.State.Nation(Nation(sim, "USA")).Ideas.Set);
        Assert.StartsWith("t_", sim.State.Nation(Nation(sim, "LUX")).Ideas.Set);
        // At least 40 hand-written nations, and a set for every formation.
        Assert.True(cat.Sets.Count(s => s.Nation.Length > 0) >= 40);
        var rules = TestContent.Load().Documents["formations.json"].GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("Id").GetString()!).ToList();
        Assert.All(rules, id => Assert.NotNull(cat.ForFormation(id)));
    }

    [Fact]
    public void HeritageCountsFromDayOne()
    {
        var sim = NewSim();
        var ita = sim.State.Nation(Nation(sim, "ITA"));
        // Italian industrial districts: more manufacturing output than its technologies alone give.
        Assert.True(TechModel.OutputFactor(ita.Tech, 1) > 1.02);
        Assert.True(ita.Economy.TechFactor.Manufacturing > 1.02);
    }

    [Fact]
    public void ReformsUnlockWithTechnologiesGainedAndArePermanent()
    {
        var sim = NewSim();
        int ita = Nation(sim, "ITA");
        var n = sim.State.Nation(ita);
        sim.Enqueue(new Commands.SetPlayerNationCommand { Nation = ita });
        sim.Step();
        Assert.NotNull(NationalIdeas.ChooseProblem(sim, ita, 0, 0));
        Gain(n, Cat(sim).ReformTechs[0]);
        Assert.Null(NationalIdeas.ChooseProblem(sim, ita, 0, 1));
        Assert.NotNull(NationalIdeas.ChooseProblem(sim, ita, 1, 0));
        double before = n.Tech.Effects.Transmission;
        sim.Enqueue(new ChooseReformCommand { Nation = ita, Tier = 0, Option = 1 }); // Italy: grid expansion
        sim.Step();
        Assert.Equal(1, n.Ideas.Reforms[0]);
        Assert.True(n.Tech.Effects.Transmission > before);
        Assert.NotNull(NationalIdeas.ChooseProblem(sim, ita, 0, 0));
    }

    [Fact]
    public void AiAdoptsReformsAndCompletesItsProject()
    {
        var sim = NewSim();
        var n = sim.State.Nation(Nation(sim, "DEU"));
        Gain(n, Cat(sim).ReformTechs[2]);
        NationalIdeas.Monthly(sim);
        Assert.All(n.Ideas.Reforms, r => Assert.True(r >= 0));
        Assert.True(n.Ideas.ProjectStarted);
        Assert.False(n.Ideas.ProjectDone);
        var set = Cat(sim).Set(n.Ideas.Set)!;
        Assert.Equal("transition", set.Project.Goal);
        double flex = n.Tech.Effects.GridFlex;
        // Germany's Energiewende is a transition goal: pretend the grid got there.
        n.Tech.Effects.Transition = n.Tech.Start.Transition + set.Project.Amount + 0.01;
        NationalIdeas.Monthly(sim);
        Assert.True(n.Ideas.ProjectDone);
        Assert.True(n.Tech.Effects.GridFlex > flex);
    }

    [Fact]
    public void FormingANationSwapsTheSetKeepingAHalfStrengthLegacyAndReformSlots()
    {
        var sim = NewSim();
        var n = sim.State.Nation(Nation(sim, "ITA"));
        var cat = Cat(sim);
        Gain(n, cat.ReformTechs[1]);
        NationalIdeas.Monthly(sim);
        Assert.Equal(2, n.Ideas.Reforms.Count(r => r >= 0));
        double manufacturing = n.Tech.Effects.Output[1];
        NationalIdeas.OnFormation(sim, n, "rome");
        Assert.Equal("f_rome", n.Ideas.Set);
        Assert.Equal("ita", n.Ideas.Legacy);
        Assert.Equal(2, n.Ideas.CarriedSlots);
        // The AI fills the carried slots from the new set straight away; the third waits for new techs.
        Assert.Equal(2, n.Ideas.Reforms.Count(r => r >= 0));
        Assert.Equal(2, NationalIdeas.Unlocked(cat, n));
        // The Italian heritage now counts at half strength.
        var m = TechModel.New(TechCatalog.For(sim.Content), Trade.GoodsCatalog.For(sim.Content).Count);
        NationalIdeas.AddEffects(cat, n, m);
        var ita = cat.Set("ita")!;
        double half = ita.Heritage.Effects.Where(e => e.Kind == EffectKind.Output && e.Index == 1).Sum(e => e.Value) * cat.LegacyScale;
        var rome = cat.Set("f_rome")!;
        double own = rome.Heritage.Effects.Concat(n.Ideas.Reforms.Select((r, t) => r >= 0 ? cat.Reforms[rome.Reforms[t][r]].Effects : default).Where(x => !x.IsDefault).SelectMany(x => x))
            .Where(e => e.Kind == EffectKind.Output && e.Index == 1).Sum(e => e.Value);
        Assert.Equal(half + own, m.Output[1], 9);
        Assert.NotEqual(manufacturing, n.Tech.Effects.Output[1]);
    }

    [Fact]
    public void ASecedingNationGetsARegionalTemplate()
    {
        var sim = NewSim();
        var s = sim.State;
        var parent = s.Nation(Nation(sim, "ESP"));
        var provinces = s.Provinces.Where(p => p.Owner == parent.Id && p.Id != parent.Capital).OrderBy(p => p.Id).Take(2).Select(p => p.Id).ToList();
        var n = Politics.NationFactory.Secede(sim, parent, provinces, s.Rng);
        Assert.StartsWith("t_europe_", n.Ideas.Set);
        Assert.Equal(n.Tech.KnownCount, n.Ideas.StartTechs);
    }

    [Fact]
    public void IdeasSurviveSaveAndLoad()
    {
        var sim = NewSim();
        var n = sim.State.Nation(Nation(sim, "JPN"));
        Gain(n, Cat(sim).ReformTechs[2]);
        NationalIdeas.Monthly(sim);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        var m = resumed.State.Nation(n.Id);
        Assert.Equal(n.Ideas.Reforms, m.Ideas.Reforms);
        Assert.Equal(n.Tech.Effects.PowerDemand, m.Tech.Effects.PowerDemand, 9);
        sim.RunUntil(new GameDate(1999, 3, 1));
        resumed.RunUntil(new GameDate(1999, 3, 1));
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

    [Fact]
    public void ThePlayerSeesTheirIdeas()
    {
        var sim = NewSim();
        int ita = Nation(sim, "ITA");
        var view = PlayerIdeas.Build(sim, ita)!;
        Assert.Equal("Industrial districts", view.Heritage.Name);
        Assert.Contains("manufacturing output", view.Heritage.Effects);
        Assert.Equal(3, view.Tiers.Length);
        Assert.False(view.Tiers[0].Unlocked);
        Assert.Equal("Close the regional gap", view.ProjectName);
    }
}
