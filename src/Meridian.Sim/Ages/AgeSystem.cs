using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Politics;
using Meridian.Sim.Systems;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Ages;

/// <summary>Monthly: water, public failures of the algorithms, old quarrels over orbit, the AI's use of every age rule, and the century reviews.</summary>
public sealed class AgeSystem : ISimSystem
{
    public string Name => "ages";

    /// <summary>Remembers how the campaign began, for the reviews.</summary>
    public static void Initialize(Simulation sim)
    {
        var s = sim.State;
        if (s.Ages.StartRank.Count > 0 || !AgeCatalog.For(sim.Content).On) return;
        int i = 0;
        foreach (var n in s.Nations.Where(n => n.Exists).OrderByDescending(n => n.Economy.Gdp).ThenBy(n => n.Id))
        {
            s.Ages.StartRank[n.Id] = ++i;
            s.Ages.StartGdp[n.Id] = n.Economy.Gdp;
            s.Ages.StartOutput += n.Economy.Gdp;
        }
    }

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var cat = AgeCatalog.For(sim.Content);
        if (!cat.On || s.Tech.EraReached.Length == 0) return;
        Initialize(sim);
        int today = s.Clock.Date.DayNumber, month = s.Clock.Date.Month;
        s.Ages.Quarrels.RemoveAll(q => q.UntilDay <= today || !s.Nation(q.By).Exists || !s.Nation(q.Against).Exists);
        s.Ages.Stakes.RemoveAll(k => !s.Nation(k.Owner).Exists);
        var owned = WorldSetup.ProvincesByOwner(s);
        foreach (var n in s.Nations)
        {
            if (!n.Exists || n.Economy.Gdp <= 0) continue;
            var a = n.Age;
            if (n.Tech.Era >= AgeRules.Automation && a.AutomationDay == 0) a.AutomationDay = today;
            var regime = cat.Regimes[Math.Clamp(a.Regime, 0, cat.Regimes.Count - 1)];
            if (regime.Risk > 0 && s.Rng.Chance(1 - Math.Pow(1 - regime.Risk, 1 / 12.0))) Fail(sim, n, cat);
            if (a.Building > 0 && --a.Building == 0)
            {
                a.Works++;
                s.EconomyRevision++;
            }
            a.Water = a.AutomationDay == 0 ? 1 : AgeRules.WaterCoverage(sim, n, owned[n.Id]);
            a.WaterLoss = cat.Water.OutputLoss * (1 - a.Water);
            a.Legitimacy = regime.Legitimacy;
            a.Approval = regime.Approval - cat.Water.Approval * (1 - a.Water);
            if (!s.IsHuman(n.Id) && (n.Id + month) % 12 == 0) Decide(sim, n, cat);
        }
        if (month == 1 && cat.Reviews.Contains(s.Clock.Date.Year) && s.Ages.Reviews.All(r => r.Year != s.Clock.Date.Year)) s.Ages.Reviews.Add(Reviews.Write(sim));
    }

    private static void Fail(Simulation sim, NationState n, AgeCatalog cat)
    {
        n.Age.Failures++;
        n.Age.FailureDay = sim.State.Clock.Date.DayNumber;
        n.Politics.Legitimacy = Math.Max(0, n.Politics.Legitimacy - cat.FailureLegitimacy);
        string[] what = { "stopped the pensions of people who are alive", "closed the wrong hospitals", "accused thousands of families of fraud", "released a list of people it judged unreliable" };
        AgeRules.Log(sim, "failure", n.Id, 0, $"{n.Name}'s government system {what[sim.State.Rng.NextInt(what.Length)]}. Nobody could say who had decided it.");
    }

    // ---- The AI's year ----

    private static void Decide(Simulation sim, NationState n, AgeCatalog cat)
    {
        var s = sim.State;
        var e = n.Economy;
        bool sound = e.DefaultMonthsLeft == 0 && e.Austerity == 0 && (e.DebtRatio < 0.9 || e.Balance > 0);

        // Who decides: advice for most, the full step for governments with trust to spare, and back again when that is gone.
        if (n.Tech.Era >= AgeRules.Ai)
        {
            double trust = n.Politics.Legitimacy;
            int want = trust < 40 ? 0 : trust > 68 && n.Politics.MediaControl > 0 || trust > 78 ? 2 : trust < 58 && n.Age.Regime == 2 ? 1 : Math.Max(1, n.Age.Regime);
            if (want != n.Age.Regime && AgeRules.RegimeProblem(sim, n.Id, want) is null) AgeRules.SetRegime(sim, n.Id, want);
        }
        if (!sound) return;
        if (n.Age.Water < 0.92 && AgeRules.WorksProblem(sim, n.Id) is null) AgeRules.BuildWorks(sim, n.Id);
        Settle(sim, n, cat);
        Orbit(sim, n, cat);
    }

    private static void Orbit(Simulation sim, NationState n, AgeCatalog cat)
    {
        var s = sim.State;
        if (n.Tech.Era < AgeRules.Automation || AgeRules.Held(s, n.Id) >= AgeRules.OrbitLimit(sim, n.Id)) return;
        // The best free place is the kind that is nearest to running out.
        int kind = Enumerable.Range(0, cat.Stakes.Count).Where(i => AgeRules.ClaimProblem(sim, n.Id, cat.Stakes[i].Id) is null)
            .OrderBy(i => (double)AgeRules.Free(cat, s, i) / cat.Stakes[i].Count).ThenBy(i => i).DefaultIfEmpty(-1).First();
        if (kind >= 0)
        {
            if (s.Rng.Chance(cat.Orbit.AiClaim)) AgeRules.Claim(sim, n.Id, cat.Stakes[kind].Id);
            return;
        }
        if (!s.Rng.Chance(cat.Orbit.AiContest)) return;
        // Nothing free: take one from a nation we do not like and could match.
        foreach (var k in s.Ages.Stakes.Where(k => k.Owner != n.Id).OrderBy(k => DiplomacyModel.Opinion(sim, n.Id, k.Owner)).ThenBy(k => k.Owner).ThenBy(k => k.Kind, StringComparer.Ordinal).Take(6).ToList())
        {
            if (DiplomacyModel.Opinion(sim, n.Id, k.Owner) > 0 || AgeRules.ContestChance(sim, n.Id, k.Owner) < 0.35) continue;
            if (AgeRules.ContestProblem(sim, n.Id, k.Owner, k.Kind) is not null) continue;
            AgeRules.Contest(sim, n.Id, k.Owner, k.Kind);
            return;
        }
    }

    /// <summary>A nation whose coast has drowned looks for land its neighbours do not need.</summary>
    private static void Settle(Simulation sim, NationState n, AgeCatalog cat)
    {
        var s = sim.State;
        if (s.Climate.Stage < cat.Land.Stage || AgeRules.Lost(sim, n.Id) == 0 || n.Diplomacy.Influence < cat.Land.Influence || !s.Rng.Chance(cat.Land.AiChance)) return;
        var land = new SortedSet<int>();
        foreach (var x in s.Provinces) if (x.Owner == n.Id) foreach (int q in MilitaryModel.Neighbours(sim.Map, x.Id)) if (s.Province(q).Owner != n.Id) land.Add(q);
        foreach (int q in land.OrderBy(q => s.Province(q).Population / Math.Max(1, sim.Map.Province(q).AreaKm2)).ThenBy(q => q))
        {
            int owner = s.Province(q).Owner;
            // The player is asked by nobody: only AI neighbours sell to the AI.
            if (owner == 0 || s.IsHuman(owner) || AgeRules.LandPrice(sim, q) > 0.5 * n.Economy.Treasury || AgeRules.LandProblem(sim, n.Id, q) is not null) continue;
            AgeRules.BuyLand(sim, n.Id, q);
            return;
        }
    }
}
