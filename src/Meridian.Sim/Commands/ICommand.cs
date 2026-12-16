using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Meridian.Sim.Commands;

/// <summary>
/// A player or AI intention sent to the simulation. Commands are the ONLY way the client changes state.
/// They are queued, then validated and applied at the start of the next tick, in sequence order.
/// Implementations must be plain serializable data and carry a <see cref="CommandTypeAttribute"/>.
/// </summary>
public interface ICommand
{
    /// <summary>Returns null if the command can be applied now, otherwise a human-readable reason. Must not change state.</summary>
    string? Validate(Simulation sim);

    void Apply(Simulation sim);
}

/// <summary>Stable type name used in saves and replays. Never change it once released.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class CommandTypeAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

/// <summary>A command waiting in the queue.</summary>
public sealed class QueuedCommand
{
    public long Sequence { get; set; }
    public ICommand Command { get; set; } = null!;
}

/// <summary>Finds every <see cref="ICommand"/> in the sim assembly and registers it for polymorphic JSON.</summary>
public static class CommandRegistry
{
    private static readonly Lazy<IReadOnlyList<(Type Type, string Name)>> Types = new(Discover);

    public static IReadOnlyList<(Type Type, string Name)> All => Types.Value;

    private static IReadOnlyList<(Type Type, string Name)> Discover()
    {
        var list = new List<(Type, string)>();
        foreach (var t in typeof(ICommand).Assembly.GetTypes().Where(t => !t.IsAbstract && typeof(ICommand).IsAssignableFrom(t)))
        {
            var attr = t.GetCustomAttribute<CommandTypeAttribute>()
                       ?? throw new InvalidOperationException($"Command {t.FullName} is missing [CommandType(\"...\")].");
            list.Add((t, attr.Name));
        }
        var dup = list.GroupBy(x => x.Item2).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null) throw new InvalidOperationException($"Duplicate command type name '{dup.Key}'.");
        return list.OrderBy(x => x.Item2, StringComparer.Ordinal).ToList();
    }

    public static string NameOf(ICommand c) => c.GetType().GetCustomAttribute<CommandTypeAttribute>()?.Name ?? c.GetType().Name;

    /// <summary>JSON type-info modifier that adds the "$type" discriminator for every command.</summary>
    public static void Modifier(JsonTypeInfo info)
    {
        if (info.Type != typeof(ICommand)) return;
        info.PolymorphismOptions = new JsonPolymorphismOptions
        {
            TypeDiscriminatorPropertyName = "$type",
            UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization,
        };
        foreach (var (type, name) in All) info.PolymorphismOptions.DerivedTypes.Add(new JsonDerivedType(type, name));
    }
}

/// <summary>Explicit opt-in for orders available to a remote seat.</summary>
public interface IPlayerCommand : ICommand
{
    int Nation { get; }
}
