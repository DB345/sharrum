using System.Collections.Immutable;
using Meridian.Sim.Industry;

namespace Meridian.Sim.Logistics;

/// <summary>One supply kind for the viewer. Quantities are in <see cref="Unit"/>; flows per month.</summary>
public sealed record SupplyRow(string Id, string Name, string Unit, bool Durable, double Inventory, double Requirement, double Ratio,
    double Produced, double Used, double Sunk, double WarBurn, double MonthsAtWar, double IndustryLimit, double UnitPrice);

/// <summary>A line of the war-exhaustion breakdown (points added last month).</summary>
public sealed record ExhaustionRow(string Cause, double Points);

/// <summary>A mobilization option with its consequences, as the host would apply it.</summary>
public sealed record MobilizationOption(int Level, string Name, double ManpowerFactor, double IndustryShare, double CivilianConversion,
    double OutputDrag, double MonthlyCost, string? Problem);

/// <summary>The viewer's logistics, mobilization and war sustainability (immutable).</summary>
public sealed record LogisticsDesk(int Nation, long Revision, int Level, string LevelName, int DemobilizeMonthsLeft, double Drag,
    double MobilizationCost, double Procurement, ImmutableArray<SupplyRow> Supplies, ImmutableArray<ExhaustionRow> Exhaustion,
    double WarExhaustion, double Sustainability, string Limit, double MonthsLeft, double Lift, double OverseasDemand,
    double LandFactor, double AirFactor, double NavalFactor, ImmutableArray<MobilizationOption> Options)
{
    public static LogisticsDesk? Build(Simulation sim, int nation)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        if (!cat.Present || nation <= 0 || LogisticsSystem.Get(sim, nation) is not { } l) return null;
        var n = sim.State.Nation(nation);
        var icat = IndustryCatalog.For(sim.Content);
        int posture = sim.State.Affairs.Get(nation).Posture;
        var rows = ImmutableArray.CreateBuilder<SupplyRow>(LogisticsCatalog.Kinds);
        for (int k = 0; k < LogisticsCatalog.Kinds; k++)
        {
            var kind = cat.Supplies[k];
            double burn = kind.Durable ? 0 : l.Burn[k] * (1 + posture * cat.Rules.PostureUse);
            rows.Add(new SupplyRow(kind.Id, kind.Name, kind.Unit, kind.Durable, l.Inventory[k], l.Requirement[k], LogisticsSystem.Ratio(l, k),
                l.Produced[k], l.Used[k], l.Sunk[k], burn, burn > 1e-9 ? l.Inventory[k] / burn : double.PositiveInfinity,
                LogisticsSystem.IndustryLimit(sim, cat, icat, nation, k, l.Level), kind.Price));
        }
        var exhaustion = LogisticsSystem.ExhaustionCauses.Select((c, i) => new ExhaustionRow(c, l.Exhaustion.Length > i ? l.Exhaustion[i] : 0)).ToImmutableArray();
        var (value, limit, months) = LogisticsSystem.Sustainability(sim, cat, n, l);
        var options = Enumerable.Range(0, 3).Select(level => new MobilizationOption(level, Mobilization.Names[level], cat.Rules.ManpowerFactor[level],
            cat.Rules.MilitaryIndustryShare[level], cat.Rules.CivilianConversion[level], cat.Rules.MobilizationDrag[level],
            n.Economy.Gdp * cat.Rules.MobilizationCost[level] / 12, new MobilizeCommand { Nation = nation, Level = level }.Validate(sim))).ToImmutableArray();
        return new LogisticsDesk(nation, sim.State.Logistics.Revision, l.Level, Mobilization.Names[l.Level], l.DemobilizeLeft, l.Drag, l.MobilizationCost,
            l.Procurement, rows.MoveToImmutable(), exhaustion, n.Military.WarExhaustion, Military.MilitaryModel.AtWar(sim.State, nation) ? value : 1,
            limit, months, l.Lift, l.Overseas, Affairs.Governance.Factor(sim, nation, 0), Affairs.Governance.Factor(sim, nation, 1),
            Affairs.Governance.Factor(sim, nation, 2), options);
    }
}
