using System;
using System.Globalization;
using System.Linq;
using Godot;
using Meridian.Sim.Commands;
using Meridian.Sim.Economy;
using Meridian.Sim.Energy;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Presentation;

namespace Meridian.Client.Ui;

/// <summary>
/// The energy panel (N): the player's grid (demand, mix, price and reserve), public plant building and plant policy,
/// power links with neighbours, and the electricity subsidy. Every figure comes from the snapshot; buttons only send commands.
/// </summary>
public partial class EnergyPanel : PanelContainer
{
    public event Action<ICommand>? CommandIssued;
    public event Action? CloseRequested;

    public const int Width = 900;
    private static readonly double[] BuildSizes = { 1, 5, 20 };
    private static readonly double[] LinkSizes = { 1, 5 };
    private Label _title = null!, _summary = null!, _subsidyText = null!, _overviewNote = null!;
    private GridContainer _response = null!;
    private Label _responseNote = null!;
    public const int ClimateTab = 5;
    private Label _global = null!, _exposure = null!, _emergencies = null!;
    private Label _climate = null!;
    private TabContainer _tabs = null!;
    private GridContainer _mix = null!, _plants = null!, _building = null!, _links = null!;
    private HSlider _subsidy = null!;
    private Button _subsidyApply = null!;
    private PlayerEnergy? _e;
    private EnergyWorldSnapshot? _w;

