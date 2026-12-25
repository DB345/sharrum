using System.Text.Json.Serialization;
using Meridian.Sim.Map;
using Meridian.Sim.World;

namespace Meridian.Sim.Economy;

/// <summary>A nation's economy and finances. Money is billions of 1999 US$; rates and budget sliders are shares of GDP per year.</summary>
public sealed class NationEconomy
{
    // Budget sliders, set by the player or the AI.
    public double TaxRate { get; set; }
    public double Military { get; set; }
    public double Development { get; set; }
    public double Research { get; set; }
    public double Social { get; set; }
    /// <summary>Spend the development budget automatically on the best-value provinces (always on for AI nations).</summary>
    public bool AutoInvest { get; set; } = true;

    // Finance.
    public double Treasury { get; set; }
    public double Debt { get; set; }
    /// <summary>Average yearly interest rate on the debt; moves toward the market rate as debt rolls over.</summary>
    public double ProgramSpending { get; set; }
    public double PolicyRevenue { get; set; }
    public double RateShift { get; set; }
    public double ResearchBonus { get; set; }
    public double Audit { get; set; }
    public double OutputDrag { get; set; }
    public double InterestRate { get; set; }
    public int Rating { get; set; }
    public int DefaultMonthsLeft { get; set; }
    public int DefaultNotchMonthsLeft { get; set; }
    public int Defaults { get; set; }
    public int MonthsInDefault { get; set; }
    /// <summary>World project contributions (share of GDP per year), set by the tech system from the projects the nation is paying into.</summary>
    public double ProjectShare { get; set; }
    /// <summary>Electricity subsidy owed this year (billions/yr), set by the energy system from the subsidy and the bill.</summary>
    public double EnergySubsidyCost { get; set; }
    /// <summary>Monthly instalments of public power plants under construction, set by the energy system.</summary>
    public double PowerBuildMonthly { get; set; }
    /// <summary>Electricity's effect on output by sector (agriculture, resources, manufacturing, services, tech), set by the energy system.</summary>
    public double[] EnergyFactor { get; set; } = { 1, 1, 1, 1, 1 };
    /// <summary>Stability from electricity (blackouts, prices, subsidies), set by the energy system.</summary>
    public double EnergyStability { get; set; }
    /// <summary>Manufacturing multiplier from the industrial economy (Industry): how well industries meet requirements relative to the start.</summary>
    public double IndustryOutput { get; set; } = 1;
    /// <summary>Public industrial spending last month: plant instalments, upkeep of state-owned capacity and subsidies (billions per month).</summary>
    public double SpendIndustry { get; set; }
    /// <summary>Output drag from military mobilization (share of manufacturing and services), set by logistics.</summary>
    public double MobilizationDrag { get; set; }
    /// <summary>Pay of called-up reservists last month (billions per month), set by logistics.</summary>
    public double SpendMobilization { get; set; }
    /// <summary>Dividends of state-owned industry last month (billions per month, part of <see cref="Revenue"/>).</summary>
    public double IndustryRevenue { get; set; }
    /// <summary>Treasury accounts since the last finance pass (Finance).</summary>
    public Finance.LedgerBook Ledger { get; set; } = new();
    /// <summary>Budget flows since the last finance pass.</summary>
    public Finance.BudgetFlow Flow { get; set; } = new();
    /// <summary>Tax yield multiplier from the tax mix, inflation and arrears (Finance); 1 at the start.</summary>
    public double TaxYield { get; set; } = 1;
    /// <summary>Output drag from monetary conditions (share of manufacturing and services; negative is stimulus), set by finance.</summary>
    public double MonetaryDrag { get; set; }
    /// <summary>Private investment multiplier from the tax mix (Finance); 1 at the start.</summary>
    public double InvestmentClimate { get; set; } = 1;
    /// <summary>GDP effect of the currency (billions per year): dearer imports less cheaper exports, set by finance.</summary>
    public double CurrencyAdjustment { get; set; }
    /// <summary>Stability from inflation, the business cycle and arrears, set by finance.</summary>
    public double FinanceStability { get; set; }
    /// <summary>Money set aside by the development slider, spent by auto-invest.</summary>
    public double DevelopmentFund { get; set; }

