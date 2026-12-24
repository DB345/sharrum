using Meridian.Sim.Economy;
using Meridian.Sim.Map;
using Meridian.Sim.World;

namespace Meridian.Sim.Politics;

/// <summary>
/// Politics formulas: approval, legitimacy, faction satisfaction and influence, goal progress, election weights and
/// coup and revolution risk. Pure functions of state and parameters, shared by the systems, the AI and the
/// presentation layer, so tooltips show exactly what the simulation computes.
/// </summary>
public static class PoliticsModel
{
    public const int DaysPerMonth = 30;

    public static double Clamp100(double x) => Math.Clamp(x, 0, 100);

    public static IEnumerable<TraitDef> Traits(PoliticsCatalog cat, NationPolitics np)
    {
        foreach (var t in np.Leader.Traits) if (t >= 0 && t < cat.Traits.Count) yield return cat.Traits[t];
    }

    public static double TraitProduct(PoliticsCatalog cat, NationPolitics np, Func<TraitDef, double> f)
    {
        double k = 1;
        foreach (var t in Traits(cat, np)) k *= f(t);
        return k;
    }

    public static double TraitSum(PoliticsCatalog cat, NationPolitics np, Func<TraitDef, double> f)
    {
        double k = 0;
        foreach (var t in Traits(cat, np)) k += f(t);
        return k;
    }

    /// <summary>The reasons behind the approval target (0..100), as lines that add up.</summary>
    public static List<(string Label, double Value)> ApprovalTarget(PoliticsCatalog cat, PoliticsParams p, EconomyParams ep, NationState n)
    {
        var e = n.Economy;
        var np = n.Politics;
        var lines = new List<(string, double)> { ("Base", p.ApprovalBase) };
        lines.Add(("Economic growth", Math.Clamp(p.ApprovalGrowthWeight * EconomyModel.JudgedGrowth(ep, e), -20, 15)));
        lines.Add(("Stability", Math.Clamp(p.ApprovalStabilityWeight * e.Stability, -20, 15)));
        double tax = Math.Max(0, e.TaxRate - EconomyModel.NormalTax(ep, e));
        if (tax > 0) lines.Add(("Tax burden", -Math.Min(20, p.ApprovalTaxWeight * tax)));
        double neglect = EconomyModel.SocialNeglect(ep, e);
        if (neglect > 0) lines.Add(("Neglected social services", -Math.Min(p.ApprovalNeglectMax, p.ApprovalNeglectWeight * neglect)));
        double media = p.ApprovalMedia[Math.Clamp(np.MediaControl, 0, 2)];
        if (media != 0) lines.Add(("Media control", media));
        double lead = TraitSum(cat, np, t => t.Approval);
        if (lead != 0) lines.Add(("Leader", lead));
        if (n.Military.ApprovalEffect != 0) lines.Add(("War exhaustion", n.Military.ApprovalEffect));
        if (Math.Abs(np.WarMood) >= 0.1) lines.Add((np.WarMood > 0 ? "Victory" : "Defeat", np.WarMood));
        if (Math.Abs(n.Age.Approval) >= 0.1) lines.Add((n.Age.Water < 0.99 ? "Water shortage and automated government" : "Automated government", n.Age.Approval));
        if (np.Drift >= 0.1) lines.Add(("Unanswered decisions", -np.Drift));
        return lines;
    }

    public static double Sum(List<(string Label, double Value)> lines) => lines.Sum(l => l.Value);

    /// <summary>The reasons behind the legitimacy target (0..100).</summary>
    public static List<(string Label, double Value)> LegitimacyTarget(PoliticsCatalog cat, PoliticsParams p, NationState n)
    {
        var np = n.Politics;
        var e = n.Economy;
        var g = cat.Governments[np.Government];
        var lines = new List<(string, double)> { (g.Name, g.LegitimacyTarget) };
        double media = p.LegitimacyMedia[Math.Clamp(np.MediaControl, 0, 2)];
        if (media != 0) lines.Add(("Media control", media));
        lines.Add(("Approval", p.LegitimacyApprovalWeight * (np.Approval - 50)));
        lines.Add(("Stability", p.LegitimacyStabilityWeight * e.Stability));
        if (n.Age.Legitimacy != 0) lines.Add(("Algorithms in government", n.Age.Legitimacy));
        double lead = TraitSum(cat, np, t => t.Legitimacy);
        if (lead != 0) lines.Add(("Leader", lead));
        if (g.Council >= 0)
        {
            var council = np.Factions.FirstOrDefault(f => f.Faction == g.Council);
            if (council is not null) lines.Add(("Clerical council", (council.Satisfaction - 50) * 0.3));
        }
        return lines;
    }

