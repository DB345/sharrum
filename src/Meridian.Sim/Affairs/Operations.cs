using Meridian.Sim.Cabinet;
using Meridian.Sim.Commands;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Affairs;

public sealed partial class Ministry
{
    public double[] Stores {get;set;}=[1,1,1,1,1];
    public double[] Change {get;set;}=new double[5];
    public int Priority {get;set;}=-1;
    public int Posture {get;set;}
    public bool HoldTurn {get;set;}
    public List<int> Forces {get;set;}=new();
    public List<int> Objectives {get;set;}=new();
    public string OrderReport {get;set;}="";
}

[CommandType("statecraft.operations")]
public sealed class Operations : IPlayerCommand
{
    public int Nation {get;set;}
    public string Action {get;set;}="";
    public int Value {get;set;}
    public int[] Units {get;set;}=[];
    public string? Validate(Simulation sim)
    {
        var s=sim.State;
        if(!DiplomacyActions.Valid(s,Nation))return "Unknown country.";
        var m=s.Affairs.Governments.GetValueOrDefault(Nation);
        if(Action=="posture" && Value is >=-1 and <=1 || Action=="priority" && Value is >=-1 and <5 || Action is "hold" or "cancel")return null;
        if(Action is not ("start" or "append") || Value<1 || Value>s.Provinces.Count)return "Select a destination.";
        if(Action=="append")
            return m==null || m.Forces.Count==0?"No operation underway.":m.Objectives.Contains(Value)?"Objective already ordered.":
                !MilitaryModel.CanEnter(s,Nation,Value)?"No access.":null;
        if(Units==null || Units.Length==0 || Units.Distinct().Count()!=Units.Length)return "Choose an army.";
        int available=Naval.FreeCapacity(sim,Nation);
        foreach(int id in Units)
        {
            var a=MilitaryModel.Army(s,id);
            if(a==null || a.Owner!=Nation || a.Guard)return "Army unavailable.";
            if(MilitaryActions.MoveProblem(sim,a,Value) is string problem)return problem;
            if(a.Location!=Value && Naval.Route(sim,a,Value)?.Any(x=>x<0)==true)available-=a.Units.Count;
        }
        return available<0 && available<Naval.FreeCapacity(sim,Nation)?"Not enough transports for the group.":null;
    }
    public void Apply(Simulation sim)
    {
        var s=sim.State;var m=s.Affairs.Get(Nation);
        switch(Action)
        {
            case "priority":m.Priority=Value;break;
            case "posture":m.Posture=Value;break;
            case "hold":m.HoldTurn=!m.HoldTurn;break;
            case "append":m.Objectives.Add(Value);break;
            case "start":case "cancel":
                foreach(int id in m.Forces)
                    if(MilitaryModel.Army(s,id) is {Retreating:false,AtSea:false} old && old.Owner==Nation && !MilitaryActions.InBattle(s,id))
                        MilitaryActions.Move(sim,old,old.Location);
                m.Forces.Clear();m.Objectives.Clear();m.OrderReport="Orders cancelled";
                if(Action=="start")
                {
                    m.Forces.AddRange(Units);m.Objectives.Add(Value);
                    foreach(int id in Units)
                    {
                        var a=MilitaryModel.Army(s,id)!;
                        a.Objective=0;
                        MilitaryActions.Move(sim,a,Value);
                    }
                    m.OrderReport="En route";
                }
                break;
        }
        s.Affairs.Revision++;MilitaryModel.Touch(s);
    }
}

