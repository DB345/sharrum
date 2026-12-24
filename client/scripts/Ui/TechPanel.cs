using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Meridian.Sim.Commands;
using Meridian.Sim.Economy;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;

namespace Meridian.Client.Ui;

/// <summary>
/// The technology panel (K): research focus per branch, the tree by branch (known / researching / available / locked),
/// a details box (research, license, gift), world projects and recent history. Every figure comes from the snapshot;
/// buttons and sliders only send commands.
/// </summary>
public partial class TechPanel : PanelContainer
{
    public event Action<ICommand>? CommandIssued;
    public event Action? CloseRequested;

    public const int Width = 1010;
    public int ColumnWidth { get; set; } = 150;

    private Label _title = null!, _summary = null!, _details = null!;
    private TabContainer _tabs = null!;
    private HBoxContainer _columns = null!, _actions = null!;
    private GridContainer _projects = null!, _history = null!;
    private readonly List<HSlider> _sliders = new();
    private readonly List<Label> _focusLabels = new();
    private TechTree? _tree;
    private PlayerTech? _p;
    private TechWorldSnapshot? _w;
    private WorldSnapshot? _snap;
    private int _selected = -1;

    private static string Money(double bn) => EconomyPresentation.Money(bn);
    private static string Pct(double v) => v.ToString("P0", CultureInfo.InvariantCulture);
    private static string N(double v, string f = "N0") => v.ToString(f, CultureInfo.InvariantCulture);

