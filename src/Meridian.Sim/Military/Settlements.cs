using Meridian.Sim.Commands;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Finance;
using Meridian.Sim.Politics;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Military;

/// <summary>A lasting result of a war that <see cref="From"/> (the loser) owes <see cref="To"/>: puppet, demilitarize, concession or trade_access.</summary>
public sealed class SettlementState
{
    public string Kind { get; set; } = "";
    public int From { get; set; }
    public int To { get; set; }
    public int UntilDay { get; set; }
    /// <summary>The demilitarized provinces.</summary>
    public List<int> Provinces { get; set; } = new();
}

/// <summary>A region a peace has freed, waiting to be proclaimed a nation.</summary>
public sealed class BirthState
{
    public int Parent { get; set; }
    public int Liberator { get; set; }
    public List<int> Provinces { get; set; } = new();
}

/// <summary>Tunables for war causes and lasting peace terms (defines.json: war_aims).</summary>
public sealed class WarAimParams
{
    private static readonly WeakCache<ContentDatabase, WarAimParams> Cache = new();
    public static WarAimParams For(ContentDatabase content) => Cache.Get(content, c => new WarAimParams(c.Defines));

    public readonly double HumanitarianRefugees, HumanitarianStability, HumanitarianLegitimacy, ResourceShortage, ResourceSurplus, IndependenceSeparatism, IndependenceOpinion;
    public readonly double CostPuppet, CostDemilitarize, CostConcession, CostTradeAccess, CostIndependence;
    public readonly double PuppetPower, PuppetTribute, PuppetFreePower, PuppetOpinion, ConcessionShare, ConcessionRoyalty, ConcessionMinSales, BreakOpinion, BreakDecay, BreakLegitimacy;
    public readonly double AnnexGdp, AnnexSeparatism, AnnexOpinion, AnnexDecay, VictoryApproval, DefeatApproval, MoodFade;
    public readonly int IndependenceMinProvinces, IndependenceMaxProvinces, DemilitarizeProvinces, PuppetYears, DemilitarizeYears, ConcessionYears, TradeAccessYears, AnnexProvinces, CeasefireOfferDays;

    private WarAimParams(Defines d)
    {
        double D(string k) => d.GetDouble("war_aims." + k);
        int I(string k) => d.GetInt("war_aims." + k);
        HumanitarianRefugees = D("humanitarian_refugees"); HumanitarianStability = D("humanitarian_stability"); HumanitarianLegitimacy = D("humanitarian_legitimacy");
        ResourceShortage = D("resource_shortage"); ResourceSurplus = D("resource_surplus");
        IndependenceSeparatism = D("independence_separatism"); IndependenceOpinion = D("independence_opinion");
        CostPuppet = D("cost_puppet"); CostDemilitarize = D("cost_demilitarize"); CostConcession = D("cost_concession"); CostTradeAccess = D("cost_trade_access"); CostIndependence = D("cost_independence");
        PuppetPower = D("puppet_power"); PuppetTribute = D("puppet_tribute"); PuppetFreePower = D("puppet_free_power"); PuppetOpinion = D("puppet_opinion");
        ConcessionShare = D("concession_share"); ConcessionRoyalty = D("concession_royalty"); ConcessionMinSales = D("concession_min_sales");
        BreakOpinion = D("break_opinion"); BreakDecay = D("break_decay"); BreakLegitimacy = D("break_legitimacy");
        AnnexGdp = D("annex_gdp"); AnnexSeparatism = D("annex_separatism"); AnnexOpinion = D("annex_opinion"); AnnexDecay = D("annex_decay");
        VictoryApproval = D("victory_approval"); DefeatApproval = D("defeat_approval"); MoodFade = D("mood_fade");
        IndependenceMinProvinces = I("independence_min_provinces"); IndependenceMaxProvinces = I("independence_max_provinces"); DemilitarizeProvinces = I("demilitarize_provinces");
        PuppetYears = I("puppet_years"); DemilitarizeYears = I("demilitarize_years"); ConcessionYears = I("concession_years"); TradeAccessYears = I("trade_access_years");
        AnnexProvinces = I("annex_provinces"); CeasefireOfferDays = I("ceasefire_offer_days");
    }
}

