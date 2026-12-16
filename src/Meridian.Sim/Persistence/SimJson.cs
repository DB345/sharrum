using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Meridian.Sim.Commands;

namespace Meridian.Sim.Persistence;

/// <summary>Shared JSON settings for saves, replays and hashing.</summary>
public static class SimJson
{
    public static readonly JsonSerializerOptions Options = Create(indented: false);
    // Trade map paths use ValueTuple fields. Keep the persistence contract unchanged.
    public static readonly JsonSerializerOptions Campaign = new(Options) { IncludeFields = true };
    public static readonly JsonSerializerOptions Indented = Create(indented: true);

    private static JsonSerializerOptions Create(bool indented)
    {
        var o = new JsonSerializerOptions
        {
            WriteIndented = indented,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DictionaryKeyPolicy = null,
            NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { CommandRegistry.Modifier } },
        };
        o.MakeReadOnly(populateMissingResolver: true);
        return o;
    }
}
