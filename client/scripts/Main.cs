using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim;
using Meridian.Sim.Commands;
using Meridian.Sim.Corporations;
using Meridian.Sim.Content;
using Meridian.Sim.Economy;
using Meridian.Sim.Map;
using Meridian.Sim.Military;
using Meridian.Sim.Presentation;
using Meridian.Sim.Runtime;

namespace Meridian.Client;

/// <summary>
/// Client entry point. Starts the simulation on its own thread (<see cref="SimRunner"/>), then each frame
/// reads the latest immutable <see cref="WorldSnapshot"/> and updates the map and the UI shell.
/// The client holds no game logic: it only sends commands and changes the runner's pause and speed.
/// Command line (after "--"): --observer, --campaign-check, --seed N, --load SAVE, --nation N, --run, --speed 1-5, --advance DAYS,
/// --mapmode political|deterrence|terrain|climate|risk|elevation|regions|continents|economy|development|population|resources|technology|power|government|separatism|opinion|relations|blocs|supply|air, --select PROVINCE_ID, --center LON LAT,
/// --zoom Z, --ledger, --night, --overview NATION, --burn PROVINCE (repeatable; client-only war effects preview), --budget, --trade [TAB], --tech [TAB], --energy [TAB], --corporations [TAB], --politics [TAB], --diplomacy [TAB], --army [TAB], --select-army N, --select-fleet N (-1: our largest), --select-wing N (-1: our largest), --air-target PROVINCE_ID, --start-conflict NATION_ID, --aggressor (our nation annexes most of three neighbours), --war-torn PROVINCE [--closed-borders], --client-state NATION_ID, --hire UNITS, --resource GOOD_ID, --tooltip TOPBAR_KEY, --click-probe (mouse self-test: clicks provinces and units, drags the map and checks every visible button is reachable; prints PROBE lines and quits), --screenshot PATH, --quit-after-frames N.
/// </summary>
public partial class Main : Node2D
{
    private SimRunner _runner = null!;
    private MapData _mapData = null!;
    private Defines _defs = null!;
    private IReadOnlyList<Meridian.Sim.Content.RecommendedStart> _starts = null!;
    private MapView _map = null!;
    private Camera2D _camera = null!;
    private TopBar _topBar = null!;
    private Outliner _outliner = null!;
    private AiOverlay _ai = null!;
    private Ledger _ledger = null!;
    private BudgetPanel _budget = null!;
    private TradePanel _trade = null!;
    private TechPanel _tech = null!;
    private EnergyPanel _energy = null!;
    private CorporationPanel _corporations = null!;
    private PoliticsPanel _politics = null!;
    private DiplomacyPanel _diplomacy = null!;
    private MilitaryPanel _military = null!;
    private Label _legend = null!;
    private VBoxContainer _investBox = null!;
    private PanelContainer _provincePanel = null!;
    private Label _conditions = null!;
    private Label _provinceTitle = null!, _errorLabel = null!;
    private RichTextLabel _provinceBody = null!;
    private Button _relations = null!;
    private Button _playAs = null!;
    private NationalFlags _flags = null!;
    private FlagView _flag = null!;
    private readonly Dictionary<MapMode, Button> _modeButtons = new();
    private readonly Dictionary<string, int> _dismissedUntil = new();
    private WorldSnapshot? _snap;
    private int _selected;
    private bool _dragging, _leftDown;
    private const float DragThreshold = 6;
    private string? _screenshotPath, _pinTooltip;
    private int _quitAfterFrames = -1;
    private int _frames;
    private float _zoomStep, _minZoom, _maxZoom, _panSpeed;
    private int _dismissDays;

