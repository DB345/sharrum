using System.Collections.Immutable;
using System.Globalization;
using Meridian.Sim.Core;
using Meridian.Sim.Corporations;

namespace Meridian.Sim.Presentation
{
    public sealed record SectorInfo(int Index, string Id, string Name, string Color, string Agenda);

    /// <summary>A living corporation as the world sees it.</summary>
    public sealed record CorporationRow(int Id, string Name, int Sector, int Home, string Personality, double Wealth, double Revenue, double Profit,
        int Presences, int Concessions, ImmutableArray<int> Captured, bool Champion, bool Cartel, GameDate Founded);

    /// <summary>Who holds the most influence in each nation (indexed by nation id; 0 = none), for the corporate influence map.</summary>
    public sealed record CorporationsWorldSnapshot(ImmutableArray<SectorInfo> Sectors, ImmutableArray<CorporationRow> Corporations,
        ImmutableArray<int> TopCorp, ImmutableArray<double> TopInfluence, ImmutableArray<int> CapturedBy, ImmutableArray<int> Champion,
        ImmutableArray<CorporateEventRow> Events, ImmutableArray<DefunctRow> Defunct, ImmutableArray<CartelRow> Cartels,
        int Mergers, int Bankruptcies, int Founded, int Nationalizations, int Captures)
    {
        /// <summary>Client states: the corporation that took the nation over (indexed by nation id; 0 = none).</summary>
        public ImmutableArray<int> ClientOf { get; init; } = ImmutableArray<int>.Empty;
        public int Clients { get; init; }
        public int Hires { get; init; }
    }

    public sealed record CorporateEventRow(GameDate Date, string Kind, int Corp, int Nation, string Text);
    public sealed record DefunctRow(string Name, int Sector, int Home, GameDate Founded, GameDate End, string Outcome);
    public sealed record CartelRow(int Sector, ImmutableArray<int> Members, GameDate Since);

    /// <summary>A corporation seen from the player's nation: its footing here and what we may do about it (null problem = allowed).</summary>
    public sealed record PlayerCorpRow(int Corp, double Share, double Influence, double Relation, bool Present, bool Regulated, GameDate? CourtedUntil,
        GameDate? PatronUntil, GameDate? WithholdUntil, bool Pmc, bool Captor, bool Champion, bool Banned,
        string? CourtProblem, string? RegulateProblem, string? DeregulateProblem, string? NationalizeProblem, double NationalizeValue,
        string? ContractProblem, string? ChampionProblem)
    {
        /// <summary>Security corporations: contractor units we hire from it (0 = none), their monthly fee, and why we may not hire.</summary>
        public bool Security { get; init; }
        public int Hired { get; init; }
        public string? HireDeposit { get; init; }
        public int CreditMonths { get; init; }
        public int ConcessionMonths { get; init; }
        public double ConcessionLegitimacyLoss { get; init; }
        public double HireFee { get; init; }
        public double UnitFee { get; init; }
        public string? HireProblem { get; init; }
        /// <summary>Its soldiers guarding concessions here.</summary>
        public int Guards { get; init; }
    }

    public sealed record ConcessionRow(int Province, string ProvinceName, int Good, string GoodName, int Corp, GameDate Since, double Paid, double Income);
    public sealed record BidRow(int Corp, string Name, double Amount, double Score);
    public sealed record ConcessionOffer(int Province, string ProvinceName, int Good, string GoodName, double Capacity, double Income, ImmutableArray<BidRow> Bids);

    public sealed record PlayerCorporations(int Nation, ImmutableArray<PlayerCorpRow> Rows, ImmutableArray<ConcessionRow> Concessions,
        ImmutableArray<ConcessionOffer> Offers, Breakdown Lobby, double CourtCost, double ContractCost, int Champion, int CapturedBy,
        double CorporateOutput, double CorporateStability, double CaptureThreshold)
    {
        public bool Client { get; init; }
        public GameDate? ClientUntil { get; init; }
        public int HireUnits { get; init; } = 3;
        public int HireMax { get; init; }
    }
}

namespace Meridian.Sim.Corporations
{
    using Meridian.Sim.Presentation;

