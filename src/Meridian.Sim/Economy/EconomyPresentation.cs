using System.Collections.Immutable;
using System.Globalization;
using Meridian.Sim.Content;
using Meridian.Sim.Presentation;
using Meridian.Sim.World;

namespace Meridian.Sim.Economy;

/// <summary>What the client shows about the economy: top bar values, alerts, per-province figures and the player's budget.</summary>
public sealed class EconomyPresentation : IPresentationSource
{
    private (int Nation, long Revision) _cachedFor = (-1, -1);
    private TopBarItem[] _topBar = Array.Empty<TopBarItem>();
    private Alert[] _alerts = Array.Empty<Alert>();

    /// <summary>Billions of US$ as "$9.70 tn", "$452 bn", "$3.1 bn" or "$85 m".</summary>
    public static string Money(double bn)
    {
        var c = CultureInfo.InvariantCulture;
        double a = Math.Abs(bn);
        string sign = bn < 0 ? "-" : "";
        if (a >= 1000) return sign + "$" + (a / 1000).ToString(a >= 10000 ? "N1" : "N2", c) + " tn";
        if (a >= 100) return sign + "$" + a.ToString("N0", c) + " bn";
        if (a >= 1) return sign + "$" + a.ToString("N1", c) + " bn";
        return sign + "$" + (a * 1000).ToString("N0", c) + " m";
    }

    public static string People(double n)
    {
        var c = CultureInfo.InvariantCulture;
        if (n >= 1e9) return (n / 1e9).ToString("N2", c) + " bn";
        if (n >= 1e6) return (n / 1e6).ToString("N1", c) + " m";
        if (n >= 1e3) return (n / 1e3).ToString("N0", c) + " k";
        return n.ToString("N0", c);
    }

    private static string Pct(double v) => v.ToString("P1", CultureInfo.InvariantCulture);

    public IEnumerable<TopBarItem> TopBar(PresentationContext ctx)
    {
        Refresh(ctx);
        return _topBar;
    }

    public IEnumerable<Alert> Alerts(PresentationContext ctx)
    {
        Refresh(ctx);
        return _alerts;
    }

    private void Refresh(PresentationContext ctx)
    {
        if (_cachedFor == (ctx.Nation, ctx.EconomyRevision)) return;
        _cachedFor = (ctx.Nation, ctx.EconomyRevision);
        var p = EconomyParams.For(ctx.Sim.Content);
        _topBar = ctx.Nation == 0 ? WorldTopBar(ctx.Sim).ToArray() : NationTopBar(p, ctx.Sim.State.Nation(ctx.Nation), ctx.Sim.Content).ToArray();
        _alerts = ctx.Nation == 0 ? Array.Empty<Alert>() : NationAlerts(p, DeclineParams.For(ctx.Sim.Content), Decline.WorldAge(ctx.Sim.State), ctx.Sim.State.Nation(ctx.Nation)).ToArray();
    }

    private static IEnumerable<TopBarItem> WorldTopBar(Simulation sim)
    {
        var alive = sim.State.Nations.Where(n => n.Exists).ToList();
        double gdp = alive.Sum(n => n.Economy.Gdp), pop = alive.Sum(n => n.Economy.Population);
        var p = EconomyParams.For(sim.Content);
        yield return new TopBarItem("world_gdp", "World GDP", gdp, new Breakdown("World GDP by tier", gdp, "N0",
            alive.GroupBy(n => n.Economy.Tier).OrderBy(g => g.Key)
                .Select(g => new BreakdownLine(p.TierNames[g.Key] + $" ({g.Count()})", g.Sum(n => n.Economy.Gdp))).ToImmutableArray()), Text: Money(gdp));
        yield return new TopBarItem("world_population", "Population", pop, new Breakdown("World population by tier", pop, "N0",
            alive.GroupBy(n => n.Economy.Tier).OrderBy(g => g.Key)
                .Select(g => new BreakdownLine(p.TierNames[g.Key], g.Sum(n => n.Economy.Population))).ToImmutableArray()), Text: People(pop));
    }

