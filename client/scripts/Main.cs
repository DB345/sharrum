using System;
using System.Globalization;
using System.Linq;
using Godot;
using Meridian.Sim;
using Meridian.Sim.Content;

namespace Meridian.Client;

/// <summary>
/// Client entry point: creates the simulation, the map view, the camera and the UI shell.
/// Advances the sim in real time (pause, speeds 1-5) and shows state through the read-only <see cref="ISimView"/>.
/// No game logic lives here. Command-line (after "--"): --seed N, --run, --mapmode political|terrain,
/// --select PROVINCE_ID, --center LON LAT, --zoom Z, --screenshot PATH, --quit-after-frames N.
/// </summary>
public partial class Main : Node2D
{
    private Simulation _sim = null!;
    private ISimView _view = null!;
    private Defines _defs = null!;
    private MapView _map = null!;
    private Camera2D _camera = null!;
    private Label _date = null!, _speed = null!, _status = null!;
    private PanelContainer _provincePanel = null!;
    private Label _provinceTitle = null!, _provinceBody = null!;
    private FlagView _flag = null!;
    private double[] _speeds = Array.Empty<double>();
    private int _maxTicksPerFrame;
    private int _speedIndex = 1;
    private bool _paused = true;
    private double _accumulator;
    private bool _dragging;
    private string? _screenshotPath;
    private int _quitAfterFrames = -1;
    private int _frames;
    private float _zoomStep, _minZoom, _maxZoom, _panSpeed;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        var root = ProjectSettings.GlobalizePath("res://").TrimEnd('/');
        var contentDir = root + "/../content";
        ContentDatabase content;
        MapGeometry geo;
        try
        {
            content = ContentLoader.Load(contentDir);
            geo = MapGeometry.Load(contentDir + "/map_geometry.bin.gz");
        }
        catch (Exception ex)
        {
            GD.PushError(ex.Message);
            var layer = new CanvasLayer();
            AddChild(layer);
            layer.AddChild(new Label { Text = ex.Message, Position = new Vector2(16, 16) });
            return;
        }
        _defs = content.Defines;

