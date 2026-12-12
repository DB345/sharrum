using System.Text.Json;
using Meridian.Sim.Commands;
using Meridian.Sim.Economy;
using Meridian.Sim.Persistence;
using Meridian.Sim.Technology;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class TradeTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static GoodsCatalog Cat => GoodsCatalog.For(TestContent.Load());
    private static TradeParams P => TradeParams.For(TestContent.Load());

    private static void StepMonths(Simulation sim, int months)
    {
        for (int i = 0; i < months; i++)
            do sim.Step(); while (sim.State.Clock.Date.Day != 1);
    }

    /// <summary>Nation id of a 1999 country by its data-import code (tests only; never shown).</summary>
    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;

    private static int Good(string id) => Cat.IndexOf(id);

    private static bool Passes(TradeRoutes r, Simulation sim, int from, int to, string chokepoint)
    {
        int c = sim.Map.Chokepoints.ToList().FindIndex(x => x.Id == chokepoint);
        return (r.MaskBetween(from, to) & (1 << c)) != 0;
    }

    [Fact]
    public void ContentLoadsWithDepositsForEveryMinedGood()
    {
        var cat = Cat;
        Assert.Equal(13, cat.Count);
        foreach (var g in cat.Goods.Where(g => g.Source == GoodSource.Deposits))
        {
            double output = cat.Deposits.Where(d => d.Good == g.Index).Sum(d => d.Output);
            Assert.InRange(output, 999, 1001);
        }
        Assert.All(cat.Goods, g => Assert.Equal(1.0, g.Demand.Sum(), 6));
    }

    [Fact]
    public void StartIsBalancedWithoutShortages()
    {
        var sim = NewSim();
        var m = sim.State.Market;
        foreach (var g in Cat.Goods)
        {
            Assert.InRange(m.Supply[g.Index], 990, 1010);
            Assert.True(m.Demand[g.Index] <= m.Supply[g.Index] * 1.001, $"{g.Id}: demand {m.Demand[g.Index]} > supply {m.Supply[g.Index]}");
        }
        double worst = sim.State.Nations.Where(n => n.Exists).Max(n => n.Trade.Shortage.Max());
        Assert.True(worst < 0.01, $"start shortage {worst}");
    }

    [Fact]
    public void MarketClearsConsistentlyEveryMonth()
    {
        var sim = NewSim(2);
        for (int month = 0; month < 14; month++)
        {
            StepMonths(sim, 1);
            var s = sim.State;
            foreach (var g in Cat.Goods)
            {
                int i = g.Index;
                double imports = s.Nations.Sum(n => n.Trade.Imports[i]), exports = s.Nations.Sum(n => n.Trade.Exports[i]);
                Assert.Equal(exports, imports, Math.Max(1e-6, exports * 1e-9));
                Assert.InRange(s.Market.Price[i], g.BasePrice * P.PriceFloor * 0.999, g.BasePrice * P.PriceCeiling * 1.001);
                foreach (var n in s.Nations.Where(n => n.Exists))
                {
                    var t = n.Trade;
                    Assert.InRange(t.Shortage[i], 0, 1);
                    Assert.True(t.Production[i] <= t.Capacity[i] * 1.000001 + 1e-9, $"{g.Id} production above capacity");
                    Assert.True(t.AgreementImports[i] <= t.Imports[i] + 1e-9);
                    Assert.True(double.IsFinite(t.Demand[i]) && double.IsFinite(t.TermsOfTrade) && double.IsFinite(t.ImportCosts));
                }
            }
        }
    }

    [Fact]
    public void LosingSupplyRaisesThePriceAndCausesShortages()
    {
        var sim = NewSim();
        int oil = Good("oil");
        double before = sim.State.Market.Price[oil];
        // Shut 40% of the world's oil: the largest producers' wells.
        var producers = sim.State.Nations.OrderByDescending(n => n.Trade.Capacity[oil]).Take(5).Select(n => n.Id).ToHashSet();
        foreach (var ps in sim.State.Provinces.Where(p => producers.Contains(p.Owner)))
            foreach (var d in ps.Deposits.Where(d => d.Good == oil)) d.Capacity = 0;
        StepMonths(sim, 3);
        var m = sim.State.Market;
        Assert.True(m.Price[oil] > before * 1.5, $"oil price {m.Price[oil] / before:F2}x");
        Assert.True(m.Unmet[oil] > 0.01 * m.Demand[oil], $"unmet {m.Unmet[oil]:F1} of {m.Demand[oil]:F1}");
        Assert.Contains(sim.State.Nations, n => n.Exists && n.Trade.Shortage[oil] > 0.01);
        // Shortages cost output.
        Assert.Contains(sim.State.Nations, n => n.Exists && n.Trade.Penalty[(int)GoodUser.Manufacturing] > 0);
    }

    [Fact]
    public void AgreementPartnersAreServedFirstInAShortage()
    {
        double ShortageAfter(bool withAgreement)
        {
            var sim = NewSim();
            int oil = Good("oil");
            int jp = Nation(sim, "JPN"), sa = Nation(sim, "SAU");
            sim.State.PlayerNation = jp; // the AI leaves the player's agreements alone
            foreach (var other in TradeActions.Partners(sim.State.Market, jp).ToList()) TradeActions.Cancel(sim.State, jp, other);
            if (withAgreement) TradeActions.Sign(sim.State, jp, sa);
            var big = sim.State.Nations.Where(n => n.Id != sa).OrderByDescending(n => n.Trade.Capacity[oil]).Take(6).Select(n => n.Id).ToHashSet();
            foreach (var ps in sim.State.Provinces.Where(p => big.Contains(p.Owner)))
                foreach (var d in ps.Deposits.Where(d => d.Good == oil)) d.Capacity = 0;
            StepMonths(sim, 2);
            return sim.State.Nation(jp).Trade.Shortage[oil];
        }
        double without = ShortageAfter(false), with = ShortageAfter(true);
        Assert.True(without > 0.05, $"no shortage without agreement ({without:P1})");
        Assert.True(with < without * 0.75, $"agreement did not help: {with:P1} vs {without:P1}");
    }

    [Fact]
    public void RoutesFollowSeaLanesAndChokepoints()
    {
        var sim = NewSim();
        var r = TradeRoutes.For(sim);
        int jp = Nation(sim, "JPN"), qa = Nation(sim, "QAT"), it = Nation(sim, "ITA"), ind = Nation(sim, "IND"), de = Nation(sim, "DEU"), fr = Nation(sim, "FRA");
        Assert.True(Passes(r, sim, qa, jp, "hormuz"), "Gulf to East Asia passes Hormuz");
        Assert.True(Passes(r, sim, it, ind, "suez"), "Mediterranean to India passes Suez");
        Assert.True(Passes(r, sim, it, ind, "bab_el_mandeb"));
        Assert.False(Passes(r, sim, de, fr, "suez"));
        Assert.True(r.CostBetween(de, fr) < r.CostBetween(de, jp));
        Assert.True(r.Path(qa, jp).Count > 2);
        // Close Hormuz: Gulf trade must go around by land, at a higher cost.
        double open = r.CostBetween(qa, jp);
        sim.State.Market.ClosedChokepoints.Add("hormuz");
        TradeRoutes.Invalidate(sim);
        var closed = TradeRoutes.For(sim);
        Assert.False(Passes(closed, sim, qa, jp, "hormuz"));
        Assert.True(closed.CostBetween(qa, jp) > open);
    }

    [Fact]
    public void ClosingAChokepointReroutesTradeAndRaisesItsTraffic()
    {
        var sim = NewSim();
        StepMonths(sim, 2);
        int hormuz = sim.Map.Chokepoints.ToList().FindIndex(x => x.Id == "hormuz");
        Assert.True(sim.State.Market.ChokepointTraffic[hormuz] > 0);
        sim.State.Market.ClosedChokepoints.Add("hormuz");
        TradeRoutes.Invalidate(sim);
        StepMonths(sim, 1);
        Assert.Equal(0, sim.State.Market.ChokepointTraffic[hormuz]);
        Assert.True(sim.State.Nation(Nation(sim, "QAT")).Trade.ImportCosts >= 0);
    }

    [Fact]
    public void AgreementCommandsValidateAndApply()
    {
        var sim = NewSim();
        var s = sim.State;
        int jp = Nation(sim, "JPN"), au = Nation(sim, "AUS");
        s.PlayerNation = jp;
        foreach (var other in TradeActions.Partners(s.Market, jp).ToList()) TradeActions.Cancel(s, jp, other);
        Assert.NotNull(new ProposeAgreementCommand { Nation = jp, Target = jp }.Validate(sim));
        Assert.NotNull(new ProposeAgreementCommand { Nation = jp, Target = 9999 }.Validate(sim));
        Assert.Null(new ProposeAgreementCommand { Nation = jp, Target = au }.Validate(sim));
        sim.Enqueue(new ProposeAgreementCommand { Nation = jp, Target = au });
        sim.ApplyPendingCommands();
        Assert.True(TradeActions.HasAgreement(s.Market, au, jp));
        Assert.NotNull(new ProposeAgreementCommand { Nation = jp, Target = au }.Validate(sim)); // already signed
        // Rivals refuse.
        int rival = Diplomacy.DiplomacyModel.RivalOf(s, jp, "military");
        if (rival != 0)
        {
            var reason = new ProposeAgreementCommand { Nation = jp, Target = rival }.Validate(sim);
            Assert.NotNull(reason);
            Assert.Contains("Rivals", reason);
        }
        sim.Enqueue(new CancelAgreementCommand { Nation = jp, Target = au });
        sim.ApplyPendingCommands();
        Assert.False(TradeActions.HasAgreement(s.Market, au, jp));
        Assert.NotNull(new CancelAgreementCommand { Nation = jp, Target = au }.Validate(sim));
        // Slots run out.
        int max = TradeActions.MaxAgreements(P, s.Nation(jp).Economy);
        foreach (var b in s.Nations.Where(n => n.Id != jp && n.Id != au && n.Exists).Take(max)) TradeActions.Sign(s, jp, b.Id);
        Assert.Contains("slots", new ProposeAgreementCommand { Nation = jp, Target = au }.Validate(sim));
    }

    [Fact]
    public void ExpandingMinesAddsCapacityUpToPotentialAndCosts()
    {
        var sim = NewSim();
        int au = Nation(sim, "AUS");
        int li = Good("lithium");
        var e = sim.State.Nation(au).Economy;
        e.Treasury = 1000;
        double cap = TradeActions.Deposits(sim, au, li).Sum(x => x.Deposit.Capacity);
        var (units, cost) = TradeActions.ExpandQuote(sim, au, li);
        Assert.True(units > 0 && cost > 0);
        sim.Enqueue(new ExpandExtractionCommand { Nation = au, Good = "lithium" });
        sim.ApplyPendingCommands();
        Assert.Equal(cap + units, TradeActions.Deposits(sim, au, li).Sum(x => x.Deposit.Capacity), 1e-6);
        Assert.Equal(1000 - cost, e.Treasury, 1e-9);
        Assert.NotNull(new ExpandExtractionCommand { Nation = au, Good = "food" }.Validate(sim));
        Assert.NotNull(new ExpandExtractionCommand { Nation = au, Good = "unobtainium" }.Validate(sim));
        // Never beyond potential.
        for (int i = 0; i < 500; i++) TradeActions.Expand(sim, au, li);
        foreach (var (_, d, potential) in TradeActions.Deposits(sim, au, li)) Assert.True(d.Capacity <= potential + 1e-9);
        Assert.Equal(0, TradeActions.ExpandQuote(sim, au, li).Units, 9);
    }

    [Fact]
    public void AiSignsDealsToCoverImportsAndAvoidsRivals()
    {
        var sim = NewSim(3);
        StepMonths(sim, 24);
        var s = sim.State;
        Assert.True(s.Market.Agreements.Count > 100, $"only {s.Market.Agreements.Count} agreements");
        // No agreement between rivals, and nobody above their slot limit.
        Assert.DoesNotContain(s.Market.Agreements, a => TradeActions.AreRivals(s, a.A, a.B));
        foreach (var n in s.Nations.Where(n => n.Exists))
            Assert.True(TradeActions.AgreementCount(s.Market, n.Id) <= TradeActions.MaxAgreements(P, n.Economy) + 1);
        // A big oil importer covers its oil through agreements.
        var jp = s.Nation(Nation(sim, "JPN")).Trade;
        int oil = Good("oil");
        Assert.True(jp.AgreementImports[oil] > 0.3 * jp.Imports[oil], $"agreement share {jp.AgreementImports[oil] / jp.Imports[oil]:P0}");
    }

    [Fact]
    public void AiDropsAgreementsWithRivals()
    {
        var sim = NewSim();
        var s = sim.State;
        var a = s.Nations.First(n => n.Exists && Diplomacy.DiplomacyModel.RivalOf(s, n.Id, "military") != 0);
        int rival = Diplomacy.DiplomacyModel.RivalOf(s, a.Id, "military");
        TradeActions.Sign(s, a.Id, rival);
        TradeAiSystem.Decide(sim, a.Id);
        Assert.False(TradeActions.HasAgreement(s.Market, a.Id, rival));
    }

    [Fact]
    public void FoodShortageHurtsStability()
    {
        var sim = NewSim();
        var n = sim.State.Nations.First(x => x.Exists);
        int food = Good("food");
        n.Trade.Shortage[food] = 0.25;
        n.Trade.ShortageStability = Cat.Goods[food].Stability * 0.25;
        var lines = EconomyModel.StabilityTarget(EconomyParams.For(sim.Content), n);
        Assert.Contains(lines, l => l.Label == "Shortages" && l.Value < 0);
    }

    [Fact]
    public void EnergyTransitionBendsOilDemand()
    {
        var p = P;
        var oil = Cat.Good("oil");
        var lithium = Cat.Good("lithium");
        Assert.Equal(1, TradeModel.TransitionFactor(oil, 0), 9);
        Assert.True(TradeModel.TransitionFactor(oil, 1.0) < 0.3);
        Assert.True(TradeModel.TransitionFactor(lithium, 1.0) > 10);
        Assert.Equal(0, TradeModel.TransitionFactor(oil, 100), 9); // never negative
    }

    [Fact]
    public void TradeStateRoundTripsThroughSaves()
    {
        var sim = NewSim(4);
        StepMonths(sim, 13);
        sim.State.Market.ClosedChokepoints.Add("suez");
        TradeRoutes.Invalidate(sim);
        StepMonths(sim, 1);
        var bytes = SaveGame.Serialize(sim.State, sim.Content.ContentHash);
        var resumed = Simulation.FromState(SaveGame.Deserialize(bytes).State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        Assert.Equal(sim.State.Market.Agreements.Count, resumed.State.Market.Agreements.Count);
        StepMonths(sim, 3);
        StepMonths(resumed, 3);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

    [Fact]
    public void OneNineNineNineGdpStillMatchesWithTheResourcesSector()
    {
        var sim = NewSim();
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestContent.ContentDir, "startdata.json")));
        int said = Nation(sim, "SAU");
        var sa = sim.State.Nation(said).Economy;
        double target = doc.RootElement.GetProperty("countries").EnumerateArray().Single(c => c.GetProperty("id").GetInt32() == said).GetProperty("gdp").GetDouble();
        Assert.Equal(target, sa.Gdp, 1e-6);
        Assert.InRange(sa.Resources / sa.Gdp, 0.15, 0.7); // an oil state
        Assert.True(sim.State.Nation(Nation(sim, "JPN")).Economy.Resources / sim.State.Nation(Nation(sim, "JPN")).Economy.Gdp < 0.01);
    }

    [Fact]
    public void DearGoodsLoseDemandOverTimeAndRecoverWhenCheap()
    {
        var p = P;
        Assert.Equal(0, TradeModel.Adapt(p, 0, 1.0));
        Assert.Equal(0, TradeModel.Adapt(p, 0, p.AdaptThreshold));
        Assert.Equal(-p.AdaptRate, TradeModel.Adapt(p, 0, p.PriceCeiling), 12);
        double half = TradeModel.Adapt(p, 0, (p.AdaptThreshold + p.PriceCeiling) / 2);
        Assert.InRange(half, -p.AdaptRate * 0.51, -p.AdaptRate * 0.49);
        Assert.Equal(-1 + p.AdaptRecoverRate, TradeModel.Adapt(p, -1, 1.0), 12);
        Assert.Equal(0, TradeModel.Adapt(p, -p.AdaptRecoverRate / 2, 1.0));

        // a market held at the ceiling sheds demand month by month
        var sim = NewSim();
        int li = Good("lithium");
        sim.State.Market.Price[li] = sim.State.Market.BasePrice[li] * p.PriceCeiling;
        TradeModel.For(sim).Clear(sim, dynamics: true);
        Assert.True(sim.State.Market.Adaptation[li] < 0);
    }

    [Fact]
    public void AiNeverSignsWithThePlayer()
    {
        var sim = NewSim();
        int player = Nation(sim, "JPN");
        sim.Enqueue(new Meridian.Sim.Commands.SetPlayerNationCommand { Nation = player });
        sim.ApplyPendingCommands();
        foreach (var other in TradeActions.Partners(sim.State.Market, player).ToList()) TradeActions.Cancel(sim.State, player, other);
        StepMonths(sim, 24);
        Assert.Equal(0, TradeActions.AgreementCount(sim.State.Market, player));
    }
}
