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
        AddThemeStyleboxOverride("panel", UiTheme.Window(UiTheme.Gold, 10));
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
        foreach (var c in _col.GetChildren()){_col.RemoveChild(c);c.QueueFree();}

        var title = UiTheme.Title(new Label { Text = "National watch" });
        _col.AddChild(title);
        foreach (var section in snap.Outliner)
        {
            if(section.Entries.Length==0)continue;
            bool open = !_collapsed.Contains(section.Key);
            var header = new Button { Text = $"{(open ? "▾" : "▸")}  {section.Title}   {section.Entries.Length}", ThemeTypeVariation = "GhostButton", Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None };
            header.AddThemeFontOverride("font", UiTheme.Bold);
            header.AddThemeColorOverride("font_color", UiTheme.Text);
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
                _col.AddChild(UiTheme.Caption(new Label { Text = "      None" }));
                continue;
            }
            foreach (var e in section.Entries)
            {
                var b = new Button { ClipText = true, Text = $"   {e.Label}  ·  {e.Detail}", ThemeTypeVariation = "GhostButton", Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None };
                b.AddThemeColorOverride("font_color", UiTheme.Text);
                b.AddThemeFontSizeOverride("font_size", 14);
                int target = e.TargetProvince;
                if (target > 0) b.Pressed += () => ProvinceClicked?.Invoke(target);
                Tooltips.Attach(b, e.Label + " · " + e.Detail + (target > 0 ? "\nClick to view on the map." : ""));
                _col.AddChild(b);
            }
        }

    }
}
