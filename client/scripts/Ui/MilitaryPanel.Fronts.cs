using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Godot;
using Meridian.Sim.Presentation;
using Meridian.Sim.Military;

namespace Meridian.Client.Ui;

/// <summary>The Fronts tab: armies share a stance and an objective against one enemy, and attack together.</summary>
public partial class MilitaryPanel
{
    private GridContainer _fronts = null!;
    private Label _frontText = null!;
    private GridContainer _newFronts = null!;
    private VBoxContainer _frontArmies = null!;
    private GridContainer _treaties = null!;
    private Label _emptyFront = null!;
    private int _front;

    /// <summary>The province selected on the map (0 = none), used as a front's objective.</summary>
    public System.Func<int>? ProvinceView;

    private static readonly (string Id, string Name, string Tip)[] StanceNames =
    {
        ("hold", "Hold", "Line the border and do not attack."),
        ("advance", "Advance", "Attack only with good odds. Armies too weak alone gather first and strike together."),
        ("push", "Push", "Accept even or slightly bad odds to keep moving."),
    };

    private void BuildFronts()
    {
        var box = Box("Fronts");
        Text(box).Text = "A front gives several armies one stance and one objective against a nation. They gather before a joint attack and spread out after it. " +
                         "Orders to a single army still work: moving it by hand takes it off its front.";
        _emptyFront = UiTheme.Empty(box, "No fronts established", "");
        _fronts = Grid(box, 6);
        _frontText = Text(box);
        _frontArmies = new VBoxContainer();
        box.AddChild(_frontArmies);
        box.AddChild(new Label { Text = "Open a front against:" });
        _newFronts = Grid(box, 4);
    }

    private static FrontCommand Change(int nation, FrontRow f, string? stance = null, int? objective = null, IEnumerable<int>? armies = null, bool close = false)
        => new() { Nation = nation, Front = f.Id, Stance = stance ?? f.Stance, Objective = objective ?? f.Objective, Armies = (armies ?? f.Armies).ToList(), Close = close };

