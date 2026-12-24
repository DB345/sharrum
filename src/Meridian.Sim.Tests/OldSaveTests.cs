using System.IO.Compression;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Tests;

/// <summary>
/// Real saves written by the builds of each save version. Versions 2 to 20 share one file, one save to a line; later ones have
/// a file each (samples/save-v*.br). All are the save's unzipped bytes packed with Brotli.
/// Add one whenever <see cref="SaveGame.CurrentVersion"/> goes up: docs/SAVES.md.
/// </summary>
public class OldSaveTests
{
    private static string Dir => Path.Combine(AppContext.BaseDirectory, "samples");

    private const int First = 2, LastShared = 20;

    public static IEnumerable<object[]> Versions() => Enumerable.Range(First, LastShared - First + 1).Concat(Directory.GetFiles(Dir, "save-v*.br")
        .Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)["save-v".Length..])).OrderBy(v => v)).Select(v => new object[] { v });

    /// <summary>The save file as the old build wrote it.</summary>
    private static byte[] Bytes(int version)
    {
        bool shared = version <= LastShared;
        using var file = File.OpenRead(Path.Combine(Dir, shared ? $"saves-v{First}-to-v{LastShared}.br" : $"save-v{version}.br"));
        using var unpacked = new StreamReader(new BrotliStream(file, CompressionMode.Decompress));
        for (int skip = shared ? version - First : 0; skip > 0; skip--) unpacked.ReadLine();
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, true)) gz.Write(System.Text.Encoding.UTF8.GetBytes(unpacked.ReadLine()!));
        return ms.ToArray();
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void ASaveFromThisVersionStillPlays(int version)
    {
        var content = TestContent.Load();
        var loaded = SaveGame.Deserialize(Bytes(version));
        Assert.Equal(version, loaded.OriginalVersion);
        var sim = Simulation.FromState(loaded.State, content);
        sim.State.PlayerNation = 183;
        int day = sim.State.Clock.Date.DayNumber;
        for (int i = 0; i < 62; i++) sim.Step();
        Assert.True(sim.State.Clock.Date.DayNumber >= day + 60);
        var view = new SnapshotBuilder(sim).Build(true, 1);
        Assert.NotEmpty(view.Nations);
        Assert.True(sim.State.Nations.Where(n => n.Exists).Sum(n => n.Economy.Gdp) > 0);
        // And what we write from it can be read again.
        var again = SaveGame.Deserialize(SaveGame.Serialize(sim.State, content.ContentHash));
        Assert.Equal(sim.StateHash(), StateHasher.Hash(again.State));
    }

    [Fact]
    public void EveryPlayableVersionHasASample()
    {
        var have = Versions().Select(v => (int)v[0]).ToList();
        // Version 1 was a bare clock without a world.
        Assert.Equal(Enumerable.Range(2, SaveGame.CurrentVersion - 1), have);
    }
}
