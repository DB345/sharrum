using Meridian.Sim.Trade;

namespace Meridian.Sim.Technology;

/// <summary>Technology transfers (licences, gifts) and world projects, shared by commands and the AI.</summary>
public static class TechActions
{
    /// <summary>Billions a nation's research budget spends per research point (falls back to a token budget when it funds none).</summary>
    public static double MoneyPerPoint(TechParams p, World.NationState n)
    {
        var e = n.Economy;
        double spend = TechModel.ResearchSpending(e);
        if (spend <= 0) spend = Math.Max(1e-6, e.Gdp * 0.001);
        double pts = p.RpScale * Math.Pow(spend, p.RpSizeExponent) * TechModel.HumanCapitalFactor(p, e) * (1 + n.Tech.Effects.Research) * n.Tech.Path.Research;
        return pts > 0 ? spend / pts : 0;
    }

    /// <summary>
    /// A licence offer: the largest non-rival economy that knows the tech sells it for what researching it would cost
    /// the buyer, with a markup. Military techs are never licensed. Seller 0 = no offer.
    /// </summary>
    public static (int Seller, double Price) LicenseQuote(Simulation sim, int buyer, int tech)
    {
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        var p = TechParams.For(sim.Content);
        var t = cat.Techs[tech];
        var b = s.Nation(buyer);
        if (t.Military || !TechModel.Available(t, b.Tech)) return (0, 0);
        int seller = 0;
        double best = -1;
        foreach (var n in s.Nations)
        {
            if (n.Id == buyer || !n.Exists || n.Economy.Gdp <= 0 || !n.Tech.Known[tech]) continue;
            if (TradeActions.AreRivals(s, buyer, n.Id) || Diplomacy.DiplomacyModel.Rivalry(s, buyer, n.Id, "technology")) continue;
            if (n.Economy.Gdp > best) { best = n.Economy.Gdp; seller = n.Id; }
        }
        if (seller == 0) return (0, 0);
        double cost = TechModel.CostValue(p, s.Tech, t, TechModel.Year(s));
        double price = Math.Max(p.LicenseMinPrice, p.LicenseMarkup * cost * MoneyPerPoint(p, b));
        return (seller, price);
    }

    /// <summary>Buys a licence: the price moves from the buyer's treasury to the seller's, and the buyer learns the tech.</summary>
    public static void License(Simulation sim, int buyer, int tech)
    {
        var (seller, price) = LicenseQuote(sim, buyer, tech);
        if (seller == 0) return;
        var s = sim.State;
        Meridian.Sim.Finance.Ledger.Post(s.Nation(buyer).Economy, "Technology licences", -(price));
        Meridian.Sim.Finance.Ledger.Post(s.Nation(seller).Economy, "Technology licences", (price));
        TechModel.Learn(sim, buyer, tech, TechSource.License, seller);
    }

    /// <summary>Why a nation cannot give a tech to another, or null if it can.</summary>
    public static string? GiftProblem(Simulation sim, int giver, int target, int tech)
    {
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        var t = cat.Techs[tech];
        string name = s.Nation(target).Name;
        if (giver == target) return "A nation cannot give technology to itself.";
        if (!s.Nation(giver).Tech.Known[tech]) return $"We do not know {t.Name}.";
        if (s.Nation(target).Tech.Known[tech]) return $"{name} already knows {t.Name}.";
        if (!TechModel.Available(t, s.Nation(target).Tech)) return $"{name} lacks the prerequisites of {t.Name}.";
        if (TradeActions.AreRivals(s, giver, target)) return $"{name} is a military rival.";
        if (Diplomacy.DiplomacyModel.Rivalry(s, giver, target, "technology")) return $"{name} is a technology rival.";
        return null;
    }

    public static void Gift(Simulation sim, int giver, int target, int tech)
        => TechModel.Learn(sim, target, tech, TechSource.Gift, giver);

    // ------------------------------------------------------------------ world projects

    public static WorldProjectState? Instance(GameState s, int project) => s.Tech.Projects.FirstOrDefault(x => x.Project == project);

    public static int MembershipCount(GameState s, int nation) => s.Tech.Projects.Count(x => !x.Completed && x.Members.Contains(nation));

    /// <summary>Why a nation cannot start a project, or null.</summary>
    public static string? StartProblem(Simulation sim, int nation, int project)
    {
        var cat = TechCatalog.For(sim.Content);
        var def = cat.Projects[project];
        var s = sim.State;
        var inst = Instance(s, project);
        if (inst is not null) return inst.Completed ? $"{def.Name} is already complete." : $"{def.Name} is already under way; join it instead.";
        if (!s.Nation(nation).Tech.Known[def.Unlock]) return $"Starting {def.Name} needs {cat.Techs[def.Unlock].Name}.";
        return null;
    }

    /// <summary>Why a nation cannot join a project, or null.</summary>
    public static string? JoinProblem(Simulation sim, int nation, int project)
    {
        var def = TechCatalog.For(sim.Content).Projects[project];
        var inst = Instance(sim.State, project);
        if (inst is null) return $"{def.Name} has not been started.";
        if (inst.Completed) return $"{def.Name} is already complete.";
        if (inst.Members.Contains(nation)) return $"We are already part of {def.Name}.";
        if (inst.Invested >= def.Cost) return $"{def.Name} is fully funded.";
        return null;
    }

    public static void Start(Simulation sim, int nation, int project)
    {
        var s = sim.State;
        s.Tech.Projects.Add(new WorldProjectState { Project = project, Founder = nation, Members = new() { nation }, StartDay = s.Clock.Date.DayNumber });
        RefreshShares(sim);
    }

