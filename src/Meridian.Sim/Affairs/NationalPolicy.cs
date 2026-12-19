using Meridian.Sim.Cabinet;
using Meridian.Sim.Commands;
using Meridian.Sim.Corporations;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Systems;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Affairs;

public sealed partial class Statecraft
{
    public SortedDictionary<int,Ministry> Governments {get;set;} = new();
    public List<Works> Districts {get;set;} = new();
    public Ministry Get(int id)
    {
        if(!Governments.TryGetValue(id,out var m)) Governments[id]=m=new();
        return m;
    }
}

public sealed record Works(int Owner,int Place,string Kind,int Completion,int Firm,double Investment);
public sealed record Bill(string Kind,int Due,bool Lobbied);
public sealed record Promise(string Kind,double Start,double Goal,int Due);
public sealed partial class Ministry
{
    public Bill? Proposal {get;set;}
    public Promise? Mandate {get;set;}
    public int Wins {get;set;}
    public int Deals {get;set;}
    public int Minister {get;set;}=-1;
    public int CabinetUntil {get;set;}
    public string Statute {get;set;}="";
    public int LawUntil {get;set;}
    public int Gridlock {get;set;}
    public int Rate {get;set;}
    public int Tax {get;set;}
    public double Inflation {get;set;}
    public double Currency {get;set;}=1;
    public double LastBasket {get;set;}
    public int Mobilized {get;set;}
    public bool StockOrder {get;set;}
    public double StockInvoice {get;set;}
    public double Principal {get;set;}
    public int Maturity {get;set;}
    public int LastAuction {get;set;}
    public int Reconstruction {get;set;}
    public double Jobs {get;set;}
    public double Wages {get;set;}
    public int LastPolicy {get;set;}
    public int LastTax {get;set;}
    public double LastTreasury {get;set;}
    public double CashFlow {get;set;}
    public int LastElection {get;set;}
    public int LastGovernment {get;set;}
}

public sealed record Measure(string Key,string Title,string Detail,double Cost,double Influence,string? Reason=null);

/// <summary>Legislation and spending orders are re-priced and validated on the host before changing national or provincial state.</summary>
[CommandType("statecraft.policy")]
public sealed class Enact : IPlayerCommand
{
    public int Nation {get;set;}
    public string Key {get;set;}="";
    public int Province {get;set;}
    public int Firm {get;set;}
    public string? Validate(Simulation sim)
    {
        if(!DiplomacyActions.Valid(sim.State,Nation)) return "No active government.";
        var option=Governance.Quote(sim,Nation,Key,Province,Firm);
        return option?.Reason ?? (option==null?"Unknown measure.":null);
    }
    public void Apply(Simulation sim) => Governance.EnactNow(sim,this);
}

public sealed partial class Governance : ISimSystem
{
    public string Name=>"government_programs";
    public static readonly string[] WorksTypes=["steel","semiconductors","food","arsenal","academy","rail","port","hospital","rebuild","constabulary"];
    public static readonly string[] Bills=["research","welfare","procurement","integrity","charter"];
    public static readonly string[] Promises=["growth","science","jobs","trade","debt","stability"];
    public static readonly string[] Ministers=["Treasury","Defence","Science"];
    public static readonly string[] Options=["refill","lobby","loosen","neutral","tighten","progressive","corporate","flat","bonds","mobilize","relief","security"];
    public static int Month(GameState s)=>CabinetSystem.Month(s);

