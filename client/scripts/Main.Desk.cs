using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim.Cabinet;
using Meridian.Sim.Core;
using Meridian.Sim.Military;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

/// <summary>The national desk presents decisions, monthly accounts, investment opportunities and live field reports.</summary>
public partial class Main
{
    private ColorRect _veil=null!;
    private PanelContainer _desk=null!;
    private VBoxContainer _page=null!;
    private ScrollContainer _deskScroll=null!;
    private Label _folio=null!;
    private FlagView _deskFlag=null!;
    private readonly Dictionary<string,Button> _tabsDesk=new();
    private string _tab="", _filter="", _investmentNote="";
    private int _seat,_seenMonth,_seenCase,_seenNews,_newsId,_front,_answered,_selectedSite;
    private bool _needBrief,_needDecision;
    private readonly Queue<int> _results=new();
    private readonly List<(string Date,Alert Note)> _journal=new();
    private HashSet<string> _lastNotices=new();
    private readonly HashSet<string> _off=new();
    private static readonly Color Parchment=UiTheme.Parchment, InkLight=UiTheme.Secondary, Teal=UiTheme.Positive;
    private const Control.SizeFlags FillDesk=Control.SizeFlags.ExpandFill;
    private bool Enabled(string name)=>!_off.Contains(name);

    private static Label Copy(Node host,string value,int size=15,Color? tint=null,bool bold=false)
    {
        var label=new Label { Text=value,AutowrapMode=TextServer.AutowrapMode.WordSmart,SizeFlagsHorizontal=FillDesk,
            VerticalAlignment=VerticalAlignment.Center,MouseFilter=Control.MouseFilterEnum.Ignore };
        label.AddThemeColorOverride("font_color",tint??UiTheme.Text);
        label.AddThemeFontSizeOverride("font_size",size);
        if(bold) label.AddThemeFontOverride("font",UiTheme.Bold);
        host.AddChild(label);
        return label;
    }
    private static HBoxContainer Row(Node host,int gap=10)
    {
        var line=new HBoxContainer { SizeFlagsHorizontal=FillDesk };
        line.AddThemeConstantOverride("separation",gap);
        host.AddChild(line);
        return line;
    }
    private static VBoxContainer Stack(Node host,int gap=6)
    {
        var col=new VBoxContainer { SizeFlagsHorizontal=FillDesk };
        col.AddThemeConstantOverride("separation",gap);
        host.AddChild(col);
        return col;
    }
    private static Button Tap(Node host,string text,Action action,string tip="",bool gold=false)
    {
        var button=new Button {Text=text,FocusMode=Control.FocusModeEnum.None,TooltipText=tip,
            SizeFlagsVertical=Control.SizeFlags.ShrinkCenter,CustomMinimumSize=new Vector2(0,34)};
        button.AddThemeFontSizeOverride("font_size",14);
        button.AddThemeStyleboxOverride("normal",UiTheme.Box((gold?UiTheme.Primary:UiTheme.Action),(gold?UiTheme.DeskOchre59:UiTheme.DeskBlue31),5,1,12,6));
        button.AddThemeStyleboxOverride("hover",UiTheme.Box((gold?UiTheme.PrimaryHover:UiTheme.ActionHover),Parchment,5,1,12,6));
        if(gold) button.AddThemeColorOverride("font_color",UiTheme.DeskGold89);
        button.Pressed+=action;
        host.AddChild(button);
        return button;
    }
    private static VBoxContainer Sheet(Node host,bool accent=false)
    {
        var frame=new PanelContainer { SizeFlagsHorizontal=FillDesk };
        var box=UiTheme.Box((accent?UiTheme.CardAccent:UiTheme.Card),(accent?UiTheme.CardHighlight:UiTheme.CardLine),6,1,15,10);
        box.BorderWidthLeft=accent?4:1;
        frame.AddThemeStyleboxOverride("panel",box);
        host.AddChild(frame);
        return Stack(frame,4);
    }
    private static void Wipe(Node parent)
    {
        foreach (var child in parent.GetChildren()) {parent.RemoveChild(child);child.QueueFree();}
    }
    private void ConfigureDeskClock()
    {
        _runner.ConfigureAlerts(!_checkCampaign && Enabled("Contact pause"),!_checkCampaign && Enabled("Crisis pause"));
        _runner.ConfigureBriefings(
        !_checkCampaign && Enabled("Decision pause"),
        !_checkCampaign && Enabled("Briefing") && Enabled("Monthly pause"));
    }

