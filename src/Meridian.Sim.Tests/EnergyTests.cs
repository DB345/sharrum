using Meridian.Sim.Commands;
using Meridian.Sim.Energy;
using Meridian.Sim.Persistence;
using Meridian.Sim.Technology;

namespace Meridian.Sim.Tests;

public class EnergyTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static EnergyCatalog Cat => EnergyCatalog.For(TestContent.Load());
    private static EnergyParams P => EnergyParams.For(TestContent.Load());

    private static void StepMonths(Simulation sim, int months)
    {
        for (int i = 0; i < months; i++)
            do sim.Step(); while (sim.State.Clock.Date.Day != 1);
    }

    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;
    private static int Plant(string id) => Cat.IndexOf(id);

    /// <summary>Makes the nation the player's, so the energy AI leaves it alone.</summary>
    private static void Play(Simulation sim, int nation)
    {
        sim.Enqueue(new SetPlayerNationCommand { Nation = nation });
        sim.Step();
    }

    [Fact]
    public void CatalogHasNinePlantsAndTheStartMatchesTheWorldTotal()
    {
        var cat = Cat;
        Assert.Equal(9, cat.Count);
        Assert.Contains(cat.Plants, d => d.Variable);
        Assert.All(cat.Plants.Where(d => d.Fuel >= 0), d => Assert.True(d.Dispatchable || d.Id == "nuclear"));
        Assert.All(cat.Plants.Where(d => d.Unlock >= 0), d => Assert.True(d.Learning > 0));
        var sim = NewSim();
        double world = sim.State.Nations.Sum(n => n.Energy.Demand1999);
        Assert.InRange(world, 14600 * 0.97, 14600 * 1.03);
    }

    [Fact]
    public void StartIsNeutralForTheEconomy()
    {
        var sim = NewSim();
        foreach (var n in sim.State.Nations.Where(EnergySystem.Active))
        {
            Assert.All(n.Economy.EnergyFactor, f => Assert.Equal(1, f, 9));
            Assert.Equal(0, n.Economy.EnergyStability, 9);
            Assert.Equal(0, n.Energy.Shortfall, 9);
            Assert.Equal(1, EnergyModel.PriceIndex(n.Energy), 9);
            Assert.True(n.Energy.Margin >= 1 - 1e-9, $"{n.Name} margin {n.Energy.Margin}");
        }
    }

    [Fact]
    public void FirstMonthsStayCloseTo1999()
    {
        var sim = NewSim(2);
        StepMonths(sim, 6);
        var active = sim.State.Nations.Where(EnergySystem.Active).ToList();
        Assert.All(active, n => Assert.InRange(EnergyModel.PriceIndex(n.Energy), 0.8, 1.25));
        Assert.True(active.Count(n => n.Energy.Shortfall > 0.01) <= active.Count / 20);
    }

    [Fact]
    public void BuildCostFallsWithLearningAndTimeDownToTheFloor()
    {
        var solar = Cat.Plants[Plant("solar")];
        var w = new EnergyWorld { Built = new double[Cat.Count] };
        Assert.Equal(solar.Capex, EnergyModel.WorldCapex(w, solar, 0), 9);
        double later = EnergyModel.WorldCapex(w, solar, 10);
        Assert.True(later < solar.Capex);
        w.Built[solar.Index] = 1000;
        Assert.True(EnergyModel.WorldCapex(w, solar, 10) < later);
        w.Built[solar.Index] = 1e9;
        Assert.Equal(solar.Capex * solar.CostFloor, EnergyModel.WorldCapex(w, solar, 200), 9);
        var coal = Cat.Plants[Plant("coal")];
        Assert.Equal(coal.Capex, EnergyModel.WorldCapex(w, coal, 50), 9);
    }

    [Fact]
    public void DemandRisesWithAiTechnology()
    {
        var sim = NewSim();
        var n = sim.State.Nation(Nation(sim, "USA"));
        double before = EnergyModel.Demand(P, n, 0).Twh;
        Assert.Equal(n.Energy.Demand1999, before, 6);
        n.Tech.Effects.PowerDemand += 0.2;
        Assert.Equal(before * 1.2, EnergyModel.Demand(P, n, 0).Twh, 6);
    }

    [Fact]
    public void PublicPlantsAreChargedMonthlyAndThenRun()
    {
        var sim = NewSim();
        int usa = Nation(sim, "USA");
        Play(sim, usa);
        var n = sim.State.Nation(usa);
        int gas = Plant("gas");
        Assert.Null(new BuildPlantCommand { Nation = usa, Plant = "gas", Gw = 10 }.Validate(sim));
        sim.Enqueue(new BuildPlantCommand { Nation = usa, Plant = "gas", Gw = 10 });
        StepMonths(sim, 2);
        var build = Assert.Single(n.Energy.Construction, b => b.Public);
        Assert.True(n.Economy.PowerBuildMonthly > 0);
        Assert.Equal(build.MonthlyCost, n.Economy.SpendPower, 6);
        Assert.True(build.Progress >= 1);
        double builtBefore = sim.State.Energy.Built[gas];
        StepMonths(sim, build.Months + 2);
        Assert.DoesNotContain(n.Energy.Construction, b => b.Public);
        Assert.True(sim.State.Energy.Built[gas] >= builtBefore + 10 - 1e-6);
        Assert.Equal(0, n.Economy.PowerBuildMonthly, 9);
    }

    [Fact]
    public void SubsidyCostsTheBudgetAndPleasesVoters()
    {
        var sim = NewSim();
        int fra = Nation(sim, "FRA");
        Play(sim, fra);
        var n = sim.State.Nation(fra);
        StepMonths(sim, 1);
        double stability = n.Economy.EnergyStability;
        sim.Enqueue(new SetEnergySubsidyCommand { Nation = fra, Subsidy = 0.3 });
        StepMonths(sim, 2);
        Assert.Equal(0.3, n.Energy.Subsidy, 9);
        Assert.True(n.Economy.EnergySubsidyCost > 0);
        Assert.True(n.Economy.SpendSubsidy > 0);
        Assert.Equal(n.Energy.Price * 0.7, n.Energy.ConsumerPrice, 9);
        Assert.True(n.Economy.EnergyStability > stability);
        Assert.NotNull(new SetEnergySubsidyCommand { Nation = fra, Subsidy = 0.99 }.Validate(sim));
    }

    [Fact]
    public void LosingPlantsCausesBlackoutsThatHurtIndustry()
    {
        var sim = NewSim();
        int deu = Nation(sim, "DEU");
        Play(sim, deu);
        var n = sim.State.Nation(deu);
        for (int i = 0; i < Cat.Count; i++) n.Energy.Capacity[i] *= 0.5;
        StepMonths(sim, 1);
        Assert.True(n.Energy.Shortfall > 0.05);
        Assert.True(n.Economy.EnergyFactor[2] < 0.97);
        Assert.True(n.Economy.EnergyStability < 0);
        Assert.True(EnergyModel.PriceIndex(n.Energy) > 1);
    }

    [Fact]
    public void BanningAPlantTypeRetiresItEarly()
    {
        var sim = NewSim();
        int chn = Nation(sim, "CHN");
        Play(sim, chn);
        var n = sim.State.Nation(chn);
        int coal = Plant("coal");
        double before = n.Energy.Capacity[coal];
        sim.Enqueue(new SetPlantPolicyCommand { Nation = chn, Plant = "coal", Weight = 0 });
        StepMonths(sim, 24);
        Assert.NotNull(EnergyModel.BuildProblem(Cat, n, Cat.Plants[coal]));
        Assert.True(n.Energy.Capacity[coal] < before * (1 - 2.0 / 15));
        Assert.DoesNotContain(n.Energy.Construction, b => b.Plant == coal && b.StartDay > sim.State.Clock.Date.DayNumber - 600);
    }

    [Fact]
    public void LinksNeedANeighbourNoRivalryAndTechnologyForTheSea()
    {
        var sim = NewSim();
        var s = sim.State;
        var all = EnergyModel.Neighbours(sim);
        var land = all.First(x => !x.Sea && EnergySystem.Active(s.Nation(x.A)) && EnergySystem.Active(s.Nation(x.B)) && !Trade.TradeActions.AreRivals(s, x.A, x.B));
        Assert.Null(EnergyActions.LinkProblem(sim, land.A, land.B, out bool sea));
        Assert.False(sea);
        s.Nation(land.A).Rivals.Add(land.B);
        s.Nation(land.B).Rivals.Add(land.A);
        Assert.Contains("rival", EnergyActions.LinkProblem(sim, land.A, land.B, out _));

        var seaPair = all.First(x => x.Sea && EnergySystem.Active(s.Nation(x.A)) && EnergySystem.Active(s.Nation(x.B)) && !Trade.TradeActions.AreRivals(s, x.A, x.B));
        var tech = s.Nation(seaPair.A).Tech;
        if (tech.Effects.Transmission - tech.Start.Transmission < P.SeaLinkTransmission)
            Assert.Contains("transmission", EnergyActions.LinkProblem(sim, seaPair.A, seaPair.B, out _));
        tech.Effects.Transmission = tech.Start.Transmission + 1;
        Assert.Null(EnergyActions.LinkProblem(sim, seaPair.A, seaPair.B, out bool sea2));
        Assert.True(sea2);

        int far = s.Nations.First(n => EnergySystem.Active(n) && n.Id != land.A && !all.Any(x => (x.A == land.A && x.B == n.Id) || (x.B == land.A && x.A == n.Id))).Id;
        Assert.NotNull(EnergyActions.LinkProblem(sim, land.A, far, out _));
    }

    [Fact]
    public void ANeighbourIsNeverBilledForALinkItCannotPay()
    {
        var sim = NewSim();
        var s = sim.State;
        var pair = EnergyModel.Neighbours(sim).First(x => !x.Sea && EnergySystem.Active(s.Nation(x.A)) && EnergySystem.Active(s.Nation(x.B)) && EnergyActions.LinkProblem(sim, x.A, x.B, out _) is null);
        s.Nation(pair.B).Economy.Treasury = 1;
        double gw = 0.9 * 2 * P.AiLinkTreasuryShare / EnergyActions.LinkCost(P, s.Nation(pair.A), false, 1);
        Assert.Null(new BuildPowerLinkCommand { Nation = pair.A, Target = pair.B, Gw = gw }.Validate(sim));
        Assert.Contains("cannot pay", new BuildPowerLinkCommand { Nation = pair.A, Target = pair.B, Gw = 2 * gw }.Validate(sim));
    }

    [Fact]
    public void LinksOpenAfterBuildingAndCarryPower()
    {
        var sim = NewSim();
        var s = sim.State;
        var pair = EnergyModel.Neighbours(sim).First(x => !x.Sea && EnergySystem.Active(s.Nation(x.A)) && EnergySystem.Active(s.Nation(x.B))
                                                           && !Trade.TradeActions.AreRivals(s, x.A, x.B) && EnergyModel.Link(s.Energy, x.A, x.B) is null);
        double ta = s.Nation(pair.A).Economy.Treasury;
        EnergyActions.BuildLink(sim, pair.A, pair.B, 5);
        Assert.True(s.Nation(pair.A).Economy.Treasury < ta);
        var link = EnergyModel.Link(s.Energy, pair.A, pair.B)!;
        Assert.Equal(0, link.Gw);
        Assert.Equal(5, link.BuildingGw);
        StepMonths(sim, (int)(P.LinkBuildYears * 12) + 2);
        Assert.Equal(5, link.Gw, 6);
        Assert.Equal(0, link.DoneDay);
        // Across the world, links carry power from cheap grids to dear ones.
        Assert.True(s.Energy.Links.Sum(l => Math.Abs(l.Flow)) > 1);
        Assert.Contains(s.Nations, n => n.Energy.Imports > 0);
        Assert.Contains(s.Nations, n => n.Energy.Exports > 0);
    }

    [Fact]
    public void OilInvestmentFallsWithTransitionEvenWithoutGreenPreferences()
    {
        var sim = NewSim();
        var n = sim.State.Nation(Nation(sim, "USA"));
        n.Energy.Green = 0;
        int oil = Plant("oil");
        double capacity = n.Energy.Capacity[oil];
        n.Tech.Effects.Transition = n.Tech.Start.Transition;
        EnergyAiSystem.Decide(sim, n, []);
        Assert.Equal(1, n.Energy.Policy[oil]);
        n.Tech.Effects.Transition++;
        EnergyAiSystem.Decide(sim, n, []);
        Assert.Equal(0, n.Energy.Policy[oil]);
        Assert.Equal(capacity, n.Energy.Capacity[oil]);
    }

    [Fact]
    public void AiBuildsCleanPowerLinksAndSetsSubsidiesOverDecades()
    {
        var sim = NewSim(3);
        int links = sim.State.Energy.Links.Count;
        StepMonths(sim, 12 * 30);
        var s = sim.State;
        int solar = Plant("solar"), wind = Plant("wind");
        Assert.True(s.Nations.Sum(n => n.Energy.Capacity[solar] + n.Energy.Capacity[wind]) > 500);
        Assert.True(s.Energy.Links.Count > links);
        Assert.Contains(s.Nations, n => n.Energy.Subsidy > 0.05);
        Assert.Contains(s.Nations, n => n.Energy.Construction.Any(b => b.Public) || n.Economy.PowerBuildMonthly > 0 || n.Energy.Policy.Any(w => w != 1));
        var active = s.Nations.Where(EnergySystem.Active).ToList();
        Assert.True(active.Count(n => n.Energy.Shortfall > 0.01) <= active.Count / 10);
    }

    [Fact]
    public void CommandsValidate()
    {
        var sim = NewSim();
        int usa = Nation(sim, "USA");
        Assert.NotNull(new BuildPlantCommand { Nation = usa, Plant = "nope", Gw = 1 }.Validate(sim));
        Assert.NotNull(new BuildPlantCommand { Nation = usa, Plant = "gas", Gw = -1 }.Validate(sim));
        Assert.NotNull(new BuildPlantCommand { Nation = usa, Plant = "fusion", Gw = 1 }.Validate(sim));
        Assert.NotNull(new BuildPlantCommand { Nation = usa, Plant = "hydro", Gw = 999 }.Validate(sim));
        Assert.NotNull(new BuildPlantCommand { Nation = 9999, Plant = "gas", Gw = 1 }.Validate(sim));
        Assert.NotNull(new SetPlantPolicyCommand { Nation = usa, Plant = "coal", Weight = 3 }.Validate(sim));
        Assert.Null(new SetPlantPolicyCommand { Nation = usa, Plant = "coal", Weight = 0 }.Validate(sim));
        Assert.NotNull(new SetEnergySubsidyCommand { Nation = usa, Subsidy = -0.1 }.Validate(sim));
        Assert.NotNull(new BuildPowerLinkCommand { Nation = usa, Target = usa, Gw = 1 }.Validate(sim));
        Assert.NotNull(new BuildPowerLinkCommand { Nation = usa, Target = Nation(sim, "AUS"), Gw = 1 }.Validate(sim));
        Assert.NotNull(new BuildPowerLinkCommand { Nation = usa, Target = Nation(sim, "CAN"), Gw = 500 }.Validate(sim));
    }

    [Fact]
    public void EnergyStateRoundTripsThroughSaves()
    {
        var sim = NewSim(4);
        StepMonths(sim, 12 * 8);
        int usa = Nation(sim, "USA");
        sim.Enqueue(new BuildPlantCommand { Nation = usa, Plant = "nuclear", Gw = 3 });
        StepMonths(sim, 2);
        var bytes = SaveGame.Serialize(sim.State, sim.Content.ContentHash);
        var resumed = Simulation.FromState(SaveGame.Deserialize(bytes).State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        var a = sim.State.Nation(usa);
        var b = resumed.State.Nation(usa);
        Assert.Equal(a.Energy.Construction.Count, b.Energy.Construction.Count);
        Assert.Equal(a.Energy.Price, b.Energy.Price, 12);
        Assert.Equal(a.Economy.EnergyOutput.Manufacturing, b.Economy.EnergyOutput.Manufacturing, 12);
        Assert.Equal(sim.State.Energy.Links.Count, resumed.State.Energy.Links.Count);
        StepMonths(sim, 15);
        StepMonths(resumed, 15);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }
}
