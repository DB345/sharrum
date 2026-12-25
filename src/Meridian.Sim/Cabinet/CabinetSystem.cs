using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Commands;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.Cabinet;

public record Policy(int Cash, int Legitimacy, int Influence, int Development, int Research, int Reserves, int Debt);
/// <summary><paramref name="Next"/> names the story step that follows; <paramref name="Act"/> is what happens between us and the other nation of the story.</summary>
public record Option(string Label, string Policy, string? Next = null, string? Act = null);
/// <summary>
/// A decision card. <paramref name="Eras"/> limits it to those ages (none = any), <paramref name="With"/> casts another nation as {with},
/// <paramref name="After"/> makes a follow-up card answer that policy, and <paramref name="Id"/> names a step of a story.
/// Saves hold the index of a card, so new cards go at the end of the list.
/// </summary>
public record Dossier(string Trigger, string Title, string Story, Option[] Options, int[]? Eras = null, string? Id = null, string? With = null, string? After = null);
public record Rules(int Interval, int Deadline, int Delay, int Cooldown, int Archive, int AiInterval,
    double Shortage, double Stress, double DebtRatio, int EarlyEnd, int FutureStart, int ProjectYears,
    double UrgentChance, double Margin, double Preferred, double PartnerShare, double PartnerSupply, double PartnerCost,
    double GuaranteeCost, double PressureCost, double PressureOpinion, double OpinionDecay, double JointOpinion,
    double MinRelation, double ScoreBoost, int MaxProjects, double ForecastEdge, double DriftApproval, double DriftMax, double DriftFade,
    double EraChance, double StoryChance, double Grievance, double JobLoss, double OpinionShift, Dossier[] Events, Dictionary<string,Policy> Policies)
{
    private static readonly ConditionalWeakTable<ContentDatabase,Rules> Cache = new();
    public static Rules For(Simulation sim) => Cache.GetValue(sim.Content, data =>
    {
        var rules = data.Documents["cabinet.json"].Deserialize<Rules>()!;
        foreach (var e in rules.Events)
        {
            foreach (var o in e.Options)
            {
                if (!rules.Policies.ContainsKey(o.Policy)) throw new InvalidDataException("Unknown policy in " + e.Title);
                if (o.Next is { } next && rules.Step(next) < 0) throw new InvalidDataException("Unknown next step in " + e.Title);
            }
            if (!e.Options.Any(o => rules.Policies[o.Policy] is { Cash: >= 0, Influence: >= 0, Debt: >= 0 }))
                throw new InvalidDataException("Missing free fallback in " + e.Title);
        }
        return rules;
    });

    /// <summary>The index of a story step, or -1.</summary>
    public int Step(string id) => Array.FindIndex(Events, e => e.Id == id);
}

public record Dispatch(int Id, int Day, string Category, string Title, string Detail, int Province = 0);
/// <summary><paramref name="With"/> is the other nation of a story (0 = none).</summary>
public record Case(int Id, int Index, int Due, int With = 0);
public record FollowUp(int Index, int Month, int With = 0);
public sealed class Office
{
    public int Next { get; set; } = 1;
    public int NextReview { get; set; }
    public Case? Pending { get; set; }
    public List<FollowUp> Queue { get; set; } = new();
    public SortedDictionary<int,int> Last { get; set; } = new();
    public List<Dispatch> News { get; set; } = new();
    public Figures? Previous { get; set; }
    public Section[] Report { get; set; } = [];
    public int ReportDay { get; set; }
    public bool HoldReady { get; set; }
}
public sealed class CabinetState
{
    public SortedDictionary<int, Office> Offices { get; set; } = new();
    public List<Project> Projects { get; set; } = new();
    public List<Offer> Offers { get; set; } = new();
    public int NextOffer { get; set; } = 1;
    public Office Get(int nation)
    {
        if (!Offices.TryGetValue(nation, out var desk)) Offices[nation] = desk = new();
        return desk;
    }
}

