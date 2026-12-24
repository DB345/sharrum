using Meridian.Sim.World;

namespace Meridian.Sim;

public sealed record PowerRank(int Nation, double Score, double GdpShare);

public static class PowerRanking
{
    // Normalize each dimension to its current leader so changes of scale don't change the weights.
    public static PowerRank[] Calculate(Simulation sim, string without = "")
    {
        var nations = sim.State.Nations.Where(n => n.Exists).ToArray();
        if (nations.Length == 0) return [];
        var scores = new double[nations.Length];
        void Add(string key, Func<NationState, double> metric)
        {
            if (key == without) return;
            double max = nations.Max(metric);
            if (max <= 0) return;
            double scale = sim.Content.Defines.GetDouble($"strategy.{key}_weight") / max;
            for (int i = 0; i < nations.Length; i++) scores[i] += Math.Max(0, metric(nations[i])) * scale;
        }
        var strength = new double[sim.State.Nations.Count + 1];
        foreach (var a in sim.State.Military.Armies) strength[a.Owner] += Military.MilitaryModel.ArmyPower(sim, a);
        foreach (var f in sim.State.Military.Fleets) strength[f.Owner] += Military.Naval.FleetPower(sim, f);
        foreach (var w in sim.State.Military.AirWings) strength[w.Owner] += w.Strength;
        Add("gdp", n => n.Economy.Gdp);
        Add("military", n => strength[n.Id]);
        Add("technology", n => n.Tech.Known.Count(x => x));
        Add("population", n => n.Economy.Population);
        Add("influence", n => n.Diplomacy.Influence);
        Add("strategic", n => (int)n.Strategic.Tier);
        double total = nations.Sum(n => Math.Max(0, n.Economy.Gdp));
        return nations.Select((n, i) => new PowerRank(n.Id, scores[i], total > 0 ? Math.Max(0, n.Economy.Gdp) / total : 0))
            .OrderByDescending(x => x.Score).ThenBy(x => x.Nation).ToArray();
    }
}
