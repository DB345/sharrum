using Meridian.Sim.Commands;

namespace Meridian.Sim.Military;

public record LineView(int Country,string Name,string Lead,string General,int Front,int Back,int Reserve,double Power,
    double Guard,double Morale,double Supply,int Personnel,double Sky,double Carrier,double Amphibious,int[] Armies,double Materiel,double Withdrawal);

/// <summary>Read-only estimates and after-action reports from the same combat calculations used by the hourly battle.</summary>
public static partial class Combat
{
    public static LineView Inspect(Simulation sim,List<ArmyState> armies,bool attack,int province,int roll)
    {
        var v=View(sim,armies,attack,province,roll);
        var s=sim.State;
        var cat=MilitaryCatalog.For(sim.Content);
        var p=MilitaryParams.For(sim.Content);
        var g=armies.Select(x=>MilitaryModel.General(s,x.General)).OfType<GeneralState>().OrderByDescending(x=>x.Attack+x.Defense).FirstOrDefault();
        var units=armies.SelectMany(a=>a.Units).ToList();
        var lead=v.Front.Concat(v.Back).Select(x=>x.Unit).FirstOrDefault();
        var owners=armies.Select(a=>a.Owner).Distinct().ToArray();
        var amphib=attack && armies.Any(a=>a.LandedDay>0 && Today(s)-a.LandedDay<=p.NavalAmphibiousDays);
        return new(owners.FirstOrDefault(),string.Join(" + ",owners.Select(id=>s.Nation(id).Name)),
            lead==null ? "infantry" : cat.Units[lead.Type].Id,g==null ? "No general" : $"{g.Name} · ATK {g.Attack}  DEF {g.Defense}",
            v.Front.Count,v.Back.Count,v.Reserve.Count,v.Power,v.Defense*v.Guard,Ratio(sim,armies),
            armies.Count>0?armies.Average(x=>x.SupplyQuality):0,(int)units.Sum(u=>u.Strength*cat.Units[u.Type].Manpower),
            owners.Length==0?0.5:Air.SideSuperiority(sim,owners,province),
            sim.Map.Province(province).SeaNeighbors.Count>0 && owners.Length>0 ? Math.Min(p.NavalCarrierLandMax,p.NavalCarrierLandBonus*Naval.AirSupport(sim,owners,province)) : 0,
            amphib?p.NavalAmphibiousPenalty:0,armies.Select(x=>x.Id).ToArray(),
            armies.Count==0?1:armies.Average(a=>Affairs.Governance.Factor(sim,a.Owner,0)),
            Affairs.Governance.Withdraw(sim,armies,0)?Math.Max(p.RetreatMorale,Affairs.PolicyBook.For(sim).RetreatPoint):p.RetreatMorale);
    }

    public static string? Forecast(Simulation sim,int nation,int army,int province)
    {
        var s=sim.State;
        var a=MilitaryModel.Army(s,army);
        if (a==null || a.Owner!=nation || a.Location==province || province<=0 || province>s.Provinces.Count || a.AtSea) return null;
        var defenders=MilitaryModel.ArmiesIn(s,province).Where(x=>Fighting(x) && MilitaryModel.AtWar(s,nation,x.Owner)).ToList();
        if (defenders.Count==0) return null;
        var p=MilitaryParams.For(sim.Content);
        int roll=(p.DiceSides-1)/2;
        // A relief column joins the existing line on its own side of the terrain.
        var incoming = true;
        List<ArmyState> ours = [a];
        var battle = s.Military.Battles.FirstOrDefault(b=>b.Province==province);
        if (battle!=null && MilitaryModel.War(s,battle.War) is {} war)
        {
            if (war.Side(nation)==0) return null;
            incoming = (war.Side(nation)==1)==battle.AttackerIsWarAttacker;
            List<ArmyState> Side(List<int> ids) => ids.Select(id=>MilitaryModel.Army(s,id)).OfType<ArmyState>().ToList();
            ours.AddRange(Side(incoming?battle.Attackers:battle.Defenders));
            defenders=Side(incoming?battle.Defenders:battle.Attackers);
        }
        var atk=Inspect(sim,ours,incoming,province,roll);
        var def=Inspect(sim,defenders,!incoming,province,roll);
        var terrain=sim.Map.Province(province).Terrain;
        double cover=MilitaryCatalog.For(sim.Content).Terrain[(int)terrain].Defense;
        var route=Naval.Route(sim,a,province);
        bool landing=incoming && route!=null && route.Any(x=>x<0) && sim.Map.Province(province).SeaNeighbors.Count>0;
        double power=atk.Power*(landing && atk.Amphibious==0?1-p.NavalAmphibiousPenalty:1);
        double left=power * atk.Guard * atk.Morale, right=def.Power * def.Guard * def.Morale;
        double edge=Cabinet.Rules.For(sim).ForecastEdge;
        string outlook=left>right*edge?"Favorable":right>left*edge?"Unfavorable":"Contested";
        return $"FORECAST   ·   {outlook}   ·   {(battle!=null?"With relief":"Us")} / {def.Name}\nPersonnel {atk.Personnel:N0} / {def.Personnel:N0}   ·   Power {power:N1} / {def.Power:N1}\n"+
            $"Morale {atk.Morale:P0} / {def.Morale:P0}   ·   Supply {atk.Supply:P0} / {def.Supply:P0}\n"+
            $"Equipment and posture {atk.Materiel:P0} / {def.Materiel:P0}   ·   Break at {atk.Withdrawal:P0} / {def.Withdrawal:P0}\n"+
            $"Air control {atk.Sky:P0} / {def.Sky:P0}   ·   {terrain} defense {cover:P0}\n"+
            (landing?$"Landing penalty {p.NavalAmphibiousPenalty:P0}\n":"")+"Current forces and neutral rolls. Reinforcements can change the outcome.";
    }

