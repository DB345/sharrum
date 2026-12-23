using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using Meridian.Sim.Core;
using Meridian.Sim.Economy;
using Meridian.Sim.Finance;
using Meridian.Sim.Persistence;

namespace Meridian.Sim.Tests;

public class FinanceTests
{
    [Fact]
    public void NonFiniteLoanAmountsAreRejectedBeforeAcceptance()
    {
        var sim = Game(Usa);
        foreach (double amount in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            Assert.NotNull(FinanceModel.LoanBlock(sim, Usa, Germany, amount, 5));
    }

    [Fact]
    public void UnchangedMixKeepsItsYieldWhenImportCompositionChanges()
    {
        var sim = Game(Germany);
        var f = F(sim, Germany);
        f.BaseShare[FinanceCatalog.Customs] *= 10;
        sim.RunUntil(new GameDate(1999, 3, 1));
        Assert.Equal(1.0, sim.State.Nation(Germany).Economy.TaxYield, 8);
    }

    [Fact]
    public void DebtMaturingInExactlyTwelveMonthsAppearsInYearOne()
    {
        var sim = Game(Usa);
        int now = Meridian.Sim.Cabinet.CabinetSystem.Month(sim.State);
        var ladder = F(sim, Usa).Ladder;
        Assert.NotEmpty(ladder);
        foreach (var bond in ladder) bond.Due = now + 12;
        var desk = FinanceDesk.Build(sim, Usa)!;
        var bucket = Assert.Single(desk.Maturities);
        Assert.Equal(1, bucket.Year);
        Assert.Equal(desk.Due12, bucket.Market + bucket.Official + bucket.Facility, 7);
    }

    private const int Usa = 183, Germany = 45, Japan = 87, Brazil = 24, Turkey = 176, Pakistan = 134, Mexico = 112, Indonesia = 77;

    private static Simulation Game(int player = 0, ulong seed = 7) => IndustryTests.Game(player, seed);

    private static NationFinance F(Simulation sim, int id) => sim.State.Finance.Nations[id];

    [Fact]
    public void TheStartIsUnchangedAndTheLadderMatchesTheDebt()
    {
        var sim = Game();
        foreach (var n in sim.State.Nations.Where(n => n.Exists))
        {
            var f = F(sim, n.Id);
            Assert.Equal(1.0, n.Economy.TaxYield);
            Assert.Equal(1.0, f.Mix.Sum(), 6);
            Assert.True(Math.Abs(n.Economy.Debt - f.Ladder.Sum(t => t.Principal)) < 1e-6 * Math.Max(1, n.Economy.Debt));
        }
        sim.RunUntil(new GameDate(1999, 2, 1));
        foreach (var id in new[] { Usa, Germany, Brazil, Pakistan })
        {
            var e = sim.State.Nation(id).Economy;
            Assert.InRange(e.TaxYield, 0.97, 1.03);
            Assert.InRange(e.MonetaryDrag, -0.005, 0.005);
            Assert.InRange(F(sim, id).Currency, 0.98, 1.02);
        }
    }

    [Fact]
    public void EveryTreasuryAndDebtMovementIsExplained()
    {
        var sim = Game();
        var date = new GameDate(1999, 2, 1);
        for (int month = 0; month < 30; month++)
        {
            date = date.AddDays(GameDate.DaysInMonth(date.Year, date.Month));
            sim.RunUntil(date);
            foreach (var n in sim.State.Nations.Where(n => n.Exists))
            {
                var l = n.Economy.Ledger;
                Assert.True(l.Unexplained == 0, $"{n.Name} {date}: treasury off by {l.Unexplained} ({string.Join(", ", l.LastPostings.Select(kv => kv.Key + "=" + kv.Value))})");
                Assert.True(l.UnexplainedDebt == 0, $"{n.Name} {date}: debt off by {l.UnexplainedDebt}");
                Assert.True(Math.Abs(l.OpeningDebt - F(sim, n.Id).Ladder.Sum(t => t.Principal)) < 1e-6 * Math.Max(1, l.OpeningDebt), $"{n.Name}: ladder");
            }
        }
    }

    [Fact]
    public void TightMoneyCoolsInflationAndStrengthensTheCurrency()
    {
        var a = Game(Brazil);
        var b = Game(Brazil);
        new SetRateCommand { Nation = Brazil, Mode = "manual", Rate = 0.0 }.Apply(a);
        new SetRateCommand { Nation = Brazil, Mode = "manual", Rate = 0.25 }.Apply(b);
        a.RunUntil(new GameDate(2000, 1, 1));
        b.RunUntil(new GameDate(2000, 1, 1));
        Assert.True(F(b, Brazil).Inflation < F(a, Brazil).Inflation);
        Assert.True(F(b, Brazil).Currency > F(a, Brazil).Currency);
        Assert.True(b.State.Nation(Brazil).Economy.MonetaryDrag > a.State.Nation(Brazil).Economy.MonetaryDrag);
        Assert.True(b.State.Nation(Brazil).Economy.Gdp < a.State.Nation(Brazil).Economy.Gdp);
        Assert.NotNull(new SetRateCommand { Nation = Brazil, Mode = "manual", Rate = 5 }.Validate(a));
    }

    [Fact]
    public void PrintingMoneyIsRecordedAndFuelsInflation()
    {
        var a = Game(Turkey);
        var b = Game(Turkey);
        Assert.NotNull(new PrintCommand { Nation = Turkey, Share = 0.5 }.Validate(b));
        new PrintCommand { Nation = Turkey, Share = 0.04 }.Apply(b);
        a.RunUntil(new GameDate(2000, 1, 1));
        b.RunUntil(new GameDate(2000, 1, 1));
        Assert.True(F(b, Turkey).Inflation > F(a, Turkey).Inflation + 0.05);
        Assert.True(F(b, Turkey).Currency < F(a, Turkey).Currency);
        Assert.True(F(b, Turkey).Printed > 0);
        Assert.True(b.State.Nation(Turkey).Economy.Ledger.LastPostings.ContainsKey("Central bank financing"));
        Assert.Equal(0, b.State.Nation(Turkey).Economy.Ledger.Unexplained);
    }

    [Fact]
    public void TheTaxMixChangesYieldInvestmentAndIsValidated()
    {
        var sim = Game(Germany);
        var f = F(sim, Germany);
        var m = f.Mix;
        Assert.NotNull(new TaxMixCommand { Nation = Germany, Income = 0.5, Corporate = 0.5, Consumption = 0, Customs = 0 }.Validate(sim));
        Assert.NotNull(new TaxMixCommand { Nation = Germany, Income = m[0], Corporate = m[1], Consumption = m[2], Customs = m[3] + 0.1 }.Validate(sim));
        var cmd = new TaxMixCommand { Nation = Germany, Income = m[0] - 0.2, Corporate = m[1] + 0.2, Consumption = m[2], Customs = m[3] };
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        Assert.NotNull(new TaxMixCommand { Nation = Germany, Income = m[0], Corporate = m[1], Consumption = m[2], Customs = m[3] }.Validate(sim));
        sim.RunUntil(new GameDate(1999, 3, 1));
        var e = sim.State.Nation(Germany).Economy;
        Assert.True(e.InvestmentClimate < 0.95);
        Assert.Contains(F(sim, Germany).Collected, x => x > 0);
        Assert.NotEqual(1.0, e.TaxYield);
    }

    [Fact]
    public void RestructuringCutsDebtOnlyWhenCreditorsAgree()
    {
        var sim = Game(Japan);
        var calm = sim.State.Nations.First(n => n.Exists && n.Economy.DebtRatio < 0.5 && n.Economy.Gdp > 50);
        Assert.NotNull(new RestructureCommand { Nation = calm.Id }.Validate(sim));
        var j = sim.State.Nation(Japan).Economy;
        sim.RunUntil(new GameDate(1999, 2, 1));
        if (j.DebtRatio < 0.9) { Ledger.Debt(j, "Test", j.Gdp - j.Debt); }
        sim.RunUntil(new GameDate(1999, 3, 1));
        Assert.Null(new RestructureCommand { Nation = Japan }.Validate(sim));
        double before = j.Debt;
        new RestructureCommand { Nation = Japan }.Apply(sim);
        Assert.True(j.Debt < before * 0.85);
        Assert.Equal(j.Debt, F(sim, Japan).Ladder.Sum(t => t.Principal), 6);
        Assert.True(j.DefaultNotchMonthsLeft > 0);
        Assert.NotNull(new RestructureCommand { Nation = Japan }.Validate(sim));
        sim.RunUntil(new GameDate(1999, 5, 1));
        Assert.Equal(0, j.Ledger.UnexplainedDebt);
    }

    [Fact]
    public void BilateralLoansPayTheLenderAndImproveOpinion()
    {
        var sim = Game(Usa);
        var lender = sim.State.Nation(Usa).Economy;
        Ledger.Post(lender, "Test", 200);
        var borrower = sim.State.Nation(Mexico).Economy;
        Ledger.Post(borrower, "Test", -borrower.Treasury);
        var cmd = new LendCommand { Nation = Usa, Borrower = Mexico, Amount = 20, Years = 1 };
        var lines = FinanceModel.LoanAcceptance(sim, Usa, Mexico, 20, FinanceModel.LoanRate(sim, Usa));
        Assert.NotEmpty(lines);
        Assert.Null(cmd.Validate(sim));
        double debt = borrower.Debt;
        cmd.Apply(sim);
        Assert.Equal(debt + 20, borrower.Debt, 6);
        Assert.Equal(20, FinanceActions.Claims(sim.State, Usa), 6);
        Assert.NotNull(Meridian.Sim.Diplomacy.DiplomacyModel.Modifier(sim.State, Mexico, Usa, "lent_to_us"));
        sim.RunUntil(new GameDate(1999, 3, 1));
        Assert.True(sim.State.Finance.Nations[Usa].LoanIncome > 0);
        sim.RunUntil(new GameDate(2000, 3, 1));
        Assert.True(FinanceActions.Claims(sim.State, Usa) < 1e-6);
        Assert.Equal(0, lender.Ledger.Unexplained);
        Assert.Equal(0, borrower.Ledger.Unexplained);
        Assert.NotNull(new LendCommand { Nation = Usa, Borrower = Mexico, Amount = 1e6, Years = 1 }.Validate(sim));
    }

    [Fact]
    public void TheFacilityLendsToNationsInDistressUnderConditions()
    {
        var sim = Game(Indonesia);
        sim.RunUntil(new GameDate(2001, 1, 1));
        Assert.True(sim.State.Finance.Fund.Capital > 0);
        var e = sim.State.Nation(Indonesia).Economy;
        Assert.NotNull(new FundCommand { Nation = Usa }.Validate(sim));
        e.DefaultMonthsLeft = 12;
        Assert.Null(new FundCommand { Nation = Indonesia }.Validate(sim));
        new FundCommand { Nation = Indonesia }.Apply(sim);
        sim.RunUntil(new GameDate(2001, 4, 1));
        var f = F(sim, Indonesia);
        Assert.Contains(f.Ladder, t => t.Holder == -1);
        Assert.True(sim.State.Finance.Fund.Lent > 0);
        e.Military += 0.05;
        sim.RunUntil(new GameDate(2001, 6, 1));
        Assert.True(f.Programme == null || f.Programme.Suspended);
    }

    [Fact]
    public void ARolloverCrisisForcesDefault()
    {
        var sim = Game(Pakistan);
        sim.RunUntil(new GameDate(1999, 2, 1));
        var e = sim.State.Nation(Pakistan).Economy;
        var f = F(sim, Pakistan);
        // Markets closed (a recent default mark on high debt), no cash, every bond due now.
        Ledger.Debt(e, "Test", e.Gdp * 1.05 - e.Debt);
        e.DefaultNotchMonthsLeft = 120;
        sim.RunUntil(new GameDate(1999, 3, 1));
        Assert.True(e.Rating >= FinanceCatalog.For(sim.Content).Rules.RolloverClosedRating, $"rating {e.Rating}");
        Ledger.Post(e, "Test", -e.Treasury);
        foreach (var t in f.Ladder) t.Due = 0;
        int defaults = e.Defaults;
        sim.RunUntil(new GameDate(1999, 5, 1));
        Assert.True(e.Defaults > defaults, $"rating {e.Rating} ratio {e.DebtRatio} treasury {e.Treasury} ladder {string.Join(",", f.Ladder.Select(t => t.Due + ":" + t.Principal.ToString("N1")))}");
        Assert.Equal(e.Debt, f.Ladder.Sum(t => t.Principal), 3);
        // The settlement: old bonds become new ones that fall due evenly after the exclusion, so leaving default is not the next crisis.
        int now = Meridian.Sim.Cabinet.CabinetSystem.Month(sim.State), left = e.DefaultMonthsLeft;
        var bonds = f.Ladder.Where(t => t.Holder == 0).ToList();
        Assert.All(bonds, t => Assert.True(t.Due > now + left, $"due {t.Due}, now {now}, {left} months left"));
        double firstYear = bonds.Where(t => t.Due <= now + left + 12).Sum(t => t.Principal);
        Assert.True(firstYear < 0.2 * bonds.Sum(t => t.Principal));
    }

    [Fact]
    public void AiFinanceMinistersAct()
    {
        var sim = Game(0, 3);
        sim.RunUntil(new GameDate(2003, 1, 1));
        var actions = sim.Ai.Snapshot().Values.Where(d => d.Area == "finance").Select(d => d.Action).ToHashSet();
        Assert.NotEmpty(actions);
        Assert.All(sim.State.Finance.Nations.Values, f => Assert.InRange(f.Inflation, -0.04, 2.5));
    }

    [Fact]
    public void FinanceRoundTripsAndOlderSavesRebuildIt()
    {
        var sim = Game(Usa);
        new SetRateCommand { Nation = Usa, Mode = "manual", Rate = 0.07 }.Apply(sim);
        sim.RunUntil(new GameDate(1999, 3, 1));
        var loaded = IndustryTests.Restore(sim);
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        sim.RunUntil(new GameDate(1999, 6, 1));
        loaded.RunUntil(new GameDate(1999, 6, 1));
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        Assert.NotNull(FinanceDesk.Build(sim, Usa));

        var node = JsonSerializer.SerializeToNode(sim.State, SimJson.Options)!.AsObject();
        node.Remove("finance");
        foreach (var n in node["nations"]!.AsArray())
        {
            var e = n!["economy"]!.AsObject();
            foreach (var k in new[] { "ledger", "flow", "taxYield", "monetaryDrag", "financeStability", "investmentClimate", "currencyAdjustment" }) e.Remove(k);
        }
        var envelope = new JsonObject { ["format"] = SaveGame.Format, ["version"] = 11, ["contentHash"] = sim.Content.ContentHash, ["state"] = node };
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        using (var w = new Utf8JsonWriter(gz)) envelope.WriteTo(w);
        var old = SaveGame.Deserialize(ms.ToArray());
        Assert.Equal(11, old.OriginalVersion);
        var resumed = Simulation.FromState(old.State, sim.Content);
        Assert.Equal(sim.State.Finance.Nations.Count, resumed.State.Finance.Nations.Count);
        resumed.RunUntil(new GameDate(1999, 9, 1));
        Assert.All(resumed.State.Nations.Where(n => n.Exists), n => Assert.Equal(0, n.Economy.Ledger.Unexplained));
    }

    private static double Interest(IEnumerable<Tranche> ladder) => ladder.Sum(t => t.Principal * t.Rate);

    /// <summary>Splits every market bond into <paramref name="parts"/> at different rates, as an unmerged ladder would hold them.</summary>
    private static void Fragment(Simulation sim, int parts)
    {
        foreach (var f in sim.State.Finance.Nations.Values)
            f.Ladder = f.Ladder.SelectMany(t => t.Holder != 0 ? [t] : Enumerable.Range(0, parts).Select(i => new Tranche
            {
                Id = sim.State.Finance.NextTranche++, Principal = t.Principal / parts, Rate = t.Rate + 0.001 * i, Due = t.Due,
            })).ToList();
    }

    [Fact]
    public void MergingBondsKeepsDebtAndInterestAndLeavesOfficialLoansAlone()
    {
        List<Tranche> ladder =
        [
            new() { Id = 1, Holder = 0, Principal = 10, Rate = 0.04, Due = 24 },
            new() { Id = 2, Holder = 0, Principal = 30, Rate = 0.08, Due = 24 },
            new() { Id = 3, Holder = -1, Principal = 5, Rate = 0.02, Due = 24 },
            new() { Id = 4, Holder = -1, Principal = 5, Rate = 0.02, Due = 24 },
            new() { Id = 5, Holder = Germany, Principal = 7, Rate = 0.03, Due = 24 },
            new() { Id = 6, Holder = Germany, Principal = 7, Rate = 0.03, Due = 24 },
            new() { Id = 7, Holder = 0, Principal = 20, Rate = 0.05, Due = 25 },
        ];
        double debt = ladder.Sum(t => t.Principal), interest = Interest(ladder);
        FinanceSystem.MergeBonds(ladder);
        Assert.Equal([1, 3, 4, 5, 6, 7], ladder.Select(t => t.Id));
        Assert.Equal(40, ladder[0].Principal, 10);
        Assert.Equal(0.07, ladder[0].Rate, 10);
        Assert.Equal(debt, ladder.Sum(t => t.Principal), 10);
        Assert.Equal(interest, Interest(ladder), 10);
    }

    [Fact]
    public void AnOldSaveShrinksOnLoadWithTheSameDebtAndInterest()
    {
        var sim = Game(Usa);
        sim.RunUntil(new GameDate(1999, 6, 1));
        Fragment(sim, 5);
        var node = JsonSerializer.SerializeToNode(sim.State, SimJson.Options)!.AsObject();
        var envelope = new JsonObject
        {
            ["format"] = SaveGame.Format, ["version"] = 13, ["contentHash"] = sim.Content.ContentHash, ["stateHash"] = sim.StateHash(), ["state"] = node,
        };
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        using (var w = new Utf8JsonWriter(gz)) envelope.WriteTo(w);
        var old = SaveGame.Deserialize(ms.ToArray());
        Assert.Equal(13, old.OriginalVersion);
        foreach (var (id, before) in sim.State.Finance.Nations)
        {
            var after = old.State.Finance.Nations[id];
            Assert.True(before.Ladder.Count == 0 || after.Ladder.Count < before.Ladder.Count);
            Assert.Equal(before.Ladder.Sum(t => t.Principal), after.Ladder.Sum(t => t.Principal), 6);
            Assert.Equal(Interest(before.Ladder), Interest(after.Ladder), 6);
        }
        var resumed = Simulation.FromState(old.State, sim.Content);
        resumed.RunUntil(new GameDate(1999, 9, 1));
        Assert.All(resumed.State.Nations.Where(n => n.Exists), n => Assert.Equal(0, n.Economy.Ledger.UnexplainedDebt));
    }
}
