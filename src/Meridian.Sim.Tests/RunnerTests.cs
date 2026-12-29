using System.Diagnostics;
using Meridian.Sim.Commands;
using Meridian.Sim.Presentation;
using Meridian.Sim.Runtime;

namespace Meridian.Sim.Tests;

/// <summary>Timing-sensitive tests run alone so other tests do not steal the CPU they measure.</summary>
[CollectionDefinition("Timing", DisableParallelization = true)]
public class TimingCollection { }

[Collection("Timing")]
public class RunnerTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);

    private static void WaitFor(Func<bool> condition, int timeoutMs = 10_000)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("Condition not met in time.");
            Thread.Sleep(5);
        }
    }

    [Fact]
    public void StartsPausedAndDoesNotTick()
    {
        using var runner = new SimRunner(NewSim());
        var start = runner.Snapshot.Date;
        Thread.Sleep(300);
        Assert.True(runner.Snapshot.Paused);
        Assert.Equal(0, runner.TicksRun);
        Assert.Equal(start, runner.Snapshot.Date);
    }

    [Fact]
    public void PausingHaltsTheSim()
    {
        using var runner = new SimRunner(NewSim(), speed: 5);
        runner.Paused = false;
        WaitFor(() => runner.TicksRun >= 10);
        runner.Paused = true;
        WaitFor(() => runner.Snapshot.Paused);
        long ticks = runner.TicksRun;
        var date = runner.Snapshot.Date;
        Thread.Sleep(400);
        Assert.Equal(ticks, runner.TicksRun);
        Assert.Equal(date, runner.Snapshot.Date);
        Assert.Equal(date, runner.QueryAsync(s => s.State.Clock.Date).Result);

        runner.Paused = false;
        WaitFor(() => runner.TicksRun > ticks);
    }

    [Fact]
    public void SpeedFiveMeetsTheBudgetWithAnEmptyWorld()
    {
        var sim = NewSim();
        var d = sim.Content.Defines;
        // Warm-up off the clock: four months of ticks and snapshots JIT-compile the daily and monthly paths, so the
        // measurement below is steady-state speed rather than first-call compilation.
        var warm = new Presentation.SnapshotBuilder(sim);
        for (int i = 0; i < 120; i++) { sim.Step(); warm.Build(false, 5); }
        using var runner = new SimRunner(sim, speed: 5, paused: false);
        double target = runner.DaysPerSecond(5);
        // GDD 3: speed 5 finishes a game year in under 60 s.
        Assert.True(365.0 / target < d.GetDouble("perf.speed5_year_seconds"), $"speed 5 is set to {target} days/s, slower than a year a minute");

        Thread.Sleep(500); // let the runner thread settle into its pacing
        long t0 = runner.TicksRun;
        var (tick0, _, _, _) = runner.Timings();
        var sw = Stopwatch.StartNew();
        Thread.Sleep(3000); // a window longer than a game month at speed 5, so a monthly pulse is included
        long t1 = runner.TicksRun;
        double rate = (t1 - t0) / sw.Elapsed.TotalSeconds;
        Assert.True(rate >= target * 0.8, $"speed 5 ran {rate:F0} days/s; target {target}");

        // Average tick over the measured window only, from the runner's running totals.
        var (tick1, _, avgSnap, _) = runner.Timings();
        double avgTick = t1 > t0 ? (tick1 * t1 - tick0 * t0) / (t1 - t0) : tick1;
        double tol = 1 + d.GetDouble("perf.tolerance");
        Assert.True(avgTick <= d.GetDouble("perf.daily_tick_ms") * tol, $"tick {avgTick:F3} ms");
        Assert.True(avgSnap <= d.GetDouble("perf.snapshot_ms") * tol, $"snapshot {avgSnap:F3} ms");
    }

    [Fact]
    public void SpeedsAreOrdered()
    {
        using var runner = new SimRunner(NewSim());
        for (int s = 2; s <= SimRunner.SpeedCount; s++)
            Assert.True(runner.DaysPerSecond(s) > runner.DaysPerSecond(s - 1));
        runner.Speed = 9;
        Assert.Equal(5, runner.Speed);
        runner.Speed = 0;
        Assert.Equal(1, runner.Speed);
    }

    [Fact]
    public void CommandsWhilePausedApplyAtOnceWithoutAdvancingTime()
    {
        using var runner = new SimRunner(NewSim());
        var date = runner.Snapshot.Date;
        runner.Enqueue(new SetPlayerNationCommand { Nation = 5 });
        WaitFor(() => runner.Snapshot.PlayerNation == 5);
        Assert.Equal(date, runner.Snapshot.Date);
        Assert.Equal(0, runner.TicksRun);
    }

    [Fact]
    public void RunnerMatchesDirectSimulation()
    {
        var direct = NewSim(7);
        direct.Enqueue(new SetPlayerNationCommand { Nation = 3 });
        direct.Enqueue(new SetVariableCommand { Name = "x", Value = 2 });
        for (int i = 0; i < 400; i++) direct.Step();

        using var runner = new SimRunner(NewSim(7));
        runner.Enqueue(new SetPlayerNationCommand { Nation = 3 });
        runner.Enqueue(new SetVariableCommand { Name = "x", Value = 2 });
        runner.AdvanceAsync(400).Wait();
        Assert.Equal(direct.StateHash(), runner.QueryAsync(s => s.StateHash()).Result);
        Assert.Equal(direct.State.Clock.Date, runner.Snapshot.Date);
    }

    [Fact]
    public void SnapshotsAreImmutableAndShareUnchangedData()
    {
        using var runner = new SimRunner(NewSim());
        var a = runner.Snapshot;
        runner.AdvanceAsync(3).Wait();
        WaitFor(() => runner.Snapshot.Date != a.Date);
        var b = runner.Snapshot;
        Assert.NotSame(a, b);
        Assert.Equal(a.MapVersion, b.MapVersion);
        Assert.Equal(a.ProvinceOwner, b.ProvinceOwner); // same backing array: nothing changed hands
        Assert.Equal(a.Date.AddDays(3), b.Date);
    }

    [Fact]
    public void SnapshotReflectsOwnershipChanges()
    {
        var sim = NewSim();
        var builder = new SnapshotBuilder(sim);
        var a = builder.Build(true, 1);
        int from = sim.State.Provinces[0].Owner;
        int to = from == 1 ? 2 : 1;
        sim.State.Provinces[0].Owner = to;
        var b = builder.Build(true, 1);
        Assert.Equal(a.MapVersion + 1, b.MapVersion);
        Assert.Equal(from, a.ProvinceOwner[0]);
        Assert.Equal(to, b.ProvinceOwner[0]);
        Assert.Equal(a.Nation(to).Provinces + 1, b.Nation(to).Provinces);
        Assert.Equal(a.Nation(from).Provinces - 1, b.Nation(from).Provinces);
    }

    [Fact]
    public void TopBarBreakdownsAddUp()
    {
        var sim = NewSim();
        sim.Enqueue(new SetPlayerNationCommand { Nation = 10 });
        sim.ApplyPendingCommands();
        var snap = new SnapshotBuilder(sim).Build(true, 1);
        Assert.Equal(10, snap.PlayerNation);
        foreach (var item in snap.TopBar.Where(i => i.Breakdown is { Additive: true }))
            Assert.Equal(item.Breakdown!.Total, item.Breakdown.Lines.Sum(l => l.Value), Math.Abs(item.Breakdown.Total) * 1e-9 + 1e-9);
        foreach (var key in new[] { "treasury", "gdp", "population", "stability", "debt", "tier" })
            Assert.Contains(snap.TopBar, i => i.Key == key);
        var pe = snap.PlayerEconomy!;
        Assert.Equal(sim.State.Nation(10).Economy.Gdp, pe.Gdp);
        Assert.Equal(pe.Income.Total - pe.Expenses.Total, pe.Balance, 1e-9);
        foreach (var p in sim.State.Provinces)
            for (int t = 0; t < 3; t++)
                Assert.Equal(p.Owner == 10, !double.IsNaN(pe.InvestCost(p.Id, t)));
    }

    [Fact]
    public void SnapshotCarriesTheMarketAndPlayerTrade()
    {
        var sim = NewSim();
        var observer = new SnapshotBuilder(sim).Build(true, 1);
        Assert.NotNull(observer.Market);
        Assert.Null(observer.PlayerTrade);
        var m = observer.Market!;
        Assert.Equal(sim.State.Market.Price.Length, m.Goods.Length);
        Assert.All(m.Goods, g => Assert.True(g.Price > 0 && g.Supply > 0 && g.Demand > 0));
        Assert.NotEmpty(m.Deposits);
        Assert.All(m.Deposits, d => Assert.True(d.Capacity >= 0 && d.Potential >= d.Capacity - 1e-9 && m.Goods[d.Good].Mined));
        Assert.Contains(observer.TopBar, i => i.Key == "oil");

        sim.Enqueue(new SetPlayerNationCommand { Nation = 10 });
        sim.ApplyPendingCommands();
        var snap = new SnapshotBuilder(sim).Build(true, 1);
        var t = snap.PlayerTrade!;
        Assert.Equal(10, t.Nation);
        Assert.Equal(m.Goods.Length, t.Goods.Length);
        Assert.Contains(snap.TopBar, i => i.Key == "trade");
        Assert.InRange(t.Agreements, 0, t.MaxAgreements);
        Assert.Equal(Trade.TradeActions.AgreementCount(sim.State.Market, 10), t.Agreements);
        Assert.All(t.Partners, p => Assert.Equal(Trade.TradeActions.HasAgreement(sim.State.Market, 10, p.Nation), p.Agreement));
        Assert.All(t.Candidates, c => Assert.False(Trade.TradeActions.HasAgreement(sim.State.Market, 10, c.Nation)));
        Assert.All(t.Candidates, c => Assert.Equal(c.Accepts, c.Acceptance.Total > 0));
        if (t.TradeEffect.Additive) Assert.Equal(t.TradeEffect.Total, t.TradeEffect.Lines.Sum(l => l.Value), 1e-6);
    }

    [Fact]
    public void SnapshotCarriesTheTechTreeAndPlayerResearch()
    {
        var sim = NewSim();
        var observer = new SnapshotBuilder(sim).Build(true, 1);
        var cat = Technology.TechCatalog.For(sim.Content);
        Assert.Equal(cat.Count, observer.TechTree!.Techs.Length);
        Assert.Equal(6, observer.TechTree.Branches.Length);
        Assert.Equal(cat.Projects.Count, observer.TechWorld!.Projects.Length);
        Assert.Null(observer.PlayerTech);
        var era = observer.TopBar.Single(i => i.Key == "era");
        Assert.Equal(era.Breakdown!.Total, era.Breakdown.Lines.Sum(l => l.Value), 1e-9);

        sim.Enqueue(new SetPlayerNationCommand { Nation = 10 });
        sim.ApplyPendingCommands();
        var snap = new SnapshotBuilder(sim).Build(true, 1);
        var pt = snap.PlayerTech!;
        Assert.Equal(10, pt.Nation);
        Assert.Equal(sim.State.Nation(10).Tech.KnownCount, pt.Known.Count(k => k));
        Assert.Equal(6, pt.Branches.Length);
        Assert.Equal(1, pt.Branches.Sum(b => b.Focus), 1e-9);
        Assert.All(pt.Options, o => Assert.False(pt.Known[o.Tech]));
        Assert.All(pt.Options, o => Assert.True(o.Cost > 0));
        Assert.Contains(snap.TopBar, i => i.Key == "research");
        Assert.Equal(sim.State.Nation(10).Tech.KnownCount, snap.TechWorld!.NationTechs[10]);
        Assert.Contains(snap.Outliner, o => o.Key == "research");
    }

    [Fact]
    public void ObserverGetsAPromptAndRejectionsRaiseAlerts()
    {
        using var runner = new SimRunner(NewSim());
        Assert.Contains(runner.Snapshot.Alerts, a => a.Key == "observer");
        runner.Enqueue(new SetPlayerNationCommand { Nation = 99_999 });
        WaitFor(() => runner.Snapshot.Alerts.Any(a => a.Key.StartsWith("command_rejected:")));
        runner.Enqueue(new SetPlayerNationCommand { Nation = 2 });
        WaitFor(() => runner.Snapshot.PlayerNation == 2);
        Assert.DoesNotContain(runner.Snapshot.Alerts, a => a.Key == "observer");
    }

    [Fact]
    public void LedgerListsEveryLivingNation()
    {
        var sim = NewSim();
        var snap = new SnapshotBuilder(sim).Build(true, 1);
        Assert.Equal(sim.State.Nations.Count(n => n.Exists), snap.Ledger.Length);
        Assert.Equal(sim.Map.Provinces.Count, snap.Ledger.Sum(r => r.Provinces) + snap.ProvinceOwner.Count(o => o == 0));
        Assert.All(snap.Ledger, r => Assert.False(string.IsNullOrEmpty(r.Capital)));
        Assert.All(snap.Ledger, r => Assert.True(r.Population > 0 && r.Gdp >= 0 && !string.IsNullOrEmpty(r.TierName) && !string.IsNullOrEmpty(r.Rating)));
        Assert.Null(snap.PlayerEconomy);
        Assert.Equal(sim.Map.Provinces.Count, snap.ProvinceEconomy.Population.Length);
    }

    [Fact]
    public void SaveFromRunnerRoundTrips()
    {
        var path = Path.Combine(Path.GetTempPath(), $"meridian-runner-{Guid.NewGuid():N}.sav");
        try
        {
            using var runner = new SimRunner(NewSim(3));
            runner.AdvanceAsync(45).Wait();
            runner.SaveAsync(path).Wait();
            var hash = runner.QueryAsync(s => s.StateHash()).Result;
            var loaded = Simulation.Load(path, TestContent.Load());
            Assert.Equal(hash, loaded.StateHash());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void DisposeStopsTheThread()
    {
        var runner = new SimRunner(NewSim(), speed: 5, paused: false);
        WaitFor(() => runner.TicksRun > 0);
        runner.Dispose();
        long t = runner.TicksRun;
        Thread.Sleep(100);
        Assert.Equal(t, runner.TicksRun);
        Assert.Throws<ObjectDisposedException>(() => runner.Enqueue(new SetVariableCommand { Name = "a" }));
    }
}
