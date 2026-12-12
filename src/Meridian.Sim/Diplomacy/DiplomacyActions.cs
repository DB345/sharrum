using Meridian.Sim.Naming;
using Meridian.Sim.Politics;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Diplomacy;

/// <summary>Changes to the diplomatic state, with the checks shared by commands, the AI and the UI (a null problem means allowed).</summary>
public static class DiplomacyActions
{
    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    public static void Log(Simulation sim, string kind, int a, int b, string text)
    {
        var p = DiplomacyParams.For(sim.Content);
        var w = sim.State.Diplomacy;
        w.Events.Add(new DiplomaticEvent { Day = Today(sim.State), Kind = kind, A = a, B = b, Text = text });
        if (w.Events.Count > p.EventLog) w.Events.RemoveRange(0, w.Events.Count - p.EventLog);
    }

    public static void AddModifier(GameState s, int from, int to, string kind, double value, double decay)
    {
        if (from == to || from <= 0 || to <= 0) return;
        s.Diplomacy.Modifiers.Add(new OpinionModifier { From = from, To = to, Kind = kind, Value = value, Decay = decay });
        DiplomacyModel.Touch(s);
    }

    public static bool Valid(GameState s, int n) => n >= 1 && n <= s.Nations.Count && s.Nation(n).Exists;

    public static double Cost(DiplomacyParams p, string kind) => kind switch
    {
        "alliance" => p.CostAlliance, "guarantee" => p.CostGuarantee, "access" => p.CostAccess,
        "non_aggression" => p.CostNonAggression, "research" => p.CostResearch, _ => 0,
    };

    // ---- Treaties ----

