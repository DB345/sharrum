using System.Text.Json;
using System.Text.Json.Serialization;

namespace Meridian.Sim.Core;

/// <summary>
/// A stable entity identifier. IDs are allocated per kind (nation, province, army, ...) in increasing order
/// and are never reused, so sorting by ID gives a stable iteration order. 0 means "none".
/// </summary>
[JsonConverter(typeof(EntityIdJsonConverter))]
public readonly record struct EntityId(int Value) : IComparable<EntityId>
{
    public static readonly EntityId None = new(0);
    public bool IsNone => Value == 0;
    public int CompareTo(EntityId other) => Value.CompareTo(other.Value);
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class EntityIdJsonConverter : JsonConverter<EntityId>
{
    public override EntityId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(reader.GetInt32());
    public override void Write(Utf8JsonWriter writer, EntityId value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Value);
}

/// <summary>Hands out stable, never-reused IDs per entity kind. Part of the saved state.</summary>
public sealed class IdAllocator
{
    /// <summary>Last ID issued per kind. Sorted so serialization and hashing are stable.</summary>
    public SortedDictionary<string, int> LastIssued { get; set; } = new(StringComparer.Ordinal);

    public EntityId Next(string kind)
    {
        if (string.IsNullOrWhiteSpace(kind)) throw new ArgumentException("Entity kind is required.", nameof(kind));
        LastIssued.TryGetValue(kind, out int last);
        last = checked(last + 1);
        LastIssued[kind] = last;
        return new EntityId(last);
    }

    public int Count(string kind) => LastIssued.TryGetValue(kind, out int last) ? last : 0;
}

/// <summary>Well-known entity kinds.</summary>
public static class EntityKinds
{
    public const string Nation = "nation";
    public const string Province = "province";
    public const string Command = "command";
}
