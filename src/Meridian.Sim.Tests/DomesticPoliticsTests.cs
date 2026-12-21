using Meridian.Sim.Economy;
using Meridian.Sim.Politics;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

/// <summary>Alpha 6.8 (Claude, Priority 5): regime churn and the fiscal doom loop behind it.</summary>
public class DomesticPoliticsTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static NationState Largest(Simulation sim) => sim.State.Nations.OrderByDescending(n => n.Economy.Gdp).First();

    [Fact]
    public void AForcedChangeOfGovernmentGetsTimeToConsolidate()
    {
        var sim = NewSim();
        var p = PoliticsParams.For(sim.Content);
        var cat = PoliticsCatalog.For(sim.Content);
        foreach (var kind in new[] { "collapse", "defeat", "revolution", "regime_change" })
        {
            var n = Largest(sim);
            n.Politics.CoupCooldown = 0;
            PoliticsActions.ChangeGovernment(sim, n, cat.Government("transitional"), -1, kind, "test", sim.State.Rng);
            Assert.Equal(p.CoupCooldownMonths, n.Politics.CoupCooldown);
            Assert.Equal(0, PoliticsModel.CoupRisk(cat, p, n).Chance);
        }
        // An orderly handover or a reform is not a seizure of power: no cooldown.
        var m = Largest(sim);
        m.Politics.CoupCooldown = 0;
        PoliticsActions.ChangeGovernment(sim, m, cat.Government("democracy"), -1, "settled", "test", sim.State.Rng);
        Assert.Equal(0, m.Politics.CoupCooldown);
    }

    private static NationEconomy Cornered(Simulation sim, EconomyParams p)
    {
        var e = Largest(sim).Economy;
        e.AiThrift = 1;
        e.AiSocial = 1;
        e.DefaultMonthsLeft = 0;
        e.Debt = 0.3 * e.Gdp; // below the crisis line, so only the deficit drives the decision
        e.TaxRate = Math.Min(p.TaxMax, p.TaxNormal.At(e.Modernization) + 0.06);
        e.Development = p.AiDevMin;
        e.Social = e.SocialRequired;
        e.Revenue = e.Gdp / 12 * 0.1;
        e.SpendSocial = e.Gdp / 12 * 0.3;
        return e;
    }

    [Fact]
    public void ACorneredGovernmentTrimsSocialSpendingRatherThanDefault()
    {
        var sim = NewSim();
        var p = EconomyParams.For(sim.Content);
        var e = Cornered(sim, p);
        double tax = e.TaxRate;
        for (int i = 0; i < 60; i++) EconomyAiSystem.Decide(p, e);
        Assert.True(e.TaxRate >= tax - 1e-12);
        Assert.Equal(p.AiDevMin, e.Development, 1e-12);
        Assert.Equal(e.SocialRequired * p.AiSocialAusterity, e.Social, 1e-9);
    }

    [Fact]
    public void UnrestDoesNotCutTaxesWhileTheBudgetNeedsRepair()
    {
        var sim = NewSim();
        var p = EconomyParams.For(sim.Content);
        var e = Cornered(sim, p);
        e.Stability = -2;
        double tax = e.TaxRate;
        EconomyAiSystem.Decide(p, e);
        Assert.True(e.TaxRate >= tax - 1e-12);

        // With the books in balance, unrest still eases an above-normal tax burden.
        e.Revenue = e.Gdp / 12 * 0.6;
        e.SpendSocial = 0;
        e.Debt = 0.3 * e.Gdp;
        e.Development = p.AiDevMax;
        EconomyAiSystem.Decide(p, e);
        Assert.True(e.TaxRate < tax);
    }
}
