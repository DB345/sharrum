using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Meridian.Sim.Politics;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Diplomacy;

/// <summary>
/// Lookups derived from the diplomacy state (blocs per nation, treaties and modifiers per pair, trade agreements),
/// rebuilt whenever the diplomacy revision or the economy revision changes. Never saved: it is a pure function of the state.
/// </summary>
public sealed class DiplomacyIndex
{
    public long Revision { get; init; }
    public long EconomyRevision { get; init; }
    public int Nations { get; init; }
    /// <summary>Bloc list indexes per nation id (index 0 unused).</summary>
    public List<int>[] BlocsOf { get; init; } = Array.Empty<List<int>>();
    public Dictionary<long, List<Treaty>> Treaties { get; init; } = new();
    public Dictionary<long, List<OpinionModifier>> Modifiers { get; init; } = new();
    public Dictionary<long, double> History { get; init; } = new();
    public HashSet<long> TradeAgreements { get; init; } = new();
    /// <summary>Treaties per nation id (index 0 unused).</summary>
    public List<Treaty>[] TreatiesOf { get; init; } = Array.Empty<List<Treaty>>();

    public static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
    public static long Directed(int from, int to) => ((long)from << 32) | (uint)to;
}

/// <summary>Opinion, power, treaty acceptance and Council votes: the rules shared by the systems, the AI, commands and the UI.</summary>
public static class DiplomacyModel
{
    private static readonly ConditionalWeakTable<GameState, DiplomacyIndex> Indexes = new();

    [ThreadStatic] private static DiplomacyIndex? _lastIndex;
    [ThreadStatic] private static GameState? _lastIndexState;

    public static DiplomacyIndex Index(GameState s)
    {
        var w = s.Diplomacy;
        // Fast path: the index this thread used last, still current.
        if (ReferenceEquals(_lastIndexState, s) && _lastIndex is { } last && last.Revision == w.Revision && last.EconomyRevision == s.EconomyRevision && last.Nations == s.Nations.Count)
            return last;
        var idx = BuildOrFetch(s);
        _lastIndexState = s;
        _lastIndex = idx;
        return idx;
    }

    private static DiplomacyIndex BuildOrFetch(GameState s)
    {
        var w = s.Diplomacy;
        lock (Indexes)
            if (Indexes.TryGetValue(s, out var hit) && hit.Revision == w.Revision && hit.EconomyRevision == s.EconomyRevision && hit.Nations == s.Nations.Count)
                return hit;
        int n = s.Nations.Count;
        var blocs = new List<int>[n + 1];
        for (int i = 0; i <= n; i++) blocs[i] = new List<int>();
        for (int b = 0; b < w.Blocs.Count; b++)
        {
            if (!w.Blocs[b].Exists) continue;
            foreach (var m in w.Blocs[b].Members) if (m >= 1 && m <= n) blocs[m].Add(b);
        }
        var treaties = new Dictionary<long, List<Treaty>>(w.Treaties.Count);
        var of = new List<Treaty>[n + 1];
        for (int i = 0; i <= n; i++) of[i] = new List<Treaty>();
        foreach (var t in w.Treaties)
        {
            if (t.A >= 1 && t.A <= n) of[t.A].Add(t);
            if (t.B >= 1 && t.B <= n && t.B != t.A) of[t.B].Add(t);
            long k = DiplomacyIndex.Key(t.A, t.B);
            if (!treaties.TryGetValue(k, out var l)) treaties[k] = l = new List<Treaty>();
            l.Add(t);
        }
        var mods = new Dictionary<long, List<OpinionModifier>>(w.Modifiers.Count);
        foreach (var m in w.Modifiers)
        {
            long k = DiplomacyIndex.Directed(m.From, m.To);
            if (!mods.TryGetValue(k, out var l)) mods[k] = l = new List<OpinionModifier>();
            l.Add(m);
        }
        var hist = new Dictionary<long, double>();
        foreach (var h in w.History)
        {
            long k = DiplomacyIndex.Key(h.A, h.B);
            hist[k] = hist.GetValueOrDefault(k) + h.Opinion;
        }
        var agreements = new HashSet<long>(s.Market.Agreements.Count);
        foreach (var a in s.Market.Agreements) agreements.Add(DiplomacyIndex.Key(a.A, a.B));
        var idx = new DiplomacyIndex
        {
            Revision = w.Revision, EconomyRevision = s.EconomyRevision, Nations = n, BlocsOf = blocs, Treaties = treaties,
            Modifiers = mods, History = hist, TradeAgreements = agreements, TreatiesOf = of,
        };
        lock (Indexes) Indexes.AddOrUpdate(s, idx);
        return idx;
    }

