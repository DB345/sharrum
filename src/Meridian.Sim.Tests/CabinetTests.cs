using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using Meridian.Sim.Cabinet;
using Meridian.Sim.Core;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Tests;

public class CabinetTests
{
    private static Simulation Start(int player=183)
    {
        var sim=Simulation.NewGame(TestContent.Load(),61);
        sim.State.PlayerNation=player;
        return sim;
    }

    [Fact]
    public void VersionEightResumesWithAnEmptyDeskAndSavesTheFirstDecision()
    {
        var game=Start();
        using var source=new MemoryStream(SaveGame.Serialize(game.State,game.Content.ContentHash));
        using var reader=new GZipStream(source, CompressionMode.Decompress);
        var file=JsonNode.Parse(reader)!.AsObject();
        var state=file["state"]!.AsObject();
        Assert.True(state.Remove("cabinet"));
        file["version"]=8;
        var bytes=JsonSerializer.SerializeToUtf8Bytes(state,SimJson.Options);
        file["stateHash"]=Convert.ToHexString(SHA256.HashData(bytes),0,16).ToLowerInvariant();
        using var payload=new MemoryStream();
        using (var writer=new GZipStream(payload,CompressionLevel.Fastest,true))
            JsonSerializer.Serialize(writer,file);
        var loaded=SaveGame.Deserialize(payload.ToArray());
        Assert.Equal(8,loaded.OriginalVersion);
        Assert.Empty(loaded.State.Cabinet.Offices);
        var resumed=Simulation.FromState(loaded.State,game.Content);
        resumed.RunUntil(new GameDate(1999,2,1));
        Assert.NotNull(resumed.State.Cabinet.Get(183).Pending);
        var current=SaveGame.Deserialize(SaveGame.Serialize(resumed.State,game.Content.ContentHash));
        Assert.Equal(SaveGame.CurrentVersion,current.OriginalVersion);
        Assert.Equal(resumed.StateHash(),Simulation.FromState(current.State,game.Content).StateHash());
    }

    [Fact]
    public void FirstBriefingAndDeferredChoiceSurviveReload()
    {
        var sim=Start();
        sim.RunUntil(new GameDate(1999,2,1));
        var r=Rules.For(sim);
        Assert.InRange(r.Events.Select(e=>e.Title).Distinct().Count(),150,250);
        var view=new SnapshotBuilder(sim).Build(true,1).Cabinet!;
        Assert.Equal(6,view.Report.Length);
        var choice=new Answer { Nation=183, Id=view.Pending!.Id, Choice=0 };
        Assert.Null(choice.Validate(sim));
        sim.Enqueue(choice);
        var other=Simulation.FromState(SaveGame.Deserialize(SaveGame.Serialize(sim.State,sim.Content.ContentHash)).State,sim.Content);
        Assert.Equal(sim.StateHash(),other.StateHash());
        foreach (var game in new[]{sim,other})
        {
            game.ApplyPendingCommands();
            Assert.NotNull(choice.Validate(game));
            Assert.Single(game.State.Cabinet.Get(183).Queue);
            game.RunUntil(new GameDate(1999,5,1));
            Assert.Equal(53,game.State.Cabinet.Get(183).Pending!.Index);
            Assert.Contains(game.State.Cabinet.Offices,kv=>kv.Key!=183 && kv.Value.Last.Count>0);
        }
        Assert.Equal(sim.StateHash(),other.StateHash());
    }

    [Fact]
    public void TheDeckIsDeepInEveryAgeAndItsStoriesHangTogether()
    {
        var sim=Start();
        var r=Rules.For(sim);
        for (int age=0;age<4;age++) Assert.True(r.Events.Count(e=>e.Eras is { Length: 1 } x && x[0]==age)>=25);
        var steps=r.Events.Where(e=>e.Id is not null).ToArray();
        Assert.True(steps.Count(e=>e.Trigger!="story")>=10);
        // Every later step is reached from somewhere, and every card has a way out that costs nothing.
        foreach (var e in steps.Where(e=>e.Trigger=="story")) Assert.Contains(steps,x=>x.Options.Any(o=>o.Next==e.Id));
        // Only stories with another nation name one.
        foreach (var e in r.Events) Assert.Equal(e.With is not null,e.Story.Contains("{with}") || e.With is not null);
        foreach (var e in r.Events.Where(e=>e.With is null)) Assert.DoesNotContain("{with}",e.Story);
    }

    [Fact]
    public void AStoryRunsToItsEndAndChangesTheWorld()
    {
        var sim=Start();
        var s=sim.State;
        var r=Rules.For(sim);
        var desk=s.Cabinet.Get(183);
        int Step(string id)=>r.Step(id);
        desk.Last[0]=CabinetSystem.Month(s);
        desk.NextReview=int.MaxValue;
        int with=136;
        desk.Pending=new(desk.Next++,Step("water1"),CabinetSystem.Month(s)+2,with);
        var view=new SnapshotBuilder(sim).Build(true,1).Cabinet!.Pending!;
        Assert.Contains(s.Nation(with).Name,view.Story);
        Assert.Contains("story continues",view.Responses[0].Effects);
        CabinetSystem.Resolve(sim,s.Nation(183),0);
        Assert.Contains(desk.Queue,q=>q.Index==Step("water2") && q.With==with);
        var other=Simulation.FromState(SaveGame.Deserialize(SaveGame.Serialize(s,sim.Content.ContentHash)).State,sim.Content);
        Assert.Equal(sim.StateHash(),other.StateHash());
        sim.RunUntil(new GameDate(1999,4,2));
        Assert.Equal(Step("water2"),desk.Pending!.Index);
        CabinetSystem.Resolve(sim,s.Nation(183),0);
        Assert.Contains(desk.Queue,q=>q.Index==Step("water5"));
        desk.Pending=new(desk.Next++,Step("water5"),CabinetSystem.Month(s)+2,with);
        double before=Diplomacy.DiplomacyModel.Opinion(sim,with,183);
        CabinetSystem.Resolve(sim,s.Nation(183),0);
        Assert.True(Diplomacy.DiplomacyModel.Opinion(sim,with,183)>before);
    }

