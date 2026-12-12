using System.Collections.Immutable;
using System.Globalization;
using Meridian.Sim.Core;
using Meridian.Sim.Politics;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Diplomacy;

/// <summary>Diplomacy for the UI: the influence top bar item, alerts, the diplomacy outliner, and the world and player snapshots.</summary>
public sealed class DiplomacyPresentation : IPresentationSource
{
    private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
    private static GameDate Date(int day) => GameDate.FromDayNumber(Math.Max(1, day));
    private static bool Ready(Simulation sim, int nation) => nation > 0 && nation <= sim.State.Nations.Count && sim.State.Nation(nation).Exists;

    public IEnumerable<TopBarItem> TopBar(PresentationContext ctx)
    {
        var sim = ctx.Sim;
        if (!Ready(sim, ctx.Nation)) yield break;
        var n = sim.State.Nation(ctx.Nation);
        var (income, upkeep) = DiplomacyModel.InfluenceLines(sim, n);
        var lines = income.Concat(upkeep).ToImmutableArray();
        yield return new TopBarItem("influence", "Influence", n.Diplomacy.Influence,
            new Breakdown("Influence per month", lines.Sum(l => l.Value), "+0.0;-0.0;0", lines), "N0",
            Hint: $"Spent on treaties, blocs and Council resolutions. {n.Rivals.Count} rivals. Open diplomacy (H).");
    }

    public IEnumerable<Alert> Alerts(PresentationContext ctx)
    {
        var sim = ctx.Sim;
        if (!Ready(sim, ctx.Nation)) yield break;
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var cat = DiplomacyCatalog.For(sim.Content);
        int me = ctx.Nation;
        int today = s.Clock.Date.DayNumber;
        foreach (var o in s.Diplomacy.Offers.Where(o => o.To == me))
            yield return new Alert($"offer_{o.Id}", AlertSeverity.Opportunity, "Diplomatic offer", OfferText(sim, o) + " Answer in diplomacy (H).", TargetNation: o.From);
        foreach (var r in s.Diplomacy.Council.Pending.Where(r => r.Target == me))
            yield return new Alert($"resolution_{r.Id}", AlertSeverity.Warning, "Council resolution against us",
                $"{s.Nation(r.Proposer).Name} has tabled {cat.Resolutions[cat.Resolution(r.Kind)].Name.ToLowerInvariant()} on us. The Council votes on {Date(s.Diplomacy.Council.NextSessionDay)} (H, Council tab).");
        if (s.Diplomacy.Council.Pending.Any(r => r.Target != me) && s.Diplomacy.Council.NextSessionDay - today <= 31)
            yield return new Alert("council_session", AlertSeverity.Info, "Council session",
                $"The {cat.CouncilName} votes on {s.Diplomacy.Council.Pending.Count} resolutions on {Date(s.Diplomacy.Council.NextSessionDay)}. Cast our votes (H, Council tab).");
        if (DiplomacyModel.Sanctioned(s, me))
            yield return new Alert("sanctioned", AlertSeverity.Danger, "Under sanctions",
                $"Council sanctions cut our trade with their supporters and cost {F((1 - p.SanctionOutput) * 100, "0")}% of output. Win friends and ask for them to be lifted.");
        if (!s.Nation(me).Diplomacy.Recognized)
            yield return new Alert("unrecognized", AlertSeverity.Warning, "Not recognized",
                $"Only {s.Nation(me).Diplomacy.RecognizedBy.Count} nations recognize us. Unrecognized, we lose {F((1 - p.UnrecognizedOutput) * 100, "0")}% of output and cannot join blocs. Improve relations or ask the Council.");
        foreach (var b in DiplomacyModel.BlocsOf(s, me))
            if (b.Violations.TryGetValue(me, out var months))
                yield return new Alert($"bloc_rules_{b.Id}", AlertSeverity.Danger, "Bloc rules broken",
                    $"The {b.Name} admits only democracies: we will be expelled in {p.BlocExpelMonths - months} months.");
        foreach (var e in s.Diplomacy.Events.Where(e => today - e.Day <= 60 && (e.A == me || e.B == me) && e.Kind is "bloc_expel" or "council_passed" or "cancel" or "rival" or "insult"))
            if (e.Kind != "rival" || e.B == me)
                yield return new Alert($"dip_{e.Kind}_{e.Day}_{e.A}_{e.B}", AlertSeverity.Info, "Diplomacy", e.Text);
    }