    public static void Touch(GameState s) => s.Diplomacy.Revision++;

    public static int Today(GameState s) => s.Clock.Date.DayNumber;

    // ---- Treaties and blocs ----

    public static IEnumerable<Treaty> TreatiesBetween(GameState s, int a, int b)
        => Index(s).Treaties.TryGetValue(DiplomacyIndex.Key(a, b), out var l) ? l : Enumerable.Empty<Treaty>();

    public static bool HasTreaty(GameState s, string kind, int a, int b)
    {
        if (!Index(s).Treaties.TryGetValue(DiplomacyIndex.Key(a, b), out var treaties)) return false;
        foreach (var t in treaties)
            if (t.Kind == kind && (!DiplomacyCatalog.Directed(kind) || t.A == a)) return true;
        return false;
    }

    public static IEnumerable<BlocState> BlocsOf(GameState s, int nation)
    {
        var idx = Index(s);
        if (nation < 1 || nation >= idx.BlocsOf.Length) yield break;
        foreach (var b in idx.BlocsOf[nation]) yield return s.Diplomacy.Blocs[b];
    }

    public static IEnumerable<BlocState> SharedBlocs(GameState s, int a, int b)
    {
        var idx = Index(s);
        if (a < 1 || b < 1 || a >= idx.BlocsOf.Length || b >= idx.BlocsOf.Length) yield break;
        foreach (var x in idx.BlocsOf[a])
            if (idx.BlocsOf[b].Contains(x)) yield return s.Diplomacy.Blocs[x];
    }

    /// <summary>Allied by treaty or by a shared mutual-defence bloc.</summary>
    // ---- Rivalries: one military, one economic and one technology rival at most ----

    public static readonly string[] RivalKindIds = { "military", "economic", "technology" };

    /// <summary>The kind of <paramref name="a"/>'s rivalry with <paramref name="b"/>, or null.</summary>
    public static string? RivalKind(GameState s, int a, int b)
    {
        var n = s.Nation(a);
        if (!n.Rivals.Contains(b)) return null;
        return n.Diplomacy.RivalKinds.TryGetValue(b, out var k) ? k : "military";
    }

    /// <summary>A rivalry of this kind either way.</summary>
    public static bool Rivalry(GameState s, int a, int b, string kind) => RivalKind(s, a, b) == kind || RivalKind(s, b, a) == kind;

    public static bool MilitaryRivals(GameState s, int a, int b) => Rivalry(s, a, b, "military");

    /// <summary><paramref name="a"/>'s rival of this kind, or 0.</summary>
    public static int RivalOf(GameState s, int a, string kind)
    {
        foreach (var r in s.Nation(a).Rivals) if (RivalKind(s, a, r) == kind) return r;
        return 0;
    }

    public static IEnumerable<int> MilitaryRivalsOf(GameState s, NationState n) => n.Rivals.Where(r => RivalKind(s, n.Id, r) == "military");

    public static string RivalLabel(string kind) => kind switch { "economic" => "economic rival", "technology" => "technology rival", _ => "military rival" };

    /// <summary>How the rivalry's strength is measured: military power, GDP or technologies known.</summary>
    public static double RivalMeasure(DiplomacyParams p, NationState n, string kind) => kind switch
    {
        "economic" => n.Economy.Gdp, "technology" => n.Tech.KnownCount, _ => Power(p, n),
    };

    public static bool Allied(GameState s, int a, int b)
        => a != b && (HasTreaty(s, "alliance", a, b) || SharedBlocs(s, a, b).Any(x => x.MutualDefense));

    public static List<int> Allies(GameState s, int nation)
    {
        var set = new SortedSet<int>();
        foreach (var t in TreatiesOf(s, nation)) if (t.Kind == "alliance") set.Add(t.Other(nation));
        foreach (var b in BlocsOf(s, nation).Where(b => b.MutualDefense)) foreach (var m in b.Members) if (m != nation) set.Add(m);
        return set.ToList();
    }

