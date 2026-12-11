using Meridian.Sim.Trade;

namespace Meridian.Sim.Technology;

/// <summary>
/// Stand-ins for technology effects until the tech tree exists (Phase 5). Each hook is a smooth function of the
/// date and a nation's modernization, with every number in defines.json (trade.*). Phase 5 replaces the bodies
/// with research progress; callers stay the same.
/// </summary>
public static class TechHooks
{
    /// <summary>
    /// Energy transition progress (0..1): a logistic curve centred on trade.transition_midpoint, reached later
    /// by poorer nations (up to trade.transition_lag_poor years).
    /// </summary>
    public static double EnergyTransition(TradeParams p, double year, double modernization)
    {
        double mid = p.TransitionMidpoint + p.TransitionLagPoor * (1 - modernization);
        return 1 / (1 + Math.Exp(-(year - mid) / p.TransitionWidth));
    }

    /// <summary>Known deposit potential relative to 1999 surveys: grows with exploration and mining technology.</summary>
    public static double DiscoveryFactor(TradeParams p, double yearsSince1999) => Math.Pow(1 + p.DiscoveryRate, Math.Max(0, yearsSince1999));
}
