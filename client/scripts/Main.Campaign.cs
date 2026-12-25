using Meridian.Client.Ui;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Meridian.Sim;
using Meridian.Sim.Commands;
using Meridian.Sim.Content;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;
using Meridian.Sim.Runtime;

namespace Meridian.Client;

public partial class Main
{
    private const string Preferences = "user://meridian.cfg";
    private static readonly Vector2I[] Sizes = { new(1280,720), new(1440,810), new(1600,900), new(1920,1080), new(2560,1440), new(1366,768) };
    private static readonly int[] Scales = { 75, 90, 100, 110, 125, 150, 175, 200 };
    private static Simulation? _loaded;
    private ContentDatabase _content = null!;
    private readonly ConfigFile _prefs = new();
    private AcceptDialog _menu = null!, _ending = null!;
    private ConfirmationDialog _confirm = null!;
    private static readonly int[] TintLevels = { 0, 25, 40, 55, 70, 85, 100 };
    private OptionButton _opacity = null!;
    private OptionButton _weather = null!;
    private OptionButton _colourVision = null!;
    private OptionButton _quality = null!;
    private OptionButton _models = null!, _warFx = null!, _cities = null!, _perfChoice = null!;
    private PerfOverlay _perf = null!;
    private OptionButton _resolution = null!, _scale = null!, _autosave = null!, _slot = null!;
    private HBoxContainer _footer = null!;
    private Button _saveButton = null!, _loadButton = null!, _observe = null!, _report = null!;
    private Label _saveStatus = null!, _details = null!;
    private bool _busy, _resume, _summaryShown, _checkCampaign;
    private int _follow;
    private AutosaveStatus? _lastAuto;
    private Action? _confirmed;
    private string SavePath(int slot) => ProjectSettings.GlobalizePath(slot == 3 ? "user://saves/auto.meridian" : $"user://saves/slot-{slot + 1}.meridian");

    private void ApplyDisplay(int size, int scale)
    {
        if (DisplayServer.GetName() == "headless") return;
        var window = GetWindow();
        var requested = Sizes[size];
        if (window.Size != requested) window.Size = requested;
        var factor = Math.Min(Scales[scale] / 100f, Math.Min(requested.X / 1280f, requested.Y / 720f));
        window.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Expand;
        window.ContentScaleSize = new Vector2I((int)Math.Round(requested.X / factor), (int)Math.Round(requested.Y / factor));
    }

    private int Preference(string key, int defaultIndex, int length)
        => Math.Clamp(_prefs.GetValue("game", key, defaultIndex).AsInt32(), 0, length - 1);

    private void ReadPreferences()
    {
        if (_checkCampaign) return;
        if (_prefs.Load(Preferences) != Error.Ok)
        {
            // First launch and command-line windows bypass ApplyDisplay. Keep
            // the logical HUD width when the OS forces a smaller client area.
            if (DisplayServer.GetName() != "headless")
            {
                var window = GetWindow();
                window.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
                window.ContentScaleAspect = Window.ContentScaleAspectEnum.Expand;
                window.ContentScaleSize = window.Size.X < 1280 || window.Size.Y < 720
                    ? new Vector2I(1280,720) : window.Size;
            }
            return;
        }
        ApplyDisplay(Preference("resolution", 0, Sizes.Length), Preference("scale", 2, Scales.Length));
    }

