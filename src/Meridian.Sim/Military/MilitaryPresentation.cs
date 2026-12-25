using System.Collections.Immutable;
using System.Globalization;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Presentation
{
    /// <summary>An army on the map: where it stands, where it is heading and how far along (0..1). Lead: its most numerous unit type (for the map model).</summary>
    public sealed record ArmyMarker(int Id, int Owner, string Name, int Location, int Next, double Progress, int Units, double Strength, double Morale,
        bool InBattle, bool Retreating, bool AtSea = false, string Lead = "")
    {
        /// <summary>0..1 supply quality over the army's supply line.</summary>
        public double Supply { get; init; } = 1;
        /// <summary>0..1 average experience of its units.</summary>
        public double Experience { get; init; }
        /// <summary>The supply line, depot first (provinces positive, sea zones negative); empty at home or when cut off.</summary>
        public ImmutableArray<int> SupplyRoute { get; init; } = ImmutableArray<int>.Empty;
        /// <summary>Indexes into SupplyRoute of raided steps.</summary>
        public ImmutableArray<int> SupplyRaided { get; init; } = ImmutableArray<int>.Empty;
        /// <summary>Corporate contractors: the corporation's id (0 = national troops), and whether they stand guard.</summary>
        public int Contractor { get; init; }
        public bool Guard { get; init; }
    }

    /// <summary>A fleet on the map: its sea zone, the next zone and how far along (0..1).</summary>
    public sealed record FleetMarker(int Id, int Owner, string Name, int Zone, int Next, double Progress, int Ships, double Strength, bool Retreating,
        bool Carriers, double Power, string Lead = "");

    /// <summary>An air wing on the map, drawn at its base (or with its army).</summary>
    public sealed record AirWingMarker(int Id, int Owner, string Name, string Role, int Location, int Size, double Strength, string Mission, int Region);

    /// <summary>A bombed province and its damage (0..max).</summary>
    public sealed record BombRow(int Province, double Damage);

    public sealed record BattleRow(int Province, string ProvinceName, string War, int Attacker, int Defender, int AttackerUnits, int DefenderUnits,
        double AttackerLosses, double DefenderLosses, double AttackerMorale, double DefenderMorale, int Hours, int AttackerDice, int DefenderDice)
    {
        public double AttackShare => AttackingPower+DefendingPower>0 ? AttackingPower/(AttackingPower+DefendingPower) : 0.5;
        public int BattleId { get; init; }
        public Military.LineView? AttackLine { get; init; }
        public Military.LineView? DefenseLine { get; init; }
        public double AttackCasualties { get; init; }
        public double DefenseCasualties { get; init; }
        public string Ground { get; init; } = "";
        public double AttackingPower { get; init; }
        public double DefendingPower { get; init; }
        public double BreakPoint { get; init; }
    }

    public sealed record WarRow(int Id, string Name, ImmutableArray<int> Attackers, ImmutableArray<int> Defenders, string Cb, double Warscore,
        Breakdown WarscoreBreakdown, GameDate Start, int Battles, double AttackerLosses, double DefenderLosses);

    public sealed record WarHistoryRow(string Name, int Attacker, int Defender, GameDate Start, GameDate End, string Outcome, string Terms)
    {
        /// <summary>The after-action report: what decided it, battles, losses, and each factor's share (+ = helped the attacker).</summary>
        public string Verdict { get; init; } = "";
        public string Cause { get; init; } = "";
        public int Battles { get; init; }
        public double AttackerLosses { get; init; }
        public double DefenderLosses { get; init; }
        public ImmutableArray<Military.WarAnalysis.Factor> Factors { get; init; } = ImmutableArray<Military.WarAnalysis.Factor>.Empty;
    }
    public sealed record BattleLogRow(GameDate Date, string Province, int Winner, int Loser, int WinnerUnits, int LoserUnits, double WinnerLosses, double LoserLosses);

    /// <summary>Land war seen from above: every army, battle and war; the supply limit of each province for the viewer, and occupation progress (0..100).</summary>
    public sealed record MilitaryWorldSnapshot(ImmutableArray<ArmyMarker> Armies, ImmutableArray<BattleRow> Battles, ImmutableArray<WarRow> Wars,
        ImmutableArray<BattleLogRow> RecentBattles, ImmutableArray<WarHistoryRow> History, ImmutableArray<string> Events,
        ImmutableArray<double> Supply, ImmutableArray<double> Occupation, int WarsLastDecade,
        ImmutableArray<FleetMarker> Fleets = default, ImmutableArray<int> Blockaded = default, ImmutableArray<string> ChokepointsHeld = default,
        ImmutableArray<AirWingMarker> AirWings = default, ImmutableArray<BombRow> Bombed = default, ImmutableArray<ConflictRow> Conflicts = default,
        ImmutableArray<ConflictHistoryRow> ConflictHistory = default, int ConflictsLastDecade = 0, BrakesSnapshot? Brakes = null)
    {
        /// <summary>Refugee flows (source province, host province, people).</summary>
        public ImmutableArray<RefugeeMark> Refugees { get; init; } = ImmutableArray<RefugeeMark>.Empty;
        /// <summary>Ground war damage (0..max) by province index (id − 1), with whether its owner is paying to rebuild.</summary>
        public ImmutableArray<float> WarDamage { get; init; } = ImmutableArray<float>.Empty;
        public ImmutableArray<bool> Rebuilding { get; init; } = ImmutableArray<bool>.Empty;
        /// <summary>Refugees turned back last month at a closed or full border (source province, border province, people).</summary>
        public ImmutableArray<RefugeeMark> Refused { get; init; } = ImmutableArray<RefugeeMark>.Empty;
    }

    public sealed record RefugeeMark(int From, int To, double People, bool Abroad, bool Returning);

    /// <summary>Modern brakes (Phase 11): sanctions in force, coalitions, unrecognized annexations and insurgencies. Penalty is indexed by nation id (output lost to sanctions).</summary>
    public sealed record BrakesSnapshot(int ReserveHolder, ImmutableArray<NationSanctionRow> Sanctions, ImmutableArray<CoalitionRow> Coalitions,
        ImmutableArray<AnnexationRow> Annexations, ImmutableArray<int> Insurgent, ImmutableArray<double> Penalty, ImmutableArray<SanctionKindRow> PlayerKinds);
    public sealed record NationSanctionRow(int By, int Target, string Kind, string KindName, GameDate Start, double Weight);
    /// <summary>A coalition; PlayerMember and PlayerProblem (null = the player may join) are for the player.</summary>
    public sealed record CoalitionRow(int Id, string Name, int Target, ImmutableArray<int> Members, GameDate Formed, bool PlayerMember, string? PlayerProblem);
    public sealed record AnnexationRow(int Province, string ProvinceName, int From, int To, GameDate Since, double Recognition, double Insurgency);
    /// <summary>What a sanction of this kind by the player would weigh on its target (share of output).</summary>
    public sealed record SanctionKindRow(string Kind, string Name, double Weight);

    /// <summary>An undeclared border conflict: A is the instigator; score from A's side; the zone is B's contested provinces.</summary>
    public sealed record ConflictRow(int Id, string Name, int A, int B, ImmutableArray<int> Zone, GameDate Start, int Months, double Score, double LossesA, double LossesB);
    public sealed record ConflictHistoryRow(string Name, int A, int B, GameDate Start, GameDate End, string Outcome, double Score);
    /// <summary>One of our conflicts, from our side; what escalating would cost us and whether the other side would take a ceasefire now.</summary>
    public sealed record PlayerConflictRow(int Id, string Name, int Other, bool Instigator, double Score, double OurLosses, double TheirLosses, int Months,
        ImmutableArray<int> Zone, string EscalateCb, string? EscalateProblem, bool CeasefireAccepted)
    {
        /// <summary>They have asked us for a ceasefire: when the offer lapses (null = no offer).</summary>
        public GameDate? OfferLapses { get; init; }
    }

    /// <summary>One of our fronts: its orders, its armies and what it is doing.</summary>
    public sealed record FrontRow(int Id, int Enemy, string Stance, int Objective, string ObjectiveName, string Report, ImmutableArray<int> Armies, double Power, double EnemyPower);

    /// <summary>A lasting obligation from a war: we owe it (Ours false) or they owe it to us.</summary>
    public sealed record SettlementRow(string Kind, string Name, int Other, bool WeOwe, GameDate Until, string Detail);

    public sealed record ShipTypeRow(string Id, string Name, string Role, string Generation, double Attack, double Defense, double Air, int Capacity,
        double SpeedKm, double Upkeep, double BuildCost, int BuildDays, int Manpower, string Description, string? Problem);

    public sealed record FleetRow(int Id, string Name, int Zone, string ZoneName, int Destination, string DestinationName, int Ships,
        ImmutableArray<UnitGroupRow> Groups, double Strength, double Power, bool Retreating, int Blockading, ImmutableArray<int> Path);

    /// <summary>Our navy: budget, transport capacity (army units at sea at once), the share of our ports blockaded, ship types, fleets and the shipyard.</summary>
    public sealed record PlayerNavy(double Budget, double Upkeep, double Funding, int Capacity, int CapacityUsed, double Blockade, int HomeZone,
        ImmutableArray<ShipTypeRow> ShipTypes, ImmutableArray<FleetRow> Fleets, ImmutableArray<TrainingRow> Shipyard);

    public sealed record AirTypeRow(string Id, string Name, string Role, string Generation, double Air, double Defense, double Ground, double Bombing,
        double Supply, double RangeKm, double Upkeep, double BuildCost, int BuildDays, int Manpower, string Description, string? Problem);

    /// <summary>One of our air wings. Superiority: ours over the region it flies over (-1 if no air war there). Missions: those its type can fly.</summary>
    public sealed record AirWingRow(int Id, string Name, string Type, string Role, int Size, double Strength, int Base, string BaseName, string Mission,
        string MissionName, int Region, string RegionName, int Army, string ArmyName, GameDate? Ready, double Superiority, double Power,
        ImmutableArray<string> Missions, double RangeKm);

    /// <summary>
    /// Our air force: budget, the bombed share of our economy, air types, wings and squadrons being built, and per air region (index = region id - 1)
    /// our superiority (-1 where no air war is fought), whether our wings fly there, and how far it is from the nearest region we hold land in
    /// (a wing reaches it if its range is at least that; orders are checked against our actual airbases).
    /// </summary>
    public sealed record PlayerAir(double Budget, double Upkeep, double Funding, double Bombed, ImmutableArray<AirTypeRow> AirTypes,
        ImmutableArray<AirWingRow> Wings, ImmutableArray<TrainingRow> Hangar, ImmutableArray<double> RegionSuperiority, ImmutableArray<bool> RegionPatrolled,
        ImmutableArray<double> RegionReachKm);

    public sealed record UnitTypeRow(string Id, string Name, string Generation, double Attack, double Defense, double Morale, double SpeedKm,
        double Upkeep, double RecruitCost, int Manpower, string Description, string? Problem);

    public sealed record UnitGroupRow(string Type, int Count, double Strength, double Morale);

    public sealed record ArmyRow(int Id, string Name, int Location, string LocationName, int Destination, string DestinationName, int Units,
        ImmutableArray<UnitGroupRow> Groups, double Strength, double Morale, double Power, int General, string GeneralName, Breakdown Attrition,
        double SupplyLimit, int UnitsHere, bool InBattle, bool Retreating, ImmutableArray<int> Path, bool AtSea = false)
    {
        public double Supply { get; init; } = 1;
        public bool SupplyCut { get; init; }
        public int SupplySteps { get; init; }
        public int SupplyRaids { get; init; }
        public double Experience { get; init; }
        /// <summary>Contractors: the corporation's name (empty = national troops), and whether they stand guard.</summary>
        public string Contractor { get; init; } = "";
        public bool Guard { get; init; }
    }

    public sealed record GeneralRow(int Id, string Name, int Attack, int Defense, string Trait, int Army);
    public sealed record TrainingRow(string Type, GameDate Ready);

    /// <summary>A nation we could declare war on, with the casus belli we hold (ids and names) or why we cannot.</summary>
    public sealed record WarTargetRow(int Nation, string Name, double Power, double Opinion, ImmutableArray<string> Cbs, ImmutableArray<string> CbNames,
        string? Problem, double AlliesPower, string? ConflictProblem = null);

    public sealed record PeaceTermOption(string Kind, int Province, string Label, double Cost);

    /// <summary>A war we fight: our side's view. <see cref="AcceptRoom"/>: an AI accepts our demands if they cost no more than this (and we are ahead).</summary>
    public sealed record PlayerWarRow(int Id, string Name, int Side, bool Leader, double Warscore, Breakdown Breakdown, double AcceptRoom,
        ImmutableArray<PeaceTermOption> Terms, ImmutableArray<int> Allies, ImmutableArray<int> Enemies, double OurExhaustion, double TheirExhaustion,
        string Cb, string Goal, bool WhitePeaceAccepted);

    public sealed record PeaceOfferRow(int Id, int War, int From, string Terms, double Cost, GameDate Expires);

    public sealed record PlayerMilitary(int Nation, double Manpower, double ManpowerMax, double Budget, double Upkeep, double Funding,
        double WarExhaustion, GameDate? DisarmedUntil, double GeneralCost, ImmutableArray<UnitTypeRow> UnitTypes, ImmutableArray<ArmyRow> Armies,
        ImmutableArray<GeneralRow> Generals, ImmutableArray<TrainingRow> Training, ImmutableArray<PlayerWarRow> Wars, ImmutableArray<PeaceOfferRow> Offers,
        ImmutableArray<WarTargetRow> Targets, PlayerNavy? Navy = null, PlayerAir? Air = null, ImmutableArray<PlayerConflictRow> Conflicts = default)
    {
        public double FullFunding { get; init; }
        public bool Reconstruction { get; init; }
        /// <summary>Last month's reconstruction bill (billions); 0 when off or unaffordable.</summary>
        public double ReconstructionCost { get; init; }
        /// <summary>Share of our output lost to war damage.</summary>
        public double Damaged { get; init; }
        public double Fled { get; init; }
        public double Sheltered { get; init; }
        /// <summary>Refugees from abroad we shelter, and their monthly cost.</summary>
        public double HostedAbroad { get; init; }
        public double RefugeeCost { get; init; }
        public int ImmigrationPolicy { get; init; }
        public ImmutableArray<FrontRow> Fronts { get; init; } = ImmutableArray<FrontRow>.Empty;
        public ImmutableArray<SettlementRow> Settlements { get; init; } = ImmutableArray<SettlementRow>.Empty;
    }
}

