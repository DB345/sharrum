using System;
using System.Linq;
using Godot;
using Meridian.Sim;
using Meridian.Sim.Presentation;

namespace Meridian.Client.Ui;

public partial class AiOverlay : PanelContainer
{
    private readonly OptionButton _countries = new() { CustomMinimumSize = new(320, 0) };
    private readonly VBoxContainer _rows = new();
    private WorldSnapshot? _last;
    private int _nation;
    private Decision[] _shown = [];
    private int _shownNation;
    private bool _player;

    public override void _Ready()
    {
        var style = new StyleBoxFlat { BgColor = new Color("121a27"), BorderColor = new Color("57798c") };
        style.SetBorderWidthAll(1);
        style.SetContentMarginAll(16);
        AddThemeStyleboxOverride("panel", style);
        var body = new VBoxContainer();
        AddChild(body);
        var header = new HBoxContainer();
        body.AddChild(header);
        header.AddChild(new Label { Text = "STRATEGIC AI    /    Decision history      ", Modulate = new Color("f4cf76") });
        header.AddChild(_countries);
        _countries.ItemSelected += index => { _nation = _countries.GetItemId((int)index); Render(); };
        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var close = new Button { Text = "Close (F8)" };
        close.Pressed += Hide;
        header.AddChild(close);
        body.AddChild(new Label { Text = "Latest choice per area    ·    Scores compare alternatives within one decision", Modulate = new Color("91b4ca") });
        var scroll = new ScrollContainer { CustomMinimumSize = new(880, 425), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        body.AddChild(scroll);
        scroll.AddChild(_rows);
    }

    public void Update(WorldSnapshot snap, int select = 0)
    {
        if (_last == null || _last.Nations != snap.Nations || select > 0)
        {
            _countries.Clear();
            foreach (var n in snap.Nations.Where(n => n.Exists).OrderBy(n => n.Name, StringComparer.Ordinal))
                _countries.AddItem(n.Name, n.Id);
            int index = _countries.GetItemIndex(select > 0 ? select : _nation);
            _countries.Select(Math.Max(0, index));
            _nation = _countries.GetSelectedId();
        }
        else if (_last.Decisions == snap.Decisions && _last.PlayerNation == snap.PlayerNation) return;
        _last = snap;
        Render();
    }

    private void Render()
    {
        if (_last is not { } s) return;
        var choices = s.Decisions.Values.Where(x => x.Nation == _nation)
            .OrderByDescending(x => x.Date.DayNumber).ThenBy(x => x.Area, StringComparer.Ordinal).ToArray();
        if (_shownNation == _nation && _player == (_nation == s.PlayerNation) && choices.SequenceEqual(_shown)) return;
        _shownNation = _nation;
        _player = _nation == s.PlayerNation;
        _shown = choices;
        foreach (var child in _rows.GetChildren()) { _rows.RemoveChild(child); child.QueueFree(); }
        if (_player || choices.Length == 0)
        {
            _rows.AddChild(new Label { Text = _nation == s.PlayerNation ? "Player controlled" : "Waiting for the first AI review. Advance the calendar." });
            return;
        }
        foreach (var d in choices)
        {
            var v = d.Value;
            _rows.AddChild(new Label { Text = $"{d.Date}     {d.Area.ToUpperInvariant()}    ·    {d.Action}     /     {Math.Round(v.Score, 3) + 0d:0.###}",
                Modulate = new Color("93dcd4") });
            _rows.AddChild(new Label { Text = $"{d.Reason}    ·    Gain {v.Gain:0.###}   Risk {v.Risk:0.###}   Weight {v.Weight:0.###}   Opportunity {v.Opportunity:P0}",
                CustomMinimumSize = new(850, 0), AutowrapMode = TextServer.AutowrapMode.WordSmart });
            _rows.AddChild(new HSeparator());
        }
    }
}