    private void BuildCampaignMenu(CanvasLayer layer)
    {
        var open = new Button { Text = "Game  F10", FocusMode = Control.FocusModeEnum.None };
        _footer.AddChild(open);
        open.Pressed += OpenMenu;
        _menu = new AcceptDialog { Title = "Campaign & settings", OkButtonText = "Return to map", MinSize = new(640,500), Borderless = true };
        layer.AddChild(_menu);
        _sound = new SoundBoard();
        AddChild(_sound);
        _map.Sound += _sound.Play;
        // every button in the interface clicks, including ones created later
        GetTree().NodeAdded += OnCampaignNodeAdded;
        foreach (var b in AllButtons(GetTree().Root)) Clicks(b);
        _perf = new PerfOverlay(() => _snap?.Date.DayNumber ?? 0) { Position = new(12, 64), Visible = false };
        layer.AddChild(_perf);
        _menu.VisibilityChanged += () =>
        {
            if (!_menu.Visible && _resume && _link == null && !_busy && IsInsideTree()) _runner.Paused = false;
        };
        _ending = new AcceptDialog { Title = "Campaign complete", OkButtonText = "Explore final map", MinSize = new(560,460) };
        layer.AddChild(_ending);
        _confirm = new ConfirmationDialog { Title = "Confirm campaign change" };
        _menu.AddChild(_confirm);
        _confirm.Confirmed += () => _confirmed?.Invoke();
        var shell = new VBoxContainer();
        _menu.AddChild(shell);
        var header = Row(shell);
        UiTheme.Heading(header, "Campaign & settings");
        UiTheme.Close(header, "Esc", () => _menu.Hide());
        var tabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        shell.AddChild(tabs);
        VBoxContainer Page(string name)
        {
            var scroll = new ScrollContainer { Name = name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            tabs.AddChild(scroll);
            return Stack(scroll);
        }
        var body = Page("Campaign");
        OptionButton Choice(string label, string[] choices, int index)
        {
            var row = new HBoxContainer();
            body.AddChild(row);
            row.AddChild(new Label { Text = label, CustomMinimumSize = new(155,0) });
            var list = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddChild(list);
            foreach (var name in choices) list.AddItem(name);
            list.Select(index);
            return list;
        }
        Button ActionButton(Node parent, string label, Action action)
        {
            var b = new Button { Text = label, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            parent.AddChild(b);
            b.Pressed += action;
            return b;
        }
        _slot = Choice("Campaign", new[] { "Slot 1", "Slot 2", "Slot 3", "Autosave" }, 0);
        _slot.ItemSelected += _ => RefreshMenu();
        _details = new Label { CustomMinimumSize = new(450, 24), MaxLinesVisible = 3, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        body.AddChild(_details);
        var buttons = new HBoxContainer();
        body.AddChild(buttons);
        _saveButton = ActionButton(buttons, "Save", () => RequestFile(false));
        _loadButton = ActionButton(buttons, "Load", () => RequestFile(true));
        _observe = ActionButton(buttons, "Observe", () =>
        {
            _follow = _snap!.PlayerNation;
            Issue(new SetPlayerNationCommand { Nation = 0 });
            _menu.Hide();
        });
        Tooltips.Attach(_observe, "Hand control to the AI. Select a province and choose Play as to resume control.");
        _report = ActionButton(buttons, "Final report", ShowSummary);
        var tour = ActionButton(buttons, "First-year guide", () => { _menu.Hide(); StartTutorial(layer); });
        Tooltips.Attach(tour, "Replay the introductory tour.");
        body = Page("Display & sound");
        _resolution = Choice("Window", Sizes.Select(s => $"{s.X} × {s.Y}").ToArray(), Preference("resolution",0,Sizes.Length));
        _scale = Choice("Interface scale", Scales.Select(s => $"{s}%").ToArray(), Preference("scale",2,Scales.Length));
        _resolution.ItemSelected += _ => ScaleOptions();
        ScaleOptions();
        _autosave = Choice("Autosave", new[] { "Off", "Every month", "Every January" }, Preference("autosave", 0, 3));
        _weather = Choice("Map weather (F7)", new[] { "Hidden", "Visible" }, Preference("weather", 1, 2));
        _map.SetWeather(_weather.Selected == 1);
        _colourVision = Choice("Map colours", new[] { "Standard", "Colour-blind · blue / gold" }, Preference("map_colours", 0, 2));
        _map.UseAccessibleColours(_colourVision.Selected == 1);
        _opacity = Choice("Political opacity", TintLevels.Select(t => $"{t}%").ToArray(),
            Preference("political_opacity", 3, TintLevels.Length));
        _map.SetPoliticalOpacity(TintLevels[_opacity.Selected]);
        _quality = Choice("Graphics preset", new[] { "Low", "Medium", "High", "Ultra" }, Preference("quality",2,4));
        Tooltips.Attach(_quality,"Low removes surface motion and uses counters. Medium restores cities and still models. High adds field textures, weather and animation. Ultra adds terrain shadows and smoother motion. Medium and Low also disable illustrative freight movement. Adjust individual options below before applying.");
        _models = Choice("Formations", new[] { "Counters only", "Models + counters (still)", "Models + counters", "Models only" }, Preference("unit_models", 2, 4));
        Tooltips.Attach(_models, "At strategic zoom all views retain counters. Green shows strength, blue shows morale. Amber warns of low supply. A plus badge opens a stack.");
        _warFx = Choice("Fires and smoke", new[] { "Off", "On" }, Preference("war_effects", 1, 2));
        _cities = Choice("City texture", new[] { "Off", "On" }, Preference("city_texture", 1, 2));
        Tooltips.Attach(_cities, "Satellite-style streets, highways and night lights. Off shows plain terrain.");
        _quality.ItemSelected += level => {
            _models.Select(level == 0 ? 0 : level == 1 ? 1 : 2);
            _cities.Select(level>0 ? 1 : 0);
            _weather.Select(level>=2 ? 1 : 0);
            _warFx.Select(level>=2 ? 1 : 0);
        };
        _perfChoice = Choice("Readout (F3)", new[] { "Hidden", "Visible" }, Preference("perf_overlay", 0, 2));
        _musicChoice = Choice("Music / effects", Volumes.Select(v => v == 0 ? "Music off" : $"Music {v}%").ToArray(), Preference("music_volume", 3, Volumes.Length));
        _sfxChoice = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (int v in Volumes) _sfxChoice.AddItem(v == 0 ? "Effects off" : $"Effects {v}%");
        _sfxChoice.Select(Preference("effects_volume", 4, Volumes.Length));
        _musicChoice.GetParent().AddChild(_sfxChoice);
        Tooltips.Attach(_musicChoice, "Ambient music, darker while we are at war. Synthesised in the game: no downloads.");
        ApplyGraphics();
        if (!_checkCampaign && !_benchmark) ConfigureSaving();
        ActionButton(shell, "Apply settings", ApplyPreferences);
        _saveStatus = new Label { CustomMinimumSize = new(450, 24), MaxLinesVisible = 3, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        shell.AddChild(_saveStatus);
        GetViewport().SizeChanged += ArrangePanels;
    }

    private SoundBoard _sound = null!;
    private readonly HashSet<string> _alertsHeard = new();
    private bool _alertsPrimed;

    private void OnCampaignNodeAdded(Node node)
    {
        if (node is BaseButton button && IsAncestorOf(button)) Clicks(button);
    }

    private void Clicks(BaseButton b)
    {
        if (b.HasMeta("sfx")) return;
        b.SetMeta("sfx", true);
        b.Pressed += () => _sound.Play(Sfx.Click);
    }

    private static IEnumerable<BaseButton> AllButtons(Node root)
    {
        foreach (var c in root.GetChildren())
        {
            if (c is BaseButton b) yield return b;
            foreach (var x in AllButtons(c)) yield return x;
        }
    }

    /// <summary>New alerts that earn an icon chime; war music while the player is at war.</summary>
    private void HearSnapshot(WorldSnapshot snap)
    {
        if (_sound is null) return;
        _sound.SetMood(snap.PlayerMilitary is { Wars.Length: > 0 },snap.Strategy?.Crises.Any(x=>!x.Easing)==true);
        bool fresh = false;
        foreach (var a in snap.Alerts)
            if (a.Now && _alertsHeard.Add(a.Key) && a.Severity is AlertSeverity.Danger or AlertSeverity.Warning) fresh = true;
        if (fresh && _alertsPrimed) _sound.Play(Sfx.Alert);
        _alertsPrimed = true;
        if (_alertsHeard.Count > 500) _alertsHeard.Clear();
    }

    private void ScaleOptions()
    {
        int max = Sizes[_resolution.Selected].X * 100 / 1280;
        for (int i = 0; i < Scales.Length; i++) _scale.SetItemDisabled(i, Scales[i] > max);
        if (Scales[_scale.Selected] > max) _scale.Select(Array.FindLastIndex(Scales, n => n <= max));
    }

    private void ArrangePanels()
    {
        var v = GetViewportRect().Size;
        _outliner.Position = new(v.X - 232, 82);
        _outliner.Size = new(220, Math.Max(140, v.Y - 172));
        _ledger.Position = new((v.X - Ledger.Width) / 2, 80);
        _tech.Position = new(Math.Max(12,(v.X - TechPanel.Width) / 2), 80);
        _ai.Position = new(Math.Max(0,(v.X - 920) / 2), 80);
        foreach (var panel in new Control[] { _budget, _trade, _energy, _corporations, _politics, _diplomacy, _military })
            panel.Position = new(Math.Max(12,v.X - panel.GetCombinedMinimumSize().X - 240),82);
        _footer.Position = new(12,v.Y - 77);
        _footer.Size=new(v.X-24,32);
        UpdateLegend();
        _provincePanel.GetChild<Control>(0).CustomMinimumSize = new(350, Math.Max(180,v.Y - 204));
        _provincePanel.ResetSize();
        if (_unitCard != null)
        {
            _unitCard.GetChild<Control>(0).CustomMinimumSize = new(350, Math.Clamp(v.Y - 204, 180, 540));
            _unitCard.ResetSize();
        }
    }

    private static readonly int[] Volumes = { 0, 25, 50, 75, 100 };
    private OptionButton _musicChoice = null!, _sfxChoice = null!;

    private void ApplyGraphics()
    {
        _sound.SetVolumes(Volumes[_musicChoice.Selected] / 100f, Volumes[_sfxChoice.Selected] / 100f);
        _map.SetGraphics(_models.Selected > 0, _models.Selected >= 2, _warFx.Selected == 1, _cities.Selected == 1, _models.Selected == 3, _quality.Selected);
        _perf.Visible = _perfChoice.Selected == 1;
    }

    private void ConfigureSaving() => _runner.ConfigureAutosave((AutosaveInterval)_autosave.Selected, SavePath(3));

    private void ApplyPreferences()
    {
        _map.SetWeather(_weather.Selected == 1);
        _map.SetPoliticalOpacity(TintLevels[_opacity.Selected]);
        _prefs.SetValue("game","political_opacity",_opacity.Selected);
        _prefs.SetValue("game","weather",_weather.Selected);
        _prefs.SetValue("game","map_colours",_colourVision.Selected);
        _map.UseAccessibleColours(_colourVision.Selected == 1);
        UpdateLegend();
        _prefs.SetValue("game","resolution",_resolution.Selected);
        _prefs.SetValue("game","scale",_scale.Selected);
        _prefs.SetValue("game","autosave",_autosave.Selected);
        _prefs.SetValue("game","quality",_quality.Selected);
        _prefs.SetValue("game","unit_models",_models.Selected);
        _prefs.SetValue("game","war_effects",_warFx.Selected);
        _prefs.SetValue("game","city_texture",_cities.Selected);
        _prefs.SetValue("game","perf_overlay",_perfChoice.Selected);
        _prefs.SetValue("game","music_volume",_musicChoice.Selected);
        _prefs.SetValue("game","effects_volume",_sfxChoice.Selected);
        ApplyGraphics();
        if (_selected>0 && _snap != null) RefreshProvincePanel();
        if (_inspectArmy && _snap != null) InspectFormation(_snap);
        ApplyDisplay(_resolution.Selected,_scale.Selected);
        ConfigureSaving();
        var result = _prefs.Save(Preferences);
        _saveStatus.Text = result == Error.Ok ? "Settings saved." : $"Settings applied for this session only ({result}).";
    }

    private void OpenMenu()
    {
        if (_menu.Visible || _busy || _ending.Visible) return;
        _weather.Select(_map.ShowWeather ? 1 : 0);
        _colourVision.Select(_map.AccessibleColours ? 1 : 0);
        _resume = _link == null && !_runner.Paused && !_snap!.Finished;
        _runner.Paused = true;
        _saveStatus.Text = _lastAuto is { } auto ? auto.Error ?? $"Last autosave  ·  {auto.Date}" : "";
        RefreshMenu();
        _perfChoice.Select(_perf.Visible ? 1 : 0);
        _menu.PopupCentered(new Vector2I(660, Math.Min(580, (int)GetViewportRect().Size.Y - 180)));
    }

    private void RefreshMenu()
    {
        var file = new FileInfo(SavePath(_slot.Selected));
        bool locked = _link != null || _busy;
        _details.Text = _link != null ? "Campaign files and observer mode are local only." :
            file.Exists ? $"Saved {file.LastWriteTime:g}   ·   {file.Length / 1024:N0} KB" : "Empty slot";
        _saveButton.Disabled = locked || _slot.Selected == 3;
        _loadButton.Disabled = locked || !file.Exists;
        _observe.Disabled = locked || _snap!.PlayerNation == 0 || _snap.Finished;
        _autosave.Disabled = locked;
        _slot.Disabled = locked;
        _report.Visible = _snap!.Finished;
    }


    private void RequestFile(bool load)
    {
        if (_link != null || _busy || (!load && _slot.Selected == 3)) return;
        var path = SavePath(_slot.Selected);
        if (!load && !File.Exists(path)) { Transfer(path, false); return; }
        _confirm.DialogText = load ? "Replace this campaign? Unsaved progress will be lost." : "Overwrite this saved campaign?";
        _confirmed = () => Transfer(path, load);
        _confirm.PopupCentered();
    }

    private async void Transfer(string path, bool load)
    {
        if (_link != null || _busy) return;
        _busy = true;
        RefreshMenu();
        _menu.GetOkButton().Disabled = true;
        _saveStatus.Text = load ? "Loading campaign…" : "Saving campaign…";
        try
        {
            if (load)
            {
                var (sim, history) = await Task.Run(() =>
                {
                    var data = SaveGame.Read(path);
                    if (data.State.HumanNations.Length != 0) throw new InvalidDataException("This file belongs to a multiplayer host.");
                    return (Simulation.FromState(data.State, _content), ReadHistory(path));
                });
                if (!IsInsideTree()) return;
                _loaded = sim;
                _pendingHistory = history;
                _resume = false;
                var err = GetTree().ReloadCurrentScene();
                if (err == Error.Ok) return;
                _loaded = null;
                _pendingHistory = null;
                throw new InvalidOperationException(err.ToString());
            }
            var nation = _seat;
            var chart = _accounts.ToArray();
            await _runner.SaveAsync(path);
            bool cached = await Task.Run(() => WriteHistory(path, nation, chart));
            if (IsInsideTree()) _saveStatus.Text = $"Saved {_runner.Snapshot.Date}." + (cached ? "" : " Chart history unavailable.");
        }
        catch (Exception ex) { if (IsInsideTree()) _saveStatus.Text = ex.Message; }
        finally
        {
            _busy = false;
            if (IsInsideTree())
            {
                _menu.GetOkButton().Disabled = false;
                RefreshMenu();
            }
        }
    }

    private void ShowSummary()
    {
        if (_menu.Visible) _menu.Hide();
        _ending.DialogText = CampaignReport.Summary(_snap!, _follow);
        _ending.PopupCentered();
    }

    private int _reportedYear;
    private void CheckCampaign()
    {
        if (_runner.LastAutosave is { } saved && saved != _lastAuto)
        {
            _lastAuto = saved;
            if (_menu.Visible)
            {
                RefreshMenu();
                _saveStatus.Text = saved.Error ?? $"Last autosave  ·  {saved.Date}";
            }
            if (saved.Error != null)
            {
                _errorLabel.Text = $"Autosave failed · {saved.Error}";
                _errorLabel.Show();
            }
        }
        if (_checkCampaign && _runner.Error != null)
        {
            GD.PushError(_runner.Error.ToString());
            GetTree().Quit(1);
            return;
        }
        if (_checkCampaign && _snap!.Date.Year / 10 > _reportedYear)
        {
            _reportedYear = _snap.Date.Year / 10;
            GD.Print($"Observer {_snap.Date} · speed {_snap.Speed} · {_runner.TicksRun} days");
        }
        if (!_snap!.Finished || _summaryShown || _menu.Visible || _overview.Visible ||
            _join.Visible || _proposal.Visible || _briefing.Visible || _link is { World: null }) return;
        _summaryShown = true;
        _runner.Paused = true;
        ShowSummary();
        if (_checkCampaign)
        {
            GD.Print(_ending.DialogText);
            GD.Print($"Campaign complete · {_runner.TicksRun} ticks · player {_snap.PlayerNation} · speed {_snap.Speed}");
            GetTree().Quit(_snap.PlayerNation == 0 && _snap.Speed == 5 ? 0 : 1);
        }
    }
}
