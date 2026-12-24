using System;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim.Commands;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

public partial class Main
{
#if MERIDIAN_UI_TESTS
    private Action<int>? _pickerProbe;
#endif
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
        var surface = new Control { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        shade.AddChild(surface);
        surface.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var hover = new Label { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        hover.AddThemeStyleboxOverride("normal", UiTheme.Box(new Color("071528ed"),UiTheme.Gold,3,1,5));
        surface.AddChild(hover);
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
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
        var picker = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        picker.AddThemeStyleboxOverride("panel", UiTheme.Window(UiTheme.Gold, 18));
        center.AddChild(picker);
        var choices = new VBoxContainer { CustomMinimumSize = new Vector2(320,0) };
        choices.AddThemeConstantOverride("separation", 9);
        picker.AddChild(choices);
        choices.AddChild(UiTheme.Title(new Label { Text = "C H O O S E   A   N A T I O N" }));
        var hint = new Label { Text = "Click a country   ·   Drag to pan   ·   Scroll to zoom" };
        hint.AddThemeFontSizeOverride("font_size",13);
        choices.AddChild(hint);
        var recommended = new HBoxContainer();
        choices.AddChild(recommended);
        var search = new LineEdit { PlaceholderText = "Find a country or island", ClearButtonEnabled = true };
        choices.AddChild(search);
        var list = new ItemList { CustomMinimumSize = new Vector2(0,96), Visible = false };
        choices.AddChild(list);
        var summary = new HBoxContainer();
        choices.AddChild(summary);
        var flag = new FlagView { CustomMinimumSize = new Vector2(72,48), Visible = false };
        summary.AddChild(flag);
        var detail = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        summary.AddChild(detail);
        var date = new Label { Text = "JANUARY 1999" };
        date.AddThemeColorOverride("font_color",UiTheme.Gold);
        choices.AddChild(date);
        var brief = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0,105) };
        choices.AddChild(brief);
        var nav = new HBoxContainer();
        choices.AddChild(nav);
        var world = new Button { Text = "World view", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var locate = new Button { Text = "Find capital", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        nav.AddChild(world);
        nav.AddChild(locate);
        var guide = new CheckBox { Text = "Guide my first year", FocusMode = Control.FocusModeEnum.None, ButtonPressed = !TutorialDone,
            TooltipText = "Three tasks chosen for this nation: fix a shortage, sign a treaty and pass a test of strength." };
        choices.AddChild(guide);
        var play = new Button { Text = "Start campaign", CustomMinimumSize = new Vector2(0,42) };
        choices.AddChild(play);
        var back = new Button { Text = "Back to main menu" };
        choices.AddChild(back);
        var countries = _snap!.Nations.Where(n => n.Exists && n.Provinces > 0 && n.Capital > 0)
            .OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        var byId = countries.ToDictionary(n => n.Id);
        NationSnapshot[] results = Array.Empty<NationSnapshot>();
        int selected = 0;
        void PositionMap(Vector2 point)
        {
            _camera.Position = point.Clamp(Vector2.Zero, new Vector2(_map.Geometry.Width, _map.Geometry.Height));
            _camera.ForceUpdateScroll();
        }
        void World()
        {
            var size = GetViewportRect().Size;
            float left = Mathf.Min(405, size.X * 0.45f);
            SetZoom(Mathf.Min((size.X-left)/_map.Geometry.Width,size.Y/_map.Geometry.Height));
            PositionMap(initialPosition - new Vector2(left / (2 * _camera.Zoom.X),0));
        }
        void Locate()
        {
            if (!byId.TryGetValue(selected, out var n)) return;
            SetZoom(n.Provinces <= 2 ? 6f : 1.9f);
            PositionMap(_map.ProvinceCentre(n.Capital) - new Vector2(198 / _camera.Zoom.X, 0));
        }
        void Select(int id)
        {
            if (!byId.TryGetValue(id, out var country)) return;
            selected = country.Id;
            _map.PreviewCountry(selected);
            _flags.Show(flag, country);
            flag.Show();
            var capital = _mapData.Province(country.Capital);
            detail.Text = $"{country.Name}  ·  ID {country.Id}\n{capital.Name}  ·  {country.Provinces:N0} " + (country.Provinces == 1 ? "province" : "provinces");
            string code = _mapData.Country(id).RealRef;
            var start = _starts.FirstOrDefault(x => x.Nation == code);
            date.Text = start is null ? "JANUARY 1999" : $"{start.Level.ToUpperInvariant()} START   ·   {start.Title}";
            brief.Text = start is null ? Briefing1999(code)
                : $"{start.Story}\n\nFirst steps\n" + string.Join("\n", start.Steps.Select((x, i) => $"{i + 1}. {x}"));
            var ink = _map.PoliticalInk(selected);
            play.AddThemeStyleboxOverride("normal", UiTheme.Box(ink.Darkened(0.55f), ink.Lerp(UiTheme.Gold, 0.4f)));
            play.Disabled = locate.Disabled = false;
            search.Clear();
            list.Hide();
            search.ReleaseFocus();
        }
        void Match(long index)
        {
            if (index < 0 || index >= results.Length) return;
            Select(results[(int)index].Id);
            Locate();
        }
        foreach (var start in _starts)
        {
            var country = countries.First(n => _mapData.Country(n.Id).RealRef == start.Nation);
            var b = new Button { Text = $"{start.Level}\n{country.Name}", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TooltipText = start.Title };
            b.AddThemeFontSizeOverride("font_size", 13);
            b.Pressed += () => { Select(country.Id); Locate(); };
            recommended.AddChild(b);
        }
        list.ItemSelected += Match;
        search.TextChanged += query =>
        {
            query = query.Trim();
            results = query.Length == 0 ? Array.Empty<NationSnapshot>() :
                countries.Where(n => n.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(n => n.Name.StartsWith(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            list.Clear();
            foreach (var n in results) list.AddItem(n.Name);
            if (query.Length != 0 && results.Length == 0) { list.AddItem("No matching countries"); list.SetItemDisabled(0,true); }
            list.Visible = query.Length != 0;
        };
        search.TextSubmitted += _ => Match(0);
        world.Pressed += World;
        locate.Pressed += Locate;
        MouseButton held = MouseButton.None;
        float distance = 0;
        int CountryAt(Vector2 screen)
        {
            int province = _map.ProvinceAt(_map.GetGlobalTransformWithCanvas().AffineInverse() * screen);
            return province > 0 ? _snap!.ProvinceOwner[province-1] : 0;
        }
        void ClearHover()
        {
            hover.Hide();
            _map.Hovered = 0;
        }
        surface.MouseExited += ClearHover;
        surface.GuiInput += input =>
        {
            if (input is InputEventMouseMotion motion)
            {
                if (held != MouseButton.None)
                {
                    distance += motion.Relative.Length();
                    if (distance >= 5) PositionMap(_camera.Position - motion.Relative / _camera.Zoom.X);
                    ClearHover();
                }
                else if (byId.TryGetValue(CountryAt(motion.Position), out var n))
                {
                    hover.Text = "  " + n.Name + "  ";
                    hover.ResetSize();
                    hover.Position = (motion.Position + new Vector2(14,16)).Clamp(Vector2.Zero, surface.Size - hover.Size);
                    hover.Show();
                }
                else ClearHover();
            }
            if (input is not InputEventMouseButton b) return;
            if (b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown && b.Pressed)
            {
                WheelZoom(b, b.Position - surface.Size/2);
                ClearHover();
            }
            else if (b.ButtonIndex is MouseButton.Left or MouseButton.Middle or MouseButton.Right)
            {
                if (b.Pressed) { held = b.ButtonIndex; distance = 0; ClearHover(); }
                else if (held == b.ButtonIndex)
                {
                    held = MouseButton.None;
                    if (distance < 5 && b.ButtonIndex == MouseButton.Left) Select(CountryAt(b.Position));
                }
            }
        };
        void ClosePicker()
        {
            _map.PreviewCountry(0);
            held = MouseButton.None;
            ClearHover();
            surface.Hide();
            picker.Hide();
            center.OffsetRight = Mathf.Min(510, GetViewportRect().Size.X);
        }
        play.Pressed += () =>
        {
            if (selected == 0) return;
            ClosePicker();
            Issue(new SetPlayerNationCommand { Nation = selected });
            if (guide.ButtonPressed) Issue(new Meridian.Sim.Ideas.FirstYearCommand { Nation = selected });
            SetZoom(4f);
            _camera.Position = _map.ProvinceCentre(_snap!.Nation(selected).Capital);
            Enter();
            if (guide.ButtonPressed) StartTutorial(game);
        };
        back.Pressed += () =>
        {
            ClosePicker();
            col.Show();
            sky.Show();
            SetZoom(initialZoom);
            PositionMap(initialPosition);
        };
        void ChooseCountry()
        {
            col.Hide();
            sky.Hide();
            surface.Show();
            center.OffsetRight = 405;
            picker.Show();
            search.Clear();
            list.Hide();
            selected = 0;
            flag.Hide();
            detail.Text = "No country selected";
            date.Text = "JANUARY 1999";
            brief.Text = "New here? Try one of the three recommended starts above. Or explore the map and choose a country to see its starting challenges. You can compare countries before committing.";
            play.Disabled = locate.Disabled = true;
            World();
        }
        Add("New campaign", ChooseCountry).GrabFocus();
        Add("Observe the world", Enter);
        Add("Load campaign & settings", () => { Enter(); OpenMenu(); });
        Add("Multiplayer", () => { Enter(); NetworkMenu(); });
        Add("Guided first year", () => { ChooseCountry(); guide.ButtonPressed = true; });
        Add("Exit", () => CloseClient());
        var version = new Label { Text = "ALPHA   /   " + ProjectSettings.GetSetting("application/config/version").AsString() };
        version.AddThemeColorOverride("font_color", UiTheme.Gold);
        col.AddChild(version);
#if MERIDIAN_UI_TESTS
        if (OS.GetCmdlineUserArgs().Contains("--capture-picker"))
        {
            ChooseCountry();
            // Drive the real picker through the viewport for the release screenshot.
            _pickerProbe = frame =>
            {
                var pt = GetViewportRect().Size * 0.65f;
                if (frame == 2) Click(pt,MouseButton.WheelUp);
                if (frame == 3)
                {
                    if (_camera.Zoom.X <= _minZoom) throw new InvalidOperationException("Picker zoom failed");
                    Input.ParseInputEvent(new InputEventMouseButton { Position = pt, ButtonIndex = MouseButton.Left, Pressed = true });
                }
                if (frame == 4)
                    Input.ParseInputEvent(new InputEventMouseMotion { Position = pt + new Vector2(62,0), Relative = new Vector2(62,0), ButtonMask = MouseButtonMask.Left });
                if (frame == 5) Input.ParseInputEvent(new InputEventMouseButton { Position = pt + new Vector2(62,0), ButtonIndex = MouseButton.Left, Pressed = false });
                if (frame == 6)
                {
                    if (selected != 0 || distance < 5) throw new InvalidOperationException("Picker drag failed");
                    search.Text = "France";
                    search.EmitSignal(LineEdit.SignalName.TextChanged, "France");
                    Match(0);
                }
                if (frame == 8)
                {
                    var point = _map.GetGlobalTransformWithCanvas() * _map.Geometry.Project(12.48,41.90);
                    Click(point);
                }
                if (frame == 12 && OS.GetCmdlineUserArgs().Contains("--capture-start"))
                    Click(ScreenRect(recommended.GetChild<Control>(recommended.GetChildCount() - 1)).GetCenter());
                if (frame == 15 && !_titleOpen && _snap?.PlayerNation == 84) GD.Print("Picker campaign started as Italy");
                if (frame == 11)
                {
                    if (selected != 84 || play.Disabled) throw new InvalidOperationException($"Map click selected {selected}");
                    GD.Print("Picker verified drag, zoom, search and map selection");
                    if (OS.GetCmdlineUserArgs().Contains("--capture-launch")) Click(ScreenRect(play).GetCenter());
                }
            };
        }
#endif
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
        _battleButton=new Button{Text="Open battle",Visible=false};
        _battleButton.Pressed+=()=>{
            var b=_map.Contacts?.Battles.FirstOrDefault(x=>x.AttackLine?.Armies.Contains(_army)==true || x.DefenseLine?.Armies.Contains(_army)==true);
            if(b!=null) EnterField(b.BattleId);
        };
        col.AddChild(_battleButton);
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
        _battleButton.Visible=row.InBattle;
        _formationLabel.Text = row.Name;
        string state = row.Retreating ? "Retreating" : row.InBattle ? "In battle" :
            row.AtSea ? "At sea" : row.Destination > 0 ? "Marching" : "Stationed";
        _location.Text = $"{row.LocationName}   ·   {state}";
        _unitStage.Visible = !row.AtSea;
        if (!row.AtSea)
        {
            _unitStage.Set("weather", row.Location > 0 ? (int)_map.SkyAt(row.Location) : 0);
            _unitStage.Call("activity", (row.Destination > 0 || row.Retreating) && !row.InBattle && !snap.Paused,
                _map.AnimateUnits && (!row.InBattle || !snap.Paused), _map.ShowWarEffects);
            _unitStage.Call("inspect", marker?.Lead ?? "", row.Location, (int)(row.Strength * 3),
                _map.PoliticalInk(snap.PlayerNation), row.InBattle);
        }
        _meters[0].Value = row.Strength * 100;
        _meters[1].Value = row.Morale * 100;
        _meters[2].Value = row.Supply * 100;
        _location.AddThemeColorOverride("font_color", row.InBattle || row.Retreating ? UiTheme.Amber : UiTheme.Text);
        _readiness.AddThemeColorOverride("font_color", row.SupplyCut ? UiTheme.Red : UiTheme.Text);
        _readiness.Text = $"{row.Units} units   ·   Attrition {row.Attrition.Total:0.0}% / month\n" +
            (row.SupplyCut ? "Supply cut off" : $"Supply limit {row.SupplyLimit:0.#}   ·   Local units {row.UnitsHere}") +
            "\n" + string.Join("   ·   ", row.Groups.Select(g => $"{g.Count} × {g.Type}"));
        if (row.InBattle && _map.Contacts?.Battles.FirstOrDefault(b => b.Province == row.Location) is { } fight)
        {
            _unitStage.Visible = false;
            _readiness.Text = $"BATTLE   ·   {fight.Hours} hours\n" +
                $"Attackers   {fight.AttackerUnits} units   ·   {fight.AttackerMorale:P0} morale\n" +
                $"Power {fight.AttackingPower:0.#}   ·   Roll {fight.AttackerDice}   ·   Lost {fight.AttackerLosses:0.00} units\n" +
                $"Defenders   {fight.DefenderUnits} units   ·   {fight.DefenderMorale:P0} morale\n" +
                $"Power {fight.DefendingPower:0.#}   ·   Roll {fight.DefenderDice}   ·   Lost {fight.DefenderLosses:0.00} units\n" +
                $"Retreat at {fight.BreakPoint:P0} morale. Power includes current modifiers and rolls. Losses count full-strength equivalents.\n\n" + _readiness.Text;
        }
    }
}
