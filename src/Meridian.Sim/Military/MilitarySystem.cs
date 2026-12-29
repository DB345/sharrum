using Meridian.Sim.Diplomacy;
using Meridian.Sim.Politics;
using Meridian.Sim.Systems;

namespace Meridian.Sim.Military;

/// <summary>
/// Land, naval and air war: daily movement (fleets, armies, sea legs), sea battles, the air war, battles (hourly), occupation and attrition; monthly manpower, funding, reinforcement,
/// resistance, warscore, war exhaustion, reparations, cores, ship repair and blockades, air funding, repair and bombing.
/// </summary>
public sealed class MilitarySystem : IHourlySystem
{
    public string Name => "military";

    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    public bool HasActiveWork(Simulation sim) => sim.State.Military.Battles.Count > 0;

    public void OnHour(Simulation sim, int hour) => Combat.Hour(sim, hour);

    public void OnDay(Simulation sim)
    {
        var s = sim.State;
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            if (n.Military.Training.Count > 0) MilitaryActions.FinishTraining(sim, n);
            if (n.Military.Shipyard.Count > 0) Naval.FinishBuilds(sim, n);
            if (n.Military.Hangar.Count > 0) Air.FinishBuilds(sim, n);
        }
        Naval.MoveFleets(sim);
        Naval.Battles(sim);
        Move(sim);
        Air.Daily(sim);
        Combat.StartBattles(sim);
        Occupy(sim);
        SupplyLines.Daily(sim);
        Attrition(sim);
        s.Military.Offers.RemoveAll(o => o.ExpiresDay <= Today(s));
        foreach (var c in s.Military.Conflicts) if (c.OfferTo != 0 && c.OfferUntil <= Today(s)) { c.OfferTo = 0; c.RefusedDay = Today(s); }
    }

    private static void Move(Simulation sim)
    {
        var s = sim.State;
        foreach (var a in s.Military.Armies)
        {
            if (a.Path.Count == 0) continue;
            if (MilitaryActions.InBattle(s, a.Id)) continue;
            int next = a.Path[0];
            if (next < 0) { Sail(sim, a); continue; }
            if (!MilitaryModel.CanEnter(s, a.Owner, next)) { a.Path.Clear(); a.Progress = 0; continue; }
            a.Progress += MilitaryModel.SpeedKm(sim, a, next);
            if (a.Progress < MilitaryModel.StepKm(sim, a.Location, next)) continue;
            a.Location = next;
            a.Path.RemoveAt(0);
            a.Progress = 0;
            a.ArrivedDay = Today(s);
            if (a.Path.Count == 0) a.Retreating = false;
            MilitaryModel.Touch(s);
        }
    }

    /// <summary>
    /// A sea leg: the army boards if there are free transports, sails at transport speed through the leg's zones, and comes
    /// ashore at the end. An enemy fleet holding a zone on the way, with none of ours to contest it, sinks part of the army
    /// and sends the rest back to port.
    /// </summary>
    private static void Sail(Simulation sim, ArmyState a)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        int to = -a.Path[0];
        if (!a.AtSea)
        {
            if (Naval.FreeCapacity(sim, a.Owner) < a.Units.Count) return; // wait for transports
            a.AtSea = true;
            a.SeaRoute = Naval.LegZones(sim, a.Location, to);
            a.Progress = 0;
            MilitaryModel.Touch(s);
        }
        double total = MilitaryModel.StepKm(sim, a.Location, a.Path[0]);
        a.Progress += p.NavalTransportSpeedKm;
        int idx = a.SeaRoute.Count == 0 ? -1 : Math.Min(a.SeaRoute.Count - 1, (int)(a.Progress / Math.Max(1, total) * a.SeaRoute.Count));
        if (idx >= 0 && Naval.EnemyHolds(sim, a.Owner, a.SeaRoute[idx]))
        {
            var cat = MilitaryCatalog.For(sim.Content);
            var n = s.Nation(a.Owner);
            foreach (var u in a.Units)
            {
                double lost = u.Strength * p.NavalTransitLoss;
                u.Strength -= lost;
                n.Military.LossesThisMonth += lost * cat.Units[u.Type].Manpower;
            }
            a.Units.RemoveAll(u => u.Strength < p.MinUnitStrength);
            MilitaryActions.Log(sim, "intercepted", 0, a.Owner, $"{n.Adjective} troops are caught at sea in the {sim.Map.SeaZone(a.SeaRoute[idx]).Name} and turn back with heavy losses.");
            s.Military.Intercepted++;
            a.AtSea = false;
            a.SeaRoute.Clear();
            a.Path.Clear();
            a.Progress = 0;
            a.Objective = 0;
            MilitaryModel.Touch(s);
            return;
        }
        if (a.Progress < total) return;
        if (!MilitaryModel.CanEnter(s, a.Owner, to)) { a.AtSea = false; a.SeaRoute.Clear(); a.Path.Clear(); a.Progress = 0; MilitaryModel.Touch(s); return; }
        a.Location = to;
        a.Path.RemoveAt(0);
        a.Progress = 0;
        a.AtSea = false;
        a.SeaRoute.Clear();
        a.ArrivedDay = a.LandedDay = Today(s);
        if (a.Path.Count == 0) a.Retreating = false;
        s.Military.Landings++;
        MilitaryModel.Touch(s);
    }

    /// <summary>Armies standing in enemy-held provinces build control; at 100 the province changes hands.</summary>
    private static void Occupy(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        if (s.Military.Wars.Count == 0) return;
        var seen = new HashSet<int>();
        foreach (var a in s.Military.Armies.OrderBy(a => a.Id))
        {
            if (a.Retreating || a.Path.Count > 0 || a.Units.Count == 0) continue;
            int prov = a.Location;
            if (seen.Contains(prov)) continue;
            var pr = s.Province(prov);
            bool liberate = pr.Controller != pr.Owner && (pr.Owner == a.Owner || MilitaryModel.CoBelligerents(s, pr.Owner, a.Owner)) && MilitaryModel.AtWar(s, a.Owner, pr.Controller);
            if (!liberate && !MilitaryModel.HostileControl(s, a.Owner, prov)) continue;
            seen.Add(prov);
            var here = MilitaryModel.ArmiesIn(s, prov);
            if (here.Any(x => !x.Retreating && x.Units.Count > 0 && MilitaryModel.AtWar(s, x.Owner, a.Owner))) continue;
            if (MilitaryActions.InBattle(s, a.Id)) continue;
            double units = here.Where(x => !x.Retreating && x.Path.Count == 0 && (x.Owner == a.Owner || MilitaryModel.CoBelligerents(s, x.Owner, a.Owner))).Sum(x => x.Units.Sum(u => u.Strength));
            var def = sim.Map.Province(prov);
            double days = MilitaryModel.ControlDays(sim, prov);
            double rate = 100 / days * Math.Min(2, units / p.ControlUnitsRef);
            var g = MilitaryModel.General(s, a.General);
            if (g is not null) rate *= 1 + cat.Traits[g.Trait].Control;
            if (liberate) rate *= p.LiberateFactor;
            var occ = s.Military.Occupations.FirstOrDefault(o => o.Province == prov);
            if (occ is null) s.Military.Occupations.Add(occ = new OccupationState { Province = prov, Occupier = a.Owner });
            else if (occ.Occupier != a.Owner && !MilitaryModel.CoBelligerents(s, occ.Occupier, a.Owner)) { occ.Occupier = a.Owner; occ.Progress = 0; }
            occ.Progress += rate;
            if (occ.Progress < 100) continue;
            s.Military.Occupations.Remove(occ);
            int newController = pr.Owner == a.Owner || MilitaryModel.CoBelligerents(s, pr.Owner, a.Owner) ? pr.Owner : a.Owner;
            pr.Controller = newController;
            if (newController == pr.Owner) s.Military.Resistance.Remove(prov);
            MilitaryModel.Touch(s);
            s.EconomyRevision++;
            if (newController != pr.Owner && def.Id == s.Nation(pr.Owner).Capital)
                MilitaryActions.Log(sim, "occupied", newController, pr.Owner, $"{s.Nation(newController).Name} takes {s.Nation(pr.Owner).Name}'s capital, {def.Name}.");
        }
        // Control fades where nobody is building it any more.
        s.Military.Occupations.RemoveAll(o => !s.Military.Armies.Any(a => a.Location == o.Province && !a.Retreating && a.Path.Count == 0
            && (a.Owner == o.Occupier || MilitaryModel.CoBelligerents(s, a.Owner, o.Occupier))));
    }

    private static void Attrition(Simulation sim)
    {
        var s = sim.State;
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        foreach (var a in s.Military.Armies.ToList())
        {
            if (a.Units.Count == 0)
            {
                if (!MilitaryActions.InBattle(s, a.Id)) MilitaryActions.RemoveArmy(sim, a);
                continue;
            }
            if (a.AtSea) continue;
            var (rate, _) = MilitaryModel.Attrition(sim, a, a.Location);
            var n = s.Nation(a.Owner);
            bool inBattle = MilitaryActions.InBattle(s, a.Id);
            foreach (var u in a.Units)
            {
                var t = cat.Units[u.Type];
                if (rate > 0)
                {
                    double lost = u.Strength * rate / 100 / 30;
                    u.Strength -= lost;
                    n.Military.LossesThisMonth += lost * t.Manpower;
                }
                if (!inBattle)
                {
                    double max = MilitaryModel.MaxMorale(p, t, n, null);
                    u.Morale = Math.Min(max, u.Morale + p.MoraleRecovery * max);
                }
            }
            a.Units.RemoveAll(u => u.Strength < p.MinUnitStrength);
        }
    }

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        int today = Today(s);
        double world = 0, pop = 0;
        foreach (var n in s.Nations) if (n.Exists) { world += Math.Max(0, n.Economy.Gdp); pop += Math.Max(0, n.Economy.Population); }
        double worldPc = pop > 0 ? world / pop : 0;

        MilitaryActions.MergeWars(sim);
        Conflicts.Monthly(sim);
        Brakes.Monthly(sim);
        Naval.Monthly(sim);
        Air.Monthly(sim);
        WarDamage.Monthly(sim);

        // Upkeep per nation in one pass.
        var upkeep = new double[s.Nations.Count + 1];
        var units = new List<UnitState>[s.Nations.Count + 1];
        var supply = new Dictionary<UnitState, double>(ReferenceEqualityComparer.Instance);
        foreach (var a in s.Military.Armies)
        {
            if (a.Contractor != 0) continue; // the corporation pays and reinforces its own
            (units[a.Owner] ??= new List<UnitState>()).AddRange(a.Units);
            foreach (var u in a.Units) supply[u] = a.SupplyQuality;
        }
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            var m = n.Military;
            double ci = MilitaryModel.CostIndex(p, s, n, worldPc);
            m.ManpowerMax = Math.Max(0, n.Economy.Working) * p.ManpowerShare * Logistics.LogisticsSystem.ManpowerFactor(sim, n.Id);
            m.Manpower = Math.Min(m.ManpowerMax, m.Manpower + m.ManpowerMax / (p.ManpowerRegenYears * 12));
            double up = 0;
            if (units[n.Id] is { } list) foreach (var u in list) up += MilitaryModel.UnitUpkeep(p, cat.Units[u.Type], ci);
            foreach (var r in m.Training) up += MilitaryModel.UnitUpkeep(p, cat.Units[r.Type], ci);
            upkeep[n.Id] = up;
            if (m.DisarmedUntil > today) n.Economy.Military = Math.Min(n.Economy.Military, p.DisarmCap);
            m.Budget = MilitaryModel.LandBudget(p, n, ci);
            m.Upkeep = up;
            m.Funding = up > 0 ? Math.Min(1, m.Budget / up) : 1;

            // Reinforcement, paid in manpower and limited by funding.
            // Recruits reach the front only as well as the supply line carries them, and dilute the veterans.
            bool peace = !MilitaryModel.AtWar(s, n.Id);
            if (units[n.Id] is { } us)
            {
                foreach (var u in us)
                {
                    if (peace && m.Funding >= 1 && u.Experience < p.VetDrillCap) u.Experience = Math.Min(p.VetDrillCap, u.Experience + p.VetDrillMonth);
                    if (u.Strength >= 1) continue;
                    var t = cat.Units[u.Type];
                    double add = Math.Min(1 - u.Strength, p.ReinforceRate * m.Funding * supply[u]);
                    double men = add * t.Manpower;
                    if (men > m.Manpower) { add = m.Manpower / t.Manpower; men = m.Manpower; }
                    if (add <= 0) { if (m.Manpower <= 0) break; continue; }
                    // Rebuilding a formation needs vehicles from the depot.
                    double equipped = Logistics.LogisticsSystem.ReplaceLand(sim, n.Id, u.Type, add);
                    if (equipped < add) { add = equipped; men = add * t.Manpower; }
                    if (add <= 0) continue;
                    u.Experience *= u.Strength / (u.Strength + add);
                    u.Strength += add;
                    m.Manpower -= men;
                }
            }

            // War exhaustion.
            bool atWar = MilitaryModel.AtWar(s, n.Id);
            if (atWar)
            {
                double occupied = MilitaryModel.OccupiedShare(p, s, n.Id, c => MilitaryModel.AtWar(s, n.Id, c));
                double casualties = m.ManpowerMax > 0 ? p.ExhaustionLosses * m.LossesThisMonth / m.ManpowerMax : 0;
                double siege = p.NavalBlockadeExhaustion * m.Blockade + p.AirBombExhaustion * m.Bombed;
                m.WarExhaustion += p.ExhaustionMonth + casualties + p.ExhaustionOccupied * occupied + siege
                    + Logistics.LogisticsSystem.Exhaustion(sim, n, p.ExhaustionMonth, casualties, p.ExhaustionOccupied * occupied, siege);
            }
            else m.WarExhaustion -= p.ExhaustionDecay;
            m.WarExhaustion = Math.Clamp(m.WarExhaustion, 0, p.ExhaustionMax);
            m.ApprovalEffect = m.WarExhaustion * p.ExhaustionApproval;
            m.LossesTotal += m.LossesThisMonth;
            m.LossesThisMonth = 0;
        }

        // Warscore: occupation, battles and the war goal ticking.
        foreach (var w in s.Military.Wars)
        {
            if (MilitaryModel.GoalHeld(s, w)) w.TickScore = Math.Min(p.WarscoreTickMax, w.TickScore + p.WarscoreTick);
            else if (!MilitaryModel.HoldsAny(s, w)) w.TickScore = Math.Max(-p.WarscoreTickMax, w.TickScore - p.WarscoreDefenderTick);
            // Blockading the enemy leader's ports ticks warscore up; being blockaded ticks it down.
            double blk = s.Nation(w.DefenderLeader).Military.Blockade - s.Nation(w.AttackerLeader).Military.Blockade;
            w.BlockadeScore = Math.Clamp(w.BlockadeScore + p.NavalBlockadeWarscore * blk, -p.NavalBlockadeWarscoreMax, p.NavalBlockadeWarscoreMax);
            w.Warscore = MilitaryModel.Warscore(sim, w).Total;
        }

        Resistance(sim);

        WarAims.Monthly(sim);
        // Reparations.
        s.Military.Reparations.RemoveAll(r => r.UntilDay <= today || !s.Nation(r.From).Exists || !s.Nation(r.To).Exists);
        foreach (var r in s.Military.Reparations)
        {
            double amount = Math.Max(0, s.Nation(r.From).Economy.Gdp) * r.Share / 12;
            Meridian.Sim.Finance.Ledger.Post(s.Nation(r.From).Economy, "Reparations", -(amount));
            Meridian.Sim.Finance.Ledger.Post(s.Nation(r.To).Economy, "Reparations", (amount));
        }

        // Cores on conquered land.
        foreach (var c in s.Military.CoreClaims.ToList())
        {
            var pr = s.Province(c.Province);
            if (pr.Owner != c.Nation) { s.Military.CoreClaims.Remove(c); continue; }
            if (today - c.Day < p.CoreYears * 365.25) continue;
            if (!pr.Cores.Contains(c.Nation)) { pr.Cores.Add(c.Nation); pr.Cores.Sort(); }
            s.Military.CoreClaims.Remove(c);
        }

        FadeClaims(sim);

        // Generals retire.
        foreach (var g in s.Military.Generals.ToList())
        {
            if (today - g.HiredDay < p.GeneralCareerYears * 365.25 && s.Nation(g.Owner).Exists) continue;
            s.Military.Generals.Remove(g);
            foreach (var a in s.Military.Armies) if (a.General == g.Id) a.General = 0;
        }
        s.Military.Truces.RemoveAll(t => t.UntilDay <= today);
    }

    /// <summary>
    /// Old claims fade over generations: once the holder calls the land its own and it has settled down, a living nation that lost it lets
    /// go in time. Without this every conquest stayed disputed for ever and was usually taken back.
    /// </summary>
    public static void FadeClaims(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        double fade = 1 / (12 * p.CoreFadeYears);
        foreach (var pr in s.Provinces)
        {
            if (pr.Cores.Count < 2 || pr.Separatism >= p.CoreFadeSeparatism || !pr.Cores.Contains(pr.Owner)) continue;
            foreach (int c in pr.Cores.Where(c => c != pr.Owner && s.Nation(c).Exists).ToList())
            {
                if (!s.Rng.Chance(fade)) continue;
                pr.Cores.Remove(c);
                if (s.IsHuman(c) || s.IsHuman(pr.Owner))
                    MilitaryActions.Log(sim, "claim_faded", c, pr.Owner, $"{s.Nation(c).Name} no longer claims {sim.Map.Province(pr.Id).Name}. {s.Nation(pr.Owner).Name} has held it for generations.");
            }
        }
    }

    /// <summary>Occupied provinces resist: unrest grows unless troops hold them down, and a strong uprising frees the province.</summary>
    private static void Resistance(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        foreach (var pr in s.Provinces)
        {
            if (pr.Controller == pr.Owner)
            {
                if (s.Military.Resistance.TryGetValue(pr.Id, out var r0))
                {
                    if (r0 - p.ResistanceDecay <= 0) s.Military.Resistance.Remove(pr.Id);
                    else s.Military.Resistance[pr.Id] = r0 - p.ResistanceDecay;
                }
                continue;
            }
            var occ = s.Nation(pr.Controller);
            double troops = MilitaryModel.UnitsOf(s, pr.Controller, pr.Id);
            double r = s.Military.Resistance.TryGetValue(pr.Id, out var v) ? v : 0;
            r += p.ResistanceBase + (pr.Cores.Contains(pr.Controller) ? 0 : p.ResistanceNotCore) + p.ResistanceLegitimacy * (50 - occ.Politics.Legitimacy)
                 + p.ResistanceIdentity * pr.Identity - p.ResistanceRepression * troops;
            r = Math.Clamp(r, 0, p.ResistanceMax);
            if (r >= p.ResistanceRevolt && troops == 0 && MilitaryModel.AtWar(s, pr.Controller, pr.Owner))
            {
                MilitaryActions.Log(sim, "revolt", pr.Owner, pr.Controller, $"{sim.Map.Province(pr.Id).Name} rises against {occ.Adjective} occupation and returns to {s.Nation(pr.Owner).Name}.");
                pr.Controller = pr.Owner;
                s.Military.Occupations.RemoveAll(o => o.Province == pr.Id);
                MilitaryModel.Touch(s);
                r /= 2;
            }
            s.Military.Resistance[pr.Id] = r;
        }
    }
}
