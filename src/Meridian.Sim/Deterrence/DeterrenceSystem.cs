using Meridian.Sim.Military;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.Deterrence;

/// <summary>Monthly strategic spending and decisions. Timed restrictions expire on their exact day.</summary>
public sealed class DeterrenceSystem : ISimSystem
{
    public string Name => "deterrence";

    public void Initialize(Simulation sim) => sim.Events.Subscribe<Core.DayStartedEvent>(_ => Expire(sim));

    private static void Expire(Simulation sim)
    {
        var s = sim.State;
        int today = s.Clock.Date.DayNumber;
        foreach (var n in s.Nations)
        {
            if (n.Agency.GapUntil != today && n.Strategic.TreatyUntil != today && n.Strategic.LastEventUntil != today) continue;
            if (n.Agency.GapUntil == today) n.Agency.GapUntil = 0;
            if (n.Strategic.TreatyUntil == today) n.Strategic.TreatyUntil = 0;
            if (n.Strategic.LastEventUntil == today) n.Strategic.LastEventUntil = 0;
            s.EconomyRevision++;
        }
    }

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        int month = s.Clock.Date.Year * 12 + s.Clock.Date.Month;
        int interval = sim.Content.Defines.GetInt("deterrence.ai_interval");
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            if (n.Strategic.Tier != Tier.None) Maintain(sim, n);
            if (n.Id != s.PlayerNation) Decide(sim, n, (month + n.Id) % interval == 0);
            var st = n.Strategic;
            if (st.Project == Project.None || st.FundedProject != st.Project) continue;
            if (++st.Months < Strategy.Duration(sim, st.Project)) continue;
            if (st.Project == Project.Acquisition) st.Tier++;
            else st.Defense++;
            MilitaryActions.Log(sim, Name, n.Id, 0, $"{n.Name} completed its {st.Project} program.");
            st.Completed++;
            st.Project = Project.None;
            st.Months = 0;
        }
    }

    private static void Maintain(Simulation sim, NationState n)
    {
        var s = sim.State;
        var st = n.Strategic;
        var d = sim.Content.Defines;
        int today = s.Clock.Date.DayNumber;
        if (st.UpkeepPaid)
        {
            st.Arrears = Math.Max(0, st.Arrears - 1);
        }
        else if (++st.Arrears >= d.GetInt("deterrence.arrears_months"))
        {
            st.Tier--;
            st.Arrears = 0;
            MilitaryActions.Log(sim, "deterrence", n.Id, 0, $"{n.Name} lost a tier through underfunding.");
            if (st.Tier == Tier.None) { n.Agency.GapUntil = 0; return; }
        }

        bool unstable = n.Economy.Stability <= -3 || n.Politics.CoupCooldown > 0 ||
            n.Status == "transitional" || (n.Agency.Group?.Kind == "Separatists" && MilitaryModel.AtWar(s, n.Id));
        if (unstable && !st.Unstable)
        {
            int until = today + d.GetInt("deterrence.collapse_days");
            n.Agency.GapUntil = Math.Max(n.Agency.GapUntil, until);
            if (s.Rng.Chance(d.GetDouble("deterrence.loose_chance")))
            {
                st.LooseEvents++;
                st.LastEventUntil = until;
                n.Politics.Legitimacy = Math.Max(0, n.Politics.Legitimacy - d.GetDouble("deterrence.loose_loss"));
                MilitaryActions.Log(sim, "loose_nukes", n.Id, 0, $"A loose arsenal crisis undermines confidence in {n.Name}.");
            }
        }
        st.Unstable = unstable;
    }

    private static void Decide(Simulation sim, NationState n, bool review)
    {
        var s = sim.State;
        bool Can(Policy policy) => Strategy.Problem(sim, n, policy) == null;
        if (Strategy.Gap(s, n) && Can(Policy.Repair)) Strategy.Apply(sim, n, Policy.Repair);
        if (!review) return;
        var st = n.Strategic;
        if (st.Arrears > 0 && Can(Policy.Treaty)) { Strategy.Apply(sim, n, Policy.Treaty); return; }
        if (st.Project != Project.None || n.Economy.Gdp < sim.Content.Defines.GetDouble("deterrence.ai_min_gdp")) return;
        var rival = n.Rivals.Select(s.Nation).FirstOrDefault(x => x.Exists &&
            (x.Strategic.Tier > Tier.None || x.Strategic.Project == Project.Acquisition));
        if (rival == null) return;
        if (rival.Strategic.Project == Project.Acquisition && Brakes.ImposeProblem(sim, n.Id, rival.Id, "embargo") == null)
            Brakes.Impose(sim, n.Id, rival.Id, "embargo");
        var expand = new Utility((int)rival.Strategic.Tier - (int)st.Tier, Weight: sim.Ai.Weight(n, n.Politics.Bias.Military));
        var defend = new Utility((int)rival.Strategic.Tier - (int)st.Defense);
        bool upgrade = expand.Score > 0 && Can(Policy.Expand);
        if (defend.Score > 0 && (!upgrade || defend.Score > expand.Score) && Can(Policy.Defense)) upgrade = false;
        else if (!upgrade) return;
        var choice = upgrade ? Policy.Expand : Policy.Defense;
        Strategy.Apply(sim, n, choice);
        sim.Ai.Record(n.Id, "Deterrence", choice.ToString(), $"Capability gap with {rival.Name}", upgrade ? expand : defend);
    }
}
