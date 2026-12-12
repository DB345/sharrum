using Meridian.Sim.Economy;
using Meridian.Sim.Naming;
using Meridian.Sim.World;

namespace Meridian.Sim.Politics;

/// <summary>
/// The 1999 political map: governments and economic models (politics.json start, by internal reference; others are
/// mixed-economy democracies), cultures, province identities, factions, leaders and election calendars.
/// Runs after the economy, trade and energy setups (faction satisfaction reads their figures).
/// </summary>
public static class PoliticsSetup
{
    public static void Initialize(Simulation sim)
    {
        var s = sim.State;
        var map = sim.Map;
        var cat = PoliticsCatalog.For(sim.Content);
        var naming = NamingData.Load(sim.Content);
        s.Politics = new PoliticsWorld();
        foreach (var n in s.Nations)
        {
            var np = n.Politics = new NationPolitics();
            var c = n.StartCountry > 0 ? map.Country(n.StartCountry) : null;
            int gov = cat.DefaultGovernment, econ = cat.DefaultEconomy;
            if (c is not null && cat.Start.TryGetValue(c.RealRef, out var st)) (gov, econ) = st;
            if (n.Status == "transitional") gov = cat.Government("transitional");
            np.Government = np.StartGovernment = gov;
            np.EconomicModel = np.StartEconomy = econ;
            np.Culture = naming.CultureFor(c?.Subregion ?? "");
        }
        RollIdentity(sim);
        foreach (var n in s.Nations) InitNation(sim, n, s.Rng.Derive(0x9011_0000UL + (ulong)n.Id));
    }

    /// <summary>Province identity: distance from the capital, a different region and chance.</summary>
    public static void RollIdentity(Simulation sim, int onlyNation = 0)
    {
        var s = sim.State;
        var map = sim.Map;
        var sp = PoliticsParams.For(sim.Content);
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner == 0 || (onlyNation != 0 && pr.Owner != onlyNation)) continue;
            var n = s.Nation(pr.Owner);
            var rng = s.Rng.Derive(0x1D00_0000UL + (ulong)pr.Id * 7919UL + (ulong)n.Id);
            if (n.Capital <= 0 || pr.Id == n.Capital) { pr.Identity = 0; continue; }
            double km = PoliticsModel.DistanceKm(map, pr.Id, n.Capital);
            double id = sp.SepIdentityFar * Math.Min(1, km / sp.SepIdentityCapitalKm);
            if (map.RegionOf(map.Province(pr.Id)).Id != map.RegionOf(map.Province(n.Capital)).Id) id += sp.SepIdentityOtherRegion;
            id += sp.SepIdentityNoise * rng.NextDouble();
            pr.Identity = Math.Round(Math.Clamp(id, 0, 1), 3);
            pr.Separatism = 0;
            pr.RebellionMonths = 0;
        }
    }

    /// <summary>Factions, leader, election calendar and starting legitimacy for one nation.</summary>
    public static void InitNation(Simulation sim, NationState n, Core.Rng rng)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var ep = EconomyParams.For(sim.Content);
        var np = n.Politics;
        var g = cat.Governments[np.Government];
        np.MediaControl = g.Media;
        np.ImmigrationPolicy = 1;
        np.Legitimacy = g.LegitimacyTarget;
        np.Approval = 50;
        np.TransitionEndDay = g.Id == "transitional"
            ? PoliticsActions.Today(sim.State) + (int)(rng.NextDouble(p.TransitionalSettleYears[0], p.TransitionalSettleYears[1]) * 365)
            : 0;
        PoliticsActions.BuildFactions(sim, n, rng);
        // The leader comes from a faction chosen by influence.
        double total = np.Factions.Sum(f => f.Influence), roll = rng.NextDouble() * total;
        int lf = np.Factions.Count > 0 ? np.Factions[^1].Faction : -1;
        foreach (var f in np.Factions) { roll -= f.Influence; if (roll <= 0) { lf = f.Faction; break; } }
        PoliticsActions.ScheduleElection(sim, n, rng, first: true);
        PoliticsActions.NewLeader(sim, n, lf, rng);
        np.Leader.StartDay -= rng.NextInt(0, 4 * 365);
        np.Ruling = np.Factions.FindIndex(f => f.Faction == lf);
        if (g.Elections) foreach (var f in np.Factions) f.VoteShare = f.Influence / 100;
        PoliticsSystem.ApplyEffects(sim, n);
        double avgSep = PoliticsActions.AverageSeparatism(sim.State, n.Id);
        foreach (var f in np.Factions)
            f.Satisfaction = PoliticsModel.Clamp100(PoliticsModel.Sum(PoliticsModel.SatisfactionTarget(cat, ep, sim.State, n, f, avgSep)));
    }
}
