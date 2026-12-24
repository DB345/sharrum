using System.Runtime.CompilerServices;
using Meridian.Sim.Core;
using Meridian.Sim.Economy;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Trade;

/// <summary>
/// The world market, cleared once a month for every good:
/// 1. capacity: deposits (extracted goods) or development (food, steel, aluminum, semiconductors), the latter
///    limited by last month's shortages of their inputs;
/// 2. demand: 1999 world demand split by user (sector output, military spending, households), scaled by each
///    nation's figures, efficiency gains, the energy transition and the price;
/// 3. price: moves toward the price that clears world supply and demand, within [floor, ceiling] x base;
/// 4. allocation: each nation serves itself first; surpluses go first to trade-agreement partners, then to the
///    open market, split by route cost (gravity), with shortages where supply runs out or no route exists;
/// 5. results: imports, exports, shortages, terms of trade, import costs, partners and chokepoint traffic;
/// 6. capacity responds to price (mines open or close; factories and farms expand or shrink).
/// Nations are processed in id order and goods in content order; nothing depends on dictionary order.
/// </summary>
public sealed class TradeModel
{
    private static readonly ConditionalWeakTable<Simulation, TradeModel> Cache = new();

    public static TradeModel For(Simulation sim)
    {
        lock (Cache)
        {
            var m = Cache.GetValue(sim, s => new TradeModel(s));
            if (m._n == sim.State.Nations.Count) return m;
            m = new TradeModel(sim);
            Cache.AddOrUpdate(sim, m);
            return m;
        }
    }

    /// <summary>Drops the cached buffers (a nation was added).</summary>
    public static void Invalidate(Simulation sim)
    {
        lock (Cache) Cache.Remove(sim);
    }

    private readonly int _n, _g, _u;
    private readonly double[] _supply, _demand, _own, _remS, _remN, _x, _f, _base, _inputDemand, _pairValue, _gravity, _transport;
    private bool[]? _embargo;
    /// <summary>Share of trade between a pair that blockades let through (null when nobody is blockaded).</summary>
    private double[]? _cut;
    private readonly List<(int E, int I, double R)> _req = new();
    private readonly double[] _reqTotal;
    private TradeRoutes? _gravityFor;

    private TradeModel(Simulation sim)
    {
        _n = sim.State.Nations.Count;
        var cat = GoodsCatalog.For(sim.Content);
        _g = cat.Count;
        _u = cat.UserCount;
        _supply = new double[_n * _g];
        _demand = new double[_n * _g];
        _base = new double[_n * _g];
        _inputDemand = new double[_n * _g];
        _own = new double[_n];
        _remS = new double[_n];
        _remN = new double[_n];
        _reqTotal = new double[_n];
        _x = new double[_u];
        _f = new double[_n * _n];
        _pairValue = new double[_n * _n];
        _gravity = new double[_n * _n];
        _transport = new double[_n * _n];
    }

    public static double YearsSince1999(GameDate d) => (d.Year - 1999) + (d.Month - 1) / 12.0 + (d.Day - 1) / 365.25;

    /// <summary>What a user index is worth for a nation (sector output, military spending or the household index for a good).</summary>
    public static void Users(NationEconomy e, GoodDef good, double[] x)
    {
        x[(int)GoodUser.Agriculture] = e.Agriculture;
        x[(int)GoodUser.Resources] = e.Resources;
        x[(int)GoodUser.Manufacturing] = e.Manufacturing;
        x[(int)GoodUser.Services] = e.Services;
        x[(int)GoodUser.Tech] = e.TechSector;
        x[(int)GoodUser.Military] = e.Gdp * e.Military;
        x[(int)GoodUser.Households] = e.Population / 1e6 * Math.Pow(Math.Max(e.GdpPerCapita, 1) / 1000, good.HouseholdIncomeElasticity);
        x[(int)GoodUser.Power] = 0; // from dispatch (NationEnergy.FuelBurn)
    }