namespace Meridian.Sim.Military
{
    /// <summary>Land, naval and air war for the UI: the army top bar item, alerts, the armies outliner and the world and player snapshots.</summary>
    public sealed class MilitaryPresentation : IPresentationSource
    {
        private static string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
        private static GameDate Date(int day) => GameDate.FromDayNumber(Math.Max(1, day));
        private static bool Ready(Simulation sim, int nation) => nation > 0 && nation <= sim.State.Nations.Count && sim.State.Nation(nation).Exists;

        public IEnumerable<TopBarItem> TopBar(PresentationContext ctx)
        {
            var sim = ctx.Sim;
            if (!Ready(sim, ctx.Nation)) yield break;
            var s = sim.State;
            var n = s.Nation(ctx.Nation);
            int units = MilitaryModel.UnitCount(s, n.Id);
            var lines = ImmutableArray.Create(
                new BreakdownLine("Units", units), new BreakdownLine("In training", n.Military.Training.Count),
                new BreakdownLine("Manpower (thousands)", Math.Round(n.Military.Manpower / 1000)), new BreakdownLine("Funding %", Math.Round(n.Military.Funding * 100)),
                new BreakdownLine("War exhaustion", Math.Round(n.Military.WarExhaustion, 1)));
            yield return new TopBarItem("army", "Army", units, new Breakdown("Land forces", units, "N0", lines, Additive: false), "N0",
                Hint: MilitaryModel.AtWar(s, n.Id) ? "At war. Open the army and war panel (G)." : "Open the army and war panel (G).");
        }