    private void BuildDesk(CanvasLayer layer)
    {
        foreach(var k in new[]{"Briefing","Decisions","Battle results","Investment news","Alerts","History","Decision pause","Monthly pause",
            "World news","Crisis pause","Contact pause","Economy","Military","Politics","Industry","Diplomacy","Technology"})
            if (_prefs.GetValue("desk",k,k=="Monthly pause"?0:1).AsInt32()==0) _off.Add(k);
        ConfigureDeskClock();
        _veil=new ColorRect {Color=UiTheme.Scrim,Visible=false,MouseFilter=Control.MouseFilterEnum.Stop};
        layer.AddChild(_veil);
        _veil.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _desk=new PanelContainer();
        _veil.AddChild(_desk);
        _desk.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        void Fit()
        {
            var vp=GetViewportRect().Size;
            var size=new Vector2(Math.Min(Math.Clamp(vp.X*0.60f,960,1110),vp.X-32),Math.Min(850,vp.Y-180));
            // On a small screen, stand beside the National watch instead of over it.
            float shift=Math.Min(0,vp.X-Outliner.WidthFor(vp.X)-44-size.X/2-vp.X/2);
            shift=Math.Max(shift,8-(vp.X-size.X)/2);
            _desk.OffsetLeft=shift-size.X/2;_desk.OffsetRight=shift+size.X/2;
            _desk.OffsetTop=-size.Y/2;_desk.OffsetBottom=size.Y/2;
        }
        Fit();
        _veil.Resized+=Fit;
        var col=Stack(_desk,10);
        var banner=Row(col,16);
        _deskFlag=new FlagView { CustomMinimumSize=new(58,38),SizeFlagsVertical=Control.SizeFlags.ShrinkCenter };
        banner.AddChild(_deskFlag);
        var headings=Stack(banner,2);
        Copy(headings,"M E R I D I A N     /     NATIONAL  OFFICE",12,Parchment,true);
        _folio=UiTheme.Title(Copy(headings,""));
        Tap(banner,"Find",()=>_directory.PopupCentered(),"Search departments and map modes (Ctrl+K)");
        UiTheme.Close(banner,"Esc",CloseDesk);
        var nav=Row(col,6);
        foreach(var t in new[]{"Briefing","World","Decisions","Investments","Battles","History","Settings"})
        {
            var button=Tap(nav,t,()=>OpenDesk(t));
            button.SizeFlagsHorizontal=FillDesk;
            _tabsDesk[t]=button;
        }
        _deskScroll=new ScrollContainer {SizeFlagsVertical=FillDesk,HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};
        col.AddChild(_deskScroll);
        _page=Stack(_deskScroll,9);
        _topBar.DeskRequested+=()=>OpenDesk(_snap?.Cabinet?.Pending!=null?"Decisions":"Briefing");
    }
    private void CloseDesk()
    {
        _veil.Hide();
        _tab="";
        Wipe(_page);
        _mouseOverMap=false;
        // A pause is deliberate. Do not resume over a player who is still reviewing the map.
    }
    private void OpenDesk(string tab)
    {
        if (_snap?.Cabinet is not {} office || _titleOpen) return;
        _tab=tab;
        _veil.Show();
        _veil.MoveToFront();
        Tooltips.Hover(0,()=>null);
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
        _mouseOverMap=false;
        _deskScroll.ScrollVertical=0;
        var snap=_snap;
        var nation=snap.Nation(snap.PlayerNation);
        _flags.Show(_deskFlag,nation);
        var surface=UiTheme.Window(_map.PoliticalInk(nation.Id).Lerp(Parchment,0.6f),20);
        surface.BgColor=UiTheme.Office;
        _desk.AddThemeStyleboxOverride("panel",surface);
        _folio.Text=$"{nation.Name}   /   {snap.Date}" + (_link!=null?"    ·    Multiplayer":snap.Paused?"    ·    Paused":"");
        foreach(var (key,button) in _tabsDesk)
        {
            button.Text=key+(key=="World" && snap.Strategy?.Crises.Any(x=>!x.Easing)==true || key=="Decisions" && office.Pending!=null?"  •":"");
            UiTheme.Tab(button, key == tab);
        }
        Wipe(_page);
        switch(tab)
        {
            case "Factories": if(snap.Industry is {} industry) Factories(industry); break;
            case "Readiness": if(snap.Logistics is {} logistics) Readiness(logistics); break;
            case "Treasury": if(snap.Finance is {} finance) Treasury(finance); break;
            case "World": _needWorld=false; ShowWorld(snap); break;
            case "Briefing": _needBrief=false; ShowReport(office); break;
            case "Decisions": _needDecision=false; ShowChoice(office); break;
            case "Investments": ShowInvestments(office); break;
            case "Battles": ShowFront(); break;
            case "History": ShowHistory(office); break;
            case "Settings": DeskSettings(office); break;
        }
    }
    private void UpdateDesk(WorldSnapshot s)
    {
        var d=s.Cabinet;
        foreach(var link in _nationalLinks)link.Visible=d!=null;
        if(_worldButton!=null)
        {
            bool emergency=s.Strategy?.Crises.Any(x=>!x.Easing)==true;
            _worldButton.Visible=s.Strategy!=null;
            _worldButton.Text=emergency?"World  •  F2":"World  F2";
            _worldButton.AddThemeColorOverride("font_color",emergency?Copper:Parchment);
        }
        bool hosted = _link?.World != null;
        bool switching = hosted != _parkedLocal.HasValue;
        if (_seat!=s.PlayerNation || d==null || switching)
        {
            if (_veil.Visible) CloseDesk();
            ResetWorld();
            if (switching && hosted) _parkedLocal = (_seat, _accounts.ToArray());
            _accounts.Clear();
            _politics.ApprovalTrend.ClearHistory();
            _budget.CashTrend.ClearHistory();
            if (switching && !hosted && _parkedLocal is {} local)
            {
                if (local.Nation == s.PlayerNation) _accounts.AddRange(local.Months);
                _parkedLocal = null;
            }
            _plant="";
            _seat=s.PlayerNation;
            _seenCase=_seenMonth=_seenNews=_answered=_newsId=_front=0;
            _needBrief=_needDecision=false;
            _filter=_investmentNote="";
            _journal.Clear();_results.Clear();_lastNotices.Clear();
            if(d==null) return;
            _seenNews=d.News.LastOrDefault()?.Id??0;
        }
        TrackAccounts();
        int month = s.Date.Year * 12 + s.Date.Month - 1;
        if (s.PlayerPolitics is {} politics) _politics.ApprovalTrend.Observe(month, politics.Approval);
        if (s.PlayerEconomy is {} economy) _budget.CashTrend.Observe(month, economy.Treasury);
        var versions=(s.Industry?.Revision,s.Logistics?.Revision,s.Finance?.Revision);
        if(_deskVersions!=versions && (_tab is "Factories" or "Readiness" or "Treasury"))
        {
            int scroll=_deskScroll.ScrollVertical;
            OpenDesk(_tab);
            _deskScroll.SetDeferred("scroll_vertical",scroll);
        }
        _deskVersions=versions;
        TrackWorld(s);
        var keys=new HashSet<string>();
        foreach(var a in s.Alerts)
        {
            keys.Add(a.Key);
            if(Enabled("History") && !_lastNotices.Contains(a.Key))
            {
                _journal.Insert(0,(s.Date.ToString(),a));
                if(_journal.Count>100) _journal.RemoveAt(100);
            }
        }
        _lastNotices=keys;
        bool fresh=d.Day>0 && d.Day!=_seenMonth;
        if(fresh)
        {
            _seenMonth=d.Day;
            _needBrief=Enabled("Briefing");
            if(_needBrief && Enabled("Monthly pause") && _link==null) _runner.Paused=true;
        }
        if(d.Pending is {} choice && _seenCase!=choice.Id)
        {
            _seenCase=choice.Id;
            _needDecision=Enabled("Decisions");
            if(Enabled("Decision pause") && _link==null) _runner.Paused=true;
        }
        bool news=false;
        foreach(var item in d.News.Where(x=>x.Id>_seenNews))
        {
            _seenNews=item.Id;
            news=true;
            if (item.Category=="Industry") _investmentNote=item.Title+"   ·   "+item.Detail;
            if (item.Category=="Battle" && Enabled("Battle results") || item.Category=="Industry" && Enabled("Investment news") && _tab!="Investments")
                _results.Enqueue(item.Id);
        }
        if(_answered>0 && d.Pending?.Id!=_answered)
        {
            _answered=0;
            if(_tab=="Decisions") OpenDesk(_needBrief?"Briefing":"History");
        }
        else if (_tab=="Decisions" && (d.Pending==null || fresh)) OpenDesk("Decisions");
        else if (_tab=="Investments" && (news || fresh)) OpenDesk("Investments");
        else if (_tab=="Battles") RefreshBattle();
        else if (_tab=="Briefing" && fresh) OpenDesk("Briefing");
        else if (_tab=="Settings" && _link!=null) OpenDesk("Settings");
        if (_veil.Visible) _folio.Text=$"{s.Nation(s.PlayerNation).Name}   /   {s.Date}" + (_link!=null?"    ·    Multiplayer":s.Paused?"    ·    Paused":"");
        if(_tab=="Battles" && _results.Count>0) { _newsId=_results.Dequeue();OpenDesk("History"); }
    }

