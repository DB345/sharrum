using Godot;
using Meridian.Sim;
using Meridian.Sim.Content;

namespace Meridian.Client;

/// <summary>
/// Phase 0 client shell: creates a simulation, advances it in real time with pause and speeds 1-5,
/// and shows the date through the read-only <see cref="ISimView"/>. No game logic lives here.
/// Command-line (after "--"): --seed N, --screenshot PATH, --quit-after-frames N.
/// </summary>
public partial class Main : Control
{
    private Simulation _sim = null!;
    private ISimView _view = null!;
    private Label _date = null!, _speed = null!, _status = null!;
    private double[] _speeds = Array.Empty<double>();
    private int _maxTicksPerFrame;
    private int _speedIndex = 1;   // 1..5
    private bool _paused = true;
    private double _accumulator;
    private string? _screenshotPath;
    private int _quitAfterFrames = -1;
    private int _frames;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        var contentDir = ProjectSettings.GlobalizePath("res://").TrimEnd('/') + "/../content";
        ContentDatabase content;
        try
        {
            content = ContentLoader.Load(contentDir);
        }
        catch (ContentValidationException ex)
        {
            GD.PushError(ex.Message);
            AddChild(new Label { Text = ex.Message, Position = new Vector2(16, 16) });
            return;
        }

        ulong seed = (ulong)content.Defines.GetInt("client.default_seed");
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--seed" && i + 1 < args.Length) seed = ulong.Parse(args[++i]);
            else if (args[i] == "--screenshot" && i + 1 < args.Length) _screenshotPath = args[++i];
            else if (args[i] == "--quit-after-frames" && i + 1 < args.Length) _quitAfterFrames = int.Parse(args[++i]);
            else if (args[i] == "--run") _paused = false;
        }

        _speeds = content.Defines.GetDoubleList("client.speed_days_per_second").ToArray();
        _maxTicksPerFrame = content.Defines.GetInt("client.max_ticks_per_frame");
        _sim = Simulation.NewGame(content, seed);
        _view = _sim.View;
        BuildUi(seed);
    }

    private void BuildUi(ulong seed)
    {
        var bg = new ColorRect { Color = new Color(0.10f, 0.13f, 0.18f) };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var bar = new PanelContainer();
        bar.SetAnchorsPreset(LayoutPreset.TopWide);
        AddChild(bar);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 32);
        bar.AddChild(row);
        row.AddChild(new Label { Text = "PROJECT MERIDIAN" });
        _date = new Label();
        _speed = new Label();
        row.AddChild(_date);
        row.AddChild(_speed);

        _status = new Label { Position = new Vector2(24, 64) };
        AddChild(_status);
        AddChild(new Label
        {
            Text = "Space: pause/resume   1-5: speed   (Phase 0 foundation build: no map yet)",
            Position = new Vector2(24, 680),
        });
        UpdateLabels();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key || _sim is null) return;
        if (key.Keycode == Key.Space) _paused = !_paused;
        else if (key.Keycode >= Key.Key1 && key.Keycode <= Key.Key5) _speedIndex = (int)(key.Keycode - Key.Key1) + 1;
        else return;
        UpdateLabels();
        GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        if (_sim is null) return;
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
            var img = GetViewport().GetTexture().GetImage();
            img.SavePng(_screenshotPath);
            GD.Print($"Screenshot saved: {_screenshotPath}");
        }
        if (_quitAfterFrames > 0 && _frames >= _quitAfterFrames) GetTree().Quit();
    }

    private void UpdateLabels()
    {
        _date.Text = _view.Date.ToString();
        _speed.Text = _paused ? "PAUSED" : $"Speed {_speedIndex}";
        _status.Text =
            $"Seed: {_view.Seed}\n" +
            $"Days elapsed: {_view.DaysElapsed}\n" +
            $"Campaign: {_view.StartDate} to {_view.EndDate}\n" +
            $"Heartbeat walk: {_view.GetVariable("heartbeat.walk"):F3}";
    }
}
