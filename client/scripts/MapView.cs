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
        BuildSea();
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

    internal bool AccessibleColours { get; private set; }

    internal void UseAccessibleColours(bool enabled)
    {
        if (AccessibleColours == enabled) return;
        AccessibleColours = enabled;
        Refresh();
    }

    internal Color Category(Color ink) => AccessibleColours ? MapPalette.Accessible(ink) : ink;

    internal Color RelationInk(int index) => AccessibleColours ? MapPalette.Relations[index]
        : new Color(_defs.GetStringList("client.relation_colors")[index]);

    internal Color ExceptionInk(string kind) => AccessibleColours ? MapPalette.Extreme : DefColor($"client.{kind}_color");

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
            (Mode == MapMode.Terrain && CoverChanged(old, snap)) || (Mode is MapMode.Terrain or MapMode.Political && CoastChanged(old, snap)))) Refresh();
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
    internal Color Gradient(string key, double t)
    {
        if (AccessibleColours)
        {
            var palette = key is "client.opinion_colors" or "client.air_colors" ? MapPalette.Diverging : MapPalette.Sequential;
            double position = System.Math.Clamp(t, 0, 1) * (palette.Length - 1);
            int index = System.Math.Min((int)position, palette.Length - 2);
            return palette[index].Lerp(palette[index + 1], (float)(position - index));
        }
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

    /// <summary>Hover and selection outlines.</summary>
    private partial class HighlightLayer(MapView map) : Node2D
    {
        public int Hovered, Selected, Nation;

        public override void _Draw()
        {
            float w = map.DefFloat("client.map.highlight_px") / map.Zoom;
            if (Nation > 0)
            {
                Outline(Nation, MapPalette.MapViewOchre9, w * 3, true);
                Outline(Nation, MapPalette.MapViewGold74, w * 1.55f, true);
            }
            if (Hovered != 0 && Hovered != Selected) Outline(Hovered, map.DefColor("client.map.hover_color"), w);
            if (Selected != 0)
            {
                Outline(Selected, MapPalette.MapViewOchre10, w * 2.6f);
                Outline(Selected, MapPalette.MapViewGold73, w * 1.3f);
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

}
