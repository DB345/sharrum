using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Content;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;

namespace Meridian.Headless;

/// <summary>
/// Collects land-war figures during an observer run (wars started and ended, battles, provinces ceded, units, war exhaustion)
/// and the Phase 8 checks: wars happen (5–25 per decade), they end (no war longer than 15 years in more than 10% of seeds),
/// and the map does not collapse (the three largest nations hold under half the provinces in 2100). Naval figures
/// (Phase 9): fleets, ships, sea battles, ships sunk, landings, armies caught at sea and blockades; checks that enough
/// nations keep navies and that by 2100 navies have fought, landed armies and blockaded; likewise
/// that nations keep air forces and that by 2100 air wars, losses, bombing and drones with armies have happened.
/// </summary>
internal sealed class WarReport
{
    private readonly Simulation _sim;
    private readonly JsonArray _series = new();
    private readonly int _startYear;
    private readonly double _startTop3;
    private double? _top3In2100;
    private int? _nations2100;
    private JsonObject? _naval2100;
    private JsonObject? _air2100;
    private readonly int _startNations;
    private JsonObject? _aggressor;

    public WarReport(Simulation sim)
    {
        _sim = sim;
        _startYear = sim.State.Clock.Date.Year;
        _startTop3 = Top3Share();
        _startNations = sim.State.Nations.Count(n => n.Exists);
        _nextWar = sim.State.Military.NextWar;
        RecordYear();
    }

    private int _nextWar;
    private List<ConflictState> _conflicts = new();
    private readonly List<Declaration> _declarations = new();

    private sealed record Declaration(int Year, string Route, string Cb, double Opinion, double Ratio, int Repeat);

    /// <summary>
    /// Daily: notes how and why each new war began. "declared" is a plain declaration, "escalated" an AI's choice to turn a border
    /// conflict into war, "losses" an escalation forced by heavy losses. Reads the state only.
    /// </summary>
    public void Observe()
    {
        var s = _sim.State;
        var m = s.Military;
        if (m.NextWar != _nextWar)
        {
            var p = MilitaryParams.For(_sim.Content);
            var forces = MilitaryAiSystem.Forces.Of(_sim);
            var land = DiplomacyActions.LandSet(_sim);
            foreach (var w in m.Wars.Where(w => w.Id >= _nextWar && w.AttackerLeader > 0 && w.DefenderLeader > 0))
            {
                int a = w.AttackerLeader, b = w.DefenderLeader;
                var c = _conflicts.FirstOrDefault(c => c.Involves(a) && c.Involves(b));
                bool losses = c is not null && (c.LossesA > p.ConflictEscalateLossShare * s.Nation(c.A).Military.ManpowerMax
                    || c.LossesB > p.ConflictEscalateLossShare * s.Nation(c.B).Military.ManpowerMax);
                bool overseas = !DiplomacyActions.Touching(land, a, b);
                double theirs = MilitaryAiSystem.SideStrength(_sim, forces, b, false, a, overseas);
                _declarations.Add(new(s.Clock.Date.Year, c is null ? "declared" : losses ? "losses" : "escalated", w.Cb, DiplomacyModel.Opinion(_sim, a, b),
                    Math.Min(99, MilitaryAiSystem.SideStrength(_sim, forces, a, true, b, overseas) / Math.Max(theirs, 0.01)),
                    m.History.Count(h => h.Attacker == a && h.Defender == b || h.Attacker == b && h.Defender == a)));
            }
            _nextWar = m.NextWar;
        }
        if (_conflicts.Count > 0 || m.Conflicts.Count > 0) _conflicts = m.Conflicts.ToList();
    }

