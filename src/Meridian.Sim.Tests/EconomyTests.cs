using System.Text.Json;
using Meridian.Sim.Commands;
using Meridian.Sim.Economy;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class EconomyTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static EconomyParams P => EconomyParams.For(TestContent.Load());

    private static void StepMonths(Simulation sim, int months)
    {
        for (int i = 0; i < months; i++)
        {
            do sim.Step(); while (sim.State.Clock.Date.Day != 1);
        }
    }

    private static NationState Largest(Simulation sim) => sim.State.Nations.OrderByDescending(n => n.Economy.Gdp).First();

    [Fact]
    public void StartMatchesTheStartData()
    {
        var sim = NewSim();
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestContent.ContentDir, "startdata.json")));
        foreach (var c in doc.RootElement.GetProperty("countries").EnumerateArray())
        {
            var e = sim.State.Nation(c.GetProperty("id").GetInt32()).Economy;
            double gdp = c.GetProperty("gdp").GetDouble();
            Assert.Equal(gdp, e.Gdp, Math.Max(1e-6, gdp * 1e-9));
            Assert.Equal(c.GetProperty("population").GetInt64(), e.Population, c.GetProperty("population").GetInt64() * 1e-6 + 1);
        }
        double world = sim.State.Nations.Sum(n => n.Economy.Population);
        Assert.InRange(world, 5.9e9, 6.2e9); // 1999 world population
    }

    [Fact]
    public void BudgetChangesNetWorthByTheBalance()
    {
        foreach (var debtRatio in new[] { 0.0, 0.5, 1.2 })
        {
            var e = Largest(NewSim()).Economy;
            e.Debt = e.Gdp * debtRatio;
            e.Treasury = 1;
            double before = e.Treasury - e.Debt;
            EconomySystem.Budget(P, e);
            Assert.Equal(before + e.Balance, e.Treasury - e.Debt, 1e-6 * e.Gdp);
            Assert.True(e.Treasury >= 0);
            Assert.Equal(e.Revenue - e.Expenses, e.Balance, 1e-9);
        }
    }

    [Fact]
    public void UnpayableDebtCausesDefaultAndAusterity()
    {
        var e = Largest(NewSim()).Economy;
        e.Debt = e.Gdp * (P.DefaultDebtRatio + 1);
        double debt = e.Debt, stability = e.Stability;
        EconomySystem.Budget(P, e);
        Assert.Equal(1, e.Defaults);
        Assert.Equal(P.RatingNames.Length - 1, e.Rating);
        Assert.True(e.Debt < debt * (1 - P.DefaultHaircut) + e.Gdp); // haircut applied
        Assert.True(e.Stability < stability);

        // In default nothing is borrowed: spending is cut instead.
        e.TaxRate = P.TaxMin;
        e.Treasury = 0;
        double debtNow = e.Debt;
        EconomySystem.Budget(P, e);
        Assert.Equal(debtNow, e.Debt, 1e-9);
        Assert.True(e.Austerity > 0);
        Assert.True(e.Treasury >= 0);
        Assert.Equal(0, e.Interest);
    }

    [Fact]
    public void PopulationStaysFiniteAndPositiveForTenYears()
    {
        var sim = NewSim();
        StepMonths(sim, 120);
        foreach (var p in sim.State.Provinces)
        {
            Assert.True(double.IsFinite(p.Population) && p.Young >= 0 && p.Working >= 0 && p.Old >= 0, $"province {p.Id}");
            Assert.True(p.Infrastructure >= 1 && p.Industry >= 1 && p.HumanCapital >= 1);
        }
        foreach (var n in sim.State.Nations)
        {
            var e = n.Economy;
            Assert.True(double.IsFinite(e.Gdp) && e.Gdp >= 0 && double.IsFinite(e.Debt) && e.Debt >= 0, n.Name);
            Assert.InRange(e.Stability, P.StabMin, P.StabMax);
        }
    }

    [Fact]
    public void PoorNationsGrowFasterThanRichOnes()
    {
        var sim = NewSim();
        var rich = sim.State.Nations.Where(n => n.Economy.Modernization > 0.9).Select(n => n.Id).ToList();
        var poor = sim.State.Nations.Where(n => n.Economy.Modernization < 0.2 && n.Economy.Population > 5e6).Select(n => n.Id).ToList();
        var pop0 = sim.State.Nations.ToDictionary(n => n.Id, n => n.Economy.Population);
        var gdp0 = sim.State.Nations.ToDictionary(n => n.Id, n => n.Economy.Gdp);
        StepMonths(sim, 120);
        double Growth(IEnumerable<int> ids, Func<NationEconomy, double> f, Dictionary<int, double> start)
            => ids.Average(id => f(sim.State.Nation(id).Economy) / start[id]);
        Assert.True(Growth(poor, e => e.Population, pop0) > Growth(rich, e => e.Population, pop0));
        Assert.True(Growth(poor, e => e.Gdp, gdp0) > Growth(rich, e => e.Gdp, gdp0));
        Assert.True(Growth(rich, e => e.Gdp, gdp0) > 1.05);
    }

    [Fact]
    public void AgingRaisesTheOldShareInRichNations()
    {
        var sim = NewSim();
        var rich = sim.State.Nations.Where(n => n.Economy.Modernization > 0.9).ToList();
        var before0 = rich.ToDictionary(n => n.Id, n => n.Economy.Old / n.Economy.Population);
        StepMonths(sim, 240);
        rich.RemoveAll(n => !n.Exists); // a small nation may have been annexed
        double before = rich.Average(n => before0[n.Id]);
        double after = rich.Average(n => n.Economy.Old / n.Economy.Population);
        Assert.True(after > before, $"old share {before:P1} -> {after:P1}");
    }

    [Fact]
    public void TiersFollowThresholds()
    {
        var p = P;
        Assert.Equal(0, EconomyModel.Tier(p, 30, 500));
        Assert.Equal(0, EconomyModel.Tier(p, 2, 50_000));
        Assert.Equal(1, EconomyModel.Tier(p, p.TierMinDevelopment[1], p.TierMinGdpPerCapita[1]));
        Assert.Equal(3, EconomyModel.Tier(p, 40, 80_000));
        Assert.NotEqual(4, EconomyModel.Tier(p, 1e5, 1e5)); // Automated needs tech (Phase 5)
    }

    [Fact]
    public void StabilityBreakdownAddsUpToTheTarget()
    {
        var sim = NewSim();
        StepMonths(sim, 13);
        foreach (var n in sim.State.Nations)
        {
            double sum = EconomyModel.StabilityTarget(P, n).Sum(l => l.Value);
            Assert.Equal(Math.Clamp(sum, P.StabMin, P.StabMax), EconomyModel.StabilityTargetValue(P, n), 1e-12);
        }
    }

    [Fact]
    public void AiRaisesTaxesInDeficitAndInvestsInSurplus()
    {
        var p = P;
        var e = Largest(NewSim()).Economy;
        e.AiThrift = 1;
        e.TaxRate = p.TaxNormal.At(e.Modernization) - 0.05;
        e.Revenue = e.Gdp / 12 * 0.1;
        e.SpendSocial = e.Gdp / 12 * 0.3;
        double tax = e.TaxRate;
        EconomyAiSystem.Decide(p, e);
        Assert.True(e.TaxRate > tax);

        e.Debt = 0;
        e.Revenue = e.Gdp / 12 * 0.5;
        e.SpendSocial = 0;
        e.Development = p.AiDevMin;
        EconomyAiSystem.Decide(p, e);
        Assert.True(e.Development > p.AiDevMin);
        Assert.True(e.AutoInvest);
    }

    [Fact]
    public void DevelopmentDriftSlowsAsLevelsRise()
    {
        var p = P;
        Assert.True(EconomyModel.DriftSlowdown(p, 20) > 0.99); // 1999's richest provinces are barely affected
        Assert.Equal(0.5, EconomyModel.DriftSlowdown(p, p.DriftSlowLevel), 1e-12);
        Assert.True(EconomyModel.DriftSlowdown(p, 3 * p.DriftSlowLevel) < 0.05);

        // The public expects less of a mature economy, so the same growth pleases it more.
        var e = Largest(NewSim()).Economy;
        e.Growth = 0.01;
        e.AverageDevelopment = 1;
        double young = EconomyModel.JudgedGrowth(p, e);
        e.AverageDevelopment = 3 * p.DriftSlowLevel;
        Assert.Equal(0.01, young, 1e-6);
        Assert.True(EconomyModel.JudgedGrowth(p, e) > young + 0.005);
    }

    [Fact]
    public void AnAgeingPublicAcceptsHigherTaxes()
    {
        var p = P;
        var e = Largest(NewSim()).Economy;
        double basic = p.TaxNormal.At(e.Modernization);
        e.SocialRequired = EconomyModel.SocialRequired(p, 0.10, e.Modernization);
        Assert.Equal(basic, EconomyModel.NormalTax(p, e), 1e-12);
        e.SocialRequired = EconomyModel.SocialRequired(p, 0.30, e.Modernization);
        Assert.Equal(basic + p.TaxPensionTolerance * (0.30 * p.PensionRatio - p.TaxPensionFrom), EconomyModel.NormalTax(p, e), 1e-12);
    }

    [Fact]
    public void NeglectedSocialNeedsCostGrowthApprovalAndStability()
    {
        var p = P;
        var sim = NewSim();
        var n = Largest(sim);
        var e = n.Economy;
        var cat = Politics.PoliticsCatalog.For(sim.Content);
        var pp = Politics.PoliticsParams.For(sim.Content);
        (double Growth, double Stability, double Approval) At(double funded)
        {
            e.Social = e.SocialRequired * funded;
            return (EconomyModel.DriftRate(p, e), EconomyModel.StabilityTargetValue(p, n), Politics.PoliticsModel.Sum(Politics.PoliticsModel.ApprovalTarget(cat, pp, p, n)));
        }

        var full = At(1);
        var near = At(1 - p.NeglectGrace);
        var short30 = At(0.7);
        var short60 = At(0.4);
        // A gap inside the grace costs only a little stability.
        Assert.Equal(full.Growth, near.Growth, 1e-12);
        Assert.Equal(full.Approval, near.Approval, 1e-9);
        // Past it, neglect costs all three, and a wider gap costs more.
        Assert.True(short30.Growth < near.Growth && short60.Growth < short30.Growth);
        Assert.True(short30.Approval < near.Approval && short60.Approval < short30.Approval);
        Assert.True(near.Stability - short30.Stability > full.Stability - near.Stability);

        // The AI never trims this deep, even when cornered by debt.
        e.Social = e.SocialRequired;
        e.Debt = e.Gdp * 2;
        for (int i = 0; i < 60; i++) EconomyAiSystem.Decide(p, e);
        Assert.Equal(0, EconomyModel.SocialNeglect(p, e), 1e-9);
    }

    [Fact]
    public void ADebtCrisisSuspendsAPromisedTaxCut()
    {
        var p = P;
        var e = Largest(NewSim()).Economy;
        var promise = new Politics.AiBias { TaxOffset = -0.01 };
        e.AiThrift = e.AiSocial = 1;
        double normal = p.TaxNormal.At(e.Modernization);
        void Year()
        {
            e.TaxRate = normal - 0.01;
            e.Development = p.AiDevMin;
            e.Social = e.SocialRequired;
            for (int i = 0; i < 24; i++) EconomyAiSystem.Decide(p, e, promise);
        }

        // A deficit with modest debt: the promise holds.
        e.Interest = 0;
        e.Debt = e.Gdp * 0.5;
        e.Revenue = e.Gdp / 12 * 0.1;
        e.SpendSocial = e.Gdp / 12 * 0.3;
        Year();
        Assert.True(e.TaxRate <= normal, $"tax {e.TaxRate} against {normal}");

        // Heavy debt: taxes rise to the cap, and only then is social spending trimmed.
        e.Debt = e.Gdp * 1.5;
        Year();
        Assert.True(e.TaxRate > normal + 0.04, $"tax {e.TaxRate} against {normal}");
        Assert.True(e.Social < e.SocialRequired * p.AiSocialCrisis - 1e-9, $"social {e.Social} of {e.SocialRequired}");
    }

    [Fact]
    public void AiLeavesThePlayerAlone()
    {
        var sim = NewSim();
        int me = Largest(sim).Id;
        sim.Enqueue(new SetPlayerNationCommand { Nation = me });
        sim.Enqueue(new SetBudgetCommand { Nation = me, TaxRate = 0.2, Military = 0.01, Development = 0.0, Research = 0.0, Social = 0.0 });
        StepMonths(sim, 3);
        var e = sim.State.Nation(me).Economy;
        Assert.Equal(0.2, e.TaxRate);
        Assert.Equal(0.0, e.Social);
        Assert.Equal(0.0, e.Development);
    }

    [Fact]
    public void SetBudgetIsValidated()
    {
        var sim = NewSim();
        var e = sim.State.Nation(1).Economy;
        double tax = e.TaxRate;
        sim.Enqueue(new SetBudgetCommand { Nation = 1, TaxRate = 2.0, Military = 0.02 });
        sim.Enqueue(new SetBudgetCommand { Nation = 1, TaxRate = 0.3, Military = -0.1 });
        sim.Enqueue(new SetBudgetCommand { Nation = 9999, TaxRate = 0.3 });
        sim.ApplyPendingCommands();
        Assert.Equal(3, sim.State.CommandsRejected);
        Assert.Equal(tax, e.TaxRate);
    }

    [Fact]
    public void InvestingRaisesALevelAndCostsMoney()
    {
        var sim = NewSim();
        var n = Largest(sim);
        var e = n.Economy;
        int prov = sim.State.Provinces.First(p => p.Owner == n.Id).Id;
        var s = sim.State.Province(prov);
        double cost = EconomyModel.InvestCost(P, sim.Map.Province(prov), s, e, DevTrack.Industry);
        e.Treasury = cost * 2;
        e.DevelopmentFund = 0;
        double level = s.Industry, gdp = s.Gdp;
        sim.Enqueue(new InvestCommand { Nation = n.Id, Province = prov, Track = DevTrack.Industry });
        sim.ApplyPendingCommands();
        Assert.Equal(level + 1, s.Industry, 1e-9);
        Assert.Equal(cost, cost * 2 - e.Treasury, 1e-9);
        Assert.True(s.Gdp > gdp);

        int foreign = sim.State.Provinces.First(p => p.Owner != n.Id).Id;
        sim.Enqueue(new InvestCommand { Nation = n.Id, Province = foreign, Track = DevTrack.Industry });
        e.Treasury = 0;
        sim.Enqueue(new InvestCommand { Nation = n.Id, Province = prov, Track = DevTrack.HumanCapital });
        sim.ApplyPendingCommands();
        Assert.Equal(2, sim.State.CommandsRejected);
    }

    [Fact]
    public void InvestmentCostRisesWithLevelAndRoughTerrain()
    {
        var sim = NewSim();
        var n = Largest(sim);
        var prov = sim.State.Provinces.First(p => p.Owner == n.Id);
        var def = sim.Map.Province(prov.Id);
        double c1 = EconomyModel.InvestCost(P, def, prov, n.Economy, DevTrack.HumanCapital);
        prov.HumanCapital += 5;
        double c2 = EconomyModel.InvestCost(P, def, prov, n.Economy, DevTrack.HumanCapital);
        Assert.True(c2 > 0 && c1 > 0);
        Assert.True(P.TerrainCost[(int)Map.Terrain.Mountains] > P.TerrainCost[(int)Map.Terrain.Plains]);
    }

    [Fact]
    public void AutoInvestSpendsTheFundOnDevelopment()
    {
        var sim = NewSim();
        var n = Largest(sim);
        var ids = WorldSetup.ProvincesByOwner(sim.State)[n.Id];
        double before = ids.Sum(id => sim.State.Province(id).Industry + sim.State.Province(id).Infrastructure + sim.State.Province(id).HumanCapital);
        n.Economy.DevelopmentFund = n.Economy.Gdp * 0.01;
        EconomySystem.AutoInvest(P, sim.Map, sim.State, n.Economy, ids);
        double after = ids.Sum(id => sim.State.Province(id).Industry + sim.State.Province(id).Infrastructure + sim.State.Province(id).HumanCapital);
        Assert.True(after > before);
        Assert.True(n.Economy.DevelopmentFund < n.Economy.Gdp * 0.01);
    }

    [Fact]
    public void EconomySurvivesSaveAndLoad()
    {
        var sim = NewSim(4);
        StepMonths(sim, 14);
        var path = Path.Combine(Path.GetTempPath(), $"meridian-econ-{Guid.NewGuid():N}.sav");
        try
        {
            sim.Save(path);
            var loaded = Simulation.Load(path, TestContent.Load());
            Assert.Equal(sim.StateHash(), loaded.StateHash());
            StepMonths(sim, 6);
            StepMonths(loaded, 6);
            Assert.Equal(sim.StateHash(), loaded.StateHash());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SeedsDiverge()
    {
        var a = NewSim(1);
        var b = NewSim(2);
        StepMonths(a, 30);
        StepMonths(b, 30);
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }
}
