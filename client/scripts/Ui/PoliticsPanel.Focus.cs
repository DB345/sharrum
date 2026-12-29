using Godot;
using Meridian.Sim.Ideas;

namespace Meridian.Client.Ui;

/// <summary>The Focus tab: the national focus tree, one column per branch.</summary>
public partial class PoliticsPanel
{
    public const int FocusTab = 8;
    private VBoxContainer _focus = null!;
    private PlayerFocus? _f;

    private void UpdateFocus(PlayerFocus? x)
    {
        if (x is null) { Text(_focus).Text = "Choose a nation to set its focus."; return; }
        int nation = x.Nation;
        bool low = x.Drive < x.DriveEnough;
        var facts = new HBoxContainer();
        _focus.AddChild(facts);
        var drive = UiTheme.Metric(facts, "National drive");
        drive.Text = $"{x.Drive:0}   →   {x.DriveSources.Total:0} target";
        UiTheme.Meter(drive.GetParent()).Value = x.Drive;
        var activity = UiTheme.Metric(facts, "Current focus");
        activity.Text = x.Current.Length == 0 ? "None selected" : x.Current;
        activity.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        if (low)
        {
            var warning = Text(_focus);
            warning.Text = $"Below {x.DriveEnough:0} drive, growth and stability fall and strain rises. Building at home can restore drive.";
            warning.AddThemeColorOverride("font_color", UiTheme.Gold);
        }
        drive.MouseFilter = MouseFilterEnum.Stop;
        Tooltips.Attach(drive, () => new TooltipContent("Focuses, ambitions, public plants, investment, decisions and wars all give drive. None is required.", x.DriveSources));
        if (x.Current.Length > 0)
        {
            UiTheme.Meter(activity.GetParent()).Value = x.Progress * 100;
            var row = new HBoxContainer();
            _focus.AddChild(row);
            row.AddChild(new Label { Text = $"{AutomatedPaths.Years(x.MonthsLeft)} left   ·   {x.Progress:P0} complete", SizeFlagsHorizontal = SizeFlags.ExpandFill });
            Choice(row, "Stop", false, null, "Ends this focus now. The time spent on it is lost.", () => new DropFocusCommand { Nation = nation });
        }
        else Text(_focus).Text = "Choose one focus at a time. Hover for requirements, duration and permanent gains.";
        if (x.Leader.Length > 0) Text(_focus).Text = x.Leader;
        if (x.Claims.Length > 0) Text(_focus).Text = $"Land claims  ·  {x.Claims}.";
        UiTheme.Caption(Text(_focus)).Text = "✓ Completed     ► In progress     – Unavailable";
        var grid = new GridContainer { Columns = x.Columns.Length };
        grid.AddThemeConstantOverride("h_separation", 8);
        _focus.AddChild(grid);
        foreach (var c in x.Columns)
        {
            var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkBegin };
            column.AddThemeConstantOverride("separation", 4);
            grid.AddChild(column);
            column.AddChild(UiTheme.Title(new Label { Text = c.Name, AutowrapMode = TextServer.AutowrapMode.WordSmart }));
            foreach (var f in c.Rows)
            {
                string id = f.Id;
                bool shut = f.Problem is not null && !f.Done && !f.Current;
                var b = new Button
                {
                    Text = f.Current ? $"► {f.Name}" : f.Done && !f.Repeat ? $"✓ {f.Name}" : shut ? $"– {f.Name}" : f.Repeat ? $"{f.Name} (repeats)" : f.Name,
                    Disabled = f.Problem is not null || x.Current.Length > 0, FocusMode = FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(0, 34), AutowrapMode = TextServer.AutowrapMode.WordSmart, Alignment = HorizontalAlignment.Left,
                };
                b.AddThemeFontSizeOverride("font_size", 14);
                foreach (var state in new[] { "font_color", "font_disabled_color" })
                    b.AddThemeColorOverride(state, f.Current ? UiTheme.Gold : f.Done ? UiTheme.Green : shut ? UiTheme.Muted : UiTheme.Text);
                b.Pressed += () => CommandIssued?.Invoke(new ChooseFocusCommand { Nation = nation, Focus = id });
                Tooltips.Attach(b, $"{f.Name}, {f.Years} years\n{f.Why}\nGains: {f.Gains}." + (f.Closes.Length > 0 ? $"\nCloses: {f.Closes}." : "")
                    + (f.Problem is { } p ? $"\n{p}" : x.Current.Length > 0 && !f.Current ? "\nFinish or stop the current focus first." : ""));
                column.AddChild(b);
            }
        }
    }
}
