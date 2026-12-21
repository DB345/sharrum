using System.Collections.Generic;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim;
using Meridian.Sim.Content;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Map;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

/// <summary>Map modes, in switcher order. Keys: Q E R T G C, then Y (economy), U (development), P (population), O (resources).</summary>
public enum MapMode { Political, Terrain, Climate, Risk, Elevation, Regions, Continents, Economy, Development, Population, Resources, Technology, Power, Government, Separatism, Opinion, Relations, Blocs, Supply, Air, Corporate, Deterrence, Intelligence }

/// <summary>
/// Draws the world map: sea zones, provinces (coloured by map mode), borders, country labels and the
/// hover/selection highlight. Reads the static map and the latest <see cref="WorldSnapshot"/>; never the live sim.
/// </summary>
public partial class MapView : Node2D
{
    private MapData _mapData = null!;
    private WorldSnapshot _snap = null!;
    private MapGeometry _geo = null!;
    private Defines _defs = null!;
    // Sea zones are coarse hit regions. A continuous water surface fills their coastal gaps.
    private readonly ColorRect _waterSurface = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly MapBatches _land = new();
    private MeshInstance2D _sea = null!, _waste = null!;
    private BorderLayer _borders = null!;
    private HighlightLayer _highlight = null!;
    private LabelLayer _labels = null!;
    private readonly Dictionary<int, MeshPart> _partById = new();
    private List<int>[,] _pickGrid = new List<int>[0, 0];
    private const int GridW = 256, GridH = 128;

    public MapMode Mode { get; private set; } = MapMode.Political;
    public MapGeometry Geometry => _geo;