    private static string Money(double bn) => EconomyPresentation.Money(bn);
    private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
    private static string Pct(double v) => F(v, "P0");
    private static string Twh(double v) => v >= 100 ? F(v, "N0") : F(v, "N1");

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 0);
        var style = new StyleBoxFlat { BgColor = new Color(0.09f, 0.1f, 0.13f, 0.98f), BorderColor = new Color(0.55f, 0.5f, 0.35f) };
        style.SetBorderWidthAll(1);
        style.SetContentMarginAll(12);
        AddThemeStyleboxOverride("panel", style);
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 6);
        AddChild(body);

        var head = new HBoxContainer();
        body.AddChild(head);
        _title = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _title.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.45f));
        head.AddChild(_title);
        var close = new Button { Text = "Close (N)", FocusMode = FocusModeEnum.None };
        close.Pressed += () => CloseRequested?.Invoke();
        head.AddChild(close);
        _summary = new Label { MouseFilter = MouseFilterEnum.Stop };
        Tooltips.Attach(_summary, () => _e is null ? null : new TooltipContent(null, _e.Price));
        body.AddChild(_summary);
        _climate = new Label { MouseFilter = MouseFilterEnum.Stop };
        _climate.AddThemeColorOverride("font_color", new Color(0.65f, 0.87f, 0.95f));
        Tooltips.Attach(_climate, () => _w is null ? null : new TooltipContent(
            $"Global emissions at annual rates\nPower {_w.Climate.PowerMt:N0} Mt    Industry {_w.Climate.IndustryMt:N0} Mt\n" +
            $"Removed {_w.Climate.RemovedMt:N0} Mt/yr    Cooling {_w.Climate.Cooling:F2}°C    Incidents {_w.Climate.Incidents}\n" +
            $"Since campaign start    {_w.Climate.Storms:N0} storms    {_w.Climate.Floods:N0} provinces flooded\n" +
            $"{_w.Climate.Displaced:N0} people relocated to capitals", null));
        body.AddChild(_climate);

        _tabs = new TabContainer { CustomMinimumSize = new Vector2(Width - 24, 420) };
        body.AddChild(_tabs);
        _mix = Tab("Overview", 7, out var overview);
        _overviewNote = Note(overview);
        _plants = Tab("Plants", 10, out var plantsBox);
        plantsBox.AddChild(new HSeparator());
        plantsBox.AddChild(new Label { Text = "Under construction:" });
        _building = new GridContainer { Columns = 5 };
        _building.AddThemeConstantOverride("h_separation", 18);
        plantsBox.AddChild(_building);
        _links = Tab("Links", 8, out var linksBox);
        var linkNote = Note(linksBox);
        linkNote.Text = "Power links let neighbours trade electricity: the dearer side imports the cheaper side's spare power, up to the link's size. " +
                        "Each side pays half the cost. Rivals refuse; undersea links need transmission technology.";

        var subsidyBox = new VBoxContainer { Name = "Subsidy" };
        subsidyBox.AddThemeConstantOverride("separation", 8);
        _tabs.AddChild(subsidyBox);
        _subsidyText = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(Width - 60, 0) };
        subsidyBox.AddChild(_subsidyText);
        var row = new HBoxContainer();
        subsidyBox.AddChild(row);
        _subsidy = new HSlider { MinValue = 0, MaxValue = 0.6, Step = 0.01, CustomMinimumSize = new Vector2(420, 0) };
        row.AddChild(_subsidy);
        var value = new Label { CustomMinimumSize = new Vector2(60, 0) };
        row.AddChild(value);
        _subsidy.ValueChanged += v => value.Text = Pct(v);
        _subsidyApply = new Button { Text = "Set subsidy", FocusMode = FocusModeEnum.None };
        _subsidyApply.Pressed += () =>
        {
            if (_e is { } e) CommandIssued?.Invoke(new SetEnergySubsidyCommand { Nation = e.Nation, Subsidy = Math.Round(_subsidy.Value, 2) });
        };
        Tooltips.Attach(_subsidyApply, "The state pays this share of every electricity bill: cheaper power for industry and happier voters, paid from the budget.");
        row.AddChild(_subsidyApply);
        _response = Tab("Climate response", 5, out var box);
        _responseNote = Note(box);
        Tab("Climate", 1, out var climate);
        _emergencies = Section(climate, "EMERGENCIES");
        _exposure = Section(climate, "NATIONAL EXPOSURE");
        _global = Section(climate, "GLOBAL CLIMATE");
        Tooltips.Attach(_global, () => _w == null ? null : new TooltipContent("Annual rates. Counts below the totals cover the entire campaign.", FigureDetails.Emissions(_w.Climate)));
        Tooltips.Attach(_overviewNote, () => _e == null ? null : new TooltipContent(null, _e.DemandBreakdown));
    }

    private static Label Section(VBoxContainer box, string heading)
    {
        var text = Note(box);
        text.Modulate = Colors.White;
        var title = new Label { Text = heading, Modulate = new Color(0.65f, 0.87f, 0.95f) };
        box.AddChild(title);
        box.MoveChild(title, 0);
        return text;
    }

    private void UpdateClimate(WorldSnapshot snap)
    {
        var c = snap.EnergyWorld!.Climate;
        _global.Text = $"Power {c.PowerMt:N0} Mt/yr     Industry {c.IndustryMt:N0} Mt/yr     Removed {c.RemovedMt:N0} Mt/yr\n" +
            $"Since 1999    {c.Storms:N0} storms    {c.Floods:N0} flooded provinces    {c.Displaced:N0} displaced";
        _exposure.Text = "Open the Risk map (R twice) to inspect provincial exposure.";
        _emergencies.Text = "Choose a nation to see its emergencies.";
        if (snap.Crises is not { } v) return;
        var local = snap.ClimateRisks.Where((_, i) => snap.ProvinceOwner[i] == snap.PlayerNation).ToArray();
        int Count(Exposure flag) => local.Count(r => r.Hazards.HasFlag(flag));
        _exposure.Text = $"Low coast {Count(Exposure.Coast)}    With walls {Count(Exposure.Walls)}    Heat {Count(Exposure.Heat)}    Drought {Count(Exposure.Drought)}    Flooded {Count(Exposure.Flooded)}\n" +
            $"Monthly impacts    Drought {local.Count(r => r.DroughtLoss > 0)}    Storm or flood {local.Count(r => r.Event != WeatherEvent.None)}    Heating +{local.FirstOrDefault().Heating:P1}    Risk map (R twice)";
        string active = v.Active.Length == 0 ? "No active emergencies" :
            string.Join("    ", v.Active.Select(x => $"{x.Name} · {x.Months} mo"));
        _emergencies.Text = $"{active}\nOutput loss {v.OutputLoss:P1}    Crop loss {v.CropLoss:P1}    Relief policy {(v.Relief ? "on" : "off")} · Change in Budget (F)";
        if (v.Dispute != null) _emergencies.Text += $"\nWater dispute with {v.Dispute}";
        if (v.Arrivals > 0) _emergencies.Text += $"\nRefugee arrivals this year    {v.Arrivals:N0}";
        if (v.Departures > 0) _emergencies.Text += $"\n{v.Cause} displaced {v.Departures:N0} people to {v.Destination} this year.";
    }

    private static Label Note(VBoxContainer box)
    {
        var l = new Label { Modulate = new Color(1, 1, 1, 0.7f), AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(Width - 60, 0) };
        box.AddChild(l);
        box.MoveChild(l, 0);
        return l;
    }

    private GridContainer Tab(string name, int columns, out VBoxContainer box)
    {
        var scroll = new ScrollContainer { Name = name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _tabs.AddChild(scroll);
        box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(box);
        var grid = new GridContainer { Columns = columns };
        grid.AddThemeConstantOverride("h_separation", 16);
        grid.AddThemeConstantOverride("v_separation", 3);
        box.AddChild(grid);
        return grid;
    }

    private static void Clear(Node n)
    {
        foreach (var c in n.GetChildren()) { n.RemoveChild(c); c.QueueFree(); }
    }

    private static Label Cell(Node grid, string text, Color? color = null, string? tip = null, Func<TooltipContent?>? tipFn = null)
    {
        var l = new Label { Text = text };
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        if (tip is not null || tipFn is not null)
        {
            l.MouseFilter = MouseFilterEnum.Stop;
            if (tipFn is not null) Tooltips.Attach(l, tipFn); else Tooltips.Attach(l, tip!);
        }
        grid.AddChild(l);
        if (tip is null && tipFn is null) Tooltips.AttachCell(l);
        return l;
    }

    private static void Header(Node grid, params string[] names)
    {
        foreach (var n in names) Cell(grid, n, new Color(0.75f, 0.8f, 0.9f));
    }

    private Button SmallButton(Node parent, string text, bool enabled, string tip, Func<ICommand> command)
    {
        var b = new Button { Text = text, Disabled = !enabled, FocusMode = FocusModeEnum.None };
        b.Pressed += () => CommandIssued?.Invoke(command());
        Tooltips.Attach(b, tip);
        parent.AddChild(b);
        return b;
    }

    private void UpdateResponse(ResponseView? view)
    {
        Clear(_response);
        if (view == null)
        {
            _responseNote.Text = "Choose a nation to manage climate commitments and adaptation.";
            return;
        }
        string target = view.Target is double t ? F(t, "N3") : "unsigned";
        string membership = view.Member ? "Member" : "Outside accord";
        _responseNote.Text = $"{membership}    {view.Compliant}/{view.Members} signatories on target    " +
            $"Net Mt per $bn GDP {view.Intensity:N3}    Target {target}\n" +
            $"Green lobbying {view.Lobby:+0.0%;-0.0%;0%}    Relocated {view.Relocated:N0}    " +
            (view.Fusion ? "Fusion grid    " : "") + (view.Coordinated ? "Coordinated shading    " : "") +
            (view.Suspended ? "Default suspends spending" : "Hover for effects. Cancelling loses progress.");
        Header(_response, "Policy or project", "Status", "Monthly cost", "Action", "Availability");
        foreach (var row in view.Choices)
        {
            Cell(_response, row.Name, tip: row.Description);
            Cell(_response, row.Status);
            Cell(_response, Money(row.MonthlyCost));
            SmallButton(_response, row.Button, row.Problem == null, row.Problem ?? row.Description, () =>
                new ClimateCommand { Nation = view.Nation, Action = row.Action, Enable = row.Enable });
            var note = Cell(_response, row.Problem ?? "", tip: row.Problem);
            note.CustomMinimumSize = new Vector2(255, 0);
            note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        }
    }

    public void Update(WorldSnapshot snap)
    {
        if (ReferenceEquals(snap.PlayerEnergy, _e) && ReferenceEquals(snap.EnergyWorld, _w) && _w is not null) return;
        _e = snap.PlayerEnergy;
        _w = snap.EnergyWorld;
        Clear(_mix);
        Clear(_plants);
        Clear(_building);
        Clear(_links);
        if (_w is null) return;
        UpdateResponse(snap.ClimateResponse);
        UpdateClimate(snap);
        var c = _w.Climate;
        string next = c.NextStage is double limit ? $"Next stage +{limit:F1}°C" : "Highest stage";
        _climate.Text = $"World CO₂  {(c.PowerMt + c.IndustryMt - c.RemovedMt) / 1000:N1} Gt/yr     Warming +{c.Temperature:F2}°C     Stage +{c.Stage:F1}°C     {next}";
        if (_e is not { } e)
        {
            _title.Text = "ENERGY";
            _summary.Text = "You are observing. Choose a nation to run its grid. The Power map mode (V) shows prices everywhere.";
            _overviewNote.Text = _subsidyText.Text = "";
            ResetSize();
            return;
        }
        var bad = new Color(1f, 0.5f, 0.45f);
        var good = new Color(0.6f, 0.95f, 0.55f);
        var me = snap.Nation(e.Nation);
        _title.Text = $"ENERGY — {me.Name}";
        _summary.Text = $"Price ${F(e.ConsumerPerMwh, "0.0")}/MWh ({F(e.PriceIndex, "0.00")}× 1999, hover)   Demand {Twh(e.Demand)} TWh/yr   " +
                        $"Reserve {F(e.Margin, "0.00")} (want {F(e.TargetMargin, "0.00")})" +
                        (e.Shortfall > 0.001 ? $"   BLACKOUTS {Pct(e.Shortfall)}" : "") +
                        $"\nImports {Twh(e.Imports)} TWh   Exports {Twh(e.Exports)} TWh   Wind and solar {Pct(e.VariableShare)} (grid absorbs {Pct(e.FlexCap)} easily)   " +
                        $"CO₂ {F(e.EmissionsMt, "N0")} Mt";

        // Overview: the mix.
        _overviewNote.Text = $"Demand follows GDP, falls with efficiency, rises with electrification and AI ({Twh(e.Demand)} TWh, hover the row below). " +
                             "Investors build what is cheapest; the state can build too (Plants tab).";
        Header(_mix, "Plant", "Capacity", "Output", "Share", "Build cost", "Cost of power", "Policy");
        var generation = FigureDetails.Energy(e, _w);
        double total = Math.Max(1e-9, e.Plants.Sum(p => p.Generation));
        foreach (var p in e.Plants)
        {
            var info = _w.Plants[p.Plant];
            if (p.Capacity < 0.01 && p.Building < 0.01 && p.BuildProblem is not null) continue;
            Cell(_mix, info.Name, new Color(info.Color).Lightened(0.35f), info.Description);
            Cell(_mix, $"{F(p.Capacity, "N1")} GW" + (p.Building > 0.01 ? $" (+{F(p.Building, "N1")})" : ""));
            Cell(_mix, $"{Twh(p.Generation)} TWh", tipFn: () => new TooltipContent(info.Description, generation));
            Cell(_mix, Pct(p.Generation / total), tipFn: () => new TooltipContent($"{info.Name} · {p.Generation:N2} of {total:N2} TWh", generation));
            Cell(_mix, $"{Money(p.CapexPerGw)}/GW", null, "Today's cost to build a GW: falls as the world builds more and as our technology improves.");
            Cell(_mix, $"${F(p.LcoePerMwh, "0")}/MWh", null, "Levelised cost: capital, upkeep and fuel per MWh over the plant's life at a typical load.");
            Cell(_mix, PolicyName(p.Policy), p.Policy <= 0 ? bad : p.Policy > 1 ? good : null);
        }
        Cell(_mix, "Demand", null, null, () => new TooltipContent(null, e.DemandBreakdown));
        Cell(_mix, $"{Twh(e.Demand)} TWh (hover)", tipFn: () => new TooltipContent(null, e.DemandBreakdown));
        for (int i = 1; i < 6; i++) Cell(_mix, "");

        // Plants: build and policy.
        Header(_plants, "Plant", "Have", "Build cost", "Cost/MWh", "", "", "", "Ban", "Neutral", "Favour");
        foreach (var p in e.Plants)
        {
            var info = _w.Plants[p.Plant];
            string tip = info.Description + $"\nFirm capacity {Pct(info.Firm)}, typical load {Pct(info.Cf)}, builds in {F(info.BuildYears, "0.#")} years, lasts {F(info.LifeYears, "0")}." +
                         (info.Unlock.Length > 0 ? $"\nNeeds {info.Unlock}." : "");
            Cell(_plants, info.Name, new Color(info.Color).Lightened(0.35f), tip);
            Cell(_plants, $"{F(p.Capacity, "N1")} GW");
            Cell(_plants, $"{Money(p.CapexPerGw)}/GW");
            Cell(_plants, $"${F(p.LcoePerMwh, "0")}");
            foreach (var gw in BuildSizes)
            {
                int nation = e.Nation;
                string id = info.Id;
                double size = gw;
                SmallButton(_plants, $"+{F(gw, "0")} GW", p.BuildProblem is null,
                    p.BuildProblem ?? $"Build {F(gw, "0")} GW for {Money(p.CapexPerGw * gw)}, paid monthly from the budget over {F(info.BuildYears, "0.#")} years.",
                    () => new BuildPlantCommand { Nation = nation, Plant = id, Gw = size });
            }
            foreach (var (label, w) in new[] { ("Ban", 0.0), ("Neutral", 1.0), ("Favour", 1.5) })
            {
                int nation = e.Nation;
                string id = info.Id;
                double weight = w;
                SmallButton(_plants, Math.Abs(p.Policy - w) < 0.01 ? $"[{label}]" : label, Math.Abs(p.Policy - w) >= 0.01,
                    w <= 0 ? "Ban new plants of this type; existing ones close within ten years." : w > 1 ? "Steer investors toward this type." : "Let investors choose on cost.",
                    () => new SetPlantPolicyCommand { Nation = nation, Plant = id, Weight = weight });
            }
        }
        Header(_building, "Plant", "Size", "Progress", "Who pays", "Months left");
        if (e.Construction.Length == 0) Cell(_building, "nothing");
        foreach (var b in e.Construction)
        {
            Cell(_building, b.Name);
            Cell(_building, $"{F(b.Gw, "N1")} GW");
            Cell(_building, Pct(b.Progress));
            Cell(_building, b.Public ? $"state, {Money(b.MonthlyCost)}/month" : "private investors");
            Cell(_building, b.MonthsLeft.ToString(CultureInfo.InvariantCulture));
        }

        // Links.
        Header(_links, "Neighbour", "Link", "Building", "Flow to us", "Their price", "Cost/GW", "", "");
        foreach (var l in e.Links)
        {
            Cell(_links, l.Name + (l.Sea ? " (sea)" : ""));
            Cell(_links, l.Gw > 0 ? $"{F(l.Gw, "N1")} GW" : "-");
            Cell(_links, l.BuildingGw > 0 ? $"{F(l.BuildingGw, "N1")} GW" : "-");
            Cell(_links, Math.Abs(l.FlowIn) > 0.05 ? $"{(l.FlowIn > 0 ? "+" : "")}{Twh(l.FlowIn)} TWh" : "-", l.FlowIn > 0.05 ? good : null,
                "TWh a year: positive means we import.");
            Cell(_links, l.PricePerMwh > 0 ? $"${F(l.PricePerMwh, "0")}/MWh" : "-", l.PricePerMwh > 0 && l.PricePerMwh < e.ConsumerPerMwh * 0.9 ? good : null);
            Cell(_links, $"{Money(l.CostPerGw)}", null, "Our half of the cost of each GW.");
            foreach (var gw in LinkSizes)
            {
                int nation = e.Nation, other = l.Nation;
                double size = gw;
                SmallButton(_links, $"+{F(gw, "0")} GW", l.Problem is null,
                    l.Problem ?? $"Build {F(gw, "0")} GW of link; our half costs {Money(l.CostPerGw * gw)} from the treasury now.",
                    () => new BuildPowerLinkCommand { Nation = nation, Target = other, Gw = size });
            }
        }

        // Subsidy.
        _subsidyText.Text = $"Electricity subsidy: the state pays {Pct(e.Subsidy)} of every bill, {Money(e.SubsidyCostPerYear)} a year. " +
                            $"Public power plants under construction cost {Money(e.PublicBuildPerMonth)} a month. Both appear in the budget (F).";
        _subsidy.MaxValue = e.SubsidyMax;
        if (!_subsidy.HasFocus()) _subsidy.Value = e.Subsidy;
        ResetSize();
    }

    private static string PolicyName(double w) => w <= 0 ? "banned" : w < 0.95 ? "discouraged" : w > 1.05 ? "favoured" : "neutral";

    public void ShowTab(int index) => _tabs.CurrentTab = Math.Clamp(index, 0, _tabs.GetTabCount() - 1);
}
