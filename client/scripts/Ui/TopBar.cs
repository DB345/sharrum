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
    public event Action? NationClicked;
    public event Action? PauseToggled;
    public event Action<int>? SpeedChanged;
    public event Action<Alert>? AlertClicked;
    public event Action<Alert>? AlertDismissed;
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
    private HBoxContainer _items = null!, _alerts = null!;
    private readonly Dictionary<string, Label> _itemLabels = new();
    private WorldSnapshot? _snap;
    private static readonly string[] Priority = { "treasury", "stability", "legitimacy", "manpower", "influence", "shortages" };

    private static int Rank(TopBarItem item)
    {
        int rank = Array.IndexOf(Priority, item.Key);
        return rank < 0 ? Priority.Length : rank;
    }

    private string _alertSignature = "";

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var stack = new VBoxContainer();
        AddChild(stack);
        stack.AddThemeConstantOverride("separation", 0);
        stack.AddChild(row);

        _flag = new FlagView { CustomMinimumSize = new Vector2(42, 28) };
        row.AddChild(_flag);
        _nation = new Label { CustomMinimumSize = new Vector2(110, 0) };
        _nation.AddThemeFontSizeOverride("font_size", 18);
        row.AddChild(_nation);
        _nation.MouseFilter = MouseFilterEnum.Stop;
        _nation.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) NationClicked?.Invoke();
        };
        Tooltips.Attach(_nation, () => _snap is null ? null : _snap.PlayerNation == 0
            ? "Observing. Select a province and press \"Play as\" to lead its nation."
            : $"You lead {_snap.Nation(_snap.PlayerNation).Name}. Click for the nation overview.");

        var strip = new ScrollContainer { VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto, CustomMinimumSize = new Vector2(0, 33) };
        stack.AddChild(strip);
        _items = new HBoxContainer();
        _items.AddThemeConstantOverride("separation", 17);
        strip.AddChild(_items);
        var notices = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled, HorizontalScrollMode = ScrollContainer.ScrollMode.Auto };
        row.AddChild(notices);
        _alerts = new HBoxContainer();
        _alerts.AddThemeConstantOverride("separation", 4);
        notices.AddChild(_alerts);

        var budget = SmallButton("Budget", "Budget and finances (F).");
        budget.Pressed += () => BudgetToggled?.Invoke();
        row.AddChild(budget);
        var trade = SmallButton("Trade", "Trade (X): world prices, our goods, trade agreements and chokepoints.");
        trade.Pressed += () => TradeToggled?.Invoke();
        row.AddChild(trade);
        var tech = SmallButton("Tech", "Technology (K): research focus, the tech tree, licences, gifts and world projects.");
        tech.Pressed += () => TechToggled?.Invoke();
        row.AddChild(tech);
        var energy = SmallButton("Energy", "Energy (N): power plants, prices, links with neighbours and subsidies.");
        energy.Pressed += () => EnergyToggled?.Invoke();
        var politics = SmallButton("Politics", "Politics (I): leader, factions, elections, government and world headlines.");
        politics.Pressed += () => PoliticsToggled?.Invoke();
        var diplomacy = SmallButton("Diplomacy", "Diplomacy (H): relations, treaties, rivals, blocs and the International Council.");
        diplomacy.Pressed += () => DiplomacyToggled?.Invoke();
        row.AddChild(energy);
        row.AddChild(politics);
        row.AddChild(diplomacy);
        var army = SmallButton("Army", "Army and wars (G): armies, recruitment, generals, wars and peace deals, war declarations.");
        army.Pressed += () => MilitaryToggled?.Invoke();
        row.AddChild(army);
        var ledger = SmallButton("Ledger", "Compare nations, corporations, resources and blocs (L). Click a column to sort.");
        ledger.Pressed += () => LedgerToggled?.Invoke();
        row.AddChild(ledger);

        _date = new Label { MouseFilter = MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(104, 0), HorizontalAlignment = HorizontalAlignment.Center };
        _date.AddThemeFontSizeOverride("font_size", 18);
        row.AddChild(_date);
        Tooltips.Attach(_date, () => _snap is null ? null : $"{LongDate(_snap)}\nTick {_snap.Tick}");

        var slower = _slower = SmallButton("-", "Slower (-)");
        slower.Pressed += () => SpeedChanged?.Invoke((_snap?.Speed ?? 1) - 1);
        row.AddChild(slower);
        _pause = new Button { Text = "Play", FocusMode = FocusModeEnum.None };
        Tooltips.Attach(_pause, () => _session == null ? "Pause or resume (Space)" : "Space toggles readiness. All active players ready advances one month.");
        _pause.CustomMinimumSize = new Vector2(58, 0);
        _pause.Pressed += () => PauseToggled?.Invoke();
        row.AddChild(_pause);
        var faster = _faster = SmallButton("+", "Faster (+)");
        faster.Pressed += () => SpeedChanged?.Invoke((_snap?.Speed ?? 1) + 1);
        row.AddChild(faster);
        _speedPips = new Label { MouseFilter = MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(64, 0) };
        row.AddChild(_speedPips);
        Tooltips.Attach(_speedPips, () => _session != null ? string.Join("\n", _session.Seats.Select(s => s.Name + (s.Active ? s.Ready ? " · Ready" : " · Waiting" : " · Out"))) : _snap is null ? null : $"Speed {_snap.Speed} of 5 (keys 1-5)");
        row.AddChild(new Control { CustomMinimumSize = new Vector2(4, 0) });
    }

    private static Button SmallButton(string text, string tip)
    {
        var b = new Button { Text = text, FocusMode = FocusModeEnum.None };
        Tooltips.Attach(b, tip);
        return b;
    }

    private static string LongDate(WorldSnapshot s)
        => new DateTime(s.Date.Year, s.Date.Month, s.Date.Day).ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

    public void Update(WorldSnapshot snap, NationalFlags flags, Func<Alert, bool> isDismissed)
    {
        _snap = snap;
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

        _date.Text = snap.Date.ToString();
        _pause.Text = snap.Finished ? "End" : snap.Paused ? "Play" : "Pause";
        _speedPips.Text = new string('●', snap.Speed) + new string('○', 5 - snap.Speed);
        _speedPips.Modulate = snap.Paused ? new Color(1, 1, 1, 0.45f) : Colors.White;
        if (_session != null) Network(_session);

        foreach (var (key, label) in _itemLabels)
            if (!snap.TopBar.Any(item => item.Key == key)) label.Hide();
        int index = 0;
        foreach (var item in snap.TopBar.OrderBy(Rank))
        {
            if (!_itemLabels.TryGetValue(item.Key, out var label))
            {
                label = new Label { MouseFilter = MouseFilterEnum.Stop };
                label.AddThemeFontSizeOverride("font_size", 14);
                var key = item.Key;
                Tooltips.Attach(label, () =>
                {
                    var it = _snap?.TopBar.FirstOrDefault(t => t.Key == key);
                    return it is null ? null : new TooltipContent(it.Value is null ? $"{it.Label}: not simulated yet." : it.Hint, it.Breakdown);
                });
                _items.AddChild(label);
                _itemLabels[item.Key] = label;
            }
            label.Show();
            if (label.GetIndex() != index) _items.MoveChild(label, index);
            index++;
            label.Text = $"{item.Label}: {item.Text ?? (item.Value is { } v ? Tooltips.Format(v, item.Format) : "—")}";
            label.Modulate = item.Value is null ? new Color(1, 1, 1, 0.45f) : Colors.White;
        }

        var visible = snap.Alerts.Where(a => !isDismissed(a)).ToList();
        var signature = string.Join("|", visible.Select(a => a.Key + a.Title + a.Description));
        if (signature != _alertSignature)
        {
            _alertSignature = signature;
            foreach (var c in _alerts.GetChildren()) c.QueueFree();
            foreach (var a in visible) _alerts.AddChild(AlertIcon(a));
        }
    }

    private Button AlertIcon(Alert a)
    {
        var b = new Button { Text = a.Severity switch { AlertSeverity.Danger => "!!", AlertSeverity.Warning => "!", AlertSeverity.Opportunity => "+", _ => "i" }, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(30, 0) };
        var color = a.Severity switch
        {
            AlertSeverity.Danger => new Color(0.75f, 0.15f, 0.12f),
            AlertSeverity.Warning => new Color(0.8f, 0.55f, 0.1f),
            AlertSeverity.Opportunity => new Color(0.2f, 0.6f, 0.3f),
            _ => new Color(0.25f, 0.45f, 0.7f),
        };
        var style = new StyleBoxFlat { BgColor = color };
        style.SetCornerRadiusAll(4);
        b.AddThemeStyleboxOverride("normal", style);
        b.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = color.Lightened(0.2f) });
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
