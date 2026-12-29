using System;
using System.Collections.Generic;
using Godot;

namespace Meridian.Client.Ui;

/// <summary>One step of the tour: what to read, what the player should do (checked every frame), and the control to point at.</summary>
public sealed record TutorialStep(string Title, string Text, Func<bool>? Done = null, Func<Control?>? Target = null, Func<(string Title, string Text)>? Live = null);

/// <summary>
/// A guided tour in a small panel at the bottom centre. Each step either waits for the player to do something (and moves on by
/// itself with a tick) or for Next. The control a step talks about gets a pulsing outline. Skip or finishing raises Finished.
/// </summary>
public partial class Tutorial : PanelContainer
{
    public event Action? Finished;

    private readonly List<TutorialStep> _steps;
    private int _index;
    private Label _title = null!, _text = null!, _count = null!;
    private Button _back = null!, _next = null!;
    private double _doneAt = -1;
    private Highlight _glow = null!;

    private readonly int _start;

    public Tutorial(List<TutorialStep> steps, int start = 0) { _steps = steps; _start = start; }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(400, 0);
        AddThemeStyleboxOverride("panel", UiTheme.Window(UiTheme.Gold, 16));
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 6);
        AddChild(box);
        var head = new HBoxContainer();
        box.AddChild(head);
        _title = UiTheme.Title(new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        head.AddChild(_title);
        _count = UiTheme.Caption(new Label());
        head.AddChild(_count);
        _text = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(370, 0) };
        box.AddChild(_text);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        row.AddThemeConstantOverride("separation", 8);
        box.AddChild(row);
        var skip = UiTheme.CloseButton(new Button { Text = "Hide guide", FocusMode = FocusModeEnum.None });
        skip.Pressed += Finish;
        row.AddChild(skip);
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _back = new Button { Text = "Back", FocusMode = FocusModeEnum.None };
        _back.Pressed += () => Show(_index - 1);
        row.AddChild(_back);
        _next = new Button { Text = "Next", FocusMode = FocusModeEnum.None };
        _next.Pressed += () => Show(_index + 1);
        row.AddChild(_next);
        _glow = new Highlight { MouseFilter = MouseFilterEnum.Ignore };
        GetParent().CallDeferred(Node.MethodName.AddChild, _glow);
        Show(_start);
    }

    private void Show(int i)
    {
        if (i >= _steps.Count) { Finish(); return; }
        _index = Math.Max(0, i);
        _doneAt = -1;
        var s = _steps[_index];
        (_title.Text, _text.Text) = s.Live?.Invoke() ?? (s.Title, s.Text);
        _count.Text = $"{_index + 1} / {_steps.Count}";
        _back.Disabled = _index == 0;
        _next.Text = _index == _steps.Count - 1 ? "Finish" : s.Done is null ? "Next" : "Skip step";
        ResetSize();
        Place();
    }

    /// <summary>Where the card goes given its size; bottom centre when unset.</summary>
    public Func<Vector2, Vector2>? Placement;

    private void Place()
    {
        var v = GetViewportRect().Size;
        Position = Placement?.Invoke(Size) ?? new Vector2((v.X - Size.X) / 2, v.Y - Size.Y - 96);
    }

    private void Finish()
    {
        _glow.QueueFree();
        QueueFree();
        Finished?.Invoke();
    }

    public override void _Process(double delta)
    {
        var s = _steps[_index];
        double now = Time.GetTicksMsec() / 1000.0;
        if (_doneAt < 0 && s.Done is not null && s.Done())
        {
            _doneAt = now;
            _text.Text = (s.Live?.Invoke().Text ?? s.Text) + "\n✓ Done.";
            _next.Text = "Next";
        }
        else if (_doneAt < 0 && s.Live?.Invoke() is { } live && (live.Text != _text.Text || live.Title != _title.Text))
        {
            (_title.Text, _text.Text) = live;
            ResetSize();
        }
        if (_doneAt >= 0 && now - _doneAt > 1.4) { Show(_index + 1); return; }
        var target = s.Target?.Invoke();
        _glow.Rect = target is not null && target.IsVisibleInTree() ? target.GetGlobalRect() : null;
        Place();
    }

    /// <summary>A pulsing gold outline around the control a step is about.</summary>
    private partial class Highlight : Control
    {
        public Rect2? Rect;

        public override void _Process(double delta)
        {
            Size = GetViewportRect().Size;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (Rect is not { } r) return;
            float t = Time.GetTicksMsec() / 1000f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * 5);
            DrawRect(r.Grow(4 + 3 * pulse), new Color(UiTheme.TutorialGold68, 0.4f + 0.5f * pulse), false, 2.5f);
            DrawRect(r.Grow(9 + 3 * pulse), new Color(UiTheme.TutorialGold68, 0.15f * pulse), false, 4f);
        }
    }
}
