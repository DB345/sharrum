using Meridian.Sim.Affairs;
using Meridian.Sim.Core;
using Meridian.Sim.Industry;
using Meridian.Sim.Logistics;
using Meridian.Sim.Military;

namespace Meridian.Sim.Tests;

public class LogisticsTests
{
    private const int Usa = IndustryTests.Usa, Iran = IndustryTests.Iran, Iraq = 81;
    private static Simulation Game(int player = 0, ulong seed = 11) => IndustryTests.Game(player, seed);

    [Fact]
    public void ForcesStartWithRealInventoriesAndStoresFollowThem()
    {
        var sim = Game();
        var l = LogisticsSystem.Get(sim, Usa)!;
        var cat = LogisticsCatalog.For(sim.Content);
        for (int k = 0; k < LogisticsCatalog.Kinds; k++)
        {
            Assert.True(l.Requirement[k] > 0, cat.Supplies[k].Id);
            Assert.Equal(l.Requirement[k] * cat.Rules.StartStock, l.Inventory[k], 6);
        }
        sim.RunUntil(new GameDate(1999, 3, 1));
        var m = sim.State.Affairs.Get(Usa);
        for (int k = 0; k < LogisticsCatalog.Kinds; k++) Assert.Equal(LogisticsSystem.Ratio(l, k), m.Stores[k], 9);
        // Peacetime procurement tops stocks up toward requirements.
        Assert.True(l.Produced.Sum() > 0);
        Assert.True(l.Procurement > 0 && l.Procurement <= sim.State.Nation(Usa).Economy.SpendMilitary + 1e-9);
    }

    [Fact]
    public void WarAndBattlesBurnSuppliesAndWeakenCombat()
    {
        var war = Game();
        var peace = IndustryTests.Restore(war);
        MilitaryActions.DeclareWar(war, Iran, Iraq, "none");
        war.RunUntil(new GameDate(1999, 3, 1));
        peace.RunUntil(new GameDate(1999, 3, 1));
        var a = LogisticsSystem.Get(war, Iran)!;
        var b = LogisticsSystem.Get(peace, Iran)!;
        Assert.True(a.Inventory[LogisticsCatalog.Fuel] < b.Inventory[LogisticsCatalog.Fuel]);
        // Emptying the ammunition depot shows up in land combat strength.
        double before = Governance.Factor(war, Iran, 0);
        a.Inventory[LogisticsCatalog.Ammunition] = 0;
        var army = war.State.Military.Armies.First(x => x.Owner == Iran);
        war.State.Military.Battles.Add(new BattleState { Id = 999, Province = army.Location, Attackers = { army.Id }, Defenders = { army.Id } });
        new LogisticsSystem().OnDay(war);
        war.State.Military.Battles.RemoveAll(x => x.Id == 999);
        Assert.Equal(0, war.State.Affairs.Get(Iran).Stores[LogisticsCatalog.Ammunition]);
        Assert.True(Governance.Factor(war, Iran, 0) < before);
    }

    [Fact]
    public void ProcurementIsLimitedByIndustryAndImportsCostMore()
    {
        var sim = Game();
        var icat = IndustryCatalog.For(sim.Content);
        var cat = LogisticsCatalog.For(sim.Content);
        double full = LogisticsSystem.IndustryLimit(sim, cat, icat, Iran, LogisticsCatalog.Ammunition, Mobilization.Peace);
        double mobilized = LogisticsSystem.IndustryLimit(sim, cat, icat, Iran, LogisticsCatalog.Ammunition, Mobilization.Full);
        Assert.True(full > 0 && mobilized > full);
        var line = sim.State.Industry.Nations[Iran].Lines[icat.IndexOf("munitions")];
        line.Capacity = 0;
        Assert.Equal(0, LogisticsSystem.IndustryLimit(sim, cat, icat, Iran, LogisticsCatalog.Ammunition, Mobilization.Full));
        // Without domestic munitions, stocks still refill from abroad, more slowly per dollar.
        var l = LogisticsSystem.Get(sim, Iran)!;
        l.Inventory[LogisticsCatalog.Ammunition] = 0;
        sim.RunUntil(new GameDate(1999, 3, 1));
        Assert.True(l.Produced[LogisticsCatalog.Ammunition] > 0);
    }

    [Fact]
    public void DepletedFormationsNeedVehiclesToRecover()
    {
        var a = Game();
        var b = IndustryTests.Restore(a);
        foreach (var sim in new[] { a, b })
            foreach (var army in sim.State.Military.Armies.Where(x => x.Owner == Iran))
                foreach (var u in army.Units) u.Strength = 0.5;
        LogisticsSystem.Get(a, Iran)!.Inventory[LogisticsCatalog.Armour] = 0;
        // Block procurement of armour in the empty depot by removing the vehicle industry and its import budget.
        a.State.Nation(Iran).Economy.Military = 0;
        b.State.Nation(Iran).Economy.Military = 0;
        double armour = LogisticsSystem.Get(b, Iran)!.Inventory[LogisticsCatalog.Armour];
        a.RunUntil(new GameDate(1999, 2, 1));
        b.RunUntil(new GameDate(1999, 2, 1));
        double Strength(Simulation sim) => sim.State.Military.Armies.Where(x => x.Owner == Iran).SelectMany(x => x.Units).Average(u => u.Strength);
        Assert.True(Strength(b) > Strength(a));
        Assert.True(LogisticsSystem.Get(b, Iran)!.Inventory[LogisticsCatalog.Armour] < armour);
    }

