using System.Text.Json.Nodes;
using Meridian.Sim;
using Meridian.Sim.Industry;

namespace Meridian.Headless;

/// <summary>
/// Alpha 6.6 simulation depth: annual samples of the industrial economy (and later logistics, finance and strategy),
/// with checks for broken production chains, runaway values and AI inactivity.
/// </summary>
internal sealed class DepthReport(Simulation sim)
{
    private readonly JsonArray series = new();
    private readonly List<string> problems = new();

    private void Check(bool ok, string problem)
    {
        if (!ok && problems.Count < 20) problems.Add($"{sim.State.Clock.Date}: {problem}");
    }

    public void RecordYear()
    {
        var s = sim.State;
        var cat = IndustryCatalog.For(sim.Content);
        if (!cat.Present) return;
        double cap = 0, req = 0, destroyed = 0, publicSpend = 0, privateInvest = 0;
        int starved = 0, nations = 0;
        double minFactor = double.MaxValue, maxFactor = 0;
        foreach (var (id, ni) in s.Industry.Nations)
        {
            var n = s.Nation(id);
            if (!n.Exists) continue;
            nations++;
            foreach (var l in ni.Lines)
            {
                Check(double.IsFinite(l.Capacity) && l.Capacity >= 0, $"{n.Name} has invalid industrial capacity");
                cap += l.Capacity; req += l.Required;
            }
            if (ni.Lines.Count(l => l.Bottleneck == "inputs" && l.Fill < 0.5) >= cat.Count / 2) starved++;
            destroyed += ni.Destroyed; publicSpend += ni.PublicSpending * 12; privateInvest += ni.PrivateInvestment * 12;
            minFactor = Math.Min(minFactor, n.Economy.IndustryOutput);
            maxFactor = Math.Max(maxFactor, n.Economy.IndustryOutput);
            Check(double.IsFinite(n.Economy.Treasury) && double.IsFinite(n.Economy.Debt), $"{n.Name} has non-finite finances");
        }
        double ratio = req > 0 ? cap / req : 1;
        Check(ratio is > 0.7 and < 1.8, $"world industrial capacity / requirement {ratio:0.00}");
        Check(starved <= Math.Max(3, nations / 8), $"{starved} nations have broken production chains");
        series.Add(new JsonObject
        {
            ["year"] = s.Clock.Date.Year,
            ["capacityRatio"] = Math.Round(ratio, 3),
            ["plantsOrdered"] = s.Industry.NextProject - 1,
            ["underConstruction"] = s.Industry.Nations.Values.Sum(x => x.Projects.Count),
            ["publicSpending"] = Math.Round(publicSpend, 1),
            ["privateInvestment"] = Math.Round(privateInvest, 1),
            ["destroyed"] = Math.Round(destroyed, 2),
            ["starvedNations"] = starved,
            ["minOutputFactor"] = Math.Round(minFactor, 3),
            ["maxOutputFactor"] = Math.Round(maxFactor, 3),
        });
    }

    private bool finished;

    private void Finish()
    {
        if (finished) return;
        finished = true;
        var s = sim.State;
        // AI inactivity: by the end of a decade the AI should have ordered plants.
        if (s.Clock.Date.Year >= 2009) Check(s.Industry.NextProject > 50, $"only {s.Industry.NextProject - 1} plants ordered");
    }

    public JsonObject Collect()
    {
        Finish();
        return new JsonObject
        {
            ["series"] = series,
            ["problems"] = new JsonArray(problems.Select(p => (JsonNode?)p).ToArray()),
            ["pass"] = problems.Count == 0,
        };
    }

    public string Summary() { Finish(); return SummaryText(); }

    private string SummaryText() => problems.Count == 0 ? "Depth: OK" : "Depth: " + string.Join("; ", problems.Take(5));
}
