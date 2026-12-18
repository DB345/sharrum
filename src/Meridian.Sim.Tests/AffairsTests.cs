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
        Assert.False(a.Cleared);
        Assert.Contains("hormuz",s.Market.ClosedChokepoints);
        Assert.NotNull(seal.Validate(game));
        var loaded=Restore(game);
        Assert.Equal(game.StateHash(),loaded.StateHash());
        foreach(var sim in new[]{game,loaded,other}) TradeModel.For(sim).Clear(sim,true);
        Assert.Equal(game.StateHash(),loaded.StateHash());
        Assert.True(s.Market.Price[oil]>other.State.Market.Price[oil]);
        Assert.True(s.Market.Supply[oil]<other.State.Market.Supply[oil]);
        Assert.True(s.Market.Unmet[oil]>other.State.Market.Unmet[oil]);
        Assert.True(a.Cleared);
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
        double previous=initial;
        int oil=shock.Good;
        for(int i=0;i<8;i++)
        {
            TradeModel.For(sim).Clear(sim,true);
            var t=s.Nation(183).Trade;
            double released=(previous-s.Affairs.Reserves[183])*12;
            double met=t.Production[oil]-t.Exports[oil]+t.Imports[oil]+released;
            Assert.Equal(met,t.Demand[oil]*(1-t.Shortage[oil]),5);
            previous=s.Affairs.Reserves[183];
        }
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

public partial class AffairsTests
{
    [Fact]
    public void BudgetPromiseAndFactorySurviveVotingAndSave()
    {
        var game=Game();
        var s=game.State;
        var n=s.Nation(183);
        n.Economy.Treasury=n.Economy.Gdp;
        n.Diplomacy.Influence=100;
        var p=PolicyBook.For(game);
        foreach(var key in new[]{"jobs","academy","research","lobby","Science","bonds","tighten","progressive"})
        {
            var cmd=new Enact{Nation=183,Key=key,Province=n.Capital};
            Assert.Null(cmd.Validate(game));
            cmd.Apply(game);
        }
        var copy=Restore(game);
        foreach(var sim in new[]{game,copy})sim.RunUntil(new GameDate(1999,7,1));
        Assert.Equal(game.StateHash(),copy.StateHash());
        var desk=Folio.Build(game,183)!;
        Assert.True(desk.Finance.Science>0);
        Assert.True(desk.Finance.Jobs>0);
        Assert.True(desk.Finance.Levy>0);
        Assert.True(desk.State.GoalFraction>0);
        Assert.Equal("",desk.State.Bill);
        Assert.True(desk.Projects.Single().Completion<=desk.Month);
        Assert.True(p.Term>0);
    }

    [Fact]
    public void HumanTermsRequireConsentAndHostReissuesReadyVotes()
    {
        var game=Game(0);
        var host=new MultiplayerSession(game,183,136);
        var s=game.State;
        var n=s.Nation(183);
        n.Diplomacy.Influence=100;n.Economy.Treasury=n.Economy.Gdp;
        var before=s.Nation(136).Economy.Treasury;
        var kind=Accords.Treaties.First(x=>Accords.Quote(game,183,136,x,"loan").Problem==null);
        var proposal=new Negotiate{Nation=183,Kind=kind,Other=136,Support="loan"};
        var status=host.Visit(136,new("ready",0));
        status=host.Visit(183,new("command",status.Revision,Command:proposal));
        Assert.Null(status.Error);
        Assert.False(status.Seats.Single(x=>x.Id==136).Ready);
        Assert.Equal(before,s.Nation(136).Economy.Treasury);
        status=host.Visit(136,new("command",status.Revision,Command:new Negotiate{Nation=136,Other=183,Action="accept"}));
        Assert.Null(status.Error);
        Assert.True(before<s.Nation(136).Economy.Treasury);
        Assert.Single(s.Affairs.Deals);
        status=host.Visit(183,new("ready",status.Revision));
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try
        {
            host.Checkpoint(path);
            var copy=Simulation.Load(path,game.Content);
            Assert.Equal(game.StateHash(),copy.StateHash());
            Assert.Throws<ArgumentException>(()=>MultiplayerSession.Restore(copy,[136,183]));
            var lobby=MultiplayerSession.Restore(copy,[183,136]);
            Assert.All(lobby.Visit(183).Seats,x=>Assert.False(x.Ready));
            Assert.Single(lobby.Exchange(136,new("view",-1)).World!.Strategy!.Deals);
        }
        finally {File.Delete(path);}
    }