    private static IEnumerable<TopBarItem> NationTopBar(EconomyParams p, NationState n, ContentDatabase content)
    {
        var e = n.Economy;
        yield return new TopBarItem("treasury", "Treasury", e.Treasury, new Breakdown("Last month (billions)", e.Balance, "N2",
            ImmutableArray.Create(
                new BreakdownLine("Taxes", e.Revenue - e.Royalties - e.PolicyRevenue - e.IndustryRevenue),
                new BreakdownLine("Tax reforms", e.PolicyRevenue),
                new BreakdownLine("Resource royalties", e.Royalties),
                new BreakdownLine("State industry dividends", e.IndustryRevenue),
                new BreakdownLine("Administration", -e.SpendAdministration),
                new BreakdownLine("Programs, partners and reserve purchases", -e.ProgramSpending),
                new BreakdownLine("Military", -e.SpendMilitary),
                new BreakdownLine("Development", -e.SpendDevelopment),
                new BreakdownLine("Research", -e.SpendResearch),
                new BreakdownLine("Social", -e.SpendSocial),
                new BreakdownLine("World projects", -e.SpendProjects),
                new BreakdownLine("Electricity subsidies", -e.SpendSubsidy),
                new BreakdownLine("Public power plants", -e.SpendPower),
                new BreakdownLine("Strategic commitments", -e.SpendStrategic),
                new BreakdownLine("Climate response", -e.SpendClimate),
                new BreakdownLine("Emergency relief", -e.SpendRelief),
                new BreakdownLine("Relocation and employment policy", -e.Workforce.Spending),
                new BreakdownLine("Industry: plants, upkeep and subsidies", -e.SpendIndustry),
                new BreakdownLine("Mobilized reservists", -e.SpendMobilization),
                new BreakdownLine("Corruption", -e.SpendCorruption),
                new BreakdownLine("Debt interest", -e.Interest))),
            Text: Money(e.Treasury), Hint: "Surplus above a few months of spending repays debt; deficits are borrowed. Open the budget (F).");
        yield return new TopBarItem("gdp", "GDP", e.Gdp, Sectors(e), Text: Money(e.Gdp),
            Hint: $"{Money(e.GdpPerCapita / 1e9)} per person ({e.GdpPerCapita:N0} $). Growth last year: {Pct(e.Growth)}.");
        yield return new TopBarItem("population", "Population", e.Population, AgeGroups(e), Text: People(e.Population));
        var stab = EconomyModel.StabilityTarget(p, n);
        yield return new TopBarItem("stability", "Stability", e.Stability,
            new Breakdown("Stability is moving toward", stab.Sum(l => l.Value), "+0.00;-0.00;0.00", stab.Select(l => new BreakdownLine(l.Label, l.Value)).ToImmutableArray()),
            Format: "+0.00;-0.00;0.00", Hint: $"Stability ranges from {p.StabMin:+0;-0} to {p.StabMax:+0}. It raises tax efficiency and growth.");
        yield return new TopBarItem("debt", "Debt", e.Debt, new Breakdown("Debt", e.Debt, "N2", ImmutableArray.Create(
                new BreakdownLine("Debt / GDP (%)", e.DebtRatio * 100),
                new BreakdownLine("Average interest (%)", e.InterestRate * 100),
                new BreakdownLine("New borrowing rate (%)", EconomyModel.MarketRate(p, e.Rating) * 100)), Additive: false),
            Text: $"{Money(e.Debt)} ({p.RatingNames[e.Rating]})");
        yield return new TopBarItem("tier", "Tier", e.Tier, null, Text: Ideas.AutomatedPaths.TierName(p, n, content),
            Hint: $"Average development {e.AverageDevelopment:N1}, GDP per person {e.GdpPerCapita:N0} $.\n" +
                  (e.Tier + 1 < p.TierNames.Length
                      ? $"Next tier ({p.TierNames[e.Tier + 1]}): development {p.TierMinDevelopment[e.Tier + 1]:N0} and {p.TierMinGdpPerCapita[e.Tier + 1]:N0} $ per person." +
                        (e.Tier == 3 && !e.Automation ? " Also requires AI workforce." : "")
                      : "Automated production offsets workforce aging. Choose a path in Politics (I), Path tab."));
    }

    public static Breakdown Sectors(NationEconomy e) => new("GDP by sector (billions)", e.Gdp, "N1", ImmutableArray.Create(
        new BreakdownLine("Agriculture", e.Agriculture),
        new BreakdownLine("Resources", e.Resources),
        new BreakdownLine("Manufacturing", e.Manufacturing),
        new BreakdownLine("Services", e.Services),
        new BreakdownLine("Tech", e.TechSector),
        new BreakdownLine("Trade and offshoring savings", e.TradeAdjustment)));

    public static Breakdown AgeGroups(NationEconomy e) => new("Population by age", e.Population, "N0", ImmutableArray.Create(
        new BreakdownLine("Children (0-14)", e.Young),
        new BreakdownLine("Working age (15-64)", e.Working),
        new BreakdownLine("Retired (65+)", e.Old)));

