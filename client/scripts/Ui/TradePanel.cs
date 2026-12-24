using System;
using System.Globalization;
using System.Linq;
using Godot;
using Meridian.Sim.Commands;
using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;

namespace Meridian.Client.Ui;

/// <summary>
/// The trade panel (X): world prices, the player's goods (with mine expansion), trade agreements (sign, cancel,
/// candidates with the other side's reasons) and chokepoints. While it is open the map draws routes to the
/// player's partners. Every figure comes from the snapshot; buttons only send commands.
/// </summary>
public partial class TradePanel : PanelContainer
{
    public event Action<ICommand>? CommandIssued;
    public event Action? CloseRequested;

    public const int Width = 860;
    private Label _title = null!, _summary = null!;
    private TabContainer _tabs = null!;
    private GridContainer _market = null!, _goods = null!, _partners = null!, _candidates = null!, _chokes = null!;
    private Label _slots = null!, _goodsNote = null!;
    private MarketSnapshot? _m;
    private PlayerTrade? _t;

    private static string Money(double bn) => EconomyPresentation.Money(bn);
    private static string Pct(double v) => v.ToString("P0", CultureInfo.InvariantCulture);
    /// <summary>Price per unit in millions, with enough digits for cheap goods.</summary>
    private static string UnitPrice(double bn)
    {
        double m = bn * 1000;
        string f = m >= 100 ? "N0" : m >= 10 ? "N1" : m >= 1 ? "N2" : "N3";
        return m >= 1000 ? Money(bn) + "/u" : "$" + m.ToString(f, CultureInfo.InvariantCulture) + " m/u";
    }

