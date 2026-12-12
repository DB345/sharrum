using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Technology;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Energy;

/// <summary>A power plant type from content/energy.json.</summary>
public sealed class PlantDef
{
    public required int Index { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Color { get; init; }
    /// <summary>Good burned (index in the goods catalog), or -1.</summary>
    public required int Fuel { get; init; }
    /// <summary>Build cost in 1999, billions per GW.</summary>
    public required double Capex { get; init; }
    /// <summary>Fixed running cost, billions per GW per year.</summary>
    public required double Om { get; init; }
    public required double Cf { get; init; }
    public required double MaxCf { get; init; }
    public required bool Dispatchable { get; init; }
    public required double Firm { get; init; }
    public required double BuildYears { get; init; }
    public required double LifeYears { get; init; }
    /// <summary>Mt CO2 per TWh.</summary>
    public required double Co2 { get; init; }
    /// <summary>Limited by geography (hydro).</summary>
    public required bool Sited { get; init; }
    /// <summary>Output follows weather (wind, solar).</summary>
    public required bool Variable { get; init; }
    /// <summary>Tech needed to build it, or -1.</summary>
    public required int Unlock { get; init; }
    public required double Learning { get; init; }
    public required double StartWorldGw { get; init; }
    /// <summary>Yearly build-cost decline from 1999, independent of builds; with learning, never below <see cref="CostFloor"/> × capex.</summary>
    public required double CostTrend { get; init; }
    public required double CostFloor { get; init; }
    public required string Description { get; init; }
}

/// <summary>Power plants and the 1999 electricity start data (content/energy.json), resolved against goods and technologies.</summary>
public sealed class EnergyCatalog
{
    private static readonly ConditionalWeakTable<ContentDatabase, EnergyCatalog> Cache = new();

    public static EnergyCatalog For(ContentDatabase content)
    {
        lock (Cache) return Cache.GetValue(content, c => new EnergyCatalog(c));
    }

    public IReadOnlyList<PlantDef> Plants { get; }
    public int Count => Plants.Count;
    public double StartWorldTwh { get; }
    /// <summary>1999 electricity use (TWh) and mix (share by plant) of the largest producers, by data-import code.</summary>
    public IReadOnlyDictionary<string, (double Twh, double[] Mix)> Overrides { get; }

    public int IndexOf(string id)
    {
        for (int i = 0; i < Plants.Count; i++) if (Plants[i].Id == id) return i;
        return -1;
    }

    private sealed record PlantJson(string Id, string Name, string Color, string? Fuel, double Capex, double Om, double Cf, double MaxCf, bool Dispatchable,
        double Firm, double BuildYears, double LifeYears, double Co2, bool? Sited, bool? Variable, string? Unlock, double? Learning, double? StartWorldGw, double? CostTrend, double? CostFloor, string Description);
    private sealed record OverrideJson(double Twh, Dictionary<string, double> Mix);
    private sealed record StartJson(double WorldTwh, Dictionary<string, OverrideJson> Overrides);
    private sealed record EnergyFile(PlantJson[] Plants, StartJson Start);

    private EnergyCatalog(ContentDatabase content)
    {
        var errors = new List<ContentError>();
        if (!content.Documents.TryGetValue("energy.json", out var doc))
            throw new ContentValidationException(new[] { new ContentError("energy.json", "", "Missing.") });
        var f = doc.Deserialize<EnergyFile>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var goods = GoodsCatalog.For(content);
        var techs = TechCatalog.For(content);
        var plants = new List<PlantDef>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < f.Plants.Length; i++)
        {
            var p = f.Plants[i];
            if (!ids.Add(p.Id)) errors.Add(new("energy.json", $"plants[{i}]", $"Duplicate plant '{p.Id}'."));
            int fuel = p.Fuel is null ? -1 : goods.IndexOf(p.Fuel);
            if (p.Fuel is not null && fuel < 0) errors.Add(new("energy.json", p.Id, $"Unknown fuel '{p.Fuel}'."));
            if (fuel >= 0 && goods.Goods[fuel].Demand[(int)GoodUser.Power] <= 0)
                errors.Add(new("energy.json", p.Id, $"Fuel '{p.Fuel}' needs a 'power' demand share in resources.json."));
            int unlock = p.Unlock is null ? -1 : techs.IndexOf(p.Unlock);
            if (p.Unlock is not null && unlock < 0) errors.Add(new("energy.json", p.Id, $"Unknown unlocking tech '{p.Unlock}'."));
            if (unlock >= 0 && !techs.Techs[unlock].Effects.Any(e => e.Kind == EffectKind.UnlockPlant && e.Index == i))
                errors.Add(new("energy.json", p.Id, $"'{p.Unlock}' must have the effect unlock.plant.{p.Id}."));
            if (p.MaxCf < p.Cf) errors.Add(new("energy.json", p.Id, "maxCf must be at least cf."));
            plants.Add(new PlantDef
            {
                Index = i, Id = p.Id, Name = p.Name, Color = p.Color, Fuel = fuel, Capex = p.Capex, Om = p.Om, Cf = p.Cf, MaxCf = p.MaxCf,
                Dispatchable = p.Dispatchable, Firm = p.Firm, BuildYears = p.BuildYears, LifeYears = p.LifeYears, Co2 = p.Co2,
                Sited = p.Sited ?? false, Variable = p.Variable ?? false, Unlock = unlock, Learning = p.Learning ?? 0,
                StartWorldGw = p.StartWorldGw ?? 1, CostTrend = p.CostTrend ?? 0, CostFloor = p.CostFloor ?? 1, Description = p.Description,
            });
        }
        Plants = plants;
        // Every fuel with power demand must be burned by some plant, or its 1999 demand could not be met.
        foreach (var g in goods.Goods)
            if (g.Demand[(int)GoodUser.Power] > 0 && !plants.Any(p => p.Fuel == g.Index))
                errors.Add(new("resources.json", g.Id, "Has a 'power' demand share but no plant in energy.json burns it."));
        StartWorldTwh = f.Start.WorldTwh;
        var overrides = new Dictionary<string, (double, double[])>(StringComparer.Ordinal);
        foreach (var (code, o) in f.Start.Overrides.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var mix = new double[plants.Count];
            foreach (var (pid, share) in o.Mix)
            {
                int k = IndexOf(pid);
                if (k < 0) errors.Add(new("energy.json", $"start.overrides.{code}", $"Unknown plant '{pid}'."));
                else mix[k] = share;
            }
            double sum = mix.Sum();
            if (Math.Abs(sum - 1) > 0.02) errors.Add(new("energy.json", $"start.overrides.{code}", $"Mix shares sum to {sum:0.###}, not 1."));
            else for (int k = 0; k < mix.Length; k++) mix[k] /= sum;
            overrides[code] = (o.Twh, mix);
        }
        Overrides = overrides;
        if (errors.Count > 0) throw new ContentValidationException(errors);
    }
}
