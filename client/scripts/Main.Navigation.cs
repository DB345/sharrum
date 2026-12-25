using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Meridian.Client.Ui;

namespace Meridian.Client;

/// <summary>Department links route to the existing editors. Searching never issues an order.</summary>
public partial class Main
{
    private AcceptDialog _directory = null!;
    private LineEdit _query = null!;
    private readonly List<Button> _nationalLinks = new();

    private void BuildDirectory(CanvasLayer layer)
    {
        _directory=new AcceptDialog{Title="Find a department",OkButtonText="Back",MinSize=new(520,430)};
        layer.AddChild(_directory);
        var body=Stack(_directory,9);
        _query=new LineEdit{PlaceholderText="Search for a task, department or map mode",ClearButtonEnabled=true};
        body.AddChild(_query);
        var scroll=new ScrollContainer{SizeFlagsVertical=FillDesk,HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};
        body.AddChild(scroll);
        var results=Stack(scroll,4);
        var routes=new List<(string Label,Action Go,bool National)>();
        void Desk(string label,string page)=>routes.Add((label,()=>OpenDesk(page),true));
        void World(string label,string page)=>routes.Add((label,()=>WorldPage(page),true));
        void Panel(string label,Control panel,Action toggle,Action? focus=null)
            =>routes.Add((label,()=>{CloseDesk();if(!panel.Visible)toggle();else Raise(panel);focus?.Invoke();},false));
        Desk("National office  /  Briefing and monthly report","Briefing");
        Desk("National office  /  Decisions and deadlines","Decisions");
        Desk("National office  /  History and alerts","History");
        World("Government  /  Cabinet, ministers and legislation","Cabinet");
        Panel("Government  /  Politics, elections and reforms   I",_politics,TogglePolitics);
        World("Government  /  Hand departments to ministers","Cabinet");
        World("Government  /  Goals and promises","Goals");
        Panel("Government  /  National ambition",_politics,TogglePolitics,()=>_politics.ShowTab(PoliticsPanel.AmbitionsTab));
        Panel("Government  /  National focus",_politics,TogglePolitics,()=>_politics.ShowTab(PoliticsPanel.FocusTab));
        Desk("Economy  /  Factories, production and industry","Factories");
        World("Economy  /  Build, construction and infrastructure","Build");
        Panel("Economy  /  Employment and workforce",_trade,ToggleTrade,()=>_trade.ShowTab(4));
        Panel("Treasury  /  Budget, tax rate and spending   F",_budget,ToggleBudget);
        Desk("Treasury  /  Debt, inflation, bank rates, tax mix and loans","Treasury");
        World("Treasury  /  Fiscal policy, bonds and oil reserves","Treasury");
        Panel("Trade  /  Market, resources and imports   X",_trade,ToggleTrade,()=>_trade.ShowTab(0));
        Panel("Trade  /  Energy, power and climate   N",_energy,ToggleEnergy);
        World("Trade  /  Supply crises, rationing and summits","Supply");
        Desk("Armed forces  /  Readiness, logistics and mobilization","Readiness");
        World("Armed forces  /  Posture, group movement and supply","Forces");
        Desk("Armed forces  /  Battles and withdrawal","Battles");
        var services=new[]{"Armies","Recruit","Generals","Wars and peace","Declare war","World conflicts","Navy and fleets","Air wings and missions","Sanctions"};
        for(int i=0;i<services.Length;i++)
        {
            int tab=i;
            Panel("Armed forces  /  "+services[i],_military,ToggleMilitary,()=>_military.ShowTab(tab));
        }
        Panel("Foreign affairs  /  Diplomacy and treaties   H",_diplomacy,ToggleDiplomacy,()=>_diplomacy.ShowTab(0));
        World("Foreign affairs  /  Talks and aid packages","Talks");
        Panel("Intelligence  /  Networks and operations",_diplomacy,ToggleDiplomacy,()=>_diplomacy.ShowTab(6));
        Panel("Intelligence  /  Deterrence",_diplomacy,ToggleDiplomacy,()=>_diplomacy.ShowTab(7));
        Panel("Technology  /  Research and licenses   K",_tech,ToggleTech);
        Panel("Corporations  /  Contracts and concessions",_corporations,ToggleCorporations);
        Desk("Corporations  /  Foreign investments and bids","Investments");
        Panel("Ledger  /  Rankings and comparisons   L",_ledger,ToggleLedger);
        Desk("Settings  /  Notifications and pause rules","Settings");
        routes.Add(("Settings  /  Graphics, audio and saves   F10",()=>{CloseDesk();OpenMenu();},false));
        foreach(var (mode,key) in ModeKeys)
            routes.Add(($"Map  /  {mode}    {key}",()=>{CloseDesk();SetMapMode(mode);},false));
        Action? first=null;
        void Filter(string term)
        {
            Wipe(results);
            first=null;
            foreach(var (label,go,national) in routes)
            {
                if(national && _snap?.Cabinet==null)continue;
                if(!term.Split(' ',StringSplitOptions.RemoveEmptyEntries).All(t=>label.Contains(t,StringComparison.OrdinalIgnoreCase)))continue;
                void Visit(){_directory.Hide();go();}
                first??=Visit;
                var button=Tap(results,label,Visit);
                button.Alignment=HorizontalAlignment.Left;
                button.FocusMode=Control.FocusModeEnum.All;
            }
            if(first==null)Copy(results,"No matches. Try debt, supply or navy.");
            scroll.ScrollVertical=0;
        }
        _query.TextChanged+=Filter;
        _query.TextSubmitted+=_=>first?.Invoke();
        _directory.AboutToPopup+=()=>{_query.Text="";Filter("");};
        _directory.VisibilityChanged+=()=>{if(_directory.Visible)_query.CallDeferred(Control.MethodName.GrabFocus);};
        void Link(string text,string tip,Action visit,bool national=false)
        {
            var b=new Button{Text=text,FocusMode=Control.FocusModeEnum.None,ThemeTypeVariation="NavButton"};
            DepartmentIcons.Set(b,text);
            Tooltips.Attach(b,tip);
            b.Pressed+=visit;
            _footer.AddChild(b);
            if(national)_nationalLinks.Add(b);
        }
        Link("Factories","Industrial capacity, imports and production chains.",()=>OpenDesk("Factories"),true);
        Link("Treasury","Debt, financing, tax mix and interest rates.",()=>OpenDesk("Treasury"),true);
        Link("Readiness","Military stockpiles, lift and mobilization.",()=>OpenDesk("Readiness"),true);
        Link("Corporations","Businesses, concessions and contractors.",ToggleCorporations);
        Link("Intelligence","Open networks and covert operations.",()=>{OpenSection("Diplomacy");_diplomacy.ShowTab(6);});
        Link("Find","Search all departments and map modes (Ctrl+K).",()=>_directory.PopupCentered());
        _footer.MoveChild(_connection,-1);
        _connection.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;
        _connection.ClipText=true;
        _connection.CustomMinimumSize=new(125,0);
        _connection.TooltipText=Shortcuts;
        _connection.Resized+=()=>_connection.TooltipText=_connection.Text;
        _connection.MouseFilter=Control.MouseFilterEnum.Stop;
    }
}