    /// <summary>The development basis that goods made at home (not mined) are produced from.</summary>
    public static double ProductionBasis(NationEconomy e, GoodDef g)
    {
        double v = g.Source switch
        {
            GoodSource.Agriculture => e.Agriculture,
            GoodSource.Industry => e.Manufacturing,
            GoodSource.Tech => e.TechSector,
            _ => 0,
        };
        return v * Math.Exp(g.ProductionTilt * (1 - e.Modernization));
    }

    public static double EfficiencyFactor(GoodDef g, double years) => Math.Pow(1 - g.Efficiency, years);

    /// <summary>Demand change from the energy transition (progress 0..1 since the nation's 1999 techs; 1 in 1999).</summary>
    public static double TransitionFactor(GoodDef g, double progress) => Math.Max(0, 1 + g.Transition * progress);

    /// <summary>Base-price demand of a nation for a good, before input needs (units per year).</summary>
    public static double FinalDemand(TradeParams p, MarketState m, GoodDef g, NationState n, double years, double[] x)
    {
        var e = n.Economy;
        double w = m.FinalDemand1999[g.Index];
        if (w <= 0) return 0;
        Users(e, g, x);
        int users = x.Length;
        double share = 0;
        for (int u = 0; u < users; u++)
        {
            double b = m.UserTotals1999[g.Index * users + u];
            if (g.Demand[u] > 0 && b > 0) share += g.Demand[u] * x[u] / b;
        }
        double power = n.Energy.FuelBurn.Length > g.Index ? n.Energy.FuelBurn[g.Index] : 0;
        return w * share * EfficiencyFactor(g, years) * TechModel.Efficiency(n.Tech, g.Index) * TransitionFactor(g, TechModel.Transition(n.Tech)) + power;
    }

    /// <summary>Capacity of a nation for a good (units per year), before input shortages.</summary>
    public static double Capacity(Simulation sim, MarketState m, GoodDef g, NationState n, IReadOnlyList<int> provinces, double years)
    {
        if (g.Source == GoodSource.Deposits)
        {
            double c = 0;
            foreach (var id in provinces)
                foreach (var d in sim.State.Province(id).Deposits)
                    if (d.Good == g.Index) c += d.Capacity;
            return c;
        }
        double factor = n.Trade.CapacityFactor.Length > g.Index ? n.Trade.CapacityFactor[g.Index] : 1;
        return m.ProductionScale[g.Index] * ProductionBasis(n.Economy, g) * factor * EfficiencyFactor(g, years);
    }

    /// <summary>Share of a good's inputs a nation got last month (1 = all).</summary>
    public static double InputSatisfaction(GoodDef g, NationTrade t)
    {
        double s = 1;
        foreach (var (input, _) in g.Inputs)
            if (t.Shortage.Length > input) s = Math.Min(s, 1 - t.Shortage[input]);
        return s;
    }

    /// <summary>
    /// One month of long-run adaptation (log scale) at a price index: falls faster the nearer the price is to the
    /// ceiling once it passes the threshold, and creeps back toward 0 while the price is below the recovery level.
    /// </summary>
    public static double Adapt(TradeParams p, double adaptation, double priceIndex)
    {
        if (priceIndex > p.AdaptThreshold)
            return adaptation - p.AdaptRate * Math.Min(1, (priceIndex - p.AdaptThreshold) / (p.PriceCeiling - p.AdaptThreshold));
        if (priceIndex < p.AdaptRecoverBelow) return Math.Min(0, adaptation + p.AdaptRecoverRate);
        return adaptation;
    }

