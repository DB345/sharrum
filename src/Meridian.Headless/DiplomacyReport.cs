using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Content;
using Meridian.Sim.Diplomacy;

namespace Meridian.Headless;

/// <summary>
/// Collects diplomacy figures during an observer run: treaties by kind, blocs and their size, Council resolutions,
/// vetoes, sanctions, recognitions, rivals and average opinion; and the Phase 7 checks (the Council decides resolutions
/// every decade; most 1999 blocs still exist in 2100; average opinion between allies-and-rivals extremes).
/// </summary>
internal sealed class DiplomacyReport
{
    private readonly Simulation _sim;
    private readonly JsonArray _series = new();
    private readonly int _startYear;
    private readonly int _startBlocs;
    private int? _blocsAlive2100;
    private readonly List<int> _decidedYears = new();
    private int _lastHistoryId;

    public DiplomacyReport(Simulation sim)
    {
        _sim = sim;
        _startYear = sim.State.Clock.Date.Year;
        _startBlocs = sim.State.Diplomacy.Blocs.Count(b => b.Exists);
        RecordYear();
    }

    /// <summary>Average opinion over a fixed sample of pairs (every nation toward up to 12 others), to keep it cheap.</summary>
    private double AverageOpinion()
    {
        var s = _sim.State;
        var alive = s.Nations.Where(n => n.Exists).Select(n => n.Id).ToList();
        double sum = 0;
        int count = 0;
        for (int i = 0; i < alive.Count; i++)
            for (int k = 1; k <= 12 && k < alive.Count; k++)
            {
                sum += DiplomacyModel.Opinion(_sim, alive[i], alive[(i + k * 7) % alive.Count]);
                count++;
            }
        return count > 0 ? sum / count : 0;
    }

    public void RecordYear()
    {
        var s = _sim.State;
        var w = s.Diplomacy;
        foreach (var r in w.Council.History.Where(r => r.Id > _lastHistoryId))
            _decidedYears.Add(GameDateYear(r.DecidedDay));
        if (w.Council.History.Count > 0) _lastHistoryId = Math.Max(_lastHistoryId, w.Council.History.Max(r => r.Id));
        if (s.Clock.Date.Year == 2100 && _blocsAlive2100 is null) _blocsAlive2100 = StartBlocsAlive();
        var kinds = new JsonObject();
        foreach (var k in DiplomacyCatalog.TreatyKinds) kinds[k] = w.Treaties.Count(t => t.Kind == k);
        var blocs = w.Blocs.Where(b => b.Exists).ToList();
        _series.Add(new JsonObject
        {
            ["date"] = s.Clock.Date.ToString(),
            ["treaties"] = kinds,
            ["blocs"] = blocs.Count,
            ["blocMembers"] = blocs.Sum(b => b.Members.Count),
            ["startBlocsAlive"] = StartBlocsAlive(),
            ["permanentSeats"] = w.Council.Permanent.Count,
            ["resolutionsPassed"] = w.ResolutionsPassed,
            ["resolutionsFailed"] = w.ResolutionsFailed,
            ["vetoes"] = w.Vetoes,
            ["sanctionsActive"] = w.Council.Sanctions.Count,
            ["unrecognized"] = s.Nations.Count(n => n.Exists && !n.Diplomacy.Recognized),
            ["rivalChanges"] = w.RivalChanges,
            ["insults"] = w.Insults,
            ["envoys"] = w.Envoys.Count,
            ["avgOpinion"] = Math.Round(AverageOpinion(), 1),
            ["avgInfluence"] = Math.Round(s.Nations.Where(n => n.Exists).Average(n => n.Diplomacy.Influence), 1),
        });
    }

    private static int GameDateYear(int day) => Meridian.Sim.Core.GameDate.FromDayNumber(day).Year;

    private int StartBlocsAlive() => _sim.State.Diplomacy.Blocs.Take(_startBlocs).Count(b => b.Exists);

    private List<(int Decade, int Decided)> Decades()
    {
        int last = _sim.State.Clock.Date.Year;
        var list = new List<(int, int)>();
        for (int d = (_startYear / 10 + 1) * 10; d + 10 <= last; d += 10)
            list.Add((d, _decidedYears.Count(y => y >= d && y < d + 10)));
        return list;
    }

    public JsonObject ToJson(Defines d)
    {
        var w = _sim.State.Diplomacy;
        var range = d.GetDoubleList("sanity.diplomacy_resolutions_per_decade");
        double blocShare = d.GetDouble("sanity.diplomacy_start_blocs_alive_2100");
        var op = d.GetDoubleList("sanity.diplomacy_avg_opinion");
        var decades = Decades();
        double avg = _series.Count > 0 ? _series.Average(x => x!["avgOpinion"]!.GetValue<double>()) : 0;
        return new JsonObject
        {
            ["series"] = _series,
            ["events"] = new JsonArray(w.Events.TakeLast(60).Select(e => (JsonNode?)new JsonObject { ["day"] = e.Day, ["kind"] = e.Kind, ["text"] = e.Text }).ToArray()),
            ["resolutionsByDecade"] = new JsonObject(decades.Select(x => KeyValuePair.Create(x.Decade.ToString(), (JsonNode?)x.Decided))),
            ["sanity"] = new JsonObject
            {
                ["councilActive"] = new JsonObject { ["checked"] = decades.Count > 0,
                    ["pass"] = decades.All(x => x.Decided >= range[0] && x.Decided <= range[1]),
                    ["min"] = decades.Count > 0 ? decades.Min(x => x.Decided) : 0, ["max"] = decades.Count > 0 ? decades.Max(x => x.Decided) : 0 },
                ["blocsSurvive"] = new JsonObject { ["checked"] = _blocsAlive2100 is not null,
                    ["pass"] = _blocsAlive2100 is null || _blocsAlive2100 >= blocShare * _startBlocs, ["alive2100"] = _blocsAlive2100 ?? -1, ["start"] = _startBlocs },
                ["opinionBalanced"] = new JsonObject { ["checked"] = _series.Count > 0, ["pass"] = avg >= op[0] && avg <= op[1], ["avg"] = Math.Round(avg, 1) },
            },
        };
    }

    public string Summary()
    {
        var w = _sim.State.Diplomacy;
        if (_series.Count == 0) return "Diplomacy: not set up";
        var last = _series[^1]!.AsObject();
        return $"Diplomacy: treaties {last["treaties"]!.ToJsonString()}; blocs {last["blocs"]} ({last["blocMembers"]} memberships, {last["startBlocsAlive"]}/{_startBlocs} of 1999's; " +
               $"founded {w.BlocsFounded}, joins {w.BlocJoins}, leaves {w.BlocLeaves}, expulsions {w.BlocExpulsions}); council passed {w.ResolutionsPassed}, failed {w.ResolutionsFailed}, " +
               $"vetoed {w.Vetoes}; by decade {string.Join(" ", Decades().Select(x => $"{x.Decade}s:{x.Decided}"))}; sanctions now {last["sanctionsActive"]}; seats {last["permanentSeats"]}; " +
               $"recognitions {w.Recognitions} (unrecognized now {last["unrecognized"]}); rival changes {w.RivalChanges}; insults {w.Insults}; avg opinion {last["avgOpinion"]}; avg influence {last["avgInfluence"]}";
    }

    public static (bool Pass, JsonObject Result) CrossSeed(IReadOnlyList<JsonObject> reports)
    {
        var r = new JsonObject();
        bool pass = true;
        foreach (var key in new[] { "councilActive", "blocsSurvive", "opinionBalanced" })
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
