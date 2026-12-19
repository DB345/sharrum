using System.Text.Json;
using Meridian.Sim.Core;
using Meridian.Sim.Economy;
using Meridian.Sim.Map;
using Meridian.Sim.Naming;
using Meridian.Sim.Persistence;
using Meridian.Sim.World;

namespace Meridian.Sim.Politics;

/// <summary>
/// Creates nations during a campaign. A seceding region takes its provinces and a share (by GDP) of the parent's
/// debt, savings, trade figures and power plants; it knows what the parent knew and starts under a transitional
/// administration, with the parent as its rival.
/// </summary>
public static class NationFactory
{
    public static NationState Secede(Simulation sim, NationState parent, IReadOnlyList<int> provinces, Rng rng)
    {
        var s = sim.State;
        var map = sim.Map;
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var ep = EconomyParams.For(sim.Content);
        var naming = NamingData.Load(sim.Content);

        var id = s.Ids.Next(EntityKinds.Nation).Value;
        if (id != s.Nations.Count + 1) throw new InvalidOperationException($"Nation id {id} does not follow {s.Nations.Count}.");
        double parentGdp = Math.Max(1e-9, parent.Economy.Gdp);
        double share = Math.Clamp(provinces.Sum(x => s.Province(x).Gdp) / parentGdp, 0.001, 0.9);

        var used = s.Nations.Select(x => x.Name).Concat(map.Countries.Select(c => c.Name));
        string name = new NameGenerator(naming, used).CountryName(parent.Politics.Culture, rng);
        int capital = provinces.OrderByDescending(x => s.Province(x).Population).ThenBy(x => x).First();
        var palette = naming.FlagPalette;
        var colors = new List<string>();
        while (colors.Count < 3) { var c = rng.Pick(palette); if (!colors.Contains(c)) colors.Add(c); }
        var n = new NationState
        {
            Id = id,
            Name = name,
            Adjective = NameGenerator.Adjective(name),
            Color = RandomColor(rng),
            Flag = new FlagDef { Pattern = rng.Pick(naming.FlagPatterns), Colors = colors, Emblem = rng.Chance(0.5) ? rng.Pick(naming.FlagEmblems) : "none", EmblemColor = rng.Pick(palette) },
            Capital = capital,
            Status = "transitional",
            StartCountry = 0,
            Economy = Clone(parent.Economy),
            Trade = Clone(parent.Trade),
            Tech = Clone(parent.Tech),
            Energy = Clone(parent.Energy),
        };
        n.Economy.Workforce = new();
        n.Economy.SpendClimate = 0;
        n.Economy.SpendRelief = n.Economy.CrisisLoss = n.Economy.CropLoss = n.Economy.CrisisUnrest = 0;
        s.Nations.Add(n);

        foreach (var x in provinces)
        {
            var pr = s.Province(x);
            pr.Owner = pr.Controller = id;
            if (!pr.Cores.Contains(id)) { pr.Cores.Add(id); pr.Cores.Sort(); }
            pr.Separatism = 0;
            pr.RebellionMonths = 0;
        }

        // Money and figures by GDP share.
        var e = n.Economy;
        var pe = parent.Economy;
        e.Debt = pe.Debt * share; Meridian.Sim.Finance.Ledger.Debt(pe, "Secession", -e.Debt);
        e.Treasury = pe.Treasury * share; Meridian.Sim.Finance.Ledger.Post(pe, "Secession", -e.Treasury);
        e.DevelopmentFund = 0;
        e.GdpLastYear = pe.GdpLastYear * share; pe.GdpLastYear -= e.GdpLastYear;
        e.Stability = 0;
        e.EnergySubsidyCost *= share; pe.EnergySubsidyCost *= 1 - share;
        e.PowerBuildMonthly = 0;

        var t = n.Trade;
        Scale(t.Production, share); Scale(t.Demand, share); Scale(t.Imports, share); Scale(t.Exports, share); Scale(t.AgreementImports, share);
        t.ResourceOutput *= share; t.ResourceSales *= share; t.TermsOfTrade *= share; t.ImportCosts *= share; t.ExportValue *= share; t.ImportValue *= share;
        t.Partners.Clear();
        Array.Clear(t.TopSupplier);

        n.Tech.Recent.Clear();
        Technology.TechModel.Recompute(Technology.TechCatalog.For(sim.Content), Trade.GoodsCatalog.For(sim.Content).Count, s, n);
        Ideas.NationalIdeas.OnSecession(sim, parent, n);

        var ne = n.Energy;
        var pn = parent.Energy;
        for (int i = 0; i < ne.Capacity.Length; i++) { ne.Capacity[i] *= share; pn.Capacity[i] *= 1 - share; }
        Scale(ne.Generation, share); Scale(ne.FuelBurn, share);
        ne.HydroPotential *= share; pn.HydroPotential *= 1 - share;
        ne.Demand1999 *= share; pn.Demand1999 *= 1 - share;
        ne.Gdp1999 *= share; pn.Gdp1999 *= 1 - share;
        ne.Demand *= share; pn.Demand *= 1 - share;
        ne.Imports = ne.Exports = 0;
        ne.Construction.Clear();

        // Politics: a transitional administration over the parent's culture; identities count from the new capital.
        var np = n.Politics = new NationPolitics
        {
            Culture = parent.Politics.Culture,
            Government = cat.Government("transitional"),
            EconomicModel = parent.Politics.EconomicModel,
            StartGovernment = parent.Politics.StartGovernment,
            StartEconomy = parent.Politics.StartEconomy,
            LastIndependenceYear = s.Clock.Date.Year,
            ImmigrantShare = parent.Politics.ImmigrantShare,
        };
        PoliticsSetup.RollIdentity(sim, id);
        foreach (var x in provinces) s.Province(x).Separatism = Math.Min(s.Province(x).Separatism, p.SepNewNationSeparatism);

        n.Rivals = new List<int>();
        n.Diplomacy = new Diplomacy.NationDiplomacy();

        var owned = WorldSetup.ProvincesByOwner(s);
        EconomySystem.Aggregate(ep, map, s, n, owned[id]);
        EconomySystem.Aggregate(ep, map, s, parent, owned[parent.Id]);
        PoliticsSetup.InitNation(sim, n, rng);
        Diplomacy.DiplomacyActions.OnSecession(sim, parent.Id, id); // unrecognized at first; rivals by power and grudge
        np.Legitimacy = 40;

        parent.Economy.Stability = Math.Clamp(parent.Economy.Stability + p.SepIndependenceStability, -3, 3);
        parent.Politics.Legitimacy = PoliticsModel.Clamp100(parent.Politics.Legitimacy - 10);
        parent.Politics.LastIndependenceYear = s.Clock.Date.Year;
        PoliticsActions.BuildFactions(sim, parent, rng);
        s.Politics.NewNationYears.Add(s.Clock.Date.Year);
        PoliticsActions.Log(sim, id, "independence", $"{name} declares independence from {parent.Name}.");
        Trade.TradeModel.Invalidate(sim);
        s.EconomyRevision++;
        return n;
    }

    private static T Clone<T>(T x) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(x, SimJson.Options), SimJson.Options)!;

    private static void Scale(double[] a, double k)
    {
        for (int i = 0; i < a.Length; i++) a[i] *= k;
    }

    private static string RandomColor(Rng rng)
    {
        // A muted colour from hue, saturation and lightness.
        double h = rng.NextDouble() * 360, sat = rng.NextDouble(0.35, 0.65), l = rng.NextDouble(0.4, 0.6);
        double c = (1 - Math.Abs(2 * l - 1)) * sat, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
        (double r, double g, double b) = h switch
        {
            < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x), < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x),
        };
        int R(double v) => (int)Math.Round((v + m) * 255);
        return $"#{R(r):x2}{R(g):x2}{R(b):x2}";
    }
}
