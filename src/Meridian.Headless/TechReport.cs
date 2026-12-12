using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Technology;

namespace Meridian.Headless;

/// <summary>
/// Collects technology figures during an observer run: yearly leader and median era and tech counts, how techs
/// were acquired, world projects, and the ROADMAP Phase 5 checks (the leader is at most one era ahead of the median
/// by 2100; every era is reached by someone by 2150). A check whose year the run does not reach is skipped.
/// </summary>
internal sealed class TechReport
{
    private readonly Simulation _sim;
    private readonly TechCatalog _cat;
    private readonly JsonArray _series = new();
    private readonly List<(int Year, int Leader, int Median)> _eras = new();
    private readonly int[] _sources = new int[Enum.GetValues<TechSource>().Length];
    private int _lastDay;

    public TechReport(Simulation sim)
    {
        _sim = sim;
        _cat = TechCatalog.For(sim.Content);
        _lastDay = sim.State.Clock.Date.DayNumber;
        RecordYear();
    }

    private static double Median(List<int> v)
    {
        if (v.Count == 0) return 0;
        var s = v.OrderBy(x => x).ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : 0.5 * (s[s.Count / 2 - 1] + s[s.Count / 2]);
    }

    public void RecordYear()
    {
        var s = _sim.State;
        var nations = s.Nations.Where(n => n.Exists && n.Tech.Known.Length == _cat.Count).ToList();
        if (nations.Count == 0) return;
        var counts = nations.Select(n => n.Tech.KnownCount).ToList();
        var eras = nations.Select(n => n.Tech.Era).ToList();
        int today = s.Clock.Date.DayNumber;
        var bySource = new int[_sources.Length];
        foreach (var n in nations)
            foreach (var ev in n.Tech.Recent)
                if (ev.Day > _lastDay && ev.Day <= today) bySource[(int)ev.Source]++;
        _lastDay = today;
        for (int i = 0; i < bySource.Length; i++) _sources[i] += bySource[i];
        var leader = nations.OrderByDescending(n => n.Tech.KnownCount).ThenBy(n => n.Id).First();
        int medianEra = (int)Math.Floor(Median(eras));
        _eras.Add((s.Clock.Date.Year, eras.Max(), medianEra));
        _series.Add(new JsonObject
        {
            ["date"] = s.Clock.Date.ToString(),
            ["leader"] = leader.Name,
            ["leaderTechs"] = leader.Tech.KnownCount,
            ["leaderResearchPoints"] = Math.Round(leader.Tech.ResearchPoints, 2),
            ["anchoredByNow"] = _cat.Techs.Count(t => t.Year <= s.Clock.Date.Year),
            ["medianTechs"] = Median(counts),
            ["minTechs"] = counts.Min(),
            ["leaderEra"] = eras.Max(),
            ["medianEra"] = medianEra,
            ["eraCounts"] = new JsonArray(Enumerable.Range(0, _cat.Eras.Count).Select(e => (JsonNode?)JsonValue.Create(eras.Count(x => x == e))).ToArray()),
            ["worldResearchPoints"] = Math.Round(nations.Sum(n => n.Tech.ResearchPoints), 1),
            ["acquired"] = new JsonObject(Enum.GetValues<TechSource>().Where(x => x != TechSource.Start)
                .Select(x => KeyValuePair.Create(x.ToString().ToLowerInvariant(), (JsonNode?)JsonValue.Create(bySource[(int)x])))),
            ["projects"] = s.Tech.Projects.Count(p => !p.Completed),
        });
    }

