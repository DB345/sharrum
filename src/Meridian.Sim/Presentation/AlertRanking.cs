using System.Collections.Immutable;
using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;
using Meridian.Sim.Military;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Presentation;

public sealed record AlertRule(string Match, string Topic, double Cost, bool Answer = false);

/// <summary>
/// Sorts alerts by what they cost the player. Only the few most costly, and those that wait for an answer, interrupt; the others go to the
/// monthly briefing. The cost is the rule's points (content/alerts.json) plus points for each percent of GDP lost, where that can be measured.
/// </summary>
public sealed class AlertRanking
{
    private sealed record FileJson(int Show, double ShowFrom, double PointsPerGdpPercent, AlertRule[] Rules);
    private static readonly WeakCache<ContentDatabase, AlertRanking> Cache = new();
    private readonly FileJson _file;
    private readonly AlertRule[] _rules;

    private AlertRanking(FileJson file) => (_file, _rules) = (file, file.Rules.OrderByDescending(r => r.Match.Length).ToArray());

    public int Show => _file.Show;

    public static AlertRanking? For(ContentDatabase content)
        => content.Documents.ContainsKey("alerts.json") ? Cache.Get(content, c => new AlertRanking(
            c.Documents["alerts.json"].Deserialize<FileJson>(new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower })!)) : null;

    public AlertRule? Rule(string key) => _rules.FirstOrDefault(r => key.StartsWith(r.Match, StringComparison.Ordinal));

    public static ImmutableArray<Alert> Rank(Simulation sim, int nation, IEnumerable<Alert> alerts)
    {
        if (For(sim.Content) is not { } ranking) return alerts.ToImmutableArray();
        var n = nation > 0 ? sim.State.Nation(nation) : null;
        var ranked = alerts.Select(a =>
        {
            var rule = ranking.Rule(a.Key);
            double loss = n is null ? 0 : Loss(sim, n, a.Key);
            double cost = Math.Min(100, (rule?.Cost ?? 0) + loss * 100 * ranking._file.PointsPerGdpPercent);
            string text = loss * (n?.Economy.Gdp ?? 0) >= 0.0005 ? $"{a.Description} Cost: about {EconomyPresentation.Money(loss * n!.Economy.Gdp)} a year." : a.Description;
            return (Answer: rule?.Answer ?? false, Alert: a with { Cost = cost, Topic = rule?.Topic ?? "Politics", Description = text });
        }).OrderByDescending(x => x.Answer).ThenByDescending(x => x.Alert.Cost).ToList(); // a stable sort: ties keep their order
        int free = ranking._file.Show;
        return ranked.Select(x =>
        {
            bool now = x.Answer || x.Alert.Cost >= ranking._file.ShowFrom && free > 0;
            if (now) free--;
            return x.Alert with { Now = now };
        }).ToImmutableArray();
    }

    /// <summary>The share of GDP a year an alert costs us, where the simulation knows it.</summary>
    private static double Loss(Simulation sim, NationState n, string key)
    {
        var e = n.Economy;
        if (e.Gdp <= 0) return 0;
        const string shortage = "trade_short_";
        if (key.StartsWith(shortage, StringComparison.Ordinal))
        {
            var cat = GoodsCatalog.For(sim.Content);
            int i = cat.IndexOf(key[shortage.Length..]);
            if (i < 0 || i >= n.Trade.Shortage.Length) return 0;
            var weight = cat.Goods[i].Shortage;
            double W(GoodUser u) => weight.Length > (int)u ? weight[(int)u] : 0;
            double lost = W(GoodUser.Agriculture) * e.Agriculture + W(GoodUser.Manufacturing) * e.Manufacturing + W(GoodUser.Services) * e.Services + W(GoodUser.Tech) * e.TechSector;
            return n.Trade.Shortage[i] * lost / e.Gdp;
        }
        return key switch
        {
            "econ_deficit" => Math.Max(0, -e.Balance * 12 / e.Gdp),
            "power_subsidy" => e.EnergySubsidyCost / e.Gdp,
            "sanctions" => Brakes.Penalty(sim, n.Id),
            "sanctioned" => 1 - DiplomacyParams.For(sim.Content).SanctionOutput,
            "unrecognized" => 1 - DiplomacyParams.For(sim.Content).UnrecognizedOutput,
            "bombed" => n.Military.Bombed,
            _ => 0,
        };
    }
}