    public double Stability { get; set; }

    // Politics effects, set by the politics system (relative to the nation's 1999 government, so 1999 is unchanged).
    /// <summary>Development drift multiplier (government, economic model, leader, plans).</summary>
    public double PoliticsDrift { get; set; } = 1;
    /// <summary>Output multiplier (transitional administrations).</summary>
    public double PoliticsOutput { get; set; } = 1;
    /// <summary>Research points multiplier (government, economic model, leader).</summary>
    public double PoliticsResearch { get; set; } = 1;
    /// <summary>Output multiplier from diplomacy (sanctions, being unrecognized); set by the diplomacy system.</summary>
    public double DiplomacyOutput { get; set; } = 1;
    /// <summary>Output factor from corporations: investment by courted corporations, less withheld goods, cartels and a poor investment climate.</summary>
    public double CorporateOutput { get; set; } = 1;
    /// <summary>How far national drive falls short (0 = enough, 1 = adrift), and what that costs (Ideas.NationalDrive).</summary>
    public double Aimless { get; set; }
    public double DriveStability { get; set; }
    public double DriveGrowthLoss { get; set; }
    public double DriveStrain { get; set; }
    /// <summary>Stability lost to closing factories.</summary>
    public double ClosureStability { get; set; }
    /// <summary>Stability from regulating corporations.</summary>
    public double CorporateStability { get; set; }
    /// <summary>Research points multiplier from research agreements and economic unions.</summary>
    public double DiplomacyResearch { get; set; } = 1;
    /// <summary>Multiplier on the AI's military spending target: an arms race with a stronger military rival.</summary>
    public double DiplomacyMilitary { get; set; } = 1;
    public double PoliticsTaxEfficiency { get; set; }
    /// <summary>Royalty multiplier (economic model).</summary>
    public double PoliticsRoyalty { get; set; } = 1;
    /// <summary>Share of revenue skimmed by the leadership.</summary>
    public double Corruption { get; set; }
    /// <summary>Stability lines from politics: the government, legitimacy and approval, unhappy factions, separatist unrest.</summary>
    public double GovernmentStability { get; set; }
    public double LegitimacyStability { get; set; }
    public double FactionStability { get; set; }
    public double UnrestStability { get; set; }

    /// <summary>Converts model output to 1999 US$ so the nation's 1999 GDP matches the start data.</summary>
    public double Calibration { get; set; } = 1;
    /// <summary>Random productivity shock (yearly, mean-reverting around 1).</summary>
    public double Productivity { get; set; } = 1;

    // Figures from the last monthly pulse.
    public double Gdp { get; set; }
    public double Agriculture { get; set; }
    public double Resources { get; set; }
    public double Manufacturing { get; set; }
    public double Services { get; set; }
    public double TechSector { get; set; }
    /// <summary>Terms of trade minus import costs (Trade), part of GDP.</summary>
    public double TradeAdjustment { get; set; }
    public double Population { get; set; }
    public double Young { get; set; }
    public double Working { get; set; }
    public double Old { get; set; }
    public double GdpPerCapita { get; set; }
    public double Modernization { get; set; }
    public double AverageDevelopment { get; set; }
    public int Tier { get; set; }
    public double GdpLastYear { get; set; }
    /// <summary>Points of long-run strain (<see cref="Decline"/>), and whether the nation is in decline.</summary>
    public double Strain { get; set; }
    public bool Declining { get; set; }
    /// <summary>GDP growth over the last full year.</summary>
    public double Growth { get; set; }