    public static void Withdraw(Simulation sim,BattleState b,int nation)
    {
        var s=sim.State;
        List<ArmyState> Side(List<int> ids) => ids.Select(i=>MilitaryModel.Army(s,i)).OfType<ArmyState>().ToList();
        var atk=Side(b.Attackers);
        var def=Side(b.Defenders);
        bool attacking=atk.Any(a=>a.Owner==nation);
        var ours=attacking?atk:def;
        if (ours.All(a=>a.Owner==nation)) End(sim,b,!attacking,atk,def,true);
        else foreach (var a in ours.Where(a=>a.Owner==nation))
        {
            b.Attackers.Remove(a.Id);
            b.Defenders.Remove(a.Id);
            MilitaryActions.Retreat(sim,a);
        }
        MilitaryModel.Touch(s);
    }

    private static void Report(Simulation sim,BattleState b,List<ArmyState> atk,List<ArmyState> def,bool attackerWon,double score,bool voluntary)
    {
        var s=sim.State;
        var province=sim.Map.Province(b.Province);
        var terrain=MilitaryCatalog.For(sim.Content).Terrain[(int)province.Terrain];
        foreach (int id in atk.Concat(def).Select(a=>a.Owner).Distinct().Where(s.IsHuman))
        {
            bool attack=atk.Any(a=>a.Owner==id);
            bool won=attackerWon==attack;
            var a=Inspect(sim,atk,true,b.Province,b.AttackerDice);
            var d=Inspect(sim,def,false,b.Province,b.DefenderDice);
            var loser=attackerWon?d:a;
            var p=MilitaryParams.For(sim.Content);
            string cause=voluntary?"Ordered withdrawal":loser.Personnel==0?"Formation destroyed":
                loser.Morale<=p.RetreatMorale?"Morale broke":"Defenders held the line at the time limit";
            Cabinet.CabinetSystem.Log(sim,id,"Battle",(won?"Victory":"Defeat")+" at "+province.Name,
                $"{cause} after {b.Hours} {(b.Hours==1?"hour":"hours")}   ·   Battle score {(won?score:-score):+0.##;-0.##;0}\n"+
                $"Attackers   ·   {a.Name}   ·   {b.AttackCasualties:N0} casualties   ·   {b.AttackerLosses:0.00} unit equivalents lost\n"+
                $"Defenders   ·   {d.Name}   ·   {b.DefenseCasualties:N0} casualties   ·   {b.DefenderLosses:0.00} unit equivalents lost\n"+
                $"Final morale {a.Morale:P0} / {d.Morale:P0}   ·   Supply {a.Supply:P0} / {d.Supply:P0}   ·   Rolls {b.AttackerDice} / {b.DefenderDice}\n"+
                $"{province.Terrain} defense {terrain.Defense:P0}   ·   {s.Nation(s.Province(b.Province).Owner).Name} retains sovereignty pending peace. Occupation is resolved separately.",b.Province);
        }
    }
}

[CommandType("military.withdraw")]
public sealed class WithdrawCommand : IPlayerCommand
{
    public int Nation {get;set;}
    public int Battle {get;set;}
    public string? Validate(Simulation sim)
    {
        var s=sim.State;
        var b=s.Military.Battles.FirstOrDefault(x=>x.Id==Battle);
        return b!=null && b.Attackers.Concat(b.Defenders).Any(i=>MilitaryModel.Army(s,i)?.Owner==Nation) ? null : "No forces in this battle.";
    }
    public void Apply(Simulation sim) => Combat.Withdraw(sim,sim.State.Military.Battles.Single(x=>x.Id==Battle),Nation);
}
