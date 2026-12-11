using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Meridian.Sim.Commands;
using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;

namespace Meridian.Client.Ui;

/// <summary>
/// The budget panel (F): the player's tax and spending sliders, last month's income and spending, debt and
/// credit, and auto-invest. Moving a slider sends an econ.set_budget command when the drag ends; the figures
/// shown are always the simulation's (the "per month" amounts are just slider x monthly GDP from the snapshot).
/// </summary>
public partial class BudgetPanel : PanelContainer
{
    public event Action<ICommand>? CommandIssued;
    public event Action? CloseRequested;

    public const int Width = 460;
    private VBoxContainer _body = null!;
    private Label _title = null!, _summary = null!, _lines = null!, _balance = null!, _stability = null!;
    private CheckBox _auto = null!;
    private readonly Dictionary<string, (HSlider Slider, Label Value)> _sliders = new();
    private PlayerEconomy? _econ;
    private bool _dragging, _updating;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 0);
        var style = new StyleBoxFlat { BgColor = new Color(0.09f, 0.1f, 0.13f, 0.98f), BorderColor = new Color(0.55f, 0.5f, 0.35f) };
        style.SetBorderWidthAll(1);
        style.SetContentMarginAll(12);
        AddThemeStyleboxOverride("panel", style);
        _body = new VBoxContainer();
        _body.AddThemeConstantOverride("separation", 6);
        AddChild(_body);

        var head = new HBoxContainer();
        _body.AddChild(head);
        _title = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _title.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.45f));
        head.AddChild(_title);
        var close = new Button { Text = "Close (F)", FocusMode = FocusModeEnum.None };
        close.Pressed += () => CloseRequested?.Invoke();
        head.AddChild(close);

        _summary = new Label();
        _body.AddChild(_summary);
        _stability = new Label { MouseFilter = MouseFilterEnum.Stop };
        Tooltips.Attach(_stability, () => _econ is null ? null : new TooltipContent(null, _econ.StabilityBreakdown));
        _body.AddChild(_stability);
        _body.AddChild(new HSeparator());

        _lines = new Label { MouseFilter = MouseFilterEnum.Stop };
        Tooltips.Attach(_lines, () => _econ is null ? null : new TooltipContent("Last month. Hover the treasury in the top bar for the same breakdown.", _econ.Expenses));
        _body.AddChild(_lines);
        _balance = new Label();
        _body.AddChild(_balance);
        _body.AddChild(new HSeparator());

        foreach (var (key, label) in new[] { ("tax", "Tax rate"), ("military", "Military"), ("development", "Development"), ("research", "Research"), ("social", "Social") })
        {
            var row = new HBoxContainer();
            _body.AddChild(row);
            var name = new Label { Text = label, CustomMinimumSize = new Vector2(100, 0), MouseFilter = MouseFilterEnum.Stop };
            var k = key;
            Tooltips.Attach(name, () => _econ is null ? null : Find(k)?.Tooltip);
            row.AddChild(name);
            var slider = new HSlider { Step = 0.0025, CustomMinimumSize = new Vector2(170, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter, FocusMode = FocusModeEnum.None };
            slider.DragStarted += () => _dragging = true;
            slider.DragEnded += changed => { _dragging = false; if (changed) Send(); };
            slider.ValueChanged += _ => { ShowSliderValue(k); if (!_dragging && !_updating) Send(); };
            row.AddChild(slider);
            var value = new Label { CustomMinimumSize = new Vector2(150, 0) };
            row.AddChild(value);
            _sliders[key] = (slider, value);
        }
        _auto = new CheckBox { Text = "Auto-invest the development fund", FocusMode = FocusModeEnum.None };
        _auto.Toggled += on => { if (!_updating && _econ is not null) CommandIssued?.Invoke(new SetAutoInvestCommand { Nation = _econ.Nation, Enabled = on }); };
        Tooltips.Attach(_auto, "On: development money is spent each month where it adds the most GDP per $.\nOff: it accumulates; invest by hand from the province panel.");
        _body.AddChild(_auto);
    }

    private BudgetSlider? Find(string key)
    {
        if (_econ is null) return null;
        foreach (var s in _econ.Sliders) if (s.Key == key) return s;
        return null;
    }

    private static string Pct(double v) => v.ToString("P1", CultureInfo.InvariantCulture);

    private void ShowSliderValue(string key)
    {
        var s = Find(key);
        if (s is null) return;
        var (slider, label) = _sliders[key];
        label.Text = $"{Pct(slider.Value)}  ≈ {EconomyPresentation.Money(slider.Value * s.MonthlyAmount)}/mo";
    }

    private void Send()
    {
        if (_econ is null) return;
        CommandIssued?.Invoke(new SetBudgetCommand
        {
            Nation = _econ.Nation,
            TaxRate = _sliders["tax"].Slider.Value,
            Military = _sliders["military"].Slider.Value,
            Development = _sliders["development"].Slider.Value,
            Research = _sliders["research"].Slider.Value,
            Social = _sliders["social"].Slider.Value,
        });
    }

    public void Update(WorldSnapshot snap)
    {
        if (ReferenceEquals(snap.PlayerEconomy, _econ) && _econ is not null) return;
        _econ = snap.PlayerEconomy;
        if (_econ is not { } e)
        {
            _title.Text = "BUDGET";
            _summary.Text = "You are observing. Choose a nation (\"Play as\" in the province panel) to manage its budget.";
            _lines.Text = _balance.Text = _stability.Text = "";
            foreach (var (s, l) in _sliders.Values) { s.Editable = false; l.Text = ""; }
            _auto.Disabled = true;
            return;
        }
        _title.Text = $"BUDGET — {snap.Nation(e.Nation).Name}";
        _summary.Text =
            $"GDP {EconomyPresentation.Money(e.Gdp)} ({e.TierName}), {e.GdpPerCapita:N0} $ per person, growth {Pct(e.Growth)}\n" +
            $"Treasury {EconomyPresentation.Money(e.Treasury)}   Development fund {EconomyPresentation.Money(e.DevelopmentFund)}\n" +
            $"Debt {EconomyPresentation.Money(e.Debt)} ({Pct(e.DebtRatio)} of GDP), rating {e.Rating}, average interest {Pct(e.InterestRate)}, new loans {Pct(e.MarketRate)}" +
            (e.DefaultMonthsLeft > 0 ? $"\nIN DEFAULT: {e.DefaultMonthsLeft} months before lenders return" + (e.Austerity > 0 ? $"; {Pct(e.Austerity)} of spending was cut" : "") : "");
        _stability.Text = $"Stability {e.Stability:+0.00;-0.00;0.00} (moving toward {e.StabilityBreakdown.Total:+0.00;-0.00;0.00}; hover for reasons)";
        var c = CultureInfo.InvariantCulture;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Income   {EconomyPresentation.Money(e.Income.Total)}/mo");
        foreach (var l in e.Expenses.Lines) sb.AppendLine($"   {l.Label,-16} {EconomyPresentation.Money(l.Value)}");
        sb.Append($"Spending {EconomyPresentation.Money(e.Expenses.Total)}/mo");
        _lines.Text = sb.ToString();
        _balance.Text = $"Balance {(e.Balance >= 0 ? "+" : "")}{EconomyPresentation.Money(e.Balance)} per month";
        _balance.Modulate = e.Balance >= 0 ? new Color(0.6f, 0.95f, 0.55f) : new Color(1f, 0.5f, 0.45f);

        if (!_dragging)
        {
            _updating = true;
            foreach (var s in e.Sliders)
            {
                var (slider, _) = _sliders[s.Key];
                slider.MinValue = s.Min;
                slider.MaxValue = s.Max;
                slider.Value = s.Value;
                slider.Editable = true;
                ShowSliderValue(s.Key);
            }
            _auto.Disabled = false;
            _auto.ButtonPressed = e.AutoInvest;
            _updating = false;
        }
        ResetSize();
    }
}
