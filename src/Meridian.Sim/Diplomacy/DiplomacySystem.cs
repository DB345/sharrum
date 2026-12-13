using Meridian.Sim.Politics;
using Meridian.Sim.Systems;

namespace Meridian.Sim.Diplomacy;

/// <summary>
/// Monthly diplomacy: opinion modifiers fade and envoys build relations; influence is earned and spent on upkeep;
/// treaties lapse; blocs enforce their rules; Council sanctions expire; offers to the player expire; the Council meets
/// every council_session_months; and sanctions, recognition and research agreements set their economic effects.
/// </summary>
public sealed class DiplomacySystem : ISimSystem
{
    public string Name => "diplomacy";

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var w = s.Diplomacy;
        int today = s.Clock.Date.DayNumber;
        bool Alive(int id) => DiplomacyActions.Valid(s, id);

        // Gone nations drop out of everything.
        int before = w.Treaties.Count + w.Envoys.Count + w.Modifiers.Count + w.Offers.Count;
        w.Treaties.RemoveAll(t => !Alive(t.A) || !Alive(t.B));
        w.Envoys.RemoveAll(e => !Alive(e.From) || !Alive(e.To));
        w.Modifiers.RemoveAll(m => !Alive(m.From) || !Alive(m.To));
        w.Offers.RemoveAll(o => !Alive(o.From) || !Alive(o.To) || o.Expires <= today);
        if (w.Treaties.Count + w.Envoys.Count + w.Modifiers.Count + w.Offers.Count != before) DiplomacyModel.Touch(s);
        foreach (var n in s.Nations)
            if (n.Rivals.RemoveAll(r => !Alive(r)) > 0)
            {
                foreach (var r in n.Diplomacy.RivalKinds.Keys.Where(r => !Alive(r)).ToList()) n.Diplomacy.RivalKinds.Remove(r);
                DiplomacyModel.Touch(s);
            }

        // Envoys raise the target's opinion of the sender; other modifiers fade toward zero.
        var active = new HashSet<long>(w.Envoys.Select(e => DiplomacyIndex.Directed(e.To, e.From)));
        foreach (var e in w.Envoys)
        {
            var m = DiplomacyModel.Modifier(s, e.To, e.From, "improved");
            if (m is null) DiplomacyActions.AddModifier(s, e.To, e.From, "improved", Math.Min(p.ImproveMax, p.ImproveRate), p.ImproveDecay);
            else m.Value = Math.Min(p.ImproveMax, m.Value + p.ImproveRate);
        }
        foreach (var m in w.Modifiers)
        {
            if (m.Kind == "improved" && active.Contains(DiplomacyIndex.Directed(m.From, m.To))) continue;
            m.Value = m.Value > 0 ? Math.Max(0, m.Value - m.Decay) : Math.Min(0, m.Value + m.Decay);
        }
        if (w.Modifiers.RemoveAll(m => Math.Abs(m.Value) < 0.5) > 0) DiplomacyModel.Touch(s);

        // Treaties that lapse.
        var lapsed = w.Treaties.Where(t => t.Until > 0 && t.Until <= today).ToList();
        foreach (var t in lapsed)
        {
            w.Treaties.Remove(t);
            if (t.Involves(s.PlayerNation) && s.PlayerNation != 0) // the world log would drown in routine lapses
                DiplomacyActions.Log(sim, "lapse", t.A, t.B, $"The {DiplomacyActions.Label(t.Kind)} between {s.Nation(t.A).Name} and {s.Nation(t.B).Name} lapses.");
        }
        if (lapsed.Count > 0) { DiplomacyModel.Touch(s); s.EconomyRevision++; }

        Influence(sim, p);
        Blocs(sim, p);