    private JsonObject Causes()
    {
        static JsonObject Count(IEnumerable<string> keys) => new(keys.GroupBy(k => k).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => KeyValuePair.Create(g.Key, (JsonNode?)g.Count())));
        static double Median(IEnumerable<double> xs) { var l = xs.OrderBy(x => x).ToList(); return Math.Round(l[l.Count / 2], 2); }
        return new JsonObject(_declarations.GroupBy(d => d.Year / 10 * 10).OrderBy(g => g.Key).Select(g => KeyValuePair.Create(g.Key.ToString(), (JsonNode?)new JsonObject
        {
            ["wars"] = g.Count(), ["route"] = Count(g.Select(d => d.Route)), ["cause"] = Count(g.Select(d => d.Cb)),
            ["medianOpinion"] = Median(g.Select(d => d.Opinion)), ["medianStrengthRatio"] = Median(g.Select(d => d.Ratio)),
            ["foughtBefore"] = g.Count(d => d.Repeat > 0),
        })));
    }

    private double Top3Share()
    {
        var s = _sim.State;
        var counts = s.Provinces.Where(p => p.Owner != 0).GroupBy(p => p.Owner).Select(g => g.Count()).OrderByDescending(x => x).Take(3).Sum();
        return (double)counts / Math.Max(1, s.Provinces.Count);
    }

    public void RecordYear()
    {
        var s = _sim.State;
        var w = s.Military;
        if (s.Clock.Date.Year == 2100 && _top3In2100 is null)
        {
            _top3In2100 = Top3Share();
            _nations2100 = s.Nations.Count(n => n.Exists);
            _naval2100 = new JsonObject { ["sunk"] = w.ShipsSunk, ["landings"] = w.Landings, ["blockadeMonths"] = w.BlockadeMonths };
            _air2100 = new JsonObject { ["airWarDays"] = w.AirWarDays, ["aircraftLost"] = Math.Round(w.AircraftLost, 1), ["bombingMonths"] = w.BombingMonths, ["droneDays"] = w.DroneDays };
        }
        var alive = s.Nations.Where(n => n.Exists).ToList();
        _series.Add(new JsonObject
        {
            ["date"] = s.Clock.Date.ToString(),
            ["warsActive"] = w.Wars.Count,
            ["warsStarted"] = w.WarYears.Count,
            ["warsEnded"] = w.History.Count,
            ["battles"] = w.BattlesFought,
            ["provincesCeded"] = w.ProvincesCeded,
            ["units"] = w.Armies.Sum(a => a.Units.Count),
            ["armies"] = w.Armies.Count,
            ["occupied"] = s.Provinces.Count(p => p.Controller != p.Owner),
            ["avgExhaustion"] = Math.Round(alive.Average(n => n.Military.WarExhaustion), 2),
            ["top3ProvinceShare"] = Math.Round(Top3Share(), 3),
            ["fleets"] = w.Fleets.Count,
            ["ships"] = w.Fleets.Sum(f => f.Ships.Count),
            ["navies"] = w.Fleets.Where(f => f.Ships.Count > 0).Select(f => f.Owner).Distinct().Count(),
            ["navalBattleDays"] = w.NavalBattleDays,
            ["shipsSunk"] = w.ShipsSunk,
            ["landings"] = w.Landings,
            ["intercepted"] = w.Intercepted,
            ["blockadeMonths"] = w.BlockadeMonths,
            ["blockadedProvinces"] = w.Blockaded.Count,
            ["chokepointsHeld"] = w.ChokepointBlocks.Select(b => b.Chokepoint).Distinct().Count(),
            ["airWings"] = w.AirWings.Count,
            ["squadrons"] = w.AirWings.Sum(x => x.Size),
            ["airForces"] = w.AirWings.Where(x => x.Size > 0).Select(x => x.Owner).Distinct().Count(),
            ["droneSquadrons"] = w.AirWings.Where(x => MilitaryCatalog.For(_sim.Content).Air[x.Type].Role == "drone").Sum(x => x.Size),
            ["airContests"] = w.AirContests.Count,
            ["airWarDays"] = w.AirWarDays,
            ["aircraftLost"] = Math.Round(w.AircraftLost, 1),
            ["dronesLost"] = Math.Round(w.DronesLost, 1),
            ["bombingMonths"] = w.BombingMonths,
            ["bombedProvinces"] = s.Provinces.Count(p => p.BombDamage > 0),
            ["droneDays"] = w.DroneDays,
            ["conflicts"] = w.Conflicts.Count,
            ["militaryRivalries"] = alive.Sum(n => DiplomacyModel.MilitaryRivalsOf(s, n).Count()),
            ["nonAggressionPacts"] = s.Diplomacy.Treaties.Count(t => t.Kind == "non_aggression"),
            ["tension"] = Math.Round(MilitaryAiSystem.Tension(s, MilitaryParams.For(_sim.Content)), 3),
            ["conflictsStarted"] = w.ConflictYears.Count,
            ["conflictsEscalated"] = w.ConflictHistory.Count(h => h.Outcome == "escalated"),
            ["ceasefires"] = w.ConflictHistory.Count(h => h.Outcome == "ceasefire"),
            ["sanctions"] = w.Sanctions.Count,
            ["sanctionsImposed"] = w.SanctionsImposed,
            ["sanctionedNations"] = w.Sanctions.Select(x => x.Target).Distinct().Count(),
            ["coalitions"] = w.Coalitions.Count,
            ["coalitionsFormed"] = w.CoalitionsFormed,
            ["unrecognizedProvinces"] = w.Annexations.Count,
            ["provincesRecognized"] = w.ProvincesRecognized,
            ["insurgentProvinces"] = s.Provinces.Count(p => p.Insurgent),
            ["insurgencyMonths"] = w.InsurgencyMonths,
        });
    }

    private List<(int Decade, int Wars)> Decades()
    {
        int last = _sim.State.Clock.Date.Year;
        var list = new List<(int, int)>();
        for (int d = (_startYear / 10 + 1) * 10; d + 10 <= last; d += 10)
            list.Add((d, _sim.State.Military.WarYears.Count(y => y >= d && y < d + 10)));
        return list;
    }

    /// <summary>Longest war in years, counting wars still going on at the end.</summary>
    private double LongestWar()
    {
        var s = _sim.State;
        int today = s.Clock.Date.DayNumber;
        double ended = s.Military.History.Count > 0 ? s.Military.History.Max(h => (h.EndDay - h.StartDay) / 365.25) : 0;
        double open = s.Military.Wars.Count > 0 ? s.Military.Wars.Max(x => (today - x.StartDay) / 365.25) : 0;
        return Math.Max(ended, open);
    }

    public JsonObject ToJson(Defines d)
    {
        var w = _sim.State.Military;
        var range = d.GetDoubleList("sanity.war_per_decade");
        double longYears = d.GetDouble("sanity.war_long_years");
        double top3Max = d.GetDouble("sanity.war_top3_province_share");
        var decades = Decades();
        double longest = LongestWar();
        var outcomes = w.History.GroupBy(h => h.Outcome).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count());
        return new JsonObject
        {
            ["series"] = _series,
            ["wars"] = new JsonArray(w.History.TakeLast(80).Select(h => (JsonNode?)new JsonObject
            {
                ["name"] = h.Name, ["cb"] = h.Cb, ["start"] = Meridian.Sim.Core.GameDate.FromDayNumber(h.StartDay).ToString(),
                ["years"] = Math.Round((h.EndDay - h.StartDay) / 365.25, 1), ["outcome"] = h.Outcome, ["terms"] = h.Terms,
            }).ToArray()),
            ["warsByDecade"] = new JsonObject(decades.Select(x => KeyValuePair.Create(x.Decade.ToString(), (JsonNode?)x.Wars))),
            ["causes"] = Causes(),
            ["outcomes"] = new JsonObject(outcomes.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
            ["topNavies"] = new JsonArray(w.Fleets.GroupBy(f => f.Owner).Select(g => (Owner: g.Key, Ships: g.Sum(f => f.Ships.Count)))
                .OrderByDescending(x => x.Ships).ThenBy(x => x.Owner).Take(10)
                .Select(x => (JsonNode?)new JsonObject { ["nation"] = _sim.State.Nation(x.Owner).Name, ["ships"] = x.Ships }).ToArray()),
            ["topAirForces"] = new JsonArray(w.AirWings.GroupBy(x => x.Owner).Select(g => (Owner: g.Key, Squadrons: g.Sum(x => x.Size)))
                .OrderByDescending(x => x.Squadrons).ThenBy(x => x.Owner).Take(10)
                .Select(x => (JsonNode?)new JsonObject { ["nation"] = _sim.State.Nation(x.Owner).Name, ["squadrons"] = x.Squadrons }).ToArray()),
            ["events"] = new JsonArray(w.Events.TakeLast(60).Select(e => (JsonNode?)new JsonObject { ["day"] = e.Day, ["kind"] = e.Kind, ["text"] = e.Text }).ToArray()),
            ["sanity"] = new JsonObject
            {
                ["warsHappen"] = new JsonObject { ["checked"] = decades.Count > 0,
                    ["pass"] = decades.All(x => x.Wars >= range[0] && x.Wars <= range[1]),
                    ["min"] = decades.Count > 0 ? decades.Min(x => x.Wars) : 0, ["max"] = decades.Count > 0 ? decades.Max(x => x.Wars) : 0 },
                ["longWar"] = new JsonObject { ["checked"] = true, ["long"] = longest > longYears, ["longestYears"] = Math.Round(longest, 1) },
                ["mapHolds"] = new JsonObject { ["checked"] = _top3In2100 is not null, ["pass"] = _top3In2100 is null || _top3In2100 <= top3Max,
                    ["top3Share2100"] = Math.Round(_top3In2100 ?? -1, 3), ["top3ShareStart"] = Math.Round(_startTop3, 3),
                    ["nations2100"] = _nations2100 ?? -1, ["nationsStart"] = _startNations },
                ["naviesExist"] = new JsonObject { ["checked"] = true, ["pass"] = (int)_series[^1]!["navies"]! >= d.GetInt("sanity.naval_min_navies"),
                    ["navies"] = (int)_series[^1]!["navies"]! },
                ["navalWar"] = new JsonObject { ["checked"] = _naval2100 is not null,
                    ["pass"] = _naval2100 is null || ((int)_naval2100["sunk"]! > 0 && (int)_naval2100["landings"]! > 0 && (int)_naval2100["blockadeMonths"]! > 0),
                    ["by2100"] = _naval2100?.DeepClone() },
                ["airForcesExist"] = new JsonObject { ["checked"] = true, ["pass"] = (int)_series[^1]!["airForces"]! >= d.GetInt("sanity.air_min_forces"),
                    ["airForces"] = (int)_series[^1]!["airForces"]! },
                ["airWar"] = new JsonObject { ["checked"] = _air2100 is not null,
                    ["pass"] = _air2100 is null || ((int)_air2100["airWarDays"]! > 0 && (double)_air2100["aircraftLost"]! > 0 && (int)_air2100["bombingMonths"]! > 0 && (int)_air2100["droneDays"]! > 0),
                    ["by2100"] = _air2100?.DeepClone() },
                ["conflicts"] = ConflictSanity(d),
                ["aggressor"] = _aggressor?.DeepClone() ?? new JsonObject { ["checked"] = false, ["pass"] = true },
            },
        };
    }

    /// <summary>
    /// The scripted aggressor (Phase 11): in a fresh game with this seed, a great power conquers three neighbours; within the window
    /// it must come under sanctions and face a coalition.
    /// </summary>
    public void AggressorScenario(ContentDatabase content, ulong seed)
    {
        var sim = Simulation.NewGame(content, seed);
        var s = sim.State;
        int g = Scenarios.Aggressor(sim);
        int days = 0, limit = (int)(content.Defines.GetInt("sanity.aggressor_years") * 365.25);
        int? sanctionedDay = null, coalitionDay = null;
        while (days < limit && (sanctionedDay is null || coalitionDay is null))
        {
            sim.Step();
            days++;
            if (sanctionedDay is null && Brakes.UnderSanctions(s, g)) sanctionedDay = days;
            if (coalitionDay is null && Brakes.Against(s, g) is not null) coalitionDay = days;
        }
        _aggressor = new JsonObject
        {
            ["checked"] = true, ["pass"] = sanctionedDay is not null && coalitionDay is not null, ["aggressor"] = s.Nation(g).Name,
            ["sanctionedAfterDays"] = sanctionedDay ?? -1, ["coalitionAfterDays"] = coalitionDay ?? -1,
            ["sanctions"] = s.Military.Sanctions.Count(x => x.Target == g), ["coalitionMembers"] = Brakes.Against(s, g)?.Members.Count ?? 0,
        };
    }

    /// <summary>Conflicts must be more common than formal wars, and only some may escalate.</summary>
    private JsonObject ConflictSanity(Defines d)
    {
        var w = _sim.State.Military;
        var range = d.GetDoubleList("sanity.conflict_escalated_share");
        int ended = w.ConflictHistory.Count(h => h.Outcome != "ended");
        double share = ended > 0 ? (double)w.ConflictHistory.Count(h => h.Outcome == "escalated") / ended : 0;
        return new JsonObject
        {
            ["checked"] = true, ["pass"] = w.ConflictYears.Count > w.WarYears.Count && ended > 0 && share >= range[0] && share <= range[1],
            ["conflicts"] = w.ConflictYears.Count, ["wars"] = w.WarYears.Count, ["escalatedShare"] = Math.Round(share, 3),
        };
    }

    public string Summary()
    {
        var w = _sim.State.Military;
        var last = _series[^1]!.AsObject();
        return $"War: {w.WarYears.Count} wars started, {w.History.Count} ended ({string.Join(", ", w.History.GroupBy(h => h.Outcome).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}); " +
               $"by decade {string.Join(" ", Decades().Select(x => $"{x.Decade}s:{x.Wars}"))}; battles {w.BattlesFought}; provinces ceded {w.ProvincesCeded}; " +
               $"longest {LongestWar():F1} years; units now {last["units"]} in {last["armies"]} armies; top-3 province share {last["top3ProvinceShare"]} (start {_startTop3:F3})\n" +
               $"Navy: {last["ships"]} ships in {last["fleets"]} fleets ({last["navies"]} navies); sea battle days {w.NavalBattleDays}, ships sunk {w.ShipsSunk}; " +
               $"landings {w.Landings}, caught at sea {w.Intercepted}; months with a blockade {w.BlockadeMonths}, blockaded ports now {w.Blockaded.Count}, chokepoints held {last["chokepointsHeld"]}\n" +
               $"Air: {last["squadrons"]} squadrons ({last["droneSquadrons"]} drone) in {last["airWings"]} wings ({last["airForces"]} air forces); air war region-days {w.AirWarDays}, " +
               $"aircraft lost {w.AircraftLost:0.#}, drones lost {w.DronesLost:0.#}; months with bombing {w.BombingMonths}, bombed provinces now {last["bombedProvinces"]}; drone-days with armies {w.DroneDays}\n" +
               $"Conflicts: {w.ConflictYears.Count} started ({string.Join(", ", w.ConflictHistory.GroupBy(h => h.Outcome).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}), {w.Conflicts.Count} active now\n" +
               $"Brakes: sanctions imposed {w.SanctionsImposed} ({w.Sanctions.Count} in force on {last["sanctionedNations"]} nations); coalitions formed {w.CoalitionsFormed} ({w.Coalitions.Count} now); " +
               $"provinces recognized {w.ProvincesRecognized}, unrecognized now {w.Annexations.Count}; insurgent provinces now {last["insurgentProvinces"]}, insurgency months {w.InsurgencyMonths}" +
               (_aggressor is null ? "" : $"; aggressor scenario ({_aggressor["aggressor"]}): sanctioned after {_aggressor["sanctionedAfterDays"]} days, coalition after {_aggressor["coalitionAfterDays"]} days");
    }

    public static (bool Pass, JsonObject Result) CrossSeed(IReadOnlyList<JsonObject> reports, Defines d)
    {
        var r = new JsonObject();
        bool pass = true;
        foreach (var key in new[] { "warsHappen", "mapHolds", "naviesExist", "navalWar", "airForcesExist", "airWar", "conflicts" })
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
        int aggChecked = reports.Count(e => e["sanity"]!["aggressor"]?["checked"]?.GetValue<bool>() == true);
        int aggPass = reports.Count(e => e["sanity"]!["aggressor"]?["checked"]?.GetValue<bool>() == true && e["sanity"]!["aggressor"]!["pass"]!.GetValue<bool>());
        bool agg = aggChecked == 0 || aggPass >= d.GetDouble("sanity.aggressor_seed_share") * aggChecked;
        r["aggressor"] = agg;
        r["aggressorSeedsPassed"] = aggPass;
        r["aggressorSeedsChecked"] = aggChecked;
        pass &= agg;
        int longSeeds = reports.Count(e => e["sanity"]!["longWar"]!["long"]!.GetValue<bool>());
        bool warsEnd = longSeeds <= d.GetDouble("sanity.war_long_seed_share") * reports.Count;
        r["warsEnd"] = warsEnd;
        r["seedsWithLongWar"] = longSeeds;
        pass &= warsEnd;
        return (pass, r);
    }
}
