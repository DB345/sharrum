using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Corporations;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Xunit.Abstractions;

namespace Meridian.Sim.Tests;

public class CorporationTests
{
    private readonly ITestOutputHelper _out;
    public CorporationTests(ITestOutputHelper o) => _out = o;

    private static int Nation(Simulation sim, string realRef) => sim.Map.Countries.Single(c => c.RealRef == realRef).Id;

    private static Simulation Quiet(ulong seed = 1)
    {
        var sim = Simulation.NewGame(TestContent.Load(), seed);
        sim.State.Military.Wars.Clear();
        MilitaryModel.Touch(sim.State);
        return sim;
    }

    [Fact]
    public void TheWorldStartsWithFictionalCorporationsSpreadAcrossMarkets()
    {
        var sim = Quiet();
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        Assert.InRange(s.Corporations.Corporations.Count, 15, 20);
        Assert.Equal(s.Corporations.Corporations.Count, s.Corporations.Corporations.Select(c => c.Name).Distinct().Count());
        foreach (var c in s.Corporations.Corporations)
        {
            Assert.True(c.Presence.ContainsKey(c.Home));
            Assert.Equal(p.StartPresences, c.Presence.Count);
            Assert.All(c.Presence.Values, x => Assert.InRange(x.Influence, 0, 100));
        }
        // Foreign and domestic corporations together never hold more than the cap of a market.
        var sums = s.Corporations.Corporations.SelectMany(c => c.Presence.Select(kv => (kv.Key, c.Sector, kv.Value.Share)))
            .GroupBy(x => (x.Key, x.Sector)).Select(g => g.Sum(x => x.Share));
        Assert.All(sums, v => Assert.True(v <= p.ForeignCap + 1e-9));
        Assert.All(cat.Sectors, x => Assert.True(s.Corporations.Corporations.Count(c => c.Sector == x.Index) >= 2));
    }

    [Fact]
    public void AConcessionPaysTheTreasuryAndIsVoidedWhenTheLandChangesHands()
    {
        var sim = Quiet();
        var s = sim.State;
        var (nation, prov, good, bid) = s.Nations.Where(n => n.Exists).SelectMany(n => Corp.OpenDeposits(sim, n.Id)
                .Select(o => (n.Id, o.Province, o.Good, Bid: Corp.Bids(sim, n.Id, o.Good, o.Capacity).FirstOrDefault())))
            .First(x => x.Bid is not null && x.Province != s.Nation(x.Id).Capital);
        double treasury = s.Nation(nation).Economy.Treasury;
        var c = Corp.Get(s, bid!.Corp)!;
        double wealth = c.Wealth;
        var cmd = new AwardConcessionCommand { Nation = nation, Province = prov, Good = good, Corp = bid.Corp };
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        Assert.Equal(treasury + bid.Amount, s.Nation(nation).Economy.Treasury, 6);
        Assert.Equal(wealth - bid.Amount, c.Wealth, 6);
        Assert.Contains(s.Corporations.Concessions, k => k.Province == prov && k.Good == good && k.Corp == c.Id);
        Assert.Equal("Already awarded.", cmd.Validate(sim));
        // Another nation takes the province: the concession is void.
        int other = s.Nations.First(n => n.Exists && n.Id != nation).Id;
        MilitaryActions.Cede(sim, nation, other, new[] { prov });
        new CorporationSystem().OnMonth(sim);
        Assert.DoesNotContain(s.Corporations.Concessions, k => k.Province == prov && k.Good == good);
    }

