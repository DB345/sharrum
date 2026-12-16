using Meridian.Sim.Commands;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Map;
using Meridian.Sim.Politics;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.EnvironmentModel;

public enum Response { Accord, CarbonTax, Capture, Shading, SeaWalls, Desalination, DroughtFarming, Relocation }

public sealed class ClimatePolicy
{
    public bool Member { get; set; }
    public double? Target { get; set; }
    public double Intensity { get; set; }
    public double OpinionLoss { get; set; }
    public bool Tax { get; set; }
    public bool Capture { get; set; }
    public bool Shading { get; set; }
    public Response? Building { get; set; }
    public int Months { get; set; }
    public List<Response> Completed { get; set; } = new();
    public double Relocated { get; set; }
    public bool Active(Response r) => r switch
    {
        Response.Accord => Member, Response.CarbonTax => Tax, Response.Capture => Capture,
        Response.Shading => Shading, _ => Completed.Contains(r)
    };
}

[CommandType("climate.response")]
public sealed class ClimateCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public Response Action { get; set; }
    public bool Enable { get; set; } = true;
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ??
        ClimateResponse.Problem(sim, sim.State.Nation(Nation), Action, Enable);
    public void Apply(Simulation sim) => ClimateResponse.Change(sim, sim.State.Nation(Nation), Action, Enable);
}

public static class ClimateResponse
{
    internal static bool Knows(Simulation sim, NationState n, string tech)
    {
        int i = TechCatalog.For(sim.Content).IndexOf(tech);
        return i >= 0 && i < n.Tech.Known.Length && n.Tech.Known[i];
    }

    internal static bool Coastal(ProvinceDef p) => p.Coastal && p.Elevation == Elevation.Lowland;
    private static bool Suitable(Simulation sim, NationState n, Response action, int id)
    {
        var p = sim.Map.Province(id);
        if (sim.State.Province(id).Flooded) return false;
        return action switch
        {
            Response.SeaWalls => Coastal(p),
            Response.Relocation => Coastal(p) && n.Capital > 0 && id != n.Capital,
            Response.Desalination => p.Coastal,
            Response.DroughtFarming => p.Climate is Climate.Arid or Climate.Subtropical || sim.State.Province(id).Weather.CropLoss > 0,
            _ => false
        };
    }

    internal static string? Problem(Simulation sim, NationState n, Response r, bool enable)
    {
        if (!Enum.IsDefined(r)) return "Unknown response.";
        var a = n.Climate;
        var p = ResponseParams.For(sim);
        if (r >= Response.SeaWalls)
        {
            if (!enable) return a.Building == r ? null : "No such project underway.";
            if (a.Completed.Contains(r)) return "Already completed.";
            if (a.Building != null) return "Finish or cancel the current adaptation first.";
            if (!sim.State.Provinces.Any(x => x.Owner == n.Id && Suitable(sim, n, r, x.Id))) return "No eligible land.";
        }
        if (a.Active(r) == enable) return "Policy already set.";
        if (!enable) return null;
        if (n.Economy.Gdp <= 0) return "No economic output.";
        if (r == Response.Accord && sim.State.Clock.Date.Year < p.AccordYear) return $"Opens in {p.AccordYear}.";
        if (r is Response.Capture or Response.Shading && !Knows(sim, n, "e_carbon_capture")) return "Requires Direct air capture.";
        if (r == Response.Shading && sim.State.Tech.Flags.Contains("geoengineering")) return "World project already active.";
        return null;
    }

    internal static double PowerMt(Simulation sim, NationState n, double factor) =>
        Knows(sim, n, "e_commercial_fusion") ? 0 : n.Energy.Emissions * factor;

    internal static double Intensity(Simulation sim, NationState n)
    {
        double power = PowerMt(sim, n, 1);
        double industry = n.Economy.Manufacturing * sim.Content.Defines.GetDouble("climate.industry_mt_per_bn");
        return n.Economy.Gdp > 0 ? (power + industry) / n.Economy.Gdp : 0;
    }

    internal static void Change(Simulation sim, NationState n, Response r, bool enable)
    {
        var a = n.Climate;
        switch (r)
        {
            case Response.Accord:
                a.Member = enable;
                a.Target ??= Intensity(sim, n) * (1 - ResponseParams.For(sim).Cut);
                DiplomacyModel.Touch(sim.State);
                break;
            case Response.CarbonTax: a.Tax = enable; break;
            case Response.Capture: a.Capture = enable; break;
            case Response.Shading: a.Shading = enable; break;
            default: a.Building = enable ? r : null; a.Months = 0; break;
        }
        sim.State.EconomyRevision++;
    }

    internal static double Support(NationState n) => n.Energy.Green * n.Politics.Bias.Green;

