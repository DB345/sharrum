using Meridian.Sim.Affairs;
using Meridian.Sim.Military;
using Meridian.Sim.Systems;

namespace Meridian.Sim.Industry;

/// <summary>
/// AI industrial investment, staggered by nation id. Each review scores every industry on actual national needs:
/// the gap between capacity and requirements, strategic dependence on foreign inputs (more if a rival supplies them),
/// war needs for equipment industries and profitability. The best need above the threshold gets the largest affordable
/// public plant; a domestic corporation builds instead when the treasury is tight. Policy follows the economic model,
/// with targeted subsidies when strategic dependence is high.
/// </summary>
public sealed class IndustryAiSystem : ISimSystem
{
    public string Name => "industry_ai";

    public void OnMonth(Simulation sim)
    {
        var cat = IndustryCatalog.For(sim.Content);
        if (!cat.Present) return;
        var r = cat.Rules;
        var s = sim.State;
        int month = s.Clock.Date.Year * 12 + s.Clock.Date.Month;
        foreach (var (id, ni) in s.Industry.Nations)
        {
            var n = s.Nation(id);
            if (!Departments.Runs(s, n, Departments.Industry)) continue;
            if ((month + ni.AiNextReview) % Math.Max(1, r.AiReviewMonths) != 0) continue;
            Review(sim, cat, n, ni);
        }
    }

    public static (int Industry, double Score) BestNeed(Simulation sim, IndustryCatalog cat, World.NationState n, NationIndustry ni)
    {
        var r = cat.Rules;
        bool war = MilitaryModel.AtWar(sim.State, n.Id) || Departments.Arming(n, Departments.Industry);
        var pipeline = new double[cat.Count];
        foreach (var p in ni.Projects) pipeline[p.Industry] += p.Capacity;
        int best = -1;
        double bestScore = 0;
        for (int i = 0; i < cat.Count; i++)
        {
            var d = cat.Industries[i];
            var l = ni.Lines[i];
            if (l.Required <= 0) continue;
            // Nothing is worth building where plants already stand idle, unless a war needs them.
            bool enough = l.Capacity + l.Pipeline + pipeline[i] >= l.Required * (r.Headroom + (d.Good >= 0 ? r.ExportRoom : 0));
            if (enough && !(war && d.Equipment >= 0 && l.Fill < 0.95)) continue;
            double gap = Math.Max(0, l.Required * r.Headroom - l.Capacity - l.Pipeline - pipeline[i]) / l.Required;
            double strategic = d.Strategic && l.ImportShare > r.DependenceThreshold
                ? l.ImportShare * (l.Supplier > 0 && n.Rivals.Contains(l.Supplier) ? 1.5 : 1) : 0;
            // Strategic dependence is only fixed by making the input at home: only industries that make a good can answer it.
            if (d.Good < 0) strategic *= 0.25;
            double warNeed = war && d.Equipment >= 0 ? 1 - l.Fill + 0.25 : 0;
            double profit = Math.Max(0, l.Margin);
            double score = r.AiGapWeight * gap + r.AiStrategicWeight * strategic + r.AiWarWeight * warNeed + r.AiProfitWeight * profit;
            if (score > bestScore) { bestScore = score; best = i; }
        }
        return (best, bestScore);
    }

