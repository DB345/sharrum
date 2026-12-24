using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Finance;
using Meridian.Sim.Military;
using Meridian.Sim.Politics;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Ages;

/// <summary>
/// The rule each age adds (docs/AGES.md): algorithms that govern and take jobs, power that is plentiful while water and rare earths run short,
/// and a limited number of places in orbit. Every rule is off until a nation reaches its age.
/// </summary>
public static class AgeRules
{
    public const int Ai = 1, Automation = 2, Orbital = 3;

    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    public static void Log(Simulation sim, string kind, int a, int b, string text)
    {
        var w = sim.State.Ages;
        w.Events.Add(new(Today(sim.State), kind, a, b, text));
        if (w.Events.Count > 60) w.Events.RemoveAt(0);
        foreach (int id in new[] { a, b }.Distinct()) if (id > 0) Cabinet.CabinetSystem.Log(sim, id, "Age", text, "");
    }

    // ---- Effects ----

    /// <summary>What the regime, plentiful power and places in orbit add to a nation's technology effects.</summary>
    public static void AddEffects(AgeCatalog cat, GameState s, NationState n, TechModifiers m)
    {
        if (!cat.On) return;
        if (n.Age.Regime > 0 && n.Age.Regime < cat.Regimes.Count) foreach (var e in cat.RegimeEffects[n.Age.Regime]) m.Add(e);
        if (cat.PowerTech < n.Tech.Known.Length && n.Tech.Known[cat.PowerTech]) foreach (var e in cat.PowerEffects) m.Add(e);
        foreach (var k in s.Ages.Stakes)
            if (k.Owner == n.Id && cat.StakeIndex(k.Kind) is >= 0 and var i) foreach (var e in cat.StakeEffects[i]) m.Add(e);
    }

    private static void Refresh(Simulation sim, NationState n)
    {
        TechModel.Recompute(TechCatalog.For(sim.Content), Trade.GoodsCatalog.For(sim.Content).Count, sim.State, n);
        sim.State.EconomyRevision++;
    }

    /// <summary>How a good's demand has changed since the Automation Age began in this nation (1 = no change).</summary>
    public static double Demand(AgeCatalog cat, NationState n, int good, int today)
    {
        if (n.Age.AutomationDay == 0 || good >= cat.Demand.Length) return 1;
        double t = Math.Clamp((today - n.Age.AutomationDay) / (365.25 * cat.DemandYears), 0, 1);
        return 1 + (cat.Demand[good] - 1) * t;
    }

    /// <summary>Jobs lost to machines this month, as a share of the workforce.</summary>
    public static double JobLoss(AgeCatalog cat, NationState n)
    {
        if (!cat.On || n.Tech.Era < Ai) return 0;
        int known = 0;
        foreach (int t in cat.JobTechs) if (t < n.Tech.Known.Length && n.Tech.Known[t]) known++;
        return known * cat.Jobs.Monthly * (n.Tech.Era >= Orbital ? cat.Jobs.SettledShare : 1);
    }

    // ---- Who decides ----

    public static string? RegimeProblem(Simulation sim, int nation, int regime)
    {
        var s = sim.State;
        var cat = AgeCatalog.For(sim.Content);
        if (!DiplomacyActions.Valid(s, nation)) return "No such nation.";
        if (!cat.On || regime < 0 || regime >= cat.Regimes.Count) return "Unknown form of government.";
        var a = s.Nation(nation).Age;
        if (a.Regime == regime) return "Already in force.";
        if (s.Nation(nation).Tech.Era < Ai) return "Opens in the AI Age.";
        double left = cat.RegimeYears - (Today(s) - a.RegimeDay) / 365.25;
        if (a.RegimeDay > 0 && left > 0) return $"We can change this again in {Math.Ceiling(left):0} years.";
        return null;
    }

    public static void SetRegime(Simulation sim, int nation, int regime)
    {
        var n = sim.State.Nation(nation);
        n.Age.Regime = regime;
        n.Age.RegimeDay = Today(sim.State);
        Refresh(sim, n);
    }

    // ---- Water ----