    public static double Vote(NationState n,Ministry m,PolicyBook p)
    {
        var f=n.Politics.Factions;
        double total=f.Sum(x=>x.Influence);
        double support=total>0?f.Sum(x=>x.Influence*x.Satisfaction)/total:n.Politics.Approval;
        return Math.Clamp((1-p.LegitimacyWeight)*support + p.LegitimacyWeight*n.Politics.Legitimacy +
            (m.Proposal?.Lobbied==true?p.VoteBonus:0) - n.Military.WarExhaustion*p.LegitimacyWeight,0,100);
    }
    public static double Score(GameState s,NationState n,Ministry m,string key) => key switch
    {
        "growth"=>n.Economy.Gdp,"science"=>n.Tech.KnownCount,"trade"=>m.Deals,
        "jobs"=>s.Affairs.Districts.Count(x=>x.Owner==n.Id && x.Completion<=Month(s)),
        "debt"=>-n.Economy.DebtRatio,"stability"=>n.Politics.Legitimacy,_=>0
    };
    public static double Target(double v,string key,PolicyBook p)=>key switch
    {
        "growth"=>v*(1+p.TargetGrowth),"science"=>v+p.TargetTech,"trade"=>v+p.TargetAccords,
        "jobs"=>v+p.TargetJobs,"debt"=>Math.Min(0,v+p.TargetPower),_=>Math.Min(100,v+p.GoalReward)
    };
    public static string GoalTitle(string key)=>key switch
    {
        "growth"=>"Expand GDP","science"=>"Discover technologies","trade"=>"Conclude international deals",
        "jobs"=>"Complete regional projects","debt"=>"Lower debt / GDP",_=>"Restore legitimacy"
    };
    public static string GoalValue(string key,double value)=>key switch
    {
        "growth"=>$"${value:N2}bn","debt"=>(-value).ToString("P1"),_=>value.ToString("N0")
    };