    private void UpdateFronts(PlayerMilitary p)
    {
        int nation = p.Nation;
        Header(_fronts, "Against", "Stance", "Objective", "Armies", "Now", "");
        _fronts.Visible = p.Fronts.Length > 0;
        _emptyFront.GetParent<Control>().GetParent<Control>().Visible = !_fronts.Visible;
        if (p.Fronts.All(f => f.Id != _front)) _front = p.Fronts.Length > 0 ? p.Fronts[0].Id : 0;
        foreach (var f in p.Fronts)
        {
            var ff = f;
            Cell(_fronts, NationName(f.Enemy), f.Id == _front ? Gold : null);
            var stances = new HBoxContainer();
            foreach (var (id, name, tip) in StanceNames)
                Action(stances, id == f.Stance ? "• " + name : name, id == f.Stance ? "This is the current stance. " + tip : null, tip, () => Change(nation, ff, stance: id));
            _fronts.AddChild(stances);
            Cell(_fronts, f.ObjectiveName == "" ? "any" : f.ObjectiveName);
            Cell(_fronts, $"{f.Armies.Length} ({F(f.Power, "0.0")} vs {F(f.EnemyPower, "0.0")})", null, "Our power on this front against all the enemy's land power.");
            Cell(_fronts, f.Report);
            var row = new HBoxContainer();
            Plain(row, "Manage", "Choose this front's armies and objective below.", () => { _front = ff.Id; Refresh(); }, f.Id == _front);
            Action(row, "Close", null, "Close the front. Its armies stay where they are.", () => Change(nation, ff, close: true));
            _fronts.AddChild(row);
        }

        if (p.Fronts.FirstOrDefault(f => f.Id == _front) is { } sel)
        {
            _frontText.Text = $"Front against {NationName(sel.Enemy)}: tick the armies that serve on it.";
            int at = ProvinceView?.Invoke() ?? 0;
            var goal = new HBoxContainer();
            _frontArmies.AddChild(goal);
            Action(goal, at > 0 && _map is not null ? $"Make {_map.Province(at).Name} the objective" : "Set objective", at > 0 ? null : "Select a province on the map first.",
                "Armies favour the road to this province.", () => Change(nation, sel, objective: at));
            Action(goal, "No objective", sel.Objective == 0 ? "There is none." : null, "Take whatever is easiest.", () => Change(nation, sel, objective: 0));
            Action(goal, "All armies", null, "Every army of ours joins this front.", () => Change(nation, sel, armies: p.Armies.Where(a => !a.Guard).Select(a => a.Id)));
            var grid = Grid(_frontArmies, 3);
            foreach (var a in p.Armies.Where(a => !a.Guard))
            {
                int id = a.Id;
                bool on = sel.Armies.Contains(id);
                var box = new CheckBox { Text = $"{a.Name} ({a.Units}, {a.LocationName})", ButtonPressed = on, FocusMode = FocusModeEnum.None };
                box.Toggled += tick => CommandIssued?.Invoke(Change(nation, sel, armies: tick ? sel.Armies.Append(id) : sel.Armies.Where(x => x != id)));
                grid.AddChild(box);
            }
        }
        else _frontText.Text = "";

        var foes = p.Wars.SelectMany(w => w.Enemies).Concat(p.Targets.Where(t => t.ConflictProblem != "No shared land border.").OrderBy(t => t.Opinion).Select(t => t.Nation))
            .Distinct().Where(n => p.Fronts.All(f => f.Enemy != n)).Take(12).ToList();
        _emptyFront.Text = foes.Count == 0
            ? "No eligible neighbour or wartime opponent is available. Individual army orders still work."
            : "Choose a neighbour or opponent below. Unassigned field armies join automatically. Use Manage to set their objective.";
        if (foes.Count == 0) Cell(_newFronts, "No additional opponents available.");
        foreach (int foe in foes)
            Action(_newFronts, NationName(foe), null, "Open a front and give it every army that serves on no other front.", () => new FrontCommand
            {
                Nation = nation, Enemy = foe, Stance = p.Wars.Any(w => w.Enemies.Contains(foe)) ? "advance" : "hold",
                Armies = p.Armies.Where(a => !a.Guard && p.Fronts.All(f => !f.Armies.Contains(a.Id))).Select(a => a.Id).ToList(),
            });
    }

    private void UpdateTreaties(PlayerMilitary p)
    {
        Header(_treaties, "Obligation", "Between", "Until", "");
        if (p.Settlements.Length == 0) Cell(_treaties, "None.");
        foreach (var x in p.Settlements)
        {
            Cell(_treaties, x.Name, x.WeOwe ? Bad : Good, x.Detail == "" ? null : x.Detail);
            Cell(_treaties, x.WeOwe ? $"We owe {NationName(x.Other)}" : $"{NationName(x.Other)} owes us");
            Cell(_treaties, x.Until.ToString());
            if (x.WeOwe)
                Action(_treaties, "Repudiate", null, "Break the treaty now. They lose their truce with us, will be furious, and may come back.",
                    () => new BreakSettlementCommand { Nation = p.Nation, Target = x.Other, Kind = x.Kind });
            else Cell(_treaties, "");
        }
    }

    private void Refresh()
    {
        _p = null;
        if (_snap is not null) Update(_snap);
    }

    /// <summary>The after-action report as a tooltip: what favoured whom.</summary>
    private string AfterAction(WarHistoryRow h) => $"{h.Verdict}\nCause: {h.Cause}. {Plural(h.Battles, "battle")}; {NationName(h.Attacker)} lost {F(h.AttackerLosses / 1000, "0.0")}k, {NationName(h.Defender)} {F(h.DefenderLosses / 1000, "0.0")}k." +
        string.Concat(h.Factors.Where(f => System.Math.Abs(f.Share) >= 0.03).Select(f => $"\n{f.Name}: {F(System.Math.Abs(f.Share) * 100, "0")}% for {NationName(f.Share > 0 ? h.Attacker : h.Defender)}"));
}
