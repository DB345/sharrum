using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Map;
using Meridian.Sim.Military;
using Meridian.Sim.Politics;
using Meridian.Sim.Systems;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.EnvironmentModel;

public enum Emergency { Pandemic, FinancialCrash, WaterShortage, Refugees }
public enum FlightCause { War, Collapse, Flood }

public sealed class CrisisWorld
{
    public int Pandemics { get; set; }
    public int SpreadMonths { get; set; }
    public int CountriesAffected { get; set; }
    public int GlobalCrashes { get; set; }
    public int RegionalCrashes { get; set; }
    public int Shortages { get; set; }
    public int Waves { get; set; }
    public double Refugees { get; set; }
    public int ReliefMonths { get; set; }
}

public sealed class CrisisState
{
    public SortedDictionary<Emergency, int> Months { get; set; } = new();
    public bool Relief { get; set; } = true;
    public int LastPandemic { get; set; }
    public double PharmaDemand { get; set; }
    public int WaterDispute { get; set; }
    public double Tension { get; set; }
    public double FloodDisplaced { get; set; }
    public double Arrivals { get; set; }
    public double Departures { get; set; }
    public FlightCause? Cause { get; set; }
    public int Destination { get; set; }

    public bool Active(Emergency kind) => Months.ContainsKey(kind);
    public void Begin(Emergency kind, int months) => Months[kind] = Math.Max(months, Months.GetValueOrDefault(kind));
}

[CommandType("crisis.relief")]
public sealed class ReliefCommand : ICommand
{
    public int Nation { get; set; }
    public bool Enabled { get; set; }
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation);
    public void Apply(Simulation sim)
    {
        sim.State.Nation(Nation).Crises.Relief = Enabled;
        sim.State.EconomyRevision++;
    }
}

