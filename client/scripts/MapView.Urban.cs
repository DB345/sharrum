using System.Collections.Generic;
using Godot;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

/// <summary>
/// Dynamic urban growth. Each province's urban coverage (built-up share of its land), industry and
/// lighting from <see cref="UrbanView"/> are uploaded to a per-province texture. The land shader turns them
/// into a satellite-style street grid that spreads across populated provinces. Highways are drawn between
/// well-connected cities, and night view lights the streets.
/// </summary>
public partial class MapView
{
    private TrunkLayer _trunks = null!;
    private LightLayer _lights = null!;
    private UrbanView? _drawnUrban;
    private ImageTexture? _urbanTexture;
    private Image? _urbanPixels;
    private byte[] _urbanData = [];

    /// <summary>Night view (F6): darkens the map and lights the cities. Local to this viewer.</summary>
    public bool ShowNight { get; private set; }

    public void SetNight(bool on)
    {
        ShowNight = on;
        UpdateUrbanVisibility();
    }

    private void BuildUrban()
    {
        _trunks = new TrunkLayer(this);
        _lights = new LightLayer(this) { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } };
        AddChild(_trunks);
        AddChild(_lights);
    }

    /// <summary>Allocates the per-province urban texture once the land shader exists.</summary>
    private void BuildUrbanTexture()
    {
        if (_surface == null || _pixels == null) return;
        _urbanData = new byte[_pixels.GetWidth() * _pixels.GetHeight() * 4];
        _urbanPixels = Image.CreateEmpty(_pixels.GetWidth(), _pixels.GetHeight(), false, Image.Format.Rgba8);
        _urbanTexture = ImageTexture.CreateFromImage(_urbanPixels);
        _surface.SetShaderParameter("urban", _urbanTexture);
        _surface.SetShaderParameter("block_size", DefFloat("urban.block_size"));
        _surface.SetShaderParameter("district_size", DefFloat("urban.district_size"));
        _surface.SetShaderParameter("night_dim", DefFloat("urban.night_dim"));
        _ocean?.SetShaderParameter("night_dim", DefFloat("urban.night_dim"));
    }

    private bool UrbanMode => Mode is MapMode.Political or MapMode.Terrain;

    private void UpdateUrban()
    {
        if (ReferenceEquals(_drawnUrban, _snap.Urban)) return;
        _drawnUrban = _snap.Urban;
        _trunks.QueueRedraw();
        _lights.QueueRedraw();
        if (_snap.Urban is not { } u || _urbanPixels == null) return;
        var cover = SpreadCoverage(u);
        for (int i = 0; i < u.FootprintKm2.Length; i++)
        {
            double works = u.FootprintKm2[i] > 0 ? u.IndustrialKm2[i] / u.FootprintKm2[i] : 0;
            // Square-root coding keeps resolution for the many lightly built rural provinces.
            _urbanData[i * 4] = (byte)(255 * System.Math.Sqrt(cover[i]));
            _urbanData[i * 4 + 1] = (byte)(255 * System.Math.Clamp(works, 0, 1));
            _urbanData[i * 4 + 2] = (byte)(255 * System.Math.Clamp(u.Lights[i], 0, 1));
            _urbanData[i * 4 + 3] = 255;
        }
        _urbanPixels.SetData(_urbanPixels.GetWidth(), _urbanPixels.GetHeight(), false, Image.Format.Rgba8, _urbanData);
        _urbanTexture!.Update(_urbanPixels);
    }

    /// <summary>
    /// Built-up share of each province's land. A metropolis larger than its own province spills into
    /// its land neighbours ring by ring, weighted by their size, so sprawl spreads over the region.
    /// </summary>
    private double[] SpreadCoverage(UrbanView u)
    {
        int n = u.FootprintKm2.Length;
        float scale = DefFloat("urban.coverage_scale"), cap = DefFloat("urban.coverage_cap");
        int rings = (int)DefFloat("urban.spill_rings");
        var built = new double[n];
        var excess = new double[n];
        double Room(int i) => System.Math.Max(0, System.Math.Max(1, _mapData.Provinces[i].AreaKm2) * cap - built[i]);
        for (int i = 0; i < n; i++)
        {
            double want = u.FootprintKm2[i] * scale;
            built[i] = System.Math.Min(want, Room(i));
            excess[i] = want - built[i];
        }
        for (int ring = 0; ring < rings; ring++)
        {
            var next = new double[n];
            for (int i = 0; i < n; i++)
            {
                if (excess[i] <= 0) continue;
                var near = _mapData.Provinces[i].Neighbors;
                double room = 0;
                foreach (int q in near) room += Room(q - 1);
                if (room <= 0) { foreach (int q in near) next[q - 1] += excess[i] / near.Count; continue; }
                foreach (int q in near)
                {
                    double share = excess[i] * Room(q - 1) / room;
                    double take = System.Math.Min(share, Room(q - 1));
                    built[q - 1] += take;
                    next[q - 1] += share - take;
                }
            }
            excess = next;
        }
        var cover = new double[n];
        for (int i = 0; i < n; i++) cover[i] = System.Math.Clamp(built[i] / System.Math.Max(1, _mapData.Provinces[i].AreaKm2), 0, 1);
        return cover;
    }

    private void UpdateUrbanVisibility()
    {
        if (_trunks == null) return;
        bool night = ShowNight && UrbanMode;
        _trunks.Visible = UrbanMode && !night && Zoom >= DefFloat("urban.min_zoom");
        if (_trunks.Visible) _trunks.QueueRedraw();
        _lights.Visible = night;
        _surface?.SetShaderParameter("night", night);
        _ocean?.SetShaderParameter("night", night);
    }

    /// <summary>Map units per kilometre at a latitude (Miller is close to true scale east-west).</summary>
    private float UnitsPerKm(double lat)
        => _geo.Width / 360f / (111.32f * Mathf.Max(0.2f, Mathf.Cos(Mathf.DegToRad((float)lat))));

    /// <summary>Radius in map units of a built-up area, exaggerated so cities read at map scale.</summary>
    private float UrbanRadius(int provinceId, double km2)
        => Mathf.Sqrt((float)km2 / Mathf.Pi) * UnitsPerKm(_mapData.Province(provinceId).Lat) * DefFloat("urban.map_scale");

    /// <summary>Highway and rail trunks between well-connected cities.</summary>
    private partial class TrunkLayer(MapView map) : Node2D
    {
        public override void _Draw()
        {
            if (map._snap.Urban is not { } u) return;
            var trunks = new List<Vector2>();
            foreach (var l in u.Links)
                if (l.Grade == 2)
                {
                    trunks.Add(map.ProvinceCentre(l.A));
                    trunks.Add(map.ProvinceCentre(l.B));
                }
            if (trunks.Count == 0) return;
            var defs = map._defs;
            float w = map.DefFloat("urban.trunk_width") / map.Zoom;
            DrawMultiline(trunks.ToArray(), new Color(defs.GetString("urban.trunk_casing")), w * 1.8f);
            DrawMultiline(trunks.ToArray(), new Color(defs.GetString("urban.trunk_color")), w);
        }
    }

    /// <summary>Soft skyglow over lit cities at night. The shader lights the streets themselves.</summary>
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
            if (trunks.Count > 0) DrawMultiline(trunks.ToArray(), warm with { A = 0.09f }, -1);
            for (int i = 0; i < u.Lights.Length; i++)
            {
                double light = u.Lights[i];
                if (light <= 0) continue;
                int id = i + 1;
                float r = Mathf.Max(min, map.UrbanRadius(id, u.FootprintKm2[i]) * glow);
                float t = (float)light;
                var c = map.ProvinceCentre(id);
                DrawCircle(c, r * 2.0f, warm with { A = 0.03f * t });
                DrawCircle(c, r * 1.0f, warm with { A = 0.05f * t });
            }
        }
    }
}