    private static readonly Color Known = new(0.55f, 0.85f, 0.55f), Target = new(1f, 0.85f, 0.4f), Locked = new(0.5f, 0.5f, 0.55f);

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 0);
        AddThemeStyleboxOverride("panel", UiTheme.Window(UiTheme.Blue));
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 6);
        AddChild(body);

        var head = new HBoxContainer();
        body.AddChild(head);
        _title = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        UiTheme.Title(_title, new Color(0.6f, 0.8f, 1f));
        head.AddChild(_title);
        var close = new Button { Text = "Close (K)", FocusMode = FocusModeEnum.None };
        UiTheme.CloseButton(close);
        close.Pressed += () => CloseRequested?.Invoke();
        head.AddChild(close);
        _summary = new Label { MouseFilter = MouseFilterEnum.Stop };
        Tooltips.Attach(_summary, () => _p is null ? null : new TooltipContent(null, _p.Points));
        body.AddChild(_summary);

        _tabs = new TabContainer { CustomMinimumSize = new Vector2(Width - 24, GetViewportRect().Size.Y < 810 ? 430 : 500) };
        body.AddChild(_tabs);

        // Research tab: branch columns over a details box.
        var research = new VBoxContainer { Name = "Research" };
        research.AddThemeConstantOverride("separation", 6);
        _tabs.AddChild(research);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, GetViewportRect().Size.Y < 810 ? 310 : 380), HorizontalScrollMode = ScrollContainer.ScrollMode.Auto };
        research.AddChild(scroll);
        _columns = new HBoxContainer();
        _columns.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_columns);
        research.AddChild(new HSeparator());
        _details = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(Width - 60, 0) };
        research.AddChild(_details);
        _actions = new HBoxContainer();
        _actions.AddThemeConstantOverride("separation", 8);
        research.AddChild(_actions);

        _projects = Grid("World projects", 7);
        _history = Grid("History", 3);
    }

    private GridContainer Grid(string name, int columns)
    {
        var scroll = new ScrollContainer { Name = name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _tabs.AddChild(scroll);
        var grid = new GridContainer { Columns = columns, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 16);
        grid.AddThemeConstantOverride("v_separation", 4);
        scroll.AddChild(grid);
        return grid;
    }

    private static void Clear(Node n)
    {
        foreach (var c in n.GetChildren()) { n.RemoveChild(c); c.QueueFree(); }
    }

    private static Label Cell(Node parent, string text, Color? color = null, string? tip = null, float width = 0)
    {
        var l = new Label { Text = text };
        if (width > 0) { l.CustomMinimumSize = new Vector2(width, 0); l.AutowrapMode = TextServer.AutowrapMode.WordSmart; }
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        if (tip is not null) { l.MouseFilter = MouseFilterEnum.Stop; Tooltips.Attach(l, tip); }
        parent.AddChild(l);
        if (tip is null) Tooltips.AttachCell(l);
        return l;
    }

    private Button Action(Node parent, string text, bool enabled, string tip, Func<ICommand> command)
    {
        var b = new Button { Text = text, Disabled = !enabled, FocusMode = FocusModeEnum.None };
        b.Pressed += () => CommandIssued?.Invoke(command());
        Tooltips.Attach(b, tip);
        parent.AddChild(b);
        return b;
    }

    public void Update(WorldSnapshot snap)
    {
        if (snap.TechTree is null) return;
        bool same = ReferenceEquals(snap.PlayerTech, _p) && ReferenceEquals(snap.TechWorld, _w) && ReferenceEquals(snap.TechTree, _tree);
        _snap = snap;
        if (same) return;
        _tree = snap.TechTree;
        _p = snap.PlayerTech;
        _w = snap.TechWorld;
        Rebuild();
    }

    private void Rebuild()
    {
        if (_tree is not { } tree || _snap is not { } snap) return;
        var p = _p;
        if (p is null)
        {
            _title.Text = "TECHNOLOGY — world";
            int top = _w is null ? 0 : Enumerable.Range(0, _w.EraReached.Length).LastOrDefault(e => _w.EraReached[e] > 0);
            _summary.Text = "You are observing. Choose a nation to direct its research.   Most advanced era: " + tree.Eras[top].Name;
        }
        else
        {
            _title.Text = $"TECHNOLOGY — {snap.Nation(p.Nation).Name}";
            int known = p.Known.Count(k => k);
            _summary.Text = $"{N(p.ResearchPoints, "N1")} research points a year (hover)   {tree.Eras[p.Era].Name}   {known} of {tree.Techs.Length} known   " +
                            (p.YearsBehind > 0.5 ? $"{N(p.YearsBehind, "N0")} years behind the calendar" : "up to date") +
                "\nDrag a branch slider to allocate points. Select a technology and choose Research to override the automatic target.";
        }
        BuildColumns(tree, p);
        BuildDetails(tree, p);
        BuildProjects(tree);
        BuildHistory(p);
        ResetSize();
    }

    private void BuildColumns(TechTree tree, PlayerTech? p)
    {
        Clear(_columns);
        _sliders.Clear();
        _focusLabels.Clear();
        for (int b = 0; b < tree.Branches.Length; b++)
        {
            var br = tree.Branches[b];
            var col = new VBoxContainer { CustomMinimumSize = new Vector2(ColumnWidth, 0) };
            col.AddThemeConstantOverride("separation", 2);
            _columns.AddChild(col);
            Cell(col, br.Name.ToUpperInvariant(), new Color(br.Color).Lightened(0.3f));
            var research = p?.Branches[b];
            if (p is not null)
            {
                var slider = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = p.Branches[b].Focus * 100, FocusMode = FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(ColumnWidth - 10, 0) };
                Tooltips.Attach(slider, $"Share of research points spent on {br.Name}. Drag to change; the other branches make room.");
                int branch = b;
                slider.DragEnded += _ => SendFocus(branch);
                _sliders.Add(slider);
                col.AddChild(slider);
                _focusLabels.Add(Cell(col, $"Focus {Pct(p.Branches[b].Focus)}"));
                if (research is { Target: >= 0 } r)
                {
                    string months = double.IsFinite(r.MonthsLeft) ? (r.MonthsLeft < 1 ? "<1 mo" : $"{N(Math.Ceiling(r.MonthsLeft))} mo") : "stalled";
                    var lab = Cell(col, $"{Pct(Math.Min(1, r.Progress / r.Cost))} · {months}", Target);
                    var progress = new ProgressBar { MaxValue = Math.Max(1e-9, r.Cost), Value = r.Progress, ShowPercentage = false,
                        CustomMinimumSize = new Vector2(0, 8), MouseFilter = MouseFilterEnum.Ignore };
                    col.AddChild(progress);
                    Cell(col, $"{N(r.Progress, "N1")} / {N(r.Cost, "N1")} RP");
                    lab.MouseFilter = MouseFilterEnum.Stop;
                    var rr = r;
                    Tooltips.Attach(lab, () => new TooltipContent($"Researching {tree.Techs[rr.Target].Name}{(rr.Chosen ? " (our choice)" : " (cheapest available)")}.", rr.CostBreakdown));
                }
                else
                {
                    var remaining=br.Techs.Where(i=>!p.Known[i]).ToArray();
                    if(remaining.Length==0) Cell(col,"Branch complete",Known);
                    else
                    {
                        var next=remaining.OrderBy(i=>tree.Techs[i].Requires.Count(j=>!p.Known[j])).First();
                        var needs=tree.Techs[next].Requires.Where(j=>!p.Known[j]).Select(j=>tree.Techs[j].Name).ToArray();
                        var info=Cell(col,needs.Length>0?"Prerequisites needed":"Awaiting a target",new Color("edb877"));
                        info.MouseFilter=MouseFilterEnum.Stop;
                        Tooltips.Attach(info,tree.Techs[next].Name+"  ·  "+(needs.Length==0?"Select a project below.":"Research "+string.Join(", ",needs)+" first."));
                    }
                }
            }
            foreach (var ti in br.Techs)
            {
                var t = tree.Techs[ti];
                bool known = p is not null && p.Known[ti];
                bool target = research is { } rs && rs.Target == ti;
                bool available = p is not null && !known && t.Requires.All(r => p.Known[r]);
                var btn = new Button
                {
                    Text = $"{t.Year} {t.Name}",
                    Flat = !target && !available,
                    FocusMode = FocusModeEnum.None,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart, // long names take a second line
                    CustomMinimumSize = new Vector2(ColumnWidth - 4, 0),
                    Alignment = HorizontalAlignment.Left,
                };
                btn.AddThemeFontSizeOverride("font_size", 13);
                var c = known ? Known : target ? Target : available ? Colors.White : Locked;
                btn.AddThemeColorOverride("font_color", c);
                btn.AddThemeColorOverride("font_hover_color", c.Lightened(0.3f));
                if (ti == _selected) btn.AddThemeColorOverride("font_color", new Color(0.6f, 0.85f, 1f));
                int index = ti;
                btn.Pressed += () => { _selected = index; BuildDetails(tree, _p); BuildColumns(tree, _p); };
                Tooltips.Attach(btn, () => new TooltipContent(TechText(tree, t, _p), _p?.Options.FirstOrDefault(o => o.Tech == index)?.CostBreakdown));
                col.AddChild(btn);
            }
        }
    }

    private void SendFocus(int changed)
    {
        if (_p is null) return;
        int n = _sliders.Count;
        var w = _sliders.Select(s => s.Value).ToArray();
        // The changed branch keeps its new share; the others scale to fill the rest.
        double rest = 100 - w[changed], others = w.Where((_, i) => i != changed).Sum();
        var focus = new double[n];
        for (int i = 0; i < n; i++)
            focus[i] = i == changed ? w[i] : others > 0 ? w[i] * rest / others : rest / (n - 1);
        if (focus.Sum() <= 0) focus[changed] = 1;
        CommandIssued?.Invoke(new SetResearchFocusCommand { Nation = _p.Nation, Focus = focus });
    }

    private static string TechText(TechTree tree, TechInfo t, PlayerTech? p)
    {
        var lines = new List<string>
        {
            $"{t.Name} — {tree.Branches[t.Branch].Name}, {t.Year} ({tree.Eras[t.Era].Name})",
            t.Description,
        };
        if (t.Effects.Length > 0) lines.Add("Effects: " + string.Join("; ", t.Effects));
        if (t.Requires.Length > 0)
            lines.Add("Needs: " + string.Join(", ", t.Requires.Select(r => tree.Techs[r].Name + (p is not null && !p.Known[r] ? " (missing)" : ""))));
        if (t.Military) lines.Add("Military: cannot be licensed. Its effects take hold once armies exist.");
        return string.Join("\n", lines);
    }

    private void BuildDetails(TechTree tree, PlayerTech? p)
    {
        Clear(_actions);
        if (_selected < 0)
        {
            _details.Text = "Click a technology for details. Branches research the cheapest available technology unless you pick one. " +
                            "Techs cost more when researched ahead of their year and less when behind, and get cheaper as more of the world knows them.";
            return;
        }
        var t = tree.Techs[_selected];
        _details.Text = TechText(tree, t, p);
        if (p is null) return;
        int nation = p.Nation;
        string id = t.Id;
        bool known = p.Known[_selected];
        var option = p.Options.FirstOrDefault(o => o.Tech == _selected);
        if (!known)
        {
            var research = p.Branches[t.Branch];
            bool researching = research.Target == _selected;
            var b = Action(_actions, researching ? "Researching" : option is null ? "Locked" : $"Research ({N(option.Cost, "N0")} RP)", option is not null && !researching,
                option is null ? "Learn its prerequisites first." : "Make this the branch's next research target.",
                () => new SetResearchTargetCommand { Nation = nation, Tech = id });
            if (option is not null)
                Tooltips.Attach(b, () => new TooltipContent("Make this the branch's next research target.", option.CostBreakdown));
            if (research.Chosen)
            {
                string branch = tree.Branches[t.Branch].Id;
                Action(_actions, "Automatic", true, "Let the branch pick the cheapest available technology again.",
                    () => new SetResearchTargetCommand { Nation = nation, Tech = "", Branch = branch });
            }
            if (option is { LicenseSeller: > 0 })
                Action(_actions, $"License from {option.LicenseSellerName} for {Money(option.LicensePrice)}",
                    _snap!.PlayerEconomy is not { } pe || pe.Treasury >= option.LicensePrice,
                    "Buy the technology outright from the largest friendly economy that knows it. The money goes to them.",
                    () => new LicenseTechCommand { Nation = nation, Tech = id });
            else if (option is not null)
                Cell(_actions, t.Military ? "Military technology is never licensed." : "No friendly nation knows it yet.", Locked);
        }
        else
        {
            var targets = p.Gifts.Where(g => g.Techs.Contains(_selected)).ToList();
            if (targets.Count == 0) { Cell(_actions, "No partner can receive this now (they know it, lack prerequisites, or are rivals).", Locked); return; }
            var pick = new OptionButton { FocusMode = FocusModeEnum.None };
            foreach (var g in targets) pick.AddItem(g.Name, g.Nation);
            _actions.AddChild(pick);
            var give = new Button { Text = "Give", FocusMode = FocusModeEnum.None };
            Tooltips.Attach(give, "Give this technology to a partner, free. Builds goodwill (diplomacy comes in a later phase).");
            give.Pressed += () => CommandIssued?.Invoke(new GiftTechCommand { Nation = nation, Target = pick.GetItemId(pick.Selected), Tech = id });
            _actions.AddChild(give);
        }
    }

    private void BuildProjects(TechTree tree)
    {
        Clear(_projects);
        if (_w is null) return;
        foreach (var h in new[] { "Project", "Status", "Progress", "Members", "Cost", "Benefits", "" })
            Cell(_projects, h, new Color(0.75f, 0.8f, 0.9f));
        int nation = _p?.Nation ?? 0;
        foreach (var row in _w.Projects)
        {
            var def = tree.Projects[row.Project];
            Cell(_projects, def.Name, null, def.Description + $"\nNeeds {tree.Techs[def.Unlock].Name} to start or to join. At least {N(def.MinYears)} years to build.");
            string status = row.Status switch
            {
                "unstarted" => "not started",
                "building" => $"since {row.StartYear}",
                "funded" => "funded; finishing",
                _ => $"complete {row.CompletedYear}",
            };
            Cell(_projects, status, row.Status == "complete" ? Known : null);
            Cell(_projects, row.Status == "unstarted" ? "-" : $"{Money(Math.Min(row.Invested, row.Cost))} of {Money(row.Cost)}",
                tip: Tooltips.Describe(FigureDetails.Project(row)));
            Cell(_projects, row.Members.Length == 0 ? "-" : $"{row.Members.Length}" + (row.Member ? " (incl. us)" : ""), row.Member ? Target : null,
                row.Members.Length == 0 ? null : "Founded by " + row.Founder + ". Members: " + string.Join(", ", row.Members));
            Cell(_projects, $"{(def.Contribution * 100).ToString("0.0#", CultureInfo.InvariantCulture)}% of GDP/yr" + (row.OurContribution > 0 ? $"\nus: {Money(row.OurContribution)}/yr" : ""));
            Cell(_projects, string.Join("\n", def.Effects), null, null, 230);
            string pid = def.Id;
            if (nation == 0) Cell(_projects, "");
            else if (row.Status == "unstarted")
                Action(_projects, "Start", row.StartProblem is null, row.StartProblem ?? "Found the project; others may join and share the cost.",
                    () => new StartProjectCommand { Nation = nation, Project = pid });
            else if (row.Member && row.Status != "complete")
                Action(_projects, "Leave", true, "Stop paying. Money already paid is lost and we get none of the benefit.",
                    () => new LeaveProjectCommand { Nation = nation, Project = pid });
            else if (row.Status is "building")
                Action(_projects, "Join", row.JoinProblem is null && _p is not null && _p.Known[def.Unlock],
                    row.JoinProblem ?? (_p is not null && !_p.Known[def.Unlock] ? $"Joining needs {tree.Techs[def.Unlock].Name}." : "Share the cost and the benefit."),
                    () => new JoinProjectCommand { Nation = nation, Project = pid });
            else Cell(_projects, "");
        }
    }

    private void BuildHistory(PlayerTech? p)
    {
        Clear(_history);
        if (p is null) return;
        foreach (var h in new[] { "Date", "Technology", "How" }) Cell(_history, h, new Color(0.75f, 0.8f, 0.9f));
        foreach (var e in p.Recent)
        {
            Cell(_history, e.Date.ToString());
            Cell(_history, e.Name);
            Cell(_history, e.How);
        }
    }

    public void ShowTab(int index) => _tabs.CurrentTab = Math.Clamp(index, 0, _tabs.GetTabCount() - 1);
}
