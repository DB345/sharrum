using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Content;

namespace Meridian.Headless;

internal sealed class StrategyReport(Simulation sim)
{
    private readonly int[] _initial = Top(sim);
    private int _min = sim.State.Nations.Count(n => n.Exists);
    private int _max = sim.State.Nations.Count(n => n.Exists);
    private static int[] Top(Simulation game) => PowerRanking.Calculate(game).Take(3).Select(x => x.Nation).ToArray();

    public void Observe()
    {
        int count = sim.State.Nations.Count(n => n.Exists);
        _min = Math.Min(_min, count);
        _max = Math.Max(_max, count);
    }

    public JsonObject Finish()
    {
        var ranking = PowerRanking.Calculate(sim);
        return new JsonObject
        {
            ["initial"] = new JsonArray(_initial.Select(x => (JsonNode?)x).ToArray()),
            ["final"] = new JsonArray(ranking.Take(3).Select(x => (JsonNode?)x.Nation).ToArray()),
            ["largestShare"] = ranking.Select(x => x.GdpShare).DefaultIfEmpty().Max(),
            ["minimum"] = _min, ["maximum"] = _max
        };
    }

    public static JsonObject Check(List<JsonObject> rows, Defines d)
    {
        int changed = rows.Count(r => !r["initial"]!.AsArray().Select(x => x!.GetValue<int>()).ToHashSet()
            .SetEquals(r["final"]!.AsArray().Select(x => x!.GetValue<int>())));
        int dominant = rows.Count(r => r["largestShare"]!.GetValue<double>() > d.GetDouble("strategy.gdp_limit"));
        int min = rows.Select(r => r["minimum"]!.GetValue<int>()).DefaultIfEmpty().Min();
        int max = rows.Select(r => r["maximum"]!.GetValue<int>()).DefaultIfEmpty().Max();
        return new JsonObject
        {
            ["checked"] = rows.Count, ["changed"] = changed, ["dominant"] = dominant, ["min"] = min, ["max"] = max,
            ["turnover"] = changed >= rows.Count * d.GetDouble("strategy.min_churn"),
            ["concentration"] = dominant <= rows.Count * d.GetDouble("strategy.max_dominance"),
            ["populationOfNations"] = rows.Count == 0 || min >= d.GetInt("strategy.min_nations") && max <= d.GetInt("strategy.max_nations")
        };
    }
}
