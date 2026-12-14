using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Deterrence;

namespace Meridian.Headless;

/// <summary>Check project progression and diplomatic status at each annual sample.</summary>
internal sealed class DeterrenceReport(Simulation sim)
{
    private readonly JsonArray series = new();
    private bool valid = true;

    public void RecordYear()
    {
        var s = sim.State;
        var states = s.Nations.Where(n => n.Exists).Select(n => n.Strategic).ToList();
        // A total loss of deterrence in the opening decade signals broken funding.
        if (s.Clock.Date.Year <= 2009) valid &= states.Any(x => x.Tier != Tier.None);
        valid &= states.All(x => Enum.IsDefined(x.Tier) && x.Defense >= Tier.None && x.Defense <= Tier.Regional &&
            x.Months >= 0 && (x.Project == Project.None ? x.Months == 0 : x.Months < Strategy.Duration(sim, x.Project)));
        series.Add(new JsonObject
        {
            ["year"] = s.Clock.Date.Year,
            ["powers"] = states.Count(x => x.Tier > Tier.None),
            ["programs"] = states.Count(x => x.Project != Project.None),
            ["gaps"] = s.Nations.Count(n => n.Exists && Strategy.Gap(s, n))
        });
    }

    public JsonObject Collect() => new()
    {
        ["series"] = series,
        ["completed"] = sim.State.Nations.Sum(n => n.Strategic.Completed),
        ["treaties"] = sim.State.Nations.Sum(n => n.Strategic.Treaties),
        ["crises"] = sim.State.Nations.Sum(n => n.Strategic.LooseEvents),
        ["pass"] = valid && !sim.Content.Defines.GetBool("deterrence.NUKE_LAST_RESORT_ENABLED")
    };
}
