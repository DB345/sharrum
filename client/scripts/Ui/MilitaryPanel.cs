using System;
using System.Collections.Generic;
using System.Globalization;
using System.Collections.Immutable;
using System.Linq;
using Godot;
using Meridian.Sim.Commands;
using Meridian.Sim.Economy;
using Meridian.Sim.Military;
using Meridian.Sim.Presentation;

namespace Meridian.Client.Ui;

/// <summary>
/// The army and war panel (G): our armies (select one, then right-click the map to move it), recruitment, generals,
/// our wars with the peace deal screen, war declarations, the world's wars and battles, our navy (fleets, shipbuilding) and our air force (wings, missions, drones). Every figure comes from
/// the snapshot; buttons only send commands.
/// </summary>
public partial class MilitaryPanel : PanelContainer
{
    public event Action<ICommand>? CommandIssued;
    public event Action? CloseRequested;
    /// <summary>An army was chosen in the panel (0 clears the selection).</summary>
    public event Action<int>? ArmySelected;
    public event Action<int>? ProvinceClicked;
    /// <summary>A fleet was chosen in the panel (0 clears the selection).</summary>
    public event Action<int>? FleetSelected;
    /// <summary>An air wing was chosen in the panel (0 clears the selection).</summary>
    public event Action<int>? WingSelected;

    public const int Width = 940;
    private CheckBox _rebuild = null!;
    private Label _homeFront = null!;
    private Label _title = null!, _summary = null!, _armyText = null!, _recruitText = null!, _worldText = null!, _navyText = null!, _fleetText = null!;
    private GridContainer _fleets = null!, _fleetDetail = null!, _ships = null!, _shipyard = null!;
    private int _fleet;
    public const int NavyTab = 6;
    public const int AirTab = 7;
    public const int SanctionsTab = 8;
    private Label _airText = null!, _wingText = null!;
    private GridContainer _wings = null!, _wingDetail = null!, _airTypes = null!, _hangar = null!;
    private int _wing, _airTarget;
    private Meridian.Sim.Map.MapData? _map;
    public int SelectedWing => _wing;
    private TabContainer _tabs = null!;
    private GridContainer _armies = null!, _armyDetail = null!, _units = null!, _training = null!, _generals = null!, _offers = null!, _targets = null!,
        _worldWars = null!, _battles = null!, _log = null!, _history = null!, _conflicts = null!, _worldConflicts = null!,
        _coalitions = null!, _sanctions = null!, _annexations = null!;
    private Label _brakesText = null!;
    private VBoxContainer _wars = null!;
    private LineEdit _opponent = null!;
    private Label _count = null!;
    private PlayerMilitary? _p;
    private MilitaryWorldSnapshot? _w;
    internal Func<MilitaryWorldSnapshot?>? ContactView { get; set; }
    private WorldSnapshot? _snap;
    private int _army;
    // peace deal being drafted: war id -> chosen terms
    private readonly Dictionary<int, HashSet<(string Kind, int Province)>> _draft = new();

    public int SelectedArmy => _army;