    /// <summary>Clears every market for one month and stores the results. With <paramref name="dynamics"/>, capacity then responds to prices.</summary>
    public void Clear(Simulation sim, bool dynamics)
    {
        var state = sim.State;
        var m = state.Market;
        var cat = GoodsCatalog.For(sim.Content);
        var p = TradeParams.For(sim.Content);
        var routes = TradeRoutes.For(sim);
        var ages = Ages.AgeCatalog.For(sim.Content);
        var owned = WorldSetup.ProvincesByOwner(state);
        double years = YearsSince1999(state.Clock.Date);
        m.PotentialFactor = TechHooks.DiscoveryFactor(p, years);
        int n = _n, G = _g, chokes = sim.Map.Chokepoints.Count;
        if (!ReferenceEquals(_gravityFor, routes)) BuildGravity(p, routes);

        var alive = new bool[n];
        for (int i = 0; i < n; i++)
        {
            var ns = state.Nations[i];
            alive[i] = ns.Exists && owned[i + 1].Count > 0;
            ns.Trade.Resize(G, _u, chokes);
        }
        var partners = AgreementLists(m, n, alive);
        // Common markets trade as if under an agreement; Council sanctions cut trade between the target and those who voted for them.
        foreach (var (x, y) in Diplomacy.DiplomacyModel.CommonMarketPairs(state))
        {
            if (x < 1 || y < 1 || x > n || y > n || !alive[x - 1] || !alive[y - 1]) continue;
            if (!partners[x - 1].Contains(y - 1)) partners[x - 1].Add(y - 1);
            if (!partners[y - 1].Contains(x - 1)) partners[y - 1].Add(x - 1);
        }
        foreach (var l in partners) l.Sort();
        var embargo = Diplomacy.DiplomacyModel.EmbargoPairs(state);
        if (embargo.Count == 0) _embargo = null;
        else
        {
            if (_embargo is null || _embargo.Length != n * n) _embargo = new bool[n * n];
            else Array.Clear(_embargo);
            foreach (var (x, y) in embargo)
            {
                if (x < 1 || y < 1 || x > n || y > n) continue;
                _embargo[(x - 1) * n + (y - 1)] = _embargo[(y - 1) * n + (x - 1)] = true;
            }
        }
        // Blockades: a blockaded nation's trade shrinks with the blockaded share of its ports, and routes through a chokepoint
        // held by an enemy fleet are closed.
        var mp = Military.MilitaryParams.For(sim.Content);
        var blockMasks = Military.Naval.ChokepointMasks(state);
        bool anyBlock = false;
        for (int i = 0; i < n && !anyBlock; i++) anyBlock = state.Nations[i].Military.Blockade > 0 || blockMasks[i] != 0;
        if (!anyBlock) _cut = null;
        else
        {
            if (_cut is null || _cut.Length != n * n) _cut = new double[n * n];
            for (int e = 0; e < n; e++)
            {
                double ce = 1 - mp.NavalBlockadeTradeCut * state.Nations[e].Military.Blockade;
                for (int i = 0; i < n; i++)
                {
                    double c = ce * (1 - mp.NavalBlockadeTradeCut * state.Nations[i].Military.Blockade);
                    int blocked = blockMasks[e] | blockMasks[i];
                    if (blocked != 0 && e != i && (routes.MaskBetween(e + 1, i + 1) & blocked) != 0) c = 0;
                    _cut[e * n + i] = c;
                }
            }
        }
        var rivals = new HashSet<int>[n];
        for (int i = 0; i < n; i++) rivals[i] = new HashSet<int>(state.Nations[i].Rivals);

        // 1-2. Capacity and base demand.
        Array.Clear(_inputDemand);
        for (int i = 0; i < n; i++)
        {
            if (!alive[i]) continue;
            var ns = state.Nations[i];
            foreach (var g in cat.Goods)
            {
                double cap = Capacity(sim, m, g, ns, owned[i + 1], years);
                if (state.Affairs.Governments.TryGetValue(ns.Id,out var industry))
                    cap *= 1 + industry.Capacity.GetValueOrDefault(g.Index);
                cap *= Industry.IndustryModel.TradeFactor(sim, ns.Id, g.Index);
                ns.Trade.Capacity[g.Index] = cap;
                double offered = cap * InputSatisfaction(g, ns.Trade);
                _supply[i * G + g.Index] = offered;
                _base[i * G + g.Index] = FinalDemand(p, m, g, ns, years, _x) * Ages.AgeRules.Demand(ages, ns, g.Index, state.Clock.Date.DayNumber);
                double used = offered * Math.Clamp(ns.Trade.Utilization[g.Index], 0, 1);
                foreach (var (input, amount) in g.Inputs) _inputDemand[i * G + input] += amount * used * TechModel.Efficiency(ns.Tech, input);
            }
        }

        // Resource concessions won in war: part of the loser's mines supplies the winner.
        foreach (var c in state.Military.Settlements)
        {
            if (c.Kind != "concession" || c.From > n || c.To > n || !alive[c.From - 1] || !alive[c.To - 1]) continue;
            double share = Military.WarAimParams.For(sim.Content).ConcessionShare;
            foreach (var g in cat.Goods)
            {
                if (g.Source != GoodSource.Deposits) continue;
                int f = (c.From - 1) * G + g.Index, t = (c.To - 1) * G + g.Index;
                double cap = share * state.Nations[c.From - 1].Trade.Capacity[g.Index], sup = share * _supply[f];
                state.Nations[c.From - 1].Trade.Capacity[g.Index] -= cap;
                state.Nations[c.To - 1].Trade.Capacity[g.Index] += cap;
                _supply[f] -= sup;
                _supply[t] += sup;
            }
        }

        // Emergency export controls affect only the exportable surplus. Governments
        // can cut civilian demand or draw a finite domestic stock (flows are annual).
        var events = state.Affairs.Active;
        var book = events.Count == 0 ? null : Affairs.PolicyBook.For(sim);
        int oilIndex=-1;
        double[]? replenishment=null;
        if(dynamics && state.Affairs.Governments.Values.Any(z=>z.StockOrder))
        {
            int oil=cat.IndexOf("oil");
            if(!events.Any(a=>a.Good==oil && a.Recovered==0))
            {
                oilIndex=oil;
                replenishment=new double[n];
                var policy=Affairs.PolicyBook.For(sim);
                // Order is in annual units. Limit the commitment at the price ceiling.
                double ceiling=cat.Goods[oil].BasePrice*p.PriceCeiling;
                foreach(var (id,ministry) in state.Affairs.Governments)
                {
                    if(!ministry.StockOrder || !alive[id-1])continue;
                    var buyer=state.Nation(id);
                    double need=buyer.Trade.Demand[oil];
                    double headroom=policy.ReserveMonths*need-state.Affairs.Reserves.GetValueOrDefault(id)*12;
                    if(headroom<=0){ministry.StockOrder=false;continue;}
                    replenishment[id-1]=Math.Min(Math.Min(headroom,need*policy.ReplenishRate),Math.Max(0,buyer.Economy.Treasury)*12/ceiling);
                }
            }
        }
        double[]? cuts = null;
        double[]? stocks = null;
        if (book != null)
        {
            cuts = new double[n*G];
            stocks = new double[n*G];
            foreach (var a in events)
            {
                var risk = book.Risks[a.Index];
                if (dynamics) {a.Withheld = 0; a.Cleared=true;}
                for (int i=0;i<n;i++)
                {
                    if(!alive[i]) continue;
                    int index=i*G+a.Good;
                    cuts[index]=Math.Max(cuts[index],Affairs.WorldMarkets.Fraction(a,risk,i+1,book,Cabinet.CabinetSystem.Month(state)));
                    if (a.Recovered!=0 || !a.Plans.TryGetValue(i+1,out string? plan)) continue;
                    if (plan=="ration") _base[index]*=1-book.RationRate;
                    if (plan=="release" && dynamics)
                        stocks[index]=Math.Min(state.Affairs.Reserves.GetValueOrDefault(i+1)*12,(_base[index]+_inputDemand[index])*book.ReleaseRate);
                }
            }
        }
        // 3. Prices.
        if (m.Adaptation.Length != G) m.Adaptation = new double[G];
        for (int gi = 0; gi < G; gi++)
        {
            var g = cat.Goods[gi];
            double s = 0, d0 = 0, di = 0;
            for (int i = 0; i < n; i++)
            {
                if (!alive[i]) continue;
                int index=i*G+gi;
                s += _supply[index];
                if (cuts!=null)
                {
                    double previous = m.Price[gi]>0 ? m.Price[gi]/g.BasePrice : 1;
                    double domestic = (_base[index]+_inputDemand[index])*Math.Pow(previous,-g.Elasticity)*Math.Exp(m.Adaptation[gi]);
                    s -= cuts[index]*Math.Max(0,_supply[index]-domestic);
                    s += stocks![index];
                }
                d0 += _base[i * G + gi];
                di += _inputDemand[i * G + gi];
            }
            double lo = g.BasePrice * p.PriceFloor, hi = g.BasePrice * p.PriceCeiling;
            if (dynamics && m.Price[gi] > 0) m.Adaptation[gi] = Adapt(p, m.Adaptation[gi], m.Price[gi] / g.BasePrice);
            double adapt = Math.Exp(m.Adaptation[gi]);
            d0 *= adapt;
            di *= adapt;
            // All demand (final and inputs) responds to price: users economise, recycle and substitute.
            double total = d0 + di + (gi==oilIndex ? replenishment!.Sum() : 0);
            double target = s <= 0 ? hi : total <= 0 ? lo : g.BasePrice * Math.Pow(total / s, 1 / g.Elasticity);
            target = Math.Clamp(target, lo, hi);
            double price = m.Price[gi] > 0 ? m.Price[gi] : g.BasePrice;
            price = Math.Clamp(price * Math.Pow(target / price, p.PriceAdjust), lo, hi);
            m.Price[gi] = price;
            double pf = Math.Pow(price / g.BasePrice, -g.Elasticity) * adapt;
            for (int i = 0; i < n; i++)
                _demand[i * G + gi] = alive[i] ? (_base[i * G + gi] + _inputDemand[i * G + gi]) * pf : 0;
        }

        // 4-5. Allocation and results.
        Array.Clear(_pairValue);
        var chokeValue = new double[n * chokes];
        Array.Clear(m.ChokepointTraffic);
        if (m.ChokepointTraffic.Length != chokes) m.ChokepointTraffic = new double[chokes];
        for (int i = 0; i < n; i++)
        {
            var t = state.Nations[i].Trade;
            t.ResourceOutput = t.ResourceSales = t.TermsOfTrade = t.ImportCosts = t.ExportValue = t.ImportValue = 0;
            t.ShortageStability = 0;
            Array.Clear(t.Penalty);
        }
        for (int gi = 0; gi < G; gi++)
        {
            var g = cat.Goods[gi];
            double price = m.Price[gi];
            Array.Clear(_f);
            for (int i = 0; i < n; i++)
            {
                var t = state.Nations[i].Trade;
                t.Imports[gi] = t.Exports[gi] = t.AgreementImports[gi] = 0;
                double s = _supply[i * G + gi], d = _demand[i * G + gi];
                if (cuts!=null)
                {
                    int index=i*G+gi;
                    double draw=Math.Min(d,stocks![index]);
                    stocks[index]=draw;
                    if (draw>0)
                    {
                        state.Affairs.Reserves[i+1]=Math.Max(0,state.Affairs.Reserves[i+1]-draw/12);
                        d-=draw;
                    }
                    double held=cuts[index]*Math.Max(0,s-d);
                    if (held>0)
                    {
                        s-=held;
                        _supply[index]=s;
                        if(dynamics) events.First(a=>a.Good==gi && Affairs.WorldMarkets.Fraction(a,book!.Risks[a.Index],i+1,book,Cabinet.CabinetSystem.Month(state))==cuts[index]).Withheld+=held;
                    }
                }
                if(gi==oilIndex)d+=replenishment![i];
                double own = Math.Min(s, d);
                _own[i] = own;
                _remS[i] = alive[i] ? s - own : 0;
                _remN[i] = alive[i] ? d - own : 0;
                // Stocks meet domestic demand without becoming new production or trade.
                t.Demand[gi] = _demand[i*G+gi];
            }
            // Serve contracted first refusal only after domestic demand. Preserve flow accounting and route restrictions.
            foreach (var k in state.Cabinet.Projects)
            {
                if (k.Good!=gi || !Cabinet.Ventures.Active(state,k)) continue;
                int e=k.Host-1, i=k.Sponsor-1, edge=e*n+i;
                var pr=state.Province(k.Province);
                if (pr.Controller!=k.Host || pr.Flooded || Military.MilitaryModel.AtWar(state,k.Host,k.Sponsor)
                    || _gravity[edge]<=0 || _embargo?[edge]==true || (_cut?[edge] ?? 1)<=0) continue;
                double cap=pr.Deposits.FirstOrDefault(d=>d.Good==gi)?.Capacity ?? 0;
                double f=Math.Min(Math.Min(_remS[e],_remN[i]),cap*k.Supply*(_cut?[edge] ?? 1));
                if (f<=0) continue;
                _f[edge]+=f;
                _remS[e]-=f;
                _remN[i]-=f;
                var ti=state.Nations[i].Trade;
                ti.Imports[gi]+=f;
                state.Nations[e].Trade.Exports[gi]+=f;
                ti.AgreementImports[gi]+=f;
                ti.ImportCosts+=f*price*(p.AgreementPremium+_transport[edge]*g.Bulk);
                k.Shipped+=f/12;
            }
            Allocate(state, partners, alive, p, g, price, agreementsOnly: true, useGravity: true);
            Allocate(state, partners, alive, p, g, price, agreementsOnly: false, useGravity: true);
            Allocate(state, partners, alive, p, g, price, agreementsOnly: false, useGravity: false);

            double supplyW = 0, demandW = 0, traded = 0, unmet = 0;
            for (int i = 0; i < n; i++)
            {
                var ns = state.Nations[i];
                var t = ns.Trade;
                if (!alive[i])
                {
                    t.Production[gi] = t.Shortage[gi] = t.RivalShare[gi] = t.TopSupplierShare[gi] = 0;
                    t.TopSupplier[gi] = 0;
                    t.Utilization[gi] = 1;
                    continue;
                }
                double s = _supply[i * G + gi], d = _demand[i * G + gi];
                double produced = _own[i] + t.Exports[gi];
                double consumed = _own[i] + t.Imports[gi];
                t.Production[gi] = produced;
                t.Utilization[gi] = s > 0 ? Math.Clamp(produced / s, 0, 1) : 1;
                double delivered = consumed + (stocks?[i*G+gi] ?? 0);
                if(gi==oilIndex && replenishment![i]>0)
                {
                    // Unfilled government bids never count as a civilian shortage.
                    double cargo=Math.Clamp(delivered-d,0,replenishment[i]);
                    if(cargo>0)
                    {
                        var government=state.Affairs.Get(ns.Id);
                        double next=state.Affairs.Reserves.GetValueOrDefault(ns.Id)+cargo/12;
                        state.Affairs.Reserves[ns.Id]=next;
                        government.StockInvoice+=cargo*price/12;
                        if(next*12>=d*Affairs.PolicyBook.For(sim).ReserveMonths)government.StockOrder=false;
                    }
                }
                double shortage = d > 1e-12 ? Math.Clamp((d - delivered) / d, 0, 1) : 0;
                t.Shortage[gi] = shortage;
                t.ExportValue += t.Exports[gi] * price;
                t.ImportValue += t.Imports[gi] * price;
                t.TermsOfTrade += (produced - consumed) * (price - g.BasePrice);
                if (g.Source == GoodSource.Deposits)
                {
                    t.ResourceOutput += produced * g.BasePrice;
                    t.ResourceSales += produced * price;
                }
                for (int u = 0; u < _u; u++) t.Penalty[u] += g.Shortage[u] * shortage;
                t.ShortageStability += g.Stability * shortage;
                supplyW += s; demandW += Math.Max(d,delivered); traded += t.Exports[gi]; unmet += Math.Max(0, d - delivered);

                // Suppliers of this nation's imports.
                int best = 0;
                double bestAmt = 0, rival = 0;
                for (int e = 0; e < n; e++)
                {
                    double f = _f[e * n + i];
                    if (f <= 0) continue;
                    if (f > bestAmt) { bestAmt = f; best = e + 1; }
                    if (rivals[i].Contains(e + 1)) rival += f;
                    double v = f * price;
                    _pairValue[e * n + i] += v;
                    int mask = routes.MaskBetween(e + 1, i + 1);
                    for (int c = 0; mask != 0 && c < chokes; c++, mask >>= 1)
                        if ((mask & 1) != 0)
                        {
                            m.ChokepointTraffic[c] += v;
                            chokeValue[i * chokes + c] += v;
                            chokeValue[e * chokes + c] += v;
                        }
                }
                t.TopSupplier[gi] = best;
                t.TopSupplierShare[gi] = d > 0 ? bestAmt / d : 0;
                t.RivalShare[gi] = d > 0 ? rival / d : 0;
            }
            m.Supply[gi] = supplyW;
            m.Demand[gi] = demandW;
            m.Traded[gi] = traded;
            m.Unmet[gi] = unmet;
        }

        for (int i = 0; i < n; i++)
        {
            var t = state.Nations[i].Trade;
            for (int u = 0; u < _u; u++) t.Penalty[u] = Math.Min(p.ShortagePenaltyMax, t.Penalty[u]);
            double total = t.ExportValue + t.ImportValue;
            for (int c = 0; c < chokes; c++) t.ChokepointExposure[c] = total > 0 ? Math.Min(1, chokeValue[i * chokes + c] / total) : 0;
            var list = new List<TradePartner>();
            for (int j = 0; j < n; j++)
            {
                if (j == i) continue;
                double ex = _pairValue[i * n + j], im = _pairValue[j * n + i];
                if (ex + im > 0) list.Add(new TradePartner { Nation = j + 1, Exports = ex, Imports = im });
            }
            list.Sort((a, b) => b.Total != a.Total ? b.Total.CompareTo(a.Total) : a.Nation.CompareTo(b.Nation));
            if (list.Count > p.PartnersKept) list.RemoveRange(p.PartnersKept, list.Count - p.PartnersKept);
            t.Partners = list;
        }

        if (dynamics) Respond(sim, cat, p, owned, alive);
    }

