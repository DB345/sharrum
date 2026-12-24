using System.Globalization;
using Meridian.Sim.Core;
using Meridian.Sim.Military;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Ages;

/// <summary>Writes the short history shown in 2050, 2100, 2150 and at the end.</summary>
public static class Reviews
{
    private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
    private static string Many(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";

    public static CenturyReview Write(Simulation sim)
    {
        var s = sim.State;
        var w = s.Ages;
        int year = s.Clock.Date.Year;
        int previous = w.Reviews.Count > 0 ? w.Reviews[^1].Year : s.Clock.Date.Year - Math.Max(1, (int)((s.Clock.Date.DayNumber - s.Clock.StartDate.DayNumber) / 365.25));
        int since = new GameDate(previous, 1, 1).DayNumber;
        var alive = s.Nations.Where(n => n.Exists).OrderByDescending(n => n.Economy.Gdp).ThenBy(n => n.Id).ToList();
        double world = alive.Sum(n => n.Economy.Gdp);
        var r = new CenturyReview
        {
            Year = year, Owners = s.Provinces.Select(p => p.Owner).ToArray(), Nations = alive.Count, Warming = s.Climate.Temperature, Flooded = s.Climate.Floods - s.Climate.Recovered,
            Output = w.StartOutput > 0 ? world / w.StartOutput : 1,
        };
        r.BordersMoved = s.Provinces.Count(p => StartOwner(sim, p.Id) != Origin(s, p.Owner)) / (double)Math.Max(1, s.Provinces.Count);
        for (int i = 0; i < alive.Count && i < 6; i++)
            r.Powers.Add(new(alive[i].Id, alive[i].Name, alive[i].Color, alive[i].Economy.Gdp / Math.Max(1e-9, world), i + 1, w.StartRank.GetValueOrDefault(alive[i].Id)));

        var wars = s.Military.History.Where(h => h.EndDay >= since).ToList();
        r.Wars = wars.Count;
        string Name(int id) => s.Nation(id).Name;

        // The headline: who leads, and since when.
        var top = r.Powers[0];
        r.Lines.Add(top.StartRank == 1 ? $"{top.Name} still leads the world with {F(top.Share * 100, "0")}% of its output."
            : $"{top.Name} now leads the world with {F(top.Share * 100, "0")}% of its output. It began as number {(top.StartRank > 0 ? top.StartRank : alive.Count)}.");
        var riser = alive.Take(30).Where(n => w.StartRank.ContainsKey(n.Id)).Select(n => (Nation: n, Up: w.StartRank[n.Id] - alive.IndexOf(n) - 1)).OrderByDescending(x => x.Up).ThenBy(x => x.Nation.Id).FirstOrDefault();
        if (riser.Nation is not null && riser.Up >= 5) r.Lines.Add($"No large nation has climbed further than {riser.Nation.Name}: {riser.Up} places since the campaign began.");
        r.Lines.Add($"The world produces {F(r.Output, "0.#")} times what it did at the start.");
        r.Lines.Add($"{F(r.BordersMoved * 100, "0.#")}% of all provinces have changed hands, and {Many(r.Nations, "nation stands", "nations stand")} today.");
        if (wars.Count == 0) r.Lines.Add($"No wars have ended since {previous}.");
        else
        {
            var worst = wars.OrderByDescending(h => h.AttackerLosses + h.DefenderLosses).ThenBy(h => h.StartDay).First();
            double dead = worst.AttackerLosses + worst.DefenderLosses;
            r.Lines.Add($"{Many(wars.Count, "war has", "wars have")} ended since {previous}." + (dead >= 1000 ? $" The worst was the {worst.Name}, with {F(dead / 1000, "N0")} thousand soldiers lost." : ""));
        }
        double warming = s.Climate.Temperature;
        r.Lines.Add(r.Flooded > 0 ? $"The world is {F(warming, "0.0")} degrees warmer, and the sea has taken {Many(r.Flooded, "province", "provinces")}." : $"The world is {F(warming, "0.0")} degrees warmer.");
        var cat = TechCatalog.For(sim.Content);
        var built = s.Tech.Projects.Where(p => p.Completed && p.CompletedDay >= since).ToList();
        if (built.Count > 0) r.Lines.Add("Built together: " + string.Join(", ", built.Select(p => cat.Projects[p.Project].Name + (p.Leader > 0 ? $" (led by {Name(p.Leader)})" : ""))) + ".");
        if (w.Stakes.Count > 0)
        {
            var lead = w.Stakes.GroupBy(k => k.Owner).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First();
            r.Lines.Add($"{Name(lead.Key)} holds {Many(lead.Count(), "place", "places")} in orbit, more than anyone.");
        }

        foreach (var n in alive.Where(n => s.IsHuman(n.Id)))
        {
            var ours = new List<string>();
            int rank = alive.IndexOf(n) + 1, start = w.StartRank.GetValueOrDefault(n.Id);
            ours.Add(start == 0 ? $"We are number {rank} in the world." : start == rank ? $"We are number {rank}, as we were at the start." : start > rank ? $"We have climbed from number {start} to number {rank}." : $"We have fallen from number {start} to number {rank}.");
            if (w.StartGdp.TryGetValue(n.Id, out double g) && g > 0) ours.Add($"Our economy is {F(n.Economy.Gdp / g, "0.#")} times its size at the start.");
            int mine = wars.Count(h => h.Attacker == n.Id || h.Defender == n.Id);
            int won = wars.Count(h => h.Attacker == n.Id && h.Outcome == "attacker" || h.Defender == n.Id && h.Outcome == "defender");
            ours.Add(mine == 0 ? $"We have led no war since {previous}." : $"We have led {Many(mine, "war", "wars")} since {previous} and won {won}.");
            if (n.Ambitions.Achieved + n.Ambitions.Missed > 0) ours.Add($"We have reached {n.Ambitions.Achieved} of {n.Ambitions.Achieved + n.Ambitions.Missed} national ambitions.");
            int led = s.Tech.Projects.Count(p => p.Completed && p.Leader == n.Id);
            if (led > 0) ours.Add($"We have led {Many(led, "world project", "world projects")}.");
            r.Ours[n.Id] = ours;
        }
        w.WarsAtLastReview = s.Military.History.Count;
        return r;
    }

    /// <summary>A nation is the same nation it began as, whatever its name now; one born later is new.</summary>
    private static int Origin(GameState s, int nation) => nation > 0 ? s.Nation(nation).StartCountry : 0;
    private static int StartOwner(Simulation sim, int province) => sim.Map.Province(province).StartOwner;
}
