using System.Collections.Immutable;

namespace Meridian.Sim.Presentation;

/// <summary>Derive read-only explanations from the exact snapshot being displayed.</summary>
public static class FigureDetails
{
    public static Breakdown Budget(PlayerEconomy e) => new("Monthly balance · $bn", e.Balance, "N3",
        [new("Income", e.Income.Total), new("Expenditure", -e.Expenses.Total)]);

    public static Breakdown Accounts(PlayerEconomy e) => new("National accounts · $bn", e.Gdp, "N2",
        [new("Annual GDP", e.Gdp), new("Treasury", e.Treasury), new("Outstanding debt", e.Debt),
         new("Development fund", e.DevelopmentFund)], false);

    public static Breakdown Market(MarketGood g) => new($"{g.Name} · annual volumes", g.Supply, "N2",
        [new("World supply", g.Supply), new("Demand", g.Demand), new("International trade", g.Traded),
         new("Unmet demand", g.Unmet)], false);

    public static Breakdown Trade(PlayerGood g, string name) => new($"{name} · net availability", g.Production + g.Imports - g.Exports, "N2",
        [new("Production", g.Production), new("Imports", g.Imports), new("Exports", -g.Exports)]);

    public static Breakdown Energy(PlayerEnergy e, EnergyWorldSnapshot world)
    {
        var output = e.Plants.Where(plant => plant.Generation > 0)
            .Select(plant => new BreakdownLine(world.Plants[plant.Plant].Name, plant.Generation)).ToImmutableArray();
        return new("Domestic generation · TWh per year", output.Sum(x => x.Value), "N2", output);
    }

    public static Breakdown Emissions(ClimateReading c) =>
        new("Net emissions · Mt per year", c.PowerMt + c.IndustryMt - c.RemovedMt, "N1",
            [new("Electricity", c.PowerMt), new("Industry", c.IndustryMt), new("Removal", -c.RemovedMt)]);

    public static Breakdown Project(WorldProjectRow project) =>
        new("Project funding · $bn", project.Cost, "N2",
            [new("Invested", Math.Min(project.Cost, project.Invested)), new("Remaining", Math.Max(0, project.Cost - project.Invested))]);

    public static Breakdown Factions(PlayerPolitics p, bool votes)
    {
        var rows = p.Factions.Select(f => new BreakdownLine(votes ? f.Party : f.Name, votes ? f.VoteShare : f.Influence))
            .OrderByDescending(row => row.Value).ToImmutableArray();
        return new(votes ? "Last election" : "Faction influence", rows.Sum(row => row.Value), votes ? "P1" : "N1", rows);
    }

    public static Breakdown Company(CorporationRow c) => new($"{c.Name} · $bn", c.Profit, "N3",
        [new("Wealth", c.Wealth), new("Annual revenue", c.Revenue), new("Annual profit", c.Profit)], false);

    public static Breakdown Bloc(BlocRow b, WorldSnapshot snap)
    {
        var rows = snap.Ledger.Where(n => b.Members.Contains(n.Nation)).OrderByDescending(n => n.Gdp)
            .Select(n => new BreakdownLine(n.Name, n.Gdp)).ToList();
        double total = rows.Sum(r => r.Value);
        if (rows.Count > 12)
        {
            var rest = new BreakdownLine($"Other members ({rows.Count - 11})", rows.Skip(11).Sum(r => r.Value));
            rows.RemoveRange(11, rows.Count - 11);
            rows.Add(rest);
        }
        return new($"{b.Name} · GDP ($bn)", total, "N2", rows.ToImmutableArray());
    }

    public static Breakdown Province(ProvinceEconomy e, int id, string name)
    {
        int i = id - 1;
        return new($"{name} · development", 0, "N1",
            [new("Infrastructure", e.Infrastructure[i]), new("Industry", e.Industry[i]), new("Human capital", e.HumanCapital[i])], false);
    }

    public static Breakdown Nation(WorldSnapshot world, LedgerNationRow r, int column)
    {
        if (r.Nation == world.PlayerNation && world.PlayerEconomy is { } e)
        {
            if (column == 1) return e.AgeGroups;
            if (column == 2) return e.Sectors;
            if (column == 5) return e.StabilityBreakdown;
            if (column == 6) return Accounts(e);
        }
        if (column is 1 or 2)
        {
            double value = column == 1 ? r.Population : r.Gdp;
            double total = world.Ledger.Sum(n => column == 1 ? n.Population : n.Gdp);
            return new(column == 1 ? "World population" : "World GDP · $bn", total, "N1",
                [new(r.Name, value), new("Rest of world", total - value)]);
        }
        if (column is 0 or 9 or 10)
            return new("Provinces", r.Provinces, "N0",
                [new("Coastal", r.CoastalProvinces), new("Inland", r.Provinces - r.CoastalProvinces)]);
        if (column is 7 or 8 && world.TechTree is { } tree)
            return new("Technology tree", tree.Techs.Length, "N0",
                [new("Known", r.Techs), new("Remaining", tree.Techs.Length - r.Techs)]);
        if (column == 5 && world.PoliticsWorld is { } w)
            return new("Domestic indicators", r.Stability, "N2",
                [new("Stability", r.Stability), new("Approval (%)", w.Approval[r.Nation]), new("Legitimacy", w.Legitimacy[r.Nation])], false);
        return new($"{r.Name} · economic indicators", r.GdpPerCapita, "N2",
            [new("Annual GDP ($bn)", r.Gdp), new("Population", r.Population), new("GDP per person ($)", r.GdpPerCapita),
             new("Development tier", r.Tier), new("Credit rating index", r.RatingRank)], false);
    }
}
