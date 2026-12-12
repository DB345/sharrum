using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Meridian.Sim.Core;
using Meridian.Sim.Naming;

namespace Meridian.Tools.ContentForge;

/// <summary>
/// Fills in fictional names, adjectives, political-map colours and procedural flags for every country in
/// content/countries.json that does not have them yet. Existing values are kept, so names stay stable
/// when the map is rebuilt. Usage: dotnet run --project tools/ContentForge -- [content-dir] [--reroll]
/// </summary>
public static class Program
{
    private const ulong Seed = 1999;

    public static int Main(string[] args)
    {
        var dir = args.FirstOrDefault(a => !a.StartsWith("--")) ?? FindContent();
        bool reroll = args.Contains("--reroll");
        var countriesPath = Path.Combine(dir, "countries.json");
        var countriesDoc = JsonNode.Parse(File.ReadAllText(countriesPath))!.AsObject();
        var provinces = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "provinces.json")))!.AsObject();
        var naming = JsonSerializer.Deserialize<NamingData>(File.ReadAllText(Path.Combine(dir, "naming.json")), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var countries = countriesDoc["countries"]!.AsArray().Select(n => n!.AsObject()).OrderBy(c => (int)c["id"]!).ToList();

        if (reroll)
            foreach (var c in countries) { c["color"] = ""; c["flag"] = null; } // names are the real 1999 names and are kept

        // --- names
        var existing = countries.Select(c => (string?)c["name"]).Where(n => !string.IsNullOrEmpty(n)).Cast<string>();
        var gen = new NameGenerator(naming, existing);
        var rng = new Rng(Seed);
        int named = 0;
        foreach (var c in countries)
        {
            if (!string.IsNullOrEmpty((string?)c["name"])) continue;
            var culture = naming.CultureFor((string?)c["subregion"] ?? "");
            var name = gen.CountryName(culture, rng);
            c["name"] = name;
            c["adjective"] = NameGenerator.Adjective(name);
            named++;
        }
        foreach (var c in countries)
            if (string.IsNullOrEmpty((string?)c["adjective"])) c["adjective"] = NameGenerator.Adjective((string)c["name"]!);

        // --- colours: neighbouring countries get clearly different colours
        var idByRef = countries.ToDictionary(c => (string)c["realRef"]!, c => (int)c["id"]!);
        var ownerOf = new Dictionary<int, int>();
        var size = new Dictionary<int, int>();
        foreach (var p in provinces["provinces"]!.AsArray())
        {
            int owner = idByRef[(string)p!["owner"]!];
            ownerOf[(int)p["id"]!] = owner;
            size[owner] = size.GetValueOrDefault(owner) + 1;
        }
        var nb = countries.ToDictionary(c => (int)c["id"]!, _ => new SortedSet<int>());
        void Link(int a, int b) { if (a != b) { nb[a].Add(b); nb[b].Add(a); } }
        foreach (var p in provinces["provinces"]!.AsArray())
            foreach (var n in p!["neighbors"]!.AsArray()) Link(ownerOf[(int)p["id"]!], ownerOf[(int)n!]);
        foreach (var s in provinces["straits"]!.AsArray()) Link(ownerOf[(int)s![0]!], ownerOf[(int)s[1]!]);

        var candidates = ColorCandidates();
        var assigned = countries.Where(c => !string.IsNullOrEmpty((string?)c["color"])).ToDictionary(c => (int)c["id"]!, c => ParseHex((string)c["color"]!));
        var uses = new Dictionary<int, int>();
        foreach (var c in countries.OrderByDescending(c => size.GetValueOrDefault((int)c["id"]!)).ThenBy(c => (int)c["id"]!))
        {
            int id = (int)c["id"]!;
            if (assigned.ContainsKey(id)) continue;
            int best = -1;
            double bestScore = double.MinValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                double minD = 1e9;
                foreach (var n in nb[id])
                    if (assigned.TryGetValue(n, out var col)) minD = Math.Min(minD, Dist(col, candidates[i]));
                // second ring: avoid neighbours-of-neighbours too, more weakly
                double minD2 = 1e9;
                foreach (var n in nb[id]) foreach (var m in nb[n])
                    if (m != id && assigned.TryGetValue(m, out var col2)) minD2 = Math.Min(minD2, Dist(col2, candidates[i]));
                double score = Math.Min(minD, 200) + 0.3 * Math.Min(minD2, 120) - 25 * uses.GetValueOrDefault(i) + Jitter(id, i);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            assigned[id] = candidates[best];
            uses[best] = uses.GetValueOrDefault(best) + 1;
            c["color"] = ToHex(candidates[best]);
        }

        // --- flags
        var flagKeys = new HashSet<string>(countries.Where(c => c["flag"] is not null).Select(c => FlagKey(c["flag"]!)));
        var flagRng = new Rng(Seed + 1);
        foreach (var c in countries)
        {
            if (c["flag"] is not null) continue;
            for (int attempt = 0; ; attempt++)
            {
                var f = MakeFlag(naming, flagRng);
                var key = FlagKey(f);
                if (flagKeys.Add(key)) { c["flag"] = f; break; }
                if (attempt > 1000) throw new InvalidOperationException("Could not create a unique flag.");
            }
        }

        var opts = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(countriesPath, countriesDoc.ToJsonString(opts).Replace("\r\n", "\n") + "\n");
        Console.WriteLine($"ContentForge: {countries.Count} countries, {named} newly named -> {countriesPath}");
        return 0;
    }

    private static readonly HashSet<string> StripePatterns = new() { "bicolor_h", "bicolor_v", "tricolor_h", "tricolor_v", "centre_band", "border" };

    private static JsonObject MakeFlag(NamingData n, Rng rng)
    {
        var pattern = rng.Pick(n.FlagPatterns);
        int colors = pattern is "bicolor_h" or "bicolor_v" or "nordic_cross" or "diagonal" or "border" ? 2 : 3;
        var pal = n.FlagPalette.ToList();
        var chosen = new List<string>();
        while (chosen.Count < colors)
        {
            var c = rng.Pick(pal);
            if (!chosen.Contains(c) && chosen.All(x => Dist(ParseHex(x), ParseHex(c)) > 90)) chosen.Add(c);
        }
        var emblems = n.FlagEmblems.Where(e => !StripePatterns.Contains(pattern) || e != "none").ToList();
        var emblem = rng.Pick(emblems);
        var emblemColor = pal.Where(c => !chosen.Contains(c)).OrderBy(c => -MinDist(c, chosen)).First();
        return new JsonObject
        {
            ["pattern"] = pattern,
            ["colors"] = new JsonArray(chosen.Select(c => (JsonNode)c).ToArray()),
            ["emblem"] = emblem,
            ["emblemColor"] = emblemColor,
        };
    }

    private static double MinDist(string c, List<string> others) => others.Min(o => Dist(ParseHex(o), ParseHex(c)));

    private static string FlagKey(JsonNode f) => $"{f["pattern"]}|{string.Join(",", f["colors"]!.AsArray().Select(x => (string)x!))}|{f["emblem"]}";

    private static double Jitter(int id, int i) => ((uint)(id * 2654435761u ^ (uint)i * 40503u) % 1000) / 1000.0;

    private static List<(int R, int G, int B)> ColorCandidates()
    {
        var list = new List<(int, int, int)>();
        var sv = new[] { (0.55, 0.82), (0.42, 0.68), (0.65, 0.92), (0.32, 0.78), (0.6, 0.6) };
        for (int h = 0; h < 360; h += 9)
            foreach (var (s, v) in sv)
            {
                var c = Hsv(h, s, v);
                // keep away from the sea colour (dark blue)
                if (c.Item3 > c.Item1 + 60 && c.Item3 > c.Item2 + 30 && v < 0.75) continue;
                list.Add(c);
            }
        return list;
    }

    private static (int, int, int) Hsv(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        var (r, g, b) = h switch { < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x), < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x) };
        return ((int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
    }

    /// <summary>Approximate perceptual distance ("redmean").</summary>
    private static double Dist((int R, int G, int B) a, (int R, int G, int B) b)
    {
        double rm = (a.R + b.R) / 2.0;
        int dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
        return Math.Sqrt((2 + rm / 256) * dr * dr + 4 * dg * dg + (2 + (255 - rm) / 256) * db * db);
    }

    private static (int, int, int) ParseHex(string hex) => (
        int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber), int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber), int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber));

    private static string ToHex((int R, int G, int B) c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    private static string FindContent()
    {
        var d = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (d is not null)
        {
            var c = Path.Combine(d.FullName, "content");
            if (File.Exists(Path.Combine(c, "naming.json"))) return c;
            d = d.Parent;
        }
        throw new DirectoryNotFoundException("content/ not found; pass the content directory.");
    }
}
