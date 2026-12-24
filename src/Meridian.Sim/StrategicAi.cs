using System.Collections.Immutable;
using Meridian.Sim.Core;
using Meridian.Sim.Military;
using Meridian.Sim.Politics;
using Meridian.Sim.World;

namespace Meridian.Sim;

public readonly record struct Utility(double Gain, double Risk = 0, double Weight = 1, double Opportunity = 0)
{
    public double Score => Gain * Weight * (1 + Opportunity) - Risk;
}

public sealed record Decision(int Nation, GameDate Date, string Area, string Action, string Reason, Utility Value);

/// <summary>Scores are comparable within one choice. Traces are diagnostic, never read by gameplay.</summary>
public sealed class StrategicAi
{
    private readonly Simulation _sim;
    private readonly int _days;
    private readonly double _personality, _opportunity, _exhaustion;
    private ImmutableDictionary<(int, string), Decision> _latest = ImmutableDictionary<(int, string), Decision>.Empty;

    public StrategicAi(Simulation sim)
    {
        _sim = sim;
        var d = sim.Content.Defines;
        _days = d.GetInt("strategy.review_days");
        _personality = d.GetDouble("strategy.personality");
        _opportunity = d.GetDouble("strategy.opportunity");
        _exhaustion = d.GetDouble("strategy.exhaustion");
    }

    // Review exactly once in the last week, using the upcoming pulse for interval checks.
    public IEnumerable<NationState> Review(int interval, int offset = 0, string department = "")
    {
        var s = _sim.State;
        var d = s.Clock.Date;
        int left = GameDate.DaysInMonth(d.Year, d.Month) - d.Day;
        if (left >= _days) yield break;
        int month = (d.Year - 1999) * 12 + d.Month + 1;
        foreach (var n in s.Nations)
            if (Affairs.Departments.Runs(s, n, department) && n.Economy.Gdp > 0 &&
                (month + n.Id + offset) % interval == 0 && (n.Id / interval) % _days == left)
                yield return n;
    }

    public double Weight(NationState n, double bias, bool civic = false)
    {
        var gov = PoliticsCatalog.For(_sim.Content).Governments[n.Politics.Government];
        double preference = civic ? (gov.Elections ? 1 : -1) : gov.Research - 1;
        return Math.Max(0, 1 + _personality * (bias - 1 + preference));
    }

    public Utility Foreign(NationState n, NationState target, double gain, double risk = 0)
    {
        var s = _sim.State;
        int signals = (target.Agency.Group != null ? 1 : 0) +
            (Deterrence.Strategy.Gap(s, target) ? 1 : 0) +
            (target.Military.WarExhaustion > _exhaustion ? 1 : 0) +
            (Brakes.UnderSanctions(s, target.Id) ? 1 : 0);
        return new(gain, risk, Weight(n, n.Politics.Bias.Military), signals * _opportunity);
    }

    public void Record(int nation, string area, string action, string reason, Utility value)
    {
        if (nation <= 0 || _sim.State.IsHuman(nation)) return;
        _latest = _latest.SetItem((nation, area), new(nation, _sim.State.Clock.Date, area, action, reason, value));
    }

    public ImmutableDictionary<(int, string), Decision> Snapshot() => _latest;
}
