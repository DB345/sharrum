using System.Collections.Immutable;

namespace Meridian.Sim.EnvironmentModel;

public sealed record ResponseChoice(Response Action, string Name, string Description, string Button, string Status,
    double MonthlyCost, bool Enable, string? Problem);

public sealed record ResponseView(int Nation, int Members, int Compliant, double Intensity, double? Target,
    bool Member, double Lobby, bool Suspended, bool Fusion, bool Coordinated, double Relocated,
    ImmutableArray<ResponseChoice> Choices)
{
    public static ResponseView? Build(Simulation sim, int nation)
    {
        if (nation == 0) return null;
        var s = sim.State;
        var n = s.Nation(nation);
        var a = n.Climate;
        var p = ResponseParams.For(sim);
        var choices = ImmutableArray.CreateBuilder<ResponseChoice>();
        void Add(Response action, string label, double cost, string description)
        {
            bool building = a.Building == action;
            bool active = a.Active(action);
            bool project = action >= Response.SeaWalls;
            bool enable = !building && (!active || project);
            string status = building ? $"{a.Months}/{p.ProjectMonths} months" :
                project ? active ? "Complete" : $"{p.ProjectMonths} months" : active ? "Active" : "Off";
            string button = project ? building ? "Cancel" : "Build" :
                action == Response.Accord ? active ? "Leave" : "Sign" : active ? "Stop" : "Start";
            string? problem = ClimateResponse.Problem(sim, n, action, enable);
            choices.Add(new(action, label, description, button, status,
                project && active ? 0 : n.Economy.Gdp * cost / 12, enable, problem));
        }
        Add(Response.Accord, "Climate Accords", 0,
            $"Cut emissions per unit of GDP by {p.Cut:P0} from signing. Members lose {p.Opinion} opinion of outsiders and countries missing their target. Rejoining keeps the original target.");
        Add(Response.CarbonTax, "Carbon tax", p.TaxCost,
            $"Reduce power and industrial emissions by {p.TaxReduction:P0}. The budget covers transition costs.");
        Add(Response.Capture, "Direct air capture", p.CaptureCost,
            $"Remove {n.Economy.Gdp * p.CaptureMtPerBn:N1} Mt of CO₂ per year, even with a clean grid.");
        Add(Response.Shading, "Unilateral shading", p.GeoCost,
            $"Cool the world by {p.GeoCooling:F2}°C while active. Annual risk of damaging a neighbor and losing opinion is {p.IncidentChance:P0}. A world project with multiple members avoids incidents.");
        Add(Response.SeaWalls, "Sea walls", p.ProjectCost, $"Reduce coastal damage and flood risk by {p.WallProtection:P0}.");
        Add(Response.Desalination, "Desalination", p.ProjectCost, $"Coastal water supplies reduce drought losses by {p.Desalination:P0}.");
        Add(Response.DroughtFarming, "Drought farming", p.ProjectCost, $"Reduce remaining harvest losses by {p.CropProtection:P0}.");
        Add(Response.Relocation, "Relocation", p.ProjectCost, $"Move {p.MoveShare:P0} of exposed coastal populations to the capital on completion.");
        var members = s.Nations.Where(x => x.Exists && x.Climate.Member).ToList();
        return new(nation, members.Count, members.Count(x => x.Climate.Intensity <= x.Climate.Target),
            a.Intensity, a.Target, a.Member, n.Politics.Lobby.GetValueOrDefault("green"), n.Economy.DefaultMonthsLeft > 0,
            ClimateResponse.Knows(sim, n, "e_commercial_fusion"), s.Tech.Flags.Contains("geoengineering"), a.Relocated,
            choices.ToImmutable());
    }
}
