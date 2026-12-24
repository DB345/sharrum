using System.Globalization;
using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Content;
using Meridian.Sim.Economy;

namespace Meridian.Headless;

/// <summary>
/// Collects economy figures during an observer run: a yearly world series, each nation's start and end, and the
/// per-run sanity checks of ROADMAP Phase 3. Cross-seed checks are done by <see cref="Sanity"/>.
/// </summary>
internal sealed class EconomyReport
{
    private readonly Simulation _sim;
    private readonly EconomyParams _p;
    private readonly JsonArray _series = new();
    private readonly List<double> _startPop = new(), _startGdp = new();
    private readonly List<int> _startTier = new();
    private readonly double[] _provinceStartPop;
    private readonly List<List<int>> _defaultYears = new();

    public EconomyReport(Simulation sim)
    {
        _sim = sim;
        _p = EconomyParams.For(sim.Content);
        _provinceStartPop = sim.State.Provinces.Select(pr => pr.Population).ToArray();
        RecordYear();
    }

    /// <summary>Call on each yearly pulse.</summary>
    public void RecordYear()
    {
        // Nations born during the run count from the first year they are seen.
        while (_startPop.Count <= _sim.State.Nations.Count)
        {
            int id = _startPop.Count;
            var e = id == 0 ? null : _sim.State.Nation(id).Economy;
            _startPop.Add(e?.Population ?? 0);
            _startGdp.Add(e?.Gdp ?? 0);
            _startTier.Add(e?.Tier ?? 0);
            _defaultYears.Add(new List<int>());
        }
        var nations = _sim.State.Nations.Where(x => x.Exists).ToList();
        var tiers = new int[_p.TierNames.Length];
        foreach (var x in nations)
        {
            tiers[x.Economy.Tier]++;
            if (x.Economy.DefaultMonthsLeft > 0) _defaultYears[x.Id].Add(_sim.State.Clock.Date.Year);
        }
        double gdp = nations.Sum(x => x.Economy.Gdp);
        _series.Add(new JsonObject
        {
            ["date"] = _sim.State.Clock.Date.ToString(),
            ["population"] = Math.Round(nations.Sum(x => x.Economy.Population)),
            ["gdp"] = Math.Round(gdp, 1),
            ["debtToGdp"] = Math.Round(gdp > 0 ? nations.Sum(x => x.Economy.Debt) / gdp : 0, 4),
            ["inDefault"] = nations.Count(x => x.Economy.DefaultMonthsLeft > 0),
            ["meanStability"] = Math.Round(nations.Average(x => x.Economy.Stability), 3),
            ["meanTier"] = Math.Round(nations.Average(x => (double)x.Economy.Tier), 3),
            ["tiers"] = new JsonArray(tiers.Select(t => (JsonNode?)t).ToArray()),
            ["paths"] = Paths(nations),
            ["declining"] = nations.Count(x => x.Economy.Declining),
            ["strained"] = nations.Count(x => x.Economy.Strain >= 40),
        });
    }

    /// <summary>How many nations follow each Automated path, their share of world output, and how many have chosen none.</summary>
    private JsonObject Paths(List<Meridian.Sim.World.NationState> nations)
    {
        double world = nations.Sum(x => x.Economy.Gdp);
        var taken = nations.Where(x => Meridian.Sim.Ideas.AutomatedPaths.Reached(x.Economy)).ToList();
        var o = new JsonObject();
        foreach (var id in Meridian.Sim.Ideas.AutomatedPathCatalog.For(_sim.Content).Paths.Select(p => p.Id).Append(""))
        {
            var of = taken.Where(x => x.Ideas.Path == id).ToList();
            o[id.Length == 0 ? "none" : id] = new JsonArray(of.Count, Math.Round(world > 0 ? of.Sum(x => x.Economy.Gdp) / world : 0, 3));
        }
        return o;
    }