    public IEnumerable<OutlinerSection> Outliner(PresentationContext ctx)
    {
        var sim = ctx.Sim;
        if (!Ready(sim, ctx.Nation)) yield break;
        var s = sim.State;
        int me = ctx.Nation;
        var items = new List<OutlinerEntry>();
        foreach (var e in s.Diplomacy.Envoys.Where(e => e.From == me))
            items.Add(new OutlinerEntry($"Envoy: {s.Nation(e.To).Name}", $"opinion {F(DiplomacyModel.Opinion(sim, e.To, me), "+0;-0;0")}"));
        foreach (var o in s.Diplomacy.Offers.Where(o => o.To == me)) items.Add(new OutlinerEntry($"Offer: {s.Nation(o.From).Name}", DiplomacyActions.Label(o.Kind)));
        foreach (var r in s.Diplomacy.Council.Pending.Where(r => r.Proposer == me || r.Target == me))
            items.Add(new OutlinerEntry($"Council: {r.Kind.Replace('_', ' ')}", s.Nation(r.Target).Name));
        yield return new OutlinerSection("diplomacy", "Diplomacy", items.ToImmutableArray());
    }

    private static string OfferText(Simulation sim, DiplomaticOffer o)
    {
        var s = sim.State;
        string from = s.Nation(o.From).Name;
        return o.Kind switch
        {
            "bloc_invite" => $"{from} invites us to join the {DiplomacyActions.Bloc(s, o.Bloc)?.Name ?? "bloc"}.",
            "guarantee" => $"{from} offers to guarantee our independence.",
            "access" => $"{from} asks for military access.",
            _ => $"{from} proposes a {DiplomacyActions.Label(o.Kind)}.",
        };
    }

    private static int Relation(Simulation sim, int player, int other)
    {
        var s = sim.State;
        if (player == 0) return 0;
        if (other == player) return 7;
        if (DiplomacyModel.Allied(s, player, other)) return 1;
        if (s.Nation(player).Rivals.Contains(other)) return 2;
        if (s.Nation(other).Rivals.Contains(player)) return 3;
        if (DiplomacyModel.HasTreaty(s, "guarantee", player, other) || DiplomacyModel.HasTreaty(s, "guarantee", other, player)) return 4;
        if (DiplomacyModel.SharedBlocs(s, player, other).Any()) return 5;
        if (DiplomacyModel.HasTreaty(s, "non_aggression", player, other)) return 6;
        return 0;
    }

    private static string Area(BlocState b)
        => b.Continents.Count == 0 && b.Subregions.Count == 0 ? "Anywhere" : string.Join(", ", b.Continents.Concat(b.Subregions).Distinct());

