using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using static Meridian.Sim.Economy.EconomyPresentation;
using Meridian.Sim.Commands;
using Meridian.Sim.Economy;
using Meridian.Sim.EnvironmentModel;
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

    public const int Width = 540;
    private VBoxContainer _body = null!;
    private Label _title = null!, _summary = null!, _balance = null!, _stability = null!, _strain = null!;
    private GridContainer _expenses = null!;
    private HBoxContainer _metrics = null!, _flows = null!;
    private Label _gdp = null!, _cash = null!, _debt = null!, _income = null!, _spending = null!;
    private ProgressBar _strainBar = null!;
    internal readonly Trend CashTrend = new();
    private CheckBox _relief = null!;
    private CrisisView? _crises;
    private CheckBox _auto = null!;
    private readonly Dictionary<string, (HSlider Slider, Label Value)> _sliders = new();
    private PlayerEconomy? _econ;
    private bool _dragging, _updating;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 0);
        AddThemeStyleboxOverride("panel", UiTheme.Window(UiTheme.Gold));
        var column = new VBoxContainer();
        AddChild(column);
        var head = new HBoxContainer();
        column.AddChild(head);
        // Keep the close action fixed and give the whole form one scroll owner.
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        column.AddChild(scroll);
        _body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _body.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_body);
        _title = UiTheme.Heading(head);
        UiTheme.Close(head, "F", () => CloseRequested?.Invoke());

        _metrics = new HBoxContainer();
        _body.AddChild(_metrics);
        _gdp = UiTheme.Metric(_metrics, "Annual GDP");
        _cash = UiTheme.Metric(_metrics, "Treasury");
        _debt = UiTheme.Metric(_metrics, "Debt");
        CashTrend.Configure(_body, "Treasury", Money);
        _summary = UiTheme.Caption(new Label { MouseFilter = MouseFilterEnum.Stop });
        Tooltips.Attach(_summary, () => _econ is { } e
            ? new TooltipContent($"Debt / GDP {e.DebtRatio:P1}   ·   Interest {e.InterestRate:P1}\n{Tooltips.Describe(e.Income)}", FigureDetails.Accounts(e)) : null);
        _body.AddChild(_summary);
        _stability = UiTheme.Caption(new Label { MouseFilter = MouseFilterEnum.Stop });
        Tooltips.Attach(_stability, () => _econ is null ? null : new TooltipContent(null, _econ.StabilityBreakdown));
        _body.AddChild(_stability);
        _strain = UiTheme.Caption(new Label { MouseFilter = MouseFilterEnum.Stop });
        Tooltips.Attach(_strain, () => _econ is null ? null : new TooltipContent("Ageing, military overreach, debt, lost industries and a government without direction build strain over years. In decline, infrastructure, industry and skills wear out faster than we renew them.", _econ.StrainBreakdown));
        _body.AddChild(_strain);
        _body.AddChild(new HSeparator());

        _strainBar = UiTheme.Meter(_body);
        _flows = new HBoxContainer();
        _body.AddChild(_flows);
        _income = UiTheme.Metric(_flows, "Income / mo");
        _spending = UiTheme.Metric(_flows, "Spending / mo");
        _balance = UiTheme.Metric(_flows, "Balance / mo");
        Tooltips.Attach(_balance, () => _econ == null ? null : new TooltipContent(null, FigureDetails.Budget(_econ)));
        Tooltips.Attach(_spending, () => _econ == null ? null : new TooltipContent("Last month. Hover the treasury in the top bar for the same breakdown.", _econ.Expenses));
        Tooltips.Attach(_income, () => _econ == null ? null : new TooltipContent(null, _econ.Income));
        foreach (var text in new[] { _summary, _stability, _strain })
            text.AutowrapMode = TextServer.AutowrapMode.WordSmart;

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
            var value = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, HorizontalAlignment = HorizontalAlignment.Right };
            TooltipContent? Detail() => Find(k) is { } s
                ? new TooltipContent($"{s.Tooltip}\nAllowed {s.Min:P1} to {s.Max:P1}\nOne percentage point ≈ {EconomyPresentation.Money(s.MonthlyAmount / 100)}/month") : null;
            Tooltips.Attach(value, Detail);
            Tooltips.Attach(slider, Detail);
            row.AddChild(value);
            _sliders[key] = (slider, value);
        }
        _auto = new CheckBox { Text = "Auto-invest the development fund", FocusMode = FocusModeEnum.None };
        _auto.Toggled += on => { if (!_updating && _econ is not null) CommandIssued?.Invoke(new SetAutoInvestCommand { Nation = _econ.Nation, Enabled = on }); };
        Tooltips.Attach(_auto, "On: development money is spent each month where it adds the most GDP per $.\nOff: it accumulates; invest by hand from the province panel.");
        _body.AddChild(_auto);
        _relief = new CheckBox { FocusMode = FocusModeEnum.None };
        _relief.Toggled += on =>
        {
            if (!_updating && _econ is not null)
                CommandIssued?.Invoke(new ReliefCommand { Nation = _econ.Nation, Enabled = on });
        };
        Tooltips.Attach(_relief, ReliefDetails);
        _body.AddChild(_relief);
        _expenses = new GridContainer { Columns = 2 };
        _body.AddChild(_expenses);
        Tooltips.Attach(_expenses, () => _econ == null ? null : new TooltipContent("Last month. Hover the treasury in the top bar for the same breakdown.", _econ.Expenses));
    }

    private TooltipContent? ReliefDetails()
    {
        if (_crises is not { } c) return null;
        var text = new System.Text.StringBuilder();
        text.AppendLine($"Each emergency costs {EconomyPresentation.Money(c.MonthlyCost)}/month while active.");
        text.AppendLine($"Relief cuts losses and unrest by {c.Reduction:P0}. Funding pauses in default.");
        foreach (var row in c.Active) text.AppendLine($"{row.Name} · {row.Months} months including this month");
        if (!c.Active.IsEmpty) text.AppendLine($"Output loss {c.OutputLoss:P1}    Additional crop loss {c.CropLoss:P1}");
        if (c.Dispute != null) text.AppendLine($"Water dispute with {c.Dispute}");
        if (c.Arrivals > 0) text.AppendLine($"Refugees received this year {c.Arrivals:N0}");
        if (c.Destination != null) text.AppendLine($"{c.Cause} · {c.Departures:N0} people fled to {c.Destination}");
        return new TooltipContent(text.ToString().TrimEnd());
    }

    private BudgetSlider? Find(string key)
    {
        if (_econ is null) return null;
        foreach (var s in _econ.Sliders) if (s.Key == key) return s;
        return null;
    }

    private static string Pct(double v) => (v * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%";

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
        _crises = snap.Crises;
        _relief.Visible = _crises != null;
        _metrics.Visible = _flows.Visible = _strainBar.Visible = CashTrend.Visible = _econ != null;
        foreach (var child in _expenses.GetChildren()) { _expenses.RemoveChild(child); child.QueueFree(); }
        if (_crises is { } crisis)
        {
            _relief.SetPressedNoSignal(crisis.Relief);
            _relief.Text = $"Emergency relief · {crisis.Active.Length} active (hover)";
        }
        if (_econ is not { } e)
        {
            _title.Text = "BUDGET";
            _summary.Text = "You are observing. Choose a nation (\"Play as\" in the province panel) to manage its budget.";
            _stability.Text = _strain.Text = "";
            foreach (var (s, l) in _sliders.Values) { s.Editable = false; l.Text = ""; }
            _auto.Disabled = true;
            return;
        }
        _title.Text = $"BUDGET — {snap.Nation(e.Nation).Name}";
        _gdp.Text = Money(e.Gdp);
        _cash.Text = Money(e.Treasury);
        _debt.Text = Money(e.Debt);
        _summary.Text = $"{e.TierName}  ·  ${e.GdpPerCapita:N0} per person  ·  Growth {Pct(e.Growth)}  ·  Fund {Money(e.DevelopmentFund)}\n" +
            $"Debt / GDP {Pct(e.DebtRatio)}  ·  {e.Rating}  ·  Interest {Pct(e.InterestRate)}  ·  New loans {Pct(e.MarketRate)}" +
            (e.DefaultMonthsLeft > 0 ? $"\nIN DEFAULT · {e.DefaultMonthsLeft} months before lenders return" + (e.Austerity > 0 ? $" · {Pct(e.Austerity)} cut" : "") : "");
        _stability.Text = $"Stability {e.Stability:+0.00;-0.00;0.00}  →  {e.StabilityBreakdown.Total:+0.00;-0.00;0.00} target   ·   Hover for reasons";
        _strain.Text = $"Strain {e.Strain:0}  →  {e.StrainBreakdown.Total:0} target   ·   " + (e.Declining ? $"IN DECLINE until it falls to {e.RecoverAt:0}" : $"Decline begins at {e.DeclineAt:0}");
        _strainBar.Value = e.Strain;
        _income.Text = Money(e.Income.Total);
        _spending.Text = Money(e.Expenses.Total);
        _balance.Text = (e.Balance > 0 ? "+" : "") + Money(e.Balance);
        foreach (var line in e.Expenses.Lines.Where(l => l.Value != 0))
        {
            if (_expenses.GetChildCount() == 0)
            {
                _expenses.AddChild(UiTheme.Caption(new Label { Text = "Last month’s expenses" }));
                _expenses.AddChild(UiTheme.Caption(new Label { Text = "Amount", HorizontalAlignment = HorizontalAlignment.Right }));
            }
            _expenses.AddChild(new Label { Text = line.Label, SizeFlagsHorizontal = SizeFlags.ExpandFill });
            _expenses.AddChild(new Label { Text = Money(line.Value), HorizontalAlignment = HorizontalAlignment.Right });
        }
        if (snap.PlayerMilitary is { } forces && e.Gdp > 0)
        {
            double rate = Math.Ceiling(forces.FullFunding / e.Gdp / _sliders["military"].Slider.Step - 1e-9) * _sliders["military"].Slider.Step;
            _summary.Text += $"\nFull upkeep · {rate * 100:0.##}% GDP ({EconomyPresentation.Money(rate * e.Gdp / 12)}/mo)" +
                $"\nFunded · Army {forces.Funding:P0}   Navy {forces.Navy?.Funding:P0}   Air {forces.Air?.Funding:P0}";
            foreach (var item in e.Sliders)
                if (item.Key == "military" && rate > item.Max) _summary.Text += " · Above spending limit";
        }
        _balance.AddThemeColorOverride("font_color", e.Balance >= 0 ? UiTheme.Green : UiTheme.Red);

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

    }
}
