using Meridian.Sim.Map;

namespace Meridian.Sim.Military;

/// <summary>
/// Battles: armies of nations at war that share a province fight. Each hour both sides deal strength and morale damage
/// from the units in their frontage (backline units add fire and take half damage), scaled by technology, the general,
/// supply, terrain (only the side that came in suffers the defender's terrain) and a dice roll renewed every few hours.
/// A side whose morale breaks retreats; the winner gains battle warscore.
/// </summary>
public static partial class Combat
{
    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    private static bool Fighting(ArmyState a) => !a.Retreating && !a.AtSea && a.Units.Count > 0;

    /// <summary>Starts battles where hostile armies meet, and adds newcomers to battles already under way.</summary>
    public static void StartBattles(Simulation sim)
    {
        var s = sim.State;
        var w = s.Military;
        if (w.Wars.Count == 0) return;
        var byProvince = new SortedDictionary<int, List<ArmyState>>();
        foreach (var a in w.Armies)
        {
            if (!Fighting(a)) continue;
            if (!byProvince.TryGetValue(a.Location, out var l)) byProvince[a.Location] = l = new List<ArmyState>();
            l.Add(a);
        }
        foreach (var (prov, armies) in byProvince)
        {
            if (armies.Count < 2) continue;
            var existing = w.Battles.FirstOrDefault(b => b.Province == prov);
            if (existing is not null)
            {
                var war = MilitaryModel.War(s, existing.War);
                if (war is null) continue;
                int atkSide = existing.AttackerIsWarAttacker ? 1 : -1;
                foreach (var a in armies)
                {
                    if (existing.Attackers.Contains(a.Id) || existing.Defenders.Contains(a.Id) || MilitaryActions.InBattle(s, a.Id)) continue;
                    int side = war.Side(a.Owner);
                    if (side == atkSide) existing.Attackers.Add(a.Id);
                    else if (side == -atkSide) existing.Defenders.Add(a.Id);
                }
                continue;
            }
            // The first hostile pair decides the war; armies arrived earliest defend.
            WarState? wr = null;
            foreach (var x in armies)
            {
                foreach (var y in armies)
                    if (x.Owner < y.Owner && MilitaryModel.AtWar(s, x.Owner, y.Owner)) { wr = MilitaryModel.WarBetween(s, x.Owner, y.Owner); break; }
                if (wr is not null) break;
            }
            if (wr is null) continue;
            var inWar = armies.Where(a => wr.Side(a.Owner) != 0 && !MilitaryActions.InBattle(s, a.Id)).OrderBy(a => a.ArrivedDay).ThenBy(a => a.Id).ToList();
            if (inWar.Select(a => wr.Side(a.Owner)).Distinct().Count() < 2) continue;
            int controllerSide = wr.Side(s.Province(prov).Controller);
            var first = inWar[0];
            int defSide = controllerSide != 0 && inWar.Any(a => wr.Side(a.Owner) == controllerSide && a.ArrivedDay == first.ArrivedDay)
                ? controllerSide : wr.Side(first.Owner);
            var b = new BattleState
            {
                Id = w.NextBattle++, Province = prov, War = wr.Id, StartDay = Today(s), AttackerIsWarAttacker = defSide == -1,
                Attackers = inWar.Where(a => wr.Side(a.Owner) == -defSide).Select(a => a.Id).ToList(),
                Defenders = inWar.Where(a => wr.Side(a.Owner) == defSide).Select(a => a.Id).ToList(),
            };
            foreach (var a in inWar) { a.Path.Clear(); a.Progress = 0; }
            b.AttackerUnits = b.Attackers.Sum(id => MilitaryModel.Army(s, id)!.Units.Count);
            b.DefenderUnits = b.Defenders.Sum(id => MilitaryModel.Army(s, id)!.Units.Count);
            w.Battles.Add(b);
            MilitaryModel.Touch(s);
        }
    }

    private sealed class SideView
    {
        public readonly List<(ArmyState Army, UnitState Unit)> Front = new();
        public readonly List<(ArmyState Army, UnitState Unit)> Back = new();
        public readonly List<(ArmyState Army, UnitState Unit)> Reserve = new();
        public double Power;
        public double Defense;
        public double Guard = 1;
        public int Units;
        public double Morale, MaxMorale;
        /// <summary>What each factor of <see cref="WarAnalysis"/> did to this side's power.</summary>
        public readonly double[] Factors = { 1, 1, 1, 1, 1, 1 };
    }

