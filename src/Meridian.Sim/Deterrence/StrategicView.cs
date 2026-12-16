using System.Collections.Immutable;
using Meridian.Sim.Core;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Deterrence;

public sealed record StrategicRow(int Nation, string Name, string Marker, string Tier, string Defense,
    string Status, string Project, bool Gap);
public sealed record PolicyOption(Policy Action, string Label, string Cost, string Detail, string? Problem);
public sealed record StrategicView(ImmutableArray<StrategicRow> Rows, ImmutableArray<PolicyOption> Options, string Summary)
{
    public static StrategicView Build(Simulation sim, int player)
    {
        var s = sim.State;
        var rows = ImmutableArray.CreateBuilder<StrategicRow>();
        var options = ImmutableArray.CreateBuilder<PolicyOption>();
        foreach (var n in s.Nations.Where(n => n.Exists))
        {
            var st = n.Strategic;
            if (n.Id != player && st.Tier == Tier.None && st.Project == Project.None && st.Defense == Tier.None &&
                st.TreatyUntil <= s.Clock.Date.DayNumber) continue;
            bool gap = Strategy.Gap(s, n);
            string status = gap ? $"Gap until {GameDate.FromDayNumber(n.Agency.GapUntil)}" :
                st.Tier == Tier.None ? "—" : player > 0 && n.Id != player && !Strategy.Protected(s, n.Id, player)
                    ? "Offset by defense" : "Active";
            string marker = gap ? "!" : st.Tier != Tier.None ? new string('I', (int)st.Tier) :
                st.Project != Project.None ? "+" : "";
            string project = st.Project == Project.None ? "—" :
                $"{st.Project}  {st.Months}/{Strategy.Duration(sim, st.Project)} mo";
            if (st.TreatyUntil > s.Clock.Date.DayNumber) status += $" • Treaty to {GameDate.FromDayNumber(st.TreatyUntil)}";
            rows.Add(new(n.Id, n.Name, marker, st.Tier.ToString(), st.Defense.ToString(), status, project, gap));
        }
        string summary = "Observer • public programs and deterrence status";
        if (player > 0 && s.Nation(player).Exists)
        {
            var me = s.Nation(player);
            var st = me.Strategic;
            var d = sim.Content.Defines;
            string projectCost = $"{Strategy.Cost(sim, me, "program"):0.####} bn/mo";
            summary = $"{me.Name}   •   {st.Tier}   •   Upkeep {Strategy.Cost(sim, me, "upkeep") * (int)st.Tier:0.####} bn/mo   •   Arrears {st.Arrears}/{d.GetInt("deterrence.arrears_months")} mo";
            if (st.Project != Project.None && Strategy.Requirements(sim, me, st.Project) is { } reason)
                summary += $"\nProject paused. {reason}";
            void Add(Policy action, string label, string cost, string detail) =>
                options.Add(new(action, label, cost, detail, Strategy.Problem(sim, me, action)));
            Add(Policy.Expand, "Advance tier", projectCost, $"{Strategy.Duration(sim, Project.Acquisition)} funded months • public program");
            Add(Policy.Defense, "Missile defense", projectCost, $"{Strategy.Duration(sim, Project.Defense)} funded months • offset one more tier");
            Add(Policy.Cancel, "Cancel project", "—", "Discard all progress on the current project");
            Add(Policy.Repair, "Restore status", $"{Strategy.Cost(sim, me, "repair"):0.####} bn", $"Shorten the gap to {d.GetInt("deterrence.repair_days")} days");
            Add(Policy.Treaty, "Arms treaty", "One tier", $"Lift sanctions • freeze acquisition for {d.GetInt("deterrence.treaty_days")} days");
        }
        return new(rows.ToImmutable(), options.ToImmutable(), summary);
    }

    public static IEnumerable<Alert> Alerts(GameState s, int? viewer = null)
    {
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            if (Strategy.Gap(s, n))
                yield return new Alert($"gap.{n.Id}", n.Id == (viewer ?? s.PlayerNation) ? AlertSeverity.Danger : AlertSeverity.Warning,
                    $"Deterrence gap • {n.Name}", $"Protection suspended until {GameDate.FromDayNumber(n.Agency.GapUntil)}.",
                    TargetProvince: n.Capital, TargetNation: n.Id);
            if (n.Strategic.LastEventUntil > s.Clock.Date.DayNumber)
                yield return new Alert($"loose.{n.Id}", AlertSeverity.Danger, $"Loose arsenal crisis • {n.Name}",
                    "Political instability has damaged legitimacy.", TargetNation: n.Id);
        }
    }
}