    [Fact]
    public void CourtingRegulatingAndContractsChangeTheRelationship()
    {
        var sim = Quiet();
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        int usa = Nation(sim, "USA");
        var c = s.Corporations.Corporations.First(c => c.Home != usa && c.Presence.ContainsKey(usa));
        double rel = Corp.Relation(p, c, usa);
        Assert.Null(new CourtCorporationCommand { Nation = usa, Corp = c.Id }.Validate(sim));
        new CourtCorporationCommand { Nation = usa, Corp = c.Id }.Apply(sim);
        Assert.True(Corp.Relation(p, c, usa) > rel);
        Assert.True(c.Presence[usa].CourtedUntil > Corp.Today(s));
        Assert.Equal("Already courted.", Corp.CourtProblem(sim, usa, c.Id));
        double comp = Corp.Competitiveness(p, s, c, usa, c.Presence[usa]);
        new RegulateCorporationCommand { Nation = usa, Corp = c.Id, On = true }.Apply(sim);
        Assert.True(c.Presence[usa].Regulated);
        Assert.True(Corp.Competitiveness(p, s, c, usa, c.Presence[usa]) < comp);
        Assert.True(Corp.InfluenceTarget(p, s, c, usa, c.Presence[usa]) < Corp.InfluenceTarget(p, s, c, usa, new PresenceState { Share = c.Presence[usa].Share }));
        Assert.Equal("Already regulated.", new RegulateCorporationCommand { Nation = usa, Corp = c.Id, On = true }.Validate(sim));
        double wealth = c.Wealth;
        new ContractCorporationCommand { Nation = usa, Corp = c.Id }.Apply(sim);
        Assert.True(c.Wealth > wealth);
        Assert.True(c.Presence[usa].PatronUntil > Corp.Today(s));
        // A national champion must be based at home.
        Assert.NotNull(new ChampionCorporationCommand { Nation = usa, Corp = c.Id }.Validate(sim));
        var home = s.Corporations.Corporations.First(x => x.Home == usa);
        new ChampionCorporationCommand { Nation = usa, Corp = home.Id }.Apply(sim);
        Assert.Equal(home.Id, s.Corporations.Champions[usa]);
        new ChampionCorporationCommand { Nation = usa, Corp = 0 }.Apply(sim);
        Assert.False(s.Corporations.Champions.ContainsKey(usa));
    }

    [Fact]
    public void NationalizationPaysNowButAngersTheHomeAndBansTheCorporation()
    {
        var sim = Quiet();
        var s = sim.State;
        var c = s.Corporations.Corporations.First(c => c.Personality == "aggressive");
        int target = c.Presence.Keys.First(n => n != c.Home);
        double value = Corp.NationalizeValue(sim, target, c.Id);
        double treasury = s.Nation(target).Economy.Treasury;
        Assert.True(value > 0);
        Assert.Null(new NationalizeCorporationCommand { Nation = target, Corp = c.Id }.Validate(sim));
        new NationalizeCorporationCommand { Nation = target, Corp = c.Id }.Apply(sim);
        Assert.Equal(treasury + value, s.Nation(target).Economy.Treasury, 6);
        Assert.False(c.Presence.ContainsKey(target));
        Assert.True(Corp.Banned(s, target, c.Id));
        Assert.NotNull(Corp.CourtProblem(sim, target, c.Id));
        Assert.Contains(s.Diplomacy.Modifiers, m => m.From == c.Home && m.To == target && m.Kind == "nationalized");
        var nat = s.Corporations.Nationalizations.Single(x => x.Nation == target && x.Corp == c.Id);
        Assert.True(nat.InsurgentUntil > Corp.Today(s));
        // Investors shy away for a while.
        new CorporationSystem().OnMonth(sim);
        Assert.True(s.Nation(target).Economy.CorporateOutput < 1);
    }

    [Fact]
    public void AWeakStateIsCapturedAndBreaksFreeWhenItRecovers()
    {
        var sim = Quiet();
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        var c = s.Corporations.Corporations.First();
        int n = c.Presence.Keys.First(x => x != c.Home);
        var np = s.Nation(n).Politics;
        np.Legitimacy = 10;
        c.Presence[n].Influence = 99;
        c.Presence[n].Share = 0.6;
        c.Wealth = 1e5;
        new CorporationSystem().OnMonth(sim);
        Assert.Equal(c.Id, Corp.CapturedBy(s, n));
        Assert.True(s.Nation(n).Politics.Lobby.Values.Sum(Math.Abs) > 0);
        // A captured state awards its concessions to the captor first.
        // Recovery: legitimacy restored and stability normal frees it.
        np.Legitimacy = 90;
        s.Nation(n).Economy.Stability = 1;
        new CorporationSystem().OnMonth(sim);
        Assert.Null(Corp.CapturedBy(s, n));
    }

