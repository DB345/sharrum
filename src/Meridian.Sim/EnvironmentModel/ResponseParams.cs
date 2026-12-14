using System.Runtime.CompilerServices;
using Meridian.Sim.Content;

namespace Meridian.Sim.EnvironmentModel;

internal sealed class ResponseParams(Defines d)
{
    private static readonly ConditionalWeakTable<ContentDatabase, ResponseParams> Cache = new();
    public static ResponseParams For(Simulation sim) => Cache.GetValue(sim.Content, c => new(c.Defines));

    public int AccordYear { get; } = d.GetInt("response.accord_year");
    public double Cut { get; } = d.GetDouble("response.cut");
    public double TaxReduction { get; } = d.GetDouble("response.tax_reduction");
    public double TaxCost { get; } = d.GetDouble("response.tax_cost");
    public int Opinion { get; } = d.GetInt("response.opinion");
    public double Join { get; } = d.GetDouble("response.join");
    public double Urgency { get; } = d.GetDouble("response.urgency");
    public double ProjectCost { get; } = d.GetDouble("response.project_cost");
    public int ProjectMonths { get; } = d.GetInt("response.project_months");
    public double WallProtection { get; } = d.GetDouble("response.wall_protection");
    public double Desalination { get; } = d.GetDouble("response.desalination");
    public double CropProtection { get; } = d.GetDouble("response.crop_protection");
    public double MoveShare { get; } = d.GetDouble("response.move_share");
    public double CaptureCost { get; } = d.GetDouble("response.capture_cost");
    public double CaptureMtPerBn { get; } = d.GetDouble("response.capture_mt_per_bn");
    public double GeoCost { get; } = d.GetDouble("response.geo_cost");
    public double GeoCooling { get; } = d.GetDouble("response.geo_cooling");
    public int GeoStage { get; } = d.GetInt("response.geo_stage");
    public double IncidentChance { get; } = d.GetDouble("response.incident_chance");
    public int IncidentPenalty { get; } = d.GetInt("response.incident_penalty");
    public double IncidentDecay { get; } = d.GetDouble("response.incident_decay");
    public int FloodYear { get; } = d.GetInt("response.flood_year");
}
