using System.Collections.Immutable;

namespace Meridian.Sim.Trade;

public sealed record HostOffer(int Id, string Name, bool Rival, double Setup, double Savings);
public sealed record OffshoreSite(IndustrySector Sector, string Host, bool StrategicRisk, double Cost);
public sealed record HostedSite(IndustrySector Sector, string Owner, double Value);

public sealed record WorkforceView(int Nation, bool Automated, bool Default, double JobShare, double Unemployment, double Labor, double Unrest,
    double Savings, double Investment, int ExitMonths, double Pending, EmploymentPolicy Policy,
    double TrainingCost, double IncomeCost, ImmutableArray<HostOffer> Offers,
    ImmutableArray<OffshoreSite> Abroad, ImmutableArray<HostedSite> Hosted)
{
    public static WorkforceView? Build(Simulation sim, int nation)
    {
        if (nation == 0) return null;
        var s = sim.State;
        var n = s.Nation(nation);
        var w = n.Economy.Workforce;
        var setup = WorkforceSystem.Rate(sim, "setup");
        return new(nation, n.Economy.Automation, n.Economy.DefaultMonthsLeft > 0, w.JobShare, w.Unemployment, w.Labor, w.Unrest, w.Savings, w.Investment,
            w.ExitMonths, w.Pending, w.Policy, WorkforceSystem.PolicyCost(sim, n, EmploymentPolicy.Retraining),
            WorkforceSystem.PolicyCost(sim, n, EmploymentPolicy.BasicIncome),
            WorkforceSystem.Offers(sim, n).OrderByDescending(o => o.Saving)
                .Select(o => new HostOffer(o.Host.Id, o.Host.Name, WorkforceSystem.Rival(n, o.Host), setup * o.Value, o.Saving)).ToImmutableArray(),
            w.Abroad.Select(f => new OffshoreSite(f.Sector, s.Nation(f.Host).Name,
                f.Sector != IndustrySector.ConsumerGoods && WorkforceSystem.Rival(n, s.Nation(f.Host)),
                WorkforceSystem.ReturnCost(sim, n, f))).ToImmutableArray(),
            s.Nations.Where(x => x.Exists).SelectMany(x => x.Economy.Workforce.Abroad.Where(f => f.Host == nation)
                .Select(f => new HostedSite(f.Sector, x.Name, f.Value))).ToImmutableArray());
    }
}
