using System;
using Godot;

namespace Meridian.Client.Ui;

/// <summary>
/// Performance readout (F3): frame rate, frame time, simulated days per second, draw calls and memory.
/// Days per second is measured over the last second from the snapshot date, so it shows what this PC actually achieves.
/// </summary>
public partial class PerfOverlay : PanelContainer
{
    private readonly Func<int> _day;
    private readonly Label _text = new();
    private double _acc, _worstFrame;
    private int _lastDay = -1;
    private double _daysPerSecond;

    public PerfOverlay(Func<int> currentDayNumber)
    {
        _day = currentDayNumber;
        MouseFilter = MouseFilterEnum.Ignore;
        var style = new StyleBoxFlat { BgColor = UiTheme.PerfOverlayBlue8Alpha82, ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 4, ContentMarginBottom = 4 };
        style.SetCornerRadiusAll(4);
        AddThemeStyleboxOverride("panel", style);
        _text.AddThemeFontSizeOverride("font_size", 12);
        _text.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_text);
    }

    public override void _Process(double delta)
    {
        _worstFrame = Math.Max(_worstFrame, delta);
        _acc += delta;
        if (_acc < 1.0) return;
        int day = _day();
        if (_lastDay >= 0) _daysPerSecond = Math.Max(0, day - _lastDay) / _acc;
        _lastDay = day;
        double fps = Engine.GetFramesPerSecond();
        double cpu = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000;
        double calls = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        double mem = Performance.GetMonitor(Performance.Monitor.MemoryStatic) / (1024 * 1024);
        _text.Text = $"FPS {fps:0}   frame {1000 / Math.Max(fps, 1):0.0} ms (worst {_worstFrame * 1000:0})   cpu {cpu:0.0} ms\n" +
                     $"sim {_daysPerSecond:0} days/s   draw calls {calls:0}   memory {mem:0} MB";
        _text.AddThemeColorOverride("font_color", fps >= 50 ? UiTheme.PerfOverlayMint75 : fps >= 30 ? UiTheme.PerfOverlayGold62 : UiTheme.PerfOverlayRed68);
        _acc = 0;
        _worstFrame = 0;
    }
}