    public static DiplomacyWorldSnapshot World(Simulation sim, int player)
    {
        var s = sim.State;
        var cat = DiplomacyCatalog.For(sim.Content);
        int n = s.Nations.Count;
        var alliance = new int[n + 1];
        var economic = new int[n + 1];
        var regional = new int[n + 1];
        var relation = new int[n + 1];
        var ofPlayer = new double[n + 1];
        var playerOp = new double[n + 1];
        var unrecognized = new bool[n + 1];
        var sanctioned = new bool[n + 1];
        bool hasPlayer = player > 0 && player <= n && s.Nation(player).Exists;
        foreach (var x in s.Nations)
        {
            if (!x.Exists) continue;
            foreach (var b in DiplomacyModel.BlocsOf(s, x.Id))
            {
                var arr = b.Kind == "alliance" ? alliance : b.Kind == "economic" ? economic : regional;
                if (arr[x.Id] == 0) arr[x.Id] = b.Id;
            }
            unrecognized[x.Id] = !x.Diplomacy.Recognized;
            sanctioned[x.Id] = DiplomacyModel.Sanctioned(s, x.Id);
            if (!hasPlayer) continue;
            relation[x.Id] = Relation(sim, player, x.Id);
            if (x.Id != player)
            {
                ofPlayer[x.Id] = DiplomacyModel.Opinion(sim, x.Id, player);
                playerOp[x.Id] = DiplomacyModel.Opinion(sim, player, x.Id);
            }
        }
        var blocs = s.Diplomacy.Blocs.Where(b => b.Exists).Select(b =>
        {
            string? problem = hasPlayer ? (b.Members.Contains(player) ? null : DiplomacyActions.JoinProblem(sim, b, player)) : "Observing.";
            var refuse = hasPlayer && !b.Members.Contains(player)
                ? DiplomacyActions.JoinVotes(sim, b, player).Where(v => !v.Yes).Select(v => s.Nation(v.Member).Name).ToImmutableArray()
                : ImmutableArray<string>.Empty;
            return new BlocRow(b.Id, b.Name, b.Short, b.Kind, b.Color, b.Description, b.Members.ToImmutableArray(),
                b.Members.Select(m => s.Nation(m).Name).ToImmutableArray(), b.Leader, b.Leader > 0 ? s.Nation(b.Leader).Name : "",
                b.MutualDefense, b.CommonMarket, b.DemocracyOnly, b.Unanimous, b.Opinion, b.Research, Area(b), Date(b.Founded),
                hasPlayer && b.Members.Contains(player), problem, refuse);
        }).ToImmutableArray();
        var c = s.Diplomacy.Council;
        ResolutionRow Row(CouncilResolution r, bool pending)
        {
            var def = cat.Resolutions[cat.Resolution(r.Kind)];
            int yes = r.Yes, no = r.No, abstain = r.Abstain;
            var vetoes = r.Vetoes.Select(v => s.Nation(v).Name).ToList();
            int interest = 0;
            Breakdown? reasons = null;
            if (pending)
            {
                yes = no = abstain = 0;
                foreach (var v in s.Nations.Where(x => x.Exists && x.Diplomacy.Recognized))
                {
                    int vote = Council.CastVote(sim, v.Id, r);
                    if (vote > 0) yes++; else if (vote < 0) { no++; if (def.Vetoable && Council.IsPermanent(s, v.Id) && Council.Vetoes(sim, v.Id, r)) vetoes.Add(v.Name); } else abstain++;
                }
                if (hasPlayer)
                {
                    var (iv, lines) = Council.Vote(sim, player, r);
                    interest = iv;
                    reasons = new Breakdown("Our interest (yes above 0)", lines.Sum(l => l.Value), "+0.00;-0.00;0", lines.ToImmutableArray());
                }
            }
            int playerVote = hasPlayer ? (pending ? s.Nation(player).Diplomacy.Votes.GetValueOrDefault(r.Id) : (r.YesVoters.Contains(player) ? 1 : 0)) : 0;
            if (hasPlayer && pending && r.Proposer == player) playerVote = 1;
            return new ResolutionRow(r.Id, r.Kind, def.Name, def.Description, r.Target, s.Nation(r.Target).Name, r.Proposer, s.Nation(r.Proposer).Name,
                Date(r.ProposedDay), r.Status, yes, no, abstain, vetoes.ToImmutableArray(), Date(r.DecidedDay), playerVote, interest, reasons);
        }
        var pendingRows = c.Pending.OrderBy(r => r.ProposedDay).ThenBy(r => r.Id).Select(r => Row(r, true)).ToImmutableArray();
        var recent = Enumerable.Reverse(c.History).Take(30).Select(r => Row(r, false)).ToImmutableArray();
        var sanctions = c.Sanctions.Select(x => new SanctionRow(x.Target, s.Nation(x.Target).Name, x.By.Count, Date(x.Until))).ToImmutableArray();
        var events = Enumerable.Reverse(s.Diplomacy.Events).Take(80)
            .Select(e => new DiplomaticEventRow(Date(e.Day), e.Kind, e.Text, hasPlayer && (e.A == player || e.B == player))).ToImmutableArray();
        return new DiplomacyWorldSnapshot(blocs, alliance.ToImmutableArray(), economic.ToImmutableArray(), regional.ToImmutableArray(), relation.ToImmutableArray(),
            ofPlayer.ToImmutableArray(), playerOp.ToImmutableArray(), unrecognized.ToImmutableArray(), sanctioned.ToImmutableArray(), cat.CouncilName,
            c.Permanent.ToImmutableArray(), c.Permanent.Select(x => s.Nation(x).Name).ToImmutableArray(), pendingRows, recent, sanctions,
            Date(c.NextSessionDay), events);
    }

