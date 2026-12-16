using Meridian.Sim.Persistence;
using Meridian.Sim.Politics;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Tests;

public class FormationTests
{
    [Fact]
    public void AllDecisionsRequireTerritoryAndPreserveIdentityAfterReload()
    {
        var content = TestContent.Load();
        var sim = Simulation.NewGame(content, 31);
        var countries = sim.Map.Countries.ToDictionary(c => c.RealRef);
        var original = sim.State.Provinces.Select(p => p.Owner).ToArray();
        var seen = new HashSet<string>();
        foreach (var rule in content.Documents["formations.json"].GetProperty("rules").EnumerateArray())
        {
            var id = rule.GetProperty("Id").GetString()!;
            Assert.True(seen.Add(id));
            var founders = rule.GetProperty("Founders").EnumerateArray().Select(k => countries[k.GetString()!]).ToArray();
            foreach (var founder in founders)
            {
                var option = FormNationCommand.Option(sim, founder.Id)!;
                Assert.Equal(id, option.Id);
                Assert.False(option.Ready);
            }
            var n = sim.State.Nation(founders[0].Id);
            var command = new FormNationCommand { Nation = n.Id, Formation = id };
            Assert.NotNull(command.Validate(sim));
            var regions = rule.GetProperty("Regions").EnumerateArray().Select(k => countries[k.GetString()!]).ToArray();
            foreach (var p in sim.State.Provinces)
                if (regions.Any(c => c.Id == original[p.Id - 1])) p.Owner = p.Controller = n.Id;
            var cap = sim.State.Province(regions.Last().Capital);
            cap.Controller = regions.Last().Id;
            Assert.NotNull(command.Validate(sim));
            cap.Controller = n.Id;
            cap.Owner = regions.Last().Id;
            Assert.NotNull(command.Validate(sim));
            cap.Owner = n.Id;
            Assert.Null(command.Validate(sim));
            var oldFlag = n.Flag;
            sim.Enqueue(command);
            sim.ApplyPendingCommands();
            Assert.Equal(rule.GetProperty("Name").GetString(), n.Name);
            Assert.NotSame(oldFlag, n.Flag);
            Assert.Null(FormNationCommand.Option(sim, n.Id));
            Assert.NotNull(command.Validate(sim));
            foreach (var p in sim.State.Provinces) p.Owner = p.Controller = original[p.Id - 1];
        }
        Assert.Equal(26, seen.Count);
        var state = SaveGame.Deserialize(SaveGame.Serialize(sim.State, content.ContentHash)).State;
        Assert.Equal(sim.StateHash(), Simulation.FromState(state, content).StateHash());
    }

    [Fact]
    public void AiRespectsThresholdAndWaitsForHumanChoice()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 14);
        var italy = sim.Map.Countries.Single(c => c.RealRef == "ITA");
        var region = sim.Map.Countries.Single(c => c.RealRef == "ESP");
        var provinces = sim.Map.Provinces.Where(p => p.StartOwner == region.Id)
            .OrderByDescending(p => p.Id == region.Capital).ToArray();
        int minimum = (int)Math.Ceiling(provinces.Length * 0.75);
        foreach (var p in sim.Map.Provinces.Where(p =>
            p.StartOwner > 0 && sim.Map.Country(p.StartOwner).RealRef is "GRC" or "TUR" or "EGY")
            .Concat(provinces.Take(minimum - 1)))
        {
            var state = sim.State.Province(p.Id);
            state.Owner = state.Controller = italy.Id;
        }
        Assert.False(FormNationCommand.Option(sim, italy.Id)!.Ready);
        var last = sim.State.Province(provinces[minimum - 1].Id);
        last.Owner = last.Controller = italy.Id;
        Assert.True(FormNationCommand.Option(sim, italy.Id)!.Ready);
        sim.State.PlayerNation = italy.Id;
        var politics = new PoliticsSystem();
        politics.OnMonth(sim);
        Assert.Equal("Italy", sim.State.Nation(italy.Id).Name);
        sim.State.PlayerNation = 0;
        politics.OnMonth(sim);
        Assert.Equal("Roman Empire", sim.State.Nation(italy.Id).Name);
    }

    [Fact]
    public void HostChecksSeatAndRefreshesBothViews()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 13);
        int Id(string key) => sim.Map.Countries.Single(c => c.RealRef == key).Id;
        int north = Id("PRK"), south = Id("KOR"), other = Id("JPN");
        var host = new MultiplayerSession(sim, south, other);
        var view = host.Exchange(south, new PlayerOrder("view", -1));
        Assert.False(view.World!.Formation!.Ready);
        foreach (var p in sim.State.Provinces.Where(p => p.Owner == north)) p.Owner = p.Controller = south;
        sim.State.Nation(north).Exists = false;
        var order = new PlayerOrder("command", view.Status.Revision,
            Command: new FormNationCommand { Nation = south, Formation = "korea" });
        Assert.NotNull(host.Visit(other, order).Error);
        var formed = host.Exchange(south, order);
        Assert.Null(formed.Status.Error);
        Assert.Null(formed.World!.Formation);
        Assert.Equal("United Korea", formed.World.Nation(south).Name);
        Assert.Equal("United Korea", host.Exchange(other, new PlayerOrder("view", -1)).World!.Nation(south).Name);
    }
}
