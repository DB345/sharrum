using Meridian.Sim.Map;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.Economy;

/// <summary>
/// Monthly: population (births, aging, deaths), development drift, GDP by sector, the budget (revenue, spending,
/// borrowing, debt service, defaults), auto-invest of the development fund and stability. Yearly: growth and
/// productivity shocks. Nations are processed in id order; provinces in id order.
/// </summary>
public sealed class EconomySystem : ISimSystem
{
    public string Name => "economy";

    public void OnMonth(Simulation sim)
    {
        var p = EconomyParams.For(sim.Content);
        var state = sim.State;
        var owned = WorldSetup.ProvincesByOwner(state);
        double worldAge = Decline.WorldAge(state);
        foreach (var n in state.Nations)
        {
            if (!n.Exists) continue;
            var ids = owned[n.Id];
            if (ids.Count == 0) continue;
            Demography(p, state, n.Economy, ids);
            Decline.Monthly(sim, n, worldAge);
            Drift(p, DeclineParams.For(sim.Content), state, n.Economy, ids);
            Aggregate(p, sim.Map, state, n, ids);
            Deterrence.Strategy.Allocate(sim, n);
            Budget(p, n.Economy, Trade.TradeParams.For(sim.Content).RoyaltyRate * n.Trade.ResourceSales / 12 * n.Economy.PoliticsRoyalty * n.Economy.Path.Royalty);
            AutoInvest(p, sim.Map, state, n.Economy, ids);
            var e = n.Economy;
            e.Stability = Math.Clamp(e.Stability + (EconomyModel.StabilityTargetValue(p, n) - e.Stability) * p.StabAdjust, p.StabMin, p.StabMax);
        }
        state.EconomyRevision++;
    }

    public void OnYear(Simulation sim)
    {
        var p = EconomyParams.For(sim.Content);
        var rng = sim.State.Rng;
        foreach (var n in sim.State.Nations)
        {
            if (!n.Exists) continue;
            var e = n.Economy;
            e.Growth = e.GdpLastYear > 0 ? e.Gdp / e.GdpLastYear - 1 : 0;
            e.GdpLastYear = e.Gdp;
            // Mean-reverting log-normal productivity shock.
            double z = Gaussian(rng);
            double log = Math.Log(e.Productivity) * (1 - p.ShockReversion) + p.ShockSd * z;
            e.Productivity = Math.Clamp(Math.Exp(log), p.ShockMin, p.ShockMax);
        }
    }

    private static double Gaussian(Core.Rng rng)
    {
        double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }

    private static void Demography(EconomyParams p, GameState state, NationEconomy e, List<int> ids)
    {
        double m = e.Modernization;
        double birth = p.BirthRate.Poor + (p.BirthRate.Rich - p.BirthRate.Poor) * Math.Pow(m, p.BirthCurve);
        // Medical technology extends old age (child and working-age mortality already fall with modernization).
        double my = p.MortalityYoung.At(m), mw = p.MortalityWorking.At(m), mo = p.MortalityOld.At(m) * e.MortalityFactor;
        foreach (var id in ids)
        {
            var s = state.Province(id);
            if (s.Flooded) continue;
            double y = s.Young, w = s.Working, o = s.Old;
            double births = birth * (y + w + o);
            double grow = y / p.YearsYoung, retire = w / p.YearsWorking;
            s.Young = Math.Max(0, y + (births - y * my - grow) / 12);
            s.Working = Math.Max(0, w + (grow - w * mw - retire) / 12);
            s.Old = Math.Max(0, o + (retire - o * mo) / 12);
        }
    }

    private static void Drift(EconomyParams p, DeclineParams d, GameState state, NationEconomy e, List<int> ids)
    {
        double rate = EconomyModel.DriftRate(p, e) / 12;
        foreach (var id in ids)
        {
            var s = state.Province(id);
            if (s.Flooded) continue;
            s.Infrastructure *= 1 + rate * EconomyModel.DriftSlowdown(p, s.Infrastructure) - Decline.WearRate(d, p, e, s.Infrastructure) / 12;
            s.Industry *= 1 + rate * EconomyModel.DriftSlowdown(p, s.Industry) - Decline.WearRate(d, p, e, s.Industry) / 12;
            s.HumanCapital *= 1 + rate * EconomyModel.DriftSlowdown(p, s.HumanCapital) - Decline.WearRate(d, p, e, s.HumanCapital) / 12;
        }
    }

