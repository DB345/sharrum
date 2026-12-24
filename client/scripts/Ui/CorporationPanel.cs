using System;
using System.Globalization;
using System.Linq;
using Godot;
using Meridian.Sim.Commands;
using Meridian.Sim.Corporations;
using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;

namespace Meridian.Client.Ui;

/// <summary>
/// The corporations panel (;): corporations active here with our actions (court, regulate, nationalize, contract, national champion),
/// the concession bidding screen, and the corporate world (largest corporations, captures, cartels, mergers and bankruptcies).
/// Every figure comes from the snapshot; buttons only send commands.
/// </summary>
public partial class CorporationPanel : PanelContainer
{
    public event Action<ICommand>? CommandIssued;
    public event Action? InvestmentRequested;
    public event Action? CloseRequested;

    public const int Width = 1080;
    private Label _title = null!, _summary = null!, _corpNote = null!, _concNote = null!, _worldNote = null!;
    private TabContainer _tabs = null!;
    private HFlowContainer _security = null!;
    private GridContainer _corps = null!, _offers = null!, _held = null!, _world = null!, _events = null!;
    private PlayerCorporations? _p;
    private CorporationsWorldSnapshot? _w;

    private static string Money(double bn) => EconomyPresentation.Money(bn);
    private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
    private static string Pct(double v) => F(v, "P0");

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 0);
        AddThemeStyleboxOverride("panel", UiTheme.Window(UiTheme.Amber));
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 6);
        AddChild(body);
        var head = new HBoxContainer();
        body.AddChild(head);
        _title = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        UiTheme.Title(_title);
        head.AddChild(_title);
        var invest=new Button{Text="Foreign investment"};
        invest.Pressed+=()=>InvestmentRequested?.Invoke();
        head.AddChild(invest);
        var close = new Button { Text = "Close (;)", FocusMode = FocusModeEnum.None };
        UiTheme.CloseButton(close);
        close.Pressed += () => CloseRequested?.Invoke();
        head.AddChild(close);
        _summary = new Label { MouseFilter = MouseFilterEnum.Stop, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(Width - 30, 0) };
        Tooltips.Attach(_summary, () => _p is null ? null : new TooltipContent(null, _p.Lobby));
        body.AddChild(_summary);
        _tabs = new TabContainer { CustomMinimumSize = new Vector2(Width - 24, 460) };
        body.AddChild(_tabs);
        _corps = Tab("Corporations", 11, out var corpBox);
        _corpNote = Note(corpBox);
        _security = new HFlowContainer();
        _security.AddThemeConstantOverride("h_separation", 8);
        corpBox.AddChild(_security);
        corpBox.MoveChild(_security, _corpNote.GetIndex() + 1);
        _offers = Tab("Concessions", 7, out var concBox);
        _concNote = Note(concBox);
        concBox.AddChild(new HSeparator());
        concBox.AddChild(new Label { Text = "Concessions in force:" });
        _held = new GridContainer { Columns = 6 };
        _held.AddThemeConstantOverride("h_separation", 16);
        concBox.AddChild(_held);
        _world = Tab("World", 8, out var worldBox);
        _worldNote = Note(worldBox);
        worldBox.AddChild(new HSeparator());
        worldBox.AddChild(new Label { Text = "Recent corporate news:" });
        _events = new GridContainer { Columns = 2 };
        _events.AddThemeConstantOverride("h_separation", 16);
        worldBox.AddChild(_events);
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
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 3);
        box.AddChild(grid);
        return grid;
    }

    private static void Clear(Node n)
    {
        foreach (var c in n.GetChildren()) { n.RemoveChild(c); c.QueueFree(); }
    }

    private static Label Cell(Node grid, string text, Color? color = null, string? tip = null)
    {
        var l = new Label { Text = text };
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        if (tip is not null) { l.MouseFilter = MouseFilterEnum.Stop; Tooltips.Attach(l, tip); }
        UiTheme.Fold(l);
        grid.AddChild(l);
        if (tip is null) Tooltips.AttachCell(l);
        return l;
    }

    private static void Header(Node grid, params string[] names)
    {
        foreach (var n in names) Cell(grid, n, new Color(0.75f, 0.8f, 0.9f));
    }

    private void SmallButton(Node parent, string text, string? problem, string tip, Func<ICommand> command)
    {
        var b = new Button { Text = text, Disabled = problem is not null, FocusMode = FocusModeEnum.None };
        b.Pressed += () => CommandIssued?.Invoke(command());
        Tooltips.Attach(b, problem ?? tip);
        parent.AddChild(b);
    }

    public void Update(WorldSnapshot snap)
    {
        if (ReferenceEquals(snap.PlayerCorporations, _p) && ReferenceEquals(snap.CorporationsWorld, _w) && _w is not null) return;
        _p = snap.PlayerCorporations;
        _w = snap.CorporationsWorld;
        Clear(_corps); Clear(_security); Clear(_offers); Clear(_held); Clear(_world); Clear(_events);
        if (_w is null) return;
        var w = _w;
        var bad = new Color(1f, 0.5f, 0.45f);
        var good = new Color(0.6f, 0.95f, 0.55f);
        string Name(int id) => w.Corporations.FirstOrDefault(c => c.Id == id)?.Name ?? "?";
        Color SectorColor(int sector) => new Color(w.Sectors[sector].Color).Lightened(0.3f);
        string Nation(int id) => id > 0 && id <= snap.Nations.Length ? snap.Nation(id).Name : "-";

        // World tab (also shown while observing).
        _worldNote.Text = $"{w.Corporations.Length} corporations. Since 1999: {w.Founded} founded, {w.Mergers} mergers, {w.Bankruptcies} bankruptcies, " +
                          $"{w.Nationalizations} nationalizations, {w.Captures} state captures. Cartels now: " +
                          (w.Cartels.Length == 0 ? "none." : string.Join("; ", w.Cartels.Select(k => $"{w.Sectors[k.Sector].Name} ({string.Join(", ", k.Members.Select(Name))})")) + ".") +
                          " The corporate influence map mode (/) shows who sways each nation.";
        Header(_world, "Corporation", "Sector", "Home", "Style", "Wealth", "Profit/yr", "Markets", "Captured states");
        foreach (var c in w.Corporations)
        {
            int first = _world.GetChildCount();
            Cell(_world, c.Name + (c.Champion ? " ★" : "") + (c.Cartel ? " (cartel)" : ""), SectorColor(c.Sector),
                $"{w.Sectors[c.Sector].Agenda}\nFounded {c.Founded}. Concessions: {c.Concessions}." + (c.Champion ? "\n★ A national champion." : ""));
            Cell(_world, w.Sectors[c.Sector].Name);
            Cell(_world, Nation(c.Home));
            Cell(_world, c.Personality);
            Cell(_world, Money(c.Wealth));
            Cell(_world, Money(c.Profit), c.Profit < 0 ? bad : null);
            Cell(_world, c.Presences.ToString(CultureInfo.InvariantCulture));
            Cell(_world, c.Captured.Length == 0 ? "-" : string.Join(", ", c.Captured.Select(Nation)), c.Captured.Length > 0 ? bad : null);
            Tooltips.ExplainRow(_world, first, FigureDetails.Company(c), $"{c.Presences} markets   ·   {c.Concessions} concessions");
        }
        foreach (var e in w.Events.Take(25))
        {
            Cell(_events, e.Date.ToString());
            Cell(_events, e.Text);
        }

        if (_p is not { } p)
        {
            _title.Text = "CORPORATIONS";
            _summary.Text = "You are observing. Choose a nation to deal with corporations.";
            _corpNote.Text = _concNote.Text = "";
            ResetSize();
            return;
        }
        _title.Text = $"CORPORATIONS — {snap.Nation(p.Nation).Name}";
        double lobby = p.Lobby.Lines.Sum(l => Math.Abs(l.Value));
        _summary.Text = (p.Client ? $"CLIENT STATE of {Name(p.CapturedBy)} (its garrison holds the capital; no escape before {p.ClientUntil?.Year}).   " : p.CapturedBy != 0 ? $"CAPTURED by {Name(p.CapturedBy)} (it vetoes regulation and nationalization).   " : "") +
                        $"Corporate effect on output {F((p.CorporateOutput - 1) * 100, "+0.0;-0.0;0")}%   Regulation stability +{F(p.CorporateStability, "0.00")}   " +
                        $"National champion: {(p.Champion == 0 ? "none" : Name(p.Champion))}   Lobbying pressure {F(lobby, "0.000")} (hover)" +
                        $"\nCourting costs {Money(p.CourtCost)}, a contract {Money(p.ContractCost)}. Influence above {F(p.CaptureThreshold, "0")} in a weak state means capture.";

        _corpNote.Text = "Corporations win market share, then influence: they lobby our AI's priorities, fund the faction that shares their agenda at elections, and sway the media. " +
                         "Court one (tax breaks) to bring investment and its lobbying abroad on our behalf; regulate to cut its influence (it resents it); nationalize to seize its local business " +
                         "(cash now, but investors flee, its home may sanction us and an aggressive one may fund rebels). " +
                         "Security (defence) corporations rent out soldiers, and guard their own concessions in unstable places. A corporation that captures a failed state may take it over outright.";
        Header(_corps, "Corporation", "Sector", "Share", "Influence", "Relation", "Status", "", "", "", "", "");
        foreach (var r in p.Rows)
        {
            var c = w.Corporations.FirstOrDefault(x => x.Id == r.Corp);
            if (c is null) continue;
            if (!r.Present && r.CourtProblem is not null && !r.Champion && r.Hired == 0 && !(r.Security && r.HireProblem is null)) continue;
            string status = string.Join(", ", new[]
            {
                r.Captor ? "CAPTOR" : null, r.Champion ? "champion" : null, r.Regulated ? "regulated" : null,
                r.CourtedUntil is { } cu ? $"courted to {cu.Year}" : null, r.PatronUntil is { } pu ? $"lobbies for us to {pu.Year}" : null,
                r.WithholdUntil is { } wu ? $"WITHHOLDING to {wu}" : null, r.Pmc ? (r.Guards > 0 ? $"PMCs ({r.Guards} on guard)" : "PMCs") : null,
                r.Hired > 0 ? $"{r.Hired} hired" : null, r.Banned ? "banned" : null,
                r.Present ? null : "not here",
            }.Where(x => x is not null));
            Cell(_corps, c.Name, SectorColor(c.Sector), $"{w.Sectors[c.Sector].Agenda}\nHome: {Nation(c.Home)}. Style: {c.Personality}. Wealth {Money(c.Wealth)}.");
            Cell(_corps, w.Sectors[c.Sector].Name);
            Cell(_corps, r.Present ? Pct(r.Share) : "-");
            Cell(_corps, r.Present ? F(r.Influence, "0") : "-", r.Influence >= p.CaptureThreshold - 10 ? bad : null);
            Cell(_corps, F(r.Relation, "+0;-0;0"), r.Relation < -30 ? bad : r.Relation > 30 ? good : null);
            Cell(_corps, status.Length == 0 ? "-" : status, r.Captor || r.WithholdUntil is not null ? bad : null);
            int me = p.Nation, id = r.Corp;
            SmallButton(_corps, "Court", r.CourtProblem, $"Tax breaks for {Money(p.CourtCost)}: it invests (+output), gains share and lobbies abroad for us.",
                () => new CourtCorporationCommand { Nation = me, Corp = id });
            if (r.Regulated)
                SmallButton(_corps, "Deregulate", r.DeregulateProblem, "Lifts our regulation.", () => new RegulateCorporationCommand { Nation = me, Corp = id, On = false });
            else
                SmallButton(_corps, "Regulate", r.RegulateProblem, "Cuts its influence and share; +stability and legitimacy. It resents it.",
                    () => new RegulateCorporationCommand { Nation = me, Corp = id, On = true });
            SmallButton(_corps, "Nationalize", r.NationalizeProblem,
                $"Seize its local business and concessions: {Money(r.NationalizeValue)} now. Investors shy away, every corporation resents it, and its home may sanction us.",
                () => new NationalizeCorporationCommand { Nation = me, Corp = id });
            SmallButton(_corps, "Contract", r.ContractProblem, $"A {Money(p.ContractCost)} government contract: it warms to us and lobbies for us for a while.",
                () => new ContractCorporationCommand { Nation = me, Corp = id });
            if (r.Champion)
                SmallButton(_corps, "Drop champion", null, "Stop backing it.", () => new ChampionCorporationCommand { Nation = me, Corp = 0 });
            else
                SmallButton(_corps, "Champion", r.ChampionProblem, "Back it as our national champion: a yearly subsidy; it grows abroad faster and lobbies for us everywhere.",
                    () => new ChampionCorporationCommand { Nation = me, Corp = id });
            // Security firms rent out soldiers: one button each above the table.
            if (r.Hired > 0)
                SmallButton(_security, $"End {c.Name} contract", null, $"Send its {r.Hired} contractor units home. Prepaid months remaining: {r.CreditMonths}. Granted concessions stay with the firm.",
                    () => new EndContractorsCommand { Nation = me, Corp = id });
            else if (r.HireDeposit is { } deposit)
                SmallButton(_security, $"Hire {p.HireUnits} {c.Name} units (sign over {deposit})", null,
                    $"Grant extraction rights for {r.ConcessionMonths} months of service. Lose {r.ConcessionLegitimacyLoss} legitimacy per grant. Further cash shortfalls automatically grant another available deposit.",
                    () => new HireContractorsCommand { Nation = me, Corp = id, Units = p.HireUnits, ByConcession = true });
            else if (r.Security)
                SmallButton(_security, $"Hire {p.HireUnits} {c.Name} units ({Money(r.UnitFee * p.HireUnits)}/mo)", r.HireProblem,
                    $"Veteran contractors arrive at the capital. They cost no manpower or upkeep, the corporation reinforces them, and cash shortfalls automatically grant a free deposit or end the contract.",
                    () => new HireContractorsCommand { Nation = me, Corp = id, Units = p.HireUnits });
        }

        // Concessions: the bidding screen.
        _concNote.Text = p.Offers.Length == 0
            ? "No corporation is bidding for our deposits right now. Bidders appear for oil, gas, coal, uranium, lithium, cobalt, rare earths, bauxite and iron ore."
            : "Corporations bid to work our deposits: the winner pays the bid into the treasury now and keeps the income. A friendlier corporation scores higher; awarding one warms it to us.";
        _concNote.Text += "\nOpen Foreign investment to sponsor a bidder abroad. Courting a company alone does not guarantee imports or dividends.";
        Header(_offers, "Province", "Deposit", "Capacity", "Income/yr", "Best bid", "Other bids", "");
        foreach (var o in p.Offers.Take(40))
        {
            Cell(_offers, o.ProvinceName);
            Cell(_offers, o.GoodName);
            Cell(_offers, F(o.Capacity, "N1"));
            Cell(_offers, Money(o.Income));
            var best = o.Bids[0];
            Cell(_offers, $"{best.Name} {Money(best.Amount)}", good);
            Cell(_offers, o.Bids.Length > 1 ? string.Join(", ", o.Bids.Skip(1).Take(2).Select(b => $"{b.Name} {Money(b.Amount)}")) : "-");
            var box = new VBoxContainer(); // side by side, two names would push the panel off a small screen
            _offers.AddChild(box);
            foreach (var b in o.Bids.Take(2))
            {
                int me = p.Nation, prov = o.Province, gd = o.Good, corp = b.Corp;
                SmallButton(box, $"Award {b.Name.Split(' ')[0]}", null, $"Award the concession to {b.Name} for {Money(b.Amount)}.",
                    () => new AwardConcessionCommand { Nation = me, Province = prov, Good = gd, Corp = corp });
            }
        }
        Header(_held, "Province", "Deposit", "Holder", "Since", "Paid", "Income/yr");
        if (p.Concessions.Length == 0) Cell(_held, "none");
        foreach (var k in p.Concessions)
        {
            Cell(_held, k.ProvinceName);
            Cell(_held, k.GoodName);
            Cell(_held, Name(k.Corp));
            Cell(_held, k.Since.ToString());
            Cell(_held, Money(k.Paid));
            Cell(_held, Money(k.Income));
        }
        ResetSize();
    }

    public void ShowTab(int index) => _tabs.CurrentTab = Math.Clamp(index, 0, _tabs.GetTabCount() - 1);
}