    private static string Units(double u) => u >= 100 ? u.ToString("N0", CultureInfo.InvariantCulture) : u.ToString("N1", CultureInfo.InvariantCulture);

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 0);
        AddThemeStyleboxOverride("panel", UiTheme.Window(UiTheme.Green));
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 6);
        AddChild(body);

        var head = new HBoxContainer();
        body.AddChild(head);
        _title = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        UiTheme.Title(_title);
        head.AddChild(_title);
        var close = new Button { Text = "Close (X)", FocusMode = FocusModeEnum.None };
        UiTheme.CloseButton(close);
        close.Pressed += () => CloseRequested?.Invoke();
        head.AddChild(close);
        _summary = new Label { MouseFilter = MouseFilterEnum.Stop };
        Tooltips.Attach(_summary, () => _t is null ? null : new TooltipContent(null, _t.TradeEffect));
        body.AddChild(_summary);

        _tabs = new TabContainer { CustomMinimumSize = new Vector2(Width - 24, 420) };
        body.AddChild(_tabs);
        _market = Tab("World market", 7, out _);
        _goods = Tab("Our goods", 9, out var goodsBox);
        _goodsNote = new Label { Modulate = new Color(1, 1, 1, 0.7f), AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(Width - 60, 0) };
        goodsBox.AddChild(_goodsNote);
        goodsBox.MoveChild(_goodsNote, 0);
        _partners = Tab("Agreements", 6, out var agreeBox);
        _slots = new Label();
        Tooltips.Attach(_slots,"Map lines connect trading partners. Width and moving dots reflect total annual trade. Movement is illustrative and does not track individual vessels. Rival links are red.");
        agreeBox.AddChild(_slots);
        agreeBox.MoveChild(_slots, 0);
        agreeBox.AddChild(new HSeparator());
        agreeBox.AddChild(new Label { Text = "Nations we could sign with (best trade potential first):" });
        _candidates = new GridContainer { Columns = 4 };
        _candidates.AddThemeConstantOverride("h_separation", 18);
        agreeBox.AddChild(_candidates);
        _chokes = Tab("Chokepoints", 5, out _);
        _work = Tab("Workforce", 1, out _);
    }

    private GridContainer Tab(string name, int columns, out VBoxContainer box)
    {
        var scroll = new ScrollContainer { Name = name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _tabs.AddChild(scroll);
        box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(box);
        var grid = new GridContainer { Columns = columns };
        grid.AddThemeConstantOverride("h_separation", 18);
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
        UiTheme.Fold(l);
        grid.AddChild(l);
        if (tip is null && tipFn is null) Tooltips.AttachCell(l);
        return l;
    }

    private static void Header(Node grid, params string[] names)
    {
        foreach (var n in names) Cell(grid, n, new Color(0.75f, 0.8f, 0.9f));
    }

    private Button SmallButton(Node grid, string text, bool enabled, string tip, Func<ICommand> command)
    {
        var b = new Button { Text = text, Disabled = !enabled, FocusMode = FocusModeEnum.None };
        b.Pressed += () => CommandIssued?.Invoke(command());
        Tooltips.Attach(b, tip);
        grid.AddChild(b);
        return b;
    }

    public void Update(WorldSnapshot snap)
    {
        if (ReferenceEquals(snap.Market, _m) && ReferenceEquals(snap.PlayerTrade, _t) && _m is not null) return;
        _m = snap.Market;
        _t = snap.PlayerTrade;
        UpdateWorkforce(snap.Workforce);
        if (_m is null) return;
        var bad = new Color(1f, 0.5f, 0.45f);
        var good = new Color(0.6f, 0.95f, 0.55f);

        // World market.
        Clear(_market);
        Header(_market, "Good", "Price", "vs 1999", "Supply", "Demand", "Traded", "Short");
        foreach (var g in _m.Goods)
        {
            int first = _market.GetChildCount();
            Cell(_market, g.Name + (g.Strategic ? " ★" : ""), new Color(g.Color).Lightened(0.35f), g.Strategic ? "Strategic: depending on a rival for it is a vulnerability." : null);
            Cell(_market, UnitPrice(g.Price));
            Cell(_market, (g.PriceIndex * 100).ToString("N0", CultureInfo.InvariantCulture), g.PriceIndex > 1.2 ? bad : g.PriceIndex < 0.85 ? good : null,
                "Price index, 1999 = 100. Prices move toward the level where world supply meets demand.");
            Cell(_market, Units(g.Supply));
            Cell(_market, Units(g.Demand));
            Cell(_market, Units(g.Traded));
            Cell(_market, g.NationsShort > 0 ? $"{g.NationsShort} nations" : "-", g.NationsShort > 0 ? bad : null);
            Tooltips.ExplainRow(_market, first, FigureDetails.Market(g), $"Price {UnitPrice(g.Price)}   ·   1999 {UnitPrice(g.BasePrice)}\nPrice index {g.PriceIndex * 100:N2}   ·   {g.NationsShort} nations short");
        }

        // Chokepoints.
        Clear(_chokes);
        Header(_chokes, "Chokepoint", "Trade through it", "Our trade through it", "Shores held by", "Status");
        foreach (var c in _m.Chokepoints.OrderByDescending(c => c.Traffic))
        {
            Cell(_chokes, c.Name);
            Cell(_chokes, Money(c.Traffic) + "/yr");
            Cell(_chokes, _t is null ? "-" : Pct(c.PlayerExposure), c.PlayerExposure > 0.3 ? bad : null,
                "Share of our goods trade (both ways) that passes here. A blockade would force longer, dearer routes.");
            Cell(_chokes, c.Controllers);
            Cell(_chokes, c.Closed ? "CLOSED" : "open", c.Closed ? bad : null);
        }

        Clear(_goods);
        Clear(_partners);
        Clear(_candidates);
        if (_t is not { } t)
        {
            _title.Text = "TRADE — world market";
            _summary.Text = "You are observing. Choose a nation to see its trade.";
            _goodsNote.Text = _slots.Text = "";
            ResetSize();
            return;
        }
        var me = snap.Nation(t.Nation);
        _title.Text = $"TRADE — {me.Name}";
        _summary.Text = $"Exports {Money(t.ExportValue)}/yr   Imports {Money(t.ImportValue)}/yr   Trade is {Pct(t.Openness)} of GDP   " +
                        $"Effect on GDP {(t.TradeEffect.Total >= 0 ? "+" : "")}{Money(t.TradeEffect.Total)} (hover)" +
                        (t.Rivals.Length > 0 ? $"\nRivals: {string.Join(", ", t.Rivals)}" : "");

        // Our goods.
        _goodsNote.Text = "Units per year (1999 world output of each good = 1,000). Home production serves us first; agreement partners get first call on " +
                          "each other's surpluses and pay no spot premium. Expanding mines needs unused deposits (see the Resources map mode, O).";
        Header(_goods, "Good", "Make", "Use", "Import", "via deals", "Export", "Short", "Main supplier", "Mines");
        foreach (var pg in t.Goods)
        {
            var g = _m.Goods[pg.Good];
            int first = _goods.GetChildCount();
            Cell(_goods, g.Name, new Color(g.Color).Lightened(0.35f));
            Cell(_goods, Units(pg.Production), null, $"Capacity {Units(pg.Capacity)}");
            Cell(_goods, Units(pg.Demand));
            Cell(_goods, pg.Imports > 0.005 ? Units(pg.Imports) : "-");
            Cell(_goods, pg.Imports > 0.005 ? Pct(pg.AgreementImports / pg.Imports) : "-", pg.Imports > 0.005 && pg.AgreementImports < 0.5 * pg.Imports ? bad : null,
                "Share of imports that came through trade agreements.");
            Cell(_goods, pg.Exports > 0.005 ? Units(pg.Exports) : "-");
            Cell(_goods, pg.Shortage > 0.001 ? pg.Shortage.ToString("P1", CultureInfo.InvariantCulture) : "-", pg.Shortage > 0.001 ? bad : null);
            Cell(_goods, pg.TopSupplier > 0 ? $"{pg.TopSupplierName} {Pct(pg.TopSupplierShare)}" : "-", pg.RivalShare > 0.3 ? bad : null,
                pg.RivalShare > 0 ? $"Rivals supply {Pct(pg.RivalShare)} of our use." : null);
            Tooltips.ExplainRow(_goods, first, FigureDetails.Trade(pg, g.Name),
                $"Capacity {pg.Capacity:N2}   ·   Demand {pg.Demand:N2}   ·   Shortage {pg.Shortage:P1}\nImports under agreements {pg.AgreementImports:N2}   ·   Rival share {pg.RivalShare:P1}");
            if (g.Mined)
            {
                int nation = t.Nation;
                string id = g.Id;
                SmallButton(_goods, pg.ExpandUnits > 0 ? $"+{Units(pg.ExpandUnits)} for {Money(pg.ExpandCost)}" : "no deposits", pg.ExpandUnits > 0,
                    pg.ExpandUnits > 0 ? "Open new mines and wells (paid from the treasury). Mines also expand on their own while the price is high." : "We have no unused deposits of this.",
                    () => new ExpandExtractionCommand { Nation = nation, Good = id });
            }
            else Cell(_goods, "");
        }

        // Agreements and partners.
        _slots.Text = $"Trade agreements: {t.Agreements} of {t.MaxAgreements} slots. Our largest partners (billions per year):";
        Header(_partners, "Partner", "We sell", "We buy", "Route", "Agreement", "");
        foreach (var p in t.Partners)
        {
            Cell(_partners, p.Name + (p.Rival ? " (rival)" : ""), p.Rival ? bad : null);
            Cell(_partners, Money(p.Exports));
            Cell(_partners, Money(p.Imports));
            Cell(_partners, double.IsFinite(p.RouteKm) ? $"{p.RouteKm:N0} km" : "none", null, "Route cost in km-equivalent (land and port transfers cost more than sea).");
            Cell(_partners, p.Agreement ? "yes" : "no", p.Agreement ? good : null);
            int nation = t.Nation, other = p.Nation;
            if (p.Agreement)
                SmallButton(_partners, "Cancel", true, "End the agreement.", () => new CancelAgreementCommand { Nation = nation, Target = other });
            else
            {
                var cand = t.Candidates.FirstOrDefault(c => c.Nation == other);
                SmallButton(_partners, "Propose", t.Agreements < t.MaxAgreements && (cand?.Accepts ?? true),
                    cand is null ? "Offer a trade agreement." : $"{p.Name} would {(cand.Accepts ? "accept" : "refuse")}.",
                    () => new ProposeAgreementCommand { Nation = nation, Target = other });
            }
        }
        Header(_candidates, "Nation", "Trade potential", "Answer", "");
        foreach (var c in t.Candidates)
        {
            Cell(_candidates, c.Name);
            Cell(_candidates, Money(c.Potential) + "/yr", null, "Our surplus against their needs, and theirs against ours, at today's prices.");
            var cc = c;
            Cell(_candidates, c.Accepts ? "would accept" : "would refuse", c.Accepts ? good : bad, tipFn: () => new TooltipContent(null, cc.Acceptance));
            int nation = t.Nation, other = c.Nation;
            SmallButton(_candidates, "Propose", c.Accepts && t.Agreements < t.MaxAgreements,
                t.Agreements >= t.MaxAgreements ? "All agreement slots are in use." : "Offer a trade agreement.",
                () => new ProposeAgreementCommand { Nation = nation, Target = other });
        }
        ResetSize();
    }

    public void ShowTab(int index) => _tabs.CurrentTab = Math.Clamp(index, 0, _tabs.GetTabCount() - 1);
    private int _host;
    private GridContainer _work = null!;

    private void UpdateWorkforce(WorkforceView? w)
    {
        Clear(_work);
        if (w == null) { Cell(_work, "Choose a nation to manage production."); return; }
        var warning = new Color(1f, 0.65f, 0.45f);
        string mode = w.Automated ? "Automated production" : "Conventional production";
        Cell(_work, $"{mode}     Unemployment {w.Unemployment:P1}     Labor {w.Labor:+0.0;-0.0;0}     Stability {-w.Unrest:+0.0;-0.0;0}",
            tip: "Unemployment caused by automation. Labor and stability show the monthly target effects.");
        Cell(_work, $"Factory jobs {w.JobShare:+0.00%;-0.00%;0%}     Annual savings {Money(w.Savings)}     Pending moves {Money(w.Pending)}");
        Header(_work, w.Default ? "Default · benefits suspended and relocation bills deferred" : "Employment policy · monthly cost");
        var policy = new HBoxContainer();
        _work.AddChild(policy);
        void Choice(EmploymentPolicy p, string name, string tip) =>
            SmallButton(policy, (w.Policy == p ? "✓ " : "") + name, w.Policy != p, tip,
                () => new EmploymentCommand { Nation = w.Nation, Policy = p });
        Choice(EmploymentPolicy.None, "None", "Accept unrest as workers gradually find jobs.");
        Choice(EmploymentPolicy.Retraining, $"Retraining {Money(w.TrainingCost)}", "Accelerate re-employment.");
        Choice(EmploymentPolicy.BasicIncome, $"Basic income {Money(w.IncomeCost)}", "Reduce hardship immediately without speeding up recovery.");

        Header(_work, "Manufacturing · one-time move costs");
        var offer = w.Offers.FirstOrDefault(x => x.Id == _host) ?? w.Offers.FirstOrDefault();
        if (offer != null && w.Abroad.Length < Enum.GetValues<IndustrySector>().Length)
        {
            var hosts = new OptionButton { FitToLongestItem = false, CustomMinimumSize = new Vector2(730, 0) };
            foreach (var x in w.Offers)
                hosts.AddItem($"{x.Name}{(x.Rival ? " (rival)" : "")}   ·   Save {Money(x.Savings)}/yr   ·   Setup {Money(x.Setup)}", x.Id);
            hosts.Select(hosts.GetItemIndex(offer.Id));
            hosts.ItemSelected += i => { _host = hosts.GetItemId((int)i); UpdateWorkforce(w); };
            _work.AddChild(hosts);
            Cell(_work, offer.Rival ? "Rival host. Medicine and semiconductor production would be at risk."
                : "Moving production abroad costs domestic jobs and reduces Labor support.", offer.Rival ? warning : null);
        }
        else if (offer == null && !w.Automated)
            Cell(_work, "Offshoring requires an Advanced or Post-industrial economy, solvency and a profitable route.");

        foreach (var sector in Enum.GetValues<IndustrySector>())
        {
            string name = sector == IndustrySector.ConsumerGoods ? "Consumer goods" : sector.ToString();
            var site = w.Abroad.FirstOrDefault(x => x.Sector == sector);
            var row = new HBoxContainer();
            _work.AddChild(row);
            Cell(row, name).CustomMinimumSize = new Vector2(175, 0);
            if (site != null)
            {
                SmallButton(row, $"Reshore {Money(site.Cost)}", true, "Return production home. Automation cuts the cost.",
                    () => new RelocateCommand { Nation = w.Nation, Sector = sector });
                Cell(row, site.Host + (site.StrategicRisk ? " · strategic risk" : ""), site.StrategicRisk ? warning : null);
            }
            else if (offer != null)
                SmallButton(row, $"Move to {offer.Name}", true, "Pay setup costs in the next budget.",
                    () => new RelocateCommand { Nation = w.Nation, Sector = sector, Host = offer.Id });
            else Cell(row, "Domestic");
        }
        if (!w.Hosted.IsEmpty) Header(_work, $"Foreign investment · {Money(w.Investment)} active annually");
        foreach (var x in w.Hosted)
            Cell(_work, $"{x.Owner}    {x.Sector}    {Money(x.Value)}/yr", tip: "If the owner automates and leaves, development slows temporarily.");
        if (w.ExitMonths > 0) Cell(_work, $"Factory closures slow development for {w.ExitMonths} more months.", warning);
    }

}