    public static IReadOnlyList<Treaty> TreatiesOf(GameState s, int nation)
    {
        var idx = Index(s);
        return nation >= 1 && nation < idx.TreatiesOf.Length ? idx.TreatiesOf[nation] : Array.Empty<Treaty>();
    }

    public static int TreatyCount(GameState s, string kind, int nation, bool asA = false)
    {
        int c = 0;
        foreach (var t in TreatiesOf(s, nation)) if (t.Kind == kind && (!asA || t.A == nation)) c++;
        return c;
    }

    public static OpinionModifier? Modifier(GameState s, int from, int to, string kind)
        => Index(s).Modifiers.TryGetValue(DiplomacyIndex.Directed(from, to), out var l) ? l.FirstOrDefault(m => m.Kind == kind) : null;

    /// <summary>Pairs in a shared common market (A &lt; B, sorted): they trade as if under an agreement.</summary>
    public static List<(int A, int B)> CommonMarketPairs(GameState s)
    {
        var set = new SortedSet<(int, int)>();
        foreach (var b in s.Diplomacy.Blocs)
        {
            if (!b.Exists || !b.CommonMarket) continue;
            for (int i = 0; i < b.Members.Count; i++)
                for (int j = i + 1; j < b.Members.Count; j++)
                {
                    int x = b.Members[i], y = b.Members[j];
                    set.Add(x < y ? (x, y) : (y, x));
                }
        }
        return set.ToList();
    }

    /// <summary>Pairs that do not trade because of Council sanctions (A &lt; B, sorted).</summary>
    public static List<(int A, int B)> EmbargoPairs(GameState s)
    {
        var set = new SortedSet<(int, int)>();
        foreach (var x in s.Diplomacy.Council.Sanctions)
            foreach (var by in x.By)
                if (by != x.Target) set.Add(by < x.Target ? (by, x.Target) : (x.Target, by));
        foreach (var pair in Military.Brakes.EmbargoPairs(s)) set.Add(pair);
        return set.ToList();
    }

    public static bool Sanctioned(GameState s, int nation) => s.Diplomacy.Council.Sanctions.Any(x => x.Target == nation);

    // ---- Power and regime ----

    /// <summary>A rough measure of national power until armies exist: GDP weighted by military spending.</summary>
    public static double Power(DiplomacyParams p, NationState n)
        => Math.Max(0, n.Economy.Gdp) * (0.5 + p.PowerMilitaryWeight * Math.Max(0, n.Economy.Military))
            * (1 + p.PowerTierBonus * (int)n.Strategic.Tier);

    public static double WorldGdp(GameState s) => s.Nations.Where(n => n.Exists).Sum(n => Math.Max(0, n.Economy.Gdp));

    public static bool Democracy(PoliticsCatalog pc, NationState n) => pc.Governments[n.Politics.Government].Id == "democracy";
    public static bool Transitional(PoliticsCatalog pc, NationState n) => pc.Governments[n.Politics.Government].Id == "transitional";

    public static double CapitalKm(Simulation sim, int a, int b)
        => PoliticsModel.DistanceKm(sim.Map, sim.State.Nation(a).Capital, sim.State.Nation(b).Capital);

    // ---- Influence ----

