using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;

namespace Meridian.Sim.Diplomacy;

/// <summary>A bloc at game start: members are internal 1999 references (never shown).</summary>
public sealed record BlocDef(string Id, string Name, string Short, string Kind, string Color, string[] Members, string Leader, string[] Continents,
    string[] Subregions, bool MutualDefense, bool CommonMarket, bool DemocracyOnly, bool Unanimous, double Opinion, double Research, string Description);

public sealed record StartTreaty(string Kind, string A, string B);
public sealed record HistoryDef(string A, string B, double Opinion);
public sealed record ResolutionDef(int Index, string Id, string Name, string Description, double Majority, bool Vetoable, double Cost);

/// <summary>Blocs, start treaties, historic opinions, the International Council and resolution types (content/diplomacy.json).</summary>
public sealed class DiplomacyCatalog
{
    private static readonly ConditionalWeakTable<ContentDatabase, DiplomacyCatalog> Cache = new();

    public static DiplomacyCatalog For(ContentDatabase content)
    {
        lock (Cache) return Cache.GetValue(content, c => new DiplomacyCatalog(c));
    }

    public static readonly string[] TreatyKinds = { "alliance", "non_aggression", "guarantee", "access", "research" };
    /// <summary>Treaties where the order of the parties matters (A guarantees B; A grants B access).</summary>
    public static bool Directed(string kind) => kind is "guarantee" or "access";

    public IReadOnlyList<BlocDef> Blocs { get; }
    public IReadOnlyList<StartTreaty> Treaties { get; }
    public IReadOnlyList<HistoryDef> History { get; }
    public string CouncilName { get; }
    public IReadOnlyList<string> Permanent { get; }
    public IReadOnlyList<ResolutionDef> Resolutions { get; }

    public int Resolution(string id)
    {
        for (int i = 0; i < Resolutions.Count; i++) if (Resolutions[i].Id == id) return i;
        return -1;
    }

    private sealed record BlocJson(string Id, string Name, string Short, string Kind, string Color, string[] Members, string Leader, string[] Continents,
        string[] Subregions, bool MutualDefense, bool CommonMarket, bool DemocracyOnly, string JoinVote, double Opinion, double Research, string Description);
    private sealed record TreatyJson(string Kind, string A, string B);
    private sealed record HistoryJson(string A, string B, double Opinion);
    private sealed record CouncilJson(string Name, string[] Permanent);
    private sealed record ResolutionJson(string Id, string Name, string Description, string Target, double Majority, bool Vetoable, double Cost);
    private sealed record DiplomacyFile(BlocJson[] Blocs, TreatyJson[] Treaties, HistoryJson[] History, CouncilJson Council, ResolutionJson[] Resolutions);

    private DiplomacyCatalog(ContentDatabase content)
    {
        const string F = "diplomacy.json";
        var errors = new List<ContentError>();
        if (!content.Documents.TryGetValue(F, out var doc))
            throw new ContentValidationException(new[] { new ContentError(F, "", "Missing.") });
        var f = doc.Deserialize<DiplomacyFile>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in f.Blocs)
        {
            if (!seen.Add(b.Id)) errors.Add(new(F, "blocs", $"Duplicate id '{b.Id}'."));
            if (b.Leader.Length > 0 && !b.Members.Contains(b.Leader)) errors.Add(new(F, $"blocs.{b.Id}", "The leader must be a member."));
        }
        foreach (var t in f.Treaties)
            if (t.A == t.B) errors.Add(new(F, "treaties", $"A {t.Kind} treaty needs two different parties."));
        Blocs = f.Blocs.Select(b => new BlocDef(b.Id, b.Name, b.Short, b.Kind, b.Color, b.Members.Distinct().ToArray(), b.Leader, b.Continents, b.Subregions,
            b.MutualDefense, b.CommonMarket, b.DemocracyOnly, b.JoinVote == "unanimous", b.Opinion, b.Research, b.Description)).ToList();
        Treaties = f.Treaties.Select(t => new StartTreaty(t.Kind, t.A, t.B)).ToList();
        History = f.History.Select(h => new HistoryDef(h.A, h.B, h.Opinion)).ToList();
        CouncilName = f.Council.Name;
        Permanent = f.Council.Permanent;
        Resolutions = f.Resolutions.Select((r, i) => new ResolutionDef(i, r.Id, r.Name, r.Description, r.Majority, r.Vetoable, r.Cost)).ToList();
        foreach (var need in new[] { "condemn", "sanction", "recognize", "add_seat", "lift_sanctions" })
            if (Resolution(need) < 0) errors.Add(new(F, "resolutions", $"Resolution '{need}' is required."));
        if (errors.Count > 0) throw new ContentValidationException(errors);
    }
}