    [Fact]
    public void CaptureGetsHarderForEachStateAlreadyHeld()
    {
        var sim = Quiet();
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        var c = s.Corporations.Corporations.First();
        foreach (var n in s.Nations.Where(n => n.Exists && n.Id != c.Home).Take(10))
        {
            n.Politics.Legitimacy = 5;
            c.Presence[n.Id] = new PresenceState { Share = 0.6, Influence = 100 };
        }
        c.Wealth = 1e6;
        for (int m = 0; m < 3; m++) new CorporationSystem().OnMonth(sim);
        int held = s.Corporations.Captures.Count(k => k.Corp == c.Id);
        _out.WriteLine($"{c.Name} holds {held}");
        Assert.InRange(held, 1, (int)Math.Floor((100 - p.CaptureInfluence) / p.CaptureStep) + 1);
    }

    [Fact]
    public void MergersAndBankruptciesRetireCorporations()
    {
        var sim = Quiet();
        var s = sim.State;
        var w = s.Corporations;
        var a = w.Corporations.First();
        var b = w.Corporations.First(x => x.Sector == a.Sector && x != a);
        int presences = a.Presence.Keys.Union(b.Presence.Keys).Count();
        CorporationSystem.Merge(sim, a, b);
        Assert.DoesNotContain(b, w.Corporations);
        Assert.Equal(presences, a.Presence.Count);
        Assert.Contains(w.Defunct, d => d.Name == b.Name && d.Outcome.StartsWith("acquired"));
        Assert.Single(w.MergerYears);
        var c = w.Corporations.Last();
        // Debts beyond a tenth of its peak end it at once.
        c.PeakWealth = 1000;
        c.Wealth = -500;
        new CorporationSystem().OnMonth(sim);
        Assert.DoesNotContain(c, w.Corporations);
        Assert.Contains(w.Defunct, d => d.Name == c.Name && d.Outcome == "bankrupt");
        // Thin sectors are refilled by new corporations.
        var sector = c.Sector;
        foreach (var x in w.Corporations.Where(x => x.Sector == sector).ToList()) Corp.Remove(sim, x, "test");
        // One new corporation a year per thin sector.
        new CorporationSystem().OnYear(sim);
        Assert.Single(w.Corporations, x => x.Sector == sector);
        new CorporationSystem().OnYear(sim);
        Assert.True(w.Corporations.Count(x => x.Sector == sector) >= CorporationParams.For(sim.Content).MinPerSector);
        Assert.True(w.Founded > 0);
    }

    [Fact]
    public void CorporationsLobbyAndFundTheirFaction()
    {
        var sim = Quiet();
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var green = s.Corporations.Corporations.First(c => cat.Sectors[c.Sector].Id == "green");
        int n = green.Home;
        green.Presence[n].Influence = 80;
        green.Presence[n].Share = 0.5;
        new CorporationSystem().OnMonth(sim);
        Assert.True(s.Nation(n).Politics.Lobby.GetValueOrDefault("green") > 0);
    }