    /// <summary>Monthly influence income and upkeep (upkeep lines are negative).</summary>
    public static (List<BreakdownLine> Income, List<BreakdownLine> Upkeep) InfluenceLines(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var w = s.Diplomacy;
        double world = WorldGdp(s);
        var income = new List<BreakdownLine> { new("Base", p.InfluenceBase) };
        double share = world > 0 ? Math.Max(0, n.Economy.Gdp) / world * 100 : 0;
        income.Add(new($"Economic weight ({share:0.0}% of world GDP)", Math.Round(p.InfluenceGdpWeight * Math.Sqrt(share), 2)));
        if (Council.IsPermanent(s, n.Id)) income.Add(new("Permanent Council seat", p.InfluencePermanentSeat));
        int led = w.Blocs.Count(b => b.Exists && b.Leader == n.Id);
        if (led > 0) income.Add(new($"Leading {led} bloc{(led == 1 ? "" : "s")}", p.InfluenceBlocLeader * led));
        int stronger = n.Rivals.Count(r => { var k = RivalKind(s, n.Id, r)!; return RivalMeasure(p, s.Nation(r), k) > RivalMeasure(p, n, k); });
        if (stronger > 0) income.Add(new("Standing up to stronger rivals", p.InfluenceRivalPower * stronger));
        var upkeep = new List<BreakdownLine>();
        int envoys = w.Envoys.Count(e => e.From == n.Id);
        if (envoys > 0) upkeep.Add(new($"Envoys ({envoys})", -p.ImproveCost * envoys));
        int guarantees = TreatyCount(s, "guarantee", n.Id, asA: true);
        if (guarantees > 0) upkeep.Add(new($"Guarantees ({guarantees})", -p.CostGuaranteeUpkeep * guarantees));
        return (income, upkeep);
    }

    // ---- Opinion ----

    /// <summary>How <paramref name="a"/> sees <paramref name="b"/> (−200..200).</summary>
    public static double Opinion(Simulation sim, int a, int b)
    {
        var c = CurrentCache(sim.State);
        if (c is null) return OpinionLines(sim, a, b, null);
        long key = DiplomacyIndex.Directed(a, b);
        if (!c.Values.TryGetValue(key, out var v)) c.Values[key] = v = OpinionLines(sim, a, b, null);
        return v;
    }

    private static OpinionCache? CurrentCache(GameState s)
    {
        var c = _cache;
        if (c is null || !ReferenceEquals(c.State, s)) return null;
        if (c.Revision != s.Diplomacy.Revision || c.EconomyRevision != s.EconomyRevision)
        {
            c.Values.Clear();
            c.Revision = s.Diplomacy.Revision;
            c.EconomyRevision = s.EconomyRevision;
        }
        return c;
    }

    private sealed class OpinionCache
    {
        public GameState State = null!;
        public long Revision = -1, EconomyRevision = -1;
        public readonly Dictionary<long, double> Values = new();
    }

    [ThreadStatic] private static OpinionCache? _cache;

    /// <summary>
    /// Memoizes opinions until the returned scope is disposed. Use it only around code during which nothing but diplomacy
    /// actions change the state (they bump the revision and clear it), such as the diplomacy AI's monthly turn.
    /// </summary>
    public static IDisposable CacheOpinions(GameState s)
    {
        _cache = new OpinionCache { State = s };
        return new CacheScope();
    }

    private sealed class CacheScope : IDisposable
    {
        public void Dispose() => _cache = null;
    }

    public static Breakdown OpinionBreakdown(Simulation sim, int a, int b, string title)
    {
        var lines = new List<BreakdownLine>();
        double v = OpinionLines(sim, a, b, lines);
        if (CurrentCache(sim.State) is { } cache) cache.Values[DiplomacyIndex.Directed(a, b)] = v;
        return new Breakdown(title, v, "+0;-0;0", lines.ToImmutableArray());
    }

