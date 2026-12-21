using Meridian.Sim.Affairs;
using Meridian.Sim.Cabinet;
using Meridian.Sim.Industry;
using Meridian.Sim.Military;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.Logistics;

/// <summary>
/// Military logistics with real inventories, run monthly after the military system and daily for battles:
/// 1. tally the force: equipment at full strength (durables) and wartime use (consumables);
/// 2. requirements: consumables for the stock period; durables as a depot reserve plus what depleted formations need;
/// 3. procurement: part of military spending buys the largest shortfalls, limited by the linked industry's output
///    at the current mobilization level (or bought abroad at a premium without domestic industry);
/// 4. consumption: training at peace, campaign use at war by posture, battle use daily, convoy losses at sea,
///    and replacements drawn by reinforcement and air repair;
/// 5. the existing store ratios (<see cref="Governance.Factor"/>) are set from inventories, so combat reads actual stocks;
/// 6. mobilization (manpower, output drag, reservist pay), the war-exhaustion breakdown and war sustainability for the AI.
/// </summary>
public sealed class LogisticsSystem : ISimSystem
{
    /// <summary>The part of logistics that must settle before GDP and the budget (registered before the economy).</summary>
    public sealed class Mobilizing : ISimSystem
    {
        public string Name => "mobilization";
        public void OnMonth(Simulation sim) => Prepare(sim);
    }

    public string Name => "logistics";

    public static bool Active(Simulation sim) => LogisticsCatalog.For(sim.Content).Present;

    public static NationLogistics? Get(Simulation sim, int nation)
        => sim.State.Logistics.Nations.TryGetValue(nation, out var l) ? l : null;

