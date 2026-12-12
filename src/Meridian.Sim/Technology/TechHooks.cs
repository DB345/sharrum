using Meridian.Sim.Trade;

namespace Meridian.Sim.Technology;

/// <summary>
/// World-level stand-ins for effects with no tech of their own. The energy transition now comes from each
/// nation's energy techs (<see cref="TechModel.Transition"/>); extraction techs scale potential per owner.
/// </summary>
public static class TechHooks
{
    /// <summary>Known deposit potential relative to 1999 surveys: grows with exploration everywhere.</summary>
    public static double DiscoveryFactor(TradeParams p, double yearsSince1999) => Math.Pow(1 + p.DiscoveryRate, Math.Max(0, yearsSince1999));
}
