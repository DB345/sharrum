using System.Collections.Immutable;
using System.Globalization;
using Meridian.Sim.Core;
using Meridian.Sim.Economy;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Energy;

/// <summary>Electricity for the UI: the power top bar item, alerts, the construction outliner and the energy panel data.</summary>
public sealed class EnergyPresentation : IPresentationSource
{
    private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
    private static double Mwh(double bnPerTwh) => EnergyModel.PerMwh(bnPerTwh);

    public IEnumerable<TopBarItem> TopBar(PresentationContext ctx)
    {
        var s = ctx.Sim.State;
        if (ctx.Nation == 0 || s.Energy.FuelPerTwh.Length == 0) yield break;
        var ne = s.Nation(ctx.Nation).Energy;
        if (ne.Demand1999 <= 0) yield break;
        var price = PriceBreakdown(ne);
        string state = ne.Shortfall > 0.01 ? $" · {F(ne.Shortfall * 100, "0")}% short" : "";
        yield return new TopBarItem("power", "Power", Mwh(ne.ConsumerPrice), price, "N1",
            Text: $"${F(Mwh(ne.ConsumerPrice), "0")}/MWh{state}",
            Hint: $"Electricity price for homes and industry, {F(EnergyModel.PriceIndex(ne), "0.00")}× our 1999 price. Reserve margin {F(ne.Margin, "0.00")}. Open the energy panel (N).");
    }

    private static Breakdown PriceBreakdown(NationEnergy ne)
    {
        var parts = ne.PriceParts.Length == 5 ? ne.PriceParts : new double[5];
        var lines = ImmutableArray.Create(
            new BreakdownLine("Plant capital and upkeep", Mwh(parts[0])),
            new BreakdownLine("Fuel", Mwh(parts[1])),
            new BreakdownLine("Imports", Mwh(parts[2])),
            new BreakdownLine("Export earnings", Mwh(parts[3])),
            new BreakdownLine("Scarcity premium", Mwh(parts[4])),
            new BreakdownLine("Government subsidy", -Mwh(ne.Price * ne.Subsidy)));
        return new Breakdown("Electricity price ($ per MWh)", Mwh(ne.ConsumerPrice), "N1", lines);
    }

    public IEnumerable<Alert> Alerts(PresentationContext ctx)
    {
        var sim = ctx.Sim;
        var s = sim.State;
        if (ctx.Nation == 0 || s.Energy.FuelPerTwh.Length == 0) yield break;
        var p = EnergyParams.For(sim.Content);
        var n = s.Nation(ctx.Nation);
        var ne = n.Energy;
        if (ne.Demand1999 <= 0) yield break;
        int today = s.Clock.Date.DayNumber;
        if (ne.Shortfall > 0.01)
            yield return new Alert("power_blackout", AlertSeverity.Danger, "Blackouts",
                $"We cannot supply {F(ne.Shortfall * 100, "0")}% of the power we need, and industry suffers. Build plants or import power (N).", TargetNation: ctx.Nation);
        else if (ne.BlackoutDay > 0 && today - ne.BlackoutDay <= p.PowerAlertDays)
            yield return new Alert("power_restored", AlertSeverity.Info, "Power restored", "The blackouts are over.", TargetNation: ctx.Nation);
        if (ne.Shortfall <= 0.01 && ne.Margin < 1.05)
            yield return new Alert("power_margin", AlertSeverity.Warning, "Thin power reserve",
                $"Our firm capacity covers only {F(ne.Margin, "0.00")}× peak demand (we want {F(p.TargetMargin, "0.00")}). Peak prices rise and blackouts loom. Build firm plants (N).");
        double index = EnergyModel.PriceIndex(ne);
        if (index > p.PriceStabilityThreshold)
            yield return new Alert("power_price", AlertSeverity.Warning, "Expensive electricity",
                $"Power costs {F(index, "0.00")}× what it did in 1999, which slows industry and angers voters. Build cheaper plants, import, or subsidise (N).");
        if (n.Economy.Gdp > 0 && n.Economy.EnergySubsidyCost > 0.01 * n.Economy.Gdp)
            yield return new Alert("power_subsidy", AlertSeverity.Warning, "Costly power subsidy",
                $"Electricity subsidies cost {EconomyPresentation.Money(n.Economy.EnergySubsidyCost)} a year, {F(n.Economy.EnergySubsidyCost / n.Economy.Gdp * 100, "0.0")}% of GDP (N).");
    }

