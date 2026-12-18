using Meridian.Sim.Cabinet;
using Meridian.Sim.Commands;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Military;
using Meridian.Sim.Systems;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Affairs;

public sealed partial class Statecraft
{
    public int Serial {get;set;}
    public List<Disruption> Active {get;set;} = new();
    public SortedDictionary<int,int> Cooldown {get;set;} = new();
    public List<Dispatch> Headlines {get;set;} = new();
    public int LastWar {get;set;} = -1;
    public int LastReview {get;set;} = -1;
    public SortedDictionary<int,double> Reserves {get;set;} = new();
    public int Revision {get;set;}
}

public sealed class Disruption
{
    public int Id {get;set;}
    public int Index {get;set;}
    public int Good {get;set;}
    public int Began {get;set;}
    public int Expires {get;set;}
    public int Rival {get;set;}
    public int Recovered {get;set;}
    public bool Closed {get;set;}
    public bool ControlsClosure {get;set;}
    public bool Embargo {get;set;}
    public bool Cleared {get;set;}
    public double StartPrice {get;set;}
    public double StartSupply {get;set;}
    public double Withheld {get;set;}
    public SortedDictionary<int,string> Plans {get;set;} = new();
    public List<int> Pledges {get;set;} = new();
}

/// <summary>War and shortages can interrupt world supply. Effects run before market clearing, never on UI refresh.</summary>
public sealed class WorldMarkets : ISimSystem
{
    public string Name => "shipping";
    public static void Print(Simulation sim,string category,string title,string body,int place=0)
    {
        var s=sim.State;
        var w=s.Affairs;
        w.Headlines.Add(new(++w.Serial,s.Clock.Date.DayNumber,category,title,body,place));
        while(w.Headlines.Count>PolicyBook.For(sim).NewsLimit) w.Headlines.RemoveAt(0);
        w.Revision++;
        foreach(var n in s.Nations.Where(n=>s.IsHuman(n.Id))) CabinetSystem.Log(sim,n.Id,category,title,body,place);
    }

    public static bool Controls(Simulation sim,Risk r)
        => r.Channel!="" && sim.Map.Chokepoints.First(x=>x.Id==r.Channel).ControllingProvinces.Any(p=>sim.State.Province(p).Controller==r.Origin);

    internal static void Gate(Simulation sim,Disruption a,Risk r,bool close)
    {
        if (r.Channel=="" || a.Closed==close) return;
        var s=sim.State;
        var gates=s.Market.ClosedChokepoints;
        if(close)
        {
            a.ControlsClosure=!gates.Contains(r.Channel);
            if(a.ControlsClosure) { gates.Add(r.Channel); gates.Sort(StringComparer.Ordinal); }
        }
        else if(a.ControlsClosure) gates.Remove(r.Channel);
        a.Closed=close;
        a.Cleared=false;
        TradeRoutes.Invalidate(sim);
        s.EconomyRevision++;
    }

    public static Disruption Start(Simulation sim,int index,int rival,bool embargo,bool closed)
    {
        var s=sim.State;
        var w=s.Affairs;
        var p=PolicyBook.For(sim);
        int m=CabinetSystem.Month(s);
        var r=p.Risks[index];
        int good=GoodsCatalog.For(sim.Content).IndexOf(r.Good);
        var a=new Disruption{Id=++w.Serial,Index=index,Good=good,Began=m,Expires=m+p.Duration,Rival=rival,
            Embargo=embargo,StartPrice=s.Market.Price[good],StartSupply=s.Market.Supply[good]};
        // Freeze initial stock volumes before prices and rationing alter measured demand.
        if(r.Good=="oil")
            foreach(var n in s.Nations.Where(n=>n.Exists))
                w.Reserves.TryAdd(n.Id,n.Trade.Demand[good]*p.ReserveMonths/12);
        w.Active.Add(a);
        if(closed && Controls(sim,r)) Gate(sim,a,r,true);
        string why=r.Origin==0 ? "Multiple economies are under stress." :
            $"{s.Nation(r.Origin).Name} is at war with {s.Nation(rival).Name}.";
        Print(sim,"Crisis",r.Title,why+" "+r.Story+(a.Closed?" "+GateName(sim,r)+" is closed to trade.":"")+
            (embargo?" "+s.Nation(r.Origin).Name+" suspended exports.":""),r.Place);
        return a;
    }
    public static string GateName(Simulation sim,Risk r) => sim.Map.Chokepoints.FirstOrDefault(x=>x.Id==r.Channel)?.Name??"";
    public static void Ease(Simulation sim,Disruption a,string reason)
    {
        if (a.Recovered>0) return;
        var p=PolicyBook.For(sim);
        var r=p.Risks[a.Index];
        Gate(sim,a,r,false);
        a.Embargo=false;
        a.Cleared=false;
        a.Recovered=CabinetSystem.Month(sim.State);
        a.Expires=a.Recovered+p.Recovery;
        Print(sim,"Recovery",r.Title+" eases",reason+" Emergency restrictions are lifting. Expect supplies to recover over "+p.Recovery+" months.",r.Place);
    }

