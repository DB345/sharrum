using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Meridian.Sim.Presentation;

namespace Meridian.Client.Ui;

/// <summary>Right-hand list of the player's things (armies, fleets, wars, ...). Sections collapse; entries jump to their province.</summary>
public partial class Outliner : PanelContainer
{
    public event Action<int>? ProvinceClicked;

    private VBoxContainer _col = null!;
    private readonly HashSet<string> _collapsed = new();
    private string _signature = "";

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(220, 0);
        var style = new StyleBoxFlat { BgColor = new Color(0.09f, 0.1f, 0.13f, 0.92f) };
        style.SetContentMarginAll(8);
        AddThemeStyleboxOverride("panel", style);
        _col = new VBoxContainer();
        _col.AddThemeConstantOverride("separation", 2);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        AddChild(scroll);
        scroll.AddChild(_col);
        _col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Size = new Vector2(220, Math.Max(140, GetViewportRect().Size.Y - 165));
    }

    public void Update(WorldSnapshot snap)
    {
        var sig = string.Join(";", snap.Outliner.Select(s => s.Key + (_collapsed.Contains(s.Key) ? "-" : "+") + string.Join(",", s.Entries.Select(e => e.Label + e.Detail + e.TargetProvince))));
        if (sig == _signature) return;
        _signature = sig;
        foreach (var c in _col.GetChildren()) c.QueueFree();

        var title = new Label { Text = "OUTLINER" };
        title.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.45f));
        _col.AddChild(title);
        foreach (var section in snap.Outliner)
        {
            bool open = !_collapsed.Contains(section.Key);
            var header = new Button { Text = $"{(open ? "▾" : "▸")} {section.Title} ({section.Entries.Length})", Flat = true, Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None };
            var key = section.Key;
            header.Pressed += () =>
            {
                if (!_collapsed.Remove(key)) _collapsed.Add(key);
                _signature = "";
                Update(snap);
            };
            _col.AddChild(header);
            if (!open) continue;
            if (section.Entries.Length == 0)
            {
                _col.AddChild(new Label { Text = "    None", Modulate = new Color(1, 1, 1, 0.45f) });
                continue;
            }
            foreach (var e in section.Entries)
            {
                var b = new Button { ClipText = true, Text = $"    {e.Label}: {e.Detail}", Flat = true, Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None };
                int target = e.TargetProvince;
                if (target > 0) b.Pressed += () => ProvinceClicked?.Invoke(target);
                Tooltips.Attach(b, e.Label + " · " + e.Detail + (target > 0 ? "\nClick to view on the map." : ""));
                _col.AddChild(b);
            }
        }

    }
}