    // Last month's budget (billions per month).
    public double Revenue { get; set; }
    public double SpendMilitary { get; set; }
    public double SpendDevelopment { get; set; }
    public double SpendResearch { get; set; }
    public double SpendSocial { get; set; }
    /// <summary>World project contributions last month.</summary>
    public double SpendProjects { get; set; }
    /// <summary>Electricity subsidy paid last month.</summary>
    public double SpendSubsidy { get; set; }
    /// <summary>Strategic projects and upkeep paid last month.</summary>
    public Trade.WorkforceState Workforce { get; set; } = new();
    public double SpendRelief { get; set; }
    public double CrisisLoss { get; set; }
    public double CropLoss { get; set; }
    public double CrisisUnrest { get; set; }
    public double SpendClimate { get; set; }
    public double SpendStrategic { get; set; }
    /// <summary>Public power plant construction paid last month.</summary>
    public double SpendPower { get; set; }
    public double SpendAdministration { get; set; }
    /// <summary>Revenue lost to corruption last month.</summary>
    public double SpendCorruption { get; set; }
    public double Interest { get; set; }
    /// <summary>State share of resource sales (part of <see cref="Revenue"/>).</summary>
    public double Royalties { get; set; }
    public double Balance { get; set; }
    /// <summary>Social spending (share of GDP) needed to keep pensioners and services funded.</summary>
    public double SocialRequired { get; set; }
    /// <summary>Share of spending cut last month because the nation could not borrow (0 = none).</summary>
    public double Austerity { get; set; }

    // AI personality, rolled at game start.
    public double AiThrift { get; set; }
    public double AiSocial { get; set; }
    public double AiMilitary { get; set; }
    /// <summary>Research spending relative to the norm the AI aims for.</summary>
    public double AiResearch { get; set; } = 1;

    // Technology factors relative to the nation's 1999 techs, set by the tech system (derived, rebuilt on load).
    [JsonIgnore] public SectorOutput TechFactor { get; set; } = new(1, 1, 1, 1, 1);
    [JsonIgnore] public double MortalityFactor { get; set; } = 1;
    [JsonIgnore] public double TechTaxEfficiency { get; set; }
    [JsonIgnore] public double TechStability { get; set; }
    /// <summary>The nation knows a technology that unlocks the Automated tier.</summary>
    [JsonIgnore] public bool Automation { get; set; }
    /// <summary>The Automated path in effect (pushed with the technology factors).</summary>
    [JsonIgnore] public Ideas.AutomatedPathDef Path { get; set; } = Ideas.AutomatedPathDef.None;

    public double DebtRatio => Gdp > 0 ? Debt / Gdp : 0;
    public double Expenses => ProgramSpending + SpendMilitary + SpendDevelopment + SpendResearch + SpendSocial + SpendProjects + SpendSubsidy + SpendPower + SpendStrategic + SpendRelief + SpendClimate + Workforce.Spending + SpendIndustry + SpendMobilization + SpendAdministration + SpendCorruption + Interest;
    [JsonIgnore] public SectorOutput EnergyOutput => EnergyFactor.Length == 5 ? new(EnergyFactor[0], EnergyFactor[1], EnergyFactor[2], EnergyFactor[3], EnergyFactor[4]) : new(1, 1, 1, 1, 1);
}

public enum DevTrack { Infrastructure, Industry, HumanCapital }

/// <summary>Output of one province by sector, billions per year.</summary>
public readonly record struct SectorOutput(double Agriculture, double Resources, double Manufacturing, double Services, double Tech)
{
    public double Total => Agriculture + Resources + Manufacturing + Services + Tech;
    public SectorOutput Scale(double k) => new(Agriculture * k, Resources * k, Manufacturing * k, Services * k, Tech * k);
    public SectorOutput Times(SectorOutput f) => new(Agriculture * f.Agriculture, Resources * f.Resources, Manufacturing * f.Manufacturing, Services * f.Services, Tech * f.Tech);
}

/// <summary>
/// The economy's formulas. Pure functions of state and parameters, shared by the systems, the AI and the
/// presentation layer, so tooltips explain exactly what the simulation computes.
/// </summary>
public static class EconomyModel
{
    public static double Clamp01(double x) => x < 0 ? 0 : x > 1 ? 1 : x;

    /// <summary>0 for the poorest economies, 1 for the richest: GDP per capita on a log scale.</summary>
    public static double Modernization(EconomyParams p, double gdpPerCapita)
        => Clamp01((Math.Log10(Math.Max(gdpPerCapita, 1)) - p.ModernizationLow) / (p.ModernizationHigh - p.ModernizationLow));

