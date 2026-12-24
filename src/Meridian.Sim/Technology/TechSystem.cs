using Meridian.Sim.Systems;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Technology;

/// <summary>
/// Monthly research: refreshes adoption shares, turns each nation's research budget into points, splits them by its
/// branch focus and completes techs; updates eras; funds and completes world projects. Nations in id order.
/// </summary>
public sealed class TechSystem : ISimSystem
{
    public string Name => "tech";

    /// <summary>Rebuilds the derived modifiers after a load (they are not saved).</summary>
    public void Initialize(Simulation sim)
    {
        var cat = TechCatalog.For(sim.Content);
        int goods = GoodsCatalog.For(sim.Content).Count;
        foreach (var n in sim.State.Nations)
            if (n.Tech.Known.Length == cat.Count) TechModel.Recompute(cat, goods, sim.State, n);
    }

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        var p = TechParams.For(sim.Content);
        if (s.Tech.EraReached.Length != cat.Eras.Count) return; // not set up (tests with bare states)
        TechModel.RefreshAdoption(cat, s);
        double year = TechModel.Year(s);
        int today = s.Clock.Date.DayNumber;
        foreach (var n in s.Nations)
        {
            if (!n.Exists || n.Economy.Gdp <= 0) continue;
            var nt = n.Tech;
            double rp = TechModel.ResearchPoints(p, n).Points;
            nt.ResearchPoints = rp;
            var focus = TechModel.EffectiveFocus(cat, p, s.Tech, nt, year);
            for (int b = 0; b < cat.Branches.Count; b++)
            {
                int target = TechModel.CurrentTarget(cat, p, s.Tech, nt, b, year);
                if (target < 0) continue; // nothing to research: its share went to the other branches
                nt.Progress[b] += rp / 12 * focus[b];
                // A large bank can finish more than one cheap tech in a month.
                for (int guard = 0; guard < 4 && target >= 0; guard++)
                {
                    double cost = TechModel.CostValue(p, s.Tech, cat.Techs[target], year);
                    if (nt.Progress[b] < cost) break;
                    nt.Progress[b] -= cost;
                    TechModel.Learn(sim, n.Id, target, TechSource.Research);
                    target = TechModel.CurrentTarget(cat, p, s.Tech, nt, b, year);
                }
            }
            int era = TechModel.Era(cat, p, nt);
            if (era != nt.Era)
            {
                nt.Era = era;
                nt.EraDay = today;
                for (int e = 0; e <= era; e++)
                    if (s.Tech.EraReached[e] == 0) s.Tech.EraReached[e] = s.Clock.Date.Year;
            }
        }
        TechActions.Progress(sim);
        s.EconomyRevision++;
    }
}

/// <summary>
/// Technology AI for every nation except the player's, staggered every ai_tech.interval_months: sets the research
/// focus from personality and needs, buys licences when far behind and able to pay, gifts old techs to much poorer
/// trade partners (generous nations, once a year), and starts, joins or leaves world projects.
/// </summary>
public sealed class TechAiSystem : ISimSystem
{
    public string Name => "tech_ai";

    public void OnDay(Simulation sim)
    {
        var s = sim.State;
        if (s.Tech.EraReached.Length == 0) return;
        var p = TechParams.For(sim.Content);
        var d = s.Clock.Date;
        int month = (d.Year - 1999) * 12 + d.Month + 1;
        foreach (var n in sim.Ai.Review(p.AiInterval))
        {
            Decide(sim, n.Id, (month + n.Id) % 12 < p.AiInterval);
        }
    }

    public static void Decide(Simulation sim, int nation, bool yearly)
    {
        SetFocus(sim, nation);
        TryLicense(sim, nation);
        if (yearly) TryGift(sim, nation);
        Projects(sim, nation);
    }

    /// <summary>Focus by branch: personality bias, military appetite and needs (energy imports, food, minerals). Every branch keeps a floor.</summary>
    public static void SetFocus(Simulation sim, int nation)
    {
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        var p = TechParams.For(sim.Content);
        var goods = GoodsCatalog.For(sim.Content);
        var n = s.Nation(nation);
        var nt = n.Tech;
        var t = n.Trade;
        double ImportShare(params string[] ids)
        {
            double imp = 0, dem = 0;
            foreach (var id in ids)
            {
                int g = goods.IndexOf(id);
                if (g < 0 || t.Demand.Length <= g) continue;
                imp += t.Imports[g] * goods.Goods[g].BasePrice;
                dem += t.Demand[g] * goods.Goods[g].BasePrice;
            }
            return dem > 0 ? imp / dem : 0;
        }
        double Short(params string[] ids) => ids.Select(goods.IndexOf).Where(g => g >= 0 && t.Shortage.Length > g).Select(g => t.Shortage[g]).DefaultIfEmpty(0).Max();

        var w = new double[cat.Branches.Count];
        int top = 0;
        Utility leading = default;
        for (int b = 0; b < w.Length; b++)
        {
            double need = cat.Branches[b].Id switch
            {
                "energy" => ImportShare("oil", "gas", "coal") + 5 * Short("oil", "gas", "coal"),
                "biotech" => ImportShare("food") + 5 * Short("food") + (n.Economy.Population > 0 ? 2 * n.Economy.Old / n.Economy.Population : 0),
                "industry" => 5 * Short("iron_ore", "bauxite", "rare_earths", "lithium", "cobalt"),
                _ => 0,
            };
            double baseWeight = cat.Branches[b].Id == "military" ? p.AiMilitaryBias * n.Economy.AiMilitary : 1;
            var value = new Utility(nt.Bias[b] * baseWeight * (1 + p.AiNeedWeight * need),
                Weight: sim.Ai.Weight(n, cat.Branches[b].Id == "military" ? n.Politics.Bias.Military : n.Politics.Bias.Research));
            w[b] = value.Score;
            if (w[b] > leading.Score) { top = b; leading = value; }
        }
        double sum = w.Sum();
        if (sum <= 0) return;
        for (int b = 0; b < w.Length; b++) w[b] = w[b] > 0 ? Math.Max(p.AiFocusMin, w[b] / sum) : 0;
        sum = w.Sum();
        for (int b = 0; b < w.Length; b++) nt.Focus[b] = w[b] / sum;
        sim.Ai.Record(nation, "Research", cat.Branches[top].Name,
            $"Highest need and preference, {nt.Focus[top]:P0} of research", leading);
    }