    private void PresentDesk()
    {
        if(_snap?.Cabinet==null || _menu.Visible || _busy || _titleOpen || _checkCampaign || _snap.Finished) return;
        if(_screenshotPath is not null && _military.Visible) return; // a picture of the war panel, not of the desk over it
        if(_startPage!=null){if(_startPage=="Map")CloseDesk();else if(_startPage is "Factories" or "Readiness")OpenDesk(_startPage);else WorldPage(_startPage);_startPage=null;_needDecision=_needBrief=false;return;}
        if(_needDecision && _snap.Cabinet.Pending!=null) {OpenDesk("Decisions");return;}
        if(_veil.Visible) return;
        if(_needReview){_needReview=false;WorldPage("Ages");return;}
        if(_needWorld){WorldPage("Supply");return;}
        if(_results.Count>0){_newsId=_results.Dequeue();OpenDesk("History");return;}
        if(_needBrief) OpenDesk("Briefing");
    }

    // The cabinet supplies historical text, not a copy of its raw monthly figures.
    // Only convert explicit currency fields. Keep unrelated text and unknown formats intact.
    private static string NationalMoney(double amount, bool signed = false)
    {
        string sign = signed && amount > 0 ? "+" : "";
        if (Math.Abs(amount) is > 0 and < 0.001)
            return sign + (amount < 0 ? "-" : "") + "$" + (Math.Abs(amount)*1e9).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        return sign + Meridian.Sim.Economy.EconomyPresentation.Money(amount);
    }

