using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Affairs;

public record Risk(string Title,string Good,int Origin,int Place,string Channel,double Chance,double Impact,int[] Others,double Shipping,string Story);

public sealed class PolicyBook
{
    private static readonly ConditionalWeakTable<ContentDatabase,PolicyBook> Cache = new();
    public static PolicyBook For(Simulation sim) => Cache.GetValue(sim.Content, content =>
    {
        var book=content.Documents["statecraft.json"].Deserialize<PolicyBook>()!;
        foreach(var r in book.Risks)
            if (GoodsCatalog.For(content).IndexOf(r.Good)<0 || r.Origin>sim.State.Nations.Count ||
                r.Place>sim.State.Provinces.Count || r.Others.Any(i=>i>sim.State.Nations.Count) ||
                (r.Channel!="" && !sim.Map.Chokepoints.Any(c=>c.Id==r.Channel)))
                throw new InvalidDataException("Invalid supply risk "+r.Title);
        return book;
    });
    public required Risk[] Risks { get; init; }
    public required int Duration { get; init; }
    public required int Recovery { get; init; }
    public required int Cooldown { get; init; }
    public required double Escalate { get; init; }
    public required double WarRepeat { get; init; }
    public required int Disruptions { get; init; }
    public required int WaterCount { get; init; }
    public required int CreditCount { get; init; }
    public required int PauseDays { get; init; }
    public required double ReserveMonths { get; init; }
    public required double ReleaseRate { get; init; }
    public required double RationRate { get; init; }
    public required double RationCost { get; init; }
    public required double SummitCost { get; init; }
    public required int SummitSize { get; init; }
    public required double ReopenCost { get; init; }
    public required double CloseCost { get; init; }
    public required double CutCost { get; init; }
    public required double DiplomaticHit { get; init; }
    public required double Decay { get; init; }
    public required double AiPledge { get; init; }
    public required int PlantMonths { get; init; }
    public required double PlantCost { get; init; }
    public required double PlantExpansion { get; init; }
    public required int PlantWorkers { get; init; }
    public required int CapacityMax { get; init; }
    public required double PrivateShare { get; init; }
    public required double Ownership { get; init; }
    public required int ProjectLimit { get; init; }
    public required double LabGain { get; init; }
    public required double Development { get; init; }
    public required double BondShare { get; init; }
    public required int BondYears { get; init; }
    public required double BondSpread { get; init; }
    public required double RateStep { get; init; }
    public required double StressPass { get; init; }
    public required double NormalInflation { get; init; }
    public required double PolicyDrag { get; init; }
    public required double ApprovalCost { get; init; }
    public required double TreasuryBuffer { get; init; }
    public required double GovernmentCost { get; init; }
    public required double LobbyCost { get; init; }
    public required double VoteBonus { get; init; }
    public required double LegitimacyWeight { get; init; }
    public required double WhipTarget { get; init; }
    public required double FailedVote { get; init; }
    public required double CabinetBonus { get; init; }
    public required int Term { get; init; }
    public required double Aid { get; init; }
    public required double Loan { get; init; }
    public required int AccordMonths { get; init; }
    public required double Trust { get; init; }
    public required double Breach { get; init; }
    public required double AccordScore { get; init; }
    public required double DealCost { get; init; }
    public required double CreditScore { get; init; }
    public required int ResponseMonths { get; init; }
    public required double ReserveCall { get; init; }
    public required double CallCost { get; init; }
    public required int CallMonths { get; init; }
    public required double SupplyMonths { get; init; }
    public required double ProductionRate { get; init; }
    public required double CampaignUse { get; init; }
    public required double BattleUse { get; init; }
    public required double MinimumSupply { get; init; }
    public required double RetreatPoint { get; init; }
    public required double Push { get; init; }
    public required double LossRisk { get; init; }
    public required double Relief { get; init; }
    public required double Coercion { get; init; }
    public required int YearsGoal { get; init; }
    public required double GoalReward { get; init; }
    public required double TargetGrowth { get; init; }
    public required int TargetTech { get; init; }
    public required int TargetJobs { get; init; }
    public required int TargetAccords { get; init; }
    public required double TargetEnergy { get; init; }
    public required double TargetPower { get; init; }
    public required double Installment { get; init; }
    public required int LegislativeTime { get; init; }
    public required double ReleaseShare { get; init; }
    public required int NewsLimit { get; init; }
    public required int WarReview { get; init; }
    public required double FactoryBoost { get; init; }
    public required double CorruptionPenalty { get; init; }
}
