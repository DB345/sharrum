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
        int year = sim.State.Clock.Date.Year;
        if (year == _lastYear) return;
        _lastYear = year;
        if (year % 10 == 0) _decades[year.ToString(System.Globalization.CultureInfo.InvariantCulture)] = Leaders();
    }

    private int _lastYear;
    private readonly JsonObject _decades = new();

    /// <summary>The 20 strongest nations with what could make them decline.</summary>
    private JsonArray Leaders() => new(PowerRanking.Calculate(sim).Take(20).Select(x =>
    {
        var n = sim.State.Nation(x.Nation);
        var e = n.Economy;
        double gdp = Math.Max(1e-9, e.Gdp);
        return (JsonNode)new JsonObject
        {
            ["id"] = x.Nation, ["name"] = n.Name, ["score"] = Math.Round(x.Score, 4), ["gdpShare"] = Math.Round(x.GdpShare, 4),
            ["old"] = Math.Round(e.Old / Math.Max(1, e.Working), 3), ["debt"] = Math.Round(e.DebtRatio, 3),
            ["military"] = Math.Round(e.SpendMilitary * 12 / gdp, 4), ["strategic"] = Math.Round(e.SpendStrategic * 12 / gdp, 4),
            ["industry"] = Math.Round(e.Manufacturing / gdp, 3), ["development"] = Math.Round(e.AverageDevelopment, 1),
            ["growth"] = Math.Round(e.Growth, 4), ["population"] = Math.Round(e.Population / 1e6, 1), ["stability"] = Math.Round(e.Stability, 2),
            ["strain"] = Math.Round(e.Strain, 1), ["declining"] = e.Declining,
            ["lost"] = Math.Round(Meridian.Sim.Economy.Decline.LostIndustry(Meridian.Sim.Economy.DeclineParams.For(sim.Content), e), 3),
        };
    }).ToArray());

    public JsonObject Finish()
    {
        var ranking = PowerRanking.Calculate(sim);
        return new JsonObject
        {
            ["initial"] = new JsonArray(_initial.Select(x => (JsonNode?)x).ToArray()),
            ["final"] = new JsonArray(ranking.Take(3).Select(x => (JsonNode?)x.Nation).ToArray()),
            ["largestShare"] = ranking.Select(x => x.GdpShare).DefaultIfEmpty().Max(),
            ["minimum"] = _min, ["maximum"] = _max, ["decades"] = _decades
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
