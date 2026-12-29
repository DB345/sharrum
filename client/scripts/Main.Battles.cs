using System;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim.Military;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

public partial class Main
{
    private Action<BattleRow>? _updateField;
    private Button _battleButton=null!;
    private int _confirmRetreat;
    private void EnterField(int id)
    {
        _front=id;
        _confirmRetreat=0;
        OpenDesk("Battles");
    }
    private void RefreshBattle()
    {
        var b=_map.Contacts?.Battles.FirstOrDefault(x=>x.BattleId==_front);
        if(b==null)
        {
            if (_front!=0 || _map.Contacts?.Battles.Any()==true) OpenDesk("Battles");
            return;
        }
        _updateField?.Invoke(b);
    }
    private void ShowFront()
    {
        _updateField=null;
        var list=_map.Contacts?.Battles.Where(b=>b.AttackLine!=null && b.DefenseLine!=null).ToList();
        if (list==null || list.Count==0)
        {
            _front=0;
            Copy(_page,"No battles in sight",23,Parchment,true);
            Copy(_page,"Select an army and hover a visible enemy position for a forecast. Click a battle to follow both sides. Resolved battles appear in History.",16,InkLight);
            Tap(_page,"Army management",()=>OpenSection("Military"));
            Tap(_page,"Battle reports",()=>OpenDesk("History"));
            return;
        }
        var battle=list.FirstOrDefault(x=>x.BattleId==_front)??list[0];
        _front=battle.BattleId;
        var row=Row(_page);
        Copy(row,battle.ProvinceName,22,null,true);
        var time=Copy(row,"",14,Parchment,true);
        if(list.Count>1) Tap(row,"Next battle",()=>EnterField(list[(list.IndexOf(battle)+1)%list.Count].BattleId));
        var clock=Tap(row,"Play",ToggleClock);
        var meter=new ProgressBar { ShowPercentage=false,CustomMinimumSize=new Vector2(0,13),MaxValue=1 };
        meter.AddThemeStyleboxOverride("fill",UiTheme.Box(UiTheme.BattlesOrange59,null,3,0,0,0));
        meter.AddThemeStyleboxOverride("background",UiTheme.Box(UiTheme.BattlesBlue51,null,3,0,0,0));
        _page.AddChild(meter);
        var summary=Copy(_page,"",14,InkLight,true);
        var sides=Row(_page,14);
        Action<LineView,double,int,double> Line(LineView x,bool attack)
        {
            var card=Sheet(sides);
            var tint=attack?UiTheme.BattlesOrange73:UiTheme.BattlesBlue76;
            Copy(card,attack?"ATTACKING":"DEFENDING",13,tint,true);
            var name=Copy(card,x.Name,19,null,true);
            var stage=Stage(card);
            stage.CustomMinimumSize=new(0,145);
            stage.Call("face_line",attack);
            stage.GetNode<Button>("Switch").ButtonPressed=true;
            var general=Copy(card,"",15,Parchment,true);
            var morale=new ProgressBar{MaxValue=1,ShowPercentage=false,CustomMinimumSize=new(0,8)};
            morale.AddThemeStyleboxOverride("fill",UiTheme.Box(Teal,null,2,0,0,0));
            card.AddChild(morale);
            var stats=Copy(card,"",15,null);
            var support=Copy(card,"",14,InkLight);
            return (v,lost,roll,men)=>{
                name.Text=v.Name+(v.Country==_seat?"   ·   You":"");
                general.Text=v.General;
                morale.Value=v.Morale;
                stage.Set("weather", battle.Province > 0 ? (int)_map.SkyAt(battle.Province) : 0);
                stage.Call("activity",false,_map.AnimateUnits && !_snap!.Paused,_map.ShowWarEffects);
                stage.Call("inspect",v.Lead,battle.Province,2,v.Country>0?_map.PoliticalInk(v.Country):tint,true);
                stats.Text=$"{v.Personnel:N0} personnel   ·   {men:N0} casualties\nPower {v.Power:0.#}   ·   Roll {roll}   ·   Morale {v.Morale:P0}\n"+
                    $"Front {v.Front}   ·   Support {v.Back}   ·   Reserve {v.Reserve}";
                support.Text=$"Supply {v.Supply:P0}   ·   Air {v.Sky:P0}   ·   Carrier +{v.Carrier:P0}\nEquipment and posture {v.Materiel:P0}   ·   Break at {v.Withdrawal:P0}\nLosses {lost:0.00} unit equivalents"+
                    (v.Amphibious>0?$"   ·   Landing −{v.Amphibious:P0}":"");
            };
        }
        var left=Line(battle.AttackLine!,true);
        var right=Line(battle.DefenseLine!,false);
        _updateField=b=>{
            time.Text=$"{b.Hours} h   ·   {b.War}";
            clock.Text=_link!=null?"Ready / wait":_snap!.Paused?"Play":"Pause";
            meter.Value=b.AttackShare;
            summary.Text=$"Power   {b.AttackShare:P0}   /   {1-b.AttackShare:P0}     ·     {b.Ground}     ·     Compare morale against each side’s break point";
            if(b.AttackLine is {} a) left(a,b.AttackerLosses,b.AttackerDice,b.AttackCasualties);
            if(b.DefenseLine is {} d) right(d,b.DefenderLosses,b.DefenderDice,b.DefenseCasualties);
        };
        _updateField(battle);
        var orders=Row(_page);
        Tap(orders,"Locate",()=>{CloseDesk();_camera.Position=_map.ProvinceCentre(battle.Province);SetZoom(Math.Max(5,_camera.Zoom.X));});
        var troops=_snap!.PlayerMilitary?.Armies;
        if(troops?.Any(a=>a.InBattle && a.Location==battle.Province)==true)
        {
            Tap(orders,"Reinforce",()=>{
                var box=Sheet(_page);
                Copy(box,"Send an available formation. Route and access are checked when the order reaches the simulation.",14,InkLight);
                foreach(var a in troops.Value.Where(a=>!a.InBattle && !a.AtSea && !a.Retreating && !a.Guard && a.Location!=battle.Province))
                    Tap(box,$"{a.Name}   ·   {a.LocationName}   ·   {a.Units} units",()=>{
                        Issue(new MoveArmyCommand{Nation=_seat,Army=a.Id,Province=battle.Province}); OpenDesk("Battles");
                    });
                if(box.GetChildCount()==1) Copy(box,"No other formation is available.");
                _deskScroll.SetDeferred("scroll_vertical",99999);
            });
            Tap(orders,_confirmRetreat==battle.BattleId?"Confirm withdrawal":"Withdraw",()=>{
                if (_confirmRetreat!=battle.BattleId){_confirmRetreat=battle.BattleId;OpenDesk("Battles");return;}
                Issue(new WithdrawCommand{Nation=_seat,Battle=battle.BattleId});
                _confirmRetreat=0;
            },"Withdraw all your formations here. Surrounded units may be destroyed.");
        }
        Copy(orders,_confirmRetreat==battle.BattleId?"All your formations will retreat. Surrounded forces may be lost.":"Power is not a win probability. Morale can break first.",14,InkLight);
    }
}