    public static Measure? Quote(Simulation sim,int id,string key,int province=0,int firm=0)
    {
        var s=sim.State;
        var p=PolicyBook.For(sim);
        var n=s.Nation(id);
        var m=s.Affairs.Governments.GetValueOrDefault(id)??new Ministry();
        var t=Month(s);
        var e=n.Economy;
        Measure Q(string title,string detail,double cost=0,double influence=0,string? reason=null) =>
            new(key,title,detail,cost,influence,reason??(cost>0 && e.Treasury<cost?"Treasury too low":influence>n.Diplomacy.Influence?"Insufficient influence":null));
        if(key=="refill")
        {
            int oil=GoodsCatalog.For(sim.Content).IndexOf("oil");
            double target=n.Trade.Demand[oil]*p.ReserveMonths/12;
            return Q(m.StockOrder?"Cancel purchases":"Rebuild oil reserves",
                $"Buy up to {p.ReplenishRate:P0} of monthly use at the clearing price until reserves reach {p.ReserveMonths:N1} months. Buyers get priority over stockpiles. Invoices appear next month.",
                reason:m.StockOrder?null:s.Affairs.Active.Any(x=>x.Good==oil && x.Recovered==0)?"Oil emergency underway":
                WorldMarkets.Reserve(s,id,p,oil)>=target?"Stocks full":e.Treasury<=0?"Treasury empty":null);
        }
        if(WorksTypes.Contains(key))
        {
            if(province<1 || province>s.Provinces.Count) return Q(key,"Select a province",reason:"No site");
            var site=s.Province(province);
            var districts=s.Affairs.Districts;
            var company=Corp.Get(s,firm);
            double cash=e.Gdp*p.PlantCost;
            bool occupied=site.Owner!=id;
            string? problem=site.Controller!=id || site.Flooded?"No control":
                occupied && key is not ("rebuild" or "constabulary")?"Only relief or security works under occupation":
                key=="port" && sim.Map.Province(province).SeaNeighbors.Count==0?"Requires a coast":
                key=="rebuild" && site.WarDamage+site.BombDamage<=0?"No damage":
                districts.Any(x=>x.Place==province && x.Kind==key)?"Already built or ordered":
                districts.Count(x=>x.Owner==id && x.Completion>t)>=p.ProjectLimit?"Queue full":
                districts.Count(x=>x.Place==province)>=p.CapacityMax?"Site full":
                firm!=0 && (company==null || company.Wealth<cash*p.PrivateShare || Corp.Banned(s,id,firm) || company.Home!=id && company.Relations.GetValueOrDefault(id)<=0)?"Partner unavailable":null;
            string description=key switch
            {
                "steel" or "food" or "semiconductors"=>$"+{p.PlantExpansion:P0} domestic capacity per site, subject to inputs",
                "academy"=>$"+{p.LabGain:P1} research capacity, subject to staff",
                "arsenal"=>"Raises equipment production using domestic steel and chips",
                "rail" or "port"=>"Increases provincial infrastructure and employment",
                "hospital"=>"Increases regional human capital and public trust",
                "constabulary"=>"Reduces separatism and raises the security presence",
                _=>"Repairs bombing and war damage"
            };
            string name=key switch{"steel"=>"Steel mill","food"=>"Agricultural cooperative","semiconductors"=>"Chip foundry","rail"=>"Rail terminal","academy"=>"Research university","port"=>"Deepwater port","rebuild"=>"Reconstruction crews","constabulary"=>"Local constabulary","hospital"=>"Regional hospital",_=>"Defence plant"};
            return Q(name,description,cash*(firm==0?1:1-p.PrivateShare),0,problem);
        }
        if(Bills.Contains(key))
        {
            string desc=key switch
            {
                "research"=>$"Innovation grants raise research {p.CabinetBonus:P0}.",
                "welfare"=>"Household grants improve faction satisfaction.",
                "procurement"=>"Defence contracts increase equipment output.",
                "integrity"=>"Investigators recover a share of corruption losses.",
                _=>"A constitutional charter raises legitimacy and influence income."
            };
            return Q(key switch{"research"=>"University grants","welfare"=>"Living standards","procurement"=>"Defence procurement","integrity"=>"Independent audit",_=>"Constitutional charter"},
                desc+$" Vote in {p.LegislativeTime} months. Replaces current law for {p.Term} months at ${e.Gdp*p.Installment:N3}bn/mo.",0,p.GovernmentCost,
                m.Proposal!=null?"Bill already pending":m.Gridlock>t?"Legislative deadlock":null);
        }
        if(Promises.Contains(key))
        {
            var v=Score(s,n,m,key);
            var goal=Target(v,key,p);
            return Q(GoalTitle(key),GoalValue(key,v)+" → "+GoalValue(key,goal)+$" in {p.YearsGoal} years. ±{p.GoalReward:0} legitimacy.",reason:m.Mandate!=null?"Commitment active":goal<=v?"Already achieved":null);
        }
        int minister=Array.IndexOf(Ministers,key);
        if(minister>=0) return Q(key+" minister",minister==0?"Cheaper debt service":minister==1?"Increased equipment output":"Increased research",0,p.GovernmentCost,m.CabinetUntil>t?"Appointment active":null);
        string? rate=m.LastPolicy>=t?"Review next month":null;
        string? tax=m.LastTax>=t?"Review next month":null;
        return key switch
        {
            "lobby"=>Q("Whip votes",$"+{p.VoteBonus} support for this bill",0,p.LobbyCost,m.Proposal is not {Lobbied:false}?"No eligible vote":null),
            "loosen" or "neutral" or "tighten"=>Q(key=="loosen"?"Ease rates":key=="tighten"?"Tighten rates":"Neutral rates",
                key=="neutral"?"Return to market rates":$"{(key=="loosen"?"−":"+")}{p.RateStep:P1} borrowing cost. {(key=="loosen"?"Higher":"Lower")} inflation pressure.",reason:rate),
            "corporate" or "progressive" or "flat"=>Q(key=="corporate"?"Corporate levy":key=="progressive"?"Progressive bands":"Uniform tax",
                key=="flat"?"Return to standard collection":key=="corporate"? $"Add {p.PolicyDrag:P1} tax on manufacturing and services. Those sectors also lose {p.PolicyDrag:P1} output.":$"Raise an extra {p.PolicyDrag*p.ReleaseShare:P2} of GDP per year and improve household support.",reason:tax),
            "bonds"=>Q("Issue public bonds",$"+${e.Gdp*p.BondShare:N2}bn to cash and debt. Principal due in {p.BondYears} years.",reason:e.DefaultMonthsLeft>0||m.LastAuction>t||m.Principal>0?"Bond issue unavailable":null),
            "mobilize"=>Q("Mobilize reserves",$"+{p.ReserveCall:P0} of manpower pool up to the cap. Lower output for {p.CallMonths} months.",e.Gdp*p.CallCost,0,
                 m.Mobilized>t?"Already mobilized":n.Military.Manpower>=n.Military.ManpowerMax?"Pool full":null),
            "relief" or "security"=>Q(key=="relief"?"Civil administration":"Military rule",
                key=="relief"?$"Spend ${e.Gdp*p.Installment:N3}bn per month while governing disputed provinces to repair damage and ease separatism.":"Prioritize security. Local hostility rises and damaged infrastructure takes longer to recover.",
                0,p.DealCost),_=>null
        };
    }