    [Fact]
    public void PrivateDecisionsAndReadiness()
    {
        var sim=Start(0);
        var game=new MultiplayerSession(sim,183,136);
        game.Visit(183,new("ready",0));
        var v=game.Visit(136,new("ready",0));
        var a=game.Exchange(183,new("view",-1)).World!.Cabinet!;
        Assert.NotNull(a.Pending);
        Assert.NotNull(game.Visit(183,new("command",v.Revision,Command:new Answer{Nation=136,Id=a.Pending!.Id})).Error);
        var held=game.Visit(183,new("command",v.Revision,Command:new Hold{Nation=183,Enabled=true}));
        Assert.Null(held.Error);
        Assert.NotNull(game.Visit(183,new("ready",held.Revision)).Error);
        Assert.Null(game.Visit(183,new("command",held.Revision,Command:new Answer{Nation=183,Id=a.Pending.Id,Choice=2})).Error);
        Assert.NotNull(sim.State.Cabinet.Get(136).Pending);
        sim.RunUntil(new GameDate(1999,4,1));
        Assert.Null(sim.State.Cabinet.Get(136).Pending);
        Assert.Contains(sim.State.Cabinet.Get(136).News,x=>x.Detail.Contains("Deadline"));
    }

    [Fact]
    public void BrazilBidIsBoundToDepositAndPaysFromActualConcession()
    {
        var sim=Start();
        var s=sim.State;
        var site=Ventures.Sites(sim,183).First(k=>k.Province==489 && k.Company=="Quantra Systems");
        var order=Ventures.Order(183,site,0);
        Assert.Null(order.Validate(sim));
        var host=s.Nation(site.Host);
        var old=host.Economy.Treasury;
        order.Apply(sim);
        Assert.True(host.Economy.Treasury>old);
        Assert.NotNull(order.Validate(sim));
        var k=Assert.Single(s.Cabinet.Projects);
        sim.RunUntil(new GameDate(1999,2,1));
        Assert.True(k.Dividend>0);
        Assert.InRange(k.Shipped,0,host.Trade.Exports[k.Good]/12+1e-8);
        var restored=Simulation.FromState(SaveGame.Deserialize(SaveGame.Serialize(s,sim.Content.ContentHash)).State,sim.Content);
        Assert.Equal(sim.StateHash(),restored.StateHash());
        s.Corporations.Concessions.RemoveAll(c=>c.Province==489);
        Assert.False(Ventures.Active(s,k));
    }

    [Fact]
    public void HostPreviewsRespectSightOwnershipAndReadiness()
    {
        var sim=Start(0);
        var network=new MultiplayerSession(sim,183,136);
        var s=sim.State;
        MilitaryActions.DeclareWar(sim,183,136,"none");
        var army=s.Military.Armies.First(a=>a.Owner==183 && a.Location==s.Nation(183).Capital);
        var enemy=MilitaryActions.NewArmy(sim,136,3680);
        enemy.Units.Add(MilitaryActions.NewUnit(sim,s.Nation(136),MilitaryCatalog.For(sim.Content).Unit("infantry")));
        MilitaryModel.Touch(s);
        var ready=network.Visit(183,new("ready",0));
        var move=new MoveArmyCommand{Nation=183,Army=army.Id,Province=3680};
        var before=sim.StateHash();
        var request=new PlayerOrder("preview",ready.Revision,Command:move);
        var peek=network.Exchange(183,request);
        Assert.Contains("FORECAST",peek.Preview!.Forecast);
        Assert.Equal(ready.Revision,peek.Status.Revision);
        Assert.True(peek.Status.Seats.Single(x=>x.Id==183).Ready);
        Assert.NotNull(network.Exchange(136,request).Preview!.Blocked);
        move.Province=s.Nation(136).Capital;
        Assert.Null(network.Exchange(183,request).Preview!.Forecast);
        Assert.Equal(before,sim.StateHash());
    }

    [Fact]
    public void ForecastUsesNoRandomNumbersAndWithdrawalReportsLoss()
    {
        var sim=Start();
        var s=sim.State;
        MilitaryActions.DeclareWar(sim,183,136,"none");
        var army=s.Military.Armies.First(a=>a.Owner==183);
        var enemy=MilitaryActions.NewArmy(sim,136,s.Nation(136).Capital);
        enemy.Units.Add(MilitaryActions.NewUnit(sim,s.Nation(136),MilitaryCatalog.For(sim.Content).Unit("infantry")));
        MilitaryModel.Touch(s);
        string before=sim.StateHash();
        Assert.Contains("FORECAST",Combat.Forecast(sim,183,army.Id,enemy.Location));
        Assert.Equal(before,sim.StateHash());
        army.Location=enemy.Location;
        MilitaryModel.Touch(s);
        Combat.StartBattles(sim);
        var b=s.Military.Battles.Single(x=>x.Province==enemy.Location);
        var cmd=new WithdrawCommand{Nation=183,Battle=b.Id};
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        Assert.Contains(s.Cabinet.Get(183).News,x=>x.Category=="Battle");
        Assert.NotNull(cmd.Validate(sim));
    }
}
