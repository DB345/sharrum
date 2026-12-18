using System;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

public partial class Main
{
    private bool _titleOpen, _inspectArmy;
    private PanelContainer _lowerStrip = null!, _unitCard = null!;
    private Control _cityStage = null!, _unitStage = null!;
    private Label _formation = null!, _readiness = null!, _location = null!;
    private readonly ProgressBar[] _meters = new ProgressBar[3];
    private Color? _lastInk;

    private void ApplyLivery(WorldSnapshot snap)
    {
        Color ink = snap.PlayerNation > 0 ? _map.PoliticalInk(snap.PlayerNation) : new Color("416889");
        if (_lastInk == ink) return;
        _lastInk = ink;
        var accent = ink.Lerp(UiTheme.Gold, 0.36f);
        var surface = new Color("091524").Lerp(ink.Darkened(0.52f), 0.47f);
        foreach (var strip in new PanelContainer[] { _topBar, _lowerStrip })
        {
            var style = UiTheme.Strip(strip == _topBar);
            style.BgColor = new Color(surface, 0.97f);
            style.BorderColor = accent;
            strip.AddThemeStyleboxOverride("panel", style);
        }
        var frame = UiTheme.Window(accent, 10);
        frame.BgColor = new Color(surface, 0.98f);
        frame.BorderColor = accent;
        _provincePanel.AddThemeStyleboxOverride("panel", frame);
        _unitCard.AddThemeStyleboxOverride("panel", frame);
        _provinceTitle.AddThemeColorOverride("font_color", ink.Lerp(Colors.White, 0.73f));
        UiTheme.SetLivery(ink);
    }

    private void ShowTitle(CanvasLayer game)
    {
        _titleOpen = true;
        game.Hide();
        var layer = new CanvasLayer { Layer = 20 };
        AddChild(layer);
        var shade = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Texture = new GradientTexture2D { Gradient = new Gradient {
                Colors = new[] { new Color("06111fff"), new Color("091523f5"), new Color("07142111") },
                Offsets = new float[] { 0, 0.32f, 1 } } }
        };
        layer.AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer();
        shade.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.LeftWide);
        center.OffsetRight = Mathf.Min(510, GetViewportRect().Size.X);
        var col = new VBoxContainer { CustomMinimumSize = new Vector2(338,0) };
        col.AddThemeConstantOverride("separation", 12);
        center.AddChild(col);
        var title = UiTheme.Title(new Label { Text = "M E R I D I A N" });
        title.AddThemeFontSizeOverride("font_size", 42);
        col.AddChild(title);
        col.AddChild(new Label { Text = "G R A N D   S T R A T E G Y      /      1999 – 2200" });
        col.AddChild(new HSeparator());
        void Enter()
        {
            _titleOpen = false;
            layer.QueueFree();
            game.Show();
        }
        Button Add(string name, Action action)
        {
            var b = new Button { Text = name, CustomMinimumSize = new Vector2(0,44) };
            b.Pressed += action;
            col.AddChild(b);
            return b;
        }
        Add("Begin campaign", () => { Enter(); MaybeStartTutorial(game); }).GrabFocus();
        Add("Load campaign & settings", () => { Enter(); OpenMenu(); });
        Add("Multiplayer", () => { Enter(); NetworkMenu(); });
        Add("Guided tour", () => { Enter(); StartTutorial(game); });
        Add("Exit", () => GetTree().Quit());
    }

    private static Control Stage(VBoxContainer col)
    {
        var stage = GD.Load<PackedScene>("res://scenes/Inspection.tscn").Instantiate<Control>();
        col.AddChild(stage);
        return stage;
    }

    private void BuildInspector(CanvasLayer layer)
    {
        _unitCard = new PanelContainer { Position = _provincePanel.Position, Visible = false };
        layer.AddChild(_unitCard);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(350, Mathf.Clamp(GetViewportRect().Size.Y - 204, 180, 540)) };
        _unitCard.AddChild(scroll);
        var col = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        scroll.AddChild(col);
        var header = new HBoxContainer();
        col.AddChild(header);
        _formation = UiTheme.Title(new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true });
        header.AddChild(_formation);
        var close = new Button { Text = "×", TooltipText = "Deselect army" };
        header.AddChild(close);
        close.Pressed += () => SelectArmy(0);
        _location = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        col.AddChild(_location);
        _unitStage = Stage(col);
        string[] names = { "Strength", "Morale", "Supply" };
        Color[] colors = { UiTheme.Blue, UiTheme.Green, UiTheme.Gold };
        for (int i = 0; i < 3; i++)
        {
            var line = new HBoxContainer();
            col.AddChild(line);
            line.AddChild(new Label { Text = names[i], CustomMinimumSize = new Vector2(94,0) });
            var bar = new ProgressBar { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            bar.AddThemeStyleboxOverride("fill", UiTheme.Box(colors[i].Darkened(0.34f), null, 3, 0, 0, 0));
            line.AddChild(bar);
            _meters[i] = bar;
        }
        _readiness = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        col.AddChild(_readiness);
        var orders = new Button { Text = "Composition & orders" };
        col.AddChild(orders);
        orders.Pressed += () => SelectArmy(_army);
    }

    private void InspectFormation(WorldSnapshot snap)
    {
        if (!_inspectArmy) return;
        var row = snap.PlayerMilitary?.Armies.FirstOrDefault(a => a.Id == _army);
        if (row == null) { SelectArmy(0); return; }
        var marker = _map.Contacts?.Armies.FirstOrDefault(a => a.Id == row.Id);
        _formation.Text = row.Name;
        string state = row.Retreating ? "Retreating" : row.InBattle ? "In battle" :
            row.AtSea ? "At sea" : row.Destination > 0 ? "Marching" : "Stationed";
        _location.Text = $"{row.LocationName}   ·   {state}";
        _unitStage.Visible = !row.AtSea;
        if (!row.AtSea)
            _unitStage.Call("inspect", marker?.Lead ?? "", row.Location, (int)(row.Strength * 3),
                _map.PoliticalInk(snap.PlayerNation), row.InBattle);
        _meters[0].Value = row.Strength * 100;
        _meters[1].Value = row.Morale * 100;
        _meters[2].Value = row.Supply * 100;
        _readiness.Text = $"{row.Units} units   ·   Attrition {row.Attrition.Total:0.0}% / month\n" +
            (row.SupplyCut ? "Supply cut off" : $"Supply limit {row.SupplyLimit:0.#}   ·   Local units {row.UnitsHere}") +
            "\n" + string.Join("   ·   ", row.Groups.Select(g => $"{g.Count} × {g.Type}"));
    }
}