        ulong seed = (ulong)_defs.GetInt("client.default_seed");
        string mode = "political";
        int select = 0;
        Vector2? center = null;
        float? zoom = null;
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => args[++i];
            switch (args[i])
            {
                case "--seed": seed = ulong.Parse(Next(), CultureInfo.InvariantCulture); break;
                case "--screenshot": _screenshotPath = Next(); break;
                case "--quit-after-frames": _quitAfterFrames = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                case "--run": _paused = false; break;
                case "--mapmode": mode = Next(); break;
                case "--select": select = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                case "--center": center = geo.Project(double.Parse(Next(), CultureInfo.InvariantCulture), double.Parse(Next(), CultureInfo.InvariantCulture)); break;
                case "--zoom": zoom = float.Parse(Next(), CultureInfo.InvariantCulture); break;
            }
        }

        _speeds = _defs.GetDoubleList("client.speed_days_per_second").ToArray();
        _maxTicksPerFrame = _defs.GetInt("client.max_ticks_per_frame");
        _zoomStep = (float)_defs.GetDouble("client.map.zoom_step");
        _minZoom = (float)_defs.GetDouble("client.map.min_zoom");
        _maxZoom = (float)_defs.GetDouble("client.map.max_zoom");
        _panSpeed = (float)_defs.GetDouble("client.map.pan_speed_px");
        _sim = Simulation.NewGame(content, seed);
        _view = _sim.View;

        _map = new MapView();
        AddChild(_map);
        _map.Setup(_view, geo, _defs);
        if (mode == "terrain") _map.SetMode(MapMode.Terrain);

        _camera = new Camera2D { Position = center ?? new Vector2(geo.Width / 2, geo.Height / 2) };
        AddChild(_camera);
        _camera.MakeCurrent();
        var fit = GetViewportRect().Size.X / geo.Width;
        SetZoom(zoom ?? Mathf.Max(fit, _minZoom));

        BuildUi();
        if (select > 0) SelectProvince(select);
        UpdateLabels();
    }

    // ------------------------------------------------------------------ UI

    private void BuildUi()
    {
        var layer = new CanvasLayer();
        AddChild(layer);

        var bar = new PanelContainer();
        bar.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        layer.AddChild(bar);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 24);
        bar.AddChild(row);
        row.AddChild(new Label { Text = "  PROJECT MERIDIAN" });
        _date = new Label();
        _speed = new Label();
        row.AddChild(_date);
        row.AddChild(_speed);
        var political = new Button { Text = "Political (Q)", FocusMode = Control.FocusModeEnum.None };
        political.Pressed += () => _map.SetMode(MapMode.Political);
        var terrain = new Button { Text = "Terrain (E)", FocusMode = Control.FocusModeEnum.None };
        terrain.Pressed += () => _map.SetMode(MapMode.Terrain);
        row.AddChild(political);
        row.AddChild(terrain);
        _status = new Label();
        row.AddChild(_status);

        _provincePanel = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(320, 0) };
        _provincePanel.Position = new Vector2(GetViewportRect().Size.X - 340, 48);
        layer.AddChild(_provincePanel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        _provincePanel.AddChild(col);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 10);
        col.AddChild(head);
        _flag = new FlagView { CustomMinimumSize = new Vector2(60, 40) };
        head.AddChild(_flag);
        _provinceTitle = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(230, 0) };
        _provinceTitle.AddThemeFontSizeOverride("font_size", 20);
        head.AddChild(_provinceTitle);
        _provinceBody = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(300, 0) };
        col.AddChild(_provinceBody);

        var help = new Label
        {
            Text = "Drag (right/middle mouse) or WASD/arrows: pan    Wheel: zoom    Click: select    Esc: deselect    Space: pause    1-5: speed    Q/E: map mode",
            Position = new Vector2(12, GetViewportRect().Size.Y - 30),
        };
        layer.AddChild(help);
    }

    private void SelectProvince(int id)
    {
        _map.Selected = id;
        if (id == 0)
        {
            _provincePanel.Visible = false;
            return;
        }
        var m = _view.Map;
        var p = m.Province(id);
        var owner = _view.Nation(_view.ProvinceOwner(id));
        var controller = _view.ProvinceController(id);
        var area = m.Area(p.Area);
        var region = m.Region(area.Region);
        var continent = m.Continent(region.Continent);
        _provinceTitle.Text = p.Name;
        _flag.Flag = owner.Flag;
        var cores = string.Join(", ", _view.ProvinceCores(id).Select(c => _view.Nation(c).Name));
        _provinceBody.Text =
            $"Owner: {owner.Name}{(owner.Status == "transitional" ? " (transitional administration)" : "")}\n" +
            $"Controller: {_view.Nation(controller).Name}\n" +
            $"Cores: {cores}\n" +
            (owner.Capital == id ? "Capital of " + owner.Name + "\n" : "") +
            $"Terrain: {p.Terrain}   Climate: {p.Climate}   Elevation: {p.Elevation}\n" +
            $"Coastal: {(p.Coastal ? "yes, on " + string.Join(", ", p.SeaNeighbors.Select(z => m.SeaZone(z).Name)) : "no")}\n" +
            $"Size: {p.AreaKm2:N0} km²\n" +
            $"Area: {area.Name}\nRegion: {region.Name}\nContinent: {continent.Name}\n" +
            $"Neighbours: {p.Neighbors.Count} by land" + (p.Straits.Count > 0 ? $", {p.Straits.Count} across straits" : "");
        _provincePanel.Visible = true;
        _provincePanel.ResetSize();
    }

    private void UpdateLabels()
    {
        if (_view is null) return;
        _date.Text = _view.Date.ToString();
        _speed.Text = _paused ? "PAUSED" : $"Speed {_speedIndex}";
        int hovered = _map.Hovered;
        _status.Text = hovered != 0
            ? $"{_view.Map.Province(hovered).Name} ({_view.Nation(_view.ProvinceOwner(hovered)).Name})"
            : $"{_view.Map.Provinces.Count} provinces, {_view.NationCount} nations";
    }

    // ------------------------------------------------------------------ input & camera

    private void SetZoom(float z)
    {
        z = Mathf.Clamp(z, _minZoom, _maxZoom);
        _camera.Zoom = new Vector2(z, z);
        _map.OnZoomChanged();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_sim is null) return;
        switch (e)
        {
            case InputEventKey { Pressed: true, Echo: false } key:
                if (key.Keycode == Key.Space) _paused = !_paused;
                else if (key.Keycode >= Key.Key1 && key.Keycode <= Key.Key5) _speedIndex = (int)(key.Keycode - Key.Key1) + 1;
                else if (key.Keycode == Key.Q) _map.SetMode(MapMode.Political);
                else if (key.Keycode == Key.E) _map.SetMode(MapMode.Terrain);
                else if (key.Keycode == Key.Escape) SelectProvince(0);
                else return;
                UpdateLabels();
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton mb when mb.Pressed && (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown):
            {
                var before = GetGlobalMousePosition();
                SetZoom(_camera.Zoom.X * (mb.ButtonIndex == MouseButton.WheelUp ? _zoomStep : 1 / _zoomStep));
                _camera.Position += before - GetGlobalMousePosition();
                break;
            }
            case InputEventMouseButton mb when mb.ButtonIndex is MouseButton.Right or MouseButton.Middle:
                _dragging = mb.Pressed;
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }:
                SelectProvince(_map.ProvinceAt(GetGlobalMousePosition()));
                break;
            case InputEventMouseMotion motion:
                if (_dragging) _camera.Position -= motion.Relative / _camera.Zoom.X;
                _map.Hovered = _map.ProvinceAt(GetGlobalMousePosition());
                break;
        }
    }

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        var pan = Vector2.Zero;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) pan.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) pan.X += 1;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) pan.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) pan.Y += 1;
        if (pan != Vector2.Zero) _camera.Position += pan * _panSpeed * (float)delta / _camera.Zoom.X;
        var geo = _map.Geometry;
        _camera.Position = new Vector2(Mathf.Clamp(_camera.Position.X, 0, geo.Width), Mathf.Clamp(_camera.Position.Y, 0, geo.Height));

        if (!_paused && !_view.IsFinished)
        {
            _accumulator += delta * _speeds[_speedIndex - 1];
            int ticks = 0;
            while (_accumulator >= 1.0 && ticks < _maxTicksPerFrame && !_view.IsFinished)
            {
                _sim.Step();
                _accumulator -= 1.0;
                ticks++;
            }
            if (ticks == _maxTicksPerFrame) _accumulator = Math.Min(_accumulator, 1.0);
        }
        UpdateLabels();

        _frames++;
        if (_screenshotPath is not null && _frames == Math.Max(3, _quitAfterFrames - 1))
        {
            GetViewport().GetTexture().GetImage().SavePng(_screenshotPath);
            GD.Print($"Screenshot saved: {_screenshotPath}");
        }
        if (_quitAfterFrames > 0 && _frames >= _quitAfterFrames)
        {
            GD.Print($"FPS: {Engine.GetFramesPerSecond():F1}");
            GetTree().Quit();
        }
    }
}
