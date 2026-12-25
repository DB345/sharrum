using System.Collections.Immutable;

namespace Meridian.Sim.Industry;

public sealed record SourceRow(string Plant,string Caption);

/// <summary>One industry as the viewer sees it. Money is billions of 1999 US$ per year; shares are 0..1.</summary>
public sealed record IndustryRow(
    string Id, string Name, string Good, string Equipment, bool Strategic,
    double Capacity, double Required, double Output, double Utilization, double Fill, double Availability,
    double Inputs, double Labor, double Energy, double Infrastructure, double Damage,
    string Bottleneck, double Margin, double StateShare, double ImportShare, int Supplier, double Pipeline,
    double Workers, double Maintenance, double Subsidy, ImmutableArray<SourceRow> Sources,
    double Distress, bool Closing, bool Rescue, double RescueCost, string? RescueProblem, string Trouble);

/// <summary>A plant under construction.</summary>
public sealed record IndustryProjectRow(int Id, string Industry, double Capacity, double Cost, double Paid, int MonthsLeft, bool Public, int Corporation);

/// <summary>Quote for one project size of one industry (the same terms the host validates).</summary>
public sealed record IndustryQuoteRow(string Industry, int Size, double Capacity, double Cost, double Instalment, int Months, string? Problem);

/// <summary>The viewer's industrial economy for the client (immutable).</summary>
public sealed record IndustryDesk(
    int Nation, long Revision, string Policy, double OutputFactor, double Fill, double BaselineFill,
    double Employment, double LaborPool, double Wage, double PrivateInvestment, double PublicSpending, double Dividends, double Destroyed, double Closing, double Closed,
    ImmutableArray<IndustryRow> Industries, ImmutableArray<IndustryProjectRow> Projects, ImmutableArray<IndustryQuoteRow> Quotes,
    string AiNeed, double Productivity)
{
    public static IndustryDesk? Build(Simulation sim, int nation)
    {
        var cat = IndustryCatalog.For(sim.Content);
        if (!cat.Present || nation <= 0 || !sim.State.Industry.Nations.TryGetValue(nation, out var ni)) return null;
        var r = cat.Rules;
        var goods = Trade.GoodsCatalog.For(sim.Content);
        var e = sim.State.Nation(nation).Economy;
        double productivity = IndustryModel.Productivity(r, e);
        bool recession = sim.State.Finance.Nations.TryGetValue(nation, out var finance) && finance.Phase == Finance.Cycle.Recession;
        var rows = ImmutableArray.CreateBuilder<IndustryRow>(cat.Count);
        var quotes = ImmutableArray.CreateBuilder<IndustryQuoteRow>();
        for (int i = 0; i < cat.Count; i++)
        {
            var d = cat.Industries[i];
            var l = ni.Lines[i];
            double output = IndustryModel.Output(l);
            rows.Add(new IndustryRow(d.Id, d.Name, d.Good >= 0 ? goods.Goods[d.Good].Id : "", d.Equipment >= 0 ? EquipmentKinds.Ids[d.Equipment] : "",
                d.Strategic, l.Capacity, l.Required, output, l.Utilization, l.Fill, l.Availability, l.Inputs, l.Labor, l.Power, l.Infrastructure,
                l.Damage, l.Bottleneck, l.Margin, l.StateShare, l.ImportShare, l.Supplier, l.Pipeline, output * d.WorkersPerBn / productivity,
                IndustryModel.Maintenance(r, d, l), IndustryModel.Subsidy(r, d, l, ni.Policy),
                d.Goods.Select(g=>new SourceRow("",$"{goods.Goods[g.Good].Id.Replace('_',' ')}   →   {g.Weight:P0}"))
                    .Concat(d.Industries.Select(u=>new SourceRow(cat.Industries[u.Industry].Id,$"{cat.Industries[u.Industry].Name}   →   {u.Weight:P0}")))
                    .ToImmutableArray(),
                l.Distress, l.Closing, l.Rescue, IndustryModel.RescueCost(r, d, l), new IndustryRescueCommand { Nation = nation, Industry = d.Id, On = !l.Rescue }.Validate(sim),
                string.Join(", ", IndustryModel.Troubles(r, d, l, e, recession).Where(x => x.Value > 0.02).OrderByDescending(x => x.Value).Select(x => $"{x.Cause} {x.Value * 100:0}%"))));
            for (int size = 0; size < r.ProjectSteps.Length; size++)
                if (IndustryActions.Price(sim, nation, d.Id, size, 0) is { } q)
                    quotes.Add(new IndustryQuoteRow(q.Industry, q.Size, q.Capacity, q.Cost, q.Instalment, q.Months, q.Problem));
        }
        var projects = ni.Projects.Select(p => new IndustryProjectRow(p.Id, cat.Industries[p.Industry].Id, p.Capacity, p.Cost, p.Paid, p.MonthsLeft, p.Public, p.Corporation)).ToImmutableArray();
        var (best, score) = IndustryAiSystem.BestNeed(sim, cat, sim.State.Nation(nation), ni);
        return new IndustryDesk(nation, sim.State.Industry.Revision, ni.Policy.ToString(), e.IndustryOutput, IndustryModel.Fill(cat, ni), ni.BaselineFill,
            ni.Employment, ni.LaborPool, ni.Wage, ni.PrivateInvestment, ni.PublicSpending, ni.Dividends, ni.Destroyed, ni.Closing, ni.Closed,
            rows.MoveToImmutable(), projects, quotes.ToImmutable(), best >= 0 ? $"{cat.Industries[best].Id} ({score:0.00})" : "", productivity);
    }
}
