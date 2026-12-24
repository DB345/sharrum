using System.Text.Json;
using Meridian.Sim.Core;

namespace Meridian.Sim.Content;

/// <summary>A nation suggested to new players. It changes nothing in the simulation. <paramref name="Nation"/> is the country's real code.</summary>
public sealed record RecommendedStart(string Nation, string Level, string Title, string Story, string[] Steps);

/// <summary>content/starts.json, from easy to hard.</summary>
public static class RecommendedStarts
{
    private sealed record FileJson(RecommendedStart[] Starts);
    private static readonly WeakCache<ContentDatabase, RecommendedStart[]> Cache = new();

    public static IReadOnlyList<RecommendedStart> For(ContentDatabase content) => Cache.Get(content, c =>
    {
        const string file = "starts.json";
        if (!c.Documents.TryGetValue(file, out var doc)) return [];
        var all = doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Starts;
        var refs = Simulation.MapFor(c).Countries.Select(x => x.RealRef).ToHashSet(StringComparer.Ordinal);
        var errors = all.Where(x => !refs.Contains(x.Nation)).Select(x => new ContentError(file, x.Nation, "Unknown nation.")).ToList();
        if (errors.Count > 0) throw new ContentValidationException(errors);
        return all;
    });
}
