using Godot;
using Meridian.Sim.Ideas;

namespace Meridian.Client.Ui;

/// <summary>The Focus tab: the national focus tree, one column per branch.</summary>
public partial class PoliticsPanel
{
    public const int FocusTab = 8;
    private static readonly Color FocusDone = new(0.6f, 0.95f, 0.55f), FocusNow = new(1f, 0.85f, 0.45f), FocusShut = new(0.6f, 0.6f, 0.6f);
    private VBoxContainer _focus = null!;
    private PlayerFocus? _f;

    private void UpdateFocus(PlayerFocus? x)
    {
        if (x is null) { Text(_focus).Text = "Choose a nation to set its focus."; return; }
        int nation = x.Nation;
        bool low = x.Drive < x.DriveEnough;
        var drive = Text(_focus);
        drive.Text = $"National drive {x.Drive:0} (moving toward {x.DriveSources.Total:0}). " + (low
            ? $"Below {x.DriveEnough:0} the nation stagnates: slower growth, less stability, more strain. Building at home is enough to stop it."
            : "The country is going somewhere.");
        if (low) drive.AddThemeColorOverride("font_color", new Color(1f, 0.6f, 0.45f));
        drive.MouseFilter = MouseFilterEnum.Stop;
        Tooltips.Attach(drive, () => new TooltipContent("Focuses, ambitions, public plants, investment, decisions and wars all give drive. None is required.", x.DriveSources));
        if (x.Current.Length > 0)
        {
            var title = UiTheme.Title(new Label { Text = $"{x.Current}   ({AutomatedPaths.Years(x.MonthsLeft)} left)" });
            _focus.AddChild(title);
            _focus.AddChild(new ProgressBar { Value = x.Progress * 100, MaxValue = 100, CustomMinimumSize = new Vector2(0, 22) });
            var row = new HBoxContainer();
            _focus.AddChild(row);
            Choice(row, "Stop", false, null, "Ends this focus now. The time spent on it is lost.", () => new DropFocusCommand { Nation = nation });
        }
        else Text(_focus).Text = "Choose what the nation works on for the next years. One focus at a time; its gains are permanent.";
        if (x.Leader.Length > 0) Text(_focus).Text = x.Leader;
        if (x.Claims.Length > 0) Text(_focus).Text = $"We claim land: {x.Claims}.";
        var grid = new GridContainer { Columns = x.Columns.Length };
        grid.AddThemeConstantOverride("h_separation", 8);
        _focus.AddChild(grid);
        foreach (var c in x.Columns)
        {
            var column = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkBegin };
            column.AddThemeConstantOverride("separation", 4);
            grid.AddChild(column);
            column.AddChild(new Label { Text = c.Name });
            foreach (var f in c.Rows)
            {
                string id = f.Id;
                bool shut = f.Problem is not null && !f.Done && !f.Current;
                var b = new Button
                {
                    Text = f.Done && !f.Repeat ? $"✓ {f.Name}" : f.Current ? $"► {f.Name}" : f.Repeat ? $"{f.Name} (repeats)" : f.Name,
                    Disabled = f.Problem is not null || x.Current.Length > 0, FocusMode = FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(205, 32), ClipText = true, Alignment = HorizontalAlignment.Left,
                };
                b.AddThemeFontSizeOverride("font_size", 14);
                foreach (var state in new[] { "font_color", "font_disabled_color" })
                    b.AddThemeColorOverride(state, f.Current ? FocusNow : f.Done ? FocusDone : shut ? FocusShut : Colors.White);
                b.Pressed += () => CommandIssued?.Invoke(new ChooseFocusCommand { Nation = nation, Focus = id });
                Tooltips.Attach(b, $"{f.Name}, {f.Years} years\n{f.Why}\nGains: {f.Gains}." + (f.Closes.Length > 0 ? $"\nCloses: {f.Closes}." : "")
                    + (f.Problem is { } p ? $"\n{p}" : x.Current.Length > 0 && !f.Current ? "\nFinish or stop the current focus first." : ""));
                column.AddChild(b);
            }
        }
    }
}
