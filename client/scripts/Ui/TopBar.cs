using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Meridian.Sim.Presentation;

namespace Meridian.Client.Ui;

/// <summary>
/// The strip across the top: player flag and name, top bar values (each with a breakdown tooltip),
/// alert icons, the date and the speed controls. Everything it shows comes from the snapshot.
/// </summary>
public partial class TopBar : PanelContainer
{
    public event Action<string>? StatisticRequested;
    public event Action? DeskRequested;
    public event Action? NationClicked;
    public event Action? PauseToggled;
    public event Action<int>? SpeedChanged;
    public event Action<Alert>? AlertClicked;
    public event Action<Alert>? AlertDismissed;
    public event Action? NoticesRequested;
    public event Action? LedgerToggled;
    public event Action? BudgetToggled;
    public event Action? TradeToggled;
    public event Action? TechToggled;
    public event Action? EnergyToggled;
    public event Action? PoliticsToggled;
    public event Action? DiplomacyToggled;
    public event Action? MilitaryToggled;

    private FlagView _flag = null!;
    private Label _nation = null!, _date = null!, _speedPips = null!;
    private Button _slower = null!, _faster = null!;
    private Sim.PlayerView? _session;
    public void Network(Sim.PlayerView? status)
    {
        _session = status;
        _slower.Visible = _faster.Visible = status == null;
        if (status == null) { _pause.Disabled = false; return; }
        var me = status.Seats.Single(s => s.Id == status.Nation);
        _pause.Text = me.Ready ? "Unready" : "Ready";
        _pause.Disabled = status.Finished || !me.Active;
        _speedPips.Text = $"{status.Seats.Count(s => s.Ready && s.Active)}/{status.Seats.Count(s => s.Active)} ready";
        _speedPips.Modulate = Colors.White;
    }

    private Button _pause = null!;
    private Button _cabinet = null!;
    private HBoxContainer _items = null!, _alerts = null!;
    private readonly Dictionary<string, (HBoxContainer Box, Label Caption, Label Value)> _itemLabels = new();
    private WorldSnapshot? _snap;
    private static readonly string[] Priority = { "treasury", "stability", "legitimacy", "manpower", "influence", "shortages" };

    private static int Rank(TopBarItem item)
    {
        int rank = Array.IndexOf(Priority, item.Key);
        return rank < 0 ? Priority.Length : rank;
    }

    private int _page;
    private readonly List<Control> _figures = new();
    private Label _pageNumber = null!;
    private Control _strip = null!;

    // A page break can only occur between indicators. Keep the actual controls
    // (and their dynamic tooltips and click targets) on both sides of the break.
    private void FitFigures()
    {
        if (_figures.Count == 0 || _strip.Size.X <= 0) return;
        var starts = new List<int> { 0 };
        float used = 0;
        for (int i = 0; i < _figures.Count; i++)
        {
            float width = _figures[i].GetCombinedMinimumSize().X;
            if (used > 0 && used + width > _strip.Size.X)
            {
                starts.Add(i);
                used = 0;
            }
            used += width + _items.GetThemeConstant("separation");
        }
        _page = Math.Clamp(_page, 0, starts.Count - 1);
        _pageNumber.Text = $"{_page + 1} / {starts.Count}";
        starts.Add(_figures.Count);
        for (int i = 0; i < _figures.Count; i++)
            _figures[i].Visible = i >= starts[_page] && i < starts[_page + 1];
    }

