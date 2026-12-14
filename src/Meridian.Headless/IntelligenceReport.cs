using System.Text.Json.Nodes;
using Meridian.Sim;

namespace Meridian.Headless;

/// <summary>Agency activity and checks for valid networks, incidents and domestic movements.</summary>
internal static class IntelligenceReport
{
    public static JsonObject Collect(Simulation sim)
    {
        var s = sim.State;
        int months = sim.Content.Defines.GetInt("intelligence.network_months");
        int cap = sim.Content.Defines.GetInt("intelligence.max_units");
        var agencies = s.Nations.Select(n => n.Agency).ToArray();
        int operations = agencies.Sum(a => a.Operations);
        bool valid = agencies.All(a => a.Incidents <= a.Operations &&
            a.Networks.Values.All(v => v >= 0 && v <= months) &&
            (a.Group == null || a.Group.Units > 0 && a.Group.Units <= cap && a.Group.Funding > 0));
        return new JsonObject
        {
            ["operations"] = operations,
            ["incidents"] = agencies.Sum(a => a.Incidents),
            ["aidPackages"] = agencies.Sum(a => a.AidPackages),
            ["movements"] = agencies.Count(a => a.Group != null),
            ["readyNetworks"] = agencies.Sum(a => a.Networks.Values.Count(v => v == months)),
            ["pass"] = valid && (s.Clock.MonthlyPulses < 2 * sim.Content.Defines.GetInt("intelligence.ai_months") || operations > 0)
        };
    }

    public static JsonObject CrossSeed(List<JsonObject> rows) => new()
    {
        ["seeds"] = rows.Count,
        ["operations"] = rows.Sum(r => r["operations"]!.GetValue<int>()),
        ["incidents"] = rows.Sum(r => r["incidents"]!.GetValue<int>()),
        ["aidPackages"] = rows.Sum(r => r["aidPackages"]!.GetValue<int>()),
        ["pass"] = rows.All(r => r["pass"]!.GetValue<bool>())
    };
}
