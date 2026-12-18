using Meridian.Sim.Affairs;
using Meridian.Sim.Cabinet;
using Meridian.Sim.Core;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Tests;

public partial class AffairsTests
{
    private static Simulation Game(int nation=183,ulong seed=61)
    {
        var sim=Simulation.NewGame(TestContent.Load(),seed);
        sim.State.PlayerNation=nation;
        return sim;
    }
    private static Simulation Restore(Simulation sim) => Simulation.FromState(
        SaveGame.Deserialize(SaveGame.Serialize(sim.State,sim.Content.ContentHash)).State,sim.Content);

    [Fact]
    public void HormuzInterruptsExportsAndReopensWithoutInventingOil()
    {
        var game=Game(80);
        var s=game.State;
        MilitaryActions.DeclareWar(game,183,80,"none");
        var other=Restore(game);
        int oil=GoodsCatalog.For(game.Content).IndexOf("oil");
        var cmd=new Respond{Nation=80,Action="initiate",RiskIndex=0};
        Assert.Null(cmd.Validate(game));
        cmd.Apply(game);
        var a=s.Affairs.Active.Single();
        var seal=new Respond{Nation=80,Id=a.Id,Action="close"};
        Assert.Null(seal.Validate(game));
        seal.Apply(game);
        Assert.Contains("hormuz",s.Market.ClosedChokepoints);
        Assert.NotNull(seal.Validate(game));
        var loaded=Restore(game);
        Assert.Equal(game.StateHash(),loaded.StateHash());
        foreach(var sim in new[]{game,loaded,other}) TradeModel.For(sim).Clear(sim,true);
        Assert.Equal(game.StateHash(),loaded.StateHash());
        Assert.True(s.Market.Price[oil]>other.State.Market.Price[oil]);
        Assert.True(s.Market.Supply[oil]<other.State.Market.Supply[oil]);
        Assert.True(s.Market.Unmet[oil]>other.State.Market.Unmet[oil]);
        Assert.True(a.Withheld>0);
        Assert.Equal(0,s.Nation(80).Trade.Exports[oil],6);
        Assert.Equal(s.Nations.Sum(n=>n.Trade.Imports[oil]),s.Nations.Sum(n=>n.Trade.Exports[oil]),6);
        var restore=new Respond{Nation=80,Id=a.Id,Action="open"};
        Assert.Null(restore.Validate(game));
        restore.Apply(game);
        Assert.DoesNotContain("hormuz",s.Market.ClosedChokepoints);
        game.RunUntil(new GameDate(1999,3,1));
        Assert.DoesNotContain(s.Affairs.Active,x=>x.Id==a.Id);
    }

    [Fact]
    public void ASeededWarCanEscalateAndReplaysExactly()
    {
        var happened=new HashSet<bool>();
        for(ulong seed=1; seed<=16 && happened.Count<2; seed++)
        {
            var sim=Game(183,seed);
            MilitaryActions.DeclareWar(sim,183,80,"none");
            var copy=Restore(sim);
            sim.Step();copy.Step();
            Assert.Equal(sim.StateHash(),copy.StateHash());
            happened.Add(sim.State.Affairs.Active.Any(x=>x.Index==0));
        }
        Assert.Equal(2,happened.Count);
    }

    [Fact]
    public void EmergencyResponseUsesFiniteReservesAndCollectiveVotes()
    {
        var sim=Game();
        var s=sim.State;
        var shock=WorldMarkets.Start(sim,0,183,true,true);
        var plan=new Respond{Nation=183,Id=shock.Id,Action="release"};
        Assert.Null(plan.Validate(sim));
        plan.Apply(sim);
        Assert.NotNull(plan.Validate(sim));
        double initial=s.Affairs.Reserves[183];
        for(int i=0;i<8;i++) TradeModel.For(sim).Clear(sim,true);
        Assert.InRange(s.Affairs.Reserves[183],0,initial*.99);
        foreach(int actor in new[]{183,87,45})
        {
            var vote=new Respond{Nation=actor,Id=shock.Id,Action="summit"};
            Assert.Null(vote.Validate(sim));
            vote.Apply(sim);
            Assert.NotNull(vote.Validate(sim));
        }
        Assert.True(shock.Recovered>0);
        Assert.DoesNotContain("hormuz",s.Market.ClosedChokepoints);
    }
}