/// <summary>Finite emergencies share monthly recovery, relief budgets and effects. Annual shocks use a separate dated stream.</summary>
public sealed class CrisisSystem : ISimSystem
{
    public string Name => "crises";

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var p = CrisisParams.For(sim);
        var rng = s.Rng.Derive((ulong)s.Clock.Date.DayNumber ^ 0x435249534953UL);
        var alive = s.Nations.Where(n => n.Exists && n.Economy.Gdp > 0).ToList();
        foreach (var n in s.Nations)
        {
            var c = n.Crises;
            if (c.Months.Count == 0) continue;
            foreach (var kind in c.Months.Keys.ToArray())
                if (--c.Months[kind] <= 0) c.Months.Remove(kind);
            if (!c.Active(Emergency.WaterShortage)) c.WaterDispute = 0;
        }
        if (alive.Count == 0) return;
        if (s.Clock.Date.Month == 1) Annual(sim, alive, p, rng);
        if (s.Crises.SpreadMonths > 0)
        {
            Spread(sim, alive, p, rng);
            s.Crises.SpreadMonths--;
        }
        foreach (var n in s.Nations)
            if (n.Exists) Respond(sim, n, p);
    }

    private static void Annual(Simulation sim, List<NationState> alive, CrisisParams p, Rng rng)
    {
        var s = sim.State;
        var w = s.Crises;
        if (w.SpreadMonths == 0 && !alive.Any(n => n.Crises.Active(Emergency.Pandemic)) && rng.Chance(p.PandemicChance))
        {
            w.Pandemics++;
            w.SpreadMonths = p.SpreadMonths;
            Outbreak(w, rng.Pick(alive), p);
        }
        double debt = alive.Sum(n => n.Economy.Debt) / alive.Sum(n => n.Economy.Gdp);
        if (rng.Chance(p.CrashChance + debt * p.DebtRisk))
        {
            bool global = rng.Chance(p.GlobalShare);
            string region = DiplomacyActions.CountryOf(sim, rng.Pick(alive).Id).Continent;
            if (global) w.GlobalCrashes++; else w.RegionalCrashes++;
            foreach (var n in alive)
                if (global || DiplomacyActions.CountryOf(sim, n.Id).Continent == region)
                    n.Crises.Begin(Emergency.FinancialCrash, p.CrashMonths);
        }

        var owned = WorldSetup.ProvincesByOwner(s);
        var land = DiplomacyActions.LandSet(sim);
        foreach (var n in alive)
        {
            if (!owned[n.Id].Any(i => !s.Province(i).Flooded && sim.Map.Province(i).Climate is Climate.Arid or Climate.Subtropical)) continue;
            double chance = p.WaterChance + p.WaterWarming * s.Climate.Stage;
            if (n.Climate.Active(Response.Desalination)) chance *= 1 - p.WaterAdaptation;
            if (!rng.Chance(chance)) continue;
            w.Shortages++;
            n.Crises.Begin(Emergency.WaterShortage, p.WaterMonths);
            var neighbors = alive.Where(o => o.Id != n.Id && DiplomacyActions.Touching(land, n.Id, o.Id)).ToList();
            n.Crises.WaterDispute = neighbors.Count > 0 ? rng.Pick(neighbors).Id : 0;
        }
        Displacement(sim, alive, owned, p);
        DiplomacyModel.Touch(s);
    }

    private static void Outbreak(CrisisWorld w, NationState n, CrisisParams p)
    {
        n.Crises.Begin(Emergency.Pandemic, p.PandemicMonths);
        n.Crises.LastPandemic = w.Pandemics;
        w.CountriesAffected++;
    }

    private static void Spread(Simulation sim, List<NationState> alive, CrisisParams p, Rng rng)
    {
        var s = sim.State;
        var land = DiplomacyActions.LandSet(sim);
        // Freeze active origins so a newly affected country cannot propagate again in the same pulse.
        var origins = alive.Where(n => n.Crises.Active(Emergency.Pandemic)).Select(n => n.Id).ToArray();
        foreach (var n in alive)
        {
            if (n.Crises.LastPandemic == s.Crises.Pandemics) continue;
            bool travel = origins.Any(id => DiplomacyActions.Touching(land, id, n.Id));
            bool trade = n.Trade.Partners.Any(x => x.Total > 0 && origins.Contains(x.Nation));
            if ((travel && rng.Chance(p.TravelChance)) || (trade && rng.Chance(p.TradeChance)))
                Outbreak(s.Crises, n, p);
        }
    }

    private static void Respond(Simulation sim, NationState n, CrisisParams p)
    {
        var s = sim.State;
        var e = n.Economy;
        var c = n.Crises;
        e.SpendRelief = e.CropLoss = e.CrisisLoss = e.CrisisUnrest = c.PharmaDemand = c.Tension = 0;
        if (c.Months.Count == 0) return;
        if (n.Id != s.PlayerNation)
        {
            bool urgent = c.Active(Emergency.Pandemic) || c.Active(Emergency.Refugees);
            var relief = new Utility(p.AiDebtLimit, e.DebtRatio, sim.Ai.Weight(n, n.Politics.Bias.Social));
            c.Relief = urgent || relief.Score > 0;
            sim.Ai.Record(n.Id, "Relief", c.Relief ? "Enable" : "Suspend", urgent ? "Urgent humanitarian need" : "Debt headroom", relief);
        }
        bool funded = c.Relief && e.DefaultMonthsLeft == 0 && e.Gdp > 0;
        double residual = funded ? 1 - p.ReliefReduction : 1;
        if (funded)
        {
            e.SpendRelief = e.Gdp * p.ReliefCost * c.Months.Count / 12;
            s.Crises.ReliefMonths++;
        }
        if (c.Active(Emergency.Pandemic))
        {
            var branch = TechCatalog.For(sim.Content).Branches.First(b => b.Id == "biotech");
            double known = branch.Techs.Count(i => n.Tech.Known[i]) / (double)branch.Techs.Length;
            double care = e.SocialRequired > 0 ? Math.Clamp(e.Social / e.SocialRequired, 0, 1) : 0;
            double impact = (1 - known * p.BiotechProtection) * (1 - care * p.HealthProtection);
            if (s.Tech.Flags.Contains("vaccine_platform")) impact *= 1 - p.VaccineProtection;
            e.CrisisLoss += p.PandemicLoss * impact * residual;
            c.PharmaDemand = p.PharmaGain;
        }
        if (c.Active(Emergency.FinancialCrash)) e.CrisisLoss += p.CrashLoss * residual;
        e.CrisisLoss = Math.Min(1, e.CrisisLoss);
        if (c.Active(Emergency.WaterShortage))
        {
            e.CropLoss = p.WaterLoss * residual * (n.Climate.Active(Response.DroughtFarming) ? 1 - p.WaterAdaptation : 1);
            c.Tension = p.WaterTension * residual;
        }
        e.CrisisUnrest = p.Unrest * c.Months.Count * residual;
    }

    private static void Displacement(Simulation sim, List<NationState> alive, List<int>[] owned, CrisisParams p)
    {
        var s = sim.State;
        var policy = PoliticsParams.For(sim.Content);
        var sources = new SortedDictionary<int, FlightCause>();
        foreach (var n in alive)
        {
            var c = n.Crises;
            c.Arrivals = c.Departures = 0;
            c.Cause = null;
            c.Destination = 0;
            if (c.FloodDisplaced > 0) sources[n.Id] = FlightCause.Flood;
            else if (n.Economy.Stability <= -p.CollapseThreshold) sources[n.Id] = FlightCause.Collapse;
            else if (MilitaryModel.AtWar(s, n.Id)) sources[n.Id] = FlightCause.War;
        }
        foreach (var (id, cause) in sources)
        {
            var src = s.Nation(id);
            var c = src.Crises;
            double requested = cause == FlightCause.Flood ? c.FloodDisplaced * p.ClimateFlight : src.Economy.Population * p.FlightShare;
            c.FloodDisplaced = 0;
            NationState? host = null;
            double best = 0, accepted = 0;
            foreach (var n in alive)
            {
                if (sources.ContainsKey(n.Id) || n.Capital <= 0 || n.Economy.Stability < 0) continue;
                var dest = s.Province(n.Capital);
                if (dest.Owner != n.Id || dest.Controller != n.Id || dest.Flooded) continue;
                double room = n.Economy.Population * p.HostingLimit - n.Crises.Arrivals;
                double open = policy.MigPolicyMultiplier[n.Politics.ImmigrationPolicy];
                double count = Math.Min(room, requested * open);
                double score = count / (1 + DiplomacyModel.CapitalKm(sim, id, n.Id) / policy.MigDistanceKm);
                if (score <= best) continue;
                host = n;
                best = score;
                accepted = count;
            }
            if (host == null) continue;
            var destination = s.Province(host.Capital);
            // Flood survivors already moved to their capital in ClimateSystem. Never count them twice.
            var ids = cause == FlightCause.Flood ? owned[id].Where(i => i == src.Capital).ToList() : owned[id];
            double population = ids.Sum(i => s.Province(i).Population);
            if (population <= 0) continue;
            double share = Math.Min(1, accepted / population);
            foreach (int i in ids) ClimateResponse.Transfer(s.Province(i), destination, share);
            c.Departures = share * population;
            c.Cause = cause;
            c.Destination = host.Id;
            host.Crises.Arrivals += c.Departures;
            host.Crises.Begin(Emergency.Refugees, p.RefugeeMonths);
            host.Politics.ImmigrantShare = Math.Min(1, host.Politics.ImmigrantShare + c.Departures / host.Economy.Population);
            s.Crises.Waves++;
            s.Crises.Refugees += c.Departures;
        }
    }
}
