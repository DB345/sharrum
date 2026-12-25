using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim.Affairs;
using Meridian.Sim.Cabinet;
using Meridian.Sim.Core;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

public partial class Main
{
    private Button? _worldButton;
    private bool _needWorld;
    private int _worldRevision=-1,_wireSeen;
    private string _section="Supply",_aid="none";
    private readonly HashSet<int> _group=new();
    private static readonly Color Copper=UiTheme.Copper;
    private void ResetWorld()
    {
        _worldRevision=-1;_wireSeen=0;
        _needWorld=false;_needReview=false;_seenReviews=-1;_section="Supply";_aid="none";_group.Clear();
    }
    private void TrackWorld(WorldSnapshot snap)
    {
        if(snap.Strategy is not {} d)return;
        if(d.Latest>_wireSeen)
        {
            if(_worldRevision>=0 && Enabled("World news") && d.Crises.Any(x=>!x.Easing))
            {
                _needWorld=true;
                _sound.Play(Sfx.Intel);
            }
            _wireSeen=d.Latest;
        }
        TrackAges(snap);
        if(_worldRevision!=d.Revision && _tab=="World")
        {
            int pos=_deskScroll.ScrollVertical;
            OpenDesk("World");
            _deskScroll.ScrollVertical=pos;
        }
        _worldRevision=d.Revision;
    }
    private void WorldPage(string section)
    {
        _section=section;
        OpenDesk("World");
    }
    private static void Ribbon(Node parent,double value,Color color)
    {
        var gauge=new ProgressBar{MaxValue=1,Value=Math.Clamp(value,0,1),ShowPercentage=false,
            CustomMinimumSize=new(0,6),SizeFlagsHorizontal=FillDesk,MouseFilter=Control.MouseFilterEnum.Ignore};
        gauge.AddThemeStyleboxOverride("fill",UiTheme.Box(color,color,3,0,0,0));
        gauge.AddThemeStyleboxOverride("background",UiTheme.Box(UiTheme.MinistriesBlue8,UiTheme.MinistriesBlue8,3,0,0,0));
        parent.AddChild(gauge);
    }
    private static void Figure(Node parent,string name,string value,Color? tone=null,string? tip=null)
    {
        var col=Stack(parent,2);
        Copy(col,name.ToUpperInvariant(),12,InkLight,true);
        Copy(col,value,19,tone??Parchment,true);
        if(tip!=null){col.MouseFilter=Control.MouseFilterEnum.Stop;col.TooltipText=tip;}
    }
    private string SiteName(int id)=>id>0?_mapData.Province(id).Name:"No site";
    private void LocateWorld(int id)
    {
        if(id<=0)return;
        CloseDesk();
        _camera.Position=_map.ProvinceCentre(id);
        SetZoom(Math.Max(5,_camera.Zoom.X));
    }
    private static string PrintDate(int m)=>CabinetSystem.DateOf(m).Substring(0,7);
    private void ShowWorld(WorldSnapshot snap)
    {
        if(snap.Strategy is not {} d)return;
        var tabs=Row(_page,5);
        foreach(var name in new[]{"Supply","Forces","Cabinet","Treasury","Build","Talks","Goals","Ages"})
            Tap(tabs,name=="Treasury"?"Fiscal policy":name,()=>WorldPage(name),"Open "+name,name==_section).SizeFlagsHorizontal=FillDesk;
        switch(_section)
        {
            case "Supply":ShowSupply(d);break;
            case "Forces":ShowForces(d);break;
            case "Build":ShowIndustry(d);break;
            case "Talks":ShowDeals(d);break;
            case "Cabinet":ShowMinistry(d);break;
            case "Goals":ShowTargets(d);break;
            case "Ages":ShowAges(snap);break;
            case "Treasury":ShowAccounts(d);break;
        }
    }
    private void ShowSupply(Folio d)
    {
        int active=d.Crises.Count(x=>!x.Easing);
        var banner=new PanelContainer{CustomMinimumSize=new(0,112),ClipContents=true};
        banner.AddThemeStyleboxOverride("panel",new StyleBoxEmpty());
        _page.AddChild(banner);
        banner.AddChild(new Harbour{Emergency=active>0,MouseFilter=Control.MouseFilterEnum.Ignore});
        var pad=new MarginContainer();
        pad.AddThemeConstantOverride("margin_left",18);
        banner.AddChild(pad);
        var type=Stack(pad,0);
        type.Alignment=BoxContainer.AlignmentMode.Center;
        Copy(type,"WORLD SERVICE     /     "+_snap!.Date,12,Parchment,true);
        Copy(type,active==0?"Global trade monitor":active==1?"Global supply alert":$"{active} supply alerts",27,null,true);
        Copy(type,$"Diplomatic influence   {d.Influence:N1}     •     F2 to return",14,InkLight);
        var r=d.Rules;
        foreach(var a in d.Crises)
        {
            var tile=Sheet(_page,!a.Easing);
            var row=Row(tile);
            Copy(row,a.Title,21,a.Easing?Teal:Parchment,true);
            if(a.Place>0) Tap(row,"Locate",()=>LocateWorld(a.Place),"Centre the map over the affected area.");
            Copy(tile,a.Story,15);
            string gate=a.Gate==""?"":a.Gate+(a.Closed?" closed":" open")+"    /    ";
            Copy(tile,gate+(a.Embargo?"Exports suspended    /    ":"")+(a.Easing?"Recovery through ":"Review by ")+PrintDate(a.End),14,a.Easing?Teal:Copper,true);
            var stats=Row(tile);
            Figure(stats,a.Good+" price",!a.Cleared?"Pending":a.Change.ToString("+0.0%;-0.0%;0.0%"),a.Change>0?Copper:Teal,"Change in the world clearing price since the shock began.");
            Figure(stats,"World supply",!a.Cleared?"Pending":a.SupplyChange.ToString("+0.0%;-0.0%;0.0%"),a.SupplyChange<0?Copper:Teal,"Change since the start. Withheld annual volume "+a.Lost.ToString("N2")+" units.");
            Figure(stats,"World shortfall",!a.Cleared?"Pending":a.GlobalGap.ToString("P1"),null,"Share of global demand that could not be filled.");
            Figure(stats,"Imported here",!a.Cleared?"Pending":a.ImportShare.ToString("P1"),InkLight,"Imports as a share of our demand.");
            Figure(stats,"Our shortage",!a.Cleared?"Pending":a.Shortage.ToString("P1"),a.Shortage>0?Copper:Teal,"Share of our national demand left unmet.");
            if(a.Cleared)Ribbon(tile,1-a.Shortage,a.Shortage>0?Copper:Teal);
            else Copy(tile,"Awaiting the next monthly market clearing.",14,InkLight);
            string home=a.Status=="release"?"Releasing reserves":a.Status=="ration"?"Rationing":"No domestic order";
            if(a.Reserve>=0)home+=$"    ·    Oil reserves {a.Reserve:N2} mo";
            if(a.Cut>0)home+=$"    ·    Our export limit −{a.Cut:P0}";
            Copy(tile,a.Easing?"Emergency measures lifted. Supply restrictions are phasing out.":home+$"    ·    Summit {a.Votes}/{r.Quorum}",14,InkLight);
            if(a.Actions.Length>0)
            {
                var commands=Row(tile,6);
                foreach(var k in a.Actions)
                {
                    var (title,tip)=k switch
                    {
                        "release"=>("Release reserves",$"Meet up to {r.Release:P0} of demand with finite oil stocks each month. Use instead of rationing for this emergency."),
                        "ration"=>("Ration",$"Reduce domestic demand by {r.Ration:P0} at a cost of {r.Cost} legitimacy. Lasts until recovery."),
                        "summit"=>("Join summit",$"Spend {r.Summit} influence. {r.Quorum} countries can broker an early recovery. "+string.Join(", ",a.Voters)),
                        "cut"=>("Halt exports",$"Spend {r.Cut} influence. Stop exports of this good and risk relations with importers."),
                        "close"=>("Close passage",$"Spend {r.Enforce} influence. Close the trade lane. You may cut off your own supplies."),
                        _=>("Restore access",$"Spend {r.Open} influence to begin recovery.")
                    };
                    Tap(commands,title,()=>Issue(new Respond{Nation=_seat,Id=a.Id,Action=k}),tip,k=="release"||k=="open");
                }
            }
        }
        Copy(_page,"Supply and prices update at the monthly clearing. A cutoff restricts exports. A closed passage also changes shipping routes.",14,InkLight);
        var oil=Row(Sheet(_page));
        Copy(oil,$"Strategic oil stocks    /    {d.Finance.OilMonths:N2} months    ·    Next invoice {NationalMoney(d.Finance.StockInvoice)}",15,Teal,true);
        Tap(oil,"Manage stocks",()=>WorldPage("Treasury"));
        Copy(_page,"WATCHLIST     /     Possible disruptions",15,Parchment,true);
        foreach(var x in d.Risks.Where(x=>!d.Crises.Any(a=>a.Title==x.Title)).OrderByDescending(x=>x.Origin==_seat))
        {
            var line=Row(Sheet(_page));
            var info=Stack(line,1);
            Copy(info,x.Title,16,null,true);
            Copy(info,x.Origin>0?"If "+_snap.Nation(x.Origin).Name+$" enters a war    ·    {x.Chance:P0} initial risk":$"If multiple countries face domestic crises    ·    {x.Chance:P0} risk at review",13,InkLight);
            if(x.CanStart) Tap(line,"Suspend exports",()=>Issue(new Respond{Nation=_seat,RiskIndex=x.Index,Action="initiate"}),$"Stop your exports during this war for {r.Cut} influence.",true);
            if(x.Place>0)Tap(line,"View region",()=>LocateWorld(x.Place));
        }
        if(d.News.Length==0)return;
        Copy(_page,"INTERNATIONAL DISPATCHES",15,Parchment,true);
        foreach(var item in d.News.AsEnumerable().Reverse())
        {
            var entry=Sheet(_page);
            Copy(entry,GameDate.FromDayNumber(item.Day)+"    /    "+item.Title,15,Parchment,true);
            Copy(entry,item.Detail,14);
        }
    }
    private void MeasureRows(Folio d,params string[] keys)
    {
        foreach(string key in keys)
        {
            var q=d.Measures.Single(o=>o.Key==key);
            var line=Row(Sheet(_page));
            var caption=Stack(line,2);
            Copy(caption,q.Title,16,null,true);
            Copy(caption,q.Detail,14,InkLight);
            string cost=q.Influence>0?$"{q.Influence:0.#} influence":q.Cost>0?$"{NationalMoney(q.Cost)}":"";
            if(q.Reason!=null)Copy(caption,q.Reason,13,Copper);
            bool works=Governance.WorksTypes.Contains(key);
            string order=works?"Build":Governance.Promises.Contains(key)?"Pledge":Governance.Ministers.Contains(key)?"Appoint":Governance.Bills.Contains(key)?"Propose":"Apply";
            var button=Tap(line,order+(cost==""?"":"   ·   "+cost),()=>Issue(new Enact{Nation=_seat,Key=key,Province=works?d.Site:0,Firm=works?d.Investor:0}),q.Reason??q.Detail,q.Reason==null);
            button.Disabled=q.Reason!=null;
        }
    }
    /// <summary>Departments a minister can run, each with one simple order.</summary>
    private void ShowDepartments(Folio d)
    {
        Copy(_page,"DEPARTMENTS     /     Hand one over with a simple order",15,Parchment,true);
        foreach(var x in d.Departments)
        {
            var card=Sheet(_page,x.Order!="");
            var row=Row(card,6);
            Copy(row,x.Name,18,x.Order==""?null:Parchment,true);
            void Order(string id,string name,string tip)
                =>Tap(row,name,()=>{ if(id!=x.Order) Issue(new SetDepartmentCommand{Nation=_seat,Department=x.Id,Order=id}); },tip,id==x.Order);
            Order("","You decide","Take this department back. The minister does nothing.");
            foreach(var o in Departments.Instructions) Order(o.Id,o.Name,o.Meaning);
            Copy(card,x.Order==""?"If handed over: "+char.ToLower(x.Duty[0])+x.Duty[1..]:x.Duty,14,InkLight);
            if(x.Order!="") Copy(card,x.Notes.Length==0?"Nothing to report yet.":string.Join("\n",x.Notes),14,Teal);
        }
        Copy(_page,"You can still give orders yourself. A minister may later change settings in a department you handed over.",14,InkLight);
    }
    private void ShowMinistry(Folio d)
    {
        ShowDepartments(d);
        var g=d.State;
        var card=Sheet(_page,true);
        Copy(card,"Council of ministers",23,Parchment,true);
        Copy(card,$"{d.Influence:N1} influence    /    Appointment    {g.Minister}    /    Election    {g.Election}",15);
        Copy(card,"Current law    "+g.Law+"    ·    Appointments last up to "+d.Rules.Term+" months. Elections reopen the cabinet.",14,InkLight);
        Copy(card,(g.Bill==""?"Projected vote":g.Bill+" vote on "+PrintDate(g.Due))+$"    ·    {g.Vote:N1} support    /    {d.Rules.Required:N0} required",16,null,true);
        Ribbon(card,g.Vote/100,g.Vote>=d.Rules.Required?Teal:Copper);
        Copy(card,"Support reflects faction satisfaction weighted by influence, legitimacy and war exhaustion.",14,InkLight);
        if(g.Bill!="")MeasureRows(d,"lobby");
        if(g.Minister=="Vacant")MeasureRows(d,Governance.Ministers);
        Copy(_page,"LEGISLATION",15,Parchment,true);
        MeasureRows(d,Governance.Bills);
        Copy(_page,"OCCUPIED AND DISPUTED TERRITORY    /    "+(g.Mode>0?"Civil administration":g.Mode<0?"Military rule":"Local government"),15,Parchment,true);
        MeasureRows(d,"relief","security");
    }
    private void ShowAccounts(Folio d)
    {
        var f=d.Finance;
        var tile=Sheet(_page,true);
        Copy(tile,"National accounts",21,Parchment,true);
        var row=Row(tile);
        Figure(row,"Treasury",NationalMoney(f.Treasury));
        Figure(row,"Budget / mo",NationalMoney(f.Balance,true),f.Balance<0?Copper:Teal);
        Figure(row,"Cash Δ / mo",NationalMoney(f.Flow,true),InkLight,"Includes one-time movements at the last monthly review.");
        Figure(row,"Interest",f.Interest.ToString("P2"));
        Figure(row,"Inflation",f.Price.ToString("P2"),null,"Smoothed pressure from fuel, gas, food and the central bank.");
        Figure(row,"Currency",f.Exchange.ToString("N3"),InkLight,"Relative index. Price pressure and debt weaken it and raise borrowing costs.");
        Copy(tile,$"Programme costs {NationalMoney(f.Costs)}    /    Additional taxes {NationalMoney(f.Levy)}    /    Bonds {NationalMoney(f.Bonds)}"+(f.Bonds>0?" due "+PrintDate(f.Due):""),14);
        Copy(tile,"Tax    "+(f.Tax==0?"Uniform":f.Tax>0?"Corporate":"Progressive")+"     /     Rates    "+(f.Rate==0?"Neutral":f.Rate>0?"Tight":"Loose")+"     /     New settings apply at the next monthly review.",14,InkLight);
        var editors=Row(tile);
        Tap(editors,"Budget",()=>OpenSection("Economy"),"Edit the total tax rate and monthly spending.");
        Tap(editors,"Treasury",()=>OpenDesk("Treasury"),"Review debt, rates, tax mix and credit.");
        Copy(tile,$"Oil reserve {f.OilMonths:N2} months    /    Next supply invoice {NationalMoney(f.StockInvoice)}",14,Teal);
        MeasureRows(d,"refill","bonds","loosen","neutral","tighten","corporate","progressive","flat");
    }
    private void ShowTargets(Folio d)
    {
        var g=d.State;var tile=Sheet(_page,true);
        Copy(tile,"National commitments",22,Parchment,true);
        Copy(tile,$"{g.Wins} promises kept    /    {g.Deals} packages signed    /    Research bonus {d.Finance.Science:P1}",15,InkLight);
        if(g.Promise=="")Copy(tile,"Choose a public objective. Meeting the target strengthens legitimacy. Missing its deadline costs public trust.",15);
        else
        {
            Copy(tile,g.Promise+"    ·    "+g.Progress,18,null,true);
            Ribbon(tile,g.GoalFraction,Teal);
        }
        if(_snap?.PlayerTech is {} tech && _snap.TechTree is {} tree)
        {
            Copy(_page,"RESEARCH OUTLOOK",15,Parchment,true);
            var card=Sheet(_page);
            foreach(var b in tech.Branches.Where(x=>x.Target>=0).OrderBy(x=>x.MonthsLeft).Take(3))
            {
                var target=tree.Techs[b.Target];
                string eta=b.Focus<=0 || !double.IsFinite(b.MonthsLeft)?"No progress":$"{Math.Ceiling(b.MonthsLeft):N0} months";
                Copy(card,target.Name+"    /    "+eta+$"    ·    {b.Focus:P0} of research",16,null,true);
                Ribbon(card,b.Progress/Math.Max(.001,b.Cost),Teal);
                Copy(card,string.Join("   ·   ",target.Effects),14,InkLight);
            }
            Tap(card,"Set research priorities",()=>OpenSection("Technology"));
        }
        if(g.Promise=="")MeasureRows(d,Governance.Promises);
    }
    private void ShowIndustry(Folio d)
    {
        var s=_snap!;var r=d.Rules;
        var tile=Sheet(_page,true);
        var head=Row(tile);
        Copy(head,"Regional development    /    "+SiteName(d.Site),20,Parchment,true);
        if(d.Site>0)Tap(head,"Locate",()=>LocateWorld(d.Site));
        Copy(tile,$"Projects take {r.Construction} months. Select a province on the map and return here to survey it. A partner covers {r.Share:P0} and receives {r.Dividend:P0} of the public investment annually once operational.",14,InkLight);
        var site=Row(tile);
        if(_selected>0 && s.ProvinceController[_selected-1]==_seat)
            Tap(site,"Survey "+SiteName(_selected),()=>{Issue(new Assess{Nation=_seat,Site=_selected});},gold:true);
        else Tap(site,"Choose on map",CloseDesk,"Select a province and reopen F2, then Build.");
        var firm=new OptionButton{SizeFlagsHorizontal=FillDesk,FocusMode=Control.FocusModeEnum.None,ClipText=true};
        site.AddChild(firm);
        firm.AddItem("State funded",0);
        foreach(var company in d.Partners)firm.AddItem(company.Name,company.Id);
        firm.Select(Math.Max(0,firm.GetItemIndex(d.Investor)));
        firm.ItemSelected+=index=>{Issue(new Assess{Nation=_seat,Site=d.Site,Investor=firm.GetItemId((int)index)});};
        var stats=Row(tile);
        Figure(stats,"Treasury",$"{NationalMoney(d.Finance.Treasury)}");
        Figure(stats,"Jobs",d.Finance.Jobs.ToString("N0"));
        Figure(stats,"Payroll est.",$"{NationalMoney(d.Finance.Payroll)}");
        Figure(stats,"Partner fees / mo",$"{NationalMoney(d.Finance.Dividends)}");
        foreach(var x in d.Projects.OrderByDescending(x=>x.Completion))
        {
            var row=Row(Sheet(_page));
            var text=Stack(row);
            Copy(text,SiteName(x.Place)+"    /    "+d.Measures.First(q=>q.Key==x.Kind).Title+"    ·    "+
                (x.Completion<=d.Month?"Operational":"Due "+PrintDate(x.Completion)),15,Teal,true);
            if(x.Completion>d.Month)Ribbon(text,1-(x.Completion-d.Month)/(double)r.Construction,Parchment);
            Tap(row,"Locate",()=>LocateWorld(x.Place));
        }
        MeasureRows(d,Governance.WorksTypes);
    }
    private void ShowDeals(Folio d)
    {
        var s=_snap!;var r=d.Rules;
        string Country(int id)=>s.Nation(id).Name;
        string Describe(Package x)=>Country(x.From)+" → "+Country(x.To)+"    /    "+x.Kind.Replace('_',' ')+"    ·    "+
            (x.Support=="none"?"No transfer":x.Support+$" {NationalMoney(x.Amount)}")+"    ·    "+PrintDate(x.End);
        foreach(var x in d.Offers)
        {
            var row=Row(Sheet(_page,true));
            Copy(row,Describe(x),15);
            if(x.To!=_seat)continue;
            foreach(var act in new[]{"accept","decline"})
                Tap(row,act=="accept"?"Accept":"Decline",()=>Issue(new Negotiate{Nation=_seat,Other=x.From,Action=act}));
        }
        var card=Sheet(_page,true);
        Copy(card,"Bilateral negotiations",21,Parchment,true);
        Copy(card,$"Treasury {NationalMoney(d.Finance.Treasury)}     /     {d.Influence:N1} influence     /     A loan matures after {r.Months} months at a total premium of {r.Spread:P1}.",14,InkLight);
        var pick=Row(card);
        int foreign=_selected>0?s.ProvinceOwner[_selected-1]:0;
        var select=new OptionButton{SizeFlagsHorizontal=FillDesk,FocusMode=Control.FocusModeEnum.None,ClipText=true};
        pick.AddChild(select);
        select.AddItem("Choose a country",0);
        foreach(var country in s.Nations.Where(x=>x.Id!=_seat && x.Exists).OrderBy(x=>x.Name))select.AddItem(country.Name,country.Id);
        select.Select(Math.Max(0,select.GetItemIndex(d.Other)));
        void Review(int id){if(id>0)Issue(new Assess{Nation=_seat,Partner=id});}
        select.ItemSelected+=i=>Review(select.GetItemId((int)i));
        if(foreign>0 && foreign!=_seat)Tap(pick,"Talk to "+Country(foreign),()=>Review(foreign),gold:true);
        var support=Row(card);
        foreach(var key in Accords.Support)
        {
            string label=key=="none"?"Treaty alone":key=="grant"?"Add grant":"Add loan";
            Tap(support,label,()=>{_aid=key;WorldPage("Talks");},"Combine financial support with one treaty.",_aid==key);
        }
        if(d.Other!=0)
        {
            var options=d.Options.Where(x=>x.Package.Support==_aid).ToArray();
            var info=options.First();
            Copy(card,Country(d.Other)+(info.Human?"    ·    Human response required":$"    ·    Acceptance {info.Package.Score:N1}    /    {r.Benchmark:N0} needed")+$"    ·    Transfer {NationalMoney(info.Package.Amount)}",15,Teal,true);
            Copy(card,"Signing now commits the funds. A human partner must approve before funds change hands.",14,InkLight);
            foreach(var option in options)
            {
                var q=option.Package;
                var row=Row(Sheet(_page));
                var text=Stack(row,1);
                Copy(text,q.Kind.Replace('_',' ').ToUpperInvariant()+$"    /    {q.Fees:N1} influence",15,null,true);
                Copy(text,option.Problem??(q.Kind switch
                {
                    "trade"=>"Preferential commercial access to each other's markets.",
                    "research"=>"Pool research under a scientific agreement.",
                    "guarantee"=>"Commit to defending the other signatory.",
                    "access"=>"Grant military passage under the access treaty.",
                    _=>"Commit both parties to avoid aggression."
                }),14,option.Problem==null?InkLight:Copper);
                Tap(row,option.Human?"Propose":"Sign",()=>Issue(new Negotiate{Nation=_seat,Other=q.To,Kind=q.Kind,Support=q.Support}),option.Problem??"Commit these terms.",option.Problem==null).Disabled=option.Problem!=null;
            }
        }
        if(d.Deals.Length>0)Copy(_page,"SIGNED PACKAGES    /    Review dates",15,Parchment,true);
        foreach(var x in d.Deals)Copy(Sheet(_page),Describe(x),15);
    }
    private void ShowForces(Folio d)
    {
        var s=_snap!;var post=d.Command;
        var box=Sheet(_page,true);
        void Order(string cmd,int val=0)=>Issue(new Operations{Nation=_seat,Action=cmd,Value=val});
        var line=Row(box);
        Copy(line,"Operational readiness",22,Parchment,true);
        Tap(line,"Battle reports",()=>OpenDesk("Battles"));
        Tap(line,"Readiness",()=>OpenDesk("Readiness"),"Mobilize and review replacement needs.");
        if(_link!=null)Tap(line,post.Hold?"Short turns on":"Short turns off",()=>Order("hold"),$"All players stop on first land contact, a world crisis or every {d.Rules.Weeks} days at war.",post.Hold);
        var stats=Row(box);
        Figure(stats,"Land",post.Army.ToString("P1"),Teal);
        Figure(stats,"Air",post.Air.ToString("P1"),Teal);
        Figure(stats,"Navy",post.Naval.ToString("P1"),Teal);
        Figure(stats,"Free transports",post.Capacity.ToString("N0"));
        Copy(box,"Combat multipliers reflect your stockpiles and land posture. Low funding, missing inputs and sustained fighting deplete stocks.",14,InkLight);
        var choices=Row(box);
        foreach(int i in new[]{-1,0,1})
        {
            string label=i==0?"Balanced":i<0?"Conserve":"Press attack";
            Tap(choices,label,()=>Order("posture",i),i==0?"Standard combat and consumption.":i<0?$"Lose {d.Rules.Push:P0} power, reduce consumption and withdraw below {d.Rules.Retreat:P0} morale.":$"Gain {d.Rules.Push:P0} power and consume more equipment.",post.Posture==i);
        }
        Copy(_page,"PRODUCTION PRIORITY    /    Choose one stock to accelerate at the expense of the others.",14,Parchment,true);
        var cards=Row(_page,5);
        for(int i=0;i<post.Stores.Length;i++)
        {
            int index=i;
            var item=post.Stores[index];
            var col=Sheet(cards,index==post.Priority);
            Copy(col,item.Name,14,null,true);
            Copy(col,$"{item.Fraction:P0}   {item.Change:+0.0%;-0.0%;0.0%}",13,InkLight);
            Ribbon(col,item.Fraction,item.Fraction<.5?Copper:Teal);
            Tap(col,index==post.Priority?"Reset":"Prioritize",()=>Order("priority",index==post.Priority?-1:index),index==post.Priority?"Restore balanced production.":"Increase output for this category.");
        }
        if(s.PlayerMilitary is not {} forces)return;
        var orders=Sheet(_page);
        _group.RemoveWhere(id=>!forces.Armies.Any(a=>a.Id==id && !a.Guard));
        var dest=Row(orders);
        Copy(dest,"March orders    /    "+(_selected>0?SiteName(_selected):"Select a province"),17,Parchment,true);
        if(_selected>0)
        {
            Tap(dest,"Send group",()=>Issue(new Operations{Nation=_seat,Action="start",Value=_selected,Units=_group.OrderBy(x=>x).ToArray()}),"Replace current orders for the group. Naval transport is checked before deployment.",true).Disabled=_group.Count==0;
            Tap(dest,"Queue next",()=>Order("append",_selected),"Move on after all surviving armies assemble and secure the previous objective.").Disabled=post.Units.Length==0;
        }
        Tap(dest,"Pick on map",CloseDesk);
        if(post.Units.Length>0)Tap(dest,"Cancel orders",()=>Order("cancel"));
        if(post.Status!="")Copy(orders,post.Status+"   "+string.Join("  →  ",post.Objectives.Select(SiteName)),14,Teal);
        Copy(orders,"Check one or more armies. Choose a province on the map, then return with F2 and open Forces. A manual order detaches that army.",14,InkLight);
        foreach(var a in forces.Armies.OrderByDescending(x=>x.Id==_army).ThenBy(x=>x.Name))
        {
            bool busy=a.InBattle||a.AtSea||a.Retreating||a.Guard;
            var b=new CheckBox{Text=$"{a.Name}    ·    {a.LocationName}    ·    {a.Units} units    ·    {a.Supply:P0} supply"+(busy?"    ·    Busy":post.Units.Contains(a.Id)?"    ·    On orders":""),
                Disabled=busy,ButtonPressed=_group.Contains(a.Id)};
            b.Toggled+=on=>{if(on)_group.Add(a.Id);else _group.Remove(a.Id);WorldPage("Forces");};
            orders.AddChild(b);
        }
        MeasureRows(d,"mobilize");
    }
}
