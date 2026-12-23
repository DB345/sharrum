using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Energy;

/// <summary>Building plants (public and private) and power links, shared by commands, the AI and private investment.</summary>
public static class EnergyActions
{
    /// <summary>Starts building <paramref name="gw"/> of a plant type at today's cost. Public builds are paid monthly through the budget.</summary>
    public static PlantBuild Build(Simulation sim, int nation, int plant, double gw, bool isPublic)
    {
        var s = sim.State;
        var d = EnergyCatalog.For(sim.Content).Plants[plant];
        var n = s.Nation(nation);
        var b = new PlantBuild
        {
            Plant = plant, Gw = gw, Capex = EnergyModel.Capex(s.Energy, d, n.Tech, Trade.TradeModel.YearsSince1999(s.Clock.Date)), Months = Math.Max(1, (int)Math.Round(d.BuildYears * 12)),
            Public = isPublic, StartDay = s.Clock.Date.DayNumber,
        };
        n.Energy.Construction.Add(b);
        if (isPublic) EnergySystem.RefreshPublicSpending(sim);
        s.EconomyRevision++;
        return b;
    }

    /// <summary>Cost of adding <paramref name="gw"/> to a link between two nations (billions, split equally).</summary>
    public static double LinkCost(EnergyParams p, NationState a, bool sea, double gw)
    {
        double transmission = Math.Max(0, a.Tech.Effects.Transmission - a.Tech.Start.Transmission);
        return gw * (sea ? p.LinkCostSea : p.LinkCostLand) * (1 - Math.Min(0.8, transmission));
    }

    /// <summary>Why <paramref name="a"/> cannot build a link to <paramref name="b"/>, or null. Also says whether it would be undersea.</summary>
    public static string? LinkProblem(Simulation sim, int a, int b, out bool sea)
    {
        var s = sim.State;
        var p = EnergyParams.For(sim.Content);
        sea = false;
        if (a == b) return "A nation cannot link to itself.";
        var nb = s.Nation(b);
        if (!nb.Exists || nb.Energy.Demand1999 <= 0) return $"{nb.Name} has no power grid.";
        var (x, y) = a < b ? (a, b) : (b, a);
        var all = EnergyModel.Neighbours(sim);
        int at = all.BinarySearch((x, y, false));
        if (at < 0) at = all.BinarySearch((x, y, true));
        var pair = at >= 0 ? all[at] : default;
        if (pair.A == 0) return $"{nb.Name} does not border us or share a sea with us.";
        sea = pair.Sea;
        if (sea && Math.Max(0, s.Nation(a).Tech.Effects.Transmission - s.Nation(a).Tech.Start.Transmission) < p.SeaLinkTransmission)
            return "Undersea links need better transmission technology (smart grids).";
        if (TradeActions.AreRivals(s, a, b)) return $"{nb.Name} is a rival.";
        var link = EnergyModel.Link(s.Energy, a, b);
        if (link is { DoneDay: > 0 }) return "A link with them is already being expanded.";
        return null;
    }

    /// <summary>
    /// Whether <paramref name="payer"/> can pay its half of a link from its savings. Both sides must agree to the bill: a large
    /// neighbour once charged a microstate hundreds of times its economy for a cable sized to the larger grid.
    /// </summary>
    public static bool CanPayLink(Simulation sim, NationState builder, NationState payer, bool sea, double gw)
    {
        var p = EnergyParams.For(sim.Content);
        return LinkCost(p, builder, sea, gw) / 2 < p.AiLinkTreasuryShare * payer.Economy.Treasury;
    }

    /// <summary>Adds capacity to a link (creating it if needed); each side pays half now; it opens after energy.link_build_years.</summary>
    public static void BuildLink(Simulation sim, int a, int b, double gw)
    {
        var s = sim.State;
        var p = EnergyParams.For(sim.Content);
        if (LinkProblem(sim, a, b, out var sea) is not null) return;
        double cost = LinkCost(p, s.Nation(a), sea, gw);
        Meridian.Sim.Finance.Ledger.Post(s.Nation(a).Economy, "Power interconnectors", -(cost / 2));
        Meridian.Sim.Finance.Ledger.Post(s.Nation(b).Economy, "Power interconnectors", -(cost / 2));
        var link = EnergyModel.Link(s.Energy, a, b);
        if (link is null)
        {
            var (x, y) = a < b ? (a, b) : (b, a);
            link = new PowerLink { A = x, B = y, Sea = sea };
            s.Energy.Links.Add(link);
            s.Energy.Links.Sort((l, m) => l.A != m.A ? l.A.CompareTo(m.A) : l.B.CompareTo(m.B));
        }
        link.BuildingGw += gw;
        link.DoneDay = s.Clock.Date.DayNumber + (int)Math.Round(p.LinkBuildYears * 365.25);
        s.EconomyRevision++;
    }

    /// <summary>
    /// Investors' choice for a need: the plant with the lowest cost per TWh (or per firm GW when <paramref name="firm"/>),
    /// divided by the nation's policy weight; wind and solar pay more once they exceed what the grid can absorb.
    /// Returns -1 when nothing can be built.
    /// </summary>
    public static int Choose(Simulation sim, NationState n, bool firm, out double score)
    {
        int best = -1;
        score = double.PositiveInfinity;
        foreach (var (i, c) in Options(sim, n, firm))
            if (c < score) { score = c; best = i; }
        return best;
    }

    /// <summary>Every plant the nation can build now, with its investor cost score (see <see cref="Choose"/>), in plant order.</summary>
    public static List<(int Plant, double Score)> Options(Simulation sim, NationState n, bool firm)
    {
        var s = sim.State;
        var cat = EnergyCatalog.For(sim.Content);
        var p = EnergyParams.For(sim.Content);
        var ne = n.Energy;
        var list = new List<(int, double)>();
        double flex = EnergyModel.FlexCap(p, n.Tech);
        double years = TradeModel.YearsSince1999(s.Clock.Date);
        foreach (var d in cat.Plants)
        {
            if (EnergyModel.BuildProblem(cat, n, d) is not null) continue;
            if (firm && d.Firm < 0.5) continue;
            if (ne.Policy[d.Index] <= 0) continue;
            if (d.Sited && ne.HydroPotential - ne.Capacity[d.Index] - EnergyModel.Building(ne, d.Index) < 0.01 * Math.Max(1, ne.TotalCapacity)) continue; // no rivers left
            double capex = EnergyModel.Capex(s.Energy, d, n.Tech, years);
            double fuel = EnergyModel.FuelCost(s.Energy, s.Market, d, n.Tech);
            double c = firm ? EnergyModel.FirmCost(p, d, capex, fuel) : EnergyModel.Lcoe(p, d, capex, fuel);
            if (d.Variable) c *= 1 + p.VrePenalty * Math.Max(0, ne.VariableShare - flex);
            list.Add((d.Index, c / ne.Policy[d.Index]));
        }
        return list;
    }
}
