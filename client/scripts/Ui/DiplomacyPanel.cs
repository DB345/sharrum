using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Meridian.Sim.Commands;
using Meridian.Sim.Military;
using Meridian.Sim.Intelligence;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Presentation;

namespace Meridian.Client.Ui;

/// <summary>
/// The diplomacy panel (H): nations and our relations with each (opinion, treaties, envoys, rivals), offers to answer,
/// blocs to join, leave or found, the International Council's votes, and world headlines. Every figure comes from
/// the snapshot; buttons only send commands.
/// </summary>
public partial class DiplomacyPanel : PanelContainer
{
    public event Action<ICommand>? CommandIssued;
    public event Action? CloseRequested;

    public const int Width = 940;
    private static readonly string[] FoundKinds = { "alliance", "economic", "regional" };
    private static readonly string[] RivalKinds = { "military", "economic", "technology" };
    private static readonly string[] RivalTips =
    {
        "Military: a neighbour or fellow great power we distrust. No treaties, trade agreements, power links or tech deals; a stronger one starts an arms race; allies with the same rival draw closer.",
        "Economic: an economy of similar size competing for the same markets. Harder trade deals and capped dependence; we can still be allies.",
        "Technology: a nation at the technological front level with us. No licences, gifts or research agreements between us; one level with or ahead of us spurs our research.",
    };
    private static string KindShort(string kind) => kind == "technology" ? "tech" : kind;
    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private Label _title = null!, _summary = null!, _detailText = null!, _councilText = null!, _world = null!;
    private TabContainer _tabs = null!;
    private GridContainer _nations = null!, _detail = null!, _offers = null!, _blocs = null!, _pending = null!, _recent = null!;
    private VBoxContainer _detailBox = null!;
    private PlayerDiplomacy? _p;
    private DiplomacyWorldSnapshot? _w;
    private int _focus;
    private VBoxContainer _war = null!;
    private PlayerMilitary? _warView;
    private Label _strategicText = null!;
    private GridContainer _policies = null!, _powers = null!;
    private Label _intelText = null!;
    private GridContainer _intel = null!;
    private OptionButton _target = null!;
    private WorldSnapshot? _current;

    private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
    private static Color OpinionColor(double v) => v <= -50 ? new Color(1f, 0.45f, 0.4f) : v < 0 ? new Color(1f, 0.75f, 0.5f) : v >= 50 ? new Color(0.6f, 0.95f, 0.55f) : new Color(0.9f, 0.9f, 0.9f);
    private static readonly Color Gold = new(1f, 0.85f, 0.45f);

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
        UiTheme.Title(_title);
        head.AddChild(_title);
        var close = new Button { Text = "Close (H)", FocusMode = FocusModeEnum.None };
        UiTheme.CloseButton(close);
        close.Pressed += () => CloseRequested?.Invoke();
        head.AddChild(close);
        _summary = new Label { MouseFilter = MouseFilterEnum.Stop };
        Tooltips.Attach(_summary, () => _p is null ? null : new TooltipContent(null, _p.Income));
        body.AddChild(_summary);

        _tabs = new TabContainer { CustomMinimumSize = new Vector2(Width - 24, 460) };
        body.AddChild(_tabs);

        var na = Box("Nations");
        Text(na).Text = "Click a nation for treaties and actions. Opinion is what we think of them; theirs is what they think of us (hover for why). " +
                        "Map modes: Z opinion of us, then relations, then blocs.";
        _nations = Grid(na, 8);

        _detailBox = Box("Relations");
        _detailText = Text(_detailBox);
        _war = new VBoxContainer();
        _detailBox.AddChild(_war);
        _detail = Grid(_detailBox, 4);

        var of = Box("Offers");
        Text(of).Text = "Proposals from other nations. Unanswered offers lapse.";
        _offers = Grid(of, 4);

        var bl = Box("Blocs");
        Text(bl).Text = "Members vote on newcomers (unanimous blocs need every vote). Allies share sight inside land they control and defend each other. economic unions share a common market " +
                        "(free trade among members); regional organisations raise members' opinion of each other. A nation may be in one alliance and one economic union.";
        _blocs = Grid(bl, 5);