    private static double OpinionLines(Simulation sim, int a, int b, List<BreakdownLine>? lines)
    {
        if (a == b) return 0;
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var pc = PoliticsCatalog.For(sim.Content);
        var idx = Index(s);
        var na = s.Nation(a);
        var nb = s.Nation(b);
        double v = 0;
        void L(string label, double x)
        {
            if (x == 0) return;
            v += x;
            lines?.Add(new BreakdownLine(label, x));
        }
        if (na.Crises.WaterDispute == b) L("Water scarcity", -na.Crises.Tension);
        if (na.Climate.Member && nb.Climate.OpinionLoss > 0)
            L(nb.Climate.Member ? "Missed climate target" : "Outside Climate Accords", -nb.Climate.OpinionLoss);
        if (idx.History.TryGetValue(DiplomacyIndex.Key(a, b), out var h))
        {
            double years = Math.Max(0, (Today(s) - s.Diplomacy.StartDay) / 365.25);
            L("History", Math.Round(h * Math.Pow(0.5, years / Math.Max(1, p.HistoryHalfLifeYears)), 1));
        }
        foreach (int id in idx.BlocsOf[a])
        {
            if (!idx.BlocsOf[b].Contains(id)) continue;
            var bloc = s.Diplomacy.Blocs[id];
            L(lines == null ? "" : $"Both in the {bloc.Name}", bloc.Opinion);
        }
        if (idx.Treaties.TryGetValue(DiplomacyIndex.Key(a, b), out var treaties))
        {
            foreach (var t in treaties)
                switch (t.Kind)
                {
                    case "alliance": L("Alliance", p.OpinionAlliance); break;
                    case "non_aggression": L("Non-aggression pact", p.OpinionNonAggression); break;
                    case "research": L("Research agreement", p.OpinionResearch); break;
                    case "access": L(t.A == b ? "We grant them military access" : "They grant us military access", p.OpinionAccess); break;
                    case "guarantee": L(t.A == b ? "They guarantee our independence" : "We guarantee their independence", t.A == b ? p.OpinionGuaranteeBy : p.OpinionGuaranteeOf); break;
                }
        }
        if (idx.TradeAgreements.Contains(DiplomacyIndex.Key(a, b))) L("Trade agreement", p.OpinionTradeAgreement);
        var ta = na.Trade;
        double total = ta.ExportValue + ta.ImportValue;
        if (total > 0)
            foreach (var tp in ta.Partners)
                if (tp.Nation == b)
                {
                    L("Trade ties", Math.Round(Math.Min(p.OpinionTradeShareMax, p.OpinionTradeShareWeight * (tp.Exports + tp.Imports) / total), 1));
                    break;
                }
        if (RivalKind(s, a, b) is { } ours)
            L("Our " + RivalLabel(ours), ours switch { "economic" => p.OpinionRivalEconomic, "technology" => p.OpinionRivalTechnology, _ => p.OpinionRival });
        if (RivalKind(s, b, a) is { } theirs)
            L("They see us as their " + RivalLabel(theirs), theirs switch { "economic" => p.OpinionRivaledEconomic, "technology" => p.OpinionRivaledTechnology, _ => p.OpinionRivaled });
        double sharedOp = 0;
        foreach (var r in na.Rivals)
            if (nb.Rivals.Contains(r))
                sharedOp += RivalKind(s, a, r) == "military" && RivalKind(s, b, r) == "military" ? p.OpinionSharedRival : p.OpinionSharedRivalOther;
        if (sharedOp > 0) L("Shared rivals", sharedOp);
        if (!Transitional(pc, na) && !Transitional(pc, nb))
        {
            if (na.Politics.Government == nb.Politics.Government) L("Same form of government", p.OpinionSameGovernment);
            else if (Democracy(pc, na) != Democracy(pc, nb)) L(Democracy(pc, na) ? "Not a democracy" : "A democracy", p.OpinionRegimeGap);
        }
        if (idx.Modifiers.TryGetValue(DiplomacyIndex.Directed(a, b), out var mods))
            foreach (var g in mods.GroupBy(m => m.Kind).OrderBy(g => g.Key, StringComparer.Ordinal))
                L(ModifierLabel(g.Key), Math.Round(g.Sum(m => m.Value), 1));
        double clamped = Math.Clamp(v, p.OpinionMin, p.OpinionMax);
        if (clamped != v) lines?.Add(new BreakdownLine("Limit", clamped - v));
        return clamped;
    }

    public static string ModifierLabel(string kind) => kind switch
    {
        "climate_incident" => "Unilateral climate intervention",
        "improved" => "Improved relations",
        "insulted" => "Insulted us",
        "condemned" => "Condemned at the Council",
        "condemned_us" => "Voted to condemn us",
        "sanctioned" => "Under sanctions we voted for",
        "sanctioned_us" => "Sanctioned us",
        "coalition" => "In a coalition against us",
        "corporate_lobby" => "Corporate lobbying",
        "nationalized" => "Nationalized our corporation",
        "corporate_client" => "Corporate client state",
        "corporate_client_home" => "Home of a corporation that took over a state",
        "recognized_us" => "Recognized our independence",
        "lent_to_us" => "Extended credit to us",
        "defaulted_on_us" => "Defaulted on our loan",
        "restructured_on_us" => "Restructured debt owed to us",
        "secession" => "Secession",
        "expelled_us" => "Expelled us from a bloc",
        "left_bloc" => "Left our bloc",
        "broke_treaty" => "Broke a treaty with us",
        "war" => "Declared war on us",
        "unjust_war" => "War without a cause",
        "aggression" => "Aggressive expansion",
        "declined_call" => "Refused our call to arms",
        "refused_refugees" => "Turned our refugees away",
        "sheltered_refugees" => "Sheltered our refugees",
        _ => kind,
    };