    private static SideView View(Simulation sim, List<ArmyState> armies, bool cameIn, int province, int dice)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var tc = Technology.TechCatalog.For(sim.Content);
        var s = sim.State;
        var def = sim.Map.Province(province);
        var terrain = cat.Terrain[(int)def.Terrain];
        bool rough = terrain.Defense >= 0.15;
        int width = Math.Max(2, (int)Math.Round(p.WidthBase * terrain.Width));
        var v = new SideView();
        // Best general on the side leads.
        GeneralState? g = null;
        foreach (var a in armies)
        {
            var x = MilitaryModel.General(s, a.General);
            if (x is not null && (g is null || x.Attack + x.Defense > g.Attack + g.Defense)) g = x;
        }
        var trait = g is null ? null : cat.Traits[g.Trait];
        var all = new List<(ArmyState A, UnitState U, double Atk, double Def)>();
        foreach (var a in armies)
        {
            var n = s.Nation(a.Owner);
            foreach (var u in a.Units)
            {
                var t = cat.Units[u.Type];
                double q = MilitaryModel.Quality(cat, p, tc, t, n) * (1 + p.VetCombatBonus * u.Experience);
                double atk = t.Attack * q * u.Strength * (1 + (rough ? t.RoughTerrain : 0));
                all.Add((a, u, atk, t.Defense * q));
                v.Morale += u.Morale;
                v.MaxMorale += MilitaryModel.MaxMorale(p, t, n, trait);
            }
        }
        v.Units = all.Count;
        double defSum = 0;
        foreach (var x in all.Where(x => !cat.Units[x.U.Type].Backline).OrderByDescending(x => x.Atk).ThenBy(x => x.U.Id))
        {
            if (v.Front.Count < width) { v.Front.Add((x.A, x.U)); v.Power += x.Atk; defSum += x.Def; }
            else v.Reserve.Add((x.A, x.U));
        }
        foreach (var x in all.Where(x => cat.Units[x.U.Type].Backline))
        {
            v.Back.Add((x.A, x.U));
            v.Power += x.Atk;
            if (v.Front.Count == 0) defSum += x.Def;
        }
        int defCount = v.Front.Count > 0 ? v.Front.Count : v.Back.Count;
        v.Defense = Math.Max(0.1, defCount > 0 ? defSum / defCount : 0.1);
        v.Factors[0] = Math.Max(1, v.Units);
        if (all.Count > 0) v.Factors[5] = all.Sum(x => x.Def) / Math.Max(0.1, all.Sum(x => cat.Units[x.U.Type].Defense));
        double mult = 1 + dice * p.DiceFactor;
        if (g is not null) mult *= v.Factors[4] = 1 + p.GeneralPip * g.Attack + trait!.Attack;
        double before = mult;
        if (armies.Count > 0 && armies.All(a => MilitaryModel.OutOfSupply(sim, a))) mult *= 1 - p.OutOfSupplyPenalty;
        // A raided or cut supply line starves the fight of ammunition and fuel.
        if (armies.Count > 0) mult *= 1 - p.SupplyCutCombat * (1 - armies.Average(a => a.SupplyQuality));
        v.Factors[1] = mult / before;
        before = mult;
        if (cameIn) mult *= 1 - terrain.Defense;
        // Straight off the boats: an amphibious assault is hard.
        if (cameIn && armies.Any(a => a.LandedDay > 0 && Today(s) - a.LandedDay <= p.NavalAmphibiousDays)) mult *= 1 - p.NavalAmphibiousPenalty;
        v.Factors[3] = mult / before;
        before = mult;
        // Carrier aircraft from nearby waters.
        if (def.SeaNeighbors.Count > 0 && s.Military.Fleets.Count > 0)
        {
            double air = Naval.AirSupport(sim, armies.Select(a => a.Owner).Distinct(), province);
            if (air > 0) mult *= 1 + Math.Min(p.NavalCarrierLandMax, p.NavalCarrierLandBonus * air);
        }
        // Air superiority, close air support and drones.
        mult *= Air.BattleMultiplier(sim, armies, province, all.Count);
        v.Factors[2] = mult / before;
        if (armies.Count>0) mult *= armies.Average(a=>Affairs.Governance.Factor(sim,a.Owner,0));
        v.Power *= mult;
        if (g is not null) v.Factors[4] *= 1 + p.GeneralPip * g.Defense + trait!.Defense;
        v.Guard = 1 + (g is null ? 0 : p.GeneralPip * g.Defense + trait!.Defense);
        return v;
    }

    internal static double EffectivePower(Simulation sim, List<ArmyState> armies, bool attacking, int province, int roll)
        => View(sim, armies, attacking, province, roll).Power;

    private static void Hit(Simulation sim, SideView target, double enemyPower, ref double losses, BattleState b)
    {
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var s = sim.State;
        if (target.Units == 0) return;
        double strength = enemyPower * p.DamageStrength / target.Defense / target.Guard;
        double morale = enemyPower / Math.Max(1, target.Units) * p.DamageMorale / target.Defense / target.Guard;
        var front = target.Front.Count > 0 ? target.Front : target.Back;
        double perFront = front.Count > 0 ? strength / front.Count : 0;
        double total = 0;
        void Damage((ArmyState A, UnitState U) x, double str, double mor)
        {
            double before = x.U.Strength;
            x.U.Strength = Math.Max(0, x.U.Strength - str);
            x.U.Morale = Math.Max(0, x.U.Morale - mor);
            double lost = before - x.U.Strength;
            total += lost;
            double men = lost * cat.Units[x.U.Type].Manpower;
            s.Nation(x.A.Owner).Military.LossesThisMonth += men;
            if (b.Attackers.Contains(x.A.Id)) b.AttackCasualties+=men; else b.DefenseCasualties+=men;
            var war = MilitaryModel.War(s, b.War);
            if (war is not null)
            {
                if (war.Side(x.A.Owner) == 1) war.AttackerLosses += men;
                else war.DefenderLosses += men;
            }
        }
        foreach (var x in front) Damage(x, perFront, morale);
        if (!ReferenceEquals(front, target.Back)) foreach (var x in target.Back) Damage(x, perFront * p.BacklineDamage, morale * p.BacklineDamage);
        foreach (var x in target.Reserve) Damage(x, 0, morale * 0.5);
        losses += total;
    }

    /// <summary>One hour of every battle.</summary>
    public static void Hour(Simulation sim, int hour)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        foreach (var b in s.Military.Battles.ToList())
        {
            var atk = b.Attackers.Select(id => MilitaryModel.Army(s, id)).Where(a => a is not null && Fighting(a)).Cast<ArmyState>().ToList();
            var def = b.Defenders.Select(id => MilitaryModel.Army(s, id)).Where(a => a is not null && Fighting(a)).Cast<ArmyState>().ToList();
            if (atk.Count == 0 || def.Count == 0)
            {
                End(sim, b, attackerWon: atk.Count > 0, atk, def);
                continue;
            }
            if (b.Hours % p.DiceHours == 0)
            {
                b.AttackerDice = s.Rng.NextInt(0, p.DiceSides);
                b.DefenderDice = s.Rng.NextInt(0, p.DiceSides);
            }
            var va = View(sim, atk, cameIn: true, b.Province, b.AttackerDice);
            var vd = View(sim, def, cameIn: false, b.Province, b.DefenderDice);
            if (b.Hours % p.DiceHours == 0 && MilitaryModel.War(s, b.War) is { } fought) WarAnalysis.Add(fought, va.Factors, vd.Factors, b.AttackerIsWarAttacker);
            double al = b.AttackerLosses, dl = b.DefenderLosses;
            Hit(sim, vd, va.Power, ref dl, b);
            Hit(sim, va, vd.Power, ref al, b);
            b.AttackerLosses = al;
            b.DefenderLosses = dl;
            b.Hours++;
            WarDamage.BattleHour(sim, b.Province);
            // Every hour under fire hardens the survivors.
            foreach (var a in atk) foreach (var u in a.Units) u.Experience = Math.Min(1, u.Experience + p.VetBattleHour);
            foreach (var a in def) foreach (var u in a.Units) u.Experience = Math.Min(1, u.Experience + p.VetBattleHour);
            RemoveDead(sim, atk);
            RemoveDead(sim, def);

            double ra = Ratio(sim, atk), rd = Ratio(sim, def);
            bool aBroken = atk.All(a => a.Units.Count == 0) || ra <= p.RetreatMorale || Affairs.Governance.Withdraw(sim,atk,ra);
            bool dBroken = def.All(a => a.Units.Count == 0) || rd <= p.RetreatMorale || Affairs.Governance.Withdraw(sim,def,rd);
            if (aBroken || dBroken) End(sim, b, attackerWon: aBroken && dBroken ? ra > rd : dBroken, atk, def);
            else if (b.Hours >= p.BattleMaxHours) End(sim, b, attackerWon: false, atk, def);
        }
    }

    private static double Ratio(Simulation sim, List<ArmyState> armies)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        double m = 0, max = 0;
        foreach (var a in armies)
        {
            var n = sim.State.Nation(a.Owner);
            foreach (var u in a.Units) { m += u.Morale * u.Strength; max += MilitaryModel.MaxMorale(p, cat.Units[u.Type], n, null) * u.Strength; }
        }
        return max > 0 ? m / max : 0;
    }

    private static void RemoveDead(Simulation sim, List<ArmyState> armies)
    {
        var p = MilitaryParams.For(sim.Content);
        foreach (var a in armies) a.Units.RemoveAll(u => u.Strength < p.MinUnitStrength);
    }

    private static void End(Simulation sim, BattleState b, bool attackerWon, List<ArmyState> atk, List<ArmyState> def, bool voluntary=false)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        s.Military.Battles.Remove(b);
        MilitaryModel.Touch(s);
        var winners = attackerWon ? atk : def;
        var losers = attackerWon ? def : atk;
        foreach (var a in winners) foreach (var u in a.Units) u.Experience = Math.Min(1, u.Experience + p.VetWin);
        var war = MilitaryModel.War(s, b.War);
        double loserLosses = attackerWon ? b.DefenderLosses : b.AttackerLosses;
        double winnerLosses = attackerWon ? b.AttackerLosses : b.DefenderLosses;
        int winner = winners.FirstOrDefault()?.Owner ?? 0, loser = losers.FirstOrDefault()?.Owner ?? 0;
        if (winner == 0 || loser == 0)
        {
            // One side vanished before the fight (moved away or destroyed): no score.
            foreach (var a in losers) if (s.Military.Armies.Contains(a)) MilitaryActions.Retreat(sim, a);
            return;
        }
        double score = Math.Clamp(p.BattleScoreMin + p.BattleScorePerUnit * loserLosses, p.BattleScoreMin, p.BattleScoreCap);
        double applied = 0;
        if (war is not null)
        {
            double before = war.BattleScore;
            bool winnerAttacks = war.Side(winner) == 1;
            war.BattleScore = Math.Clamp(war.BattleScore + (winnerAttacks ? score : -score), -p.BattleScoreMax, p.BattleScoreMax);
            applied = Math.Abs(war.BattleScore - before);
            war.Battles++;
        }
        s.Military.BattlesFought++;
        Report(sim,b,atk,def,attackerWon,applied,voluntary);
        s.Military.BattleLog.Add(new BattleResult
        {
            Day = Today(s), Province = b.Province, War = b.War, Winner = winner, Loser = loser,
            WinnerUnits = attackerWon ? b.AttackerUnits : b.DefenderUnits, LoserUnits = attackerWon ? b.DefenderUnits : b.AttackerUnits,
            WinnerLosses = winnerLosses, LoserLosses = loserLosses, Score = score,
        });
        if (s.Military.BattleLog.Count > p.BattleLog) s.Military.BattleLog.RemoveRange(0, s.Military.BattleLog.Count - p.BattleLog);
        foreach (var a in losers.ToList())
        {
            if (!s.Military.Armies.Contains(a)) continue;
            if (a.Units.Count == 0) { MilitaryActions.RemoveArmy(sim, a); continue; }
            MilitaryActions.Retreat(sim, a);
        }
        foreach (var a in winners.ToList()) if (a.Units.Count == 0) MilitaryActions.RemoveArmy(sim, a);
    }
}
