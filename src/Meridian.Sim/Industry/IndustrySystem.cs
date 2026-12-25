using Meridian.Sim.Cabinet;
using Meridian.Sim.Corporations;
using Meridian.Sim.Military;
using Meridian.Sim.Presentation;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.Industry;

/// <summary>
/// Monthly industrial economy, run after government programs and before GDP and the budget:
/// 1. requirements from raw manufacturing and the development-tilted industry mix;
/// 2. availability from inputs (market shortages and upstream industries), labour, electricity, infrastructure and war damage;
/// 3. output, utilization, fill, margins, import dependence and the binding bottleneck;
/// 4. war destruction, depreciation, private capital (delayed by build time) and public projects (paid in instalments);
/// 5. public spending (instalments, upkeep, subsidies) and dividends for the budget; the manufacturing factor for GDP.
/// Nations are processed in id order and industries in content order (inputs always come earlier).
/// </summary>
public sealed class IndustrySystem : ISimSystem, IPresentationSource
{
    public string Name => "industry";

    /// <summary>Warns when a real part of an industry is closing (small trims go to the monthly record only).</summary>
    public IEnumerable<Alert> Alerts(PresentationContext ctx)
    {
        var cat = IndustryCatalog.For(ctx.Sim.Content);
        if (ctx.Nation <= 0 || !cat.Present || !ctx.Sim.State.Industry.Nations.TryGetValue(ctx.Nation, out var ni)) yield break;
        var names = cat.Industries.Where((d, i) => ni.Lines[i].Closing && !ni.Lines[i].Rescue && ni.Lines[i].Distress > cat.Rules.CloseFrom + 0.05).Select(d => d.Name.ToLowerInvariant()).ToList();
        if (names.Count > 0)
            yield return new Alert("plants_closing", AlertSeverity.Warning, "Factories are closing",
                $"In trouble: {string.Join(", ", names)}. See why, or pay to keep them open, in Factories (F2).", TargetNation: ctx.Nation);
    }

    /// <summary>Creates industrial records for every nation from current economic figures (new games and older saves).</summary>
    public static void Initialize(Simulation sim)
    {
        var cat = IndustryCatalog.For(sim.Content);
        if (!cat.Present) return;
        var owned = WorldSetup.ProvincesByOwner(sim.State);
        foreach (var n in sim.State.Nations)
            if (n.Exists && owned[n.Id].Count > 0 && !sim.State.Industry.Nations.ContainsKey(n.Id))
                Setup(sim, cat, n, owned[n.Id]);
    }

    public static NationIndustry Setup(Simulation sim, IndustryCatalog cat, NationState n, List<int> provinces)
    {
        var r = cat.Rules;
        var ni = new NationIndustry
        {
            Policy = n.Politics.EconomicModel switch { 0 => IndustrialPolicy.Market, 2 => IndustrialPolicy.StateLed, _ => IndustrialPolicy.Targeted },
            AiNextReview = n.Id % Math.Max(1, r.AiReviewMonths),
        };
        double stateShare = IndustryModel.Lerp(r.StartStateShareLow, r.StartStateShareHigh, n.Economy.Modernization)
            + (ni.Policy == IndustrialPolicy.StateLed ? 0.3 : 0);
        foreach (var d in cat.Industries) ni.Lines.Add(new IndustryLine { StateShare = Math.Clamp(stateShare, 0, 1) });
        Requirements(cat, n, ni);
        foreach (var l in ni.Lines) l.Capacity = l.Required * r.Headroom;
        Settle(sim, cat, n, ni, provinces, destroy: false);
        foreach (var l in ni.Lines) l.Baseline = l.Required > 0 ? l.Capacity / l.Required : 1;
        ni.BaselineFill = Math.Max(0.05, IndustryModel.Fill(cat, ni));
        sim.State.Industry.Nations[n.Id] = ni;
        return ni;
    }

