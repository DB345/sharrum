using Meridian.Sim.Cabinet;
using Meridian.Sim.Commands;
using Meridian.Sim.Corporations;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Affairs;

// A player can request a precise quote from the host without transmitting hidden AI state.
public sealed partial class Ministry
{
    public int Partner {get;set;}
    public int Site {get;set;}
    public int Investor {get;set;}
}

[CommandType("statecraft.assess")]
public sealed class Assess : IPlayerCommand
{
    public int Nation {get;set;}
    public int Partner {get;set;}
    public int Site {get;set;}
    public int Investor {get;set;}
    public string? Validate(Simulation sim)
    {
        var s=sim.State;
        if(!DiplomacyActions.Valid(s,Nation))return "No government.";
        if(Partner!=0)return Partner==Nation || !DiplomacyActions.Valid(s,Partner)?"Select another country.":null;
        if(Site<1 || Site>s.Provinces.Count || s.Province(Site).Controller!=Nation)return "Select a province you control.";
        return Investor!=0 && !Folio.Companies(s,Nation).Any(x=>x.Id==Investor)?"No available partner.":null;
    }
    public void Apply(Simulation sim)
    {
        var m=sim.State.Affairs.Get(Nation);
        if(Partner>0)m.Partner=Partner;
        else {m.Site=Site;m.Investor=Investor;}
        sim.State.Affairs.Revision++;
    }
}

public record Company(int Id,string Name);
public record DispatchCard(int Id,int Place,int Origin,string Title,string Story,string Good,string Gate,
    bool Closed,bool Embargo,bool Easing,bool Cleared,int End,double Change,double SupplyChange,double ImportShare,double Shortage,
    double Lost,double GlobalGap,double Reserve,double Cut,string Status,string[] Actions,int Votes,string[] Voters);
public record Incident(int Index,string Title,string Good,int Place,int Origin,double Chance,bool CanStart);
public record Stock(string Name,double Fraction,double Change);
public record CommandPost(int[] Units,int[] Objectives,string Status,int Priority,int Posture,bool Hold,
    int Capacity,Stock[] Stores,double Army,double Air,double Naval);
public record Administration(string Minister,string Law,string Bill,double Vote,int Due,bool Lobby,
    string Promise,string Progress,double GoalFraction,int Wins,int Deals,string Election,int Mode);
public record Accounts(double Treasury,double Gdp,double Balance,double Interest,double Price,double Exchange,
    double Flow,double Costs,double Levy,double Jobs,double Payroll,double Dividends,double Bonds,int Due,double Science,int Tax,int Rate,double OilMonths,double StockInvoice);
public record RulesView(double Release,double Ration,double Cost,double Enforce,double Cut,double Open,double Summit,int Quorum,
    int Construction,double Share,double Dividend,double Required,int Weeks,double Benchmark,int Months,double Spread,int Term,double Push,double Retreat);