    public void OnDay(Simulation sim)
    {
        var s=sim.State;
        if(!sim.Content.Documents.ContainsKey("statecraft.json") || s.Market.Price.Length==0) return;
        var w=s.Affairs;
        if(w.LastWar==s.Military.NextWar) return;
        w.LastWar=s.Military.NextWar;
        Review(sim,false);
    }

    private static void Review(Simulation sim,bool monthly)
    {
        var s=sim.State;
        var w=s.Affairs;
        int now=CabinetSystem.Month(s);
        var p=PolicyBook.For(sim);
        for(int i=0;i<p.Risks.Length && w.Active.Count<p.Disruptions;i++)
        {
            var r=p.Risks[i];
            if(w.Cooldown.GetValueOrDefault(i)>now || w.Active.Any(a=>a.Index==i)) continue;
            int rival=0;
            if(r.Origin>0)
            {
                if(!DiplomacyActions.Valid(s,r.Origin)) continue;
                var war=s.Military.Wars.FirstOrDefault(z=>z.Involves(r.Origin));
                if(war==null) continue;
                rival=war.Side(r.Origin)>0 ? war.DefenderLeader : war.AttackerLeader;
            }
            else
            {
                if(!monthly) continue;
                bool credit=r.Good!="food";
                if(s.Nations.Count(n=>n.Exists && n.Crises.Active(credit?Emergency.FinancialCrash:Emergency.WaterShortage))
                    < (credit?p.CreditCount:p.WaterCount)) continue;
            }
            // One roll per eligible commodity per month. Derivation never consumes combat rolls.
            var rng=s.Rng.Derive(0x53484f434bUL+(ulong)(now*p.Risks.Length+i));
            w.Cooldown[i]=now+1;
            if(!rng.Chance(r.Chance*(monthly && r.Origin>0?p.WarRepeat:1))) continue;
            bool automated=r.Origin>0 && !s.IsHuman(r.Origin);
            bool cut=automated && rng.Chance(r.Chance);
            Start(sim,i,rival,cut,automated && rng.Chance(p.Escalate) && Controls(sim,r)
                && TradeRoutes.RetainsAccess(sim,r.Origin,r.Channel));
        }
    }
    public void OnMonth(Simulation sim)
    {
        var s=sim.State;
        if(!sim.Content.Documents.ContainsKey("statecraft.json") || s.Market.Price.Length==0) return;
        var w=s.Affairs;
        int now=CabinetSystem.Month(s);
        if(w.LastReview==now) return;
        w.LastReview=now;
        var p=PolicyBook.For(sim);
        foreach(var a in w.Active.ToArray())
        {
            var r=p.Risks[a.Index];
            if(a.Recovered>0)
            {
                if(now>=a.Expires)
                {
                    w.Active.Remove(a);
                    w.Cooldown[a.Index]=now+p.Cooldown;
                    Print(sim,"Recovery",r.Title+" ends","Emergency limits expired. Normal market allocation has resumed.",r.Place);
                }
                continue;
            }
            if((r.Origin>0 && (!DiplomacyActions.Valid(s,r.Origin) || !MilitaryModel.AtWar(s,r.Origin,a.Rival))) ||
                (a.Closed && !Controls(sim,r))) { Ease(sim,a,"The original cause has ended.");continue; }
            if(now>=a.Expires){ Ease(sim,a,"Exporters and shippers agreed to restore deliveries.");continue; }
            var rng=s.Rng.Derive(0x48524d5aUL+(ulong)(now*10000+a.Id));
            if(r.Origin>0 && !a.Closed && !s.IsHuman(r.Origin) && Controls(sim,r) && rng.Chance(p.Escalate)
                && TradeRoutes.RetainsAccess(sim,r.Origin,r.Channel))
            {
                Gate(sim,a,r,true);
                Print(sim,"Crisis",GateName(sim,r)+" closes","Commercial traffic must reroute. Suppliers have suspended additional exports.",r.Place);
            }
            foreach(var n in s.Nations.Where(n=>n.Exists && !s.IsHuman(n.Id) && n.Id!=r.Origin && n.Trade.Demand[a.Good]>0))
            {
                if(a.Recovered>0)break;
                if(n.Trade.Shortage[a.Good]<=0) continue;
                if(!a.Plans.ContainsKey(n.Id))
                {
                    var action=new Respond{Nation=n.Id,Id=a.Id,Action=a.Good==GoodsCatalog.For(sim.Content).IndexOf("oil")?"release":"ration"};
                    if(action.Validate(sim)!=null) action.Action="ration";
                    if(action.Validate(sim)==null) action.Apply(sim);
                }
                if(rng.Chance(p.AiPledge))
                {
                    var pledge=new Respond{Nation=n.Id,Id=a.Id,Action="summit"};
                    if(pledge.Validate(sim)==null) pledge.Apply(sim);
                }
            }
        }
        Review(sim,true);
    }