    public void OnMonth(Simulation sim)
    {
        var cat = IndustryCatalog.For(sim.Content);
        if (!cat.Present) return;
        var state = sim.State;
        var owned = WorldSetup.ProvincesByOwner(state);
        var r = cat.Rules;
        foreach (var n in state.Nations)
        {
            var ids = owned[n.Id];
            if (!n.Exists || ids.Count == 0)
            {
                n.Economy.SpendIndustry = 0; n.Economy.IndustryRevenue = 0;
                continue;
            }
            if (!state.Industry.Nations.TryGetValue(n.Id, out var ni)) ni = Setup(sim, cat, n, ids);
            Requirements(cat, n, ni);
            Settle(sim, cat, n, ni, ids, destroy: true);
            Invest(sim, cat, n, ni);
            var e = n.Economy;
            e.IndustryOutput = IndustryModel.OutputFactor(r, IndustryModel.Fill(cat, ni), ni.BaselineFill);
            e.SpendIndustry = ni.PublicSpending;
            e.IndustryRevenue = ni.Dividends;
        }
        // Nations that no longer exist keep no industry.
        foreach (var id in state.Industry.Nations.Keys.ToList())
            if (!state.Nation(id).Exists) state.Industry.Nations.Remove(id);
        state.Industry.Revision++;
    }

    public static void Requirements(IndustryCatalog cat, NationState n, NationIndustry ni)
    {
        var r = cat.Rules;
        double raw = IndustryModel.RawManufacturing(n.Economy);
        var weights = cat.Industries.Select(d => IndustryModel.Weight(d, n)).ToArray();
        double total = weights.Sum();
        for (int i = 0; i < cat.Count; i++)
            ni.Lines[i].Required = total > 0 ? raw * r.Coverage * weights[i] / total : 0;
    }

    /// <summary>Availability, output and the figures derived from them. With <paramref name="destroy"/>, war damage also destroys capacity.</summary>
    public static void Settle(Simulation sim, IndustryCatalog cat, NationState n, NationIndustry ni, List<int> provinces, bool destroy)
    {
        var r = cat.Rules;
        var state = sim.State;
        var e = n.Economy;
        var t = n.Trade;
        // Where industry sits: provinces weighted by industrial level and workers.
        double weight = 0, infra = 0, damage = 0, occupied = 0;
        foreach (var id in provinces)
        {
            var s = state.Province(id);
            double w = s.Flooded ? 0 : s.Industry * Math.Max(0, s.Working);
            if (w <= 0) continue;
            weight += w;
            infra += w * (1 - r.InfraWeight + r.InfraWeight * Math.Min(1, s.Infrastructure / Math.Max(0.01, s.Industry)));
            damage += w * Math.Min(1, s.BombDamage + s.WarDamage);
            if (s.Controller != s.Owner) occupied += w;
        }
        double infraFactor = weight > 0 ? infra / weight : 1;
        double damageShare = weight > 0 ? damage / weight : 0;
        double occupiedShare = weight > 0 ? Math.Min(1, r.OccupiedLoss * occupied / weight) : 0;

        // Labour: tracked industries draw on a development-dependent share of working-age people.
        double productivity = IndustryModel.Productivity(r, e);
        double needed = 0;
        for (int i = 0; i < cat.Count; i++) needed += ni.Lines[i].Required * cat.Industries[i].WorkersPerBn / productivity;
        ni.LaborPool = Math.Max(0, e.Working) * IndustryModel.LaborShare(r, e);
        double labor = needed > 0 ? Math.Min(1, ni.LaborPool / needed) : 1;

        double employment = 0, valueAdded = 0;
        for (int i = 0; i < cat.Count; i++)
        {
            var d = cat.Industries[i];
            var l = ni.Lines[i];
            if (destroy && damageShare > 0 && MilitaryModel.AtWar(state, n.Id))
            {
                double lost = l.Capacity * r.Destruction * damageShare / 12;
                l.Directed *= l.Capacity > 0 ? 1 - lost / l.Capacity : 0;
                l.Capacity -= lost;
                ni.Destroyed += lost;
            }
            l.Inputs = IndustryModel.Inputs(d, t, ni.Lines);
            l.Labor = labor;
            l.Power = IndustryModel.Power(d, e);
            l.Infrastructure = infraFactor;
            l.Damage = Math.Min(1, damageShare + occupiedShare);
            l.Availability = Math.Clamp(l.Inputs * l.Labor * l.Power * l.Infrastructure * (1 - l.Damage), 0, 1);
            double output = IndustryModel.Output(l);
            l.Utilization = l.Capacity > 0 ? output / l.Capacity : 0;
            // Mobilization diverts equipment industries from civilian customers.
            double civilian = d.Equipment >= 0 ? 1 - Logistics.LogisticsSystem.CivilianConversion(sim, n.Id) : 1;
            l.Fill = l.Required > 0 ? Math.Min(1, output / l.Required) * civilian : 1;
            l.Margin = IndustryModel.Margin(r, d, l, state.Market);
            l.Bottleneck = Bottleneck(l);
            // Strategic dependence: the share of market inputs bought abroad, and the largest foreign supplier.
            double imported = 0, w = 0, worst = -1;
            l.Supplier = 0;
            foreach (var (g, gw) in d.Goods)
            {
                double share = IndustryModel.ImportShare(t, g);
                imported += gw * share; w += gw;
                if (gw * share > worst && share > 0 && t.TopSupplier.Length > g) { worst = gw * share; l.Supplier = t.TopSupplier[g]; }
            }
            l.ImportShare = w > 0 ? imported / w : 0;
            employment += output * d.WorkersPerBn / productivity;
            valueAdded += output;
        }
        ni.Employment = employment;
        ni.Wage = employment > 0 ? r.WageShare * valueAdded * 1e9 / employment : 0;
    }