    public static void Initialize(Simulation sim)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        if (!cat.Present) return;
        foreach (var n in sim.State.Nations)
            if (n.Exists && !sim.State.Logistics.Nations.ContainsKey(n.Id)) Setup(sim, cat, n.Id);
    }

    private static NationLogistics Setup(Simulation sim, LogisticsCatalog cat, int nation)
    {
        var l = new NationLogistics();
        var (toe, burn, need) = Tally(sim, cat, nation);
        Requirements(cat, l, toe, burn, need);
        for (int k = 0; k < LogisticsCatalog.Kinds; k++) l.Inventory[k] = l.Requirement[k] * cat.Rules.StartStock;
        sim.State.Logistics.Nations[nation] = l;
        return l;
    }

    /// <summary>Equipment at full strength (durables), wartime use per month (consumables) and replacements depleted formations need.</summary>
    public static (double[] Toe, double[] Burn, double[] Need) Tally(Simulation sim, LogisticsCatalog cat, int nation)
    {
        var s = sim.State;
        var toe = new double[LogisticsCatalog.Kinds];
        var burn = new double[LogisticsCatalog.Kinds];
        var need = new double[LogisticsCatalog.Kinds];
        foreach (var a in s.Military.Armies)
        {
            if (a.Owner != nation) continue;
            foreach (var u in a.Units)
            {
                var use = cat.Land[u.Type];
                for (int k = 0; k < LogisticsCatalog.Kinds; k++)
                {
                    if (cat.Supplies[k].Durable) { toe[k] += use[k]; need[k] += use[k] * Math.Max(0, 1 - u.Strength); }
                    else burn[k] += use[k];
                }
            }
        }
        foreach (var w in s.Military.AirWings)
        {
            if (w.Owner != nation) continue;
            var use = cat.Air[w.Type];
            for (int k = 0; k < LogisticsCatalog.Kinds; k++)
            {
                if (cat.Supplies[k].Durable) { toe[k] += use[k] * w.Size; need[k] += use[k] * w.Size * Math.Max(0, 1 - w.Strength); }
                else burn[k] += use[k] * w.Size;
            }
        }
        foreach (var f in s.Military.Fleets)
        {
            if (f.Owner != nation) continue;
            foreach (var sh in f.Ships)
                for (int k = 0; k < LogisticsCatalog.Kinds; k++)
                    if (!cat.Supplies[k].Durable) burn[k] += cat.Naval[sh.Type][k];
        }
        return (toe, burn, need);
    }

    private static void Requirements(LogisticsCatalog cat, NationLogistics l, double[] toe, double[] burn, double[] need)
    {
        for (int k = 0; k < LogisticsCatalog.Kinds; k++)
        {
            l.Burn[k] = burn[k];
            l.Requirement[k] = cat.Supplies[k].Durable ? toe[k] * cat.Rules.ReserveShare + need[k] : burn[k] * cat.Rules.StockMonths;
        }
    }

    /// <summary>Store ratio (0..1) of one kind: inventory against requirement; no requirement counts as full.</summary>
    public static double Ratio(NationLogistics l, int k) => l.Requirement[k] > 1e-9 ? Math.Clamp(l.Inventory[k] / l.Requirement[k], 0, 1) : 1;

    private static void Sync(Simulation sim, int nation, NationLogistics l)
    {
        var m = sim.State.Affairs.Get(nation);
        for (int k = 0; k < LogisticsCatalog.Kinds && k < m.Stores.Length; k++)
        {
            double r = Ratio(l, k);
            m.Change[k] = r - m.Stores[k];
            m.Stores[k] = r;
        }
    }

    public void OnMonth(Simulation sim)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        if (!cat.Present) return;
        var s = sim.State;
        var icat = IndustryCatalog.For(sim.Content);
        foreach (var n in s.Nations)
        {
            if (!n.Exists) { s.Logistics.Nations.Remove(n.Id); continue; }
            var l = Get(sim, n.Id) ?? Setup(sim, cat, n.Id);
            var (toe, burn, need) = Tally(sim, cat, n.Id);
            Requirements(cat, l, toe, burn, need);
            Array.Clear(l.Produced);
            Procure(sim, cat, icat, n, l);
            Consume(sim, cat, n, l);
            Sustain(sim, cat, n, l);
            Sync(sim, n.Id, l);
            Array.Clear(l.Used);
            Array.Clear(l.Sunk);
            if (!s.IsHuman(n.Id)) Ai(sim, cat, n, l);
        }
        s.Logistics.Revision++;
    }

    /// <summary>Units of a kind the linked industry can deliver to the military this month at the current mobilization level.</summary>
    public static double IndustryLimit(Simulation sim, LogisticsCatalog cat, IndustryCatalog icat, int nation, int kind, int level)
    {
        if (!icat.Present || !sim.State.Industry.Nations.TryGetValue(nation, out var ni)) return double.PositiveInfinity;
        double output = 0;
        for (int i = 0; i < icat.Count; i++)
            if (icat.Industries[i].Equipment == kind) output += ni.Lines[i].Capacity * ni.Lines[i].Availability;
        return output * cat.Rules.MilitaryIndustryShare[Math.Clamp(level, 0, 2)] / 12 / cat.Supplies[kind].Price;
    }

    private static void Procure(Simulation sim, LogisticsCatalog cat, IndustryCatalog icat, NationState n, NationLogistics l)
    {
        var r = cat.Rules;
        var m = sim.State.Affairs.Get(n.Id);
        var mil = n.Military;
        // Mobilized nations move more of the military budget into consumables.
        double pool = Math.Max(0, n.Economy.SpendMilitary) * r.ProcurementShare * r.ProcurementSurge[Math.Clamp(l.Level, 0, 2)];
        var want = new double[LogisticsCatalog.Kinds];
        double total = 0;
        for (int k = 0; k < LogisticsCatalog.Kinds; k++)
        {
            var kind = cat.Supplies[k];
            double funding = kind.Budget switch
            {
                "land" => mil.Funding,
                "air" => mil.AirFunding,
                "air_navy" => (mil.AirFunding + mil.NavyFunding) / 2,
                _ => (mil.Funding + mil.AirFunding + mil.NavyFunding) / 3,
            };
            double units = Math.Max(0, l.Requirement[k] - l.Inventory[k]);
            double weight = m.Priority == k ? 1 + r.PriorityShare * (LogisticsCatalog.Kinds - 1) : m.Priority >= 0 ? 1 - r.PriorityShare : 1;
            want[k] = units * kind.Price * Math.Clamp(funding, 0, 1) * weight;
            total += want[k];
        }
        double spent = 0;
        for (int k = 0; k < LogisticsCatalog.Kinds; k++)
        {
            if (want[k] <= 0) continue;
            var kind = cat.Supplies[k];
            double money = total > pool ? pool * want[k] / total : want[k];
            double domestic = IndustryLimit(sim, cat, icat, n.Id, k, l.Level);
            double units = Math.Min(money / kind.Price, domestic);
            double cost = units * kind.Price;
            // Without enough domestic industry, the rest is bought abroad at a premium.
            double abroad = Math.Max(0, money - cost) / (kind.Price * (1 + r.StockPremium));
            units += abroad;
            cost += abroad * kind.Price * (1 + r.StockPremium);
            units = Math.Min(units, Math.Max(0, l.Requirement[k] - l.Inventory[k]));
            l.Inventory[k] += units;
            l.Produced[k] = units;
            spent += Math.Min(cost, money);
        }
        l.Procurement = spent;
    }

    private static void Consume(Simulation sim, LogisticsCatalog cat, NationState n, NationLogistics l)
    {
        var r = cat.Rules;
        bool war = MilitaryModel.AtWar(sim.State, n.Id);
        int posture = sim.State.Affairs.Get(n.Id).Posture;
        var active = war ? OperationalBurn(sim, cat, n.Id) : l.Burn;
        double rate = war ? 1 + posture * r.PostureUse : r.TrainingUse;
        for (int k = 0; k < LogisticsCatalog.Kinds; k++)
        {
            if (cat.Supplies[k].Durable) continue;
            double use = Math.Min(l.Inventory[k], active[k] * rate);
            l.Inventory[k] -= use;
            l.Used[k] += use;
        }
    }

    /// <summary>Before GDP and the budget: mobilization drag and reservist pay for the month.</summary>
    public static void Prepare(Simulation sim)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        if (!cat.Present) return;
        foreach (var (id, l) in sim.State.Logistics.Nations)
        {
            var n = sim.State.Nation(id);
            if (n.Exists) Mobilize(sim, cat, n, l);
        }
    }

    private static void Mobilize(Simulation sim, LogisticsCatalog cat, NationState n, NationLogistics l)
    {
        var r = cat.Rules;
        double drag = r.MobilizationDrag[l.Level];
        if (l.DemobilizeLeft > 0)
        {
            // Demobilizing forces return to work gradually; the drag of the previous level fades.
            drag += (r.MobilizationDrag[Math.Min(2, l.Level + 1)] - drag) * l.DemobilizeLeft / Math.Max(1, r.DemobilizeMonths);
            l.DemobilizeLeft--;
        }
        l.Drag = drag;
        l.MobilizationCost = n.Economy.Gdp * r.MobilizationCost[l.Level] / 12;
        n.Economy.MobilizationDrag = drag;
        n.Economy.SpendMobilization = l.MobilizationCost;
    }

    /// <summary>Months each limit allows at current burn; sustainability is the shortest, scaled so that twice the AI threshold counts as safe.</summary>
    public static (double Value, string Limit, double Months) Sustainability(Simulation sim, LogisticsCatalog cat, NationState n, NationLogistics l)
    {
        var r = cat.Rules;
        var e = n.Economy;
        var mp = MilitaryParams.For(sim.Content);
        var ep = Economy.EconomyParams.For(sim.Content);
        var limits = new List<(string, double)>();
        int posture = sim.State.Affairs.Get(n.Id).Posture;
        var capacity = Capacity(sim, cat, n, l);
        var active = MilitaryModel.AtWar(sim.State, n.Id) ? OperationalBurn(sim, cat, n.Id) : l.Burn;
        for (int k = 0; k < LogisticsCatalog.Kinds; k++)
        {
            if (cat.Supplies[k].Durable || l.Burn[k] <= 1e-9) continue;
            double perMonth = active[k] * (1 + posture * r.PostureUse);
            // What the nation can buy each month at its current budget and industry, not last month's top-up: a full depot buys nothing.
            double production = Math.Max(l.Produced[k], capacity[k]);
            double net = perMonth - production;
            limits.Add((cat.Supplies[k].Name, net > 1e-9 ? l.Inventory[k] / net : 120));
        }
        // A defaulter already has its spending cut (and so its supplies); otherwise count the borrowing room left, with an emergency floor.
        if (e.Balance < 0 && e.Gdp > 0 && e.DefaultMonthsLeft == 0)
            limits.Add(("Treasury", (Math.Max(r.EmergencyBorrowing * e.Gdp, ep.DefaultDebtRatio * e.Gdp - e.Debt) + e.Treasury) / -e.Balance));
        double gain = l.Exhaustion.Sum();
        if (gain > 1e-9) limits.Add(("War exhaustion", Math.Max(0, (mp.ExhaustionMax - n.Military.WarExhaustion) / gain)));
        if (n.Military.ManpowerMax > 0 && n.Military.Manpower < 0.1 * n.Military.ManpowerMax) limits.Add(("Manpower", 12 * n.Military.Manpower / (0.1 * n.Military.ManpowerMax)));
        if (limits.Count == 0) return (1, "", 120);
        var (name, months) = limits.OrderBy(x => x.Item2).ThenBy(x => x.Item1, StringComparer.Ordinal).First();
        return (Math.Clamp(months / (2 * r.AiUnsustainableMonths), 0, 1), name, months);
    }

    /// <summary>
    /// Wartime monthly use of consumables by what the forces are doing: armies on the move, in battle or outside home territory,
    /// air wings flying missions and fleets at sea or away from home use the full rate; forces held in reserve use
    /// <c>warReserveUse</c> of it. Battle days add their own use on top.
    /// </summary>
    public static double[] OperationalBurn(Simulation sim, LogisticsCatalog cat, int nation)
    {
        var s = sim.State;
        double reserve = cat.Rules.WarReserveUse;
        var burn = new double[LogisticsCatalog.Kinds];
        void Add(double[] use, double mult)
        {
            for (int k = 0; k < LogisticsCatalog.Kinds; k++)
                if (!cat.Supplies[k].Durable) burn[k] += use[k] * mult;
        }
        foreach (var a in s.Military.Armies)
        {
            if (a.Owner != nation || a.Units.Count == 0) continue;
            bool active = a.Path.Count > 0 || a.AtSea || a.Retreating || s.Province(a.Location).Owner != nation || MilitaryActions.InBattle(s, a.Id);
            foreach (var u in a.Units) Add(cat.Land[u.Type], active ? 1 : reserve);
        }
        foreach (var w in s.Military.AirWings)
            if (w.Owner == nation) Add(cat.Air[w.Type], (w.Mission != "none" ? 1 : reserve) * w.Size);
        int home = 0;
        foreach (var f in s.Military.Fleets)
        {
            if (f.Owner != nation) continue;
            if (home == 0) home = Naval.HomeZone(sim, s.Nation(nation));
            bool active = f.Path.Count > 0 || f.Retreating || f.Location != home;
            foreach (var sh in f.Ships) Add(cat.Naval[sh.Type], active ? 1 : reserve);
        }
        return burn;
    }

    /// <summary>
    /// Monthly purchasing capacity for each consumable: the procurement pool shared by the value of wartime use, bought at home up to
    /// the industry limit and abroad at a premium beyond it. Uses the same funding weights as procurement, without the depot cap.
    /// </summary>
    public static double[] Capacity(Simulation sim, LogisticsCatalog cat, NationState n, NationLogistics l)
    {
        var r = cat.Rules;
        var icat = IndustryCatalog.For(sim.Content);
        var mil = n.Military;
        var cap = new double[LogisticsCatalog.Kinds];
        // Mobilized nations move more of the military budget into consumables.
        double pool = Math.Max(0, n.Economy.SpendMilitary) * r.ProcurementShare * r.ProcurementSurge[Math.Clamp(l.Level, 0, 2)];
        var want = new double[LogisticsCatalog.Kinds];
        double total = 0;
        for (int k = 0; k < LogisticsCatalog.Kinds; k++)
        {
            var kind = cat.Supplies[k];
            if (kind.Durable) continue;
            double funding = kind.Budget switch
            {
                "land" => mil.Funding,
                "air" => mil.AirFunding,
                "air_navy" => (mil.AirFunding + mil.NavyFunding) / 2,
                _ => (mil.Funding + mil.AirFunding + mil.NavyFunding) / 3,
            };
            want[k] = l.Burn[k] * kind.Price * Math.Clamp(funding, 0, 1);
            total += want[k];
        }
        if (total <= 1e-12 || pool <= 0) return cap;
        for (int k = 0; k < LogisticsCatalog.Kinds; k++)
        {
            if (want[k] <= 0) continue;
            var kind = cat.Supplies[k];
            double money = pool * want[k] / total;
            double domestic = Math.Min(money / kind.Price, IndustryLimit(sim, cat, icat, n.Id, k, l.Level));
            cap[k] = domestic + Math.Max(0, money - domestic * kind.Price) / (kind.Price * (1 + r.StockPremium));
        }
        return cap;
    }

    private static void Sustain(Simulation sim, LogisticsCatalog cat, NationState n, NationLogistics l)
    {
        bool war = MilitaryModel.AtWar(sim.State, n.Id);
        if (war && l.PreWarGdp <= 0)
        {
            l.PreWarGdp = n.Economy.Gdp;
            l.PreWarIndustry = sim.State.Industry.Nations.TryGetValue(n.Id, out var ni) ? ni.Lines.Sum(x => x.Capacity) : 0;
            l.PreWarProvinces = sim.State.Provinces.Count(p => p.Owner == n.Id);
        }
        else if (!war) { l.PreWarGdp = 0; l.PreWarIndustry = 0; l.PreWarProvinces = 0; }
        if (!war) { Array.Clear(l.Exhaustion); l.Sustainability = 1; l.Limit = ""; l.PeaceMonths++; return; }
        l.PeaceMonths = 0;
        (l.Sustainability, l.Limit, _) = Sustainability(sim, cat, n, l);
    }

    /// <summary>
    /// Called by the military system with the existing exhaustion causes (duration, casualties, occupation, blockade and bombing).
    /// Adds economic damage, destroyed industry and lost territory, and keeps the breakdown for the player and the AI.
    /// </summary>
    public static double Exhaustion(Simulation sim, NationState n, double duration, double casualties, double occupation, double blockade)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        var l = Get(sim, n.Id);
        if (!cat.Present || l == null) return 0;
        var r = cat.Rules;
        double economy = l.PreWarGdp > 0 ? r.ExhaustionEconomy * Math.Max(0, 1 - n.Economy.Gdp / l.PreWarGdp) : 0;
        double industry = 0;
        if (l.PreWarIndustry > 0 && sim.State.Industry.Nations.TryGetValue(n.Id, out var ni))
            industry = r.ExhaustionIndustry * Math.Max(0, 1 - ni.Lines.Sum(x => x.Capacity) / l.PreWarIndustry);
        double territory = l.PreWarProvinces > 0
            ? r.ExhaustionTerritory * Math.Max(0, 1 - (double)sim.State.Provinces.Count(p => p.Owner == n.Id) / l.PreWarProvinces) / 12 : 0;
        l.Exhaustion = [duration, casualties, occupation, blockade, economy, industry, territory];
        return economy + industry + territory;
    }

    public static readonly string[] ExhaustionCauses = ["Duration", "Casualties", "Occupation", "Blockade and bombing", "Economic damage", "Destroyed industry", "Lost territory"];

    /// <summary>Manpower multiplier for the mobilization level.</summary>
    public static double ManpowerFactor(Simulation sim, int nation)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        var l = Get(sim, nation);
        return !cat.Present || l == null ? 1 : cat.Rules.ManpowerFactor[l.Level];
    }

    /// <summary>Share of an equipment industry diverted from civilian use at the current mobilization level.</summary>
    public static double CivilianConversion(Simulation sim, int nation)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        var l = Get(sim, nation);
        return !cat.Present || l == null ? 0 : cat.Rules.CivilianConversion[l.Level];
    }

    /// <summary>Reinforcement of a land unit: limited by the armour depot, which it draws down. Returns the strength actually added.</summary>
    public static double ReplaceLand(Simulation sim, int nation, int unitType, double add)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        var l = Get(sim, nation);
        if (!cat.Present || l == null || add <= 0) return add;
        double per = cat.Land[unitType][LogisticsCatalog.Armour];
        return Draw(l, LogisticsCatalog.Armour, per, add);
    }

    /// <summary>Repair of an air wing: limited by spare airframes, which it draws down.</summary>
    public static double ReplaceAir(Simulation sim, AirWingState w, double add)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        var l = Get(sim, w.Owner);
        if (!cat.Present || l == null || add <= 0) return add;
        double per = cat.Air[w.Type][LogisticsCatalog.Aircraft] * w.Size;
        return Draw(l, LogisticsCatalog.Aircraft, per, add);
    }

    private static double Draw(NationLogistics l, int k, double perStrength, double add)
    {
        if (perStrength <= 0) return add;
        double units = Math.Min(l.Inventory[k], perStrength * add);
        l.Inventory[k] -= units;
        l.Used[k] += units;
        return units / perStrength;
    }

    /// <summary>One day of battle: every engaged formation uses ammunition, fuel and missiles. Store ratios update at once.</summary>
    public void OnDay(Simulation sim)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        var s = sim.State;
        if (!cat.Present || s.Military.Battles.Count == 0 && !s.Military.Armies.Any(a => a.SupplyRaided.Count > 0)) return;
        var touched = new SortedSet<int>();
        foreach (var b in s.Military.Battles)
            foreach (int id in b.Attackers.Concat(b.Defenders))
            {
                if (MilitaryModel.Army(s, id) is not { } a || Get(sim, a.Owner) is not { } l) continue;
                foreach (var u in a.Units)
                    for (int k = 0; k < LogisticsCatalog.Kinds; k++)
                    {
                        if (cat.Supplies[k].Durable) continue;
                        double use = Math.Min(l.Inventory[k], cat.Land[u.Type][k] * cat.Rules.BattleUse);
                        l.Inventory[k] -= use;
                        l.Used[k] += use;
                    }
                touched.Add(a.Owner);
            }
        // Cargo sunk on raided sea legs of supply lines.
        foreach (var a in s.Military.Armies)
        {
            if (a.SupplyRaided.Count == 0 || Get(sim, a.Owner) is not { } l) continue;
            int sea = a.SupplyRaided.Count(i => i < a.SupplyRoute.Count && a.SupplyRoute[i] < 0);
            if (sea == 0) continue;
            foreach (var u in a.Units)
                for (int k = 0; k < LogisticsCatalog.Kinds; k++)
                {
                    if (cat.Supplies[k].Durable) continue;
                    double lost = Math.Min(l.Inventory[k], cat.Land[u.Type][k] / 30 * cat.Rules.ConvoyLoss * sea);
                    l.Inventory[k] -= lost;
                    l.Sunk[k] += lost;
                }
            touched.Add(a.Owner);
        }
        foreach (int id in touched) Sync(sim, id, Get(sim, id)!);
    }

    /// <summary>Sea lift: how many army units a nation can supply across the sea (merchant fleet, ports and naval transports).</summary>
    public static double Lift(Simulation sim, int nation)
    {
        var cat = LogisticsCatalog.For(sim.Content);
        var r = cat.Rules;
        var s = sim.State;
        int ports = s.Affairs.Districts.Count(x => x.Owner == nation && x.Kind == "port" && x.Completion <= Governance.Month(s));
        return r.MerchantLift * Math.Max(0, s.Nation(nation).Economy.Gdp) + r.PortLift * ports + r.TransportLift * Math.Max(0, Naval.Capacity(sim, nation));
    }

    /// <summary>Supply quality multiplier for formations supplied across the sea when demand exceeds lift.</summary>
    public static double OverseasFactor(LogisticsRules r, double lift, double demand)
        => demand <= lift || demand <= 0 ? 1 : 1 - r.OverseasPenalty * (1 - lift / demand);

    private static void Ai(Simulation sim, LogisticsCatalog cat, NationState n, NationLogistics l)
    {
        var r = cat.Rules;
        var s = sim.State;
        bool war = MilitaryModel.AtWar(s, n.Id);
        int target = l.Level;
        if (war)
        {
            // Full mobilization only when clearly losing: every war opens slightly negative, and full mobilization costs output.
            bool losing = s.Military.Wars.Any(w => w.Involves(n.Id) && MilitaryModel.WarscoreFor(w, w.Side(n.Id) > 0 ? w.AttackerLeader : w.DefenderLeader) < -r.AiMobilizeWarscore);
            target = losing && n.Military.WarExhaustion < r.AiMobilizeExhaustion && l.Sustainability > r.AiPeaceSustainability ? Mobilization.Full : Math.Max(target, Mobilization.Partial);
        }
        else if (l.PeaceMonths >= r.AiDemobilizeMonths) target = Mobilization.Peace;
        if (target != l.Level)
        {
            var cmd = new MobilizeCommand { Nation = n.Id, Level = target };
            if (cmd.Validate(sim) == null)
            {
                cmd.Apply(sim);
                sim.Ai.Record(n.Id, "logistics", Mobilization.Names[target], war ? "War footing" : "Peace restored", new Utility(1));
            }
        }
        if (!war || l.Sustainability >= r.AiPeaceSustainability) return;
        // An unsustainable war: leaders seek a white peace the enemy accepts; junior partners leave.
        // A fresh war is fought for a few months before supply alone decides it: a side with empty depots fights on short supply
        // and loses battles, rather than walking away with a white peace before a shot is fired.
        int today = s.Clock.Date.DayNumber;
        foreach (var w in s.Military.Wars.Where(w => w.Involves(n.Id)).OrderBy(w => w.Id).ToList())
        {
            if (today - w.StartDay < r.AiPeaceGraceMonths * 30) continue;
            // Short supply weakens armies and so raises losses and exhaustion; it ends a war only once that exhaustion is felt.
            if (n.Military.WarExhaustion < r.AiSupplyPeaceExhaustion) continue;
            int leader = w.Side(n.Id) > 0 ? w.AttackerLeader : w.DefenderLeader;
            int enemy = w.Side(n.Id) > 0 ? w.DefenderLeader : w.AttackerLeader;
            if (leader != n.Id)
            {
                if (!s.IsHuman(leader)) { MilitaryActions.SeparatePeace(sim, w, n.Id); Log(sim, n, l, "Separate peace"); }
                continue;
            }
            var mp = MilitaryParams.For(sim.Content);
            double ws = MilitaryModel.WarscoreFor(w, n.Id);
            if (ws > mp.WhitePeaceWarscore || s.IsHuman(enemy)) continue;
            var terms = new List<PeaceTerm> { new() { Kind = "white" } };
            if (MilitaryModel.PeaceAcceptance(sim, w, n.Id, terms).Accept)
            {
                MilitaryActions.MakePeace(sim, w, n.Id, terms);
                Log(sim, n, l, "White peace");
                continue;
            }
            if (ws >= 0) continue;
            // Losing and unable to go on: accept what the winner would demand.
            var demands = MilitaryAiSystem.Demands(sim, w, enemy, -ws + mp.PeaceExhaustionWeight * n.Military.WarExhaustion);
            if (demands.Count == 0) continue;
            MilitaryActions.MakePeace(sim, w, enemy, demands);
            Log(sim, n, l, "Accepted terms");
        }
    }

    private static void Log(Simulation sim, NationState n, NationLogistics l, string action)
    {
        sim.Ai.Record(n.Id, "logistics", action, $"War unsustainable: {l.Limit} ({l.Sustainability:P0})", new Utility(1 - l.Sustainability));
        CabinetSystem.Log(sim, n.Id, "War", action, $"The war effort could not be sustained: {l.Limit}.");
    }
}