    private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
    private static readonly Color Gold = new(1f, 0.85f, 0.45f);
    private static readonly Color Good = new(0.6f, 0.95f, 0.55f);
    private static readonly Color Bad = new(1f, 0.55f, 0.45f);
    private static readonly Color Dim = new(0.6f, 0.6f, 0.6f);

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 0);
        AddThemeStyleboxOverride("panel", UiTheme.Window(UiTheme.Red));
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 6);
        AddChild(body);

        var head = new HBoxContainer();
        body.AddChild(head);
        _title = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        UiTheme.Title(_title);
        head.AddChild(_title);
        var close = new Button { Text = "Close (G)", FocusMode = FocusModeEnum.None };
        UiTheme.CloseButton(close);
        close.Pressed += () => CloseRequested?.Invoke();
        head.AddChild(close);
        _summary = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(Width - 24, 0) };
        body.AddChild(_summary);
        var home = new HBoxContainer();
        home.AddThemeConstantOverride("separation", 10);
        body.AddChild(home);
        _homeFront = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(Width - 220, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        home.AddChild(_homeFront);
        _rebuild = new CheckBox { Text = "Pay for reconstruction", FocusMode = FocusModeEnum.None };
        _rebuild.Toggled += on => { if (_p is { } pm && on != pm.Reconstruction) CommandIssued?.Invoke(new ReconstructionCommand { Nation = pm.Nation, On = on }); };
        Tooltips.Attach(_rebuild, "Rebuild war-damaged provinces faster at a monthly cost, a share of the output lying in ruins. " +
                                  "Without it, provinces still rebuild slowly once they are back in our hands and quiet.");
        home.AddChild(_rebuild);

        _tabs = new TabContainer { CustomMinimumSize = new Vector2(Width - 24, GetViewportRect().Size.Y < 810 ? 400 : 470) };
        body.AddChild(_tabs);

        var ar = Box("Armies");
        Text(ar).Text = "Select an army, then right-click a province on the map to march there (click our army markers on the map to select them too). " +
                        "Armies above a province's supply limit lose strength; the Supply map mode (period key) shows the limits.";
        _armies = Grid(ar, 8);
        _armyText = Text(ar);
        _armyDetail = Grid(ar, 4);

        var re = Box("Recruit");
        _recruitText = Text(re);
        _units = Grid(re, 9);
        re.AddChild(new Label { Text = "In training:" });
        _training = Grid(re, 2);

        var ge = Box("Generals");
        Text(ge).Text = "Each pip of attack or defence adds 5% to the side's dice. Hire a general by assigning one to an army (Armies tab). Generals retire with age.";
        _generals = Grid(ge, 5);

        var wa = Box("Wars");
        Text(wa).Text = "Warscore comes from occupied land (capital counts double), battles won and the war goal held over time. " +
                        "Pick terms and offer peace: an AI accepts if the terms cost no more than our warscore (plus their war exhaustion). Hold a province to demand it, including capitals. Only a small nation we fully occupy can be annexed whole.";
        wa.AddChild(new Label { Text = "Peace offers to answer:" });
        _offers = Grid(wa, 5);
        wa.AddChild(new Label { Text = "Border conflicts (undeclared: no allies called, no land taken):" });
        _conflicts = Grid(wa, 6);
        wa.AddChild(new Label { Text = "Obligations from past wars:" });
        _treaties = Grid(wa, 4);
        _wars = new VBoxContainer();
        _wars.AddThemeConstantOverride("separation", 10);
        wa.AddChild(_wars);

        var de = Box("Declare war");
        Text(de).Text = "Search any country. A claim, a military rival, a Council sanction, a restless region, a resource we lack or a collapsed state is a casus belli; " +
                        "war without one costs legitimacy and the world's opinion. Their allies and guarantors may join them. Taking land angers everyone nearby (aggressive expansion), and the land brings its share of the loser's debt.\n" +
                        "A border conflict is the step below war: clashes and strikes over their provinces next to ours, with no allies called and no land taken. " +
                        "It costs a little legitimacy, and ends in a ceasefire or escalates into war (heavy losses escalate it on their own).";
        _opponent = new LineEdit { PlaceholderText = "Search countries · use Diplomacy → Relations to justify war", ClearButtonEnabled = true };
        de.AddChild(_opponent);
        _count = Text(de);
        _targets = Grid(de, 6);
        _opponent.TextChanged += _ => { if (_p is { } p) { Clear(_targets); UpdateTargets(p); } };

        var wo = Box("World");
        _worldText = Text(wo);
        wo.AddChild(new Label { Text = "Wars under way:" });
        _worldWars = Grid(wo, 6);
        wo.AddChild(new Label { Text = "Border conflicts:" });
        _worldConflicts = Grid(wo, 5);
        wo.AddChild(new Label { Text = "Battles being fought:" });
        _battles = Grid(wo, 6);
        wo.AddChild(new Label { Text = "Recent battles:" });
        _log = Grid(wo, 5);
        wo.AddChild(new Label { Text = "Wars ended:" });
        _history = Grid(wo, 5);

        var na = Box("Navy");
        _navyText = Text(na);
        _fleets = Grid(na, 7);
        _fleetText = Text(na);
        _fleetDetail = Grid(na, 4);
        na.AddChild(new Label { Text = "Build ships:" });
        _ships = Grid(na, 10);
        na.AddChild(new Label { Text = "In the shipyard:" });
        _shipyard = Grid(na, 2);

        var ai = Box("Air");
        _airText = Text(ai);
        _wings = Grid(ai, 8);
        _wingText = Text(ai);
        _wingDetail = Grid(ai, 3);
        ai.AddChild(new Label { Text = "Build squadrons:" });
        _airTypes = Grid(ai, 10);
        ai.AddChild(new Label { Text = "Being built:" });
        _hangar = Grid(ai, 2);

        var br = Box("Sanctions");
        Text(br).Text = "The modern brakes on conquest. Annexed land stays unrecognized for years: it produces less and breeds insurgents while our legitimacy is low. " +
                        "Nations sanction aggressors (embargo cuts trade, asset freeze seizes reserves, banking cutoff hurts most), weighted by their share of the world economy; " +
                        "the reserve currency holder weighs double. Nations alarmed by conquests form coalitions whose members join any war the aggressor starts. " +
                        "Sanction a nation from the Declare war tab.";
        _brakesText = Text(br);
        br.AddChild(new Label { Text = "Coalitions:" });
        _coalitions = Grid(br, 5);
        br.AddChild(new Label { Text = "Sanctions in force:" });
        _sanctions = Grid(br, 6);
        br.AddChild(new Label { Text = "Unrecognized annexations:" });
        _annexations = Grid(br, 5);
        BuildFronts();
    }

    /// <summary>The static map, for air region names.</summary>
    public void SetMap(Meridian.Sim.Map.MapData map) => _map = map;

    private string RegionName(int r) => _map is null || r <= 0 ? "" : _map.Region(r).Name;

    /// <summary>Selects an air wing (from the list or the command line) and shows the Air tab.</summary>
    public void SelectWing(int id)
    {
        _wing = id;
        _airTarget = 0;
        _tabs.CurrentTab = AirTab;
        _p = null;
        if (_snap is not null) Update(_snap);
    }

    /// <summary>Aims the selected wing at the air region of a province (right-click on the map).</summary>
    public void SetAirTarget(int province)
    {
        if (_map is null || province <= 0) return;
        _airTarget = _map.Area(_map.Province(province).Area).Region;
        _tabs.CurrentTab = AirTab;
        _p = null;
        if (_snap is not null) Update(_snap);
    }

    private static readonly Dictionary<string, string> MissionHelp = new()
    {
        ["superiority"] = "contest the sky: shoot down enemy aircraft and drones",
        ["cas"] = "strike enemy troops in our battles there",
        ["interdiction"] = "slow and wear down enemy armies there",
        ["bombing"] = "wreck enemy industry and supply lines there",
        ["supply"] = "fly in supplies: our armies there need less from the land",
    };

    private void UpdateAir(PlayerMilitary p)
    {
        if (p.Air is not { } air) return;
        if (_wing != 0 && air.Wings.All(w => w.Id != _wing)) { _wing = 0; _airTarget = 0; WingSelected?.Invoke(0); }
        _airText.Text = $"Air budget {EconomyPresentation.Money(air.Budget)}/yr (20% of military spending), upkeep {EconomyPresentation.Money(air.Upkeep)}/yr " +
                        $"(funding {F(air.Funding * 100, "0")}%). Enemy bombing has knocked out {F(air.Bombed * 100, "0")}% of our output.\n" +
                        "Select a wing, right-click a province on the map to aim it at that province's air region, then pick a mission. Air superiority " +
                        "gives our land battles there up to +25% and makes enemy ground attack and bombing fail. Drones fly with an army (strikes in its battles) " +
                        "or contest the sky, but alone or without our fighters overhead they are shot down fast. The Air map mode shows who rules each region's sky.";
        Header(_wings, "Wing", "Type", "Squadrons", "Strength", "Base", "Mission", "Sky", "");
        foreach (var w in air.Wings)
        {
            Cell(_wings, w.Name, w.Id == _wing ? Gold : null);
            Cell(_wings, w.Type);
            Cell(_wings, w.Size.ToString(CultureInfo.InvariantCulture));
            Cell(_wings, F(w.Strength * 100, "0") + "%", w.Strength < 0.5 ? Bad : null);
            Cell(_wings, w.BaseName);
            Cell(_wings, w.Ready is { } r ? $"rebasing (ready {r})" : w.Mission == "attach" ? $"with {w.ArmyName}" : w.Mission == "none" ? "at base" : $"{w.MissionName}, {w.RegionName}",
                w.Mission == "none" ? Dim : null);
            Cell(_wings, w.Superiority < 0 ? "—" : F(w.Superiority * 100, "0") + "%", w.Superiority < 0 ? Dim : w.Superiority >= 0.6 ? Good : w.Superiority < 0.4 ? Bad : null,
                "Our share of air power over the region this wing flies over (aircraft plus anti-air); — where no air war is fought.");
            int id = w.Id;
            Plain(_wings, w.Id == _wing ? "Selected" : "Select", "Select this wing, then right-click the map to choose its region.", () =>
            {
                _wing = id;
                _airTarget = 0;
                WingSelected?.Invoke(id);
                _p = null;
                if (_snap is not null) Update(_snap);
            }, w.Id == _wing);
        }
        if (air.Wings.Length == 0) Cell(_wings, "No air wings.");
        var sel = air.Wings.FirstOrDefault(w => w.Id == _wing);
        _wingText.Text = "";
        if (sel is not null)
        {
            int nation = p.Nation, wing = sel.Id;
            int target = _airTarget > 0 ? _airTarget : sel.Region;
            double reach = target > 0 && target <= air.RegionReachKm.Length ? air.RegionReachKm[target - 1] : 0;
            _wingText.Text = target > 0
                ? $"{sel.Name}: target region {RegionName(target)}" + (reach > 0 ? $", {F(reach, "N0")} km from our nearest land" : " (we hold land there)") +
                  $"; {sel.Type} range {F(sel.RangeKm, "N0")} km. Right-click the map to choose another region."
                : $"{sel.Name}: right-click a province on the map to choose the air region for its mission.";
            Header(_wingDetail, "Order", "", "");
            foreach (var m in sel.Missions)
            {
                if (m == "attach") continue;
                string mission = m;
                if (m == "none")
                {
                    Cell(_wingDetail, "Stand down"); Cell(_wingDetail, "stay at base and fly nothing");
                    Action(_wingDetail, "At base", sel.Mission == "none" ? "Already at base." : null, "Stand the wing down.",
                        () => new AirMissionCommand { Nation = nation, Wing = wing, Mission = "none" });
                    continue;
                }
                string? problem = target == 0 ? "Right-click the map to choose a region first."
                    : reach > sel.RangeKm ? $"{RegionName(target)} is out of range ({F(reach, "N0")} km; {sel.Type} reach {F(sel.RangeKm, "N0")} km)."
                    : sel.Mission == m && sel.Region == target ? "Already flying this." : null;
                Cell(_wingDetail, char.ToUpperInvariant(Air.MissionName(m)[0]) + Air.MissionName(m)[1..]);
                Cell(_wingDetail, MissionHelp.GetValueOrDefault(m, ""));
                Action(_wingDetail, "Fly", problem, $"Fly {Air.MissionName(m)} over {RegionName(target)} (rebasing within range if needed).",
                    () => new AirMissionCommand { Nation = nation, Wing = wing, Mission = mission, Region = target });
            }
            if (sel.Missions.Contains("attach"))
                foreach (var a in p.Armies.Where(a => !a.AtSea && a.Units > 0).OrderByDescending(a => a.Units).ThenBy(a => a.Id).Take(6))
                {
                    int army = a.Id;
                    Cell(_wingDetail, $"Fly with {a.Name}");
                    Cell(_wingDetail, $"{a.Units} units in {a.LocationName}");
                    Action(_wingDetail, "Attach", sel.Army == a.Id ? "Already with this army." : null, "The drones fly with this army: strikes in its battles.",
                        () => new AttachDronesCommand { Nation = nation, Wing = wing, Army = army });
                }
            Cell(_wingDetail, "Disband"); Cell(_wingDetail, "scrap the wing (no refund)");
            Action(_wingDetail, "Disband", null, "Disband this wing.", () => new DisbandWingCommand { Nation = nation, Wing = wing });
        }
        Header(_airTypes, "Type", "Generation", "Air", "Ground", "Bombing", "Supply", "Range", "Upkeep/yr", "Cost", "");
        foreach (var t in air.AirTypes)
        {
            Cell(_airTypes, t.Name, null, t.Description);
            Cell(_airTypes, t.Generation);
            Cell(_airTypes, t.Air > 0 ? F(t.Air, "0.0") : "—");
            Cell(_airTypes, t.Ground > 0 ? F(t.Ground, "0.0") : "—");
            Cell(_airTypes, t.Bombing > 0 ? F(t.Bombing, "0.0") : "—");
            Cell(_airTypes, t.Supply > 0 ? F(t.Supply, "0.0") : "—");
            Cell(_airTypes, F(t.RangeKm, "N0") + " km");
            Cell(_airTypes, EconomyPresentation.Money(t.Upkeep));
            Cell(_airTypes, EconomyPresentation.Money(t.BuildCost), null, $"Takes {t.BuildDays} days to build; crews {t.Manpower}.");
            int nation = p.Nation;
            string type = t.Id;
            var row = new HBoxContainer();
            Action(row, "+1", t.Problem, $"Build one {t.Name}.", () => new BuildAirCommand { Nation = nation, Type = type, Count = 1 });
            Action(row, "+3", t.Problem, $"Build three {t.Name}s.", () => new BuildAirCommand { Nation = nation, Type = type, Count = 3 });
            _airTypes.AddChild(row);
        }
        if (air.Hangar.Length == 0) Cell(_hangar, "Nothing being built.");
        foreach (var g in air.Hangar.GroupBy(t => (t.Type, t.Ready)))
        {
            Cell(_hangar, $"{g.Count()} × {g.Key.Type}");
            Cell(_hangar, $"ready {g.Key.Ready}");
        }
    }

    /// <summary>Selects a fleet (from the map or the list) and shows the Navy tab.</summary>
    public void SelectFleet(int id)
    {
        _fleet = id;
        _tabs.CurrentTab = NavyTab;
        _p = null;
        if (_snap is not null) Update(_snap);
    }

    private void UpdateNavy(PlayerMilitary p)
    {
        if (p.Navy is not { } nv) return;
        if (_fleet != 0 && nv.Fleets.All(f => f.Id != _fleet)) { _fleet = 0; FleetSelected?.Invoke(0); }
        _navyText.Text = nv.HomeZone == 0
            ? "We have no coast, so no navy. Armies cannot cross the sea."
            : $"Naval budget {EconomyPresentation.Money(nv.Budget)}/yr (30% of military spending), upkeep {EconomyPresentation.Money(nv.Upkeep)}/yr (funding {F(nv.Funding * 100, "0")}%). " +
              $"Transports carry {nv.Capacity} army units at once ({nv.CapacityUsed} at sea now): order an army to a province overseas and it marches to a port and sails. " +
              $"Enemy fleets on our coasts blockade {F(nv.Blockade * 100, "0")}% of our ports (by output).\n" +
              "Select a fleet, then right-click a sea zone to sail there. A fleet on an enemy coast blockades its ports (their trade and output fall, our warscore rises) " +
              "and in a strait it closes the chokepoint to their trade. Enemy fleets in the same zone fight; carriers also support land battles on nearby coasts.";
        Header(_fleets, "Fleet", "Where", "Ships", "Strength", "Power", "Orders", "");
        foreach (var f in nv.Fleets)
        {
            Cell(_fleets, f.Name, f.Id == _fleet ? Gold : null);
            Cell(_fleets, f.ZoneName);
            Cell(_fleets, f.Ships.ToString(CultureInfo.InvariantCulture), null, string.Join(", ", f.Groups.Select(g => $"{g.Count} {g.Type}")));
            Cell(_fleets, F(f.Strength * 100, "0") + "%", f.Strength < 0.5 ? Bad : null);
            Cell(_fleets, F(f.Power, "0.0"));
            Cell(_fleets, f.Retreating ? "retreating" : f.Destination > 0 ? "to " + f.DestinationName : f.Blockading > 0 ? $"blockading {Plural(f.Blockading, "port")}" : "on station",
                f.Retreating ? Bad : f.Blockading > 0 ? Good : null);
            int id = f.Id;
            Plain(_fleets, f.Id == _fleet ? "Selected" : "Select", "Select this fleet; right-click a sea zone to sail there.", () =>
            {
                _fleet = id;
                FleetSelected?.Invoke(id);
                _p = null;
                if (_snap is not null) Update(_snap);
            }, f.Id == _fleet);
        }
        if (nv.Fleets.Length == 0) Cell(_fleets, "No fleets.");
        var sel = nv.Fleets.FirstOrDefault(f => f.Id == _fleet);
        _fleetText.Text = sel is null ? "" : $"{sel.Name} in the {sel.ZoneName}: " + string.Join(", ", sel.Groups.Select(g => $"{g.Count} {g.Type} ({F(g.Strength * 100, "0")}%)")) +
                                             (sel.Destination > 0 ? $". Sailing to the {sel.DestinationName} ({Plural(sel.Path.Length, "zone")})." : ".");
        if (sel is not null)
        {
            int nation = p.Nation, fleet = sel.Id;
            Header(_fleetDetail, "Action", "", "", "");
            Cell(_fleetDetail, "Split"); Cell(_fleetDetail, "every other ship forms a new fleet"); Cell(_fleetDetail, "");
            Action(_fleetDetail, "Split", sel.Ships < 2 ? "Too few ships to split." : sel.Retreating ? "The fleet is retreating." : null, "Split the fleet in two.",
                () => new SplitFleetCommand { Nation = nation, Fleet = fleet });
            bool others = nv.Fleets.Any(o => o.Id != sel.Id && o.Zone == sel.Zone && o.Destination == 0 && !o.Retreating);
            Cell(_fleetDetail, "Merge"); Cell(_fleetDetail, "bring in our other fleets on station here"); Cell(_fleetDetail, "");
            Action(_fleetDetail, "Merge", others ? null : "No other fleet of ours is on station here.", "Merge them into this fleet.",
                () => new MergeFleetsCommand { Nation = nation, Fleet = fleet });
            Cell(_fleetDetail, "Stop"); Cell(_fleetDetail, "hold the current zone"); Cell(_fleetDetail, "");
            Action(_fleetDetail, "Halt", sel.Destination == 0 ? "Not moving." : sel.Retreating ? "The fleet is retreating." : null, "Stop sailing.",
                () => new MoveFleetCommand { Nation = nation, Fleet = fleet, Zone = sel.Zone });
            if (nv.HomeZone > 0)
            {
                Cell(_fleetDetail, "Home"); Cell(_fleetDetail, "sail back to home waters (repairs faster)"); Cell(_fleetDetail, "");
                Action(_fleetDetail, "Go home", sel.Zone == nv.HomeZone ? "Already home." : sel.Retreating ? "The fleet is retreating." : null, "Sail home.",
                    () => new MoveFleetCommand { Nation = nation, Fleet = fleet, Zone = nv.HomeZone });
            }
        }
        Header(_ships, "Type", "Generation", "Attack", "Defence", "Air", "Carries", "Speed", "Upkeep/yr", "Cost", "");
        foreach (var t in nv.ShipTypes)
        {
            Cell(_ships, t.Name, null, t.Description);
            Cell(_ships, t.Generation);
            Cell(_ships, F(t.Attack, "0.0"));
            Cell(_ships, F(t.Defense, "0.0"));
            Cell(_ships, t.Air > 0 ? F(t.Air, "0.0") : "—");
            Cell(_ships, t.Capacity > 0 ? Plural(t.Capacity, "unit") : "—");
            Cell(_ships, F(t.SpeedKm, "0") + " km/d");
            Cell(_ships, EconomyPresentation.Money(t.Upkeep));
            Cell(_ships, EconomyPresentation.Money(t.BuildCost), null, $"Takes {t.BuildDays} days to build; crew {t.Manpower}.");
            int nation = p.Nation;
            string type = t.Id;
            var row = new HBoxContainer();
            Action(row, "+1", t.Problem, $"Build one {t.Name}.", () => new BuildShipCommand { Nation = nation, Type = type, Count = 1 });
            Action(row, "+3", t.Problem, $"Build three {t.Name}s.", () => new BuildShipCommand { Nation = nation, Type = type, Count = 3 });
            _ships.AddChild(row);
        }
        if (nv.Shipyard.Length == 0) Cell(_shipyard, "Nothing being built.");
        foreach (var g in nv.Shipyard.GroupBy(t => (t.Type, t.Ready)))
        {
            Cell(_shipyard, $"{g.Count()} × {g.Key.Type}");
            Cell(_shipyard, $"ready {g.Key.Ready}");
        }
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

    private static GridContainer Grid(Node box, int columns)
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
        foreach (var n in names) Cell(grid, n, new Color(0.9f, 0.8f, 0.75f));
    }

    private Button Action(Node parent, string text, string? problem, string tip, Func<ICommand> command)
    {
        var b = new Button { Text = text, Disabled = problem is not null, FocusMode = FocusModeEnum.None };
        b.Pressed += () => CommandIssued?.Invoke(command());
        Tooltips.Attach(b, problem ?? tip);
        parent.AddChild(b);
        return b;
    }

    private Button Plain(Node parent, string text, string tip, System.Action onPress, bool disabled = false)
    {
        var b = new Button { Text = text, Disabled = disabled, FocusMode = FocusModeEnum.None };
        b.Pressed += onPress;
        Tooltips.Attach(b, tip);
        parent.AddChild(b);
        return b;
    }

    private static string Plural(int n, string one, string? many = null) => $"{n} {(n == 1 ? one : many ?? one + "s")}";

    private string NationName(int nation) => _snap is null || nation <= 0 ? "" : _snap.Nation(nation).Name;
    private string Names(IEnumerable<int> ids) => string.Join(", ", ids.Select(NationName));

    /// <summary>Selects an army (from the map or the list) and shows the Armies tab.</summary>
    public void SelectArmy(int id)
    {
        _army = id;
        _tabs.CurrentTab = 0;
        _p = null;
        if (_snap is not null) Update(_snap);
    }

    public void Update(WorldSnapshot snap)
    {
        var contacts = ContactView == null ? snap.MilitaryWorld : ContactView();
        if (ReferenceEquals(snap.PlayerMilitary, _p) && ReferenceEquals(contacts, _w) && _w is not null) return;
        _snap = snap;
        _p = snap.PlayerMilitary;
        _w = contacts;
        foreach (var g in new Node[] { _armies, _armyDetail, _units, _training, _generals, _offers, _conflicts, _wars, _targets, _worldWars, _worldConflicts, _coalitions, _sanctions, _annexations, _battles, _log, _history, _fleets, _fleetDetail, _ships, _shipyard, _wings, _wingDetail, _airTypes, _hangar, _fronts, _frontArmies, _newFronts, _treaties }) Clear(g);
        if (_w is not null) UpdateWorld(_w);
        if (_p is not { } p)
        {
            _count.Text = "";
            _title.Text = "ARMIES AND WARS";
            _summary.Text = "You are observing. Choose a nation to command its army. The World tab follows every war.";
            _homeFront.Text = "";
            _armyText.Text = _recruitText.Text = _navyText.Text = _fleetText.Text = _airText.Text = _wingText.Text = _frontText.Text = "";
            ResetSize();
            return;
        }
        _title.Text = $"ARMIES AND WARS — {NationName(p.Nation)}";
        _summary.Text = $"Manpower {F(p.Manpower / 1000, "N0")}k of {F(p.ManpowerMax / 1000, "N0")}k   Land budget {EconomyPresentation.Money(p.Budget)}/yr, upkeep {EconomyPresentation.Money(p.Upkeep)}/yr " +
                        $"(funding {F(p.Funding * 100, "0")}%)   War exhaustion {F(p.WarExhaustion, "0.0")}" +
                        (p.DisarmedUntil is { } d ? $"   DISARMED until {d}" : "") +
                        (p.Wars.Length > 0 ? $"   At war: {string.Join(", ", p.Wars.Select(w => w.Name))}" : "   At peace");
        _rebuild.SetPressedNoSignal(p.Reconstruction);
        _homeFront.Text = $"War damage {F(p.Damaged * 100, "0.0")}% of output" +
                          (p.Reconstruction ? p.ReconstructionCost > 0 ? $", rebuilding for {EconomyPresentation.Money(p.ReconstructionCost)}/mo" : ", reconstruction unfunded" : "") +
                          $"   Refugees: {F(p.Fled / 1000, "N0")}k of our people displaced, {F(p.Sheltered / 1000, "N0")}k sheltering here" +
                          (p.HostedAbroad > 0 ? $" ({F(p.HostedAbroad / 1000, "N0")}k from abroad, {EconomyPresentation.Money(p.RefugeeCost)}/mo)" : "") +
                          $"; borders {(p.ImmigrationPolicy switch { 0 => "open", 1 => "restricted", _ => "closed" })} (Politics, I)";
        UpdateArmies(p);
        UpdateRecruit(p);
        UpdateGenerals(p);
        UpdateWars(p);
        UpdateTargets(p);
        UpdateNavy(p);
        UpdateAir(p);
        UpdateFronts(p);
        UpdateTreaties(p);
        ResetSize();
    }

    private void UpdateArmies(PlayerMilitary p)
    {
        if (_army != 0 && p.Armies.All(a => a.Id != _army)) { _army = 0; ArmySelected?.Invoke(0); }
        Header(_armies, "Army", "Where", "Units", "Strength", "Morale", "General", "Orders", "");
        foreach (var a in p.Armies)
        {
            var row = a;
            Cell(_armies, a.Name, a.Id == _army ? Gold : null);
            Cell(_armies, a.LocationName);
            Cell(_armies, a.Units.ToString(CultureInfo.InvariantCulture), a.UnitsHere > a.SupplyLimit ? Bad : null,
                $"{a.UnitsHere} of our units here; supply limit {F(a.SupplyLimit, "0.#")}.");
            Cell(_armies, F(a.Strength * 100, "0") + "%", a.Strength < 0.5 ? Bad : null);
            Cell(_armies, F(a.Morale * 100, "0") + "%", a.Morale < 0.5 ? Bad : null);
            Cell(_armies, a.GeneralName.Length > 0 ? a.GeneralName : "—");
            Cell(_armies, a.InBattle ? "in battle" : a.Retreating ? "retreating" : a.Destination > 0 ? "to " + a.DestinationName : "holding",
                a.InBattle ? Bad : null);
            int id = a.Id;
            Plain(_armies, a.Id == _army ? "Selected" : "Select", "Select this army; right-click the map to move it.", () =>
            {
                _army = id;
                ArmySelected?.Invoke(id);
                ProvinceClicked?.Invoke(row.Location);
                _p = null;
                if (_snap is not null) Update(_snap);
            }, a.Id == _army);
        }
        var sel = p.Armies.FirstOrDefault(a => a.Id == _army);
        if (sel is null)
        {
            _armyText.Text = p.Armies.Length == 0 ? "We have no armies. Recruit units: they gather at the capital." : "No army selected.";
            return;
        }
        _armyText.Text = $"{sel.Name} at {sel.LocationName}: {sel.Units} units, power {F(sel.Power, "0.0")}, " +
                         $"attrition {F(sel.Attrition.Total, "0.0")}% a month (hover), supply limit {F(sel.SupplyLimit, "0.#")} for {sel.UnitsHere} units here." +
                         $"\nSupply {(sel.AtSea ? "carried by sea" : sel.SupplyCut ? "CUT OFF" : sel.Supply >= 0.999 ? "at home" : $"{F(sel.Supply * 100, "0")}% over {sel.SupplySteps} steps" + (sel.SupplyRaids > 0 ? $", raided at {sel.SupplyRaids}" : ""))}" +
                         $", veterancy {Veterancy(sel.Experience)} ({F(sel.Experience * 100, "0")}%)." +
                         (sel.Destination > 0 ? $" Marching to {sel.DestinationName} ({sel.Path.Length} provinces)." : "") +
                         (sel.Contractor.Length > 0 ? (sel.Guard ? $"\n{sel.Contractor} contractors guarding its concession: they defend it but take no orders." : $"\nHired from {sel.Contractor}: no manpower or upkeep, the corporation reinforces them. End the contract in Corporations (;).") : "") +
                         "\nComposition: " + string.Join(", ", sel.Groups.Select(g => $"{g.Count} {g.Type} ({F(g.Strength * 100, "0")}%)"));
        _armyText.MouseFilter = MouseFilterEnum.Stop;
        Tooltips.Attach(_armyText, () => _p?.Armies.FirstOrDefault(a => a.Id == _army) is { } x ? new TooltipContent(null, x.Attrition) : null);

        int nation = p.Nation, army = sel.Id;
        Header(_armyDetail, "Action", "", "", "");
        Cell(_armyDetail, "Split"); Cell(_armyDetail, "every other unit forms a new army"); Cell(_armyDetail, "");
        Action(_armyDetail, "Split", sel.Units < 2 ? "Too few units to split." : sel.InBattle ? "The army is in battle." : null, "Split the army in two.",
            () => new SplitArmyCommand { Nation = nation, Army = army });
        foreach (var other in p.Armies.Where(o => o.Id != sel.Id && o.Location == sel.Location))
        {
            int oid = other.Id;
            Cell(_armyDetail, "Merge"); Cell(_armyDetail, $"{other.Name} ({other.Units} units) is here"); Cell(_armyDetail, "");
            Action(_armyDetail, "Merge", sel.InBattle || other.InBattle ? "An army is in battle." : null, $"Bring {other.Name} into {sel.Name}.",
                () => new MergeArmiesCommand { Nation = nation, Army = army, Other = oid });
        }
        Cell(_armyDetail, "Stop"); Cell(_armyDetail, "hold the current province"); Cell(_armyDetail, "");
        Action(_armyDetail, "Halt", sel.Destination == 0 ? "Not moving." : null, "Stop marching.",
            () => new MoveArmyCommand { Nation = nation, Army = army, Province = sel.Location });
        Cell(_armyDetail, "General"); Cell(_armyDetail, sel.GeneralName.Length > 0 ? sel.GeneralName : "none"); Cell(_armyDetail, "");
        var gen = new HBoxContainer();
        _armyDetail.AddChild(gen);
        Action(gen, $"Hire ({EconomyPresentation.Money(p.GeneralCost)})", null, "Hire a new general (random skill) and give them this army.",
            () => new GeneralCommand { Nation = nation, Army = army, General = 0 });
        foreach (var g in p.Generals.Where(g => g.Army == 0))
        {
            int gid = g.Id;
            Action(gen, $"{g.Name} {g.Attack}/{g.Defense}", null, $"Assign {g.Name} (attack {g.Attack}, defence {g.Defense}, {g.Trait}).",
                () => new GeneralCommand { Nation = nation, Army = army, General = gid });
        }
        Cell(_armyDetail, "Disband"); Cell(_armyDetail, "saves upkeep; manpower returns"); Cell(_armyDetail, "");
        Action(_armyDetail, "Disband", sel.InBattle ? "The army is in battle." : null, "Disband the army.",
            () => new DisbandArmyCommand { Nation = nation, Army = army });
    }

    private void UpdateRecruit(PlayerMilitary p)
    {
        _recruitText.Text = "Units cost money and manpower and train for three months at the capital. Upkeep is paid from the land budget " +
                            "(half the military share of the budget, F): when it falls short, morale and reinforcement suffer. " +
                            "Units upgrade to the best generation our technology allows, free of charge.";
        Header(_units, "Type", "Generation", "Attack", "Defence", "Speed", "Upkeep/yr", "Cost", "Manpower", "");
        int nation = p.Nation;
        foreach (var u in p.UnitTypes)
        {
            Cell(_units, u.Name, null, u.Description);
            Cell(_units, u.Generation);
            Cell(_units, F(u.Attack, "0.0"));
            Cell(_units, F(u.Defense, "0.0"));
            Cell(_units, F(u.SpeedKm, "0") + " km/d");
            Cell(_units, EconomyPresentation.Money(u.Upkeep));
            Cell(_units, EconomyPresentation.Money(u.RecruitCost));
            Cell(_units, F(u.Manpower / 1000.0, "0.#") + "k");
            var row = new HBoxContainer();
            string type = u.Id;
            Action(row, "+1", u.Problem, $"Recruit one {u.Name} unit.", () => new RecruitCommand { Nation = nation, Type = type, Count = 1 });
            Action(row, "+5", u.Problem, $"Recruit five {u.Name} units.", () => new RecruitCommand { Nation = nation, Type = type, Count = 5 });
            _units.AddChild(row);
        }
        if (p.Training.Length == 0) Cell(_training, "Nothing in training.");
        foreach (var g in p.Training.GroupBy(t => (t.Type, t.Ready)))
        {
            Cell(_training, $"{g.Count()} × {g.Key.Type}");
            Cell(_training, $"ready {g.Key.Ready}");
        }
    }

    private void UpdateGenerals(PlayerMilitary p)
    {
        Header(_generals, "General", "Attack", "Defence", "Trait", "Army");
        if (p.Generals.Length == 0) Cell(_generals, "No generals.");
        foreach (var g in p.Generals)
        {
            Cell(_generals, g.Name);
            Cell(_generals, g.Attack.ToString(CultureInfo.InvariantCulture));
            Cell(_generals, g.Defense.ToString(CultureInfo.InvariantCulture));
            Cell(_generals, g.Trait);
            Cell(_generals, p.Armies.FirstOrDefault(a => a.Id == g.Army)?.Name ?? "unassigned");
        }
    }

    private void UpdateWars(PlayerMilitary p)
    {
        int nation = p.Nation;
        Header(_offers, "From", "Terms", "Cost", "Lapses", "");
        if (p.Offers.Length == 0) Cell(_offers, "None.");
        foreach (var o in p.Offers)
        {
            Cell(_offers, NationName(o.From));
            Cell(_offers, o.Terms);
            Cell(_offers, F(o.Cost, "0"));
            Cell(_offers, o.Expires.ToString());
            var row = new HBoxContainer();
            int id = o.Id;
            Action(row, "Accept", null, "Accept and end the war on these terms.", () => new AnswerPeaceCommand { Nation = nation, Offer = id, Accept = true });
            Action(row, "Refuse", null, "Refuse: the war goes on.", () => new AnswerPeaceCommand { Nation = nation, Offer = id, Accept = false });
            _offers.AddChild(row);
        }
        Header(_conflicts, "Conflict", "Against", "Months", "Score", "Losses (ours / theirs)", "");
        var conflicts = p.Conflicts.IsDefault ? ImmutableArray<PlayerConflictRow>.Empty : p.Conflicts;
        if (conflicts.Length == 0) Cell(_conflicts, "None.");
        foreach (var c in conflicts)
        {
            Cell(_conflicts, c.Name, null, $"Contested: {string.Join(", ", c.Zone.Select(z => _map?.Province(z).Name ?? z.ToString()))}");
            Cell(_conflicts, NationName(c.Other));
            Cell(_conflicts, c.Months.ToString());
            Cell(_conflicts, F(c.Score, "+0;-0;0"), c.Score >= 0 ? Good : Bad);
            Cell(_conflicts, $"{F(c.OurLosses / 1000, "0.0")}k / {F(c.TheirLosses / 1000, "0.0")}k");
            var row = new HBoxContainer();
            int id = c.Id;
            if (c.OfferLapses is { } until)
            {
                Action(row, "Accept their ceasefire", null, $"They ask for a ceasefire. The offer lapses on {until}.", () => new AnswerCeasefireCommand { Nation = nation, Conflict = id, Accept = true });
                Action(row, "Refuse", null, "Refuse: the fighting goes on.", () => new AnswerCeasefireCommand { Nation = nation, Conflict = id, Accept = false });
            }
            Action(row, "Escalate to war", c.EscalateProblem, $"Declare formal war ({c.EscalateCb}). Half the conflict's score carries into the war; allies are called.",
                () => new EscalateConflictCommand { Nation = nation, Conflict = id });
            Action(row, "Offer ceasefire", null, c.CeasefireAccepted ? "They would accept a ceasefire now." : "They would probably refuse: they are winning.",
                () => new OfferCeasefireCommand { Nation = nation, Conflict = id });
            _conflicts.AddChild(row);
        }
        if (p.Wars.Length == 0)
        {
            _wars.AddChild(new Label { Text = "We are at peace." });
            return;
        }
        foreach (var w in p.Wars)
        {
            var ww = w;
            var head = new Label
            {
                Text = $"{w.Name} — warscore {F(w.Warscore, "+0;-0;0")} (hover)   {(w.Side == 1 ? "attacking" : "defending")}, casus belli: {w.Cb}\n" +
                       $"With us: {(w.Allies.Length == 0 ? "nobody" : Names(w.Allies))}   Against us: {Names(w.Enemies)}\n" +
                       $"War exhaustion: ours {F(w.OurExhaustion, "0.0")}, theirs {F(w.TheirExhaustion, "0.0")}   Goal: {w.Goal}",
                MouseFilter = MouseFilterEnum.Stop,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(Width - 60, 0),
            };
            head.AddThemeColorOverride("font_color", w.Warscore >= 0 ? Good : Bad);
            Tooltips.Attach(head, () => new TooltipContent(null, ww.Breakdown));
            _wars.AddChild(head);
            int war = w.Id;
            if (!w.Leader)
            {
                var b = new HBoxContainer();
                _wars.AddChild(b);
                Action(b, "Leave the war", null, "Make a separate white peace; our allies fight on.", () => new LeaveWarCommand { Nation = nation, War = war });
                continue;
            }
            if (!_draft.TryGetValue(war, out var chosen)) _draft[war] = chosen = new();
            chosen.RemoveWhere(c => w.Terms.All(t => (t.Kind, t.Province) != c));
            double cost = w.Terms.Where(t => chosen.Contains((t.Kind, t.Province))).Sum(t => t.Cost);
            var grid = Grid(_wars, 4);
            foreach (var t in w.Terms)
            {
                var key = (t.Kind, t.Province);
                var cb = new CheckBox { Text = $"{t.Label} ({F(t.Cost, "0.##")})", ButtonPressed = chosen.Contains(key), FocusMode = FocusModeEnum.None };
                cb.Toggled += on =>
                {
                    if (on) chosen.Add(key); else chosen.Remove(key);
                    _p = null;
                    if (_snap is not null) Update(_snap);
                };
                grid.AddChild(cb);
            }
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            _wars.AddChild(row);
            bool likely = cost <= w.AcceptRoom + 1e-9 && w.Warscore > 0 && chosen.Count > 0;
            Cell(row, $"Cost {F(cost, "0.##")}   ·   Limit ≈ {F(Math.Max(0, w.AcceptRoom), "0.##")}", likely ? Good : chosen.Count == 0 ? null : Bad);
            var terms = chosen.Select(c => new PeaceTerm { Kind = c.Kind, Province = c.Province }).ToList();
            var territory = w.Terms.Where(t => t.Kind == "province").ToList();
            if (territory.Count > 0)
            {
                var select = new Button { Text = "All held land", TooltipText = "Replace demands with all eligible occupied provinces. Review the price before offering." };
                row.AddChild(select);
                select.Pressed += () =>
                {
                    chosen.Clear();
                    foreach (var t in territory) chosen.Add((t.Kind, t.Province));
                    _p = null;
                    if (_snap is not null) Update(_snap);
                };
            }
            Action(row, "Offer peace", chosen.Count == 0 ? "Choose terms first." : null, "Send these terms. They answer at once.",
                () => new OfferPeaceCommand { Nation = nation, War = war, Terms = terms });
            Action(row, "White peace", null, w.WhitePeaceAccepted ? "They would accept a white peace now." : "They would probably refuse a white peace.",
                () => new OfferPeaceCommand { Nation = nation, War = war, Terms = new List<PeaceTerm> { new() { Kind = "white" } } });
        }
    }

    private void UpdateTargets(PlayerMilitary p)
    {
        int nation = p.Nation;
        Header(_targets, "Nation", "Army power", "Their allies", "Opinion", "Casus belli", "Actions");
        var query = _opponent.Text.Trim();
        var matches = p.Targets.Where(t => t.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(t => t.Name.Equals(query, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(t => t.Cbs.Length > 1).ToArray();
        _count.Text = matches.Length > 10 ? $"Showing 10 of {matches.Length}. Type a country name to narrow the list." :
            matches.Length == 0 ? "No matches." : "";
        double mine = p.Armies.Sum(a => a.Power);
        foreach (var t in matches.Take(10))
        {
            Cell(_targets, t.Name);
            Cell(_targets, F(t.Power, "0.0"), t.Power > mine ? Bad : Good, $"Ours: {F(mine, "0.0")}");
            Cell(_targets, F(t.AlliesPower, "0.0"));
            Cell(_targets, F(t.Opinion, "+0;-0;0"));
            Cell(_targets, string.Join(", ", t.CbNames));
            var row = new HFlowContainer { CustomMinimumSize = new Vector2(315,0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            int target = t.Nation;
            for (int i = 0; i < t.Cbs.Length; i++)
            {
                string cb = t.Cbs[i];
                Action(row, "Declare: " + t.CbNames[i], t.Problem, $"Declare war on {t.Name} ({t.CbNames[i]}).",
                    () => new DeclareWarCommand { Nation = nation, Target = target, Cb = cb });
            }
            Action(row, "Border conflict", t.ConflictProblem, $"Start an undeclared border conflict with {t.Name}: clashes and strikes, no allies called, no land taken.",
                () => new StartConflictCommand { Nation = nation, Target = target });
            var kinds = _w?.Brakes?.PlayerKinds ?? ImmutableArray<SanctionKindRow>.Empty;
            foreach (var k in kinds)
            {
                string kind = k.Kind;
                bool has = _w!.Brakes!.Sanctions.Any(x => x.By == nation && x.Target == target && x.Kind == kind);
                Action(row, (has ? "Lift " : "") + k.Name, null,
                    has ? $"Lift our {k.Name.ToLowerInvariant()} on {t.Name}." : $"{k.Name} on {t.Name}: costs them about {F(k.Weight * 100, "0.#")}% of output (all sanctions together cap out), and costs us a little trade.",
                    has ? () => new LiftSanctionCommand { Nation = nation, Target = target, Kind = kind } : () => new ImposeSanctionCommand { Nation = nation, Target = target, Kind = kind });
            }
            _targets.AddChild(row);
            if (t.Problem != null) Cell(row, t.Problem, Dim);
        }
    }

    private void UpdateBrakes(MilitaryWorldSnapshot w)
    {
        if (w.Brakes is not { } b) { _brakesText.Text = ""; return; }
        int me = _snap?.PlayerNation ?? 0;
        double ours = me > 0 && me < b.Penalty.Length ? b.Penalty[me] : 0;
        _brakesText.Text = $"Reserve currency: {NationName(b.ReserveHolder)}. {Plural(b.Sanctions.Select(x => x.Target).Distinct().Count(), "nation")} under sanctions, " +
                           $"{Plural(b.Coalitions.Length, "coalition")}, {Plural(b.Annexations.Length, "unrecognized province")}, {Plural(b.Insurgent.Length, "province")} with insurgents." +
                           (me > 0 ? $" Sanctions cost us {F(ours * 100, "0.#")}% of output." : "");
        Header(_coalitions, "Coalition", "Against", "Members", "Formed", "");
        if (b.Coalitions.Length == 0) Cell(_coalitions, "None.");
        foreach (var c in b.Coalitions)
        {
            Cell(_coalitions, c.Name);
            Cell(_coalitions, NationName(c.Target), c.Target == me ? Bad : null);
            Cell(_coalitions, c.Members.Length.ToString(CultureInfo.InvariantCulture), null, Names(c.Members));
            Cell(_coalitions, c.Formed.ToString());
            var row = new HBoxContainer();
            int id = c.Id;
            if (me > 0 && c.PlayerMember) Action(row, "Leave", null, $"Leave the {c.Name}.", () => new LeaveCoalitionCommand { Nation = me, Coalition = id });
            else if (me > 0) Action(row, "Join", c.PlayerProblem, $"Join the {c.Name}: we will join any war {NationName(c.Target)} starts, and it will resent us.",
                () => new JoinCoalitionCommand { Nation = me, Coalition = id });
            _coalitions.AddChild(row);
        }
        Header(_sanctions, "By", "On", "Sanction", "Since", "Weight", "");
        if (b.Sanctions.Length == 0) Cell(_sanctions, "None.");
        foreach (var x in b.Sanctions.OrderBy(x => x.Target == me || x.By == me ? 0 : 1).ThenBy(x => x.Target).ThenBy(x => x.By).Take(60))
        {
            Cell(_sanctions, NationName(x.By), x.By == b.ReserveHolder ? Good : null, x.By == b.ReserveHolder ? "Holds the reserve currency: weighs double." : null);
            Cell(_sanctions, NationName(x.Target), x.Target == me ? Bad : null);
            Cell(_sanctions, x.KindName);
            Cell(_sanctions, x.Start.ToString());
            Cell(_sanctions, F(x.Weight * 100, "0.0") + "%", null, "Share of the target's output this sanction takes (all together are capped).");
            var row = new HBoxContainer();
            if (x.By == me)
            {
                int target = x.Target;
                string kind = x.Kind;
                Action(row, "Lift", null, "Lift this sanction.", () => new LiftSanctionCommand { Nation = me, Target = target, Kind = kind });
            }
            _sanctions.AddChild(row);
        }
        Header(_annexations, "Province", "Taken from", "Held by", "Recognition", "Insurgency");
        if (b.Annexations.Length == 0) Cell(_annexations, "None.");
        foreach (var a in b.Annexations.OrderByDescending(a => a.Insurgency).ThenBy(a => a.Province).Take(40))
        {
            Cell(_annexations, a.ProvinceName, null, $"Annexed {a.Since}");
            Cell(_annexations, NationName(a.From));
            Cell(_annexations, NationName(a.To), a.To == me ? Bad : null);
            Cell(_annexations, F(a.Recognition * 100, "0") + "%", null, "Rises each month, faster the more of the world economy is friendly to the holder; slower under sanctions.");
            Cell(_annexations, F(a.Insurgency * 100, "0") + "%", a.Insurgency >= 0.5 ? Bad : null, "Grows while the holder's legitimacy is low; troops in the province suppress it. Above half, insurgents drain manpower and output.");
        }
    }

    private void UpdateWorld(MilitaryWorldSnapshot w)
    {
        _worldText.Text = $"{Plural(w.Wars.Length, "war")} under way, {w.WarsLastDecade} begun in the last ten years; {Plural(w.Conflicts.IsDefault ? 0 : w.Conflicts.Length, "border conflict")} ({w.ConflictsLastDecade} in ten years). {Plural(w.Armies.Length, "army", "armies")} in the field" +
                          (w.Fleets.IsDefault ? "." : $", {Plural(w.Fleets.Length, "fleet")} at sea ({Plural(w.Fleets.Sum(f => f.Ships), "ship")}); {Plural(w.Blockaded.Length, "port")} blockaded." +
                           (w.ChokepointsHeld.Length > 0 ? $" Chokepoints closed to enemies: {string.Join(", ", w.ChokepointsHeld)}." : ""));
        Header(_worldWars, "War", "Attackers", "Defenders", "Since", "Warscore", "Battles");
        foreach (var x in w.Wars)
        {
            var xx = x;
            Cell(_worldWars, x.Name, null, $"Casus belli: {x.Cb}");
            Cell(_worldWars, Names(x.Attackers));
            Cell(_worldWars, Names(x.Defenders));
            Cell(_worldWars, x.Start.ToString());
            Cell(_worldWars, F(x.Warscore, "+0;-0;0"), null, null, () => new TooltipContent(null, xx.WarscoreBreakdown));
            Cell(_worldWars, x.Battles.ToString(CultureInfo.InvariantCulture));
        }
        UpdateBrakes(w);
        Header(_worldConflicts, "Conflict", "Instigator", "Target", "Since", "Score");
        var cs = w.Conflicts.IsDefault ? ImmutableArray<ConflictRow>.Empty : w.Conflicts;
        if (cs.Length == 0) Cell(_worldConflicts, "None.");
        foreach (var c in cs)
        {
            Cell(_worldConflicts, c.Name);
            Cell(_worldConflicts, NationName(c.A));
            Cell(_worldConflicts, NationName(c.B));
            Cell(_worldConflicts, c.Start.ToString());
            Cell(_worldConflicts, F(c.Score, "+0;-0;0"), null, "From the instigator's side.");
        }
        Header(_battles, "Where", "War", "Attacker", "Defender", "Morale", "Hours");
        foreach (var b in w.Battles)
        {
            Cell(_battles, b.ProvinceName);
            Cell(_battles, b.War);
            Cell(_battles, $"{NationName(b.Attacker)} ({b.AttackerUnits}, dice {b.AttackerDice})");
            Cell(_battles, $"{NationName(b.Defender)} ({b.DefenderUnits}, dice {b.DefenderDice})");
            Cell(_battles, $"{F(b.AttackerMorale * 100, "0")}% / {F(b.DefenderMorale * 100, "0")}%");
            Cell(_battles, b.Hours.ToString(CultureInfo.InvariantCulture));
        }
        Header(_log, "Date", "Where", "Winner", "Loser", "Units lost");
        foreach (var r in w.RecentBattles.Take(12))
        {
            Cell(_log, r.Date.ToString());
            Cell(_log, r.Province);
            Cell(_log, $"{NationName(r.Winner)} ({r.WinnerUnits})");
            Cell(_log, $"{NationName(r.Loser)} ({r.LoserUnits})");
            Cell(_log, $"{F(r.WinnerLosses, "0.0")} / {F(r.LoserLosses, "0.0")}");
        }
        Header(_history, "War", "Fought", "Outcome", "Terms", "What decided it");
        foreach (var h in w.History.Take(15))
        {
            Cell(_history, h.Name);
            Cell(_history, $"{h.Start.Year}–{h.End.Year}");
            Cell(_history, h.Outcome);
            Cell(_history, h.Terms.Length > 70 ? h.Terms[..70] + "…" : h.Terms, null, h.Terms);
            var hh = h;
            Cell(_history, h.Verdict.Length > 60 ? h.Verdict[..60] + "…" : h.Verdict, null, AfterAction(hh));
        }
    }

    public void ShowTab(int index) => _tabs.CurrentTab = Math.Clamp(index, 0, _tabs.GetTabCount() - 1);

    /// <summary>Veterancy rank from average experience (the map chip shows the same number of chevrons).</summary>
    public static string Veterancy(double xp) => xp >= 0.6 ? "elite" : xp >= 0.35 ? "veteran" : xp >= 0.15 ? "seasoned" : xp >= 0.05 ? "trained" : "green";
}
