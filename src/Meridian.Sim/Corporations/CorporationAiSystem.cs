using Meridian.Sim.Politics;
using Meridian.Sim.Systems;

namespace Meridian.Sim.Corporations;

/// <summary>
/// Corporations act on their agenda (expand into big markets, squeeze hostile governments by withholding goods), and AI governments
/// award concessions and court, regulate, nationalize, contract or back corporations according to their leader.
/// </summary>
public sealed class CorporationAiSystem : ISimSystem
{
    public string Name => "corporations_ai";

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        if (s.Corporations.Corporations.Count == 0) return;
        var p = CorporationParams.For(sim.Content);
        var d = s.Clock.Date;
        int month = (d.Year - 1999) * 12 + d.Month;
        foreach (var c in s.Corporations.Corporations.ToList())
            if ((month + c.Id) % p.AiIntervalMonths == 0) Corporation(sim, c);
        foreach (var n in s.Nations)
            if (n.Exists && !s.IsHuman(n.Id) && (month + n.Id) % p.AiIntervalMonths == 0) Government(sim, n.Id);
    }

    private static void Corporation(Simulation sim, CorporationState c)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        int today = Corp.Today(s);
        // Expansion into the largest markets that will have it.
        int moves = c.Personality == "aggressive" ? 2 : 1;
        double need = p.AiExpandWealth * (c.Personality == "cautious" ? 2 : 1);
        while (moves-- > 0 && c.Presence.Count < p.MaxPresences)
        {
            int best = 0;
            double bestMarket = 0;
            Utility winner = default;
            foreach (var n in s.Nations)
            {
                if (!n.Exists || c.Presence.ContainsKey(n.Id) || Corp.Banned(s, n.Id, c.Id) || Corp.Relation(p, c, n.Id) < 0) continue;
                double m = Corp.Market(cat, s, n.Id, c.Sector);
                var entry = new Utility(m, m * p.EntryCost * Math.Max(0, -n.Economy.Stability), 1 / need);
                if (entry.Score > winner.Score) { winner = entry; bestMarket = m; best = n.Id; }
            }
            double cost = p.EntryCost * bestMarket;
            if (best == 0 || c.Wealth < need * cost) break;
            c.Wealth -= cost;
            sim.Ai.Record(c.Home, "Enterprise", $"{c.Name} enters {s.Nation(best).Name}", "Market size less instability risk", winner);
            c.Presence[best] = new PresenceState { Share = p.EntryShare };
            Corp.Log(sim, "expanded", c.Id, best, $"{c.Name} enters the {s.Nation(best).Name} market.");
        }
        // Market manipulation: withhold goods from a hostile government that depends on us.
        if (c.Personality == "cautious") return;
        foreach (var (n, x) in c.Presence)
        {
            if (x.WithholdUntil > today || x.Share < p.ManipMinShare || Corp.Relation(p, c, n) > p.ManipRelation || !s.Rng.Chance(p.ManipChance)) continue;
            x.WithholdUntil = today + p.ManipMonths * 30;
            s.Corporations.Manipulations++;
            Corp.Log(sim, "manipulation", c.Id, n, $"{c.Name} withholds supplies from {s.Nation(n).Name} to pressure its government.");
        }
    }

    private static void Government(Simulation sim, int nation)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var pc = PoliticsCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        var n = s.Nation(nation);
        var traits = new HashSet<string>(PoliticsModel.Traits(pc, n.Politics).Select(t => t.Id));
        int? captor = Corp.CapturedBy(s, nation);
        int today = Corp.Today(s);
        bool Has(params string[] ids) => ids.Any(traits.Contains);
        bool Affords(double cost) => n.Economy.Treasury >= cost * (1 + p.AiTreasuryMonths);

        // Concessions go to the best bid (the captor bids best of all).
        int awarded = 0;
        foreach (var (prov, good, cap) in Corp.OpenDeposits(sim, nation).OrderByDescending(x => x.Capacity).ThenBy(x => x.Province).ThenBy(x => x.Good))
        {
            if (awarded >= p.ConcessionPerCheck) break;
            if (Has("isolationist") && captor is null && !s.Rng.Chance(0.3)) continue;
            var bid = Corp.Bids(sim, nation, good, cap).FirstOrDefault();
            if (bid is null) continue;
            Corp.Award(sim, nation, prov, good, bid.Corp);
            awarded++;
        }

        var present = w.Corporations.Where(c => c.Presence.ContainsKey(nation)).ToList();
        // A captured state does its captor's bidding and never turns on it.
        // One regulatory move per check: rein in the most influential corporation, or free one that no longer worries us.
        double reg = p.AiRegulateChance * (Has("reformer", "populist", "environmentalist") ? 1.5 : 1) * (Has("kleptocrat", "industrialist") ? 0.3 : 1);
        var rein = present.Where(c => c.Id != captor && !c.Presence[nation].Regulated
                                      && (c.Presence[nation].Influence >= p.AiRegulateAnyInfluence || c.Presence[nation].Influence >= p.AiRegulateInfluence && c.Home != nation))
            .OrderByDescending(c => c.Presence[nation].Influence).ThenBy(c => c.Id).FirstOrDefault();
        var regulation = new Utility(reg, Weight: sim.Ai.Weight(n, n.Politics.Bias.Social, civic: true));
        if (rein is not null && s.Rng.Chance(regulation.Score))
        {
            Corp.Regulate(sim, nation, rein.Id, true);
            sim.Ai.Record(nation, "Regulation", rein.Name, "Limit corporate influence", regulation);
        }
        else
        {
            var free = present.Where(c => c.Presence[nation].Regulated && c.Presence[nation].Influence < p.AiRegulateInfluence / 2)
                .OrderBy(c => c.Presence[nation].Influence).ThenBy(c => c.Id).FirstOrDefault();
            if (free is not null && s.Rng.Chance(Has("reformer", "populist", "environmentalist") ? 0.1 : 0.3)) Corp.Regulate(sim, nation, free.Id, false);
        }
        // Nationalization: populists and isolationists seize hostile foreign corporations.
        if (captor is null)
        {
            var target = present.Where(c => c.Home != nation && Corp.Relation(p, c, nation) <= p.AiNationalizeRelation).OrderBy(c => c.Id).FirstOrDefault()
                         ?? (Has("populist", "isolationist") ? present.Where(c => c.Home != nation).OrderByDescending(c => c.Presence[nation].Share).ThenBy(c => c.Id).FirstOrDefault() : null);
            double chance = p.AiNationalizeChance * (Has("populist", "isolationist") ? 3 : 1) * (Has("globalist", "technocrat") ? 0.2 : 1);
            if (target is not null && Corp.NationalizeProblem(sim, nation, target.Id) is null && s.Rng.Chance(chance))
            {
                Corp.Nationalize(sim, nation, target.Id);
                return;
            }
        }
        // Courting: open, growth-minded leaders bring in the biggest corporation they lack.
        if (Has("globalist", "technocrat", "industrialist", "reformer") && s.Rng.Chance(p.AiCourtChance) && Affords(Corp.CourtCost(p, s, nation)))
        {
            var c = w.Corporations.Where(c => Corp.CourtProblem(sim, nation, c.Id) is null && Corp.Relation(p, c, nation) >= 0)
                .OrderByDescending(c => c.Wealth * (c.Presence.ContainsKey(nation) ? 0.5 : 1)).ThenBy(c => c.Id).FirstOrDefault();
            if (c is not null) Corp.Court(sim, nation, c.Id);
        }
        // State backing does not last for ever: governments review it, free-market ones more often. An unshielded firm can be bought.
        if (w.Champions.ContainsKey(nation) && s.Rng.Chance(p.AiChampionDropChance * (Has("globalist", "reformer") ? 2 : 1)))
            Corp.SetChampion(sim, nation, 0);
        // A national champion: the largest home corporation.
        else if (!w.Champions.ContainsKey(nation) && s.Rng.Chance(p.AiChampionChance * (Has("industrialist", "isolationist") ? 2 : 1)))
        {
            var c = w.Corporations.Where(c => c.Home == nation).OrderByDescending(c => c.Wealth).ThenBy(c => c.Id).FirstOrDefault();
            if (c is not null && Corp.ChampionProblem(sim, nation, c.Id) is null) Corp.SetChampion(sim, nation, c.Id);
        }
        // Contracts: hawks and nations at war buy from defense firms; kleptocrats reward friends.
        bool war = Military.MilitaryModel.AtWar(s, nation);
        if ((war || Has("hawk", "kleptocrat")) && s.Rng.Chance(p.AiContractChance * (war ? 2 : 1)) && Affords(Corp.ContractCost(p, s, nation)))
        {
            var c = present.Where(c => c.Id != captor || Has("kleptocrat"))
                .OrderByDescending(c => (cat.Sectors[c.Sector].Id == "defense" && !Has("kleptocrat") ? 1000 : 0) + Corp.Relation(p, c, nation)).ThenBy(c => c.Id).FirstOrDefault();
            if (c is not null && Corp.ContractProblem(sim, nation, c.Id) is null) Corp.Contract(sim, nation, c.Id);
        }
    }
}