    /// <summary>Share of the water a nation needs that rain, rivers and works provide.</summary>
    public static double WaterCoverage(Simulation sim, NationState n, IReadOnlyList<int> provinces)
    {
        var s = sim.State;
        var cat = AgeCatalog.For(sim.Content);
        var w = cat.Water;
        double rain = 0;
        foreach (int id in provinces)
        {
            var d = sim.Map.Province(id);
            if (!s.Province(id).Flooded) rain += d.AreaKm2 * cat.Rain[(int)d.Climate];
        }
        double supply = rain * 1e6 * w.Usable * Math.Max(0.2, 1 - w.StageLoss * s.Climate.Stage);
        double years = n.Age.AutomationDay == 0 ? 0 : Math.Clamp((Today(s) - n.Age.AutomationDay) / (365.25 * cat.DemandYears), 0, 1);
        double need = Math.Max(1, n.Economy.Population) * w.NeedPerHead * (1 + w.Growth * years);
        double coverage = Math.Max(w.Floor, supply / need) + n.Age.Works * w.WorksGain;
        if (Member(sim, n.Id, "water_grid")) coverage += w.GridGain;
        return Math.Clamp(coverage, 0, 1);
    }

    /// <summary>Is the nation part of a finished world project with this flag?</summary>
    public static bool Member(Simulation sim, int nation, string flag)
    {
        if (!sim.State.Tech.Flags.Contains(flag)) return false;
        var cat = TechCatalog.For(sim.Content);
        return sim.State.Tech.Projects.Any(p => p.Completed && cat.Projects[p.Project].Flag == flag && p.Members.Contains(nation));
    }

    public static double WorksPrice(Simulation sim, NationState n)
    {
        var cat = AgeCatalog.For(sim.Content);
        bool power = cat.PowerTech < n.Tech.Known.Length && n.Tech.Known[cat.PowerTech];
        return n.Economy.Gdp * cat.Water.WorksCost * (power ? cat.Water.WorksFusion : 1);
    }

    public static string? WorksProblem(Simulation sim, int nation)
    {
        var s = sim.State;
        var cat = AgeCatalog.For(sim.Content);
        if (!cat.On || !DiplomacyActions.Valid(s, nation)) return "No such nation.";
        var n = s.Nation(nation);
        if (n.Tech.Era < Automation) return "Opens in the Automation and Fusion Age.";
        if (n.Age.Building > 0) return $"Water works are under construction ({n.Age.Building} months left).";
        if (n.Age.Works >= cat.Water.WorksMax) return "Every coast and river we have is in use.";
        if (n.Age.Water >= 1) return "We have all the water we need.";
        return n.Economy.Treasury < WorksPrice(sim, n) ? "Insufficient treasury." : null;
    }

    public static void BuildWorks(Simulation sim, int nation)
    {
        var n = sim.State.Nation(nation);
        Ledger.Post(n.Economy, "Water works", -WorksPrice(sim, n));
        n.Age.Building = AgeCatalog.For(sim.Content).Water.WorksMonths;
        sim.State.EconomyRevision++;
    }

    // ---- Orbit ----

    public static int Held(GameState s, int nation) { int c = 0; foreach (var k in s.Ages.Stakes) if (k.Owner == nation) c++; return c; }
    public static int Free(AgeCatalog cat, GameState s, int kind) => cat.Stakes[kind].Count - s.Ages.Stakes.Count(k => k.Kind == cat.Stakes[kind].Id);

    /// <summary>How many places in orbit a nation of this size can run.</summary>
    public static int OrbitLimit(Simulation sim, int nation)
    {
        var o = AgeCatalog.For(sim.Content).Orbit;
        return o.Limit + (int)(o.LimitPerShare * sim.State.Nation(nation).Economy.Gdp / Math.Max(1e-9, DiplomacyModel.WorldGdp(sim.State)));
    }

    public static double OrbitPrice(Simulation sim, NationState n) => n.Economy.Gdp * AgeCatalog.For(sim.Content).Orbit.Cost;

