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

/// <summary>Builds the top bar, the side panels, the desks and the map mode row.</summary>
public partial class Main
{
    private void BuildUi(bool showTitle)
    {
        Ui.UiTheme.Apply();
        AddChild(Tooltips.Create((float)_defs.GetDouble("client.tooltip_delay_s")));
        var layer = new CanvasLayer();
        AddChild(layer);
        var vp = GetViewportRect().Size;

        _topBar = new TopBar();
        layer.AddChild(_topBar);
        _topBar.PauseToggled += ToggleClock;
        _topBar.SpeedChanged += s => _runner.Speed = s;
        _topBar.LedgerToggled += ToggleLedger;
        _topBar.BudgetToggled += ToggleBudget;
        _topBar.TradeToggled += ToggleTrade;
        _topBar.TechToggled += ToggleTech;
        _topBar.EnergyToggled += ToggleEnergy;
        _topBar.PoliticsToggled += TogglePolitics;
        _topBar.DiplomacyToggled += ToggleDiplomacy;
        _topBar.MilitaryToggled += ToggleMilitary;
        _topBar.AlertClicked += OpenAlert;
        _topBar.NoticesRequested += () => OpenDesk("Briefing");
        _topBar.AlertDismissed += a =>
        {
            if (_snap is not null) _dismissedUntil[a.Key] = _snap.Date.DayNumber + _dismissDays;
            ApplySnapshot(_snap!, force: true);
        };

        _outliner = new Outliner { Position = new Vector2(vp.X - Outliner.WidthFor(vp.X) - 12, 82) };
        layer.AddChild(_outliner);
        _outliner.ProvinceClicked += FocusProvince;

        _provincePanel = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(320, 0), Position = new Vector2(12, 122) };
        layer.AddChild(_provincePanel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        var provinceScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(350, Mathf.Max(180, vp.Y - 204)) };
        _provincePanel.AddChild(provinceScroll);
        provinceScroll.AddChild(col);
        col.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 10);
        col.AddChild(head);
        _flag = new FlagView { CustomMinimumSize = new Vector2(60, 40) };
        head.AddChild(_flag);
        _provinceTitle = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(230, 0) };
        _provinceTitle.AddThemeFontOverride("font", Ui.UiTheme.Bold);
        _provinceTitle.AddThemeFontSizeOverride("font_size", 21);
        _provinceTitle.VerticalAlignment = VerticalAlignment.Center;
        head.AddChild(_provinceTitle);
        _relations = new Button { FocusMode = Control.FocusModeEnum.None };
        _relations.Pressed += () =>
        {
            if (_snap != null && _selected > 0) OpenRelations(_snap.ProvinceOwner[_selected - 1]);
        };
        col.AddChild(_relations);
        _prospect=new Button {Text="Explore investments",Visible=false};
        _prospect.Pressed+=()=>{
            if(_snap==null || _selected<=0) return;
            _selectedSite=_selected;
            _filter=_snap.Nation(_snap.ProvinceOwner[_selected-1]).Name;
            OpenDesk("Investments");
        };
        col.AddChild(_prospect);
        _cityStage = Stage(col);
        _conditions = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _conditions.AddThemeColorOverride("font_color", UiTheme.HudAzure77);
        Tooltips.Attach(_conditions, "Estimated local conditions. F7 toggles weather on the map and in 3D studies. Wet ground can remain after rainfall.");
        col.AddChild(_conditions);
        _provinceBody = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(300, 0), MouseFilter = Control.MouseFilterEnum.Pass };
        _provinceBody.AddThemeConstantOverride("line_separation", 3);
        Tooltips.Attach(_provinceBody, () => _selected < 1 || _snap == null ? null :
            new TooltipContent(ProvinceEconomyText(_snap, _selected), FigureDetails.Province(_snap.ProvinceEconomy, _selected, _mapData.Province(_selected).Name)));
        col.AddChild(_provinceBody);
        BuildOverview(layer, col);
        BuildProposal(layer);
        _playAs = new Button { FocusMode = Control.FocusModeEnum.None, ThemeTypeVariation = "PrimaryButton" };
        _playAs.Pressed += () =>
        {
            if (_selected == 0 || _snap is null) return;
            int owner = _snap.ProvinceOwner[_selected - 1];
            Issue(new SetPlayerNationCommand { Nation = _snap.PlayerNation == owner ? 0 : owner });
        };
        Tooltips.Attach(_playAs, "Lead this nation (or return to observing if you already do).");
        _investBox = new VBoxContainer();
        col.AddChild(_investBox);
        col.AddChild(_playAs);

        _ledger = new Ledger { Visible = false, Position = new Vector2((vp.X - Ledger.Width) / 2, 80) };
        layer.AddChild(_ledger);
        _ledger.ProvinceClicked += FocusProvince;
        _ledger.CloseRequested += ToggleLedger;

        _budget = new BudgetPanel { Visible = false, Position = new Vector2(vp.X - BudgetPanel.Width - 240, 82) };
        layer.AddChild(_budget);
        _budget.CommandIssued += c => Issue(c);
        _budget.CloseRequested += ToggleBudget;

        _trade = new TradePanel { Visible = false, Position = new Vector2(Mathf.Max(12, vp.X - TradePanel.Width - 240), 80) };
        layer.AddChild(_trade);
        _trade.CommandIssued += c => Issue(c);
        _trade.CloseRequested += ToggleTrade;

        _tech = new TechPanel { Visible = false, ColumnWidth = _defs.GetInt("client.tech_panel_column_px") };
        _tech.Position = new Vector2(Mathf.Max(12, (vp.X - TechPanel.Width) / 2), 80);
        layer.AddChild(_tech);
        _tech.CommandIssued += c => Issue(c);
        _tech.CloseRequested += ToggleTech;

        _energy = new EnergyPanel { Visible = false, Position = new Vector2(Mathf.Max(12, vp.X - EnergyPanel.Width - 240), 80) };
        layer.AddChild(_energy);
        _energy.CommandIssued += c => Issue(c);
        _energy.CloseRequested += ToggleEnergy;
        _corporations = new CorporationPanel { Visible = false, Position = new Vector2(Mathf.Max(12, vp.X - CorporationPanel.Width - 240), 80) };
        layer.AddChild(_corporations);
        _corporations.CommandIssued += c => Issue(c);
        _corporations.CloseRequested += ToggleCorporations;

        _politics = new PoliticsPanel { Visible = false, Position = new Vector2(Mathf.Max(12, vp.X - PoliticsPanel.Width - 240), 80) };
        layer.AddChild(_politics);
        _politics.CommandIssued += c => Issue(c);
        _politics.CloseRequested += TogglePolitics;

        _diplomacy = new DiplomacyPanel { Visible = false, Position = new Vector2(Mathf.Max(12, vp.X - DiplomacyPanel.Width - 240), 80) };
        layer.AddChild(_diplomacy);
        _diplomacy.CommandIssued += ReviewOrder;
        _diplomacy.CloseRequested += ToggleDiplomacy;

        _military = new MilitaryPanel { Visible = false, Position = new Vector2(Mathf.Max(12, vp.X - MilitaryPanel.Width - 240), 80) };
        _military.ContactView = () => _map.Contacts;
        _military.ProvinceView = () => _selected;
        layer.AddChild(_military);
        _military.CommandIssued += ReviewOrder;
        _military.CloseRequested += ToggleMilitary;
        _military.ArmySelected += id => SelectArmy(id, fromPanel: true);
        _military.FleetSelected += id => SelectFleet(id, fromPanel: true);
        _military.WingSelected += id => SelectWing(id);
        _military.SetMap(_mapData);
        _military.ProvinceClicked += id => { SetZoom(_camera.Zoom.X); var p = _mapData.Province(id); _camera.Position = _map.Geometry.Project(p.Lon, p.Lat); };

        _ai = new AiOverlay { Visible = false, Position = new Vector2(Mathf.Max(0, (vp.X - 920) / 2), 60) };
        layer.AddChild(_ai);
        var bottom = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        _lowerStrip = bottom;
        bottom.AddThemeStyleboxOverride("panel", Ui.UiTheme.Strip(top: false));
        layer.AddChild(bottom);
        bottom.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        bottom.OffsetTop = -84;
        var strip = new ScrollContainer { VerticalScrollMode = ScrollContainer.ScrollMode.Disabled };
        layer.AddChild(strip);
        strip.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        strip.OffsetLeft = 12;
        strip.OffsetRight = -12;
        strip.OffsetTop = -43;
        strip.OffsetBottom = -1;
        var modes = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        modes.AddThemeConstantOverride("separation", 2);
        strip.AddChild(modes);
        var group = new ButtonGroup();
        foreach (var (mm, key) in ModeKeys)
        {
            var b = new Button { IconAlignment = HorizontalAlignment.Center, CustomMinimumSize = new(36, 30), ToggleMode = true, ButtonGroup = group, FocusMode = Control.FocusModeEnum.None, ThemeTypeVariation = "ModeButton" };
            DepartmentIcons.MapIcon(b, mm);
            var mode = mm;
            b.Pressed += () => SetMapMode(mode);
            string hint = mm switch
            {
                MapMode.Risk => "\nClimate exposure. Hover a province for overlapping hazards and current effects.",
                MapMode.Economy => "\nGDP per person, log scale.",
                MapMode.Climate => "\nClimate zones. Hover for current conditions. Press R again for hazards.",
                MapMode.Elevation => "\nLowland, upland and highland terrain. Hover for the local classification.",
                MapMode.Regions => "\nAreas grouped by region. Press C again for continents.",
                MapMode.Continents => "\nContinental boundaries. Hover for the continent and region.",
                MapMode.Political => "\nNational ownership. Stripes show control by another power. Haze hides distant military contacts. F6 cycles night and F7 toggles weather.",
                MapMode.Terrain => "\nLand cover and relief. F7 toggles seasonal weather. F6 cycles night: a live day-night line, the whole world at night, then off. Zoom in to see cities, industry and transport grow. Select a province for local conditions.",
                MapMode.Development => "\nAverage of infrastructure, industry and human capital.",
                MapMode.Population => "\nPeople per km², log scale.",
                MapMode.Resources => "\nWorked deposits. Press O again to step through goods.",
                MapMode.Technology => "\nTechnologies known, relative to the world leader.",
                MapMode.Power => "\nElectricity price against each nation's 1999 price: green cheaper, red dearer; dark red: blackouts.",
                MapMode.Government => "\nForm of government.",
                MapMode.Corporate => "\nThe corporation with the most influence in each nation, in its sector's colour (brighter: more influence); red-tinted: a state it has captured; dark gold: a client state it took over outright. Open the corporations panel with ;.",
                MapMode.Separatism => "\nSupport for independence by province: dark red provinces are in open rebellion.",
                MapMode.Opinion => "\nWhat each nation thinks of us: red hostile, blue friendly. Press Z again for relations.",
                MapMode.Relations => "\nOur relations: blue allies, red our rivals, orange nations that rival us, cyan guarantees, green same bloc, khaki non-aggression; darker: unrecognized or sanctioned.",
                MapMode.Blocs => "\nBlocs by kind. Press again to step through alliances, economic unions and regional organisations.",
                MapMode.Air => "\nAir superiority over each air region where we fight (red: the enemy rules the sky, blue: we do); lighter blue: regions our wings patrol. Bombed provinces glow red.",
                MapMode.Deterrence => "\nPublic deterrence standing: ring with plus a program, gold disc tier I, orange diamond tier II, red trefoil tier III, violet triangle a gap. Open a nation's overview for details.",
                MapMode.Intelligence => "\nOur spy networks: teal threads being built (pulsing: the current focus), green eyes on finished networks. Orange: our claims; red: nations that caught our agents; violet: disrupted nuclear command; fists: insurgents and separatists. Covert operations flash on their target. Orders are in Diplomacy (H).",
                MapMode.Supply => "\nHow many units each province feeds before armies there suffer attrition (our view; each owner's own when observing). Striped provinces are occupied (stripes in the occupier's colour, every map mode).",
                _ => "",
            };
            Tooltips.Attach(b, () => $"{mm} map mode ({key})" + ModeHint(mode, hint));
            string? heading = mm switch
            {
                MapMode.Political => "Atlas",
                MapMode.Economy => "Economy",
                MapMode.Government => "Politics",
                MapMode.Supply => "Security",
                _ => null
            };
            if (heading != null)
            {
                if (mm != MapMode.Political) modes.AddChild(new VSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
                modes.AddChild(UiTheme.Caption(new Label { Text = $"  {heading}  " }));
            }
            modes.AddChild(b);
            _modeButtons[mm] = b;
        }
        _modeButtons[_map.Mode].ButtonPressed = true;
        _legend = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _legend.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(UiTheme.Base, 0.94f), UiTheme.Line, 5, 1, 10, 6));
        _legendRow = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _legend.AddChild(_legendRow);
        layer.AddChild(_legend);
        layer.MoveChild(_legend, _outliner.GetIndex());


        _footer = new HBoxContainer { Position = new Vector2(12, vp.Y - 77) };
        _footer.AddThemeConstantOverride("separation", 6);
        layer.AddChild(_footer);
        _errorLabel = new Label { Visible = false, Position = new Vector2(12, 100), Modulate = UiTheme.HudRed70 };
        layer.AddChild(_errorLabel);
        BuildCampaignMenu(layer);
        GetTree().AutoAcceptQuit = false;
        BuildNetwork(layer);
        BuildInspector(layer);
        BuildDesk(layer);
        BuildDirectory(layer);
        _footer.Size=new(vp.X-24,32);
        _topBar.StatisticRequested+=key=>{
            if(_snap?.Cabinet==null){ToggleLedger();return;}
            switch(key)
            {
                case "treasury":case "debt":case "balance": OpenDesk("Treasury");break;
                case "manpower":OpenDesk("Readiness");break;
                case "legitimacy":case "stability":OpenSection("Politics");break;
                case "influence":OpenSection("Diplomacy");break;
                case "shortages":OpenSection("Industry");break;
                default:ToggleLedger();break;
            }
        };
        _corporations.InvestmentRequested+=()=>{_filter="";_selectedSite=0;OpenDesk("Investments");};
#if MERIDIAN_UI_TESTS
        if(_clickProbe)
        {
            if (OS.GetEnvironment("MERIDIAN_SESSION")=="") _off.UnionWith(new[]{"World news","Crisis pause","Contact pause","Decisions","Decision pause","Briefing","Battle results","Investment news"});
            ConfigureDeskClock();
            return;
        }
#endif
        if (showTitle && _link == null) ShowTitle(layer);
        else MaybeStartTutorial(layer);
    }
}