    [Fact]
    public void TheAiRunsTheCorporateWorld()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 2);
        sim.RunUntil(new GameDate(2012, 1, 1));
        var w = sim.State.Corporations;
        _out.WriteLine($"concessions {w.Concessions.Count}, regulated {w.Corporations.Sum(c => c.Presence.Values.Count(x => x.Regulated))}, presences {w.Corporations.Sum(c => c.Presence.Count)}, events {w.Events.Count}");
        Assert.True(w.ConcessionsAwarded > 0);
        Assert.True(w.Corporations.Sum(c => c.Presence.Count) > w.Corporations.Count * CorporationParams.For(sim.Content).StartPresences);
        Assert.Contains(w.Corporations.SelectMany(c => c.Presence.Values), x => x.Regulated);
        Assert.Contains(w.Events, e => e.Kind == "courted" || e.Kind == "champion" || e.Kind == "contract");
        Assert.All(w.Corporations, c => Assert.True(double.IsFinite(c.Wealth)));
    }

    [Fact]
    public void PresentationShowsCorporationsBidsAndTheInfluenceMap()
    {
        var sim = Quiet();
        var s = sim.State;
        int me = s.Nations.First(n => n.Exists && Corp.OpenDeposits(sim, n.Id).Any(o => Corp.Bids(sim, n.Id, o.Good, o.Capacity).Count > 0)).Id;
        sim.Enqueue(new SetPlayerNationCommand { Nation = me });
        sim.Step();
        var snap = new Presentation.SnapshotBuilder(sim).Build(true, 1);
        var w = snap.CorporationsWorld!;
        var p = snap.PlayerCorporations!;
        Assert.Equal(s.Corporations.Corporations.Count, w.Corporations.Length);
        Assert.Equal(s.Nations.Count + 1, w.TopCorp.Length);
        Assert.Contains(w.TopCorp, x => x != 0);
        Assert.NotEmpty(p.Offers);
        Assert.Contains(snap.Alerts, a => a.Key == "corp_concessions");
        var o = p.Offers[0];
        sim.Enqueue(new AwardConcessionCommand { Nation = me, Province = o.Province, Good = o.Good, Corp = o.Bids[0].Corp });
        sim.Step();
        snap = new Presentation.SnapshotBuilder(sim).Build(true, 1);
        Assert.Contains(snap.PlayerCorporations!.Concessions, k => k.Province == o.Province && k.Good == o.Good);
        Assert.Contains(snap.CorporationsWorld!.Events, e => e.Kind == "concession");
    }

    [Fact]
    public void SaveRoundTripWithCorporations()
    {
        var sim = Quiet(3);
        var s = sim.State;
        var c = s.Corporations.Corporations.First(c => c.Personality == "aggressive");
        new NationalizeCorporationCommand { Nation = c.Presence.Keys.First(n => n != c.Home), Corp = c.Id }.Apply(sim);
        sim.RunUntil(new GameDate(2001, 2, 1));
        Assert.NotEmpty(s.Corporations.Concessions);
        var loaded = SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash));
        var resumed = Simulation.FromState(loaded.State, TestContent.Load());
        Assert.Equal(sim.StateHash(), resumed.StateHash());
        sim.RunUntil(new GameDate(2002, 6, 1));
        resumed.RunUntil(new GameDate(2002, 6, 1));
        Assert.Equal(sim.StateHash(), resumed.StateHash());
    }

    [Fact]
    public void AiGovernmentsReviewTheirChampions()
    {
        var sim = Quiet();
        var s = sim.State;
        var backed = new List<int>();
        foreach (var c in s.Corporations.Corporations.OrderByDescending(c => c.Wealth))
            if (Corp.ChampionProblem(sim, c.Home, c.Id) is null && !s.Corporations.Champions.ContainsKey(c.Home))
            {
                Corp.SetChampion(sim, c.Home, c.Id);
                backed.Add(c.Home);
            }
        Assert.True(backed.Count > 5);
        // 120 checks each at 3% or more: backing that never ends would mean the AI does not review it.
        var ai = new CorporationAiSystem();
        int dropped = 0;
        for (int i = 0; i < 120 && dropped == 0; i++)
        {
            ai.OnMonth(sim);
            dropped = s.Corporations.Events.Count(e => e.Kind == "champion_dropped");
        }
        Assert.True(dropped > 0);
    }
}