    public void Setup(MapData mapData, WorldSnapshot snap, MapGeometry geo, Defines defs)
    {
        _mapData = mapData;
        _snap = snap;
        _geo = geo;
        _defs = defs;
        foreach (var p in geo.Provinces) _partById[p.Id] = p;

        var bg = new ColorRect { Color = DefColor("client.map.sea_color").Darkened(0.15f), Size = new Vector2(geo.Width * 3, geo.Height * 3), Position = new Vector2(-geo.Width, -geo.Height), ZIndex = -10, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(bg);
        _sea = new MeshInstance2D();
        SetMesh(_sea, geo.SeaZones, _ => SeaColor());
        _waste = new MeshInstance2D();
        SetMesh(_waste, new[] { geo.Wasteland }, _ => DefColor("client.map.wasteland_color"));
        _waterSurface.Size = new Vector2(geo.Width, geo.Height);
        AddChild(_waterSurface);
        AddChild(_sea);
        AddChild(new Graticule(this));
        AddChild(_waste);
        AddChild(_land);
        BuildUrban();
        _borders = new BorderLayer(this);
        _labels = new LabelLayer(this);
        _highlight = new HighlightLayer(this);
        _routes = new RouteLayer(this);
        _occupation = new OccupationLayer(this);
        _armies = new ArmyLayer(this);
        AddChild(_occupation);
        AddChild(_mist);
        Survey();
        AddChild(_borders);
        AddChild(_routes);
        BuildFront();
        // Smoke drifts over occupation stripes and borders but stays under labels and units.
        MoveChild(_smoke, -1);
        AddChild(_labels);
        AddChild(_highlight);
        BuildPlaces();
        BuildIntel();
        BuildRuins();
        AddChild(_armies);
        BuildFx();
        BuildSurface();
        BuildUrbanTexture();
        BuildPickGrid();
        Refresh();
    }

    /// <summary>Raised when something on the map should be heard (blasts, battles, covert operations).</summary>
    public event System.Action<Ui.Sfx>? Sound;
    private void Hear(Ui.Sfx kind) => Sound?.Invoke(kind);

    public Color DefColor(string key) => new(_defs.GetString(key));
    public float DefFloat(string key) => (float)_defs.GetDouble(key);
    private Color SeaColor() => DefColor("client.map.sea_color");

    public void SetMode(MapMode mode)
    {
        Mode = mode;
        Refresh();
    }

    /// <summary>The good shown in the resources map mode: -1 for all mined goods, else a market good index.</summary>
    public int ResourceGood { get; private set; } = -1;

    /// <summary>Steps the resources filter: all goods, then each mined good in turn, then back to all.</summary>
    public void CycleResourceGood()
    {
        var mined = _snap.Market?.Goods.Where(g => g.Mined).Select(g => g.Index).ToList() ?? new List<int>();
        int at = mined.IndexOf(ResourceGood);
        ResourceGood = at + 1 < mined.Count ? mined[at + 1] : -1;
        if (Mode == MapMode.Resources) Refresh();
    }

    public void SetResourceGood(int good)
    {
        ResourceGood = good;
        if (Mode == MapMode.Resources) Refresh();
    }

    /// <summary>The legend line for the resources mode.</summary>
    public string ResourceLegend => _snap.Market is not { } m ? "" :
        ResourceGood < 0 ? "Resources: all goods (colour = largest worked deposit, brightness = size). Press O to show one good."
                         : $"Resources: {m.Goods[ResourceGood].Name} (brightness = worked capacity; grey = unworked deposit). O: next good.";

    private Dictionary<int, (int Good, double Capacity, double Potential)>? _deposits;

    private void BuildDeposits()
    {
        _deposits = new();
        if (_snap.Market is not { } m) return;
        foreach (var d in m.Deposits)
        {
            if (ResourceGood >= 0 && d.Good != ResourceGood) continue;
            // in "all goods" the province shows its largest deposit, by worked capacity at base value
            double weight = d.Capacity * m.Goods[d.Good].BasePrice;
            if (_deposits.TryGetValue(d.Province, out var cur) && cur.Capacity * m.Goods[cur.Good].BasePrice >= weight) continue;
            _deposits[d.Province] = (d.Good, d.Capacity, d.Potential);
        }
    }

    private Color ResourceColor(int provinceId)
    {
        if (_deposits is null || !_deposits.TryGetValue(provinceId, out var d)) return DefColor("client.resource_empty_color");
        if (d.Capacity <= 0) return DefColor("client.resource_unworked_color");
        var full = new Color(_snap.Market!.Goods[d.Good].Color);
        float t = (float)System.Math.Clamp(LogPosition("client.resource_range", d.Capacity), 0, 1);
        return DefColor("client.resource_empty_color").Lerp(full, 0.35f + 0.65f * t);
    }

    /// <summary>Takes a new snapshot; redraws only if ownership or nation colours changed.</summary>
    public void Update(WorldSnapshot snap)
    {
        var old = _snap;
        _snap = snap;
        if (snap.PlayerDiplomacy != old.PlayerDiplomacy || snap.PlayerNation != old.PlayerNation || snap.MapVersion != old.MapVersion || snap.ProvinceController != old.ProvinceController || !ReferenceEquals(snap.MilitaryWorld, old.MilitaryWorld))
        {
            Survey();
            _armies.QueueRedraw();
        }
        if (snap.Date != old.Date || snap.ClimateRisks != old.ClimateRisks) UpdateSurface();
        UpdateUrban();
        UpdateFront();
        DetectFx();
        if (snap.MapVersion != old.MapVersion || snap.Nations != old.Nations) Refresh();
        else if (snap.ClimateRisks != old.ClimateRisks && (Mode == MapMode.Risk ||
            (Mode == MapMode.Terrain && CoverChanged(old, snap)))) Refresh();
        else if (Mode == MapMode.Deterrence && !ReferenceEquals(old.Strategic, snap.Strategic)) Refresh();
        else if (Mode == MapMode.Intelligence && !ReferenceEquals(snap.IntelMap, _drawnIntel)) Refresh();
        else if (Mode == MapMode.Supply && snap.MilitaryWorld is { } mw && mw.Supply != _drawnSupply) Refresh();
        else if (Mode == MapMode.Air && (!ReferenceEquals(snap.PlayerMilitary, _drawnAir) || !ReferenceEquals(Contacts, _drawnAirWorld))) Refresh();
        else if (IsDiplomatic && !ReferenceEquals(snap.DiplomacyWorld, _drawnDiplomacy)) Refresh();
        else if (Mode == MapMode.Corporate && !ReferenceEquals(snap.CorporationsWorld, _drawnCorporate)) Refresh();
        else if (IsEconomic && snap.EconomyRevision != _drawnRevision && Time.GetTicksMsec() - _lastRefreshMs >= _defs.GetDouble("client.economy_refresh_seconds") * 1000)
            Refresh();
    }

    private static bool CoverChanged(WorldSnapshot old, WorldSnapshot current)
    {
        for (int i = 0; i < current.ClimateRisks.Length; i++)
            if (old.ClimateRisks[i].Cover != current.ClimateRisks[i].Cover) return true;
        return false;
    }

    private long _drawnRevision = -1;
    private ulong _lastRefreshMs;
    private bool IsEconomic => Mode is MapMode.Economy or MapMode.Development or MapMode.Population or MapMode.Resources or MapMode.Technology or MapMode.Power or MapMode.Government or MapMode.Separatism || IsDiplomatic;
    private CorporationsWorldSnapshot? _drawnCorporate;
    private bool IsDiplomatic => Mode is MapMode.Opinion or MapMode.Relations or MapMode.Blocs;
    private DiplomacyWorldSnapshot? _drawnDiplomacy;
    private System.Collections.Immutable.ImmutableArray<double> _drawnSupply;
    private PlayerMilitary? _drawnAir;
    private MilitaryWorldSnapshot? _drawnAirWorld;
    private Dictionary<int, double> _bombs = new();

    /// <summary>Which bloc kind the Blocs mode shows: 0 alliance, 1 economic, 2 regional.</summary>
    public int BlocKind { get; private set; }
    public string BlocKindName => BlocKind switch { 0 => "Alliances", 1 => "Economic unions", _ => "Regional organisations" };
    public void CycleBlocKind() { BlocKind = (BlocKind + 1) % 3; Refresh(); }

    /// <summary>Colour from a 4-stop gradient in defines, at position t (0..1).</summary>
    private Color Gradient(string key, double t)
    {
        var stops = _defs.GetStringList(key);
        t = System.Math.Clamp(t, 0, 1) * (stops.Count - 1);
        int i = System.Math.Min((int)t, stops.Count - 2);
        return new Color(stops[i]).Lerp(new Color(stops[i + 1]), (float)(t - i));
    }

    /// <summary>Position of v between the two values of a range define, on a log scale.</summary>
    private double LogPosition(string key, double v)
    {
        var r = _defs.GetDoubleList(key);
        return (System.Math.Log(System.Math.Max(v, 1e-9)) - System.Math.Log(r[0])) / (System.Math.Log(r[1]) - System.Math.Log(r[0]));
    }

    private int OwnerOf(int provinceId) => _snap.ProvinceOwner[provinceId - 1];

    /// <summary>The group whose outline is drawn as a thick border in the current mode.</summary>
    private int GroupOf(int provinceId) => Mode switch
    {
        MapMode.Regions => _mapData.Area(_mapData.Province(provinceId).Area).Region,
        MapMode.Continents => _mapData.Region(_mapData.Area(_mapData.Province(provinceId).Area).Region).Continent,
        _ => OwnerOf(provinceId),
    };

    /// <summary>Recolours provinces and rebuilds borders (call when ownership or map mode changes).</summary>
    public void Refresh()
    {
        if (Mode == MapMode.Resources) BuildDeposits();
        if (Mode == MapMode.Air)
        {
            _bombs = new Dictionary<int, double>();
            var bw = Contacts?.Bombed ?? default;
            if (!bw.IsDefault) foreach (var b in bw) _bombs[b.Province] = b.Damage;
        }
        bool decorated = _surface != null && Mode is MapMode.Political or MapMode.Terrain;
        _mist.Visible = _snap.PlayerNation != 0 && Mode is MapMode.Political or MapMode.Terrain;
        _sea.Visible = !decorated;
        _waterSurface.Visible = decorated;
        _waterSurface.Material = decorated ? _ocean : null;
        _land.Material = decorated ? _surface : null;
        if (decorated)
        {
            _surface!.SetShaderParameter("political", Mode == MapMode.Political);
            UpdateSurface();
        }
        SetBatches(_land, _geo.Provinces, ProvinceColor, decorated ? _pixels!.GetHeight() : 0);
        _drawnRevision = _snap.EconomyRevision;
        _drawnDiplomacy = _snap.DiplomacyWorld;
        _drawnSupply = Contacts?.Supply ?? default;
        _drawnAir = _snap.PlayerMilitary;
        _drawnAirWorld = Contacts;
        _occupation.Rebuild();
        _armies.QueueRedraw();
        _lastRefreshMs = Time.GetTicksMsec();
        _borders.Rebuild();
        _labels.Rebuild();
        _drawnUrban = null;
        UpdateUrban();
        UpdateUrbanVisibility();
    }

    internal string BombReport(int id) => _bombs.TryGetValue(id, out var damage) ? $"\nBomb damage  {damage:N2}" : "";

    public Color ProvinceColor(int provinceId)
    {
        var p = _mapData.Province(provinceId);
        switch (Mode)
        {
            case MapMode.Terrain:
                var cover = _snap.ClimateRisks[provinceId - 1].Cover ?? p.Terrain;
                return DefColor("client.terrain_colors." + cover.ToString().ToLowerInvariant());
            case MapMode.Risk:
                var risk = _snap.ClimateRisks[provinceId - 1];
                var h = risk.Hazards;
                if (risk.Event == WeatherEvent.Hurricane) return new Color("ef55db");
                if (risk.Event == WeatherEvent.Storm) return new Color("926be1");
                if (risk.Event == WeatherEvent.FlashFlood) return new Color("367eff");
                if (risk.DroughtLoss > 0) return new Color("be6220");
                if (h == Exposure.Flooded) return new Color("69cdff");
                if (h.HasFlag(Exposure.Walls)) return new Color("52cab4");
                if (h.HasFlag(Exposure.Coast)) return new Color("da5371");
                if (h.HasFlag(Exposure.Drought)) return new Color("e88941");
                return new Color(h.HasFlag(Exposure.Heat) ? "f1ce72" : "556c72");
            case MapMode.Climate:
                return DefColor("client.climate_colors." + p.Climate.ToString().ToLowerInvariant());
            case MapMode.Elevation:
                return DefColor("client.elevation_colors." + p.Elevation.ToString().ToLowerInvariant());
            case MapMode.Economy:
            {
                var e = _snap.ProvinceEconomy;
                double pop = e.Population[provinceId - 1];
                return pop <= 0 ? Colors.Gray : Gradient("client.economy_colors", LogPosition("client.economy_range", e.Gdp[provinceId - 1] * 1e9 / pop));
            }
            case MapMode.Development:
            {
                var e = _snap.ProvinceEconomy;
                int i = provinceId - 1;
                return Gradient("client.development_colors", LogPosition("client.development_range", (e.Infrastructure[i] + e.Industry[i] + e.HumanCapital[i]) / 3));
            }
            case MapMode.Population:
                return Gradient("client.population_colors", LogPosition("client.population_range", _snap.ProvinceEconomy.Population[provinceId - 1] / System.Math.Max(1, p.AreaKm2)));
            case MapMode.Resources:
                return ResourceColor(provinceId);
            case MapMode.Technology:
            {
                int holder = OwnerOf(provinceId);
                var tw = _snap.TechWorld;
                if (holder == 0 || tw is null || _snap.TechTree is null) return Colors.Gray;
                // Relative to the world leader, so the spread stays visible in every era.
                return Gradient("client.technology_colors", (double)tw.NationTechs[holder] / System.Math.Max(1, tw.NationTechs.Max()));
            }
            case MapMode.Power:
            {
                int holder = OwnerOf(provinceId);
                var ew = _snap.EnergyWorld;
                if (holder == 0 || ew is null || ew.PriceIndex[holder] <= 0) return Colors.Gray;
                if (ew.Shortfall[holder] > 0.01) return DefColor("client.power_blackout_color");
                // Price relative to the nation's own 1999 price: green cheaper, red dearer.
                return Gradient("client.power_colors", LogPosition("client.power_range", ew.PriceIndex[holder]));
            }
            case MapMode.Government:
            {
                int holder = OwnerOf(provinceId);
                var pw = _snap.PoliticsWorld;
                if (holder == 0 || pw is null || holder >= pw.Government.Length || pw.Government[holder] < 0) return Colors.Gray;
                return new Color(pw.Governments[pw.Government[holder]].Color);
            }
            case MapMode.Corporate:
            {
                // The sector colour of the most influential corporation, brighter with more influence; captured states glow red.
                int holder = OwnerOf(provinceId);
                var cw = _snap.CorporationsWorld;
                _drawnCorporate = cw;
                var empty = DefColor("client.corporate_empty_color");
                if (holder == 0 || cw is null || holder >= cw.TopCorp.Length || cw.TopCorp[holder] == 0) return empty;
                int corp = cw.CapturedBy[holder] != 0 ? cw.CapturedBy[holder] : cw.TopCorp[holder];
                var row = cw.Corporations.FirstOrDefault(c => c.Id == corp);
                if (row is null) return empty;
                var col = empty.Lerp(new Color(cw.Sectors[row.Sector].Color), (float)System.Math.Clamp(0.25 + cw.TopInfluence[holder] / 80, 0, 1));
                if (!cw.ClientOf.IsDefaultOrEmpty && holder < cw.ClientOf.Length && cw.ClientOf[holder] != 0) return col.Lerp(DefColor("client.corporate_client_color"), 0.7f);
                return cw.CapturedBy[holder] != 0 ? col.Lerp(DefColor("client.corporate_capture_color"), 0.45f) : col;
            }
            case MapMode.Separatism:
            {
                var pw = _snap.PoliticsWorld;
                if (OwnerOf(provinceId) == 0 || pw is null) return Colors.Gray;
                double sep = pw.Separatism[provinceId - 1];
                return sep >= pw.RebellionThreshold ? DefColor("client.separatism_rebellion_color") : Gradient("client.separatism_colors", sep / pw.RebellionThreshold);
            }
            case MapMode.Opinion:
            {
                int holder = OwnerOf(provinceId);
                var dw = _snap.DiplomacyWorld;
                if (holder == 0 || dw is null || _snap.PlayerNation == 0) return Colors.Gray;
                if (holder == _snap.PlayerNation) return new Color(_defs.GetStringList("client.relation_colors")[7]);
                // how they see us, -200..+200
                return Gradient("client.opinion_colors", (dw.OpinionOfPlayer[holder] + 200) / 400);
            }
            case MapMode.Relations:
            {
                int holder = OwnerOf(provinceId);
                var dw = _snap.DiplomacyWorld;
                if (holder == 0 || dw is null) return Colors.Gray;
                var c = new Color(_defs.GetStringList("client.relation_colors")[dw.Relation[holder]]);
                return dw.Unrecognized[holder] || dw.Sanctioned[holder] ? c.Darkened(0.45f) : c;
            }
            case MapMode.Blocs:
            {
                int holder = OwnerOf(provinceId);
                var dw = _snap.DiplomacyWorld;
                if (holder == 0 || dw is null) return Colors.Gray;
                var arr = BlocKind == 0 ? dw.AllianceBloc : BlocKind == 1 ? dw.EconomicBloc : dw.RegionalBloc;
                int bloc = arr[holder];
                var row = bloc == 0 ? null : dw.Blocs.FirstOrDefault(b => b.Id == bloc);
                return row is null ? DefColor("client.bloc_none_color") : new Color(row.Color);
            }
            case MapMode.Supply:
            {
                var mw = Contacts;
                if (OwnerOf(provinceId) == 0 || mw is null || mw.Supply.Length < provinceId) return Colors.Gray;
                return Gradient("client.supply_colors", LogPosition("client.supply_range", mw.Supply[provinceId - 1]));
            }
            case MapMode.Air:
            {
                // Our air superiority over each region (red: the enemy rules the sky, blue: we do); patrolled and quiet regions; bombed provinces glow.
                if (OwnerOf(provinceId) == 0) return Colors.Gray;
                int region = _mapData.Area(_mapData.Province(provinceId).Area).Region;
                var air = _snap.PlayerMilitary?.Air;
                Color c;
                if (air is null || region < 1 || region > air.RegionSuperiority.Length) c = DefColor("client.air_none_color");
                else if (air.RegionSuperiority[region - 1] >= 0) c = Gradient("client.air_colors", air.RegionSuperiority[region - 1]);
                else c = air.RegionPatrolled[region - 1] ? DefColor("client.air_presence_color") : DefColor("client.air_none_color");
                if (_bombs.TryGetValue(provinceId, out var dmg)) c = c.Lerp(DefColor("client.bomb_color"), (float)System.Math.Clamp(0.3 + dmg * 1.4, 0, 0.9));
                return c;
            }
            case MapMode.Deterrence:
            {
                int holder = OwnerOf(provinceId);
                if (holder == 0) return Colors.Gray;
                var mark = Ui.DeterrenceIcons.Of(_snap.Strategic?.Rows.FirstOrDefault(r => r.Nation == holder));
                // Nations without a deterrent stay muted so the armed states stand out.
                return mark == Ui.DeterrenceMark.None ? PoliticalInk(holder).Lerp(new Color("2b3338"), 0.72f)
                    : Ui.DeterrenceIcons.Colour(mark).Darkened(0.12f);
            }
            case MapMode.Intelligence:
                return IntelColour(provinceId);
            case MapMode.Regions:
            case MapMode.Continents:
                return Palette(GroupOf(provinceId), Mode == MapMode.Regions ? 0.55f : 0.45f);
            default:
                var owner = OwnerOf(provinceId);
                return owner == 0 ? Colors.Gray : PoliticalInk(owner);
        }
    }

    /// <summary>Distinct, stable colours for numbered groups (golden-angle hues).</summary>
    private static Color Palette(int i, float saturation)
        => Color.FromHsv((i * 0.6180339f) % 1f, saturation, 0.55f + 0.3f * ((i * 7) % 3) / 2f);

    // The node retains its own native reference. Release the temporary C# wrapper
    // immediately so repeated map refreshes do not accumulate meshes until GC.
    // Keep each polygon or continuous path whole. Grouping limits work at
    // regional zoom. Actual bounds include islands and cross-cell features.
    private static Vector2I Cell(Vector2 point) => new((int)point.X >> 8, (int)point.Y >> 8);

    private partial class MapBatches : Node2D
    {
        private readonly List<(ArrayMesh Mesh, Rect2 Bounds)> _tiles = new();
        private Rect2 _coverage;
        private float _width;
        public bool Built { get; private set; }

        public void Replace(float width, IEnumerable<ArrayMesh?> meshes)
        {
            _width = width;
            foreach (var tile in _tiles) tile.Mesh.Dispose();
            _tiles.Clear();
            foreach (var mesh in meshes)
            {
                if (mesh == null) continue;
                var box = mesh.GetAabb();
                _tiles.Add((mesh, new Rect2(box.Position.X,box.Position.Y,box.Size.X,box.Size.Y)));
            }
            Built = true;
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (!Visible) return;
            var window = GetCanvasTransform().AffineInverse() * GetViewportRect();
            if (!_coverage.Encloses(window) || _coverage.Size.X > 1.6f * window.Size.X)
                QueueRedraw();
        }

        public override void _Draw()
        {
            var inverse = GetCanvasTransform().AffineInverse();
            _coverage = (inverse * GetViewportRect()).Grow(96 * inverse.X.Length());
            var visible = _coverage.Grow(12 * inverse.X.Length());
            foreach (var (mesh,bounds) in _tiles)
            {
                float shift = Mathf.Round((visible.GetCenter().X - bounds.GetCenter().X) / _width) * _width;
                var copy = new Rect2(bounds.Position + new Vector2(shift,0),bounds.Size);
                if (visible.Intersects(copy,true)) DrawMesh(mesh,null);
            }
        }
    }

    private void SetBatches(MapBatches layer, IEnumerable<MeshPart> parts, System.Func<int,Color> color, int rows = 0)
        => layer.Replace(_geo.Width, parts.Where(p => p.Indices.Length > 0)
            .GroupBy(p => Cell(p.Bounds.GetCenter())).Select(batch => BuildMesh(batch,color,rows)));

    private static void SetMesh(MeshInstance2D node, IEnumerable<MeshPart> parts, System.Func<int, Color> color, int rows = 0)
    {
        using var mesh = BuildMesh(parts, color, rows);
        node.Mesh = mesh;
    }

    private static ArrayMesh BuildMesh(IEnumerable<MeshPart> parts, System.Func<int, Color> color, int rows = 0)
    {
        var verts = new List<Vector2>();
        var cols = new List<Color>();
        var uv = rows > 0 ? new List<Vector2>() : null;
        var idx = new List<int>();
        foreach (var p in parts)
        {
            int baseIndex = verts.Count;
            var c = color(p.Id);
            verts.AddRange(p.Vertices);
            if (uv != null)
            {
                // Each triangle samples a single texel, independent of camera zoom.
                int index = p.Id - 1;
                var cell = new Vector2((index % ForecastWidth + 0.5f) / ForecastWidth,
                    (index / ForecastWidth + 0.5f) / rows);
                for (int i = 0; i < p.Vertices.Length; i++) uv.Add(cell);
            }
            for (int i = 0; i < p.Vertices.Length; i++) cols.Add(c);
            foreach (var k in p.Indices) idx.Add(baseIndex + k);
        }
        var mesh = new ArrayMesh();
        if (verts.Count == 0) return mesh;
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
        if (uv != null) arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    // ------------------------------------------------------------------ picking

    private void BuildPickGrid()
    {
        _pickGrid = new List<int>[GridW, GridH];
        foreach (var p in _geo.Provinces)
        {
            var b = p.Bounds;
            int x0 = Mathf.Clamp((int)(b.Position.X / _geo.Width * GridW), 0, GridW - 1);
            int x1 = Mathf.Clamp((int)(b.End.X / _geo.Width * GridW), 0, GridW - 1);
            int y0 = Mathf.Clamp((int)(b.Position.Y / _geo.Height * GridH), 0, GridH - 1);
            int y1 = Mathf.Clamp((int)(b.End.Y / _geo.Height * GridH), 0, GridH - 1);
            // provinces crossing the antimeridian span the whole width: index their triangles' cells only
            if (x1 - x0 > GridW / 2) { x0 = 0; x1 = GridW - 1; }
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                    (_pickGrid[x, y] ??= new List<int>()).Add(p.Id);
        }
    }

    // The engine's strict triangle test drops points on a shared edge. Accept the
    // boundary for either winding. Iteration in map-file order resolves ties.
    private static bool ContainsPoint(Vector2 pt, Vector2 a, Vector2 b, Vector2 c)
    {
        static double Side(Vector2 x, Vector2 y, Vector2 p)
            => ((double)y.X-x.X)*(p.Y-(double)x.Y)-((double)y.Y-x.Y)*(p.X-(double)x.X);
        double ab=Side(a,b,pt), bc=Side(b,c,pt);
        if (ab*bc < 0) return false;
        double ca=Side(c,a,pt);
        return ((ab>=0 && bc>=0 && ca>=0) || (ab<=0 && bc<=0 && ca<=0))
            && (ab!=0 || bc!=0 || ca!=0) && Side(a,b,c)!=0;
    }

    /// <summary>The province under a map-space point, or 0.</summary>
    public int ProvinceAt(Vector2 pt)
    {
        int gx = (int)(pt.X / _geo.Width * GridW), gy = (int)(pt.Y / _geo.Height * GridH);
        if (gx < 0 || gy < 0 || gx >= GridW || gy >= GridH) return 0;
        var list = _pickGrid[gx, gy];
        if (list is null) return 0;
        foreach (var id in list)
        {
            var p = _partById[id];
            if (!p.Bounds.Grow(0.01f).HasPoint(pt)) continue;
            for (int i = 0; i < p.Indices.Length; i += 3)
                if (ContainsPoint(pt, p.Vertices[p.Indices[i]], p.Vertices[p.Indices[i + 1]], p.Vertices[p.Indices[i + 2]]))
                    return id;
        }
        return 0;
    }

    public void PreviewCountry(int id)
    {
        _highlight.Nation = id;
        _highlight.QueueRedraw();
    }

    public int Hovered { get => _highlight.Hovered; set { if (_highlight.Hovered != value) { _highlight.Hovered = value; _highlight.QueueRedraw(); } } }
    public int Selected { get => _highlight.Selected; set { if (_highlight.Selected != value) { _highlight.Selected = value; _highlight.QueueRedraw(); } } }

    public void OnZoomChanged(bool moving = false)
    {
        Zoom = GetViewport().GetCamera2D()?.Zoom.X ?? 1f;
        UpdateUrbanVisibility(zoomOnly: moving);
        _borders.ScaleLines();
        _labels.QueueRedraw();
        _highlight.QueueRedraw();
        _routes.QueueRedraw();
        _occupation.QueueRedraw();
        _armies.QueueRedraw();
    }

    private float ArmyModelRadius => DefFloat("client.unit_model_px") * Mathf.Clamp(0.6f + (Zoom - 3) * 0.04f, 0.6f, 0.8f);
    // Parallax2D repeats the entire canvas. Emit each leg once, in the nearest copy.
    private Vector2 Near(Vector2 origin, Vector2 target)
    {
        target.X += Mathf.Round((origin.X-target.X)/_geo.Width)*_geo.Width;
        return target;
    }

    // Cull against the nearest longitude copy, including when the viewport straddles 180°.
    private bool InWorldView(Rect2 view, Vector2 point)
    {
        point.X += Mathf.Round((view.GetCenter().X - point.X) / _geo.Width) * _geo.Width;
        return view.HasPoint(point);
    }

    // A single camera owns map scale. Avoid native object lookups inside
    // the placement and drawing loops for every marker.
    public float Zoom { get; private set; } = 1f;

    // ------------------------------------------------------------------ layers

    /// <summary>Coastlines, province borders (when zoomed in) and country borders.</summary>
    // Keep geographic centre lines on the GPU. UV stores the join direction
    // and red identifies the side of the strip. Width is in screen pixels.
    private partial class BorderLayer(MapView map) : Node2D
    {
        private const string Lines = """
            shader_type canvas_item;
            render_mode unshaded;
            uniform float scale_inv = 1.0;
            uniform float width_px = 1.0;
            uniform float core_px = 0.0;
            uniform vec4 ink : source_color;
            uniform vec4 rule : source_color;
            uniform bool contrast;
            varying float across;
            varying vec2 radii;
            void vertex() {
                float bonus = contrast ? COLOR.g : 0.0;
                radii = .5 * vec2(width_px + .7*bonus, core_px + .32*bonus);
                float reach = radii.x + .55;
                across = (COLOR.r*2.-1.)*reach;
                VERTEX += UV*across*scale_inv;
            }
            void fragment() {
                float d = abs(across);
                float mask = clamp(radii.x+.5-d,0.,1.);
                float inner = core_px>0. ? clamp(radii.y+.5-d,0.,1.) : 0.;
                COLOR = mix(ink,rule,inner);
                COLOR.a *= mask;
            }
            """;

        private class Strip
        {
            private readonly List<Vector2> _vertex = new(), _join = new();
            private readonly List<Color> _side = new();
            private readonly List<int> _indices = new();

            public void Add(Vector2[] path, float halfWorld, bool similar)
            {
                int previous = -1;
                for (int i=0; i<path.Length; i++)
                {
                    var p = path[i];
                    if (i>0 && Mathf.Abs(p.X-path[i-1].X)>halfWorld) previous=-1;
                    if (previous>=0 && p==_vertex[previous]) continue;
                    var before = previous<0 ? Vector2.Zero : (p-_vertex[previous]).Normalized().Orthogonal();
                    int next=i+1;
                    while (next<path.Length && path[next]==p) next++;
                    var after = next<path.Length && Mathf.Abs(p.X-path[next].X)<=halfWorld
                        ? (path[next]-p).Normalized().Orthogonal() : Vector2.Zero;
                    if (previous<0 && after==Vector2.Zero) continue;
                    if (previous<0) before=after;
                    if (after==Vector2.Zero) after=before;
                    var miter=(before+after).Normalized();
                    // Limit spikes at fjords, islands and sharp turns.
                    var normal=miter==Vector2.Zero ? before : miter / Mathf.Max(.50f,miter.Dot(before));
                    int at=_vertex.Count;
                    for (int side=0;side<2;side++)
                    {
                        _vertex.Add(p);
                        _join.Add(normal);
                        _side.Add(new Color(side,similar?1f:0f,0,1));
                    }
                    if (previous>=0)
                    {
                        _indices.Add(previous); _indices.Add(previous+1); _indices.Add(at);
                        _indices.Add(at); _indices.Add(previous+1); _indices.Add(at+1);
                    }
                    previous=at;
                }
            }

            public ArrayMesh? Bake()
            {
                if (_indices.Count==0) return null;
                using var a=new Godot.Collections.Array();
                a.Resize((int)Mesh.ArrayType.Max);
                a[(int)Mesh.ArrayType.Vertex]=_vertex.ToArray();
                a[(int)Mesh.ArrayType.TexUV]=_join.ToArray();
                a[(int)Mesh.ArrayType.Color]=_side.ToArray();
                a[(int)Mesh.ArrayType.Index]=_indices.ToArray();
                var mesh=new ArrayMesh();
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,a);
                return mesh;
            }
        }

        private sealed class LineBatches
        {
            private readonly Dictionary<Vector2I, Strip> _tiles = new();
            public void Add(Vector2[] path, float halfWorld, bool similar)
            {
                if (path.Length < 2) return;
                var cell = Cell(path[path.Length/2]);
                if (!_tiles.TryGetValue(cell, out var strip)) _tiles[cell] = strip = new Strip();
                strip.Add(path,halfWorld,similar);
            }
            public IEnumerable<ArrayMesh?> Bake() => _tiles.Values.Select(tile => tile.Bake());
        }

        private readonly MapBatches _provinces = new(), _coasts = new(), _countries = new();
        private readonly ShaderMaterial _province = new(), _coast = new(), _country = new();
        private bool _built;
        private int _grouping = -1;
        private int[]? _groups;
        private Color[]? _palette;
        private bool Atlas => map.Mode is MapMode.Political or MapMode.Terrain;
        private static float Luma(Color c) => .2126f*c.R+.7152f*c.G+.0722f*c.B;

        public void Rebuild()
        {
            if (!_built)
            {
                var shader = new Shader { Code=Lines };
                foreach (var (instance,paint) in new[]{(_provinces,_province),(_coasts,_coast),(_countries,_country)})
                {
                    paint.Shader=shader;
                    instance.Material=paint;
                    AddChild(instance);
                }
                var shore=new LineBatches();
                foreach (var b in map._geo.Borders)
                    if (b.B==0) shore.Add(b.Points,map._geo.Width/2f,false);
                _coasts.Replace(map._geo.Width,shore.Bake());
                _built=true;
            }
            // Economic, weather and political refreshes often leave every
            // frontier intact. Only regroup after an actual ownership change.
            int grouping = map.Mode==MapMode.Regions ? 1 : map.Mode==MapMode.Continents ? 2 : 0;
            var groups=new int[map._snap.ProvinceOwner.Length+1];
            for(int i=1;i<groups.Length;i++) groups[i]=map.GroupOf(i);
            var palette = new Color[map._snap.Nations.Length+1];
            if (grouping==0)
                foreach(var n in map._snap.Nations)
                    if(n.Id>0 && n.Id<palette.Length) palette[n.Id]=map.PoliticalInk(n.Id);
            if (_grouping!=grouping || !groups.SequenceEqual(_groups!) || !palette.SequenceEqual(_palette!))
            {
                var domestic=new LineBatches();
                var international=new LineBatches();
                foreach (var b in map._geo.Borders)
                {
                    if (b.B==0) continue;
                    int a=groups[b.A], c=groups[b.B];
                    bool similar=grouping==0 && a>0 && c>0 && a<palette.Length && c<palette.Length
                        && Mathf.Abs(Luma(palette[a])-Luma(palette[c]))<.12f;
                    (a==c ? domestic : international).Add(b.Points,map._geo.Width/2f,similar);
                }
                _provinces.Replace(map._geo.Width,domestic.Bake());
                _countries.Replace(map._geo.Width,international.Bake());
                _groups=groups;
                _palette=palette;
                _grouping=grouping;
            }
            bool political=map.Mode==MapMode.Political;
            _province.SetShaderParameter("ink",Atlas ? new Color("17253670") : map.DefColor("client.map.province_border_color"));
            _province.SetShaderParameter("width_px",Atlas ? .8f : map.DefFloat("client.map.province_border_px"));
            _coast.SetShaderParameter("ink",Atlas ? new Color("97cbcd29") : map.DefColor("client.map.coast_color"));
            _coast.SetShaderParameter("rule",new Color("f0dbb6a4"));
            _coast.SetShaderParameter("width_px",Atlas ? 3f : map.DefFloat("client.map.coast_px"));
            _coast.SetShaderParameter("core_px",Atlas ? 1.15f : 0f);
            _country.SetShaderParameter("ink",Atlas ? new Color(political?"081420f5":"091926cf") : map.DefColor("client.map.country_border_color"));
            _country.SetShaderParameter("rule",new Color(political?"fff3d6ff":"faeac9df"));
            _country.SetShaderParameter("contrast",Atlas);
            ScaleLines();
        }

        public void ScaleLines()
        {
            float z=map.Zoom;
            _provinces.Visible=z>=map.DefFloat("client.map.province_borders_min_zoom") && (!Atlas || z>=2.6f);
            _province.SetShaderParameter("scale_inv",1f/z);
            _coast.SetShaderParameter("scale_inv",1f/z);
            _country.SetShaderParameter("scale_inv",1f/z);
            float detail=Mathf.SmoothStep(.5f,3.2f,z);
            float width=(map.Mode==MapMode.Political?3.25f:2.65f)+detail*1.35f;
            _country.SetShaderParameter("width_px",Atlas ? width : map.DefFloat("client.map.country_border_px"));
            _country.SetShaderParameter("core_px",Atlas ? 1.04f+detail*.4f : 0f);
        }
    }

    private RouteLayer _routes = null!;

    /// <summary>Shows (or with null hides) the player's trade routes to their partners.</summary>
    public void ShowRoutes(PlayerTrade? trade)
    {
        if (ReferenceEquals(_routes.Trade, trade)) return;
        _routes.Trade = trade;
        _routes.QueueRedraw();
    }

    /// <summary>Trade routes from the player's capital to each partner (yellow; red for rivals), width by trade value.</summary>
    private partial class RouteLayer(MapView map) : Node2D
    {
        public PlayerTrade? Trade;
        private ulong _pulse;
        public override void _Process(double delta)
        {
            if (Trade == null || map.DetailLevel < 2) return;
            ulong frame = Time.GetTicksMsec()/66ul;
            if (frame != _pulse) QueueRedraw();
            _pulse = frame;
        }

        public override void _Draw()
        {
            if (Trade is null || Trade.Partners.Length == 0) return;
            double top = Trade.Partners.Max(p => p.Exports + p.Imports);
            float w = map.DefFloat("client.route_px") / map.Zoom;
            foreach (var p in Trade.Partners)
            {
                if (p.Route.Length < 2) continue;
                var c = map.DefColor(p.Rival ? "client.route_rival_color" : "client.route_color");
                float width = w * (0.5f + 1.5f * (float)((p.Exports + p.Imports) / System.Math.Max(top, 1e-9)));
                var segs = new List<Vector2>();
                var prev = map._geo.Project(p.Route[0].Lon, p.Route[0].Lat);
                for (int i = 1; i < p.Route.Length; i++)
                {
                    var next = map._geo.Project(p.Route[i].Lon, p.Route[i].Lat);
                    segs.Add(prev); segs.Add(map.Near(prev,next));
                    prev = next;
                }
                if (segs.Count > 0) DrawMultiline(segs.ToArray(), c, width);
                // Keep the pulse speed continuous through ports and across the date line.
                if (map.DetailLevel < 2 || p.Exports + p.Imports <= 0 || !double.IsFinite(p.RouteKm)) continue;
                float length = 0;
                for (int j=0;j<segs.Count;j+=2) length += segs[j].DistanceTo(segs[j+1]);
                if (length * map.Zoom < 35) continue;
                int pulses=1+(int)(2*(p.Exports+p.Imports)/System.Math.Max(top,1e-9));
                float step=length/pulses;
                float offset=Mathf.PosMod(Time.GetTicksMsec()*0.015f+p.Nation*13f,step);
                for (int j=0;j<segs.Count;j+=2)
                {
                    var leg=segs[j+1]-segs[j];
                    float distance=leg.Length();
                    while (offset < distance)
                    {
                        var at=segs[j]+leg*(offset/distance);
                        DrawCircle(at,3.5f/map.Zoom,new Color("112334c4"));
                        DrawCircle(at,2.1f/map.Zoom,c.Lightened(0.32f));
                        offset+=step;
                    }
                    offset-=distance;
                }
            }
        }
    }

    /// <summary>Hover and selection outlines.</summary>
    private partial class HighlightLayer(MapView map) : Node2D
    {
        public int Hovered, Selected, Nation;

        public override void _Draw()
        {
            float w = map.DefFloat("client.map.highlight_px") / map.Zoom;
            if (Nation > 0)
            {
                Outline(Nation, new Color("251809cc"), w * 3, true);
                Outline(Nation, new Color("ffdc7b"), w * 1.55f, true);
            }
            if (Hovered != 0 && Hovered != Selected) Outline(Hovered, map.DefColor("client.map.hover_color"), w);
            if (Selected != 0)
            {
                Outline(Selected, new Color("231b10b0"), w * 2.6f);
                Outline(Selected, new Color("ffda77"), w * 1.3f);
            }
        }

        private readonly Dictionary<int, Vector2[]> _outlines = new();

        private void Outline(int id, Color c, float w, bool nation = false)
        {
            // Province geography is immutable. A national outline can change.
            if (!nation && _outlines.TryGetValue(id, out var cached))
            {
                if (cached.Length > 0) DrawMultiline(cached,c,w);
                return;
            }
            var segs = new List<Vector2>();
            foreach (var b in map._geo.Borders)
            {
                if (nation)
                {
                    bool Owns(int p) => p > 0 && p <= map._mapData.Provinces.Count && map.OwnerOf(p) == id;
                    if (Owns(b.A) == Owns(b.B)) continue;
                }
                else if (b.A != id && b.B != id) continue;
                for (int i = 0; i + 1 < b.Points.Length; i++)
                {
                    if (Mathf.Abs(b.Points[i].X - b.Points[i + 1].X) > map._geo.Width / 2) continue;
                    segs.Add(b.Points[i]);
                    segs.Add(b.Points[i + 1]);
                }
            }
            var lines = segs.ToArray();
            if (!nation) _outlines[id] = lines;
            if (lines.Length > 0) DrawMultiline(lines,c,w);
        }
    }

    private OccupationLayer _occupation = null!;
    private ArmyLayer _armies = null!;

    /// <summary>The army the player has selected (its route is drawn); 0 for none.</summary>
    public int SelectedArmy { get => _armies.Selected; set { if (_armies.Selected != value) { _armies.Selected = value; _armies.QueueRedraw(); } } }

    /// <summary>The route of the selected army, as provinces (set by the client from the player snapshot).</summary>
    public int[] SelectedPath { get => _armies.Path; set { _armies.Path = value; _armies.QueueRedraw(); } }

    /// <summary>The fleet the player has selected (its route is drawn); 0 for none.</summary>
    public int SelectedFleet { get => _armies.SelectedFleet; set { if (_armies.SelectedFleet != value) { _armies.SelectedFleet = value; _armies.QueueRedraw(); } } }
    public int WingAt(Vector2 point) => _armies.WingAt(point);
    public int SelectedWing { get => _armies.SelectedWing; set { if (_armies.SelectedWing != value) { _armies.SelectedWing = value; _armies.QueueRedraw(); } } }

    /// <summary>The route of the selected fleet, as sea zones.</summary>
    public int[] SelectedFleetPath { get => _armies.FleetPath; set { _armies.FleetPath = value; _armies.QueueRedraw(); } }

    public Vector2 ZoneCentre(int id)
    {
        var z = _mapData.SeaZone(id);
        return _geo.Project(z.Lon, z.Lat);
    }

    /// <summary>The sea zone under a map-space point, or 0.</summary>
    public int SeaZoneAt(Vector2 pt)
    {
        foreach (var p in _geo.SeaZones)
        {
            if (!p.Bounds.Grow(0.01f).HasPoint(pt)) continue;
            for (int i = 0; i < p.Indices.Length; i += 3)
                if (ContainsPoint(pt, p.Vertices[p.Indices[i]], p.Vertices[p.Indices[i + 1]], p.Vertices[p.Indices[i + 2]]))
                    return p.Id;
        }
        return 0;
    }

    /// <summary>Opens a nested stack of armies or fleets under the point (true if one was opened).</summary>
    public bool ExpandStackAt(Vector2 pt) => _armies.ExpandAt(pt);

    /// <summary>Folds any opened stack back into its marker.</summary>
    public void CollapseStacks()
    {
        if (_armies.ExpandedArmyStack == 0 && _armies.ExpandedFleetStack == 0) return;
        _armies.ExpandedArmyStack = _armies.ExpandedFleetStack = 0;
        _armies.QueueRedraw();
    }

    /// <summary>Our fleet nearest a map point, within the marker's radius; 0 if none.</summary>
    public int FleetAt(Vector2 pt, int owner)
    {
        if (Contacts is not { } mw || mw.Fleets.IsDefault) return 0;
        float r = (_armies.Models ? DefFloat("client.unit_model_px") * 0.6f : DefFloat("client.fleet_marker_px") * 1.6f) / Zoom;
        int best = 0;
        float bestD = r;
        foreach (var (f, pos) in _armies.FleetPositions(mw))
        {
            if (owner > 0 && f.Owner != owner) continue;
            float d = Near(pt,pos).DistanceTo(pt);
            if (_armies.HitCounter(pos,pt)) d = Mathf.Min(d,r);
            if (d <= bestD) { bestD = d; best = f.Id; }
        }
        return best;
    }

    public Vector2 ProvinceCentre(int id)
    {
        var p = _mapData.Province(id);
        return _geo.Project(p.Lon, p.Lat);
    }

    /// <summary>Where each army and fleet of a nation is drawn (map space), for tests and tooling.</summary>
    public IEnumerable<(int Id, bool Fleet, Vector2 Pos)> UnitPositions(int owner)
    {
        if (Contacts is not { } mw) yield break;
        foreach (var (a, pos) in _armies.Positions(mw)) if (a.Owner == owner) yield return (a.Id, false, pos);
        if (!mw.Fleets.IsDefault)
            foreach (var (f, pos) in _armies.FleetPositions(mw)) if (f.Owner == owner) yield return (f.Id, true, pos);
    }

    /// <summary>Whether a nested unit stack is open on the map.</summary>
    public bool StackOpen => _armies.ExpandedArmyStack != 0 || _armies.ExpandedFleetStack != 0;

    /// <summary>Our army nearest a map point, within the marker's radius; 0 if none.</summary>
    public int ArmyAt(Vector2 pt, int owner)
    {
        if (Contacts is not { } mw) return 0;
        float r = (_armies.Models ? ArmyModelRadius : DefFloat("client.army_marker_px") * 1.6f) / Zoom;
        int best = 0;
        float bestD = r;
        foreach (var (a, pos) in _armies.Positions(mw))
        {
            if (owner > 0 && a.Owner != owner) continue;
            float d = Near(pt,pos).DistanceTo(pt);
            if (_armies.HitCounter(pos,pt)) d = Mathf.Min(d,r);
            if (d <= bestD) { bestD = d; best = a.Id; }
        }
        return best;
    }

    /// <summary>
    /// Occupied provinces, in every map mode: diagonal stripes in the occupier's colour over the province.
    /// The stripes keep a constant on-screen spacing (a shader cuts them out of a mesh of the occupied provinces).
    /// </summary>
    private partial class OccupationLayer(MapView map) : Node2D
    {
        private const string StripeShader = @"
shader_type canvas_item;
uniform float spacing = 8.0;
varying vec2 world;
void vertex() { world = VERTEX; }
void fragment() {
    if (fract((world.x + world.y) / spacing) > 0.5) discard;
}";
        private MeshInstance2D? _mesh;
        private ShaderMaterial? _material;

        public void Rebuild()
        {
            if (_mesh is null)
            {
                _material = new ShaderMaterial { Shader = new Shader { Code = StripeShader } };
                _mesh = new MeshInstance2D { Material = _material };
                AddChild(_mesh);
            }
            var s = map._snap;
            var occupied = map._geo.Provinces.Where(p => s.ProvinceController[p.Id - 1] != 0 && s.ProvinceController[p.Id - 1] != s.ProvinceOwner[p.Id - 1]);
            SetMesh(_mesh, occupied, id => map.PoliticalInk(s.ProvinceController[id - 1]));
            QueueRedraw();
        }

        public override void _Draw()
        {
            // called on zoom changes: keep the stripe spacing constant on screen
            _material?.SetShaderParameter("spacing", map.DefFloat("client.occupation_stripe_px") / map.Zoom);
        }
    }

    /// <summary>
    /// Army markers: a box per army (several in one province fan out), coloured by side, with the unit count; battles flash red.
    /// Fleet markers: a diamond per fleet in its sea zone with the ship count (a dot marks carriers). Blockaded ports get a ring.
    /// </summary>
#if MERIDIAN_UI_TESTS
    internal double MilitaryClock => _armies.ProbeTime;
#endif

    private partial class ArmyLayer(MapView map) : Node2D
    {
        public int Selected;
        public int[] Path = System.Array.Empty<int>();
        public int SelectedFleet;
        public int SelectedWing;
        private readonly List<(int Wing, Vector2 Pos)> _airTargets = new();

        public int WingAt(Vector2 point)
        {
            foreach (var (wing, pos) in _airTargets)
            {
                var d = (point - map.Near(point,pos)) * map.Zoom;
                if (d.LengthSquared() <= (Models ? 25*25 : 14*14) || (Models && !map.ModelsOnly && Mathf.Abs(d.X) <= 22 && d.Y is >= 16 and <= 46)) return wing;
            }
            return 0;
        }
        public int[] FleetPath = System.Array.Empty<int>();

        // Stacks: markers standing still in the same province (or sea zone) nest into one marker with a "+N" badge until
        // clicked open. Positions and the hit tests share this, so what is drawn is what is clickable.
        public int ExpandedArmyStack, ExpandedFleetStack;
        private readonly Dictionary<int, int> _stackSize = new(), _fleetStackSize = new();
        public int StackSize(int armyId) => _stackSize.GetValueOrDefault(armyId, 1);

        /// <summary>The army stacks (location → members, representative first) under the current rules.</summary>
        private List<(int Key, List<T> Members)> Stacks<T>(IEnumerable<T> items, System.Func<T, int> key, System.Func<T, bool> still,
            System.Func<T, int> rank)
        {
            var groups = new Dictionary<int, List<T>>();
            var order = new List<(int, List<T>)>();
            int loose = -1;
            foreach (var x in items)
            {
                // anything on the move stays on its own, so marching never hides inside a stack
                int k = still(x) ? key(x) : loose--;
                if (!groups.TryGetValue(k, out var list)) { groups[k] = list = new List<T>(); order.Add((k, list)); }
                list.Add(x);
            }
            foreach (var (_, list) in order) list.Sort((a, b) => rank(b).CompareTo(rank(a)));
            return order;
        }

        public IEnumerable<(FleetMarker Fleet, Vector2 Pos)> FleetPositions(MilitaryWorldSnapshot mw)
        {
            if (mw.Fleets.IsDefault) yield break;
            float spacing = (Models ? 70f : 48f) / map.Zoom;
            int me = map._snap.PlayerNation;
            _fleetStackSize.Clear();
            var stacks = Stacks(mw.Fleets.Where(f => f.Ships > 0), f => f.Zone, f => f.Next == 0,
                f => (f.Id == SelectedFleet ? 1_000_000 : 0) + (f.Owner == me ? 100_000 : 0) + f.Ships);
            foreach (var (key, members) in stacks)
            {
                bool open = members.Count == 1 || key == ExpandedFleetStack || members.Any(f => f.Id == SelectedFleet);
                for (int k = 0; k < (open ? members.Count : 1); k++)
                {
                    var f = members[k];
                    var pos = map.ZoneCentre(f.Zone);
                    if (f.Next > 0)
                    {
                        var next = map.ZoneCentre(f.Next);
                        pos = pos.Lerp(map.Near(pos,next), (float)f.Progress);
                    }
                    if (!open) _fleetStackSize[f.Id] = members.Count;
                    yield return (f, pos + (open ? Cluster(k, members.Count, spacing * (Models ? 1.2f : 1f), spacing * 0.75f) : Vector2.Zero));
                }
            }
        }

        /// <summary>
        /// Where the k-th of n markers sharing a spot goes: a compact grid centred on the spot (2 → side by side, 3-4 → 2×2,
        /// 5-9 → 3×3), so stacks stay over their own province or sea zone instead of trailing off onto neighbours.
        /// </summary>
        private static Vector2 Cluster(int k, int n, float sx, float sy)
        {
            if (n <= 1) return Vector2.Zero;
            int cols = (int)System.Math.Ceiling(System.Math.Sqrt(n));
            int rows = (n + cols - 1) / cols;
            int col = k % cols, row = k / cols;
            int inRow = row == rows - 1 ? n - row * cols : cols; // centre a short last row
            return new Vector2((col - (inRow - 1) / 2f) * sx, (row - (rows - 1) / 2f) * sy);
        }

        /// <summary>True when the zoom is close enough to draw unit models instead of counters.</summary>
        public bool Models => map.ShowUnitModels && map.Zoom >= map.DefFloat("client.unit_model_zoom") * 0.6f;

        // Spacing between markers sharing a province: counters or (wider) models.
        private float Spacing => (Models ? Mathf.Max(68f,map.ArmyModelRadius*2.1f) : 48f) / map.Zoom;

        public IEnumerable<(ArmyMarker Army, Vector2 Pos)> Positions(MilitaryWorldSnapshot mw)
        {
            float spacing = Spacing;
            int me = map._snap.PlayerNation;
            _stackSize.Clear();
            _battleFace.Clear();
            var stacks = Stacks(mw.Armies.Where(a => a.Units > 0), a => a.Location, a => a.Next == 0 || a.InBattle,
                a => (a.Id == Selected ? 1_000_000 : 0) + (a.Owner == me ? 100_000 : 0) + (a.InBattle ? 10_000 : 0) + a.Units);
            foreach (var (key, members) in stacks)
            {
                // A battle: never nested; the attackers line up on the left facing right, the defenders on the right.
                var battle = members.Any(a => a.InBattle) ? mw.Battles.FirstOrDefault(b => b.Province == members[0].Location) : null;
                if (battle != null)
                {
                    var left = members.Where(a => AttackerSide(mw, battle, a.Owner)).ToList();
                    var right = members.Where(a => !AttackerSide(mw, battle, a.Owner)).ToList();
                    var centre = map.ProvinceCentre(battle.Province);
                    float gap = spacing * (Models ? 0.8f : 0.6f);
                    foreach (var (side, dir) in new[] { (left, -1), (right, 1) })
                        for (int k = 0; k < side.Count; k++)
                        {
                            _battleFace[side[k].Id] = -dir;
                            yield return (side[k], centre + new Vector2(dir * gap, 0) + Cluster(k, side.Count, spacing * 0.8f, spacing * (Models ? 1.05f : 0.75f)));
                        }
                    continue;
                }
                bool open = members.Count == 1 || key == ExpandedArmyStack || members.Any(a => a.Id == Selected);
                for (int k = 0; k < (open ? members.Count : 1); k++)
                {
                    var a = members[k];
                    var pos = map.ProvinceCentre(a.Location);
                    if (a.Next > 0)
                    {
                        var next = map.ProvinceCentre(a.Next);
                        pos = pos.Lerp(map.Near(pos,next), (float)a.Progress * (a.AtSea ? 1f : 0.5f));
                    }
                    // Leave the capital ring visible. ArmyAt uses these same positions.
                    int holder = map.OwnerOf(a.Location);
                    bool atCapital = map.Mode == MapMode.Political && map.Zoom >= 1.4f &&
                        holder > 0 && map._snap.Nation(holder).Capital == a.Location;
                    float offset = atCapital ? (Models ? 48f : 21f) / map.Zoom : 0;
                    if (a.Next > 0) offset *= 1 - (float)a.Progress;
                    if (!open) _stackSize[a.Id] = members.Count;
                    var spread = open ? Cluster(k, members.Count, spacing, spacing * (Models ? 1.05f : 0.75f)) : Vector2.Zero;
                    yield return (a, pos + spread + new Vector2(0, offset));
                }
            }
        }

        private readonly Dictionary<int, int> _battleFace = new();

        /// <summary>Whether a nation fights on the attacking side of a battle (its own nation, or with it in one of its wars).</summary>
        private static bool AttackerSide(MilitaryWorldSnapshot mw, BattleRow b, int nation)
        {
            if (nation == b.Attacker) return true;
            if (nation == b.Defender) return false;
            foreach (var w in mw.Wars)
            {
                if (w.Attackers.Contains(b.Attacker)) { if (w.Attackers.Contains(nation)) return true; if (w.Defenders.Contains(nation)) return false; }
                if (w.Defenders.Contains(b.Attacker)) { if (w.Defenders.Contains(nation)) return true; if (w.Attackers.Contains(nation)) return false; }
            }
            return false;
        }

        /// <summary>
        /// Between the two lines of a battle: shell bursts (a flash, then a dirt cloud), and tracer across no man's land.
        /// Burst spots are hashed from the battle and the shell's cycle, so each battle looks different but stays stable on screen.
        /// </summary>
        private void BattleEffects(MilitaryWorldSnapshot mw, float now, Rect2 view)
        {
            float z = map.Zoom;
            float gap = Spacing * 0.8f;
            foreach (var b in mw.Battles)
            {
                var c = map.ProvinceCentre(b.Province);
                if (!map.InWorldView(view,c)) continue;
                DrawSetTransform(c, 0, Vector2.One / z);
                UnitModels.BattleBursts(this, now, gap * z, b.Province);
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
        }

        /// <summary>
        /// Movement: the ground behind a marching army shows its passage (boot prints for foot soldiers, twin track marks for
        /// vehicles), fading back toward where it set out; a dotted line runs ahead to where it is going.
        /// </summary>
        private void Trail(Vector2 from, Vector2 at, Vector2 to, string lead, Color col, bool ground)
        {
            from = map.Near(at,from); to = map.Near(at,to);
            UnitModels.Trail(this, from, at, to, lead is "armor" or "mechanized" or "artillery" or "air_defense", col, ground, map.Zoom);
        }

        /// <summary>Draws the "+N" badge (and a card edge behind the marker) on a nested stack.</summary>
        private void StackBadge(Vector2 pos, int n, Vector2 corner)
        {
            if (n <= 1) return;
            var font = ThemeDB.FallbackFont;
            DrawSetTransform(pos, 0, Vector2.One / map.Zoom);
            string text = "+" + (n - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var w = font.GetStringSize(text, HorizontalAlignment.Left, -1, 10);
            var box = new Rect2(corner - new Vector2(0, 7), new Vector2(w.X + 8, 14));
            DrawRect(box.Grow(1), new Color("0b1425"));
            DrawRect(box, new Color("e9d9a6"));
            DrawString(font, box.Position + new Vector2(4, 11), text, HorizontalAlignment.Left, -1, 10, new Color("16212a"));
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        /// <summary>Opens the nested stack under a map point, if any; returns false when there is none.</summary>
        public bool HitCounter(Vector2 pos,Vector2 pt)
        {
            var d=(map.Near(pos,pt)-pos)*map.Zoom;
            return Mathf.Abs(d.X)<=22 && (Models ? !map.ModelsOnly && d.Y is >=15 and <=37 : Mathf.Abs(d.Y)<=12);
        }

        public bool ExpandAt(Vector2 pt)
        {
            if (map.Contacts is not { } mw) return false;
            float r = (Models ? map.ArmyModelRadius : map.DefFloat("client.army_marker_px") * 1.6f) / map.Zoom;
            foreach (var (a, pos) in Positions(mw))
                if (StackSize(a.Id) > 1 && (map.Near(pt,pos).DistanceTo(pt) <= r || HitCounter(pos,pt))) { ExpandedArmyStack = a.Location; ExpandedFleetStack = 0; QueueRedraw(); return true; }
            foreach (var (f, pos) in FleetPositions(mw))
                if (_fleetStackSize.GetValueOrDefault(f.Id, 1) > 1 && (map.Near(pt,pos).DistanceTo(pt) <= r || HitCounter(pos,pt))) { ExpandedFleetStack = f.Zone; ExpandedArmyStack = 0; QueueRedraw(); return true; }
            return false;
        }

        private Color ColourOf(int owner)
        {
            var s = map._snap;
            int me = s.PlayerNation;
            if (owner == me) return map.DefColor("client.army_own_color");
            if (me > 0 && s.PlayerMilitary is { } pm)
            {
                foreach (var w in pm.Wars)
                {
                    if (w.Enemies.Contains(owner)) return map.DefColor("client.army_enemy_color");
                    if (w.Allies.Contains(owner)) return map.DefColor("client.army_ally_color");
                }
            }
            return map.DefColor("client.army_other_color");
        }

        // Screen-space silhouettes keep the count legible at every camera scale.
        private static readonly Vector2[] Ship =
        {
            new(-8, 0), new(-4, 0), new(-4, -2), new(-1, -2), new(-1, -4),
            new(1, -4), new(1, -1), new(5, -1), new(5, 0), new(8, 0), new(5, 3), new(-6, 3)
        };
        private static readonly Vector2[] Plane =
        {
            new(0, -5), new(1, -2), new(7, 1), new(7, 2), new(1, 1),
            new(1, 3), new(3, 5), new(-3, 5), new(-1, 3), new(-1, 1),
            new(-7, 2), new(-7, 1), new(-1, -2)
        };

        private void Badge(Vector2 center, float radius, Color fill, Color edge, bool selected)
        {
            var box = new Rect2(center - new Vector2(radius, 12), new Vector2(radius * 2, 24));
            DrawRect(box.Grow(1.5f), new Color("0b1425cc"));
            DrawRect(box, fill);
            DrawRect(box, selected ? Colors.White : edge, false, selected ? 2.2f : 1.2f);
        }

        // Shown positions glide toward the snapshot positions so marching looks continuous between ticks.
        private readonly Dictionary<int, Vector2> _shown = new();
        private readonly Dictionary<int, int> _facing = new();
        private float _dt;
#if MERIDIAN_UI_TESTS
        public double ProbeTime => _motionTime;
#endif
        private double _motionTime = .35, _sampleBudget, _lastMotion;
        private bool _running;
        private Rect2 _drawnView;

        public override void _Process(double delta)
        {
            if (map.Contacts is null) return;
            // Static counters and paused models scroll with the world. Refill
            // them at the edge of the pre-drawn margin, including seam jumps.
            var window = GetCanvasTransform().AffineInverse() * GetViewportRect();
            if (!_drawnView.Encloses(window)) QueueRedraw();
            if (!Models) return;
            if (_pending.Count>0)
            {
                foreach(var (key,kind) in _pending) MakePiece(key,kind);
                _pending.Clear();
                QueueRedraw();
            }
            bool running = map.AnimateUnits && !map._snap.Paused;
            bool redraw = running != _running;
            _running = running;
            if (running)
            {
                // Keep fractional frames and cap catch-up after a window stall.
                double step = System.Math.Min(delta, .1);
                _motionTime += step;
                _sampleBudget += step;
                double interval = 1.0 / (map.DetailLevel == 3 ? 60 : 30);
                if (_sampleBudget + 1e-7 >= interval)
                {
                    _sampleBudget = System.Math.Max(0, _sampleBudget - interval) % interval;
                    redraw = true;
                }
            }
            if (redraw) QueueRedraw();
        }

        // Build only visible class/pose pairs. The fallback is drawn during first allocation.
        private readonly Dictionary<string,string> _pending = new();
        private readonly Dictionary<string,(Control Actor,SubViewport Stage, Node3D Mesh, Texture2D Image)> _pieces = new();
        private readonly Dictionary<string,float> _frames = new();
        private PackedScene? _scene;

        private void MakePiece(string key,string kind)
        {
            _scene ??= GD.Load<PackedScene>("res://scenes/Inspection.tscn");
            var actor = _scene.Instantiate<Control>();
            actor.Visible = false;
            AddChild(actor);
            var stage = actor.Call("prepare_piece",kind,key.EndsWith("/Moving", System.StringComparison.Ordinal),
                key.EndsWith("/Firing", System.StringComparison.Ordinal)).AsGodotObject() as SubViewport;
            var mesh = actor.Get("root").AsGodotObject() as Node3D;
            if(stage==null || mesh==null){actor.QueueFree();return;}
            _pieces[key]=(actor,stage,mesh,stage.GetTexture());
        }

        private Texture2D? Piece(string kind,float now,UnitModels.Pose pose=UnitModels.Pose.Idle)
        {
            if(DisplayServer.GetName()=="headless" || !System.Array.Exists(UnitModels.Classes,c=>c==kind)) return null;
            if(!map.AnimateUnits)pose=UnitModels.Pose.Idle;
            string key=pose==UnitModels.Pose.Idle ? kind : kind+"/"+pose;
            if(!_pieces.TryGetValue(key,out var piece))
            {
                _pending[key]=kind;
                return null;
            }
            bool moving=pose!=UnitModels.Pose.Idle;
            // The redraw clock already limits detail to 30/60 Hz. A second 14/24
            // Hz gate caused an uneven cadence. Render each shared pose once per draw.
            float frame = moving ? now : -1f;
            if(!_frames.TryGetValue(key,out var previous) || frame!=previous)
            {
                _frames[key]=frame;
                if(kind.StartsWith("air/",System.StringComparison.Ordinal))
                    piece.Mesh.Rotation=new Vector3(moving ? 0.22f*Mathf.Sin(now*1.14f)+0.054f*Mathf.Sin(now*2.28f) : 0,0,
                        moving ? 0.036f*Mathf.Sin(now*1.14f-0.6f) : 0);
                else if(moving) piece.Actor.Call("motion",now,pose==UnitModels.Pose.Firing,
                    pose==UnitModels.Pose.Moving ? 1f : 0f,pose==UnitModels.Pose.Moving ? now : 0f);
                piece.Stage.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
            }
            return piece.Image;
        }

        private void DrawFormation(string kind, UnitModels.Pose pose, float now, float seed, Color dress, Color side, UnitModels.Sky sky)
        {
            var texture = Piece(kind, now, pose);
            if (texture == null)
            {
                UnitModels.Land(this, kind, pose, now, seed, dress, side, sky);
                return;
            }
            float t = now + seed * 3.7f;
            float width = Mathf.Clamp(38f + (map.Zoom - 3f) * 2.5f, 38f, 54f);
            var tint = dress == ContractorBody ? new Color("a0a8b3") : Colors.White;
            if (sky == UnitModels.Sky.Snow) tint *= new Color(1.16f, 1.2f, 1.35f);
            if (sky == UnitModels.Sky.Rain) tint *= new Color("c3ccdc");
            // The shared rig already applies body weight and barrel recoil. Keep
            // effects in phase with its clock, without shifting the whole sprite.
            UnitModels.PieceEffects(this, pose, pose==UnitModels.Pose.Firing ? now : t, side, sky, map.ShowWarEffects);
            float rise = pose == UnitModels.Pose.Idle && map.AnimateUnits &&
                (kind is "infantry" or "special_forces") ? 0.26f*Mathf.Sin(t*2.43f) : 0;
            var rect = new Rect2(-width/2, 6 - width*0.75f - rise, width, width*0.75f+rise);
            DrawTextureRect(texture, new Rect2(rect.Position + new Vector2(0.85f,1.1f),rect.Size),false,new Color("090d19a8"));
            DrawTextureRect(texture, rect, false, tint);
        }

        private Vector2 Smooth(int id, Vector2 target)
        {
            if (!_shown.TryGetValue(id, out var p)) p = target;
            p = map.Near(target,p);
            if (p.DistanceTo(target) > 60f / map.Zoom * 10f) p = target;
            p = map.AnimateUnits && !map._snap.Paused ? p.Lerp(target, 1 - Mathf.Exp(-_dt * 4f)) : target;
            _shown[id] = p;
            return p;
        }

        private int Facing(int id, float dx)
        {
            if (Mathf.Abs(dx) > 1e-4f) _facing[id] = dx < 0 ? -1 : 1;
            return _facing.TryGetValue(id, out int f) ? f : 1;
        }

        private static float Seed(int id) => (id * 0.6180339f) % 1f;

        private Rect2 VisibleRect()
        {
            var r = GetCanvasTransform().AffineInverse() * GetViewportRect();
            return r.Grow(map.DefFloat("client.unit_model_px") * 2 / map.Zoom);
        }

        private void DrawModel(Vector2 pos, int face, System.Action draw, float pitch = 0)
        {
            float s = map.DefFloat("client.unit_model_px") / 30f / map.Zoom;
            DrawSetTransform(pos + new Vector2(0, 8f / map.Zoom), 0, new Vector2(s, s));
            UnitModels.Shadow(this, 15);
            DrawSetTransform(pos + new Vector2(0, 8f / map.Zoom), pitch * face, new Vector2(face * s, s));
            draw();
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        /// <summary>The count tag under a model: number, strength bar, and outlines for selection and battle.</summary>
        private static readonly Color ContractorBody = new("2a2c2e");

        /// <summary>Corporate contractors: a black-and-gold PMC tag under the marker (a shield when on guard duty).</summary>
        private void ContractorTag(Vector2 pos, Vector2 offset, bool guard)
        {
            var font = ThemeDB.FallbackFont;
            DrawSetTransform(pos, 0, Vector2.One / map.Zoom);
            const string text = "PMC";
            var w = font.GetStringSize(text, HorizontalAlignment.Left, -1, 9);
            float extra = guard ? 9 : 0;
            var box = new Rect2(offset.X - (w.X + extra) / 2 - 3, offset.Y - 6, w.X + extra + 6, 12);
            var gold = new Color("d8b45a");
            DrawRect(box, new Color("111214ee"));
            DrawRect(box, gold, false, 1f);
            DrawString(font, new Vector2(box.Position.X + 3, offset.Y + 3.5f), text, HorizontalAlignment.Left, -1, 9, gold);
            if (guard)
            {
                var c = new Vector2(box.End.X - 7, offset.Y);
                DrawColoredPolygon(new[] { c + new Vector2(-3.5f, -4), c + new Vector2(3.5f, -4), c + new Vector2(3.5f, 0), c + new Vector2(0, 4.5f), c + new Vector2(-3.5f, 0) }, gold);
            }
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        // Screen-space tactical symbol, strength and (for land formations) morale.
        private void Chip(Vector2 pos,int count,double strength,Color col,bool selected,bool battle,bool retreating,
            string kind,int owner,bool moving=false,double morale=-1,int rank=0,double supply=1,float now=0,bool model=true)
        {
            var font=Ui.UiTheme.Bold ?? ThemeDB.FallbackFont;
            DrawSetTransform(pos,0,Vector2.One/map.Zoom);
            var rim=selected?new Color("ffe1a1"):battle?new Color("ff7758"):col.Lerp(Colors.White,0.27f);
            if(model && (selected || battle))
                for(int j=0;j<4;j++)
                {
                    float arc=j*Mathf.Pi*0.5f+0.2f;
                    DrawArc(Vector2.Zero,26,arc,arc+1.17f,14,new Color("081422b0"),4,true);
                    DrawArc(Vector2.Zero,26,arc,arc+1.17f,14,rim,2,true);
                }
            if(!model || !map.ModelsOnly)
            {
                float y=model?15:-11;
                var box=new Rect2(-21,y,42,21);
                var white=new Color("f2eee0");
                DrawRect(box.Grow(1.5f),new Color("020914ba"));
                DrawRect(box,new Color("081728f8"));
                DrawRect(box,rim,false,selected||battle?2:1);
                DrawRect(new Rect2(-20,y+1,4,15),owner>0?map.PoliticalInk(owner):col);
                Vector2 c=new(-8,y+8.5f);
                void Stroke(float x,float h,float u,float v)=>DrawLine(c+new Vector2(x,h),c+new Vector2(u,v),white,1.25f,true);
                if(kind.StartsWith("sea/",System.StringComparison.Ordinal))
                {
                    Stroke(-6,0,-3,3); Stroke(-3,3,4,3); Stroke(4,3,6,0); Stroke(-6,0,6,0); Stroke(0,-4,0,0);
                }
                else if(kind.StartsWith("air/",System.StringComparison.Ordinal))
                {Stroke(-6,2,0,-3);Stroke(0,-3,6,2);Stroke(0,-4,0,4);}
                else if(kind=="artillery") DrawCircle(c,3,white);
                else if(kind=="air_defense") DrawArc(c+new Vector2(0,3),5,Mathf.Pi,Mathf.Tau,12,white,1.4f,true);
                else
                {
                    if(kind is "armor" or "mechanized")
                    {
                        DrawArc(c+new Vector2(-3,0),3,Mathf.Pi/2,1.5f*Mathf.Pi,8,white,1.25f,true);
                        DrawArc(c+new Vector2(3,0),3,-Mathf.Pi/2,Mathf.Pi/2,8,white,1.25f,true);
                        Stroke(-3,-3,3,-3);Stroke(-3,3,3,3);
                    }
                    else DrawRect(new Rect2(c-new Vector2(6,4),new Vector2(12,8)),white,false,1);
                    if(kind!="armor"){Stroke(-5,-3,5,3);Stroke(5,-3,-5,3);}
                }
                string text=count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                DrawString(font,new Vector2(0,y+13),text,HorizontalAlignment.Center,19,count>=100?10:12,white);
                void Meter(float dy,double fraction,Color ink)
                {
                    DrawRect(new Rect2(-20,y+dy,40,2),new Color("394251"));
                    DrawRect(new Rect2(-20,y+dy,40*Mathf.Clamp((float)fraction,0,1),2),ink);
                }
                Meter(16,strength,strength<0.4?new Color("f78864"):new Color("72dbad"));
                if(morale>=0)Meter(19,morale,new Color("71bcff"));
                if(moving||retreating)
                {
                    int d=retreating?-1:1;
                    var tone=retreating?new Color("ff926b"):white;
                    DrawLine(new(22*d,y+4),new(26*d,y+8),tone,2,true);
                    DrawLine(new(26*d,y+8),new(22*d,y+12),tone,2,true);
                }
                if(rank>0 && !moving && !retreating)UnitModels.Chevrons(this,new Vector2(26,y+13),rank);
                if(supply<0.5)UnitModels.SupplyWarning(this,new Vector2(-27,y+6),supply,now);
            }
            DrawSetTransform(Vector2.Zero,0,Vector2.One);
        }

        /// <summary>
        /// Supply lines in model view: for our armies abroad (and the selected army), the line from the depot with convoys on it,
        /// raided legs red. The route mixes provinces (positive) and sea zones (negative).
        /// </summary>
        private void DrawSupplyLines(MilitaryWorldSnapshot mw, int me, float now, Rect2 view)
        {
            float z = map.Zoom;
            foreach (var a in mw.Armies)
            {
                if (a.SupplyRoute.IsDefaultOrEmpty || a.SupplyRoute.Length < 2) continue;
                if (a.Owner != me && a.Id != Selected) continue;
                var col = ColourOf(a.Owner);
                for (int i = 0; i < a.SupplyRoute.Length - 1; i++)
                {
                    int x = a.SupplyRoute[i], y = a.SupplyRoute[i + 1];
                    var p = x > 0 ? map.ProvinceCentre(x) : map.ZoneCentre(-x);
                    var q = y > 0 ? map.ProvinceCentre(y) : map.ZoneCentre(-y);
                    q = map.Near(p,q);
                    if (!map.InWorldView(view,p) && !map.InWorldView(view,q)) continue;
                    bool sea = x < 0 || y < 0;
                    bool raided = !a.SupplyRaided.IsDefault && a.SupplyRaided.Contains(i);
                    UnitModels.SupplyLeg(this, p, q, sea, raided, now, a.Id * 31 + i, col, z);
                }
            }
        }

        public override void _Draw()
        {
            _airTargets.Clear();
            if (map.Contacts is not { } mw) return;
            _dt = (float)System.Math.Min(_motionTime - _lastMotion, 1);
            _lastMotion = _motionTime;
            float z = map.Zoom;
            float px = map.DefFloat("client.army_marker_px") / z;
            int me = map._snap.PlayerNation;
            bool showAll = z >= map.DefFloat("client.army_min_zoom") &&
                (map.Mode != MapMode.Political || z >= 2f);
            var font = ThemeDB.FallbackFont;

            Rect2? labelSpace = null;
            // Pin national aggregates to the capital only in thematic modes.
            // These are national totals. The simulation assigns no local plant sites.
            if(me>0 && z>=2.5f && (map.Mode is MapMode.Economy or MapMode.Supply) && map._snap.Nation(me).Capital>0)
            {
                var centre=map.ProvinceCentre(map._snap.Nation(me).Capital);
                if(map.InWorldView(VisibleRect(),centre))
                {
                    var industry=map._snap.Industry;
                    var logistics=map._snap.Logistics;
                    bool economic=map.Mode==MapMode.Economy;
                    if(economic ? industry!=null : logistics!=null)
                    {
                        float coverage=(float)(economic?industry!.Fill:logistics!.Sustainability);
                        var tint=new Color(coverage<0.75f?"ffae75":"78ddbe");
                        string heading=economic?"NATIONAL INDUSTRY":"NATIONAL SUPPLY";
                        string reading=economic?$"{coverage:P0} filled   •   {industry!.Projects.Length} projects":$"{coverage:P0} sustain   •   {logistics!.LevelName}";
                        float width=Mathf.Max(184,font.GetStringSize(reading,HorizontalAlignment.Left,-1,13).X+28);
                        DrawSetTransform(centre,0,Vector2.One/z);
                        var panel=new Rect2(-width-114,-133,width,58);
                        labelSpace = new Rect2(centre + panel.Position/z, panel.Size/z).Grow(44f/z);
                        DrawLine(new(-14,-14),new(-114,-84),new Color("081322"),4,true);
                        DrawLine(new(-14,-14),new(-114,-84),tint,1,true);
                        DrawRect(panel,new Color("091728f2"));
                        DrawRect(panel,new Color("526577"),false,1);
                        DrawString(font,panel.Position+new Vector2(12,18),heading+"   /   F4",HorizontalAlignment.Left,-1,11,tint);
                        DrawString(font,panel.Position+new Vector2(12,37),reading,HorizontalAlignment.Left,-1,13,new Color("f4e8ce"));
                        var track=new Rect2(panel.Position+new Vector2(12,46),new Vector2(width-24,4));
                        DrawRect(track,new Color("354859"));
                        DrawRect(new Rect2(track.Position,new Vector2(track.Size.X*Mathf.Clamp(coverage,0,1),4)),tint);
                        DrawSetTransform(Vector2.Zero,0,Vector2.One);
                    }
                }
            }

            if(map._snap.Strategy is {} desk)
            {
                foreach(var incident in desk.Crises.Where(c=>c.Place>0))
                {
                    var focusPoint=map.ProvinceCentre(incident.Place);
                    float pulse=(float)(_motionTime % 2.4 / 2.4);
                    Color alert=new(incident.Easing?"66d3b7":incident.Closed?"ff8257":"ffce80");
                    DrawArc(focusPoint,(22+17*pulse)/z,0,Mathf.Tau,48,new Color(alert,1-pulse),2/z,true);
                    DrawArc(focusPoint,22/z,0,Mathf.Tau,48,new Color("09131d"),4/z,true);
                    DrawArc(focusPoint,22/z,0,Mathf.Tau,48,alert,1.6f/z,true);
                    foreach(int sign in new[]{1,-1})
                        DrawLine(focusPoint+new Vector2(sign*18,0)/z,focusPoint+new Vector2(sign*29,0)/z,alert,3/z,true);
                    if(z>=2.25f && map.Mode is MapMode.Political or MapMode.Supply or MapMode.Resources or MapMode.Economy)
                    {
                        string title=(incident.Closed?incident.Gate+" closed":incident.Title).ToUpperInvariant();
                        string change=incident.Good+"  "+(incident.Cleared?incident.Change.ToString("+0.0%;-0.0%;0.0%"):"Pending")+"    /    F2";
                        float width=Mathf.Max(font.GetStringSize(title,HorizontalAlignment.Left,-1,12).X,
                            font.GetStringSize(change,HorizontalAlignment.Left,-1,12).X)+28;
                        DrawSetTransform(focusPoint,0,Vector2.One/z);
                        var plaque=new Rect2(new Vector2(48,-71),new Vector2(width,46));
                        DrawLine(new(16,-16),new(48,-48),alert,1.5f,true);
                        DrawRect(new Rect2(plaque.Position+new Vector2(1,3),plaque.Size),new Color("04101a80"));
                        DrawRect(plaque,new Color("08192bf4"));
                        DrawRect(plaque,new Color(alert,.52f),false,1);
                        DrawRect(new Rect2(48,-71,3,46),alert);
                        DrawString(font,new(62,-52),title,HorizontalAlignment.Left,-1,12,alert);
                        DrawString(font,new(62,-35),change,HorizontalAlignment.Left,-1,12,new Color("f5e8c7"));
                        DrawSetTransform(Vector2.Zero,0,Vector2.One);
                    }
                }
                Vector2? last=null;
                foreach(int objective in desk.Command.Objectives)
                {
                    var point=map.ProvinceCentre(objective);
                    var tint=new Color("8debd1");
                    if(last.HasValue)
                        DrawDashedLine(last.Value,map.Near(last.Value,point),tint,1.8f/z,8/z);
                    DrawArc(point,15/z,0,Mathf.Tau,32,tint,2/z,true);
                    last=point;
                }
            }
            if (Selected != 0 && Path.Length > 0 && mw.Armies.FirstOrDefault(a => a.Id == Selected) is { } sel)
            {
                var segs = new List<Vector2>();
                var prev = map.ProvinceCentre(sel.Location);
                foreach (var step in Path)
                {
                    var next = map.ProvinceCentre(System.Math.Abs(step)); // negative: a sea leg
                    segs.Add(prev); segs.Add(map.Near(prev,next));
                    prev = next;
                }
                if (segs.Count > 0) DrawMultiline(segs.ToArray(), map.DefColor("client.army_path_color"), 2.5f / z);
            }
            if (!Models)
                foreach (var b in mw.Battles)
                {
                    var c = map.ProvinceCentre(b.Province);
                    DrawCircle(c, px * 2.2f, new Color(1f, 0.15f, 0.1f, 0.35f));
                }
            if (!mw.Conflicts.IsDefault)
            {
                // border conflicts: a cross on each contested province
                var cc = map.DefColor("client.conflict_color");
                float r = px * 0.9f;
                foreach (var cf in mw.Conflicts)
                    foreach (var prov in cf.Zone)
                    {
                        var c = map.ProvinceCentre(prov);
                        DrawLine(c + new Vector2(-r, -r), c + new Vector2(r, r), cc, 2f / z);
                        DrawLine(c + new Vector2(-r, r), c + new Vector2(r, -r), cc, 2f / z);
                    }
            }
            if (mw.Brakes is { } brk)
            {
                // unrecognized annexations: a diamond; insurgents: a filled dot
                var uc = map.DefColor("client.unrecognized_color");
                var ic = map.DefColor("client.insurgency_color");
                float r = px * 0.8f;
                foreach (var a in brk.Annexations)
                {
                    var c = map.ProvinceCentre(a.Province);
                    DrawPolyline(new[] { c + new Vector2(0, -r), c + new Vector2(r, 0), c + new Vector2(0, r), c + new Vector2(-r, 0), c + new Vector2(0, -r) }, uc, 1.5f / z);
                }
                foreach (var prov in brk.Insurgent) DrawCircle(map.ProvinceCentre(prov), px * 0.45f, ic);
            }
            if (!mw.Blockaded.IsDefault && showAll)
            {
                var bc = map.DefColor("client.blockade_color");
                foreach (var prov in mw.Blockaded) DrawArc(map.ProvinceCentre(prov), px * 1.1f, 0, Mathf.Tau, 16, bc, 1.6f / z);
            }
            if (SelectedFleet != 0 && FleetPath.Length > 0 && !mw.Fleets.IsDefault && mw.Fleets.FirstOrDefault(f => f.Id == SelectedFleet) is { } selF)
            {
                var segs = new List<Vector2>();
                var prev = map.ZoneCentre(selF.Zone);
                foreach (var zid in FleetPath)
                {
                    var next = map.ZoneCentre(zid);
                    segs.Add(prev); segs.Add(map.Near(prev,next));
                    prev = next;
                }
                if (segs.Count > 0) DrawMultiline(segs.ToArray(), map.DefColor("client.fleet_route_color"), 2.5f / z);
            }
            bool models = Models;
            _drawnView = (GetCanvasTransform().AffineInverse() * GetViewportRect()).Grow(96f/z);
            var view = _drawnView.Grow(Mathf.Max(160f, map.DefFloat("client.unit_model_px") * 2) / z);
            // Freeze the current phase on pause, including aircraft, wakes and supply.
            float now = map.AnimateUnits ? (float)_motionTime : 0.35f;
            foreach (var (f, pos) in FleetPositions(mw))
            {
                if ((!showAll && f.Owner != me) || !map.InWorldView(view,pos)) continue;
                var col = ColourOf(f.Owner);
                if (models)
                {
                    var shown = Smooth(-f.Id, pos);
                    if (f.Next > 0) Trail(map.ZoneCentre(f.Zone), shown, map.ZoneCentre(f.Next), "", col, false);
                    int face = Facing(-f.Id, f.Next > 0 ? map.Near(map.ZoneCentre(f.Zone),map.ZoneCentre(f.Next)).X - map.ZoneCentre(f.Zone).X : 0);
                    bool rough = map.RoughSea(f.Zone);
                    DrawModel(shown, face, () => UnitModels.Ship(this, f.Lead, f.Next > 0 && map.AnimateUnits ? UnitModels.Pose.Moving : UnitModels.Pose.Idle,
                        now, Seed(f.Id), col, rough, Piece("sea/" + f.Lead, now)), UnitModels.ShipPitch(now, Seed(f.Id), rough));
                    Chip(shown, f.Ships, f.Strength, col, f.Id == SelectedFleet, false, f.Retreating,"sea/"+f.Lead,f.Owner,f.Next>0);
                    StackBadge(shown, _fleetStackSize.GetValueOrDefault(f.Id, 1), new Vector2(14, -6));
                    continue;
                }
                Chip(pos,f.Ships,f.Strength,col,f.Id==SelectedFleet,false,f.Retreating,"sea/"+f.Lead,f.Owner,f.Next>0,model:false);
                if(f.Carriers)DrawCircle(pos+new Vector2(18,-11)/z,3/z,new Color("ffce71"));
                StackBadge(pos,_fleetStackSize.GetValueOrDefault(f.Id,1),new Vector2(15,-13));
            }
            var placed = Positions(mw).ToList(); // Also reserve ground markers before laying out airbases.
            if (models && !mw.AirWings.IsDefault)
            {
                var occupied = placed.Where(x => (showAll || x.Army.Owner == me) && map.InWorldView(view,x.Pos))
                    .Select(x => x.Pos).ToList();
                AirModels(mw, false, now, showAll, view, occupied, labelSpace);
            }
            if (!models && !mw.AirWings.IsDefault && me > 0)
            {
                // Our air wings: an aircraft above their base (or army) with the squadron count.
                var slot = new Dictionary<int, int>();
                float P = map.DefFloat("client.air_marker_px");
                var col = map.DefColor("client.army_own_color");
                foreach (var w in mw.AirWings)
                {
                    if (w.Owner != me || w.Size == 0) continue;
                    slot.TryGetValue(w.Location, out int k);
                    slot[w.Location] = k + 1;
                    var pos = map.ProvinceCentre(w.Location);
                    var badge=pos+new Vector2(k*46,-P*2.8f)/z;
                    if (!map.InWorldView(view,badge)) continue;
                    Chip(badge,w.Size,w.Strength,col,w.Id==SelectedWing,false,false,"air/"+w.Role,w.Owner,w.Mission is not ("none" or ""),model:false);
                    _airTargets.Add((w.Id,badge));
                }
            }
            var body = map.DefColor("client.unit_model_color");
            if (models) DrawSupplyLines(mw, me, now, view);
            if (models && !mw.Battles.IsDefault) BattleEffects(mw, now, view);
            foreach (var (a, pos) in placed)
            {
                if ((!showAll && a.Owner != me) || !map.InWorldView(view,pos)) continue;
                var col = ColourOf(a.Owner);
                if (models && !a.AtSea)
                {
                    var shown = Smooth(a.Id, pos);
                    float dx = 0;
                    if (a.Next > 0)
                    {
                        dx = map.ProvinceCentre(a.Next).X - map.ProvinceCentre(a.Location).X;
                        if (Mathf.Abs(dx) > map._geo.Width / 2) dx = -dx;
                    }
                    int face = _battleFace.TryGetValue(a.Id, out int bf) ? bf : Facing(a.Id, dx);
                    var pose = a.InBattle && map.AnimateUnits ? UnitModels.Pose.Firing : a.Next > 0 && map.AnimateUnits ? UnitModels.Pose.Moving : UnitModels.Pose.Idle;
                    if (a.Next > 0 && !a.InBattle) Trail(map.ProvinceCentre(a.Location), shown, map.ProvinceCentre(a.Next), a.Lead, col, !a.AtSea);
                    var sky = map.SkyAt(a.Location);
                    var dress = a.Contractor != 0 ? ContractorBody : body;
                    DrawModel(shown, face, () => DrawFormation(a.Lead, pose, now, Seed(a.Id), dress, col, sky));
                    Chip(shown, a.Units, a.Strength, col, a.Id == Selected, a.InBattle, a.Retreating,a.Lead,a.Owner,a.Next>0,a.Morale, UnitModels.Rank(a.Experience), a.AtSea ? 1 : a.Supply, now);
                    if (a.Contractor != 0) ContractorTag(shown, new Vector2(0, map.ModelsOnly?19:44), a.Guard);
                    StackBadge(shown, StackSize(a.Id), new Vector2(16, -10));
                    continue;
                }
                Chip(pos,a.Units,a.Strength,col,a.Id==Selected,a.InBattle,a.Retreating,
                    a.AtSea?"sea/transport":a.Lead,a.Owner,a.Next>0,a.Morale,UnitModels.Rank(a.Experience),a.AtSea?1:a.Supply,now,false);
                StackBadge(pos,StackSize(a.Id),new Vector2(15,-13));
                if (a.Contractor != 0) ContractorTag(pos, new Vector2(0, 20), a.Guard);
            }
            if (models && !mw.AirWings.IsDefault) AirModels(mw, true, now, showAll, view);
        }

        private static readonly Vector2[] ApronOffsets = {
            new(-60,-20), new(60,-24), new(0,-78), new(-78,-61), new(78,-61), new(-89,34), new(89,34), new(0,-132)
        };

        /// <summary>
        /// Air wings as models: wings without a mission are parked on an apron beside their base; wings on a mission circle
        /// overhead with contrails, their shadows on the ground and the mission below them (bombs, strafing, supply drops).
        /// Called twice: parked wings under the armies, flying wings over them.
        /// </summary>
        private void AirModels(MilitaryWorldSnapshot mw, bool flyingPass, float now, bool showAll, Rect2 view, List<Vector2>? occupied=null, Rect2? labelSpace=null)
        {
            int me = map._snap.PlayerNation;
            float z = map.Zoom;
            float unit = map.DefFloat("client.unit_model_px") / 30f;
            float s = unit * 0.85f / z;
            var outline = new Color(0.06f, 0.08f, 0.1f, 0.85f);
            var slot = new Dictionary<int, int>();
            // parked wings at one base nest into a single apron with a "+N" badge
            var parked = new Dictionary<int, int>();
            foreach (var w in mw.AirWings)
                if (w.Size > 0 && (showAll || w.Owner == me) && (w.Mission is "none" or "")) parked[w.Location] = parked.GetValueOrDefault(w.Location) + 1;
            var parkedShown = new HashSet<int>();
            foreach (var w in mw.AirWings)
            {
                if (w.Size == 0 || (!showAll && w.Owner != me)) continue;
                bool flying = w.Mission != "none" && w.Mission != "";
                if (!flying && !parkedShown.Add(w.Location)) continue;
                int k = 0;
                if (flying) { slot.TryGetValue(w.Location, out k); slot[w.Location] = k + 1; }
                if (flying != flyingPass) continue;
                var basePos = map.ProvinceCentre(w.Location);
                if (!map.InWorldView(view,basePos)) continue;
                var col = ColourOf(w.Owner);

                float seed = Seed(w.Id);
                var plane = Piece("air/" + w.Role, now, flying ? UnitModels.Pose.Moving : UnitModels.Pose.Idle);
                if (!flying)
                {
                    // Try nearby slots in stable order. Airfields have a leader back to their province.
                    var apron = basePos + new Vector2(-60, -20) / z;
                    float best = -1f;
                    foreach (var delta in ApronOffsets)
                    {
                        var candidate = basePos + delta / z;
                        if (labelSpace?.HasPoint(candidate)==true) continue;
                        float clear = 85f;
                        foreach (var p in occupied!) clear = Mathf.Min(clear, (p-candidate).Length()*z);
                        if (clear > best) { best=clear; apron=candidate; }
                        if (clear >= 76f) break;
                    }
                    occupied!.Add(apron);
                    if (w.Owner == me) _airTargets.Add((w.Id,apron));
                    DrawLine(basePos,apron,new Color("0a141fb6"),2.8f/z,true);
                    DrawLine(basePos,apron,new Color("dbd7beac"),1.0f/z,true);
                    DrawSetTransform(apron, -0.35f, Vector2.One / z);
                    var landing = new Rect2(-26, -17, 52, 34);
                    DrawRect(landing.Grow(1.4f), new Color("08121acb"));
                    DrawRect(landing, new Color("273947ec"));
                    DrawRect(landing,col.Lerp(Colors.White,0.35f),false,1,true);
                    for (int lane=-1;lane<=1;lane+=2)
                        for (int j=-2;j<=2;j++)
                            DrawLine(new(lane*20,j*4),new(lane*24,j*4),new Color("ecdbb391"),1.5f);
                    DrawLine(new(-22, 0), new(22, 0), new Color("c3c6ba65"), 1f);
                    DrawSetTransform(apron + new Vector2(2, 2) / z, -0.58f, new Vector2(s, s));
                    UnitModels.Aircraft(this, w.Role, now, false, col, shadow: true, model: plane);
                    DrawSetTransform(apron, -0.58f, new Vector2(s, s));
                    UnitModels.Aircraft(this, w.Role, now, false, col, model: plane);
                    Chip(apron + new Vector2(0, 9) / z, w.Size, w.Strength, col, w.Id == SelectedWing, false, false,"air/"+w.Role,w.Owner,flying);
                    StackBadge(apron + new Vector2(0, -6) / z, parked[w.Location], new Vector2(20, -10));
                    continue;
                }
                var (radius, speed) = w.Role switch
                {
                    "bomber" => (44f, 0.45f), "transport" => (40f, 0.4f), "drone" => (22f, 0.35f), "cas" => (28f, 0.85f), _ => (34f, 1.05f)
                };
                radius *= unit * 1.13f;
                float dir = w.Id % 2 == 0 ? 1 : -1;
                var centre = basePos + new Vector2(k * 40, -40 - k * 16) / z;
                var lift = new Vector2(-7, -16) / z; // planes fly above their shadows
                {
                    // One representative aircraft per wing.
                    float a = dir * (now * speed + seed * Mathf.Tau);
                    float r = radius;
                    Vector2 At(float ang) => centre + new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r * 0.62f) / z;
                    var p = At(a);
                    var tangent = new Vector2(-Mathf.Sin(a) * r, Mathf.Cos(a) * r * 0.62f) * dir;
                    float heading = tangent.Angle();
                    // shadow on the ground, then a fading contrail, then the plane
                    DrawSetTransform(p, heading, new Vector2(s, s));
                    UnitModels.Aircraft(this, w.Role, now, true, col, shadow: true, model: plane);
                    DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                    if (w.Role is "fighter" or "bomber")
                    {
                        var trail = new Vector2[10];
                        var colours = new Color[10];
                        for (int j = 0; j < 10; j++)
                        {
                            trail[j] = At(a - dir * j * 0.07f) + lift;
                            colours[j] = new Color(1, 1, 1, 0.45f * (1 - j / 10f));
                        }
                        DrawPolylineColors(trail, colours, 1.4f / z);
                    }
                    DrawSetTransform(p + lift, heading, new Vector2(s, s) * 1.12f);
                    UnitModels.Aircraft(this, w.Role, now, true, col, silhouette: outline, model: plane);
                    DrawSetTransform(p + lift, heading, new Vector2(s, s));
                    UnitModels.Aircraft(this, w.Role, now, true, col, model: plane);
                    {
                        if (w.Owner == me) _airTargets.Add((w.Id,p+lift));
                        DrawSetTransform(p + lift, 0, Vector2.One / z);
                        UnitModels.MissionEffect(this, w.Mission, Mathf.PosMod(now * 0.6f + seed, 1f), -lift * z);
                    }
                    DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                }
                if(w.Owner==me && !map.ModelsOnly)_airTargets.Add((w.Id,centre+new Vector2(radius+14,21)/z));
                Chip(centre + new Vector2(radius + 14, -4) / z, w.Size, w.Strength, col, w.Id == SelectedWing, false, false,"air/"+w.Role,w.Owner,flying);
            }
        }
    }
}
