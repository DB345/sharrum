using Meridian.Sim.Military;
using Meridian.Sim.Politics;
using Meridian.Sim.Systems;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Diplomacy;

/// <summary>
/// Diplomacy AI for every nation except the player's, every ai_diplomacy.interval_months (staggered by id). In order:
/// reviews rivals, recognizes breakaway nations, tables Council resolutions, sends envoys, ends sour treaties and
/// signs one new treaty (alliance, guarantee, non-aggression, research, access), insults a rival now and then, and
/// leaves, joins, expels from or founds a bloc. Council votes are cast by interest when the Council meets (<see cref="Council.Vote"/>).
/// </summary>
public sealed class DiplomacyAiSystem : ISimSystem
{
    public string Name => "diplomacy_ai";

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var d = s.Clock.Date;
        int month = (d.Year - 1999) * 12 + d.Month;
        // Only diplomacy actions change the state during this turn, and each bumps the revision, which clears the cache.
        using var cache = DiplomacyModel.CacheOpinions(s);
        foreach (var n in s.Nations)
        {
            if (!n.Exists || s.IsHuman(n.Id) || n.Economy.Gdp <= 0) continue;
            if ((month + n.Id) % p.AiIntervalMonths != 0) continue;
            Decide(sim, n);
        }
    }

    public static void Decide(Simulation sim, NationState n)
    {
        Rivals(sim, n);
        Recognition(sim, n);
        Proposals(sim, n);
        Envoys(sim, n);
        Treaties(sim, n);
        Insult(sim, n);
        Blocs(sim, n);
    }

    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    private static bool Afford(DiplomacyParams p, NationState n, double cost) => n.Diplomacy.Influence >= cost + p.AiInfluenceReserve;

    private static void Rivals(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        // Drop rivals that no longer fit their kind (an ally, outgrown, fallen behind).
        foreach (var kind in DiplomacyModel.RivalKindIds)
        {
            int r = DiplomacyModel.RivalOf(s, n.Id, kind);
            if (r != 0 && !DiplomacyActions.StillFits(sim, n.Id, r, kind)) { DiplomacyActions.DropRival(sim, n.Id, r); n.Diplomacy.RivalsChangedDay = 0; }
        }
        // Empty slots are looked at yearly, full ones every rival_review_years.
        bool full = DiplomacyModel.RivalKindIds.All(k => DiplomacyModel.RivalOf(s, n.Id, k) != 0);
        bool review = Today(s) - n.Diplomacy.RivalsChangedDay >= (full ? p.AiRivalReviewYears : 1) * 365.25;
        if (!review) return;
        // One change per turn: fill an empty slot first, otherwise swap in a better fit.
        var best = DiplomacyActions.BestRivals(sim, n.Id);
        foreach (var (kind, id) in best.OrderBy(b => DiplomacyModel.RivalOf(s, n.Id, b.Kind) != 0))
        {
            if (DiplomacyModel.RivalOf(s, n.Id, kind) == id) continue;
            if (DiplomacyActions.RivalProblem(sim, n.Id, id, kind) is not null) continue;
            DiplomacyActions.SetRival(sim, n.Id, id, kind);
            return;
        }
        n.Diplomacy.RivalsChangedDay = Today(s); // nothing better: look again in a few years
    }

    private static void Recognition(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        foreach (var x in s.Nations)
        {
            if (!x.Exists || x.Diplomacy.Recognized || DiplomacyActions.RecognizeProblem(s, n.Id, x.Id) is not null) continue;
            int parent = x.Diplomacy.Parent;
            if (parent != 0 && DiplomacyActions.Valid(s, parent) && DiplomacyModel.Allied(s, n.Id, parent)) continue;
            bool old = Today(s) - x.Diplomacy.Born >= p.AiRecognizeYears * 365.25;
            bool dislikeParent = parent != 0 && DiplomacyActions.Valid(s, parent) && DiplomacyModel.Opinion(sim, n.Id, parent) < p.AiRecognizeParentOpinion;
            if (old || dislikeParent) DiplomacyActions.Recognize(sim, n.Id, x.Id);
        }
    }

    private static void Proposals(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var cat = DiplomacyCatalog.For(sim.Content);
        var pc = PoliticsCatalog.For(sim.Content);
        var c = s.Diplomacy.Council;
        if (c.Pending.Count >= 2 * p.CouncilMaxProposals || !n.Diplomacy.Recognized) return;
        int today = Today(s);
        bool Try(string kind, int target)
        {
            if (!Afford(p, n, cat.Resolutions[cat.Resolution(kind)].Cost)) return false;
            if (Council.ProposeProblem(sim, n.Id, kind, target) is not null) return false;
            Council.Propose(sim, n.Id, kind, target);
            return true;
        }
        // Condemn fresh coups and suspended democracies.
        if (DiplomacyModel.Democracy(pc, n))
            foreach (var e in s.Politics.Events.Where(e => (e.Kind is "coup" or "backslide") && today - e.Day <= 365).Select(e => e.Nation).Distinct().OrderBy(x => x))
                if (DiplomacyActions.Valid(s, e) && DiplomacyModel.Opinion(sim, n.Id, e) <= p.AiProposeCondemnOpinion && Try("condemn", e)) return;
        // Condemn fresh conquest and unprovoked attacks, once per offence window.
        foreach (var x in Military.Brakes.FreshAggressors(s, p.AiProposeAggressionDays))
            if (x != n.Id && DiplomacyActions.Valid(s, x) && !DiplomacyModel.Allied(s, n.Id, x)
                && !c.History.Any(r => r.Kind == "condemn" && r.Target == x && today - r.DecidedDay < p.AiProposeAggressionDays)
                && DiplomacyModel.Opinion(sim, n.Id, x) <= p.AiProposeCondemnOpinion && Try("condemn", x)) return;
        // Sanction repeat offenders.
        foreach (var x in c.History.Where(r => r.Kind == "condemn" && r.Status == "passed" && today - r.DecidedDay < p.AiProposeWindowYears * 365.25)
                     .GroupBy(r => r.Target).Where(g => g.Count() >= p.AiProposeSanctionCondemnations).Select(g => g.Key).OrderBy(x => x))
            if (x != n.Id && DiplomacyActions.Valid(s, x) && DiplomacyModel.Opinion(sim, n.Id, x) <= p.AiProposeCondemnOpinion && Try("sanction", x)) return;
        // Lift old sanctions on friends.
        foreach (var x in c.Sanctions.Where(x => today - x.Since >= p.AiProposeLiftYears * 365.25).Select(x => x.Target).Distinct().OrderBy(x => x))
            if (DiplomacyModel.Opinion(sim, n.Id, x) > 0 && Try("lift_sanctions", x)) return;
        // Recognize breakaways we like.
        foreach (var x in s.Nations.Where(x => x.Exists && !x.Diplomacy.Recognized))
            if (DiplomacyModel.Opinion(sim, n.Id, x.Id) > 0 && Try("recognize", x.Id)) return;
        // Bid for a permanent seat.
        double world = DiplomacyModel.WorldGdp(s);
        int year = s.Clock.Date.Year;
        if (world > 0 && n.Economy.Gdp / world >= p.AiSeatReformShare && !Council.IsPermanent(s, n.Id)
            && year - n.Diplomacy.LastSeatBidYear >= p.AiSeatReformYears && Try("add_seat", n.Id))
            n.Diplomacy.LastSeatBidYear = year;
    }

    private static void Envoys(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        foreach (var e in s.Diplomacy.Envoys.Where(e => e.From == n.Id).ToList())
            if (DiplomacyModel.Opinion(sim, e.To, n.Id) >= p.AiImproveTargetOpinion || TradeActions.AreRivals(s, n.Id, e.To))
                DiplomacyActions.StopEnvoy(s, n.Id, e.To);
        if (n.Diplomacy.InfluenceIncome - n.Diplomacy.InfluenceUpkeep <= p.ImproveCost) return;
        // No score can produce a legal order until a slot opens.
        if (s.Diplomacy.Envoys.Count(e => e.From == n.Id) >= p.Envoys) return;
        // Worth courting: nations sharing a rival, then top trade partners.
        var wanted = new List<(double Score, int Id)>();
        var partners = new Dictionary<int, Trade.TradePartner>();
        foreach (var x in n.Trade.Partners) partners.TryAdd(x.Nation, x);
        double total = n.Trade.ExportValue + n.Trade.ImportValue;
        string goal = Ideas.Ambitions.AiGoal(sim, n);
        var world = new Ideas.AmbitionWorld(sim);
        foreach (var o in s.Nations)
        {
            if (!o.Exists || o.Id == n.Id || TradeActions.AreRivals(s, n.Id, o.Id)) continue;
            int shared = 0;
            foreach (int rival in n.Rivals) if (o.Rivals.Contains(rival)) shared++;
            partners.TryGetValue(o.Id, out var tp);
            double trade = tp is null || total <= 0 ? 0 : (tp.Exports + tp.Imports) / total;
            double score = shared + p.AiEnvoyTradeWeight * trade + (Ideas.Ambitions.AiCourts(world, n, goal, o.Id) ? 1 : 0);
            if (score <= p.AiEnvoyMinScore) continue;
            if (DiplomacyModel.Opinion(sim, o.Id, n.Id) >= p.AiImproveTargetOpinion) continue;
            wanted.Add((score, o.Id));
        }
        foreach (var (_, id) in wanted.OrderByDescending(x => x.Score).ThenBy(x => x.Id))
        {
            if (DiplomacyActions.EnvoyProblem(sim, n.Id, id) is not null) continue;
            DiplomacyActions.StartEnvoy(s, n.Id, id);
            return;
        }
    }

    private static void Treaties(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        int me = n.Id;
        // End treaties with nations we have come to dislike.
        foreach (var t in DiplomacyModel.TreatiesOf(s, me))
        {
            if (t.Kind is not ("alliance" or "research" or "guarantee")) continue;
            if (t.Kind == "guarantee" && t.A != me) continue;
            int other = t.Other(me);
            if (DiplomacyModel.Opinion(sim, me, other) < p.AiCancelOpinion || TradeActions.AreRivals(s, me, other))
            {
                DiplomacyActions.Cancel(sim, t.Kind, me, other);
                return;
            }
        }
        double pm = DiplomacyModel.Power(p, n);
        var others = s.Nations.Where(o => o.Exists && o.Id != me && o.Economy.Gdp > 0 && o.Diplomacy.Recognized && !TradeActions.AreRivals(s, me, o.Id)).ToList();

        bool TryBest(string kind, IEnumerable<NationState> cands, Func<NationState, bool> wantPlayer)
        {
            if (!Afford(p, n, DiplomacyActions.Cost(p, kind))) return false;
            var scored = new List<(Utility Value, int Id)>();
            foreach (var o in cands)
            {
                if (DiplomacyActions.TreatyProblem(sim, kind, me, o.Id) is not null) continue;
                if (s.IsHuman(o.Id))
                {
                    if (wantPlayer(o) && !s.Diplomacy.Offers.Any(x => x.From == me && x.To == o.Id)) scored.Add((default, o.Id));
                    continue;
                }
                double score = DiplomacyModel.Acceptance(sim, kind, me, o.Id).Sum(l => l.Value);
                if (score > 0)
                {
                    double risk = Brakes.UnderSanctions(s, o.Id) ? p.AiEnvoyMinScore : 0;
                    scored.Add((new Utility(score, risk, sim.Ai.Weight(n, n.Politics.Bias.Agreements)), o.Id));
                }
            }
            if (scored.Count == 0) return false;
            var best = scored.OrderByDescending(x => x.Value.Score).ThenBy(x => x.Id).First();
            if (best.Value.Score < 0) return false;
            DiplomacyActions.Offer(sim, kind, me, best.Id);
            sim.Ai.Record(me, "Diplomacy", $"{kind} with {s.Nation(best.Id).Name}", "Treaty acceptance less sanctions exposure", best.Value);
            return true;
        }

        bool Near(NationState o) => DiplomacyModel.CapitalKm(sim, me, o.Id) <= p.AiAcceptDistanceKm;
        var memo = new Dictionary<int, double>();
        double Op(NationState o) => memo.TryGetValue(o.Id, out var v) ? v : memo[o.Id] = DiplomacyModel.Opinion(sim, me, o.Id);

        string goal = Ideas.Ambitions.AiGoal(sim, n);
        if (goal == "sea_route")
        {
            // Trade terms and passage with a neighbour on the coast.
            var region = new Ideas.AmbitionWorld(sim);
            var coast = others.Where(o => Ideas.Ambitions.AiCourts(region, n, goal, o.Id)).ToList();
            var market = TradeParams.For(sim.Content);
            foreach (var o in coast)
                if (!s.IsHuman(o.Id) && !TradeActions.HasAgreement(s.Market, me, o.Id) && TradeActions.AgreementCount(s.Market, me) < TradeActions.MaxAgreements(market, n.Economy)
                    && TradeActions.Accepts(sim, me, o.Id))
                {
                    TradeActions.Sign(s, me, o.Id);
                    Ideas.NationalDrive.Act(sim, me, x => x.DecisionTrade);
                    break;
                }
            if (TryBest("access", coast.Where(o => TradeActions.HasAgreement(s.Market, me, o.Id)), _ => true)) return;
        }
        if (goal == "allies" && DiplomacyModel.TreatyCount(s, "alliance", me) < Math.Min(p.AllianceLimit, p.AiAlliancesMax) && !MilitaryModel.AtWar(s, me)
            && TryBest("alliance", others.Where(o => Near(o) && !DiplomacyModel.Allied(s, me, o.Id) && !MilitaryModel.AtWar(s, o.Id) && Op(o) >= p.AiAllianceOpinion), _ => true)) return;

        if (DiplomacyModel.TreatyCount(s, "alliance", me) < Math.Min(p.AllianceLimit, p.AiAlliancesMax))
        {
            // Alliances answer a threat: a rival we share that is stronger than us.
            var threats = DiplomacyModel.MilitaryRivalsOf(s, n).Where(r => DiplomacyModel.Power(p, s.Nation(r)) > p.AiAllianceThreatRatio * pm).ToList();
            var c = threats.Count == 0 ? Enumerable.Empty<NationState>()
                : others.Where(o => !DiplomacyModel.Allied(s, me, o.Id) && threats.Any(r => DiplomacyModel.RivalKind(s, o.Id, r) == "military") && Op(o) >= p.AiAllianceOpinion / 2);
            if (TryBest("alliance", c, o => Op(o) >= p.AiAllianceOpinion / 2)) return;

            // A trusted regional partner can provide protection even when its own principal rival
            // is different. Do not recruit participants into an ongoing war or exceed the normal cap.
            if (!MilitaryModel.AtWar(s, me))
            {
                bool Trusted(NationState o) => Near(o) && !MilitaryModel.AtWar(s, o.Id)
                    && !DiplomacyModel.Allied(s, me, o.Id)
                    && DiplomacyModel.TreatyCount(s, "alliance", o.Id) < Math.Min(p.AllianceLimit, p.AiAlliancesMax)
                    && (TradeActions.HasAgreement(s.Market,me,o.Id) || DiplomacyModel.HasTreaty(s,"non_aggression",me,o.Id)
                        || DiplomacyModel.HasTreaty(s,"guarantee",me,o.Id) || DiplomacyModel.HasTreaty(s,"guarantee",o.Id,me))
                    && Op(o) >= p.AiAllianceOpinion && DiplomacyModel.Opinion(sim,o.Id,me) >= p.AiAllianceOpinion
                    && (threats.Count>0 || DiplomacyModel.MilitaryRivalsOf(s,o).Any(r=>
                        DiplomacyModel.Power(p,s.Nation(r)) > p.AiAllianceThreatRatio * DiplomacyModel.Power(p,o)));
                if (TryBest("alliance", others.Where(Trusted), _ => true)) return;
            }
        }
        if (DiplomacyModel.TreatyCount(s, "guarantee", me, asA: true) < p.AiGuaranteesMax)
        {
            var c = others.Where(o => Near(o) && pm >= p.AiGuaranteePowerRatio * DiplomacyModel.Power(p, o) && Op(o) >= p.AiGuaranteeOpinion
                && DiplomacyModel.MilitaryRivalsOf(s, o).Any(r => DiplomacyModel.Power(p, s.Nation(r)) > p.AiGuaranteeThreatRatio * DiplomacyModel.Power(p, o)));
            if (TryBest("guarantee", c, o => true)) return;
        }
        if (DiplomacyModel.TreatyCount(s, "non_aggression", me) < p.AiNonAggressionMax)
        {
            var c = others.Where(o => Near(o) && DiplomacyModel.Power(p, o) >= p.AiNapThreatRatio * pm && !DiplomacyModel.Allied(s, me, o.Id) && Op(o) < p.AiAllianceOpinion);
            if (TryBest("non_aggression", c, o => true)) return;
        }
        if (DiplomacyModel.TreatyCount(s, "research", me) < p.ResearchMaxAgreements)
        {
            int k = n.Tech.KnownCount;
            var c = others.Where(o => Math.Abs(o.Tech.KnownCount - k) <= p.AiResearchTechSimilarity * Math.Max(1, k) && Op(o) >= p.AiResearchOpinion);
            if (TryBest("research", c, o => Op(o) >= p.AiResearchOpinion)) return;
        }
        double world = DiplomacyModel.WorldGdp(s);
        int militaryRival = DiplomacyModel.RivalOf(s, me, "military");
        if (militaryRival != 0 && world > 0 && n.Economy.Gdp / world >= p.AiAccessMinShare && DiplomacyModel.TreatyCount(s, "access", me, asA: true) < p.AiAccessMax)
        {
            var c = others.Where(o => DiplomacyModel.CapitalKm(sim, o.Id, militaryRival) <= p.AiAcceptDistanceKm
                && Op(o) >= p.AiAccessOpinion);
            TryBest("access", c, o => Op(o) >= p.AiAccessOpinion);
        }
    }

    private static void Insult(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var pc = PoliticsCatalog.For(sim.Content);
        if (n.Rivals.Count == 0) return;
        bool hawk = n.Politics.Leader.Traits.Any(t => pc.Traits[t].Id == "hawk");
        if (!s.Rng.Chance(p.AiInsultChance * (hawk ? p.AiInsultHawkFactor : 1))) return;
        int target = n.Rivals[s.Rng.NextInt(0, n.Rivals.Count)];
        if (DiplomacyActions.InsultProblem(sim, n.Id, target) is null) DiplomacyActions.Insult(sim, n.Id, target);
    }

    private static double AverageOpinion(Simulation sim, int me, IEnumerable<int> others)
    {
        var l = others.Where(o => o != me).ToList();
        return l.Count == 0 ? 0 : l.Average(o => DiplomacyModel.Opinion(sim, me, o));
    }

    private static void Blocs(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        int me = n.Id;
        var mine = DiplomacyModel.BlocsOf(s, me).ToList();
        foreach (var b in mine)
            if (AverageOpinion(sim, me, b.Members) < p.AiLeaveOpinion)
            {
                DiplomacyActions.Leave(sim, b, me);
                return;
            }
        foreach (var b in mine.Where(b => b.Leader == me))
            foreach (var m in b.Members.Where(m => m != me && !s.IsHuman(m)).ToList())
                if (AverageOpinion(sim, me, new[] { m }) < p.AiExpelOpinion && DiplomacyActions.ExpelVote(sim, b, m, me))
                {
                    DiplomacyActions.Leave(sim, b, m, expelled: true);
                    return;
                }
        foreach (var b in s.Diplomacy.Blocs.Where(b => b.Exists).OrderBy(b => b.Kind == "economic" ? 0 : b.Kind == "alliance" ? 1 : 2).ThenBy(b => b.Id))
        {
            if (!Afford(p, n, p.CostJoinBloc) || DiplomacyActions.JoinProblem(sim, b, me) is not null) continue;
            if (AverageOpinion(sim, me, b.Members) < p.AiJoinOpinion) continue;
            if (!DiplomacyActions.JoinPasses(b, DiplomacyActions.JoinVotes(sim, b, me))) continue;
            DiplomacyActions.Apply(sim, b, me);
            return;
        }
        // Leaders invite the player when they like it.
        foreach (int player in s.PlayerNation == 0 ? s.HumanNations : new[] { s.PlayerNation })
            if (s.Nation(player).Exists)
                foreach (var b in mine.Where(b => b.Leader == me))
                    if (DiplomacyActions.JoinProblem(sim, b, player, invited: true) is null && DiplomacyActions.InArea(sim, b, player)
                        && DiplomacyModel.Opinion(sim, me, player) >= p.AiJoinOpinion + p.AiAllianceOpinion / 2
                        && !s.Diplomacy.Offers.Any(o => o.Kind == "bloc_invite" && o.To == player && o.Bloc == b.Id))
                    {
                        s.Diplomacy.Offers.Add(new DiplomaticOffer { Id = s.Diplomacy.NextId++, Kind = "bloc_invite", From = me, To = player, Bloc = b.Id, Expires = Today(s) + p.OfferDays });
                        DiplomacyModel.Touch(s);
                        return;
                    }
        // Now and then, found an economic union with a friendly neighbour outside any.
        if (!mine.Any(b => b.Kind == "economic") && Afford(p, n, p.CostFoundBloc) && s.Rng.Chance(p.AiFoundChance))
        {
            var (continent, _) = DiplomacyActions.CountryOf(sim, me);
            var friends = s.Nations.Where(o => o.Exists && o.Id != me && !s.IsHuman(o.Id) && o.Diplomacy.Recognized
                    && DiplomacyActions.CountryOf(sim, o.Id).Continent == continent
                    && !DiplomacyModel.BlocsOf(s, o.Id).Any(b => b.Kind == "economic")
                    && DiplomacyModel.Opinion(sim, me, o.Id) >= p.AiJoinOpinion)
                .OrderByDescending(o => DiplomacyModel.Opinion(sim, me, o.Id)).ThenBy(o => o.Id).ToList();
            if (friends.Count + 1 < p.AiFoundMinMembers) return;
            var partner = friends.FirstOrDefault(o => DiplomacyActions.FoundProblem(sim, me, o.Id, "economic") is null && DiplomacyActions.AcceptsFounding(sim, me, o.Id, "economic"));
            if (partner is null) return;
            DiplomacyActions.Found(sim, me, partner.Id, "economic");
        }
    }
}
