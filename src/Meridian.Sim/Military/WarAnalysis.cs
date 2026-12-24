using System.Globalization;

namespace Meridian.Sim.Military;

/// <summary>
/// What decided a war. Each battle adds how far each factor favoured one side (the log of the ratio of its effect on fighting power),
/// so the after-action report names real causes, not guesses.
/// </summary>
public static class WarAnalysis
{
    public const int Count = 6;
    public static readonly string[] Names = { "numbers", "supply", "air control", "terrain", "generals", "technology" };

    /// <summary>One row of the report: the factor and its share of everything that favoured either side (+ = helped the attacker).</summary>
    public sealed record Factor(string Name, double Share);

    /// <summary>Adds a stretch of fighting; edges are from the side of the war's attacker.</summary>
    internal static void Add(WarState w, double[] attacker, double[] defender, bool attackerIsWarAttacker)
    {
        if (w.Edge.Length != Count) w.Edge = new double[Count];
        for (int i = 0; i < Count; i++)
        {
            double edge = Math.Log(Math.Clamp(attacker[i], 0.05, 20) / Math.Clamp(defender[i], 0.05, 20));
            w.Edge[i] += attackerIsWarAttacker ? edge : -edge;
        }
    }

    public static List<Factor> Factors(double[] edge)
    {
        double sum = edge.Sum(Math.Abs);
        if (edge.Length != Count || sum <= 1e-9) return new();
        return edge.Select((x, i) => new Factor(Names[i], x / sum)).OrderByDescending(x => Math.Abs(x.Share)).ToList();
    }

    /// <summary>One or two sentences on what decided the war, from the winner's side.</summary>
    public static string Verdict(WarRecord r)
    {
        if (r.Battles == 0) return "No battle was fought: occupation, blockade and exhaustion decided it.";
        double side = r.Outcome == "defender" ? -1 : 1;
        var all = Factors(r.Edge);
        if (all.Count == 0) return "The two sides were evenly matched.";
        if (r.Outcome is not ("attacker" or "defender")) return $"Neither side broke the other; {all[0].Name} mattered most.";
        static string Pct(double v) => Math.Round(Math.Abs(v) * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
        var with = all.Where(x => x.Share * side >= 0.1).Take(2).ToList();
        var against = all.FirstOrDefault(x => x.Share * side <= -0.15);
        string text = with.Count == 0 ? "Won against the odds" : "Decided by " + string.Join(" and ", with.Select(x => $"{x.Name} ({Pct(x.Share)})"));
        return text + (against is null ? "." : $", despite the loser's edge in {against.Name} ({Pct(against.Share)}).");
    }
}