    public static double Level(ProvinceState s, DevTrack t) => t switch
    {
        DevTrack.Infrastructure => s.Infrastructure,
        DevTrack.Industry => s.Industry,
        _ => s.HumanCapital,
    };

    public static void SetLevel(ProvinceState s, DevTrack t, double v)
    {
        switch (t)
        {
            case DevTrack.Infrastructure: s.Infrastructure = v; break;
            case DevTrack.Industry: s.Industry = v; break;
            default: s.HumanCapital = v; break;
        }
    }

    /// <summary>Model output (before calibration) of a province with the given levels.</summary>
    public static SectorOutput RawOutput(EconomyParams p, ProvinceDef def, double workers, double infra, double industry, double human)
    {
        int t = (int)def.Terrain;
        double manuInfra = 1 - p.InfraWeight + p.InfraWeight * Math.Min(1, infra / industry);
        double servInfra = 1 - p.InfraWeight + p.InfraWeight * Math.Min(1, infra / human);
        double tech = human > p.TechThreshold ? p.Tech * Math.Pow(human - p.TechThreshold, p.TechExponent) : 0;
        return new SectorOutput(
            p.Agriculture * p.AgriTerrain[t],
            0, // the resources sector comes from deposits (Trade)
            p.Manufacturing * industry * manuInfra,
            p.Services * human * servInfra,
            tech).Scale(workers);
    }

    public static SectorOutput RawOutput(EconomyParams p, ProvinceDef def, ProvinceState s)
        => RawOutput(p, def, s.Working, s.Infrastructure, s.Industry, s.HumanCapital);

    // Automated capacity retains part of the output otherwise lost to retirement.
    private static double Capacity(EconomyParams p, ProvinceState s, NationEconomy e) =>
        (s.Working + (e.Tier == 4 && e.Automation ? (p.MachineCapacity + e.Path.MachineCapacity) * s.Old : 0)) * s.HeatFactor * (1 - e.CrisisLoss);

    /// <summary>Output in billions of 1999 US$ per year.</summary>
    public static SectorOutput Output(EconomyParams p, ProvinceDef def, ProvinceState s, NationEconomy e)
        => RawOutput(p, def, Capacity(p, s, e), s.Infrastructure, s.Industry, s.HumanCapital).Times(e.TechFactor).Times(e.EnergyOutput).Scale(e.Calibration * e.Productivity * e.PoliticsOutput * e.DiplomacyOutput * e.CorporateOutput
            * (s.Controller != s.Owner ? p.OccupiedOutput : 1) * (s.Blockaded ? p.BlockadedOutput : 1) * (s.Contested ? p.ContestedOutput : 1) * (s.Unrecognized ? p.UnrecognizedOutput : 1) * (s.Insurgent ? p.InsurgentOutput : 1) * (1 - s.BombDamage) * (1 - s.WarDamage));

    /// <summary>Extra yearly GDP from raising one track by one level.</summary>
    public static double MarginalGain(EconomyParams p, ProvinceDef def, ProvinceState s, NationEconomy e, DevTrack track)
    {
        double i = s.Infrastructure, n = s.Industry, h = s.HumanCapital;
        switch (track)
        {
            case DevTrack.Infrastructure: i += 1; break;
            case DevTrack.Industry: n += 1; break;
            default: h += 1; break;
        }
        double before = RawOutput(p, def, Capacity(p, s, e), s.Infrastructure, s.Industry, s.HumanCapital).Times(e.TechFactor).Times(e.EnergyOutput).Total;
        double after = RawOutput(p, def, Capacity(p, s, e), i, n, h).Times(e.TechFactor).Times(e.EnergyOutput).Total;
        return Math.Max(0, after - before) * e.Calibration * e.Productivity * e.PoliticsOutput * e.DiplomacyOutput * e.CorporateOutput;
    }