    private static IEnumerable<Alert> NationAlerts(EconomyParams p, DeclineParams d, double worldAge, NationState n)
    {
        var e = n.Economy;
        if (e.DefaultMonthsLeft > 0)
            yield return new Alert("econ_default", AlertSeverity.Danger, "In default",
                $"We defaulted on our debt. No one will lend to us for {e.DefaultMonthsLeft} more months; spending beyond our income is cut.");
        else if (e.Interest > 0.7 * p.DefaultInterestShare * Math.Max(e.Revenue, 1e-9) || e.DebtRatio > 0.8 * p.DefaultDebtRatio)
            yield return new Alert("econ_debt_crisis", AlertSeverity.Danger, "Debt crisis looming",
                $"Interest takes {Pct(e.Interest / Math.Max(e.Revenue, 1e-9))} of revenue (default at {Pct(p.DefaultInterestShare)}). Raise taxes or cut spending.");
        if (e.Declining)
            yield return new Alert("econ_decline", AlertSeverity.Danger, "Our nation is in decline",
                $"Infrastructure, industry and skills lose up to {Pct(d.Wear)} a year until strain ({e.Strain:0}) falls to {d.Exit:0}. Main causes: {Decline.Causes(d, e, worldAge)}. Open the budget (F).");
        else if (e.Strain >= d.Warn)
            yield return new Alert("econ_strain", AlertSeverity.Warning, "Signs of decline",
                $"Strain is {e.Strain:0}; at {d.Enter:0} we go into decline. Main causes: {Decline.Causes(d, e, worldAge)}. Open the budget (F).");
        if (e.Balance < 0 && e.Gdp > 0 && -e.Balance * 12 / e.Gdp > 0.03)
            yield return new Alert("econ_deficit", AlertSeverity.Warning, "Budget deficit",
                $"We are borrowing {Money(-e.Balance)} a month ({Pct(-e.Balance * 12 / e.Gdp)} of GDP a year).");
        if (e.Rating >= 4 && e.DefaultMonthsLeft == 0)
            yield return new Alert("econ_junk", AlertSeverity.Warning, "Junk credit rating",
                $"Our rating is {p.RatingNames[e.Rating]}: new borrowing costs {Pct(EconomyModel.MarketRate(p, e.Rating))} a year.");
        if (e.Stability < -1)
            yield return new Alert("econ_unstable", AlertSeverity.Warning, "Unrest", $"Stability is {e.Stability:+0.0;-0.0}. Tax collection and growth suffer.");
        if (e.SocialRequired > 0 && e.Social < 0.9 * e.SocialRequired)
            yield return new Alert("econ_social", AlertSeverity.Warning, "Underfunded social services",
                $"Social spending is {Pct(e.Social)} of GDP; our pensioners and services need {Pct(e.SocialRequired)}." +
                (EconomyModel.SocialNeglect(p, e) > 0 ? $" Neglect is cutting private investment by {Pct(EconomyModel.NeglectGrowthLoss(p, e))} and costing approval." : ""));
        if (!e.AutoInvest && e.DevelopmentFund > 0.002 * e.Gdp)
            yield return new Alert("econ_fund_idle", AlertSeverity.Opportunity, "Development money waiting",
                $"{Money(e.DevelopmentFund)} sits in the development fund. Invest in provinces or turn auto-invest on.");
    }

    /// <summary>Per-province economy arrays for map modes and the province panel.</summary>
    public static ProvinceEconomy Provinces(Simulation sim)
    {
        var ps = sim.State.Provinces;
        var pop = new double[ps.Count];
        var gdp = new double[ps.Count];
        var inf = new double[ps.Count];
        var ind = new double[ps.Count];
        var hc = new double[ps.Count];
        for (int i = 0; i < ps.Count; i++)
        {
            pop[i] = ps[i].Population;
            gdp[i] = ps[i].Gdp;
            inf[i] = ps[i].Infrastructure;
            ind[i] = ps[i].Industry;
            hc[i] = ps[i].HumanCapital;
        }
        return new ProvinceEconomy(ImmutableArray.Create(pop), ImmutableArray.Create(gdp), ImmutableArray.Create(inf), ImmutableArray.Create(ind), ImmutableArray.Create(hc));
    }

