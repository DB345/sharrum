using Meridian.Sim.World;

namespace Meridian.Sim.Politics;

/// <summary>
/// Yearly migration of working-age people. Poverty and instability push people out; richer, stabler and nearer
/// nations pull them in. Each source sends to its best destinations (those at least migration.min_income_gap times
/// richer); a destination's immigration policy scales what arrives (closed borders turn people away, not elsewhere).
/// Arrivals raise the immigrant share, which assimilates slowly and feeds the nationalists.
/// </summary>
public static class Migration
{
    public static void Run(Simulation sim)
    {
        var s = sim.State;
        var p = PoliticsParams.For(sim.Content);
        var owned = WorldSetup.ProvincesByOwner(s);
        var nations = s.Nations.Where(n => n.Exists && n.Economy.Gdp > 0 && owned[n.Id].Count > 0).ToList();
        var arrivals = new double[s.Nations.Count + 1];
        var departures = new double[s.Nations.Count + 1];
        var pulls = new List<(double Pull, double Open, int Dest)>();
        var flows = new List<(int Src, int Dst, double Flow)>();
        foreach (var src in nations)
        {
            var e = src.Economy;
            double push = p.MigRate * (p.MigPushPoverty * (1 - e.Modernization) + p.MigPushInstability * Math.Max(0, -e.Stability) / 3);
            if (push <= 0 || e.Working <= 0) continue;
            pulls.Clear();
            foreach (var dst in nations)
            {
                if (dst.Id == src.Id) continue;
                double ratio = dst.Economy.GdpPerCapita / Math.Max(1, e.GdpPerCapita);
                if (ratio < p.MigMinIncomeGap) continue;
                double km = PoliticsModel.DistanceKm(sim.Map, src.Capital, dst.Capital);
                double pull = Math.Pow(ratio, p.MigPullIncomeExponent) * Math.Max(0.1, 1 + p.MigPullStability * dst.Economy.Stability) / (1 + km / p.MigDistanceKm) * dst.Economy.Path.Migration;
                pulls.Add((pull, p.MigPolicyMultiplier[Math.Clamp(dst.Politics.ImmigrationPolicy, 0, 2)], dst.Id));
            }
            if (pulls.Count == 0) continue;
            pulls.Sort((a, b) => b.Pull != a.Pull ? b.Pull.CompareTo(a.Pull) : a.Dest.CompareTo(b.Dest));
            if (pulls.Count > p.MigDestinations) pulls.RemoveRange(p.MigDestinations, pulls.Count - p.MigDestinations);
            double total = Math.Min(push, p.MigMaxSharePerYear) * e.Working;
            double sum = pulls.Sum(x => x.Pull);
            foreach (var (pull, open, dest) in pulls)
            {
                double flow = total * pull / sum * open;
                departures[src.Id] += flow;
                arrivals[dest] += flow;
                flows.Add((src.Id, dest, flow));
            }
        }
        // A nation takes in at most max_share_per_year of its own people; the rest stay home.
        var cut = new double[s.Nations.Count + 1];
        foreach (var n in nations)
        {
            double cap = p.MigMaxSharePerYear * n.Economy.Population;
            cut[n.Id] = arrivals[n.Id] > cap ? cap / arrivals[n.Id] : 1;
            arrivals[n.Id] = Math.Min(arrivals[n.Id], cap);
        }
        foreach (var (src, dst, flow) in flows) departures[src] -= flow * (1 - cut[dst]);
        foreach (var n in s.Nations)
        {
            var np = n.Politics;
            np.Immigrants = arrivals[n.Id];
            np.Emigrants = departures[n.Id];
            if (!n.Exists) continue;
            var ids = owned[n.Id];
            double working = ids.Sum(id => s.Province(id).Working);
            if (working <= 0) continue;
            double net = arrivals[n.Id] - departures[n.Id];
            if (net != 0)
            {
                double k = Math.Max(0.5, 1 + net / working);
                foreach (var id in ids) s.Province(id).Working *= k;
            }
            double pop = Math.Max(1, n.Economy.Population);
            np.ImmigrantShare = Math.Clamp((np.ImmigrantShare * pop + arrivals[n.Id]) / pop * 0.97, 0, 0.6);
        }
    }
}
