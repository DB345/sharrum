using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Content;
using Meridian.Sim.Corporations;

namespace Meridian.Headless;

/// <summary>
/// Collects corporate figures during an observer run: how many corporations, their wealth, concessions, captures, nationalizations,
/// cartels, mergers and bankruptcies, and the Phase 12 checks (at least one merger or bankruptcy every 50 years; no corporation
/// captures more than five states at once by 2100, in at most a fifth of seeds).
/// </summary>
internal sealed class CorpReport
{
    private readonly Simulation _sim;
    private readonly JsonArray _series = new();
    private int _maxCapturesBy2100;
    private string _maxCaptor = "";

    public CorpReport(Simulation sim)
    {
        _sim = sim;
        RecordYear();
    }

    public void RecordYear()
    {
        var s = _sim.State;
        var w = s.Corporations;
        var cat = CorporationCatalog.For(_sim.Content);
        if (s.Clock.Date.Year <= 2100)
            foreach (var g in w.Captures.GroupBy(c => c.Corp))
                if (g.Count() > _maxCapturesBy2100) { _maxCapturesBy2100 = g.Count(); _maxCaptor = Corp.Get(s, g.Key)?.Name ?? ""; }
        var inf = w.Corporations.SelectMany(c => c.Presence.Values.Select(x => x.Influence)).OrderBy(x => x).ToList();
        var shares = w.Corporations.SelectMany(c => c.Presence.Values.Select(x => x.Share)).OrderBy(x => x).ToList();
        double Q(List<double> l, double q) => l.Count == 0 ? 0 : Math.Round(l[(int)Math.Min(l.Count - 1, q * l.Count)], 3);
        var top = w.Corporations.OrderByDescending(c => c.Wealth).ThenBy(c => c.Id).FirstOrDefault();
        _series.Add(new JsonObject
        {
            ["date"] = s.Clock.Date.ToString(),
            ["corporations"] = w.Corporations.Count,
            ["bySector"] = new JsonObject(cat.Sectors.Select(x => KeyValuePair.Create(x.Id, (JsonNode?)JsonValue.Create(w.Corporations.Count(c => c.Sector == x.Index))))),
            ["wealthBn"] = Math.Round(w.Corporations.Sum(c => c.Wealth), 1),
            ["largest"] = top is null ? "" : top.Name,
            ["largestWealthBn"] = top is null ? 0 : Math.Round(top.Wealth, 1),
            ["presences"] = w.Corporations.Sum(c => c.Presence.Count),
            ["influenceP50"] = Q(inf, 0.5),
            ["influenceP90"] = Q(inf, 0.9),
            ["influenceMax"] = Q(inf, 1),
            ["shareP50"] = Q(shares, 0.5),
            ["shareP90"] = Q(shares, 0.9),
            ["concessions"] = w.Concessions.Count,
            ["captures"] = w.Captures.Count,
            ["champions"] = w.Champions.Count,
            ["cartels"] = w.Cartels.Count,
            ["regulated"] = w.Corporations.Sum(c => c.Presence.Values.Count(x => x.Regulated)),
            ["mergers"] = w.MergerYears.Count,
            ["bankruptcies"] = w.BankruptcyYears.Count,
            ["founded"] = w.Founded,
            ["nationalizations"] = w.NationalizationsTotal,
            ["capturesTotal"] = w.CapturesTotal,
            ["cartelsFormed"] = w.CartelsFormed,
            ["relocations"] = w.Relocations,
            ["manipulations"] = w.Manipulations,
            ["concessionsAwarded"] = w.ConcessionsAwarded,
        });
    }

    public JsonObject ToJson(Defines d)
    {
        var s = _sim.State;
        var w = s.Corporations;
        int window = (int)d.GetDouble("sanity.corp_churn_years");
        int captureMax = (int)d.GetDouble("sanity.corp_capture_max");
        int start = 1999, end = s.Clock.Date.Year;
        var churn = w.MergerYears.Concat(w.BankruptcyYears).ToList();
        var windows = new JsonArray();
        bool churnOk = true;
        int checkedWindows = 0;
        for (int y = start; y + window <= end; y += window)
        {
            int n = churn.Count(x => x >= y && x < y + window);
            checkedWindows++;
            churnOk &= n > 0;
            windows.Add(new JsonObject { ["from"] = y, ["to"] = y + window, ["events"] = n });
        }
        return new JsonObject
        {
            ["series"] = _series,
            ["defunct"] = new JsonArray(w.Defunct.Select(x => (JsonNode?)new JsonObject { ["name"] = x.Name, ["outcome"] = x.Outcome, ["endDay"] = x.EndDay }).ToArray()),
            ["sanity"] = new JsonObject
            {
                ["churn"] = new JsonObject { ["checked"] = checkedWindows > 0, ["pass"] = churnOk, ["windows"] = windows },
                ["capture"] = new JsonObject { ["checked"] = end >= 2100, ["pass"] = _maxCapturesBy2100 <= captureMax, ["max"] = _maxCapturesBy2100, ["corporation"] = _maxCaptor },
            },
        };
    }

    public string Summary()
    {
        var w = _sim.State.Corporations;
        var last = _series[^1]!.AsObject();
        return $"Corporations: {w.Corporations.Count} alive (largest {last["largest"]} {last["largestWealthBn"]} bn), {w.Founded} founded, {w.MergerYears.Count} mergers, " +
               $"{w.BankruptcyYears.Count} bankruptcies; concessions {w.Concessions.Count} ({w.ConcessionsAwarded} awarded), captures now {w.Captures.Count} " +
               $"(total {w.CapturesTotal}, most by one by 2100 {_maxCapturesBy2100}), nationalizations {w.NationalizationsTotal}, cartels {w.CartelsFormed}, " +
               $"relocations {w.Relocations}, manipulations {w.Manipulations}, regulated {last["regulated"]}, champions {w.Champions.Count}";
    }

    public static (bool Pass, JsonObject Result) CrossSeed(IReadOnlyList<JsonObject> reports, Defines d)
    {
        var r = new JsonObject();
        int churnChecked = reports.Count(e => e["sanity"]!["churn"]!["checked"]!.GetValue<bool>());
        bool churn = reports.All(e => !e["sanity"]!["churn"]!["checked"]!.GetValue<bool>() || e["sanity"]!["churn"]!["pass"]!.GetValue<bool>());
        int capChecked = reports.Count(e => e["sanity"]!["capture"]!["checked"]!.GetValue<bool>());
        int capFail = reports.Count(e => e["sanity"]!["capture"]!["checked"]!.GetValue<bool>() && !e["sanity"]!["capture"]!["pass"]!.GetValue<bool>());
        bool capture = capFail <= d.GetDouble("sanity.corp_capture_seed_share") * capChecked;
        r["churn"] = churn;
        r["churnSeedsChecked"] = churnChecked;
        r["capture"] = capture;
        r["captureSeedsFailing"] = capFail;
        r["captureSeedsChecked"] = capChecked;
        return (churn && capture, r);
    }
}
