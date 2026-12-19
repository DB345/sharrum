using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;

namespace Meridian.Sim.Military;

/// <summary>Scripted situations for sanity checks.</summary>
public static class Scenarios
{
    /// <summary>
    /// A great power conquers three neighbours: the strongest of the five largest economies with at least three land neighbours takes
    /// every province but the capital from its three richest non-allied land neighbours on its continent, one peace deal each. Returns the aggressor.
    /// </summary>
    public static int Aggressor(Simulation sim, int nation = 0)
    {
        var s = sim.State;
        var land = DiplomacyActions.LandSet(sim);
        List<int> Neighbours(int n) => s.Nations.Where(o => o.Exists && o.Id != n && DiplomacyActions.Touching(land, n, o.Id) && !DiplomacyModel.Allied(s, n, o.Id)
                && DiplomacyActions.CountryOf(sim, o.Id).Continent == DiplomacyActions.CountryOf(sim, n).Continent)
            .OrderByDescending(o => o.Economy.Gdp).ThenBy(o => o.Id).Select(o => o.Id).ToList();
        var great = nation > 0 ? s.Nation(nation) : s.Nations.Where(n => n.Exists).OrderByDescending(n => n.Economy.Gdp).ThenBy(n => n.Id).Take(5)
            .Where(n => Neighbours(n.Id).Count >= 3).OrderByDescending(n => MilitaryModel.NationPower(sim, n.Id)).ThenBy(n => n.Id).First();
        foreach (int v in Neighbours(great.Id).Take(3))
        {
            var vn = s.Nation(v);
            var take = s.Provinces.Where(p => p.Owner == v && p.Id != vn.Capital).Select(p => p.Id).ToList();
            if (take.Count == 0) continue;
            MilitaryActions.Cede(sim, v, great.Id, take);
            MilitaryActions.Log(sim, "annexed", great.Id, v, $"{great.Name} annexes most of {vn.Name}.");
        }
        return great.Id;
    }

    /// <summary>
    /// War-torn: the province and its owner's provinces within two steps are ruined (worst at the centre), the centre is held by an
    /// enemy if the owner is at war, and two months of flight follow. The owner pays to rebuild. For screenshots of ruins and refugees.
    /// </summary>
    public static void WarTorn(Simulation sim, int province, bool closedBorders = false)
    {
        var s = sim.State;
        if (closedBorders) foreach (var n in s.Nations) if (n.Id != s.Province(province).Owner) n.Politics.ImmigrationPolicy = 2;
        var centre = s.Province(province);
        int owner = centre.Owner;
        var depth = new Dictionary<int, int> { [province] = 0 };
        var q = new Queue<int>();
        q.Enqueue(province);
        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            if (depth[cur] >= (closedBorders ? MilitaryParams.For(sim.Content).RefugeeSearch : 2)) continue;
            foreach (int nb in sim.Map.Province(cur).Neighbors)
                if (!depth.ContainsKey(nb) && s.Province(nb).Owner == owner) { depth[nb] = depth[cur] + 1; q.Enqueue(nb); }
        }
        foreach (var (id, d) in depth) s.Province(id).WarDamage = 0.5 / (1 + d);
        int enemy = s.Nations.Where(n => n.Exists && MilitaryModel.AtWar(s, owner, n.Id)).Select(n => n.Id).FirstOrDefault();
        if (enemy > 0) centre.Controller = enemy;
        s.Nation(owner).Military.Reconstruction = true;
        Meridian.Sim.Finance.Ledger.Post(s.Nation(owner).Economy, "Scenario grant", Math.Max(0, 100 - s.Nation(owner).Economy.Treasury));
        WarDamage.Monthly(sim);
        WarDamage.Monthly(sim);
        MilitaryModel.Touch(s);
    }
}

/// <summary>Scripted scenario for screenshots: ruins and refugees around a province.</summary>
[Commands.CommandType("scenario.war_torn")]
public sealed class WarTornScenarioCommand : Commands.ICommand
{
    public int Province { get; set; }
    /// <summary>Every other nation closes its borders, so the refugees are turned back.</summary>
    public bool ClosedBorders { get; set; }

    public string? Validate(Simulation sim) => Province >= 1 && Province <= sim.State.Provinces.Count && sim.State.Province(Province).Owner > 0 ? null : "No such province.";

    public void Apply(Simulation sim) => Scenarios.WarTorn(sim, Province, ClosedBorders);
}

/// <summary>Scripted scenario for screenshots and playtests: a nation (0 = the scenario's choice) annexes most of three neighbours.</summary>
[Commands.CommandType("scenario.aggressor")]
public sealed class AggressorScenarioCommand : Commands.ICommand
{
    public int Nation { get; set; }

    public string? Validate(Simulation sim) => Nation == 0 || Diplomacy.DiplomacyActions.Valid(sim.State, Nation) ? null : "No such nation.";

    public void Apply(Simulation sim) => Scenarios.Aggressor(sim, Nation);
}