    public static PlayerDiplomacy? Player(Simulation sim, int player)
    {
        var s = sim.State;
        if (!Ready(sim, player)) return null;
        var p = DiplomacyParams.For(sim.Content);
        var cat = DiplomacyCatalog.For(sim.Content);
        var pc = PoliticsCatalog.For(sim.Content);
        var me = s.Nation(player);
        var (income, upkeep) = DiplomacyModel.InfluenceLines(sim, me);
        var lines = income.Concat(upkeep).ToImmutableArray();
        var resolutions = cat.Resolutions.Select(r => new ResolutionOption(r.Id, r.Name, r.Description, r.Cost)).ToImmutableArray();
        var rows = new List<DiplomacyNationRow>();
        var rivalCtx = DiplomacyActions.RivalContext.Of(sim);
        foreach (var o in s.Nations)
        {
            if (!o.Exists || o.Id == player) continue;
            var ours = DiplomacyModel.OpinionBreakdown(sim, player, o.Id, $"Our opinion of {o.Name}");
            var theirs = DiplomacyModel.OpinionBreakdown(sim, o.Id, player, $"{o.Name}'s opinion of us");
            var treaties = DiplomacyCatalog.TreatyKinds.Select(k =>
            {
                bool active = DiplomacyModel.HasTreaty(s, k, player, o.Id) || (!DiplomacyCatalog.Directed(k) && DiplomacyModel.HasTreaty(s, k, o.Id, player));
                string? problem = active ? null : DiplomacyActions.TreatyProblem(sim, k, player, o.Id);
                Breakdown? acc = null;
                if (!active && problem is null)
                {
                    var al = DiplomacyModel.Acceptance(sim, k, player, o.Id);
                    acc = new Breakdown($"Would {o.Name} agree? (yes above 0)", al.Sum(l => l.Value), "+0;-0;0", al.ToImmutableArray());
                }
                return new TreatyOption(k, DiplomacyActions.Label(k), active, problem, acc, DiplomacyActions.Cost(p, k));
            }).ToImmutableArray();
            rows.Add(new DiplomacyNationRow(o.Id, o.Name, o.Color, pc.Governments[o.Politics.Government].Name, Math.Round(DiplomacyModel.Power(p, o), 1),
                Math.Round(DiplomacyModel.CapitalKm(sim, player, o.Id)), ours.Total, ours, theirs.Total, theirs,
                DiplomacyModel.Allied(s, player, o.Id), me.Rivals.Contains(o.Id), o.Rivals.Contains(player),
                DiplomacyModel.RivalKind(s, player, o.Id), DiplomacyModel.RivalKind(s, o.Id, player), o.Diplomacy.Recognized,
                s.Diplomacy.Envoys.Any(e => e.From == player && e.To == o.Id), DiplomacyActions.EnvoyProblem(sim, player, o.Id),
                DiplomacyActions.InsultProblem(sim, player, o.Id),
                DiplomacyModel.RivalKindIds.Select(k => DiplomacyActions.RivalProblem(sim, player, o.Id, k, rivalCtx)).ToImmutableArray(),
                DiplomacyActions.RecognizeProblem(s, player, o.Id), DiplomacyModel.BlocsOf(s, o.Id).Select(b => b.Short).ToImmutableArray(), treaties,
                cat.Resolutions.Select(r => Council.ProposeProblem(sim, player, r.Id, o.Id)).ToImmutableArray(),
                new[] { "alliance", "economic", "regional" }.Select(k => DiplomacyActions.FoundProblem(sim, player, o.Id, k)).ToImmutableArray()));
        }
        rows.Sort((a, b) => b.TheirOpinion != a.TheirOpinion ? b.TheirOpinion.CompareTo(a.TheirOpinion) : a.Id.CompareTo(b.Id));
        var offers = s.Diplomacy.Offers.Where(o => o.To == player)
            .Select(o => new OfferRow(o.Id, o.Kind, OfferText(sim, o), o.From, s.Nation(o.From).Name, Date(o.Expires))).ToImmutableArray();
        return new PlayerDiplomacy(player, me.Diplomacy.Influence, p.InfluenceMax, new Breakdown("Influence per month", lines.Sum(l => l.Value), "+0.0;-0.0;0", lines),
            lines.Sum(l => l.Value), s.Diplomacy.Envoys.Count(e => e.From == player), p.Envoys, me.Rivals.ToImmutableArray(),
            me.Rivals.Select(r => s.Nation(r).Name).ToImmutableArray(), me.Rivals.Select(r => DiplomacyModel.RivalKind(s, player, r)!).ToImmutableArray(), p.RivalsMax, me.Diplomacy.Recognized, Council.IsPermanent(s, player),
            Math.Round(DiplomacyModel.Power(p, me), 1), rows.ToImmutableArray(), offers, resolutions);
    }
}
