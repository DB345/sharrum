using System.Collections.Generic;
using Godot;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

/// <summary>
/// Dynamic urban growth: built-up footprints, industrial districts and transport corridors by day, and
/// city lights by night. Everything is read from <see cref="UrbanView"/> in the snapshot, which the sim
/// rebuilds whenever population, development or electricity change.
/// </summary>
public partial class MapView
{
    private UrbanLayer _urban = null!;
    private LightLayer _lights = null!;
    private ColorRect _nightShade = null!;
    private UrbanView? _drawnUrban;

    /// <summary>Night view (F6): darkens the map and shows city lights. Local to this viewer.</summary>
    public bool ShowNight { get; private set; }

    public void SetNight(bool on)
    {
        ShowNight = on;
        UpdateUrbanVisibility();
    }

    private void BuildUrban()
    {
        _nightShade = new ColorRect
        {
            Color = new Color(_defs.GetString("urban.night_shade")),
            Size = new Vector2(_geo.Width * 3, _geo.Height * 3),
            Position = new Vector2(-_geo.Width, -_geo.Height),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _urban = new UrbanLayer(this);
        _lights = new LightLayer(this) { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } };
        AddChild(_urban);
        AddChild(_nightShade);
        AddChild(_lights);
    }

    private bool UrbanMode => Mode is MapMode.Political or MapMode.Terrain;

    private void UpdateUrban()
    {
        if (ReferenceEquals(_drawnUrban, _snap.Urban)) return;
        _drawnUrban = _snap.Urban;
        _urban.QueueRedraw();
        _lights.QueueRedraw();
    }

    private void UpdateUrbanVisibility()
    {
        if (_urban == null) return;
        bool night = ShowNight && UrbanMode;
        _urban.Visible = UrbanMode && Zoom >= DefFloat("urban.min_zoom");
        _nightShade.Visible = night;
        _lights.Visible = night;
    }

    /// <summary>Map units per kilometre at a latitude (Miller is close to true scale east-west).</summary>
    private float UnitsPerKm(double lat)
        => _geo.Width / 360f / (111.32f * Mathf.Max(0.2f, Mathf.Cos(Mathf.DegToRad((float)lat))));

    /// <summary>Radius in map units of a built-up area, exaggerated so cities read at map scale.</summary>
    private float UrbanRadius(int provinceId, double km2)
        => Mathf.Sqrt((float)km2 / Mathf.Pi) * UnitsPerKm(_mapData.Province(provinceId).Lat) * DefFloat("urban.map_scale");

    private partial class UrbanLayer(MapView map) : Node2D
    {
        public override void _Draw()
        {
            if (map._snap.Urban is not { } u) return;
            var defs = map._defs;
            // Transport first, so built-up areas sit on top of the corridors that feed them.
            var roads = new List<Vector2>();
            var trunks = new List<Vector2>();
            foreach (var l in u.Links)
            {
                var list = l.Grade == 2 ? trunks : roads;
                list.Add(map.ProvinceCentre(l.A));
                list.Add(map.ProvinceCentre(l.B));
            }
            if (roads.Count > 0) DrawMultiline(roads.ToArray(), new Color(defs.GetString("urban.road_color")), -1);
            if (trunks.Count > 0)
            {
                DrawMultiline(trunks.ToArray(), new Color(defs.GetString("urban.trunk_casing")), map.DefFloat("urban.trunk_width") * 1.8f);
                DrawMultiline(trunks.ToArray(), new Color(defs.GetString("urban.trunk_color")), map.DefFloat("urban.trunk_width"));
            }
            var built = new Color(defs.GetString("urban.built_color"));
            var edge = new Color(defs.GetString("urban.edge_color"));
            var works = new Color(defs.GetString("urban.industrial_color"));
            for (int i = 0; i < u.FootprintKm2.Length; i++)
            {
                if (u.FootprintKm2[i] <= 0) continue;
                int id = i + 1;
                var c = map.ProvinceCentre(id);
                float r = map.UrbanRadius(id, u.FootprintKm2[i]);
                // A core with suburbs; the layout is fixed per province, so growth reads as spreading.
                uint h = (uint)id * 2654435761u;
                int lobes = 3 + (int)(h % 3);
                var parts = new List<(Vector2, float)> { (c, r * 0.72f) };
                for (int k = 0; k < lobes; k++)
                {
                    float a = (h >> (k * 3) & 7) / 8f * Mathf.Tau + k * Mathf.Tau / lobes;
                    parts.Add((c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * 0.55f, r * (0.38f + 0.04f * k)));
                }
                foreach (var (p, pr) in parts) DrawCircle(p, pr * 1.12f, edge);
                foreach (var (p, pr) in parts) DrawCircle(p, pr, built);
                if (u.IndustrialKm2[i] > 0)
                {
                    float ir = map.UrbanRadius(id, u.IndustrialKm2[i]);
                    float a = (h >> 20 & 7) / 8f * Mathf.Tau;
                    DrawCircle(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * 0.5f, ir, works);
                }
            }
        }
    }

    private partial class LightLayer(MapView map) : Node2D
    {
        public override void _Draw()
        {
            if (map._snap.Urban is not { } u) return;
            var defs = map._defs;
            var warm = new Color(defs.GetString("urban.light_color"));
            float glow = map.DefFloat("urban.glow_scale"), min = map.DefFloat("urban.glow_min");
            var trunks = new List<Vector2>();
            foreach (var l in u.Links)
                if (l.Grade == 2 && u.Lights[l.A - 1] > 0 && u.Lights[l.B - 1] > 0)
                {
                    trunks.Add(map.ProvinceCentre(l.A));
                    trunks.Add(map.ProvinceCentre(l.B));
                }
            if (trunks.Count > 0) DrawMultiline(trunks.ToArray(), warm with { A = 0.16f }, -1);
            for (int i = 0; i < u.Lights.Length; i++)
            {
                double light = u.Lights[i];
                if (light <= 0) continue;
                int id = i + 1;
                var c = map.ProvinceCentre(id);
                float r = Mathf.Max(min, map.UrbanRadius(id, u.FootprintKm2[i]) * glow);
                float t = (float)light;
                DrawCircle(c, r * 2.2f, warm with { A = 0.07f * t });
                DrawCircle(c, r * 1.3f, warm with { A = 0.16f * t });
                DrawCircle(c, r * 0.6f, new Color(1, 0.95f, 0.82f, 0.55f * t));
            }
        }
    }
}
