using System.Collections.Immutable;

namespace Meridian.Sim.Intelligence;

public sealed record OrderView(Mission Action, string Label, string Cost, string Odds, string Tip, string? Problem);
public sealed record IntelView(string Status, ImmutableArray<OrderView> Orders)
{
    public bool NetworkReady { get; init; }
    public static ImmutableDictionary<int, IntelView> Build(Simulation sim, int player)
    {
        var result = ImmutableDictionary.CreateBuilder<int, IntelView>();
        if (player <= 0) return result.ToImmutable();
        var s = sim.State;
        var a = s.Nation(player).Agency;
        string focus = a.Focus == 0 ? "idle" : s.Nation(a.Focus).Name;
        string group = a.Group is { } g ? $" • {g.Kind} in {sim.Map.Province(g.Province).Name}, {g.Units} units, {g.Funding} months" : "";
        // Most targets share exactly the same orders. Format each distinct row once per snapshot.
        var rows = new Dictionary<(Mission, bool, string?), OrderView>();
        var missions = Enum.GetValues<Mission>();
        // Before a network is ready, foreign orders are locked except for wartime aid.
        // At peace only the target's defense and our current focus affect the rows.
        var inactive = new Dictionary<(bool Defense, bool Focus), ImmutableArray<OrderView>>();
        var participants = s.Military.Wars.SelectMany(w => w.Attackers.Concat(w.Defenders)).ToHashSet();
        foreach (var n in s.Nations.Where(n => n.Exists && n.Id != player))
        {
            var desk = new Desk(sim, player, n.Id);
            string status = $"Network {desk.Months}/{desk.Required} • Focus: {focus}{group}";
            if (a.Claims.TryGetValue(n.Id, out int until) && until > s.Clock.Date.DayNumber) status += $" • Claim: {until - s.Clock.Date.DayNumber} days";
            if (n.Agency.GapUntil > s.Clock.Date.DayNumber)
                status += $" • Command disrupted for {n.Agency.GapUntil - s.Clock.Date.DayNumber} days";
            bool share = desk.Months < desk.Required && !participants.Contains(n.Id);
            var category = (n.Agency.Defense, a.Focus == n.Id);
            if (share && inactive.TryGetValue(category, out var shared))
            {
                result[n.Id] = new(status, shared);
                continue;
            }
            var orders = ImmutableArray.CreateBuilder<OrderView>(missions.Length);
            foreach (var m in missions)
            {
                string? problem = desk.Problem(m);
                var key = (m, n.Agency.Defense, problem);
                if (rows.TryGetValue(key, out var row))
                {
                    orders.Add(row);
                    continue;
                }
                string label = m switch
                {
                    Mission.Counterintelligence => a.Defense ? "Stop counterintelligence" : "Start counterintelligence",
                    Mission.Network => "Build network",
                    Mission.StandDown => "Pause network",
                    Mission.Fund => "Fund war effort",
                    Mission.Arms => "Supply arms",
                    Mission.DelayProgram => "Delay program",
                    Mission.NuclearCommand => "Disrupt command",
                    Mission.Election => "Back opposition",
                    Mission.Separatists => "Fund separatists",
                    Mission.Insurgents => "Fund insurgents",
                    Mission.Claim => "Fabricate claim",
                    Mission.CorporateSecrets => "Steal corporate secrets",
                    Mission.Industry => "Sabotage industry",
                    Mission.Coup => "Support coup",
                    Mission.StealTech => "Steal technology",
                    Mission.HirePmc => "Hire PMC",
                    _ => m.ToString()
                };
                string odds = m >= Mission.StealTech ? $"{desk.Success:P0} / {desk.Detection(m):P0}" : "";
                string cost = $"{desk.Cost(m):0.####} bn" + (m is Mission.Network or Mission.Counterintelligence ? "/mo" : "");
                string tip = m switch
                {
                    Mission.Network => "Build one network at a time. Other networks retain their progress.",
                    Mission.StandDown => "Suspend network spending. Existing progress is retained.",
                    Mission.Counterintelligence => "Reduce the success of hostile operations and increase exposure while funded.",
                    Mission.Fight => "Use a local garrison against the domestic movement.",
                    Mission.Negotiate => "Disband the domestic movement and reduce local separatism.",
                    Mission.HirePmc => "Hire contractors to fight the domestic movement.",
                    Mission.Fund => "Transfer the cost to the selected side without joining the war.",
                    Mission.Arms => "Reinforce their weakest division without joining the war.",
                    Mission.Volunteers => $"Transfer {sim.Content.Defines.GetInt("intelligence.volunteers")} reservists without joining the war.",
                    Mission.NuclearCommand => "Temporarily suspend deterrence. Exposure carries a severe diplomatic penalty.",
                    Mission.CorporateSecrets => "Take a share of the wealth of the largest company based here.",
                    Mission.Discredit => "Damage the government's legitimacy.",
                    Mission.Propaganda => "Reduce popular approval.",
                    Mission.Coup => "Undermine stability and legitimacy to increase coup risk.",
                    Mission.Industry => "Disrupt production in the capital until repairs are completed.",
                    _ => label
                };
                row = new(m, label, cost, odds, tip, problem);
                rows.Add(key, row);
                orders.Add(row);
            }
            var list = orders.MoveToImmutable();
            if (share) inactive[category] = list;
            result[n.Id] = new(status, list) { NetworkReady = desk.Months >= desk.Required };
        }
        return result.ToImmutable();
    }
}

