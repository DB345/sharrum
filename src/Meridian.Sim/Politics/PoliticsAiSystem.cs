using Meridian.Sim.Economy;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.Politics;

/// <summary>
/// Politics AI for every nation except the player's, every ai_politics.interval_months (staggered by id):
/// accepts demands from factions with enough influence (budget targets move through the economy AI; coal bans,
/// media and immigration change at once), opens the press as countries modernize, restricts immigration when
/// nationalists are strong, and lets rich autocracies reform into democracies now and then.
/// Plans for one-party states are chosen by <see cref="ChoosePlan"/>.
/// </summary>
public sealed class PoliticsAiSystem : ISimSystem
{
    public string Name => "politics_ai";

    public void OnDay(Simulation sim)
    {
        var p = PoliticsParams.For(sim.Content);
        foreach (var n in sim.Ai.Review(p.AiIntervalMonths))
        {
            Decide(sim, n);
        }
    }

    public static void Decide(Simulation sim, NationState n)
    {
        var s = sim.State;
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var np = n.Politics;
        var e = n.Economy;
        var g = cat.Governments[np.Government];
        int today = PoliticsActions.Today(s);

        // Demands from factions that matter, most influential first.
        Utility Support(double influence) => new(influence, p.AiAcceptInfluence, sim.Ai.Weight(n, np.Bias.Social, civic: true));
        foreach (var f in np.Factions.OrderByDescending(f => Support(f.Influence).Score).ThenBy(f => f.Faction))
        {
            if (f.Demand < 0 || Support(f.Influence).Score < 0) continue;
            var dd = cat.Demands[f.Demand];
            if (np.Offsets.Any(o => o.Kind == dd.Kind && o.UntilDay >= f.DemandDeadline)) continue;
            if (Accept(sim, n, dd, f.DemandDeadline + p.DemandEffectMonths * PoliticsModel.DaysPerMonth))
            {
                sim.Ai.Record(n.Id, "Politics", dd.Kind, "Faction influence against concession threshold", Support(f.Influence));
                break;
            }
        }

        // Modern democracies keep a free press.
        if (g.Elections && e.Modernization >= p.AiMediaFreeModernization && np.MediaControl > 0) np.MediaControl--;

        // Immigration follows the nationalists.
        var nat = np.Factions.FirstOrDefault(f => cat.Factions[f.Faction].Driver == "nationalist");
        if (nat is not null && nat.Influence >= p.AiImmigrationNationalist && nat.Satisfaction < 40 && np.ImmigrationPolicy < 2) np.ImmigrationPolicy++;
        else if (np.ImmigrationPolicy > 0 && (nat is null || nat.Satisfaction > 60) && e.Old / Math.Max(1, e.Population) > 0.2) np.ImmigrationPolicy--;

        // Rich autocracies and one-party states sometimes open up.
        if ((g.Id == "autocracy" || g.Id == "one_party") && e.Modernization >= p.AiReformDemocracyModernization
            && s.Clock.Date.Year - np.LastReformYear >= p.AiReformCooldownYears
            && s.Rng.Chance(p.AiReformDemocracyChance * p.AiIntervalMonths / 12.0)
            && PoliticsCommands.ReformBlocked(sim, n, cat.Government("democracy")) is null)
            PoliticsCommands.Reform(sim, n, cat.Government("democracy"));
    }

    /// <summary>Gives a faction what it asked for. Returns false when the AI will not (or cannot afford to).</summary>
    public static bool Accept(Simulation sim, NationState n, DemandDef d, int untilDay)
    {
        var p = PoliticsParams.For(sim.Content);
        var np = n.Politics;
        var e = n.Economy;
        bool broke = e.DefaultMonthsLeft > 0 || e.Austerity > 0;
        switch (d.Kind)
        {
            case "military": case "social": case "research": case "development": case "subsidy":
                if (broke && d.Amount > 0) return false;
                if (Math.Abs(d.Amount) > p.AiAcceptCostCap && d.Kind != "subsidy") return false;
                np.Offsets.Add(new PolicyOffset { Kind = d.Kind, Amount = d.Amount, UntilDay = untilDay });
                if (d.Kind == "subsidy") n.Energy.Subsidy = Math.Clamp(n.Energy.Subsidy + d.Amount, 0, 0.6);
                return true;
            case "tax":
                if (broke) return false;
                np.Offsets.Add(new PolicyOffset { Kind = "tax", Amount = d.Amount, UntilDay = untilDay });
                e.TaxRate = Math.Max(EconomyParams.For(sim.Content).TaxMin, e.TaxRate + d.Amount);
                return true;
            case "ban_coal":
                if (n.Economy.Modernization < 0.4) return false;
                np.CoalBan = true;
                var coal = EnergyCatalogLookup.For(sim.Content).Coal;
                if (coal >= 0 && coal < n.Energy.Policy.Length) n.Energy.Policy[coal] = 0;
                return true;
            case "immigration":
                np.ImmigrationPolicy = Math.Clamp(np.ImmigrationPolicy + (int)d.Amount, 0, 2);
                return true;
            case "media":
                var g = PoliticsCatalog.For(sim.Content).Governments[np.Government];
                if (d.Amount > 0 && g.Elections && (n.Economy.Modernization >= p.AiMediaFreeModernization || np.MediaControl >= 1)) return false;
                np.MediaControl = Math.Clamp(np.MediaControl + (int)d.Amount, 0, 2);
                return true;
        }
        return false;
    }

    /// <summary>Picks ai_politics.plan_count five-year plan targets that suit the nation, with some chance.</summary>
    public static List<int> ChoosePlan(Simulation sim, NationState n)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var e = n.Economy;
        var rng = sim.State.Rng;
        var scored = cat.PlanTargets.Select(t => (t.Index, Score: rng.NextDouble() + t.Kind switch
        {
            "development_growth" => 1 - e.Modernization,
            "manufacturing_growth" => e.Gdp > 0 ? 3 * e.Manufacturing / e.Gdp : 0,
            "gdp_growth" => 0.6,
            "techs_learned" => e.Modernization,
            "generation_growth" => n.Energy.Margin < 1.1 ? 0.8 : 0.2,
            "debt_cut" => e.DebtRatio > 0.6 ? 1 : 0,
            _ => 0.3,
        })).OrderByDescending(x => x.Score).ThenBy(x => x.Index).Take(p.AiPlanCount).Select(x => x.Index).ToList();
        return scored;
    }
}