/// <summary>Why nations go to war beyond rivalry, and the results that outlast one (docs/WAR_AIMS.md).</summary>
public static class WarAims
{
    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    // ---- Causes ----

    /// <summary>People driven abroad by war or misrule in this nation, as a share of its population.</summary>
    public static double Exodus(GameState s, int nation)
    {
        double people = 0;
        foreach (var r in s.Military.Refugees)
            if (s.Province(r.From).Owner == nation && s.Province(r.To).Owner != nation) people += r.People;
        return people / Math.Max(1, s.Nation(nation).Economy.Population);
    }

    /// <summary>A government that has lost control of its country, or driven many of its people abroad.</summary>
    public static bool Humanitarian(Simulation sim, int nation, int target)
    {
        var s = sim.State;
        var p = WarAimParams.For(sim.Content);
        var t = s.Nation(target);
        var me = s.Nation(nation);
        if (me.Economy.Stability <= 0 || me.Economy.Stability <= t.Economy.Stability) return false; // no standing to intervene
        return t.Economy.Stability <= p.HumanitarianStability && t.Politics.Legitimacy <= p.HumanitarianLegitimacy
            || s.Military.Refugees.Count > 0 && Exodus(s, target) >= p.HumanitarianRefugees;
    }

    /// <summary>A strategic good we run short of that the target has to spare and does not sell us under an agreement (-1 = none).</summary>
    public static int CovetedGood(Simulation sim, int nation, int target)
    {
        var s = sim.State;
        var p = WarAimParams.For(sim.Content);
        var mine = s.Nation(nation).Trade;
        var theirs = s.Nation(target).Trade;
        if (mine.Shortage.Length == 0 || theirs.Capacity.Length == 0) return -1;
        int best = -1;
        double worst = p.ResourceShortage;
        foreach (var g in GoodsCatalog.For(sim.Content).Goods)
        {
            if (g.Source != GoodSource.Deposits || mine.Shortage[g.Index] < worst) continue;
            if (TradeActions.Surplus(theirs, g.Index) < p.ResourceSurplus * Math.Max(1e-9, TradeActions.Need(mine, g.Index))) continue;
            worst = mine.Shortage[g.Index];
            best = g.Index;
        }
        return best >= 0 && TradeActions.HasAgreement(s.Market, nation, target) ? -1 : best;
    }

