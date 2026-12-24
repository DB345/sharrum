using Meridian.Sim.Core;
using Meridian.Sim.Economy;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.Politics;

/// <summary>
/// Monthly, for every nation in id order: AI bias and economy effects, approval and legitimacy, factions (influence,
/// satisfaction, demands), the leader's agenda, five-year plans, elections, coups, revolutions, collapse and the end of
/// transitional rule; then separatism in every province and, where it boils over, independence.
/// Yearly: leaders age and die, and people migrate.
/// </summary>
public sealed class PoliticsSystem : ISimSystem
{
    public string Name => "politics";

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var ep = EconomyParams.For(sim.Content);
        var coal = EnergyCatalogLookup.For(sim.Content);
        int today = PoliticsActions.Today(s);
        var avgSep = SeparatismByNation(s);
        // Nations can be added during the loop (independence): iterate the ones that existed at the start.
        int count = s.Nations.Count;
        for (int i = 0; i < count; i++)
        {
            var n = s.Nations[i];
            if (!n.Exists || n.Economy.Gdp <= 0) continue;
            FormNationCommand.ConsiderAi(sim, n.Id);
            var np = n.Politics;
            np.MonthsSinceChange++;
            if (np.CoupCooldown > 0) np.CoupCooldown--;
            if (np.RegimeGrace > 0) np.RegimeGrace--;
            np.Offsets.RemoveAll(o => o.UntilDay < today);
            ApplyEffects(sim, n);

            np.Approval += (PoliticsModel.Clamp100(PoliticsModel.Sum(PoliticsModel.ApprovalTarget(cat, p, ep, n))) - np.Approval) * p.ApprovalAdjust;
            np.Legitimacy += (PoliticsModel.Clamp100(PoliticsModel.Sum(PoliticsModel.LegitimacyTarget(cat, p, n))) - np.Legitimacy) * p.LegitimacyAdjust;
            np.Approval = PoliticsModel.Clamp100(np.Approval);
            np.Legitimacy = PoliticsModel.Clamp100(np.Legitimacy);

            Factions(sim, cat, p, ep, coal, n, today, avgSep[n.Id]);
            Agenda(sim, cat, p, n, today);
            if (cat.Governments[np.Government].Plans) Plans(sim, cat, p, n, today);
            if (np.NextElectionDay > 0 && today >= np.NextElectionDay) Election(sim, cat, p, n, today);
            Upheaval(sim, cat, p, n, today);
        }
        Separatism(sim, cat, p);
        s.EconomyRevision++;
    }

    public void OnYear(Simulation sim)
    {
        var s = sim.State;
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        int year = s.Clock.Date.Year;
        foreach (var n in s.Nations.ToList())
        {
            if (!n.Exists) continue;
            var np = n.Politics;
            int age = year - np.Leader.BirthYear;
            if (s.Rng.Chance(PoliticsModel.DeathChance(p, age)))
            {
                string old = np.Leader.Name;
                var g = cat.Governments[np.Government];
                if (!g.Elections) n.Economy.Stability = Math.Clamp(n.Economy.Stability + p.AutocratSuccessionStability, -3, 3);
                PoliticsActions.NewLeader(sim, n, np.Leader.Faction, s.Rng);
                PoliticsActions.Log(sim, n.Id, "death", $"{n.Name}: {old} has died aged {age}; {np.Leader.Name} takes over.");
            }
        }
        Migration.Run(sim);
    }

    /// <summary>Pushes the government, economic model, leader and accepted demands onto the economy and the AI.</summary>
    public static void ApplyEffects(Simulation sim, NationState n)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var np = n.Politics;
        var e = n.Economy;
        var g = cat.Governments[np.Government];
        var g0 = cat.Governments[np.StartGovernment];
        var m = cat.EconomicModels[np.EconomicModel];
        var m0 = cat.EconomicModels[np.StartEconomy];
        double planBonus(GovernmentDef gd) => gd.Plans ? 1 + p.PlanDriftBonus : 1;
        e.PoliticsDrift = g.Drift / g0.Drift * (m.Drift / m0.Drift) * PoliticsModel.TraitProduct(cat, np, t => t.Drift) * planBonus(g) / planBonus(g0);
        e.PoliticsOutput = g.Output / g0.Output;
        e.PoliticsResearch = g.Research / g0.Research * (m.Research / m0.Research) * PoliticsModel.TraitProduct(cat, np, t => t.ResearchPoints);
        e.PoliticsTaxEfficiency = m.TaxEfficiency - m0.TaxEfficiency;
        e.PoliticsRoyalty = m.Royalty / m0.Royalty;
        e.Corruption = PoliticsModel.TraitSum(cat, np, t => t.Leak);

        e.GovernmentStability = g.Stability - g0.Stability;
        e.LegitimacyStability = Math.Clamp(p.StabilityLegitimacyWeight * (np.Legitimacy - g.LegitimacyTarget) / 50 + p.StabilityApprovalWeight * (np.Approval - 50) / 50, -1, 1);
        double unhappy = 0;
        foreach (var f in np.Factions)
            unhappy += f.Influence / 100 * Math.Max(0, (p.CouncilSatisfaction - f.Satisfaction) / p.CouncilSatisfaction);
        e.FactionStability = -p.FactionUnhappyStability * unhappy;

        var b = np.Bias;
        b.Military = PoliticsModel.TraitProduct(cat, np, t => t.Military);
        b.Research = PoliticsModel.TraitProduct(cat, np, t => t.Research);
        b.Social = PoliticsModel.TraitProduct(cat, np, t => t.Social);
        b.Subsidy = PoliticsModel.TraitProduct(cat, np, t => t.Subsidy);
        b.Agreements = PoliticsModel.TraitProduct(cat, np, t => t.Agreements);
        b.Green = PoliticsModel.TraitProduct(cat, np, t => t.Green) * Math.Max(0.2, 1 + np.Lobby.GetValueOrDefault("green"));
        // Faction demands, plus corporate lobbying.
        double Off(string k) => np.Offsets.Where(o => o.Kind == k).Sum(o => o.Amount) + np.Lobby.GetValueOrDefault(k);
        b.MilitaryOffset = Off("military");
        b.ResearchOffset = Off("research");
        b.SocialOffset = Off("social");
        b.DevelopmentOffset = Off("development");
        b.TaxOffset = Off("tax");
        b.SubsidyOffset = Off("subsidy");
    }

    private static double[] SeparatismByNation(GameState s)
    {
        var sum = new double[s.Nations.Count + 1];
        var pop = new double[s.Nations.Count + 1];
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner == 0) continue;
            sum[pr.Owner] += pr.Separatism * pr.Population;
            pop[pr.Owner] += pr.Population;
        }
        for (int i = 0; i < sum.Length; i++) sum[i] = pop[i] > 0 ? sum[i] / pop[i] : 0;
        return sum;
    }

    private static void Factions(Simulation sim, PoliticsCatalog cat, PoliticsParams p, EconomyParams ep, EnergyCatalogLookup coal, NationState n, int today, double avgSep)
    {
        var np = n.Politics;
        var s = sim.State;
        if (np.Factions.Count == 0) return;
        double avgId = PoliticsActions.AverageIdentity(s, n.Id);
        var raw = np.Factions.Select(f => PoliticsModel.RawInfluence(cat, p, n, f, avgId)).ToArray();
        double total = raw.Sum();
        for (int i = 0; i < np.Factions.Count; i++)
        {
            var f = np.Factions[i];
            f.Influence += (100 * raw[i] / total - f.Influence) * p.FactionInfluenceAdjust;
            f.Mood *= 0.95;
            double target = PoliticsModel.Clamp100(PoliticsModel.Sum(PoliticsModel.SatisfactionTarget(cat, ep, s, n, f, avgSep)));
            f.Satisfaction = PoliticsModel.Clamp100(f.Satisfaction + (target - f.Satisfaction) * p.FactionAdjust);

            var def = cat.Factions[f.Faction];
            if (f.Demand >= 0)
            {
                var d = cat.Demands[f.Demand];
                double now = PoliticsModel.DemandMeasure(coal, n, d);
                if (PoliticsModel.DemandMet(d, f.DemandBaseline, now))
                {
                    f.Mood = Math.Clamp(f.Mood + p.DemandMet, -30, 30);
                    f.Demand = -1;
                    f.NextDemandDay = today + (int)(s.Rng.NextDouble(p.DemandGapMonths[0], p.DemandGapMonths[1]) * PoliticsModel.DaysPerMonth);
                }
                else if (today > f.DemandDeadline)
                {
                    f.Mood = Math.Clamp(f.Mood + p.DemandFailed, -30, 30);
                    f.Demand = -1;
                    f.NextDemandDay = today + (int)(s.Rng.NextDouble(p.DemandGapMonths[0], p.DemandGapMonths[1]) * PoliticsModel.DaysPerMonth);
                }
            }
            else if (today >= f.NextDemandDay && def.Demands.Length > 0)
            {
                var options = def.Demands.Where(d => Sensible(cat.Demands[d], n, coal, ep)).ToList();
                if (options.Count == 0) { f.NextDemandDay = today + 365; continue; }
                var dd = cat.Demands[s.Rng.Pick(options)];
                f.Demand = dd.Index;
                f.DemandBaseline = PoliticsModel.DemandMeasure(coal, n, dd);
                f.DemandDeadline = today + dd.Months * PoliticsModel.DaysPerMonth;
            }
        }
    }

    /// <summary>Whether a demand is possible now (not already at its limit).</summary>
    public static bool Sensible(DemandDef d, NationState n, EnergyCatalogLookup coal, EconomyParams ep)
    {
        var e = n.Economy;
        var np = n.Politics;
        return d.Kind switch
        {
            "military" => e.Military + d.Amount <= ep.SliderMax,
            "tax" => e.TaxRate + d.Amount >= ep.TaxMin,
            "social" => e.Social + d.Amount <= ep.SliderMax,
            "research" => e.Research + d.Amount >= 0 && e.Research + d.Amount <= ep.SliderMax,
            "development" => e.Development + d.Amount <= ep.SliderMax,
            "subsidy" => n.Energy.Subsidy + d.Amount <= 0.6,
            "ban_coal" => !np.CoalBan && coal.Coal >= 0 && n.Energy.Capacity.Length > coal.Coal && n.Energy.Capacity[coal.Coal] > 0
                          && n.Energy.Policy.Length > coal.Coal && n.Energy.Policy[coal.Coal] > 0,
            "immigration" => np.ImmigrationPolicy + (int)d.Amount is >= 0 and <= 2,
            "media" => np.MediaControl + (int)d.Amount is >= 0 and <= 2,
            _ => false,
        };
    }

    private static void Agenda(Simulation sim, PoliticsCatalog cat, PoliticsParams p, NationState n, int today)
    {
        var np = n.Politics;
        var e = n.Economy;
        for (int i = np.Agenda.Count - 1; i >= 0; i--)
        {
            var a = np.Agenda[i];
            var g = cat.Goals[a.Goal];
            double now = PoliticsModel.Measure(sim, n, g.Kind, g.Faction);
            if (PoliticsModel.Met(g.Kind, g.Amount, a.Baseline, now))
            {
                np.Legitimacy = PoliticsModel.Clamp100(np.Legitimacy + p.AgendaRewardLegitimacy);
                np.Approval = PoliticsModel.Clamp100(np.Approval + p.AgendaRewardApproval);
                e.Stability = Math.Clamp(e.Stability + p.AgendaRewardStability, -3, 3);
                np.Agenda.RemoveAt(i);
            }
            else if (today > a.DeadlineDay)
            {
                np.Legitimacy = PoliticsModel.Clamp100(np.Legitimacy + p.AgendaFailLegitimacy);
                np.Approval = PoliticsModel.Clamp100(np.Approval + p.AgendaFailApproval);
                np.Agenda.RemoveAt(i);
            }
        }
        // A leader without goals sets new ones a year after the last were settled.
        if (np.Agenda.Count == 0 && (today - np.Leader.StartDay) % 365 < PoliticsModel.DaysPerMonth && today - np.Leader.StartDay > 300)
            PoliticsActions.SetAgenda(sim, n);
    }

    private static void Plans(Simulation sim, PoliticsCatalog cat, PoliticsParams p, NationState n, int today)
    {
        var np = n.Politics;
        if (np.PlanEndDay > 0 && today < np.PlanEndDay) return;
        foreach (var item in np.Plan)
        {
            var t = cat.PlanTargets[item.Target];
            bool met = PoliticsModel.Met(t.Kind, t.Amount, item.Baseline, PoliticsModel.Measure(sim, n, t.Kind));
            if (met) { np.PlansMet++; np.Legitimacy = PoliticsModel.Clamp100(np.Legitimacy + p.PlanSuccessLegitimacy); n.Economy.Stability = Math.Clamp(n.Economy.Stability + p.PlanSuccessStability, -3, 3); }
            else { np.PlansFailed++; np.Legitimacy = PoliticsModel.Clamp100(np.Legitimacy + p.PlanFailureLegitimacy); n.Economy.Stability = Math.Clamp(n.Economy.Stability + p.PlanFailureStability, -3, 3); }
        }
        var choice = PoliticsAiSystem.ChoosePlan(sim, n);
        StartPlan(sim, n, choice);
    }

    /// <summary>Starts a five-year plan with the given targets (PlanTargetDef indices).</summary>
    public static void StartPlan(Simulation sim, NationState n, IEnumerable<int> targets)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var np = n.Politics;
        np.Plan = targets.Distinct().OrderBy(x => x).Select(t => new PlanItem { Target = t, Baseline = PoliticsModel.Measure(sim, n, cat.PlanTargets[t].Kind) }).ToList();
        np.PlanEndDay = PoliticsActions.Today(sim.State) + p.PlanYears * 365;
    }

    /// <summary>Votes by faction party; the incumbent is judged on approval. Re-elects or replaces the leader.</summary>
    public static void Election(Simulation sim, PoliticsCatalog cat, PoliticsParams p, NationState n, int today)
    {
        var s = sim.State;
        var np = n.Politics;
        var g = cat.Governments[np.Government];
        if (today - np.NextElectionDay > 45) s.Politics.LateElections++;
        if (np.Factions.Count == 0) { PoliticsActions.ScheduleElection(sim, n, s.Rng); return; }
        var w = new double[np.Factions.Count];
        var cp = Corporations.CorporationParams.For(sim.Content);
        double incumbent = Math.Pow(Math.Max(1, np.Approval) / 50, p.ElectionIncumbentExponent);
        for (int i = 0; i < w.Length; i++)
        {
            var f = np.Factions[i];
            double z = Gaussian(s.Rng);
            w[i] = f.Influence * (0.4 + f.Satisfaction / 100) * Math.Exp(p.ElectionNoiseSd * z);
            // Corporate campaign money.
            w[i] *= 1 + cp.FundingWeight * Math.Min(cp.FundingCap, f.Funding);
            if (i == np.Ruling) w[i] *= incumbent;
            else if (i == np.Partner) w[i] *= Math.Sqrt(incumbent);
        }
        foreach (var f in np.Factions) f.Funding = 0;
        double total = w.Sum();
        int win = 0, second = -1;
        for (int i = 0; i < w.Length; i++)
        {
            np.Factions[i].VoteShare = w[i] / total;
            if (w[i] > w[win]) win = i;
        }
        for (int i = 0; i < w.Length; i++) if (i != win && (second < 0 || w[i] > w[second])) second = i;
        bool coalition = w[win] / total < p.ElectionCoalitionShare && second >= 0;
        var winner = np.Factions[win];
        string party = winner.Party;
        string result;
        if (win == np.Ruling && np.Leader.Terms < Math.Max(1, g.TermLimit))
        {
            np.Leader.Terms++;
            result = $"{np.Leader.Name} ({party}) re-elected with {winner.VoteShare:P0}";
        }
        else
        {
            string old = np.Leader.Name;
            PoliticsActions.NewLeader(sim, n, winner.Faction, s.Rng);
            result = win == np.Ruling
                ? $"power stays with the {party} ({winner.VoteShare:P0}); {np.Leader.Name} succeeds {old}"
                : $"the {party} win with {winner.VoteShare:P0}; {np.Leader.Name} replaces {old}";
        }
        np.Ruling = win;
        np.Partner = coalition ? second : -1;
        if (coalition) result += $", in coalition with the {np.Factions[second].Party}";
        result = char.ToUpperInvariant(result[0]) + result[1..];
        np.LastElectionDay = today;
        np.Elections++;
        s.Politics.Elections++;
        PoliticsActions.ScheduleElection(sim, n, s.Rng);
        PoliticsActions.SetAgenda(sim, n);
        PoliticsActions.Log(sim, n.Id, "election", $"{n.Name}: {result}.");
    }

    /// <summary>Coups, revolutions, collapse and the end of transitional rule.</summary>
    private static void Upheaval(Simulation sim, PoliticsCatalog cat, PoliticsParams p, NationState n, int today)
    {
        var s = sim.State;
        var np = n.Politics;
        var e = n.Economy;
        var g = cat.Governments[np.Government];
        int autocracy = cat.Government("autocracy"), transitional = cat.Government("transitional"), democracy = cat.Government("democracy");

        if (g.Id == "transitional" && np.TransitionEndDay > 0 && today >= np.TransitionEndDay)
        {
            bool demo = s.Rng.Chance(0.3 + 0.6 * e.Modernization);
            int gov = demo ? democracy : autocracy;
            int lf = LeaderFactionFor(cat, np, demo ? "business" : "military");
            PoliticsActions.ChangeGovernment(sim, n, gov, lf, "settled", $"{n.Name}: the transitional administration hands over to a new {cat.Governments[gov].Name.ToLowerInvariant()}.", s.Rng);
            return;
        }

        var (coup, _) = PoliticsModel.CoupRisk(cat, p, n);
        if (s.Rng.Chance(coup))
        {
            int lf = LeaderFactionFor(cat, np, "military", "security");
            string old = np.Leader.Name;
            PoliticsActions.ChangeGovernment(sim, n, autocracy, lf, "coup", $"{n.Name}: the army overthrows {old}.", s.Rng);
            np.Legitimacy = p.CoupLegitimacy;
            np.CoupCooldown = p.CoupCooldownMonths;
            e.Stability = Math.Clamp(e.Stability + p.CoupStabilityHit, -3, 3);
            s.Politics.Coups++;
            return;
        }

        if (!s.IsHuman(n.Id) && s.Rng.Chance(PoliticsModel.BackslideRisk(cat, p, n))) // the player is the leader: never forced
        {
            int lf = LeaderFactionFor(cat, np, "nationalist", "security", "military");
            string old = np.Leader.Name;
            PoliticsActions.ChangeGovernment(sim, n, autocracy, lf, "backslide", $"{n.Name}: {old} suspends the constitution and rules by decree.", s.Rng);
            np.Leader.Name = old; // the same strongman stays
            np.Legitimacy = p.CoupLegitimacy + 10;
            s.Politics.Backslides++;
            return;
        }

        // A people that has just changed its government does not rise again at once: anger only builds after a new regime's grace.
        if (np.RegimeGrace > 0) return;

        np.RevolutionMonths = PoliticsModel.Revolutionary(p, n) ? np.RevolutionMonths + 1 : Math.Max(0, np.RevolutionMonths - 1);
        if (np.RevolutionMonths >= p.RevolutionMonths && s.Rng.Chance(p.RevolutionMonthlyRisk * g.RevolutionRisk))
        {
            var rebels = np.Factions.Where(f => !cat.Factions[f.Faction].Elite)
                .OrderByDescending(f => f.Influence * (1 - f.Satisfaction / 100)).ThenBy(f => f.Faction).FirstOrDefault();
            int gov = rebels is null ? democracy : cat.Factions[rebels.Faction].Revolution;
            if (gov == np.Government) gov = gov == democracy ? transitional : democracy;
            string old = np.Leader.Name;
            PoliticsActions.ChangeGovernment(sim, n, gov, rebels?.Faction ?? -1, "revolution",
                $"{n.Name}: revolution! {old} falls and a {cat.Governments[gov].Name.ToLowerInvariant()} is proclaimed.", s.Rng);
            np.Legitimacy = p.RevolutionLegitimacy;
            e.Stability = Math.Clamp(e.Stability + p.RevolutionStabilityHit, -3, 3);
            s.Politics.Revolutions++;
            return;
        }

        np.CollapseMonths = e.Stability <= p.CollapseStability ? np.CollapseMonths + 1 : 0;
        if (np.CollapseMonths >= p.CollapseMonths && g.Id != "transitional")
        {
            PoliticsActions.ChangeGovernment(sim, n, transitional, -1, "collapse", $"{n.Name}: the government collapses; a transitional administration takes over.", s.Rng);
            np.Legitimacy = 25;
            s.Politics.Collapses++;
        }
    }

    /// <summary>The first present faction with one of the given drivers (or the most influential), as a FactionDef index.</summary>
    public static int LeaderFactionFor(PoliticsCatalog cat, NationPolitics np, params string[] drivers)
    {
        foreach (var d in drivers)
        {
            var f = np.Factions.FirstOrDefault(x => cat.Factions[x.Faction].Driver == d);
            if (f is not null) return f.Faction;
        }
        return np.Factions.OrderByDescending(f => f.Influence).ThenBy(f => f.Faction).FirstOrDefault()?.Faction ?? -1;
    }

    /// <summary>Separatism moves toward a target set by identity, government, stability, legitimacy and wealth; long rebellions win independence.</summary>
    private static void Separatism(Simulation sim, PoliticsCatalog cat, PoliticsParams p)
    {
        var s = sim.State;
        int n0 = s.Nations.Count;
        var unrestPop = new double[n0 + 1];
        var pop = new double[n0 + 1];
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner == 0) continue;
            var n = s.Nation(pr.Owner);
            var np = n.Politics;
            var g = cat.Governments[np.Government];
            double target = 0;
            if (pr.Id != n.Capital)
            {
                double id = Math.Max(0, pr.Identity - p.SepIdentityMin);
                double k = 1 + p.SepStabilityWeight * Math.Max(0, -n.Economy.Stability) + p.SepLegitimacyWeight * Math.Max(0, 60 - np.Legitimacy);
                if (g.Id == "transitional") k += p.SepTransitionalExtra;
                if (pr.Cores.Any(c => c != pr.Owner && !s.Nation(c).Exists)) k *= 1 + p.SepCoreBonus; // a nation that was, and could be again
                double dev = Math.Max(0.2, 1 - 2 * p.SepDevelopmentWeight * n.Economy.Modernization); // prosperity calms separatists
                target = Math.Clamp(100 * id * id * g.Separatism * k * dev, 0, 100); // squared: only the most distinct regions boil over
            }
            if (pr.Separatism < target) pr.Separatism = Math.Min(target, pr.Separatism + p.SepGrowth);
            else pr.Separatism = Math.Max(target, pr.Separatism - p.SepDecay);
            pr.RebellionMonths = pr.Separatism >= p.SepRebellionThreshold ? pr.RebellionMonths + 1 : 0;
            pop[pr.Owner] += pr.Population;
            if (pr.Separatism >= p.SepUnrestThreshold) unrestPop[pr.Owner] += pr.Population;
        }
        for (int i = 1; i <= n0; i++)
            s.Nation(i).Economy.UnrestStability = pop[i] > 0 ? -1.0 * unrestPop[i] / pop[i] : 0;

        // Independence: a region whose provinces have rebelled long enough breaks away (one per nation per month).
        int year = s.Clock.Date.Year;
        var map = sim.Map;
        for (int i = 1; i <= n0; i++)
        {
            var n = s.Nation(i);
            if (!n.Exists || year - n.Politics.LastIndependenceYear < p.SepIndependenceCooldownYears) continue;
            var groups = new SortedDictionary<int, List<int>>();
            foreach (var pr in s.Provinces)
            {
                if (pr.Owner != i || pr.RebellionMonths < p.SepRebellionMonths || pr.Id == n.Capital) continue;
                int region = map.RegionOf(map.Province(pr.Id)).Id;
                if (!groups.TryGetValue(region, out var l)) groups[region] = l = new List<int>();
                l.Add(pr.Id);
            }
            foreach (var (_, ids) in groups)
            {
                if (ids.Count < p.SepRebellionMinProvinces) continue;
                double share = ids.Sum(id => s.Province(id).Population) / Math.Max(1, pop[i]);
                if (share > p.SepRebellionMaxShare) continue;
                if (!s.Rng.Chance(p.SepRebellionMonthlyChance)) continue;
                NationFactory.Secede(sim, n, ids, s.Rng);
                break;
            }
        }
        if (s.Military.Births.Count > 0) Military.WarAims.Proclaim(sim);
    }

    public static double Gaussian(Rng rng)
    {
        double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }
}
