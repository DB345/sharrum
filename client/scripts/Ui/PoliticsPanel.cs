using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Meridian.Sim.Commands;
using Meridian.Sim.Politics;
using Meridian.Sim.Presentation;

namespace Meridian.Client.Ui;

/// <summary>
/// The politics panel (I): the leader and their agenda, approval and legitimacy, factions and their demands,
/// elections, the form of government (reforms, economic model, media, immigration, five-year plans) and world
/// headlines. Every figure comes from the snapshot; buttons only send commands.
/// </summary>
public partial class PoliticsPanel : PanelContainer
{
    public event Action<ICommand>? CommandIssued;
    public event Action? CloseRequested;

    public const int Width = 900;
    private static readonly string[] MediaNames = { "Free press", "Guided", "State-controlled" };
    private static readonly string[] ImmigrationNames = { "Open", "Restricted", "Closed" };
    private Label _title = null!, _summary = null!, _overview = null!, _elections = null!, _world = null!;
    internal readonly Trend ApprovalTrend = new();
    private HBoxContainer _metrics = null!;
    private Label _approval = null!, _legitimacy = null!, _risk = null!, _leader = null!, _migration = null!;
    private ProgressBar _approvalBar = null!, _legitimacyBar = null!;
    private TabContainer _tabs = null!;
    private GridContainer _agenda = null!, _factions = null!, _votes = null!, _govs = null!, _models = null!, _media = null!, _immigration = null!, _plan = null!, _worldGovs = null!;
    private PlayerPolitics? _p;
    private Meridian.Sim.Ideas.PlayerIdeas? _i;
    private Label _ideasText = null!, _projectText = null!;
    private GridContainer _ideas = null!, _paths = null!;
    private Label _pathText = null!;
    public const int AmbitionsTab = 7;
    private Meridian.Sim.Ideas.PlayerAmbitions? _a;
    private VBoxContainer _ambitions = null!;
    private PoliticsWorldSnapshot? _w;
    private readonly HashSet<string> _planPick = new();