    /// <summary>The target's restless provinces next to us that could stand as a nation of their own: a region's worth, most separatist first.</summary>
    public static List<int> Restless(Simulation sim, int nation, int target)
    {
        var s = sim.State;
        var p = WarAimParams.For(sim.Content);
        var t = s.Nation(target);
        var groups = new SortedDictionary<int, List<int>>();
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner != target || pr.Id == t.Capital || pr.Separatism < p.IndependenceSeparatism) continue;
            int region = sim.Map.RegionOf(sim.Map.Province(pr.Id)).Id;
            if (!groups.TryGetValue(region, out var l)) groups[region] = l = new();
            l.Add(pr.Id);
        }
        var found = groups.Values.Where(l => l.Count >= p.IndependenceMinProvinces && l.Any(x => MilitaryModel.Neighbours(sim.Map, x).Any(y => s.Province(y).Owner == nation)))
            .OrderByDescending(l => l.Count).ThenBy(l => l[0]).FirstOrDefault();
        if (found is null) return new();
        int owned = s.Provinces.Count(x => x.Owner == target);
        // The land on our border comes first: it is what our army can reach and what the new nation needs to survive.
        return found.OrderBy(x => MilitaryModel.Neighbours(sim.Map, x).Any(y => s.Province(y).Owner == nation) ? 0 : 1).ThenByDescending(x => s.Province(x).Separatism).ThenBy(x => x).Take(Math.Min(p.IndependenceMaxProvinces, owned / 2)).OrderBy(x => x).ToList();
    }

    public static IEnumerable<string> Causes(Simulation sim, int nation, int target)
    {
        var s = sim.State;
        if (s.Nation(nation).Capital <= 0 || s.Nation(target).Capital <= 0) yield break;
        if (DiplomacyActions.Touching(DiplomacyActions.LandSet(sim), nation, target) && DiplomacyModel.Opinion(sim, nation, target) <= WarAimParams.For(sim.Content).IndependenceOpinion
            && Restless(sim, nation, target).Count > 0) yield return "independence";
        if (CovetedGood(sim, nation, target) >= 0) yield return "resources";
        if (Humanitarian(sim, nation, target)) yield return "humanitarian";
        if (Ages.AgeRules.Quarrel(s, nation, target)) yield return "orbit";
    }

    /// <summary>The provinces a cause is about: an attacker that holds one of them is winning its goal.</summary>
    public static List<int> Goal(Simulation sim, int nation, int target, string cb)
    {
        var s = sim.State;
        switch (cb)
        {
            case "claim": return MilitaryModel.Claims(s, nation, target);
            case "independence": return Restless(sim, nation, target);
            case "resources":
                int good = CovetedGood(sim, nation, target);
                return s.Provinces.Where(x => x.Owner == target && x.Deposits.Any(d => d.Good == good && d.Capacity > 0))
                    .OrderByDescending(x => x.Deposits.First(d => d.Good == good).Capacity).ThenBy(x => x.Id).Take(1).Select(x => x.Id).ToList();
            default: return new();
        }
    }

    // ---- Terms ----

    public static readonly string[] Kinds = { "puppet", "demilitarize", "concession", "trade_access", "independence", "orbit_rights" };

    public static SettlementState? Find(GameState s, string kind, int from, int to = 0)
    {
        foreach (var x in s.Military.Settlements) if (x.Kind == kind && x.From == from && (to == 0 || x.To == to)) return x;
        return null;
    }

    /// <summary>The nation that directs this one's foreign policy (0 = independent).</summary>
    public static int Overlord(GameState s, int nation) => Find(s, "puppet", nation)?.To ?? 0;

    /// <summary>Is the owner barred from stationing troops here? War with anyone suspends the ban.</summary>
    public static bool Demilitarized(GameState s, int owner, int province)
    {
        if (s.Military.Settlements.Count == 0) return false;
        foreach (var x in s.Military.Settlements)
            if (x.Kind == "demilitarize" && x.From == owner && x.Provinces.Contains(province)) return !MilitaryModel.AtWar(s, owner);
        return false;
    }

    /// <summary>The loser's border provinces facing the winner.</summary>
    public static List<int> Border(Simulation sim, int loser, int winner, IReadOnlySet<int>? taken = null)
    {
        var s = sim.State;
        bool Ours(int x) => s.Province(x).Owner == winner || taken?.Contains(x) == true;
        return s.Provinces.Where(x => x.Owner == loser && taken?.Contains(x.Id) != true && x.Id != s.Nation(loser).Capital && MilitaryModel.Neighbours(sim.Map, x.Id).Any(Ours))
            .OrderBy(x => x.Id).Take(WarAimParams.For(sim.Content).DemilitarizeProvinces).Select(x => x.Id).ToList();
    }

    public static double Cost(Simulation sim, string kind)
    {
        var p = WarAimParams.For(sim.Content);
        return kind switch { "puppet" => p.CostPuppet, "demilitarize" => p.CostDemilitarize, "concession" => p.CostConcession, "trade_access" => p.CostTradeAccess, "orbit_rights" => Ages.AgeCatalog.For(sim.Content).Orbit.TermCost, _ => p.CostIndependence };
    }

    /// <summary>Why the winner cannot ask for this lasting term (null = it can).</summary>
    public static string? Problem(Simulation sim, WarState w, int winner, int loser, string kind)
    {
        var s = sim.State;
        var p = WarAimParams.For(sim.Content);
        var ln = s.Nation(loser);
        var side = winner == w.AttackerLeader ? w.Attackers : w.Defenders;
        switch (kind)
        {
            case "puppet":
                if (Deterrence.Strategy.Protected(s, loser, winner)) return "Deterrence blocks a puppet state.";
                if (Overlord(s, loser) != 0) return "They already answer to another nation.";
                if (Overlord(s, winner) != 0) return "A puppet cannot hold a puppet.";
                if (ln.Economy.Gdp > p.PuppetPower * s.Nation(winner).Economy.Gdp) return "They are too large to control.";
                return ln.Capital > 0 && side.Contains(s.Province(ln.Capital).Controller) ? null : "We must hold their capital.";
            case "demilitarize":
                return Border(sim, loser, winner).Count > 0 ? null : "We share no land border.";
            case "concession":
                return ln.Trade.ResourceSales >= p.ConcessionMinSales * ln.Economy.Gdp && ln.Trade.ResourceSales > 0 ? null : "They have too little mining to share.";
            case "trade_access":
                return Find(s, "trade_access", loser, winner) is null ? null : "They already grant us trade access.";
            case "orbit_rights": return Ages.AgeRules.Held(s, loser) > 0 ? null : "They hold no places in orbit.";
            case "independence":
                if (Deterrence.Strategy.Protected(s, loser, winner)) return "Deterrence protects their territory.";
                if (winner != w.AttackerLeader || w.Cb != "independence") return "Only a war for independence can free a region.";
                return Freed(s, w, loser).Count > 0 ? null : "The region is no longer theirs.";
            default: return $"Unknown term '{kind}'.";
        }
    }

    /// <summary>The provinces an independence war would free: the region it was fought over, as far as the loser still owns it.</summary>
    public static List<int> Freed(GameState s, WarState w, int loser)
        => w.Goal.Where(x => s.Province(x).Owner == loser && x != s.Nation(loser).Capital).Distinct().OrderBy(x => x).ToList();

    /// <summary>Applies a lasting term. Provinces have already changed hands.</summary>
    public static void Apply(Simulation sim, WarState w, int winner, int loser, string kind)
    {
        var s = sim.State;
        var p = WarAimParams.For(sim.Content);
        void Add(int years, List<int>? provinces = null)
        {
            s.Military.Settlements.RemoveAll(x => x.Kind == kind && x.From == loser && x.To == winner);
            s.Military.Settlements.Add(new SettlementState { Kind = kind, From = loser, To = winner, UntilDay = Today(s) + (int)(years * 365.25), Provinces = provinces ?? new() });
        }
        switch (kind)
        {
            case "puppet":
                foreach (var x in s.Military.Settlements.Where(x => x.Kind == "puppet" && x.To == loser).ToList()) End(sim, x, "");
                Add(p.PuppetYears);
                foreach (var b in DiplomacyModel.BlocsOf(s, loser).Where(b => b.MutualDefense).ToList()) DiplomacyActions.Leave(sim, b, loser);
                foreach (var t in s.Diplomacy.Treaties.Where(t => t.Kind == "alliance" && t.Involves(loser)).ToList()) DiplomacyActions.Cancel(sim, "alliance", loser, t.Other(loser), lapse: true);
                foreach (var x in s.Nations.Where(x => x.Exists && x.Id != winner && x.Id != loser)) MilitaryActions.AddOrMerge(s, x.Id, winner, "aggression", p.PuppetOpinion, MilitaryParams.For(sim.Content).AeDecay);
                break;
            case "demilitarize": Add(p.DemilitarizeYears, Border(sim, loser, winner)); break;
            case "concession": Add(p.ConcessionYears); break;
            case "trade_access": Add(p.TradeAccessYears); TradeActions.Sign(s, winner, loser); break;
            case "orbit_rights": Ages.AgeRules.Move(sim, loser, winner, 2); break;
            case "independence":
                // Nations are only born at one point in the month (PoliticsSystem), so the new state is proclaimed there.
                s.Military.Births.Add(new BirthState { Parent = loser, Liberator = winner, Provinces = Freed(s, w, loser) });
                break;
        }
        MilitaryModel.Touch(s);
    }

    /// <summary>Proclaims the nations freed by war. Called where revolts also found nations, when no system is counting them.</summary>
    public static void Proclaim(Simulation sim)
    {
        var s = sim.State;
        foreach (var b in s.Military.Births)
        {
            var parent = s.Nation(b.Parent);
            var freed = b.Provinces.Where(x => s.Province(x).Owner == b.Parent && x != parent.Capital).ToList();
            if (!parent.Exists || freed.Count == 0 || freed.Count >= s.Provinces.Count(x => x.Owner == b.Parent)) continue;
            foreach (var x in freed) { s.Military.Occupations.RemoveAll(o => o.Province == x); s.Military.Resistance.Remove(x); }
            var born = NationFactory.Secede(sim, parent, freed, s.Rng);
            if (!s.Nation(b.Liberator).Exists) continue;
            MilitaryActions.AddOrMerge(s, born.Id, b.Liberator, "liberator", 100, 0.3);
            DiplomacyActions.Recognize(sim, b.Liberator, born.Id);
        }
        s.Military.Births.Clear();
        MilitaryModel.Touch(s);
    }

    /// <summary>Ends a lasting term, by time, events or defiance.</summary>
    public static void End(Simulation sim, SettlementState x, string text)
    {
        var s = sim.State;
        s.Military.Settlements.Remove(x);
        MilitaryModel.Touch(s);
        if (text != "") MilitaryActions.Log(sim, "settlement", x.From, x.To, text);
    }

    public static string Name(string kind) => kind switch
    {
        "puppet" => "Puppet state", "demilitarize" => "Demilitarized border", "concession" => "Resource concession", "trade_access" => "Forced trade access", "orbit_rights" => "Orbital rights", _ => "Independence",
    };

    /// <summary>Monthly: tribute and royalties are paid, forced agreements hold, and terms end with time or when the overlord weakens.</summary>
    public static void Monthly(Simulation sim)
    {
        var s = sim.State;
        double fade = 1 - WarAimParams.For(sim.Content).MoodFade;
        foreach (var n in s.Nations) n.Politics.WarMood *= fade;
        if (s.Military.Settlements.Count == 0) return;
        var p = WarAimParams.For(sim.Content);
        foreach (var x in s.Military.Settlements.ToList())
        {
            var from = s.Nation(x.From);
            var to = s.Nation(x.To);
            if (!from.Exists || !to.Exists) { End(sim, x, ""); continue; }
            if (x.UntilDay <= Today(s)) { End(sim, x, $"{from.Name}'s obligation to {to.Name} ends ({Name(x.Kind).ToLowerInvariant()})."); continue; }
            if (MilitaryModel.AtWar(s, x.From, x.To)) { End(sim, x, $"War ends {from.Name}'s obligations to {to.Name}."); continue; }
            switch (x.Kind)
            {
                case "puppet":
                    if (from.Economy.Gdp > p.PuppetFreePower * to.Economy.Gdp)
                    {
                        End(sim, x, $"{from.Name} throws off {to.Name}'s control.");
                        break;
                    }
                    Pay(from, to, "Tribute", p.PuppetTribute * Math.Max(0, from.Economy.Gdp) / 12);
                    break;
                case "concession":
                    Pay(from, to, "Resource concession", p.ConcessionShare * p.ConcessionRoyalty * Math.Max(0, from.Trade.ResourceSales) / 12);
                    break;
                case "trade_access": TradeActions.Sign(s, x.From, x.To); break;
            }
        }
    }

    private static void Pay(NationState from, NationState to, string label, double amount)
    {
        if (amount <= 0) return;
        Ledger.Post(from.Economy, label, -amount);
        Ledger.Post(to.Economy, label, amount);
    }

    /// <summary>A won war lifts a government and a lost one hurts it, for a few years.</summary>
    public static void Mood(Simulation sim, int winner, int loser)
    {
        var p = WarAimParams.For(sim.Content);
        sim.State.Nation(winner).Politics.WarMood = p.VictoryApproval;
        sim.State.Nation(loser).Politics.WarMood = p.DefeatApproval;
    }

    // ---- Full annexation ----

    /// <summary>Why a nation cannot be annexed whole (null = it can): only a small state that is fully occupied.</summary>
    public static string? AnnexProblem(Simulation sim, WarState w, int winner, int loser)
    {
        var s = sim.State;
        var p = WarAimParams.For(sim.Content);
        var side = winner == w.AttackerLeader ? w.Attackers : w.Defenders;
        int owned = 0;
        foreach (var x in s.Provinces)
        {
            if (x.Owner != loser) continue;
            owned++;
            if (!side.Contains(x.Controller)) return "We must hold every province.";
        }
        if (owned > p.AnnexProvinces) return $"Only a nation of {p.AnnexProvinces} provinces or fewer can be annexed whole.";
        if (s.Nation(loser).Economy.Gdp > p.AnnexGdp * s.Nation(winner).Economy.Gdp) return "Their economy is too large to absorb.";
        return Deterrence.Strategy.Protected(s, loser, winner) ? "Deterrence protects them." : null;
    }

    /// <summary>The price of wiping a nation off the map: outrage everywhere, and a population that does not accept it.</summary>
    public static void AnnexationPrice(Simulation sim, int winner, IReadOnlyList<int> provinces)
    {
        var s = sim.State;
        var p = WarAimParams.For(sim.Content);
        foreach (var x in provinces.Where(x => !s.Province(x).Cores.Contains(winner))) s.Province(x).Separatism = Math.Max(s.Province(x).Separatism, p.AnnexSeparatism);
        foreach (var x in s.Nations.Where(x => x.Exists && x.Id != winner)) MilitaryActions.AddOrMerge(s, x.Id, winner, "annexed_state", p.AnnexOpinion, p.AnnexDecay);
    }
}