[CommandType("cabinet.answer")]
public sealed class Answer : IPlayerCommand
{
    public int Nation { get; set; }
    public int Id { get; set; }
    public int Choice { get; set; }
    public string? Validate(Simulation sim)
    {
        var s = sim.State;
        if (!s.IsHuman(Nation) || !s.Nation(Nation).Exists ||
            s.Cabinet.Offices.GetValueOrDefault(Nation)?.Pending is not { } c || c.Id != Id)
            return "This decision is no longer open.";
        var r = Rules.For(sim);
        var e = r.Events[c.Index];
        if (Choice < 0 || Choice >= e.Options.Length) return "Unknown response.";
        return CabinetSystem.Block(s.Nation(Nation),r.Policies[e.Options[Choice].Policy]);
    }
    public void Apply(Simulation sim) => CabinetSystem.Resolve(sim, sim.State.Nation(Nation), Choice);
}

[CommandType("cabinet.hold")]
public sealed class Hold : IPlayerCommand
{
    public int Nation { get; set; }
    public bool Enabled { get; set; }
    public string? Validate(Simulation sim) => sim.State.HumanNations.Contains(Nation) ? null : "Multiplayer seats only.";
    public void Apply(Simulation sim) => sim.State.Cabinet.Get(Nation).HoldReady = Enabled;
}

/// <summary>National decisions run after the monthly accounts. AI and deadline responses use the same costs and delayed consequences as the player.</summary>
public sealed class CabinetSystem : ISimSystem
{
    public string Name => "cabinet";
    public static int Month(GameState s) => s.Clock.Date.Year * 12 + s.Clock.Date.Month - 1;
    public static string DateOf(int month) => $"{month/12:D4}-{month%12+1:D2}-01";

    public static void Log(Simulation sim, int id, string category, string title, string body, int province = 0)
    {
        var s = sim.State;
        if (!s.IsHuman(id)) return;
        var desk = s.Cabinet.Get(id);
        desk.News.Add(new(desk.Next++,s.Clock.Date.DayNumber,category,title,body,province));
        if (desk.News.Count > Rules.For(sim).Archive) desk.News.RemoveAt(0);
    }

    public void OnDay(Simulation sim)
    {
        var s = sim.State;
        void Start(int id)
        {
            if (id > 0 && s.Nation(id).Exists)
                s.Cabinet.Get(id).Previous ??= Figures.Read(sim,s.Nation(id));
        }
        Start(s.PlayerNation);
        foreach (var id in s.HumanNations) Start(id);
    }

    private static double Funds(NationState n,int points) => n.Economy.Gdp * points / 10000;
    public static string? Block(NationState n, Policy p)
    {
        if (p.Cash < 0 && n.Economy.Treasury < -Funds(n,p.Cash)) return "Insufficient treasury";
        if (p.Debt < 0 && n.Economy.Debt < -Funds(n,p.Debt)) return "Debt below buyback";
        if (p.Influence < 0 && n.Diplomacy.Influence < -p.Influence) return "Insufficient influence";
        return null;
    }

    /// <summary>A card's words with the other nation's name filled in.</summary>
    public static string Words(GameState s, string text, int with) => with > 0 ? text.Replace("{with}", s.Nation(with).Name, StringComparison.Ordinal) : text;

    /// <summary>The follow-up card a policy leads to now: the one unseen for longest, or -1 when all were seen recently.</summary>
    private static int Follow(Office d, Rules r, string policy, int m)
    {
        int best = -1, since = int.MaxValue;
        for (int i = 0; i < r.Events.Length; i++)
        {
            if (r.Events[i].After != policy || d.Queue.Any(q => q.Index == i)) continue;
            int last = d.Last.GetValueOrDefault(i, -r.Cooldown);
            if (last + r.Cooldown <= m && last < since) { best = i; since = last; }
        }
        return best;
    }

    private static string? ActText(string? act, string name) => act switch
    {
        "friend" => $"relations with {name} improve", "offend" => $"relations with {name} suffer",
        "agree" => $"trade agreement with {name}", "pact" => $"non-aggression pact with {name}",
        "claim" => $"a claim against {name}", "clash" => $"border conflict with {name}", _ => null
    };