/// <summary>A domestic movement (insurgents or separatists) on the map: whose country it fights in, where, and how strong.</summary>
public sealed record MovementMark(int Nation, int Province, string Kind, int Units);

/// <summary>
/// The intelligence map (player's view): network months per nation (indexed by nation id), the focus, counterintelligence,
/// claims we hold and claims held against us from exposed operations, nations whose nuclear command is disrupted, every
/// domestic movement, and our operation counters with the last target and report (so the client can flash new operations).
/// </summary>
public sealed record IntelMap(int Nation, int Focus, int Required, bool Defense, ImmutableArray<int> Network, ImmutableArray<int> Claims,
    ImmutableArray<int> ClaimedBy, ImmutableArray<int> Disrupted, ImmutableArray<MovementMark> Movements, int Operations, int Incidents, int LastTarget, string Report)
{
    public static IntelMap? Build(Simulation sim, int player)
    {
        var s = sim.State;
        int today = s.Clock.Date.DayNumber;
        var movements = s.Nations.Where(n => n.Exists && n.Agency.Group is { Units: > 0 })
            .Select(n => new MovementMark(n.Id, n.Agency.Group!.Province, n.Agency.Group.Kind, n.Agency.Group.Units)).ToImmutableArray();
        var disrupted = s.Nations.Where(n => n.Exists && n.Agency.GapUntil > today).Select(n => n.Id).ToImmutableArray();
        if (player <= 0)
            return new IntelMap(0, 0, 0, false, ImmutableArray<int>.Empty, ImmutableArray<int>.Empty, ImmutableArray<int>.Empty, disrupted, movements, 0, 0, 0, "");
        var a = s.Nation(player).Agency;
        var net = new int[s.Nations.Count + 1];
        foreach (var (k, v) in a.Networks) if (k > 0 && k < net.Length) net[k] = v;
        // Our claims come from fabrication; claims against us were left by our exposed operations (the target's agency holds them).
        var claims = a.Claims.Where(c => c.Value > today && s.Nation(c.Key).Agency.Claims.GetValueOrDefault(player) <= today).Select(c => c.Key).ToImmutableArray();
        var claimedBy = s.Nations.Where(n => n.Exists && n.Id != player && n.Agency.Claims.GetValueOrDefault(player) > today).Select(n => n.Id).ToImmutableArray();
        return new IntelMap(player, a.Focus, sim.Content.Defines.GetInt("intelligence.network_months"), a.Defense, ImmutableArray.Create(net), claims, claimedBy,
            disrupted, movements, a.Operations, a.Incidents, a.LastTarget, a.Report);
    }
}
