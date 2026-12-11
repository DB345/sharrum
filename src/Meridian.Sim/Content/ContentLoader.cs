using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Json.Schema;
using Meridian.Sim.Core;

namespace Meridian.Sim.Content;

/// <summary>All loaded, validated content.</summary>
public sealed class ContentDatabase
{
    public required string ContentDirectory { get; init; }
    public required Defines Defines { get; init; }

    /// <summary>Raw validated documents by file name (e.g. "defines.json"), for systems that parse their own content.</summary>
    public required IReadOnlyDictionary<string, JsonElement> Documents { get; init; }

    /// <summary>SHA-256 over every content file (sorted by name). Saved games record it to detect content changes.</summary>
    public required string ContentHash { get; init; }
}

/// <summary>One problem found while loading content.</summary>
public sealed record ContentError(string File, string Location, string Message)
{
    public override string ToString() => $"{File}{(string.IsNullOrEmpty(Location) ? "" : " at " + Location)}: {Message}";
}

public sealed class ContentValidationException : Exception
{
    public IReadOnlyList<ContentError> Errors { get; }

    public ContentValidationException(IReadOnlyList<ContentError> errors)
        : base($"Content failed validation with {errors.Count} error(s):\n  " + string.Join("\n  ", errors))
        => Errors = errors;
}

/// <summary>
/// Loads every <c>content/*.json</c> file and validates it against <c>content/schemas/&lt;name&gt;.schema.json</c>.
/// Every content file must have a schema. All errors are collected and reported together.
/// </summary>
public static class ContentLoader
{
    public static readonly string[] RequiredFiles = { "defines.json" };

    public static ContentDatabase Load(string contentDirectory)
    {
        var dir = Path.GetFullPath(contentDirectory);
        if (!Directory.Exists(dir))
            throw new ContentValidationException(new[] { new ContentError(dir, "", "Content directory does not exist.") });

        var errors = new List<ContentError>();
        var docs = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
        var files = Directory.GetFiles(dir, "*.json").Select(Path.GetFileName).OfType<string>().OrderBy(f => f, StringComparer.Ordinal).ToList();

        foreach (var required in RequiredFiles)
            if (!files.Contains(required)) errors.Add(new ContentError(required, "", "Required content file is missing."));

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files)
        {
            var path = Path.Combine(dir, file);
            var text = File.ReadAllText(path).Replace("\r\n", "\n");
            sha.AppendData(Encoding.UTF8.GetBytes(file + "\n"));
            sha.AppendData(Encoding.UTF8.GetBytes(text));

            if (!TryParse(file, text, errors, out var doc)) continue;

            var schemaFile = Path.Combine(dir, "schemas", Path.GetFileNameWithoutExtension(file) + ".schema.json");
            if (!File.Exists(schemaFile))
            {
                errors.Add(new ContentError(file, "", $"No schema found. Every content file needs content/schemas/{Path.GetFileName(schemaFile)}."));
                continue;
            }

            JsonSchema schema;
            try
            {
                schema = JsonSchema.FromText(File.ReadAllText(schemaFile), new BuildOptions());
            }
            catch (Exception ex)
            {
                errors.Add(new ContentError("schemas/" + Path.GetFileName(schemaFile), "", "Schema is invalid: " + ex.Message));
                continue;
            }

            var before = errors.Count;
            ValidateAgainst(schema, file, doc, errors);
            if (errors.Count == before) docs[file] = doc;
        }

        Defines? defines = null;
        if (docs.TryGetValue("defines.json", out var definesDoc))
        {
            defines = Defines.FromJson(definesDoc);
            ValidateDefinesSemantics(defines, errors);
        }

        if (errors.Count > 0) throw new ContentValidationException(errors);

        return new ContentDatabase
        {
            ContentDirectory = dir,
            Defines = defines!,
            Documents = docs,
            ContentHash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant(),
        };
    }

    private static bool TryParse(string file, string text, List<ContentError> errors, out JsonElement doc)
    {
        doc = default;
        try
        {
            using var parsed = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = false });
            doc = parsed.RootElement.Clone();
            return true;
        }
        catch (JsonException ex)
        {
            errors.Add(new ContentError(file, $"line {(ex.LineNumber ?? 0) + 1}, column {(ex.BytePositionInLine ?? 0) + 1}", "Invalid JSON: " + FirstSentence(ex.Message)));
            return false;
        }
    }

    private static void ValidateAgainst(JsonSchema schema, string file, JsonElement doc, List<ContentError> errors)
    {
        var result = schema.Evaluate(doc, new EvaluationOptions { OutputFormat = OutputFormat.List });
        if (result.IsValid) return;
        var seen = new HashSet<string>();
        foreach (var detail in Flatten(result))
        {
            if (detail.Errors is null) continue;
            foreach (var (keyword, message) in detail.Errors)
            {
                var loc = detail.InstanceLocation.ToString();
                var line = $"{loc}|{keyword}|{message}";
                if (seen.Add(line))
                    errors.Add(new ContentError(file, string.IsNullOrEmpty(loc) ? "(root)" : loc, $"{message} [{keyword}]"));
            }
        }
        if (seen.Count == 0) errors.Add(new ContentError(file, "(root)", "Does not match its schema."));
    }

    private static IEnumerable<EvaluationResults> Flatten(EvaluationResults r)
    {
        yield return r;
        if (r.Details is null) yield break;
        foreach (var d in r.Details)
            foreach (var x in Flatten(d)) yield return x;
    }

    private static void ValidateDefinesSemantics(Defines d, List<ContentError> errors)
    {
        void Check(Action a)
        {
            try { a(); }
            catch (Exception ex) when (ex is InvalidDataException or KeyNotFoundException) { errors.Add(new ContentError("defines.json", "", ex.Message)); }
        }

        Check(() =>
        {
            var start = d.GetDate("time.start_date");
            var end = d.GetDate("time.end_date");
            if (end <= start) throw new InvalidDataException($"time.end_date ({end}) must be after time.start_date ({start}).");
        });
    }

    private static string FirstSentence(string s)
    {
        var i = s.IndexOf(". ", StringComparison.Ordinal);
        return i > 0 ? s[..(i + 1)] : s;
    }
}
