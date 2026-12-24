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

public record Policy(int Cash, int Legitimacy, int Influence, int Development, int Research, int Reserves, int Debt, int Follow);
public record Option(string Label, string Policy);
public record Dossier(string Trigger, string Title, string Story, Option[] Options);
public record Rules(int Interval, int Deadline, int Delay, int Cooldown, int Archive, int AiInterval,
    double Shortage, double Stress, double DebtRatio, int EarlyEnd, int FutureStart, int ProjectYears,
    double UrgentChance, double Margin, double Preferred, double PartnerShare, double PartnerSupply, double PartnerCost,
    double GuaranteeCost, double PressureCost, double PressureOpinion, double OpinionDecay, double JointOpinion,
    double MinRelation, double ScoreBoost, int MaxProjects, double ForecastEdge, double DriftApproval, double DriftMax, double DriftFade, Dossier[] Events, Dictionary<string,Policy> Policies)
{
    private static readonly ConditionalWeakTable<ContentDatabase,Rules> Cache = new();
    public static Rules For(Simulation sim) => Cache.GetValue(sim.Content, data =>
    {
        var rules = data.Documents["cabinet.json"].Deserialize<Rules>()!;
        foreach (var e in rules.Events)
        {
            foreach (var o in e.Options)
            {
                var p = rules.Policies[o.Policy];
                if (p.Follow >= 0 && (p.Follow >= rules.Events.Length || rules.Events[p.Follow].Trigger != "follow"))
                    throw new InvalidDataException("Bad follow-up in " + e.Title);
            }
            if (!e.Options.Any(o => rules.Policies[o.Policy] is { Cash: >= 0, Influence: >= 0, Debt: >= 0 }))
                throw new InvalidDataException("Missing free fallback in " + e.Title);
        }
        return rules;
    });
}

public record Dispatch(int Id, int Day, string Category, string Title, string Detail, int Province = 0);
public record Case(int Id, int Index, int Due);
public record FollowUp(int Index, int Month);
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

    public static string Effects(NationState n, Policy p, int month, Rules rules)
    {
        List<string> line = [];
        void Value(double x, string label) { if (x != 0) line.Add($"{x:+0.###;-0.###} {label}"); }
        Value(Funds(n,p.Cash),"bn treasury");
        Value(Funds(n,p.Debt),"bn debt");
        Value(Funds(n,p.Development),"bn development");
        Value(p.Legitimacy,"legitimacy");
        Value(p.Influence,"influence");
        Value(p.Research,"months of research");
        Value(p.Reserves,"% reserve pool");
        if (p.Follow >= 0) line.Add("Review " + DateOf(month + rules.Delay));
        return string.Join("   ·   ",line);
    }

    internal static void Resolve(Simulation sim, NationState n, int choice, bool expired = false)
    {
        var s = sim.State;
        var desk = s.Cabinet.Get(n.Id);
        var r = Rules.For(sim);
        int m = Month(s);
        var e = r.Events[desk.Pending!.Index];
        var o = e.Options[choice];
        var p = r.Policies[o.Policy];
        Meridian.Sim.Finance.Ledger.Post(n.Economy, "Cabinet decisions", (Funds(n,p.Cash)));
        Meridian.Sim.Finance.Ledger.Debt(n.Economy, "Cabinet decisions", Math.Max(0,n.Economy.Debt + Funds(n,p.Debt)) - n.Economy.Debt);
        n.Economy.DevelopmentFund += Funds(n,p.Development);
        n.Politics.Legitimacy = Math.Clamp(n.Politics.Legitimacy + p.Legitimacy,0,100);
        n.Diplomacy.Influence = Math.Clamp(n.Diplomacy.Influence + p.Influence,0,DiplomacyParams.For(sim.Content).InfluenceMax);
        if (p.Reserves > 0) n.Military.Manpower = Math.Min(n.Military.ManpowerMax,n.Military.Manpower + p.Reserves * n.Military.ManpowerMax / 100);
        if (p.Research > 0)
            for (int i=0;i<n.Tech.Progress.Length;i++) n.Tech.Progress[i] += n.Tech.ResearchPoints * n.Tech.Focus[i] * p.Research / 12;
        if (p.Follow >= 0) desk.Queue.Add(new(p.Follow,m+r.Delay));
        desk.Pending = null;
        Log(sim,n.Id,"Decision",e.Title,(expired ? "Deadline passed. " : "") + o.Label + "\n" + Effects(n,p,m,r));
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

    private static int Pick(Simulation sim,NationState n,Office d,Rules r,int m)
    {
        var s = sim.State;
        if (d.Queue.FirstOrDefault(x => x.Month <= m) is {} f)
        {
            d.Queue.Remove(f);
            return f.Index;
        }
        if (m < d.NextReview) return -1;
        d.NextReview = m + r.Interval;
        if (d.Last.Count == 0 && s.IsHuman(n.Id)) return 0;
        bool war = MilitaryModel.AtWar(s,n.Id);
        bool Match(string k) => k switch
        {
            "war" => war, "peace" => !war, "normal" => true,
            "debt" => n.Economy.DebtRatio >= r.DebtRatio, "deficit" => n.Economy.Balance < 0,
            "unrest" => n.Politics.Legitimacy < r.Stress,
            "shortage" => n.Trade.Shortage.Any(x => x >= r.Shortage),
            "early" => s.Clock.Date.Year <= r.EarlyEnd, "future" => s.Clock.Date.Year >= r.FutureStart, _ => false
        };
        var pool = Enumerable.Range(0,r.Events.Length).Where(i=>Match(r.Events[i].Trigger)
            && (!d.Last.TryGetValue(i,out int when) || when + r.Cooldown <= m)).ToArray();
        if (pool.Length==0) return -1;
        var urgent = pool.Where(i=>r.Events[i].Trigger is "war" or "shortage" or "unrest" or "deficit").ToArray();
        if (urgent.Length>0 && s.Rng.Chance(r.UrgentChance)) pool=urgent;
        return pool[s.Rng.NextInt(pool.Length)];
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
                Resolve(sim,n,Array.FindLastIndex(opts,o=>Block(n,r.Policies[o.Policy])==null),true);
                // A government that does not answer looks absent, and people notice.
                if (human) n.Politics.Drift=Math.Min(r.DriftMax,n.Politics.Drift+r.DriftApproval);
                continue;
            }
            int i=Pick(sim,n,desk,r,m);
            if (i<0) continue;
            desk.Last[i]=m;
            desk.Pending=new(desk.Next++,i,m+r.Deadline);
            if (!human)
            {
                Resolve(sim,n,Prefer(s,n,r,i));
            }
        }
    }
}