public record Folio(int Revision,int Latest,int Month,double Influence,DispatchCard[] Crises,Incident[] Risks,Dispatch[] News,
    CommandPost Command,Administration State,Accounts Finance,RulesView Rules,Measure[] Measures,
    int Site,int Investor,Company[] Partners,Works[] Projects,int Other,Terms[] Options,Package[] Offers,Package[] Deals)
{
    /// <summary>Departments that ministers can run, with the current order and latest acts.</summary>
    public DepartmentLine[] Departments {get;init;}=Array.Empty<DepartmentLine>();

    public static Company[] Companies(GameState s,int id)=>s.Corporations.Corporations
        .Where(x=>!Corp.Banned(s,id,x.Id) && (x.Home==id||x.Relations.GetValueOrDefault(id)>0))
        .OrderByDescending(x=>x.Relations.GetValueOrDefault(id)).ThenBy(x=>x.Id).Select(x=>new Company(x.Id,x.Name)).ToArray();

    public static Folio? Build(Simulation sim,int id)
    {
        var s=sim.State;
        if(!DiplomacyActions.Valid(s,id)||!sim.Content.Documents.ContainsKey("statecraft.json")||s.Market.Price.Length==0)return null;
        var w=s.Affairs;
        int now=Governance.Month(s);
        var p=PolicyBook.For(sim);
        var n=s.Nation(id);var e=n.Economy;var tr=n.Trade;
        var m=w.Governments.GetValueOrDefault(id)??new Ministry();
        var rules=new RulesView(p.ReleaseRate,p.RationRate,p.RationCost,p.CloseCost,p.CutCost,p.ReopenCost,p.SummitCost,p.SummitSize,
            p.PlantMonths,p.PrivateShare,p.Ownership,p.WhipTarget,p.PauseDays,p.AccordScore,p.AccordMonths,p.BondSpread,p.Term,p.Push,p.RetreatPoint);
        double Ratio(double a,double b)=>b>0?a/b:0;
        DispatchCard Read(Disruption a)
        {
            var r=p.Risks[a.Index];int g=a.Good;
            var actions=new[]{"release","ration","summit","cut","close","open"}.Where(k=>
                new Respond{Nation=id,Id=a.Id,Action=k}.Validate(sim)==null).ToArray();
            string why=r.Origin==0?"":s.Nation(r.Origin).Name+" and "+(s.Nation(a.Rival).Name is "United States" or "United Kingdom"?"the ":"")+s.Nation(a.Rival).Name+" went to war. ";
            return new(a.Id,r.Place,r.Origin,r.Title,why+r.Story,GoodsCatalog.For(sim.Content).Goods[g].Name,WorldMarkets.GateName(sim,r),
                a.Closed,a.Embargo,a.Recovered>0,a.Cleared,a.Expires,Ratio(s.Market.Price[g]-a.StartPrice,a.StartPrice),
                Ratio(s.Market.Supply[g]-a.StartSupply,a.StartSupply),Ratio(tr.Imports[g],tr.Demand[g]),tr.Shortage[g],a.Withheld,
                Ratio(s.Market.Unmet[g],s.Market.Demand[g]),r.Good=="oil"?Ratio(WorldMarkets.Reserve(s,id,p,g)*12,tr.Demand[g]):-1,
                WorldMarkets.Fraction(a,r,id,p,now),a.Plans.GetValueOrDefault(id,""),actions,a.Pledges.Count,
                a.Pledges.Select(x=>s.Nation(x).Name).ToArray());
        }
        var risks=p.Risks.Select((r,i)=>new Incident(i,r.Title,r.Good,r.Place,r.Origin,r.Chance,
            r.Origin==id && new Respond{Nation=id,Action="initiate",RiskIndex=i}.Validate(sim)==null)).ToArray();
        var command=new CommandPost(m.Forces.ToArray(),m.Objectives.ToArray(),m.OrderReport,m.Priority,m.Posture,m.HoldTurn,
            Naval.FreeCapacity(sim,id),Governance.EquipmentTypes.Select((key,i)=>new Stock(key,m.Stores[i],m.Change[i])).ToArray(),
            Governance.Factor(sim,id,0),Governance.Factor(sim,id,1),Governance.Factor(sim,id,2));
        string promise="",progress="";
        double fraction=0;
        if(m.Mandate is {} goal)
        {
            promise=Governance.GoalTitle(goal.Kind);
            double value=Governance.Score(s,n,m,goal.Kind);
            fraction=Math.Clamp(Ratio(value-goal.Start,goal.Goal-goal.Start),0,1);
            progress=Governance.GoalValue(goal.Kind,value)+" of "+Governance.GoalValue(goal.Kind,goal.Goal)+" by "+CabinetSystem.DateOf(goal.Due);
        }
        var government=new Administration(m.Minister>=0?Governance.Ministers[m.Minister]+" until "+CabinetSystem.DateOf(m.CabinetUntil):"Vacant",
            m.Statute!=""?m.Statute+" until "+CabinetSystem.DateOf(m.LawUntil):"None",m.Proposal?.Kind??"",
            Governance.Vote(n,m,p),m.Proposal?.Due??0,m.Proposal?.Lobbied==true,promise,progress,fraction,m.Wins,m.Deals,
            n.Politics.NextElectionDay>s.Clock.Date.DayNumber?Core.GameDate.FromDayNumber(n.Politics.NextElectionDay).ToString():"No scheduled vote",m.Reconstruction);
        int oil=GoodsCatalog.For(sim.Content).IndexOf("oil");
        var accounts=new Accounts(e.Treasury,e.Gdp,e.Balance,Math.Max(0,e.InterestRate+e.RateShift),m.Inflation,m.Currency,
            m.CashFlow,e.ProgramSpending,e.PolicyRevenue,m.Jobs,m.Wages,m.Dividends,m.Principal,m.Maturity,m.Research,m.Tax,m.Rate,Ratio(WorldMarkets.Reserve(s,id,p,oil)*12,tr.Demand[oil]),m.StockInvoice);
        int site=m.Site>0&&s.Province(m.Site).Controller==id?m.Site:n.Capital;
        int firm=m.Site==site?m.Investor:0;
        var measures=Governance.WorksTypes.Concat(Governance.Ministers).Concat(Governance.Bills)
            .Concat(Governance.Promises).Concat(Governance.Options)
            .Select(key=>Governance.Quote(sim,id,key,site,firm)!).ToArray();
        int partner=DiplomacyActions.Valid(s,m.Partner)?m.Partner:0;
        var terms=partner==0?Array.Empty<Terms>():Accords.Treaties.SelectMany(k=>Accords.Support.Select(a=>Accords.Quote(sim,id,partner,k,a))).ToArray();
        return new(w.Revision,w.Headlines.LastOrDefault(x=>x.Category=="Crisis")?.Id??0,now,n.Diplomacy.Influence,
            w.Active.OrderBy(a=>a.Recovered).ThenByDescending(a=>a.Id).Select(Read).ToArray(),risks,w.Headlines.ToArray(),
            command,government,accounts,rules,measures,site,firm,Companies(s,id),w.Districts.Where(x=>x.Owner==id).ToArray(),
            partner,terms,w.Offers.Where(x=>x.To==id||x.From==id).ToArray(),w.Deals.Where(x=>x.To==id||x.From==id).ToArray())
            {Departments=Affairs.Departments.Lines(n)};
    }
}
