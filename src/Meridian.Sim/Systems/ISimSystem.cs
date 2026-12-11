using Meridian.Sim.Core;

namespace Meridian.Sim.Systems;

/// <summary>
/// A unit of game logic. Systems hold no state of their own (state lives in <see cref="GameState"/>), so a
/// loaded game behaves exactly like one that never stopped. Systems run in registration order.
/// </summary>
public interface ISimSystem
{
    string Name { get; }

    /// <summary>Called once when the simulation is created or loaded: subscribe to events here.</summary>
    void Initialize(Simulation sim) { }

    void OnDay(Simulation sim) { }
    void OnMonth(Simulation sim) { }
    void OnYear(Simulation sim) { }
}

/// <summary>A system with engagements (battles, air missions, naval actions) that resolve in hourly sub-steps.</summary>
public interface IHourlySystem : ISimSystem
{
    /// <summary>True if the system has engagements to resolve today; sub-steps run only when some system is active.</summary>
    bool HasActiveWork(Simulation sim);

    void OnHour(Simulation sim, int hour);
}