    /// <summary>
    /// The content folder: beside the executable in an exported build, otherwise the repository's
    /// content/ next to the Godot project.
    /// </summary>
    private static string ContentDirectory()
    {
        var beside = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? ".", "content");
        if (System.IO.File.Exists(System.IO.Path.Combine(beside, "defines.json"))) return beside;
        return ProjectSettings.GlobalizePath("res://").TrimEnd('/') + "/../content";
    }

    public override void _Ready()
    {
        bool showTitle = _loaded == null && (OS.GetCmdlineUserArgs().Length == 0 ||
            OS.GetCmdlineUserArgs().Contains("--capture-menu")
#if MERIDIAN_UI_TESTS
            || OS.GetCmdlineUserArgs().Contains("--capture-picker")
#endif
            );
        var args = _loaded == null ? OS.GetCmdlineUserArgs() : Array.Empty<string>();
        _benchSmoke = args.Contains("--benchmark-smoke");
        _benchmark = _benchRequested || _benchSmoke || args.Contains("--benchmark");
        _benchRequested = false;
        if (_benchmark)
        {
            showTitle = false;
            args = new[] { "--seed", "1", "--nation", "183", "--zoom", "2" };
        }
        _checkCampaign = args.Contains("--campaign-check");
        ReadPreferences();
        var contentDir = ContentDirectory();
        ContentDatabase content;
        MapGeometry geo;
        try
        {
            content = ContentLoader.Load(contentDir);
            geo = MapGeometry.Load(contentDir + "/map_geometry.bin.gz");
        }
        catch (Exception ex)
        {
            GD.PushError(ex.Message);
            var layer = new CanvasLayer();
            AddChild(layer);
            layer.AddChild(new Label { Text = ex.Message, Position = new Vector2(16, 16) });
            return;
        }
        _content = content;
        _defs = content.Defines;
        _starts = Meridian.Sim.Content.RecommendedStarts.For(content);

        ulong seed = (ulong)_defs.GetInt("client.default_seed");
        string mode = "political";
        int select = 0, nation = 0, speed = 1, advance = 0;
        bool run = false, ledger = false, budget = false, night = false, gallery = false, perf = false, menu = false;
        bool followBattle = false, liveNight = false;
        double? sunHours = null;
        var fxTests = new List<(bool, int)>();
        int intelFlash = 0, warTorn = 0;
        bool closedBorders = false;
        int clientState = 0, hire = 0;
        var spy = new List<int>();
        int overview = 0;
        var burn = new List<int>();
        int tradeTab = -1, techTab = -1, energyTab = -1, corpTab = -1, politicsTab = -1, diplomacyTab = -1, armyTab = -1, selectArmy = 0, selectFleet = 0, selectWing = 0, airTarget = 0, startConflict = 0;
        int inspect = 0;
        bool aggressor = false;
        string? resource = null;
        Vector2? center = null;
        float? zoom = null;
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => args[++i];
            int NextInt() => int.Parse(Next(), CultureInfo.InvariantCulture);
            switch (args[i])
            {
                case "--seed": seed = ulong.Parse(Next(), CultureInfo.InvariantCulture); break;
                case "--nation": nation = NextInt(); break;
                case "--run": run = true; break;
                case "--speed": speed = NextInt(); break;
                case "--advance": advance = NextInt(); break;
#if MERIDIAN_UI_TESTS
                case "--load": _loaded = Simulation.Load(Next(), content); break;
                case "--capture-relations": case "--capture-launch": case "--capture-picker": case "--capture-start": case "--capture-cabinet": case "--capture-briefing": break;
#endif
                case "--capture-sea": case "--capture-air": case "--capture-formation": case "--capture-menu": case "--capture-army": case "--capture-capital": break;
                case "--screenshot": _screenshotPath = Next(); break;
                case "--quit-after-frames": _quitAfterFrames = NextInt(); break;
                case "--mapmode": mode = Next(); break;
                case "--select": select = NextInt(); break;
                case "--center": center = geo.Project(double.Parse(Next(), CultureInfo.InvariantCulture), double.Parse(Next(), CultureInfo.InvariantCulture)); break;
                case "--zoom": zoom = float.Parse(Next(), CultureInfo.InvariantCulture); break;
                case "--ledger": ledger = true; break;
                case "--night": night = true; break;
                case "--live-night": liveNight = true; break;
                case "--sun": sunHours = double.Parse(Next(), CultureInfo.InvariantCulture); break;
                case "--unit-gallery": gallery = true; break;
                case "--gallery-page": Ui.UnitGallery.Page = Next(); break;
                case "--gallery-sky": Ui.UnitGallery.Sky = System.Enum.Parse<Ui.UnitModels.Sky>(Next(), true); break;
                case "--perf": perf = true; break;
#if MERIDIAN_UI_TESTS
                case "--click-probe": _clickProbe = true; break;
#endif
                case "--menu": menu = true; break;
                case "--follow-battle": followBattle = true; break;
                case "--nuke-test": fxTests.Add((true, NextInt())); break;
                case "--strike": fxTests.Add((false, NextInt())); break;
                case "--intel-flash": intelFlash = NextInt(); break;
                case "--war-torn": warTorn = NextInt(); break;
                case "--closed-borders": closedBorders = true; break;
                case "--client-state": clientState = NextInt(); break;
                case "--hire": hire = NextInt(); break;
                case "--tutorial": _tutorialForced = true; break;
                case "--tutorial-step": _tutorialForced = true; _tutorialStep = NextInt() - 1; break;
                case "--spy": spy.AddRange(Next().Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture))); break;
                case "--burn": burn.Add(NextInt()); break;
                case "--overview": overview = NextInt(); break;
                case "--budget": budget = true; break;
                case "--world": _startPage = Next(); break;
                case "--trade":
                    tradeTab = 0;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var tab)) { tradeTab = tab; i++; }
                    break;
                case "--tech":
                    techTab = 0;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var ttab)) { techTab = ttab; i++; }
                    break;
                case "--energy":
                    energyTab = 0;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var etab)) { energyTab = etab; i++; }
                    break;
                case "--corporations":
                    corpTab = 0;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var ctab)) { corpTab = ctab; i++; }
                    break;
                case "--politics":
                    politicsTab = 0;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var ptab)) { politicsTab = ptab; i++; }
                    break;
                case "--diplomacy":
                    diplomacyTab = 0;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var dtab)) { diplomacyTab = dtab; i++; }
                    break;
                case "--army":
                    armyTab = 0;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var atab)) { armyTab = atab; i++; }
                    break;
                case "--select-army": selectArmy = NextInt(); break;
                case "--select-fleet": selectFleet = NextInt(); break;
                case "--select-wing": selectWing = NextInt(); break;
                case "--air-target": airTarget = NextInt(); break;
                case "--start-conflict": startConflict = NextInt(); break;
                case "--aggressor": aggressor = true; break;
                case "--resource": resource = Next(); break;
                case "--ai": inspect = int.Parse(Next()); break;
                case "--tooltip": _pinTooltip = Next(); break;
            }
        }

        _zoomStep = (float)_defs.GetDouble("client.map.zoom_step");
        _minZoom = (float)_defs.GetDouble("client.map.min_zoom");
        _maxZoom = (float)_defs.GetDouble("client.map.max_zoom");
        _panSpeed = (float)_defs.GetDouble("client.map.pan_speed_px");
        _dismissDays = _defs.GetInt("ui.alert_dismiss_days");

        if (_checkCampaign) { nation = 0; run = true; speed = 5; advance = 0; }
        if (args.Contains("--observer")) { _follow = nation; nation = 0; }
        var sim = _loaded ?? Simulation.NewGame(content, seed);
        _loaded = null;