    public static void Join(Simulation sim, int nation, int project)
    {
        var inst = Instance(sim.State, project)!;
        inst.Members.Add(nation);
        inst.Members.Sort();
        RefreshShares(sim);
    }

    /// <summary>Leaves a project under way (money paid is lost). The project is abandoned when its last member leaves.</summary>
    public static void Leave(Simulation sim, int nation, int project)
    {
        var s = sim.State;
        var inst = Instance(s, project);
        if (inst is null || inst.Completed) return;
        inst.Members.Remove(nation);
        inst.Pushing.Remove(nation);
        if (inst.Members.Count == 0) s.Tech.Projects.Remove(inst);
        RefreshShares(sim);
    }

    /// <summary>The member that has paid the most (0 = nobody has paid yet).</summary>
    public static int Leading(WorldProjectState inst)
    {
        int best = 0;
        double most = 0;
        foreach (int m in inst.Members) if (inst.Paid.GetValueOrDefault(m) > most) { most = inst.Paid[m]; best = m; }
        return best;
    }

    /// <summary>A member's yearly contribution as a share of its GDP: more while it pushes for the lead.</summary>
    public static double Share(Simulation sim, WorldProjectState inst, ProjectDef def, int member)
        => def.Contribution * (inst.Pushing.Contains(member) ? TechParams.For(sim.Content).ProjectPushFactor : 1);

    public static string? PushProblem(Simulation sim, int nation, int project)
    {
        var inst = Instance(sim.State, project);
        if (inst is null || !inst.Members.Contains(nation)) return "We are not part of this project.";
        return inst.Completed || inst.Invested >= TechCatalog.For(sim.Content).Projects[project].Cost ? "The project is fully funded." : null;
    }

    public static void Push(Simulation sim, int nation, int project, bool on)
    {
        var inst = Instance(sim.State, project)!;
        inst.Pushing.Remove(nation);
        if (on) { inst.Pushing.Add(nation); inst.Pushing.Sort(); }
        RefreshShares(sim);
    }

    /// <summary>Sets each nation's project contribution (share of GDP per year) from the unfunded projects it belongs to.</summary>
    public static void RefreshShares(Simulation sim)
    {
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        foreach (var n in s.Nations) n.Economy.ProjectShare = 0;
        foreach (var inst in s.Tech.Projects)
        {
            var def = cat.Projects[inst.Project];
            if (inst.Completed || inst.Invested >= def.Cost) continue;
            foreach (var m in inst.Members) s.Nation(m).Economy.ProjectShare += Share(sim, inst, def, m);
        }
        s.EconomyRevision++;
    }

    /// <summary>Gives a nation a tech and any prerequisites it lacks (earliest first).</summary>
    private static void Grant(Simulation sim, TechCatalog cat, int nation, int tech)
    {
        if (sim.State.Nation(nation).Tech.Known[tech]) return;
        foreach (var r in cat.Techs[tech].Requires) Grant(sim, cat, nation, r);
        TechModel.Learn(sim, nation, tech, TechSource.Project);
    }

    /// <summary>Monthly: credits this month's contributions, then completes funded projects whose minimum time has passed.</summary>
    public static void Progress(Simulation sim)
    {
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        int today = s.Clock.Date.DayNumber;
        bool changed = false;
        foreach (var inst in s.Tech.Projects.ToList())
        {
            if (inst.Completed) continue;
            var def = cat.Projects[inst.Project];
            // Drop members that no longer exist.
            if (inst.Members.RemoveAll(m => !s.Nation(m).Exists) > 0) changed = true;
            if (inst.Members.Count == 0) { s.Tech.Projects.Remove(inst); changed = true; continue; }
            if (inst.Invested < def.Cost)
            {
                foreach (var m in inst.Members)
                {
                    var e = s.Nation(m).Economy;
                    if (e.ProjectShare <= 0) continue;
                    double paid = e.SpendProjects * Share(sim, inst, def, m) / e.ProjectShare;
                    inst.Invested += paid;
                    inst.Paid[m] = inst.Paid.GetValueOrDefault(m) + paid;
                }
                if (inst.Invested >= def.Cost) changed = true;
            }
            if (inst.Invested >= def.Cost && (today - inst.StartDay) / 365.25 >= def.MinYears)
            {
                inst.CompletedDay = today;
                inst.Leader = Leading(inst);
                if (inst.Leader > 0)
                {
                    var lead = s.Nation(inst.Leader);
                    lead.Diplomacy.Influence = Math.Min(Diplomacy.DiplomacyParams.For(sim.Content).InfluenceMax, lead.Diplomacy.Influence + TechParams.For(sim.Content).ProjectLeadInfluence);
                    Ages.AgeRules.Log(sim, "project", inst.Leader, 0, $"{def.Name} is complete. {lead.Name} paid the most and leads it.");
                }
                changed = true;
                if (def.Flag is { } flag && !s.Tech.Flags.Contains(flag))
                {
                    s.Tech.Flags.Add(flag);
                    s.Tech.Flags.Sort(StringComparer.Ordinal);
                }
                int goods = GoodsCatalog.For(sim.Content).Count;
                foreach (var m in inst.Members)
                {
                    foreach (var g in def.Grants) Grant(sim, cat, m, g);
                    TechModel.Recompute(cat, goods, s, s.Nation(m));
                }
            }
        }
        if (changed) RefreshShares(sim);
    }
}
