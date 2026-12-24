using System.Runtime.CompilerServices;
using Meridian.Sim.Content;
using Meridian.Sim.Military;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.Trade;

public enum IndustrySector { ConsumerGoods, Semiconductors, Medicine }
public enum EmploymentPolicy { None, Retraining, BasicIncome }
public sealed record Factory(IndustrySector Sector, int Host, double Value);

public sealed class WorkforceState
{
    public List<Factory> Abroad { get; set; } = new();
    public EmploymentPolicy Policy { get; set; }
    public double Pending { get; set; }
    public double Spending { get; set; }
    public double Savings { get; set; }
    public double Investment { get; set; }
    public double HostBoost { get; set; }
    public double Unemployment { get; set; }
    public double JobShare { get; set; }
    public double Labor { get; set; }
    public double Unrest { get; set; }
    public int ExitMonths { get; set; }
    public double GrowthPenalty { get; set; }
    public int AutomationYear { get; set; }
    public int Opened { get; set; }
    public int Returned { get; set; }
    public int AutomatedReturns { get; set; }
}

/// <summary>Annual contract values in billions. Move charges settle once at the next monthly budget.</summary>
public sealed class WorkforceSystem : ISimSystem
{
    public string Name => "workforce";

    private static readonly ConditionalWeakTable<ContentDatabase, Dictionary<string, double>> Rates = new();

    internal static double Rate(Simulation sim, string key)
    {
        var rates = Rates.GetOrCreateValue(sim.Content);
        lock (rates)
        {
            if (!rates.TryGetValue(key, out double value))
                rates[key] = value = sim.Content.Defines.GetDouble("workforce." + key);
            return value;
        }
    }
    internal static bool Rival(NationState n, NationState h) => n.Rivals.Contains(h.Id) || h.Rivals.Contains(n.Id);

    private static double Margin(Simulation sim, NationState n, NationState h)
    {
        var s = sim.State;
        if (!h.Exists || n.Economy.GdpPerCapita <= 0 || MilitaryModel.AtWar(s, n.Id, h.Id) ||
            Brakes.Has(s, n.Id, h.Id, "embargo") || Brakes.Has(s, h.Id, n.Id, "embargo")) return 0;
        double distance = TradeRoutes.For(sim).CostBetween(n.Id, h.Id);
        return double.IsFinite(distance) ? Math.Max(0, Rate(sim, "saving_rate") *
            (1 - h.Economy.GdpPerCapita / n.Economy.GdpPerCapita) - distance * Rate(sim, "freight_per_km")) : 0;
    }

    internal static IEnumerable<(NationState Host, double Value, double Saving)> Offers(Simulation sim, NationState n)
    {
        var e = n.Economy;
        if (e.Tier is not (2 or 3) || e.Automation || e.DefaultMonthsLeft > 0) yield break;
        double share = e.Manufacturing * Rate(sim, "sector_share"), limit = Rate(sim, "host_limit");
        foreach (var h in sim.State.Nations)
        {
            if (!h.Exists || h.Economy.Tier > 1 || h.Id == n.Id) continue;
            double value = Math.Min(share, h.Economy.Gdp * limit);
            double saving = value * Margin(sim, n, h);
            if (saving > 0) yield return (h, value, saving);
        }
    }

    internal static void Open(Simulation sim, NationState n, Factory f)
    {
        var w = n.Economy.Workforce;
        w.Abroad.Add(f);
        w.Opened++;
        w.Pending += f.Value * Rate(sim, "setup");
        sim.State.EconomyRevision++;
    }

    internal static double ReturnCost(Simulation sim, NationState n, Factory f) =>
        f.Value * Rate(sim, n.Economy.Automation ? "automated_cost" : "return_cost");

    internal static void Return(Simulation sim, NationState n, Factory f)
    {
        var w = n.Economy.Workforce;
        w.Abroad.Remove(f);
        w.Pending += ReturnCost(sim, n, f);
        w.Returned++;
        if (n.Economy.Automation)
        {
            w.AutomatedReturns++;
            sim.State.Nation(f.Host).Economy.Workforce.ExitMonths = sim.Content.Defines.GetInt("workforce.exit_months");
        }
        sim.State.EconomyRevision++;
    }