    // ---- Acceptance ----

    /// <summary>
    /// Why <paramref name="to"/> would or would not sign a treaty of <paramref name="kind"/> offered by <paramref name="from"/>.
    /// For guarantees and access, <paramref name="from"/> is the guarantor / the one asking for access.
    /// </summary>
    public static List<BreakdownLine> Acceptance(Simulation sim, string kind, int from, int to)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var pc = PoliticsCatalog.For(sim.Content);
        var nf = s.Nation(from);
        var nt = s.Nation(to);
        var lines = new List<BreakdownLine>();
        double baseV = kind switch
        {
            "alliance" => p.AiAcceptBaseAlliance, "guarantee" => p.AiAcceptBaseGuarantee, "access" => p.AiAcceptBaseAccess,
            "non_aggression" => p.AiAcceptBaseNonAggression, _ => p.AiAcceptBaseResearch,
        };
        lines.Add(new("Reluctance to new commitments", baseV));
        lines.Add(new("Opinion of them", Math.Round(p.AiAcceptOpinionWeight * Opinion(sim, to, from), 1)));
        if (kind is "alliance" or "guarantee" or "access")
        {
            int shared = 0;
            foreach (int r in nf.Rivals)
                if (RivalKind(s, from, r) == "military" && RivalKind(s, to, r) == "military") shared++;
            if (shared > 0) lines.Add(new("Shared rivals", shared * p.AiAcceptSharedRival));
        }
        double pf = Power(p, nf), pt = Power(p, nt);
        if (pf > 0 && pt > 0 && kind is "alliance" or "guarantee" or "non_aggression")
        {
            double rel = Math.Clamp(Math.Log10(pf / pt), -1, 1);
            // A non-aggression pact appeals to both sides of a power gap: the weaker wants it, the stronger does not mind.
            string label = kind == "non_aggression" ? (rel >= 0 ? "They are stronger" : "They are weaker and want peace") : rel >= 0 ? "They are stronger" : "They are weaker";
            if (kind == "non_aggression") rel = Math.Abs(rel);
            lines.Add(new(label, Math.Round(p.AiAcceptPowerWeight * rel, 1)));
        }
        if (kind is "alliance" or "access" or "guarantee" && CapitalKm(sim, from, to) > p.AiAcceptDistanceKm)
            lines.Add(new("Far away", p.AiAcceptDistancePenalty));
        if (kind is "alliance" or "research" && !Transitional(pc, nf) && !Transitional(pc, nt))
            lines.Add(new(Democracy(pc, nf) == Democracy(pc, nt) ? "Similar regime" : "Different regime", Democracy(pc, nf) == Democracy(pc, nt) ? p.AiAcceptRegime : -p.AiAcceptRegime));
        if (TradeActions.AreRivals(s, from, to)) lines.Add(new("Rivals", p.AiAcceptRival));
        if (kind == "alliance" && TreatyCount(s, "alliance", to) >= p.AllianceLimit) lines.Add(new("Too many alliances", p.AiAcceptFull));
        if (kind == "research")
        {
            if (TreatyCount(s, "research", to) >= p.ResearchMaxAgreements) lines.Add(new("Enough research agreements", p.AiAcceptFull));
            int kf = nf.Tech.KnownCount, kt = nt.Tech.KnownCount;
            if (kt > kf && kt > 0) lines.Add(new("They are behind us in technology", Math.Round(p.AiAcceptResearchGap * Math.Min(1, 5.0 * (kt - kf) / kt), 1)));
        }
        if (kind == "access" && Allied(s, from, to)) lines.Add(new("Allies", p.AiAcceptAllied));
        return lines;
    }

    public static bool Accepts(Simulation sim, string kind, int from, int to) => Acceptance(sim, kind, from, to).Sum(l => l.Value) > 0;
}
