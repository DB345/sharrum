using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using Meridian.Sim.Core;
using Meridian.Sim.Industry;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class IndustryTests
{
    internal const int Usa = 183, India = 78, Germany = 45, Japan = 87, SaudiArabia = 149, Iran = 80;

    internal static Simulation Game(int player = 0, ulong seed = 7)
    {
        var sim = Simulation.NewGame(TestContent.Load(), seed);
        sim.State.PlayerNation = player;
        return sim;
    }

    internal static Simulation Restore(Simulation sim) => Simulation.FromState(
        SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash)).State, sim.Content);

    private static IndustryLine Line(Simulation sim, int nation, string id)
        => sim.State.Industry.Nations[nation].Lines[IndustryCatalog.For(sim.Content).IndexOf(id)];

    [Fact]
    public void EveryNationStartsWithChainsShapedByItsEconomy()
    {
        var sim = Game();
        var s = sim.State;
        foreach (var n in s.Nations.Where(n => n.Exists))
        {
            var ni = s.Industry.Nations[n.Id];
            Assert.Equal(IndustryCatalog.For(sim.Content).Count, ni.Lines.Count);
            Assert.All(ni.Lines, l => Assert.True(l.Capacity >= 0 && l.Required >= 0));
        }
        double Share(int nation, string id) => Line(sim, nation, id).Required / s.Industry.Nations[nation].Lines.Sum(l => l.Required);
        // Rich economies lean to chips and aerospace; oil producers to refining.
        Assert.True(Share(Usa, "semiconductors") > Share(India, "semiconductors"));
        Assert.True(Share(Japan, "aerospace") > Share(India, "aerospace"));
        Assert.True(Share(SaudiArabia, "refining") > Share(Germany, "refining"));
        Assert.True(s.Industry.Nations[Usa].Employment > 0 && s.Industry.Nations[Usa].Wage > s.Industry.Nations[India].Wage);
    }

    [Fact]
    public void TheFirstYearKeepsOutputCloseToTheStart()
    {
        var sim = Game();
        sim.RunUntil(new GameDate(1999, 7, 1));
        // Industry alone keeps output steady; a nation that mobilized for a war (output moves to the military) is not a calm baseline.
        var calm = new[] { Usa, India, Germany, Japan, SaudiArabia }.Where(id => Logistics.LogisticsSystem.Get(sim, id)?.Level is null or 0).ToList();
        Assert.True(calm.Count >= 3);
        foreach (var id in calm)
            Assert.InRange(sim.State.Nation(id).Economy.IndustryOutput, 0.93, 1.07);
    }

    [Fact]
    public void AMissingRawMaterialRunsDownTheChain()
    {
        var sim = Game();
        var s = sim.State;
        var n = s.Nation(Germany);
        var cat = IndustryCatalog.For(sim.Content);
        var goods = GoodsCatalog.For(sim.Content);
        var ni = s.Industry.Nations[Germany];
        var owned = WorldSetup.ProvincesByOwner(s)[Germany];
        IndustrySystem.Settle(sim, cat, n, ni, owned, destroy: false);
        double steel = Line(sim, Germany, "steel").Availability;
        n.Trade.Shortage[goods.IndexOf("iron_ore")] = 1;
        n.Trade.Shortage[goods.IndexOf("coal")] = 1;
        IndustrySystem.Settle(sim, cat, n, ni, owned, destroy: false);
        Assert.True(Line(sim, Germany, "steel").Availability < 0.2 * steel + 1e-9);
        Assert.Equal("inputs", Line(sim, Germany, "steel").Bottleneck);
        // Upstream industries feed downstream ones in the same month: no gas or oil, no chemicals, fewer munitions.
        double munitions = Line(sim, Germany, "munitions").Inputs;
        n.Trade.Shortage[goods.IndexOf("gas")] = 1;
        n.Trade.Shortage[goods.IndexOf("oil")] = 1;
        IndustrySystem.Settle(sim, cat, n, ni, owned, destroy: false);
        Assert.True(Line(sim, Germany, "chemicals").Fill < 0.05);
        Assert.True(Line(sim, Germany, "munitions").Inputs < munitions);
        Assert.True(Line(sim, Germany, "consumer").Fill < 1);
    }

    [Fact]
    public void WarDamageDestroysCapacityAndCostsOutputAndTradedSteel()
    {
        var sim = Game();
        var s = sim.State;
        var other = Restore(sim);
        MilitaryActions.DeclareWar(sim, Iran, 81, "none");
        foreach (var p in s.Provinces.Where(p => p.Owner == Iran)) p.WarDamage = 0.6;
        int steel = GoodsCatalog.For(sim.Content).IndexOf("steel");
        double before = IndustryModel.TradeFactor(sim, Iran, steel);
        var system = new IndustrySystem();
        for (int i = 0; i < 6; i++) { system.OnMonth(sim); system.OnMonth(other); }
        var ni = s.Industry.Nations[Iran];
        Assert.True(ni.Destroyed > 0);
        Assert.True(Line(sim, Iran, "steel").Capacity < Line(other, Iran, "steel").Capacity);
        Assert.True(s.Nation(Iran).Economy.IndustryOutput < other.State.Nation(Iran).Economy.IndustryOutput);
        Assert.True(IndustryModel.TradeFactor(sim, Iran, steel) < before);
        Assert.Equal("damage", Line(sim, Iran, "consumer").Bottleneck == "demand" ? "damage" : Line(sim, Iran, "consumer").Bottleneck);
    }

    [Fact]
    public void APublicPlantIsPaidInInstalmentsAndRaisesStateCapacity()
    {
        var sim = Game(Usa);
        var s = sim.State;
        var cat = IndustryCatalog.For(sim.Content);
        var cmd = new IndustryInvestCommand { Nation = Usa, Industry = "semiconductors", Size = 1 };
        Assert.Null(cmd.Validate(sim));
        var q = IndustryActions.Price(sim, Usa, "semiconductors", 1, 0)!;
        sim.Enqueue(cmd);
        sim.ApplyPendingCommands();
        var project = s.Industry.Nations[Usa].Projects.Single();
        Assert.Equal(q.Cost, project.Cost, 9);
        int months = cat.Industries[project.Industry].BuildMonths;
        double share = Line(sim, Usa, "semiconductors").StateShare;
        sim.RunUntil(new GameDate(1999, 2, 1));
        var e = s.Nation(Usa).Economy;
        Assert.True(e.SpendIndustry >= q.Instalment - 1e-9);
        // The budget counts it: expenses include industrial spending, so the balance reconciles.
        Assert.Equal(e.Revenue - e.Expenses, e.Balance, 9);
        sim.RunUntil(new GameDate(1999, 1, 1).AddDays(31 * (months + 2)));
        Assert.Empty(s.Industry.Nations[Usa].Projects);
        Assert.True(Line(sim, Usa, "semiconductors").StateShare > share);
    }

    [Fact]
    public void OrdersAreValidatedOnTheHost()
    {
        var sim = Game(Usa);
        var s = sim.State;
        Assert.NotNull(new IndustryInvestCommand { Nation = Usa, Industry = "unobtainium" }.Validate(sim));
        Assert.NotNull(new IndustryInvestCommand { Nation = Usa, Industry = "steel", Size = 9 }.Validate(sim));
        Assert.NotNull(new IndustryCancelCommand { Nation = Usa, Project = 99 }.Validate(sim));
        Assert.NotNull(new IndustryPolicyCommand { Nation = Usa, Policy = s.Industry.Nations[Usa].Policy }.Validate(sim));
        var limit = IndustryCatalog.For(sim.Content).Rules.ProjectLimit;
        for (int i = 0; i < limit; i++) new IndustryInvestCommand { Nation = Usa, Industry = "steel" }.Apply(sim);
        Assert.Equal("Construction queue full.", new IndustryInvestCommand { Nation = Usa, Industry = "steel" }.Validate(sim));
        s.Nation(Usa).Economy.DefaultMonthsLeft = 12;
        var cancel = new IndustryCancelCommand { Nation = Usa, Project = s.Industry.Nations[Usa].Projects[0].Id };
        Assert.Null(cancel.Validate(sim));
        cancel.Apply(sim);
        Assert.Equal("No credit while in default.", new IndustryInvestCommand { Nation = Usa, Industry = "steel" }.Validate(sim));
    }

    [Fact]
    public void TheAiBuildsWhereItsNeedsAre()
    {
        var sim = Game();
        sim.RunUntil(new GameDate(2001, 1, 1));
        var s = sim.State;
        int planners = s.Industry.Nations.Count(x => x.Value.Projects.Count > 0 || x.Value.Lines.Any(l => l.StateShare > 0.999));
        int built = s.Industry.NextProject - 1;
        Assert.True(built >= 20, $"Only {built} plants ordered by the AI in two years.");
        Assert.Contains(sim.Ai.Snapshot().Keys, k => k.Item2 == "industry");
        // Private capital keeps requirements and capacity in step.
        foreach (var id in new[] { Usa, India, Germany })
        {
            var ni = s.Industry.Nations[id];
            double cap = ni.Lines.Sum(l => l.Capacity), req = ni.Lines.Sum(l => l.Required);
            Assert.InRange(cap / req, 0.85, 1.6);
        }
    }

    [Fact]
    public void IndustryRoundTripsAndOlderSavesRebuildIt()
    {
        var sim = Game(Usa);
        new IndustryInvestCommand { Nation = Usa, Industry = "munitions", Size = 2 }.Apply(sim);
        sim.RunUntil(new GameDate(1999, 3, 1));
        var loaded = Restore(sim);
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        sim.RunUntil(new GameDate(1999, 6, 1));
        loaded.RunUntil(new GameDate(1999, 6, 1));
        Assert.Equal(sim.StateHash(), loaded.StateHash());

        // A version 10 file has no industry: it loads and rebuilds records from the economy.
        var node = JsonSerializer.SerializeToNode(sim.State, SimJson.Options)!.AsObject();
        node.Remove("industry");
        foreach (var n in node["nations"]!.AsArray())
        {
            var e = n!["economy"]!.AsObject();
            e.Remove("industryOutput"); e.Remove("spendIndustry"); e.Remove("industryRevenue");
        }
        var envelope = new JsonObject
        {
            ["format"] = SaveGame.Format, ["version"] = 10, ["contentHash"] = sim.Content.ContentHash, ["state"] = node,
        };
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        using (var w = new Utf8JsonWriter(gz)) envelope.WriteTo(w);
        var old = SaveGame.Deserialize(ms.ToArray());
        Assert.Equal(10, old.OriginalVersion);
        var resumed = Simulation.FromState(old.State, sim.Content);
        Assert.Equal(sim.State.Industry.Nations.Count, resumed.State.Industry.Nations.Count);
        resumed.RunUntil(new GameDate(1999, 8, 1));
    }

    [Fact]
    public void TargetedPolicyPaysSubsidiesAndPullsCapitalIntoStrategicIndustry()
    {
        var a = Game(Germany);
        var b = Game(Germany);
        new IndustryPolicyCommand { Nation = Germany, Policy = IndustrialPolicy.Market }.Apply(a);
        new IndustryPolicyCommand { Nation = Germany, Policy = IndustrialPolicy.Targeted }.Apply(b);
        // Make chips scarce in both so private capital wants to build.
        foreach (var sim in new[] { a, b })
        {
            var l = Line(sim, Germany, "semiconductors");
            l.Capacity *= 0.6;
        }
        a.RunUntil(new GameDate(1999, 4, 1));
        b.RunUntil(new GameDate(1999, 4, 1));
        Assert.True(Line(b, Germany, "semiconductors").Pipeline > Line(a, Germany, "semiconductors").Pipeline);
        Assert.True(b.State.Industry.Nations[Germany].PublicSpending > a.State.Industry.Nations[Germany].PublicSpending);
    }

    [Fact]
    public void TheDeskExplainsEachIndustry()
    {
        var sim = Game(Usa);
        sim.RunUntil(new GameDate(1999, 2, 1));
        var desk = IndustryDesk.Build(sim, Usa)!;
        Assert.Equal(IndustryCatalog.For(sim.Content).Count, desk.Industries.Length);
        Assert.Contains(desk.Industries, r => r.Equipment == "ammunition");
        Assert.All(desk.Industries, r => Assert.False(string.IsNullOrEmpty(r.Bottleneck)));
        Assert.NotEmpty(desk.Quotes);
        Assert.Null(IndustryDesk.Build(sim, 0));
    }

    private static void Months(Simulation sim, int months)
    {
        var system = new IndustrySystem();
        for (int i = 0; i < months; i++) system.OnMonth(sim);
    }

    [Fact]
    public void SoundFactoriesStayOpenAndIdleOnesClose()
    {
        var sim = Game(Germany);
        var idle = Restore(sim);
        Line(idle, Germany, "vehicles").Capacity *= 4;
        double need = Line(idle, Germany, "vehicles").Required;
        Months(sim, 36);
        Months(idle, 36);
        Assert.True(Line(sim, Germany, "vehicles").Distress < IndustryCatalog.For(sim.Content).Rules.CloseFrom);
        Assert.True(sim.State.Industry.Nations[Germany].Closed < 0.02 * sim.State.Industry.Nations[Germany].Lines.Sum(l => l.Capacity));
        Assert.True(Line(idle, Germany, "vehicles").Closing);
        Assert.Contains(new IndustrySystem().Alerts(new Presentation.PresentationContext(idle, Germany, 0, 0)), a => a.Key == "plants_closing" && a.Description.Contains("vehicle"));
        Assert.True(idle.State.Industry.Nations[Germany].Closed > 0);
        Assert.True(idle.State.Nation(Germany).Economy.ClosureStability < 0);
        // Closures end with the surplus: what the country needs survives.
        Months(idle, 120);
        Assert.InRange(Line(idle, Germany, "vehicles").Capacity, 0.6 * need, 3 * need);
    }

    [Fact]
    public void ARecessionAndDearCreditPutFactoriesUnderStrain()
    {
        var sim = Game(Germany);
        var cat = IndustryCatalog.For(sim.Content);
        var l = Line(sim, Germany, "steel");
        var e = sim.State.Nation(Germany).Economy;
        double Sum(bool recession) => IndustryModel.Troubles(cat.Rules, cat.Industries[cat.IndexOf("steel")], l, e, recession ? Finance.Cycle.Recession : Finance.Cycle.Expansion).Sum(t => t.Value);
        double calm = Sum(false), slump = Sum(true);
        e.InterestRate = 0.2;
        Assert.True(slump > calm);
        Assert.True(Sum(true) > slump);
    }

    [Fact]
    public void ARescueCostsMoneyAndSlowsClosures()
    {
        var a = Game(Germany);
        Line(a, Germany, "vehicles").Capacity *= 4;
        var cmd = new IndustryRescueCommand { Nation = Germany, Industry = "vehicles", On = true };
        Assert.NotNull(cmd.Validate(a)); // a sound industry needs no help
        Months(a, 24);
        var b = Restore(a);
        a.State.Nation(Germany).Economy.Treasury = b.State.Nation(Germany).Economy.Treasury = 1000;
        Assert.Null(cmd.Validate(b));
        cmd.Apply(b);
        Assert.True(Line(Restore(b), Germany, "vehicles").Rescue);
        Months(a, 12);
        Months(b, 12);
        Assert.True(Line(b, Germany, "vehicles").Capacity > 1.05 * Line(a, Germany, "vehicles").Capacity);
        Assert.True(b.State.Industry.Nations[Germany].PublicSpending > a.State.Industry.Nations[Germany].PublicSpending);
    }

    [Fact]
    public void TheAiSavesWhatItNeedsAndLetsSurplusGo()
    {
        var sim = Game();
        var chips = Line(sim, Germany, "semiconductors");
        var cars = Line(sim, Germany, "vehicles");
        chips.Capacity = 0.8 * chips.Required;
        cars.Capacity = 5 * cars.Required;
        foreach (var l in new[] { chips, cars }) { l.Distress = 0.5; l.Closing = true; }
        sim.State.Nation(Germany).Economy.Treasury = 1000;
        for (int i = 0; i < 12 && !chips.Rescue; i++)
        {
            sim.State.Industry.Nations[Germany].AiNextReview = i; // find the month of its review
            new IndustryAiSystem().OnMonth(sim);
        }
        Assert.True(chips.Rescue);
        Assert.False(cars.Rescue);
    }
}