#if MERIDIAN_UI_TESTS
        if (_savedSeat!=0 && OS.GetEnvironment("MERIDIAN_SESSION")=="persistence") _clickProbe=true;
        if (_clickProbe && OS.GetEnvironment("MERIDIAN_SESSION")=="war") ArrangeBattle(sim);
        if (_clickProbe && OS.GetEnvironment("MERIDIAN_SESSION")=="crisis") ArrangeCrisis(sim);
        if (_clickProbe && OS.GetEnvironment("MERIDIAN_SESSION")=="armistice")
        {
            sim.State.PlayerNation=183;
            MilitaryActions.DeclareWar(sim,183,80,"none");
            sim.State.Nation(80).Military.WarExhaustion=MilitaryParams.For(sim.Content).WhitePeaceExhaustion;
        }
        if (_clickProbe && OS.GetEnvironment("MERIDIAN_SESSION")=="iran")
        {
            sim.State.PlayerNation=80;
            MilitaryActions.DeclareWar(sim,183,80,"none");
        }
#endif
        _mapData = sim.Map;
#if MERIDIAN_UI_TESTS
        if(_clickProbe && OS.GetEnvironment("MERIDIAN_ISO") is { Length: >0 } iso)
            nation=Enumerable.Range(1,_mapData.Countries.Count).Single(i=>_mapData.Country(i).RealRef==iso);
#endif
        _flags = new NationalFlags(_mapData);
        _runner = new SimRunner(sim, speed);
        if (nation > 0) _runner.Enqueue(new SetPlayerNationCommand { Nation = nation });
        if (nation > 0 && startConflict > 0) _runner.Enqueue(new StartConflictCommand { Nation = nation, Target = startConflict });
        if (aggressor) _runner.Enqueue(new Meridian.Sim.Military.AggressorScenarioCommand { Nation = nation });
        if (warTorn > 0) _runner.Enqueue(new Meridian.Sim.Military.WarTornScenarioCommand { Province = warTorn, ClosedBorders = closedBorders });
        if (clientState > 0) _runner.Enqueue(new Meridian.Sim.Corporations.CorporateClientScenarioCommand { Nation = clientState });
        // --hire N: the player hires N units from the richest security corporation that will take the job
        if (hire > 0 && nation > 0)
        {
            foreach (var firm in sim.State.Corporations.Corporations.OrderByDescending(c => c.Wealth).ThenBy(c => c.Id))
            {
                bool grant = Contractors.HireProblem(sim, nation, firm.Id, hire) is not null;
                if (grant && Contractors.HireProblem(sim, nation, firm.Id, hire, byConcession: true) is not null) continue;
                _runner.Enqueue(new HireContractorsCommand { Nation = nation, Corp = firm.Id, Units = hire, ByConcession = grant });
                break;
            }
        }
        if (advance > 0) _runner.AdvanceAsync(advance).Wait();
        // --spy A,B,..: build a network in each target in turn (the last one left half built), for previews of the intelligence map
        for (int i = 0; i < spy.Count && nation > 0; i++)
        {
            _runner.Enqueue(new Meridian.Sim.Intelligence.IntelligenceCommand { Nation = nation, Target = spy[i], Action = Meridian.Sim.Intelligence.Mission.Network });
            _runner.AdvanceAsync(i == spy.Count - 1 ? 95 : 190).Wait();
        }
        if (nation > 0) WaitForSnapshot(s => s.PlayerNation == nation);
        _snap = _runner.Snapshot;

        _map = new MapView();
        // Repeat only the canvas drawing. One MapView owns the units, overlays and hit tests.
        _longitude = new Parallax2D { IgnoreCameraScroll = true, RepeatSize = new Vector2(geo.Width,0), RepeatTimes = 2 };
        AddChild(_longitude);
        _longitude.AddChild(_map);
        _map.Setup(_mapData, _snap, geo, _defs);
        if (Enum.TryParse<MapMode>(mode, ignoreCase: true, out var m)) _map.SetMode(m);

        _camera = new Camera2D { Position = center ?? new Vector2(geo.Width / 2, geo.Height / 2) };
        AddChild(_camera);
        _camera.MakeCurrent();
        var fit = GetViewportRect().Size.X / geo.Width;
        SetZoom(zoom ?? Mathf.Max(fit, _minZoom));

        _hash = content.ContentHash;
        BuildUi(showTitle);
        UpdateLegend();
        if (args.Contains("--capture-capital") && nation > 0)
        {
            select = _snap.Nation(nation).Capital;
            _camera.Position = _map.ProvinceCentre(select);
        }
        if (select > 0) SelectProvince(select);
        if (_link == null && inspect > 0) { _ai.Show(); _ai.Update(_snap, inspect); }
        if (ledger) ToggleLedger();
        if (sunHours is double sh) _map.SetSunHours(sh);
        if (night) _map.SetNight(true);
        if (liveNight) _map.SetNightMode(NightMode.Live);
        if ((night || liveNight) && select > 0) RefreshProvincePanel();
        if (perf) _perf.Visible = true;
        _followBattle = followBattle;
        foreach (var (nuclear, prov) in fxTests) _map.PlayEffect(nuclear, prov);
        if (intelFlash > 0) _map.PreviewIntelFlash(intelFlash);
        if (menu) CallDeferred(nameof(OpenMenu));
        if (gallery)
        {
            var layer = new CanvasLayer { Layer = 50 };
            layer.AddChild(new Ui.UnitGallery());
            AddChild(layer);
        }
        if (burn.Count > 0) { _map.BurnPreview.AddRange(burn); _map.Refresh(); }
        if (overview > 0) ShowNation(overview);
        if (budget) ToggleBudget();
        if (resource is not null && _snap.Market?.Goods.FirstOrDefault(g => g.Id == resource) is { } rg) _map.SetResourceGood(rg.Index);
        if (tradeTab >= 0) { ToggleTrade(); _trade.ShowTab(tradeTab); }
        if (techTab >= 0) { ToggleTech(); _tech.ShowTab(techTab); }
        if (energyTab >= 0) { ToggleEnergy(); _energy.ShowTab(energyTab); }
        if (corpTab >= 0) { ToggleCorporations(); _corporations.ShowTab(corpTab); }
        if (politicsTab >= 0) { TogglePolitics(); _politics.ShowTab(politicsTab); }
        if (diplomacyTab >= 0) { ToggleDiplomacy(); _diplomacy.ShowTab(diplomacyTab); }