    public sealed class CorporationPresentation : IPresentationSource
    {
        private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
        private static GameDate Date(int day) => GameDate.FromDayNumber(Math.Max(1, day));
        private static bool Ready(Simulation sim, int nation) => Corp.Alive(sim.State, nation);

        public static CorporationsWorldSnapshot World(Simulation sim)
        {
            var s = sim.State;
            var cat = CorporationCatalog.For(sim.Content);
            var w = s.Corporations;
            var sectors = cat.Sectors.Select(x => new SectorInfo(x.Index, x.Id, x.Name, x.Color, x.Agenda)).ToImmutableArray();
            var cartel = new HashSet<int>(w.Cartels.SelectMany(k => k.Members));
            var champions = new HashSet<int>(w.Champions.Values);
            var rows = w.Corporations.OrderByDescending(c => c.Wealth).ThenBy(c => c.Id).Select(c => new CorporationRow(c.Id, c.Name, c.Sector, c.Home, c.Personality,
                c.Wealth, c.Revenue, c.Profit, c.Presence.Count, w.Concessions.Count(k => k.Corp == c.Id),
                w.Captures.Where(k => k.Corp == c.Id).Select(k => k.Nation).OrderBy(x => x).ToImmutableArray(), champions.Contains(c.Id), cartel.Contains(c.Id),
                Date(c.FoundedDay))).ToImmutableArray();
            int count = s.Nations.Count + 1;
            var top = new int[count];
            var topInf = new double[count];
            foreach (var c in w.Corporations)
                foreach (var (n, x) in c.Presence)
                    if (n < count && x.Influence > topInf[n]) { topInf[n] = x.Influence; top[n] = c.Id; }
            var captured = new int[count];
            foreach (var k in w.Captures) if (k.Nation < count) captured[k.Nation] = k.Corp;
            var champ = new int[count];
            foreach (var (n, c) in w.Champions) if (n < count) champ[n] = c;
            var events = w.Events.AsEnumerable().Reverse().Take(60).Select(e => new CorporateEventRow(Date(e.Day), e.Kind, e.Corp, e.Nation, e.Text)).ToImmutableArray();
            var defunct = w.Defunct.AsEnumerable().Reverse().Take(40).Select(d => new DefunctRow(d.Name, d.Sector, d.Home, Date(d.FoundedDay), Date(d.EndDay), d.Outcome)).ToImmutableArray();
            var cartels = w.Cartels.Select(k => new CartelRow(k.Sector, k.Members.ToImmutableArray(), Date(k.SinceDay))).ToImmutableArray();
            return new CorporationsWorldSnapshot(sectors, rows, ImmutableArray.Create(top), ImmutableArray.Create(topInf), ImmutableArray.Create(captured),
                ImmutableArray.Create(champ), events, defunct, cartels, w.MergerYears.Count, w.BankruptcyYears.Count, w.Founded, w.NationalizationsTotal, w.CapturesTotal)
            {
                ClientOf = Enumerable.Range(0, count).Select(i => w.Captures.FirstOrDefault(k => k.Nation == i && k.Client)?.Corp ?? 0).ToImmutableArray(),
                Clients = w.ClientsTotal, Hires = w.HiresTotal,
            };
        }

