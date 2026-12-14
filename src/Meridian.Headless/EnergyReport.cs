using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Content;
using Meridian.Sim.Energy;

namespace Meridian.Headless;

/// <summary>
/// Collects electricity figures during an observer run: yearly world use, generation by plant type, prices, blackouts,
/// emissions, links and build costs, and the Phase 5b checks (world use in 2023 near the real ~29,000 TWh; wind and
/// solar share by 2050; few nations in blackout; world price index in bounds). Checks whose year is not reached are skipped.
/// </summary>
internal sealed class EnergyReport
{
    private readonly Simulation _sim;
    private readonly EnergyCatalog _cat;
    private readonly JsonArray _series = new();
    private readonly List<(int Year, double Twh, double Vre, double BlackoutShare, double PriceIndex)> _years = new();

    public EnergyReport(Simulation sim)
    {
        _sim = sim;
        _cat = EnergyCatalog.For(sim.Content);
        RecordYear();
    }

    public void RecordYear()
    {
        var s = _sim.State;
        var nations = s.Nations.Where(EnergySystem.Active).ToList();
        if (nations.Count == 0 || s.Energy.FuelPerTwh.Length == 0) return;
        var gen = new double[_cat.Count];
        double twh = 0, cost = 0, index = 0, emissions = 0, subsidies = 0, publicGw = 0, gwTotal = 0;
        int blackouts = 0;
        foreach (var n in nations)
        {
            var ne = n.Energy;
            for (int i = 0; i < _cat.Count; i++) gen[i] += ne.Generation.Length > i ? ne.Generation[i] : 0;
            twh += ne.Demand;
            cost += ne.ConsumerPrice * ne.Demand;
            index += EnergyModel.PriceIndex(ne) * ne.Demand;
            emissions += ne.Emissions;
            subsidies += n.Economy.EnergySubsidyCost;
            publicGw += ne.Construction.Where(b => b.Public).Sum(b => b.Gw);
            gwTotal += ne.TotalCapacity;
            if (ne.Shortfall > 0.1) blackouts++;
        }
        double total = gen.Sum();
        double vre = _cat.Plants.Where(p => p.Variable).Sum(p => gen[p.Index]) / Math.Max(1e-9, total);
        double avgIndex = twh > 0 ? index / twh : 1;
        double blackoutShare = (double)blackouts / nations.Count;
        _years.Add((s.Clock.Date.Year, twh, vre, blackoutShare, avgIndex));
        var worst = nations.OrderByDescending(n => n.Energy.Shortfall).ThenBy(n => n.Id).First();
        _series.Add(new JsonObject
        {
            ["date"] = s.Clock.Date.ToString(),
            ["worldTwh"] = Math.Round(twh),
            ["generationTwh"] = new JsonObject(_cat.Plants.Select(p => KeyValuePair.Create(p.Id, (JsonNode?)JsonValue.Create(Math.Round(gen[p.Index]))))),
            ["capacityGw"] = Math.Round(gwTotal),
            ["variableShare"] = Math.Round(vre, 4),
            ["avgConsumerPricePerMwh"] = twh > 0 ? Math.Round(EnergyModel.PerMwh(cost / twh), 2) : 0,
            ["avgPriceIndex"] = Math.Round(avgIndex, 3),
            ["nationsInBlackout"] = blackouts,
            ["worstShortfall"] = Math.Round(worst.Energy.Shortfall, 3),
            ["worstShortfallNation"] = worst.Name,
            ["emissionsMt"] = Math.Round(emissions),
            ["industryMt"] = Math.Round(s.Climate.IndustryMt),
            ["warmingC"] = Math.Round(s.Climate.Temperature, 3),
            ["climateStage"] = s.Climate.Stage,
            ["storms"] = s.Climate.Storms,
            ["floods"] = s.Climate.Floods,
            ["links"] = s.Energy.Links.Count(l => l.Gw > 0),
            ["linkGw"] = Math.Round(s.Energy.Links.Sum(l => l.Gw), 1),
            ["tradedTwh"] = Math.Round(s.Energy.Links.Sum(l => Math.Abs(l.Flow))),
            ["subsidiesBn"] = Math.Round(subsidies, 1),
            ["publicBuildingGw"] = Math.Round(publicGw, 1),
            ["capexPerGw"] = new JsonObject(_cat.Plants.Select(p => KeyValuePair.Create(p.Id,
                (JsonNode?)JsonValue.Create(Math.Round(EnergyModel.WorldCapex(s.Energy, p, Meridian.Sim.Trade.TradeModel.YearsSince1999(s.Clock.Date)), 3))))),
        });
    }

