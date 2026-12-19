using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Politics;

namespace Meridian.Sim.Corporations;

/// <summary>
/// Corporations (Phase 12): rules shared by the corporate systems, the AI, the player's commands and the presentation.
/// A corporation holds a share of its sector's market in each nation it operates in, earns from it and from concessions,
/// and gains influence that it spends on lobbying, campaign money and media. Governments court, regulate, nationalize,
/// award contracts and concessions, and back a national champion. Where a corporation's influence is overwhelming and the
/// state weak, it captures the state.
/// </summary>
public static class Corp
{
    public static int Today(GameState s) => s.Clock.Date.DayNumber;

    public static CorporationState? Get(GameState s, int id) => s.Corporations.Corporations.FirstOrDefault(c => c.Id == id);

    public static bool Alive(GameState s, int nation) => nation > 0 && nation <= s.Nations.Count && s.Nation(nation).Exists;

    /// <summary>The sector's market in a nation, billions per year.</summary>
    public static double Market(CorporationCatalog cat, GameState s, int nation, int sector)
        => Math.Max(0, s.Nation(nation).Economy.Gdp) * cat.Sectors[sector].MarketShare(s.Clock.Date.Year)
            * (cat.Sectors[sector].Id == "pharma" ? 1 + s.Nation(nation).Crises.PharmaDemand : 1);

    public static double Relation(CorporationParams p, CorporationState c, int nation)
        => c.Relations.TryGetValue(nation, out var r) ? r : nation == c.Home ? p.HomeRelation : 0;

    public static void AddRelation(CorporationParams p, CorporationState c, int nation, double delta)
        => c.Relations[nation] = Math.Clamp(Relation(p, c, nation) + delta, -100, 100);

    public static int? CapturedBy(GameState s, int nation) => s.Corporations.Captures.FirstOrDefault(x => x.Nation == nation)?.Corp;

    public static bool Banned(GameState s, int nation, int corp)
        => s.Corporations.Nationalizations.Any(x => x.Nation == nation && x.Corp == corp && x.BanUntil > Today(s));

    public static void Log(Simulation sim, string kind, int corp, int nation, string text)
    {
        var w = sim.State.Corporations;
        w.Revision++;
        w.Events.Add(new CorporationEvent { Day = Today(sim.State), Kind = kind, Corp = corp, Nation = nation, Text = text });
        int max = CorporationParams.For(sim.Content).EventLog;
        if (w.Events.Count > max) w.Events.RemoveRange(0, w.Events.Count - max);
    }

    /// <summary>How strongly a corporation competes in a nation's market.</summary>
    public static double Competitiveness(CorporationParams p, GameState s, CorporationState c, int nation, PresenceState x)
    {
        int today = Today(s);
        double v = Math.Sqrt(Math.Max(0.01, c.Wealth)) * (nation == c.Home ? 2 : 1) * (1 + Relation(p, c, nation) / 200);
        if (x.CourtedUntil > today) v *= p.CourtShare;
        if (x.Regulated) v *= p.RegulateShare;
        if (nation != c.Home && s.Corporations.Champions.TryGetValue(c.Home, out var ch) && ch == c.Id) v *= p.ChampionShare;
        return v;
    }

    /// <summary>The influence a presence settles at: from market share and the corporation's size against the nation's economy.</summary>
    public static double InfluenceTarget(CorporationParams p, GameState s, CorporationState c, int nation, PresenceState x)
    {
        double gdp = Math.Max(0.01, s.Nation(nation).Economy.Gdp);
        double w = Math.Max(0, c.Wealth);
        // Size only counts where the corporation holds a real share of the market.
        double t = 100 * Math.Min(1, x.Share / p.InfluenceShareRef) * (p.InfluenceShare + p.InfluenceSize * w / (w + p.InfluenceSizeRef * gdp));
        if (c.Personality == "political") t *= p.PoliticalInfluence;
        if (x.Regulated) t *= p.RegulatedInfluence;
        return Math.Clamp(t, 0, 100);
    }

    public static double PresenceInfluence(GameState s, int corp, int nation)
        => Get(s, corp)?.Presence.TryGetValue(nation, out var x) == true ? x.Influence : 0;

    // ---- Setup ----

