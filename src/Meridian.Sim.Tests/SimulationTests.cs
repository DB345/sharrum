using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Persistence;
using Meridian.Sim.Systems;

namespace Meridian.Sim.Tests;

public class DeterminismTests
{
    /// <summary>A fixed command script: (day offset, command).</summary>
    private static readonly (int Day, Func<ICommand> Make)[] Script =
    {
        (0, () => new SetVariableCommand { Name = "test.a", Value = 3 }),
        (10, () => new AddVariableCommand { Name = "test.a", Delta = 2.5 }),
        (200, () => new SetVariableCommand { Name = "", Value = 1 }), // rejected
        (400, () => new AddVariableCommand { Name = "test.b", Delta = -1 }),
        (3000, () => new AddVariableCommand { Name = "test.a", Delta = 100 }),
    };

    internal static Simulation RunScripted(ulong seed, GameDate until)
    {
        var sim = Simulation.NewGame(TestContent.Load(), seed);
        int day = 0;
        while (sim.State.Clock.Date < until)
        {
            foreach (var (d, make) in Script) if (d == day) sim.Enqueue(make());
            sim.Step();
            day++;
        }
        return sim;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void SameSeedSameHashAtOneAndTenYears(ulong seed)
    {
        var a1 = RunScripted(seed, new GameDate(2000, 1, 1));
        var b1 = RunScripted(seed, new GameDate(2000, 1, 1));
        Assert.Equal(a1.StateHash(), b1.StateHash());

        var a10 = RunScripted(seed, new GameDate(2009, 1, 1));
        var b10 = RunScripted(seed, new GameDate(2009, 1, 1));
        Assert.Equal(a10.StateHash(), b10.StateHash());
        Assert.Equal(1, a10.State.CommandsRejected);
        Assert.Equal(4, a10.State.CommandsApplied);
    }

    [Fact]
    public void DifferentSeedsDiverge()
    {
        Assert.NotEqual(RunScripted(1, new GameDate(2000, 1, 1)).StateHash(), RunScripted(2, new GameDate(2000, 1, 1)).StateHash());
    }

    [Fact]
    public void DifferentCommandsDiverge()
    {
        var a = Simulation.NewGame(TestContent.Load(), 1);
        var b = Simulation.NewGame(TestContent.Load(), 1);
        b.Enqueue(new SetVariableCommand { Name = "x", Value = 1 });
        a.RunUntil(new GameDate(1999, 2, 1));
        b.RunUntil(new GameDate(1999, 2, 1));
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }
}

public class SaveLoadTests
{
    [Fact]
    public void RoundTripPreservesHashAndFuture()
    {
        var sim = DeterminismTests.RunScripted(11, new GameDate(2001, 6, 15));
        sim.Enqueue(new AddVariableCommand { Name = "pending", Delta = 4 }); // pending command must survive the save
        var bytes = SaveGame.Serialize(sim.State, sim.Content.ContentHash);
        var loaded = SaveGame.Deserialize(bytes);
        Assert.Equal(SaveGame.CurrentVersion, loaded.OriginalVersion);
        Assert.Equal(sim.Content.ContentHash, loaded.ContentHash);

        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        Assert.Single(resumed.State.PendingCommands);

        // Both continue identically: RNG, clock, IDs and queued commands all survived.
        sim.RunUntil(new GameDate(2004, 1, 1));
        resumed.RunUntil(new GameDate(2004, 1, 1));
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        Assert.Equal(4, resumed.View.GetVariable("pending"));
    }