    /// <summary>
    /// Keeps open what the nation cannot do without: strategic industries, and in state-led economies any industry with real customers.
    /// Industries that are merely too large are left to shrink.
    /// </summary>
    private static void Rescue(Simulation sim, IndustryCatalog cat, World.NationState n, NationIndustry ni)
    {
        var r = cat.Rules;
        var e = n.Economy;
        double room = e.DefaultMonthsLeft == 0 && e.Austerity <= 0 && e.DebtRatio < r.AiDebtLimit && !Departments.Saving(n, Departments.Industry) ? e.Gdp * r.AiRescueShare / 12 : 0;
        for (int i = 0; i < cat.Count; i++)
        {
            var (d, l) = (cat.Industries[i], ni.Lines[i]);
            bool needed = l.Capacity < l.Required * r.Headroom && (d.Strategic || ni.Policy == IndustrialPolicy.StateLed);
            double cost = IndustryModel.RescueCost(r, d, l);
            bool want = needed && cost <= room && (l.Rescue || l.Closing);
            if (want) room -= cost;
            if (want == l.Rescue) continue;
            new IndustryRescueCommand { Nation = n.Id, Industry = d.Id, On = want }.Apply(sim);
            Departments.Note(sim, n, Departments.Industry, want ? $"Paying to keep {d.Name.ToLowerInvariant()} open." : $"Stopped paying to keep {d.Name.ToLowerInvariant()} open.");
        }
    }

    private static void Review(Simulation sim, IndustryCatalog cat, World.NationState n, NationIndustry ni)
    {
        var r = cat.Rules;
        var e = n.Economy;
        // Policy: free markets subsidise only when strategically exposed; state-directed economies lead.
        double exposure = 0;
        for (int i = 0; i < cat.Count; i++) if (cat.Industries[i].Strategic) exposure = Math.Max(exposure, ni.Lines[i].ImportShare);
        var policy = n.Politics.EconomicModel == 2 ? IndustrialPolicy.StateLed
            : exposure > r.DependenceThreshold && e.Balance >= 0 ? IndustrialPolicy.Targeted
            : n.Politics.EconomicModel == 0 ? IndustrialPolicy.Market : IndustrialPolicy.Targeted;
        var setPolicy = new IndustryPolicyCommand { Nation = n.Id, Policy = policy };
        if (setPolicy.Validate(sim) == null) setPolicy.Apply(sim);

        Rescue(sim, cat, n, ni);
        var (best, score) = BestNeed(sim, cat, n, ni);
        double thrift = Math.Clamp(1 - 0.5 * e.AiThrift, 0.3, 1.2);
        if (best < 0 || score * thrift < r.AiMinScore) return;
        string industry = cat.Industries[best].Id;
        bool fiscalRoom = !Departments.Saving(n, Departments.Industry) && e.Treasury > e.Gdp * r.AiTreasuryBuffer * Departments.Reserve(sim, n, Departments.Industry) && e.DebtRatio < r.AiDebtLimit && e.DefaultMonthsLeft == 0 && e.Austerity <= 0;
        double monthlyLimit = e.Gdp * r.AiSpendShare / 12;
        if (fiscalRoom)
        {
            for (int size = r.ProjectSteps.Length - 1; size >= 0; size--)
            {
                var cmd = new IndustryInvestCommand { Nation = n.Id, Industry = industry, Size = size };
                var q = IndustryActions.Price(sim, n.Id, industry, size, 0);
                if (q == null || q.Problem != null || q.Instalment > monthlyLimit) continue;
                if (cmd.Validate(sim) != null) continue;
                cmd.Apply(sim);
                Departments.Note(sim, n, Departments.Industry, $"Ordered a public plant: {cat.Industries[best].Name}.");
                sim.Ai.Record(n.Id, "industry", $"Build {industry}", "Largest national industrial need", new Utility(score));
                return;
            }
        }
        // Otherwise ask the wealthiest domestic corporation to build the smallest plant.
        foreach (var c in sim.State.Corporations.Corporations.Where(c => c.Home == n.Id).OrderByDescending(c => c.Wealth).ThenBy(c => c.Id))
        {
            var cmd = new IndustryInvestCommand { Nation = n.Id, Industry = industry, Size = 0, Corporation = c.Id };
            if (cmd.Validate(sim) != null) continue;
            cmd.Apply(sim);
            Departments.Note(sim, n, Departments.Industry, $"{c.Name} will build a plant: {cat.Industries[best].Name}.");
            sim.Ai.Record(n.Id, "industry", $"Corporate {industry}", "Treasury tight; domestic firm builds", new Utility(score));
            return;
        }
    }
}