    /// <summary>How satisfied a faction would be with current policy (0..100), with reasons.</summary>
    public static List<(string Label, double Value)> SatisfactionTarget(PoliticsCatalog cat, EconomyParams ep, GameState s, NationState n, FactionState fs, double avgSeparatism)
    {
        var def = cat.Factions[fs.Faction];
        var e = n.Economy;
        var np = n.Politics;
        var lines = new List<(string, double)> { ("Base", 50) };
        void L(string label, double v, double lo = -30, double hi = 30) { v = Math.Clamp(v, lo, hi); if (Math.Abs(v) > 0.05) lines.Add((label, v)); }
        double normalTax = EconomyModel.NormalTax(ep, e);
        switch (def.Driver)
        {
            case "military":
                L("Military spending", 1500 * (e.Military - 0.02));
                break;
            case "business":
                L("Economic growth", 250 * EconomyModel.JudgedGrowth(ep, e));
                L("Taxes", -200 * (e.TaxRate - normalTax));
                L("Economic model", cat.EconomicModels[np.EconomicModel].Id switch { "free_market" => 10, "state_directed" => -12, _ => 0 });
                break;
            case "labor":
                L("Manufacturing jobs and displacement", e.Workforce.Labor);
                L("Social spending", 60 * ((e.SocialRequired > 0 ? e.Social / e.SocialRequired : 1) - 1));
                L("Electricity subsidies", 40 * n.Energy.Subsidy);
                L("Economic growth", 150 * EconomyModel.JudgedGrowth(ep, e));
                break;
            case "religious":
                L("Media control", 8 * np.MediaControl);
                L("Modernization", -30 * (e.Modernization - 0.4));
                if (cat.Governments[np.Government].Council == fs.Faction) L("Theocracy", 15);
                break;
            case "nationalist":
                L("Immigration", -150 * np.ImmigrantShare);
                L("Immigration policy", 6 * (np.ImmigrationPolicy - 1));
                if (n.Military.RefugeesHosted > 0)
                    L("Refugees sheltered", -150 * n.Military.RefugeesHosted / Math.Max(1, e.Population), -15, 0);
                L("Military spending", 600 * (e.Military - 0.02), -10, 10);
                break;
            case "environment":
                L("Wind and solar", 100 * (n.Energy.VariableShare - 0.1));
                L("Coal ban", np.CoalBan ? 12 : 0);
                break;
            case "regional":
                L("Separatist feeling", -0.6 * (avgSeparatism - 20));
                L("Development spending", 400 * (e.Development - 0.02));
                break;
            case "security":
                L("Media control", 8 * (np.MediaControl - 1));
                L("Military spending", 800 * (e.Military - 0.02), -15, 15);
                break;
            case "tech":
                L("Research spending", 1500 * (e.Research - 0.015));
                L("Media control", -8 * np.MediaControl);
                break;
        }
        if (np.Leader.Faction == fs.Faction) L("Leader is one of ours", 10);
        else if (Traits(cat, np).Any(t => def.Traits.Contains(t.Index))) L("Leader shares our views", 6);
        int idx = np.Factions.IndexOf(fs);
        if (idx >= 0 && idx == np.Ruling) L("Our party governs", 8);
        else if (idx >= 0 && idx == np.Partner) L("Our party is in the coalition", 4);
        L("Demands met or ignored", fs.Mood);
        return lines;
    }

    /// <summary>The weight a faction would carry before normalization.</summary>
    public static double RawInfluence(PoliticsCatalog cat, PoliticsParams p, NationState n, FactionState fs, double avgIdentity)
    {
        var def = cat.Factions[fs.Faction];
        var e = n.Economy;
        var np = n.Politics;
        double w = def.Weight[np.Government];
        w *= def.Driver switch
        {
            "business" => 0.7 + 0.6 * e.Modernization + (cat.EconomicModels[np.EconomicModel].Id == "free_market" ? 0.3 : 0),
            "labor" => 0.8 + 0.4 * e.Modernization,
            "religious" => 1.3 - 0.6 * e.Modernization,
            "nationalist" => 1 + 10 * np.ImmigrantShare,
            "environment" => 0.5 + e.Modernization,
            "regional" => 0.5 + 2 * avgIdentity,
            "tech" => 0.3 + e.Modernization,
            _ => 1,
        };
        if (fs.Satisfaction < p.FactionProtestSatisfaction && !def.Elite) w += p.FactionProtestInfluence * 0.2; // protests make them heard
        return Math.Max(0.5, w);
    }

