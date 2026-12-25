using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Technology;

/// <summary>
/// Technology formulas: research points, costs (anchor year, catch-up), availability, eras and the effects of what
/// a nation knows. Pure functions shared by the systems, the AI and the tooltips.
/// </summary>
public static class TechModel
{
    public const int RecentCap = 12;

    public static double Year(GameState s) => s.Clock.Date.Year + (s.Clock.Date.Month - 1) / 12.0;

    /// <summary>Human-capital factor on research: average development relative to the reference, clamped.</summary>
    public static double HumanCapitalFactor(TechParams p, NationEconomy e)
        => Math.Clamp(Math.Pow(Math.Max(e.AverageDevelopment, 1e-6) / p.HcReference, p.HcExponent), p.HcFactorMin, p.HcFactorMax);

    /// <summary>Research spending in billions per year (the research budget slider, after forced cuts).</summary>
    public static double ResearchSpending(NationEconomy e) => Math.Max(0, e.Gdp * e.Research * (1 - e.Austerity));

    /// <summary>Research points per year, with the reasons (multiplicative factors).</summary>
    public static (double Points, List<BreakdownLine> Lines) ResearchPoints(TechParams p, NationState n)
    {
        var e = n.Economy;
        double spend = ResearchSpending(e);
        double basePts = spend > 0 ? p.RpScale * Math.Pow(spend, p.RpSizeExponent) : 0;
        double hc = HumanCapitalFactor(p, e);
        double mods = 1 + n.Tech.Effects.Research;
        var lines = new List<BreakdownLine>
        {
            new($"Research budget ({EconomyPresentation.Money(spend)}/yr)", basePts),
            new("× Human capital", hc),
            new("× Technology and projects", mods),
        };
        double pol = e.PoliticsResearch;
        if (pol != 1) lines.Add(new("× Government and leader", pol));
        double dip = e.DiplomacyResearch;
        if (dip != 1) lines.Add(new("× Research agreements, unions and tech race", dip));
        double path = n.Tech.Path.Research;
        if (path != 1) lines.Add(new("× " + n.Tech.Path.Name, path));
        if (e.ResearchBonus>0) lines.Add(new("× Universities, cabinet and grants", 1+e.ResearchBonus));
        return (basePts * hc * mods * pol * dip * path * (1+e.ResearchBonus), lines);
    }

    /// <summary>Cost at the anchor year, before penalties and discounts.</summary>
    public static double AnchorCost(TechParams p, TechDef t) => p.BaseCost * t.Cost * Math.Exp(p.CostGrowth * (t.Year - 1999));

    /// <summary>Research cost now, with its factors: ahead of the anchor costs more, behind it less, and less again the more of the world has it.</summary>
    public static (double Cost, List<BreakdownLine> Lines) Cost(TechParams p, TechWorld w, TechDef t, double year)
    {
        double c = AnchorCost(p, t);
        var lines = new List<BreakdownLine> { new($"Base (anchored {t.Year})", c) };
        double delta = t.Year - year;
        if (delta > 0)
        {
            double k = Math.Pow(1 + p.AheadRate, delta);
            lines.Add(new($"× Ahead of its time ({delta:0} years)", k));
            c *= k;
        }
        else if (delta < 0)
        {
            double k = 1 - p.BehindMax * Math.Min(1, -delta / p.BehindYears);
            lines.Add(new($"× Established technology ({-delta:0} years old)", k));
            c *= k;
        }
        double share = w.Adoption.Length > t.Index ? w.Adoption[t.Index] : 0;
        if (share > 0)
        {
            double k = 1 - p.CatchupMax * share;
            lines.Add(new($"× Catch-up (nations with {share:P0} of world GDP have it)", k));
            c *= k;
        }
        return (c, lines);
    }

    public static double CostValue(TechParams p, TechWorld w, TechDef t, double year) => Cost(p, w, t, year).Cost;

    public static bool Available(TechDef t, NationTech nt)
    {
        if (nt.Known[t.Index]) return false;
        if (nt.NoClimateSolutions && t.Id is "e_carbon_capture" or "e_fusion_research" or "e_commercial_fusion") return false;
        foreach (var r in t.Requires) if (!nt.Known[r]) return false;
        return true;
    }