    /// <summary>When well behind and flush, buys the licence of the most widespread affordable tech.</summary>
    private static void TryLicense(Simulation sim, int nation)
    {
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        var p = TechParams.For(sim.Content);
        var n = s.Nation(nation);
        var e = n.Economy;
        if (e.DefaultMonthsLeft > 0 || e.Austerity > 0) return;
        double year = TechModel.Year(s);
        if (TechModel.YearsBehind(cat, n.Tech, year) < p.AiLicenseMinBehindYears) return;
        double spare = e.Treasury - p.AiLicenseTreasuryMonths * Math.Max(0, e.Expenses);
        double cap = Math.Min(spare, p.AiLicenseMaxPriceShare * e.Gdp);
        if (cap <= 0) return;
        int best = -1;
        double bestShare = 0;
        foreach (var t in cat.Techs)
        {
            if (t.Military || t.Year > year || !TechModel.Available(t, n.Tech)) continue;
            double share = s.Tech.Adoption[t.Index];
            if (share <= bestShare) continue;
            var (seller, price) = TechActions.LicenseQuote(sim, nation, t.Index);
            if (seller == 0 || price > cap) continue;
            best = t.Index;
            bestShare = share;
        }
        if (best >= 0) TechActions.License(sim, nation, best);
    }

    /// <summary>Generous, developed nations give a much poorer trade partner the oldest civilian tech it lacks.</summary>
    private static void TryGift(Simulation sim, int nation)
    {
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        var p = TechParams.For(sim.Content);
        var n = s.Nation(nation);
        if (n.Tech.Generosity < p.AiGiftGenerosityMin || n.Economy.Tier < 2) return;
        foreach (var other in TradeActions.Partners(s.Market, nation).OrderBy(x => s.Nation(x).Economy.GdpPerCapita).ThenBy(x => x))
        {
            var o = s.Nation(other);
            if (!o.Exists || o.Economy.GdpPerCapita * p.AiGiftWealthRatio > n.Economy.GdpPerCapita) continue;
            var gift = cat.Techs.Where(t => !t.Military && TechActions.GiftProblem(sim, nation, other, t.Index) is null)
                .OrderBy(t => t.Year).ThenBy(t => t.Id, StringComparer.Ordinal).FirstOrDefault();
            if (gift is null) continue;
            TechActions.Gift(sim, nation, other, gift.Index);
            return;
        }
    }

    /// <summary>Leaves projects in a crisis; otherwise joins open projects it can build (knows the unlocking tech) and starts new ones if large and developed.</summary>
    private static void Projects(Simulation sim, int nation)
    {
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        var p = TechParams.For(sim.Content);
        var n = s.Nation(nation);
        var e = n.Economy;
        bool crisis = e.DefaultMonthsLeft > 0 || e.Austerity > 0;
        if (crisis)
        {
            foreach (var inst in s.Tech.Projects.Where(x => !x.Completed && x.Members.Contains(nation)).ToList())
                TechActions.Leave(sim, nation, inst.Project);
            return;
        }
        // A large member close to the lead pays extra for it, above all against a rival; it stops when it is safe, beaten or short of money.
        foreach (var inst in s.Tech.Projects.Where(x => !x.Completed && x.Members.Contains(nation)).ToList())
        {
            if (TechActions.PushProblem(sim, nation, inst.Project) is not null) continue;
            int lead = TechActions.Leading(inst);
            double mine = inst.Paid.GetValueOrDefault(nation), most = lead > 0 ? inst.Paid[lead] : 0;
            double second = inst.Members.Where(m => m != nation).Select(m => inst.Paid.GetValueOrDefault(m)).DefaultIfEmpty(0).Max();
            bool sound = e.DebtRatio < p.AiPushMaxDebt && e.Balance > -0.02 * e.Gdp;
            bool close = lead != nation && mine >= most * (Trade.TradeActions.AreRivals(s, nation, lead) ? p.AiPushRival : p.AiPushNear);
            bool push = sound && (close || lead == nation && second > 0.8 * mine);
            if (push != inst.Pushing.Contains(nation)) TechActions.Push(sim, nation, inst.Project, push);
        }
        bool healthy = e.Treasury >= p.AiProjectTreasuryMonths * Math.Max(0, e.Expenses) || e.DebtRatio < 0.6;
        if (!healthy || TechActions.MembershipCount(s, nation) >= p.AiProjectMax) return;
        double world = s.Nations.Where(x => x.Exists).Sum(x => x.Economy.Gdp);
        foreach (var def in cat.Projects)
        {
            if (!n.Tech.Known[def.Unlock]) continue;
            if (TechActions.JoinProblem(sim, nation, def.Index) is null && e.Tier >= p.AiProjectJoinMinTier)
            {
                TechActions.Join(sim, nation, def.Index);
                return;
            }
            if (TechActions.StartProblem(sim, nation, def.Index) is null && e.Tier >= p.AiProjectStartMinTier && e.Gdp >= p.AiProjectStartMinGdpShare * world)
            {
                TechActions.Start(sim, nation, def.Index);
                return;
            }
        }
    }
}
