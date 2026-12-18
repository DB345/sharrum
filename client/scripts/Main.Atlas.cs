using System;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim.Commands;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

public partial class Main
{
    private bool _titleOpen, _inspectArmy;
    private PanelContainer _lowerStrip = null!, _unitCard = null!;
    private Control _cityStage = null!, _unitStage = null!;
    private Label _formationLabel = null!, _readiness = null!, _location = null!;
    private readonly ProgressBar[] _meters = new ProgressBar[3];
    private Color? _lastInk;

    private void ApplyLivery(WorldSnapshot snap)
    {
        Color ink = snap.PlayerNation > 0 ? _map.PoliticalInk(snap.PlayerNation) : new Color("416889");
        if (_lastInk == ink) return;
        _lastInk = ink;
        var accent = ink.Lerp(UiTheme.Gold, 0.67f);
        var surface = new Color("091524").Lerp(ink.Darkened(0.65f), 0.34f);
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
        _sound.Title = true;
        game.Hide();
        var layer = new CanvasLayer { Layer = 20 };
        AddChild(layer);
        var sky = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Texture = GD.Load<Texture2D>("res://art/dawn.webp"),
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://art/dawn.gdshader") }
        };
        layer.AddChild(sky);
        sky.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var shade = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Texture = new GradientTexture2D { Gradient = new Gradient {
                Colors = new[] { new Color("06111ff5"), new Color("091523a8"), new Color("07142100") },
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
            _sound.Title = false;
            layer.QueueFree();
            game.Show();
        }
        Button Add(string name, Action action)
        {
            var b = new Button { Text = name, CustomMinimumSize = new Vector2(0,44) };
            b.Alignment = HorizontalAlignment.Left;
            b.AddThemeStyleboxOverride("normal", UiTheme.Box(new Color("091623cc"), new Color("ac94586b"), 3, 1, 18, 7));
            b.AddThemeStyleboxOverride("hover", UiTheme.Box(new Color("21384aef"), UiTheme.Gold, 3, 1, 18, 7));
            b.AddThemeColorOverride("font_hover_color", UiTheme.Gold);
            b.Pressed += action;
            col.AddChild(b);
            return b;
        }
        var initialPosition = _camera.Position;
        var initialZoom = _camera.Zoom.X;
        var picker = new PanelContainer { Visible = false };
        picker.AddThemeStyleboxOverride("panel", UiTheme.Window(UiTheme.Gold, 18));
        center.AddChild(picker);
        var choices = new VBoxContainer { CustomMinimumSize = new Vector2(320,0) };
        choices.AddThemeConstantOverride("separation", 9);
        picker.AddChild(choices);
        choices.AddChild(UiTheme.Title(new Label { Text = "C H O O S E   A   N A T I O N" }));
        var search = new LineEdit { PlaceholderText = "Search countries", ClearButtonEnabled = true };
        choices.AddChild(search);
        var list = new ItemList { CustomMinimumSize = new Vector2(0, Mathf.Clamp(GetViewportRect().Size.Y - 385, 110, 315)) };
        choices.AddChild(list);
        var summary = new HBoxContainer();
        choices.AddChild(summary);
        var flag = new FlagView { CustomMinimumSize = new Vector2(72,48) };
        summary.AddChild(flag);
        var detail = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        summary.AddChild(detail);
        var play = new Button { Text = "Start campaign", CustomMinimumSize = new Vector2(0,42) };
        choices.AddChild(play);
        var back = new Button { Text = "Back to main menu" };
        choices.AddChild(back);
        var countries = _snap!.Nations.Where(n => n.Exists && n.Provinces > 0 && n.Capital > 0)
            .OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        NationSnapshot[] results = countries;
        int selected = 0;
        void Preview(long index)
        {
            if (index < 0 || index >= results.Length) return;
            var country = results[(int)index];
            selected = country.Id;
            _flags.Show(flag, country);
            flag.Show();
            var capital = _mapData.Province(country.Capital);
            detail.Text = $"{country.Name}  ·  {country.Provinces:N0} provinces\nCapital  {capital.Name}  ·  ID {country.Id}";
            var ink = _map.PoliticalInk(selected);
            play.AddThemeStyleboxOverride("normal", UiTheme.Box(ink.Darkened(0.55f), ink.Lerp(UiTheme.Gold, 0.4f)));
            play.Disabled = false;
            SetZoom(Mathf.Max(initialZoom * 4, 1.2f));
            _camera.Position = _map.ProvinceCentre(country.Capital) - new Vector2(185 / _camera.Zoom.X, 0);
            _map.Selected = country.Capital;
        }
        void Filter(string query)
        {
            results = countries.Where(n => n.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
            list.Clear();
            foreach (var n in results) list.AddItem(n.Name);
            if (results.Length > 0) { list.Select(0); Preview(0); return; }
            selected = 0;
            _map.Selected = 0;
            flag.Hide();
            detail.Text = "No matching countries";
            play.Disabled = true;
        }
        list.ItemSelected += Preview;
        search.TextChanged += Filter;
        play.Pressed += () =>
        {
            if (selected == 0) return;
            _map.Selected = 0;
            Issue(new SetPlayerNationCommand { Nation = selected });
            SetZoom(4f);
            _camera.Position = _map.ProvinceCentre(_snap!.Nation(selected).Capital);
            Enter();
        };
        back.Pressed += () =>
        {
            picker.Hide();
            col.Show();
            sky.Show();
            _map.Selected = 0;
            SetZoom(initialZoom);
            _camera.Position = initialPosition;
        };
        void ChooseCountry()
        {
            col.Hide();
            sky.Hide();
            picker.Show();
            Filter(search.Text);
            search.GrabFocus();
        }
        Add("New campaign", ChooseCountry).GrabFocus();
        Add("Observe the world", Enter);
        Add("Load campaign & settings", () => { Enter(); OpenMenu(); });
        Add("Multiplayer", () => { Enter(); NetworkMenu(); });
        Add("Guided tour", () => { Enter(); StartTutorial(game); });
        Add("Exit", () => GetTree().Quit());
        var version = new Label { Text = "ALPHA   /   " + ProjectSettings.GetSetting("application/config/version").AsString() };
        version.AddThemeColorOverride("font_color", UiTheme.Gold);
        col.AddChild(version);
        if (OS.GetCmdlineUserArgs().Contains("--capture-picker")) ChooseCountry();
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
        _formationLabel = UiTheme.Title(new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true });
        header.AddChild(_formationLabel);
        var close = new Button { Text = "×", TooltipText = "Deselect army" };
        header.AddChild(close);
        close.Pressed += () => SelectArmy(0);
        _location = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        col.AddChild(_location);
        _unitStage = Stage(col);
        col.AddChild(new HSeparator());
        string[] names = { "Strength", "Morale", "Supply" };
        Color[] colors = { UiTheme.Blue, UiTheme.Green, UiTheme.Gold };
        for (int i = 0; i < 3; i++)
        {
            var line = new HBoxContainer();
            col.AddChild(line);
            line.AddChild(new Label { Text = names[i], CustomMinimumSize = new Vector2(94,0) });
            var bar = new ProgressBar { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            bar.AddThemeStyleboxOverride("fill", UiTheme.Box(colors[i].Darkened(0.34f), null, 3, 0, 0, 0));
            string help = i == 0 ? "Average remaining strength across the units in this army." :
                i == 1 ? "Current morale relative to the formation’s maximum." :
                "Supply quality along this formation’s route. Low supply increases attrition.";
            Tooltips.Attach(bar, help);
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
        _formationLabel.Text = row.Name;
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
        _location.AddThemeColorOverride("font_color", row.InBattle || row.Retreating ? UiTheme.Amber : UiTheme.Text);
        _readiness.AddThemeColorOverride("font_color", row.SupplyCut ? UiTheme.Red : UiTheme.Text);
        _readiness.Text = $"{row.Units} units   ·   Attrition {row.Attrition.Total:0.0}% / month\n" +
            (row.SupplyCut ? "Supply cut off" : $"Supply limit {row.SupplyLimit:0.#}   ·   Local units {row.UnitsHere}") +
            "\n" + string.Join("   ·   ", row.Groups.Select(g => $"{g.Count} × {g.Type}"));
    }
}