#if MERIDIAN_UI_TESTS
        if (args.Contains("--capture-cabinet")) _pickerProbe = frame => { if (frame == 6) WorldPage("Cabinet"); };
        if (args.Contains("--capture-briefing")) _pickerProbe = frame => { if (frame == 12) OpenDesk("Briefing"); };
        if (args.Contains("--capture-relations") && select > 0) OpenRelations(_snap.ProvinceOwner[select - 1]);
#endif
        if (armyTab >= 0) { ToggleMilitary(); _military.ShowTab(armyTab); }
        if (selectWing != 0)
        {
            var wings = _snap.PlayerMilitary?.Air?.Wings;
            int wid = selectWing < 0 ? (wings?.OrderByDescending(w => w.Size).ThenBy(w => w.Id).FirstOrDefault()?.Id ?? 0) : selectWing;
            if (wid != 0) { if (!_military.Visible) ToggleMilitary(); _military.SelectWing(wid); SelectWing(wid); }
            if (airTarget > 0) _military.SetAirTarget(airTarget);
        }
        if (selectFleet != 0) SelectFleet(selectFleet < 0 ? (_snap.PlayerMilitary?.Navy?.Fleets.OrderByDescending(f => f.Ships).FirstOrDefault()?.Id ?? 0) : selectFleet);
        if ((args.Contains("--capture-formation") || args.Contains("--capture-army")) &&
            _snap.PlayerMilitary?.Armies.OrderByDescending(a => a.Units).FirstOrDefault() is { } formation)
            _camera.Position = _map.ProvinceCentre(formation.Location);
        if (args.Contains("--capture-sea") && _map.Contacts is { } seaView && !seaView.Fleets.IsDefault &&
            seaView.Fleets.Where(f => f.Owner == nation && f.Zone > 0).OrderByDescending(f => f.Ships).FirstOrDefault() is { } navy)
            _camera.Position = _map.ZoneCentre(navy.Zone);
        if (args.Contains("--capture-air") && _map.Contacts is { } airView && !airView.AirWings.IsDefault &&
            airView.AirWings.Where(w => w.Owner == nation && w.Location > 0).OrderByDescending(w => w.Size).FirstOrDefault() is { } wing)
            _camera.Position = _map.ProvinceCentre(wing.Location);
        if (selectArmy != 0) SelectArmy(selectArmy < 0 ? (_snap.PlayerMilitary?.Armies.OrderByDescending(a => a.Units).FirstOrDefault()?.Id ?? 0) : selectArmy, inspect: args.Contains("--capture-army"));
        if (armyTab >= 0) _military.ShowTab(armyTab);
        _runner.Paused = _link != null || !run;
        ApplySnapshot(_runner.Snapshot, force: true);
        if (_benchmark) BeginBenchmark();
    }

    private void WaitForSnapshot(Func<WorldSnapshot, bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!condition(_runner.Snapshot) && DateTime.UtcNow < until) System.Threading.Thread.Sleep(2);
    }

    private bool _closing;
    private void CloseClient()
    {
        if (_closing) return;
        _closing = true;
        var tree = GetTree();
        if (_sound == null) { tree.Quit(); return; }
        _sound.Silence();
        // Let the audio thread retire the Ogg playbacks before ObjectDB shutdown.
        tree.CreateTimer(0.15, true, false, true).Timeout += () => tree.Quit();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) CloseClient();
    }

    public override void _ExitTree()
    {
        // The scene tree outlives a campaign on load, restart and return to the title.
        if (_sound != null)
        {
            GetTree().NodeAdded -= OnCampaignNodeAdded;
            GetTree().AutoAcceptQuit = true;
        }
        _link?.Dispose();
        _runner?.Dispose();
        _flags?.Dispose();
    }

    // ------------------------------------------------------------------ UI

    private static string ShortName(MapMode m) => m switch
    {
        MapMode.Continents => "Cont.", MapMode.Development => "Dev.", MapMode.Population => "Pop.", MapMode.Resources => "Res.",
        MapMode.Technology => "Tech", MapMode.Government => "Gov.", MapMode.Separatism => "Separ.", MapMode.Elevation => "Elev.", MapMode.Relations => "Rel.", MapMode.Opinion => "Opin.", MapMode.Corporate => "Corp.",
        MapMode.Deterrence => "Deter.", MapMode.Intelligence => "Intel",
        _ => m.ToString(),
    };

    private void SetMapMode(MapMode mode)
    {
        // pressing O again while in resources mode steps through the goods
        if (mode == MapMode.Resources && _map.Mode == MapMode.Resources) _map.CycleResourceGood();
        else if (mode == MapMode.Blocs && _map.Mode == MapMode.Blocs) _map.CycleBlocKind();
        else _map.SetMode(mode);
        if (_modeButtons.TryGetValue(mode, out var b))
        {
            b.ButtonPressed = true;
            if (b.GetParent().GetParent() is ScrollContainer strip) strip.EnsureControlVisible(b);
        }
        UpdateLegend();
    }

    private void UpdateLegend()
    {
        _legend.Visible = _map.Mode is MapMode.Resources or MapMode.Blocs or MapMode.Risk or MapMode.Deterrence or MapMode.Intelligence;
        _legend.Text = _map.Mode == MapMode.Risk
            ? "Pink  hurricane    Purple  storm    Blue  flood    Brown  drought    Teal  walls    Red  coast    Orange / yellow  heat"
            : _map.Mode == MapMode.Intelligence
            ? "Teal  network building    Green  network ready    Orange  our claim    Red  caught our agents    Violet  command disrupted    Fist  movement"
            : _map.Mode == MapMode.Deterrence
            ? "Grey-blue ring  program    Gold disc  tier I    Orange diamond  tier II    Red trefoil  tier III    Violet triangle  gap"
            : _map.Mode == MapMode.Blocs ? BlocLegend() : _map.ResourceLegend;
        _legend.ResetSize();
        _legend.Position = new Vector2(12, GetViewportRect().Size.Y - 92 - _legend.GetCombinedMinimumSize().Y);
    }

    private static readonly (MapMode Mode, string Key)[] ModeKeys =
    {
        (MapMode.Political, "Q"), (MapMode.Terrain, "E"), (MapMode.Climate, "R"), (MapMode.Risk, "R twice"), (MapMode.Elevation, "T"), (MapMode.Regions, "C"),
        (MapMode.Continents, "C twice"), (MapMode.Economy, "Y"), (MapMode.Development, "U"), (MapMode.Population, "P"), (MapMode.Resources, "O"), (MapMode.Technology, "J"), (MapMode.Power, "V"), (MapMode.Government, "M"), (MapMode.Separatism, "B"),
        (MapMode.Opinion, "Z"), (MapMode.Relations, "Z twice"), (MapMode.Blocs, "Z three times"), (MapMode.Supply, "."), (MapMode.Air, ","), (MapMode.Corporate, "/"), (MapMode.Deterrence, "'"), (MapMode.Intelligence, "\\"),
    };

    /// <summary>
    /// Puts a panel just opened above the other panels, so what the player sees on top is what their clicks reach. It stays
    /// below the overlays added after the panels (menu, tutorial, briefings).
    /// </summary>
    private void Raise(Control panel)
    {
        Control[] panels = { _ledger, _budget, _trade, _tech, _energy, _corporations, _politics, _diplomacy, _military, _ai };
        var parent = panel.GetParent();
        int top = panels.Where(p => p.GetParent() == parent).Max(p => p.GetIndex());
        parent.MoveChild(panel, top);
    }

    private void ToggleBudget()
    {
        _budget.Visible = !_budget.Visible;
        if (_budget.Visible) Raise(_budget);
        if (_budget.Visible && _snap is not null) _budget.Update(_snap);
    }

    private void ToggleTrade()
    {
        _trade.Visible = !_trade.Visible;
        if (_trade.Visible) Raise(_trade);
        if (_trade.Visible && _snap is not null) _trade.Update(_snap);
        _map.ShowRoutes(_trade.Visible ? _snap?.PlayerTrade : null);
    }

    private void ToggleTech()
    {
        _tech.Visible = !_tech.Visible;
        if (_tech.Visible) Raise(_tech);
        if (_tech.Visible && _snap is not null) _tech.Update(_snap);
    }

    private void ToggleEnergy()
    {
        _energy.Visible = !_energy.Visible;
        if (_energy.Visible) Raise(_energy);
        if (_energy.Visible && _snap is not null) _energy.Update(_snap);
    }

    private void ToggleCorporations()
    {
        _corporations.Visible = !_corporations.Visible;
        if (_corporations.Visible) Raise(_corporations);
        if (_corporations.Visible && _snap is not null) _corporations.Update(_snap);
    }

    private void TogglePolitics()
    {
        _politics.Visible = !_politics.Visible;
        if (_politics.Visible) Raise(_politics);
        if (_politics.Visible && _snap is not null) _politics.Update(_snap);
    }

    private void ToggleMilitary()
    {
        _military.Visible = !_military.Visible;
        if (_military.Visible) Raise(_military);
        if (_military.Visible && _snap is not null) _military.Update(_snap);
    }

    private int _army;

    /// <summary>Selects one of our armies: its route is drawn, the army panel shows it and right-click moves it.</summary>
    private void SelectArmy(int id, bool fromPanel = false, bool inspect = false)
    {
        _inspectArmy = inspect && id != 0;
        if (_inspectArmy) _sound.Play(Sfx.Army);
        if (_inspectArmy)
        {
            SelectProvince(0);
            if (_military.Visible) ToggleMilitary();
        }
        _army = id;
        _map.SelectedArmy = id;
        if (id != 0 && _fleet != 0) { _fleet = 0; _map.SelectedFleet = 0; }
        if (id != 0 && _wing != 0) { _wing = 0; _map.SelectedWing = 0; }
        UpdateArmyPath();
        if (_inspectArmy) InspectFormation(_snap!);
        else if (!fromPanel && id != 0)
        {
            if (!_military.Visible) ToggleMilitary();
            _military.SelectArmy(id);
        }
    }

    private int _fleet;
    private int _wing;

    /// <summary>Selects one of our air wings (from the Air tab): right-click on the map then aims it at that province's air region.</summary>
    private void SelectWing(int id)
    {
        _wing = id;
        _map.SelectedWing = id;
        if (id != 0)
        {
            if (_army != 0) SelectArmy(0);
            if (_fleet != 0) SelectFleet(0);
        }
    }

    /// <summary>Selects one of our fleets: its route is drawn, the Navy tab shows it and right-click on a sea zone sails it.</summary>
    private void SelectFleet(int id, bool fromPanel = false)
    {
        if (id > 0 && _fleet != id) _sound.Play(Sfx.Convoy);
        _fleet = id;
        _map.SelectedFleet = id;
        if (id != 0 && _army != 0) SelectArmy(0);
        if (id != 0 && _wing != 0) { _wing = 0; _map.SelectedWing = 0; }
        UpdateArmyPath();
        if (!fromPanel && id != 0)
        {
            if (!_military.Visible) ToggleMilitary();
            _military.SelectFleet(id);
        }
    }

    private void UpdateArmyPath()
    {
        var frow = _fleet == 0 ? null : _snap?.PlayerMilitary?.Navy?.Fleets.FirstOrDefault(f => f.Id == _fleet);
        var fpath = frow?.Path.ToArray() ?? Array.Empty<int>();
        if (!fpath.AsSpan().SequenceEqual(_map.SelectedFleetPath)) _map.SelectedFleetPath = fpath;
        var row = _army == 0 ? null : _snap?.PlayerMilitary?.Armies.FirstOrDefault(a => a.Id == _army);
        var path = row?.Path.ToArray() ?? Array.Empty<int>();
        if (!path.AsSpan().SequenceEqual(_map.SelectedPath)) _map.SelectedPath = path;
    }

    private void OpenRelations(int id)
    {
        if (_snap?.PlayerDiplomacy is not { } player || !player.Nations.Any(n => n.Id == id)) return;
        _diplomacy.Focus(id);
        _diplomacy.Show();
        Raise(_diplomacy);
        _diplomacy.Update(_snap);
    }

    private void ReviewOrder(ICommand order)
    {
        if (order is not DeclareWarCommand war) { Issue(order); return; }
        if (_snap == null || _snap.PlayerNation != war.Nation) return;
        var cause = MilitaryCatalog.For(_content).Cb(war.Cb);
        if (cause == null) return;
        string name = _snap.Nation(war.Target).Name;
        var dialog = new ConfirmationDialog
        {
            Title = $"Declare war on {name}?",
            OkButtonText = "Declare war", MinSize = new(490,240), DialogAutowrap = true,
            DialogText = $"{cause.Name} · {name}\n\nLegitimacy {cause.Legitimacy:+0;-0;0}    World opinion {cause.WorldOpinion:+0;-0;0}\n\n" +
                "Their allies and guarantors may join. You could enter an existing war. Declaring war does not move your troops."
        };
        AddChild(dialog);
        dialog.Confirmed += () => { if (_snap?.PlayerNation == war.Nation) Issue(war); };
        dialog.VisibilityChanged += () => { if (!dialog.Visible) dialog.QueueFree(); };
        dialog.PopupCentered();
        dialog.GetCancelButton().GrabFocus();
    }

    private void ToggleDiplomacy()
    {
        _diplomacy.Visible = !_diplomacy.Visible;
        if (_diplomacy.Visible) Raise(_diplomacy);
        if (_diplomacy.Visible && _snap is not null) _diplomacy.Update(_snap);
    }

    /// <summary>Z steps through the diplomatic map modes: opinion, relations, blocs (alliances, economic, regional), then back.</summary>
    private void CycleDiplomaticMode()
    {
        switch (_map.Mode)
        {
            case MapMode.Opinion: SetMapMode(MapMode.Relations); break;
            case MapMode.Relations: SetMapMode(MapMode.Blocs); break;
            case MapMode.Blocs when _map.BlocKind < 2: SetMapMode(MapMode.Blocs); break;
            case MapMode.Blocs: _map.CycleBlocKind(); SetMapMode(MapMode.Opinion); break;
            default: SetMapMode(MapMode.Opinion); break;
        }
    }

    private string BlocLegend()
    {
        if (_snap?.DiplomacyWorld is not { } w) return "";
        string kind = _map.BlocKind switch { 0 => "alliance", 1 => "economic", _ => "regional" };
        return _map.BlocKindName + " (press again for the next kind):\n" +
               string.Join("\n", w.Blocs.Where(b => b.Kind == kind).OrderByDescending(b => b.Members.Length).Take(8).Select(b => $"  {b.Name} ({b.Members.Length})"));
    }

    private void ToggleLedger()
    {
        _ledger.Visible = !_ledger.Visible;
        if (_ledger.Visible) Raise(_ledger);
        if (_ledger.Visible) _ledger.Rebuild();
    }

    private void ApplySnapshot(WorldSnapshot snap, bool force = false)
    {
        if (!force && ReferenceEquals(snap, _snap)) return;
        if (force) _moveKey=default;
        _snap = snap;
        _map.Update(snap);
        ApplyLivery(snap);
        InspectFormation(snap);
        HearSnapshot(snap);
        UpdateDesk(snap);
        _topBar.Update(snap, _flags, HideNotice);
        _outliner.Update(snap);
        if (_proposal.Visible && !OfferAvailable(snap)) _proposal.Hide();
        if (_overview.Visible) RefreshNation(snap);
        if (_found.Visible) UpdateFormation(snap);
        if (_ai.Visible) _ai.Update(snap);
        _ledger.Update(snap);
        if (_budget.Visible) _budget.Update(snap);
        if (_tech.Visible) _tech.Update(snap);
        if (_energy.Visible) _energy.Update(snap);
        if (_corporations.Visible) _corporations.Update(snap);
        if (_politics.Visible) _politics.Update(snap);
        if (_diplomacy.Visible) _diplomacy.Update(snap);
        if (_military.Visible) _military.Update(snap);
        if (_army != 0 || _fleet != 0) UpdateArmyPath();
        if (_trade.Visible)
        {
            _trade.Update(snap);
            _map.ShowRoutes(snap.PlayerTrade);
        }
        if (_map.Mode is MapMode.Resources or MapMode.Blocs) UpdateLegend();
        if (_selected != 0) RefreshProvincePanel();
        if (_runner.Error is { } err)
        {
            _errorLabel.Text = "Simulation stopped: " + err.Message;
            _errorLabel.Visible = true;
        }
        if (_pinTooltip is not null && snap.TopBar.FirstOrDefault(t => t.Key == _pinTooltip) is { } item)
            Tooltips.Pin(new TooltipContent(null, item.Breakdown), new Vector2(240, 48));
    }

    private void FocusProvince(int id)
    {
        if (id <= 0) return;
        var p = _mapData.Province(id);
        _camera.Position = _map.Geometry.Project(p.Lon, p.Lat);
        SetZoom(Mathf.Max(3f, _camera.Zoom.X));
        SelectProvince(id);
    }

    private void SelectProvince(int id)
    {
        if (id > 0 && id != _selected) _sound.Play(Sfx.Province);
        if (id > 0 && _inspectArmy) SelectArmy(0);
        _selected = id;
        _map.Selected = id;
        _provinceOpen = id != 0;
        _provincePanel.Visible = _provinceOpen;
        if (id == 0) return;
        _panelKey = default;
        RefreshProvincePanel();
        LayoutPanels();
    }

    private bool _provinceOpen;

    /// <summary>
    /// Keeps every open panel clear of the outliner (right) and the province panel (left), so no button is ever left
    /// half-covered: a panel sits against the outliner when it fits beside it; a wider one is centred and the side
    /// panel it would cover steps aside until it closes.
    /// </summary>
    private void LayoutPanels()
    {
        var v = GetViewportRect().Size;
        _outliner.Position = new Vector2(v.X - _outliner.Size.X - 12, _outliner.Position.Y);
        var outliner = new Rect2(_outliner.Position, _outliner.Size).Grow(6);
        float right = outliner.Position.X;
        bool outlinerClear = true, provinceClear = true;
        foreach (var p in new Control[] { _ledger, _budget, _trade, _tech, _energy, _corporations, _politics, _diplomacy, _military })
        {
            if (!p.Visible) continue;
            // A tab that has closed may have left the panel wider than it needs to be.
            p.Size = new Vector2(p.GetCombinedMinimumSize().X, p == _budget ? _lowerStrip.Position.Y - p.Position.Y - 6 : p.Size.Y);
            float w = p.Size.X;
            bool centred = p == _ledger || p == _tech;
            float x = w <= right - 12
                ? centred ? Mathf.Max(12, (right - w) / 2) : right - w
                : Mathf.Max(0, (v.X - w) / 2);
            p.Position = new Vector2(Mathf.Round(x), p.Position.Y);
            var rect = new Rect2(p.Position, p.Size);
            if (rect.Intersects(outliner)) outlinerClear = false;
            var side = _inspectArmy ? _unitCard : _provincePanel;
            if (rect.Intersects(new Rect2(side.Position, side.Size).Grow(6))) provinceClear = false;
        }
        _outliner.Visible = outlinerClear;
        _provincePanel.Visible = _provinceOpen && provinceClear;
        _unitCard.Visible = _inspectArmy && provinceClear;
    }

    private (int, long, long, int) _panelKey;

    private Vector2 MapMouse()
    {
        var point = GetGlobalMousePosition();
        point.X = Mathf.PosMod(point.X, _map.Geometry.Width);
        return point;
    }

    private float _zoomGoal, _zoomVelocity;
    private readonly float _zoomRate = ProjectSettings.GetSetting("meridian/camera/zoom_rate", 34f).AsSingle();
    private readonly float _panRate = ProjectSettings.GetSetting("meridian/camera/pan_rate", 38f).AsSingle();
    private Vector2 _zoomOffset, _panVelocity;

    // Explicit navigation (locate, country selection, loading) cancels any wheel momentum.
    private void SetZoom(float z)
    {
        _zoomGoal = Mathf.Clamp(z, _minZoom, _maxZoom);
        _zoomVelocity = 0;
        _panVelocity = Vector2.Zero;
        ApplyZoom(_zoomGoal, false);
    }

    private void ApplyZoom(float value, bool moving)
    {
        _camera.Zoom = new Vector2(value, value);
        _map.OnZoomChanged(moving);
    }

    private void WheelZoom(InputEventMouseButton wheel, Vector2 offset)
    {
        // Accumulate high-resolution wheel and trackpad input without rebuilding
        // the map for each event. Offset is in logical viewport pixels.
        float turns = wheel.Factor > 0 ? wheel.Factor : 1f;
        if (wheel.ButtonIndex == MouseButton.WheelDown) turns = -turns;
        float next = Mathf.Clamp(_zoomGoal * Mathf.Pow(_zoomStep, turns), _minZoom, _maxZoom);
        if (next == _zoomGoal) return;
        _zoomOffset = offset;
        _zoomGoal = next;
    }

    private void StepWheel(double delta)
    {
        float from = _camera.Zoom.X;
        if (from == _zoomGoal && _zoomVelocity == 0) return;
        // Analytic critically damped spring in log space. A notch takes the
        // same time at every scale. Bound a long stall and settle exactly.
        float dt = Mathf.Min((float)delta, .05f);
        float rate = _zoomRate;
        float error = Mathf.Log(from / _zoomGoal);
        if (error * _zoomVelocity > 0) _zoomVelocity = 0;
        float drift = _zoomVelocity + rate * error;
        float decay = Mathf.Exp(-rate * dt);
        float remaining = (error + drift * dt) * decay;
        _zoomVelocity = (_zoomVelocity - rate * drift * dt) * decay;
        bool moving = remaining * error > 0 && Mathf.Abs(remaining) > .00008f;
        if (!moving) _zoomVelocity = 0;
        float next = moving ? _zoomGoal * Mathf.Exp(remaining) : _zoomGoal;
        // Use the reciprocal scale difference, independent of Camera2D's
        // transform notification order. Preserve any simultaneous drag.
        _camera.Position += _zoomOffset * (1 / from - 1 / next);
        ApplyZoom(next, moving);
        if (_titleOpen)
            _camera.Position = _camera.Position.Clamp(Vector2.Zero,new Vector2(_map.Geometry.Width,_map.Geometry.Height));
    }

    // --follow-battle (testing and spectating): the camera jumps to a battle as soon as one starts.
    private bool _followBattle;
    private int _followedBattle;

    private void FollowBattle()
    {
        if (!_followBattle || _map.Contacts is not { } mw || mw.Battles.IsDefaultOrEmpty) return;
        if (mw.Battles.Any(b => b.Province == _followedBattle)) return;
        _followedBattle = mw.Battles[0].Province;
        _camera.Position = _map.ProvinceCentre(_followedBattle);
        _map.OnZoomChanged();
    }

    private (int Nation, int Army, int Fleet, int Target, int Day) _moveKey;
    private System.Threading.Tasks.Task<MovementPreview>? _moveCheck;
    private int _previewRevision = -1;
    private string? _orderTip;
    private void PreviewOrder(int province)
    {
        _orderTip = null;
        if (_dragging || _veil.Visible) return;
        var cursor = Input.CursorShape.Arrow;
        if (_mouseOverMap && _snap is { PlayerNation: > 0 } s)
        {
            Vector2 pt = MapMouse();
            if ((_army != 0 || _fleet != 0) && (_link == null || _link.World != null && !_link.Failed))
            {
                int target = _army != 0 ? province : _map.SeaZoneAt(pt);
                var key = (s.PlayerNation, _army, _fleet, target, s.Date.DayNumber);
                if (target <= 0) cursor = Input.CursorShape.Forbidden;
                else
                {
                    int revision = _link?.Status?.Revision ?? -1;
                    if (key != _moveKey || revision != _previewRevision || _moveCheck?.IsCanceled == true)
                    {
                        _moveKey = key;
                        _previewRevision = revision;
                        ICommand command = _army != 0
                            ? new MoveArmyCommand { Nation = s.PlayerNation, Army = _army, Province = target }
                            : new MoveFleetCommand { Nation = s.PlayerNation, Fleet = _fleet, Zone = target };
                        _moveCheck = _link != null ? _link.Preview(command)
                            : _runner.QueryAsync(sim => MovementPreview.Read(sim, s.PlayerNation, command));
                    }
                    if (_moveCheck is { IsCompletedSuccessfully: true } check)
                    {
                        cursor = check.Result.Blocked == null ? Input.CursorShape.Cross : Input.CursorShape.Forbidden;
                        _orderTip = check.Result.Blocked ?? "Right-click to issue orders";
                        if (_army != 0 && _map.InSight(target) && check.Result.Forecast is {} detail) _orderTip += "\n" + detail;
                    }
                    else cursor = Input.CursorShape.Busy;
                }
            }
            else if (_map.ArmyAt(pt, s.PlayerNation) != 0 || _map.FleetAt(pt, s.PlayerNation) != 0 || _map.WingAt(pt) != 0)
                cursor = Input.CursorShape.PointingHand;
        }
        Input.SetDefaultCursorShape(cursor);
    }

    private bool _mouseOverMap;
    private float _dragDistance;

    public override void _Process(double delta)
    {
        if (_runner is null) return;
        if (_benchmark) { BenchmarkFrame(delta); return; }
        StepWheel(delta);
        if (_titleOpen) { if (_screenshotPath != null) CaptureFrame(); return; }
        var pan = Vector2.Zero;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) pan.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) pan.X += 1;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) pan.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) pan.Y += 1;
        // Integrate the velocity ramp over the frame. Dragging is direct
        // and never inherits keyboard momentum.
        if (_dragging) _panVelocity = Vector2.Zero;
        else if (pan != Vector2.Zero || _panVelocity != Vector2.Zero)
        {
            float dt = Mathf.Min((float)delta, .05f);
            var target = pan.Normalized() * _panSpeed;
            var diff = _panVelocity - target;
            float blend = 1f - Mathf.Exp(-_panRate * dt);
            _camera.Position += (target * dt + diff * (blend / _panRate)) / _camera.Zoom.X;
            _panVelocity -= diff * blend;
            if (_panVelocity.LengthSquared() < 1) _panVelocity = Vector2.Zero;
        }
        var geo = _map.Geometry;
        int copies = 2 * Mathf.CeilToInt(GetViewportRect().Size.X / (2 * _camera.Zoom.X * geo.Width));
        if (_longitude.RepeatTimes != copies) _longitude.RepeatTimes = copies;
        var pos = _camera.Position;
        if (pos.X < 0 || pos.X >= geo.Width || pos.Y < 0 || pos.Y > geo.Height)
            _camera.Position = new Vector2(Mathf.PosMod(pos.X, geo.Width), Mathf.Clamp(pos.Y, 0, geo.Height));

        // A drag released over a panel never reaches the map: end it once no drag button is held.
        if (_dragging && !Input.IsMouseButtonPressed(MouseButton.Left) && !Input.IsMouseButtonPressed(MouseButton.Right) && !Input.IsMouseButtonPressed(MouseButton.Middle))
        {
            _dragging = _leftDown = false;
            Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
        }

        // Hover: only when the mouse is over the map, not over a UI control.
        // A keyboard shortcut can put a window under a stationary pointer.
        if (_mouseOverMap)
        {
            var pointer = GetViewport().GetMousePosition();
            if (Covers(_budget) || Covers(_tech) || Covers(_politics) || Covers(_corporations) ||
                Covers(_military) || Covers(_trade) || Covers(_energy) || Covers(_ledger) || Covers(_diplomacy))
                _mouseOverMap = false;
            bool Covers(Control panel) => panel.Visible && panel.GetGlobalRect().HasPoint(pointer);
        }
        int hovered = _mouseOverMap ? _map.ProvinceAt(MapMouse()) : 0;
        _map.Hovered = hovered;
        PreviewOrder(hovered);
        Tooltips.Hover(hovered, () => MapTooltip(hovered));

        PumpCampaign(delta);
        PresentDesk();
        CheckCampaign();
        FollowBattle();
        LayoutPanels();

        CaptureFrame();
    }

    private void CaptureFrame()
    {
        _frames++;
#if MERIDIAN_UI_TESTS
        _pickerProbe?.Invoke(_frames);
        ProbeClicks();
#endif
        if (_screenshotPath is not null && _frames == Math.Max(3, _quitAfterFrames - 1))
        {
            GetViewport().GetTexture().GetImage().SavePng(_screenshotPath);
            GD.Print($"Screenshot saved: {_screenshotPath}");
        }
        if (_quitAfterFrames > 0 && _frames >= _quitAfterFrames)
        {
            GD.Print($"FPS: {Engine.GetFramesPerSecond():F1}  date: {_snap?.Date}  ticks: {_runner.TicksRun}");
            CloseClient();
        }
    }
}