    public static string Effects(Simulation sim, NationState n, Option o, int with)
    {
        var rules = Rules.For(sim);
        var p = rules.Policies[o.Policy];
        int month = Month(sim.State);
        var desk = sim.State.Cabinet.Offices.GetValueOrDefault(n.Id);
        List<string> line = [];
        void Value(double x, string label) { if (x != 0) line.Add($"{x:+0.###;-0.###} {label}"); }
        Value(Funds(n,p.Cash),"bn treasury");
        Value(Funds(n,p.Debt),"bn debt");
        Value(Funds(n,p.Development),"bn development");
        Value(p.Legitimacy,"legitimacy");
        Value(p.Influence,"influence");
        Value(p.Research,"months of research");
        Value(p.Reserves,"% reserve pool");
        if (with > 0 && ActText(o.Act, sim.State.Nation(with).Name) is { } act) line.Add(act);
        if (o.Next is not null) line.Add("The story continues " + DateOf(month + rules.Delay));
        else if (desk is not null && Follow(desk, rules, o.Policy, month) >= 0) line.Add("Review " + DateOf(month + rules.Delay));
        return string.Join("   ·   ",line);
    }

    internal static void Resolve(Simulation sim, NationState n, int choice, bool expired = false)
    {
        var s = sim.State;
        var desk = s.Cabinet.Get(n.Id);
        var r = Rules.For(sim);
        int m = Month(s);
        int with = desk.Pending!.With;
        var e = r.Events[desk.Pending.Index];
        var o = e.Options[choice];
        var p = r.Policies[o.Policy];
        string effects = Effects(sim,n,o,with);
        if (!expired) Ideas.NationalDrive.Act(sim, n.Id, x => x.DecisionAnswer);
        Meridian.Sim.Finance.Ledger.Post(n.Economy, "Cabinet decisions", (Funds(n,p.Cash)));
        Meridian.Sim.Finance.Ledger.Debt(n.Economy, "Cabinet decisions", Math.Max(0,n.Economy.Debt + Funds(n,p.Debt)) - n.Economy.Debt);
        n.Economy.DevelopmentFund += Funds(n,p.Development);
        n.Politics.Legitimacy = Math.Clamp(n.Politics.Legitimacy + p.Legitimacy,0,100);
        n.Diplomacy.Influence = Math.Clamp(n.Diplomacy.Influence + p.Influence,0,DiplomacyParams.For(sim.Content).InfluenceMax);
        if (p.Reserves > 0) n.Military.Manpower = Math.Min(n.Military.ManpowerMax,n.Military.Manpower + p.Reserves * n.Military.ManpowerMax / 100);
        if (p.Research > 0)
            for (int i=0;i<n.Tech.Progress.Length;i++) n.Tech.Progress[i] += n.Tech.ResearchPoints * n.Tech.Focus[i] * p.Research / 12;
        if (o.Next is not null) desk.Queue.Add(new(r.Step(o.Next),m+r.Delay,with));
        else if (Follow(desk,r,o.Policy,m) is >= 0 and var next) desk.Queue.Add(new(next,m+r.Delay));
        desk.Pending = null;
        if (with > 0 && s.Nation(with).Exists) Act(sim,n.Id,with,o.Act);
        Log(sim,n.Id,"Decision",e.Title,(expired ? "Deadline passed. " : "") + o.Label + "\n" + effects);
        s.EconomyRevision++;
        DiplomacyModel.Touch(s);
    }

    /// <summary>The affordable answer that best fits the nation's state: what the AI, and a scripted player, chooses.</summary>
    public static int Prefer(GameState s, NationState n, Rules r, int index)
    {
        var options = r.Events[index].Options;
        return Enumerable.Range(0,options.Length).Where(j=>Block(n,r.Policies[options[j].Policy])==null).OrderByDescending(j=>
        {
            var p=r.Policies[options[j].Policy];
            if (n.Politics.Legitimacy < r.Stress) return p.Legitimacy;
            if (MilitaryModel.AtWar(s,n.Id)) return p.Reserves;
            if (n.Economy.DebtRatio >= r.DebtRatio) return -p.Debt;
            return p.Development + p.Research + p.Legitimacy;
        }).First();
    }