        if (w.Council.Sanctions.RemoveAll(x => x.Until <= today || !Alive(x.Target)) > 0) s.EconomyRevision++;
        foreach (var x in w.Council.Sanctions) x.By.RemoveAll(b => !Alive(b));
        if (today >= w.Council.NextSessionDay)
        {
            Council.Session(sim);
            w.Council.NextSessionDay += (int)Math.Round(p.CouncilSessionMonths * 30.44);
        }
        ApplyEffects(sim);
    }

    private static void Influence(Simulation sim, DiplomacyParams p)
    {
        var s = sim.State;
        var w = s.Diplomacy;
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            var d = n.Diplomacy;
            var (income, upkeep) = DiplomacyModel.InfluenceLines(sim, n);
            d.InfluenceIncome = income.Sum(l => l.Value);
            d.InfluenceUpkeep = -upkeep.Sum(l => l.Value);
            d.Influence = Math.Min(p.InfluenceMax, d.Influence + d.InfluenceIncome - d.InfluenceUpkeep);
            if (d.Influence < 0)
            {
                // Bankrupt in influence: recall the last envoy.
                var last = w.Envoys.LastOrDefault(e => e.From == n.Id);
                if (last is not null) { w.Envoys.Remove(last); DiplomacyModel.Touch(s); }
                d.Influence = 0;
            }
        }
    }

    private static void Blocs(Simulation sim, DiplomacyParams p)
    {
        var s = sim.State;
        var pc = PoliticsCatalog.For(sim.Content);
        foreach (var b in s.Diplomacy.Blocs.ToList())
        {
            if (!b.Exists) continue;
            foreach (var m in b.Members.ToList())
                if (!DiplomacyActions.Valid(s, m)) DiplomacyActions.Leave(sim, b, m);
            if (!b.Exists) continue;
            if (!b.Members.Contains(b.Leader)) { b.Leader = DiplomacyActions.NewLeader(s, b); DiplomacyModel.Touch(s); }
            if (!b.DemocracyOnly) continue;
            foreach (var m in b.Members.ToList())
            {
                if (DiplomacyModel.Democracy(pc, s.Nation(m))) { b.Violations.Remove(m); continue; }
                int months = b.Violations.GetValueOrDefault(m) + 1;
                b.Violations[m] = months;
                if (months >= p.BlocExpelMonths) DiplomacyActions.Leave(sim, b, m, expelled: true);
                if (!b.Exists) break;
            }
        }
    }

    /// <summary>Sets the economic effects of diplomacy: output (sanctions, unrecognized), research (agreements, unions, a technology race) and the AI's military target (an arms race).</summary>
    public static void ApplyEffects(Simulation sim)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var w = s.Diplomacy;
        var research = new Dictionary<int, int>();
        foreach (var t in w.Treaties.Where(t => t.Kind == "research"))
        {
            research[t.A] = research.GetValueOrDefault(t.A) + 1;
            research[t.B] = research.GetValueOrDefault(t.B) + 1;
        }
        var sanctioned = new HashSet<int>(w.Council.Sanctions.Select(x => x.Target));
        var brakes = Military.Brakes.OutputFactors(sim);
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            double output = 1;
            if (!n.Diplomacy.Recognized) output *= p.UnrecognizedOutput;
            if (sanctioned.Contains(n.Id)) output *= p.SanctionOutput;
            output *= brakes[n.Id];
            double rp = 1 + p.ResearchBonus * Math.Min(p.ResearchMaxAgreements, research.GetValueOrDefault(n.Id));
            foreach (var b in DiplomacyModel.BlocsOf(s, n.Id)) rp += b.Research;
            // A technology rival level with or ahead of us spurs research; a stronger military rival starts an arms race.
            int tech = DiplomacyModel.RivalOf(s, n.Id, "technology");
            if (tech != 0 && s.Nation(tech).Tech.KnownCount >= n.Tech.KnownCount) rp += p.TechRaceResearch;
            int mil = DiplomacyModel.RivalOf(s, n.Id, "military");
            n.Economy.DiplomacyMilitary = mil != 0 && DiplomacyModel.Power(p, s.Nation(mil)) > p.ArmsRaceRatio * DiplomacyModel.Power(p, n) ? p.ArmsRaceMilitary : 1;
            n.Economy.DiplomacyOutput = output;
            n.Economy.DiplomacyResearch = rp;
        }
    }
}
