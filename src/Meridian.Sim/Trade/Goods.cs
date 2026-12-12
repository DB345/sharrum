using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Map;

namespace Meridian.Sim.Trade;

/// <summary>Where a good comes from.</summary>
public enum GoodSource { Deposits, Agriculture, Industry, Tech }

/// <summary>Who uses goods. Sectors by output, military by spending, households by population and income.</summary>
/// <summary>Who uses a good. Power is fuel burned by power plants: its demand comes from the energy system's dispatch, not from a user index.</summary>
public enum GoodUser { Agriculture, Resources, Manufacturing, Services, Tech, Military, Households, Power }

/// <summary>A tradeable good from content/resources.json.</summary>
public sealed class GoodDef
{
    public required int Index { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required GoodSource Source { get; init; }
    /// <summary>Billions of 1999 US$ per unit.</summary>
    public required double BasePrice { get; init; }
    public required double Elasticity { get; init; }
    public required double Bulk { get; init; }
    public required double PotentialMultiplier { get; init; }
    public required double ProductionTilt { get; init; }
    public required bool Strategic { get; init; }
    public required string Color { get; init; }
    /// <summary>Units of other goods (by index) used per unit made.</summary>
    public required (int Good, double Amount)[] Inputs { get; init; }
    /// <summary>Share of 1999 world final demand by user (index = <see cref="GoodUser"/>).</summary>
    public required double[] Demand { get; init; }
    public required double HouseholdIncomeElasticity { get; init; }
    public required double Transition { get; init; }
    public required double Efficiency { get; init; }
    /// <summary>Output lost per 100% shortage, by user (index = <see cref="GoodUser"/>; households unused).</summary>
    public required double[] Shortage { get; init; }
    /// <summary>Stability change per 100% shortage.</summary>
    public required double Stability { get; init; }
}

/// <summary>A deposit from content/deposits.json.</summary>
public sealed record DepositDef(int Province, int Good, double Output, double Potential);

/// <summary>The goods and deposits of a content set, loaded and checked once.</summary>
public sealed class GoodsCatalog
{
    public IReadOnlyList<GoodDef> Goods { get; }
    /// <summary>Deposits sorted by province, then good.</summary>
    public IReadOnlyList<DepositDef> Deposits { get; }
    public int Count => Goods.Count;
    public int UserCount => UserNames.Length;

    public static readonly string[] UserNames = Enum.GetNames<GoodUser>().Select(n => n.ToLowerInvariant()).ToArray();

    private readonly Dictionary<string, int> _index;
    private readonly Dictionary<(int Province, int Good), DepositDef> _deposit;

    public GoodDef Good(string id) => Goods[_index[id]];
    public int IndexOf(string id) => _index.TryGetValue(id, out var i) ? i : -1;
    public DepositDef? Deposit(int province, int good) => _deposit.GetValueOrDefault((province, good));

    private static readonly ConditionalWeakTable<ContentDatabase, GoodsCatalog> Cache = new();

    public static GoodsCatalog For(ContentDatabase content)
    {
        lock (Cache) return Cache.GetValue(content, c => new GoodsCatalog(c, Simulation.MapFor(c)));
    }

    private sealed record GoodJson(string Id, string Name, string Source, double BasePrice, double Elasticity, double Bulk,
        double? PotentialMultiplier, double? ProductionTilt, bool Strategic, string Color, Dictionary<string, double>? Inputs,
        Dictionary<string, double> Demand, double HouseholdIncomeElasticity, double Transition, double Efficiency,
        Dictionary<string, double> Shortage, double? Stability);
    private sealed record GoodsFile(GoodJson[] Goods);
    private sealed record DepositJson(int Province, string Good, double Output, double Potential);
    private sealed record DepositsFile(DepositJson[] Deposits);

    private GoodsCatalog(ContentDatabase content, MapData map)
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var errors = new List<ContentError>();
        if (!content.Documents.TryGetValue("resources.json", out var gdoc))
            throw new ContentValidationException(new[] { new ContentError("resources.json", "", "Missing.") });
        var gf = gdoc.Deserialize<GoodsFile>(opts)!;
        _index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < gf.Goods.Length; i++)
            if (!_index.TryAdd(gf.Goods[i].Id, i)) errors.Add(new("resources.json", $"goods[{i}]", $"Duplicate id '{gf.Goods[i].Id}'."));