    [Fact]
    public void FileRoundTrip()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 5);
        sim.State.Ids.Next("test");
        sim.State.Ids.Next("test");
        sim.RunUntil(new GameDate(1999, 3, 1));
        var path = Path.Combine(Path.GetTempPath(), $"meridian-{Guid.NewGuid():N}.sav");
        try
        {
            sim.Save(path);
            var loaded = Simulation.Load(path, TestContent.Load());
            Assert.Equal(sim.StateHash(), loaded.StateHash());
            Assert.Equal(new EntityId(3), loaded.State.Ids.Next("test"));
            Assert.Equal(sim.State.Nations.Count + 1, loaded.State.Ids.Next(EntityKinds.Nation).Value);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RejectsGarbageCorruptionAndFutureVersions()
    {
        Assert.Throws<InvalidDataException>(() => SaveGame.Deserialize(new byte[] { 1, 2, 3 }));

        var sim = Simulation.NewGame(TestContent.Load(), 5);
        var json = System.Text.Json.Nodes.JsonNode.Parse(Gunzip(SaveGame.Serialize(sim.State, "x")))!.AsObject();

        var tampered = json.DeepClone().AsObject();
        tampered["state"]!["seed"] = 999;
        Assert.Contains("corrupt", Assert.Throws<InvalidDataException>(() => SaveGame.Deserialize(Gzip(tampered.ToJsonString()))).Message);

        var future = json.DeepClone().AsObject();
        future["version"] = SaveGame.CurrentVersion + 1;
        Assert.Contains("newer", Assert.Throws<InvalidDataException>(() => SaveGame.Deserialize(Gzip(future.ToJsonString()))).Message);

        var wrong = json.DeepClone().AsObject();
        wrong["format"] = "something-else";
        Assert.Throws<InvalidDataException>(() => SaveGame.Deserialize(Gzip(wrong.ToJsonString())));
    }

    [Fact]
    public void Phase13SaveKeepsNetworksAndSeedsStartingTiersOnlyOnce()
    {
        var content = TestContent.Load();
        var sim = Simulation.NewGame(content, 14);
        sim.State.Nation(1).Agency.Networks[2] = 3;
        var json = System.Text.Json.Nodes.JsonNode.Parse(Gunzip(SaveGame.Serialize(sim.State, "v1")))!.AsObject();
        json["version"] = 1;
        var state = json["state"]!;
        foreach (var nation in state["nations"]!.AsArray()) nation!.AsObject().Remove("strategic");
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(state, SimJson.Options);
        json["stateHash"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes), 0, 16).ToLowerInvariant();
        var loaded = SaveGame.Deserialize(Gzip(json.ToJsonString()));
        var resumed = Simulation.FromState(loaded.State, content);
        Assert.Equal(3, resumed.State.Nation(1).Agency.Networks[2]);
        Assert.Equal(8, resumed.State.Nations.Count(n => n.Strategic.Tier > Deterrence.Tier.None));
        var first = resumed.State.Nations.First(n => n.Strategic.Tier != Deterrence.Tier.None);
        first.Strategic.Tier = Deterrence.Tier.None;
        var again = Simulation.FromState(SaveGame.Deserialize(SaveGame.Serialize(resumed.State, content.ContentHash)).State, content);
        Assert.Equal(Deterrence.Tier.None, again.State.Nation(first.Id).Strategic.Tier);
        state["seed"] = 123;
        Assert.Throws<InvalidDataException>(() => SaveGame.Deserialize(Gzip(json.ToJsonString())));
    }