    public static void EnactNow(Simulation sim,Enact cmd)
    {
        var s=sim.State;
        var w=s.Affairs;
        var n=s.Nation(cmd.Nation);
        var m=w.Get(n.Id);
        var p=PolicyBook.For(sim);
        var opt=Quote(sim,n.Id,cmd.Key,cmd.Province,cmd.Firm)!;
        var t=Month(s);
        string key=cmd.Key;
        var e=n.Economy;
        n.Diplomacy.Influence-=opt.Influence;
        Meridian.Sim.Finance.Ledger.Post(e, "Policy measures", -(opt.Cost));
        if(WorksTypes.Contains(key))
        {
            var partner=Corp.Get(s,cmd.Firm);
            if(partner!=null) partner.Wealth-=e.Gdp*p.PlantCost*p.PrivateShare;
            w.Districts.Add(new(n.Id,cmd.Province,key,t+p.PlantMonths,cmd.Firm,opt.Cost));
        }
        else if(Bills.Contains(key)) m.Proposal=new(key,t+p.LegislativeTime,false);
        else if(Promises.Contains(key))
        {
            double start=Score(s,n,m,key);
            m.Mandate=new(key,start,Target(start,key,p),t+12*p.YearsGoal);
        }
        else if(Ministers.Contains(key)){m.Minister=Array.IndexOf(Ministers,key);m.CabinetUntil=t+p.Term;}
        else switch(key)
        {
            case "refill":m.StockOrder=!m.StockOrder;break;
            case "lobby": m.Proposal=m.Proposal! with {Lobbied=true};break;
            case "tighten": case "loosen":case "neutral": m.Rate=key=="tighten"?1:key=="loosen"?-1:0;m.LastPolicy=t;break;
            case "corporate":case "progressive":case "flat":m.Tax=key=="corporate"?1:key=="progressive"?-1:0;m.LastTax=t;break;
            case "bonds":
                m.Principal=e.Gdp*p.BondShare;m.Maturity=t+12*p.BondYears;m.LastAuction=m.Maturity;
                Meridian.Sim.Finance.Ledger.Post(e, "Bond issue", (m.Principal));Meridian.Sim.Finance.Ledger.Debt(e, "Bond issue", m.Principal);break;
            case "mobilize":
                n.Military.Manpower=Math.Min(n.Military.ManpowerMax,n.Military.Manpower+p.ReserveCall*n.Military.ManpowerMax);
                m.Mobilized=t+p.CallMonths;break;
            case "relief":case "security":m.Reconstruction=key=="relief"?1:-1;break;
        }
        CabinetSystem.Log(sim,n.Id,"Policy",opt.Title,opt.Detail,cmd.Province);
        w.Revision++;
        s.EconomyRevision++;
        DiplomacyModel.Touch(s);
    }
}
