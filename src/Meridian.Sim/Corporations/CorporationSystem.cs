using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Politics;
using Meridian.Sim.Systems;

namespace Meridian.Sim.Corporations;

/// <summary>
/// The corporate economy, monthly: market shares move toward each corporation's competitiveness, revenue and profit change its
/// wealth, influence follows share and size, and influence turns into lobbying, campaign money and media. Captures, PMCs, covert
/// insurgent funding, cartels and bankruptcies are settled here; mergers, cartels forming, crises and new corporations yearly.
/// </summary>
public sealed class CorporationSystem : ISimSystem
{
    public string Name => "corporations";

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        if (s.Corporations.Corporations.Count == 0 && s.Corporations.Defunct.Count == 0) return;
        Markets(sim, CorporationParams.For(sim.Content).ShareRate);
        Money(sim);
        Influence(sim);
        Effects(sim);
        Captures(sim);
        Contractors.Monthly(sim);
        Defections(sim);
        Bankruptcies(sim);
    }

    public void OnYear(Simulation sim)
    {
        if (sim.State.Corporations.Corporations.Count == 0) return;
        Crises(sim);
        Mergers(sim);
        Cartels(sim);
        Relocations(sim);
        Found(sim);
    }

    /// <summary>Cartel members cheat now and then; one defection ends the cartel.</summary>
    private static void Defections(Simulation sim)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        foreach (var k in w.Cartels.ToList())
        {
            if (!s.Rng.Chance(p.CartelDefect * k.Members.Count)) continue;
            int m = k.Members[s.Rng.NextInt(k.Members.Count)];
            w.Cartels.Remove(k);
            Corp.Log(sim, "cartel_ended", m, 0, $"{Corp.Get(s, m)?.Name} breaks ranks; the {cat.Sectors[k.Sector].Name.ToLowerInvariant()} cartel collapses.");
        }
    }

    /// <summary>A corporation at odds with its home government moves its headquarters to the friendliest large market it works in.</summary>
    private static void Relocations(Simulation sim)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        foreach (var c in w.Corporations)
        {
            if (Corp.Alive(s, c.Home) && Corp.Relation(p, c, c.Home) > p.RelocateRelation) continue;
            var to = c.Presence.Keys.Where(n => n != c.Home && Corp.Alive(s, n) && Corp.Relation(p, c, n) >= 0)
                .OrderByDescending(n => s.Nation(n).Economy.Gdp * (1 + Corp.Relation(p, c, n) / 100)).ThenBy(n => n).FirstOrDefault();
            if (to == 0) continue;
            int from = c.Home;
            c.Home = to;
            w.Champions.Where(kv => kv.Value == c.Id).Select(kv => kv.Key).ToList().ForEach(n => w.Champions.Remove(n));
            c.Relations[to] = Math.Max(Corp.Relation(p, c, to), p.HomeRelation);
            w.Relocations++;
            string fromName = Corp.Alive(s, from) ? s.Nation(from).Name : "its fallen home";
            Corp.Log(sim, "relocated", c.Id, to, $"{c.Name} moves its headquarters from {fromName} to {s.Nation(to).Name}.");
        }
    }

    /// <summary>Market shares move toward competitiveness against rivals and local firms; foreign and domestic corporations together hold at most the cap.</summary>
    public static void Markets(Simulation sim, double rate)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        var sum = new Dictionary<(int, int), double>();
        foreach (var c in w.Corporations)
            foreach (var (n, x) in c.Presence)
                if (Corp.Alive(s, n)) sum[(n, c.Sector)] = sum.GetValueOrDefault((n, c.Sector)) + Corp.Competitiveness(p, s, c, n, x);
        foreach (var c in w.Corporations)
        {
            foreach (var n in c.Presence.Keys.Where(n => !Corp.Alive(s, n)).ToList()) c.Presence.Remove(n);
            foreach (var (n, x) in c.Presence)
            {
                double local = p.LocalWeight * Math.Sqrt(Corp.Market(cat, s, n, c.Sector));
                double target = p.ForeignCap * Corp.Competitiveness(p, s, c, n, x) / (sum[(n, c.Sector)] + local + 1e-9);
                x.Share += (target - x.Share) * rate;
            }
        }
    }

    private static void Money(Simulation sim)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        int today = Corp.Today(s);
        var income = new Dictionary<int, double>();
        foreach (var k in w.Concessions.ToList())
        {
            var pr = s.Province(k.Province);
            var d = pr.Deposits.FirstOrDefault(x => x.Good == k.Good);
            var holder = Corp.Get(s, k.Corp);
            // Land that changed hands voids the concession; the new owner auctions it again.
            if (d is null || holder is null || pr.Owner != k.Nation) { w.Concessions.Remove(k); continue; }
            double receipts = Corp.ConcessionIncome(p, s, k.Good, d.Capacity) / 12;
            var project = s.Cabinet.Projects.FirstOrDefault(x => x.Province == pr.Id && x.Good == k.Good && x.Firm == k.Corp);
            if (project != null && Cabinet.Ventures.Active(s,project) && pr.Controller==k.Nation && !pr.Flooded && !Military.MilitaryModel.AtWar(s,k.Nation,project.Sponsor))
            {
                double royalty = receipts * project.Share;
                receipts -= royalty;
                Meridian.Sim.Finance.Ledger.Post(s.Nation(project.Sponsor).Economy, "Concession royalties", (royalty));
                project.Dividend += royalty;
            }
            income[k.Corp] = income.GetValueOrDefault(k.Corp) + receipts;
        }
        var cartel = new HashSet<int>(w.Cartels.SelectMany(k => k.Members));
        foreach (var c in w.Corporations)
        {
            double rev = 0;
            foreach (var (n, x) in c.Presence)
                if (x.WithholdUntil <= today) rev += x.Share * Corp.Market(cat, s, n, c.Sector) / 12;
            double margin = cat.Sectors[c.Sector].Margin * (cartel.Contains(c.Id) ? p.CartelMargin : 1);
            double profit = rev * margin * (1 + p.ProfitNoise * PoliticsSystem.Gaussian(s.Rng)) + income.GetValueOrDefault(c.Id)
                            - Math.Max(0, c.Wealth) * p.OverheadYears / 12;
            // National champion subsidy, paid by its government.
            foreach (var (n, ch) in w.Champions)
                if (ch == c.Id && Corp.Alive(s, n))
                {
                    double sub = p.ChampionCostGdp * Math.Max(0, s.Nation(n).Economy.Gdp) / 12;
                    Meridian.Sim.Finance.Ledger.Post(s.Nation(n).Economy, "Corporate subsidies", -(sub));
                    profit += sub;
                }
            c.Revenue = rev * 12 + income.GetValueOrDefault(c.Id) * 12;
            c.Profit = profit * 12;
            c.Wealth += profit;
            c.PeakWealth = Math.Max(c.Wealth, c.PeakWealth * 0.995);
        }
    }

    private static void Influence(Simulation sim)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        foreach (var c in s.Corporations.Corporations)
        {
            foreach (var (n, x) in c.Presence) x.Influence += (Corp.InfluenceTarget(p, s, c, n, x) - x.Influence) * p.InfluenceRate;
            foreach (var n in c.Relations.Keys.ToList())
            {
                double baseRel = n == c.Home ? p.HomeRelation : 0;
                c.Relations[n] += (baseRel - c.Relations[n]) * p.RelationDecay;
            }
        }
    }

    /// <summary>What corporations do to nations this month: lobbying, campaign money, media, investment and withheld goods, regulation, patrons abroad, PMCs and covert insurgent funding.</summary>
    private static void Effects(Simulation sim)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var pc = PoliticsCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        int today = Corp.Today(s);
        int count = s.Nations.Count + 1;
        var output = new double[count];
        var regulated = new int[count];
        foreach (var n in s.Nations) n.Politics.Lobby.Clear();
        var cartelShare = new Dictionary<(int Cartel, int Nation), double>();
        var cartelOf = new Dictionary<int, int>();
        foreach (var k in w.Cartels) foreach (var m in k.Members) cartelOf[m] = k.Id;
        var patrons = new SortedSet<int>();
        var lobby = new Dictionary<(int, int), double>();
        var concessionsBy = w.Concessions.GroupBy(k => (k.Corp, s.Province(k.Province).Owner)).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var c in w.Corporations)
        {
            var sec = cat.Sectors[c.Sector];
            foreach (var (n, x) in c.Presence)
            {
                var nation = s.Nation(n);
                var np = nation.Politics;
                bool captor = Corp.CapturedBy(s, n) == c.Id;
                if (x.Influence >= p.LobbyMin)
                {
                    np.Lobby[sec.LobbyKind] = np.Lobby.GetValueOrDefault(sec.LobbyKind) + sec.LobbyAmount * x.Influence / 100 * (captor ? p.CaptureLobby : 1);
                    // Campaign money for the faction that shares the agenda.
                    if (pc.Governments[np.Government].Elections)
                    {
                        int fi = np.Factions.FindIndex(f => pc.Factions[f.Faction].Id == sec.Faction);
                        if (fi >= 0) np.Factions[fi].Funding += p.FundingPerInfluence * x.Influence / 100;
                    }
                    // Media: friendly corporations flatter the government, hostile ones attack it.
                    np.Approval = PoliticsModel.Clamp100(np.Approval + p.MediaApproval * x.Influence / 100 * Corp.Relation(p, c, n) / 100);
                }
                if (x.CourtedUntil > today) output[n] += p.CourtOutput * x.Share;
                if (x.WithholdUntil > today) output[n] -= Math.Min(p.ManipOutput, p.ManipOutput * x.Share / 0.3);
                if (x.Regulated) regulated[n]++;
                if (cartelOf.TryGetValue(c.Id, out var kid)) cartelShare[(kid, n)] = cartelShare.GetValueOrDefault((kid, n)) + x.Share;
                // Private military contractors guard concessions in unstable places.
                x.Pmc = concessionsBy.TryGetValue((c.Id, n), out var ks) && (nation.Economy.Stability < p.PmcStability || Military.MilitaryModel.AtWar(s, n));
                if (x.Pmc)
                {
                    c.Wealth -= Math.Max(0, c.Wealth) * p.PmcCost;
                    foreach (var k in ks!) { var pr = s.Province(k.Province); pr.Separatism = Math.Max(0, pr.Separatism - p.PmcSuppress); }
                }
                if (x.PatronUntil > today) patrons.Add(n);
            }
            // Patrons: lobbying abroad for governments that courted or pay it, and for its home if it is the national champion.
            if (w.Champions.TryGetValue(c.Home, out var ch) && ch == c.Id) patrons.Add(c.Home);
            foreach (var patron in patrons)
                foreach (var (o, y) in c.Presence)
                    if (o != patron && y.Influence >= p.LobbyMin)
                    {
                        double v = p.PatronOpinion * y.Influence / 100;
                        if (v > lobby.GetValueOrDefault((o, patron))) lobby[(o, patron)] = v;
                    }
            patrons.Clear();
        }
        if (lobby.Count > 0)
        {
            var existing = new Dictionary<(int, int), OpinionModifier>();
            foreach (var m in s.Diplomacy.Modifiers) if (m.Kind == "corporate_lobby") existing[(m.From, m.To)] = m;
            foreach (var ((from, to), v) in lobby.OrderBy(kv => kv.Key.Item1).ThenBy(kv => kv.Key.Item2))
            {
                if (v < 0.5 || from == to) continue;
                if (!existing.TryGetValue((from, to), out var m)) DiplomacyActions.AddModifier(s, from, to, "corporate_lobby", v, p.PatronDecay);
                else if (m.Value < v) { m.Value = v; DiplomacyModel.Touch(s); }
            }
        }
        foreach (var ((kid, n), share) in cartelShare)
            if (share >= p.CartelMinShare) output[n] -= p.CartelOutput;
        foreach (var x in w.Nationalizations.ToList())
        {
            if (x.ClimateUntil > today) output[x.Nation] -= p.NationalizeClimate;
            // Covert funding of insurgents where the corporation's deposits were seized.
            if (x.InsurgentUntil > today && Corp.Get(s, x.Corp) is { } c && Corp.Alive(s, x.Nation))
            {
                c.Wealth -= Math.Max(0, c.Wealth) * p.InsurgentCost;
                var goods = cat.Sectors[c.Sector].Goods;
                foreach (var pr in s.Provinces)
                    if (pr.Owner == x.Nation && pr.Deposits.Any(d => goods.Contains(d.Good))) pr.Separatism = Math.Min(100, pr.Separatism + p.InsurgentSeparatism);
            }
            if (x.BanUntil <= today && x.ClimateUntil <= today && x.InsurgentUntil <= today) w.Nationalizations.Remove(x);
        }
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            n.Economy.CorporateOutput = Math.Clamp(1 + output[n.Id], 0.8, 1.2);
            n.Economy.CorporateStability = Math.Min(p.RegulateStabilityMax, p.RegulateStability * regulated[n.Id]);
        }
    }

    /// <summary>A corporation with overwhelming influence in a weak state captures it; it lets go when influence or the state recovers.</summary>
    private static void Captures(Simulation sim)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        foreach (var k in w.Captures.ToList())
        {
            var c = Corp.Get(s, k.Corp);
            var n = s.Nation(k.Nation);
            double inf = c?.Presence.TryGetValue(k.Nation, out var x) == true ? x.Influence : 0;
            // A client state is held for some years whatever happens; afterwards it breaks free like any captured state.
            if (c is not null && n.Exists && Contractors.HeldAsClient(s, p, k)) continue;
            if (c is null || !n.Exists || inf < p.ReleaseInfluence || (n.Politics.Legitimacy >= p.ReleaseLegitimacy && n.Economy.Stability > p.CaptureStability))
            {
                w.Captures.Remove(k);
                if (c is not null && n.Exists) Corp.Log(sim, "capture_ended", c.Id, n.Id, $"{n.Name} breaks free of {c.Name}'s grip.");
            }
        }
        foreach (var c in w.Corporations)
            foreach (var (n, x) in c.Presence)
            {
                // Each state already held makes the next harder to take: a corporation can only keep so many governments in its pocket.
                if (x.Influence < p.CaptureInfluence + p.CaptureStep * w.Captures.Count(k => k.Corp == c.Id) || Corp.CapturedBy(s, n) is not null) continue;
                var nation = s.Nation(n);
                if (nation.Politics.Legitimacy >= p.CaptureLegitimacy && nation.Economy.Stability >= p.CaptureStability) continue;
                w.Captures.Add(new CaptureState { Nation = n, Corp = c.Id, SinceDay = Corp.Today(s) });
                w.CapturesTotal++;
                Corp.Log(sim, "capture", c.Id, n, $"{c.Name} captures the state of {nation.Name}: the government now follows its agenda.");
            }
    }

    private static void Bankruptcies(Simulation sim)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        foreach (var c in w.Corporations.ToList())
        {
            // Slow failure: far below its peak and losing money for a year. Debts beyond a tenth of the peak end it at once.
            c.LowMonths = c.Wealth < p.BankruptFloor * c.PeakWealth && c.Profit < 0 ? c.LowMonths + 1 : 0;
            if (c.LowMonths < p.BankruptMonths && c.Wealth > -0.1 * c.PeakWealth) continue;
            Corp.Log(sim, "bankrupt", c.Id, c.Home, $"{c.Name} ({cat.Sectors[c.Sector].Name.ToLowerInvariant()}, {s.Nation(c.Home).Name}) goes bankrupt.");
            Corp.Remove(sim, c, "bankrupt");
            w.BankruptcyYears.Add(s.Clock.Date.Year);
        }
    }

    /// <summary>Scandals, lawsuits and failed bets: a yearly chance of a heavy loss.</summary>
    private static void Crises(Simulation sim)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        foreach (var c in s.Corporations.Corporations)
        {
            if (!s.Rng.Chance(p.CrisisChanceYears)) continue;
            // Most crises are a bad year; a few are a collapse that the corporation may not survive.
            bool collapse = s.Rng.Chance(p.CollapseChance);
            double loss = Math.Max(0, c.Wealth) * (collapse ? p.CollapseLoss * s.Rng.NextDouble(0.85, 1.5) : p.CrisisLoss * s.Rng.NextDouble(0.5, 1.5));
            c.Wealth -= loss;
            if (collapse) foreach (var x in c.Presence.Values) x.Share *= 0.5;
            Corp.Log(sim, collapse ? "collapse" : "crisis", c.Id, c.Home, collapse
                ? $"{c.Name} collapses after a failed bet and an accounting scandal, losing {loss:0.#} bn."
                : $"{c.Name} loses {loss:0.#} bn in a scandal.");
        }
    }

    /// <summary>A much larger corporation may acquire a sector rival; crowded sectors consolidate faster. A government shields its national champion.</summary>
    private static void Mergers(Simulation sim)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        for (int sec = 0; sec < cat.Sectors.Count; sec++)
        {
            var list = w.Corporations.Where(c => c.Sector == sec).OrderByDescending(c => c.Wealth).ThenBy(c => c.Id).ToList();
            bool crowded = list.Count > p.MaxPerSector;
            foreach (var a in list)
            {
                if (!w.Corporations.Contains(a)) continue;
                var b = list.Where(b => b != a && w.Corporations.Contains(b) && a.Wealth >= p.MergeRatio * Math.Max(0.01, b.Wealth)
                                        && !w.Champions.Any(kv => kv.Value == b.Id)).OrderBy(b => b.Wealth).ThenBy(b => b.Id).FirstOrDefault();
                if (b is null) continue;
                double chance = p.MergeChanceYears * (a.Personality == "aggressive" ? 2 : 1) * (crowded ? 3 : 1);
                if (!s.Rng.Chance(chance)) continue;
                Merge(sim, a, b);
                break;
            }
        }
    }

    public static void Merge(Simulation sim, CorporationState a, CorporationState b)
    {
        var s = sim.State;
        var w = s.Corporations;
        a.Wealth += 0.8 * Math.Max(0, b.Wealth);
        foreach (var (n, y) in b.Presence)
        {
            if (!a.Presence.TryGetValue(n, out var x)) { a.Presence[n] = y; continue; }
            x.Share += y.Share;
            x.Influence = Math.Max(x.Influence, y.Influence);
            x.Regulated |= y.Regulated;
            x.CourtedUntil = Math.Max(x.CourtedUntil, y.CourtedUntil);
            x.PatronUntil = Math.Max(x.PatronUntil, y.PatronUntil);
        }
        foreach (var k in w.Concessions.Where(k => k.Corp == b.Id)) k.Corp = a.Id;
        foreach (var k in w.Captures.Where(k => k.Corp == b.Id)) k.Corp = a.Id;
        foreach (var h in w.Hires.Where(h => h.Corp == b.Id)) h.Corp = a.Id;
        foreach (var x in s.Military.Armies.Where(x => x.Contractor == b.Id)) x.Contractor = a.Id;
        foreach (var k in w.Nationalizations.Where(k => k.Corp == b.Id)) k.Corp = a.Id;
        Corp.Log(sim, "merger", a.Id, b.Home, $"{a.Name} acquires {b.Name}.");
        Corp.Remove(sim, b, $"acquired by {a.Name}");
        w.MergerYears.Add(s.Clock.Date.Year);
    }

    /// <summary>Sector rivals may form a price-fixing cartel; members defect now and then, which ends it.</summary>
    private static void Cartels(Simulation sim)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        for (int sec = 0; sec < cat.Sectors.Count; sec++)
        {
            if (w.Cartels.Any(k => k.Sector == sec)) continue;
            var list = w.Corporations.Where(c => c.Sector == sec).ToList();
            if (list.Count < 2) continue;
            double max = list.Max(c => c.Wealth);
            var members = list.Where(c => c.Wealth >= 0.2 * max).Select(c => c.Id).OrderBy(x => x).ToList();
            if (members.Count < 2) continue;
            double chance = p.CartelChanceYears * (list.Any(c => members.Contains(c.Id) && c.Personality == "aggressive") ? 2 : 1);
            if (!s.Rng.Chance(chance)) continue;
            w.Cartels.Add(new CartelState { Id = w.NextCartel++, Sector = sec, Members = members, SinceDay = Corp.Today(s) });
            w.CartelsFormed++;
            Corp.Log(sim, "cartel", members[0], 0, $"{string.Join(", ", members.Select(m => Corp.Get(s, m)!.Name))} form a {cat.Sectors[sec].Name.ToLowerInvariant()} cartel to fix prices.");
        }
    }

    /// <summary>Thin sectors get a new corporation in the largest economy without one; now and then a rising economy grows its own.</summary>
    private static void Found(Simulation sim)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        int year = s.Clock.Date.Year;
        for (int sec = 0; sec < cat.Sectors.Count && w.Corporations.Count < p.MaxCorporations; sec++)
        {
            if (w.Corporations.Count(c => c.Sector == sec) >= p.MinPerSector) continue;
            var home = s.Nations.Where(n => n.Exists && !w.Corporations.Any(c => c.Sector == sec && c.Home == n.Id)).OrderByDescending(n => n.Economy.Gdp).ThenBy(n => n.Id).FirstOrDefault();
            if (home is not null) New(sim, sec, home.Id);
        }
        if (w.Corporations.Count >= p.MaxCorporations || !s.Rng.Chance(p.FoundChanceYears)) return;
        var hosts = s.Nations.Where(n => n.Exists).OrderByDescending(n => n.Economy.Gdp).ThenBy(n => n.Id).Take(p.FoundTopNations)
            .Where(n => !w.Corporations.Any(c => c.Home == n.Id)).ToList();
        if (hosts.Count == 0) return;
        var host = hosts[s.Rng.NextInt(hosts.Count)];
        double total = cat.Sectors.Sum(x => x.MarketShare(year));
        double r = s.Rng.NextDouble() * total;
        int pick = 0;
        for (; pick < cat.Sectors.Count - 1; pick++) { r -= cat.Sectors[pick].MarketShare(year); if (r <= 0) break; }
        New(sim, pick, host.Id);
    }

    public static CorporationState New(Simulation sim, int sector, int home)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        var pers = new[] { "aggressive", "political", "cautious" };
        double wealth = Math.Max(p.FoundWealth, 0.005 * Math.Max(0, s.Nation(home).Economy.Gdp));
        var c = new CorporationState
        {
            Id = w.NextCorp++, Name = Corp.NewName(sim, sector), Sector = sector, Home = home, Personality = pers[s.Rng.NextInt(pers.Length)],
            Wealth = wealth, PeakWealth = wealth, FoundedDay = Corp.Today(s),
        };
        c.Presence[home] = new PresenceState { Share = p.EntryShare * 5 };
        w.Corporations.Add(c);
        w.Founded++;
        Corp.Log(sim, "founded", c.Id, home, $"{c.Name} is founded in {s.Nation(home).Name} ({cat.Sectors[sector].Name.ToLowerInvariant()}).");
        return c;
    }
}