        public static PlayerCorporations? Player(Simulation sim, int me)
        {
            if (!Ready(sim, me)) return null;
            var s = sim.State;
            var p = CorporationParams.For(sim.Content);
            var goods = Trade.GoodsCatalog.For(sim.Content);
            var w = s.Corporations;
            int today = Corp.Today(s);
            int captor = Corp.CapturedBy(s, me) ?? 0;
            int champion = w.Champions.GetValueOrDefault(me);
            GameDate? Until(int day) => day > today ? Date(day) : null;
            var rows = w.Corporations.OrderByDescending(c => c.Presence.TryGetValue(me, out var x) ? x.Influence : -1).ThenByDescending(c => c.Wealth).ThenBy(c => c.Id)
                .Select(c =>
                {
                    bool present = c.Presence.TryGetValue(me, out var x);
                    var hire = Contractors.HireOf(s, me, c.Id);
                    var problem = Contractors.HireProblem(sim, me, c.Id, 3);
                    string? deposit = null;
                    if (problem is not null && Contractors.HireProblem(sim, me, c.Id, 3, byConcession: true) is null)
                    {
                        var d = Contractors.BestDeposit(sim, me);
                        deposit = $"{goods.Goods[d.Good].Name} in {sim.Map.Province(d.Province).Name}";
                    }
                    return new PlayerCorpRow(c.Id, present ? x!.Share : 0, present ? x!.Influence : 0, Corp.Relation(p, c, me), present, present && x!.Regulated,
                        present ? Until(x!.CourtedUntil) : null, present ? Until(x!.PatronUntil) : null, present ? Until(x!.WithholdUntil) : null, present && x!.Pmc,
                        captor == c.Id, champion == c.Id, Corp.Banned(s, me, c.Id),
                        Corp.CourtProblem(sim, me, c.Id), Corp.RegulateProblem(sim, me, c.Id, true), Corp.RegulateProblem(sim, me, c.Id, false),
                        Corp.NationalizeProblem(sim, me, c.Id), Corp.NationalizeProblem(sim, me, c.Id) is null ? Corp.NationalizeValue(sim, me, c.Id) : 0,
                        Corp.ContractProblem(sim, me, c.Id), Corp.ChampionProblem(sim, me, c.Id))
                    {
                        Security = Contractors.Security(sim, c), Hired = hire?.Units ?? 0, HireFee = hire?.Fee ?? 0, UnitFee = Contractors.Fee(p, 1),
                        HireProblem = problem, HireDeposit = deposit, CreditMonths = hire?.CreditMonths ?? 0,
                        ConcessionMonths = p.ContractorConcessionMonths, ConcessionLegitimacyLoss = p.ContractorConcessionLegitimacyLoss,
                        Guards = s.Military.Armies.Where(a => a.Guard && a.Contractor == c.Id && a.Owner == me).Sum(a => a.Units.Count),
                    };
                }).ToImmutableArray();
            var held = w.Concessions.Where(k => k.Nation == me).Select(k =>
            {
                var d = s.Province(k.Province).Deposits.FirstOrDefault(x => x.Good == k.Good);
                return new ConcessionRow(k.Province, sim.Map.Province(k.Province).Name, k.Good, goods.Goods[k.Good].Name, k.Corp, Date(k.SinceDay), k.Paid,
                    d is null ? 0 : Corp.ConcessionIncome(p, s, k.Good, d.Capacity));
            }).OrderBy(r => r.ProvinceName, StringComparer.Ordinal).ThenBy(r => r.Good).ToImmutableArray();
            var offers = Corp.OpenDeposits(sim, me).Select(o => new ConcessionOffer(o.Province, sim.Map.Province(o.Province).Name, o.Good, goods.Goods[o.Good].Name,
                    o.Capacity, Corp.ConcessionIncome(p, s, o.Good, o.Capacity),
                    Corp.Bids(sim, me, o.Good, o.Capacity).Select(b => new BidRow(b.Corp, Corp.Get(s, b.Corp)!.Name, b.Amount, b.Score)).ToImmutableArray()))
                .Where(o => o.Bids.Length > 0).OrderByDescending(o => o.Bids[0].Amount).ThenBy(o => o.Province).ThenBy(o => o.Good).ToImmutableArray();
            var np = s.Nation(me).Politics;
            var lobby = new Breakdown("Corporate lobbying (shifts our AI's priorities)", np.Lobby.Values.Sum(), "+0.###;-0.###;0",
                np.Lobby.Select(kv => new BreakdownLine(kv.Key, kv.Value)).ToImmutableArray());
            return new PlayerCorporations(me, rows, held, offers, lobby, Corp.CourtCost(p, s, me), Corp.ContractCost(p, s, me), champion, captor,
                s.Nation(me).Economy.CorporateOutput, s.Nation(me).Economy.CorporateStability, p.CaptureInfluence)
            {
                Client = w.Captures.Any(k => k.Nation == me && k.Client),
                ClientUntil = w.Captures.FirstOrDefault(k => k.Nation == me && k.Client) is { } cl ? Date(cl.ClientSinceDay + p.ClientMinYears * 365) : null,
                HireMax = p.ContractorMaxUnits,
            };
        }