        public IEnumerable<Alert> Alerts(PresentationContext ctx)
        {
            var sim = ctx.Sim;
            if (!Ready(sim, ctx.Nation)) yield break;
            var s = sim.State;
            var p = MilitaryParams.For(sim.Content);
            int me = ctx.Nation;
            int today = s.Clock.Date.DayNumber;
            var n = s.Nation(me);
            foreach (var o in s.Military.Offers.Where(o => o.To == me))
                yield return new Alert($"peace_offer_{o.Id}", AlertSeverity.Opportunity, "Peace offer",
                    $"{s.Nation(o.From).Name} offers peace: {MilitaryActions.Describe(sim, o.Terms)}. Answer in the war panel (G) by {Date(o.ExpiresDay)}.", TargetNation: o.From);
            foreach (var c in s.Military.Conflicts.Where(c => c.OfferTo == me))
                yield return new Alert($"ceasefire_offer_{c.Id}", AlertSeverity.Opportunity, "Ceasefire offer",
                    $"{s.Nation(c.A == me ? c.B : c.A).Name} asks for a ceasefire in the {c.Name}. Answer in the war panel (G, Wars) by {Date(c.OfferUntil)}.", TargetNation: c.A == me ? c.B : c.A);
            foreach (var id in MilitaryModel.WarsOf(s, me))
            {
                var w = MilitaryModel.War(s, id)!;
                double ws = w.Side(me) == 1 ? w.Warscore : -w.Warscore;
                yield return new Alert($"war_{w.Id}", ws < -25 ? AlertSeverity.Danger : AlertSeverity.Warning, "At war",
                    $"The {w.Name}: warscore {F(ws, "+0;-0;0")}. Manage armies and make peace in the war panel (G).",
                    TargetNation: w.Side(me) == 1 ? w.DefenderLeader : w.AttackerLeader);
            }
            foreach (var c in s.Military.Conflicts.Where(c => c.Involves(me)))
            {
                double sc = c.A == me ? c.Score : -c.Score;
                yield return new Alert($"conflict_{c.Id}", sc < -25 ? AlertSeverity.Danger : AlertSeverity.Warning, "Border conflict",
                    $"The {c.Name}: score {F(sc, "+0;-0;0")}. Escalate to war or offer a ceasefire in the war panel (G, Wars).",
                    TargetNation: c.A == me ? c.B : c.A);
            }
            if (Brakes.UnderSanctions(s, me))
            {
                var by = s.Military.Sanctions.Where(x => x.Target == me).Select(x => x.By).Distinct().ToList();
                yield return new Alert("sanctions", AlertSeverity.Warning, "Under sanctions",
                    $"{by.Count} nations sanction us, costing {F(Brakes.Penalty(sim, me) * 100, "0")}% of output. Return conquests or win friends to have them lifted.",
                    TargetNation: by[0]);
            }
            if (Brakes.Against(s, me) is { } coal)
                yield return new Alert("coalition", AlertSeverity.Danger, "Coalition against us",
                    $"The {coal.Name} ({coal.Members.Count} nations) will join any war we start.", TargetNation: coal.Members.FirstOrDefault());
            int ins = s.Military.Annexations.Count(a => a.To == me && s.Province(a.Province).Insurgent);
            if (ins > 0)
                yield return new Alert("insurgency", AlertSeverity.Warning, "Insurgency",
                    $"Insurgents are active in {ins} annexed provinces, draining manpower. Raise legitimacy or station troops there.",
                    TargetProvince: s.Military.Annexations.First(a => a.To == me && s.Province(a.Province).Insurgent).Province);
            foreach (var a in s.Military.Armies.Where(a => a.Owner == me && a.Units.Count > 0))
            {
                if (MilitaryModel.OutOfSupply(sim, a))
                    yield return new Alert($"supply_{a.Id}", AlertSeverity.Warning, "Over the supply limit",
                        $"{a.Name} has {MilitaryModel.UnitsOf(s, me, a.Location)} units in {sim.Map.Province(a.Location).Name}, above its supply limit of {F(MilitaryModel.SupplyLimit(sim, me, a.Location), "0.#")}. It loses strength each day: split it or move on.", TargetProvince: a.Location);
            }
            if (n.Military.Funding < 0.95)
                yield return new Alert("underfunded", AlertSeverity.Warning, "Army underfunded",
                    $"Our land budget covers {F(n.Military.Funding * 100, "0")}% of the army's upkeep: morale and reinforcement suffer. Raise military spending (F) or disband units.");
            if (n.Military.Blockade > 0.05)
                yield return new Alert("blockade", n.Military.Blockade > 0.3 ? AlertSeverity.Danger : AlertSeverity.Warning, "Blockaded",
                    $"Enemy fleets blockade {F(n.Military.Blockade * 100, "0")}% of our ports (by output): their trade and output fall. Break the blockade with our fleet (G, Navy).");
            if (n.Military.Bombed > 0.02)
                yield return new Alert("bombed", n.Military.Bombed > 0.15 ? AlertSeverity.Danger : AlertSeverity.Warning, "Bombed",
                    $"Enemy bombers have knocked out {F(n.Military.Bombed * 100, "0")}% of our output: industry and supply lines suffer until it heals. Contest the sky with fighters (G, Air).");
            if (n.Military.AirFunding < 0.95 && n.Military.AirUpkeep > 0)
                yield return new Alert("air_underfunded", AlertSeverity.Warning, "Air force underfunded",
                    $"Our air budget covers {F(n.Military.AirFunding * 100, "0")}% of the wings' upkeep: they fight weaker and repair slowly. Raise military spending (F).");
            if (n.Military.NavyFunding < 0.95 && n.Military.NavyUpkeep > 0)
                yield return new Alert("navy_underfunded", AlertSeverity.Warning, "Navy underfunded",
                    $"Our naval budget covers {F(n.Military.NavyFunding * 100, "0")}% of the fleet's upkeep: damaged ships repair slowly. Raise military spending (F).");
            if (n.Military.WarExhaustion >= p.WhitePeaceExhaustion)
                yield return new Alert("war_exhaustion", AlertSeverity.Danger, "War exhaustion",
                    $"War exhaustion is {F(n.Military.WarExhaustion, "0.0")}, costing {F(-n.Military.ApprovalEffect, "0")} approval. Make peace.");
            foreach (var e in s.Military.Events.Where(e => today - e.Day <= 30 && (e.A == me || e.B == me) && e.Kind is "war" or "after_action" or "settlement" or "joined" or "declined" or "peace" or "occupied" or "revolt" or "refused" or "separate_peace" or "destroyed" or "naval" or "intercepted"))
                yield return new Alert($"mil_{e.Kind}_{e.Day}_{e.A}_{e.B}", e.Kind is "war" or "destroyed" ? AlertSeverity.Danger : AlertSeverity.Info, "War", e.Text);
        }

        public IEnumerable<OutlinerSection> Outliner(PresentationContext ctx)
        {
            var sim = ctx.Sim;
            if (!Ready(sim, ctx.Nation)) yield break;
            var s = sim.State;
            int me = ctx.Nation;
            var items = new List<OutlinerEntry>();
            foreach (var a in s.Military.Armies.Where(a => a.Owner == me).OrderBy(a => a.Id))
            {
                string where = sim.Map.Province(a.Location).Name;
                string state = MilitaryActions.InBattle(s, a.Id) ? "in battle" : a.Retreating ? "retreating" : a.Path.Count > 0 ? $"to {sim.Map.Province(Math.Abs(a.Path[^1])).Name}" : where;
                items.Add(new OutlinerEntry($"{a.Name} ({a.Units.Count})", state, a.Location));
            }
            yield return new OutlinerSection("armies", "Armies", items.ToImmutableArray());
            var fl = s.Military.Fleets.Where(f => f.Owner == me).OrderBy(f => f.Id)
                .Select(f => new OutlinerEntry($"{f.Name} ({f.Ships.Count})", f.Retreating ? "retreating" : f.Path.Count > 0 ? $"to {sim.Map.SeaZone(f.Path[^1]).Name}" : sim.Map.SeaZone(f.Location).Name))
                .ToImmutableArray();
            if (fl.Length > 0) yield return new OutlinerSection("fleets", "Fleets", fl);
            var acat = MilitaryCatalog.For(sim.Content);
            var aw = s.Military.AirWings.Where(w => w.Owner == me).OrderBy(w => w.Id)
                .Select(w => new OutlinerEntry($"{w.Name} ({w.Size} {acat.Air[w.Type].Name})",
                    w.ReadyDay > s.Clock.Date.DayNumber ? "rebasing" : w.Mission == "attach" ? $"with {MilitaryModel.Army(s, w.Army)?.Name ?? "an army"}"
                    : w.Mission == "none" ? "at base" : $"{Air.MissionName(w.Mission)}, {sim.Map.Region(w.Region).Name}", w.Location)).ToImmutableArray();
            if (aw.Length > 0) yield return new OutlinerSection("air", "Air wings", aw);
            var wars = MilitaryModel.WarsOf(s, me).Select(id => MilitaryModel.War(s, id)!)
                .Select(w => new OutlinerEntry(w.Name, $"warscore {F(w.Side(me) == 1 ? w.Warscore : -w.Warscore, "+0;-0;0")}")).ToImmutableArray();
            if (wars.Length > 0) yield return new OutlinerSection("wars", "Wars", wars);
        }

        /// <summary>The most numerous type index (ties go to the lower index); -1 when empty.</summary>
        private static int Lead(IEnumerable<int> types, int count)
        {
            var n = new int[count];
            foreach (var t in types) if (t >= 0 && t < count) n[t]++;
            int best = -1;
            for (int i = 0; i < count; i++) if (n[i] > 0 && (best < 0 || n[i] > n[best])) best = i;
            return best;
        }

        private static double MoraleRatio(Simulation sim, IEnumerable<ArmyState> armies)
        {
            var cat = MilitaryCatalog.For(sim.Content);
            var p = MilitaryParams.For(sim.Content);
            double m = 0, max = 0;
            foreach (var a in armies)
            {
                var n = sim.State.Nation(a.Owner);
                foreach (var u in a.Units) { m += u.Morale; max += MilitaryModel.MaxMorale(p, cat.Units[u.Type], n, null); }
            }
            return max > 0 ? m / max : 0;
        }

        public static string Names(GameState s, IEnumerable<int> ids) => string.Join(", ", ids.Select(i => s.Nation(i).Name));

        /// <summary>Supply limits for the viewer (each owner's own view while observing). Costly: rebuild with the economy.</summary>
        public static ImmutableArray<double> Supply(Simulation sim, int viewer)
        {
            var s = sim.State;
            var p = MilitaryParams.For(sim.Content);
            var cat = MilitaryCatalog.For(sim.Content);
            // Whether the viewer counts as on friendly soil under each controller, worked out once per nation.
            var friendly = new bool[s.Nations.Count + 1];
            if (viewer > 0)
                foreach (var n in s.Nations)
                    friendly[n.Id] = n.Id == viewer || (!MilitaryModel.AtWar(s, viewer, n.Id) && MilitaryModel.GrantsAccess(s, n.Id, viewer));
            var arr = new double[s.Provinces.Count];
            for (int i = 0; i < arr.Length; i++)
            {
                var pr = s.Provinces[i];
                int who = viewer > 0 ? viewer : pr.Owner;
                if (who == 0) continue;
                // same formula as MilitaryModel.SupplyLimit
                double limit = (p.SupplyBase + p.SupplyInfra * Math.Max(0, pr.Infrastructure - 1)) * cat.Terrain[(int)sim.Map.Province(pr.Id).Terrain].Supply;
                bool ok = viewer > 0 ? pr.Controller != 0 && friendly[pr.Controller] : pr.Controller == pr.Owner;
                arr[i] = ok ? limit * p.SupplyOwn : limit;
            }
            return ImmutableArray.Create(arr);
        }

        public static MilitaryWorldSnapshot World(Simulation sim, ImmutableArray<double> supply, int? viewer = null)
        {
            var s = sim.State;
            var cat = MilitaryCatalog.For(sim.Content);
            var cbName = (string id) => cat.Cb(id)?.Name ?? id;
            var armies = s.Military.Armies.Select(a => new ArmyMarker(a.Id, a.Owner, a.Name, a.Location, a.Path.Count > 0 ? Math.Abs(a.Path[0]) : 0,
                a.Path.Count > 0 ? Math.Clamp(a.Progress / MilitaryModel.StepKm(sim, a.Location, a.Path[0]), 0, 1) : 0,
                a.Units.Count, a.Units.Count > 0 ? a.Units.Average(u => u.Strength) : 0, MoraleRatio(sim, new[] { a }),
                MilitaryActions.InBattle(s, a.Id), a.Retreating, a.AtSea, Lead(a.Units.Select(u => u.Type), cat.Units.Count) is int lu and >= 0 ? cat.Units[lu].Id : "")
            {
                Supply = a.SupplyQuality, Experience = a.Units.Count > 0 ? a.Units.Average(u => u.Experience) : 0,
                SupplyRoute = a.SupplyRoute.ToImmutableArray(), SupplyRaided = a.SupplyRaided.ToImmutableArray(),
                Contractor = a.Contractor, Guard = a.Guard,
            }).ToImmutableArray();
            var mcat = cat;
            var fleets = s.Military.Fleets.Select(f => new FleetMarker(f.Id, f.Owner, f.Name, f.Location, f.Path.Count > 0 ? f.Path[0] : 0,
                f.Path.Count > 0 ? Math.Clamp(f.Progress / SeaGeometry.ZoneKm(sim.Map, f.Location, f.Path[0]), 0, 1) : 0, f.Ships.Count,
                f.Ships.Count > 0 ? f.Ships.Average(x => x.Strength) : 0, f.Retreating, f.Ships.Any(x => mcat.Ships[x.Type].Air > 0), Naval.FleetPower(sim, f),
                Lead(f.Ships.Select(x => x.Type), mcat.Ships.Count) is int ls and >= 0 ? mcat.Ships[ls].Id : "")).ToImmutableArray();
            var held = s.Military.ChokepointBlocks.Select(b => $"{sim.Map.Chokepoints[b.Chokepoint].Name} ({s.Nation(b.Nation).Name})").ToImmutableArray();
            var battles = s.Military.Battles.Select(b =>
            {
                var at = b.Attackers.Select(id => MilitaryModel.Army(s, id)).OfType<ArmyState>().ToList();
                var de = b.Defenders.Select(id => MilitaryModel.Army(s, id)).OfType<ArmyState>().ToList();
                var attacking=Combat.Inspect(sim,at,true,b.Province,b.AttackerDice);
                var defending=Combat.Inspect(sim,de,false,b.Province,b.DefenderDice);
                return new BattleRow(b.Province, sim.Map.Province(b.Province).Name, MilitaryModel.War(s, b.War)?.Name ?? "",
                    at.FirstOrDefault()?.Owner ?? 0, de.FirstOrDefault()?.Owner ?? 0, at.Sum(a => a.Units.Count), de.Sum(a => a.Units.Count),
                    b.AttackerLosses, b.DefenderLosses, attacking.Morale, defending.Morale, b.Hours, b.AttackerDice, b.DefenderDice)
                {
                    BattleId=b.Id, AttackCasualties=b.AttackCasualties, DefenseCasualties=b.DefenseCasualties,
                    AttackLine=attacking, DefenseLine=defending,
                    Ground=$"{sim.Map.Province(b.Province).Terrain}  ·  defense {cat.Terrain[(int)sim.Map.Province(b.Province).Terrain].Defense:P0}",
                    AttackingPower = attacking.Power,
                    DefendingPower = defending.Power,
                    BreakPoint = MilitaryParams.For(sim.Content).RetreatMorale,
                };
            }).ToImmutableArray();
            var wars = s.Military.Wars.Select(w =>
            {
                var (total, lines) = MilitaryModel.Warscore(sim, w);
                return new WarRow(w.Id, w.Name, w.Attackers.ToImmutableArray(), w.Defenders.ToImmutableArray(), cbName(w.Cb), total,
                    new Breakdown("Warscore (attacker's view)", total, "+0;-0;0", lines.ToImmutableArray()), Date(w.StartDay), w.Battles, w.AttackerLosses, w.DefenderLosses);
            }).ToImmutableArray();
            var recent = s.Military.BattleLog.AsEnumerable().Reverse().Take(30).Select(r => new BattleLogRow(Date(r.Day), sim.Map.Province(r.Province).Name,
                r.Winner, r.Loser, r.WinnerUnits, r.LoserUnits, r.WinnerLosses, r.LoserLosses)).ToImmutableArray();
            var history = s.Military.History.AsEnumerable().Reverse().Take(50).Select(h => new WarHistoryRow(h.Name, h.Attacker, h.Defender, Date(h.StartDay), Date(h.EndDay),
                h.Outcome, h.Terms)
            {
                Verdict = h.Outcome == "merged" ? "" : WarAnalysis.Verdict(h), Cause = MilitaryCatalog.For(sim.Content).Cb(h.Cb)?.Name ?? h.Cb, Battles = h.Battles,
                AttackerLosses = h.AttackerLosses, DefenderLosses = h.DefenderLosses, Factors = WarAnalysis.Factors(h.Edge).ToImmutableArray(),
            }).ToImmutableArray();
            var events = s.Military.Events.AsEnumerable().Reverse().Take(40).Select(e => $"{Date(e.Day)}: {e.Text}").ToImmutableArray();
            var occ = new double[s.Provinces.Count];
            foreach (var o in s.Military.Occupations) occ[o.Province - 1] = o.Progress;
            int year = s.Clock.Date.Year;
            var wings = s.Military.AirWings.Select(w => new AirWingMarker(w.Id, w.Owner, w.Name, mcat.Air[w.Type].Role, w.Location, w.Size, w.Strength, w.Mission,
                Air.OperatingRegion(sim, w))).ToImmutableArray();
            var bombed = s.Provinces.Where(pr => pr.BombDamage > 0).Select(pr => new BombRow(pr.Id, pr.BombDamage)).ToImmutableArray();
            var conflicts = s.Military.Conflicts.Select(c => new ConflictRow(c.Id, c.Name, c.A, c.B, c.Zone.ToImmutableArray(), Date(c.StartDay), c.Months,
                c.Score, c.LossesA, c.LossesB)).ToImmutableArray();
            var conflictHistory = s.Military.ConflictHistory.AsEnumerable().Reverse().Take(50).Select(h => new ConflictHistoryRow(h.Name, h.A, h.B,
                Date(h.StartDay), Date(h.EndDay), h.Outcome, h.Score)).ToImmutableArray();
            return new MilitaryWorldSnapshot(armies, battles, wars, recent, history, events, supply, ImmutableArray.Create(occ),
                s.Military.WarYears.Count(y => y > year - 10), fleets, s.Military.Blockaded.ToImmutableArray(), held, wings, bombed, conflicts, conflictHistory,
                s.Military.ConflictYears.Count(y => y > year - 10), BrakesView(sim, viewer))
            {
                Refugees = s.Military.Refugees.Select(f => new RefugeeMark(f.From, f.To, f.People, s.Province(f.From).Owner != s.Province(f.To).Owner,
                    ReturnSafe(sim, f.From))).ToImmutableArray(),
                WarDamage = s.Provinces.Select(pr => (float)pr.WarDamage).ToImmutableArray(),
                Refused = s.Military.Refused.Select(f => new RefugeeMark(f.From, f.To, f.People, true, false)).ToImmutableArray(),
                Rebuilding = s.Provinces.Select(pr => pr.WarDamage > 0 && pr.Owner > 0 && pr.Controller == pr.Owner && s.Nation(pr.Owner).Military.ReconstructionCost > 0).ToImmutableArray(),
            };
        }

        private static bool ReturnSafe(Simulation sim, int province)
        {
            var p = MilitaryParams.For(sim.Content);
            var pr = sim.State.Province(province);
            return pr.Owner > 0 && pr.Controller == pr.Owner && pr.WarDamage <= p.RefugeeReturnDamage && pr.BombDamage <= p.RefugeeReturnDamage;
        }

        public static BrakesSnapshot BrakesView(Simulation sim, int? viewer = null)
        {
            var s = sim.State;
            int me = viewer ?? s.PlayerNation;
            double world = Brakes.WorldGdp(s);
            int reserve = Brakes.ReserveHolder(s);
            var sanctions = s.Military.Sanctions.Select(x => new NationSanctionRow(x.By, x.Target, x.Kind, Brakes.KindName(x.Kind), Date(x.StartDay),
                Brakes.Weight(sim, x.By, x.Kind, world, reserve))).ToImmutableArray();
            var coalitions = s.Military.Coalitions.Select(c => new CoalitionRow(c.Id, c.Name, c.Target, c.Members.ToImmutableArray(), Date(c.FormedDay),
                me != 0 && c.Members.Contains(me), me == 0 ? "No nation." : Brakes.JoinProblem(sim, me, c))).ToImmutableArray();
            var annex = s.Military.Annexations.Select(a => new AnnexationRow(a.Province, sim.Map.Province(a.Province).Name, a.From, a.To, Date(a.Day), a.Recognition,
                s.Military.Insurgency.GetValueOrDefault(a.Province))).ToImmutableArray();
            var insurgent = s.Provinces.Where(pr => pr.Insurgent).Select(pr => pr.Id).ToImmutableArray();
            var penalty = new double[s.Nations.Count + 1];
            foreach (var t in s.Military.Sanctions.Select(x => x.Target).Distinct()) penalty[t] = Brakes.Penalty(sim, t);
            var kinds = me == 0 ? ImmutableArray<SanctionKindRow>.Empty
                : Brakes.Kinds.Select(k => new SanctionKindRow(k, Brakes.KindName(k), Brakes.Weight(sim, me, k, world, reserve))).ToImmutableArray();
            return new BrakesSnapshot(reserve, sanctions, coalitions, annex, insurgent, ImmutableArray.Create(penalty), kinds);
        }

        public static ImmutableArray<WarTargetRow> Targets(Simulation sim, int player)
        {
            var s = sim.State;
            var cat = MilitaryCatalog.For(sim.Content);
            if (!Ready(sim, player)) return ImmutableArray<WarTargetRow>.Empty;
            var land = DiplomacyActions.LandSet(sim);
            var powers = new double[s.Nations.Count + 1];
            foreach (var a in s.Military.Armies) powers[a.Owner] += MilitaryModel.ArmyPower(sim, a);
            var claims = new HashSet<int>(s.Provinces.Where(p => p.Cores.Contains(player) && p.Owner != player).Select(p => p.Owner));
            claims.UnionWith(s.Nation(player).Focus.Claims.Select(c => s.Province(c.Province).Owner).Where(o => o > 0));
            var rows = new List<WarTargetRow>();
            foreach (var o in s.Nations)
            {
                if (!o.Exists || o.Id == player) continue;
                bool near = DiplomacyActions.Touching(land, player, o.Id);
                // A land border restricts local clashes, never a formal declaration.
                var cbs = MilitaryModel.CasusBelli(sim, player, o.Id, claims.Contains(o.Id));
                double allies = DiplomacyModel.Allies(s, o.Id).Where(x => !DiplomacyModel.Allied(s, x, player)).Sum(x => powers[x]);
                rows.Add(new WarTargetRow(o.Id, o.Name, powers[o.Id], DiplomacyModel.Opinion(sim, player, o.Id), cbs.ToImmutableArray(),
                    cbs.Select(c => cat.Cb(c)?.Name ?? c).ToImmutableArray(), MilitaryModel.WarBlocker(sim, player, o.Id), allies,
                    near ? Conflicts.StartProblem(sim, player, o.Id) : "No shared land border."));
            }
            return rows.OrderBy(r => r.Problem is null ? 0 : 1).ThenBy(r => r.Name, StringComparer.Ordinal).ToImmutableArray();
        }

        public static PlayerMilitary? Player(Simulation sim, int player, ImmutableArray<WarTargetRow> targets)
        {
            if (!Ready(sim, player)) return null;
            var s = sim.State;
            var p = MilitaryParams.For(sim.Content);
            var cat = MilitaryCatalog.For(sim.Content);
            var n = s.Nation(player);
            var m = n.Military;
            double ci = MilitaryModel.CostIndex(p, s, n);
            var types = cat.Units.Select(t => new UnitTypeRow(t.Id, t.Name, t.Generations[MilitaryModel.Generation(t, n)].Name, t.Attack, t.Defense, t.Morale, t.SpeedKm,
                MilitaryModel.UnitUpkeep(p, t, ci), MilitaryModel.RecruitCost(p, t, ci), t.Manpower, t.Description,
                MilitaryActions.RecruitProblem(sim, player, t.Index, 1))).ToImmutableArray();
            var armies = s.Military.Armies.Where(a => a.Owner == player).OrderBy(a => a.Id).Select(a =>
            {
                var groups = a.Units.GroupBy(u => u.Type).OrderBy(g => g.Key).Select(g => new UnitGroupRow(cat.Units[g.Key].Name, g.Count(),
                    g.Average(u => u.Strength), MoraleRatio(sim, new[] { new ArmyState { Owner = a.Owner, Units = g.ToList() } }))).ToImmutableArray();
                var (attr, lines) = MilitaryModel.Attrition(sim, a, a.Location);
                var g = MilitaryModel.General(s, a.General);
                int dest = a.Path.Count > 0 ? Math.Abs(a.Path[^1]) : 0;
                return new ArmyRow(a.Id, a.Name, a.Location, sim.Map.Province(a.Location).Name, dest, dest > 0 ? sim.Map.Province(dest).Name : "",
                    a.Units.Count, groups, a.Units.Count > 0 ? a.Units.Average(u => u.Strength) : 0, MoraleRatio(sim, new[] { a }), MilitaryModel.ArmyPower(sim, a),
                    a.General, g?.Name ?? "", new Breakdown("Attrition (% strength per month)", attr, "0.0", lines.ToImmutableArray()),
                    MilitaryModel.SupplyLimit(sim, player, a.Location), MilitaryModel.UnitsOf(s, player, a.Location), MilitaryActions.InBattle(s, a.Id), a.Retreating, a.Path.ToImmutableArray(), a.AtSea)
                {
                    Supply = a.SupplyQuality, SupplyCut = !a.AtSea && a.SupplyQuality <= 0, SupplySteps = Math.Max(0, a.SupplyRoute.Count - 1),
                    SupplyRaids = a.SupplyRaided.Count, Experience = a.Units.Count > 0 ? a.Units.Average(u => u.Experience) : 0,
                    Contractor = a.Contractor != 0 ? Corporations.Corp.Get(s, a.Contractor)?.Name ?? "" : "", Guard = a.Guard,
                };
            }).ToImmutableArray();
            var generals = s.Military.Generals.Where(g => g.Owner == player).OrderBy(g => g.Id).Select(g => new GeneralRow(g.Id, g.Name, g.Attack, g.Defense,
                cat.Traits[g.Trait].Name, s.Military.Armies.FirstOrDefault(a => a.General == g.Id)?.Id ?? 0)).ToImmutableArray();
            var training = m.Training.Select(r => new TrainingRow(cat.Units[r.Type].Name, Date(r.ReadyDay))).ToImmutableArray();
            var wars = MilitaryModel.WarsOf(s, player).Select(id => MilitaryModel.War(s, id)!).Select(w => PlayerWar(sim, w, player)).ToImmutableArray();
            var offers = s.Military.Offers.Where(o => o.To == player).Select(o =>
            {
                var w = MilitaryModel.War(s, o.War);
                return new PeaceOfferRow(o.Id, o.War, o.From, MilitaryActions.Describe(sim, o.Terms), w is null ? 0 : MilitaryModel.TermsCost(sim, w, o.From, o.Terms), Date(o.ExpiresDay));
            }).ToImmutableArray();
            return new PlayerMilitary(player, m.Manpower, m.ManpowerMax, m.Budget, m.Upkeep, m.Funding, m.WarExhaustion,
                m.DisarmedUntil > s.Clock.Date.DayNumber ? Date(m.DisarmedUntil) : null, p.GeneralCost, types, armies, generals, training, wars, offers, targets,
                Navy(sim, n, MilitaryModel.EquipmentCostIndex(p, s, n)), AirForce(sim, n, MilitaryModel.EquipmentCostIndex(p, s, n)), PlayerConflicts(sim, player))
            {
                FullFunding = Math.Max(m.Upkeep <= p.FundedFloorUnits * p.UnitUpkeep * ci ? 0 : m.Upkeep / p.LandShare,
                    Math.Max(m.NavyUpkeep / p.NavalBudgetShare, m.AirUpkeep / p.AirBudgetShare)),
                Reconstruction = m.Reconstruction, ReconstructionCost = m.ReconstructionCost, Damaged = DamagedShare(s, player),
                Fled = WarDamage.Totals(s, player).Fled, Sheltered = WarDamage.Totals(s, player).Sheltered,
                HostedAbroad = m.RefugeesHosted, RefugeeCost = m.RefugeeCost, ImmigrationPolicy = n.Politics.ImmigrationPolicy,
                Fronts = s.Military.Fronts.Where(f => f.Owner == player && f.Stance != "").Select(f => Front(sim, f)).ToImmutableArray(),
                Settlements = s.Military.Settlements.Where(x => x.From == player || x.To == player).Select(x => new SettlementRow(x.Kind, WarAims.Name(x.Kind),
                    x.From == player ? x.To : x.From, x.From == player, Date(x.UntilDay),
                    x.Kind == "demilitarize" ? string.Join(", ", x.Provinces.Select(i => sim.Map.Province(i).Name)) : "")).ToImmutableArray(),
            };
        }

        private static FrontRow Front(Simulation sim, FrontState f)
        {
            var s = sim.State;
            string Place(int id) => id > 0 ? sim.Map.Province(id).Name : "";
            string report = !MilitaryModel.AtWar(s, f.Owner, f.Enemy) ? "Watching the border"
                : f.Phase switch
                {
                    "gather" => $"Gathering in {Place(f.Staging)} to attack {Place(f.Target)}",
                    "attack" => $"Attacking {Place(f.Target)} together",
                    "exploit" => "Advancing",
                    _ => f.Stance == "hold" ? "Holding the line" : "Holding: no attack has good enough odds",
                };
            var armies = f.Armies.Select(id => MilitaryModel.Army(s, id)).OfType<ArmyState>().ToList();
            return new FrontRow(f.Id, f.Enemy, f.Stance, f.Objective, Place(f.Objective), report, f.Armies.ToImmutableArray(), Fronts.Power(sim, armies),
                s.Military.Armies.Where(a => a.Owner == f.Enemy).Sum(a => MilitaryModel.ArmyPower(sim, a)));
        }

        private static double DamagedShare(GameState s, int nation)
        {
            double gdp = 0, lost = 0;
            foreach (var pr in s.Provinces) if (pr.Owner == nation) { gdp += pr.Gdp; lost += pr.Gdp * pr.WarDamage; }
            return gdp > 0 ? lost / gdp : 0;
        }

        private static ImmutableArray<PlayerConflictRow> PlayerConflicts(Simulation sim, int player)
        {
            var s = sim.State;
            var cat = MilitaryCatalog.For(sim.Content);
            return s.Military.Conflicts.Where(c => c.Involves(player)).Select(c =>
            {
                bool inst = c.A == player;
                int other = inst ? c.B : c.A;
                string cb = Conflicts.BestCb(sim, player, other);
                return new PlayerConflictRow(c.Id, c.Name, other, inst, inst ? c.Score : -c.Score, inst ? c.LossesA : c.LossesB, inst ? c.LossesB : c.LossesA,
                    c.Months, c.Zone.ToImmutableArray(), cat.Cb(cb)?.Name ?? cb, Conflicts.EscalateProblem(sim, player, c), Conflicts.CeasefireAccepted(sim, c, other))
                    { OfferLapses = c.OfferTo == player ? Date(c.OfferUntil) : null };
            }).ToImmutableArray();
        }

        private static PlayerAir AirForce(Simulation sim, World.NationState n, double ci)
        {
            var s = sim.State;
            var p = MilitaryParams.For(sim.Content);
            var cat = MilitaryCatalog.For(sim.Content);
            var m = n.Military;
            var types = cat.Air.Select(t => new AirTypeRow(t.Id, t.Name, t.Role, t.Generations[Air.Generation(t, n)].Name, t.Air, t.Defense, t.Ground, t.Bombing,
                t.Supply, t.RangeKm, Air.WingUpkeep(p, t, ci), Air.BuildCost(p, t, ci), t.BuildDays, t.Manpower, t.Description,
                Air.BuildProblem(sim, n.Id, t.Index, 1))).ToImmutableArray();
            int today = s.Clock.Date.DayNumber;
            var wings = s.Military.AirWings.Where(w => w.Owner == n.Id).OrderBy(w => w.Id).Select(w =>
            {
                var t = cat.Air[w.Type];
                int region = Air.OperatingRegion(sim, w);
                var c = region > 0 ? Air.Contest(s, region, n.Id) : null;
                var army = w.Mission == "attach" ? MilitaryModel.Army(s, w.Army) : null;
                int shown = w.Mission == "attach" ? 0 : w.Region;
                return new AirWingRow(w.Id, w.Name, t.Name, t.Role, w.Size, w.Strength, w.Base, sim.Map.Province(w.Base).Name, w.Mission, Air.MissionName(w.Mission),
                    shown, shown > 0 ? sim.Map.Region(shown).Name : "", army?.Id ?? 0, army?.Name ?? "", w.ReadyDay > today ? Date(w.ReadyDay) : null,
                    c?.Superiority ?? -1, Air.AirPower(sim, w) + Air.GroundPower(sim, w) + Air.BombPower(sim, w), Air.MissionsFor(t).ToImmutableArray(), t.RangeKm);
            }).ToImmutableArray();
            var hangar = m.Hangar.Select(b => new TrainingRow(cat.Air[b.Type].Name, Date(b.ReadyDay))).ToImmutableArray();
            var sup = new double[sim.Map.Regions.Count];
            for (int i = 0; i < sup.Length; i++) sup[i] = -1;
            foreach (var c in s.Military.AirContests) if (c.Nation == n.Id) sup[c.Region - 1] = c.Superiority;
            var patrol = new bool[sim.Map.Regions.Count];
            foreach (var w in s.Military.AirWings)
            {
                if (w.Owner != n.Id) continue;
                int r = Air.OperatingRegion(sim, w);
                if (r > 0) patrol[r - 1] = true;
            }
            var geo = AirGeometry.For(sim.Map);
            var own = new SortedSet<int>();
            foreach (var pr in s.Provinces) if (pr.Controller == n.Id) own.Add(geo.RegionOf[pr.Id]);
            var reach = new double[sim.Map.Regions.Count];
            for (int r = 1; r <= reach.Length; r++)
            {
                double best = double.MaxValue;
                foreach (var o in own) best = Math.Min(best, geo.RegionKm(sim.Map, o, r));
                reach[r - 1] = best;
            }
            return new PlayerAir(m.AirBudget, m.AirUpkeep, m.AirFunding, m.Bombed, types, wings, hangar, ImmutableArray.Create(sup), ImmutableArray.Create(patrol),
                ImmutableArray.Create(reach));
        }

        private static PlayerNavy Navy(Simulation sim, World.NationState n, double ci)
        {
            var s = sim.State;
            var p = MilitaryParams.For(sim.Content);
            var cat = MilitaryCatalog.For(sim.Content);
            var m = n.Military;
            var types = cat.Ships.Select(t => new ShipTypeRow(t.Id, t.Name, t.Role, t.Generations[Naval.Generation(t, n)].Name, t.Attack, t.Defense, t.Air, t.Capacity,
                t.SpeedKm, Naval.ShipUpkeep(p, t, ci), Naval.BuildCost(p, t, ci), t.BuildDays, t.Manpower, t.Description,
                Naval.BuildProblem(sim, n.Id, t.Index, 1))).ToImmutableArray();
            var blockaded = new HashSet<int>(s.Military.Blockaded);
            var fleets = s.Military.Fleets.Where(f => f.Owner == n.Id).OrderBy(f => f.Id).Select(f =>
            {
                var groups = f.Ships.GroupBy(x => x.Type).OrderBy(g => g.Key).Select(g => new UnitGroupRow(cat.Ships[g.Key].Name, g.Count(), g.Average(x => x.Strength), 1)).ToImmutableArray();
                int dest = f.Path.Count > 0 ? f.Path[^1] : 0;
                int blk = f.Path.Count == 0 ? sim.Map.SeaZone(f.Location).CoastalProvinces.Count(x => blockaded.Contains(x) && MilitaryModel.AtWar(s, n.Id, s.Province(x).Controller)) : 0;
                return new FleetRow(f.Id, f.Name, f.Location, sim.Map.SeaZone(f.Location).Name, dest, dest > 0 ? sim.Map.SeaZone(dest).Name : "", f.Ships.Count, groups,
                    f.Ships.Count > 0 ? f.Ships.Average(x => x.Strength) : 0, Naval.FleetPower(sim, f), f.Retreating, blk, f.Path.ToImmutableArray());
            }).ToImmutableArray();
            var yard = m.Shipyard.Select(b => new TrainingRow(cat.Ships[b.Type].Name, Date(b.ReadyDay))).ToImmutableArray();
            return new PlayerNavy(m.NavyBudget, m.NavyUpkeep, m.NavyFunding, Naval.Capacity(sim, n.Id), Naval.CapacityUsed(s, n.Id), m.Blockade,
                Naval.HomeZone(sim, n), types, fleets, yard);
        }

        private static PlayerWarRow PlayerWar(Simulation sim, WarState w, int player)
        {
            var s = sim.State;
            var p = MilitaryParams.For(sim.Content);
            var cat = MilitaryCatalog.For(sim.Content);
            int side = w.Side(player);
            bool leader = player == w.AttackerLeader || player == w.DefenderLeader;
            int enemy = side == 1 ? w.DefenderLeader : w.AttackerLeader;
            var (total, lines) = MilitaryModel.Warscore(sim, w);
            double ws = side == 1 ? total : -total;
            var view = lines.Select(l => side == 1 ? l : new BreakdownLine(l.Label, -l.Value)).ToImmutableArray();
            var terms = new List<PeaceTermOption>();
            if (leader)
            {
                var mine = side == 1 ? w.Attackers : w.Defenders;
                foreach (var pr in s.Provinces.Where(x => x.Owner == enemy && mine.Contains(x.Controller)))
                {
                    var t = new PeaceTerm { Kind = "province", Province = pr.Id };
                    if (Deterrence.Strategy.Protected(s, enemy, player) && pr.Cores.Contains(enemy)) continue;
                    terms.Add(new PeaceTermOption("province", pr.Id, $"Take {sim.Map.Province(pr.Id).Name}", MilitaryModel.TermCost(sim, w, player, t)));
                }
                foreach (var t in cat.PeaceTerms.Where(t => t.Id != "province" &&
                    (t.Id != "regime_change" || !Deterrence.Strategy.Protected(s, enemy, player)) &&
                    (t.Id != "end_program" || s.Nation(enemy).Strategic.Project == Deterrence.Project.Acquisition)))
                    terms.Add(new PeaceTermOption(t.Id, 0, t.Name, MilitaryModel.TermCost(sim, w, player, new PeaceTerm { Kind = t.Id })));
            }
            var white = new List<PeaceTerm> { new() { Kind = "white" } };
            bool whiteOk = leader && MilitaryModel.PeaceAcceptance(sim, w, player, white).Accept;
            string goal = side == 1 ? (cat.Cb(w.Cb)?.Description ?? "") : "Defend ourselves.";
            return new PlayerWarRow(w.Id, w.Name, side, leader, ws, new Breakdown("Warscore (our view)", ws, "+0;-0;0", view),
                ws + p.PeaceExhaustionWeight * s.Nation(enemy).Military.WarExhaustion, terms.ToImmutableArray(),
                (side == 1 ? w.Attackers : w.Defenders).Where(x => x != player).ToImmutableArray(), (side == 1 ? w.Defenders : w.Attackers).ToImmutableArray(),
                s.Nation(player).Military.WarExhaustion, s.Nation(enemy).Military.WarExhaustion, cat.Cb(w.Cb)?.Name ?? w.Cb, goal, whiteOk);
        }
    }
}