    [Fact]
    public void MobilizationRaisesManpowerAndCostsOutputAndMoney()
    {
        var sim = Game(Usa);
        var s = sim.State;
        sim.RunUntil(new GameDate(1999, 2, 1));
        var m = s.Nation(Usa).Military;
        double max = m.ManpowerMax, pool = m.Manpower;
        var cmd = new MobilizeCommand { Nation = Usa, Level = Mobilization.Full };
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        Assert.True(m.ManpowerMax > max && m.Manpower > pool);
        Assert.NotNull(new MobilizeCommand { Nation = Usa, Level = Mobilization.Full }.Validate(sim));
        Assert.NotNull(new MobilizeCommand { Nation = Usa, Level = 5 }.Validate(sim));
        sim.RunUntil(new GameDate(1999, 3, 1));
        var e = s.Nation(Usa).Economy;
        Assert.True(e.MobilizationDrag > 0 && e.SpendMobilization > 0);
        Assert.Equal(e.Revenue - e.Expenses, e.Balance, 9);
        new MobilizeCommand { Nation = Usa, Level = Mobilization.Peace }.Apply(sim);
        sim.RunUntil(new GameDate(1999, 4, 1));
        // Demobilization is gradual: some drag remains for a few months.
        Assert.True(e.MobilizationDrag > 0);
        sim.RunUntil(new GameDate(1999, 9, 1));
        Assert.Equal(0, e.MobilizationDrag);
        Assert.True(m.ManpowerMax < max * 1.01);
    }

    [Fact]
    public void ExhaustionIsExplainedByCause()
    {
        var sim = Game(Usa);
        MilitaryActions.DeclareWar(sim, Usa, Iraq, "none");
        sim.RunUntil(new GameDate(1999, 2, 1));
        var l = LogisticsSystem.Get(sim, Iraq)!;
        Assert.True(l.PreWarGdp > 0, "pre-war snapshot taken");
        // Economic collapse and lost industry add exhaustion on top of duration.
        l.PreWarGdp = sim.State.Nation(Iraq).Economy.Gdp * 2;
        l.PreWarIndustry = sim.State.Industry.Nations[Iraq].Lines.Sum(x => x.Capacity) * 2;
        double before = sim.State.Nation(Iraq).Military.WarExhaustion;
        sim.RunUntil(new GameDate(1999, 3, 1));
        Assert.True(l.Exhaustion[0] > 0, "duration");
        Assert.True(l.Exhaustion[4] > 0, "economy");
        Assert.True(l.Exhaustion[5] > 0, "industry");
        Assert.True(sim.State.Nation(Iraq).Military.WarExhaustion - before >= l.Exhaustion.Sum() - 1e-6 || sim.State.Nation(Iraq).Military.WarExhaustion >= MilitaryParams.For(sim.Content).ExhaustionMax - 1e-6);
        var desk = LogisticsDesk.Build(sim, Iraq)!;
        Assert.Equal(LogisticsSystem.ExhaustionCauses.Length, desk.Exhaustion.Length);
        Assert.Equal(5, desk.Supplies.Length);
        Assert.Equal(3, desk.Options.Length);
    }

    [Fact]
    public void TheAiEndsAWarItCannotSustain()
    {
        var sim = Game();
        var s = sim.State;
        MilitaryActions.DeclareWar(sim, Usa, Iraq, "none");
        var war = s.Military.Wars.Single(w => w.Involves(Iraq) && w.Involves(Usa));
        sim.RunUntil(new GameDate(1999, 2, 1));
        // Strip the attacker's supplies and money: it should look for a way out.
        var l = LogisticsSystem.Get(sim, Iraq)!;
        // Supply alone decides only after the opening grace period (Alpha 6.8).
        int months = LogisticsCatalog.For(sim.Content).Rules.AiPeaceGraceMonths + 3;
        // ...and once the shortage is felt as war exhaustion (Alpha 6.8).
        var rules = LogisticsCatalog.For(sim.Content).Rules;
        for (int i = 0; i < months; i++)
        {
            Array.Clear(l.Inventory);
            s.Nation(Iraq).Military.WarExhaustion = Math.Max(s.Nation(Iraq).Military.WarExhaustion, rules.AiSupplyPeaceExhaustion);
            sim.RunUntil(s.Clock.Date.AddDays(31));
            if (!s.Military.Wars.Contains(war)) break;
        }
        Assert.DoesNotContain(war, s.Military.Wars);
        Assert.Contains(sim.Ai.Snapshot(), d => d.Key.Item1 == Iraq && d.Key.Item2 == "logistics" && d.Value.Reason.StartsWith("War unsustainable"));
    }

    [Fact]
    public void SeaLiftLimitsOverseasSupply()
    {
        var sim = Game();
        var r = LogisticsCatalog.For(sim.Content).Rules;
        Assert.True(LogisticsSystem.Lift(sim, Usa) > LogisticsSystem.Lift(sim, Iraq));
        Assert.Equal(1, LogisticsSystem.OverseasFactor(r, 10, 5));
        Assert.True(LogisticsSystem.OverseasFactor(r, 5, 10) < 1);
        Assert.True(LogisticsSystem.OverseasFactor(r, 1, 10) < LogisticsSystem.OverseasFactor(r, 5, 10));
    }

    [Fact]
    public void LogisticsRoundTrip()
    {
        var sim = Game(Usa);
        new MobilizeCommand { Nation = Usa, Level = Mobilization.Partial }.Apply(sim);
        MilitaryActions.DeclareWar(sim, Iran, Iraq, "none");
        sim.RunUntil(new GameDate(1999, 3, 1));
        var loaded = IndustryTests.Restore(sim);
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        sim.RunUntil(new GameDate(1999, 5, 1));
        loaded.RunUntil(new GameDate(1999, 5, 1));
        Assert.Equal(sim.StateHash(), loaded.StateHash());
    }
}
