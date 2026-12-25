using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Meridian.Sim.Finance;

namespace Meridian.Sim.Persistence;

/// <summary>
/// Saved games: gzip-compressed JSON with a versioned envelope.
/// <code>{ "format": "meridian-save", "version": N, "contentHash": "...", "stateHash": "...", "state": { ... } }</code>
/// Older versions are upgraded step by step through <see cref="Migrations"/> before deserializing.
/// </summary>
public static class SaveGame
{
    public const string Format = "meridian-save";

    /// <summary>Bump when the shape of <see cref="GameState"/> changes, and add a migration from the previous version.</summary>
    public const int CurrentVersion = 23;

    /// <summary>Migrations keyed by the version they upgrade FROM. Each edits the "state" JSON in place.</summary>
    public static readonly IReadOnlyDictionary<int, Action<JsonObject>> Migrations = new Dictionary<int, Action<JsonObject>>
    {
        [1] = state => state["needsStrategicSetup"] = true,
        [2] = _ => { }, // NationEconomy initializes missing workforce records with domestic production.
        [3] = _ => { }, // No historical emissions in pre-climate saves. Initialize at the first stage.
        [4] = state =>
        {
            if (state["climate"] is JsonObject c) c["peakStage"] ??= c["stage"]?.DeepClone();
        },
        [5] = _ => { }, // Older campaigns start with no ongoing emergencies.
        [6] = _ => { }, // Existing games have no multiplayer seats.
        [7] = _ => { }, // Initialize weather history and heating at zero without replaying disasters.
        [8] = _ => { }, // The cabinet starts empty. In-progress battle casualty counters start at zero.
        [9] = _ => { }, // Existing campaigns begin without emergency limits or new orders.
        [10] = _ => { }, // Industrial records are built from the loaded economy (Simulation.FromState).
        [11] = _ => { }, // Finance records (tax mix, central bank, debt ladder) are built from the loaded economy (Simulation.FromState).
        [12] = _ => { }, // NationFinance.Slump defaults to zero without prior months of recession data.
        [13] = MergeBonds, // Bonds due in the same month were never combined. Shrink each ladder.
        [14] = _ => { }, // No nation has an Automated path yet. AI nations choose at the next monthly pulse.
        [15] = _ => { }, // Strain starts at zero and builds from the nation's present state.
        [16] = _ => { }, // No nation has an ambition yet. Offers appear at the next monthly pulse.
        [17] = _ => { }, // Players have not handed over any department yet.
        [18] = _ => { }, // No guided first year is running.
        [19] = _ => { }, // No lasting war settlements, fronts or war analysis yet.
        [20] = _ => { }, // No age rules, stories or century reviews yet.
        [21] = _ => { }, // Every industry starts sound. Distress builds from present conditions.
        [22] = _ => { }, // No focus is under way. Leaders get a character at the next monthly pulse, and drive starts at its usual level.
    };

    private static void MergeBonds(JsonObject state)
    {
        if (state["finance"]?["nations"] is not JsonObject nations) return;
        foreach (var (_, node) in nations)
        {
            if (node is not JsonObject nation || nation["ladder"] is not JsonArray saved) continue;
            var ladder = saved.Deserialize<List<Tranche>>(SimJson.Options)!;
            FinanceSystem.MergeBonds(ladder);
            nation["ladder"] = JsonSerializer.SerializeToNode(ladder, SimJson.Options);
        }
    }

    public static byte[] Serialize(GameState state, string contentHash)
    {
        var stateNode = JsonSerializer.SerializeToNode(state, SimJson.Options)!;
        var envelope = new JsonObject
        {
            ["format"] = Format,
            ["version"] = CurrentVersion,
            ["contentHash"] = contentHash,
            ["stateHash"] = StateHasher.Hash(state),
            ["state"] = stateNode,
        };
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        using (var writer = new Utf8JsonWriter(gz))
            envelope.WriteTo(writer);
        return ms.ToArray();
    }

    public static void Write(string path, GameState state, string contentHash)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var tmp = full + ".tmp";
        File.WriteAllBytes(tmp, Serialize(state, contentHash));
        File.Move(tmp, full, overwrite: true);
    }

    public sealed record Loaded(GameState State, string ContentHash, int OriginalVersion);

    public static Loaded Deserialize(byte[] data)
    {
        JsonObject envelope;
        try
        {
            using var ms = new MemoryStream(data);
            using var gz = new GZipStream(ms, CompressionMode.Decompress);
            envelope = JsonNode.Parse(gz)?.AsObject() ?? throw new InvalidDataException("Save file is empty.");
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or InvalidOperationException)
        {
            throw new InvalidDataException("Not a readable Meridian save file: " + ex.Message, ex);
        }

        if ((string?)envelope["format"] != Format) throw new InvalidDataException($"Not a Meridian save file (format '{envelope["format"]}').");
        int version = (int?)envelope["version"] ?? throw new InvalidDataException("Save file has no version.");
        if (version > CurrentVersion) throw new InvalidDataException($"Save version {version} is newer than this build supports ({CurrentVersion}).");
        var stateNode = envelope["state"]?.AsObject() ?? throw new InvalidDataException("Save file has no state.");

        // Compare the old shape before adding any fields that change its canonical hash.
        if (version < CurrentVersion && (string?)envelope["stateHash"] is { } original &&
            original != StateHasher.HashBytes(JsonSerializer.SerializeToUtf8Bytes(stateNode, SimJson.Options)))
            throw new InvalidDataException("Save file is corrupt: state hash does not match.");

        for (int v = version; v < CurrentVersion; v++)
        {
            if (!Migrations.TryGetValue(v, out var migrate)) throw new InvalidDataException($"No migration from save version {v} to {v + 1}.");
            migrate(stateNode);
        }

        var state = stateNode.Deserialize<GameState>(SimJson.Options) ?? throw new InvalidDataException("Save state is empty.");
        if (version == CurrentVersion && (string?)envelope["stateHash"] is { } expected && expected != StateHasher.Hash(state))
            throw new InvalidDataException("Save file is corrupt: state hash does not match.");
        return new Loaded(state, (string?)envelope["contentHash"] ?? "", version);
    }

    public static Loaded Read(string path) => Deserialize(File.ReadAllBytes(path));
}

/// <summary>Deterministic hash of the full game state.</summary>
public static class StateHasher
{
    /// <summary>SHA-256 (first 16 bytes, hex) of the canonical JSON serialization of the state.</summary>
    public static string Hash(GameState state)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(state, SimJson.Options);
        return HashBytes(bytes);
    }

    internal static string HashBytes(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes), 0, 16).ToLowerInvariant();
}