    /// <summary>The cheapest available tech of a branch (ties: earlier anchor, then id), or -1.</summary>
    public static int CheapestAvailable(TechCatalog cat, TechParams p, TechWorld w, NationTech nt, int branch, double year)
    {
        int best = -1;
        double bestCost = double.MaxValue;
        foreach (var i in cat.Branches[branch].Techs)
        {
            var t = cat.Techs[i];
            if (!Available(t, nt)) continue;
            double c = CostValue(p, w, t, year);
            if (c < bestCost - 1e-12) { bestCost = c; best = i; }
        }
        return best;
    }

    /// <summary>What a branch is researching now: the chosen target if it is still available, else the cheapest.</summary>
    public static int CurrentTarget(TechCatalog cat, TechParams p, TechWorld w, NationTech nt, int branch, double year)
    {
        int t = nt.Target[branch];
        if (t >= 0 && t < cat.Count && cat.Techs[t].Branch == branch && Available(cat.Techs[t], nt)) return t;
        return CheapestAvailable(cat, p, w, nt, branch, year);
    }

    /// <summary>
    /// The era a nation is in: it enters each era once it knows era_share of the techs anchored in the era before
    /// (for the second era, of everything anchored before it), one era at a time.
    /// </summary>
    public static int Era(TechCatalog cat, TechParams p, NationTech nt)
    {
        int era = 0;
        for (int e = 1; e < cat.Eras.Count; e++)
        {
            int from = e == 1 ? int.MinValue : cat.Eras[e - 1].Start, to = cat.Eras[e].Start, total = 0, known = 0;
            foreach (var t in cat.Techs)
            {
                if (t.Year < from || t.Year >= to) continue;
                total++;
                if (nt.Known[t.Index]) known++;
            }
            if (total > 0 && known >= p.EraShare * total) era = e;
            else break;
        }
        return era;
    }

    /// <summary>Rebuilds a nation's modifiers from its techs and the completed world projects it belongs to, and pushes them to the economy.</summary>
    public static void Recompute(TechCatalog cat, int goods, GameState s, NationState n)
    {
        var nt = n.Tech;
        var m = New(cat, goods);
        int count = 0;
        for (int i = 0; i < cat.Count; i++)
        {
            if (i >= nt.Known.Length || !nt.Known[i]) continue;
            count++;
            foreach (var e in cat.Techs[i].Effects) m.Add(e);
        }
        foreach (var wp in s.Tech.Projects)
            if (wp.Completed && wp.Members.Contains(n.Id))
                foreach (var e in cat.Projects[wp.Project].Effects) m.Add(e, wp.Leader == n.Id ? 1 + TechParams.For(cat.Content).ProjectLeadBonus : 1);
        Ages.AgeRules.AddEffects(Ages.AgeCatalog.For(cat.Content), s, n, m);
        Ideas.NationalIdeas.AddEffects(Ideas.IdeasCatalog.For(cat.Content), n, m);
        Ideas.Ambitions.AddEffects(Ideas.AmbitionCatalog.For(cat.Content), n, m);
        Ideas.Focuses.AddEffects(Ideas.FocusCatalog.For(cat.Content), n, m);
        nt.Effects = m;
        nt.KnownCount = count;
        nt.Path = Ideas.AutomatedPaths.Active(Ideas.AutomatedPathCatalog.For(cat.Content), n);
        Push(nt, n.Economy);
    }

    public static TechModifiers New(TechCatalog cat, int goods) => new()
    {
        Output = new double[TechCatalog.Sectors.Length],
        Efficiency = new double[goods],
        Military = new double[cat.MilitaryKinds.Count],
        PlantCost = new double[cat.PlantIds.Count],
        PlantUnlocked = new bool[cat.PlantIds.Count],
    };

    /// <summary>Copies the economy-facing factors (relative to the 1999 techs) onto the nation's economy.</summary>
    public static void Push(NationTech nt, NationEconomy e)
    {
        e.TechFactor = new SectorOutput(OutputFactor(nt, 0), 1, OutputFactor(nt, 1), OutputFactor(nt, 2), OutputFactor(nt, 3)).Times(new SectorOutput(nt.Path.Output[0], 1, nt.Path.Output[1], nt.Path.Output[2], nt.Path.Output[3]));
        e.Path = nt.Path;
        e.MortalityFactor = Ratio(1 - Math.Min(0.8, nt.Effects.Mortality), 1 - Math.Min(0.8, nt.Start.Mortality));
        e.TechTaxEfficiency = nt.Effects.TaxEfficiency - nt.Start.TaxEfficiency;
        e.TechStability = nt.Effects.Stability - nt.Start.Stability;
        e.Automation = nt.Effects.Automation;
    }