    /// <summary>
    /// Recomputes province GDP and the nation's totals (GDP, sectors, cohorts, development, tier). Sector output is cut
    /// by last month's shortages; the resources sector is deposit output at base prices; terms of trade and import
    /// costs from the last market clearing are added and spread over provinces by their output.
    /// </summary>
    public static void Aggregate(EconomyParams p, MapData map, GameState state, NationState n, List<int> ids)
    {
        var e = n.Economy;
        var t = n.Trade;
        var basePrice = state.Market.BasePrice;
        double Pen(Trade.GoodUser u) => t.Penalty.Length > (int)u ? 1 - t.Penalty[(int)u] : 1;
        double ka = Pen(Trade.GoodUser.Agriculture), km = Pen(Trade.GoodUser.Manufacturing), ks = Pen(Trade.GoodUser.Services), kt = Pen(Trade.GoodUser.Tech);
        km *= (1 + e.Workforce.HostBoost) * (1 - e.OutputDrag) * e.IndustryOutput * (1 - e.MobilizationDrag) * (1 - e.MonetaryDrag);
        ks *= (1 - e.OutputDrag) * (1 - e.MobilizationDrag) * (1 - e.MonetaryDrag);
        // Dry taps: fields suffer in full, factories by half.
        ka *= 1 - n.Age.WaterLoss; km *= 1 - n.Age.WaterLoss / 2;
        double agri = 0, res = 0, manu = 0, serv = 0, tech = 0, young = 0, working = 0, old = 0, devWeighted = 0;
        foreach (var id in ids)
        {
            var s = state.Province(id);
            if (s.Flooded) { s.Gdp = 0; continue; }
            var o = EconomyModel.Output(p, map.Province(id), s, e);
            double r = 0;
            foreach (var d in s.Deposits)
            {
                double util = t.Utilization.Length > d.Good ? t.Utilization[d.Good] : 1;
                r += d.Capacity * util * (basePrice.Length > d.Good ? basePrice[d.Good] : 0);
            }
            o = new SectorOutput(o.Agriculture * ka * s.Harvest(e.CropLoss), r * s.HeatFactor * (1 - e.CrisisLoss), o.Manufacturing * km, o.Services * ks, o.Tech * kt);
            s.Gdp = o.Total;
            agri += o.Agriculture; res += o.Resources; manu += o.Manufacturing; serv += o.Services; tech += o.Tech;
            young += s.Young; working += s.Working; old += s.Old;
            devWeighted += s.Population * (s.Infrastructure + s.Industry + s.HumanCapital) / 3;
        }
        e.Agriculture = agri; e.Resources = res; e.Manufacturing = manu; e.Services = serv; e.TechSector = tech;
        double output = agri + res + manu + serv + tech;
        // Terms of trade and import costs; a collapse in trade cannot take more than most of the economy.
        double adj = Math.Max(t.TermsOfTrade - t.ImportCosts + e.Workforce.Savings + e.CurrencyAdjustment, -0.5 * output);
        e.TradeAdjustment = adj;
        e.Gdp = output + adj;
        if (output > 0 && adj != 0)
        {
            double k = e.Gdp / output;
            foreach (var id in ids) state.Province(id).Gdp *= k;
        }
        e.Young = young; e.Working = working; e.Old = old;
        e.Population = young + working + old;
        e.GdpPerCapita = e.Population > 0 ? e.Gdp * 1e9 / e.Population : 0;
        e.AverageDevelopment = e.Population > 0 ? devWeighted / e.Population : 1;
        e.Modernization = EconomyModel.Modernization(p, e.GdpPerCapita);
        e.Tier = EconomyModel.Tier(p, e.AverageDevelopment, e.GdpPerCapita, e.Automation);
        e.SocialRequired = EconomyModel.SocialRequired(p, e.Population > 0 ? old / e.Population : 0, e.Modernization) + e.Path.SocialNeed;
    }

    /// <summary>One month of revenue and spending, then borrowing or repayment, debt service and default.</summary>
    public static void Budget(EconomyParams p, NationEconomy e) => Budget(p, e, 0);

