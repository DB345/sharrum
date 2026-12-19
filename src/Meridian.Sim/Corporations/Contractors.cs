using Meridian.Sim.World;
using Meridian.Sim.Military;

namespace Meridian.Sim.Corporations;

/// <summary>
/// Corporate soldiers, monthly after the corporate effects:
/// - Guards: where a corporation's PMCs protect its concessions, a small contractor army stands at the largest one. It fights for the
///   host when attacked but takes no orders, and leaves when the PMCs do, when the concession is lost or the corporation is nationalized.
/// - Hires: a government can hire a security (defence) corporation's contractors. They are veterans, cost a monthly fee instead of
///   manpower and upkeep, are reinforced by the corporation and leave when the fee goes unpaid or the contract is ended.
/// - Client states: rarely, a corporation that has captured a failed state takes it over outright. It installs a government, garrisons
///   the capital and draws tribute; the world condemns the client and the corporation's home. It ends only once the garrison falls or,
///   after some years, the state recovers enough to break free.
/// </summary>
public static class Contractors
{
    public const string SecuritySector = "defense";

    public static bool Security(Simulation sim, CorporationState c) => CorporationCatalog.For(sim.Content).Sectors[c.Sector].Id == SecuritySector;

    public static double Fee(CorporationParams p, int units) => p.ContractorFee * units;

    public static ContractorHire? HireOf(GameState s, int nation, int corp) => s.Corporations.Hires.FirstOrDefault(h => h.Nation == nation && h.Corp == corp);