    public static double Fraction(Disruption a,Risk r,int id,PolicyBook p,int now)
    {
        double cut=r.Origin==0?r.Impact:id==r.Origin?(a.Embargo?1:r.Impact*p.ReleaseShare):
            r.Others.Contains(id)?r.Shipping*(a.Closed || r.Channel==""?1:p.ReleaseShare):0;
        if(a.Recovered>0) cut*=Math.Clamp((a.Expires-now)/(double)(p.Recovery+1),0,1);
        return cut;
    }
    public static double Reserve(GameState s,int id,PolicyBook p,int oil)
        => s.Affairs.Reserves.GetValueOrDefault(id,s.Nation(id).Trade.Demand[oil]*p.ReserveMonths/12);
}

[CommandType("markets.respond")]
public sealed class Respond : IPlayerCommand
{
    public int Nation {get;set;}
    public int Id {get;set;}
    public string Action {get;set;}="";
    public int RiskIndex {get;set;}=-1;
    public string? Validate(Simulation sim)
    {
        var s=sim.State;
        var p=PolicyBook.For(sim);
        if(!DiplomacyActions.Valid(s,Nation)) return "No active government.";
        if(Action=="initiate")
        {
            if(RiskIndex<0 || RiskIndex>=p.Risks.Length || p.Risks[RiskIndex].Origin!=Nation || !MilitaryModel.AtWar(s,Nation)) return "No eligible conflict.";
            if(s.Affairs.Active.Count>=p.Disruptions || s.Affairs.Active.Any(x=>x.Index==RiskIndex) ||
                s.Affairs.Cooldown.GetValueOrDefault(RiskIndex)>CabinetSystem.Month(s)+1) return "Export controls unavailable.";
            return s.Nation(Nation).Diplomacy.Influence<p.CutCost?"Insufficient influence.":null;
        }
        var a=s.Affairs.Active.FirstOrDefault(x=>x.Id==Id);
        if(a==null || a.Recovered>0) return "Emergency has passed.";
        var r=p.Risks[a.Index];
        double inf=s.Nation(Nation).Diplomacy.Influence;
        return Action switch
        {
            "release" when r.Good=="oil" && !a.Plans.ContainsKey(Nation) && WorldMarkets.Reserve(s,Nation,p,a.Good)>0 => null,
            "ration" when !a.Plans.ContainsKey(Nation) => null,
            "summit" when !a.Pledges.Contains(Nation) && inf>=p.SummitCost => null,
            "close" when r.Origin==Nation && !a.Closed && WorldMarkets.Controls(sim,r) && inf>=p.CloseCost => null,
            "cut" when r.Origin==Nation && !a.Embargo && inf>=p.CutCost => null,
            "open" when r.Origin==Nation && (a.Embargo || a.Closed) && inf>=p.ReopenCost => null,
            _ => "Response unavailable. Check influence, prior commitments and control of the strait."
        };
    }
    public void Apply(Simulation sim)
    {
        var s=sim.State;
        var p=PolicyBook.For(sim);
        var n=s.Nation(Nation);
        var w=s.Affairs;
        w.Revision++;
        if(Action=="initiate")
        {
            var war=s.Military.Wars.First(x=>x.Involves(Nation));
            n.Diplomacy.Influence-=p.CutCost;
            WorldMarkets.Start(sim,RiskIndex,war.Side(Nation)>0?war.DefenderLeader:war.AttackerLeader,true,false);
            DiplomacyModel.Touch(s);
            return;
        }
        var a=w.Active.Single(x=>x.Id==Id);
        var r=p.Risks[a.Index];
        switch(Action)
        {
            case "release":
            case "ration":
                a.Plans[Nation]=Action;
                if(Action=="ration") n.Politics.Legitimacy=Math.Max(0,n.Politics.Legitimacy-p.RationCost);
                else w.Reserves.TryAdd(Nation,WorldMarkets.Reserve(s,Nation,p,a.Good));
                CabinetSystem.Log(sim,Nation,"Policy",r.Title,Action=="release"?"Oil reserves authorized for domestic use.":"Demand limits approved until the emergency eases.");
                break;
            case "summit":
                n.Diplomacy.Influence-=p.SummitCost;
                a.Pledges.Add(Nation);
                if(a.Pledges.Count>=p.SummitSize) WorldMarkets.Ease(sim,a,"An international conference brokered a deal.");
                break;
            case "cut":
            case "close":
                n.Diplomacy.Influence-=Action=="cut"?p.CutCost:p.CloseCost;
                if(Action=="cut") {a.Embargo=true;a.Cleared=false;}
                else WorldMarkets.Gate(sim,a,r,true);
                foreach(var other in s.Nations.Where(x=>x.Exists && x.Id!=Nation && x.Trade.Imports[a.Good]>0))
                    DiplomacyActions.AddModifier(s,other.Id,Nation,"export_ban",-p.DiplomaticHit,p.Decay);
                WorldMarkets.Print(sim,"Crisis",n.Name+(Action=="cut"?" halts exports":" closes "+WorldMarkets.GateName(sim,r)),r.Story,r.Place);
                break;
            case "open":
                n.Diplomacy.Influence-=p.ReopenCost;
                WorldMarkets.Ease(sim,a,n.Name+" agreed to reopen trade.");
                break;
        }
        s.EconomyRevision++;
        DiplomacyModel.Touch(s);
    }
}
