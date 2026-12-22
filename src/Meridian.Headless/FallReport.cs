using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Cabinet;
using Meridian.Sim.Economy;
using Meridian.Sim.Finance;
using Meridian.Sim.Military;
using Meridian.Sim.World;

namespace Meridian.Headless;

/// <summary>
/// Traces sovereign defaults and changes of government together, by 25-year period: the 24 months before each default,
/// what was going wrong when each government fell, which nations repeat, and what holds world stability up or down.
/// Reads the state only.
/// </summary>
internal sealed class FallReport
{
    private const int Window = 24;
    private static readonly string[] Measures = { "debtRatio", "interestShare", "balance", "taxRate", "revenue", "social", "socialAdequacy", "military", "development", "stability", "legitimacy", "approval", "growth", "rating", "pastDefaultMark", "unstableMark", "taxAboveNormal", "taxPromise", "socialNeed", "interest", "administration", "research", "projects", "subsidy", "power", "industry", "corruption", "otherSpending", "due12", "treasury", "exhaustion", "atWar" };

    private sealed class Period
    {
        public int Defaults, DefaultsAtWar, DefaultsWithin10Years, OverDebtLimit, OverInterestLimit, MarketsClosed, AfterRestructuring, ClosedByMark, Changes, InDefault, Within3YearsOfDefault, AtWar, Within3YearsOfWar, Within5YearsOfChange, Samples;
        public readonly double[][] Before = Enumerable.Range(0, 3).Select(_ => new double[Measures.Length]).ToArray();
        public readonly SortedDictionary<string, int> Kinds = new(StringComparer.Ordinal);
        public readonly SortedDictionary<string, double> World = new(StringComparer.Ordinal), AtFall = new(StringComparer.Ordinal);
    }

    private readonly Simulation _sim;
    private readonly EconomyParams _p;
    private readonly SortedDictionary<int, Period> _periods = new();
    private readonly Dictionary<int, Queue<double[]>> _past = new();
    private readonly Dictionary<int, Dictionary<string, double>> _lines = new();
    private readonly Dictionary<int, int> _defaults = new(), _lastDefault = new(), _lastWar = new(), _lastChange = new();
    private readonly SortedDictionary<int, int> _changes = new();
    private int _seen, _month;

    public FallReport(Simulation sim)
    {
        _sim = sim;
        _p = EconomyParams.For(sim.Content);
        _seen = sim.State.Politics.ChangeYears.Count;
        foreach (var n in sim.State.Nations) _defaults[n.Id] = n.Economy.Defaults;
    }

    private Period Now()
    {
        int key = _sim.State.Clock.Date.Year / 25 * 25;
        return _periods.TryGetValue(key, out var x) ? x : _periods[key] = new Period();
    }

    private double[] Measure(NationState n)
    {
        var e = n.Economy;
        double gdp = Math.Max(1e-9, e.Gdp);
        double Share(double monthly) => monthly * 12 / gdp;
        return new[]
        {
            e.DebtRatio, e.Interest / Math.Max(1e-9, e.Revenue), e.Balance * 12 / gdp, e.TaxRate, e.Revenue * 12 / gdp, e.Social, e.SocialRequired > 0 ? e.Social / e.SocialRequired : 1,
            e.Military, e.Development, e.Stability, n.Politics.Legitimacy, n.Politics.Approval, e.Growth,
            e.Rating, e.DefaultNotchMonthsLeft > 0 ? 1 : 0, e.Stability < _p.UnstableBelow ? 1 : 0, e.TaxRate - _p.TaxNormal.At(e.Modernization), n.Politics.Bias.TaxOffset, e.SocialRequired,
            Share(e.Interest), Share(e.SpendAdministration), Share(e.SpendResearch), Share(e.SpendProjects), Share(e.SpendSubsidy), Share(e.SpendPower), Share(e.SpendIndustry), Share(e.SpendCorruption),
            Share(e.ProgramSpending + e.SpendStrategic + e.SpendRelief + e.SpendClimate + e.Workforce.Spending + e.SpendMobilization),
            FinanceSystem.Get(_sim, n.Id) is { } f ? FinanceModel.DueWithin(f, CabinetSystem.Month(_sim.State), 12) / gdp : 0, e.Treasury / gdp,
            n.Military.WarExhaustion, MilitaryModel.AtWar(_sim.State, n.Id) ? 1 : 0,
        };
    }

    private static void Add(SortedDictionary<string, double> to, IEnumerable<KeyValuePair<string, double>> lines)
    {
        foreach (var (k, v) in lines) to[k] = to.GetValueOrDefault(k) + v;
    }