    public JsonObject ToJson(Defines d)
    {
        var twhRange = d.GetDoubleList("sanity.energy_world_twh_2023");
        double vreMin = d.GetDouble("sanity.energy_vre_share_2050");
        double blackoutMax = d.GetDouble("sanity.energy_max_blackout_share");
        var idx = d.GetDoubleList("sanity.energy_price_index_range");
        var y2023 = _years.FirstOrDefault(y => y.Year >= 2023);
        var y2050 = _years.FirstOrDefault(y => y.Year >= 2050);
        double worstBlackout = _years.Count > 0 ? _years.Max(y => y.BlackoutShare) : 0;
        bool idxOk = _years.All(y => y.PriceIndex >= idx[0] && y.PriceIndex <= idx[1]);
        return new JsonObject
        {
            ["series"] = _series,
            ["sanity"] = new JsonObject
            {
                ["worldTwh2023"] = new JsonObject { ["checked"] = y2023.Year != 0, ["pass"] = y2023.Year == 0 || (y2023.Twh >= twhRange[0] && y2023.Twh <= twhRange[1]), ["twh"] = Math.Round(y2023.Twh) },
                ["variableShare2050"] = new JsonObject { ["checked"] = y2050.Year != 0, ["pass"] = y2050.Year == 0 || y2050.Vre >= vreMin, ["share"] = Math.Round(y2050.Vre, 3) },
                ["blackouts"] = new JsonObject { ["checked"] = true, ["pass"] = worstBlackout <= blackoutMax, ["worstShare"] = Math.Round(worstBlackout, 3) },
                ["priceIndex"] = new JsonObject { ["checked"] = true, ["pass"] = idxOk,
                    ["min"] = _years.Count > 0 ? Math.Round(_years.Min(y => y.PriceIndex), 3) : 1, ["max"] = _years.Count > 0 ? Math.Round(_years.Max(y => y.PriceIndex), 3) : 1 },
            },
        };
    }

    public string Summary()
    {
        if (_series.Count == 0) return "Energy: not set up";
        var last = _series[^1]!.AsObject();
        var gen = last["generationTwh"]!.AsObject();
        double total = gen.Sum(kv => kv.Value!.GetValue<double>());
        string mix = string.Join(" ", gen.Where(kv => kv.Value!.GetValue<double>() > 0).Select(kv => $"{kv.Key}={kv.Value!.GetValue<double>() / total:P0}"));
        var at = (int y) => _years.FirstOrDefault(x => x.Year >= y);
        return $"Energy: {last["worldTwh"]} TWh (2023: {Math.Round(at(2023).Twh)}), mix {mix}; price ${last["avgConsumerPricePerMwh"]}/MWh index {last["avgPriceIndex"]}; " +
               $"wind+solar 2050 {at(2050).Vre:P0}; blackouts now {last["nationsInBlackout"]} (worst year {(_years.Count > 0 ? _years.Max(y => y.BlackoutShare) : 0):P0} of nations); " +
               $"emissions {last["emissionsMt"]} Mt; links {last["links"]} ({last["linkGw"]} GW, {last["tradedTwh"]} TWh traded); subsidies ${last["subsidiesBn"]} bn/yr";
    }

    public static (bool Pass, JsonObject Result) CrossSeed(IReadOnlyList<JsonObject> energies)
    {
        var r = new JsonObject();
        bool pass = true;
        foreach (var key in new[] { "worldTwh2023", "variableShare2050", "blackouts", "priceIndex" })
        {
            int checkedSeeds = 0;
            bool ok = true;
            foreach (var e in energies)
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
