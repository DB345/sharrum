using Meridian.Sim.Core;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;

namespace Meridian.Sim.Tests;

public class WarDamageTests
{
    private static Simulation NewSim(ulong seed = 1) => Simulation.NewGame(TestContent.Load(), seed);
    private static MilitaryParams P => MilitaryParams.For(TestContent.Load());
    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;

    /// <summary>An Ethiopian province bordering Eritrea, not the capital.</summary>
    private static int EthBorder(Simulation sim, int eth, int eri)
    {
        var s = sim.State;
        foreach (var pr in s.Provinces.Where(x => x.Owner == eth && x.Id != s.Nation(eth).Capital).OrderBy(x => x.Id))
            if (sim.Map.Province(pr.Id).Neighbors.Any(nb => s.Provinces[nb - 1].Owner == eri)) return pr.Id;
        throw new InvalidOperationException("no border");
    }

    [Fact]
    public void OccupationRuinsAProvinceAndPeopleFleeToSafety()
    {
        var sim = NewSim();
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        Assert.True(MilitaryModel.AtWar(s, eri, eth));
        int target = EthBorder(sim, eth, eri);
        var pr = s.Province(target);
        pr.Controller = eri;
        double total = s.Provinces.Sum(x => x.Population);
        double before = pr.Population;
        WarDamage.Monthly(sim);
        Assert.True(pr.WarDamage >= P.DamageOccupied - 1e-12);
        Assert.True(pr.Population < before, "nobody fled");
        var flow = Assert.Single(s.Military.Refugees.Where(f => f.From == target));
        var host = s.Province(flow.To);
        Assert.Equal(host.Owner, host.Controller);
        Assert.False(MilitaryModel.AtWar(s, host.Owner, eth));
        // People move; none are lost.
        Assert.Equal(total, s.Provinces.Sum(x => x.Population), 3);
    }

    [Fact]
    public void RefugeesGoHomeAndCitiesAreRebuiltOnceItIsSafe()
    {
        var sim = NewSim();
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        int target = EthBorder(sim, eth, eri);
        var pr = s.Province(target);
        pr.Controller = eri;
        for (int i = 0; i < 3; i++) WarDamage.Monthly(sim);
        double damage = pr.WarDamage, low = pr.Population;
        double away = s.Military.Refugees.Where(f => f.From == target).Sum(f => f.People);
        Assert.True(away > 0);
        // Liberated, and the damage is light enough to go home.
        pr.Controller = eth;
        pr.WarDamage = P.RefugeeReturnDamage / 2;
        s.Military.BattleLog.RemoveAll(b => b.Province == target);
        WarDamage.Monthly(sim);
        Assert.True(pr.Population > low, "nobody came home");
        Assert.True(s.Military.Refugees.Where(f => f.From == target).Sum(f => f.People) < away);
        Assert.True(pr.WarDamage < P.RefugeeReturnDamage / 2);
        Assert.True(damage > 0);
    }

    [Fact]
    public void ReconstructionCostsMoneyAndRebuildsFaster()
    {
        double Rebuilt(bool on, out double paid)
        {
            var sim = NewSim();
            int eth = Nation(sim, "ETH");
            sim.Enqueue(new Commands.SetPlayerNationCommand { Nation = eth });
            sim.Enqueue(new ReconstructionCommand { Nation = eth, On = on });
            sim.Step();
            var n = sim.State.Nation(eth);
            var pr = sim.State.Province(n.Capital);
            pr.WarDamage = 0.4;
            n.Economy.Treasury = 1000;
            WarDamage.Monthly(sim);
            paid = 1000 - n.Economy.Treasury;
            Assert.Equal(on, n.Military.Reconstruction);
            return 0.4 - pr.WarDamage;
        }
        double slow = Rebuilt(false, out double free), fast = Rebuilt(true, out double paid);
        Assert.Equal(P.RebuildRate, slow, 9);
        Assert.Equal(P.RebuildRate * P.RebuildBoost, fast, 9);
        Assert.Equal(0, free, 9);
        Assert.True(paid > 0);
    }

    [Fact]
    public void TheAiPaysToRebuildWhenRuinsWeighOnItsEconomy()
    {
        var sim = NewSim();
        var s = sim.State;
        int eth = Nation(sim, "ETH");
        var n = s.Nation(eth);
        foreach (var pr in s.Provinces.Where(x => x.Owner == eth)) pr.WarDamage = 0.3;
        n.Economy.Treasury = 1000;
        WarDamage.Monthly(sim);
        Assert.True(n.Military.Reconstruction);
        Assert.True(n.Military.ReconstructionCost > 0);
    }

    [Fact]
    public void BattlesDamageTheProvinceAndCutItsOutput()
    {
        var sim = NewSim();
        var s = sim.State;
        int eth = Nation(sim, "ETH");
        var pr = s.Province(s.Nation(eth).Capital);
        for (int i = 0; i < 10; i++) WarDamage.BattleHour(sim, pr.Id);
        Assert.Equal(10 * P.DamageBattleHour, pr.WarDamage, 9);
        for (int i = 0; i < 100000; i++) WarDamage.BattleHour(sim, pr.Id);
        Assert.Equal(P.DamageMax, pr.WarDamage, 9);
    }