    /// <summary>What an answer does between us and the other nation of the story. An act the rules forbid now simply does not happen.</summary>
    private static void Act(Simulation sim, int me, int other, string? act)
    {
        var s = sim.State;
        double shift = Rules.For(sim).OpinionShift;
        void Opinion(double x)
        {
            DiplomacyActions.AddModifier(s, other, me, x > 0 ? "decision_kind" : "decision_harsh", x, 0.25);
            DiplomacyActions.AddModifier(s, me, other, x > 0 ? "decision_kind" : "decision_harsh", x / 2, 0.25);
        }
        switch (act)
        {
            case "friend": Opinion(shift); break;
            case "offend": Opinion(-shift); break;
            case "agree":
                Opinion(shift / 2);
                var tp = Trade.TradeParams.For(sim.Content);
                if (!Trade.TradeActions.HasAgreement(s.Market, me, other) && !MilitaryModel.AtWar(s, me, other)
                    && Trade.TradeActions.AgreementCount(s.Market, me) < Trade.TradeActions.MaxAgreements(tp, s.Nation(me).Economy)
                    && Trade.TradeActions.AgreementCount(s.Market, other) < Trade.TradeActions.MaxAgreements(tp, s.Nation(other).Economy))
                    Trade.TradeActions.Sign(s, me, other);
                break;
            case "pact":
                Opinion(shift);
                if (!MilitaryModel.AtWar(s, me, other) && DiplomacyActions.TreatyProblem(sim, "non_aggression", me, other) is null)
                    DiplomacyActions.Sign(sim, "non_aggression", me, other);
                break;
            case "claim":
                Opinion(-shift);
                s.Nation(me).Agency.Claims[other] = s.Clock.Date.DayNumber + Intelligence.IntelligenceParams.For(sim.Content).ClaimDays;
                break;
            case "clash":
                Opinion(-shift);
                if (Conflicts.StartProblem(sim, me, other) is null) Conflicts.Start(sim, me, other);
                break;
        }
    }

    /// <summary>The nation a story is about, or 0 when we have none that fits.</summary>
    private static int Cast(Simulation sim, NationState n, string role)
    {
        var s = sim.State;
        if (role == "rival")
            return n.Rivals.Where(x => x > 0 && s.Nation(x).Exists && !MilitaryModel.AtWar(s,n.Id,x)).OrderByDescending(x => s.Nation(x).Economy.Gdp).ThenBy(x => x).FirstOrDefault();
        if (role == "neighbour")
        {
            var near = Energy.EnergyModel.Neighbours(sim).Where(x => !x.Sea && (x.A == n.Id || x.B == n.Id)).Select(x => x.A == n.Id ? x.B : x.A)
                .Where(x => !MilitaryModel.AtWar(s,n.Id,x) && WarAims.Overlord(s,x) == 0).ToList();
            return near.Count == 0 ? 0 : near[s.Rng.NextInt(near.Count)];
        }
        return s.Nations.Where(x => x.Exists && x.Id != n.Id && !MilitaryModel.AtWar(s,n.Id,x.Id))
            .OrderByDescending(x => DiplomacyModel.Opinion(sim,x.Id,n.Id)).ThenBy(x => x.Id).Select(x => x.Id).FirstOrDefault();
    }

    /// <summary>The age whose questions a nation faces: its own, but never more than one behind the world's.</summary>
    public static int Age(GameState s, NationState n)
    {
        int top = 0;
        for (int i = 0; i < s.Tech.EraReached.Length; i++) if (s.Tech.EraReached[i] > 0) top = i;
        return Math.Max(n.Tech.Era, top - 1);
    }