    private void BuildGravity(TradeParams p, TradeRoutes routes)
    {
        int n = _n;
        for (int e = 0; e < n; e++)
            for (int i = 0; i < n; i++)
            {
                double km = routes.Cost[e * n + i];
                bool ok = e != i && double.IsFinite(km);
                _gravity[e * n + i] = ok ? Math.Exp(-km / p.GravityKm) : 0;
                _transport[e * n + i] = ok ? km / 1000 * p.TransportPer1000Km : 0;
            }
        _gravityFor = routes;
    }

    private static List<int>[] AgreementLists(MarketState m, int n, bool[] alive)
    {
        var lists = new List<int>[n];
        for (int i = 0; i < n; i++) lists[i] = new List<int>();
        foreach (var a in m.Agreements)
        {
            if (a.A < 1 || a.B < 1 || a.A > n || a.B > n || !alive[a.A - 1] || !alive[a.B - 1]) continue;
            lists[a.A - 1].Add(a.B - 1);
            lists[a.B - 1].Add(a.A - 1);
        }
        foreach (var l in lists) l.Sort();
        return lists;
    }

    /// <summary>Iterative proportional allocation of remaining surpluses to remaining needs.</summary>
    private void Allocate(GameState state, List<int>[] partners, bool[] alive, TradeParams p, GoodDef g, double price, bool agreementsOnly, bool useGravity)
    {
        int n = _n, gi = g.Index;
        int rounds = useGravity ? p.AllocationRounds : 1;
        var exporters = new List<int>();
        for (int e = 0; e < n; e++) if (_remS[e] > 1e-12) exporters.Add(e);
        if (exporters.Count == 0) return;
        for (int round = 0; round < rounds; round++)
        {
            _req.Clear();
            Array.Clear(_reqTotal);
            for (int i = 0; i < n; i++)
            {
                if (_remN[i] <= 1e-12) continue;
                IReadOnlyList<int> cands = agreementsOnly ? partners[i] : exporters;
                // A closed route (enemy-held chokepoint) drops out and its trade diverts to open ones; a blockade cuts the volume a route
                // carries. Applying the cut as a weight only would cancel out for a nation whose every route is cut by its own blockade.
                double wsum = 0;
                foreach (var e in cands)
                {
                    double c = _cut is null ? 1 : _cut[e * n + i];
                    double gw = c > 0 ? _gravity[e * n + i] : 0;
                    if (_embargo is not null && _embargo[e * n + i]) continue;
                    if (_remS[e] > 1e-12 && gw > 0) wsum += _remS[e] * (useGravity ? gw : 1);
                }
                if (wsum <= 0) continue;
                foreach (var e in cands)
                {
                    double c = _cut is null ? 1 : _cut[e * n + i];
                    double gw = c > 0 ? _gravity[e * n + i] : 0;
                    if (_remS[e] <= 1e-12 || gw <= 0) continue;
                    if (_embargo is not null && _embargo[e * n + i]) continue;
                    double r = _remN[i] * _remS[e] * (useGravity ? gw : 1) / wsum * c;
                    _req.Add((e, i, r));
                    _reqTotal[e] += r;
                }
            }
            if (_req.Count == 0) return;
            var scale = new double[n];
            for (int e = 0; e < n; e++) scale[e] = _reqTotal[e] > 0 ? Math.Min(1, _remS[e] / _reqTotal[e]) : 0;
            foreach (var (e, i, r) in _req)
            {
                double f = r * scale[e];
                if (f <= 0) continue;
                _f[e * n + i] += f;
                _remS[e] -= f;
                _remN[i] -= f;
                var ti = state.Nations[i].Trade;
                var te = state.Nations[e].Trade;
                ti.Imports[gi] += f;
                te.Exports[gi] += f;
                if (agreementsOnly) ti.AgreementImports[gi] += f;
                double premium = agreementsOnly ? p.AgreementPremium : p.OpenMarketPremium;
                ti.ImportCosts += f * price * (premium + _transport[e * n + i] * g.Bulk);
            }
            for (int k = 0; k < n; k++)
            {
                if (_remS[k] < 1e-12) _remS[k] = 0;
                if (_remN[k] < 1e-12) _remN[k] = 0;
            }
        }
    }