    private static string? OrbitBase(Simulation sim, int nation, string kind)
    {
        var s = sim.State;
        var cat = AgeCatalog.For(sim.Content);
        if (!cat.On || !DiplomacyActions.Valid(s, nation)) return "No such nation.";
        if (cat.StakeIndex(kind) < 0) return "Unknown place.";
        var n = s.Nation(nation);
        if (n.Tech.Era < Orbital && !(cat.OrbitTech < n.Tech.Known.Length && n.Tech.Known[cat.OrbitTech])) return $"Needs {TechCatalog.For(sim.Content).Techs[cat.OrbitTech].Name}.";
        int limit = OrbitLimit(sim, nation);
        if (Held(s, nation) >= limit) return $"Our economy can run {limit} places in orbit.";
        return n.Economy.Treasury < OrbitPrice(sim, n) ? "Insufficient treasury." : null;
    }

    public static string? ClaimProblem(Simulation sim, int nation, string kind)
        => OrbitBase(sim, nation, kind) ?? (Free(AgeCatalog.For(sim.Content), sim.State, AgeCatalog.For(sim.Content).StakeIndex(kind)) > 0 ? null : "Every place here is taken.");

    public static void Claim(Simulation sim, int nation, string kind)
    {
        var s = sim.State;
        var n = s.Nation(nation);
        Ledger.Post(n.Economy, "Orbit", -OrbitPrice(sim, n));
        s.Ages.Stakes.Add(new Stake { Kind = kind, Owner = nation, SinceDay = Today(s) });
        Refresh(sim, n);
    }

    public static string? ContestProblem(Simulation sim, int nation, int target, string kind)
    {
        var s = sim.State;
        if (OrbitBase(sim, nation, kind) is { } problem) return problem;
        var cat = AgeCatalog.For(sim.Content);
        if (target == nation || !DiplomacyActions.Valid(s, target)) return "No such nation.";
        if (!s.Ages.Stakes.Any(k => k.Kind == kind && k.Owner == target)) return "They hold no place there.";
        if (Free(cat, s, cat.StakeIndex(kind)) > 0) return "There is still a free place. Claim that instead.";
        if (DiplomacyModel.Allied(s, nation, target)) return "They are our ally.";
        if (s.Ages.Quarrels.Any(q => q.By == nation && q.Against == target)) return "Our last attempt is not forgotten yet.";
        return s.Nation(nation).Diplomacy.Influence < cat.Orbit.ContestInfluence ? $"Needs {cat.Orbit.ContestInfluence:0} influence." : null;
    }

    /// <summary>The chance that a contest succeeds: our economy against theirs.</summary>
    public static double ContestChance(Simulation sim, int nation, int target)
    {
        double a = sim.State.Nation(nation).Economy.Gdp, b = sim.State.Nation(target).Economy.Gdp;
        return AgeCatalog.For(sim.Content).Orbit.ContestChance * 2 * a / Math.Max(1e-9, a + b) * 0.5 + 0.1;
    }

    public static void Contest(Simulation sim, int nation, int target, string kind)
    {
        var s = sim.State;
        var cat = AgeCatalog.For(sim.Content);
        var n = s.Nation(nation);
        Ledger.Post(n.Economy, "Orbit", -OrbitPrice(sim, n));
        n.Diplomacy.Influence -= cat.Orbit.ContestInfluence;
        MilitaryActions.AddOrMerge(s, target, nation, "orbit", cat.Orbit.ContestOpinion, 0.3);
        s.Ages.Quarrels.Add(new OrbitQuarrel { By = nation, Against = target, UntilDay = Today(s) + (int)(365.25 * cat.Orbit.ContestYears) });
        string place = cat.Stakes[cat.StakeIndex(kind)].Name.ToLowerInvariant();
        if (s.Rng.Chance(ContestChance(sim, nation, target)))
        {
            Move(sim, target, nation, 1, kind);
            Log(sim, "orbit", nation, target, $"{n.Name} takes a place in {place} from {s.Nation(target).Name}.");
        }
        else Log(sim, "orbit", nation, target, $"{n.Name} fails to take a place in {place} from {s.Nation(target).Name}.");
        MilitaryModel.Touch(s);
        DiplomacyModel.Touch(s);
    }

    /// <summary>Hands places in orbit from one nation to another, the newest first.</summary>
    public static void Move(Simulation sim, int from, int to, int count, string kind = "")
    {
        var s = sim.State;
        for (int i = s.Ages.Stakes.Count - 1; i >= 0 && count > 0; i--)
        {
            var k = s.Ages.Stakes[i];
            if (k.Owner != from || kind != "" && k.Kind != kind) continue;
            k.Owner = to;
            k.SinceDay = Today(s);
            count--;
        }
        Refresh(sim, s.Nation(from));
        Refresh(sim, s.Nation(to));
    }

