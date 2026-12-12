using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Map;
using Meridian.Sim.World;

namespace Meridian.Sim.Economy;

/// <summary>Reads content/startdata.json: 1999 population and GDP per nation, population per province.</summary>
public sealed class StartData
{
    public required double[] NationPopulation { get; init; }
    public required double[] NationGdp { get; init; }
    public required double[] ProvincePopulation { get; init; }

    private sealed record CountryRow(int Id, long Population, double Gdp, string Source);
    private sealed record ProvinceRow(int Id, long Population);
    private sealed record FileJson(int Year, CountryRow[] Countries, ProvinceRow[] Provinces);

    public static StartData Load(ContentDatabase content, MapData map)
    {
        if (!content.Documents.TryGetValue("startdata.json", out var doc))
            throw new ContentValidationException(new[] { new ContentError("startdata.json", "", "Missing. Run tools/MapBuilder/build_startdata.py.") });
        var f = doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var errors = new List<ContentError>();
        var pop = new double[map.Countries.Count + 1];
        var gdp = new double[map.Countries.Count + 1];
        foreach (var c in f.Countries)
        {
            if (c.Id < 1 || c.Id > map.Countries.Count) { errors.Add(new("startdata.json", $"countries id {c.Id}", "Unknown nation.")); continue; }
            pop[c.Id] = c.Population;
            gdp[c.Id] = c.Gdp;
        }
        var prov = new double[map.Provinces.Count + 1];
        foreach (var p in f.Provinces)
        {
            if (p.Id < 1 || p.Id > map.Provinces.Count) { errors.Add(new("startdata.json", $"provinces id {p.Id}", "Unknown province.")); continue; }
            prov[p.Id] = p.Population;
        }
        for (int i = 1; i < pop.Length; i++)
            if (pop[i] <= 0) errors.Add(new("startdata.json", $"countries id {i}", "Nation has no population."));
        if (errors.Count > 0) throw new ContentValidationException(errors);
        return new StartData { NationPopulation = pop, NationGdp = gdp, ProvincePopulation = prov };
    }
}

/// <summary>Creates the 1999 economy: cohorts, development, calibration, budgets and AI personalities.</summary>
public static class EconomySetup
{
    public static void Initialize(GameState state, MapData map, ContentDatabase content)
    {
        var p = EconomyParams.For(content);
        var data = StartData.Load(content, map);
        var owned = WorldSetup.ProvincesByOwner(state);

        foreach (var n in state.Nations)
        {
            var e = n.Economy;
            var ids = owned[n.Id];
            double natPop = ids.Sum(id => data.ProvincePopulation[id]);
            if (natPop <= 0) natPop = data.NationPopulation[n.Id];
            double gdppc = data.NationGdp[n.Id] * 1e9 / Math.Max(1, data.NationPopulation[n.Id]);
            double m = EconomyModel.Modernization(p, gdppc);
            e.Modernization = m;
            double natArea = Math.Max(1, ids.Sum(id => (double)map.Province(id).AreaKm2));
            double natDensity = natPop / natArea;
            double young = p.InitialYoung.At(m), old = p.InitialOld.At(m);
            double b = p.InitialBase.At(m);

            foreach (var id in ids)
            {
                var def = map.Province(id);
                var s = state.Province(id);
                double pop = ids.Count == 1 ? data.NationPopulation[n.Id] : data.ProvincePopulation[id];
                s.Young = pop * young;
                s.Old = pop * old;
                s.Working = pop - s.Young - s.Old;
                double density = pop / Math.Max(1, def.AreaKm2);
                double f = natDensity > 0 && density > 0
                    ? Math.Clamp(1 + p.DensitySpread * Math.Log2(density / natDensity), p.SpreadMin, p.SpreadMax)
                    : p.SpreadMin;
                if (def.Terrain == Terrain.Urban) f *= p.UrbanBonus;
                s.Infrastructure = Math.Max(1, b * f);
                s.HumanCapital = Math.Max(1, b * f);
                s.Industry = Math.Max(1, b * f * p.InitialIndustryFactor.At(m));
            }

            double raw = ids.Sum(id => EconomyModel.RawOutput(p, map.Province(id), state.Province(id)).Total);
            e.Calibration = raw > 0 ? data.NationGdp[n.Id] / raw : 1;
            e.Productivity = 1;
            e.Stability = p.StabInitial;

            // AI personality (also the player's defaults): seeded per nation, so seeds play differently.
            var rng = state.Rng.Derive(0xEC0_0000UL + (ulong)n.Id);
            e.AiThrift = 1 + p.AiThriftSpread * (2 * rng.NextDouble() - 1);
            e.AiSocial = 1 + p.AiSocialSpread * (2 * rng.NextDouble() - 1);
            e.AiMilitary = p.AiMilitary.At(rng.NextDouble());
            e.AiResearch = 1 + Technology.TechParams.For(content).AiResearchSpread * (2 * rng.NextDouble() - 1);

            EconomySystem.Aggregate(p, map, state, n, ids);
            e.GdpLastYear = e.Gdp;
            e.TaxRate = p.TaxInitial.At(m);
            e.Military = p.MilitaryInitial;
            e.Development = p.DevelopmentInitial.At(m);
            e.Research = p.ResearchInitial.At(m);
            e.Social = e.SocialRequired;
            e.Debt = e.Gdp * p.InitialDebtRatio;
            e.Rating = EconomyModel.Rating(p, e);
            e.InterestRate = EconomyModel.MarketRate(p, e.Rating);
            double monthlySpend = e.Gdp / 12 * (e.Military + e.Development + e.Research + e.Social + p.Administration);
            e.Treasury = monthlySpend * p.InitialTreasuryMonths;
        }
        state.EconomyRevision++;
    }
}