    /// <summary>Capacity responds to prices: mines and factories expand when prices are above base and close when below.</summary>
    private static void Respond(Simulation sim, GoodsCatalog cat, TradeParams p, List<int>[] owned, bool[] alive)
    {
        var state = sim.State;
        var m = state.Market;
        var rate = new double[cat.Count];
        var open = new double[cat.Count];
        foreach (var g in cat.Goods)
        {
            double r = m.Price[g.Index] / g.BasePrice;
            if (r > 1 + p.ExpandThreshold)
            {
                rate[g.Index] = p.ExpandRate * (r - 1) / 12;
                open[g.Index] = p.OpenRate * (r - 1) / 12;
            }
            else if (r < 1 - p.ExpandThreshold)
                rate[g.Index] = -Math.Min(p.RetireMax, p.RetireRate * (1 - r)) / 12;
        }
        foreach (var ps in state.Provinces)
        {
            if (ps.Flooded || ps.Owner == 0 || ps.Deposits.Count == 0 || !alive[ps.Owner - 1]) continue;
            foreach (var d in ps.Deposits)
            {
                var def = cat.Deposit(ps.Id, d.Good);
                double potential = (def?.Potential ?? d.Capacity) * m.PotentialFactor * TechModel.Extraction(state.Nation(ps.Owner).Tech);
                double c = d.Capacity + d.Capacity * rate[d.Good] + (rate[d.Good] > 0 ? potential * open[d.Good] : 0);
                d.Capacity = Math.Clamp(c, 0, Math.Max(potential, 0));
            }
        }
        for (int i = 0; i < state.Nations.Count; i++)
        {
            if (!alive[i]) continue;
            var t = state.Nations[i].Trade;
            foreach (var g in cat.Goods)
                if (g.Source != GoodSource.Deposits)
                    t.CapacityFactor[g.Index] = Math.Clamp(t.CapacityFactor[g.Index] * (1 + rate[g.Index]), p.CapacityFactorMin, p.CapacityFactorMax);
        }
    }
}