    /// <summary>Did the target try to take our place in orbit, recently enough to fight over?</summary>
    public static bool Quarrel(GameState s, int nation, int target)
    {
        foreach (var q in s.Ages.Quarrels) if (q.By == target && q.Against == nation && Held(s, target) > 0) return true;
        return false;
    }

    // ---- Land ----

    /// <summary>Homes the sea or the heat has taken: provinces under water, and those too hot to work in.</summary>
    public static int Lost(Simulation sim, int nation) => sim.State.Provinces.Count(x => x.Owner == nation && x.Flooded);

    public static double LandPrice(Simulation sim, int province)
        => Math.Max(0.1, sim.State.Province(province).Gdp) * AgeCatalog.For(sim.Content).Land.Price;

    /// <summary>Why a nation cannot buy this province to resettle its people (null = the owner agrees).</summary>
    public static string? LandProblem(Simulation sim, int nation, int province)
    {
        var s = sim.State;
        var cat = AgeCatalog.For(sim.Content);
        if (!cat.On || !DiplomacyActions.Valid(s, nation) || province < 1 || province > s.Provinces.Count) return "No such place.";
        var l = cat.Land;
        var x = s.Province(province);
        if (s.Climate.Stage < l.Stage) return "Nobody sells land for this yet.";
        if (Lost(sim, nation) == 0) return "The sea has taken none of our provinces.";
        if (x.Owner == 0 || x.Owner == nation || x.Flooded) return "Not for sale.";
        var o = s.Nation(x.Owner);
        if (x.Controller != x.Owner || x.Id == o.Capital) return "Not for sale.";
        if (s.Nation(nation).Age.LandDay > 0 && Today(s) - s.Nation(nation).Age.LandDay < 365.25 * l.Years) return $"We bought land less than {l.Years} years ago.";
        if (s.Provinces.Count(p => p.Owner == x.Owner && !p.Flooded) < 6) return $"{o.Name} has no land to spare.";
        if (x.Population / Math.Max(1, sim.Map.Province(province).AreaKm2) > l.MaxDensity) return "Too many people live there.";
        if (!MilitaryModel.Neighbours(sim.Map, province).Any(q => s.Province(q).Owner == nation) && !(sim.Map.Province(province).Coastal)) return "It touches neither our land nor the sea.";
        if (MilitaryModel.AtWar(s, nation) || MilitaryModel.AtWar(s, x.Owner)) return "Not during a war.";
        if (DiplomacyModel.Opinion(sim, x.Owner, nation) < l.Opinion) return $"{o.Name} does not trust us enough (needs an opinion of {l.Opinion:0}).";
        if (s.Nation(nation).Diplomacy.Influence < l.Influence) return $"Needs {l.Influence:0} influence.";
        return s.Nation(nation).Economy.Treasury < LandPrice(sim, province) ? "Insufficient treasury." : null;
    }

    /// <summary>The border moves by agreement: we pay, and the people of our drowned coast move in.</summary>
    public static void BuyLand(Simulation sim, int nation, int province)
    {
        var s = sim.State;
        var x = s.Province(province);
        int seller = x.Owner;
        var n = s.Nation(nation);
        double price = LandPrice(sim, province);
        Ledger.Post(n.Economy, "Land purchase", -price);
        Ledger.Post(s.Nation(seller).Economy, "Land purchase", price);
        n.Diplomacy.Influence -= AgeCatalog.For(sim.Content).Land.Influence;
        n.Age.LandDay = Today(s);
        MilitaryActions.Cede(sim, seller, nation, new List<int> { province }, agreed: true);
        x.Separatism = Math.Min(x.Separatism, 20);
        if (n.Capital > 0) ClimateResponse.Transfer(s.Province(n.Capital), x, 0.05);
        Log(sim, "land", nation, seller, $"{n.Name} buys {sim.Map.Province(province).Name} from {s.Nation(seller).Name} to resettle people from its drowned coast.");
    }
}