    private static FollowUp? Pick(Simulation sim,NationState n,Office d,Rules r,int m)
    {
        var s = sim.State;
        while (d.Queue.FirstOrDefault(x => x.Month <= m) is {} f)
        {
            d.Queue.Remove(f);
            // A story ends early when its other nation is gone.
            if (f.With == 0 || s.Nation(f.With).Exists) return f;
        }
        if (m < d.NextReview) return null;
        d.NextReview = m + r.Interval;
        if (d.Last.Count == 0 && s.IsHuman(n.Id)) return new(0,m);
        int age = Age(s,n);
        bool war = MilitaryModel.AtWar(s,n.Id);
        bool Match(string k) => k switch
        {
            "war" => war, "peace" => !war, "normal" => true,
            "debt" => n.Economy.DebtRatio >= r.DebtRatio, "deficit" => n.Economy.Balance < 0,
            "unrest" => n.Politics.Legitimacy < r.Stress,
            "shortage" => n.Trade.Shortage.Any(x => x >= r.Shortage),
            "early" => s.Clock.Date.Year <= r.EarlyEnd, "future" => s.Clock.Date.Year >= r.FutureStart,
            "climate" or "water" => s.Climate.Stage > 0, "orbit" => true,
            "faction" => n.Politics.Factions.Any(x => x.Satisfaction < r.Grievance),
            "corporation" => s.Corporations.Corporations.Any(x => x.Home == n.Id),
            "ambition" => n.Ambitions.Current != "",
            "jobs" => n.Economy.Workforce.Unemployment >= r.JobLoss, _ => false
        };
        var pool = Enumerable.Range(0,r.Events.Length).Where(i=>Match(r.Events[i].Trigger)
            && (r.Events[i].Eras is not { } eras || eras.Contains(age))
            && (!d.Last.TryGetValue(i,out int when) || when + r.Cooldown <= m)).ToArray();
        // Stories are told one at a time.
        bool telling = d.Queue.Any(q => r.Events[q.Index].Id is not null);
        if (telling) pool = pool.Where(i => r.Events[i].Id is null).ToArray();
        else if (pool.Where(i => r.Events[i].Id is not null).ToArray() is { Length: > 0 } stories && s.Rng.Chance(r.StoryChance)) pool = stories;
        if (pool.Length==0) return null;
        var urgent = pool.Where(i=>r.Events[i].Trigger is "war" or "shortage" or "unrest" or "deficit").ToArray();
        if (urgent.Length>0 && s.Rng.Chance(r.UrgentChance)) pool=urgent;
        else if (pool.Where(i => r.Events[i].Eras is not null).ToArray() is { Length: > 0 } current && s.Rng.Chance(r.EraChance)) pool = current;
        while (pool.Length > 0)
        {
            int i = pool[s.Rng.NextInt(pool.Length)];
            if (r.Events[i].With is not { } role) return new(i,m);
            if (Cast(sim,n,role) is > 0 and var with) return new(i,m,with);
            pool = pool.Where(x => x != i).ToArray();
        }
        return null;
    }

    public void OnMonth(Simulation sim)
    {
        if (!sim.Content.Documents.ContainsKey("cabinet.json")) return;
        var s = sim.State;
        var r = Rules.For(sim);
        int m = Month(s);
        Ventures.Monthly(sim,r);
        foreach (var n in s.Nations)
        {
            if (!n.Exists || n.Tech.Progress.Length == 0) continue;
            bool human = s.IsHuman(n.Id);
            if (!human && (m+n.Id)%r.AiInterval!=0 && s.Cabinet.Offices.GetValueOrDefault(n.Id)?.Pending == null) continue;
            var desk=s.Cabinet.Get(n.Id);
            if (human)
            {
                n.Politics.Drift*=1-r.DriftFade;
                var now=Figures.Read(sim,n);
                desk.Report=now.Compare(desk.Previous ?? now,sim,n);
                desk.Previous=now;
                desk.ReportDay=s.Clock.Date.DayNumber;
            }
            if (desk.Pending is {} pending)
            {
                if (human && pending.Due > m) continue;
                var opts=r.Events[pending.Index].Options;
                // The quiet answer stands: never one that starts a quarrel.
                int quiet=Array.FindLastIndex(opts,o=>o.Act is not ("claim" or "clash") && Block(n,r.Policies[o.Policy])==null);
                Resolve(sim,n,quiet>=0 ? quiet : Array.FindLastIndex(opts,o=>Block(n,r.Policies[o.Policy])==null),true);
                // A government that does not answer looks absent, and people notice.
                if (human) n.Politics.Drift=Math.Min(r.DriftMax,n.Politics.Drift+r.DriftApproval);
                continue;
            }
            if (Pick(sim,n,desk,r,m) is not { } pick) continue;
            int i=pick.Index;
            desk.Last[i]=m;
            desk.Pending=new(desk.Next++,i,m+r.Deadline,pick.With);
            if (!human)
            {
                Resolve(sim,n,Prefer(s,n,r,i));
            }
        }
    }
}