    private static string ReportText(string section, string text)
    {
        if (section != "Economy") return text;
        return System.Text.RegularExpressions.Regex.Replace(text,
            @"\b(Revenue|Spending|Net|GDP|Debt|Cash) ([-+0-9,.]+) \(([-+0-9.]+)\)", match =>
            {
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                if (!double.TryParse(match.Groups[2].Value, System.Globalization.NumberStyles.Number, culture, out var value) ||
                    !double.TryParse(match.Groups[3].Value, System.Globalization.NumberStyles.Number, culture, out var change))
                    return match.Value;
                return $"{match.Groups[1].Value} {NationalMoney(value)} ({NationalMoney(change, true)})";
            });
    }

    private void ShowReport(Briefing d)
    {
        if(d.Pending!=null) Tap(_page,"Decision waiting   /   "+d.Pending.Title,()=>OpenDesk("Decisions"),gold:true);
        Ministries();
        var link=Row(_page);
        Tap(link,"World affairs   /   F2",()=>WorldPage("Supply"),"Open the global market, projects and national strategy.",true);
        Copy(link,(_snap?.Strategy?.Crises.FirstOrDefault()?.Title??"World supply stable")+"    ·    Projects, defence, talks and national goals",14,InkLight);
        if (d.Day==0)
        {
            Copy(_page,"First briefing due at the turn of the month",22,Parchment,true);
            Copy(_page,"Your cabinet will compare the closing figures with the previous month. You can sponsor a foreign investment now or change which reports interrupt play.",17,InkLight);
            Tap(_page,"Explore foreign investments",()=>OpenDesk("Investments"));
            Notices(_page,null);
            return;
        }
        Copy(_page,$"MONTHLY BRIEFING     /     {GameDate.FromDayNumber(d.Day)}      ·      Changes in parentheses",14,Parchment,true);
        foreach(var section in d.Report.Where(x=>Enabled(x.Name)))
        {
            var row=Row(Sheet(_page),16);
            var key=Tap(row,section.Name,()=>OpenSection(section.Name),"Open "+section.Name);
            key.CustomMinimumSize=new Vector2(125,36);
            var detail=Stack(row,3);
            Copy(detail,ReportText(section.Name, section.Line),15,null,true);
            Copy(detail,ReportText(section.Name, section.Detail),14,InkLight);
            Notices(detail,section.Name);
        }
        if (!d.Report.Any(x=>Enabled(x.Name))) Copy(_page,"All sections hidden. Choose sections in Settings.");
        Tap(_page,"Return to map",CloseDesk);
    }
    /// <summary>Alerts too small for an icon, most costly first. Click one to go there.</summary>
    private void Notices(Node parent,string? topic)
    {
        foreach(var a in _snap!.Alerts.Where(a=>!a.Now && (topic==null || a.Topic==topic) && !HideNotice(a)).Take(4))
        {
            var b=Tap(parent,"•  "+a.Title,()=>{CloseDesk();OpenAlert(a);},a.Description);
            b.Alignment=HorizontalAlignment.Left;
            b.Flat=true;
        }
    }
    private void OpenSection(string name)
    {
        CloseDesk();
        void Bring(Control panel,Action toggle){ if(!panel.Visible) toggle(); else Raise(panel); }
        switch(name)
        {
            case "Economy": Bring(_budget,ToggleBudget);break;
            case "Military": Bring(_military,ToggleMilitary);break;
            case "Politics": Bring(_politics,TogglePolitics);break;
            case "Industry": Bring(_trade,ToggleTrade);_trade.ShowTab(1);break;
            case "Diplomacy": Bring(_diplomacy,ToggleDiplomacy);break;
            case "Technology": Bring(_tech,ToggleTech);break;
        }
    }
    private void ShowChoice(Briefing d)
    {
        if (d.Pending is not {} c)
        {
            var empty = UiTheme.Empty(_page, "No decisions waiting",
                "Your cabinet will bring new choices here as conditions change. Review earlier decisions and their effects in History.");
            var actions = Row(empty.GetParent());
            Tap(actions,"Review history",()=>OpenDesk("History"));
            Tap(actions,"Return to map",CloseDesk);
            return;
        }
        var lead=Sheet(_page,true);
        Copy(lead,"DECISION REQUIRED     /     Deadline "+c.Due,14,Parchment,true);
        Copy(lead,c.Title,27,null,true);
        Copy(lead,c.Story,17,InkLight);
        foreach(var (response,i) in c.Responses.Select((x,index)=>(x,index)))
        {
            var card=Sheet(_page);
            var line=Row(card);
            var col=Stack(line);
            Copy(col,response.Label,17,null,true);
            Copy(col,response.Effects,15,InkLight);
            if(response.Blocked!=null) Copy(col,response.Blocked,14,UiTheme.Amber);
            var button=Tap(line,"Choose "+(i+1),()=>{
                _answered=c.Id;
                Issue(new Answer{Nation=_seat,Id=c.Id,Choice=i});
            },response.Label,true);
            button.Disabled=response.Blocked!=null;
        }
        Copy(_page,"If time advances to the deadline, the last affordable option is applied. Funding comes from the treasury. Research and reserves follow national capacity limits.",14,InkLight);
        Tap(_page,"Review later",CloseDesk);
    }
    private void ShowHistory(Briefing d)
    {
        var priority=d.News.FirstOrDefault(x=>x.Id==_newsId);
        _newsId=0;
        foreach(var item in d.News.OrderByDescending(x=>x==priority).ThenByDescending(x=>x.Id))
        {
            var card=Sheet(_page,item==priority);
            Copy(card,$"{item.Category.ToUpperInvariant()}   /   {GameDate.FromDayNumber(item.Day)}",13,Parchment,true);
            Copy(card,item.Title,20,null,true);
            Copy(card,item.Detail,15,InkLight);
            if (item.Province>0) Tap(card,"Locate on map",()=>{CloseDesk();_camera.Position=_map.ProvinceCentre(item.Province);SetZoom(Math.Max(4,_camera.Zoom.X));SelectProvince(item.Province);});
        }
        Copy(_page,"NOTIFICATION HISTORY    /    Current session",14,Parchment,true);
        foreach(var entry in _journal)
        {
            var row=Row(Sheet(_page));
            var c=Stack(row);
            Copy(c,$"{entry.Date}    {entry.Note.Title}",16,null,true);
            Copy(c,entry.Note.Description,14,InkLight);
            Tap(row,"Inspect",()=>{CloseDesk();OpenAlert(entry.Note);});
        }
    }
    private void DeskSettings(Briefing d)
    {
        var heading=Row(_page);
        Copy(heading,"Interruptions",21,Parchment,true);
        Tap(heading,"Graphics and sound   F10",()=>{CloseDesk();OpenMenu();},"Campaign preferences, saves and accessibility.");
        Copy(_page,"Pending decisions stay available here even if popups are disabled. A paused clock stays paused until you press Play.",15,InkLight);
        void Check(Node parent,string name,string text)
        {
            var b=new CheckBox {Text=text,ButtonPressed=Enabled(name),FocusMode=Control.FocusModeEnum.None};
            parent.AddChild(b);
            b.Toggled+=on=>{
                if(on) _off.Remove(name); else _off.Add(name);
                ConfigureDeskClock();
                _prefs.SetValue("desk",name,on?1:0);_prefs.Save(Preferences);
                if(name=="Alerts") _topBar.Update(_snap!,_flags,HideNotice);
            };
        }
        var both=Row(_page);
        var a=Sheet(both);
        Check(a,"Decisions","Critical   ·   decision popups");
        Check(a,"World news","World crisis popups");
        Check(a,"Battle results","Important   ·   battle outcomes");
        Check(a,"Investment news","Important   ·   foreign investments");
        Check(a,"Briefing","Routine   ·   monthly briefing");
        Check(a,"Alerts","Show opportunities and routine notices");
        Check(a,"History","Record session alerts in history");
        var b=Sheet(both);
        Copy(b,"Briefing sections",16,Parchment,true);
        foreach(var section in new[]{"Economy","Military","Diplomacy","Industry","Politics","Technology"}) Check(b,section,section);
        if(_link==null)
        {
            Check(_page,"Crisis pause","Pause when a world crisis breaks");
            Check(_page,"Contact pause","Pause on new land battles");
            Check(_page,"Decision pause","Pause on a new decision");
            Check(_page,"Monthly pause","Pause on each monthly report");
        }
        else
        {
            var hold=new CheckBox{Text="Require my decision before I can mark Ready",ButtonPressed=d.Hold};
            hold.Toggled+=on=>Issue(new Hold {Nation=_seat,Enabled=on});
            _page.AddChild(hold);
            Copy(_page,"This setting affects your seat. Otherwise deadlines run on the shared calendar.");
        }
    }
    private bool HideNotice(Alert a)=> (!Enabled("Alerts") && a.Severity is AlertSeverity.Info or AlertSeverity.Opportunity)
        || (_dismissedUntil.TryGetValue(a.Key,out var until) && _snap!.Date.DayNumber<until);
}
