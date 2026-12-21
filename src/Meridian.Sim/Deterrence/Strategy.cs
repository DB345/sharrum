using Meridian.Sim.Military;
using Meridian.Sim.Technology;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Deterrence;

/// <summary>Diplomatic protection, program access and spending shared by the AI and player orders.</summary>
public static class Strategy
{
    public static void Initialize(Simulation sim)
    {
        foreach (var tier in new[] { Tier.Minimal, Tier.Regional, Tier.Strategic })
        foreach (var code in sim.Content.Defines.GetStringList("deterrence." + tier.ToString().ToLowerInvariant()))
        {
            var n = sim.State.Nation(sim.Map.Countries.Single(c => c.RealRef == code).Id);
            if (!n.Exists) continue;
            if (n.Strategic.Tier != Tier.None) throw new InvalidDataException($"Duplicate starting power {code}");
            n.Strategic.Tier = tier;
        }
    }

    public static bool Gap(GameState s, NationState n) =>
        n.Strategic.Tier != Tier.None && n.Agency.GapUntil > s.Clock.Date.DayNumber;

    public static bool Protected(GameState s, int target, int against)
    {
        var n = s.Nation(target);
        return n.Strategic.Tier > s.Nation(against).Strategic.Defense && !Gap(s, n);
    }

    /// <summary>
    /// Extended deterrence: an ally or guarantor of <paramref name="target"/>, not allied with <paramref name="against"/>, whose arsenal
    /// <paramref name="against"/> cannot stop. The AI counts it as a strong reason not to attack, not as an absolute bar.
    /// </summary>
    public static bool Umbrella(GameState s, int target, int against)
    {
        foreach (var x in Diplomacy.DiplomacyModel.Allies(s, target))
            if (Covers(s, x, against)) return true;
        foreach (var t in s.Diplomacy.Treaties)
            if (t.Kind == "guarantee" && t.B == target && Covers(s, t.A, against)) return true;
        return false;
    }

    private static bool Covers(GameState s, int holder, int against)
        => holder != against && s.Nation(holder).Exists && !Diplomacy.DiplomacyModel.Allied(s, holder, against) && Protected(s, holder, against);

    public static int Duration(Simulation sim, Project project) =>
        sim.Content.Defines.GetInt(project == Project.Defense ? "deterrence.defense_months" : "deterrence.program_months");

    public static double Cost(Simulation sim, NationState n, string key) =>
        n.Economy.Gdp * sim.Content.Defines.GetDouble("deterrence." + key + "_share");

    /// <summary>Commit recurring costs before the economy settles its balance and borrows.
    /// A default freezes these commitments. A military cut below the upkeep bill suspends upkeep.</summary>
    public static void Allocate(Simulation sim, NationState n)
    {
        var st = n.Strategic;
        var e = n.Economy;
        e.SpendStrategic = 0;
        st.UpkeepPaid = false;
        st.FundedProject = Project.None;
        if (e.DefaultMonthsLeft > 0 || e.Gdp <= 0) return;
        if (st.Tier != Tier.None)
        {
            double bill = Cost(sim, n, "upkeep") * (int)st.Tier;
            if (e.Military * e.Gdp / 12 >= bill)
            {
                e.SpendStrategic = bill;
                st.UpkeepPaid = true;
            }
        }
        if (st.Project != Project.None && Requirements(sim, n, st.Project) == null)
        {
            e.SpendStrategic += Cost(sim, n, "program");
            st.FundedProject = st.Project;
        }
    }

    public static string? Requirements(Simulation sim, NationState n, Project project)
    {
        var cat = TechCatalog.For(sim.Content);
        int min = sim.Content.Defines.GetInt(project == Project.Defense ? "deterrence.defense_min" : "deterrence.branch_min");
        foreach (var branch in cat.Branches.Where(b => b.Id is "energy" or "military"))
            if (branch.Techs.Count(i => n.Tech.Known[i]) < min)
                return $"Requires {min} technologies in each of Energy and Military.";
        if (project == Project.Acquisition)
        {
            if (n.Military.Bombed > 0) return "Acquisition paused until industrial damage is repaired.";
            int good = GoodsCatalog.For(sim.Content).IndexOf("uranium");
            if (n.Trade.Production[good] + n.Trade.Imports[good] <= n.Trade.Exports[good])
                return "Requires uranium access through production or trade.";
        }
        return n.Economy.DefaultMonthsLeft > 0 || n.Economy.Gdp <= 0 ? "Funding suspended during default or lost output." : null;
    }

    public static string? Problem(Simulation sim, NationState n, Policy action)
    {
        var st = n.Strategic;
        int day = sim.State.Clock.Date.DayNumber;
        switch (action)
        {
            case Policy.Expand:
            case Policy.Defense:
                if (st.Project != Project.None) return "A project is already active.";
                if (action == Policy.Expand && st.TreatyUntil > day) return "Restricted by treaty.";
                if (action == Policy.Expand ? st.Tier == Tier.Strategic : st.Defense >= Tier.Regional)
                    return "Maximum tier reached.";
                return Requirements(sim, n, action == Policy.Expand ? Project.Acquisition : Project.Defense);
            case Policy.Cancel: return st.Project == Project.None ? "No active project." : null;
            case Policy.Repair:
                if (!Gap(sim.State, n) || n.Agency.GapUntil <= day + sim.Content.Defines.GetInt("deterrence.repair_days"))
                    return "No gap that can be shortened.";
                return n.Economy.Treasury < Cost(sim, n, "repair") ? "Insufficient funds." : null;
            case Policy.Treaty:
                if (st.Tier == Tier.None || st.TreatyUntil > day) return "No eligible tier reduction.";
                return sim.State.Military.Sanctions.Any(x => x.Target == n.Id) ? null : "No sanctions to lift.";
            default: return "Unknown policy.";
        }
    }

    public static void Halt(Simulation sim, NationState n)
    {
        if (n.Strategic.Project == Project.Acquisition)
        {
            n.Strategic.Project = Project.None;
            n.Strategic.Months = 0;
        }
        n.Strategic.TreatyUntil = sim.State.Clock.Date.DayNumber + sim.Content.Defines.GetInt("deterrence.treaty_days");
    }

    public static void Apply(Simulation sim, NationState n, Policy action)
    {
        var s = sim.State;
        var st = n.Strategic;
        switch (action)
        {
            case Policy.Expand: st.Project = Project.Acquisition; break;
            case Policy.Defense: st.Project = Project.Defense; break;
            case Policy.Cancel: st.Project = Project.None; st.Months = 0; break;
            case Policy.Repair:
                Meridian.Sim.Finance.Ledger.Post(n.Economy, "Deterrent upkeep", -(Cost(sim, n, "repair")));
                n.Agency.GapUntil = s.Clock.Date.DayNumber + sim.Content.Defines.GetInt("deterrence.repair_days");
                break;
            case Policy.Treaty:
                Halt(sim, n);
                st.Tier--;
                st.Treaties++;
                if (st.Tier == Tier.None) n.Agency.GapUntil = st.Arrears = 0;
                foreach (var x in s.Military.Sanctions.Where(x => x.Target == n.Id).ToArray())
                    Brakes.Lift(sim, x.By, x.Target, x.Kind);
                break;
        }
        s.Diplomacy.Revision++;
        s.EconomyRevision++;
        MilitaryActions.Log(sim, "deterrence", n.Id, 0, $"{n.Name} adopted a strategic policy: {action}.");
    }
}
