#if MERIDIAN_UI_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Meridian.Sim.Military;

namespace Meridian.Client;

/// <summary>
/// `--click-probe`: a self-test for mouse input, run frame by frame with real (warped) cursor moves and injected clicks.
/// 1. Province clicks across the open map select the province under the cursor.
/// 2. Clicking each of our armies and fleets selects it (or opens its nested stack).
/// 3. With no panel and with each panel open in turn, every visible, enabled button is the control the cursor reaches over its
///    centre (nothing transparent sits on top of it).
/// Prints PROBE lines and a summary, then quits.
/// </summary>
public partial class Main
{
    private static int _savedSeat;
    private bool _clickProbe;
    private IEnumerator<bool>? _probe;

    private static IEnumerable<Control> Controls(Node n)
    {
        foreach (var c in n.GetChildren())
        {
            if (c is Control ctl) yield return ctl;
            foreach (var d in Controls(c)) yield return d;
        }
    }

    private static Rect2 ScreenRect(Control c) => c.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, c.Size);

    private void Move(Vector2 pt)
    {
        Input.WarpMouse(pt);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = pt, GlobalPosition = pt });
    }

    private static void Click(Vector2 pt, MouseButton button = MouseButton.Left)
    {
        Input.ParseInputEvent(new InputEventMouseButton { Position = pt, GlobalPosition = pt, ButtonIndex = button, Pressed = true });
        Input.ParseInputEvent(new InputEventMouseButton { Position = pt, GlobalPosition = pt, ButtonIndex = button, Pressed = false });
    }

    // Capture only after layout and rendering have settled. Excluded from exports.
    private IEnumerator<bool> Survey(string output)
    {
        if (OS.GetEnvironment("MERIDIAN_BENCH") == "low")
        {
            _map.SetGraphics(false, false, false, false, false, 0);
            _map.SetWeather(false);
            for (int i=0; i<10; i++) yield return true;
        }
        var size = GetViewportRect().Size;
        using var proc = System.Diagnostics.Process.GetCurrentProcess();
        GD.Print($"SURVEY {size} frame40_ms={Time.GetTicksMsec()} rss={proc.WorkingSet64}");
        // With --disable-render-loop only render the settled frames. Benchmarks
        // always need continuous rendering and are deliberately skipped here.
        bool stills = !RenderingServer.RenderLoopEnabled;
        void Save(string name)
        {
            if (stills) RenderingServer.ForceDraw();
            using var image = GetViewport().GetTexture().GetImage();
            if(image.SaveJpg($"{output}/{name}.jpg",0.91f)!=Error.Ok) throw new InvalidOperationException(name);
            GD.Print($"VIEW {name}");
            AuditLayout(name);
        }
        _off.Add("Briefing");
        CloseDesk();
        Move(new Vector2(2, 76));
        // Supply a separate test save with a distressed, eligible industry.
        if (OS.GetEnvironment("MERIDIAN_FOCUS_CHECK") == "rescue")
        {
            _plant = _snap!.Industry!.Industries.First(x => !x.Rescue && (x.Closing || x.Distress > 0.15) && x.RescueProblem == null).Id;
            OpenDesk("Factories");
            foreach (string caption in new[] { "Keep plants open", "Stop paying" })
            {
                for (int i = 0; i < 8; i++) yield return true;
                var action = Controls(_deskScroll).OfType<Button>().Single(b => b.IsVisibleInTree() && b.Text == caption && !b.Disabled);
                _deskScroll.EnsureControlVisible(action);
                for (int i = 0; i < 4; i++) yield return true;
                bool expectedSupport = caption == "Keep plants open";
                Save(expectedSupport ? "Factories-distress" : "Factories-support");
                var point = ScreenRect(action).GetCenter();
                Move(point);
                yield return true;
                Click(point);
                ulong deadline = Time.GetTicksMsec() + 15000;
                while (_snap!.Industry!.Industries.Single(x => x.Id == _plant).Rescue != expectedSupport)
                {
                    if (Time.GetTicksMsec() >= deadline) throw new InvalidOperationException("Rescue action failed: " + caption);
                    yield return true;
                }
                Move(new Vector2(2, 76));
                GD.Print("RESCUE accepted " + caption);
            }
            yield break;
        }
        // An isolated, paused campaign. Exercise live focus controls through the UI.
        if (OS.GetEnvironment("MERIDIAN_FOCUS_CHECK") == "1")
        {
            TogglePolitics();
            _politics.ShowTab(Ui.PoliticsPanel.FocusTab);
            for (int i = 0; i < 8; i++) yield return true;
            Save("Focus");
            var scroll = Controls(_politics).OfType<ScrollContainer>().First(c => c.IsVisibleInTree() && c.Name == "Focus");
            scroll.ScrollVertical = (int)scroll.GetVScrollBar().MaxValue;
            for (int i = 0; i < 4; i++) yield return true;
            Save("Focus-end");
            scroll.ScrollVertical = 0;
            foreach (string caption in new[] { "Rearm the nation", "Stop" })
            {
                for (int i = 0; i < 4; i++) yield return true;
                var action = Controls(_politics).OfType<Button>().Single(b => b.IsVisibleInTree() && b.Text == caption && !b.Disabled);
                scroll.EnsureControlVisible(action);
                for (int i = 0; i < 4; i++) yield return true;
                var point = ScreenRect(action).GetCenter();
                Move(point);
                yield return true;
                Click(point);
                bool expectedActive = caption != "Stop";
                ulong deadline = Time.GetTicksMsec() + 15000;
                while ((_snap!.PlayerFocus!.Current.Length > 0) != expectedActive && Time.GetTicksMsec() < deadline)
                    yield return true;
                if ((_snap!.PlayerFocus!.Current.Length > 0) != expectedActive)
                    throw new InvalidOperationException("Focus action failed: " + caption);
                GD.Print("FOCUS accepted " + caption);
                Move(new Vector2(2, 76));
                for (int i = 0; i < 6; i++) yield return true;
                if (expectedActive) Save("Focus-active");
            }
            TogglePolitics();
            OpenDesk("Factories");
            for (int i = 0; i < 8; i++) yield return true;
            Save("Factories");
            _deskScroll.ScrollVertical = (int)_deskScroll.GetVScrollBar().MaxValue;
            for (int i = 0; i < 4; i++) yield return true;
            Save("Factories-end");
            GD.Print("FOCUS complete");
            yield break;
        }
        foreach (var mode in stills ? Array.Empty<MapMode>() : new[] { MapMode.Political, MapMode.Terrain })
        {
            SetMapMode(mode);
            for(int i=0;i<5;i++) yield return true;
            var samples=new List<double>();
            for(int i=0;i<60;i++)
            {
                var start=Time.GetTicksUsec();
                yield return true;
                samples.Add((Time.GetTicksUsec()-start)/1000.0);
            }
            samples.Sort();
            proc.Refresh();
            GD.Print($"SAMPLE {size} {mode} mean={samples.Average():F2} median={samples[30]:F2} p95={samples[56]:F2} rss={proc.WorkingSet64}");
            Save("Bench-"+mode);
        }
        if(OS.GetEnvironment("MERIDIAN_SESSION")=="sample")yield break;
        GD.Print($"SURVEY {_snap!.Date} loans={_snap.Finance?.Loans.Length} projects={_snap.Industry?.Projects.Length}");
        if (OS.GetEnvironment("MERIDIAN_TRENDS") == "1")
        {
            foreach (string option in new[] { "Decision pause", "Contact pause", "Crisis pause", "Battle results" })
                _off.Add(option);
            ConfigureDeskClock();
            _runner.Paused = true;
            for (int month = 0; month < 6; month++)
            {
                var start = _snap.Date;
                int days = DateTime.DaysInMonth(start.Year, start.Month) - start.Day + 1;
                var advance = _runner.AdvanceAsync(days);
                while (!advance.IsCompleted) yield return true;
                advance.GetAwaiter().GetResult();
                // Completion of AdvanceAsync precedes publication of its immutable snapshot.
                ulong deadline = Time.GetTicksMsec() + 30000;
                while (_runner.Snapshot.Date == start && Time.GetTicksMsec() < deadline)
                    yield return true;
                ApplySnapshot(_runner.Snapshot);
                if (_snap.Date.DayNumber != start.DayNumber + days)
                    throw new InvalidOperationException($"Trend survey needs six available campaign months ({start} + {days} reached {_snap.Date})");
            }
            CloseDesk();
            ToggleBudget();
            for (int i = 0; i < 5; i++) yield return true;
            Save("Trend-Budget");
            ToggleBudget();
            TogglePolitics();
            for (int i = 0; i < 5; i++) yield return true;
            Save("Trend-Politics");
            yield break;
        }
        bool accessible = OS.GetEnvironment("MERIDIAN_COLOURS") == "accessible";
        if (accessible) _map.UseAccessibleColours(true);
        foreach(var (mode,button) in _modeButtons)
        {
            SetMapMode(mode);
            for(int i=0;i<3;i++) yield return true;
            if (_veil.Visible || !_legend.IsVisibleInTree() || _legendRow.GetChildCount() == 0 ||
                button.Icon == null || !ScreenRect(_lowerStrip).Encloses(ScreenRect(button)))
                throw new InvalidOperationException($"Map key or control unavailable: {mode}");
            Save("Map-"+mode);
        }
        if (accessible) yield break;
        SetMapMode(MapMode.Political);
        foreach (var arrow in new[] { "›", "‹" })
        {
            var button = Controls(_topBar).OfType<Button>().Single(b => b.Text == arrow);
            Click(ScreenRect(button).GetCenter());
            for (int j=0;j<4;j++) yield return true;
            if (arrow == "›") Save("Indicators-next");
        }
        Move(new Vector2(2, 76));
        foreach(var (panel,toggle) in new (Control,Action)[]{
            (_budget,ToggleBudget),(_trade,ToggleTrade),(_tech,ToggleTech),(_energy,ToggleEnergy),
            (_corporations,ToggleCorporations),(_politics,TogglePolitics),(_military,ToggleMilitary),
            (_diplomacy,ToggleDiplomacy),(_ledger,ToggleLedger)})
        {
            toggle();
            yield return true;
            var tabs=Controls(panel).OfType<TabContainer>().FirstOrDefault();
            for(int i=0;i<(tabs?.GetTabCount()??1);i++)
            {
                if(tabs!=null)tabs.CurrentTab=i;
                for(int j=0;j<4;j++)yield return true;
                if(panel.Visible && ScreenRect(panel).Intersects(ScreenRect(_outliner)) && _outliner.Visible) GD.Print($"COVERS {panel.GetType().Name} {tabs?.GetTabTitle(i)}");
                GD.Print($"TAB {panel.GetType().Name} {i} {tabs?.GetTabTitle(i)} {ScreenRect(panel)}");
                Save(panel.GetType().Name+"-"+i);
                if (panel == _budget && Controls(panel).OfType<ScrollContainer>().FirstOrDefault() is {} form)
                {
                    form.ScrollVertical = (int)form.GetVScrollBar().MaxValue;
                    for (int j=0;j<3;j++) yield return true;
                    Save("Budget-end");
                    form.ScrollVertical = 0;
                }
            }
            toggle();
        }
        foreach(var name in new[]{"Briefing","Decisions","Investments","Battles","History","Settings","Factories","Readiness","Treasury"})
        {
            OpenDesk(name);
            for(int j=0;j<4;j++)yield return true;
            Save("Office-"+name);
            // Include the long sections below the fold when the campaign has activity.
            if (OS.GetEnvironment("MERIDIAN_FULL_TABLES") == "1" && ((name == "Treasury" && _snap?.Finance?.Maturities.Length > 0) ||
                (name == "Factories" && _snap?.Industry?.Projects.Length > 0)))
            {
                _deskScroll.ScrollVertical = (int)_deskScroll.GetVScrollBar().MaxValue;
                for (int j=0;j<4;j++) yield return true;
                Save("Office-"+name+"-end");
                _deskScroll.ScrollVertical = 0;
            }
        }
        foreach(var section in new[]{"Supply","Forces","Cabinet","Treasury","Build","Talks","Goals","Ages"})
        {
            WorldPage(section);
            for(int j=0;j<4;j++)yield return true;
            Save("World-"+section);
        }
        CloseDesk();
        foreach(string label in new[]{"Corporations","Resources","Blocs"})
        {
            if(!_ledger.Visible)ToggleLedger();
            var tab=Controls(_ledger).OfType<Button>().Single(x=>x.Text==label);
            var point=ScreenRect(tab).GetCenter();
            Move(point);yield return true;Click(point);
            for(int j=0;j<4;j++)yield return true;
            Save("Ledger-"+label);
        }
        ToggleLedger();
        OpenMenu();
        for(int j=0;j<6;j++)yield return true;
        Save("Menu");
        if (Controls(_menu).OfType<TabContainer>().FirstOrDefault() is {} settings)
        {
            settings.CurrentTab = 1;
            for (int i = 0; i < 5; i++) yield return true;
            Save("Menu-display");
        }
        GD.Print("SURVEY complete");
    }

    // --fixed-fps 60 fixes the input sequence, not the measured wall clock.
    private IEnumerator<bool> CameraProbe(string output)
    {
        Vector2 point = GetViewportRect().Size * new Vector2(.57f,.41f);
        Move(point);
        for (int i=0;i<5;i++) yield return true;
        void Save(string name)
        {
            using var pic=GetViewport().GetTexture().GetImage();
            pic.SavePng(output+"/"+name+".png");
        }
        void Wheel(MouseButton button) => Click(point,button);
        float initial = _camera.Zoom.X;
        foreach (var stage in new[]{"pan","zoom","settle"})
        {
            var times=new List<double>();
            float start=_camera.Zoom.X, previous=start, peak=0, drift=0;
            int steps=0;
            var anchor=_camera.Position+(point-GetViewportRect().Size/2)/start;
            ulong t=Time.GetTicksUsec();
            long alloc=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<32;i++)
            {
                if(stage=="pan") _camera.Position+=new Vector2(i<16?9:-9,2)/start;
                if(stage=="zoom" && i%2==0) Wheel(i<16?MouseButton.WheelUp:MouseButton.WheelDown);
                yield return true;
                var now=Time.GetTicksUsec();
                times.Add((now-t)/1000.0);
                t=now;
                float z=_camera.Zoom.X;
                if(z!=previous) steps++;
                peak=Math.Max(peak,Math.Abs(MathF.Log(z/previous)));
                previous=z;
                if(stage!="pan") drift=Math.Max(drift,((anchor-_camera.Position)*z-(point-GetViewportRect().Size/2)).Length());
            }
            long kb=(GC.GetAllocatedBytesForCurrentThread()-alloc)/1024;
            times.Sort();
            GD.Print($"CAMERA {stage} median={(times[15]+times[16])*.5:F1} p95={times[30]:F1} allocKB={kb} steps={steps} maxLogStep={peak:F4} driftPx={drift:F2} start={start:F3} end={previous:F3}");
            Save(stage);
            if (stage == "zoom" && (steps < 28 || peak > .095f || drift > 1f))
                throw new InvalidOperationException("Uneven wheel sequence or lost cursor anchor");
            if (stage == "settle" && (Math.Abs(previous - initial) > .001f || _zoomVelocity != 0))
                throw new InvalidOperationException("Wheel did not return to its starting scale");
        }
        foreach (var (button, limit) in new[] { (MouseButton.WheelUp, _maxZoom), (MouseButton.WheelDown, _minZoom) })
        {
            SetZoom(limit);
            Wheel(button);
            yield return true;
            if (_camera.Zoom.X != limit || _zoomGoal != limit) throw new InvalidOperationException("Zoom limit");
        }
        SetZoom(2);
        var mid = GetViewportRect().Size / 2;
        float width = _map.Geometry.Width;
        _camera.Position = new Vector2(6,_map.Geometry.Project(0,39).Y);
        foreach (int sign in new[]{1,-1})
        {
            Move(mid);
            yield return true;
            var drag = new Vector2(36 * sign,0);
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex=MouseButton.Middle, Pressed=true, Position=mid, GlobalPosition=mid });
            Input.ParseInputEvent(new InputEventMouseMotion { Position=mid+drag, GlobalPosition=mid+drag, Relative=drag, ButtonMask=MouseButtonMask.Middle });
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex=MouseButton.Middle, Pressed=false, Position=mid+drag, GlobalPosition=mid+drag });
            for (int i=0;i<4;i++) yield return true;
            if (Math.Abs(_camera.Position.X - (sign>0 ? width-12 : 6)) > .1f)
                throw new InvalidOperationException("Pacific drag mismatch " + _camera.Position);
            Save(sign > 0 ? "west" : "east");
        }
        _camera.Position = _map.Geometry.Project(10,45);
        SetZoom(2);
        var startX = _camera.Position.X;
        Input.ParseInputEvent(new InputEventKey { Keycode=Key.Right, Pressed=true });
        for (int i=0;i<10;i++) yield return true;
        Input.ParseInputEvent(new InputEventKey { Keycode=Key.Right, Pressed=false });
        for (int i=0;i<16;i++) yield return true;
        float distance = (_camera.Position.X-startX)*_camera.Zoom.X;
        GD.Print($"CAMERA keyboard travel={distance:F2} velocity={_panVelocity.Length():F2}");
        if (Math.Abs(distance - _panSpeed*10/60) > 1 || _panVelocity != Vector2.Zero)
            throw new InvalidOperationException("Keyboard pan did not settle");
        foreach (var mode in new[]{MapMode.Regions,MapMode.Continents,MapMode.Terrain,MapMode.Political})
        {
            _map.SetMode(mode);
            for (int i=0;i<3;i++) yield return true;
            Save(mode.ToString());
        }
        SetZoom(_minZoom);
        for (int i=0;i<4;i++) yield return true;
        Save("world");
        GD.Print("CAMERA done");
    }

    /// <summary>Prints every text that is cut off, every window that leaves the screen and every area that hides content to the side.</summary>
    private void AuditLayout(string page)
    {
        var screen=new Rect2(Vector2.Zero,GetViewportRect().Size).Grow(1);
        foreach(var c in Controls(this).Where(c=>c.IsVisibleInTree()))
        {
            var r=ScreenRect(c);
            if(c is Button { ClipText: true, Text.Length: >0 } b)
            {
                var box=b.GetThemeStylebox("normal");
                float room=b.Size.X-(box?.GetMinimumSize().X??0)+2;
                float need=b.GetThemeFont("font").GetStringSize(b.Text,HorizontalAlignment.Left,-1,b.GetThemeFontSize("font_size")).X;
                if(need>room) GD.Print($"CUT {page} | {b.Text.Trim()} | {need-room:F0} px");
            }
            if(c is Label { Text.Length: >0 } l && (l.ClipText || l.TextOverrunBehavior!=TextServer.OverrunBehavior.NoTrimming) && l.AutowrapMode==TextServer.AutowrapMode.Off)
            {
                float need=l.GetThemeFont("font").GetStringSize(l.Text,HorizontalAlignment.Left,-1,l.GetThemeFontSize("font_size")).X;
                if(need>l.Size.X+2) GD.Print($"CUT {page} | {l.Text.Trim()} | {need-l.Size.X:F0} px");
            }
            if(c is ScrollContainer s && s.GetHScrollBar().Visible && s.HorizontalScrollMode!=ScrollContainer.ScrollMode.Disabled) GD.Print($"SIDEWAYS {page} | {s.GetParent().GetType().Name} {r}");
            if (c is not PanelContainer || c == _topBar || c == _lowerStrip || c.GetParent() is Ui.Tooltips ||
                (c.GetParent() is not CanvasLayer && c != _desk)) continue;
            if (!screen.Encloses(r)) GD.Print($"OFFSCREEN {page} | {c.GetType().Name} {r}");
            foreach (var bar in new PanelContainer[] { _topBar, _lowerStrip })
                if (bar.IsVisibleInTree() && r.Intersects(ScreenRect(bar)))
                    GD.Print($"UNDERBAR {page} | {(bar == _topBar ? "top" : "bottom")} | {c.GetType().Name} {r}");
        }
    }

    private void ProbeClicks()
    {
        if (!_clickProbe || _frames < 40) return;
        var dir=OS.GetEnvironment("MERIDIAN_PLAY_DIR");
        var scenario=OS.GetEnvironment("MERIDIAN_SESSION");
        _probe ??= scenario == "camera" ? CameraProbe(dir) : scenario is "survey" or "sample" ? Survey(dir) : scenario!="" ? DeskPlay(dir,scenario=="war") : dir!="" ? PlaySession(dir) : Probe();
        try
        {
            if (!_probe.MoveNext()) { _clickProbe = false; CloseClient(); }
        }
        catch(Exception e) { _clickProbe=false; GD.PrintErr("PLAY failed " + e); GetTree().Quit(1); }
    }

    private static void ArrangeCrisis(Meridian.Sim.Simulation sim)
    {
        sim.State.PlayerNation=183;
        MilitaryActions.DeclareWar(sim,183,80,"none");
        Meridian.Sim.Affairs.WorldMarkets.Start(sim,0,183,true,true);
        Meridian.Sim.Trade.TradeModel.For(sim).Clear(sim,true);
    }

    private static void ArrangeBattle(Meridian.Sim.Simulation sim)
    {
        var s=sim.State;
        s.PlayerNation=183;
        MilitaryActions.DeclareWar(sim,183,136,"none");
        var catalog=MilitaryCatalog.For(sim.Content);
        foreach(int id in new[]{183,136})
        {
            var a=MilitaryActions.NewArmy(sim,id,3680);
            for(int i=0;i<7;i++) a.Units.Add(MilitaryActions.NewUnit(sim,s.Nation(id),catalog.Unit(i==0 && id==183?"armor":"infantry")));
            a.ArrivedDay=s.Clock.Date.DayNumber;
        }
        MilitaryModel.Touch(s);
        Combat.StartBattles(sim);
        Combat.Hour(sim,0);
    }

    private IEnumerator<bool> DeskPlay(string output,bool war)
    {
        void Save(string name) => GetViewport().GetTexture().GetImage().SavePng($"{output}/{name}.png");
        void Press(Key k)
        {
            foreach(bool down in new[]{true,false}) Input.ParseInputEvent(new InputEventKey{Keycode=k,Pressed=down});
        }
        IEnumerable<bool> Wait(int count=5) {for(int i=0;i<count;i++) yield return true;}
        Vector2 Screen(Vector2 pt) => GetViewport().GetCanvasTransform()*pt;
        void Check(bool value,string step)
        {
            GD.Print($"PLAY {step} = {value}   {_snap!.Date}   {_tab}");
            if(!value){Save("play-error-"+OS.GetEnvironment("MERIDIAN_SESSION"));throw new InvalidOperationException(step);}
        }
        IEnumerable<bool> Hit(string name)
        {
            var b=Controls(_veil.Visible ? _veil : this).OfType<Button>().FirstOrDefault(x=>x.IsVisibleInTree() && x.Text==name && !x.Disabled);
            Check(b!=null,"Reach "+name);
            if (_veil.Visible && _deskScroll.IsAncestorOf(b)) _deskScroll.EnsureControlVisible(b!);
            foreach(var f in Wait(2)) yield return f;
            var pt=ScreenRect(b!).GetCenter();
            Move(pt); yield return true;
            Click(pt);
            foreach(var f in Wait(5)) yield return f;
        }
        var scenario=OS.GetEnvironment("MERIDIAN_SESSION");
        IEnumerable<bool> DialogClick(Window window,Button button)
        {
            var pos=(Vector2)window.Position+ScreenRect(button).GetCenter();
            GD.Print($"PLAY {button.Text} in {window.Title} at {pos}");
            Move(pos);
            foreach(var f in Wait(2)) yield return f;
            Click(pos);
            foreach(var f in Wait(5)) yield return f;
        }
        if (scenario == "motion")
        {
            _off.UnionWith(new[]{"World news","Crisis pause","Contact pause","Decisions","Decision pause","Briefing","Battle results","Investment news"});
            ConfigureDeskClock();
            _map.SetGraphics(true,true,true,true,false,3);
            foreach(var f in Wait()) yield return f;
            Check(_snap!.Paused,"Campaign starts paused");
            double before = _map.MilitaryClock;
            Press(Key.Space);
            foreach(var f in Wait(9)) yield return f;
            Check(!_snap.Paused && _map.MilitaryClock > before,"Military clock advances");
            Press(Key.Space);
            foreach(var f in Wait()) yield return f;
            Check(_snap.Paused,"Space pauses");
            double frozen = _map.MilitaryClock;
            bool weather = _map.ShowWeather;
            Save("Frozen");
            Press(Key.F7);
            foreach(var f in Wait()) yield return f;
            Check(_map.ShowWeather!=weather && _map.MilitaryClock==frozen,"F7 redraw preserves pose");
            Save("Toggled");
            Press(Key.F7);
            foreach(var f in Wait()) yield return f;
            Check(_map.ShowWeather==weather && _map.MilitaryClock==frozen,"Restored weather keeps military time fixed");
            Press(Key.Space);
            foreach(var f in Wait(8)) yield return f;
            Check(!_snap.Paused && _map.MilitaryClock>frozen && _map.MilitaryClock-frozen<=.81,"Resume without catch-up");
            Save("Resumed");
            GD.Print("Military clock checks passed");
            yield break;
        }
        if (scenario == "join")
        {
            Check(_accounts.Count == 1 && _seat == 183, "Local January observation");
            var local = _accounts[0];
            Press(Key.F9);
            foreach (var f in Wait()) yield return f;
            Check(_join.Visible && _code.Secret && _code.Text == "", "Empty join dialog");
            Save("Join");
            _code.Text = OS.GetEnvironment("MERIDIAN_TEST_SEAT");
            foreach (var f in DialogClick(_join, _join.GetOkButton())) yield return f;
            for (int i=0; i<160 && _lastStatus==null; i++) yield return true;
            Check(_lastStatus?.Nation==183 && _code.Text == "", "Join resumed US seat");
            Check(_accounts.Count==1 && _accounts[0].Month==local.Month+1, "Host February excludes local January");
            foreach (var f in Wait()) yield return f;
            // Leaving a timed decision can open the pending monthly report.
            for (int i=0; i<4 && _veil.Visible; i++)
            {
                Save("Brief-"+i);
                Press(Key.Escape);
                foreach (var f in Wait()) yield return f;
            }
            Check(!_veil.Visible,"Return from hosted monthly report");
            Save("Host");
            bool Ready() => _lastStatus!.Seats.Single(x=>x.Id==183).Ready;
            foreach (bool vote in new[]{true,false})
            {
                Press(Key.Space);
                for (int i=0; i<80 && Ready()!=vote; i++) yield return true;
                Check(Ready()==vote, vote ? "Send ready" : "Withdraw ready");
                if (vote) Save("Ready");
            }
            Press(Key.F10);
            foreach (var f in Wait()) yield return f;
            Check(_menu.Visible && _saveButton.Disabled && _loadButton.Disabled && _observe.Disabled, "Local controls locked");
            Save("Locked");
            foreach (var f in DialogClick(_menu, _menu.GetOkButton())) yield return f;
            Press(Key.F9);
            foreach (var f in Wait()) yield return f;
            Check(_link==null && _parkedLocal==null && _accounts.Count==1 && _accounts[0]==local, "Local January restored");
            Save("Local");
            yield break;
        }
        if(scenario=="film")
        {
            // A continuous viewport capture. Drive the map with the same input as a player.
            int frame=0;
            void Record()
            {
                using var image=GetViewport().GetTexture().GetImage();
                image.SaveJpg($"{output}/clip-{frame++:D4}.jpg",0.93f);
            }
            var centre=GetViewportRect().Size/2;
            Move(centre);
            for(int i=0;i<16;i++){yield return true;Record();}
            var origin=centre;
            Input.ParseInputEvent(new InputEventMouseButton{ButtonIndex=MouseButton.Middle,Pressed=true,Position=origin,GlobalPosition=origin});
            for(int i=0;i<42;i++)
            {
                var target=centre+new Vector2(200,141)*(0.5f-0.5f*Mathf.Cos((i+1)*Mathf.Pi/42));
                Input.ParseInputEvent(new InputEventMouseMotion{Position=target,GlobalPosition=target,Relative=target-origin,ButtonMask=MouseButtonMask.Middle});
                origin=target;
                yield return true;
                Record();
            }
            Input.ParseInputEvent(new InputEventMouseButton{ButtonIndex=MouseButton.Middle,Pressed=false,Position=origin,GlobalPosition=origin});
            Press(Key.E);
            for(int i=0;i<22;i++){yield return true;Record();}
            Press(Key.Q);
            for(int i=0;i<8;i++){yield return true;Record();}
            foreach(var f in Hit("Factories")){yield return f;Record();}
            Check(_tab=="Factories","Film opens industry");
            for(int i=0;i<23;i++){yield return true;Record();}
            foreach(var f in Hit("Readiness")){yield return f;Record();}
            Check(_tab=="Readiness","Film opens readiness");
            for(int i=0;i<25;i++){yield return true;Record();}
            Press(Key.Escape);
            for(int i=0;i<16;i++){yield return true;Record();}
            GD.Print($"Recorded {frame} consecutive frames");
            yield break;
        }
        if(scenario=="directory")
        {
            foreach(var f in Hit("Find"))yield return f;
            Check(_directory.Visible,"Search is visible");
            _query.Text="mobilization";
            _query.EmitSignal(LineEdit.SignalName.TextChanged,_query.Text);
            foreach(var f in Wait())yield return f;
            Save("Find");
            var result=Controls(_directory).OfType<Button>().Single(b=>b.Text.Contains("Readiness"));
            foreach(var f in DialogClick(_directory,result))yield return f;
            Check(_tab=="Readiness","Search opens the correct department");
            Press(Key.Escape);
            foreach(var f in Wait())yield return f;
            foreach(var f in Hit("Intelligence"))yield return f;
            Check(_diplomacy.Visible && Controls(_diplomacy).OfType<TabContainer>().First().CurrentTab==6,"Direct intelligence route");
            Save("Intelligence");
            Press(Key.H);
            foreach(var f in Wait())yield return f;
            foreach(var f in Hit("Treasury"))yield return f;
            foreach(var f in Hit("Fiscal policy"))yield return f;
            Check(_tab=="World" && _section=="Treasury","Reserve and policy link");
            Save("Policy");
            yield break;
        }
        if(scenario=="pacific")
        {
            float width=_map.Geometry.Width;
            var mid=GetViewportRect().Size/2;
            SetZoom(2.15f*mid.X*2/width);
            _camera.Position=new Vector2(12/_camera.Zoom.X,_map.Geometry.Project(0,39).Y);
            foreach(var f in Wait(8)) yield return f;
            Save("40-Pacific");
            foreach(int sign in new[]{1,-1})
            {
                var delta=new Vector2(36*sign,0);
                Move(mid); yield return true;
                Input.ParseInputEvent(new InputEventMouseButton{ButtonIndex=MouseButton.Middle,Pressed=true,Position=mid,GlobalPosition=mid});
                Input.ParseInputEvent(new InputEventMouseMotion{Position=mid+delta,GlobalPosition=mid+delta,Relative=delta,ButtonMask=MouseButtonMask.Middle});
                Input.ParseInputEvent(new InputEventMouseButton{ButtonIndex=MouseButton.Middle,Pressed=false,Position=mid+delta,GlobalPosition=mid+delta});
                foreach(var f in Wait(6)) yield return f;
                Check(sign>0?_camera.Position.X>width*0.9f:_camera.Position.X<width*0.1f,"Cross date line "+sign);
                Save(sign>0?"41-West":"42-East");
            }
            // Pick inland Siberia on the copy to the left of x=0.
            var world=_map.Geometry.Project(143,61);
            int expected=_map.ProvinceAt(world);
            var cursor=Screen(world-new Vector2(width,0));
            Move(cursor);
            foreach(var f in Wait(6)) yield return f;
            Check(expected>0 && _map.Hovered==expected,"Hover repeated land");
            Click(cursor);
            foreach(var f in Wait(6)) yield return f;
            Check(_selected==expected,"Select repeated land");
            Save("43-PacificSelection");
            yield break;
        }
        if(scenario=="persistence")
        {
            if(_savedSeat!=0)
            {
                Check(_snap!.PlayerNation==_savedSeat && _snap.Finance?.BankMode=="manual","Loaded seat and manual bank policy");
                Press(Key.F4);
                foreach(var f in Wait(8)) yield return f;
                foreach(var f in Hit("Treasury")) yield return f;
                Check(_accounts.Count>=2 && _accounts[0].Month==1999*12,"Restored January economic trends");
                foreach(var f in Hit("Economic trends")) yield return f;
                Check(_realEconomy,"Compare GDP, population, jobs and output");
                Save("Reloaded");
                var chart=Controls(_page).First(c=>c.GetType()==typeof(Control) && c.CustomMinimumSize.Y==60);
                var box=ScreenRect(chart);
                Move(new Vector2(box.End.X-5,box.GetCenter().Y));
                foreach (var f in Wait(7)) yield return f;
                Check(chart.TooltipText.Contains("Previous month"),"February chart has January comparison");
                Save("Compare");
                var transfer=Controls(_page).OfType<Button>().FirstOrDefault(b=>b.Text=="Transfer");
                if (transfer!=null && !transfer.Disabled)
                {
                    Check(transfer.TooltipText.Contains("→"),"Tax preview shows both shares");
                    _deskScroll.EnsureControlVisible(transfer);
                    foreach (var f in Wait(4)) yield return f;
                    Move(ScreenRect(transfer).GetCenter());
                    foreach (var f in Wait(7)) yield return f;
                    Save("Shares");
                }
                yield break;
            }
            Press(Key.Space);
            for(int i=0;i<180 && _tab!="Decisions";i++) yield return true;
            foreach(var f in Wait()) yield return f;
            Check(_accounts.Count>=2 && _tab=="Decisions","Record second observation");
            foreach(var f in Hit("Choose 1")) yield return f;
            foreach(var f in Hit("Treasury")) yield return f;
            foreach(var f in Hit("Set manual %")) yield return f;
            Check(_snap!.Finance?.BankMode=="manual","Changed bank before saving");
            Press(Key.Escape);
            foreach(var f in Wait()) yield return f;
            Press(Key.F10);
            foreach(var f in Wait(8)) yield return f;
            Check(_menu.Visible && !System.IO.File.Exists(SavePath(0)),"Empty isolated save slot");
            foreach(var f in DialogClick(_menu,_saveButton)) yield return f;
            foreach(var f in Wait()) yield return f;
            for(int i=0;i<300 && _busy;i++) yield return true;
            Check(!_busy && !_loadButton.Disabled && System.IO.File.Exists(SavePath(0)),"Save completed");
            Check(ReadHistory(SavePath(0))?.Months.Length>=2,"Chart file matches saved campaign");
            Save("Saved");
            foreach(var f in DialogClick(_menu,_loadButton)) yield return f;
            foreach(var f in Wait()) yield return f;
            Check(_confirm.Visible,"Confirm reload");
            _savedSeat=_seat;
            foreach(var f in DialogClick(_confirm,_confirm.GetOkButton())) yield return f;
            foreach(var f in Wait(400)) yield return f;
            Check(false,"Load failed to replace scene");
            yield break;
        }
        if(scenario=="presets")
        {
            _camera.Position=_map.ProvinceCentre(_snap!.Nation(_seat).Capital);
            SetZoom(9);
            foreach(var f in Wait())yield return f;
            for(int level=0;level<4;level++)
            {
                Press(Key.F10);
                foreach(var f in Wait())yield return f;
                _resolution.Select(2);
                _quality.Select(level);
                _quality.EmitSignal(OptionButton.SignalName.ItemSelected,(long)level);
                if(level==3)_models.Select(3);
                var apply=Controls(_menu).OfType<Button>().First(b=>b.Text=="Apply settings");
                foreach(var f in DialogClick(_menu,apply))yield return f;
                foreach(var f in Wait())yield return f;
                Check(_map.ShowUnitModels==(level>0) && _map.AnimateUnits==(level>=2)
                    && _map.ShowCities==(level>0) && _map.ShowWeather==(level>=2),"Apply preset "+level);
                foreach(var f in DialogClick(_menu,_menu.GetOkButton()))yield return f;
                foreach(var f in Wait(8))yield return f;
                Check(!_menu.Visible,"Return from graphics");
                Save("Preset-"+level);
            }
            yield break;
        }
        if(scenario=="sortie")
        {
            Press(Key.F);
            foreach(var f in Wait())yield return f;
            var tax=Controls(_budget).OfType<HSlider>().First();
            var oldRate=tax.Value;
            var ratePoint=ScreenRect(tax).GetCenter()+Vector2.Right*ScreenRect(tax).Size.X*0.16f;
            Move(ratePoint);yield return true;Click(ratePoint);
            foreach(var f in Wait(10))yield return f;
            Check(Math.Abs(_snap!.PlayerEconomy!.Sliders.First(x=>x.Key=="tax").Value-oldRate)>0.0001,"Tax slider changed national rate");
            Save("Tax-policy");
            Press(Key.F);yield return true;
            Press(Key.G);
            foreach(var f in Wait(7))yield return f;
            var tabs=Controls(_military).OfType<TabContainer>().First().GetTabBar();
            IEnumerable<bool> SelectPage(int index)
            {
                var pos=tabs.GetGlobalTransformWithCanvas()*tabs.GetTabRect(index).GetCenter();
                Move(pos);yield return true;Click(pos);
                foreach(var f in Wait()) yield return f;
                Check(tabs.CurrentTab==index,"Selected service tab "+index);
            }
            IEnumerable<bool> Order(string label)
            {
                var option=Controls(_military).OfType<Button>().First(b=>b.IsVisibleInTree() && b.Text==label && !b.Disabled);
                for(Node? parent=option.GetParent();parent!=null;parent=parent.GetParent())
                    if(parent is ScrollContainer sc)sc.EnsureControlVisible(option);
                foreach(var f in Wait(2)) yield return f;
                var pos=ScreenRect(option).GetCenter();
                Move(pos);yield return true;Click(pos);
                foreach(var f in Wait(8))yield return f;
            }
            foreach(var f in SelectPage(1))yield return f;
            int initial=_snap.PlayerMilitary!.Training.Length;
            foreach(var f in Order("+1"))yield return f;
            Check(_snap.PlayerMilitary!.Training.Length==initial+1,"Recruit a ground unit");
            Save("Recruit");
            foreach(var f in SelectPage(7))yield return f;
            foreach(var f in Order("Select"))yield return f;
            Check(_wing>0,"Select a wing");
            // The opening US fighter wing is already on air superiority over its home region.
            if(_snap.PlayerMilitary!.Air!.Wings.First(w=>w.Id==_wing).Mission!="none")
            {
                foreach(var f in Order("At base"))yield return f;
                Check(_snap.PlayerMilitary!.Air!.Wings.First(w=>w.Id==_wing).Mission=="none","Stand down opening patrol");
            }
            Press(Key.G);
            _camera.Position=_map.ProvinceCentre(_snap.Nation(_seat).Capital);
            SetZoom(6);
            foreach(var f in Wait())yield return f;
            var aim=Screen(_camera.Position);
            Move(aim);yield return true;Click(aim,MouseButton.Right);
            foreach(var f in Wait())yield return f;
            Save("Air-target");
            foreach(var f in Order("Fly"))yield return f;
            Check(_snap.PlayerMilitary!.Air!.Wings.Any(w=>w.Id==_wing && w.Mission!="none" && w.Region>0),"Wing assigned to air region");
            Save("Air-mission");
            yield break;
        }
        if(scenario=="lift")
        {
            int us=_snap!.PlayerNation;
            _camera.Position=_map.ProvinceCentre(_snap.Nation(us).Capital);
            foreach(var f in Wait(8)) yield return f;
            var start=_map.UnitPositions(us).Where(u=>!u.Fleet).OrderBy(u=>u.Pos.DistanceTo(_camera.Position)).First();
            var point=Screen(start.Pos);
            Move(point);yield return true;Click(point);
            foreach(var f in Wait()) yield return f;
            if(_map.StackOpen)
            {
                var member=_map.UnitPositions(us).Last(u=>!u.Fleet && Screen(u.Pos).DistanceTo(point)<180);
                point=Screen(member.Pos);
                Move(point);yield return true;Click(point);
                foreach(var f in Wait()) yield return f;
            }
            Check(_army!=0,"Select ground force");
            int selected=_army;
            for(int split=0;split<5;split++)
            {
                var army=_snap.PlayerMilitary!.Armies.First(a=>a.Id==selected);
                var ships=_snap.PlayerMilitary.Navy!;
                GD.Print($"PLAY embarking {army.Units} units, capacity {ships.Capacity-ships.CapacityUsed}");
                if(army.Units<=ships.Capacity-ships.CapacityUsed || army.Units<=1) break;
                Issue(new SplitArmyCommand{Nation=us,Army=selected});
                foreach(var f in Wait(6)) yield return f;
            }
            var hawaii=_map.Geometry.Project(-157.86,21.31);
            var island=_mapData.Provinces.Where(p=>_snap.ProvinceOwner[p.Id-1]==us && p.Lon < -150 && p.Lat<30)
                .OrderBy(p=>_map.ProvinceCentre(p.Id).DistanceTo(hawaii)).First();
            _camera.Position=_map.ProvinceCentre(island.Id);
            foreach(var f in Wait(8)) yield return f;
            point=Screen(_map.ProvinceCentre(island.Id));
            Move(point);
            foreach(var f in Wait(8)) yield return f;
            GD.Print("PLAY overseas preview "+_orderTip);
            Save("Lift");
            Click(point,MouseButton.Right);
            foreach(var f in Wait(12)) yield return f;
            var force=_snap.PlayerMilitary!.Armies.First(a=>a.Id==selected);
            GD.Print($"PLAY lift {force.Destination} island {island.Id} sea {force.AtSea}");
            Check(force.Destination!=0 || force.AtSea,"Accepted overseas order");
            Save("Deployed");
            yield break;
        }
        if(scenario is "treaty" or "armistice" or "china")
        {
            Press(Key.G);
            foreach(var f in Wait(8)) yield return f;
            var tabs=Controls(_military).OfType<TabContainer>().First().GetTabBar();
            IEnumerable<bool> Page(int index)
            {
                var pos=tabs.GetGlobalTransformWithCanvas()*tabs.GetTabRect(index).GetCenter();
                Move(pos); yield return true; Click(pos);
                foreach(var f in Wait()) yield return f;
                Check(tabs.CurrentTab==index,"Military page "+index);
            }
            if(scenario is "treaty" or "china")
            {
                foreach(var f in Page(4)) yield return f;
                if(scenario=="china")
                {
                    var search=Controls(_military).OfType<LineEdit>().First(b=>b.IsVisibleInTree() && b.PlaceholderText.StartsWith("Search countries"));
                    search.Text="China";
                    search.EmitSignal(LineEdit.SignalName.TextChanged,search.Text);
                    foreach(var f in Wait())yield return f;
                    Save("China-search");
                }
                var declare=Controls(_military).OfType<Button>().First(b=>b.IsVisibleInTree() && b.Text.StartsWith("Declare: ") && !b.Disabled);
                foreach(var f in Hit(declare.Text)) yield return f;
                var confirm=GetChildren().OfType<ConfirmationDialog>().First(d=>d.Visible);
                Save("Declare");
                foreach(var f in DialogClick(confirm,confirm.GetOkButton())) yield return f;
                foreach(var f in Wait(10)) yield return f;
                Check(_snap!.PlayerMilitary!.Wars.Length>0,"Declared war");
            }
            if(scenario=="china")
            {
                int china=Enumerable.Range(1,_mapData.Countries.Count).Single(i=>_mapData.Country(i).RealRef=="CHN");
                Check(_snap!.PlayerMilitary!.Wars.Any(w=>w.Enemies.Contains(china)),"China confirmed as belligerent");
                Press(Key.G);
                foreach(var f in Wait())yield return f;
                _camera.Position=_map.Geometry.Project(179,36);
                SetZoom(2.25f*GetViewportRect().Size.X/_map.Geometry.Width);
                foreach(var f in Wait(6))yield return f;
                Save("Pacific-conflict");
                Press(Key.X);
                foreach(var f in Wait(6))yield return f;
                Save("Pacific-trade");
                if (_trade.Visible) Press(Key.X);
                foreach(var f in Wait()) yield return f;
                Check(!_trade.Visible,"Return to the map from Trade");
                // Select a real US contact. Give the order on the adjacent copy of the Pacific.
                Press(Key.Q);
                int captain=_snap.PlayerNation;
                var ocean=_map.Geometry.Project(-155,32);
                SetZoom(6);
                foreach(var f in Wait())yield return f;
                var ship=_map.UnitPositions(captain).Where(u=>u.Fleet).OrderBy(u=>u.Pos.DistanceTo(ocean)).First();
                _camera.Position=ship.Pos;
                foreach(var f in Wait())yield return f;
                for(int attempt=0;attempt<2 && _fleet==0;attempt++)
                {
                    var marker=_map.UnitPositions(captain).First(u=>u.Fleet && u.Id==ship.Id);
                    var markerScreen=Screen(marker.Pos);
                    Move(markerScreen);yield return true;
                    Click(markerScreen);
                    foreach(var f in Wait())yield return f;
                }
                Check(_fleet==ship.Id,"Selected US fleet on map");
                Save("Fleet-selected");
                if(_military.Visible) Press(Key.G);
                var widthPacific=_map.Geometry.Width;
                var boundary=_map.Geometry.Project(164,32);
                Check(_map.SeaZoneAt(boundary)>0,"Shared Pacific edge is selectable");
                // Give the actual order inside the zone, since mouse pixels round to integers.
                var seaTarget=_map.Geometry.Project(165.413,33.192);
                int targetZone=_map.SeaZoneAt(seaTarget);
                Check(targetZone>0,"Locate western Pacific sea zone");
                _camera.Position=_map.Geometry.Project(-178,32);
                SetZoom(4f*GetViewportRect().Size.X/widthPacific);
                foreach(var f in Wait())yield return f;
                var sail=Screen(seaTarget-Vector2.Right*widthPacific);
                Move(sail);
                foreach(var f in Wait(9))yield return f;
                GD.Print($"PLAY sail {_fleet} to {targetZone} preview {_orderTip}");
                Save("Sail-preview");
                Click(sail,MouseButton.Right);
                foreach(var f in Wait(10))yield return f;
                var course=_snap.PlayerMilitary!.Navy!.Fleets.First(s=>s.Id==ship.Id).Path;
                Check(course.Contains(targetZone),"Fleet order to repeated Pacific sea zone");
                Save("Sail-order");
                _off.UnionWith(new[]{"World news","Crisis pause","Contact pause","Decisions","Decision pause","Briefing","Battle results","Investment news"});
                ConfigureDeskClock();
                var firstZone=_snap.PlayerMilitary.Navy.Fleets.First(f=>f.Id==ship.Id).Zone;
                var track=course.Prepend(firstZone).ToArray();
                GD.Print("PASSAGE planned "+string.Join(" ",track.Select(i=>$"{i}({_mapData.SeaZone(i).Lon:F1})")));
                bool crossed=false,arrived=false;
                int prior=firstZone;
                SetZoom(6);
                _camera.Position=_map.ZoneCentre(prior);
                foreach(var f in Wait(4))yield return f;
                Move(new Vector2(120,100));
                Press(Key.Space);
                for(int i=0;i<140;i++)
                {
                    yield return true;
                    var fleet=_snap!.PlayerMilitary!.Navy!.Fleets.FirstOrDefault(f=>f.Id==ship.Id);
                    if(fleet==null)break;
                    var marker=_map.UnitPositions(captain).FirstOrDefault(u=>u.Fleet && u.Id==ship.Id);
                    if(marker.Id!=0)
                    {
                        _camera.Position=new Vector2(Mathf.PosMod(marker.Pos.X,widthPacific),marker.Pos.Y);
                        if(i==3 || i==8 || i==13)Save("Voyage-"+i);
                    }
                    if(prior!=fleet.Zone)
                    {
                        var a=_mapData.SeaZone(prior).Lon;
                        var b=_mapData.SeaZone(fleet.Zone).Lon;
                        GD.Print($"PASSAGE {_snap.Date} ship {ship.Id} from {prior} ({a:F1}) to {fleet.Zone} ({b:F1})");
                        if(Math.Abs(a-b)>180)
                        {
                            crossed=true;
                            Save("Crossing");
                            if(marker.Id!=0)
                                Check(_map.FleetAt(marker.Pos+Vector2.Right*widthPacific,captain)==ship.Id,"Same moving fleet on adjacent world");
                        }
                        prior=fleet.Zone;
                    }
                    if(fleet.Zone==targetZone){arrived=true;break;}
                }
                if(!_runner.Paused)Press(Key.Space);
                foreach(var f in Wait())yield return f;
                Save("Sail-moving");
                Check(_runner.TicksRun>0,"Advance after naval order");
                GD.Print($"PASSAGE observed crossing {crossed} arrival {arrived}");
                yield break;
            }
            foreach(var f in Page(3)) yield return f;
            var white=Controls(_military).OfType<Button>().First(b=>b.IsVisibleInTree() && b.Text=="White peace");
            for(Node? parent=white.GetParent();parent!=null;parent=parent.GetParent())
                if(parent is ScrollContainer sc) sc.EnsureControlVisible(white);
            foreach(var f in Wait()) yield return f;
            Save("Terms");
            foreach(var f in Hit("White peace")) yield return f;
            if(scenario=="armistice")
                Check(_snap!.PlayerMilitary!.Wars.Length==0,"Conclude white peace with exhausted opponent");
            else
                Check(_snap!.PlayerMilitary!.Wars.Length>0 && _snap.MilitaryWorld!.Events.Any(e=>e.Contains("refuses")),"Fresh opponent refuses immediate white peace");
            Save(scenario=="armistice"?"Peace":"Refusal");
            yield break;
        }
        if(scenario=="production")
        {
            GD.Print($"COUNTRY {_seat} {_snap!.Nation(_seat).Name}");
            foreach(var f in Wait(8)) yield return f;
            Press(Key.F4);
            foreach(var f in Wait(7)) yield return f;
            if(_tab!="Briefing") foreach(var f in Hit("Briefing")) yield return f;
            foreach(var f in Hit("Factories")) yield return f;
            Check(_snap!.Industry!=null && _snap.Logistics!=null && _snap.Finance!=null,"National accounts for "+_seat);
            var d=_snap.Industry!;
            var plant=d.Industries.FirstOrDefault(x=>x.Equipment!="" && d.Quotes.Any(q=>q.Industry==x.Id && q.Problem==null));
            if(plant!=null)
            {
                foreach(var f in Hit($"{plant.Name}   {plant.Fill:P0}")) yield return f;
                var quote=d.Quotes.First(q=>q.Industry==plant.Id && q.Problem==null);
                foreach(var f in Hit($"Build +{NationalMoney(quote.Capacity)}")) yield return f;
                for(int i=0;i<100 && _snap.Industry!.Projects.Length==d.Projects.Length;i++) yield return true;
                Check(_snap.Industry!.Projects.Any(p=>p.Public && p.Industry==plant.Id),"Fund equipment plant");
            }
            else Check(_seat!=183,"US equipment plant available");
            Save($"Industry-{_seat}");
            foreach(var f in Hit("Readiness")) yield return f;
            var option=_snap.Logistics!.Options.FirstOrDefault(o=>o.Problem==null);
            if(option!=null)
            {
            foreach(var f in Hit(option.Name)) yield return f;
            for(int i=0;i<100 && _snap.Logistics!.Level!=option.Level;i++) yield return true;
            Check(_snap.Logistics!.Level==option.Level,"Change mobilization");
            }
            else Check(_seat!=183 && _seat!=80 && _seat!=56,"No legal mobilization option in this country");
            Save($"Supply-{_seat}");
            foreach(var f in Hit("Treasury")) yield return f;
            foreach(var f in Hit("Set manual %")) yield return f;
            for(int i=0;i<100 && _snap.Finance!.BankMode!="manual";i++) yield return true;
            Check(_snap.Finance!.BankMode=="manual","Take control of policy rate");
            Save($"Treasury-{_seat}");
            yield break;
        }
        if(OS.GetEnvironment("MERIDIAN_SESSION")=="iran")
        {
            _camera.Position=_map.ProvinceCentre(1997);
            foreach(var f in Wait())yield return f;
            foreach(var f in Hit("World  F2"))yield return f;
            Check(_seat==80 && _tab=="World","Iran reviews war risks");
            foreach(var f in Hit("Suspend exports"))yield return f;
            Check(_snap!.Strategy!.Crises.Any(x=>x.Embargo && !x.Closed),"Embargo without closing strait");
            foreach(var f in Hit("Close passage"))yield return f;
            Check(_snap.Strategy.Crises.Any(x=>x.Closed && x.Embargo),"Order Hormuz closure");
            Save("36-Iran");
            foreach(var f in Hit("Restore access"))yield return f;
            Check(_snap.Strategy.Crises.Any(x=>!x.Closed && x.Easing),"Restore shipping");
            Save("37-Recovery");
            Press(Key.Escape);
            foreach(var f in Wait())yield return f;
            yield break;
        }
        if(OS.GetEnvironment("MERIDIAN_SESSION")=="crisis")
        {
            _camera.Position=_map.ProvinceCentre(1997);
            foreach(var f in Wait(6))yield return f;
            Save("29-Hormuz");
            Press(Key.F2);
            foreach(var f in Wait(7))yield return f;
            Check(_tab=="World" && _snap!.Strategy!.Crises.Any(x=>x.Closed && x.Embargo),"Closed passage and export cutoff");
            Save("30-Crisis");
            foreach(var f in Hit("Release reserves"))yield return f;
            foreach(var f in Wait(4))yield return f;
            Check(_snap!.Strategy!.Crises[0].Status=="release","Authorize oil reserve release");
            foreach(var f in Hit("Join summit"))yield return f;
            Check(_snap!.Strategy!.Crises[0].Votes==1,"Summit participation");
            foreach(var f in Hit("Forces"))yield return f;
            foreach(var f in Hit("Press attack"))yield return f;
            Check(_snap!.Strategy!.Command.Posture==1,"Change posture");
            Save("31-Forces");
            foreach(var f in Hit("Cabinet"))yield return f;
            foreach(var f in Hit("Appoint   ·   8 influence"))yield return f;
            Check(_snap!.Strategy!.State.Minister!="Vacant","Appoint minister");
            Save("32-Council");
            foreach(var f in Hit("Build"))yield return f;
            Save("33-Development");
            foreach(var f in Hit("Fiscal policy"))yield return f;
            Save("34-Accounts");
            foreach(var f in Hit("Goals"))yield return f;
            foreach(var f in Hit("Pledge"))yield return f;
            Check(_snap!.Strategy!.State.Promise!="","Set national goal");
            Save("35-Commitment");
            Press(Key.Escape);
            foreach(var f in Wait())yield return f;
            Check(!_veil.Visible,"Return to map");
            yield break;
        }
        if (!war)
        {
            _camera.Position=_map.ProvinceCentre(489);
            foreach(var f in Wait()) yield return f;
            var pt=Screen(_map.ProvinceCentre(489));
            Move(pt);yield return true;Click(pt);
            foreach(var f in Wait()) yield return f;
            Check(_selected==489,"Select Passos");
            foreach(var f in Hit("Explore investments")) yield return f;
            Save("19-Brazil");
            foreach(var f in Hit("Review bid")) yield return f;
            Save("20-Options");
            foreach(var f in Hit("Submit 1")) yield return f;
            foreach(var f in Wait(6)) yield return f;
            Check(_snap!.Cabinet!.Portfolio.Any(x=>x.Company=="Quantra Systems" && x.Place.Contains("Passos")),"Guarantee Passos");
            Save("21-Project");
            foreach(var f in Hit("Close   ×")) yield return f;
            Press(Key.Space);
            for(int i=0;i<180 && _tab!="Decisions";i++) yield return true;
            foreach(var f in Wait()) yield return f;
            Check(_snap.Paused && _tab=="Decisions" && _snap.Date.DayNumber==_snap.Cabinet!.Day,"Decision paused on issue date");
            Save("22-Decision");
            foreach(var f in Hit("Choose 1")) yield return f;
            Check(_snap.Cabinet!.Pending==null && _tab=="Briefing","Decision and briefing");
            Save("23-Briefing");
            foreach(var ministry in new[]{"Factories","Readiness","Treasury","Briefing"})
            {
                foreach(var f in Hit(ministry)) yield return f;
                Check(_tab==ministry && _page.GetChildCount()>1,"Inspect "+ministry);
                Save("23-"+ministry);
            }
            foreach(var f in Hit("Economy")) yield return f;
            Check(_budget.Visible,"Open accounts");
            Press(Key.F);yield return true;
            Press(Key.F4);
            foreach(var f in Wait()) yield return f;
            foreach(var f in Hit("Settings")) yield return f;
            Save("24-Settings");
            foreach(var f in Hit("History")) yield return f;
            Check(_tab=="History","History tab");
            Save("25-Archive");
        }
        else
        {
            // Start the battle fixture with a relief force selected. Hover, then open the contact.
            SelectArmy(_snap!.PlayerMilitary!.Armies.First(a=>!a.InBattle && !a.AtSea && a.Location>0).Id,inspect:true);
            var tile=_map.ProvinceCentre(3680);
            _camera.Position=tile;
            foreach(var f in Wait()) yield return f;
            var pt=Screen(tile);
            Move(pt);yield return true;
            foreach(var f in Wait(10)) yield return f;
            GD.Print($"PLAY hovered {_map.Hovered}, forecast {_orderTip}");
            Check(_orderTip?.Contains("FORECAST")==true,"Hover relief forecast");
            Save("26-Field");
            Click(pt);
            foreach(var f in Wait(8)) yield return f;
            Check(_tab=="Battles","Click field");
            Save("27-Battle");
            foreach(var f in Hit("Reinforce")) yield return f;
            var unit=Controls(_page).OfType<Button>().FirstOrDefault(b=>b.Text.EndsWith(" units"));
            Check(unit!=null,"Find reinforcement");
            foreach(var f in Hit(unit!.Text)) yield return f;
            Check(_snap!.PlayerMilitary!.Armies.Any(a=>a.Destination==3680),"Reinforcement dispatched");
            foreach(var f in Hit("Withdraw")) yield return f;
            foreach(var f in Hit("Confirm withdrawal")) yield return f;
            Check(_tab=="History" && _snap.Cabinet!.News.Any(x=>x.Category=="Battle"),"Read battle outcome");
            Save("28-Outcome");
        }
    }

    private IEnumerator<bool> PlaySession(string output)
    {
        void Save(string name) => GetViewport().GetTexture().GetImage().SavePng($"{output}/{name}.png");
        void Press(Key key)
        {
            foreach (bool down in new[]{ true, false })
                Input.ParseInputEvent(new InputEventKey { Keycode = key, Pressed = down });
        }
        Vector2 Screen(Vector2 world) => GetViewport().GetCanvasTransform() * world;
        int me = _snap!.PlayerNation;
        var home = _snap.Nation(me).Capital;
        _camera.Position = _map.ProvinceCentre(home);
        for(int i=0;i<4;i++) yield return true;
        Save("14-home");
        var start = _map.UnitPositions(me).Where(u=>!u.Fleet).OrderBy(u=>u.Pos.DistanceTo(_camera.Position)).First();
        var point = Screen(start.Pos);
        Move(point); yield return true;
        Click(point); yield return true; yield return true;
        Save("15-stack");
        GD.Print($"PLAY initial stack={_map.StackOpen} army={_army} province={_selected}");
        var member = _map.UnitPositions(me).Last(u=>!u.Fleet && Screen(u.Pos).DistanceTo(point)<180);
        if (_map.StackOpen)
        {
            point = Screen(member.Pos);
            Move(point); yield return true;
            Click(point); yield return true; yield return true;
            GD.Print($"PLAY member expected={member.Id} actual={_army} province={_selected}");
            Save("16-member");
        }
        if (_army != member.Id) { GD.PrintErr("PLAY stack selection failed"); GetTree().Quit(1); yield return true; yield break; }
        var foreign = _snap.Nation(136).Capital;
        _camera.Position = _map.ProvinceCentre(foreign);
        for(int i=0;i<4;i++) yield return true;
        Move(Screen(_map.ProvinceCentre(foreign)));
        for(int i=0;i<8;i++) yield return true;
        GD.Print($"PLAY Peru preview={_orderTip} target={_map.Hovered}");
        Save("16-Peru-order");
        var target = _mapData.Provinces.Where(p=>_snap.ProvinceOwner[p.Id-1]==me && p.Id!=home)
            .OrderBy(p=>_map.ProvinceCentre(p.Id).DistanceTo(_map.ProvinceCentre(home))).First();
        _camera.Position = _map.ProvinceCentre(target.Id);
        for(int i=0;i<4;i++) yield return true;
        point = Screen(_map.ProvinceCentre(target.Id));
        Move(point); yield return true;
        for(int i=0;i<5;i++) yield return true;
        GD.Print($"PLAY preview={_orderTip} target={_map.Hovered}");
        Click(point,MouseButton.Right); yield return true;
        Press(Key.Space);
        for(int i=0;i<24;i++) yield return true;
        Press(Key.Space); yield return true;
        var a = _snap!.PlayerMilitary!.Armies.FirstOrDefault(x=>x.Id==_army);
        GD.Print($"PLAY ordered={target.Name} at={a?.LocationName} goal={a?.DestinationName} ticks={_runner.TicksRun}");
        Save("17-move");
        if (a == null || (a.Location != target.Id && a.Destination != target.Id))
        {
            GD.PrintErr("PLAY movement failed"); GetTree().Quit(1); yield return true; yield break;
        }
        Press(Key.Escape); yield return true;
        foreach(var k in new[]{Key.F,Key.K,Key.Semicolon,Key.I,Key.G})
        {
            Press(k); yield return true; yield return true; yield return true;
            Save($"18-{k}");
            Press(k); yield return true;
        }
    }

    private IEnumerator<bool> Probe()
    {
        var vp = GetViewport();
        var size = vp.GetVisibleRect().Size;
        Vector2 World(Vector2 screen) => vp.GetCanvasTransform().AffineInverse() * screen;
        Vector2 Screen(Vector2 world) => vp.GetCanvasTransform() * world;
        bool OverUi(Vector2 screen) => Controls(GetTree().Root).Any(c => c.IsVisibleInTree() && c.MouseFilter == Control.MouseFilterEnum.Stop && c is not ColorRect && ScreenRect(c).HasPoint(screen) && c.GetViewport() == vp);

        var group=OS.GetEnvironment("MERIDIAN_PANEL_SET");
        int ok=0,fail=0,uok=0,ufail=0;
        if(group is "" or "reach-map")
        {
        // Exercise the content callbacks and the real delayed hover panel in every mode.
        var original = _map.Mode;
        int tips = 0;
        var sample = _mapData.Provinces.First(p => _snap!.ProvinceOwner[p.Id - 1] > 0);
        foreach (var mode in Enum.GetValues<MapMode>())
        {
            _map.SetMode(mode);
            var button = _modeButtons[mode];
            if (button.GetParent().GetParent() is ScrollContainer strip) strip.EnsureControlVisible(button);
            yield return true;
            Move(ScreenRect(button).GetCenter());
            yield return true;
            ulong until = Time.GetTicksMsec() + (ulong)(_defs.GetDouble("client.tooltip_delay_s") * 1000) + 500;
            bool Shown() => Ui.Tooltips.VisibleText?.StartsWith($"{mode} map mode", StringComparison.Ordinal) == true;
            for (int frame=0; !Shown() && (frame<5 || Time.GetTicksMsec()<until); frame++) yield return true;
            if (Shown() && MapTooltip(sample.Id)?.Text?.Contains(sample.Name) == true) tips++;
            else GD.Print($"PROBE tooltip FAIL {mode}, button {Shown()}, text {MapTooltip(sample.Id)?.Text}");
        }
        GD.Print($"PROBE map tooltips {tips}/{_modeButtons.Count}");
        _map.SetMode(original);
        UpdateLegend();

        // 1. Provinces.

        for (int y = 160; y <= 600; y += 80)
            for (int x = 60; x <= 1000; x += 110)
            {
                var pt = new Vector2(x, y);
                int expected = _map.ProvinceAt(World(pt));
                if (expected <= 0 || OverUi(pt)) continue;
                if (_map.WingAt(World(pt))>0)
                {
                    GD.Print($"PROBE air contact takes precedence at {pt}");
                    continue;
                }
                if (_map.ArmyAt(World(pt), _snap?.PlayerNation ?? 0) != 0 || _map.FleetAt(World(pt), _snap?.PlayerNation ?? 0) != 0) continue;
                // a click on a unit stack opens the stack rather than selecting the province under it
                if (_map.ExpandStackAt(World(pt))) { _map.CollapseStacks(); continue; }
                Move(pt); yield return true; yield return true;
                Click(pt); yield return true; yield return true;
                if (_selected == expected) ok++;
                else { fail++; GD.Print($"PROBE province miss at {pt}: expected {expected}, selected {_selected}, hovered {_map.Hovered}"); }
                SelectProvince(0); _map.CollapseStacks(); yield return true;
            }
        GD.Print($"PROBE provinces ok {ok} fail {fail}");

        // 2. Our armies and fleets.

        int me = _snap?.PlayerNation ?? 0;
        foreach (var (id, fleet, pos) in _map.UnitPositions(me).ToList())
        {
            var pt = Screen(pos);
            if (pt.X < 20 || pt.Y < 80 || pt.X > 1030 || pt.Y > 620 || OverUi(pt)) continue;
            Move(pt); yield return true;
            Click(pt); yield return true;
            bool hit = fleet ? _fleet != 0 : _army != 0;
            if (hit || _map.StackOpen) uok++;
            else { ufail++; GD.Print($"PROBE unit miss: {(fleet ? "fleet" : "army")} {id} at {pt}, selected province {_selected}"); }
            SelectArmy(0); SelectFleet(0); SelectProvince(0); _map.CollapseStacks(); yield return true;
        }
        GD.Print($"PROBE units ok {uok} fail {ufail}");
        if (_military.Visible) ToggleMilitary(); // selecting an army opened it
        // Panels on top of each other: open the army panel, then trade; trade's buttons must be reachable.
        ToggleMilitary(); ToggleTrade(); yield return true; yield return true;
        var tradeClose = Controls(_trade).OfType<Button>().FirstOrDefault(b => b.Text.StartsWith("Close"));
        if (tradeClose is not null)
        {
            Move(ScreenRect(tradeClose).GetCenter()); yield return true; yield return true; yield return true;
            GD.Print($"PROBE stacked panels: trade Close reachable over the army panel = {vp.GuiGetHoveredControl() == tradeClose}");
        }
        ToggleTrade(); ToggleMilitary(); yield return true;

        // Drag to pan: left and right buttons. The map must follow the cursor, and a drag must not select anything.
        foreach (var button in new[] { MouseButton.Left, MouseButton.Right })
        {
            SelectProvince(0);
            var from = new Vector2(500, 350);
            var before = _camera.Position;
            Move(from); yield return true;
            Input.ParseInputEvent(new InputEventMouseButton { Position = from, GlobalPosition = from, ButtonIndex = button, Pressed = true });
            yield return true;
            var at = from;
            var mask = button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right;
            for (int step = 0; step < 10; step++)
            {
                // Injected motion only: warping the cursor here would add a second motion event of its own.
                var next = at + new Vector2(15, 5);
                Input.ParseInputEvent(new InputEventMouseMotion { Position = next, GlobalPosition = next, Relative = next - at, ButtonMask = mask });
                at = next;
                yield return true;
            }
            Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = false });
            yield return true; yield return true;
            var moved = (before - _camera.Position) * _camera.Zoom.X;
            bool panned = moved.DistanceTo(at - from) < 3;
            GD.Print($"PROBE drag {button}: cursor moved {at - from}, map moved {moved} on screen -> {(panned ? "ok" : "FAIL")}, selected after drag {_selected}");
            _camera.Position = before; yield return true;
        }

        }
        // 3. Buttons, with each panel open in turn.
        var states = new (string Name, Action Open, Action Close)[]
        {
            ("main", () => { }, () => { }),
            ("budget", ToggleBudget, ToggleBudget), ("trade", ToggleTrade, ToggleTrade), ("tech", ToggleTech, ToggleTech),
            ("energy", ToggleEnergy, ToggleEnergy), ("corporations", ToggleCorporations, ToggleCorporations),
            ("politics", TogglePolitics, TogglePolitics), ("army", ToggleMilitary, ToggleMilitary),
            ("diplomacy", ToggleDiplomacy, ToggleDiplomacy), ("ledger", ToggleLedger, ToggleLedger),
        };
        int bok = 0, bfail = 0;
        foreach (var (name, open, close) in states)
        {
            if (group!="" && group != (name switch {
                "politics" or "army" => "reach-state",
                "diplomacy" or "ledger" => "reach-world",
                "energy" or "corporations" or "tech" => "reach-industry",
                _ => "reach-main"
            })) continue;
            open(); yield return true; yield return true;
            foreach (var panel in new Control[] { _ledger, _budget, _trade, _tech, _energy, _corporations, _politics, _diplomacy, _military })
                if (panel.Visible && !new Rect2(Vector2.Zero, size).Encloses(ScreenRect(panel)))
                    GD.Print($"PROBE [{name}] panel {panel.GetType().Name} at {ScreenRect(panel)} does not fit the {size} window");
            var buttons = Controls(GetTree().Root).OfType<BaseButton>()
                .Where(b => b.IsVisibleInTree() && !b.Disabled && b.GetViewport() == vp && b.MouseFilter != Control.MouseFilterEnum.Ignore)
                .ToList();
            int checkedHere = 0, failedHere = 0;
            foreach (var b in buttons)
            {
                // Panels rebuild their rows as the game runs: skip buttons freed since the list was taken.
                if (!GodotObject.IsInstanceValid(b) || !b.IsInsideTree() || !b.IsVisibleInTree()) continue;
                var r = ScreenRect(b);
                var c = r.GetCenter();
                if (r.Size.X < 2 || r.Size.Y < 2) continue;
                // Skip buttons scrolled out of a clipping container: they aren't on screen.
                bool clipped = false;
                for (Node? n = b.GetParent(); n is not null; n = n.GetParent())
                    if (n is Control pc && pc.ClipContents && !ScreenRect(pc).HasPoint(c)) { clipped = true; break; }
                if (clipped) continue;
                // A button past the window's edge can never be clicked: a panel grew wider or taller than the screen.
                if (c.X < 1 || c.Y < 1 || c.X > size.X - 1 || c.Y > size.Y - 1)
                {
                    bfail++; failedHere++;
                    GD.Print($"PROBE [{name}] button '{(b is Button ob ? ob.Text : b.Name)}' is off screen at {c}");
                    continue;
                }
                Move(c); yield return true; yield return true; yield return true;
                if (!GodotObject.IsInstanceValid(b) || !b.IsVisibleInTree()) continue;
                var hovered = vp.GuiGetHoveredControl();
                checkedHere++;
                if (hovered == b || (hovered is not null && b.IsAncestorOf(hovered))) bok++;
                else
                {
                    bfail++; failedHere++;
                    string label = b is Button bt ? bt.Text : b.Name;
                    string what = hovered is Button hb ? $" '{hb.Text}'" : "";
                    Node? owner = hovered;
                    while (owner is not null && owner.GetParent() is Node up && up is not CanvasLayer) owner = up;
                    string panel = owner is Control oc ? $" in {owner.GetType().Name} visible={oc.Visible} rect={ScreenRect(oc)}" : "";
                    GD.Print($"PROBE [{name}] button '{label}' at {c} is covered by {hovered?.GetPath().ToString() ?? "nothing (input goes to the map)"} ({hovered?.GetType().Name}{what}){panel}");
                }
            }
            GD.Print($"PROBE [{name}] buttons checked {checkedHere}, covered {failedHere}");
            close(); yield return true;
        }
        GD.Print($"PROBE RESULT provinces {ok}/{ok + fail}, units {uok}/{uok + ufail}, buttons {bok}/{bok + bfail}");
    }
}
#endif