    private static double Ratio(double a, double b) => b > 0 ? a / b : 1;

    public static double OutputFactor(NationTech nt, int sector)
        => Ratio(1 + nt.Effects.Output[sector], 1 + (nt.Start.Output.Length > sector ? nt.Start.Output[sector] : 0));

    /// <summary>Energy transition progress since the nation's 1999 techs (0..1).</summary>
    public static double Transition(NationTech nt) => Math.Clamp(nt.Effects.Transition - nt.Start.Transition, 0, 1);

    /// <summary>Demand for a good relative to 1999 from efficiency techs (1 = no change).</summary>
    public static double Efficiency(NationTech nt, int good)
    {
        double now = good < nt.Effects.Efficiency.Length ? nt.Effects.Efficiency[good] : 0;
        double start = good < nt.Start.Efficiency.Length ? nt.Start.Efficiency[good] : 0;
        return Ratio(1 - Math.Min(0.9, now), 1 - Math.Min(0.9, start));
    }

    /// <summary>Deposit potential relative to 1999 from extraction techs.</summary>
    public static double Extraction(NationTech nt) => Ratio(1 + nt.Effects.Extraction, 1 + nt.Start.Extraction) * nt.Path.Extraction;

    /// <summary>Adds a tech to a nation, logs how it came and rebuilds the nation's modifiers.</summary>
    public static void Learn(Simulation sim, int nation, int tech, TechSource source, int other = 0)
    {
        var s = sim.State;
        var n = s.Nation(nation);
        var nt = n.Tech;
        if (nt.Known[tech]) return;
        nt.Known[tech] = true;
        var cat = TechCatalog.For(sim.Content);
        int branch = cat.Techs[tech].Branch;
        if (nt.Target[branch] == tech) nt.Target[branch] = -1;
        nt.Recent.Add(new TechEvent { Tech = tech, Day = s.Clock.Date.DayNumber, Source = source, Other = other });
        if (nt.Recent.Count > RecentCap) nt.Recent.RemoveAt(0);
        Recompute(cat, GoodsCatalog.For(sim.Content).Count, s, n);
        s.EconomyRevision++;
    }

    /// <summary>Refreshes each tech's adoption share (share of world GDP held by nations that know it).</summary>
    public static void RefreshAdoption(TechCatalog cat, GameState s)
    {
        var w = s.Tech;
        if (w.Adoption.Length != cat.Count) w.Adoption = new double[cat.Count];
        Array.Clear(w.Adoption);
        double world = 0;
        foreach (var n in s.Nations)
        {
            if (!n.Exists || n.Economy.Gdp <= 0 || n.Tech.Known.Length != cat.Count) continue;
            world += n.Economy.Gdp;
            for (int i = 0; i < cat.Count; i++) if (n.Tech.Known[i]) w.Adoption[i] += n.Economy.Gdp;
        }
        if (world > 0) for (int i = 0; i < cat.Count; i++) w.Adoption[i] /= world;
    }

    /// <summary>
    /// Share of research points each branch actually gets: the focus of branches with something to research, renormalised
    /// (finished or blocked branches pass their share on; with no focus anywhere useful, it is split evenly).
    /// </summary>
    public static double[] EffectiveFocus(TechCatalog cat, TechParams p, TechWorld w, NationTech nt, double year)
    {
        int nb = cat.Branches.Count;
        var f = new double[nb];
        int active = 0;
        double sum = 0;
        for (int b = 0; b < nb; b++)
        {
            if (CurrentTarget(cat, p, w, nt, b, year) < 0) { f[b] = -1; continue; }
            active++;
            sum += nt.Focus[b];
        }
        for (int b = 0; b < nb; b++)
            f[b] = f[b] < 0 ? 0 : sum > 0 ? nt.Focus[b] / sum : 1.0 / active;
        return f;
    }

    /// <summary>Years the nation's research is behind the calendar: the mean lag of the techs anchored in the past that it lacks.</summary>
    public static double YearsBehind(TechCatalog cat, NationTech nt, double year)
    {
        double lag = 0;
        int missing = 0;
        foreach (var t in cat.Techs)
        {
            if (t.Year > year || nt.Known[t.Index]) continue;
            lag += year - t.Year;
            missing++;
        }
        return missing == 0 ? 0 : lag / missing;
    }
}
