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
    private MilitaryWorldSnapshot? _drawnWar;
    private System.Collections.Immutable.ImmutableArray<int> _drawnControl;
    private SmokeLayer _smoke = null!;
    private ShaderMaterial? _smokeMaterial;
    private double[] _war = [];
    private double[] _cover = [];
    private ImageTexture? _urbanTexture;
    private Image? _urbanPixels;
    private byte[] _urbanData = [];

    /// <summary>Night view (F6): darkens the map and lights the cities. Local to this viewer. See MapView.Night.cs.</summary>
    public bool ShowNight { get; private set; }

    public void SetNight(bool on) => SetNightMode(on ? NightMode.Full : NightMode.Off);

    private void BuildUrban()
    {
        _trunks = new TrunkLayer(this);
        _lights = new LightLayer(this) { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } };
        AddChild(_trunks);
        AddChild(new FreightLayer(this));
        AddChild(_lights);
        _smoke = new SmokeLayer(this);
        AddChild(_smoke);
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
        using var smoke = new Shader { Code = System.Text.Encoding.UTF8.GetString(Asset("smoke.gdshader")) };
        _smokeMaterial = new ShaderMaterial { Shader = smoke };
        _smoke.Material = _smokeMaterial;
    }

    private bool UrbanMode => Mode is MapMode.Political or MapMode.Terrain;

    // Graphics settings (Game menu): each can be turned off for slower PCs.
    public bool ShowUnitModels { get; private set; } = true;
    public bool AnimateUnits { get; private set; } = true;
    public bool ShowWarEffects { get; private set; } = true;
    public bool ShowCities { get; private set; } = true;

    private bool ModelsOnly { get; set; }
    private int DetailLevel { get; set; } = 2;

    public void SetGraphics(bool unitModels, bool animate, bool warEffects, bool cities, bool modelsOnly, int quality)
    {
        ModelsOnly = modelsOnly;
        DetailLevel = quality;
        _surface?.SetShaderParameter("quality",quality);
        _ocean?.SetShaderParameter("quality",quality);
        ShowUnitModels = unitModels;
        AnimateUnits = animate;
        bool warChanged = ShowWarEffects != warEffects;
        ShowWarEffects = warEffects;
        ShowCities = cities;
        _surface?.SetShaderParameter("cities", cities);
        if (warChanged) { _drawnWar = null; UpdateUrban(); }
        UpdateUrbanVisibility();
        _armies.QueueRedraw();
    }

    private void UpdateUrban()
    {
        bool urbanChanged = !ReferenceEquals(_drawnUrban, _snap.Urban);
        bool warChanged = !ReferenceEquals(_drawnWar, Contacts) || _drawnControl != _snap.ProvinceController;
        if (!urbanChanged && !warChanged) return;
        _drawnUrban = _snap.Urban;
        _drawnWar = Contacts;
        _drawnControl = _snap.ProvinceController;
        if (urbanChanged)
        {
            _trunks.QueueRedraw();
            _lights.QueueRedraw();
        }
        if (_snap.Urban is not { } u) return;
        if (urbanChanged || _cover.Length != u.FootprintKm2.Length) _cover = SpreadCoverage(u);
        _war = ShowWarEffects ? WarIntensity() : new double[_mapData.Provinces.Count];
        _smoke.QueueRedraw();
        if (_urbanPixels == null) return;
        for (int i = 0; i < u.FootprintKm2.Length; i++)
        {
            double works = u.FootprintKm2[i] > 0 ? u.IndustrialKm2[i] / u.FootprintKm2[i] : 0;
            // Square-root coding keeps resolution for the many lightly built rural provinces.
            _urbanData[i * 4] = (byte)(255 * System.Math.Sqrt(_cover[i]));
            _urbanData[i * 4 + 1] = (byte)(255 * System.Math.Clamp(works, 0, 1));
            _urbanData[i * 4 + 2] = (byte)(255 * System.Math.Clamp(u.Lights[i], 0, 1));
            _urbanData[i * 4 + 3] = (byte)(255 * _war[i]);
        }
        _urbanPixels.SetData(_urbanPixels.GetWidth(), _urbanPixels.GetHeight(), false, Image.Format.Rgba8, _urbanData);
        _urbanTexture!.Update(_urbanPixels);
    }

    /// <summary>
    /// How hard war is hitting each province (0..1): a battle there, an occupation in progress, enemy
    /// control, or bomb damage. Cities show it as scorched blocks, fires and smoke.
    /// </summary>
    private double[] WarIntensity()
    {
        int n = _mapData.Provinces.Count;
        var war = new double[n];
        float occupied = DefFloat("urban.war_occupied"), siege = DefFloat("urban.war_siege");
        float battle = DefFloat("urban.war_battle"), bombScale = DefFloat("urban.war_bomb_scale");
        var control = _snap.ProvinceController;
        for (int i = 0; i < n; i++)
            if (!control.IsDefault && control[i] != 0 && control[i] != _snap.ProvinceOwner[i]) war[i] = occupied;
        if (Contacts is { } mw)
        {
            if (!mw.Occupation.IsDefault)
                for (int i = 0; i < System.Math.Min(n, mw.Occupation.Length); i++)
                    if (mw.Occupation[i] > 0) war[i] = System.Math.Max(war[i], siege + (battle - siege) * 0.5 * mw.Occupation[i] / 100);
            foreach (var b in mw.Battles) war[b.Province - 1] = battle;
            if (!mw.Bombed.IsDefault)
                foreach (var b in mw.Bombed) war[b.Province - 1] = System.Math.Max(war[b.Province - 1], System.Math.Min(1, b.Damage * bombScale));
        }
        // Client-only preview (--burn) for checking the effect without a war in progress.
        foreach (int id in BurnPreview) if (id >= 1 && id <= n) war[id - 1] = battle;
        return war;
    }

    /// <summary>Provinces shown as burning for screenshots (client only; the simulation is unaffected).</summary>
    public List<int> BurnPreview { get; } = new();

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

    private void UpdateUrbanVisibility(bool zoomOnly = false)
    {
        if (_trunks == null) return;
        bool night = ShowNight && UrbanMode;
        bool full = night && Night == NightMode.Full;
        _trunks.Visible = ShowCities && UrbanMode && !full && Zoom >= DefFloat("urban.min_zoom");
        if (_trunks.Visible) _trunks.QueueRedraw();
        // Light radii are world units. Zooming already transforms them.
        if (zoomOnly) return;
        _lights.Visible = night && ShowCities;
        _smoke.Visible = UrbanMode && ShowWarEffects && ShowCities;
        _smokeMaterial?.SetShaderParameter("night", full);
        if (night) _lights.QueueRedraw();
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
                    trunks.Add(map.Near(map.ProvinceCentre(l.A),map.ProvinceCentre(l.B)));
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
                    trunks.Add(map.Near(map.ProvinceCentre(l.A),map.ProvinceCentre(l.B)));
                }
            if (trunks.Count > 0) DrawMultiline(trunks.ToArray(), warm with { A = 0.09f }, -1);
            for (int i = 0; i < u.Lights.Length; i++)
            {
                double light = u.Lights[i];
                if (light <= 0) continue;
                int id = i + 1;
                float r = Mathf.Max(min, map.UrbanRadius(id, u.FootprintKm2[i]) * glow);
                var p = map._mapData.Province(id);
                float t = (float)light * map.Darkness(p.Lon, p.Lat);
                if (t < 0.01f) continue;
                var c = map.ProvinceCentre(id);
                DrawCircle(c, r * 2.0f, warm with { A = 0.03f * t });
                DrawCircle(c, r * 1.0f, warm with { A = 0.05f * t });
            }
        }
    }

    /// <summary>
    /// Smoke plumes over burning cities, drawn above the land so they drift past borders and coasts.
    /// Each plume is a quad pointing downwind; the smoke shader animates and shapes it.
    /// </summary>
    private partial class SmokeLayer(MapView map) : Node2D
    {
        private ArrayMesh? _mesh;
        public override void _Draw()
        {
            if (map._snap.Urban is not { } u || map._war.Length != u.FootprintKm2.Length) return;
            var verts = new List<Vector2>();
            var uvs = new List<Vector2>();
            var cols = new List<Color>();
            var wind = new Vector2(1f, -0.22f).Normalized();
            var side = wind.Orthogonal();
            float length = map.DefFloat("urban.smoke_length"), min = map.DefFloat("urban.smoke_min");
            for (int i = 0; i < map._war.Length; i++)
            {
                double war = map._war[i];
                if (war <= 0 || u.UrbanPopulation[i] <= 0) continue;
                int id = i + 1;
                // Towns below the city threshold still burn, as a single small column.
                float r = Mathf.Max(min, map.UrbanRadius(id, u.FootprintKm2[i]) * 0.6f);
                // Large cities send up several columns from different districts.
                int plumes = Mathf.Clamp(1 + (int)(r / (min * 2.5f)), 1, 4);
                var c = map.ProvinceCentre(id);
                for (int k = 0; k < plumes; k++)
                {
                    uint h = (uint)(id * 7919 + k * 104729);
                    float ox = (h % 1000) / 1000f - 0.5f, oy = (h / 1000 % 1000) / 1000f - 0.5f;
                    var src = c + (wind * ox + side * oy) * r * 1.2f;
                    float len = r * length * (0.7f + 0.3f * (float)war), wid = r * 2.2f;
                    var a = src - wind * r * 0.4f;
                    var col = new Color((h % 997) / 997f, 0, 0, (float)war);
                    Quad(a - side * wid / 2, a + wind * len - side * wid / 2, a + wind * len + side * wid / 2, a + side * wid / 2, col);
                }
            }
            if (verts.Count == 0) return;
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
            // Keep the mesh alive until the next redraw: the canvas holds only its RID, and a local ArrayMesh can be collected
            // (and its mesh freed) before the frame renders, which shows up as "mesh is null" errors and missing smoke.
            _mesh = new ArrayMesh();
            _mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            DrawMesh(_mesh, null);

            void Quad(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color col)
            {
                // UV.x runs downwind from the source, UV.y across the plume.
                verts.AddRange(new[] { p0, p1, p2, p0, p2, p3 });
                uvs.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 1) });
                for (int j = 0; j < 6; j++) cols.Add(col);
            }
        }
    }
}
