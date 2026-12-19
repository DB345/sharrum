using Meridian.Sim.Systems;
using Meridian.Sim.World;
using Meridian.Sim.Military;

namespace Meridian.Sim.Intelligence;

/// <summary>Monthly agency budgets, local movements and rival operations.</summary>
public sealed class IntelligenceSystem : ISimSystem
{
    public string Name => "intelligence";
    private static readonly Mission[] Operations = Enum.GetValues<Mission>()
        .Where(m => m >= Mission.StealTech && m is not (Mission.NuclearCommand or Mission.DelayProgram)).ToArray();

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var rules = IntelligenceParams.For(sim.Content);
        int today = s.Clock.Date.DayNumber;
        int month = s.Clock.Date.Year * 12 + s.Clock.Date.Month;
        int interval = rules.AiMonths;
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            var a = n.Agency;
            foreach (var id in a.Claims.Where(k => k.Value <= today).Select(k => k.Key).ToArray()) a.Claims.Remove(id);
            if (a.GapUntil <= today) a.GapUntil = 0;
            if (a.Focus != 0 && !s.Nation(a.Focus).Exists) a.Focus = 0;
            if (!s.IsHuman(n.Id) && (month + n.Id) % interval == 0) Decide(sim, n);
            bool Pay(double share)
            {
                double cost = n.Economy.Gdp * share;
                if (n.Economy.Treasury < cost) return false;
                Meridian.Sim.Finance.Ledger.Post(n.Economy, "Intelligence operations", -(cost));
                return true;
            }
            if (a.Defense && !Pay(rules.DefenseShare)) a.Defense = false;
            if (a.Focus != 0 && Pay(rules.AgencyShare))
                a.Networks[a.Focus] = Math.Min(rules.NetworkMonths, a.Networks.GetValueOrDefault(a.Focus) + 1);
        }
        Movements(sim);
    }

    private static void Decide(Simulation sim, NationState n)
    {
        var s = sim.State;
        var rules = IntelligenceParams.For(sim.Content);
        var a = n.Agency;
        a.Defense = n.Economy.Treasury > 0;
        int rival = 0;
        Utility priority = default;
        foreach (int id in n.Rivals)
        {
            var target = s.Nation(id);
            if (!target.Exists || target.Capital <= 0) continue;
            var value = sim.Ai.Foreign(n, target, 1 + (double)a.Networks.GetValueOrDefault(id) / rules.NetworkMonths);
            if (value.Score > priority.Score) { priority = value; rival = id; }
        }
        var desk = new Desk(sim, n.Id, rival == 0 ? n.Id : rival);
        if (a.Group != null)
        {
            var response = desk.Problem(Mission.Fight) == null ? Mission.Fight :
                a.Group.Kind == "Separatists" ? Mission.Negotiate : Mission.HirePmc;
            if (desk.Problem(response) == null) desk.Execute(response);
        }
        a.Focus = rival;
        if (rival == 0) return;
        sim.Ai.Record(n.Id, "Intelligence", $"Focus on {s.Nation(rival).Name}", "Network maturity and rival vulnerability", priority);
        foreach (var w in s.Military.Wars)
        {
            if (!w.Involves(rival) || w.Involves(n.Id)) continue;
            var aid = new Desk(sim, n.Id, w.Side(rival) > 0 ? w.DefenderLeader : w.AttackerLeader);
            var mission = s.Rng.NextInt(2) == 0 ? Mission.Volunteers : Mission.Arms;
            if (aid.Problem(mission) != null) mission = Mission.Fund;
            if (aid.Problem(mission) == null && priority.Score > 0)
            {
                aid.Execute(mission);
                sim.Ai.Record(n.Id, "Proxy", mission.ToString(), $"Oppose {s.Nation(rival).Name} indirectly", priority);
            }
            break;
        }
        if (desk.Months < desk.Required) return;
        var op = s.Province(s.Nation(rival).Capital).Separatism >= rules.Unrest
            ? Mission.Separatists : Operations[s.Rng.NextInt(Operations.Length)];
        if (desk.Problem(Mission.DelayProgram) == null) op = Mission.DelayProgram;
        else if (op == Mission.Industry && desk.Problem(Mission.NuclearCommand) == null) op = Mission.NuclearCommand;
        if (desk.Problem(op) != null) op = Mission.Propaganda;
        if (desk.Problem(op) == null)
        {
            desk.Execute(op);
            sim.Ai.Record(n.Id, "Intelligence", op.ToString(), $"Network ready in {s.Nation(rival).Name}", priority);
        }
    }

    private static void Movements(Simulation sim)
    {
        var s = sim.State;
        var rules = IntelligenceParams.For(sim.Content);
        double unrest = rules.Unrest, collapse = rules.Collapse, pressure = rules.Pressure;
        foreach (var n in s.Nations)
        {
            if (n.Agency.Group is not { } g) continue;
            var province = s.Province(g.Province);
            if (province.Owner != n.Id || --g.Funding <= 0) { n.Agency.Group = null; continue; }
            province.Insurgent = true;
            double impact = pressure * g.Units;
            switch (g.Kind)
            {
                case "Separatists": province.Separatism = Math.Min(100, province.Separatism + impact); break;
                case "Cartel": Meridian.Sim.Finance.Ledger.Post(n.Economy, "Covert losses", -(Math.Max(0, n.Economy.Treasury) * impact / 100)); break;
                case "Terror network": n.Politics.Approval = Math.Max(0, n.Politics.Approval - impact); break;
                default: n.Politics.Legitimacy = Math.Max(0, n.Politics.Legitimacy - impact); break;
            }
        }
        foreach (var p in s.Provinces)
        {
            if (p.Owner == 0) continue;
            var n = s.Nation(p.Owner);
            if (n.Agency.Group != null) continue;
            string? kind = p.Unrecognized ? "Insurgents" : p.Separatism >= unrest ? "Separatists" :
                n.Politics.Legitimacy < collapse && p.Id == n.Capital ? "Terror network" :
                n.Politics.Approval < collapse && p.Id == n.Capital ? "Cartel" : null;
            if (kind == null || !s.Rng.Chance(rules.Spawn)) continue;
            n.Agency.Group = new Movement { Kind = kind, Province = p.Id, Funding = rules.Funding, Units = rules.Units };
        }
    }
}