    /// <summary>Daily for changes of government, which happen on any pulse; monthly for the rest.</summary>
    public void Observe(bool monthly)
    {
        var s = _sim.State;
        var politics = s.Politics;
        if (politics.ChangeYears.Count != _seen)
        {
            int fresh = politics.ChangeYears.Count - _seen, today = s.Clock.Date.DayNumber;
            _seen = politics.ChangeYears.Count;
            var kinds = new HashSet<string> { "coup", "backslide", "revolution", "collapse", "settled", "defeat", "regime_change", "reform" };
            foreach (var ev in politics.Events.AsEnumerable().Reverse().Where(x => kinds.Contains(x.Kind)).Take(fresh).Reverse())
            {
                var n = s.Nation(ev.Nation);
                var p = Now();
                p.Changes++;
                p.Kinds[ev.Kind] = p.Kinds.GetValueOrDefault(ev.Kind) + 1;
                _changes[ev.Nation] = _changes.GetValueOrDefault(ev.Nation) + 1;
                if (n.Economy.DefaultMonthsLeft > 0) p.InDefault++;
                if (_lastDefault.TryGetValue(ev.Nation, out int d) && _month - d <= 36) p.Within3YearsOfDefault++;
                if (MilitaryModel.AtWar(s, ev.Nation)) p.AtWar++;
                if (_lastWar.TryGetValue(ev.Nation, out int w) && _month - w <= 36) p.Within3YearsOfWar++;
                if (_lastChange.TryGetValue(ev.Nation, out int c) && _month - c <= 60) p.Within5YearsOfChange++;
                _lastChange[ev.Nation] = _month;
                if (_lines.TryGetValue(ev.Nation, out var lines)) Add(p.AtFall, lines);
            }
        }
        if (!monthly) return;
        _month++;
        bool yearly = s.Clock.Date.Month == 1;
        foreach (var n in s.Nations)
        {
            if (!n.Exists || n.Economy.Gdp <= 0) continue;
            var now = Measure(n);
            if (MilitaryModel.AtWar(s, n.Id)) _lastWar[n.Id] = _month;
            if (!_past.TryGetValue(n.Id, out var past)) _past[n.Id] = past = new Queue<double[]>();
            if (n.Economy.Defaults > _defaults.GetValueOrDefault(n.Id))
            {
                var p = Now();
                p.Defaults++;
                if (now[^1] > 0) p.DefaultsAtWar++;
                if (_lastDefault.TryGetValue(n.Id, out int last) && _month - last <= 120) p.DefaultsWithin10Years++;
                _lastDefault[n.Id] = _month;
                var before = past.ToArray();
                if (before.Length == Window)
                {
                    p.Samples++;
                    if (before[^1][0] > _p.DefaultDebtRatio * 0.97) p.OverDebtLimit++;
                    int rating = (int)before[^1][Array.IndexOf(Measures, "rating")], closed = FinanceCatalog.For(_sim.Content).Rules.RolloverClosedRating;
                    bool mark = before[^1][Array.IndexOf(Measures, "pastDefaultMark")] > 0;
                    if (rating >= closed) p.MarketsClosed++;
                    if (rating >= closed && mark && rating - _p.DefaultNotches < closed) p.ClosedByMark++;
                    if (FinanceSystem.Get(_sim, n.Id) is { } fin && CabinetSystem.Month(s) - fin.LastRestructure <= 48) p.AfterRestructuring++;
                    if (before[^1][1] > _p.DefaultInterestShare * 0.9) p.OverInterestLimit++;
                    for (int i = 0; i < 3; i++)
                        for (int k = 0; k < Measures.Length; k++) p.Before[i][k] += before[i == 2 ? Window - 1 : i * Window / 2][k];
                }
            }
            _defaults[n.Id] = n.Economy.Defaults;
            past.Enqueue(now);
            if (past.Count > Window) past.Dequeue();
            var target = EconomyModel.StabilityTarget(_p, n).ToDictionary(l => l.Label, l => l.Value);
            _lines[n.Id] = target;
            if (yearly)
            {
                var p = Now();
                Add(p.World, target);
                p.World["nations"] = p.World.GetValueOrDefault("nations") + 1;
            }
        }
    }

    private static JsonObject Mean(SortedDictionary<string, double> sums, double count) =>
        new(sums.Where(x => x.Key != "nations").Select(x => KeyValuePair.Create(x.Key, (JsonNode?)Math.Round(x.Value / Math.Max(1, count), 3))));

    private JsonArray Top(IEnumerable<KeyValuePair<int, int>> counts) =>
        new(counts.Where(x => x.Value > 0).OrderByDescending(x => x.Value).ThenBy(x => x.Key).Take(10)
            .Select(x => (JsonNode?)new JsonObject { ["nation"] = _sim.State.Nation(x.Key).Name, ["count"] = x.Value }).ToArray());

    public JsonObject ToJson() => new()
    {
        ["periods"] = new JsonObject(_periods.Select(x => KeyValuePair.Create(x.Key.ToString(), (JsonNode?)new JsonObject
        {
            ["defaults"] = x.Value.Defaults, ["defaultsAtWar"] = x.Value.DefaultsAtWar, ["defaultsWithin10YearsOfLast"] = x.Value.DefaultsWithin10Years,
            ["overDebtLimit"] = x.Value.OverDebtLimit, ["overInterestLimit"] = x.Value.OverInterestLimit,
            ["marketsClosed"] = x.Value.MarketsClosed, ["closedOnlyByPastMark"] = x.Value.ClosedByMark, ["within4YearsOfRestructuring"] = x.Value.AfterRestructuring,
            ["beforeDefault"] = new JsonObject(Measures.Select((m, k) => KeyValuePair.Create(m, (JsonNode?)new JsonArray(
                x.Value.Before.Select(b => (JsonNode?)Math.Round(b[k] / Math.Max(1, x.Value.Samples), 4)).ToArray())))),
            ["changes"] = x.Value.Changes, ["kinds"] = new JsonObject(x.Value.Kinds.Select(k => KeyValuePair.Create(k.Key, (JsonNode?)k.Value))),
            ["changesInDefault"] = x.Value.InDefault, ["changesWithin3YearsOfDefault"] = x.Value.Within3YearsOfDefault, ["changesAtWar"] = x.Value.AtWar,
            ["changesWithin3YearsOfWar"] = x.Value.Within3YearsOfWar, ["changesWithin5YearsOfLast"] = x.Value.Within5YearsOfChange,
            ["worldStability"] = Mean(x.Value.World, x.Value.World.GetValueOrDefault("nations")), ["stabilityAtFall"] = Mean(x.Value.AtFall, x.Value.Changes),
        }))),
        ["mostDefaults"] = Top(_defaults), ["mostChanges"] = Top(_changes),
    };
}
