using System.Text;
using Meridian.Sim.Core;
using Meridian.Sim.Naming;
using Meridian.Sim.World;

namespace Meridian.Sim.Politics;

/// <summary>Things that change a nation's politics: new leaders, factions, elections, changes of government, the news log.</summary>
public static class PoliticsActions
{
    public static int Today(GameState s) => s.Clock.Date.DayNumber;

    /// <summary>A person's name from the culture's syllables (given name and family name).</summary>
    public static string PersonName(NamingData naming, string culture, Rng rng)
    {
        var c = naming.Cultures.TryGetValue(culture, out var cd) ? cd : naming.Cultures[naming.DefaultCulture];
        string Part(bool family)
        {
            var sb = new StringBuilder(rng.Pick(c.Onsets));
            if (c.Middles.Count > 0 && (family || rng.Chance(0.5))) sb.Append(rng.Pick(c.Middles));
            if (family && c.Endings.Count > 0)
            {
                var end = rng.Pick(c.Endings);
                sb.Append(end.Length > 3 ? end[..3] : end);
            }
            var s = sb.ToString().ToLowerInvariant();
            return char.ToUpperInvariant(s[0]) + s[1..];
        }
        return Part(false) + " " + Part(true);
    }

    /// <summary>Installs a new leader backed by <paramref name="faction"/> (a FactionDef index, -1 = none), with an agenda.</summary>
    public static void NewLeader(Simulation sim, NationState n, int faction, Rng rng)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var np = n.Politics;
        var naming = NamingData.Load(sim.Content);
        int year = sim.State.Clock.Date.Year;
        var traits = new List<int>();
        if (faction >= 0 && cat.Factions[faction].Traits.Length > 0) traits.Add(rng.Pick(cat.Factions[faction].Traits));
        int extra = rng.Chance(0.6) ? 1 : 0;
        for (int i = 0; i < extra + (traits.Count == 0 ? 1 : 0); i++)
        {
            int t = rng.NextInt(cat.Traits.Count);
            if (!traits.Contains(t)) traits.Add(t);
        }
        traits.Sort();
        np.Leader = new LeaderState
        {
            Name = PersonName(naming, np.Culture, rng),
            BirthYear = year - (int)Math.Round(rng.NextDouble(p.LeaderAge[0], p.LeaderAge[1])),
            Traits = traits,
            Faction = faction,
            StartDay = Today(sim.State),
            Terms = 1,
        };
        Leaders.Shape(sim, np.Leader, rng);
        SetAgenda(sim, n);
    }

    /// <summary>The leader's agenda: one goal per trait (if it has any), measured from now, due at the next election or in agenda_years.</summary>
    public static void SetAgenda(Simulation sim, NationState n)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var np = n.Politics;
        np.Agenda.Clear();
        int today = Today(sim.State);
        int deadline = today + p.AgendaYears * 365;
        if (np.NextElectionDay > today + 365) deadline = Math.Min(deadline, np.NextElectionDay - 30);
        foreach (var t in PoliticsModel.Traits(cat, np))
            foreach (var g in t.Goals)
            {
                if (np.Agenda.Any(a => a.Goal == g)) continue;
                var gd = cat.Goals[g];
                np.Agenda.Add(new AgendaGoal { Goal = g, Baseline = PoliticsModel.Measure(sim, n, gd.Kind, gd.Faction), DeadlineDay = deadline });
                break;
            }
    }

    /// <summary>Which factions a nation has: those always present, those its culture, government or wealth calls for, 4..7 in all.</summary>
    public static void BuildFactions(Simulation sim, NationState n, Rng rng)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var np = n.Politics;
        var old = np.Factions.ToDictionary(f => f.Faction);
        var chosen = new List<int>();
        foreach (var f in cat.Factions)
        {
            bool fits = f.Always
                || (f.Cultures.Length > 0 && f.Cultures.Contains(np.Culture))
                || (f.Governments.Length > 0 && f.Governments.Contains(np.Government));
            if (f.Driver == "regional") fits = false; // added below when the nation has distinct regions
            if (!f.Always && f.Cultures.Length == 0 && f.Governments.Length == 0 && f.Driver != "regional") fits = true;
            if (n.Economy.Modernization < f.MinModernization) fits = false;
            if (fits) chosen.Add(f.Index);
        }
        int regional = cat.Factions.FirstOrDefault(f => f.Driver == "regional")?.Index ?? -1;
        if (regional >= 0 && AverageIdentity(sim.State, n.Id) > 0.25) chosen.Add(regional);
        int max = (int)p.FactionCount[1], min = (int)p.FactionCount[0];
        while (chosen.Count > max)
        {
            // Drop the lightest optional faction under this government.
            int drop = chosen.Where(i => !cat.Factions[i].Always).OrderBy(i => cat.Factions[i].Weight[np.Government]).ThenBy(i => i).FirstOrDefault(-1);
            if (drop < 0) break;
            chosen.Remove(drop);
        }
        foreach (var f in cat.Factions.OrderByDescending(f => f.Weight[np.Government]).ThenBy(f => f.Index))
        {
            if (chosen.Count >= min) break;
            if (!chosen.Contains(f.Index)) chosen.Add(f.Index);
        }
        chosen.Sort();
        int today = Today(sim.State);
        np.Factions = chosen.Select(i => old.TryGetValue(i, out var keep) ? keep : new FactionState
        {
            Faction = i,
            Satisfaction = 50,
            Influence = cat.Factions[i].Weight[np.Government],
            NextDemandDay = today + (int)(rng.NextDouble(0, p.DemandGapMonths[1]) * PoliticsModel.DaysPerMonth),
            Party = rng.Pick(cat.Factions[i].Parties),
        }).ToList();
        double sum = np.Factions.Sum(f => f.Influence);
        foreach (var f in np.Factions) f.Influence = sum > 0 ? 100 * f.Influence / sum : 100.0 / np.Factions.Count;
        np.Ruling = -1;
        np.Partner = -1;
        if (np.Leader.Faction >= 0) np.Ruling = np.Factions.FindIndex(f => f.Faction == np.Leader.Faction);
    }

    public static double AverageIdentity(GameState s, int nation)
    {
        double sum = 0, pop = 0;
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner != nation) continue;
            sum += pr.Identity * pr.Population;
            pop += pr.Population;
        }
        return pop > 0 ? sum / pop : 0;
    }

    public static double AverageSeparatism(GameState s, int nation)
    {
        double sum = 0, pop = 0;
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner != nation) continue;
            sum += pr.Separatism * pr.Population;
            pop += pr.Population;
        }
        return pop > 0 ? sum / pop : 0;
    }

    /// <summary>Schedules the next election (democracies) or clears it.</summary>
    public static void ScheduleElection(Simulation sim, NationState n, Rng rng, bool first = false)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var g = cat.Governments[n.Politics.Government];
        if (!g.Elections) { n.Politics.NextElectionDay = 0; return; }
        double years = first ? rng.NextDouble(0.1, g.TermYears[1]) : rng.NextInt(g.TermYears[0], g.TermYears[1] + 1);
        n.Politics.NextElectionDay = Today(sim.State) + Math.Max(30, (int)Math.Round(years * 365.25));
    }

    /// <summary>Changes the government type (coup, revolution, collapse, reform, settlement), with a new leader and factions.</summary>
    public static void ChangeGovernment(Simulation sim, NationState n, int government, int leaderFaction, string kind, string text, Rng rng)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var np = n.Politics;
        var s = sim.State;
        np.Government = government;
        var g = cat.Governments[government];
        np.MediaControl = g.Media;
        np.MonthsSinceChange = 0;
        np.RevolutionMonths = 0;
        np.CollapseMonths = 0;
        np.Plan.Clear();
        np.PlanEndDay = 0;
        np.Offsets.Clear();
        np.TransitionEndDay = g.Id == "transitional"
            ? Today(s) + (int)(rng.NextDouble(p.TransitionalSettleYears[0], p.TransitionalSettleYears[1]) * 365)
            : 0;
        n.Status = g.Id == "transitional" ? "transitional" : (n.Status == "transitional" ? "sovereign" : n.Status);
        np.Leader.Faction = leaderFaction;
        BuildFactions(sim, n, rng);
        ScheduleElection(sim, n, rng);
        NewLeader(sim, n, leaderFaction, rng);
        np.Ruling = leaderFaction >= 0 ? np.Factions.FindIndex(f => f.Faction == leaderFaction) : -1;
        if (g.Elections) foreach (var f in np.Factions) f.VoteShare = 0;
        // A regime installed by collapse, defeat, revolution or a victor gets time to consolidate before the army can move again.
        if (kind is "collapse" or "defeat" or "revolution" or "regime_change") np.CoupCooldown = p.CoupCooldownMonths;
        np.RegimeGrace = p.RegimeGraceMonths;
        s.Politics.ChangeYears.Add(s.Clock.Date.Year);
        Log(sim, n.Id, kind, text);
    }

    public static void Log(Simulation sim, int nation, string kind, string text)
    {
        var p = PoliticsParams.For(sim.Content);
        var w = sim.State.Politics;
        w.Events.Add(new PoliticalEvent { Day = Today(sim.State), Nation = nation, Kind = kind, Text = text });
        if (w.Events.Count > p.EventLog) w.Events.RemoveRange(0, w.Events.Count - p.EventLog);
    }
}