    public static string? HireProblem(Simulation sim, int nation, int corp, int units, bool byConcession = false)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        if (!Corp.Alive(s, nation)) return "No such nation.";
        var c = Corp.Get(s, corp);
        if (c is null) return "No such corporation.";
        if (!Security(sim, c)) return "Only security corporations field soldiers.";
        if (units < 1 || units > p.ContractorMaxUnits) return $"Hire 1 to {p.ContractorMaxUnits} units.";
        if (HireOf(s, nation, corp) is not null) return "Already under contract.";
        if (Corp.Banned(s, nation, corp)) return "We nationalized it: it will not work for us.";
        if (c.Wealth < p.ContractorMinWealth) return "Too small to field an army.";
        if (Corp.Relation(p, c, nation) < p.ContractorMinRelation) return "It will not work for us.";
        if (c.Home != nation && MilitaryModel.AtWar(s, nation, c.Home)) return "We are at war with its home.";
        if (byConcession) return BestDeposit(sim, nation).Province == 0 ? "No free resource deposit." : null;
        if (s.Nation(nation).Economy.Treasury < 3 * Fee(p, units)) return "We cannot pay three months in advance.";
        return null;
    }

    /// <summary>Contractors arrive at the capital, veterans already; the first month is paid now.</summary>
    public static void Hire(Simulation sim, int nation, int corp, int units, bool byConcession = false)
    {
        var s = sim.State;
        var p = CorporationParams.For(sim.Content);
        var c = Corp.Get(s, corp)!;
        var n = s.Nation(nation);
        int at = n.Capital > 0 && s.Province(n.Capital).Owner == nation ? n.Capital : s.Provinces.First(x => x.Owner == nation).Id;
        var deposit = byConcession ? BestDeposit(sim, nation) : default;
        if (byConcession && deposit.Province == 0) throw new InvalidOperationException("No free resource deposit.");
        var a = Field(sim, c, nation, at, units, guard: false);
        double fee = Fee(p, units);
        var hire = new ContractorHire { Nation = nation, Corp = corp, Army = a.Id, Units = units, SinceDay = Corp.Today(s), Fee = fee };
        s.Corporations.Hires.Add(hire);
        s.Corporations.HiresTotal++;
        if (byConcession) Grant(sim, p, hire, c, deposit);
        else Pay(n, c, fee);
        Corp.AddRelation(p, c, nation, 5);
        Corp.Log(sim, "hire", corp, nation, $"{n.Name} hires {units} units of {c.Name} contractors ({fee:0.##} bn a month).");
    }

    public static string? EndProblem(Simulation sim, int nation, int corp)
        => HireOf(sim.State, nation, corp) is null ? "No contract." : null;

    public static void End(Simulation sim, int nation, int corp, string why = "")
    {
        var s = sim.State;
        var h = HireOf(s, nation, corp);
        if (h is null) return;
        s.Corporations.Hires.Remove(h);
        if (MilitaryModel.Army(s, h.Army) is { } a) MilitaryActions.RemoveArmy(sim, a);
        var c = Corp.Get(s, corp);
        if (c is not null) Corp.Log(sim, "hire_ended", corp, nation, $"{c.Name}'s contractors leave {s.Nation(nation).Name}{why}.");
    }

    /// <summary>Takes every contractor of the corporation out of a nation (0 = everywhere): nationalized, bankrupt or merged away.</summary>
    public static void Withdraw(Simulation sim, int corp, int nation = 0)
    {
        var s = sim.State;
        s.Corporations.Hires.RemoveAll(h => h.Corp == corp && (nation == 0 || h.Nation == nation));
        foreach (var a in s.Military.Armies.Where(a => a.Contractor == corp && (nation == 0 || a.Owner == nation)).ToList()) MilitaryActions.RemoveArmy(sim, a);
    }

    public static void Monthly(Simulation sim)
    {
        var s = sim.State;
        if (s.Corporations.Corporations.Count == 0) return;
        var p = CorporationParams.For(sim.Content);
        Hires(sim, p);
        Guards(sim, p);
        Clients(sim, p);
        Reinforce(sim, p);
        Ai(sim, p);
    }

    internal static (int Province, int Good, double Capacity) BestDeposit(Simulation sim, int nation)
    {
        var p = CorporationParams.For(sim.Content);
        return Corp.OpenDeposits(sim, nation, includeUndeveloped: true)
            .OrderByDescending(d => Corp.ConcessionIncome(p, sim.State, d.Good, d.Capacity))
            .ThenBy(d => d.Province).ThenBy(d => d.Good)
            .FirstOrDefault();
    }

    // Payment in kind needs no bid. The current month uses the first installment immediately.
    private static void Grant(Simulation sim, CorporationParams p, ContractorHire h, CorporationState c, (int Province, int Good, double Capacity) deposit)
    {
        var s = sim.State;
        var n = s.Nation(h.Nation);
        var site = s.Province(deposit.Province).Deposits.First(d => d.Good == deposit.Good);
        if (site.Capacity == 0)
        {
            site.Capacity = deposit.Capacity;
            s.EconomyRevision++;
        }
        s.Corporations.Concessions.Add(new ConcessionState
        {
            Nation = n.Id, Corp = c.Id, Province = deposit.Province, Good = deposit.Good, SinceDay = Corp.Today(s)
        });
        s.Corporations.ConcessionsAwarded++;
        c.Presence.TryAdd(n.Id, new PresenceState { Share = p.EntryShare });
        h.CreditMonths = p.ContractorConcessionMonths - 1;
        n.Politics.Legitimacy = Math.Max(0, n.Politics.Legitimacy - p.ContractorConcessionLegitimacyLoss);
        var good = Trade.GoodsCatalog.For(sim.Content).Goods[deposit.Good].Name;
        Corp.Log(sim, "concession", c.Id, n.Id, $"{n.Name} grants {c.Name} {good} rights in {sim.Map.Province(deposit.Province).Name} for {p.ContractorConcessionMonths} months of contractor service.");
    }

    private static void Pay(NationState n, CorporationState c, double fee)
    {
        Meridian.Sim.Finance.Ledger.Post(n.Economy, "Military contractors", -(fee));
        c.Wealth += fee;
    }

    private static ArmyState Field(Simulation sim, CorporationState c, int owner, int province, int units, bool guard)
    {
        var p = CorporationParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var n = sim.State.Nation(owner);
        var a = MilitaryActions.NewArmy(sim, owner, province);
        a.Name = guard ? $"{c.Name} security" : $"{c.Name} contractors";
        a.Contractor = c.Id;
        a.Guard = guard;
        int mech = cat.Unit("mechanized"), sf = cat.Unit("special_forces");
        for (int i = 0; i < units; i++)
        {
            var u = MilitaryActions.NewUnit(sim, n, i % 3 == 2 ? sf : mech);
            u.Experience = p.ContractorExperience;
            a.Units.Add(u);
        }
        return a;
    }

    /// <summary>Fees each month; unpaid or wiped out, the contract ends.</summary>
    private static void Hires(Simulation sim, CorporationParams p)
    {
        var s = sim.State;
        foreach (var h in s.Corporations.Hires.ToList())
        {
            var c = Corp.Get(s, h.Corp);
            var n = s.Nation(h.Nation);
            var a = MilitaryModel.Army(s, h.Army);
            if (c is null || !n.Exists) { s.Corporations.Hires.Remove(h); if (a is not null) MilitaryActions.RemoveArmy(sim, a); continue; }
            if (a is null || a.Units.Count == 0) { End(sim, h.Nation, h.Corp, ": the unit was destroyed"); continue; }
            if (h.CreditMonths > 0) h.CreditMonths--;
            else if (n.Economy.Treasury >= h.Fee) Pay(n, c, h.Fee);
            else if (BestDeposit(sim, n.Id) is { Province: > 0 } deposit) Grant(sim, p, h, c, deposit);
            else End(sim, h.Nation, h.Corp, ": the fee went unpaid");
        }
    }

    /// <summary>A guard post at the largest concession wherever the corporation's PMCs are out.</summary>
    private static void Guards(Simulation sim, CorporationParams p)
    {
        var s = sim.State;
        var w = s.Corporations;
        var want = new Dictionary<(int Corp, int Nation), (int Province, int Units)>();
        foreach (var c in w.Corporations)
            foreach (var (n, x) in c.Presence)
            {
                if (!x.Pmc || c.Wealth < p.ContractorMinWealth) continue;
                var ks = w.Concessions.Where(k => k.Corp == c.Id && s.Province(k.Province).Owner == n && s.Province(k.Province).Controller == n).ToList();
                if (ks.Count == 0) continue;
                int prov = ks.OrderByDescending(k => s.Province(k.Province).Deposits.FirstOrDefault(d => d.Good == k.Good)?.Capacity ?? 0).ThenBy(k => k.Province).First().Province;
                want[(c.Id, n)] = (prov, Math.Min(p.ContractorGuardMax, 1 + ks.Count / 2));
            }
        // Client garrisons hold the capital.
        foreach (var k in w.Captures.Where(k => k.Client))
        {
            var n = s.Nation(k.Nation);
            if (n.Capital > 0 && s.Province(n.Capital).Owner == n.Id) want[(k.Corp, k.Nation)] = (n.Capital, p.ClientGarrison);
        }
        var have = new HashSet<(int, int)>();
        foreach (var a in s.Military.Armies.Where(a => a.Guard).ToList())
        {
            var key = (a.Contractor, a.Owner);
            if (!want.TryGetValue(key, out var post) || have.Contains(key) || s.Province(a.Location).Owner != a.Owner && !MilitaryActions.InBattle(s, a.Id))
            {
                if (!MilitaryActions.InBattle(s, a.Id)) MilitaryActions.RemoveArmy(sim, a);
                continue;
            }
            have.Add(key);
        }
        foreach (var ((corp, n), (prov, units)) in want.OrderBy(kv => kv.Key.Corp).ThenBy(kv => kv.Key.Nation))
        {
            if (have.Contains((corp, n))) continue;
            // Client garrisons are placed by the takeover; one destroyed is not replaced, and the client state falls (see Clients).
            if (w.Captures.Any(k => k.Client && k.Corp == corp && k.Nation == n)) continue;
            Field(sim, Corp.Get(s, corp)!, n, prov, units, guard: true);
        }
    }

    /// <summary>Corporations reinforce their own soldiers, paying nothing in the host's manpower.</summary>
    private static void Reinforce(Simulation sim, CorporationParams p)
    {
        foreach (var a in sim.State.Military.Armies)
        {
            if (a.Contractor == 0) continue;
            foreach (var u in a.Units)
            {
                if (u.Strength >= 1) continue;
                double add = Math.Min(1 - u.Strength, p.ContractorReinforce);
                u.Experience = Math.Max(p.ContractorExperience * 0.8, u.Experience * u.Strength / (u.Strength + add));
                u.Strength += add;
            }
        }
    }

    /// <summary>Takeovers of failed states, tribute from clients, and their fall.</summary>
    private static void Clients(Simulation sim, CorporationParams p)
    {
        var s = sim.State;
        var w = s.Corporations;
        int today = Corp.Today(s);
        foreach (var k in w.Captures.ToList())
        {
            var c = Corp.Get(s, k.Corp);
            var n = s.Nation(k.Nation);
            if (c is null || !n.Exists) continue;
            if (k.Client)
            {
                // The garrison is gone: the installed government falls with it.
                if (!s.Military.Armies.Any(a => a.Guard && a.Contractor == c.Id && a.Owner == n.Id && n.Capital == a.Location))
                {
                    w.Captures.Remove(k);
                    Withdraw(sim, c.Id, n.Id);
                    Corp.Log(sim, "client_ended", c.Id, n.Id, $"{c.Name}'s garrison in {n.Name} is gone, and its government falls.");
                    continue;
                }
                double tribute = p.ClientTribute * Math.Max(0, n.Economy.Gdp) / 12;
                Meridian.Sim.Finance.Ledger.Post(n.Economy, "Military contractors", -(tribute));
                c.Wealth += tribute;
                continue;
            }
            if (n.Economy.Stability >= p.ClientStability || n.Politics.Legitimacy >= p.ClientLegitimacy || c.Wealth < p.ClientWealth) continue;
            if (n.Capital <= 0 || s.Province(n.Capital).Owner != n.Id || s.Province(n.Capital).Controller != n.Id) continue;
            if (!s.Rng.Chance(p.ClientChance)) continue;
            Install(sim, p, k, c, n);
        }
    }

    /// <summary>The takeover: a new government, a garrison, and the world's anger.</summary>
    public static void Install(Simulation sim, CorporationParams p, CaptureState k, CorporationState c, NationState n)
    {
        var s = sim.State;
        var w = s.Corporations;
        k.Client = true;
        k.ClientSinceDay = Corp.Today(s);
        w.ClientsTotal++;
        n.Politics.Legitimacy = p.ClientInstallLegitimacy;
        n.Economy.Stability = Math.Min(3, n.Economy.Stability + p.ClientStabilityBoost);
        Field(sim, c, n.Id, n.Capital, p.ClientGarrison, guard: true);
        foreach (var o in s.Nations)
        {
            if (!o.Exists || o.Id == n.Id || o.Id == c.Home) continue;
            MilitaryActions.AddOrMerge(s, o.Id, n.Id, "corporate_client", p.ClientOpinion, 0.5);
            MilitaryActions.AddOrMerge(s, o.Id, c.Home, "corporate_client_home", p.ClientHomeOpinion, 0.5);
            Corp.AddRelation(p, c, o.Id, p.ClientRelation);
        }
        Corp.Log(sim, "client", c.Id, n.Id, $"{c.Name} takes over failed {n.Name}: its contractors hold the capital and its chosen government rules.");
    }

    /// <summary>The release rule for client states: not before some years have passed.</summary>
    public static bool HeldAsClient(GameState s, CorporationParams p, CaptureState k)
        => k.Client && Corp.Today(s) - k.ClientSinceDay < p.ClientMinYears * 365;

    /// <summary>AI governments at war and outgunned hire contractors; at peace they let them go.</summary>
    private static void Ai(Simulation sim, CorporationParams p)
    {
        var s = sim.State;
        var w = s.Corporations;
        var power = new double[s.Nations.Count + 1];
        foreach (var a in s.Military.Armies) power[a.Owner] += MilitaryModel.ArmyPower(sim, a);
        foreach (var n in s.Nations)
        {
            if (!n.Exists || s.IsHuman(n.Id)) continue;
            var mine = w.Hires.Where(h => h.Nation == n.Id).ToList();
            bool atWar = MilitaryModel.AtWar(s, n.Id);
            foreach (var h in mine)
                if (!atWar) End(sim, n.Id, h.Corp, ": the war is over");
            if (!atWar || mine.Count > 0) continue;
            double enemy = 0;
            for (int o = 1; o < power.Length; o++) if (o != n.Id && MilitaryModel.AtWar(s, n.Id, o)) enemy += power[o];
            if (enemy <= 0 || power[n.Id] >= p.AiHirePower * enemy) continue;
            int units = p.AiHireUnits;
            bool byConcession = n.Economy.Treasury < Fee(p, units) * p.AiHireMonths;
            var corp = w.Corporations.Where(c => HireProblem(sim, n.Id, c.Id, units, byConcession) is null)
                .OrderByDescending(c => Corp.Relation(p, c, n.Id)).ThenByDescending(c => c.Wealth).ThenBy(c => c.Id).FirstOrDefault();
            if (corp is not null) Hire(sim, n.Id, corp.Id, units, byConcession);
        }
    }
}