    /// <summary>Discontent of the elite factions (0..1), weighted by influence: the fuel of coups.</summary>
    public static double EliteDiscontent(PoliticsCatalog cat, NationPolitics np)
    {
        double d = 0;
        foreach (var f in np.Factions)
            if (cat.Factions[f.Faction].Elite) d += f.Influence / 100 * Math.Max(0, (50 - f.Satisfaction) / 50);
        return d;
    }

    private static double UpheavalFactor(PoliticsParams p, NationState n) =>
        p.UpheavalPoor + (p.UpheavalRich - p.UpheavalPoor) * n.Economy.Modernization;

    /// <summary>Chance of a coup this month, with its factors.</summary>
    public static (double Chance, List<(string Label, double Value)> Lines) CoupRisk(PoliticsCatalog cat, PoliticsParams p, NationState n)
    {
        var np = n.Politics;
        var g = cat.Governments[np.Government];
        double baseRisk = g.CoupRisk / 12;
        double elite = p.CoupEliteFloor + p.CoupEliteWeight * EliteDiscontent(cat, np); // content elites rarely move
        double stab = 1 + p.CoupStabilityWeight * Math.Max(0, -n.Economy.Stability);
        double legit = 1 + p.CoupLegitimacyWeight * Math.Max(0, (50 - np.Legitimacy) / 50);
        double lead = TraitProduct(cat, np, t => t.Coup);
        double wealth = UpheavalFactor(p, n); // armies rarely seize rich countries
        double war = 1 + p.CoupWarExhaustion * n.Military.WarExhaustion; // draining wars topple governments
        var lines = new List<(string, double)> { ($"{g.Name} (yearly {g.CoupRisk:P1})", baseRisk), ("× Unhappy elites", elite), ("× Instability", stab), ("× Low legitimacy", legit), ("× Wealth", wealth) };
        if (lead != 1) lines.Add(("× Leader", lead));
        if (war > 1) lines.Add(("× War exhaustion", war));
        double c = np.CoupCooldown > 0 ? 0 : baseRisk * elite * stab * legit * lead * wealth * war;
        if (np.CoupCooldown > 0) lines.Add(("Recent coup (months left)", np.CoupCooldown));
        return (c, lines);
    }

    /// <summary>Monthly chance that an elected leader suspends a democracy: weak legitimacy, instability and strongman leaders raise it; wealth lowers it.</summary>
    public static double BackslideRisk(PoliticsCatalog cat, PoliticsParams p, NationState n)
    {
        var np = n.Politics;
        if (cat.Governments[np.Government].Id != "democracy" || np.MonthsSinceChange < p.BackslideMinMonths) return 0;
        double weakness = Math.Max(0, (p.BackslideLegitimacy - np.Legitimacy) / p.BackslideLegitimacy) + 0.5 * Math.Max(0, -n.Economy.Stability);
        double lead = np.Leader.Traits.Any(t => p.BackslideLeaderTraits.Contains(cat.Traits[t].Id)) ? p.BackslideLeaderFactor : 1;
        double wealth = UpheavalFactor(p, n);
        return p.BackslideYearly / 12 * (1 + p.BackslideWeaknessWeight * weakness) * lead * wealth;
    }

    /// <summary>Whether conditions for revolution hold this month (low approval and stability).</summary>
    public static bool Revolutionary(PoliticsParams p, NationState n)
        => n.Politics.Approval < p.RevolutionApproval && n.Economy.Stability < p.RevolutionStability;

    /// <summary>Current value of a measured quantity (goals, demands and plan targets).</summary>
    public static double Measure(Simulation sim, NationState n, string kind, int faction = -1)
    {
        var e = n.Economy;
        switch (kind)
        {
            case "military_share": return e.Military;
            case "agreements": return Trade.TradeActions.AgreementCount(sim.State.Market, n.Id);
            case "development_growth": return e.AverageDevelopment;
            case "legitimacy": return n.Politics.Legitimacy;
            case "approval": return n.Politics.Approval;
            case "techs_learned": return n.Tech.KnownCount;
            case "treasury": return e.Treasury / Math.Max(1e-9, e.Expenses);
            case "import_share_cut": return e.Gdp > 0 ? n.Trade.ImportValue / e.Gdp : 0;
            case "manufacturing_growth": return e.Manufacturing;
            case "vre_share": return n.Energy.VariableShare;
            case "faction_satisfaction":
            {
                var f = n.Politics.Factions.FirstOrDefault(x => x.Faction == faction)
                    ?? n.Politics.Factions.FirstOrDefault(x => PoliticsCatalog.For(sim.Content).Factions[x.Faction].Driver == "military");
                return f?.Satisfaction ?? 50;
            }
            case "debt_cut": return e.DebtRatio;
            case "gdp_growth": return e.Gdp;
            case "generation_growth": return n.Energy.Generation.Sum();
            case "stability": return e.Stability;
            default: return 0;
        }
    }