    private string _alertSignature = "";

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        AddThemeStyleboxOverride("panel", UiTheme.Strip(top: true));
        var stack = new VBoxContainer();
        AddChild(stack);
        stack.AddThemeConstantOverride("separation", 2);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 3);
        stack.AddChild(row);

        // who we are
        _flag = new FlagView { CustomMinimumSize = new Vector2(39, 26), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(_flag);
        _nation = new Label { CustomMinimumSize = new Vector2(96, 0), VerticalAlignment = VerticalAlignment.Center };
        _nation.AddThemeFontOverride("font", UiTheme.Bold);
        _nation.AddThemeFontSizeOverride("font_size", 18);
        _nation.ClipText=true;
        _nation.CustomMinimumSize=new(132,0);
        row.AddChild(_nation);
        _nation.MouseFilter = MouseFilterEnum.Stop;
        _nation.MouseDefaultCursorShape = CursorShape.PointingHand;
        _nation.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) NationClicked?.Invoke();
        };
        Tooltips.Attach(_nation, () => _snap is null ? null : _snap.PlayerNation == 0
            ? "Observing. Select a province and press \"Play as\" to lead its nation."
            : $"You lead {_snap.Nation(_snap.PlayerNation).Name}. Click for the nation overview.");
        row.AddChild(new VSeparator());

        // the screens
        Button Nav(string text, string tip, Action open)
        {
            var b = new Button { Text = text, FocusMode = FocusModeEnum.None, ThemeTypeVariation = "NavButton" };
            DepartmentIcons.Set(b,text);
            Tooltips.Attach(b, tip);
            b.Pressed += open;
            row.AddChild(b);
            return b;
        }
        _cabinet=Nav("Cabinet", "National briefing, decisions, investments and battles (F4).",()=>DeskRequested?.Invoke());
        Nav("Budget", "Budget and finances (F).", () => BudgetToggled?.Invoke());
        Nav("Trade", "Trade (X): world prices, our goods, trade agreements and chokepoints.", () => TradeToggled?.Invoke());
        Nav("Tech", "Technology (K): research focus, the tech tree, licences, gifts and world projects.", () => TechToggled?.Invoke());
        Nav("Energy", "Energy (N): power plants, prices, links with neighbours and subsidies.", () => EnergyToggled?.Invoke());
        Nav("Politics", "Politics (I): leader, factions, elections, government and world headlines.", () => PoliticsToggled?.Invoke());
        Nav("Diplomacy", "Diplomacy (H): relations, treaties, rivals, blocs and the International Council.", () => DiplomacyToggled?.Invoke());
        Nav("Army", "Army and wars (G): armies, recruitment, generals, wars and peace deals, war declarations.", () => MilitaryToggled?.Invoke());
        Nav("Ledger", "Compare nations, corporations, resources and blocs (L). Click a column to sort.", () => LedgerToggled?.Invoke());

        // alerts fill the middle
        var notices = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled, HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever };
        row.AddChild(notices);
        _alerts = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _alerts.AddThemeConstantOverride("separation", 4);
        notices.AddChild(_alerts);

        // the clock, in one pill
        var clock = new PanelContainer();
        clock.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Surface, UiTheme.Line, 7, 1, 4, 2));
        row.AddChild(clock);
        var time = new HBoxContainer();
        time.AddThemeConstantOverride("separation", 2);
        clock.AddChild(time);
        _date = new Label { MouseFilter = MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(100, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _date.AddThemeFontOverride("font", UiTheme.Bold);
        _date.AddThemeFontSizeOverride("font_size", 16);
        Tooltips.Attach(_date, () => _snap is null ? null : $"{LongDate(_snap)}\nTick {_snap.Tick}");
        var slower = _slower = SmallButton("−", "Slower (-)");
        slower.Pressed += () => SpeedChanged?.Invoke((_snap?.Speed ?? 1) - 1);
        _pause = new Button { Text = "Play", FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(64, 0) };
        Tooltips.Attach(_pause, () => _session == null ? "Pause or resume (Space)" : "Space toggles readiness. All active players ready advances one month.");
        _pause.Pressed += () => PauseToggled?.Invoke();
        var faster = _faster = SmallButton("+", "Faster (+)");
        faster.Pressed += () => SpeedChanged?.Invoke((_snap?.Speed ?? 1) + 1);
        _speedPips = new Label { MouseFilter = MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(58, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _speedPips.AddThemeColorOverride("font_color", UiTheme.Gold);
        _speedPips.AddThemeFontSizeOverride("font_size", 12);
        Tooltips.Attach(_speedPips, () => _session != null ? string.Join("\n", _session.Seats.Select(s => s.Name + (s.Active ? s.Ready ? " · Ready" : " · Waiting" : " · Out"))) : _snap is null ? null : $"Speed {_snap.Speed} of 5 (keys 1-5)");
        time.AddChild(_date);
        time.AddChild(slower);
        time.AddChild(_pause);
        time.AddChild(faster);
        time.AddChild(_speedPips);

        // the figures that matter, each with its breakdown
        var strip = new ScrollContainer { VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever, CustomMinimumSize = new Vector2(0, 24) };
        var metrics=new HBoxContainer();
        stack.AddChild(metrics);
        strip.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        metrics.AddChild(strip);
        _strip = strip;
        strip.Resized += FitFigures;
        _pageNumber = UiTheme.Caption(new Label { CustomMinimumSize = new(44,0), HorizontalAlignment = HorizontalAlignment.Center });
        foreach(int direction in new[]{-1,1})
        {
            var arrow = SmallButton(direction < 0 ? "‹" : "›", direction < 0 ? "Previous national indicators" : "Next national indicators");
            if (direction > 0) metrics.AddChild(_pageNumber);
            arrow.Pressed += () => { _page += direction; FitFigures(); };
            metrics.AddChild(arrow);
        }
        _items = new HBoxContainer();
        _items.AddThemeConstantOverride("separation", 14);
        strip.AddChild(_items);
    }

    private static Button SmallButton(string text, string tip)
    {
        var b = new Button { Text = text, FocusMode = FocusModeEnum.None, ThemeTypeVariation = "GhostButton", CustomMinimumSize = new Vector2(26, 0) };
        Tooltips.Attach(b, tip);
        return b;
    }

    private static string LongDate(WorldSnapshot s)
        => new DateTime(s.Date.Year, s.Date.Month, s.Date.Day).ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

    public void Update(WorldSnapshot snap, NationalFlags flags, Func<Alert, bool> isDismissed)
    {
        if (_snap?.PlayerNation != snap.PlayerNation) _page = 0;
        _snap = snap;
        bool waiting = snap.Cabinet?.Pending != null;
        _cabinet.Disabled = snap.Cabinet == null;
        _cabinet.Text = waiting ? "Cabinet  •" : "Cabinet";
        _cabinet.AddThemeColorOverride("font_color", waiting ? UiTheme.Amber : UiTheme.Gold);
        if (snap.PlayerNation == 0)
        {
            _flag.Visible = false;
            _nation.Text = "Observer";
        }
        else
        {
            var n = snap.Nation(snap.PlayerNation);
            _flag.Visible = true;
            flags.Show(_flag, n);
            _nation.Text = n.Name;
        }

        _date.Text = new DateTime(snap.Date.Year,snap.Date.Month,snap.Date.Day).ToString("dd MMM yyyy",System.Globalization.CultureInfo.InvariantCulture);
        _pause.Text = snap.Finished ? "End" : snap.Paused ? "Play" : "Pause";
        _speedPips.Text = new string('●', snap.Speed) + new string('○', 5 - snap.Speed);
        _speedPips.Modulate = snap.Paused ? new Color(1, 1, 1, 0.45f) : Colors.White;
        if (_session != null) Network(_session);

        foreach (var (key, item) in _itemLabels)
            if (!snap.TopBar.Any(t => t.Key == key)) item.Box.Hide();
        _figures.Clear();
        int index = 0;
        foreach (var item in snap.TopBar.OrderBy(Rank))
        {
            if (!_itemLabels.TryGetValue(item.Key, out var cell))
            {
                var box = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
                box.AddThemeConstantOverride("separation", 5);
                var caption = UiTheme.Caption(new Label { MouseFilter = MouseFilterEnum.Ignore });
                var value = new Label { MouseFilter = MouseFilterEnum.Ignore };
                value.AddThemeFontOverride("font", UiTheme.Bold);
                value.AddThemeFontSizeOverride("font_size", 14);
                box.AddChild(caption);
                box.AddChild(value);
                var key = item.Key;
                box.MouseDefaultCursorShape=CursorShape.PointingHand;
                box.GuiInput+=e=>{
                    if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left})StatisticRequested?.Invoke(key);
                };
                Tooltips.Attach(box, () =>
                {
                    var it = _snap?.TopBar.FirstOrDefault(t => t.Key == key);
                    return it is null ? null : new TooltipContent(it.Value is null ? $"{it.Label}: not simulated yet." : it.Hint, it.Breakdown);
                });
                _items.AddChild(box);
                _itemLabels[item.Key] = cell = (box, caption, value);
            }
            _figures.Add(cell.Box);
            cell.Value.AddThemeColorOverride("font_color",item.Key=="treasury"?UiTheme.Gold:UiTheme.Text);
            if (cell.Box.GetIndex() != index) _items.MoveChild(cell.Box, index);
            index++;
            cell.Caption.Text = item.Label;
            cell.Value.Text = item.Text ?? (item.Value is { } v ? Tooltips.Format(v, item.Format) : "—");
            cell.Box.Modulate = item.Value is null ? new Color(1, 1, 1, 0.45f) : Colors.White;
        }

        Callable.From(FitFigures).CallDeferred();

        var visible = snap.Alerts.Where(a => a.Now && !isDismissed(a)).ToList();
        var minor = snap.Alerts.Where(a => !a.Now && !isDismissed(a)).ToList();
        var signature = string.Join("|", visible.Select(a => a.Key + a.Title + a.Description)) + "#" + string.Join("|", minor.Select(a => a.Title));
        if (signature != _alertSignature)
        {
            _alertSignature = signature;
            foreach (var c in _alerts.GetChildren()) c.QueueFree();
            foreach (var a in visible) _alerts.AddChild(AlertIcon(a));
            if (minor.Count > 0)
            {
                var more = new Button { Text = $"+{minor.Count}", FocusMode = FocusModeEnum.None, Flat = true, CustomMinimumSize = new Vector2(30, 26), SizeFlagsVertical = SizeFlags.ShrinkCenter };
                Tooltips.Attach(more, () => "Minor notices, in the monthly briefing:\n" + string.Join("\n", minor.Take(8).Select(a => a.Title)) + (minor.Count > 8 ? "\n…" : ""));
                more.Pressed += () => NoticesRequested?.Invoke();
                _alerts.AddChild(more);
            }
        }
    }

    private Button AlertIcon(Alert a)
    {
        var b = new Button { Text = a.Severity switch { AlertSeverity.Danger => "!!", AlertSeverity.Warning => "!", AlertSeverity.Opportunity => "+", _ => "i" }, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(26, 26), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var color = a.Severity switch
        {
            AlertSeverity.Danger => new Color(0.75f, 0.15f, 0.12f),
            AlertSeverity.Warning => new Color(0.8f, 0.55f, 0.1f),
            AlertSeverity.Opportunity => new Color(0.2f, 0.6f, 0.3f),
            _ => new Color(0.25f, 0.45f, 0.7f),
        };
        b.AddThemeStyleboxOverride("normal", UiTheme.Box(color.Darkened(0.1f), color.Lightened(0.25f), 12, 1, 6, 2));
        b.AddThemeStyleboxOverride("hover", UiTheme.Box(color.Lightened(0.15f), color.Lightened(0.4f), 12, 1, 6, 2));
        b.AddThemeStyleboxOverride("pressed", UiTheme.Box(color, color.Lightened(0.4f), 12, 1, 6, 2));
        b.AddThemeFontOverride("font", UiTheme.Bold);
        Tooltips.Attach(b, () => $"{a.Title}\n{a.Description}\n\nLeft click: go there. Right click: dismiss.");
        b.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true } mb)
            {
                if (mb.ButtonIndex == MouseButton.Left) AlertClicked?.Invoke(a);
                else if (mb.ButtonIndex == MouseButton.Right) AlertDismissed?.Invoke(a);
            }
        };
        return b;
    }
}
