using System.Collections.Immutable;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Tests;

public class UrbanTests
{
    private static ProvinceEconomy Scaled(ProvinceEconomy e, double pop, double dev) => new(
        e.Population.Select(v => v * pop).ToImmutableArray(), e.Gdp,
        e.Infrastructure.Select(v => v * dev).ToImmutableArray(), e.Industry.Select(v => v * dev).ToImmutableArray(),
        e.HumanCapital.Select(v => v * dev).ToImmutableArray());

    [Fact]
    public void CitiesGrowWithPopulationAndDevelopment()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var snap = new SnapshotBuilder(sim).Build(true, 5);
        var urban = snap.Urban!;
        Assert.Equal(sim.Map.Provinces.Count, urban.FootprintKm2.Length);
        Assert.Contains(urban.FootprintKm2, f => f > 0);
        Assert.NotEmpty(urban.Links);

        var owner = snap.ProvinceOwner;
        var d = sim.Content.Defines;
        var crowded = UrbanView.Build(sim.Map, Scaled(snap.ProvinceEconomy, 1.6, 1), owner, null, d);
        var developed = UrbanView.Build(sim.Map, Scaled(snap.ProvinceEconomy, 1, 2), owner, null, d);
        var baseline = UrbanView.Build(sim.Map, snap.ProvinceEconomy, owner, null, d);
        Assert.True(crowded.UrbanPopulation.Sum() > baseline.UrbanPopulation.Sum());
        Assert.True(crowded.FootprintKm2.Sum() > baseline.FootprintKm2.Sum());
        Assert.True(developed.Share.Sum() > baseline.Share.Sum());
        Assert.True(developed.IndustrialKm2.Sum() > baseline.IndustrialKm2.Sum());
        Assert.True(developed.Links.Count(l => l.Grade == 2) > baseline.Links.Count(l => l.Grade == 2));
        for (int i = 0; i < baseline.FootprintKm2.Length; i++)
        {
            Assert.True(baseline.IndustrialKm2[i] <= baseline.FootprintKm2[i]);
            Assert.True(baseline.FootprintKm2[i] <= baseline.UrbanPopulation[i] / d.GetDouble("urban.sprawl_density") + 1e-9);
            Assert.InRange(baseline.Lights[i], 0, 1);
        }
        Assert.All(baseline.Links, l => Assert.True(l.A < l.B && sim.Map.Province(l.A).Neighbors.Contains(l.B)));
    }

    [Fact]
    public void BlackoutsDimTheLights()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var snap = new SnapshotBuilder(sim).Build(true, 5);
        var d = sim.Content.Defines;
        var dark = Enumerable.Repeat(1.0, snap.Nations.Length + 1).ToArray();
        var lit = UrbanView.Build(sim.Map, snap.ProvinceEconomy, snap.ProvinceOwner, null, d);
        var off = UrbanView.Build(sim.Map, snap.ProvinceEconomy, snap.ProvinceOwner, dark, d);
        Assert.True(lit.Lights.Sum() > 0);
        Assert.Equal(0, off.Lights.Where((_, i) => snap.ProvinceOwner[i] > 0).Sum());
    }

    [Fact]
    public void UrbanViewIsDeterministicAndLeavesStateUntouched()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 3);
        var before = sim.StateHash();
        var a = new SnapshotBuilder(sim).Build(true, 5).Urban!;
        var b = new SnapshotBuilder(sim).Build(true, 5).Urban!;
        Assert.Equal(before, sim.StateHash());
        Assert.True(a.FootprintKm2.SequenceEqual(b.FootprintKm2) && a.Lights.SequenceEqual(b.Lights));
        Assert.True(a.Links.SequenceEqual(b.Links));
    }
}