    /// <summary>
    /// Cost (billions) of raising a track by one level: the GDP it adds over the payback period, scaled by terrain
    /// and by how high the level already is. Infrastructure, which pays off through the other tracks, is costed
    /// from the larger of its own gain and the average gain of the other two.
    /// </summary>
    public static double InvestCost(EconomyParams p, ProvinceDef def, ProvinceState s, NationEconomy e, DevTrack track)
    {
        double gain = MarginalGain(p, def, s, e, track);
        if (track == DevTrack.Infrastructure)
            gain = Math.Max(gain, 0.5 * (MarginalGain(p, def, s, e, DevTrack.Industry) + MarginalGain(p, def, s, e, DevTrack.HumanCapital)));
        double level = Level(s, track);
        return Math.Max(p.MinCost, p.PaybackYears * gain * p.TerrainCost[(int)def.Terrain] * (1 + level / p.LevelEscalation));
    }

    /// <summary>The development tier; the last (Automated) also needs a technology that unlocks it.</summary>
    public static int Tier(EconomyParams p, double averageDevelopment, double gdpPerCapita, bool automation = false)
    {
        int tier = 0;
        for (int i = 1; i < p.TierNames.Length; i++)
            if (averageDevelopment >= p.TierMinDevelopment[i] && gdpPerCapita >= p.TierMinGdpPerCapita[i]) tier = i;
        if (tier == p.TierNames.Length - 1 && !automation) tier--;
        return tier;
    }

    /// <summary>Social spending a nation needs (share of GDP): pensions for its old plus basic services that grow with development.</summary>
    public static double SocialRequired(EconomyParams p, double oldShare, double modernization)
        => oldShare * p.PensionRatio + p.SocialBase.At(modernization);

    /// <summary>Social spending as a share of what the nation needs (1 = fully funded).</summary>
    public static double SocialAdequacy(NationEconomy e) => e.SocialRequired > 0 ? e.Social / e.SocialRequired : 1;

    /// <summary>
    /// How far social spending falls short beyond the tolerated gap (<c>stability.neglect_grace</c>): 0 when funded or nearly so.
    /// Past the grace, neglect also costs stability, approval and private investment.
    /// </summary>
    public static double SocialNeglect(EconomyParams p, NationEconomy e) => Math.Max(0, 1 - SocialAdequacy(e) - p.NeglectGrace);

    /// <summary>Share of development drift lost to neglected schools, health and pensions.</summary>
    public static double NeglectGrowthLoss(EconomyParams p, NationEconomy e) => Math.Min(p.NeglectGrowthMax, p.NeglectGrowth * SocialNeglect(p, e));

    /// <summary>The tax rate the public accepts: higher in rich nations, and higher where an ageing population costs more in pensions.</summary>
    public static double NormalTax(EconomyParams p, NationEconomy e)
        => p.TaxNormal.At(e.Modernization) + p.TaxPensionTolerance * Math.Max(0, e.SocialRequired - p.SocialBase.At(e.Modernization) - p.TaxPensionFrom);

    /// <summary>Credit rating index (0 = best) from debt/GDP, wealth, stability and past defaults.</summary>
    public static int Rating(EconomyParams p, NationEconomy e)
    {
        if (e.DefaultMonthsLeft > 0) return p.RatingNames.Length - 1;
        int r = 0;
        while (r < p.RatingDebtThresholds.Length && e.DebtRatio > p.RatingDebtThresholds[r]) r++;
        double notches = p.PoorNotches.At(e.Modernization);
        if (e.Stability < p.UnstableBelow) notches += p.UnstableNotches;
        if (e.DefaultNotchMonthsLeft > 0) notches += p.DefaultNotches;
        return Math.Min(p.RatingNames.Length - 2, r + (int)Math.Round(notches));
    }

    public static double MarketRate(EconomyParams p, int rating) => p.RatingRates[rating];

    public static double TaxEfficiency(EconomyParams p, NationEconomy e)
        => Math.Clamp(p.Efficiency.At(e.Modernization) * (1 + p.EfficiencyStability * e.Stability) + e.TechTaxEfficiency + e.Path.TaxEfficiency + e.PoliticsTaxEfficiency, 0.1, 1.0);

