using System.Text;
using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Core;

namespace Meridian.Sim.Naming;

/// <summary>Syllables for one naming culture.</summary>
public sealed class CultureDef
{
    public IReadOnlyList<string> Onsets { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Middles { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Endings { get; init; } = Array.Empty<string>();
}

/// <summary>Contents of content/naming.json.</summary>
public sealed class NamingData
{
    public string DefaultCulture { get; init; } = "";
    public IReadOnlyDictionary<string, string> CultureBySubregion { get; init; } = new Dictionary<string, string>();
    public IReadOnlyDictionary<string, CultureDef> Cultures { get; init; } = new Dictionary<string, CultureDef>();
    public IReadOnlyList<string> ForbiddenNames { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> FlagPalette { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> FlagPatterns { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> FlagEmblems { get; init; } = Array.Empty<string>();

    public static NamingData Load(ContentDatabase content)
    {
        if (!content.Documents.TryGetValue("naming.json", out var doc))
            throw new ContentValidationException(new[] { new ContentError("naming.json", "", "Required content file is missing.") });
        return doc.Deserialize<NamingData>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    public string CultureFor(string subregion) =>
        CultureBySubregion.TryGetValue(subregion, out var c) && Cultures.ContainsKey(c) ? c : DefaultCulture;
}

/// <summary>
/// Decides whether a name is too close to a real country's name: equal, containing one, contained in one,
/// or within a small edit distance (so trivial misspellings are rejected too).
/// </summary>
public sealed class RealNameFilter
{
    private readonly string[] _forbidden;

    public RealNameFilter(IEnumerable<string> forbiddenNames)
        => _forbidden = forbiddenNames.Select(Normalize).Where(n => n.Length > 0).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();

    public static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
            if (char.IsLetter(ch) && ch < 128) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    /// <summary>True if the name equals a real country name (normalized). Used for province, area, region and sea names.</summary>
    public bool EqualsReal(string name)
    {
        var n = Normalize(name);
        return Array.BinarySearch(_forbidden, n, StringComparer.Ordinal) >= 0;
    }

    /// <summary>Returns the real name the candidate is too close to, or null. Used for country names.</summary>
    public string? TooCloseToReal(string name)
    {
        var n = Normalize(name);
        if (n.Length == 0) return "(empty)";
        foreach (var f in _forbidden)
        {
            if (n == f) return f;
            if (f.Length >= 5 && n.Contains(f, StringComparison.Ordinal)) return f;
            if (n.Length >= 5 && f.Contains(n, StringComparison.Ordinal)) return f;
            int maxDist = Math.Min(n.Length, f.Length) <= 5 ? 1 : 2;
            if (Math.Abs(n.Length - f.Length) <= maxDist && Levenshtein(n, f, maxDist) <= maxDist) return f;
        }
        return null;
    }

    /// <summary>Edit distance, stopping early once it exceeds <paramref name="limit"/>.</summary>
    public static int Levenshtein(string a, string b, int limit = int.MaxValue)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            int rowMin = cur[0];
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                rowMin = Math.Min(rowMin, cur[j]);
            }
            if (rowMin > limit) return rowMin;
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}

/// <summary>Generates fictional country names and adjectives from culture syllables. Deterministic for a given RNG.</summary>
public sealed class NameGenerator
{
    private readonly NamingData _data;
    private readonly RealNameFilter _filter;
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    public NameGenerator(NamingData data, IEnumerable<string>? alreadyUsed = null)
    {
        _data = data;
        _filter = new RealNameFilter(data.ForbiddenNames);
        if (alreadyUsed is not null) foreach (var u in alreadyUsed) _used.Add(RealNameFilter.Normalize(u));
    }

    public RealNameFilter Filter => _filter;

    public string CountryName(string culture, Rng rng)
    {
        var c = _data.Cultures.TryGetValue(culture, out var cd) ? cd : _data.Cultures[_data.DefaultCulture];
        for (int attempt = 0; attempt < 10_000; attempt++)
        {
            var sb = new StringBuilder();
            sb.Append(rng.Pick(c.Onsets));
            int middles = c.Middles.Count == 0 ? 0 : rng.NextInt(0, 2);
            for (int i = 0; i < middles; i++) sb.Append(rng.Pick(c.Middles));
            var ending = rng.Pick(c.Endings);
            AppendJoined(sb, ending);
            var name = Tidy(sb.ToString());
            var norm = RealNameFilter.Normalize(name);
            if (norm.Length < 4 || norm.Length > 13) continue;
            if (HasTripleLetters(norm) || _used.Contains(norm)) continue;
            if (_used.Any(u => RealNameFilter.Levenshtein(u, norm, 1) <= 1)) continue;
            if (_filter.TooCloseToReal(name) is not null) continue;
            _used.Add(norm);
            return name;
        }
        throw new InvalidOperationException($"Could not generate a unique name for culture '{culture}'.");
    }

    public static string Adjective(string name)
    {
        string lower = name.ToLowerInvariant();
        if (lower.EndsWith("ia")) return name + "n";
        if (lower.EndsWith("land")) return name[..^4] + "landic";
        if (lower.EndsWith("stan")) return name + "i";
        if (lower.EndsWith("a")) return name + "n";
        if (lower.EndsWith("e")) return name[..^1] + "ian";
        if (lower.EndsWith("y")) return name[..^1] + "ian";
        if (lower.EndsWith("i") || lower.EndsWith("u") || lower.EndsWith("o")) return name + "an";
        if (lower.EndsWith("an") || lower.EndsWith("ar") || lower.EndsWith("ad") || lower.EndsWith("ash")) return name + "i";
        if (lower.EndsWith("guo") || lower.EndsWith("hai") || lower.EndsWith("ning")) return name + "ese";
        return name + "ian";
    }

    private static void AppendJoined(StringBuilder sb, string ending)
    {
        if (sb.Length > 0 && ending.Length > 0 && IsVowel(sb[^1]) && IsVowel(ending[0])) sb.Length--;
        sb.Append(ending);
    }

    private static bool IsVowel(char c) => "aeiouyAEIOUY".IndexOf(c) >= 0;

    private static bool HasTripleLetters(string s)
    {
        for (int i = 2; i < s.Length; i++) if (s[i] == s[i - 1] && s[i] == s[i - 2]) return true;
        for (int i = 1; i < s.Length; i++) if (s[i] == s[i - 1] && "aiuy".IndexOf(s[i]) >= 0) return true;
        int consonantRun = 0;
        foreach (var ch in s)
        {
            consonantRun = IsVowel(ch) ? 0 : consonantRun + 1;
            if (consonantRun >= 4) return true;
        }
        return false;
    }

    private static string Tidy(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();
}