    private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
    private static string Pct(double v) => F(v, "P0");

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 0);
        AddThemeStyleboxOverride("panel", UiTheme.Window(UiTheme.Gold));
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 6);
        AddChild(body);

        var head = new HBoxContainer();
        body.AddChild(head);
        _title = UiTheme.Heading(head);
        UiTheme.Close(head, "I", () => CloseRequested?.Invoke());
        _summary = new Label { MouseFilter = MouseFilterEnum.Stop };
        Tooltips.Attach(_summary, () => _p is null ? null : new TooltipContent(Tooltips.Describe(_p.CoupBreakdown), _p.ApprovalBreakdown));
        body.AddChild(_summary);

        _tabs = new TabContainer { CustomMinimumSize = new Vector2(Width - 24, 440) };
        body.AddChild(_tabs);

        var ov = Box("Overview");
        _metrics = new HBoxContainer();
        ov.AddChild(_metrics);
        _approval = UiTheme.Metric(_metrics, "Public approval");
        _legitimacy = UiTheme.Metric(_metrics, "Legitimacy");
        _risk = UiTheme.Metric(_metrics, "Coup risk / year");
        _approvalBar = UiTheme.Meter(_approval.GetParent());
        _legitimacyBar = UiTheme.Meter(_legitimacy.GetParent());
        Tooltips.Attach(_approval, () => _p == null ? null : new TooltipContent(null, _p.ApprovalBreakdown));
        Tooltips.Attach(_legitimacy, () => _p == null ? null : new TooltipContent(null, _p.LegitimacyBreakdown));
        Tooltips.Attach(_risk, () => _p == null ? null : new TooltipContent(null, _p.CoupBreakdown));
        ApprovalTrend.Configure(ov, "Approval", value => $"{value:0}%");
        _leader = UiTheme.Title(Text(ov));
        _overview = UiTheme.Caption(Text(ov));
        _migration = UiTheme.Caption(Text(ov));
        Tooltips.Attach(_overview, () => _p == null ? null : new TooltipContent(null, _p.LegitimacyBreakdown));
        ov.AddChild(new Label { Text = "Agenda (met goals raise legitimacy, approval and stability; missed ones cost them):" });
        _agenda = Grid(ov, 4);

        var fa = Box("Factions");
        Text(fa).Text = "Factions weigh in by influence. Their satisfaction drifts toward a target (hover). They make demands now and then: meeting one pleases them, " +
                        "ignoring it angers them. Unhappy factions cost stability; unhappy elites (military, business, security) make coups likelier.";
        _factions = Grid(fa, 7);

        var el = Box("Elections");
        _elections = Text(el);
        _votes = Grid(el, 4);

        var gv = Box("Government");
        Text(gv).Text = "Changing the form of government or the economic model costs stability and legitimacy. A theocracy's council must be content.";
        gv.AddChild(new Label { Text = "Form of government:" });
        _govs = Grid(gv, 3);
        gv.AddChild(new Label { Text = "Economic model:" });
        _models = Grid(gv, 3);
        gv.AddChild(new Label { Text = "Media (control raises approval but lowers legitimacy):" });
        _media = Grid(gv, 3);
        gv.AddChild(new Label { Text = "Immigration (open borders bring workers; nationalists object):" });
        _immigration = Grid(gv, 3);
        gv.AddChild(new Label { Text = "Five-year plan:" });
        _plan = Grid(gv, 4);

        var wo = Box("World");
        _world = Text(wo);
        _worldGovs = Grid(wo, 2);

        var ib = Box("Ideas");
        _ideasText = Text(ib);
        ib.AddChild(new Label { Text = "Reforms (each tier unlocks with technologies gained this campaign; choices are permanent):" });
        _ideas = Grid(ib, 4);
        _projectText = Text(ib);

        var path = Box("Path");
        _pathText = Text(path);
        _paths = Grid(path, 5);
        _paths.AddThemeConstantOverride("v_separation", 14);

        _ambitions = Box("Ambitions");
        _focus = Box("Focus");
    }

    private VBoxContainer Box(string name)
    {
        var scroll = new ScrollContainer { Name = name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _tabs.AddChild(scroll);
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(box);
        return box;
    }

    private static Label Text(VBoxContainer box)
    {
        var l = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(Width - 60, 0) };
        box.AddChild(l);
        return l;
    }

    private static GridContainer Grid(VBoxContainer box, int columns)
    {
        var g = new GridContainer { Columns = columns };
        g.AddThemeConstantOverride("h_separation", 16);
        g.AddThemeConstantOverride("v_separation", 3);
        box.AddChild(g);
        return g;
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
        foreach (var n in names) Cell(grid, n, UiTheme.CorporationNavy82);
    }

    private Button Choice(Node parent, string text, bool current, string? problem, string tip, Func<ICommand> command)
    {
        var b = new Button { Text = current ? $"[{text}]" : text, Disabled = current || problem is not null, FocusMode = FocusModeEnum.None };
        b.Pressed += () => CommandIssued?.Invoke(command());
        Tooltips.Attach(b, problem ?? tip);
        parent.AddChild(b);
        return b;
    }

    private static Color Mood(double sat) => sat < 25 ? UiTheme.DiplomacyRed70 : sat < 40 ? UiTheme.PoliticsOchre70 : sat > 65 ? UiTheme.Green : UiTheme.DiplomacyGrey90;

    public void Update(WorldSnapshot snap)
    {
        if (ReferenceEquals(snap.PlayerPolitics, _p) && ReferenceEquals(snap.PoliticsWorld, _w) && ReferenceEquals(snap.PlayerIdeas, _i) && ReferenceEquals(snap.PlayerAmbitions, _a) && ReferenceEquals(snap.PlayerFocus, _f) && _w is not null) return;
        _p = snap.PlayerPolitics;
        _w = snap.PoliticsWorld;
        _i = snap.PlayerIdeas;
        _a = snap.PlayerAmbitions;
        _f = snap.PlayerFocus;
        foreach (var g in new Node[] { _agenda, _factions, _votes, _govs, _models, _media, _immigration, _plan, _worldGovs, _ideas, _paths, _ambitions, _focus }) Clear(g);
        UpdateIdeas(_i, snap.PlayerNation);
        UpdateAmbitions(_a);
        UpdateFocus(_f);
        if (_w is null) return;
        UpdateWorld(snap, _w);
        _metrics.Visible = ApprovalTrend.Visible = _leader.Visible = _migration.Visible = _p != null;
        if (_p is not { } p)
        {
            _title.Text = "POLITICS";
            _summary.Text = "You are observing. Choose a nation to run its politics. The Government (M) and Separatism (B) map modes show the world.";
            _overview.Text = _elections.Text = "";
            ResetSize();
            return;
        }
        var me = snap.Nation(p.Nation);
        _title.Text = $"POLITICS — {me.Name}";
        _summary.Text = $"{p.Government}   ·   {p.EconomicModel} economy" +
            (p.RevolutionMonths > 0 ? $"   ·   REVOLUTIONARY MOOD {p.RevolutionMonths}/{p.RevolutionMonthsNeeded}" : "");
        _approval.Text = $"{p.Approval:0}%";
        _approvalBar.Value = p.Approval;
        _legitimacy.Text = $"{p.Legitimacy:0}   →   {p.LegitimacyBreakdown.Total:0} target";
        _legitimacyBar.Value = p.Legitimacy;
        _risk.Text = $"{p.CoupRiskYearly:P1}";
        _leader.Text = $"{p.Leader}, {p.LeaderAge}   ·   Backed by {p.LeaderFaction}";
        _overview.Text = (snap.PlayerFocus is { Leader.Length: > 0 } pf ? pf.Leader + "\n" : "") +
            string.Join("\n", p.Traits.Select(t => $"{t.Name}  ·  {t.Description}").Append(p.GovernmentDescription)) +
            (p.Council is not null ? $"\n{p.Council}" : "");
        _migration.Text = $"Immigrants {p.ImmigrantShare:P1}   ·   Last year {Meridian.Sim.Economy.EconomyPresentation.People(p.Immigrants)} arrived and {Meridian.Sim.Economy.EconomyPresentation.People(p.Emigrants)} left\n" +
            $"Separatism {p.AverageSeparatism:0} average   ·   {p.RebellingProvinces} provinces in open rebellion (B)";
        Header(_agenda, "Goal", "Progress", "Due", "");
        if (p.Agenda.Length == 0) Cell(_agenda, "No goals right now.");
        foreach (var a in p.Agenda)
        {
            Cell(_agenda, a.Name, null, a.Description);
            Cell(_agenda, Pct(a.Progress), a.Progress >= 1 ? UiTheme.Green : null);
            Cell(_agenda, a.Deadline.ToString());
            Cell(_agenda, "");
        }

        Header(_factions, "Faction", "Influence", "Satisfaction", "Demand", "Due", "Party", "Role");
        var influence = FigureDetails.Factions(p, false);
        foreach (var f in p.Factions.OrderByDescending(f => f.Influence))
        {
            var fr = f;
            Cell(_factions, f.Name + (f.Elite ? " (elite)" : ""), new Color(f.Color).Lightened(0.3f));
            Cell(_factions, F(f.Influence, "0"), tipFn: () => new TooltipContent(null, influence));
            Cell(_factions, F(f.Satisfaction, "0"), Mood(f.Satisfaction), null, () => new TooltipContent(null, fr.SatisfactionBreakdown));
            Cell(_factions, f.Demand ?? "-", f.Demand is null ? null : UiTheme.Amber);
            Cell(_factions, f.Demand is null ? "" : f.DemandDeadline.ToString());
            Cell(_factions, f.Party);
            Cell(_factions, f.Ruling ? "governing" : f.Partner ? "coalition" : "");
        }

        if (p.Elections)
        {
            _elections.Text = $"Next election: {p.NextElection}. Last: {(p.LastElection.DayNumber > 1 ? p.LastElection.ToString() : "before 1999")}. " +
                              $"{p.Leader} has won {p.Terms} of at most {p.TermLimit} terms. Each faction runs a party: votes follow influence and satisfaction, " +
                              "and the governing party is judged on approval. Under half the vote means a coalition. Losing hands power to the winner's leader.";
            Header(_votes, "Party", "Faction", "Last vote", "");
            var votes = FigureDetails.Factions(p, true);
            foreach (var f in p.Factions.OrderByDescending(f => f.VoteShare))
            {
                Cell(_votes, f.Party, new Color(f.Color).Lightened(0.3f));
                Cell(_votes, f.Name);
                Cell(_votes, Pct(f.VoteShare), tipFn: () => new TooltipContent(null, votes));
                Cell(_votes, f.Ruling ? "governing" : f.Partner ? "coalition" : "");
            }
        }
        else _elections.Text = $"No elections under a {p.Government.ToLowerInvariant()}. Power changes hands when the leader dies, by coup, by revolution or by reform.";

        foreach (var g in p.Reforms)
        {
            string id = g.Id;
            int nation = p.Nation;
            Choice(_govs, g.Name, g.Current, g.Id == "transitional" && !g.Current ? "Not a choice." : g.Problem, g.Description, () => new ReformCommand { Nation = nation, Government = id });
        }
        foreach (var m in p.EconomicModels)
        {
            string id = m.Id;
            int nation = p.Nation;
            Choice(_models, m.Name, m.Current, m.Problem, m.Description, () => new SetEconomicModelCommand { Nation = nation, Model = id });
        }
        for (int i = 0; i < 3; i++)
        {
            int level = i, nation = p.Nation;
            Choice(_media, MediaNames[i], p.MediaControl == i, null, i == 0 ? "No approval bonus, full legitimacy." : "More approval, less legitimacy; religious and security factions like it, technologists do not.",
                () => new SetMediaCommand { Nation = nation, Level = level });
            Choice(_immigration, ImmigrationNames[i], p.ImmigrationPolicy == i, null, i == 0 ? "All migrants welcome. War refugees are taken in from further away (up to 5% of our population); more of them settle for good. Hosts pay to shelter them, win the source's goodwill and anger nationalists."
                : i == 1 ? "Half as many migrants arrive. War refugees are taken in up to 1.5% of our population."
                : "Almost no migrants arrive. War refugees are turned back at the border: their country remembers.",
                () => new SetImmigrationCommand { Nation = nation, Level = level });
        }
        if (!p.Plans)
            Cell(_plan, "Only one-party states run five-year plans.");
        else
        {
            Header(_plan, "Target", "Progress", "Ends", "");
            foreach (var g in p.Plan)
            {
                Cell(_plan, g.Name, null, g.Description);
                Cell(_plan, Pct(g.Progress));
                Cell(_plan, g.Deadline.ToString());
                Cell(_plan, "");
            }
            var problem = p.PlanTargets.FirstOrDefault()?.Problem;
            if (problem is null)
            {
                foreach (var t in p.PlanTargets)
                {
                    var b = new CheckBox { Text = t.Name, ButtonPressed = _planPick.Contains(t.Id), FocusMode = FocusModeEnum.None };
                    string id = t.Id;
                    b.Toggled += on => { if (on) _planPick.Add(id); else _planPick.Remove(id); };
                    Tooltips.Attach(b, t.Description);
                    _plan.AddChild(b);
                }
                int nation = p.Nation;
                Choice(_plan, "Set plan", false, null, "Replace the plan's targets (pick three).", () => new SetPlanCommand { Nation = nation, Targets = _planPick.OrderBy(x => x).ToList() });
            }
        }
        ResetSize();
    }

    private void UpdateWorld(WorldSnapshot snap, PoliticsWorldSnapshot w)
    {
        int alive = snap.Nations.Count(n => n.Exists);
        _world.Text = "Recent headlines:\n" + string.Join("\n", w.Events.Take(18).Select(e => $"{e.Date}  {e.Text}"));
        Header(_worldGovs, "Government", "Nations");
        foreach (var g in w.Governments)
        {
            int count = 0;
            for (int i = 1; i < w.Government.Length; i++) if (w.Government[i] == g.Index && snap.Nation(i).Exists) count++;
            Cell(_worldGovs, g.Name, new Color(g.Color).Lightened(0.3f), g.Description);
            Cell(_worldGovs, $"{count} of {alive}");
        }
    }

    /// <summary>The Ideas tab: heritage (and a legacy from a founder), the three reform tiers and the national project.</summary>
    private void UpdateIdeas(Meridian.Sim.Ideas.PlayerIdeas? x, int nation)
    {
        if (x is null)
        {
            _ideasText.Text = "No national ideas.";
            _projectText.Text = _pathText.Text = "";
            return;
        }
        _ideasText.Text = $"{x.SetName.ToUpperInvariant()}\nHeritage — {x.Heritage.Name}: {x.Heritage.Effects}." +
                          (x.Legacy is { } l ? $"\nLegacy — {l.Name}: {l.Effects} (kept from the nation we formed from)." : "") +
                          $"\nTechnologies gained this campaign: {x.Gained}.";
        var dim = UiTheme.Faint;
        foreach (var t in x.Tiers)
        {
            Cell(_ideas, $"Tier {t.Tier + 1} ({t.UnlockTechs} techs)", t.Unlocked ? null : dim);
            for (int o = 0; o < 2; o++)
            {
                var opt = t.Options[o];
                int tier = t.Tier, option = o;
                if (t.Chosen >= 0 || !t.Unlocked)
                    Cell(_ideas, opt.Active ? $"[{opt.Name}]" : opt.Name, opt.Active ? UiTheme.Green : dim, opt.Effects);
                else
                    Choice(_ideas, opt.Name, false, t.Problem, opt.Effects + ". Permanent.", () => new Meridian.Sim.Ideas.ChooseReformCommand { Nation = nation, Tier = tier, Option = option });
            }
            Cell(_ideas, t.Chosen >= 0 ? "adopted" : t.Unlocked ? "CHOOSE" : "locked", t.Chosen < 0 && t.Unlocked ? UiTheme.PoliticsGold70 : dim);
        }
        _projectText.Text = $"National project — {x.ProjectName}: {x.ProjectGoal}. Reward: {x.ProjectReward.Effects}.\n" +
                            (x.ProjectDone ? "COMPLETE: the reward is permanent." : x.ProjectStarted ? $"Progress {F(x.ProjectProgress * 100, "0")}%." : "Begins once all three reforms are adopted.");
        _pathText.Text = x.Paths.Status;
        Header(_paths, "Path", "Gains", "Costs", "Needs", "");
        foreach (var path in x.Paths.Paths)
        {
            var tone = path.Chosen ? UiTheme.Green : x.Paths.Reached ? (Color?)null : dim;
            Cell(_paths, path.Name, tone, path.Description);
            Wrapped(_paths, path.Gains, tone);
            Wrapped(_paths, path.Costs, tone);
            Wrapped(_paths, path.Needs, path.Chosen || path.Problem is null ? tone : dim, 140);
            if (path.Chosen) Cell(_paths, "chosen", tone);
            else Choice(_paths, "Choose", false, path.Problem, path.Description, () => new Meridian.Sim.Ideas.ChoosePathCommand { Nation = nation, Path = path.Id }).SizeFlagsVertical = SizeFlags.ShrinkCenter;
        }
    }

    /// <summary>The Ambitions tab: the goal pursued now with its progress, or the goals to choose from, then the record.</summary>
    private void UpdateAmbitions(Meridian.Sim.Ideas.PlayerAmbitions? x)
    {
        if (x is null) { Text(_ambitions).Text = "Choose a nation to set its ambitions."; return; }
        var good = UiTheme.Green;
        var dim = UiTheme.PoliticsGrey70;
        void Heading(string text, Color? color = null)
        {
            var l = UiTheme.Title(new Label { Text = text });
            if (color is { } c) l.AddThemeColorOverride("font_color", c);
            _ambitions.AddChild(l);
        }
        int nation = x.Nation;
        if (x.Current is { } now)
        {
            Heading(now.Line.Name);
            Text(_ambitions).Text = $"{now.Line.Why}\nGoal: {now.Line.Goal}.\nNow: {now.Line.Now}. {now.Held}";
            _ambitions.AddChild(new ProgressBar { Value = now.Progress * 100, MaxValue = 100, CustomMinimumSize = new Vector2(0, 22) });
            Text(_ambitions).Text = $"{Meridian.Sim.Ideas.AutomatedPaths.Years(now.MonthsLeft)} left. How: {now.Line.Hint}\nReward: {now.Line.Reward}.";
            var row = new HBoxContainer();
            _ambitions.AddChild(row);
            Choice(row, "Give up", false, null, "Ends this ambition now. It counts as missed. " + x.Stakes, () => new Meridian.Sim.Ideas.DropAmbitionCommand { Nation = nation });
        }
        else
        {
            Text(_ambitions).Text = "Choose one goal for the years ahead. The offers change each January until you do.";
            foreach (var o in x.Offers)
            {
                string id = o.Id;
                Heading(o.Name);
                Text(_ambitions).Text = $"{o.Why}\nGoal: {o.Goal}, within {o.Years} years. Now: {o.Now}.\nHow: {o.Hint}\nReward: {o.Reward}.";
                var row = new HBoxContainer();
                _ambitions.AddChild(row);
                Choice(row, "Pursue", false, null, x.Stakes, () => new Meridian.Sim.Ideas.ChooseAmbitionCommand { Nation = nation, Ambition = id });
            }
        }
        var stakes = Text(_ambitions);
        stakes.Text = x.Stakes;
        stakes.AddThemeColorOverride("font_color", dim);
        if (x.Past.Length == 0) return;
        _ambitions.AddChild(new Label { Text = "Record:" });
        foreach (var p in x.Past)
            Cell(_ambitions, p.Achieved ? $"{p.Date}  {p.Name}: achieved. {p.Reward}" : $"{p.Date}  {p.Name}: missed at {F(p.Progress * 100, "0")}%", p.Achieved ? good : dim);
    }

    /// <summary>A cell of running text that wraps instead of widening the table.</summary>
    private static void Wrapped(GridContainer grid, string text, Color? color, int width = 250)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(width, 0) };
        if (color is { } c) label.AddThemeColorOverride("font_color", c);
        grid.AddChild(label);
    }

    public void ShowTab(int index) => _tabs.CurrentTab = Math.Clamp(index, 0, _tabs.GetTabCount() - 1);
}