    private static string Bottleneck(IndustryLine l)
    {
        if (l.Capacity * l.Availability >= l.Required) return "demand";
        var factors = new (string Name, double Value)[]
        {
            ("capacity", l.Required > 0 ? l.Capacity / l.Required : 1),
            ("inputs", l.Inputs), ("labour", l.Labor), ("energy", l.Power), ("infrastructure", l.Infrastructure), ("damage", 1 - l.Damage),
        };
        return factors.OrderBy(f => f.Value).ThenBy(f => f.Name, StringComparer.Ordinal).First().Name;
    }

    /// <summary>Depreciation, private capital, public projects, upkeep, subsidies and dividends for one month.</summary>
    public static void Invest(Simulation sim, IndustryCatalog cat, NationState n, NationIndustry ni)
    {
        var r = cat.Rules;
        var e = n.Economy;
        var state = sim.State;
        bool austerity = e.Austerity > 0 || e.DefaultMonthsLeft > 0;
        int cycle = state.Finance.Nations.TryGetValue(n.Id, out var finance) ? finance.Phase : Finance.Cycle.Expansion;
        double closed = 0, total = ni.Lines.Sum(l => l.Capacity);
        double spending = 0, dividends = 0, privateInvestment = 0;
        for (int i = 0; i < cat.Count; i++)
        {
            var d = cat.Industries[i];
            var l = ni.Lines[i];
            // Wear is replaced by profitable private owners and by a state that pays upkeep; extra wear when the state cannot pay.
            double depreciation = r.Depreciation + (austerity ? r.UnderfundedDepreciation * l.StateShare : 0);
            double replaced = r.Depreciation * ((1 - l.StateShare) * (l.Margin > 0 ? 1 : r.UnprofitableReplacement) + (austerity ? 0 : l.StateShare));
            double kept = 1 - (depreciation - replaced) / 12;
            l.Capacity *= kept;
            l.Directed *= kept;
            privateInvestment += l.Capacity * (1 - l.StateShare) * r.Depreciation / 12 * d.CapitalPerBn * (l.Margin > 0 ? 1 : r.UnprofitableReplacement);
            if (l.Rescue && !austerity) spending += IndustryModel.RescueCost(r, d, l);
            closed += Close(sim, r, d, l, n, cycle, austerity);
            // Private capital matures over the build time; new commitments join the pipeline.
            double matured = l.Pipeline / Math.Max(1, d.BuildMonths);
            l.Pipeline -= matured;
            AddCapacity(l, matured, state: false);
            double commit = IndustryModel.PrivateCommitment(r, d, l, n, ni.Policy);
            l.Pipeline += commit;
            privateInvestment += commit * d.CapitalPerBn;
            spending += IndustryModel.Maintenance(r, d, l) + IndustryModel.Subsidy(r, d, l, ni.Policy);
            double output = IndustryModel.Output(l);
            dividends += l.StateShare * Math.Max(0, l.Margin * output) * r.DividendShare / 12;
        }
        foreach (var p in ni.Projects.ToList())
        {
            // An unfunded state pauses its sites; corporations pay their own way.
            double instalment = p.Cost / Math.Max(1, cat.Industries[p.Industry].BuildMonths);
            if (p.Corporation > 0)
            {
                var corp = Corp.Get(state, p.Corporation);
                if (corp == null) { ni.Projects.Remove(p); continue; }
                if (corp.Wealth < instalment) continue;
                corp.Wealth -= instalment;
            }
            else if (p.Public)
            {
                if (austerity) continue;
                spending += instalment;
            }
            p.Paid += instalment;
            if (--p.MonthsLeft > 0) continue;
            ni.Projects.Remove(p);
            AddCapacity(ni.Lines[p.Industry], p.Capacity, p.Public && p.Corporation == 0);
            ni.Lines[p.Industry].Directed += p.Capacity;
            CabinetSystem.Log(sim, n.Id, "Industry", "Plant complete", $"{cat.Industries[p.Industry].Name}: +${p.Capacity:N2}bn capacity.");
        }
        ni.Closed += closed;
        ni.Closing += ((total > 0 ? 12 * closed / total : 0) - ni.Closing) / 12;
        e.ClosureStability = -Math.Min(r.CloseStabilityMax, r.CloseStability * ni.Closing);
        ni.PublicSpending = spending;
        ni.Dividends = dividends;
        ni.PrivateInvestment = privateInvestment;
    }