        var co = Box("Council");
        _councilText = Text(co);
        co.AddChild(new Label { Text = "Pending resolutions (forecast at today's interests):" });
        _pending = Grid(co, 7);
        co.AddChild(new Label { Text = "Recent decisions:" });
        _recent = Grid(co, 5);

        var wo = Box("World");
        _world = Text(wo);

        var agency = Box("Intelligence");
        _target = new OptionButton { FocusMode = FocusModeEnum.None };
        _target.ItemSelected += index =>
        {
            _focus = _target.GetItemId((int)index);
            _p = null;
            if (_current != null) Update(_current);
        };
        agency.AddChild(_target);
        _intelText = Text(agency);
        _intel = Grid(agency, 4);

        var status = Box("Deterrence");
        _strategicText = Text(status);
        _policies = Grid(status, 4);
        Text(status).Text = "Active deterrence protects core territory and blocks regime change. Map labels show tiers I–III, + for a project and ! for a gap.";
        _powers = Grid(status, 5);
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
        g.AddThemeConstantOverride("h_separation", 14);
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
        // long statuses ("ally, our economic rival, their tech rival, ...") are cut short; hover shows the rest
        if (text.Length > 32 && tip is null && tipFn is null)
        {
            l.ClipText = true;
            l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            l.CustomMinimumSize = new Vector2(250, 0);
            tip = text;
        }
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

    private Button Action(Node parent, string text, string? problem, string tip, Func<ICommand> command, Func<TooltipContent?>? tipFn = null)
    {
        var b = new Button { Text = text, Disabled = problem is not null, FocusMode = FocusModeEnum.None };
        b.Pressed += () => CommandIssued?.Invoke(command());
        if (problem is null && tipFn is not null) Tooltips.Attach(b, tipFn);
        else Tooltips.Attach(b, problem ?? tip);
        parent.AddChild(b);
        return b;
    }

    public void Focus(int nation)
    {
        _focus = nation;
        _tabs.CurrentTab = 1;
        _detailBox.GetParent<ScrollContainer>().ScrollVertical = 0;
        _p = null; // force a rebuild
    }

    public void Update(WorldSnapshot snap)
    {
        _current = snap;
        var military = snap.PlayerMilitary;
        bool sameWars = military == null ? _warView == null : _warView != null && military.Targets.Equals(_warView.Targets);
        _warView = military;
        if (sameWars && ReferenceEquals(snap.PlayerDiplomacy, _p) && ReferenceEquals(snap.DiplomacyWorld, _w) && _w is not null) return;
        _p = snap.PlayerDiplomacy;
        _w = snap.DiplomacyWorld;
        foreach (var g in new Node[] { _nations, _detail, _offers, _blocs, _pending, _recent, _intel, _policies, _powers }) Clear(g);
        Clear(_war);
        _target.Clear();
        _intelText.Text = "Choose a nation to direct its agency.";
        if (_w is null) return;
        UpdateStrategic(snap);
        UpdateWorld(snap, _w);
        UpdateCouncil(snap, _w);
        UpdateBlocs(_w);
        if (_p is not { } p)
        {
            _title.Text = "DIPLOMACY";
            _summary.Text = "You are observing. Choose a nation to conduct its diplomacy. The Blocs map mode (Z, three times) shows the world's blocs.";
            _detailText.Text = "";
            ResetSize();
            return;
        }
        var me = snap.Nation(p.Nation);
        _title.Text = $"DIPLOMACY — {me.Name}";
        _summary.Text = $"Influence {F(p.Influence, "0")}/{F(p.InfluenceMax, "0")} ({F(p.Net, "+0.0;-0.0;0")}/month, hover)   Envoys {p.EnvoysUsed}/{p.EnvoysMax}   " +
                        "Rivals: " + (p.RivalNames.Length == 0 ? "none" : string.Join(", ", p.RivalNames.Select((name, i) => $"{name} ({KindShort(p.RivalKinds[i])})"))) +
                        (p.PermanentSeat ? "   Permanent Council seat" : "") + (p.Recognized ? "" : "   NOT RECOGNIZED");

        Header(_nations, "Nation", "Government", "Power", "Our view", "Theirs", "Status", "Blocs", "");
        foreach (var n in p.Nations)
        {
            var r = n;
            Cell(_nations, n.Name, new Color(n.Color).Lightened(0.35f));
            Cell(_nations, n.Government);
            Cell(_nations, F(n.Power, "N0"));
            Cell(_nations, F(n.Opinion, "+0;-0;0"), OpinionColor(n.Opinion), null, () => new TooltipContent(null, r.OpinionBreakdown));
            Cell(_nations, F(n.TheirOpinion, "+0;-0;0"), OpinionColor(n.TheirOpinion), null, () => new TooltipContent(null, r.TheirBreakdown));
            Cell(_nations, Status(n), n.Rival || n.TheyRivalUs ? new Color(1f, 0.5f, 0.45f) : n.Allied ? new Color(0.55f, 0.8f, 1f) : null);
            Cell(_nations, string.Join(" ", n.Blocs));
            int id = n.Id;
            var b = new Button { Text = "Relations", FocusMode = FocusModeEnum.None };
            b.Pressed += () => { Focus(id); Update(snap); };
            _nations.AddChild(b);
        }

        UpdateDetail(snap, p);

        Header(_offers, "From", "Offer", "Lapses", "");
        if (p.Offers.Length == 0) Cell(_offers, "No offers.");
        foreach (var o in p.Offers)
        {
            Cell(_offers, o.FromName);
            Cell(_offers, o.Text);
            Cell(_offers, o.Expires.ToString());
            var row = new HBoxContainer();
            int id = o.Id, nation = p.Nation;
            Action(row, "Accept", null, "Accept the offer.", () => new AnswerOfferCommand { Nation = nation, Offer = id, Accept = true });
            Action(row, "Decline", null, "Decline: they will think a little less of us.", () => new AnswerOfferCommand { Nation = nation, Offer = id, Accept = false });
            _offers.AddChild(row);
        }
        ResetSize();
    }

