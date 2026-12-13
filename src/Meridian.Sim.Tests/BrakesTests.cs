using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Xunit.Abstractions;

namespace Meridian.Sim.Tests;

public class BrakesTests
{
    private readonly ITestOutputHelper _out;
    public BrakesTests(ITestOutputHelper o) => _out = o;
    private static MilitaryParams P => MilitaryParams.For(TestContent.Load());

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(3UL)]
    public void AConquerorIsSanctionedAndFacesACoalition(ulong seed)
    {
        var sim = Simulation.NewGame(TestContent.Load(), seed);
        var s = sim.State;
        int g = Scenarios.Aggressor(sim);
        Assert.True(Brakes.Unrecognized(s, g) > 0);
        bool sanctioned = false, coalition = false;
        int days = 0;
        while (days < 3 * 365 && !(sanctioned && coalition))
        {
            sim.Step();
            days++;
            sanctioned |= Brakes.UnderSanctions(s, g);
            coalition |= Brakes.Against(s, g) is not null;
        }
        _out.WriteLine($"{s.Nation(g).Name}: sanctions {s.Military.Sanctions.Count(x => x.Target == g)} coalition {Brakes.Against(s, g)?.Members.Count} after {days} days");
        Assert.True(sanctioned);
        Assert.True(coalition);
    }

    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;

    private static Simulation Quiet(ulong seed = 1)
    {
        var sim = Simulation.NewGame(TestContent.Load(), seed);
        sim.State.Military.Wars.Clear();
        MilitaryModel.Touch(sim.State);
        return sim;
    }

    [Fact]
    public void AnnexedLandIsUnrecognizedUntilTheWorldAcceptsIt()
    {
        var sim = Quiet();
        var s = sim.State;
        int fra = Nation(sim, "FRA"), bel = Nation(sim, "BEL");
        var prov = s.Provinces.First(p => p.Owner == bel && p.Id != s.Nation(bel).Capital);
        var ep = EconomyParams.For(sim.Content);
        double before = EconomyModel.Output(ep, sim.Map.Province(prov.Id), prov, s.Nation(bel).Economy).Total;
        MilitaryActions.Cede(sim, bel, fra, new[] { prov.Id });
        var a = Assert.Single(s.Military.Annexations);
        Assert.Equal(fra, a.To);
        Assert.True(prov.Unrecognized);
        Assert.Equal(1, Brakes.Unrecognized(s, fra));
        Assert.Contains(fra, Brakes.Aggressors(s));
        prov.Unrecognized = false;
        double clean = EconomyModel.Output(ep, sim.Map.Province(prov.Id), prov, s.Nation(fra).Economy).Total;
        prov.Unrecognized = true;
        Assert.True(EconomyModel.Output(ep, sim.Map.Province(prov.Id), prov, s.Nation(fra).Economy).Total < clean);
        Assert.True(ep.UnrecognizedOutput < 1);
        // recognition rises each month and completes
        Brakes.Monthly(sim);
        Assert.True(a.Recognition > 0);
        double r1 = a.Recognition;
        Brakes.Monthly(sim);
        Assert.True(a.Recognition > r1);
        a.Recognition = 0.999;
        Brakes.Monthly(sim);
        Assert.Empty(s.Military.Annexations);
        Assert.False(prov.Unrecognized);
        Assert.Equal(1, s.Military.ProvincesRecognized);
        // land returned to its core owner needs no recognition
        MilitaryActions.Cede(sim, fra, bel, new[] { prov.Id });
        Assert.Empty(s.Military.Annexations);
    }

    [Fact]
    public void SanctionsCutTradeAndOutputAndTheReserveHolderWeighsMost()
    {
        var sim = Quiet();
        var s = sim.State;
        int usa = Nation(sim, "USA"), jpn = Nation(sim, "JPN"), cub = Nation(sim, "CUB");
        Assert.Equal(usa, Brakes.ReserveHolder(s));
        double world = Brakes.WorldGdp(s);
        double wu = Brakes.Weight(sim, usa, "banking", world, usa), wj = Brakes.Weight(sim, jpn, "banking", world, usa);
        Assert.True(wu > 2 * wj * s.Nation(usa).Economy.Gdp / s.Nation(jpn).Economy.Gdp * 0.99);
        Assert.Null(Brakes.ImposeProblem(sim, usa, cub, "embargo"));
        s.Nation(cub).Economy.Treasury = 10;
        Brakes.Impose(sim, usa, cub, "embargo");
        Brakes.Impose(sim, usa, cub, "freeze");
        Assert.True(s.Nation(cub).Economy.Treasury < 10);
        Assert.Equal("Already in force.", Brakes.ImposeProblem(sim, usa, cub, "embargo"));
        Assert.Contains(usa < cub ? (usa, cub) : (cub, usa), DiplomacyModel.EmbargoPairs(s));
        DiplomacySystem.ApplyEffects(sim);
        double hit = s.Nation(cub).Economy.DiplomacyOutput;
        Assert.True(hit < 1 && hit >= 1 - P.BrakesSanctionMax - 1e-9);
        Assert.True(s.Nation(usa).Economy.DiplomacyOutput <= 1);
        Assert.True(Brakes.Penalty(sim, cub) > 0);
        Assert.NotNull(DiplomacyModel.Modifier(s, cub, usa, "sanctioned_us"));
        Brakes.Lift(sim, usa, cub, "embargo");
        Brakes.Lift(sim, usa, cub, "freeze");
        Assert.False(Brakes.UnderSanctions(s, cub));
        Assert.DoesNotContain(usa < cub ? (usa, cub) : (cub, usa), DiplomacyModel.EmbargoPairs(s));
        DiplomacySystem.ApplyEffects(sim);
        Assert.True(s.Nation(cub).Economy.DiplomacyOutput > hit);
    }

    [Fact]
    public void CoalitionMembersJoinAnyWarTheAggressorStarts()
    {
        var sim = Quiet();
        var s = sim.State;
        int g = Scenarios.Aggressor(sim);
        for (int m = 0; m < 3 && Brakes.Against(s, g) is null; m++) Brakes.Monthly(sim);
        var c = Brakes.Against(s, g);
        Assert.NotNull(c);
        Assert.True(c!.Members.Count >= P.BrakesCoalitionMin);
        Assert.True(Brakes.WarRisk(sim, g, true) <= P.AiBrakesWarCoalitionFactor + 1e-9);
        // the aggressor attacks someone outside the coalition: members come to the defence
        var land = DiplomacyActions.LandSet(sim);
        var victim = s.Nations.First(n => n.Exists && n.Id != g && !c.Members.Contains(n.Id) && MilitaryModel.WarProblem(sim, g, n.Id, "none") is null).Id;
        var w = MilitaryActions.DeclareWar(sim, g, victim, "none");
        Assert.Contains(w.Defenders, x => c.Members.Contains(x));
        Assert.True(w.Attackers.Count + w.Defenders.Count <= P.WarMergeMax);
    }

    [Fact]
    public void InsurgentsRiseUnderALowLegitimacyHolderAndDrainManpower()
    {
        var sim = Quiet();
        var s = sim.State;
        int fra = Nation(sim, "FRA"), bel = Nation(sim, "BEL");
        var prov = s.Provinces.First(p => p.Owner == bel && p.Id != s.Nation(bel).Capital);
        MilitaryActions.Cede(sim, bel, fra, new[] { prov.Id });
        foreach (var a in s.Military.Armies.Where(a => a.Location == prov.Id && a.Owner == fra).ToList()) a.Location = s.Nation(fra).Capital;
        var m = s.Nation(fra).Military;
        for (int i = 0; i < 24 && !prov.Insurgent; i++)
        {
            s.Nation(fra).Politics.Legitimacy = 20;
            Brakes.Monthly(sim);
        }
        Assert.True(prov.Insurgent);
        double man = m.Manpower;
        Brakes.Monthly(sim);
        Assert.True(m.Manpower < man);
        Assert.True(s.Military.InsurgencyMonths > 0);
        Assert.Contains(s.Military.Events, e => e.Kind == "insurgency");
        // a legitimate government lets it die down
        for (int i = 0; i < 40; i++) { s.Nation(fra).Politics.Legitimacy = 90; Brakes.Monthly(sim); }
        Assert.False(prov.Insurgent);
    }

    [Fact]
    public void PlayerCommandsAndPresentation()
    {
        var sim = Quiet();
        var s = sim.State;
        int usa = Nation(sim, "USA"), cub = Nation(sim, "CUB");
        sim.Enqueue(new SetPlayerNationCommand { Nation = usa });
        sim.Step();
        Assert.Equal("No such sanction.", new ImposeSanctionCommand { Nation = usa, Target = cub, Kind = "tariff" }.Validate(sim));
        sim.Enqueue(new ImposeSanctionCommand { Nation = usa, Target = cub, Kind = "banking" });
        sim.Step();
        Assert.True(Brakes.Has(s, usa, cub, "banking"));
        var snap = new Presentation.SnapshotBuilder(sim).Build(true, 1);
        var b = snap.MilitaryWorld!.Brakes!;
        Assert.Equal(usa, b.ReserveHolder);
        Assert.Contains(b.Sanctions, x => x.By == usa && x.Target == cub && x.Kind == "banking" && x.Weight > 0);
        Assert.Equal(3, b.PlayerKinds.Length);
        Assert.True(b.Penalty[cub] > 0);
        sim.Enqueue(new LiftSanctionCommand { Nation = usa, Target = cub, Kind = "banking" });
        sim.Step();
        Assert.False(Brakes.UnderSanctions(s, cub));
        // a coalition the player can join and leave
        int g = Scenarios.Aggressor(sim);
        for (int m = 0; m < 3 && Brakes.Against(s, g) is null; m++) Brakes.Monthly(sim);
        var c = Brakes.Against(s, g)!;
        Assert.Equal("They are our ally.", Brakes.JoinProblem(sim, s.Nations.First(n => n.Exists && DiplomacyModel.Allied(s, n.Id, g)).Id, c));
        int me = s.Nations.First(n => n.Exists && n.Id != g && !c.Members.Contains(n.Id) && Brakes.JoinProblem(sim, n.Id, c) is null).Id;
        sim.Enqueue(new SetPlayerNationCommand { Nation = me });
        sim.Step();
        Assert.Null(new JoinCoalitionCommand { Nation = me, Coalition = c.Id }.Validate(sim));
        sim.Enqueue(new JoinCoalitionCommand { Nation = me, Coalition = c.Id });
        sim.Step();
        Assert.Contains(me, c.Members);
        snap = new Presentation.SnapshotBuilder(sim).Build(true, 1);
        Assert.Contains(snap.MilitaryWorld!.Brakes!.Coalitions, x => x.Id == c.Id && x.PlayerMember);
        sim.Enqueue(new LeaveCoalitionCommand { Nation = me, Coalition = c.Id });
        sim.Step();
        Assert.DoesNotContain(me, c.Members);
    }

    [Fact]
    public void TheAiSanctionsAndLiftsInANormalGame()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        sim.RunUntil(new GameDate(2015, 1, 1));
        var s = sim.State;
        Assert.True(s.Military.SanctionsImposed > 0);
        Assert.Contains(s.Military.Events, e => e.Kind == "sanction" || e.Kind == "sanction_lifted" || e.Kind == "recognized" || e.Kind == "insurgency");
    }

    [Fact]
    public void SaveRoundTripWithBrakes()
    {
        var sim = Quiet(4);
        var s = sim.State;
        int g = Scenarios.Aggressor(sim);
        int usa = Nation(sim, "USA");
        if (g != usa) Brakes.Impose(sim, usa, g, "embargo");
        sim.RunUntil(new GameDate(1999, 4, 2));
        Assert.NotEmpty(s.Military.Annexations);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        sim.RunUntil(new GameDate(1999, 10, 1));
        resumed.RunUntil(new GameDate(1999, 10, 1));
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }
}