    private static void Review(Simulation sim, NationState n)
    {
        var s = sim.State;
        var e = n.Economy;
        var w = e.Workforce;
        if (e.Automation)
            w.Policy = w.Unemployment > Rate(sim, "policy_threshold") ? EmploymentPolicy.Retraining : EmploymentPolicy.None;
        else if (n.Tech.Era >= Ages.AgeRules.Ai)
            w.Policy = w.Unemployment > Ages.AgeCatalog.For(sim.Content).Jobs.AiPolicyAt ? EmploymentPolicy.Retraining : w.Unemployment < Rate(sim, "policy_threshold") ? EmploymentPolicy.None : w.Policy;
        var risk = w.Abroad.FirstOrDefault(f => f.Sector != IndustrySector.ConsumerGoods && Rival(n, s.Nation(f.Host)));
        if (risk != null) { Return(sim, n, risk); return; }
        if (s.Clock.Date.Month != n.Id % 12 + 1) return;
        var exit = w.Abroad.FirstOrDefault(f => e.Automation || Margin(sim, n, s.Nation(f.Host)) <= 0);
        if (exit != null) { Return(sim, n, exit); return; }
        foreach (var sector in Enum.GetValues<IndustrySector>())
        {
            if (w.Abroad.Any(f => f.Sector == sector)) continue;
            double setup = Rate(sim, "setup");
            var best = Offers(sim, n).Where(x => !Rival(n, x.Host))
                .Select(x => (Offer: x, Value: new Utility(x.Saving, x.Value * setup)))
                .Where(x => x.Value.Score > 0).OrderByDescending(x => x.Value.Score).FirstOrDefault();
            if (best.Offer.Host != null)
            {
                Open(sim, n, new Factory(sector, best.Offer.Host.Id, best.Offer.Value));
                sim.Ai.Record(n.Id, "Workforce", $"Invest in {best.Offer.Host.Name}", "Savings after setup cost", best.Value);
            }
            break;
        }
    }

    internal static double PolicyCost(Simulation sim, NationState n, EmploymentPolicy policy) =>
        policy == EmploymentPolicy.None ? 0 : n.Economy.Gdp / 12 *
            Rate(sim, policy == EmploymentPolicy.Retraining ? "training_cost" : "income_cost");

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        double D(string key) => Rate(sim, key);
        var ages = Ages.AgeCatalog.For(sim.Content);
        foreach (var n in s.Nations)
        {
            var e = n.Economy;
            var w = e.Workforce;
            w.Investment = 0;
            if (!n.Exists) { w.Abroad.Clear(); continue; }
            w.Abroad.RemoveAll(f => !s.Nation(f.Host).Exists);
            if (e.Automation && w.AutomationYear == 0)
            {
                w.AutomationYear = s.Clock.Date.Year;
                w.Unemployment = D("displacement");
            }
            if (!s.IsHuman(n.Id)) Review(sim, n);
        }
        // All orders settle before either side accounts for employment, independent of nation order.
        foreach (var n in s.Nations)
        {
            var w = n.Economy.Workforce;
            w.Savings = 0;
            foreach (var f in w.Abroad)
            {
                var h = s.Nation(f.Host);
                double margin = Margin(sim, n, h);
                if (margin <= 0) continue;
                double value = Math.Min(f.Value, n.Economy.Manufacturing * D("sector_share"));
                h.Economy.Workforce.Investment += value;
                w.Savings += value * margin;
            }
        }
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            var e = n.Economy;
            var w = e.Workforce;
            w.HostBoost = e.Gdp > 0 ? Math.Min(D("sector_share"), w.Investment / e.Gdp) : 0;
            if (w.HostBoost > 0 && n.Capital > 0 && s.Province(n.Capital).Owner == n.Id)
                s.Province(n.Capital).Industry += w.HostBoost * D("industry");
            w.GrowthPenalty = w.ExitMonths > 0 ? D("exit_penalty") : 0;
            if (w.ExitMonths > 0) w.ExitMonths--;
            // Default freezes benefits and defers relocation bills until credit returns.
            bool funded = e.DefaultMonthsLeft == 0 && e.Gdp > 0;
            var policy = funded ? w.Policy : EmploymentPolicy.None;
            w.Spending = funded ? w.Pending + PolicyCost(sim, n, policy) : 0;
            if (funded) w.Pending = 0;
            w.Unemployment += Ages.AgeRules.JobLoss(ages, n);
            w.Unemployment *= 1 - D(policy == EmploymentPolicy.Retraining ? "retraining" : "recovery");
            double hardship = w.Unemployment * (policy == EmploymentPolicy.BasicIncome ? 1 - D("income_relief") : 1);
            w.Unrest = hardship * D("unrest") * e.Path.JobUnrest;
            double lost = e.Gdp > 0 && !e.Automation ? w.Abroad.Sum(f => f.Value) / e.Gdp : 0;
            w.JobShare = D("jobs") * (w.HostBoost - Math.Min(lost, D("sector_share")));
            w.Labor = (w.JobShare - hardship) * D("labor");
        }
    }
}