    /// <summary>Per ambition: times achieved, times missed, nations pursuing it at the end and how far the misses got.</summary>
    private JsonObject AmbitionTally()
    {
        var o = new JsonObject();
        foreach (var def in Meridian.Sim.Ideas.AmbitionCatalog.For(_sim.Content).All)
        {
            var past = _sim.State.Nations.SelectMany(n => n.Ambitions.Past).Where(p => p.Id == def.Id).ToList();
            int won = past.Count(p => p.Reward > 0);
            o[def.Id] = new JsonArray(won, past.Count - won, _sim.State.Nations.Count(n => n.Exists && n.Ambitions.Current == def.Id),
                Math.Round(past.Where(p => p.Reward == 0).Select(p => p.Progress).DefaultIfEmpty().Average(), 2));
        }
        return o;
    }

    public JsonObject ToJson(Defines d)
    {
        double tiny = d.GetDouble("sanity.tiny_population");
        double maxGrowth = d.GetDouble("sanity.max_population_growth");
        int window = d.GetInt("sanity.bankrupt_window_years");
        double bankruptShare = d.GetDouble("sanity.bankrupt_years_share");
        int endYear = _sim.State.Clock.Date.Year;

        var nations = new JsonArray();
        var popFails = new JsonArray();
        var bankrupt = new JsonArray();
        // Growth is measured against the 1999 population of the land each nation holds now, so conquest is not counted as growth.
        var heldStartPop = new double[_sim.State.Nations.Count + 1];
        foreach (var pr in _sim.State.Provinces)
            if (pr.Owner > 0 && pr.Owner < heldStartPop.Length) heldStartPop[pr.Owner] += _provinceStartPop[pr.Id - 1];
        foreach (var x in _sim.State.Nations)
        {
            var e = x.Economy;
            double ratio = heldStartPop[x.Id] > 0 ? e.Population / heldStartPop[x.Id] : 0;
            int recentDefaults = _defaultYears[x.Id].Count(y => y > endYear - window);
            bool isBankrupt = recentDefaults >= Math.Ceiling(window * bankruptShare);
            if (e.Population < 0 || (ratio > maxGrowth && heldStartPop[x.Id] >= tiny)) popFails.Add(JsonValue.Create(x.Id));
            if (isBankrupt) bankrupt.Add(JsonValue.Create(x.Id));
            nations.Add(new JsonObject
            {
                ["id"] = x.Id,
                ["path"] = x.Ideas.Path,
                ["strain"] = new JsonArray(Meridian.Sim.Economy.Decline.Pressures(Meridian.Sim.Economy.DeclineParams.For(_sim.Content), e, Meridian.Sim.Economy.Decline.WorldAge(_sim.State))
                    .Select(l => Math.Round(l.Value, 1)).Prepend(Math.Round(e.Strain, 1)).Append(Math.Round(Meridian.Sim.Economy.Decline.LostIndustry(Meridian.Sim.Economy.DeclineParams.For(_sim.Content), e), 3)).Select(v => (JsonNode?)v).ToArray()),
                ["declining"] = e.Declining,
                ["name"] = x.Name,
                ["population"] = new JsonArray(Math.Round(_startPop[x.Id]), Math.Round(e.Population)),
                ["gdp"] = new JsonArray(Math.Round(_startGdp[x.Id], 3), Math.Round(e.Gdp, 3)),
                ["gdpPerCapita"] = Math.Round(e.GdpPerCapita),
                ["tier"] = new JsonArray(_startTier[x.Id], e.Tier),
                ["development"] = Math.Round(e.AverageDevelopment, 2),
                ["taxRate"] = Math.Round(e.TaxRate, 4),
                ["debtToGdp"] = Math.Round(e.DebtRatio, 3),
                ["rating"] = _p.RatingNames[e.Rating],
                ["stability"] = Math.Round(e.Stability, 2),
                ["defaults"] = e.Defaults,
                ["monthsInDefault"] = e.MonthsInDefault,
                ["bankrupt"] = isBankrupt,
            });
        }
        var first = _series[0]!.AsObject();
        var last = _series[^1]!.AsObject();
        double tierStart = first["meanTier"]!.GetValue<double>(), tierEnd = last["meanTier"]!.GetValue<double>();
        var checks = new JsonObject
        {
            ["populationPlausible"] = new JsonObject { ["pass"] = popFails.Count == 0, ["failing"] = popFails },
            ["tiersShiftUp"] = new JsonObject { ["pass"] = tierEnd > tierStart, ["meanTierStart"] = tierStart, ["meanTierEnd"] = tierEnd },
            ["bankruptNations"] = bankrupt,
        };
        return new JsonObject { ["series"] = _series, ["nations"] = nations, ["ambitions"] = AmbitionTally(), ["sanity"] = checks };
    }