    [Fact]
    public void RefugeesSurviveSaveAndStayDeterministic()
    {
        var a = NewSim(7);
        var b = NewSim(7);
        a.RunUntil(new GameDate(2000, 6, 1));
        b.RunUntil(new GameDate(2000, 6, 1));
        Assert.Equal(a.StateHash(), b.StateHash());
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(a.State, a.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(a.StateHash(), resumed.StateHash());
        Assert.Equal(a.State.Military.Refugees.Count, resumed.State.Military.Refugees.Count);
        a.RunUntil(new GameDate(2000, 10, 1));
        resumed.RunUntil(new GameDate(2000, 10, 1));
        Assert.Equal(a.StateHash(), resumed.StateHash());
    }

    /// <summary>Ethiopia overrun except one province; its people must go abroad.</summary>
    private static (Simulation Sim, int Eth, int Eri, int Target) Overrun()
    {
        var sim = NewSim();
        var s = sim.State;
        int eri = Nation(sim, "ERI"), eth = Nation(sim, "ETH");
        int target = EthBorder(sim, eth, eri);
        foreach (var pr in s.Provinces.Where(x => x.Owner == eth)) pr.Controller = eri;
        return (sim, eth, eri, target);
    }

    [Fact]
    public void ClosedBordersTurnRefugeesBackAndTheSourceRemembers()
    {
        var (sim, eth, _, target) = Overrun();
        var s = sim.State;
        foreach (var n in s.Nations) n.Politics.ImmigrationPolicy = 2;
        double before = s.Province(target).Population;
        WarDamage.Monthly(sim);
        Assert.DoesNotContain(s.Military.Refugees, f => s.Province(f.From).Owner == eth);
        var r = Assert.Single(s.Military.Refused.Where(f => f.From == target));
        int host = s.Province(r.To).Owner;
        Assert.NotEqual(eth, host);
        Assert.Equal(before, s.Province(target).Population, 3);
        var m = Assert.Single(s.Diplomacy.Modifiers.Where(x => x.From == eth && x.To == host && x.Kind == "refused_refugees"));
        Assert.True(m.Value < 0);
        Assert.Equal("Turned our refugees away", Meridian.Sim.Diplomacy.DiplomacyModel.ModifierLabel("refused_refugees"));
    }

    [Fact]
    public void HostsShelterPayAndSomeSettleOpenBordersMost()
    {
        (double Hosted, double Settled, double Cost, double Goodwill) Run(int policy)
        {
            var (sim, eth, _, target) = Overrun();
            var s = sim.State;
            foreach (var n in s.Nations) n.Politics.ImmigrationPolicy = policy;
            WarDamage.Monthly(sim);
            var f = s.Military.Refugees.First(x => x.From == target);
            var hn = s.Nation(s.Province(f.To).Owner);
            double share = hn.Politics.ImmigrantShare, treasury = hn.Economy.Treasury;
            WarDamage.Monthly(sim);
            double good = s.Diplomacy.Modifiers.Where(x => x.From == eth && x.To == hn.Id && x.Kind == "sheltered_refugees").Sum(x => x.Value);
            return (hn.Military.RefugeesHosted, hn.Politics.ImmigrantShare - share, hn.Military.RefugeeCost, good);
        }
        var restricted = Run(1);
        var open = Run(0);
        Assert.True(restricted.Hosted > 0 && restricted.Cost > 0 && restricted.Settled > 0 && restricted.Goodwill > 0);
        Assert.True(open.Settled / open.Hosted > restricted.Settled / restricted.Hosted);
    }

    [Fact]
    public void HostingRefugeesUpsetsNationalists()
    {
        var sim = NewSim();
        var n = sim.State.Nation(Nation(sim, "SDN"));
        var cat = Meridian.Sim.Politics.PoliticsCatalog.For(sim.Content);
        var fs = new Meridian.Sim.Politics.FactionState { Faction = cat.Factions.First(f => f.Driver == "nationalist").Index };
        var ep = Meridian.Sim.Economy.EconomyParams.For(sim.Content);
        var lines = Meridian.Sim.Politics.PoliticsModel.SatisfactionTarget(cat, ep, sim.State, n, fs, 0);
        Assert.DoesNotContain(lines, l => l.Label == "Refugees sheltered");
        n.Military.RefugeesHosted = n.Economy.Population * 0.02;
        lines = Meridian.Sim.Politics.PoliticsModel.SatisfactionTarget(cat, ep, sim.State, n, fs, 0);
        Assert.Contains(lines, l => l.Label == "Refugees sheltered" && l.Value < 0);
    }

    [Fact]
    public void RefusalsSurviveSaveAndLoad()
    {
        var (sim, _, _, _) = Overrun();
        foreach (var n in sim.State.Nations) n.Politics.ImmigrationPolicy = 2;
        WarDamage.Monthly(sim);
        Assert.NotEmpty(sim.State.Military.Refused);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.State.Military.Refused.Count, resumed.State.Military.Refused.Count);
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }
}