    /// <summary>The reasons behind a nation's stability target, as (label, value) lines that add up to the target.</summary>
    public static List<(string Label, double Value)> StabilityTarget(EconomyParams p, NationState n)
    {
        var e = n.Economy;
        var lines = new List<(string, double)> { ("Base", p.StabBase) };
        if (e.CrisisUnrest > 0) lines.Add(("Emergencies", -e.CrisisUnrest));
        if (e.Workforce.Unrest > 0) lines.Add(("Job displacement", -e.Workforce.Unrest));
        lines.Add(("Social spending", Math.Clamp(p.SocialWeight * (SocialAdequacy(e) - 1) - p.NeglectStability * SocialNeglect(p, e), p.SocialMin, p.SocialMax)));
        double taxPenalty = Math.Clamp(-p.TaxWeight * Math.Max(0, e.TaxRate - NormalTax(p, e)), p.TaxPenaltyMin, 0);
        lines.Add(("Tax burden", taxPenalty));
        lines.Add(("Economic growth", Math.Clamp(p.GrowthWeight * JudgedGrowth(p, e), p.GrowthMin, p.GrowthMax)));
        if (e.DefaultMonthsLeft > 0) lines.Add(("Debt default", p.DefaultPenalty));
        if (e.Austerity > 0) lines.Add(("Forced spending cuts", p.ArrearsPenalty * e.Austerity));
        if (n.Status == "transitional") lines.Add(("Transitional administration", p.TransitionalPenalty));
        if (n.Trade.ShortageStability != 0) lines.Add(("Shortages", n.Trade.ShortageStability));
        if (e.TechStability != 0) lines.Add(("Technology and projects", e.TechStability));
        if (e.Path.Stability != 0) lines.Add((e.Path.Name, e.Path.Stability));
        if (e.EnergyStability != 0) lines.Add(("Electricity", e.EnergyStability));
        if (e.GovernmentStability != 0) lines.Add(("Government", e.GovernmentStability));
        if (e.LegitimacyStability != 0) lines.Add(("Legitimacy and approval", e.LegitimacyStability));
        if (e.FactionStability != 0) lines.Add(("Unhappy factions", e.FactionStability));
        if (e.UnrestStability != 0) lines.Add(("Separatist unrest", e.UnrestStability));
        if (e.CorporateStability != 0) lines.Add(("Corporate regulation", e.CorporateStability));
        if (e.DriveStability != 0) lines.Add(("No national direction", e.DriveStability));
        if (e.ClosureStability != 0) lines.Add(("Closing factories", e.ClosureStability));
        if (e.FinanceStability != 0) lines.Add(("Inflation and the business cycle", e.FinanceStability));
        return lines;
    }

    public static double StabilityTargetValue(EconomyParams p, NationState n)
    {
        double t = 0;
        foreach (var (_, v) in StabilityTarget(p, n)) t += v;
        return Math.Clamp(t, p.StabMin, p.StabMax);
    }

    /// <summary>Diminishing returns: the share of the drift that is left at a development level (half at <c>drift_slow_level</c>; a slow level of 0 turns this off).</summary>
    public static double DriftSlowdown(EconomyParams p, double level)
        => p.DriftSlowLevel > 0 ? 1 / (1 + Math.Pow(level / p.DriftSlowLevel, p.DriftSlowExponent)) : 1;

    /// <summary>
    /// Growth as the public judges it: last year's growth plus the drift lost to diminishing returns, so a mature
    /// economy is not blamed for growing more slowly than a young one.
    /// </summary>
    public static double JudgedGrowth(EconomyParams p, NationEconomy e)
        => e.Growth + p.GrowthExpectations * DriftRate(p, e) * (1 - DriftSlowdown(p, e.AverageDevelopment));

    /// <summary>Yearly development drift (private investment) before each level's own slowdown: faster for poorer and more stable nations.</summary>
    public static double DriftRate(EconomyParams p, NationEconomy e)
        => p.Drift.At(e.Modernization) * (1 + p.DriftCatchup * (1 - e.Modernization)) * Math.Max(0, 1 + p.DriftStability * e.Stability) * e.PoliticsDrift * (1 - e.Workforce.GrowthPenalty) * (1 - NeglectGrowthLoss(p, e)) * (1 - e.DriveGrowthLoss) * e.InvestmentClimate;
}