    public JsonObject ToJson(Defines d)
    {
        var s = _sim.State;
        int maxGap = d.GetInt("sanity.tech_max_era_gap"), gapYear = d.GetInt("sanity.tech_era_gap_year"), allYear = d.GetInt("sanity.tech_all_eras_year");
        var at = _eras.FirstOrDefault(x => x.Year >= gapYear);
        bool gapReached = at.Year != 0;
        int gap = gapReached ? at.Leader - at.Median : 0;
        bool allReached = _eras.Count > 0 && _eras[^1].Year >= allYear;
        var reached = s.Tech.EraReached;
        bool allEras = reached.All(y => y > 0 && y <= allYear);

        var projects = new JsonArray();
        foreach (var p in s.Tech.Projects)
            projects.Add(new JsonObject
            {
                ["id"] = _cat.Projects[p.Project].Id,
                ["founder"] = s.Nation(p.Founder).Name,
                ["members"] = p.Members.Count,
                ["started"] = GameDate.FromDayNumber(p.StartDay).Year,
                ["completed"] = p.Completed ? GameDate.FromDayNumber(p.CompletedDay).Year : null,
                ["invested"] = Math.Round(p.Invested, 1),
            });
        var checks = new JsonObject
        {
            ["leaderEraGap"] = new JsonObject { ["pass"] = !gapReached || gap <= maxGap, ["checked"] = gapReached, ["year"] = gapYear, ["gap"] = gap },
            ["allErasReached"] = new JsonObject { ["pass"] = !allReached || allEras, ["checked"] = allReached, ["year"] = allYear,
                ["eraReachedYears"] = new JsonArray(reached.Select(y => (JsonNode?)JsonValue.Create(y)).ToArray()) },
        };
        return new JsonObject
        {
            ["series"] = _series,
            ["eraReached"] = new JsonObject(_cat.Eras.Select(e => KeyValuePair.Create(e.Id, (JsonNode?)JsonValue.Create(reached.Length > e.Index ? reached[e.Index] : 0)))),
            ["acquired"] = new JsonObject(Enum.GetValues<TechSource>().Where(x => x != TechSource.Start)
                .Select(x => KeyValuePair.Create(x.ToString().ToLowerInvariant(), (JsonNode?)JsonValue.Create(_sources[(int)x])))),
            ["projects"] = projects,
            ["flags"] = new JsonArray(s.Tech.Flags.Select(f => (JsonNode?)JsonValue.Create(f)).ToArray()),
            ["sanity"] = checks,
        };
    }

    public string Summary()
    {
        var s = _sim.State;
        var last = _series.Count > 0 ? _series[^1]!.AsObject() : new JsonObject();
        var eras = string.Join(" ", _cat.Eras.Select(e => $"{e.Id}={(s.Tech.EraReached.Length > e.Index ? s.Tech.EraReached[e.Index] : 0)}"));
        var proj = string.Join(" ", s.Tech.Projects.Select(p => $"{_cat.Projects[p.Project].Id}:{GameDate.FromDayNumber(p.StartDay).Year}-{(p.Completed ? GameDate.FromDayNumber(p.CompletedDay).Year.ToString() : "…")}({p.Members.Count})"));
        return $"Tech: leader {last["leader"]} {last["leaderTechs"]} techs, median {last["medianTechs"]}, min {last["minTechs"]}, eras leader/median {last["leaderEra"]}/{last["medianEra"]}; " +
               $"first reached {eras}; acquired research={_sources[(int)TechSource.Research]} license={_sources[(int)TechSource.License]} gift={_sources[(int)TechSource.Gift]} project={_sources[(int)TechSource.Project]}; projects {proj}";
    }

    /// <summary>Cross-seed part of the Phase 5 checks.</summary>
    public static (bool Pass, JsonObject Result) CrossSeed(IReadOnlyList<JsonObject> techs)
    {
        bool gap = true, all = true;
        int gapChecked = 0, allChecked = 0;
        foreach (var t in techs)
        {
            var c = t["sanity"]!.AsObject();
            if (c["leaderEraGap"]!["checked"]!.GetValue<bool>()) { gapChecked++; gap &= c["leaderEraGap"]!["pass"]!.GetValue<bool>(); }
            if (c["allErasReached"]!["checked"]!.GetValue<bool>()) { allChecked++; all &= c["allErasReached"]!["pass"]!.GetValue<bool>(); }
        }
        return (gap && all, new JsonObject
        {
            ["leaderEraGap"] = gap,
            ["leaderEraGapSeedsChecked"] = gapChecked,
            ["allErasReached"] = all,
            ["allErasReachedSeedsChecked"] = allChecked,
        });
    }
}