    private static string Status(DiplomacyNationRow n)
    {
        var parts = new List<string>();
        if (n.Allied) parts.Add("ally");
        if (n.RivalKind is { } k) parts.Add($"our {KindShort(k)} rival");
        if (n.TheirRivalKind is { } tk) parts.Add($"their {KindShort(tk)} rival");
        foreach (var t in n.Treaties.Where(t => t.Active && t.Kind != "alliance")) parts.Add(t.Name);
        if (n.Envoy) parts.Add("envoy");
        if (!n.Recognized) parts.Add("unrecognized");
        return string.Join(", ", parts);
    }

    private void UpdateDetail(WorldSnapshot snap, PlayerDiplomacy p)
    {
        var n = p.Nations.FirstOrDefault(x => x.Id == _focus) ?? p.Nations.FirstOrDefault();
        if (n is null) { _detailText.Text = "No other nations."; return; }
        _focus = n.Id;
        int nation = p.Nation, target = n.Id;
        _detailText.Text = $"{n.Name} — {n.Government}, power {F(n.Power, "N0")} (ours {F(p.Power, "N0")}), capitals {F(n.DistanceKm, "N0")} km apart.\n" +
                           $"Our opinion of them {F(n.Opinion, "+0;-0;0")}: " + string.Join(", ", n.OpinionBreakdown.Lines.Select(l => $"{l.Label} {F(l.Value, "+0;-0;0")}")) + ".\n" +
                           $"Their opinion of us {F(n.TheirOpinion, "+0;-0;0")}: " + string.Join(", ", n.TheirBreakdown.Lines.Select(l => $"{l.Label} {F(l.Value, "+0;-0;0")}")) + ".";

        if (snap.PlayerMilitary?.Targets.FirstOrDefault(t => t.Nation == target) is { } row)
        {
            var actions = new HFlowContainer();
            _war.AddChild(actions);
            if (snap.Intelligence.TryGetValue(target, out var agency))
            {
                var mission = agency.NetworkReady ? Mission.Claim : Mission.Network;
                var order = agency.Orders.First(o => o.Action == mission);
                bool claimed = row.Cbs.Contains("claim");
                string? stop = row.Problem ?? (claimed ? "You already have a claim." : order.Problem);
                Action(actions, agency.NetworkReady ? "Justify war · Fabricate claim" : "Justify war · Build network",
                    stop, order.Tip + " " + order.Cost, () => new IntelligenceCommand { Nation = nation, Target = target, Action = mission });
                Text(_war).Text = row.Problem ?? (claimed ? "Claim available. " + agency.Status :
                    agency.Status + "  ·  " + order.Cost + "\n" +
                    (agency.NetworkReady ? $"Success / exposure {order.Odds}. Attempting a claim consumes the network and can fail." :
                    "Focus the agency here, then return when the network is ready to fabricate a claim."));
            }
            if (row.Cbs.Length == 1)
                Action(actions, "Declare war", "A claim, military rivalry or Council sanction is required.", "", () => new DeclareWarCommand());
            for (int i = 0; i < row.Cbs.Length; i++)
            {
                string cb = row.Cbs[i];
                bool unjust = cb == "none";
                Action(actions, unjust ? "Declare unjustified war" : $"Declare war · {row.CbNames[i]}",
                    row.Problem, unjust ? "Review the legitimacy and opinion penalties before confirming." : "Review this declaration.",
                    () => new DeclareWarCommand { Nation = nation, Target = target, Cb = cb });
            }
            _war.AddChild(new HSeparator());
        }

        Header(_detail, "Treaty", "State", "Cost", "");
        foreach (var t in n.Treaties)
        {
            var tt = t;
            Cell(_detail, t.Name);
            Cell(_detail, t.Active ? "in force" : t.Problem ?? (t.Acceptance!.Total > 0 ? "they would agree" : "they would refuse"),
                t.Active ? new Color(0.6f, 0.95f, 0.55f) : t.Problem is not null ? new Color(0.6f, 0.6f, 0.6f) : t.Acceptance!.Total > 0 ? null : new Color(1f, 0.7f, 0.5f),
                null, t.Acceptance is null ? null : () => new TooltipContent(null, tt.Acceptance));
            Cell(_detail, t.Active ? "" : F(t.Cost, "0"));
            string kind = t.Kind;
            if (t.Active) Action(_detail, "Cancel", null, "Cancel the treaty: they will resent it.", () => new CancelTreatyCommand { Nation = nation, Target = target, Kind = kind });
            else Action(_detail, "Propose", t.Problem, "Propose the treaty.", () => new OfferTreatyCommand { Nation = nation, Target = target, Kind = kind },
                tt.Acceptance is null ? null : () => new TooltipContent(null, tt.Acceptance));
        }

        Header(_detail, "Action", "", "", "");
        Cell(_detail, "Envoy"); Cell(_detail, n.Envoy ? "improving relations" : ""); Cell(_detail, "");
        if (n.Envoy) Action(_detail, "Recall", null, "Recall the envoy.", () => new EnvoyCommand { Nation = nation, Target = target, Start = false });
        else Action(_detail, "Send", n.EnvoyProblem, "An envoy raises their opinion of us month by month, for influence upkeep.", () => new EnvoyCommand { Nation = nation, Target = target });
        for (int i = 0; i < RivalKinds.Length; i++)
        {
            string kind = RivalKinds[i];
            bool current = n.RivalKind == kind;
            Cell(_detail, $"{Cap(KindShort(kind))} rival", null, RivalTips[i]);
            Cell(_detail, current ? "our rival" : n.TheirRivalKind == kind ? "they rival us" : "");
            Cell(_detail, "");
            if (current) Action(_detail, "Drop", null, "Stop treating them as a rival.", () => new SetRivalCommand { Nation = nation, Replace = target });
            else Action(_detail, "Declare", n.RivalProblems[i], RivalTips[i] + " Replaces our current one.", () => new SetRivalCommand { Nation = nation, Target = target, Kind = kind });
        }
        Cell(_detail, "Insult"); Cell(_detail, ""); Cell(_detail, "");
        Action(_detail, "Insult", n.InsultProblem, "They will hate us; insulting a rival wins influence at home.", () => new InsultCommand { Nation = nation, Target = target });
        if (snap.Intelligence.TryGetValue(target, out var intel))
        {
            foreach (var country in p.Nations)
            {
                _target.AddItem(country.Name, country.Id);
                if (country.Id == target) _target.Select(_target.ItemCount - 1);
            }
            _intelText.Text = $"{intel.Status}\nOperations spend a ready network. Exposure can trigger sanctions and a war claim.\n{snap.IntelReport}";
            Header(_intel, "Agency & support", "Cost", "", "");
            foreach (var order in intel.Orders)
            {
                if (order.Action == Meridian.Sim.Intelligence.Mission.StealTech)
                    Header(_intel, "Operations", "Cost", "Success / exposure", "");
                Cell(_intel, order.Label);
                Cell(_intel, order.Cost);
                Cell(_intel, order.Odds);
                Action(_intel, "Order", order.Problem, order.Tip, () => new Meridian.Sim.Intelligence.IntelligenceCommand
                    { Nation = nation, Target = target, Action = order.Action });
            }
        }
        if (!n.Recognized)
        {
            Cell(_detail, "Recognition"); Cell(_detail, "unrecognized"); Cell(_detail, "");
            Action(_detail, "Recognize", n.RecognizeProblem, "Recognize them as a nation. Their former rulers will not like it.", () => new RecognizeCommand { Nation = nation, Target = target });
        }
        for (int i = 0; i < p.Resolutions.Length; i++)
        {
            var r = p.Resolutions[i];
            string kind = r.Kind;
            Cell(_detail, "Council: " + r.Name, null, r.Description); Cell(_detail, ""); Cell(_detail, F(r.Cost, "0"));
            Action(_detail, "Table", n.ProposeProblems[i], r.Description, () => new ProposeResolutionCommand { Nation = nation, Kind = kind, Target = target });
        }
        for (int i = 0; i < FoundKinds.Length; i++)
        {
            string kind = FoundKinds[i];
            Cell(_detail, $"Found {(kind == "economic" ? "an economic union" : kind == "alliance" ? "an alliance" : "a regional organisation")} with them"); Cell(_detail, ""); Cell(_detail, "");
            Action(_detail, "Found", n.FoundProblems[i], "Found a new bloc with this nation as the first partner.", () => new FoundBlocCommand { Nation = nation, Partner = target, Kind = kind });
        }
    }

