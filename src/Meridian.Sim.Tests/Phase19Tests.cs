using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;
using Meridian.Sim.Runtime;

namespace Meridian.Sim.Tests;

public class Phase19Tests
{
    [Fact]
    public void AutosavesUseCalendarBoundariesAndResumeDeterministically()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "auto.meridian");
            var content = TestContent.Load();
            var sim = Simulation.NewGame(content, 19);
            using var runner = new SimRunner(sim);
            runner.ConfigureAutosave(AutosaveInterval.Monthly, path);
            runner.AdvanceAsync(30).Wait();
            Assert.False(File.Exists(path));
            runner.AdvanceAsync(1).Wait();
            var february = Simulation.Load(path, content);
            Assert.Equal(new GameDate(1999, 2, 1), february.State.Clock.Date);
            Assert.Equal(sim.StateHash(), february.StateHash());
            runner.ConfigureAutosave(AutosaveInterval.Yearly, path);
            runner.AdvanceAsync(333).Wait();
            Assert.Equal(new GameDate(1999, 2, 1), runner.LastAutosave!.Date);
            runner.AdvanceAsync(1).Wait();
            Assert.Equal(new GameDate(2000, 1, 1), SaveGame.Read(path).State.Clock.Date);
            runner.ConfigureAutosave(AutosaveInterval.Off, path);
            runner.AdvanceAsync(31).Wait();
            Assert.Equal(new GameDate(2000, 1, 1), runner.LastAutosave.Date);
            var resumed = Simulation.Load(path, content);
            for (int i = 0; i < 31; i++) resumed.Step();
            Assert.Equal(sim.StateHash(), resumed.StateHash());
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void AutosaveFailureDoesNotStopCampaign()
    {
        var file = Path.GetTempFileName();
        try
        {
            using var runner = new SimRunner(Simulation.NewGame(TestContent.Load(), 7));
            runner.ConfigureAutosave(AutosaveInterval.Monthly, Path.Combine(file, "impossible"));
            runner.AdvanceAsync(33).Wait();
            Assert.NotNull(runner.LastAutosave!.Error);
            Assert.Null(runner.Error);
            Assert.Equal(33, runner.TicksRun);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void ReportTracksObservedNationAndNarrativesPreserveFacts()
    {
        var content = TestContent.Load();
        var sim = Simulation.NewGame(content, 1);
        var before = sim.StateHash();
        var world = new SnapshotBuilder(sim).Build(true, 5);
        Assert.Contains(world.Nation(183).Name, CampaignReport.Summary(world, 183));
        Assert.Contains(world.Date.ToString(), CampaignReport.Summary(world));
        Assert.Equal(before, sim.StateHash());
        Assert.StartsWith("Result\n\n", CampaignReport.Narrative(content, "election", "Result"));
        Assert.Equal("Result", CampaignReport.Narrative(content, "unknown", "Result"));
        sim.Enqueue(new SetPlayerNationCommand { Nation = 183 });
        sim.ApplyPendingCommands();
        var snap = new SnapshotBuilder(sim).Build(true, 5);
        Assert.Contains("GDP rank", CampaignReport.Summary(snap));
        var figures = snap.Ledger.SelectMany(r => Enumerable.Range(0, 11).Select(i => FigureDetails.Nation(snap, r, i)))
            .Append(FigureDetails.Budget(snap.PlayerEconomy!));
        foreach (var b in figures.Where(b => b.Additive))
            Assert.Equal(b.Total, b.Lines.Sum(l => l.Value), Math.Max(1, Math.Abs(b.Total)) * 1e-8);
    }
}