    public static void Initialize(Simulation sim)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        foreach (var d in cat.Start)
        {
            var country = sim.Map.Countries.FirstOrDefault(c => c.RealRef == d.Home);
            if (country is null || !Alive(s, country.Id)) continue;
            var c = new CorporationState
            {
                Id = w.NextCorp++, Key = d.Id, Name = d.Name, Sector = d.Sector, Home = country.Id, Personality = d.Personality,
                Wealth = d.Wealth, PeakWealth = d.Wealth, FoundedDay = Today(s),
            };
            c.Presence[c.Home] = new PresenceState();
            foreach (var n in s.Nations.Where(n => n.Exists && n.Id != c.Home).OrderByDescending(n => n.Economy.Gdp).ThenBy(n => n.Id).Take(p.StartPresences - 1))
                c.Presence[n.Id] = new PresenceState();
            w.Corporations.Add(c);
        }
        // Settle shares and influence at once.
        CorporationSystem.Markets(sim, rate: 1);
        foreach (var c in w.Corporations)
            foreach (var (n, x) in c.Presence) x.Influence = InfluenceTarget(p, s, c, n, x);
    }

    // ---- Concessions ----

    public sealed record Bid(int Corp, double Amount, double Score);

    /// <summary>Unawarded deposits in a nation that some sector bids for: (province, good, capacity).</summary>
    public static List<(int Province, int Good, double Capacity)> OpenDeposits(Simulation sim, int nation, bool includeUndeveloped = false)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var goods = new HashSet<int>(cat.Sectors.SelectMany(x => x.Goods));
        var taken = new HashSet<(int, int)>(s.Corporations.Concessions.Select(x => (x.Province, x.Good)));
        var list = new List<(int, int, double)>();
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner != nation || pr.Controller != nation) continue;
            foreach (var d in pr.Deposits)
            {
                if (!goods.Contains(d.Good) || taken.Contains((pr.Id, d.Good))) continue;
                double capacity = d.Capacity;
                if (includeUndeveloped && capacity == 0 && !pr.Flooded)
                {
                    // A contractor can open a dormant site at the normal initial mine expansion scale.
                    var trade = Trade.TradeParams.For(sim.Content);
                    double potential = (Trade.GoodsCatalog.For(sim.Content).Deposit(pr.Id, d.Good)?.Potential ?? 0)
                        * s.Market.PotentialFactor * Technology.TechModel.Extraction(s.Nation(nation).Tech);
                    capacity = Math.Min(potential, trade.ExpandStep * trade.ExpandMinShare * potential);
                }
                if (capacity > 0) list.Add((pr.Id, d.Good, capacity));
            }
        }
        return list;
    }

    /// <summary>Yearly income a concession pays its holder.</summary>
    public static double ConcessionIncome(CorporationParams p, GameState s, int good, double capacity)
    {
        double price = s.Market.Price.Length > good && s.Market.Price[good] > 0 ? s.Market.Price[good] : s.Market.BasePrice.Length > good ? s.Market.BasePrice[good] : 0;
        return p.ConcessionMargin * capacity * price;
    }

    /// <summary>Bids for a deposit, best first: corporations of a sector that wants the good, present in the nation or on good terms with it.</summary>
    public static List<Bid> Bids(Simulation sim, int nation, int good, double capacity)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        int? captor = CapturedBy(s, nation);
        double value = ConcessionIncome(p, s, good, capacity) * p.ConcessionYears;
        var bids = new List<Bid>();
        if (value <= 0) return bids;
        foreach (var c in s.Corporations.Corporations)
        {
            if (!cat.Sectors[c.Sector].Goods.Contains(good) || Banned(s, nation, c.Id)) continue;
            double rel = Relation(p, c, nation);
            if (!c.Presence.ContainsKey(nation) && rel < 0) continue;
            double amount = value * (c.Personality == "aggressive" ? p.AggressiveBid : c.Personality == "cautious" ? p.CautiousBid : 1);
            // A corporation stakes at most half its wealth on one deposit, so a young firm cannot bid itself into bankruptcy.
            if (c.Wealth < 2 * amount) continue;
            double score = amount * (1 + rel / 100) * (captor == c.Id ? p.CaptorBid : 1);
            bids.Add(new Bid(c.Id, amount, score));
        }
        return bids.OrderByDescending(b => b.Score).ThenBy(b => b.Corp).ToList();
    }

    public static string? AwardProblem(Simulation sim, int nation, int province, int good, int corp)
    {
        var s = sim.State;
        if (!Alive(s, nation)) return "No such nation.";
        if (province < 1 || province > s.Provinces.Count || s.Province(province).Owner != nation) return "Not our province.";
        var d = s.Province(province).Deposits.FirstOrDefault(x => x.Good == good);
        if (d is null || d.Capacity <= 0) return "No such deposit.";
        if (s.Corporations.Concessions.Any(x => x.Province == province && x.Good == good)) return "Already awarded.";
        if (!Bids(sim, nation, good, d.Capacity).Any(b => b.Corp == corp)) return "That corporation does not bid for it.";
        return null;
    }

    public static void Award(Simulation sim, int nation, int province, int good, int corp)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        var c = Get(s, corp)!;
        var d = s.Province(province).Deposits.First(x => x.Good == good);
        double amount = Bids(sim, nation, good, d.Capacity).First(b => b.Corp == corp).Amount;
        c.Wealth -= amount;
        Meridian.Sim.Finance.Ledger.Post(s.Nation(nation).Economy, "Corporate transfers", (amount));
        s.Corporations.Concessions.Add(new ConcessionState { Province = province, Nation = nation, Good = good, Corp = corp, SinceDay = Today(s), Paid = amount });
        s.Corporations.ConcessionsAwarded++;
        AddRelation(p, c, nation, 10);
        if (!c.Presence.ContainsKey(nation)) c.Presence[nation] = new PresenceState { Share = p.EntryShare };
        var goods = Trade.GoodsCatalog.For(sim.Content);
        Log(sim, "concession", corp, nation, $"{c.Name} wins the {goods.Goods[good].Name.ToLowerInvariant()} concession in {sim.Map.Province(province).Name} ({s.Nation(nation).Name}) for {amount:0.##} bn.");
    }

    // ---- Player and government actions ----

    public static double CourtCost(CorporationParams p, GameState s, int nation) => p.CourtCostGdp * Math.Max(0, s.Nation(nation).Economy.Gdp);
    public static double ContractCost(CorporationParams p, GameState s, int nation) => p.ContractCostGdp * Math.Max(0, s.Nation(nation).Economy.Gdp);

    private static string? Basic(GameState s, int nation, int corp)
    {
        if (!Alive(s, nation)) return "No such nation.";
        if (Get(s, corp) is null) return "No such corporation.";
        return null;
    }

    public static string? CourtProblem(Simulation sim, int nation, int corp)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        if (Basic(s, nation, corp) is { } b) return b;
        var c = Get(s, corp)!;
        if (Banned(s, nation, corp)) return "We nationalized it; it will not return yet.";
        if (c.Presence.TryGetValue(nation, out var x) && x.CourtedUntil > Today(s)) return "Already courted.";
        double cost = CourtCost(p, s, nation);
        if (s.Nation(nation).Economy.Treasury < cost) return $"Costs {cost:0.##} bn; the treasury is short.";
        return null;
    }

    /// <summary>Tax breaks and contracts: the corporation invests (output, market share) and lobbies abroad for us.</summary>
    public static void Court(Simulation sim, int nation, int corp)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        var c = Get(s, corp)!;
        Meridian.Sim.Finance.Ledger.Post(s.Nation(nation).Economy, "Courting corporations", -(CourtCost(p, s, nation)));
        if (!c.Presence.TryGetValue(nation, out var x)) c.Presence[nation] = x = new PresenceState { Share = p.EntryShare };
        int until = Today(s) + (int)(p.CourtYears * 365.25);
        x.CourtedUntil = until;
        x.PatronUntil = Math.Max(x.PatronUntil, until);
        AddRelation(p, c, nation, p.CourtRelation);
        Log(sim, "courted", corp, nation, $"{s.Nation(nation).Name} courts {c.Name} with tax breaks.");
    }

    public static string? RegulateProblem(Simulation sim, int nation, int corp, bool on)
    {
        var s = sim.State;
        if (Basic(s, nation, corp) is { } b) return b;
        if (!Get(s, corp)!.Presence.TryGetValue(nation, out var x)) return "It does not operate here.";
        if (x.Regulated == on) return on ? "Already regulated." : "Not regulated.";
        return on ? Veto(s, nation, corp) : null;
    }

    /// <summary>Regulation: less influence and market share, more stability and legitimacy; the corporation resents it.</summary>
    public static void Regulate(Simulation sim, int nation, int corp, bool on)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        var c = Get(s, corp)!;
        var x = c.Presence[nation];
        x.Regulated = on;
        var np = s.Nation(nation).Politics;
        if (on)
        {
            AddRelation(p, c, nation, p.RegulateRelation);
            np.Legitimacy = PoliticsModel.Clamp100(np.Legitimacy + p.RegulateLegitimacy);
            Log(sim, "regulated", corp, nation, $"{s.Nation(nation).Name} regulates {c.Name}.");
        }
        else
        {
            AddRelation(p, c, nation, -p.RegulateRelation / 3);
            Log(sim, "deregulated", corp, nation, $"{s.Nation(nation).Name} lifts its regulation of {c.Name}.");
        }
    }

    /// <summary>A captured government will not move against its captor.</summary>
    public static string? Veto(GameState s, int nation, int corp)
        => CapturedBy(s, nation) == corp
            ? $"{Get(s, corp)!.Name} has captured the state{(s.Corporations.Captures.Any(k => k.Nation == nation && k.Client) ? " and garrisons the capital" : "")}: the government will not move against it."
            : null;

    public static string? NationalizeProblem(Simulation sim, int nation, int corp)
    {
        var s = sim.State;
        if (Basic(s, nation, corp) is { } b) return b;
        var c = Get(s, corp)!;
        if (!c.Presence.ContainsKey(nation) && !s.Corporations.Concessions.Any(x => x.Corp == corp && s.Province(x.Province).Owner == nation))
            return "It owns nothing here.";
        return Veto(s, nation, corp);
    }

    /// <summary>What nationalizing would bring into the treasury: the local business and its concessions.</summary>
    public static double NationalizeValue(Simulation sim, int nation, int corp)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var p = CorporationParams.For(sim.Content);
        var c = Get(s, corp)!;
        double v = c.Presence.TryGetValue(nation, out var x) ? x.Share * Market(cat, s, nation, c.Sector) * p.NationalizeAssetYears : 0;
        v += s.Corporations.Concessions.Where(k => k.Corp == corp && s.Province(k.Province).Owner == nation).Sum(k => k.Paid);
        return v;
    }

    /// <summary>
    /// Seizes the corporation's local business and concessions: a one-time gain, but foreign investment shies away, every corporation
    /// thinks less of us, the corporation's home and the nations it sways resent it and may sanction us, and an aggressive one may fund insurgents.
    /// </summary>
    public static void Nationalize(Simulation sim, int nation, int corp)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        var w = s.Corporations;
        var c = Get(s, corp)!;
        var n = s.Nation(nation);
        double value = NationalizeValue(sim, nation, corp);
        Meridian.Sim.Finance.Ledger.Post(n.Economy, "Nationalization", (value));
        c.Wealth -= value;
        var influence = c.Presence.Where(kv => kv.Key != nation).ToDictionary(kv => kv.Key, kv => kv.Value.Influence);
        c.Presence.Remove(nation);
        w.Concessions.RemoveAll(k => k.Corp == corp && s.Province(k.Province).Owner == nation);
        w.Captures.RemoveAll(k => k.Corp == corp && k.Nation == nation);
        Contractors.Withdraw(sim, corp, nation);
        int today = Today(s);
        w.Nationalizations.Add(new NationalizationState
        {
            Nation = nation, Corp = corp, Day = today, BanUntil = today + (int)(p.NationalizeBanYears * 365.25),
            ClimateUntil = today + (int)(p.NationalizeClimateYears * 365.25),
            InsurgentUntil = c.Personality == "aggressive" ? today + (int)(p.InsurgentYears * 365.25) : 0,
        });
        w.NationalizationsTotal++;
        AddRelation(p, c, nation, p.NationalizeRelation);
        foreach (var o in w.Corporations) if (o.Id != corp) AddRelation(p, o, nation, p.NationalizeAllRelation);
        if (w.Champions.TryGetValue(nation, out var ch) && ch == corp) w.Champions.Remove(nation);
        Log(sim, "nationalized", corp, nation, $"{n.Name} nationalizes {c.Name}'s local business and concessions ({value:0.##} bn).");
        if (c.Home == nation) return;
        // The corporation lobbies its home and the nations it sways against us.
        foreach (var (x, inf) in influence.OrderBy(kv => kv.Key))
        {
            if (!Alive(s, x)) continue;
            double v = x == c.Home ? p.NationalizeOpinion : p.NationalizeOpinion * inf / 100;
            if (Math.Abs(v) >= 1) Military.MilitaryActions.AddOrMerge(s, x, nation, "nationalized", v, p.PatronDecay);
        }
        if (Alive(s, c.Home) && !s.IsHuman(c.Home) && Military.Brakes.ImposeProblem(sim, c.Home, nation, "embargo") is null
            && s.Rng.Chance(Math.Min(p.NationalizeSanction, 2 * influence.GetValueOrDefault(c.Home) / 100 + 0.2)))
            Military.Brakes.Impose(sim, c.Home, nation, "embargo");
    }

    public static string? ContractProblem(Simulation sim, int nation, int corp)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        if (Basic(s, nation, corp) is { } b) return b;
        if (!Get(s, corp)!.Presence.ContainsKey(nation)) return "It does not operate here.";
        double cost = ContractCost(p, s, nation);
        if (s.Nation(nation).Economy.Treasury < cost) return $"Costs {cost:0.##} bn; the treasury is short.";
        return null;
    }

    /// <summary>A government contract: money to the corporation, which warms to us and lobbies abroad for us for a year.</summary>
    public static void Contract(Simulation sim, int nation, int corp)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        var c = Get(s, corp)!;
        double cost = ContractCost(p, s, nation);
        Meridian.Sim.Finance.Ledger.Post(s.Nation(nation).Economy, "Corporate actions", -(cost));
        c.Wealth += cost;
        var x = c.Presence[nation];
        x.PatronUntil = Math.Max(x.PatronUntil, Today(s) + (int)(p.PatronYears * 365.25));
        AddRelation(p, c, nation, p.ContractRelation);
        Log(sim, "contract", corp, nation, $"{s.Nation(nation).Name} awards {c.Name} a government contract ({cost:0.##} bn).");
    }

    public static string? ChampionProblem(Simulation sim, int nation, int corp)
    {
        var s = sim.State;
        if (corp == 0) return s.Corporations.Champions.ContainsKey(nation) ? null : "We have no national champion.";
        if (Basic(s, nation, corp) is { } b) return b;
        if (Get(s, corp)!.Home != nation) return "Only a corporation based here can be our champion.";
        if (s.Corporations.Champions.TryGetValue(nation, out var ch) && ch == corp) return "Already our national champion.";
        return null;
    }

    /// <summary>Backs a domestic corporation (0 = none) with a yearly subsidy: it grows abroad faster and projects our influence.</summary>
    public static void SetChampion(Simulation sim, int nation, int corp)
    {
        var s = sim.State;
        var w = s.Corporations;
        if (corp == 0)
        {
            if (w.Champions.Remove(nation, out var old) && Get(s, old) is { } oc)
                Log(sim, "champion_dropped", old, nation, $"{s.Nation(nation).Name} stops backing {oc.Name}.");
            return;
        }
        w.Champions[nation] = corp;
        var c = Get(s, corp)!;
        AddRelation(CorporationParams.For(sim.Content), c, nation, 20);
        Log(sim, "champion", corp, nation, $"{s.Nation(nation).Name} makes {c.Name} its national champion.");
    }

    /// <summary>Removes a corporation (merged or bankrupt), voiding its concessions, captures, cartels and champion status.</summary>
    public static void Remove(Simulation sim, CorporationState c, string outcome)
    {
        var s = sim.State;
        var w = s.Corporations;
        w.Corporations.Remove(c);
        w.Concessions.RemoveAll(k => k.Corp == c.Id);
        w.Captures.RemoveAll(k => k.Corp == c.Id);
        Contractors.Withdraw(sim, c.Id);
        foreach (var k in w.Cartels) k.Members.Remove(c.Id);
        w.Cartels.RemoveAll(k => k.Members.Count < 2);
        foreach (var n in w.Champions.Where(kv => kv.Value == c.Id).Select(kv => kv.Key).ToList()) w.Champions.Remove(n);
        w.Defunct.Add(new CorporationRecord { Name = c.Name, Sector = c.Sector, Home = c.Home, FoundedDay = c.FoundedDay, EndDay = Today(s), Outcome = outcome });
    }

    /// <summary>A fictional name for a new corporation, unique among the living and the dead.</summary>
    public static string NewName(Simulation sim, int sector)
    {
        var s = sim.State;
        var cat = CorporationCatalog.For(sim.Content);
        var suffixes = cat.NameSuffixes[cat.Sectors[sector].Id];
        for (int tries = 0; tries < 50; tries++)
        {
            string name = $"{cat.NamePrefixes[s.Rng.NextInt(cat.NamePrefixes.Count)]} {suffixes[s.Rng.NextInt(suffixes.Count)]}";
            if (!s.Corporations.Corporations.Any(c => c.Name == name) && !s.Corporations.Defunct.Any(c => c.Name == name)) return name;
        }
        return $"{cat.NamePrefixes[0]} {suffixes[0]} {s.Corporations.NextCorp}";
    }
}