    [Fact]
    public void Phase14SaveStartsWithDomesticProduction()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 15);
        var json = System.Text.Json.Nodes.JsonNode.Parse(Gunzip(SaveGame.Serialize(sim.State, "v2")))!.AsObject();
        json["version"] = 2;
        var state = json["state"]!;
        foreach (var n in state["nations"]!.AsArray()) n!["economy"]!.AsObject().Remove("workforce");
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(state, SimJson.Options);
        json["stateHash"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes), 0, 16).ToLowerInvariant();
        var loaded = SaveGame.Deserialize(Gzip(json.ToJsonString()));
        Assert.Equal(sim.StateHash(), StateHasher.Hash(loaded.State));
        state["seed"] = 123;
        Assert.Throws<InvalidDataException>(() => SaveGame.Deserialize(Gzip(json.ToJsonString())));
    }

    [Fact]
    public void Phase15SaveOpensAtBaselineWithoutInventingPastEmissions()
    {
        var content = TestContent.Load();
        var sim = Simulation.NewGame(content, 161);
        var json = System.Text.Json.Nodes.JsonNode.Parse(Gunzip(SaveGame.Serialize(sim.State, "v3")))!.AsObject();
        json["version"] = 3;
        var state = json["state"]!.AsObject();
        state.Remove("climate");
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(state, SimJson.Options);
        json["stateHash"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes), 0, 16).ToLowerInvariant();
        var resumed = Simulation.FromState(SaveGame.Deserialize(Gzip(json.ToJsonString())).State, content);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        Assert.Equal(0, resumed.State.Climate.CumulativeGt);
        Assert.True(resumed.State.Climate.PowerMt > 0);
    }

    [Fact]
    public void ClimateCoreSaveKeepsPeakStageWithoutGrantingPolicies()
    {
        var content = TestContent.Load();
        var sim = Simulation.NewGame(content, 162);
        sim.State.Climate.Stage = 2;
        sim.State.Climate.Temperature = 2;
        var json = System.Text.Json.Nodes.JsonNode.Parse(Gunzip(SaveGame.Serialize(sim.State, "v4")))!.AsObject();
        json["version"] = 4;
        var state = json["state"]!.AsObject();
        state["climate"]!.AsObject().Remove("peakStage");
        foreach (var n in state["nations"]!.AsArray()) n!.AsObject().Remove("climate");
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(state, SimJson.Options);
        json["stateHash"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes), 0, 16).ToLowerInvariant();
        var resumed = Simulation.FromState(SaveGame.Deserialize(Gzip(json.ToJsonString())).State, content);
        Assert.Equal(2, resumed.State.Climate.PeakStage);
        Assert.All(resumed.State.Nations, n => Assert.False(n.Climate.Member));
    }

    [Fact]
    public void Phase162SaveKeepsClimatePolicyAndStartsWithoutEmergencies()
    {
        var content = TestContent.Load();
        var sim = Simulation.NewGame(content, 163);
        sim.State.Nation(1).Climate.Tax = true;
        var json = System.Text.Json.Nodes.JsonNode.Parse(Gunzip(SaveGame.Serialize(sim.State, "v5")))!.AsObject();
        json["version"] = 5;
        var state = json["state"]!.AsObject();
        state.Remove("crises");
        foreach (var n in state["nations"]!.AsArray())
        {
            n!.AsObject().Remove("crises");
            foreach (string field in new[] { "spendRelief", "crisisLoss", "cropLoss", "crisisUnrest" })
                n["economy"]!.AsObject().Remove(field);
        }
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(state, SimJson.Options);
        json["stateHash"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes), 0, 16).ToLowerInvariant();
        var resumed = Simulation.FromState(SaveGame.Deserialize(Gzip(json.ToJsonString())).State, content);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

    private static string Gunzip(byte[] data)
    {
        using var gz = new System.IO.Compression.GZipStream(new MemoryStream(data), System.IO.Compression.CompressionMode.Decompress);
        using var r = new StreamReader(gz);
        return r.ReadToEnd();
    }

    private static byte[] Gzip(string text)
    {
        using var ms = new MemoryStream();
        using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest))
        using (var w = new StreamWriter(gz)) w.Write(text);
        return ms.ToArray();
    }
}

public class CommandPipelineTests
{
    [Fact]
    public void CommandsApplyInSequenceOrderAtNextTick()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        sim.Enqueue(new SetVariableCommand { Name = "v", Value = 10 });
        sim.Enqueue(new AddVariableCommand { Name = "v", Delta = 5 });
        sim.Enqueue(new SetVariableCommand { Name = "v", Value = 2 });
        Assert.Equal(0, sim.View.GetVariable("v")); // not applied until the tick
        Assert.Equal(3, sim.View.PendingCommandCount);
        sim.Step();
        Assert.Equal(2, sim.View.GetVariable("v"));
        Assert.Equal(0, sim.View.PendingCommandCount);
    }

    [Fact]
    public void InvalidCommandsAreRejectedWithAReason()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        var rejected = new List<CommandRejectedEvent>();
        sim.Events.Subscribe<CommandRejectedEvent>(rejected.Add);
        sim.Enqueue(new SetVariableCommand { Name = "", Value = 1 });
        sim.Enqueue(new AddVariableCommand { Name = "x", Delta = double.NaN });
        sim.Step();
        Assert.Equal(2, rejected.Count);
        Assert.Equal("core.set_variable", rejected[0].CommandType);
        Assert.Contains("required", rejected[0].Reason);
        Assert.Equal(2, sim.State.CommandsRejected);
    }

    [Fact]
    public void EveryCommandTypeIsRegisteredAndSerializes()
    {
        Assert.NotEmpty(CommandRegistry.All);
        var state = new GameState { Rng = new Rng(1) };
        state.Nations.Add(new Meridian.Sim.World.NationState { Id = 1, Name = "Test" });
        state.PendingCommands.Add(new QueuedCommand { Sequence = 1, Command = new AddVariableCommand { Name = "a", Delta = 1 } });
        var json = System.Text.Json.JsonSerializer.Serialize(state, SimJson.Options);
        Assert.Contains("\"$type\":\"core.add_variable\"", json);
        var back = System.Text.Json.JsonSerializer.Deserialize<GameState>(json, SimJson.Options)!;
        Assert.IsType<AddVariableCommand>(back.PendingCommands[0].Command);
    }
}

