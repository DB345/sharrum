using Meridian.Sim.Cabinet;
using Meridian.Sim.Commands;
using Meridian.Sim.Diplomacy;

namespace Meridian.Sim.Logistics;

/// <summary>
/// Sets the mobilization level (0 peacetime, 1 partial, 2 full). Higher levels raise the manpower ceiling and the share of
/// equipment industries that serve the military, but convert civilian industry, drag on output and pay reservists.
/// Lowering the level demobilizes gradually.
/// </summary>
[CommandType("logistics.mobilize")]
public sealed class MobilizeCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Level { get; set; }

    public string? Validate(Simulation sim)
    {
        if (!LogisticsSystem.Active(sim)) return "Logistics are not modelled.";
        if (!DiplomacyActions.Valid(sim.State, Nation)) return "No active government.";
        if (Level < Mobilization.Peace || Level > Mobilization.Full) return "Unknown mobilization level.";
        var l = LogisticsSystem.Get(sim, Nation);
        if (l == null) return "No military establishment.";
        return l.Level == Level ? "Already at this level." : null;
    }

    public void Apply(Simulation sim)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        var l = LogisticsSystem.Get(sim, Nation)!;
        var m = sim.State.Nation(Nation).Military;
        double before = cat.Rules.ManpowerFactor[l.Level], after = cat.Rules.ManpowerFactor[Level];
        if (Level > l.Level)
        {
            // Reservists report at once: half of the new ceiling's headroom.
            double baseMax = before > 0 ? m.ManpowerMax / before : m.ManpowerMax;
            m.ManpowerMax = baseMax * after;
            m.Manpower = Math.Min(m.ManpowerMax, m.Manpower + 0.5 * baseMax * (after - before));
            l.DemobilizeLeft = 0;
        }
        else l.DemobilizeLeft = cat.Rules.DemobilizeMonths;
        l.Level = Level;
        sim.State.Logistics.Revision++;
        sim.State.EconomyRevision++;
        Military.MilitaryModel.Touch(sim.State);
        CabinetSystem.Log(sim, Nation, "Military", Mobilization.Names[Level], Level > 0
            ? $"Manpower ceiling ×{after:0.0}; {cat.Rules.MilitaryIndustryShare[Level]:P0} of equipment industry serves the forces."
            : "Reservists return to civilian work over the coming months.");
    }
}