    /// <summary>Why <paramref name="from"/> cannot offer this treaty to <paramref name="to"/> right now (null = it can).</summary>
    public static string? TreatyProblem(Simulation sim, string kind, int from, int to)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        if (!DiplomacyCatalog.TreatyKinds.Contains(kind)) return $"Unknown treaty '{kind}'.";
        if (from == to || !Valid(s, from) || !Valid(s, to)) return "No such nation.";
        if (DiplomacyModel.HasTreaty(s, kind, from, to) || (!DiplomacyCatalog.Directed(kind) && DiplomacyModel.HasTreaty(s, kind, to, from)))
            return "Already in force.";
        if (TradeActions.AreRivals(s, from, to)) return "Rivals sign nothing.";
        if (kind == "alliance" && DiplomacyModel.Allied(s, from, to)) return "Already allies through a bloc.";
        if (s.Nation(from).Diplomacy.Influence < Cost(p, kind)) return $"Needs {Cost(p, kind):0} influence.";
        if (kind == "alliance" && DiplomacyModel.TreatyCount(s, "alliance", from) >= p.AllianceLimit) return $"At most {p.AllianceLimit} alliances.";
        if (kind == "research" && DiplomacyModel.TreatyCount(s, "research", from) >= p.ResearchMaxAgreements) return $"At most {p.ResearchMaxAgreements} research agreements.";
        if (s.Diplomacy.Offers.Any(o => o.Kind == kind && o.From == from && o.To == to)) return "Already offered.";
        return null;
    }

    /// <summary>Signs a treaty (the offering side pays the influence).</summary>
    public static void Sign(Simulation sim, string kind, int from, int to)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        int a = from, b = to;
        if (!DiplomacyCatalog.Directed(kind) && a > b) (a, b) = (b, a);
        int years = kind switch { "non_aggression" => p.NonAggressionYears, "research" => p.ResearchYears, _ => 0 };
        s.Diplomacy.Treaties.Add(new Treaty { Kind = kind, A = a, B = b, Since = Today(s), Until = years > 0 ? Today(s) + (int)(years * 365.25) : 0 });
        SortTreaties(s);
        s.Nation(from).Diplomacy.Influence -= Cost(p, kind);
        s.Diplomacy.TreatiesSigned++;
        if (kind == "alliance") s.Diplomacy.AlliancesSigned++;
        DiplomacyModel.Touch(s);
        s.EconomyRevision++;
        string na = s.Nation(from).Name, nb = s.Nation(to).Name;
        Log(sim, kind, from, to, kind switch
        {
            "alliance" => $"{na} and {nb} sign an alliance.",
            "guarantee" => $"{na} guarantees the independence of {nb}.",
            "access" => $"{nb} grants military access to {na}.",
            "non_aggression" => $"{na} and {nb} sign a non-aggression pact.",
            _ => $"{na} and {nb} sign a research agreement.",
        });
    }

    private static void SortTreaties(GameState s)
        => s.Diplomacy.Treaties.Sort((x, y) => x.A != y.A ? x.A.CompareTo(y.A) : x.B != y.B ? x.B.CompareTo(y.B) : string.CompareOrdinal(x.Kind, y.Kind));

    /// <summary>Ends a treaty. Breaking one early (not a lapse) angers the other side.</summary>
    public static bool Cancel(Simulation sim, string kind, int by, int other, bool lapse = false)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        int removed = s.Diplomacy.Treaties.RemoveAll(t => t.Kind == kind && ((t.A == by && t.B == other) || (t.A == other && t.B == by)));
        if (removed == 0) return false;
        DiplomacyModel.Touch(s);
        s.EconomyRevision++;
        if (!lapse)
        {
            AddModifier(s, other, by, "broke_treaty", p.TreatyBreakOpinion, p.TreatyBreakDecay);
            Log(sim, "cancel", by, other, $"{s.Nation(by).Name} ends its {Label(kind)} with {s.Nation(other).Name}.");
        }
        return true;
    }

    public static string Label(string kind) => kind switch
    {
        "alliance" => "alliance", "guarantee" => "guarantee", "access" => "military access", "non_aggression" => "non-aggression pact",
        "research" => "research agreement", "bloc_invite" => "bloc invitation", _ => kind,
    };

    /// <summary>
    /// Offers a treaty: an AI target decides at once; the player gets an offer to answer.
    /// Returns null if signed, or the reason it was not (an offer to the player counts as "offered").
    /// </summary>
    public static string? Offer(Simulation sim, string kind, int from, int to)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var problem = TreatyProblem(sim, kind, from, to);
        if (problem is not null) return problem;
        if (to == s.PlayerNation && s.PlayerNation != 0)
        {
            s.Diplomacy.Offers.Add(new DiplomaticOffer { Id = s.Diplomacy.NextId++, Kind = kind, From = from, To = to, Expires = Today(s) + p.OfferDays });
            DiplomacyModel.Touch(s);
            return "offered";
        }
        if (!DiplomacyModel.Accepts(sim, kind, from, to)) return "Declined.";
        Sign(sim, kind, from, to);
        return null;
    }

    // ---- Relations ----

    public static string? EnvoyProblem(Simulation sim, int from, int to)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        if (from == to || !Valid(s, from) || !Valid(s, to)) return "No such nation.";
        if (s.Diplomacy.Envoys.Any(e => e.From == from && e.To == to)) return "Already improving relations.";
        if (s.Diplomacy.Envoys.Count(e => e.From == from) >= p.Envoys) return $"All {p.Envoys} envoys are busy.";
        return null;
    }

    public static void StartEnvoy(GameState s, int from, int to)
    {
        s.Diplomacy.Envoys.Add(new Envoy { From = from, To = to });
        s.Diplomacy.Envoys.Sort((x, y) => x.From != y.From ? x.From.CompareTo(y.From) : x.To.CompareTo(y.To));
        DiplomacyModel.Touch(s);
    }

    public static void StopEnvoy(GameState s, int from, int to)
    {
        if (s.Diplomacy.Envoys.RemoveAll(e => e.From == from && e.To == to) > 0) DiplomacyModel.Touch(s);
    }

    public static string? InsultProblem(Simulation sim, int from, int to)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        if (from == to || !Valid(s, from) || !Valid(s, to)) return "No such nation.";
        var last = s.Diplomacy.Modifiers.Where(m => m.From == to && m.To == from && m.Kind == "insulted").ToList();
        if (last.Count > 0 && last.Max(m => m.Value) < p.InsultOpinion + p.InsultDecay * p.InsultCooldownMonths) return "Insulted them too recently.";
        return null;
    }

    public static void Insult(Simulation sim, int from, int to)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        AddModifier(s, to, from, "insulted", p.InsultOpinion, p.InsultDecay);
        if (s.Nation(from).Rivals.Contains(to))
            s.Nation(from).Diplomacy.Influence = Math.Min(p.InfluenceMax, s.Nation(from).Diplomacy.Influence + p.InsultRivalInfluence);
        s.Diplomacy.Insults++;
        Log(sim, "insult", from, to, $"{s.Nation(from).Name} insults {s.Nation(to).Name}.");
    }

    // ---- Rivals ----

    /// <summary>Nations <paramref name="nation"/> may pick as a rival: near enough (or both great powers) and within a power ratio.</summary>
    public static List<int> RivalCandidates(Simulation sim, int nation)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var me = s.Nation(nation);
        double pm = DiplomacyModel.Power(p, me);
        double world = DiplomacyModel.WorldGdp(s);
        bool great = world > 0 && me.Economy.Gdp / world >= p.GreatPowerShare;
        var list = new List<int>();
        if (pm <= 0) return list;
        foreach (var o in s.Nations)
        {
            if (o.Id == nation || !o.Exists || o.Capital == 0 || o.Economy.Gdp <= 0) continue;
            double po = DiplomacyModel.Power(p, o);
            double ratio = po / pm;
            if (ratio > p.RivalPowerRatio || ratio < 1 / p.RivalPowerRatio) continue;
            bool otherGreat = world > 0 && o.Economy.Gdp / world >= p.GreatPowerShare;
            if (!(great && otherGreat) && DiplomacyModel.CapitalKm(sim, nation, o.Id) > p.RivalMaxKm) continue;
            list.Add(o.Id);
        }
        return list;
    }

    public static string? RivalProblem(Simulation sim, int nation, int rival)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var me = s.Nation(nation);
        if (me.Rivals.Contains(rival)) return "Already a rival.";
        if (DiplomacyModel.Allied(s, nation, rival)) return "An ally cannot be a rival.";
        if (!RivalCandidates(sim, nation).Contains(rival)) return "Too far away or too different in power to be a rival.";
        if (me.Rivals.Count >= p.RivalsMax && Today(s) - me.Diplomacy.RivalsChangedDay < p.RivalChangeYears * 365.25 && me.Diplomacy.RivalsChangedDay > 0)
            return $"Rivals can change every {p.RivalChangeYears} years.";
        if (me.Rivals.Count >= p.RivalsMax && me.Diplomacy.Influence < p.CostRival) return $"Needs {p.CostRival:0} influence.";
        return null;
    }

    /// <summary>Makes <paramref name="rival"/> a rival, dropping <paramref name="replace"/> (or the least fitting one) if all slots are full.</summary>
    public static void SetRival(Simulation sim, int nation, int rival, int replace = 0)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var me = s.Nation(nation);
        if (me.Rivals.Count >= p.RivalsMax)
        {
            int drop = replace != 0 && me.Rivals.Contains(replace) ? replace : me.Rivals.OrderByDescending(r => DiplomacyModel.Opinion(sim, nation, r)).ThenBy(r => r).First();
            me.Rivals.Remove(drop);
            me.Diplomacy.Influence -= p.CostRival;
        }
        me.Rivals.Add(rival);
        me.Rivals.Sort();
        me.Diplomacy.RivalsChangedDay = Today(s);
        s.Diplomacy.RivalChanges++;
        DiplomacyModel.Touch(s);
        s.EconomyRevision++;
        Log(sim, "rival", nation, rival, $"{me.Name} declares {s.Nation(rival).Name} a rival.");
    }

    public static void DropRival(Simulation sim, int nation, int rival)
    {
        var s = sim.State;
        if (!s.Nation(nation).Rivals.Remove(rival)) return;
        DiplomacyModel.Touch(s);
        s.EconomyRevision++;
    }

    /// <summary>Picks rivals by power, distance and dislike (the AI, and everyone at game start).</summary>
    public static List<int> BestRivals(Simulation sim, int nation)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var me = s.Nation(nation);
        double pm = DiplomacyModel.Power(p, me);
        var scored = new List<(double Score, int Id)>();
        foreach (var o in RivalCandidates(sim, nation))
        {
            if (DiplomacyModel.Allied(s, nation, o)) continue;
            double closeness = Math.Abs(Math.Log(DiplomacyModel.Power(p, s.Nation(o)) / pm)) / Math.Log(p.RivalPowerRatio);
            double km = DiplomacyModel.CapitalKm(sim, nation, o) / p.RivalMaxKm;
            double dislike = Math.Clamp(-DiplomacyModel.Opinion(sim, nation, o) / 100, -1, 2);
            scored.Add((closeness + Math.Min(2, km) - dislike, o));
        }
        scored.Sort((x, y) => x.Score != y.Score ? x.Score.CompareTo(y.Score) : x.Id.CompareTo(y.Id));
        return scored.Take(p.RivalsMax).Select(x => x.Id).OrderBy(x => x).ToList();
    }

    // ---- Blocs ----

    public static BlocState? Bloc(GameState s, int id) => s.Diplomacy.Blocs.FirstOrDefault(b => b.Id == id && b.Exists);

    /// <summary>Why <paramref name="nation"/> cannot apply to the bloc (null = it may apply; the members still vote).</summary>
    public static string? JoinProblem(Simulation sim, BlocState b, int nation, bool invited = false)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var pc = PoliticsCatalog.For(sim.Content);
        var n = s.Nation(nation);
        if (!b.Exists) return "The bloc no longer exists.";
        if (b.Members.Contains(nation)) return "Already a member.";
        if (!n.Diplomacy.Recognized) return "Unrecognized nations cannot join blocs.";
        if (b.DemocracyOnly && !DiplomacyModel.Democracy(pc, n)) return "Members must be democracies.";
        if (!invited && !InArea(sim, b, nation)) return "Outside the bloc's area.";
        if (b.Members.Any(m => TradeActions.AreRivals(s, m, nation))) return "A member is a rival.";
        if (b.MutualDefense && DiplomacyModel.BlocsOf(s, nation).Any(x => x.MutualDefense)) return "Already in a defence bloc.";
        if (b.Kind != "regional" && DiplomacyModel.BlocsOf(s, nation).Any(x => x.Kind == b.Kind && b.Kind == "economic")) return "Already in an economic union.";
        if (!invited && n.Diplomacy.Influence < p.CostJoinBloc) return $"Needs {p.CostJoinBloc:0} influence.";
        return null;
    }

    public static bool InArea(Simulation sim, BlocState b, int nation)
    {
        if (b.Continents.Count == 0 && b.Subregions.Count == 0) return true;
        var c = CountryOf(sim, nation);
        return (c.Continent.Length > 0 && b.Continents.Contains(c.Continent)) || (c.Subregion.Length > 0 && b.Subregions.Contains(c.Subregion));
    }

    /// <summary>Continent and subregion of a nation (its 1999 country, or its parent's for new nations).</summary>
    public static (string Continent, string Subregion) CountryOf(Simulation sim, int nation)
    {
        var s = sim.State;
        var n = s.Nation(nation);
        int guard = 0;
        while (n.StartCountry == 0 && n.Diplomacy.Parent != 0 && guard++ < 20) n = s.Nation(n.Diplomacy.Parent);
        var c = sim.Map.Countries.FirstOrDefault(x => x.Id == n.StartCountry);
        return c is null ? ("", "") : (c.Continent, c.Subregion);
    }

    /// <summary>How each member would vote on admitting <paramref name="nation"/> (true = yes), in member order.</summary>
    public static List<(int Member, bool Yes)> JoinVotes(Simulation sim, BlocState b, int nation)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        return b.Members.Select(m => (m, m == s.PlayerNation && s.PlayerNation != 0
            ? true // the player is asked through the UI before applying to a bloc it belongs to; as a member it never blocks by default
            : DiplomacyModel.Opinion(sim, m, nation) >= p.BlocJoinOpinion)).ToList();
    }

    public static bool JoinPasses(BlocState b, List<(int Member, bool Yes)> votes)
    {
        int yes = votes.Count(v => v.Yes);
        return b.Unanimous ? yes == votes.Count : yes * 2 > votes.Count;
    }

    /// <summary>Applies to join: returns null on admission, or why not.</summary>
    public static string? Apply(Simulation sim, BlocState b, int nation, bool invited = false)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var problem = JoinProblem(sim, b, nation, invited);
        if (problem is not null) return problem;
        if (!invited)
        {
            s.Nation(nation).Diplomacy.Influence -= p.CostJoinBloc;
            if (!JoinPasses(b, JoinVotes(sim, b, nation)))
            {
                Log(sim, "bloc_refused", nation, 0, $"The {b.Name} turns down {s.Nation(nation).Name}.");
                return "The members voted no.";
            }
        }
        Admit(sim, b, nation);
        return null;
    }

    public static void Admit(Simulation sim, BlocState b, int nation)
    {
        var s = sim.State;
        b.Members.Add(nation);
        b.Members.Sort();
        s.Diplomacy.BlocJoins++;
        DiplomacyModel.Touch(s);
        s.EconomyRevision++;
        Log(sim, "bloc_join", nation, 0, $"{s.Nation(nation).Name} joins the {b.Name}.");
    }

    public static void Leave(Simulation sim, BlocState b, int nation, bool expelled = false)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        if (!b.Members.Remove(nation)) return;
        b.Violations.Remove(nation);
        foreach (var m in b.Members)
            if (expelled) AddModifier(s, nation, m, "expelled_us", p.ExpelOpinion, p.BlocExitDecay);
            else AddModifier(s, m, nation, "left_bloc", p.LeaveOpinion, p.BlocExitDecay);
        if (expelled) s.Diplomacy.BlocExpulsions++; else s.Diplomacy.BlocLeaves++;
        Log(sim, expelled ? "bloc_expel" : "bloc_leave", nation, 0, expelled
            ? $"The {b.Name} expels {s.Nation(nation).Name}."
            : $"{s.Nation(nation).Name} leaves the {b.Name}.");
        if (b.Members.Count < 2)
        {
            b.Exists = false;
            s.Diplomacy.BlocsDissolved++;
            Log(sim, "bloc_dissolved", 0, 0, $"The {b.Name} dissolves.");
        }
        else if (b.Leader == nation) b.Leader = NewLeader(s, b);
        DiplomacyModel.Touch(s);
        s.EconomyRevision++;
    }

    public static int NewLeader(GameState s, BlocState b)
        => b.Members.OrderByDescending(m => s.Nation(m).Economy.Gdp).ThenBy(m => m).FirstOrDefault();

    /// <summary>Members vote to expel <paramref name="target"/>: yes where they dislike it; a simple majority of the others.</summary>
    public static bool ExpelVote(Simulation sim, BlocState b, int target, int proposer)
    {
        int yes = 0, total = 0;
        foreach (var m in b.Members)
        {
            if (m == target) continue;
            total++;
            if (m == proposer || DiplomacyModel.Opinion(sim, m, target) < 0) yes++;
        }
        return total > 0 && yes * 2 > total;
    }

    public static string? FoundProblem(Simulation sim, int founder, int partner, string kind)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        if (kind is not ("alliance" or "economic" or "regional")) return "Unknown bloc kind.";
        if (founder == partner || !Valid(s, founder) || !Valid(s, partner)) return "No such nation.";
        if (!s.Nation(founder).Diplomacy.Recognized || !s.Nation(partner).Diplomacy.Recognized) return "Unrecognized nations cannot found blocs.";
        if (s.Nation(founder).Diplomacy.Influence < p.CostFoundBloc) return $"Needs {p.CostFoundBloc:0} influence.";
        if (TradeActions.AreRivals(s, founder, partner)) return "Rivals do not found blocs together.";
        if (kind == "economic" && (DiplomacyModel.BlocsOf(s, founder).Any(b => b.Kind == "economic") || DiplomacyModel.BlocsOf(s, partner).Any(b => b.Kind == "economic")))
            return "Both must be outside any economic union.";
        return null;
    }

    /// <summary>Whether <paramref name="partner"/> would co-found a bloc with <paramref name="founder"/> (an alliance-like decision).</summary>
    public static bool AcceptsFounding(Simulation sim, int founder, int partner, string kind)
        => DiplomacyModel.Accepts(sim, kind == "alliance" ? "alliance" : "non_aggression", founder, partner);

    public static BlocState Found(Simulation sim, int founder, int partner, string kind)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var me = s.Nation(founder);
        var patterns = kind switch { "alliance" => p.BlocNamesAlliance, "economic" => p.BlocNamesEconomic, _ => p.BlocNamesRegional };
        var used = new HashSet<string>(s.Diplomacy.Blocs.Select(b => b.Name), StringComparer.Ordinal);
        string name = patterns.Select(x => x.Replace("{adj}", me.Adjective)).FirstOrDefault(x => !used.Contains(x))
            ?? $"{me.Adjective} {kind} bloc {s.Diplomacy.NextId}";
        var (continent, subregion) = CountryOf(sim, founder);
        var b = new BlocState
        {
            Id = s.Diplomacy.NextId++, Name = name, Short = new string(name.Split(' ').Where(w => w.Length > 0 && char.IsUpper(w[0])).Select(w => w[0]).ToArray()),
            Kind = kind, Color = p.BlocColors[s.Diplomacy.BlocsFounded % p.BlocColors.Length],
            Description = kind switch
            {
                "alliance" => "A mutual defence pact founded in our time.",
                "economic" => "A common market founded in our time.",
                _ => "A regional forum founded in our time.",
            },
            Members = new List<int> { founder, partner }.OrderBy(x => x).ToList(), Leader = founder,
            Continents = continent.Length > 0 ? new List<string> { continent } : new List<string>(),
            MutualDefense = kind == "alliance", CommonMarket = kind == "economic",
            Opinion = kind switch { "alliance" => p.NewBlocOpinionAlliance, "economic" => p.NewBlocOpinionEconomic, _ => p.NewBlocOpinionRegional },
            Research = kind == "economic" ? p.NewBlocResearch : 0, Founded = Today(s),
        };
        s.Diplomacy.Blocs.Add(b);
        me.Diplomacy.Influence -= p.CostFoundBloc;
        s.Diplomacy.BlocsFounded++;
        DiplomacyModel.Touch(s);
        s.EconomyRevision++;
        Log(sim, "bloc_founded", founder, partner, $"{me.Name} and {s.Nation(partner).Name} found the {b.Name}.");
        return b;
    }

    // ---- Recognition ----

    public static string? RecognizeProblem(GameState s, int by, int nation)
    {
        if (by == nation || !Valid(s, by) || !Valid(s, nation)) return "No such nation.";
        var d = s.Nation(nation).Diplomacy;
        if (d.Recognized) return "Already recognized by the world.";
        if (d.RecognizedBy.Contains(by)) return "We already recognize it.";
        if (d.Parent == by) return "We do not recognize a breakaway from ourselves.";
        return null;
    }

    public static void Recognize(Simulation sim, int by, int nation)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var d = s.Nation(nation).Diplomacy;
        d.RecognizedBy.Add(by);
        d.RecognizedBy.Sort();
        AddModifier(s, nation, by, "recognized_us", p.RecognitionOpinion, p.RecognitionDecay);
        int alive = s.Nations.Count(n => n.Exists && n.Id != nation);
        if (d.RecognizedBy.Count(x => s.Nation(x).Exists) >= p.RecognitionShare * alive) SetRecognized(sim, nation, "by most of the world");
    }

    public static void SetRecognized(Simulation sim, int nation, string how)
    {
        var s = sim.State;
        var d = s.Nation(nation).Diplomacy;
        if (d.Recognized) return;
        d.Recognized = true;
        s.Diplomacy.Recognitions++;
        DiplomacyModel.Touch(s);
        Log(sim, "recognized", nation, 0, $"{s.Nation(nation).Name} is recognized {how}.");
    }

    /// <summary>Called when a nation breaks away: it starts unrecognized, and the two sides resent each other.</summary>
    public static void OnSecession(Simulation sim, int parent, int child)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var d = s.Nation(child).Diplomacy;
        d.Recognized = false;
        d.Parent = parent;
        d.Born = Today(s);
        d.Influence = p.InfluenceStart / 2;
        d.RecognizedBy.Clear();
        AddModifier(s, parent, child, "secession", p.SecessionOpinion, p.SecessionDecay);
        AddModifier(s, child, parent, "secession", p.SecessionOpinion, p.SecessionDecay);
        s.Nation(child).Rivals = BestRivals(sim, child);
        DiplomacyModel.Touch(s);
    }

    // ---- Offers to the player ----

    public static void Answer(Simulation sim, DiplomaticOffer o, bool accept)
    {
        var s = sim.State;
        s.Diplomacy.Offers.Remove(o);
        DiplomacyModel.Touch(s);
        if (!Valid(s, o.From) || !Valid(s, o.To)) return;
        if (!accept)
        {
            Log(sim, "declined", o.To, o.From, $"{s.Nation(o.To).Name} declines {s.Nation(o.From).Name}'s {Label(o.Kind)}.");
            return;
        }
        if (o.Kind == "bloc_invite")
        {
            var b = Bloc(s, o.Bloc);
            if (b is not null && JoinProblem(sim, b, o.To, invited: true) is null) Admit(sim, b, o.To);
            return;
        }
        // The offering side still pays when the player accepts.
        if (TreatyProblemIgnoringOffer(sim, o.Kind, o.From, o.To) is null) Sign(sim, o.Kind, o.From, o.To);
    }

    private static string? TreatyProblemIgnoringOffer(Simulation sim, string kind, int from, int to)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        if (DiplomacyModel.HasTreaty(s, kind, from, to) || (!DiplomacyCatalog.Directed(kind) && DiplomacyModel.HasTreaty(s, kind, to, from))) return "Already in force.";
        if (TradeActions.AreRivals(s, from, to)) return "Rivals.";
        if (kind == "alliance" && (DiplomacyModel.TreatyCount(s, "alliance", from) >= p.AllianceLimit || DiplomacyModel.TreatyCount(s, "alliance", to) >= p.AllianceLimit)) return "Too many alliances.";
        return null;
    }
}