    /// <summary>
    /// Plants that cannot pay their way close: distress follows idle capacity, losses, recession, dear credit and missing supplies, and above a limit
    /// a share of the industry shuts each year. A rescue nearly stops it. Returns the capacity closed this month.
    /// </summary>
    private static double Close(Simulation sim, IndustryRules r, IndustryDef d, IndustryLine l, NationState n, int cycle, bool austerity)
    {
        var troubles = IndustryModel.Troubles(r, d, l, n.Economy, cycle);
        l.Distress += (Math.Clamp(troubles.Sum(t => t.Value), 0, 1) - l.Distress) * r.DistressAdjust;
        bool human = sim.State.IsHuman(n.Id);
        if (l.Rescue && l.Distress < r.RescueEnds)
        {
            l.Rescue = false;
            if (human) CabinetSystem.Log(sim, n.Id, "Industry", $"{d.Name}: rescue over", "The industry pays its own way again.");
        }
        double severity = Math.Clamp((l.Distress - r.CloseFrom) / Math.Max(1e-9, 1 - r.CloseFrom), 0, 1);
        double loss = Math.Min(l.Capacity * r.CloseRate * severity / 12, Math.Max(0, l.Capacity - r.CloseFloor * l.Required));
        if (l.Rescue && !austerity) loss *= r.RescueSlows;
        bool was = l.Closing;
        l.Closing = loss > 0;
        if (l.Closing && !was && human && !l.Rescue)
            CabinetSystem.Log(sim, n.Id, "Industry", $"{d.Name} are closing plants",
                $"Main cause: {troubles.MaxBy(t => t.Value).Cause}. Keep them open with public money in Factories (F2), or let the weakest go.");
        if (loss <= 0) return 0;
        l.Directed *= 1 - loss / l.Capacity;
        l.Capacity -= loss;
        return loss;
    }

    public static void AddCapacity(IndustryLine l, double capacity, bool state)
    {
        if (capacity <= 0) return;
        double total = l.Capacity + capacity;
        l.StateShare = total > 0 ? (l.StateShare * l.Capacity + (state ? capacity : 0)) / total : l.StateShare;
        l.Capacity = total;
    }
}