    /// <param name="royalties">State share of resource sales this month (billions).</param>
    public static void Budget(EconomyParams p, NationEconomy e, double royalties)
    {
        double month = e.Gdp / 12;
        bool inDefault = e.DefaultMonthsLeft > 0;
        e.Royalties = Math.Max(0, royalties);
        e.Revenue = month * e.TaxRate * EconomyModel.TaxEfficiency(p, e) * e.TaxYield + e.Royalties + e.PolicyRevenue + e.IndustryRevenue;
        e.SpendAdministration = month * p.Administration;
        e.SpendCorruption = Math.Max(0, e.Revenue * e.Corruption * (1 - e.Audit));
        e.SpendMilitary = month * e.Military;
        e.SpendDevelopment = month * e.Development;
        e.SpendResearch = month * e.Research;
        e.SpendSocial = month * e.Social;
        e.SpendProjects = month * e.ProjectShare;
        e.SpendSubsidy = Math.Max(0, e.EnergySubsidyCost) / 12;
        e.SpendPower = Math.Max(0, e.PowerBuildMonthly);
        e.Interest = inDefault ? 0 : e.Debt * Math.Max(0,e.InterestRate + e.RateShift) / 12;
        e.Austerity = 0;

        if (inDefault)
        {
            // No one lends to a defaulter: spending beyond income and savings is cut.
            double available = e.Revenue + Math.Max(0, e.Treasury) - e.SpendAdministration;
            double cuttable = e.SpendMilitary + e.SpendDevelopment + e.SpendResearch + e.SpendSocial + e.SpendProjects + e.SpendSubsidy + e.SpendPower + e.SpendIndustry + e.SpendMobilization;
            if (cuttable > 0 && cuttable > available)
            {
                double k = Math.Max(0, available) / cuttable;
                e.Austerity = 1 - k;
                e.SpendMilitary *= k; e.SpendDevelopment *= k; e.SpendResearch *= k; e.SpendSocial *= k; e.SpendProjects *= k; e.SpendSubsidy *= k; e.SpendPower *= k; e.SpendIndustry *= k; e.SpendMobilization *= k;
            }
        }

        e.DevelopmentFund += e.SpendDevelopment;
        e.Balance = e.Revenue - e.Expenses;
        e.Treasury += e.Balance;
        e.Flow.Balance += e.Balance;

        double market = EconomyModel.MarketRate(p, EconomyModel.Rating(p, e));
        if (e.Treasury < 0 && !inDefault)
        {
            double borrow = -e.Treasury;
            e.InterestRate = e.Debt + borrow > 0 ? (e.InterestRate * e.Debt + market * borrow) / (e.Debt + borrow) : market;
            e.Debt += borrow;
            e.Treasury = 0;
            e.Flow.Borrowed += borrow;
        }
        else
        {
            double buffer = p.TreasuryBufferMonths * Math.Max(0, e.Expenses);
            if (e.Treasury > buffer && e.Debt > 0 && !inDefault)
            {
                double repay = Math.Min(e.Debt, e.Treasury - buffer);
                e.Debt -= repay;
                e.Treasury -= repay;
                e.Flow.Repaid += repay;
            }
            if (e.Treasury < 0) { e.Flow.WrittenOff -= e.Treasury; e.Treasury = 0; } // only reachable in default, after cuts
        }
        if (!inDefault) e.InterestRate += (market - e.InterestRate) * p.Rollover;

        if (!inDefault && e.Gdp > 0 && e.Debt > 0
            && (e.Interest > p.DefaultInterestShare * Math.Max(e.Revenue, 1e-9) || e.DebtRatio > p.DefaultDebtRatio))
        {
            Default(p, e);
        }
        else if (inDefault)
        {
            e.DefaultMonthsLeft--;
            e.MonthsInDefault++;
        }
        if (e.DefaultNotchMonthsLeft > 0) e.DefaultNotchMonthsLeft--;
        e.Rating = EconomyModel.Rating(p, e);
        if (e.DefaultMonthsLeft == 0 && e.InterestRate <= 0) e.InterestRate = EconomyModel.MarketRate(p, e.Rating);
    }

    /// <summary>Sovereign default: a haircut on the debt, exclusion from markets, rating notches and lost stability.</summary>
    public static void Default(EconomyParams p, NationEconomy e)
    {
        e.Flow.Haircut += e.Debt * p.DefaultHaircut;
        e.Debt *= 1 - p.DefaultHaircut;
        e.DefaultMonthsLeft = p.DefaultExclusionMonths;
        e.DefaultNotchMonthsLeft = p.DefaultNotchMonths;
        e.Defaults++;
        e.Stability = Math.Clamp(e.Stability + p.DefaultPenalty, p.StabMin, p.StabMax);
    }

    /// <summary>
    /// Spends the development fund on the best returns (GDP gained per unit cost), across every owned province and track.
    /// Levels are continuous, so a small fund buys part of a level.
    /// </summary>
    public static void AutoInvest(EconomyParams p, MapData map, GameState state, NationEconomy e, List<int> ids)
    {
        if (!e.AutoInvest || e.DevelopmentFund <= 0) return;
        var options = new List<(double Ratio, int Province, DevTrack Track, double Cost)>(ids.Count * 3);
        foreach (var id in ids)
        {
            var def = map.Province(id);
            var s = state.Province(id);
            if (s.Flooded) continue;
            if (s.Working <= 0) continue;
            for (int t = 0; t < 3; t++)
            {
                var track = (DevTrack)t;
                double cost = EconomyModel.InvestCost(p, def, s, e, track);
                double gain = EconomyModel.MarginalGain(p, def, s, e, track);
                if (track == DevTrack.Infrastructure)
                    gain = Math.Max(gain, 0.5 * (EconomyModel.MarginalGain(p, def, s, e, DevTrack.Industry) + EconomyModel.MarginalGain(p, def, s, e, DevTrack.HumanCapital)));
                options.Add((gain / cost, id, track, cost));
            }
        }
        options.Sort((a, b) =>
        {
            int c = b.Ratio.CompareTo(a.Ratio);
            if (c != 0) return c;
            c = a.Province.CompareTo(b.Province);
            return c != 0 ? c : a.Track.CompareTo(b.Track);
        });
        int bought = 0;
        foreach (var o in options)
        {
            if (e.DevelopmentFund <= 0 || bought >= p.MaxPurchasesPerMonth) break;
            double spend = Math.Min(e.DevelopmentFund, o.Cost);
            var s = state.Province(o.Province);
            EconomyModel.SetLevel(s, o.Track, EconomyModel.Level(s, o.Track) + spend / o.Cost);
            e.DevelopmentFund -= spend;
            bought++;
        }
    }
}
