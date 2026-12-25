using System.Collections.Generic;
using Godot;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

/// <summary>How the warming redraws the map: drowned coasts turn to water, and lanes open across the Arctic.</summary>
public partial class MapView
{
    private static readonly Color Drowned = MapPalette.Drowned;
    private ArcticLayer _arctic = null!;

    private void BuildSea()
    {
        _arctic = new ArcticLayer(this);
        AddChild(_arctic);
    }

    private bool IsDrowned(int province) => _snap.ClimateRisks.Length >= province && _snap.ClimateRisks[province - 1].Hazards == Exposure.Flooded;

    private static bool CoastChanged(WorldSnapshot old, WorldSnapshot current)
    {
        for (int i = 0; i < current.ClimateRisks.Length && i < old.ClimateRisks.Length; i++)
            if ((old.ClimateRisks[i].Hazards == Exposure.Flooded) != (current.ClimateRisks[i].Hazards == Exposure.Flooded)) return true;
        return false;
    }

    private partial class ArcticLayer(MapView map) : Node2D
    {
        private readonly List<(Vector2 A, Vector2 B)> _lanes = new();
        private int _stage = -1;
        private float _zoom;

        public override void _Process(double delta)
        {
            int stage = map._snap?.EnergyWorld?.Climate.Level ?? 0;
            if (stage == _stage && Mathf.IsEqualApprox(_zoom, map.Zoom)) return;
            _stage = stage;
            _zoom = map.Zoom;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_stage <= 0) return;
            if (_lanes.Count == 0)
            {
                double north = map._defs.GetDouble("climate.arctic_latitude");
                foreach (var z in map._mapData.SeaZones)
                {
                    if (z.Lat < north) continue;
                    foreach (int n in z.Neighbors)
                    {
                        if (n <= z.Id || map._mapData.SeaZone(n).Lat < north - 6) continue;
                        var a = map.ZoneCentre(z.Id);
                        _lanes.Add((a, map.Near(a, map.ZoneCentre(n))));
                    }
                }
            }
            float px = 1 / map.Zoom;
            var tone = new Color(MapPalette.SeaAzure81, Mathf.Min(0.75f, 0.22f + 0.13f * _stage));
            foreach (var (a, b) in _lanes) DrawDashedLine(a, b, tone, (1f + 0.35f * _stage) * px, 7 * px);
        }
    }
}