    [Fact]
    public void WeeklyWarTurnsPreviewAndManualOrdersRespectPlayerControl()
    {
        var game=Game(0);
        var s=game.State;
        var lobby=new MultiplayerSession(game,183,136);
        MilitaryActions.DeclareWar(game,183,80,"none");
        var a=s.Military.Armies.First(x=>x.Owner==183 && x.Units.Count>0 && !x.AtSea && !x.Guard);
        var order=new Operations{Nation=183,Action="start",Units=[a.Id],Value=a.Location};
        Assert.Null(order.Validate(game));
        order.Apply(game);
        var before=game.StateHash();
        Assert.Contains(a.Id,Folio.Build(game,183)!.Command.Units);
        Assert.Empty(Folio.Build(game,136)!.Command.Units);
        Assert.Equal(before,game.StateHash());
        var move=new MoveArmyCommand{Nation=183,Army=a.Id,Province=a.Location};
        move.Apply(game);
        Assert.Empty(s.Affairs.Get(183).Forces);
        var stance=new Operations{Nation=183,Action="posture",Value=1};
        Assert.Null(stance.Validate(game));stance.Apply(game);
        Assert.True(Governance.Factor(game,183,0)>1);
        s.Affairs.Get(183).Stores[0]=0;
        Assert.True(Governance.Factor(game,183,0)<1);
        var hold=new Operations{Nation=183,Action="hold"};
        var view=lobby.Visit(183,new("command",0,Command:hold));
        Assert.Null(view.Error);
        int day=s.Clock.Date.DayNumber;
        view=lobby.Visit(183,new("ready",view.Revision));
        view=lobby.Visit(136,new("ready",view.Revision));
        Assert.InRange(s.Clock.Date.DayNumber-day,1,PolicyBook.For(game).PauseDays);
        Assert.Equal(game.StateHash(),Restore(game).StateHash());
    }
}

public partial class AffairsTests
{
    [Fact]
    public void AutomatedClosureMustLeaveAPathToTrade()
    {
        var game=Game(0,2);
        var before=game.StateHash();
        Assert.False(TradeRoutes.RetainsAccess(game,178,"taiwan"));
        Assert.True(TradeRoutes.RetainsAccess(game,80,"hormuz"));
        Assert.Equal(before,game.StateHash());
        game.RunUntil(new GameDate(1999,7,1));
        Assert.DoesNotContain(game.State.Affairs.Headlines,h=>h.Title=="Taiwan Strait closes");
        Assert.DoesNotContain("taiwan",game.State.Market.ClosedChokepoints);
    }
}

public partial class AffairsTests
{
    [Fact]
    public void ReservePurchaseIsDeliveredAndInvoicedOnlyOnce()
    {
        var sim=Game(149);
        var s=sim.State;
        var n=s.Nation(149);
        var oil=GoodsCatalog.For(sim.Content).IndexOf("oil");
        n.Economy.Treasury=n.Economy.Gdp;
        s.Affairs.Reserves[149]=0;
        var cmd=new Enact{Nation=149,Key="refill"};
        Assert.Null(cmd.Validate(sim));cmd.Apply(sim);
        TradeModel.For(sim).Clear(sim,true);
        var volume=s.Affairs.Reserves[149];
        var ministry=s.Affairs.Get(149);
        Assert.True(volume>0);
        Assert.Equal(volume*s.Market.Price[oil],ministry.StockInvoice,8);
        Assert.Equal(n.Trade.Demand[oil]+volume*12,n.Trade.Production[oil]-n.Trade.Exports[oil]+n.Trade.Imports[oil],5);
        var bill=ministry.StockInvoice;
        var next=Restore(sim);
        new Governance().OnMonth(sim);
        new Governance().OnMonth(next);
        Assert.Equal(sim.StateHash(),next.StateHash());
        Assert.Equal(0,ministry.StockInvoice);
        Assert.Equal(bill,n.Economy.ProgramSpending,8);
        var shock=WorldMarkets.Start(sim,0,183,true,true);
        TradeModel.For(sim).Clear(sim,true);
        Assert.Equal(volume,s.Affairs.Reserves[149]);
        Assert.Equal(0,ministry.StockInvoice);
        Assert.True(shock.Closed);
    }
}
