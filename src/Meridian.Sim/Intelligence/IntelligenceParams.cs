using Meridian.Sim.Content;
using System.Runtime.CompilerServices;

namespace Meridian.Sim.Intelligence;

/// <summary>Read agency, operation and movement tuning once per content set.</summary>
public sealed class IntelligenceParams(Defines d)
{
    private static readonly ConditionalWeakTable<ContentDatabase, IntelligenceParams> Cache = new();
    public static IntelligenceParams For(ContentDatabase content) =>
        Cache.GetValue(content, c => new IntelligenceParams(c.Defines));

    public int NetworkMonths { get; } = d.GetInt("intelligence.network_months");
    public double AgencyShare { get; } = d.GetDouble("intelligence.agency_share");
    public double DefenseShare { get; } = d.GetDouble("intelligence.defense_share");
    public double ActionShare { get; } = d.GetDouble("intelligence.action_share");
    public double Success { get; } = d.GetDouble("intelligence.success");
    public double Detection { get; } = d.GetDouble("intelligence.detection");
    public double Defense { get; } = d.GetDouble("intelligence.defense");
    public double LeaderRisk { get; } = d.GetDouble("intelligence.leader_risk");
    public int Opinion { get; } = d.GetInt("intelligence.opinion");
    public double Decay { get; } = d.GetDouble("intelligence.decay");
    public double Sanction { get; } = d.GetDouble("intelligence.sanction");
    public int ClaimDays { get; } = d.GetInt("intelligence.claim_days");
    public int GapDays { get; } = d.GetInt("intelligence.gap_days");
    public int Shock { get; } = d.GetInt("intelligence.shock");
    public int Campaign { get; } = d.GetInt("intelligence.campaign");
    public double Damage { get; } = d.GetDouble("intelligence.damage");
    public double Secrets { get; } = d.GetDouble("intelligence.secrets");
    public int Volunteers { get; } = d.GetInt("intelligence.volunteers");
    public double Arms { get; } = d.GetDouble("intelligence.arms");
    public int AiMonths { get; } = d.GetInt("intelligence.ai_months");
    public int Unrest { get; } = d.GetInt("intelligence.unrest");
    public int Collapse { get; } = d.GetInt("intelligence.collapse");
    public double Spawn { get; } = d.GetDouble("intelligence.spawn");
    public int Funding { get; } = d.GetInt("intelligence.funding");
    public int Units { get; } = d.GetInt("intelligence.units");
    public int MaxUnits { get; } = d.GetInt("intelligence.max_units");
    public double Pressure { get; } = d.GetDouble("intelligence.pressure");
    public int Settlement { get; } = d.GetInt("intelligence.settlement");
}