        public IEnumerable<Alert> Alerts(PresentationContext ctx)
        {
            var sim = ctx.Sim;
            if (!Ready(sim, ctx.Nation)) yield break;
            var s = sim.State;
            var p = CorporationParams.For(sim.Content);
            int me = ctx.Nation;
            int today = Corp.Today(s);
            var n = s.Nation(me);
            if (Corp.CapturedBy(s, me) is { } cap && Corp.Get(s, cap) is { } captor)
                yield return s.Corporations.Captures.Any(k => k.Nation == me && k.Client)
                    ? new Alert("corp_client", AlertSeverity.Danger, "Corporate client state",
                        $"{captor.Name} has taken over our state: its contractors hold the capital, it draws tribute and the world shuns us. Destroying the garrison ends it; otherwise it holds for {p.ClientMinYears} years and then until legitimacy passes {F(p.ReleaseLegitimacy, "0")}.")
                    : new Alert("corp_captured", AlertSeverity.Danger, "State capture",
                        $"{captor.Name} has captured our government: its lobbying is doubled, it wins our concessions and the government will not regulate or nationalize it. Restore legitimacy above {F(p.ReleaseLegitimacy, "0")} and stability to break free, or wait for its influence to fade.");
            foreach (var c in s.Corporations.Corporations)
            {
                if (!c.Presence.TryGetValue(me, out var x)) continue;
                if (x.WithholdUntil > today)
                    yield return new Alert($"corp_withhold_{c.Id}", AlertSeverity.Warning, "Supplies withheld",
                        $"{c.Name} is withholding supplies to pressure us until {Date(x.WithholdUntil)} (relation {F(Corp.Relation(p, c, me), "0")}). Court it or award it a contract to win it back.");
                else if (Corp.CapturedBy(s, me) is null && x.Influence >= p.CaptureInfluence - 10 && (n.Politics.Legitimacy < p.CaptureLegitimacy + 10 || n.Economy.Stability < p.CaptureStability + 1))
                    yield return new Alert($"corp_capture_risk_{c.Id}", AlertSeverity.Warning, "Capture risk",
                        $"{c.Name} holds {F(x.Influence, "0")} influence here and our government is weak; above {F(p.CaptureInfluence, "0")} it may capture the state.");
            }
            foreach (var x in s.Corporations.Nationalizations.Where(x => x.Nation == me && x.InsurgentUntil > today))
                if (Corp.Get(s, x.Corp) is { } c)
                    yield return new Alert($"corp_insurgents_{c.Id}", AlertSeverity.Danger, "Covert funding",
                        $"{c.Name} is funding rebels in our resource provinces until {Date(x.InsurgentUntil)}, in revenge for the nationalization.");
            int open = Corp.OpenDeposits(sim, me).Count(o => Corp.Bids(sim, me, o.Good, o.Capacity).Count > 0);
            if (open > 0)
                yield return new Alert("corp_concessions", AlertSeverity.Opportunity, "Concession bids",
                    $"{open} deposit{(open == 1 ? "" : "s")} drew bids from corporations. Award them in the corporations panel (;, Concessions).");
        }

        public IEnumerable<OutlinerSection> Outliner(PresentationContext ctx)
        {
            var sim = ctx.Sim;
            if (!Ready(sim, ctx.Nation)) yield break;
            var s = sim.State;
            int me = ctx.Nation;
            var items = s.Corporations.Corporations.Where(c => c.Presence.TryGetValue(me, out var x) && x.Influence >= 25)
                .OrderByDescending(c => c.Presence[me].Influence).ThenBy(c => c.Id).Take(5)
                .Select(c => new OutlinerEntry(c.Name, $"influence {F(c.Presence[me].Influence, "0")}{(c.Presence[me].Regulated ? ", regulated" : "")}")).ToList();
            if (items.Count > 0) yield return new OutlinerSection("corporations", "Corporations", items.ToImmutableArray());
        }
    }
}