    private static void Review(Simulation sim, NationState n, List<int> ids, ResponseParams p)
    {
        var s = sim.State;
        var a = n.Climate;
        if (s.Clock.Date.Year < p.AccordYear || n.Economy.Gdp <= 0) return;
        var accord = new Utility(Support(n) + p.Urgency * s.Climate.Stage, p.Join, sim.Ai.Weight(n, n.Politics.Bias.Green));
        bool join = accord.Score >= 0;
        sim.Ai.Record(n.Id, "Climate", join ? "Support accords" : "Stay outside", "Support and warming against participation cost", accord);
        if (join != a.Member) Change(sim, n, Response.Accord, join);
        a.Tax = join;
        a.Capture = join && Knows(sim, n, "e_carbon_capture");
        a.Shading = !join && s.Climate.Stage >= p.GeoStage && !s.Tech.Flags.Contains("geoengineering")
            && Knows(sim, n, "e_carbon_capture");
        if (a.Building != null || s.Climate.Stage == 0) return;
        foreach (var r in Projects)
        {
            if (a.Completed.Contains(r) || (r == Response.Relocation && s.Climate.Stage < p.GeoStage)) continue;
            if (!ids.Any(id => Suitable(sim, n, r, id))) continue;
            if (r == Response.Desalination && !ids.Any(id => Suitable(sim, n, Response.DroughtFarming, id))) continue;
            Change(sim, n, r, true);
            break;
        }
    }

    private static readonly Response[] Projects =
        { Response.SeaWalls, Response.DroughtFarming, Response.Desalination, Response.Relocation };

    internal static void Fund(Simulation sim)
    {
        var s = sim.State;
        var p = ResponseParams.For(sim);
        var owned = WorldSetup.ProvincesByOwner(s);
        bool joint = s.Tech.Flags.Contains("geoengineering");
        // A completed project with only one sponsor still carries cross-border risk.
        if (joint && s.Clock.Date.Month == 1)
        {
            int index = TechCatalog.For(sim.Content).ProjectIndex("climate_geoengineering");
            var sponsors = s.Tech.Projects.FirstOrDefault(x => x.Project == index && x.Completed)?.Members;
            if (sponsors is { Count: 1 } && s.Nation(sponsors[0]).Exists)
                Incident(sim, s.Nation(sponsors[0]), owned[sponsors[0]], p);
        }
        s.Climate.Cooling = joint ? p.GeoCooling : 0;
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            var a = n.Climate;
            var ids = owned[n.Id];
            var e = n.Economy;
            if (!s.IsHuman(n.Id) && s.Clock.Date.Month == n.Id % 12 + 1) Review(sim, n, ids, p);
            if (joint) a.Shading = false;
            e.SpendClimate = 0;
            if (e.DefaultMonthsLeft > 0 || e.Gdp <= 0) continue;
            e.SpendClimate = e.Gdp / 12 * ((a.Tax ? p.TaxCost : 0) + (a.Capture ? p.CaptureCost : 0)
                + (a.Shading ? p.GeoCost : 0) + (a.Building != null ? p.ProjectCost : 0));
            if (a.Shading)
            {
                s.Climate.Cooling = p.GeoCooling;
                if (s.Clock.Date.Month == 1) Incident(sim, n, ids, p);
            }
            if (a.Building is not Response project || ++a.Months < p.ProjectMonths) continue;
            a.Completed.Add(project);
            a.Building = null;
            a.Months = 0;
            if (project != Response.Relocation || n.Capital <= 0) continue;
            var dest = s.Province(n.Capital);
            if (dest.Owner != n.Id || dest.Flooded) continue;
            foreach (int id in ids)
            {
                if (!Suitable(sim, n, project, id)) continue;
                var x = s.Province(id);
                a.Relocated += x.Population * p.MoveShare;
                Transfer(x, dest, p.MoveShare);
            }
        }
    }

    internal static void Transfer(ProvinceState x, ProvinceState dest, double share)
    {
        dest.Young += x.Young * share;
        dest.Working += x.Working * share;
        dest.Old += x.Old * share;
        x.Young *= 1 - share;
        x.Working *= 1 - share;
        x.Old *= 1 - share;
    }

    private static void Incident(Simulation sim, NationState n, List<int> ids, ResponseParams p)
    {
        var s = sim.State;
        var rng = s.Rng.Derive((ulong)s.Clock.Date.DayNumber + (ulong)n.Id);
        if (!rng.Chance(p.IncidentChance)) return;
        var targets = ids.SelectMany(id => sim.Map.Province(id).Neighbors).Distinct()
            .Select(s.Province).Where(x => x.Owner > 0 && x.Owner != n.Id && !x.Flooded).OrderBy(x => x.Id).ToList();
        if (targets.Count == 0) return;
        var hit = rng.Pick(targets);
        ClimateSystem.Damage(hit, sim.Content.Defines.GetDouble("climate.weather_loss"));
        s.Climate.Incidents++;
        DiplomacyActions.AddModifier(s, hit.Owner, n.Id, "climate_incident", -p.IncidentPenalty, p.IncidentDecay);
        DiplomacyActions.Log(sim, "climate_incident", n.Id, hit.Owner,
            $"{s.Nation(hit.Owner).Name} blames {n.Name}'s unilateral shading for storm damage in {sim.Map.Province(hit.Id).Name}.");
    }
}
