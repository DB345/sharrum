using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Meridian.Sim.Presentation;

namespace Meridian.Client.Ui;

/// <summary>What a tooltip shows: plain text, a number breakdown, or both.</summary>
public sealed record TooltipContent(string? Text, Breakdown? Breakdown = null)
{
    public static implicit operator TooltipContent?(string? text) => text is null ? null : new(text);
}

/// <summary>
/// One tooltip panel shared by the whole UI. Controls register a content function; after a short hover
/// delay (client.tooltip_delay_s) the panel shows it next to the mouse. Breakdowns render as a table of
/// reasons with signed, coloured values and a total, so every number in the UI can explain itself.
/// Content functions are re-run each frame while shown, so values stay live.
/// </summary>
public partial class Tooltips : CanvasLayer
{
    private static Tooltips? _instance;
    private PanelContainer _panel = null!;
    private VBoxContainer _body = null!;
    private Func<TooltipContent?>? _source;
    private Func<TooltipContent?>? _pending;
    private double _hoverTime;
    private float _delay;
    private TooltipContent? _shown;

    public static Tooltips Create(float delaySeconds)
    {
        var t = new Tooltips { Layer = 100, _delay = delaySeconds };
        _instance = t;
        return t;
    }

    public override void _Ready()
    {
        _panel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _panel.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(UiTheme.Base, 0.97f), UiTheme.Gold.Darkened(0.4f), 6, 1, 10, 8));
        AddChild(_panel);
        _body = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _body.AddThemeConstantOverride("separation", 2);
        _panel.AddChild(_body);
    }

    /// <summary>Shows <paramref name="content"/> while the mouse is over <paramref name="control"/>.</summary>
    public static void Attach(Control control, Func<TooltipContent?> content)
    {
        if (control is Label && control.MouseFilter == Control.MouseFilterEnum.Ignore)
            control.MouseFilter = Control.MouseFilterEnum.Pass;
        control.MouseEntered += () => _instance?.Begin(content);
        control.TreeExiting += () => _instance?.End(content);
        control.MouseExited += () => _instance?.End(content);
    }

    public static void Attach(Control control, string text) => Attach(control, () => text);

    /// <summary>
    /// For things that are not Controls (the map). Call every frame with a key for what is under the mouse
    /// (0 = nothing) and its content; the delay restarts whenever the key changes.
    /// </summary>
    public static void Hover(int key, Func<TooltipContent?> content)
    {
        var t = _instance;
        if (t is null || key == t._mapKey) return;
        if (t._mapKey != 0 && t._pending == t._mapSource) t.End(t._mapSource!);
        t._mapKey = key;
        t._mapSource = key == 0 ? null : content;
        if (t._mapSource is not null) t.Begin(t._mapSource);
    }

    // For raw table measurements the other columns supply their context. Never
    // infer arithmetic from rounded UI strings or replace a model explanation.
    public static void AttachCell(Label cell)
    {
        if (!cell.Text.Any(char.IsDigit) || cell.GetParent() is not GridContainer grid) return;
        TooltipContent? cached = null;
        Attach(cell, () =>
        {
            if (cached != null) return cached;
            int n = grid.Columns;
            int first = cell.GetIndex() / n * n;
            if (first == 0) return null;
            var lines = new List<string>();
            for (int i = 0; i < n && first + i < grid.GetChildCount(); i++)
            {
                if (grid.GetChild(i) is not Label header || grid.GetChild(first + i) is not Label value ||
                    string.IsNullOrWhiteSpace(header.Text) || string.IsNullOrWhiteSpace(value.Text)) continue;
                lines.Add($"{header.Text}   {value.Text}");
            }
            return cached = lines.Count > 1 ? new TooltipContent(string.Join("\n", lines)) : null;
        });
    }

    public static void ExplainRow(Node grid, int first, Breakdown breakdown, string? context = null)
    {
        var info = new TooltipContent(context, breakdown);
        for (int i = first; i < grid.GetChildCount(); i++)
            if (grid.GetChild(i) is Label label && label.Text.Any(char.IsDigit))
                Attach(label, () => info);
    }

    public static string Describe(Breakdown breakdown)
    {
        var lines = breakdown.Lines.Select(l => $"{l.Label}    {breakdown.FormatValue(l.Value)}");
        var text = breakdown.Title + "\n" + string.Join("\n", lines);
        return breakdown.Additive ? text + $"\nTotal    {breakdown.FormatValue(breakdown.Total)}" : text;
    }

    private int _mapKey;
    internal static string? VisibleText => _instance?._panel.Visible == true ? _instance._shown?.Text : null;
    private Func<TooltipContent?>? _mapSource;

    private void Begin(Func<TooltipContent?> content)
    {
        _pending = content;
        _hoverTime = 0;
        _source = null;
        _panel.Visible = false;
    }

    private void End(Func<TooltipContent?> content)
    {
        if (_pending != content) return;
        _pending = null;
        _source = null;
        _panel.Visible = false;
    }

    private TooltipContent? _pinned;
    private Vector2 _pinnedAt;

    /// <summary>Shows content at a fixed spot until unpinned (screenshots and tutorials).</summary>
    public static void Pin(TooltipContent? content, Vector2 at)
    {
        if (_instance is null) return;
        _instance._pinned = content;
        _instance._pinnedAt = at;
    }

    public override void _Process(double delta)
    {
        if (_pinned is not null)
        {
            if (!Equals(_pinned, _shown)) Render(_pinned);
            _panel.Visible = true;
            _panel.ResetSize();
            _panel.Position = _pinnedAt;
            return;
        }
        if (_pending is null) return;
        if (_source is null)
        {
            _hoverTime += delta;
            if (_hoverTime < _delay) return;
            _source = _pending;
        }
        var content = _source();
        if (content is null) { _panel.Visible = false; return; }
        if (!Equals(content, _shown)) Render(content);
        _panel.Visible = true;
        Place();
    }

    private void Place()
    {
        var vp = GetViewport().GetVisibleRect().Size;
        var mouse = GetViewport().GetMousePosition();
        _panel.ResetSize();
        var size = _panel.Size;
        var pos = mouse + new Vector2(16, 20);
        if (pos.X + size.X > vp.X) pos.X = mouse.X - size.X - 8;
        if (pos.Y + size.Y > vp.Y) pos.Y = mouse.Y - size.Y - 8;
        _panel.Position = new Vector2(Mathf.Max(0, pos.X), Mathf.Max(0, pos.Y));
    }

    private void Render(TooltipContent c)
    {
        _shown = c;
        foreach (var child in _body.GetChildren()) { _body.RemoveChild(child); child.QueueFree(); }
        if (c.Breakdown is { } b)
        {
            var title = new Label { Text = b.Title };
            title.AddThemeColorOverride("font_color", UiTheme.Gold);
            _body.AddChild(title);
            var grid = new GridContainer { Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore };
            grid.AddThemeConstantOverride("h_separation", 24);
            _body.AddChild(grid);
            foreach (var line in b.Lines) AddRow(grid, line.Label, line.Value, b, signed: b.Additive && b.Lines.Length > 1);
            if (b.Additive && b.Lines.Length > 1)
            {
                _body.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
                var total = new GridContainer { Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore };
                total.AddThemeConstantOverride("h_separation", 24);
                _body.AddChild(total);
                AddRow(total, "Total", b.Total, b, signed: false);
            }
        }
        if (!string.IsNullOrEmpty(c.Text))
        {
            bool wrap = c.Text.Split('\n').Any(l => l.Length > 60);
            _body.AddChild(new Label
            {
                Text = c.Text,
                AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
                CustomMinimumSize = new Vector2(wrap ? 340 : 0, 0),
            });
        }
    }

    private static void AddRow(GridContainer grid, string label, double value, Breakdown b, bool signed)
    {
        grid.AddChild(new Label { Text = label, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var text = b.FormatValue(value);
        if (signed && value > 0 && !text.StartsWith('+')) text = "+" + text;
        var v = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Right };
        if (signed && value != 0) v.AddThemeColorOverride("font_color", value > 0 ? UiTheme.TooltipsMint70 : UiTheme.DiplomacyRed70);
        grid.AddChild(v);
    }

    /// <summary>Price per unit in millions, with enough digits for cheap goods.</summary>
    internal static string UnitPrice(double bn)
    {
        double m = bn * 1000;
        string f = m >= 100 ? "N0" : m >= 10 ? "N1" : m >= 1 ? "N2" : "N3";
        return m >= 1000 ? Meridian.Sim.Economy.EconomyPresentation.Money(bn) + "/u" : "$" + m.ToString(f, CultureInfo.InvariantCulture) + " m/u";
    }

    public static string Format(double v, string format) => v.ToString(format, CultureInfo.InvariantCulture);
}
