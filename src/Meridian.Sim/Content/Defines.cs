using System.Globalization;
using System.Text.Json;
using Meridian.Sim.Core;

namespace Meridian.Sim.Content;

/// <summary>
/// Every tunable number in the game, loaded from <c>content/defines.json</c>. Keys are flattened with dots,
/// e.g. <c>time.hours_per_day</c>. Lookups of missing keys fail loudly with the closest known keys.
/// </summary>
public sealed class Defines
{
    private readonly SortedDictionary<string, JsonElement> _values;

    private Defines(SortedDictionary<string, JsonElement> values) => _values = values;

    public IEnumerable<string> Keys => _values.Keys;

    public static Defines FromJson(JsonElement root)
    {
        var values = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
        Flatten(root, "", values);
        return new Defines(values);
    }

    private static void Flatten(JsonElement element, string prefix, SortedDictionary<string, JsonElement> into)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                if (prop.Name.StartsWith('$')) continue; // "$comment", "$schema"
                Flatten(prop.Value, prefix.Length == 0 ? prop.Name : prefix + "." + prop.Name, into);
            }
        }
        else
        {
            into[prefix] = element.Clone();
        }
    }

    public bool Has(string key) => _values.ContainsKey(key);

    private JsonElement Raw(string key)
    {
        if (_values.TryGetValue(key, out var v)) return v;
        var section = key.Contains('.') ? key[..key.LastIndexOf('.')] : key;
        var near = _values.Keys.Where(k => k.StartsWith(section, StringComparison.Ordinal)).Take(8).ToList();
        throw new KeyNotFoundException(
            $"Define '{key}' is not in content/defines.json." +
            (near.Count > 0 ? $" Keys in '{section}': {string.Join(", ", near)}." : " Add it to defines.json and its schema."));
    }

    public double GetDouble(string key)
    {
        var v = Raw(key);
        if (v.ValueKind != JsonValueKind.Number) throw new InvalidDataException($"Define '{key}' must be a number but is {v.ValueKind}.");
        return v.GetDouble();
    }

    public int GetInt(string key)
    {
        var v = Raw(key);
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int i))
            throw new InvalidDataException($"Define '{key}' must be an integer but is '{v}'.");
        return i;
    }

    public bool GetBool(string key)
    {
        var v = Raw(key);
        return v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException($"Define '{key}' must be true or false but is {v.ValueKind}."),
        };
    }

    public string GetString(string key)
    {
        var v = Raw(key);
        if (v.ValueKind != JsonValueKind.String) throw new InvalidDataException($"Define '{key}' must be a string but is {v.ValueKind}.");
        return v.GetString()!;
    }

    public IReadOnlyList<double> GetDoubleList(string key)
    {
        var v = Raw(key);
        if (v.ValueKind != JsonValueKind.Array || v.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.Number))
            throw new InvalidDataException($"Define '{key}' must be an array of numbers.");
        return v.EnumerateArray().Select(e => e.GetDouble()).ToList();
    }

    public IReadOnlyList<string> GetStringList(string key)
    {
        var v = Raw(key);
        if (v.ValueKind != JsonValueKind.Array || v.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String))
            throw new InvalidDataException($"Define '{key}' must be an array of strings.");
        return v.EnumerateArray().Select(e => e.GetString()!).ToList();
    }

    public GameDate GetDate(string key)
    {
        var s = GetString(key);
        if (!GameDate.TryParse(s, out var d)) throw new InvalidDataException($"Define '{key}' must be a date YYYY-MM-DD but is '{s}'.");
        return d;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"Defines({_values.Count} keys)");
}
