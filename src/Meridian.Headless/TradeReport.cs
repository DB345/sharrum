using System.Globalization;
using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Content;
using Meridian.Sim.Trade;

namespace Meridian.Headless;

/// <summary>
/// Collects trade figures during an observer run: yearly prices and world volumes per good, agreements and
/// shortages, and the per-run sanity checks of ROADMAP Phase 4 (prices within bounds, not stuck at the ceiling,
/// oil demand peaking inside the window).
/// </summary>
internal sealed class TradeReport
{
    private readonly Simulation _sim;
    private readonly GoodsCatalog _cat;
    private readonly JsonArray _series = new();
    private readonly List<int> _years = new();
    private readonly List<double[]> _priceIndex = new();
    private readonly List<double> _oilDemand = new();

    public TradeReport(Simulation sim)
    {
        _sim = sim;
        _cat = GoodsCatalog.For(sim.Content);
        RecordYear();
    }

    public void RecordYear()
    {
        var s = _sim.State;
        var m = s.Market;
        var nations = s.Nations.Where(x => x.Exists).ToList();
        var goods = new JsonObject();
        var index = new double[_cat.Count];
        foreach (var g in _cat.Goods)
        {
            int i = g.Index;
            index[i] = m.Price[i] / g.BasePrice;
            goods[g.Id] = new JsonObject
            {
                ["priceIndex"] = Math.Round(index[i], 4),
                ["supply"] = Math.Round(m.Supply[i], 2),
                ["demand"] = Math.Round(m.Demand[i], 2),
                ["traded"] = Math.Round(m.Traded[i], 2),
                ["unmet"] = Math.Round(m.Unmet[i], 3),
                ["short"] = nations.Count(x => x.Trade.Shortage.Length > i && x.Trade.Shortage[i] > 0.02),
            };
        }
        double gdp = nations.Sum(x => x.Economy.Gdp);
        double trade = nations.Sum(x => x.Trade.ExportValue);
        _series.Add(new JsonObject
        {
            ["date"] = s.Clock.Date.ToString(),
            ["agreements"] = m.Agreements.Count,
            ["exportsToGdp"] = Math.Round(gdp > 0 ? trade / gdp : 0, 4),
            ["goods"] = goods,
        });
        _years.Add(s.Clock.Date.Year);
        _priceIndex.Add(index);
        int oil = _cat.IndexOf("oil");
        _oilDemand.Add(oil >= 0 ? m.Demand[oil] : 0);
    }

    public JsonObject ToJson(Defines d)
    {
        double floor = d.GetDouble("trade.price_floor"), ceiling = d.GetDouble("trade.price_ceiling");
        double maxCeilingShare = d.GetDouble("sanity.price_ceiling_years_share");
        var window = d.GetDoubleList("sanity.oil_peak_window");

        var outOfBounds = new JsonArray();
        var stuck = new JsonArray();
        foreach (var g in _cat.Goods)
        {
            int atCeiling = 0;
            for (int y = 0; y < _years.Count; y++)
            {
                double v = _priceIndex[y][g.Index];
                if (v < floor - 1e-9 || v > ceiling + 1e-9) outOfBounds.Add($"{g.Id} {_years[y]}");
                if (v >= ceiling * 0.98) atCeiling++;
            }
            double share = _years.Count > 0 ? (double)atCeiling / _years.Count : 0;
            if (share > maxCeilingShare) stuck.Add(new JsonObject { ["good"] = g.Id, ["yearsShare"] = Math.Round(share, 3) });
        }

        // Oil peak: the year of highest world demand must fall in the window, and demand must have fallen since
        // (a peak in the run's last year is not a peak yet).
        int peakAt = 0;
        for (int y = 1; y < _oilDemand.Count; y++) if (_oilDemand[y] > _oilDemand[peakAt]) peakAt = y;
        int peakYear = _years.Count > 0 ? _years[peakAt] : 0;
        bool peaked = peakAt < _oilDemand.Count - 1;
        bool oilPass = peaked && peakYear >= window[0] && peakYear <= window[1];

        var nations = new JsonArray();
        foreach (var x in _sim.State.Nations.Where(x => x.Exists))
        {
            var t = x.Trade;
            var shortages = new JsonObject();
            foreach (var g in _cat.Goods)
                if (t.Shortage[g.Index] > 0.005) shortages[g.Id] = Math.Round(t.Shortage[g.Index], 3);
            nations.Add(new JsonObject
            {
                ["id"] = x.Id,
                ["name"] = x.Name,
                ["openness"] = Math.Round(t.Openness(x.Economy.Gdp), 3),
                ["resourceShareOfGdp"] = Math.Round(x.Economy.Gdp > 0 ? x.Economy.Resources / x.Economy.Gdp : 0, 3),
                ["agreements"] = TradeActions.AgreementCount(_sim.State.Market, x.Id),
                ["topPartner"] = t.Partners.Count > 0 ? t.Partners[0].Nation : 0,
                ["shortages"] = shortages,
            });
        }

        var checks = new JsonObject
        {
            ["pricesInBounds"] = new JsonObject { ["pass"] = outOfBounds.Count == 0, ["failing"] = outOfBounds },
            ["pricesNotStuckAtCeiling"] = new JsonObject { ["pass"] = stuck.Count == 0, ["failing"] = stuck },
            ["oilPeak"] = new JsonObject { ["pass"] = oilPass, ["peakYear"] = peakYear, ["peaked"] = peaked },
        };
        return new JsonObject { ["series"] = _series, ["nations"] = nations, ["sanity"] = checks };
    }

    public string Summary()
    {
        var m = _sim.State.Market;
        var prices = string.Join(" ", _cat.Goods.Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Id}={m.Price[g.Index] / g.BasePrice:F2}")));
        int peakAt = 0;
        for (int y = 1; y < _oilDemand.Count; y++) if (_oilDemand[y] > _oilDemand[peakAt]) peakAt = y;
        return $"Trade: {m.Agreements.Count} agreements, oil demand peak {_years[peakAt]} ({_oilDemand[peakAt]:F0} u, now {_oilDemand[^1]:F0}), prices {prices}";
    }

    /// <summary>Cross-seed part of the Phase 4 checks: (pass, lines to print).</summary>
    public static (bool Pass, JsonObject Result) CrossSeed(IReadOnlyList<JsonObject> trades, Defines d)
    {
        double seedShare = d.GetDouble("sanity.oil_peak_seed_share");
        int peaks = 0;
        bool bounds = true, stuck = true;
        var years = new JsonArray();
        foreach (var t in trades)
        {
            var s = t["sanity"]!.AsObject();
            bounds &= s["pricesInBounds"]!["pass"]!.GetValue<bool>();
            stuck &= s["pricesNotStuckAtCeiling"]!["pass"]!.GetValue<bool>();
            if (s["oilPeak"]!["pass"]!.GetValue<bool>()) peaks++;
            years.Add(JsonValue.Create(s["oilPeak"]!["peakYear"]!.GetValue<int>()));
        }
        bool oil = trades.Count == 0 || peaks >= Math.Ceiling(seedShare * trades.Count);
        return (bounds && stuck && oil, new JsonObject
        {
            ["pricesInBounds"] = bounds,
            ["pricesNotStuckAtCeiling"] = stuck,
            ["oilPeakSeeds"] = peaks,
            ["oilPeakYears"] = years,
            ["oilPeakPass"] = oil,
        });
    }
}