/// <summary>Breaks a term imposed on us in a peace deal. The winner will be furious, and may come back.</summary>
[CommandType("military.break_settlement")]
public sealed class BreakSettlementCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public string Kind { get; set; } = "";

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? (WarAims.Find(sim.State, Kind, Nation, Target) is null ? "We owe them no such thing." : null);

    public void Apply(Simulation sim)
    {
        var s = sim.State;
        var p = WarAimParams.For(sim.Content);
        WarAims.End(sim, WarAims.Find(s, Kind, Nation, Target)!, $"{s.Nation(Nation).Name} repudiates its obligations to {s.Nation(Target).Name}.");
        s.Military.Truces.RemoveAll(t => t.A == Nation && t.B == Target || t.A == Target && t.B == Nation);
        MilitaryActions.AddOrMerge(s, Target, Nation, "broke_terms", p.BreakOpinion, p.BreakDecay);
        s.Nation(Nation).Politics.Legitimacy = PoliticsModel.Clamp100(s.Nation(Nation).Politics.Legitimacy + p.BreakLegitimacy);
    }
}

/// <summary>Answers a ceasefire an AI offered in one of our border conflicts.</summary>
[CommandType("military.answer_ceasefire")]
public sealed class AnswerCeasefireCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Conflict { get; set; }
    public bool Accept { get; set; }

    public string? Validate(Simulation sim)
    {
        var c = sim.State.Military.Conflicts.FirstOrDefault(x => x.Id == Conflict);
        return PoliticsCommands.Nation(sim, Nation) ?? (c is null || c.OfferTo != Nation ? "They have not offered a ceasefire." : null);
    }

    public void Apply(Simulation sim)
    {
        var s = sim.State;
        var c = s.Military.Conflicts.First(x => x.Id == Conflict);
        if (Accept) { Conflicts.Ceasefire(sim, c); return; }
        c.OfferTo = 0;
        c.RefusedDay = s.Clock.Date.DayNumber;
        MilitaryActions.Log(sim, "ceasefire_refused", Nation, c.A == Nation ? c.B : c.A, $"{s.Nation(Nation).Name} refuses a ceasefire in the {c.Name}.");
        MilitaryModel.Touch(s);
    }
}
