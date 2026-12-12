using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Content;
using Meridian.Sim.Politics;

namespace Meridian.Headless;

/// <summary>
/// Collects politics figures during an observer run: governments by type, approval and legitimacy, elections, coups,
/// revolutions, collapses, reforms, separatism, migration and new nations; and the Phase 6 checks (democracies hold
/// elections on schedule; 10-40 changes of government per decade worldwide; 0-10 new nations by 2100).
/// </summary>
internal sealed class PoliticsReport
{
    private readonly Simulation _sim;
    private readonly PoliticsCatalog _cat;
    private readonly JsonArray _series = new();
    private readonly int _startYear;

    public PoliticsReport(Simulation sim)
    {
        _sim = sim;
        _cat = PoliticsCatalog.For(sim.Content);
        _startYear = sim.State.Clock.Date.Year;
        RecordYear();
    }

    public void RecordYear()
    {
        var s = _sim.State;
        var w = s.Politics;
        var nations = s.Nations.Where(n => n.Exists && n.Economy.Gdp > 0).ToList();
        if (nations.Count == 0) return;
        var govs = new JsonObject();
        foreach (var g in _cat.Governments) govs[g.Id] = nations.Count(n => n.Politics.Government == g.Index);
        double pop = nations.Sum(n => n.Economy.Population);
        _series.Add(new JsonObject
        {
            ["date"] = s.Clock.Date.ToString(),
            ["nations"] = nations.Count,
            ["governments"] = govs,
            ["avgApproval"] = Math.Round(nations.Average(n => n.Politics.Approval), 1),
            ["avgLegitimacy"] = Math.Round(nations.Average(n => n.Politics.Legitimacy), 1),
            ["avgStability"] = Math.Round(nations.Average(n => n.Economy.Stability), 2),
            ["elections"] = w.Elections,
            ["coups"] = w.Coups,
            ["backslides"] = w.Backslides,
            ["revolutions"] = w.Revolutions,
            ["collapses"] = w.Collapses,
            ["reforms"] = w.Reforms,
            ["governmentChanges"] = w.ChangeYears.Count,
            ["newNations"] = w.NewNationYears.Count,
            ["provincesRebelling"] = s.Provinces.Count(p => p.Owner != 0 && p.RebellionMonths > 0),
            ["avgSeparatism"] = Math.Round(s.Provinces.Where(p => p.Owner != 0).Average(p => p.Separatism), 1),
            ["migrantsMillions"] = Math.Round(nations.Sum(n => n.Politics.Immigrants) / 1e6, 2),
            ["immigrantShare"] = Math.Round(nations.Sum(n => n.Politics.ImmigrantShare * n.Economy.Population) / Math.Max(1, pop), 4),
        });
    }

    private List<(int Decade, int Changes)> Decades()
    {
        int last = _sim.State.Clock.Date.Year; // decades fully simulated: [d, d+9] with d+10 <= last
        var list = new List<(int, int)>();
        for (int d = (_startYear / 10 + 1) * 10; d + 10 <= last; d += 10)
            list.Add((d, _sim.State.Politics.ChangeYears.Count(y => y >= d && y < d + 10)));
        return list;
    }

    public JsonObject ToJson(Defines d)
    {
        var w = _sim.State.Politics;
        var range = d.GetDoubleList("sanity.politics_changes_per_decade");
        var nn = d.GetDoubleList("sanity.politics_new_nations_2100");
        var decades = Decades();
        int by2100 = w.NewNationYears.Count(y => y < 2100);
        bool reached2100 = _sim.State.Clock.Date.Year >= 2100;
        return new JsonObject
        {
            ["series"] = _series,
            ["events"] = new JsonArray(w.Events.Select(e => (JsonNode?)new JsonObject { ["day"] = e.Day, ["kind"] = e.Kind, ["text"] = e.Text }).ToArray()),
            ["changesByDecade"] = new JsonObject(decades.Select(x => KeyValuePair.Create(x.Decade.ToString(), (JsonNode?)x.Changes))),
            ["sanity"] = new JsonObject
            {
                ["electionsOnSchedule"] = new JsonObject { ["checked"] = w.Elections > 0, ["pass"] = w.LateElections == 0, ["elections"] = w.Elections, ["late"] = w.LateElections },
                ["changesPerDecade"] = new JsonObject { ["checked"] = decades.Count > 0,
                    ["pass"] = decades.All(x => x.Changes >= range[0] && x.Changes <= range[1]),
                    ["min"] = decades.Count > 0 ? decades.Min(x => x.Changes) : 0, ["max"] = decades.Count > 0 ? decades.Max(x => x.Changes) : 0 },
                ["newNations2100"] = new JsonObject { ["checked"] = reached2100, ["pass"] = !reached2100 || (by2100 >= nn[0] && by2100 <= nn[1]), ["count"] = by2100 },
            },
        };
    }

    public string Summary()
    {
        var w = _sim.State.Politics;
        if (_series.Count == 0) return "Politics: not set up";
        var last = _series[^1]!.AsObject();
        var decades = Decades();
        return $"Politics: governments {last["governments"]!.ToJsonString()}; approval {last["avgApproval"]} legitimacy {last["avgLegitimacy"]}; " +
               $"elections {w.Elections} (late {w.LateElections}); changes {w.ChangeYears.Count} (coups {w.Coups}, backslides {w.Backslides}, revolutions {w.Revolutions}, collapses {w.Collapses}, reforms {w.Reforms}); " +
               $"by decade {string.Join(" ", decades.Select(x => $"{x.Decade}s:{x.Changes}"))}; new nations {w.NewNationYears.Count} (by 2100: {w.NewNationYears.Count(y => y < 2100)}) " +
               $"[{string.Join(",", w.NewNationYears)}]; rebelling provinces {last["provincesRebelling"]}, avg separatism {last["avgSeparatism"]}; migrants {last["migrantsMillions"]}M/yr";
    }

    public static (bool Pass, JsonObject Result) CrossSeed(IReadOnlyList<JsonObject> reports)
    {
        var r = new JsonObject();
        bool pass = true;
        foreach (var key in new[] { "electionsOnSchedule", "changesPerDecade", "newNations2100" })
        {
            int checkedSeeds = 0;
            bool ok = true;
            foreach (var e in reports)
            {
                var c = e["sanity"]![key]!;
                if (!c["checked"]!.GetValue<bool>()) continue;
                checkedSeeds++;
                ok &= c["pass"]!.GetValue<bool>();
            }
            r[key] = ok;
            r[key + "SeedsChecked"] = checkedSeeds;
            pass &= ok;
        }
        return (pass, r);
    }
}