    /// <summary>The player's budget view; null while observing.</summary>
    public static PlayerEconomy? Player(Simulation sim, int nation)
    {
        if (nation == 0) return null;
        var p = EconomyParams.For(sim.Content);
        var n = sim.State.Nation(nation);
        var e = n.Economy;
        double month = e.Gdp / 12;
        double eff = EconomyModel.TaxEfficiency(p, e);

        var costs = new double[sim.State.Provinces.Count * 3];
        Array.Fill(costs, double.NaN);
        foreach (var s in sim.State.Provinces)
        {
            if (s.Flooded || s.Owner != nation) continue;
            var def = sim.Map.Province(s.Id);
            for (int t = 0; t < 3; t++) costs[(s.Id - 1) * 3 + t] = EconomyModel.InvestCost(p, def, s, e, (DevTrack)t);
        }

        var stab = EconomyModel.StabilityTarget(p, n);
        var dp = DeclineParams.For(sim.Content);
        var strain = Decline.Pressures(dp, e, Decline.WorldAge(sim.State));
        var sliders = ImmutableArray.Create(
            new BudgetSlider("tax", "Tax rate", e.TaxRate, p.TaxMin, p.TaxMax, month * eff,
                $"Collected at {Pct(eff)} efficiency (rises with wealth and stability). Above {Pct(EconomyModel.NormalTax(p, e))} it hurts stability."),
            new BudgetSlider("military", "Military", e.Military, 0, p.SliderMax, month, "Upkeep for the armed forces (units arrive in Phase 6)."),
            new BudgetSlider("development", "Development", e.Development, 0, p.SliderMax, month, "Paid into the development fund, which raises province development."),
            new BudgetSlider("research", "Research", e.Research, 0, p.SliderMax, month, "Funds research: more spending means more research points (with diminishing returns). See the technology panel (K)."),
            new BudgetSlider("social", "Social", e.Social, 0, p.SocialSliderMax, month,
                $"Pensions, health and education. We need {Pct(e.SocialRequired)} of GDP; less hurts stability, more helps a little. Below {Pct((1 - p.NeglectGrace) * e.SocialRequired)}, neglect also cuts growth and approval."));

        return new PlayerEconomy(nation,
            Ideas.AutomatedPaths.TierName(p, n, sim.Content), e.Gdp, e.GdpPerCapita, e.Growth, e.Population, e.AverageDevelopment,
            e.Treasury, e.Debt, e.DebtRatio, p.RatingNames[e.Rating], e.InterestRate, EconomyModel.MarketRate(p, e.Rating),
            e.DevelopmentFund, e.AutoInvest, e.DefaultMonthsLeft, e.Austerity,
            e.Stability, new Breakdown("Stability is moving toward", stab.Sum(l => l.Value), "+0.00;-0.00;0.00", stab.Select(l => new BreakdownLine(l.Label, l.Value)).ToImmutableArray()),
            new Breakdown("Income (billions per month)", e.Revenue, "N2", ImmutableArray.Create(new BreakdownLine("Taxes", e.Revenue - e.Royalties - e.PolicyRevenue - e.IndustryRevenue),
                new BreakdownLine("Tax reforms", e.PolicyRevenue),
                new BreakdownLine("Resource royalties", e.Royalties),
                new BreakdownLine("State industry dividends", e.IndustryRevenue))),
            new Breakdown("Spending (billions per month)", e.Expenses, "N2", ImmutableArray.Create(
                new BreakdownLine("Administration", e.SpendAdministration),
                new BreakdownLine("Programs, partners and reserve purchases", e.ProgramSpending),
                new BreakdownLine("Military", e.SpendMilitary),
                new BreakdownLine("Development", e.SpendDevelopment),
                new BreakdownLine("Research", e.SpendResearch),
                new BreakdownLine("Social", e.SpendSocial),
                new BreakdownLine("World projects", e.SpendProjects),
                new BreakdownLine("Electricity subsidies", e.SpendSubsidy),
                new BreakdownLine("Public power plants", e.SpendPower),
                new BreakdownLine("Strategic commitments", e.SpendStrategic),
                new BreakdownLine("Climate response", e.SpendClimate),
                new BreakdownLine("Emergency relief", e.SpendRelief),
                new BreakdownLine("Relocation and employment policy", e.Workforce.Spending),
                new BreakdownLine("Industry: plants, upkeep and subsidies", e.SpendIndustry),
                new BreakdownLine("Mobilized reservists", e.SpendMobilization),
                new BreakdownLine("Corruption", e.SpendCorruption),
                new BreakdownLine("Debt interest", e.Interest))),
            e.Balance, Sectors(e), AgeGroups(e), month, eff, e.SocialRequired, sliders, ImmutableArray.Create(costs),
            e.Strain, e.Declining, dp.Enter, dp.Exit, new Breakdown("Strain is moving toward", strain.Sum(l => l.Value), "0.0", strain.Select(l => new BreakdownLine(l.Label, l.Value)).ToImmutableArray()));
    }
}