        double[] Shares(Dictionary<string, double>? d, string where)
        {
            var a = new double[UserNames.Length];
            if (d is null) return a;
            foreach (var (k, v) in d)
            {
                int u = Array.IndexOf(UserNames, k);
                if (u < 0) errors.Add(new("resources.json", where, $"Unknown user '{k}'."));
                else a[u] = v;
            }
            return a;
        }

        var goods = new List<GoodDef>();
        for (int i = 0; i < gf.Goods.Length; i++)
        {
            var g = gf.Goods[i];
            var src = g.Source switch
            {
                "deposits" => GoodSource.Deposits,
                "agriculture" => GoodSource.Agriculture,
                "industry" => GoodSource.Industry,
                _ => GoodSource.Tech,
            };
            var inputs = new List<(int, double)>();
            foreach (var (k, v) in (g.Inputs ?? new()).OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (!_index.TryGetValue(k, out var gi)) errors.Add(new("resources.json", $"{g.Id}.inputs", $"Unknown good '{k}'."));
                else if (gf.Goods[gi].Source != "deposits") errors.Add(new("resources.json", $"{g.Id}.inputs", $"Input '{k}' must be an extracted good."));
                else inputs.Add((gi, v));
            }
            var demand = Shares(g.Demand, $"{g.Id}.demand");
            if (Math.Abs(demand.Sum() - 1) > 1e-6) errors.Add(new("resources.json", $"{g.Id}.demand", "Demand shares must add up to 1."));
            goods.Add(new GoodDef
            {
                Index = i, Id = g.Id, Name = g.Name, Source = src, BasePrice = g.BasePrice, Elasticity = g.Elasticity, Bulk = g.Bulk,
                PotentialMultiplier = g.PotentialMultiplier ?? 1, ProductionTilt = g.ProductionTilt ?? 0, Strategic = g.Strategic,
                Color = g.Color, Inputs = inputs.ToArray(), Demand = demand, HouseholdIncomeElasticity = g.HouseholdIncomeElasticity,
                Transition = g.Transition, Efficiency = g.Efficiency, Shortage = Shares(g.Shortage, $"{g.Id}.shortage"), Stability = g.Stability ?? 0,
            });
        }
        Goods = goods;

        var deposits = new List<DepositDef>();
        if (content.Documents.TryGetValue("deposits.json", out var ddoc))
        {
            foreach (var d in ddoc.Deserialize<DepositsFile>(opts)!.Deposits)
            {
                if (d.Province < 1 || d.Province > map.Provinces.Count) { errors.Add(new("deposits.json", $"province {d.Province}", "Unknown province.")); continue; }
                if (!_index.TryGetValue(d.Good, out var gi)) { errors.Add(new("deposits.json", $"province {d.Province}", $"Unknown good '{d.Good}'.")); continue; }
                if (goods[gi].Source != GoodSource.Deposits) { errors.Add(new("deposits.json", $"province {d.Province}", $"'{d.Good}' is not extracted.")); continue; }
                if (d.Potential < d.Output) errors.Add(new("deposits.json", $"province {d.Province} {d.Good}", "Potential is below output."));
                deposits.Add(new DepositDef(d.Province, gi, d.Output, d.Potential));
            }
        }
        deposits.Sort((a, b) => a.Province != b.Province ? a.Province.CompareTo(b.Province) : a.Good.CompareTo(b.Good));
        _deposit = new Dictionary<(int, int), DepositDef>();
        foreach (var d in deposits)
            if (!_deposit.TryAdd((d.Province, d.Good), d)) errors.Add(new("deposits.json", $"province {d.Province}", $"Duplicate deposit of {goods[d.Good].Id}."));
        Deposits = deposits;
        if (errors.Count > 0) throw new ContentValidationException(errors);
    }
}