    public IEnumerable<OutlinerSection> Outliner(PresentationContext ctx)
    {
        var sim = ctx.Sim;
        var s = sim.State;
        if (ctx.Nation == 0 || s.Energy.FuelPerTwh.Length == 0) yield break;
        var cat = EnergyCatalog.For(sim.Content);
        var ne = s.Nation(ctx.Nation).Energy;
        // Our own (public) builds one by one; private investment summed by plant type.
        var rows = ne.Construction.Where(b => b.Public)
            .Select(b => new OutlinerEntry($"{cat.Plants[b.Plant].Name} {F(b.Gw, "0.#")} GW", F(b.Months > 0 ? (double)b.Progress / b.Months : 1, "P0")))
            .Concat(ne.Construction.Where(b => !b.Public).GroupBy(b => b.Plant).OrderBy(g => g.Key)
                .Select(g => new OutlinerEntry($"{cat.Plants[g.Key].Name} {F(g.Sum(b => b.Gw), "0.#")} GW", "private")))
            .ToImmutableArray();
        yield return new OutlinerSection("power", "Power plants", rows);
    }

    // ------------------------------------------------------------------ snapshot data

    public static EnergyWorldSnapshot? World(Simulation sim)
    {
        var s = sim.State;
        if (s.Energy.FuelPerTwh.Length == 0) return null;
        var cat = EnergyCatalog.For(sim.Content);
        var techs = TechCatalog.For(sim.Content);
        var plants = cat.Plants.Select(d => new PlantInfo(d.Index, d.Id, d.Name, d.Color, d.Variable, d.Dispatchable, d.Cf, d.Firm, d.BuildYears,
            d.LifeYears, d.Co2, d.Unlock >= 0 ? techs.Techs[d.Unlock].Name : "", d.Description)).ToImmutableArray();
        bool on(NationState n) => n.Exists && n.Energy.Demand1999 > 0;
        var c = s.Climate;
        var stages = sim.Content.Defines.GetDoubleList("climate.stages");
        return new EnergyWorldSnapshot(plants,
            s.Nations.Select(n => on(n) ? EnergyModel.PriceIndex(n.Energy) : 0).Prepend(0).ToImmutableArray(),
            s.Nations.Select(n => on(n) ? Mwh(n.Energy.ConsumerPrice) : 0).Prepend(0).ToImmutableArray(),
            s.Nations.Select(n => on(n) ? n.Energy.Shortfall : 0).Prepend(0).ToImmutableArray(),
            s.Energy.Links.Select(l => new PowerLinkRow(l.A, l.B, l.Gw, l.BuildingGw, l.Sea, l.Flow)).ToImmutableArray(),
            new ClimateReading(c.PowerMt, c.IndustryMt, c.Temperature, stages[c.Stage],
                c.Stage + 1 < stages.Count ? stages[c.Stage + 1] : null, c.Storms, c.Floods, c.Displaced, c.RemovedMt, c.Cooling, c.Incidents, c.Stage));
    }

    public static PlayerEnergy? Player(Simulation sim, int nation)
    {
        var s = sim.State;
        if (nation <= 0 || s.Energy.FuelPerTwh.Length == 0) return null;
        var n = s.Nation(nation);
        var ne = n.Energy;
        if (ne.Demand1999 <= 0) return null;
        var cat = EnergyCatalog.For(sim.Content);
        var p = EnergyParams.For(sim.Content);
        double years = TradeModel.YearsSince1999(s.Clock.Date);
        var (demand, why) = EnergyModel.Demand(p, n, years);

        var plants = cat.Plants.Select(d =>
        {
            double capex = EnergyModel.Capex(s.Energy, d, n.Tech, years);
            double lcoe = EnergyModel.Lcoe(p, d, capex, EnergyModel.FuelCost(s.Energy, s.Market, d, n.Tech));
            return new PlayerPlant(d.Index, ne.Capacity[d.Index], EnergyModel.Building(ne, d.Index),
                ne.Generation.Length > d.Index ? ne.Generation[d.Index] : 0, capex, Mwh(lcoe), ne.Policy[d.Index], EnergyModel.BuildProblem(cat, n, d));
        }).ToImmutableArray();

        var building = ne.Construction.Select(b => new PlantBuildRow(b.Plant, cat.Plants[b.Plant].Name, b.Gw,
            b.Months > 0 ? (double)b.Progress / b.Months : 1, b.Public, b.MonthlyCost, Math.Max(0, b.Months - b.Progress))).ToImmutableArray();

        var links = new List<PlayerLink>();
        foreach (var (a, b, _) in EnergyModel.Neighbours(sim))
        {
            if (a != nation && b != nation) continue;
            int o = a == nation ? b : a;
            var on = s.Nation(o);
            if (!on.Exists) continue;
            var link = EnergyModel.Link(s.Energy, nation, o);
            string? problem = EnergyActions.LinkProblem(sim, nation, o, out bool sea);
            double flowIn = link is null ? 0 : (link.B == nation ? link.Flow : -link.Flow);
            links.Add(new PlayerLink(o, on.Name, link?.Gw ?? 0, link?.BuildingGw ?? 0, link?.Sea ?? sea, flowIn,
                on.Energy.Demand1999 > 0 ? Mwh(on.Energy.ConsumerPrice) : 0, on.Energy.Demand1999 > 0 ? EnergyModel.PriceIndex(on.Energy) : 0,
                EnergyActions.LinkCost(p, n, link?.Sea ?? sea, 1), problem, 2 * p.AiLinkTreasuryShare * Math.Max(0, on.Economy.Treasury) / Math.Max(1e-9, EnergyActions.LinkCost(p, n, link?.Sea ?? sea, 1))));
        }

        return new PlayerEnergy(nation, demand, new Breakdown("Electricity demand (TWh a year)", demand, "N0", why.ToImmutableArray(), Additive: false),
            Mwh(ne.Price), Mwh(ne.ConsumerPrice), PriceBreakdown(ne), EnergyModel.PriceIndex(ne), ne.Shortfall, ne.Margin, p.TargetMargin,
            ne.VariableShare, EnergyModel.FlexCap(p, n.Tech), ne.Imports, ne.Exports,
            ClimateResponse.PowerMt(sim, n, n.Climate.Tax && n.Economy.DefaultMonthsLeft == 0 ? 1 - ResponseParams.For(sim).TaxReduction : 1),
            ne.Subsidy, p.SubsidyMax,
            n.Economy.EnergySubsidyCost, n.Economy.PowerBuildMonthly, plants, building,
            links.OrderBy(l => l.Name, StringComparer.Ordinal).ToImmutableArray());
    }
}