    private void UpdateStrategic(WorldSnapshot snap)
    {
        if (snap.Strategic is not { } view) return;
        _strategicText.Text = view.Summary;
        if (view.Options.Length > 0) Header(_policies, "Policy", "Cost", "Effect", "");
        foreach (var option in view.Options)
        {
            Cell(_policies, option.Label);
            Cell(_policies, option.Cost);
            Cell(_policies, option.Detail);
            Action(_policies, "Apply", option.Problem, option.Detail, () => new Meridian.Sim.Deterrence.PolicyCommand
                { Nation = snap.PlayerNation, Action = option.Action });
        }
        Header(_powers, "Nation", "Tier", "Defense", "Protection", "Program");
        foreach (var row in view.Rows.OrderByDescending(x => x.Nation == snap.PlayerNation).ThenByDescending(x => x.Gap))
        {
            Cell(_powers, row.Name, row.Nation == snap.PlayerNation ? Gold : null);
            Cell(_powers, row.Tier);
            Cell(_powers, row.Defense);
            Cell(_powers, row.Status, row.Gap ? new Color(1, 0.5f, 0.4f) : null);
            Cell(_powers, row.Project);
        }
    }

    private void UpdateBlocs(DiplomacyWorldSnapshot w)
    {
        Header(_blocs, "Bloc", "Kind", "Leader", "Members", "");
        foreach (var b in w.Blocs.OrderBy(b => b.Kind).ThenByDescending(b => b.Members.Length))
        {
            var rules = new List<string>();
            if (b.MutualDefense) rules.Add("mutual defence");
            if (b.CommonMarket) rules.Add("common market");
            if (b.DemocracyOnly) rules.Add("democracies only");
            if (b.Unanimous) rules.Add("unanimous admission");
            if (b.Opinion > 0) rules.Add($"+{F(b.Opinion, "0")} opinion among members");
            if (b.Research > 0) rules.Add($"+{F(b.Research * 100, "0")}% research");
            string tip = $"{b.Description}\nArea: {b.Area}. Founded {b.Founded}. Rules: {string.Join(", ", rules)}.\nMembers: {string.Join(", ", b.MemberNames)}" +
                         (b.WouldRefuse.Length > 0 ? $"\nWould vote against us: {string.Join(", ", b.WouldRefuse)}" : "");
            Cell(_blocs, b.Name + (b.PlayerMember ? " (member)" : ""), new Color(b.Color).Lightened(0.3f), tip);
            Cell(_blocs, b.Kind);
            Cell(_blocs, b.LeaderName);
            Cell(_blocs, b.Members.Length.ToString(CultureInfo.InvariantCulture), null, tip);
            if (_p is not { } p) { Cell(_blocs, ""); continue; }
            int nation = p.Nation, bloc = b.Id;
            if (b.PlayerMember) Action(_blocs, "Leave", null, "Leave the bloc: members will resent it.", () => new LeaveBlocCommand { Nation = nation, Bloc = bloc });
            else Action(_blocs, "Apply", b.JoinProblem, "Apply to join: members vote on it." + (b.WouldRefuse.Length > 0 ? $" Against: {string.Join(", ", b.WouldRefuse)}." : ""),
                () => new JoinBlocCommand { Nation = nation, Bloc = bloc });
        }
    }

