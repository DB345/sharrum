using System.Text.Json.Serialization;
using Meridian.Sim.Commands;
using Meridian.Sim.Core;

namespace Meridian.Sim;

/// <summary>
/// The complete, saveable state of a campaign. Everything that affects future outcomes lives here,
/// and every collection is ordered (sorted dictionaries or lists sorted by ID) so hashing and iteration are stable.
/// </summary>
public sealed class GameState
{
    public ulong Seed { get; set; }
    public Clock Clock { get; set; } = new();
    public IdAllocator Ids { get; set; } = new();

    [JsonIgnore]
    public Rng Rng { get; set; } = new(0);

    /// <summary>Serialized form of <see cref="Rng"/>.</summary>
    public RngState RngState
    {
        get => Rng.GetState();
        set => Rng = Rng.FromState(value);
    }

    /// <summary>Generic named numbers (debug, tests and simple flags).</summary>
    public SortedDictionary<string, double> Variables { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Commands waiting to be applied at the start of the next tick, in sequence order.</summary>
    public List<QueuedCommand> PendingCommands { get; set; } = new();

    public long NextCommandSequence { get; set; } = 1;
    public long CommandsApplied { get; set; }
    public long CommandsRejected { get; set; }
}
