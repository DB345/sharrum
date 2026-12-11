namespace Meridian.Sim.Systems;

/// <summary>
/// Phase 0 placeholder that exercises every pulse and the RNG so determinism and save/load tests have
/// something to check before real systems exist. Its effects are confined to "heartbeat.*" variables.
/// Remove it once real monthly/yearly systems use the RNG (logged in DECISIONS.md).
/// </summary>
public sealed class HeartbeatSystem : ISimSystem
{
    public string Name => "heartbeat";

    public void OnDay(Simulation sim)
    {
        var v = sim.State.Variables;
        v.TryGetValue("heartbeat.days", out var d);
        v["heartbeat.days"] = d + 1;
    }

    public void OnMonth(Simulation sim)
    {
        var defs = sim.Content.Defines;
        var v = sim.State.Variables;
        v.TryGetValue("heartbeat.walk", out var walk);
        double step = defs.GetDouble("heartbeat.monthly_step");
        walk += sim.State.Rng.NextDouble(-step, step);
        double limit = defs.GetDouble("heartbeat.walk_limit");
        v["heartbeat.walk"] = Math.Clamp(walk, -limit, limit);
    }

    public void OnYear(Simulation sim)
    {
        var v = sim.State.Variables;
        v.TryGetValue("heartbeat.years", out var y);
        v["heartbeat.years"] = y + 1;
    }
}
