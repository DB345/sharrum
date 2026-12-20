using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;

namespace Meridian.Sim.Finance;

/// <summary>One kind of tax in the mix: collection efficiency (poor → rich) and side effects per unit of extra share.</summary>
public sealed record TaxDef(string Id, string Name, double[] Efficiency, double Stability, double Investment, double Inflation, double Output)
{
    public double EfficiencyAt(double modernization) => Efficiency[0] + (Efficiency[1] - Efficiency[0]) * Math.Clamp(modernization, 0, 1);
}

/// <summary>Balance values from content/finance.json "rules" (see the file for meanings).</summary>
public sealed class FinanceRules
{
    public double MixStep { get; init; }
    public double MixEffectScale { get; init; }
    public double[] TargetInflation { get; init; } = [0.06, 0.02];
    public double NeutralReal { get; init; }
    public double InflationPass { get; init; }
    public double ExpectationsPass { get; init; }
    public double[] Anchoring { get; init; } = [0.3, 0.7];
    public double GapInflation { get; init; }
    public double ImportInflation { get; init; }
    public double DepreciationInflation { get; init; }
    public double PrintingInflation { get; init; }
    public double RateInflation { get; init; }
    public double InflationMin { get; init; }
    public double InflationMax { get; init; }
    public double TaylorInflation { get; init; }
    public double TaylorGap { get; init; }
    public double BiasStep { get; init; }
    public double RateMin { get; init; }
    public double RateMax { get; init; }
    public double RateSmoothing { get; init; }
    public double DemandSensitivity { get; init; }
    public double DemandMin { get; init; }
    public double DemandMax { get; init; }
    public double[] PotentialTrend { get; init; } = [0.05, 0.022];
    public double PotentialAdjust { get; init; }
    public double CurrencyRate { get; init; }
    public double CurrencyTrade { get; init; }
    public double CurrencyInflation { get; init; }
    public double CurrencyDebt { get; init; }
    public double CurrencyDefault { get; init; }
    public double CurrencyAdjust { get; init; }
    public double CurrencyMin { get; init; }
    public double CurrencyMax { get; init; }
    public double ImportPassThrough { get; init; }
    public double ExportBoost { get; init; }
    public double FloatingShare { get; init; }
    public double RatePassThrough { get; init; }
    public double SurpriseErosion { get; init; }
    public double[] DomesticShare { get; init; } = [0.4, 0.8];
    public double InflationStability { get; init; }
    public double InflationTolerance { get; init; }
    public double InflationStabilityMin { get; init; }
    public double RecessionStability { get; init; }
    public double RecessionStabilityMin { get; init; }
    public double TanziThreshold { get; init; }
    public double Tanzi { get; init; }
    public double ArrearsYield { get; init; }
    public double ArrearsMax { get; init; }
    public double MaintenanceShare { get; init; }
    public double MaintenanceDecay { get; init; }
    public double RecessionGap { get; init; }
    public int RecessionMonths { get; init; } = 1;
    public double OverheatGap { get; init; }
    public double OverheatInflation { get; init; }
    public int LadderYears { get; init; }
    public int[] IssueYears { get; init; } = [];
    public int RolloverClosedRating { get; init; }
    public double PrintMax { get; init; }
    public double RestructureDebtRatio { get; init; }
    public double RestructureInterestShare { get; init; }
    public double RestructureHaircut { get; init; }
    public double RestructureLenderHaircut { get; init; }
    public int RestructureExtendYears { get; init; }
    public int RestructureNotchMonths { get; init; }
    public double RestructureStability { get; init; }
    public int RestructureCooldownYears { get; init; }
    public string FundName { get; init; } = "";
    public double FundQuota { get; init; }
    public double FundTarget { get; init; }
    public int FundMinRating { get; init; }
    public double FundRate { get; init; }
    public int FundYears { get; init; }
    public double FundAccess { get; init; }
    public int FundMonths { get; init; }
    public int FundEligibleRating { get; init; }
    public int FundCooldownYears { get; init; }
    public double FundEligibleInterest { get; init; }
    public double LoanSpread { get; init; }
    public double LoanMaxShare { get; init; }
    public double LoanOpinion { get; init; }
    public double LoanOpinionDecay { get; init; }
    public double LoanDefaultOpinion { get; init; }
    public int OfferMonths { get; init; }
    public int AiReviewMonths { get; init; }
    public double AiLendTreasuryMonths { get; init; }
    public double AiLendOpinion { get; init; }
    public double AiLendShare { get; init; }
    public double AiRestructureDebtRatio { get; init; }
    public double AiPrintDebtRatio { get; init; }
}

public sealed class FinanceCatalog
{
    public const int Income = 0, Corporate = 1, Consumption = 2, Customs = 3, Kinds = 4;

    public IReadOnlyList<TaxDef> Taxes { get; }
    public double[][] MixByModel { get; }
    public double[] MixPoor { get; }
    public FinanceRules Rules { get; }
    public bool Present { get; }

    private sealed record FileJson(TaxDef[] Taxes, double[][] MixByModel, double[] MixPoor, FinanceRules Rules);

    private static readonly ConditionalWeakTable<ContentDatabase, FinanceCatalog> Cache = new();

    public static FinanceCatalog For(ContentDatabase content)
    {
        lock (Cache) return Cache.GetValue(content, c => new FinanceCatalog(c));
    }

    private FinanceCatalog(ContentDatabase content)
    {
        if (!content.Documents.TryGetValue("finance.json", out var doc))
        {
            Taxes = []; MixByModel = []; MixPoor = []; Rules = new FinanceRules();
            return;
        }
        var file = doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        string[] ids = ["income", "corporate", "consumption", "customs"];
        if (file.Taxes.Length != Kinds || file.Taxes.Select(t => t.Id).Where((id, i) => id != ids[i]).Any())
            throw new InvalidDataException("finance.json: taxes must be income, corporate, consumption, customs in that order.");
        foreach (var mix in file.MixByModel.Append(file.MixPoor))
            if (mix.Length != Kinds || Math.Abs(mix.Sum() - 1) > 1e-6) throw new InvalidDataException("finance.json: each tax mix has four shares that add to 1.");
        if (file.Rules.IssueYears.Length == 0) throw new InvalidDataException("finance.json: issueYears must list a maturity per rating.");
        Taxes = file.Taxes; MixByModel = file.MixByModel; MixPoor = file.MixPoor; Rules = file.Rules;
        Present = true;
    }

    /// <summary>The usual 1999 tax mix for an economic model, shifted toward indirect taxes for poorer nations.</summary>
    public double[] DefaultMix(int model, double modernization)
    {
        var rich = MixByModel[Math.Clamp(model, 0, MixByModel.Length - 1)];
        double m = Math.Clamp(modernization, 0, 1);
        return Enumerable.Range(0, Kinds).Select(i => MixPoor[i] + (rich[i] - MixPoor[i]) * m).ToArray();
    }
}