    /// <summary>Whether a goal measured from <paramref name="baseline"/> is met (growth kinds are relative, absolute kinds are levels).</summary>
    public static bool Met(string kind, double amount, double baseline, double now) => kind switch
    {
        "military_share" or "legitimacy" or "approval" or "faction_satisfaction" or "stability" or "treasury" => now >= amount - 1e-9,
        "agreements" or "techs_learned" => now >= baseline + amount - 1e-9,
        "vre_share" => now >= baseline + amount - 1e-9,
        "import_share_cut" => now <= baseline * (1 - amount) + 1e-9,
        "debt_cut" => now <= Math.Max(0, baseline - amount) + 1e-9,
        _ => now >= baseline * (1 + amount) - 1e-9, // growth kinds
    };

    /// <summary>Progress toward a goal, 0..1, for the UI.</summary>
    public static double Progress(string kind, double amount, double baseline, double now)
    {
        if (Met(kind, amount, baseline, now)) return 1;
        double r = kind switch
        {
            "military_share" or "legitimacy" or "approval" or "faction_satisfaction" or "treasury" => amount > 0 ? now / amount : 0,
            "stability" => (now + 3) / (amount + 3),
            "agreements" or "techs_learned" or "vre_share" => amount > 0 ? (now - baseline) / amount : 0,
            "import_share_cut" => baseline > 0 && amount > 0 ? (baseline - now) / (baseline * amount) : 0,
            "debt_cut" => amount > 0 ? (baseline - now) / amount : 0,
            _ => baseline > 0 && amount > 0 ? (now / baseline - 1) / amount : 0,
        };
        return Math.Clamp(r, 0, 1);
    }

    /// <summary>Current value of what a demand asks to change.</summary>
    public static double DemandMeasure(EnergyCatalogLookup coal, NationState n, DemandDef d) => d.Kind switch
    {
        "military" => n.Economy.Military,
        "tax" => n.Economy.TaxRate,
        "social" => n.Economy.Social,
        "research" => n.Economy.Research,
        "development" => n.Economy.Development,
        "subsidy" => n.Energy.Subsidy,
        "ban_coal" => n.Politics.CoalBan || (coal.Coal >= 0 && coal.Coal < n.Energy.Policy.Length && n.Energy.Policy[coal.Coal] <= 0) ? 1 : 0,
        "immigration" => n.Politics.ImmigrationPolicy,
        "media" => n.Politics.MediaControl,
        _ => 0,
    };

    public static bool DemandMet(DemandDef d, double baseline, double now) => d.Kind switch
    {
        "ban_coal" => now >= 1,
        _ => d.Amount >= 0 ? now >= baseline + d.Amount - 1e-9 : now <= baseline + d.Amount + 1e-9,
    };

    /// <summary>Distance between two map provinces in km (great circle).</summary>
    public static double DistanceKm(MapData map, int a, int b)
    {
        if (a <= 0 || b <= 0) return 20000;
        var pa = map.Province(a);
        var pb = map.Province(b);
        double r = Math.PI / 180;
        double dLat = (pb.Lat - pa.Lat) * r, dLon = (pb.Lon - pa.Lon) * r;
        double h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(pa.Lat * r) * Math.Cos(pb.Lat * r) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * 6371 * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    /// <summary>Yearly chance a leader of this age dies (Gompertz).</summary>
    public static double DeathChance(PoliticsParams p, int age) => Math.Min(1, p.LeaderDeathA * Math.Exp(p.LeaderDeathB * Math.Max(0, age - 20)));

    public static string GovernmentName(PoliticsCatalog cat, NationState n) => cat.Governments[n.Politics.Government].Name;
}

/// <summary>Index of the coal plant type (-1 if none), cached per content set.</summary>
public readonly record struct EnergyCatalogLookup(int Coal)
{
    public static EnergyCatalogLookup For(Content.ContentDatabase content) => new(Energy.EnergyCatalog.For(content).IndexOf("coal"));
}