    public string Summary()
    {
        var first = _series[0]!.AsObject();
        var last = _series[^1]!.AsObject();
        double p0 = first["population"]!.GetValue<double>(), p1 = last["population"]!.GetValue<double>();
        double g0 = first["gdp"]!.GetValue<double>(), g1 = last["gdp"]!.GetValue<double>();
        return string.Create(CultureInfo.InvariantCulture,
            $"Economy: population {p0 / 1e9:F2} -> {p1 / 1e9:F2} bn, GDP {g0 / 1e3:F1} -> {g1 / 1e3:F1} tn, " +
            $"mean tier {first["meanTier"]} -> {last["meanTier"]}, in default now {last["inDefault"]}, debt/GDP {last["debtToGdp"]}");
    }
}

/// <summary>Cross-seed sanity checks over observer reports (ROADMAP Phase 3).</summary>
internal static class Sanity
{
    public static int Run(IReadOnlyList<string> reports, string outPath, Defines d)
    {
        double maxSeedShare = d.GetDouble("sanity.bankrupt_seed_share");
        var bankruptCounts = new SortedDictionary<int, int>();
        var names = new Dictionary<int, string>();
        var perSeed = new JsonArray();
        var trades = new List<JsonObject>();
        var techs = new List<JsonObject>();
        var energies = new List<JsonObject>();
        var politics = new List<JsonObject>();
        var diplomacies = new List<JsonObject>();
        var wars = new List<JsonObject>();
        var corps = new List<JsonObject>();
        var agencies = new List<JsonObject>();
        var temperatures = new List<double>();
        var floodCounts = new List<int>();
        var workforce = new List<JsonObject>();
        var strategyRows = new List<JsonObject>();
        var strategic = new List<JsonObject>();
        bool ok = true;
        foreach (var path in reports)
        {
            var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            if (root["strategy"] is JsonObject ai) strategyRows.Add(ai);
            var econ = root["economy"]!.AsObject();
            if (root["trade"] is JsonObject tr) trades.Add(tr);
            if (root["tech"] is JsonObject te) techs.Add(te);
            if (root["energy"] is JsonObject en) energies.Add(en);
            if (root["politics"] is JsonObject po) politics.Add(po);
            if (root["diplomacy"] is JsonObject di) diplomacies.Add(di);
            if (root["war"] is JsonObject wa) wars.Add(wa);
            if (root["corporations"] is JsonObject co) corps.Add(co);
            if (root["intelligence"] is JsonObject intel) agencies.Add(intel);
            if (root["climate"] is JsonObject climate)
            {
                if (climate["noSolutions"]?.GetValue<bool>() == true)
                {
                    if (climate["floodsAtTarget"] is JsonValue floods) floodCounts.Add(floods.GetValue<int>());
                }
                else if (climate["targetYearTemperature"] is JsonValue temp) temperatures.Add(temp.GetValue<double>());
            }
            if (root["workforce"] is JsonObject jobs) workforce.Add(jobs);
            if (root["deterrence"] is JsonObject status) strategic.Add(status);
            var s = econ["sanity"]!.AsObject();
            bool pop = s["populationPlausible"]!["pass"]!.GetValue<bool>();
            bool tiers = s["tiersShiftUp"]!["pass"]!.GetValue<bool>();
            ok &= pop && tiers;
            foreach (var id in s["bankruptNations"]!.AsArray().Select(n => n!.GetValue<int>()))
                bankruptCounts[id] = bankruptCounts.GetValueOrDefault(id) + 1;
            foreach (var n in econ["nations"]!.AsArray())
                names[n!["id"]!.GetValue<int>()] = n["name"]!.GetValue<string>();
            perSeed.Add(new JsonObject { ["report"] = path, ["populationPlausible"] = pop, ["tiersShiftUp"] = tiers,
                ["populationFailing"] = s["populationPlausible"]!["failing"]!.DeepClone() });
        }
        var world = StrategyReport.Check(strategyRows, d);
        ok &= world["turnover"]!.GetValue<bool>() && world["concentration"]!.GetValue<bool>() && world["populationOfNations"]!.GetValue<bool>();
        var overShare = bankruptCounts.Where(kv => kv.Value > maxSeedShare * reports.Count).ToList();
        ok &= overShare.Count == 0;
        var (tradeOk, tradeResult) = TradeReport.CrossSeed(trades, d);
        ok &= tradeOk;
        var (techOk, techResult) = TechReport.CrossSeed(techs);
        ok &= techOk;
        var (energyOk, energyResult) = EnergyReport.CrossSeed(energies);
        ok &= energyOk;
        var (politicsOk, politicsResult) = PoliticsReport.CrossSeed(politics);
        ok &= politicsOk;
        var (diplomacyOk, diplomacyResult) = DiplomacyReport.CrossSeed(diplomacies);
        ok &= diplomacyOk;
        var (warOk, warResult) = WarReport.CrossSeed(wars, d);
        ok &= warOk;
        var (corpOk, corpResult) = CorpReport.CrossSeed(corps, d);
        ok &= corpOk;
        var intelligence = IntelligenceReport.CrossSeed(agencies);
        ok &= intelligence["pass"]!.GetValue<bool>();
        bool strategicOk = strategic.All(x => x["pass"]!.GetValue<bool>());
        ok &= strategicOk;
        var mature = workforce.Where(x => x["year"]!.GetValue<int>() >= 2050).ToList();
        var late = mature.Where(x => x["year"]!.GetValue<int>() >= 2150).ToList();
        int flows = mature.Count(x => x["opened"]!.GetValue<int>() > 0);
        int adoption = late.Count(x => x["firstAutomation"]!.GetValue<int>() > 2060);
        bool workforceOk = (mature.Count == 0 || flows * 2 > mature.Count) && (late.Count == 0 || adoption * 2 > late.Count);
        ok &= workforceOk;
        double min = d.GetDouble("climate.target_min"), max = d.GetDouble("climate.target_max");
        int inRange = temperatures.Count(t => t >= min && t <= max);
        bool climateOk = temperatures.Count == 0 || inRange * 2 > temperatures.Count;
        ok &= climateOk;
        bool floodOk = floodCounts.All(count => count > 0);
        ok &= floodOk;
        var result = new JsonObject
        {
            ["pass"] = ok,
            ["strategy"] = world,
            ["seeds"] = reports.Count,
            ["perSeed"] = perSeed,
            ["bankruptTooOften"] = new JsonArray(overShare.Select(kv => (JsonNode?)new JsonObject
                { ["id"] = kv.Key, ["name"] = names.GetValueOrDefault(kv.Key), ["seeds"] = kv.Value }).ToArray()),
            ["trade"] = tradeResult,
            ["tech"] = techResult,
            ["energy"] = energyResult,
            ["politics"] = politicsResult,
            ["diplomacy"] = diplomacyResult,
            ["war"] = warResult,
            ["corporations"] = corpResult,
            ["intelligence"] = intelligence,
            ["coastalFloods"] = new JsonObject { ["checked"] = floodCounts.Count, ["floodedSeeds"] = floodCounts.Count(x => x > 0), ["pass"] = floodOk },
            ["climate"] = new JsonObject { ["checked"] = temperatures.Count, ["inRange"] = inRange, ["pass"] = climateOk },
            ["workforce"] = new JsonObject { ["flowSeeds"] = flows, ["matureSeeds"] = mature.Count, ["post2060"] = adoption, ["lateSeeds"] = late.Count, ["pass"] = workforceOk },
            ["deterrence"] = new JsonObject { ["seeds"] = strategic.Count, ["pass"] = strategicOk },
        };
        Program.WriteJson(outPath, result);
        Console.WriteLine($"Sanity over {reports.Count} reports: {(ok ? "PASS" : "FAIL")}");
        foreach (var x in perSeed)
            Console.WriteLine($"  {x!["report"]}: population {(x["populationPlausible"]!.GetValue<bool>() ? "ok" : "FAIL " + x["populationFailing"]!.ToJsonString())}, tiers {(x["tiersShiftUp"]!.GetValue<bool>() ? "ok" : "FAIL")}");
        foreach (var kv in overShare) Console.WriteLine($"  bankrupt in {kv.Value} seeds: {names.GetValueOrDefault(kv.Key)} (#{kv.Key})");
        Console.WriteLine($"  trade: prices in bounds {tradeResult["pricesInBounds"]}, not stuck at ceiling {tradeResult["pricesNotStuckAtCeiling"]}, " +
                          $"oil demand peaked in window in {tradeResult["oilPeakSeeds"]}/{trades.Count} seeds (peak years {tradeResult["oilPeakYears"]!.ToJsonString()})");
        Console.WriteLine($"  tech: leader at most one era ahead of the median {techResult["leaderEraGap"]} ({techResult["leaderEraGapSeedsChecked"]} seeds reached the year), " +
                          $"all eras reached {techResult["allErasReached"]} ({techResult["allErasReachedSeedsChecked"]} seeds reached the year)");
        Console.WriteLine($"  energy: world use 2023 {energyResult["worldTwh2023"]}, wind+solar 2050 {energyResult["variableShare2050"]}, " +
                          $"blackouts rare {energyResult["blackouts"]}, price index in bounds {energyResult["priceIndex"]}");
        Console.WriteLine($"  politics: elections on schedule {politicsResult["electionsOnSchedule"]}, 10-40 government changes per decade {politicsResult["changesPerDecade"]}, " +
                          $"0-10 new nations by 2100 {politicsResult["newNations2100"]} ({politicsResult["newNations2100SeedsChecked"]} seeds reached the year)");
        Console.WriteLine($"  diplomacy: council decides resolutions every decade {diplomacyResult["councilActive"]}, most 1999 blocs alive in 2100 {diplomacyResult["blocsSurvive"]} " +
                          $"({diplomacyResult["blocsSurviveSeedsChecked"]} seeds reached the year), average opinion balanced {diplomacyResult["opinionBalanced"]}");
        Console.WriteLine($"  war: 3-25 wars every decade {warResult["warsHappen"]}, wars end {warResult["warsEnd"]} ({warResult["seedsWithLongWar"]} seeds with a war over 15 years), " +
                          $"map holds in 2100 {warResult["mapHolds"]} ({warResult["mapHoldsSeedsChecked"]} seeds reached the year)");
        Console.WriteLine($"  navy: enough navies {warResult["naviesExist"]}, navies fought, landed and blockaded by 2100 {warResult["navalWar"]} ({warResult["navalWarSeedsChecked"]} seeds reached the year)");
        Console.WriteLine($"  air: enough air forces {warResult["airForcesExist"]}, air wars, losses, bombing and drones by 2100 {warResult["airWar"]} ({warResult["airWarSeedsChecked"]} seeds reached the year)");
        Console.WriteLine($"  conflicts: more common than wars, and only some escalate {warResult["conflicts"]}");
        Console.WriteLine($"  brakes: a scripted conqueror of three neighbours is sanctioned and faces a coalition {warResult["aggressor"]} " +
                          $"({warResult["aggressorSeedsPassed"]}/{warResult["aggressorSeedsChecked"]} seeds)");
        Console.WriteLine($"  intelligence: {intelligence["operations"]} operations, {intelligence["incidents"]} incidents, {intelligence["aidPackages"]} aid packages across {agencies.Count} seeds");
        Console.WriteLine($"  corporations: a merger or bankruptcy every {d.GetDouble("sanity.corp_churn_years")} years {corpResult["churn"]} ({corpResult["churnSeedsChecked"]} seeds), " +
                          $"no corporation holds more than {d.GetDouble("sanity.corp_capture_max")} captured states by 2100 {corpResult["capture"]} ({corpResult["captureSeedsFailing"]}/{corpResult["captureSeedsChecked"]} seeds over)");
        return ok ? 0 : 4;
    }
}
