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
}

/// <summary>Scripted scenario for screenshots and playtests: a nation (0 = the scenario's choice) annexes most of three neighbours.</summary>
[Commands.CommandType("scenario.aggressor")]
public sealed class AggressorScenarioCommand : Commands.ICommand
{
    public int Nation { get; set; }

    public string? Validate(Simulation sim) => Nation == 0 || Diplomacy.DiplomacyActions.Valid(sim.State, Nation) ? null : "No such nation.";

    public void Apply(Simulation sim) => Scenarios.Aggressor(sim, Nation);
}
