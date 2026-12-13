using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;

namespace Meridian.Sim.Corporations;

/// <summary>A sector: the goods it wins concessions for, the faction it funds, the policy it lobbies for and its market (share of GDP by year).</summary>
public sealed record SectorDef(int Index, string Id, string Name, string Color, IReadOnlyList<int> Goods, string Faction, string LobbyKind, double LobbyAmount,
    IReadOnlyList<(int Year, double Share)> Market, double Margin, string Agenda)
{
    /// <summary>The sector's market as a share of GDP in a year (linear between points, flat outside them).</summary>
    public double MarketShare(int year)
    {
        if (year <= Market[0].Year) return Market[0].Share;
        for (int i = 1; i < Market.Count; i++)
            if (year <= Market[i].Year)
            {
                var (y0, s0) = Market[i - 1];
                var (y1, s1) = Market[i];
                return s0 + (s1 - s0) * (year - y0) / Math.Max(1, y1 - y0);
            }
        return Market[^1].Share;
    }
}

public sealed record CorporationDef(string Id, string Name, int Sector, string Home, string Personality, double Wealth);

/// <summary>Sectors, the 1999 corporations and name parts for new ones (content/corporations.json).</summary>
public sealed class CorporationCatalog
{
    private static readonly ConditionalWeakTable<ContentDatabase, CorporationCatalog> Cache = new();

    public static CorporationCatalog For(ContentDatabase content)
    {
        lock (Cache) return Cache.GetValue(content, c => new CorporationCatalog(c));
    }

    public IReadOnlyList<SectorDef> Sectors { get; }
    public IReadOnlyList<CorporationDef> Start { get; }
    public IReadOnlyList<string> NamePrefixes { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>> NameSuffixes { get; }

    public int Sector(string id)
    {
        for (int i = 0; i < Sectors.Count; i++) if (Sectors[i].Id == id) return i;
        return -1;
    }

    private sealed class LobbyJson { public string Kind { get; set; } = ""; public double Amount { get; set; } }
    private sealed class SectorJson
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Color { get; set; } = "";
        public List<string> Goods { get; set; } = new();
        public string Faction { get; set; } = "";
        public LobbyJson Lobby { get; set; } = new();
        public List<List<double>> Market { get; set; } = new();
        public double Margin { get; set; }
        public string Agenda { get; set; } = "";
    }
    private sealed class CorpJson
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Sector { get; set; } = "";
        public string Home { get; set; } = "";
        public string Personality { get; set; } = "";
        public double Wealth { get; set; }
    }
    private sealed class FileJson
    {
        public List<SectorJson> Sectors { get; set; } = new();
        public List<CorpJson> Corporations { get; set; } = new();
        public List<string> NamePrefixes { get; set; } = new();
        public Dictionary<string, List<string>> NameSuffixes { get; set; } = new();
    }

    private CorporationCatalog(ContentDatabase content)
    {
        const string F = "corporations.json";
        var errors = new List<ContentError>();
        if (!content.Documents.TryGetValue(F, out var doc))
            throw new ContentValidationException(new[] { new ContentError(F, "", "Missing.") });
        var f = doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var goods = Trade.GoodsCatalog.For(content);
        var sectors = new List<SectorDef>();
        foreach (var x in f.Sectors)
        {
            if (sectors.Any(y => y.Id == x.Id)) errors.Add(new(F, "sectors", $"Duplicate id '{x.Id}'."));
            var gi = new List<int>();
            foreach (var g in x.Goods)
            {
                int i = goods.IndexOf(g);
                if (i < 0) errors.Add(new(F, $"sectors.{x.Id}", $"Unknown good '{g}'."));
                else gi.Add(i);
            }
            var market = x.Market.Select(m => ((int)m[0], m[1])).ToList();
            for (int i = 1; i < market.Count; i++)
                if (market[i].Item1 <= market[i - 1].Item1) errors.Add(new(F, $"sectors.{x.Id}.market", "Years must increase."));
            sectors.Add(new SectorDef(sectors.Count, x.Id, x.Name, x.Color, gi, x.Faction, x.Lobby.Kind, x.Lobby.Amount, market, x.Margin, x.Agenda));
            if (!f.NameSuffixes.ContainsKey(x.Id)) errors.Add(new(F, "nameSuffixes", $"No name suffixes for sector '{x.Id}'."));
        }
        Sectors = sectors;
        var start = new List<CorporationDef>();
        foreach (var c in f.Corporations)
        {
            int s = sectors.FindIndex(x => x.Id == c.Sector);
            if (s < 0) errors.Add(new(F, $"corporations.{c.Id}", $"Unknown sector '{c.Sector}'."));
            if (start.Any(x => x.Id == c.Id)) errors.Add(new(F, "corporations", $"Duplicate id '{c.Id}'."));
            start.Add(new CorporationDef(c.Id, c.Name, Math.Max(0, s), c.Home, c.Personality, c.Wealth));
        }
        Start = start;
        NamePrefixes = f.NamePrefixes;
        NameSuffixes = f.NameSuffixes.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value);
        if (errors.Count > 0) throw new ContentValidationException(errors);
    }
}