public class EventBusTests
{
    private sealed record Ping(int N) : ISimEvent;
    private sealed record Pong(int N) : ISimEvent;

    [Fact]
    public void DispatchesFifoIncludingNestedPublishes()
    {
        var bus = new EventBus();
        var log = new List<string>();
        bus.Subscribe<Ping>(p => { log.Add($"ping{p.N}"); if (p.N == 1) bus.Publish(new Pong(1)); });
        bus.Subscribe<Pong>(p => log.Add($"pong{p.N}"));
        bus.Publish(new Ping(1));
        bus.Publish(new Ping(2));
        Assert.Empty(log);
        bus.Flush();
        Assert.Equal(new[] { "ping1", "ping2", "pong1" }, log);
        Assert.Equal(0, bus.Pending);
    }

    [Fact]
    public void RunawayLoopsAreStopped()
    {
        var bus = new EventBus { MaxEventsPerFlush = 100 };
        bus.Subscribe<Ping>(p => bus.Publish(new Ping(p.N + 1)));
        bus.Publish(new Ping(0));
        Assert.Throws<InvalidOperationException>(() => bus.Flush());
    }

    [Fact]
    public void SimulationRaisesClockEvents()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        int months = 0, years = 0;
        sim.Events.Subscribe<MonthStartedEvent>(_ => months++);
        sim.Events.Subscribe<YearStartedEvent>(_ => years++);
        sim.RunUntil(new GameDate(2001, 1, 1));
        Assert.Equal(24, months);
        Assert.Equal(2, years);
    }
}

public class HourlySubStepTests
{
    private sealed class FakeBattle : IHourlySystem
    {
        public string Name => "fake-battle";
        public int Hours;
        public bool HasActiveWork(Simulation sim) => sim.View.GetVariable("battle.active") > 0;
        public void OnHour(Simulation sim, int hour)
        {
            Hours++;
            sim.State.Variables["battle.last_hour"] = hour;
        }
    }

    [Fact]
    public void HourlySystemsRunOnlyWhileActive()
    {
        var battle = new FakeBattle();
        var sim = Simulation.NewGame(TestContent.Load(), 1, new ISimSystem[] { battle });
        sim.Step();
        Assert.Equal(0, battle.Hours);
        sim.Enqueue(new SetVariableCommand { Name = "battle.active", Value = 1 });
        sim.Step();
        sim.Step();
        Assert.Equal(48, battle.Hours);
        Assert.Equal(23, sim.View.GetVariable("battle.last_hour"));
        Assert.Equal(48, sim.State.Clock.SubStepsRun);
        Assert.Equal(new GameDate(1999, 1, 4), sim.View.Date);
    }
}

public class EntityIdTests
{
    [Fact]
    public void IdsAreStablePerKindAndNeverReused()
    {
        var ids = new IdAllocator();
        Assert.Equal(new EntityId(1), ids.Next("nation"));
        Assert.Equal(new EntityId(2), ids.Next("nation"));
        Assert.Equal(new EntityId(1), ids.Next("province"));
        Assert.Equal(2, ids.Count("nation"));
        Assert.True(EntityId.None.IsNone);
    }
}
