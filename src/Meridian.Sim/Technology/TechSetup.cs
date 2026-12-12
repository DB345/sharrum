using Meridian.Sim.Trade;

namespace Meridian.Sim.Technology;

/// <summary>
/// The 1999 technology of every nation: rich nations know everything anchored up to 1999, poorer ones lag up to
/// tech.start_lag_years. The modifiers of these techs become each nation's reference, so the calibrated 1999
/// economy is unchanged and later techs count as gains.
/// </summary>
public static class TechSetup
{
    public static void Initialize(Simulation sim)
    {
        var s = sim.State;
        var cat = TechCatalog.For(sim.Content);
        var p = TechParams.For(sim.Content);
        int goods = GoodsCatalog.For(sim.Content).Count;
        int branches = cat.Branches.Count;
        int today = s.Clock.Date.DayNumber;
        double startYear = s.Clock.Date.Year;

        foreach (var n in s.Nations)
        {
            var nt = n.Tech;
            nt.Known = new bool[cat.Count];
            nt.Progress = new double[branches];
            nt.Target = Enumerable.Repeat(-1, branches).ToArray();
            nt.Focus = Enumerable.Repeat(1.0 / branches, branches).ToArray();
            double cutoff = startYear - p.StartLagYears * (1 - n.Economy.Modernization);
            // Anchors are ordered along prerequisites, so a cutoff by year keeps every known tech's prerequisites known.
            foreach (var t in cat.Techs) nt.Known[t.Index] = t.Year <= cutoff;

            var rng = s.Rng.Derive(0x7EC0_0000UL + (ulong)n.Id);
            nt.Bias = new double[branches];
            for (int b = 0; b < branches; b++) nt.Bias[b] = Math.Exp(p.AiBiasSpread * (2 * rng.NextDouble() - 1));
            nt.Generosity = rng.NextDouble();

            TechModel.Recompute(cat, goods, s, n);
            nt.Start = Copy(nt.Effects);
            TechModel.Push(nt, n.Economy);
            nt.Era = TechModel.Era(cat, p, nt);
            nt.EraDay = today;
        }

        var w = s.Tech;
        w.EraReached = new int[cat.Eras.Count];
        foreach (var n in s.Nations)
            for (int e = 0; e <= n.Tech.Era; e++)
                if (w.EraReached[e] == 0) w.EraReached[e] = (int)startYear;
        TechModel.RefreshAdoption(cat, s);
        foreach (var n in s.Nations)
            if (n.Exists && n.Id != s.PlayerNation) TechAiSystem.SetFocus(sim, n.Id);
    }

    public static TechModifiers Copy(TechModifiers m) => new()
    {
        Output = (double[])m.Output.Clone(),
        Research = m.Research,
        Extraction = m.Extraction,
        Transition = m.Transition,
        Efficiency = (double[])m.Efficiency.Clone(),
        Mortality = m.Mortality,
        Stability = m.Stability,
        TaxEfficiency = m.TaxEfficiency,
        Military = (double[])m.Military.Clone(),
        Automation = m.Automation,
        PowerDemand = m.PowerDemand,
        GridFlex = m.GridFlex,
        Transmission = m.Transmission,
        PlantCost = (double[])m.PlantCost.Clone(),
        PlantUnlocked = (bool[])m.PlantUnlocked.Clone(),
    };
}