public sealed partial class Governance
{
    public static readonly string[] EquipmentTypes=["Fuel","Ammunition","Armour","Aircraft parts","Missiles"];
    static void Equipment(Simulation sim,NationState n,Ministry m,PolicyBook p)
    {
        var s=sim.State;var cat=GoodsCatalog.For(sim.Content);
        double Available(string good)=>1-Math.Clamp(n.Trade.Shortage[cat.IndexOf(good)],0,1);
        double oil=Available("oil"),steel=Available("steel"),chips=Available("semiconductors");
        double industry=1+m.Factories*p.FactoryBoost+(m.Statute=="procurement"?p.CabinetBonus:0)+(m.Minister==1?p.CabinetBonus:0);
        bool war=MilitaryModel.AtWar(s,n.Id);
        if(!s.IsHuman(n.Id))
        {
            m.Priority=m.Stores.Min()<1-p.CampaignUse?Array.IndexOf(m.Stores,m.Stores.Min()):-1;
            m.Posture=!war?0:m.Stores.Min()<p.MinimumSupply?-1:n.Military.Funding>=1?1:0;
        }
        // With modelled logistics, stores are set from real inventories after the military month.
        if(Logistics.LogisticsSystem.Active(sim))return;
        for(int i=0;i<m.Stores.Length;i++)
        {
            double inputs=i switch{0=>oil,1=>steel,2=>Math.Min(steel,oil),3=>Math.Min(chips,oil),_=>Math.Min(chips,steel)};
            double funds=i switch{3=>n.Military.AirFunding,4=>(n.Military.AirFunding+n.Military.NavyFunding)/2,_=>n.Military.Funding};
            double allocation=m.Priority<0?1:m.Priority==i?1+p.ReleaseShare*(m.Stores.Length-1):1-p.ReleaseShare;
            double production=p.ProductionRate*inputs*industry*allocation*funds;
            double burn=war?p.CampaignUse*(1+m.Posture*p.LossRisk):0;
            double previous=m.Stores[i];
            m.Stores[i]=Math.Clamp(previous+production-burn,0,1);
            m.Change[i]=m.Stores[i]-previous;
        }
    }
    public static double Factor(Simulation sim,int nation,int branch)
    {
        if(!sim.State.Affairs.Governments.TryGetValue(nation,out var m))return 1;
        var p=PolicyBook.For(sim);
        double stock=Math.Min(m.Stores[0],branch==0?Math.Min(m.Stores[1],m.Stores[2]):
            branch==1?Math.Min(m.Stores[3],m.Stores[4]):Math.Min(m.Stores[1],m.Stores[4]));
        return (p.MinimumSupply+(1-p.MinimumSupply)*stock)*(branch==0?1+m.Posture*p.Push:1);
    }
    public static bool Withdraw(Simulation sim,List<ArmyState> side,double ratio) =>
        side.Count>0 && side.All(x=>sim.State.Affairs.Governments.GetValueOrDefault(x.Owner)?.Posture==-1)
            && ratio<=PolicyBook.For(sim).RetreatPoint;

    public static bool Contact(GameState s,int id,int first)=>s.Military.Battles.Any(b=>b.Id>=first &&
        b.Attackers.Concat(b.Defenders).Any(a=>MilitaryModel.Army(s,a)?.Owner==id));

    public void OnDay(Simulation sim)
    {
        var s=sim.State;
        if(!sim.Content.Documents.ContainsKey("statecraft.json"))return;
        var w=s.Affairs;
        foreach(var b in Logistics.LogisticsSystem.Active(sim)?[]:s.Military.Battles)
        {
            double burn=PolicyBook.For(sim).BattleUse;
            foreach(int id in b.Attackers.Concat(b.Defenders).Select(x=>MilitaryModel.Army(s,x)?.Owner??0).Where(x=>x>0).Distinct())
            {
                var m=w.Get(id);
                m.Stores[1]=Math.Max(0,m.Stores[1]-burn);
            }
        }
        foreach(var (id,m) in w.Governments)
        {
            if(m.Objectives.Count==0)continue;
            int target=m.Objectives[0];
            void Report(string reason,bool finish)
            {
                m.OrderReport=reason;
                if(finish){m.Forces.Clear();m.Objectives.Clear();}
                w.Revision++;
                CabinetSystem.Log(sim,id,"Operations",reason,sim.Map.Province(target).Name,target);
            }
            m.Forces.RemoveAll(x=>MilitaryModel.Army(s,x) is not {Retreating:false,Guard:false} a || a.Owner!=id);
            if(m.Forces.Count==0){Report("Force withdrawn",true);continue;}
            if(!MilitaryModel.CanEnter(s,id,target)){Report("Access lost",true);continue;}
            bool assembled=true;
            foreach(int army in m.Forces)
            {
                var a=MilitaryModel.Army(s,army)!;
                if(a.AtSea || MilitaryActions.InBattle(s,a.Id) || a.Path.Count>0){assembled=false;continue;}
                if(a.Location==target)continue;
                assembled=false;
                if(MilitaryActions.MoveProblem(sim,a,target) is string problem){Report(problem,true);break;}
                MilitaryActions.Move(sim,a,target);
            }
            if(!assembled || MilitaryModel.AtWar(s,id,s.Province(target).Controller))continue;
            m.Objectives.RemoveAt(0);
            Report(m.Objectives.Count==0?"Operation complete":"Objective secured",m.Objectives.Count==0);
        }
    }
}
