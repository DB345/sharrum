using Meridian.Sim.Diplomacy;
using Meridian.Sim.Ideas;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class AmbitionTests
{
    private static Simulation NewSim() => Simulation.NewGame(TestContent.Load(), 1);
    private static AmbitionCatalog Cat(Simulation sim) => AmbitionCatalog.For(sim.Content);
    private static NationState Nation(Simulation sim, string code) => sim.State.Nation(sim.Map.Countries.Single(c => c.RealRef == code).Id);

    private static NationState Playing(Simulation sim, string code)
    {
        var n = Nation(sim, code);
        sim.State.PlayerNation = n.Id;
        return n;
    }

    [Fact]
    public void EveryNationCanChooseOnTheFirstDay()
    {
        var sim = NewSim();
        Assert.All(sim.State.Nations.Where(n => n.Exists), n => Assert.Equal(Cat(sim).Offers, n.Ambitions.Offers.Distinct().Count()));
        Assert.Equal(new[] { "road_to_the_sea", "feed_ourselves", "lead_the_region" }, Nation(sim, "ETH").Ambitions.Offers);
        Assert.Contains("stay_ahead", Nation(sim, "USA").Ambitions.Offers);
        // A nation with a coast is never sent looking for one.
        Assert.DoesNotContain("road_to_the_sea", Nation(sim, "ITA").Ambitions.Offers);
    }

    [Fact]
    public void OnlyOfferedAmbitionsCanBeChosenAndOneAtATime()
    {
        var sim = NewSim();
        var n = Playing(sim, "ETH");
        Assert.NotNull(new ChooseAmbitionCommand { Nation = n.Id, Ambition = "stay_ahead" }.Validate(sim));
        Assert.NotNull(new ChooseAmbitionCommand { Nation = n.Id, Ambition = "nonsense" }.Validate(sim));
        Assert.NotNull(new DropAmbitionCommand { Nation = n.Id }.Validate(sim));
        var choose = new ChooseAmbitionCommand { Nation = n.Id, Ambition = "road_to_the_sea" };
        Assert.Null(choose.Validate(sim));
        choose.Apply(sim);
        Assert.NotNull(new ChooseAmbitionCommand { Nation = n.Id, Ambition = "feed_ourselves" }.Validate(sim));
        Assert.Null(new DropAmbitionCommand { Nation = n.Id }.Validate(sim));
    }

    [Fact]
    public void EthiopiaSecuresASeaRouteByTreatyAndKeepsTheReward()
    {
        var sim = NewSim();
        var s = sim.State;
        var n = Playing(sim, "ETH");
        int port = Nation(sim, "DJI").Id;
        new ChooseAmbitionCommand { Nation = n.Id, Ambition = "road_to_the_sea" }.Apply(sim);
        var def = Cat(sim).Get("road_to_the_sea")!;
        double Now() => Ambitions.Measure(new AmbitionWorld(sim), n, def.Goal);
        Assert.True(Now() < 1);
        if (!Trade.TradeActions.HasAgreement(s.Market, n.Id, port))
            s.Market.Agreements.Add(new Trade.TradeAgreement { A = Math.Min(n.Id, port), B = Math.Max(n.Id, port) });
        Assert.Equal(0.5, Now());
        s.Diplomacy.Treaties.Add(new Treaty { Kind = "access", A = n.Id, B = port });
        DiplomacyModel.Touch(s);
        Assert.Equal(1, Now());

        double services = n.Tech.Effects.Output[2], legitimacy = n.Politics.Legitimacy = 40;
        for (int i = 0; i < def.HoldMonths; i++) Ambitions.Monthly(sim);
        Assert.Equal(1, n.Ambitions.Achieved);
        Assert.Equal("", n.Ambitions.Current);
        Assert.Equal(services + 0.03, n.Tech.Effects.Output[2], 9);
        Assert.Equal(legitimacy + Cat(sim).Legitimacy, n.Politics.Legitimacy, 6);
        Assert.NotEmpty(n.Ambitions.Offers);
        Assert.DoesNotContain("road_to_the_sea", n.Ambitions.Offers); // rested for decades

        // A second reward is weaker.
        var w = new AmbitionWorld(sim);
        Ambitions.Choose(w, n, n.Ambitions.Offers[0]);
        Ambitions.Finish(w, n, Cat(sim).Get(n.Ambitions.Current)!, achieved: true);
        Assert.Equal(Cat(sim).RewardDecay, n.Ambitions.Past[^1].Reward, 9);
    }

    [Fact]
    public void ABrokenRunStartsAgainAndTheDeadlineCostsLegitimacy()
    {
        var sim = NewSim();
        var n = Playing(sim, "ETH");
        var def = Cat(sim).Get("care_for_all")!;
        n.Ambitions.Offers = new() { def.Id };
        n.Economy.Social = 0.5 * n.Economy.SocialRequired;
        new ChooseAmbitionCommand { Nation = n.Id, Ambition = def.Id }.Apply(sim);
        n.Economy.Social = n.Economy.SocialRequired;
        for (int i = 0; i < 24; i++) Ambitions.Monthly(sim);
        Assert.Equal(24, n.Ambitions.Held);
        var view = PlayerAmbitions.Build(sim, n.Id)!;
        Assert.InRange(view.Current!.Progress, 0.6, 0.7);
        n.Economy.Social *= 0.5;
        Ambitions.Monthly(sim);
        Assert.Equal(0, n.Ambitions.Held);
        double legitimacy = n.Politics.Legitimacy = 50;
        while (n.Ambitions.Current.Length > 0) Ambitions.Monthly(sim);
        Assert.Equal(1, n.Ambitions.Missed);
        Assert.Equal(legitimacy - Cat(sim).FailLegitimacy, n.Politics.Legitimacy, 6);
        Assert.Equal(0, n.Ambitions.Past.Single().Reward);
    }

    [Fact]
    public void ThePlayerIsAskedAndTheAiChooses()
    {
        var sim = NewSim();
        var n = Playing(sim, "ETH");
        Assert.Contains(Ambitions.Alerts(sim, n), a => a.Key == "ambition_choose");
        Ambitions.Monthly(sim);
        Assert.Equal("", n.Ambitions.Current);
        Assert.NotEqual("", Nation(sim, "KEN").Ambitions.Current);
        new ChooseAmbitionCommand { Nation = n.Id, Ambition = n.Ambitions.Offers[0] }.Apply(sim);
        Assert.Empty(Ambitions.Alerts(sim, n));
        Assert.NotNull(PlayerAmbitions.Build(sim, n.Id)!.Current);
        n.Ambitions.Months = 12 * 14; // a year before the deadline, with nothing to show
        Assert.Contains(Ambitions.Alerts(sim, n), a => a.Key == "ambition_late");
    }

    [Fact]
    public void AmbitionsSurviveSavingAndOlderSavesGetOffers()
    {
        var sim = NewSim();
        var n = Playing(sim, "ETH");
        new ChooseAmbitionCommand { Nation = n.Id, Ambition = "feed_ourselves" }.Apply(sim);
        sim.State.Nation(n.Rivals.FirstOrDefault(1)).Ambitions.Past.Add(new PastAmbition { Id = "sound_money", Day = 5, Reward = 1 });
        for (int i = 0; i < 40; i++) sim.Step();
        var loaded = Simulation.FromState(SaveGame.Deserialize(SaveGame.Serialize(sim.State, "x")).State, sim.Content);
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        Assert.Equal("feed_ourselves", loaded.State.Nation(n.Id).Ambitions.Current);

        loaded.State.Nation(n.Id).Ambitions = new NationAmbitions(); // as read from format 16
        Ambitions.Monthly(loaded);
        Assert.Equal(Cat(sim).Offers, loaded.State.Nation(n.Id).Ambitions.Offers.Count);
    }

    [Fact]
    public void TheScreenShowsEachAlertAndSectionOnce()
    {
        var sim = NewSim();
        var n = Playing(sim, "ETH");
        var builder = new SnapshotBuilder(sim);
        var first = builder.Build(true, 1);
        Assert.Equal(first.Alerts.Select(a => a.Key).Distinct().Count(), first.Alerts.Length);
        Assert.Equal(3, first.PlayerAmbitions!.Offers.Length);
        new ChooseAmbitionCommand { Nation = n.Id, Ambition = "road_to_the_sea" }.Apply(sim);
        var next = builder.Build(true, 1);
        Assert.NotNull(next.PlayerAmbitions!.Current);
        Assert.Single(next.Outliner, x => x.Key == "ambition");
        Assert.DoesNotContain(next.Alerts, a => a.Key == "ambition_choose");
    }
}
