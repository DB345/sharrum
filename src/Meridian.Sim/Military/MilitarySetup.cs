using Meridian.Sim.World;
using Meridian.Sim.Diplomacy;

namespace Meridian.Sim.Military;

/// <summary>1999 forces: every nation fields its land budget's worth of units and coastal nations their naval budget's worth of ships at home, in stacks on its threatened borders, and the wars already under way begin.</summary>
public static class MilitarySetup
{
    public static void Initialize(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        s.Military = new MilitaryWorld { BaseWorldPerCapita = MilitaryModel.WorldPerCapita(s), StartYear = s.Clock.Date.Year };
        var pcat = Politics.PoliticsCatalog.For(sim.Content);
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            SetSpending(sim, cat, pcat, n);
            n.Military = new NationMilitary { ManpowerMax = Math.Max(0, n.Economy.Working) * p.ManpowerShare };
            n.Military.Manpower = n.Military.ManpowerMax;
            MilitaryAiSystem.Recruit(sim, n, instant: true);
            MilitaryAiSystem.Organize(sim, n);
            var posts = MilitaryAiSystem.GuardPosts(sim, n);
            var armies = s.Military.Armies.Where(a => a.Owner == n.Id).OrderByDescending(a => a.Units.Count).ThenBy(a => a.Id).ToList();
            for (int i = 0; i < armies.Count && i < posts.Count; i++)
            {
                if (i >= Math.Ceiling(armies.Count * p.AiDefendBorderShare)) break;
                armies[i].Location = posts[i];
            }
            NavalAi.Build(sim, n, instant: true);
            AirAi.Build(sim, n, instant: true);
            double ci = MilitaryModel.CostIndex(p, s, n), ei = MilitaryModel.EquipmentCostIndex(p, s, n);
            n.Military.AirBudget = Air.AirBudget(p, n);
            n.Military.AirUpkeep = Air.AirUpkeep(cat, p, s, n, ei);
            n.Military.AirFunding = n.Military.AirUpkeep > 0 ? Math.Min(1, n.Military.AirBudget / n.Military.AirUpkeep) : 1;
            n.Military.NavyBudget = Naval.NavyBudget(p, n);
            n.Military.NavyUpkeep = Naval.NavyUpkeep(cat, p, s, n, ei);
            n.Military.NavyFunding = n.Military.NavyUpkeep > 0 ? Math.Min(1, n.Military.NavyBudget / n.Military.NavyUpkeep) : 1;
            n.Military.Budget = MilitaryModel.LandBudget(p, n, ci);
            n.Military.Upkeep = MilitaryModel.Upkeep(cat, p, s, n, ci);
            n.Military.Funding = n.Military.Upkeep > 0 ? Math.Min(1, n.Military.Budget / n.Military.Upkeep) : 1;
        }
        MilitaryModel.Touch(s);
        foreach (var w in cat.StartWars)
        {
            int a = s.Nations.FirstOrDefault(n => n.StartCountry > 0 && sim.Map.Country(n.StartCountry).RealRef == w.Attacker)?.Id ?? 0;
            int d = s.Nations.FirstOrDefault(n => n.StartCountry > 0 && sim.Map.Country(n.StartCountry).RealRef == w.Defender)?.Id ?? 0;
            if (a == 0 || d == 0 || MilitaryModel.AtWar(s, a, d)) continue;
            // Wars already under way: no declaration penalties, no new calls to arms.
            s.Military.Wars.Add(new WarState
            {
                Id = s.Military.NextWar++, Name = MilitaryActions.WarName(s, a, d), Attackers = { a }, Defenders = { d }, Cb = w.Cb, StartDay = s.Clock.Date.DayNumber,
                Goal = w.Cb == "claim" ? MilitaryModel.Claims(s, a, d) : new List<int>(),
            });
            s.Military.WarYears.Add(s.Clock.Date.Year);
            MilitaryModel.Touch(s);
            MilitaryActions.Log(sim, "war", a, d, $"The {s.Military.Wars[^1].Name} is under way.");
        }
        DiplomacyModel.Touch(s);
        // Air forces start on their first orders (fighters over home, or the front for wars under way).
        foreach (var n in s.Nations) if (n.Exists) AirAi.Orders(sim, n);
    }

    /// <summary>
    /// A listed nation starts at its 1999 military spending, and its AI keeps to it: the government's own military bias is
    /// divided out, with a seeded ±<c>spread</c> so seeds differ. Other nations keep the economy defaults.
    /// </summary>
    private static void SetSpending(Simulation sim, MilitaryCatalog cat, Politics.PoliticsCatalog pcat, NationState n)
    {
        if (n.StartCountry <= 0 || !cat.StartSpending.TryGetValue(sim.Map.Country(n.StartCountry).RealRef, out double share)) return;
        var e = n.Economy;
        double bias = Math.Max(0.5, Politics.PoliticsModel.TraitProduct(pcat, n.Politics, t => t.Military));
        double spread = MilitaryParams.For(sim.Content).StartSpendingSpread;
        var rng = sim.State.Rng.Derive(0x5EE0_0000UL + (ulong)n.Id);
        e.Military = share;
        e.AiMilitary = share / bias * (1 + spread * (2 * rng.NextDouble() - 1));
    }
}
