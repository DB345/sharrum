using System.Globalization;
using Meridian.Sim.Commands;

namespace Meridian.Sim.Trade;

internal static class TradeChecks
{
    public static string? Nation(Simulation sim, int nation)
    {
        if (nation < 1 || nation > sim.State.Nations.Count) return $"Nation {nation} does not exist.";
        return sim.State.Nation(nation).Exists ? null : $"{sim.State.Nation(nation).Name} no longer exists.";
    }
}

/// <summary>Offers a trade agreement; the other nation signs at once if it accepts (see <see cref="TradeActions.Acceptance"/>).</summary>
[CommandType("trade.propose_agreement")]
public sealed class ProposeAgreementCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }

    public string? Validate(Simulation sim)
    {
        var err = TradeChecks.Nation(sim, Nation) ?? TradeChecks.Nation(sim, Target);
        if (err is not null) return err;
        var s = sim.State;
        if (Nation == Target) return "A nation cannot sign a trade agreement with itself.";
        var other = s.Nation(Target).Name;
        if (TradeActions.HasAgreement(s.Market, Nation, Target)) return $"There is already a trade agreement with {other}.";
        var p = TradeParams.For(sim.Content);
        int max = TradeActions.MaxAgreements(p, s.Nation(Nation).Economy);
        if (TradeActions.AgreementCount(s.Market, Nation) >= max) return $"All {max} agreement slots are in use. Cancel one first.";
        var lines = TradeActions.Acceptance(sim, Nation, Target);
        double score = lines.Sum(l => l.Value);
        if (score > 0) return null;
        var why = string.Join(", ", lines.Where(l => l.Value < 0).Select(l => $"{l.Label} {l.Value.ToString("+0.00;-0.00", CultureInfo.InvariantCulture)}"));
        return $"{other} declines (score {score.ToString("0.00", CultureInfo.InvariantCulture)}: {why}).";
    }

    public void Apply(Simulation sim)
    {
        TradeActions.Sign(sim.State, Nation, Target);
        Ideas.NationalDrive.Act(sim, Nation, x => x.DecisionTrade);
    }
}

/// <summary>Ends a trade agreement.</summary>
[CommandType("trade.cancel_agreement")]
public sealed class CancelAgreementCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }

    public string? Validate(Simulation sim)
    {
        var err = TradeChecks.Nation(sim, Nation);
        if (err is not null) return err;
        if (Target < 1 || Target > sim.State.Nations.Count) return $"Nation {Target} does not exist.";
        if (Military.WarAims.Find(sim.State, "trade_access", Nation, Target) is not null) return "The peace treaty binds us to this agreement.";
        return TradeActions.HasAgreement(sim.State.Market, Nation, Target) ? null : "There is no such trade agreement.";
    }

    public void Apply(Simulation sim) => TradeActions.Cancel(sim.State, Nation, Target);
}

/// <summary>Pays to expand the nation's mines of one good (up to the deposits' potential).</summary>
[CommandType("trade.expand_extraction")]
public sealed class ExpandExtractionCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Good { get; set; } = "";

    public string? Validate(Simulation sim)
    {
        var err = TradeChecks.Nation(sim, Nation);
        if (err is not null) return err;
        var cat = GoodsCatalog.For(sim.Content);
        int g = cat.IndexOf(Good);
        if (g < 0) return $"Unknown good '{Good}'.";
        if (cat.Goods[g].Source != GoodSource.Deposits) return $"{cat.Goods[g].Name} is not mined.";
        var (units, cost) = TradeActions.ExpandQuote(sim, Nation, g);
        if (units <= 0) return $"{sim.State.Nation(Nation).Name} has no unused {cat.Goods[g].Name.ToLowerInvariant()} deposits.";
        var e = sim.State.Nation(Nation).Economy;
        if (e.Treasury < cost) return $"Costs {cost:N2} bn but the treasury holds {e.Treasury:N2} bn.";
        return null;
    }

    public void Apply(Simulation sim) => TradeActions.Expand(sim, Nation, GoodsCatalog.For(sim.Content).IndexOf(Good));
}