    private void UpdateCouncil(WorldSnapshot snap, DiplomacyWorldSnapshot w)
    {
        _councilText.Text = $"The {w.CouncilName} meets twice a year; next session {w.NextSession}. Permanent members with a veto: {string.Join(", ", w.PermanentNames)}. " +
                            "A resolution passes with the required majority of those voting and at least a quarter of nations voting yes, unless a permanent member vetoes it." +
                            (w.Sanctions.Length > 0 ? "\nUnder sanctions: " + string.Join(", ", w.Sanctions.Select(x => $"{x.TargetName} (until {x.Until})")) : "");
        Header(_pending, "Resolution", "Target", "Proposed by", "Yes/No/Abst.", "Vetoes", "Our interest", "Our vote");
        if (w.Pending.Length == 0) Cell(_pending, "Nothing tabled.");
        foreach (var r in w.Pending)
        {
            var rr = r;
            Cell(_pending, r.Name, null, r.Description);
            Cell(_pending, r.TargetName);
            Cell(_pending, r.ProposerName);
            Cell(_pending, $"{r.Yes}/{r.No}/{r.Abstain}");
            Cell(_pending, r.Vetoes.Length == 0 ? "" : string.Join(", ", r.Vetoes), new Color(1f, 0.55f, 0.45f));
            Cell(_pending, r.PlayerReasons is null ? "" : r.PlayerInterest > 0 ? "yes" : r.PlayerInterest < 0 ? "no" : "abstain", null, null,
                r.PlayerReasons is null ? null : () => new TooltipContent(null, rr.PlayerReasons));
            var row = new HBoxContainer();
            if (_p is { } p)
            {
                int nation = p.Nation, id = r.Id;
                foreach (var (label, vote) in new[] { ("Yes", 1), ("No", -1), ("Abstain", 0) })
                {
                    bool current = r.PlayerVote == vote;
                    var b = Action(row, current ? $"[{label}]" : label, null,
                        vote < 0 && p.PermanentSeat ? "No — as a permanent member, this is a veto." : $"Vote {label.ToLowerInvariant()}.",
                        () => new VoteCommand { Nation = nation, Resolution = id, Vote = vote });
                    b.Disabled = current;
                }
            }
            _pending.AddChild(row);
        }
        Header(_recent, "Decided", "Resolution", "Target", "Result", "Votes");
        foreach (var r in w.Recent.Take(14))
        {
            Cell(_recent, r.Decided.ToString());
            Cell(_recent, r.Name);
            Cell(_recent, r.TargetName);
            Cell(_recent, r.Status, r.Status == "passed" ? new Color(0.6f, 0.95f, 0.55f) : new Color(1f, 0.6f, 0.5f));
            Cell(_recent, $"{r.Yes}/{r.No}/{r.Abstain}" + (r.Vetoes.Length > 0 ? " vetoed by " + string.Join(", ", r.Vetoes) : ""));
        }
    }

    private void UpdateWorld(WorldSnapshot snap, DiplomacyWorldSnapshot w)
        => _world.Text = "Recent diplomacy:\n" + string.Join("\n", w.Events.Take(30).Select(e => $"{e.Date}  {e.Text}"));

    public void ShowTab(int index) => _tabs.CurrentTab = Math.Clamp(index, 0, _tabs.GetTabCount() - 1);
}
