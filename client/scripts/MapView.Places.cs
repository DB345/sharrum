using System.Collections.Generic;
using Godot;

namespace Meridian.Client;

/// <summary>
/// Places on the map when zoomed in, drawn from primitives at a fixed screen size:
/// ports on the coast of big coastal cities, runways at every province that bases air wings, and a landmark beside each
/// capital whose style follows the region (spires, domes and columns, domes and minarets, pagodas, capitols, towers).
/// None of this is sim data: ports and landmarks follow the urban view and the map, runways follow the air wings.
/// </summary>
public partial class MapView
{
    private PlacesLayer _places = null!;
    // per province: the coast point nearest its centre, or none
    private Dictionary<int, (Vector2 At, Vector2 Out)>? _coastPoint;

    private void BuildPlaces()
    {
        _places = new PlacesLayer(this);
        AddChild(_places);
    }

    private (Vector2 At, Vector2 Out)? CoastPoint(int province)
    {
        if (_coastPoint == null)
        {
            _coastPoint = new();
            var best = new Dictionary<int, float>();
            foreach (var b in _geo.Borders)
            {
                if (b.B != 0 || b.A == 0) continue;
                var c = ProvinceCentre(b.A);
                foreach (var p in b.Points)
                {
                    float d = p.DistanceSquaredTo(c);
                    if (best.TryGetValue(b.A, out float bd) && bd <= d) continue;
                    best[b.A] = d;
                    _coastPoint[b.A] = (p, (p - c).Normalized());
                }
            }
        }
        return _coastPoint.TryGetValue(province, out var v) ? v : null;
    }

    public enum LandmarkStyle { Spire, Columns, Minarets, Pagoda, Capitol, Tower }

    private LandmarkStyle StyleOf(int capital)
    {
        var area = _mapData.Area(_mapData.Province(capital).Area);
        string region = _mapData.Region(area.Region).Name;
        return region switch
        {
            _ when region.StartsWith("Western Europe") || region.StartsWith("Northern Europe") => LandmarkStyle.Spire,
            _ when region.StartsWith("Southern Europe") || region.StartsWith("Eastern Europe") => LandmarkStyle.Columns,
            _ when region.StartsWith("Northern Africa") || region.StartsWith("Western Asia") || region.StartsWith("Central Asia")
                || region.StartsWith("Southern Asia") => LandmarkStyle.Minarets,
            _ when region.StartsWith("Eastern Asia") || region.StartsWith("South-Eastern Asia") => LandmarkStyle.Pagoda,
            _ when _mapData.Continent(_mapData.Region(area.Region).Continent).Name.EndsWith("America") => LandmarkStyle.Capitol,
            _ => LandmarkStyle.Tower,
        };
    }

    // Quantize presentation data so small daily changes do not rebuild the scene.
    public void InspectCity(Control stage, int id)
    {
        int i = id - 1;
        var p = _mapData.Province(id);
        int owner = OwnerOf(id);
        var u = _snap.Urban;
        double population = u?.UrbanPopulation[i] ?? _snap.ProvinceEconomy.Population[i];
        double infrastructure = _snap.ProvinceEconomy.Infrastructure[i];
        int density = System.Math.Clamp((int)System.Math.Floor(
            (System.Math.Log10(1 + population) - 3.8) * 1.9 + System.Math.Min(1.7, infrastructure / 30)), 0, 8);
        bool capital = owner > 0 && _snap.Nation(owner).Capital == id;
        if (capital) density = System.Math.Max(2, density);
        double fraction = u != null && u.FootprintKm2[i] > 0 ? u.IndustrialKm2[i] / u.FootprintKm2[i] : 0;
        int damage = ShowWarEffects && _war.Length > i ? Mathf.RoundToInt((float)_war[i] * 3) : 0;
        int lights = Mathf.Clamp(Mathf.CeilToInt((float)(u?.Lights[i] ?? 0.0) * 3), 0, 3);
        stage.Set("weather", id > 0 ? (int)SkyAt(id) : 0);
        stage.Call("activity", false, AnimateUnits);
        stage.Call("city_context", StyleOf(id).ToString(), capital,
            p.Climate.ToString() == "Arid" || p.Terrain.ToString() == "Desert",
            fraction > 0.15 ? 2 : fraction > 0.05 ? 1 : 0, damage,
            Darkness(p.Lon, p.Lat) > 0.52f, lights, ShowCities);
        stage.Call("inspect", "city", id, density, PoliticalInk(owner), damage > 0, p.Terrain.ToString(), p.Coastal);
    }

    private partial class PlacesLayer(MapView map) : Node2D
    {
        private object? _drawnFor;
        private ulong _second;
        private Rect2 _drawnView;

        public override void _Process(double delta)
        {
            // redraw when the zoom or the data behind the places changes
            var window = GetCanvasTransform().AffineInverse() * GetViewportRect();
            var key = (map.Zoom, map._snap.Urban, map.Contacts, map.ShowCities, map.Night, map.Mode, map.ShowWarEffects, map.DetailLevel, map._war);
            if (_drawnView.Encloses(window) && Equals(key, _drawnFor) && (map.Night != NightMode.Live || _second == Time.GetTicksMsec() / 5000)) return;
            _second = Time.GetTicksMsec() / 5000;
            _drawnView = window.Grow(96f / map.Zoom);
            _drawnFor = key;
            QueueRedraw();
        }

        public override void _Draw()
        {
            float z = map.Zoom;
            if (z < map.DefFloat("client.unit_model_zoom") * 0.7f || map.Mode is not (MapMode.Political or MapMode.Terrain)) return;
            var view = _drawnView.Grow(100 / z);
            if (z >= map.DefFloat("client.unit_model_zoom") * 1.55f && map.ShowCities && map._snap.Urban is { } u)
            {
                double min = map.DefFloat("urban.port_min_population");
                for (int i = 0; i < u.UrbanPopulation.Length; i++)
                {
                    double population=u.UrbanPopulation[i];
                    if (population >= min*0.25 && u.FootprintKm2[i]>0)
                    {
                        var point=map.ProvinceCentre(i+1);
                        if(map.InWorldView(view,point))
                        {
                            var province=map._mapData.Province(i+1);
                            float darkness=map.Darkness(province.Lon,province.Lat);
                            float light=(float)u.Lights[i]*darkness;
                            float damage=map._war.Length>i?(float)map._war[i]:0;
                            float size = (0.76f + 0.45f * Mathf.SmoothStep(8,23,z)) / z;
                            DrawSetTransform(point,0,Vector2.One*size);
                            District(i,population/min,u.IndustrialKm2[i]/u.FootprintKm2[i],light,damage,
                                darkness,map.StyleOf(i+1),map.DetailLevel>=2);
                        }
                    }
                    if (u.UrbanPopulation[i] < min || !map._mapData.Provinces[i].Coastal) continue;
                    if (map.CoastPoint(i + 1) is not { } cp || !map.InWorldView(view,cp.At)) continue;
                    DrawSetTransform(cp.At, cp.Out.Angle(), Vector2.One / z);
                    Port(i + 1);
                }
            }
            if (map.Contacts is { AirWings.IsDefault: false } mw)
            {
                var bases = new HashSet<int>();
                foreach (var w in mw.AirWings) if (w.Size > 0) bases.Add(w.Location);
                foreach (int b in bases)
                {
                    var c = map.ProvinceCentre(b) + new Vector2(-66, -10) / z;
                    if (!map.InWorldView(view,c)) continue;
                    DrawSetTransform(c, -0.35f, Vector2.One / z);
                    Runway();
                }
            }
            if (!map.ShowCities || z < map.DefFloat("client.unit_model_zoom") * 1.15f) return;
            foreach (var n in map._snap.Nations)
            {
                if (n.Capital <= 0 || map.OwnerOf(n.Capital) != n.Id) continue;
                var c = map.ProvinceCentre(n.Capital) + new Vector2(26, -2) / z;
                if (!map.InWorldView(view,c)) continue;
                DrawSetTransform(c, 0, Vector2.One / z * 1.25f);
                var p=map._mapData.Province(n.Capital);
                Landmark(map.StyleOf(n.Capital),map.Darkness(p.Lon,p.Lat)>0.52f && map._snap.Urban is { } city && city.Lights[n.Capital-1]>0);
            }
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        // The cluster grows to the north-west, away from the army and the capital
        // marker. Depth-sort streets from the back row to the front. No new hit targets.
        private void District(int seed, double scale, double industry, float light, float damage,
            float dark, LandmarkStyle style, bool detailed)
        {
            int count = scale >= 12 ? 15 : scale >= 4 ? 11 : scale >= 1 ? 7 : 3;
            if (!detailed) count = System.Math.Min(count, 6);
            var tile = style is LandmarkStyle.Columns or LandmarkStyle.Pagoda ? MapPalette.Tile :
                style == LandmarkStyle.Minarets ? MapPalette.Sandstone : MapPalette.Slate;
            var stone = (style == LandmarkStyle.Minarets ? MapPalette.PlacesOchre76 : MapPalette.PlacesGold81);
            var blue = MapPalette.PlacesAzure56;
            var lamp = new Color(MapPalette.PlacesGold79,Mathf.Clamp(light*1.6f,0,1));
            float fade = (1-.55f*damage)*(1-.65f*dark);
            int columns = count > 7 ? 4 : 3;
            int rows = (count + columns - 1) / columns;
            for(int i=0;i<count;i++)
            {
                int hash = (seed*113+i*47+i*i*7)%107;
                int row=i/columns, col=i%columns;
                float x = -9-(columns-1-col)*6.35f+(rows-row-1)*2.4f;
                float y = -5-(rows-row-1)*5.4f+col*1.2f;
                bool works = i==0 && industry>.15;
                bool tower = count>7 && row<rows-1 && hash%3!=0 && !works;
                float w = works ? 6.5f : 4.5f;
                float h = (works ? 3 : tower ? 9+hash%14 : 3+hash%5)*(1-.62f*damage);
                var face = (tower ? blue : stone).Lightened((hash%4)*.042f)*fade;
                face.A=1;
                var roof = (tower || works ? face.Lightened(.19f) : tile.Darkened(1-fade));
                var origin = new Vector2(x,y);
                var front = new Vector2(w,1);
                var side = new Vector2(2.4f,-2.1f);
                var up = new Vector2(0,-h);
                var top = origin+up;
                DrawLine(origin,origin+new Vector2(h*.54f+3,h*.32f),MapPalette.PlacesBlue7,w,true);
                DrawColoredPolygon([origin,origin+front,top+front,top],face.Darkened(.12f));
                DrawColoredPolygon([origin+front,origin+front+side,top+front+side,top+front],face.Darkened(.52f));
                DrawColoredPolygon([top,top+front,top+front+side,top+side],roof);
                if (!tower && !works)
                    DrawLine(top+side*.52f,top+front+side*.52f,roof.Lightened(.22f),.83f,true);
                if (works)
                {
                    DrawLine(top+side,top+side+new Vector2(0,-7),MapPalette.PlacesOrange44,1.75f);
                    DrawLine(top+side+new Vector2(0,-5),top+side+new Vector2(0,-6),stone,1.75f);
                }
                if (!detailed) continue;
                if (tower && hash%2==0)
                    DrawLine(top+side+front*.5f,top+side+front*.5f+new Vector2(0,-4),face,1);
                for(int floor=2;floor<h-1;floor+=3)
                {
                    var start=origin+new Vector2(.55f,-floor);
                    DrawLine(start,start+front*.72f,light>.01f && (hash+floor)%5!=0 ? lamp : MapPalette.PlacesBlue21,.86f);
                }
            }
        }

        /// <summary>Piers oriented along the local coastline with a warehouse and gantry.</summary>
        private void Port(int seed)
        {
            var quay = MapPalette.PlacesGrey56;
            DrawRect(new Rect2(-8,-8,6,16),MapPalette.PlacesBlue33);
            for(int i=0;i<4;i++)
                DrawRect(new Rect2(-7,i*3.6f-7,4.6f,2.6f),((i+seed)%2==0?MapPalette.PlacesOrange50:MapPalette.PlacesAzure75));
            DrawRect(new Rect2(-3, -9, 5, 18), quay);
            for (int i = -1; i <= 1; i++) DrawRect(new Rect2(1, i * 6 - 1, 13, 2.4f), quay);
            DrawRect(new Rect2(4, -5.5f, 9, 2.6f), MapPalette.PlacesGrey35S11);
            if (seed % 2 == 0) DrawRect(new Rect2(3, 3.4f, 7, 2.4f), MapPalette.PlacesOchre36);
            // crane: mast and jib
            DrawLine(new(-1, -9), new(-1, -16), MapPalette.PlacesGold55, 1.4f);
            DrawLine(new(-1, -16), new(9, -14), MapPalette.PlacesGold55, 1.2f);
            DrawLine(new(7, -14.3f), new(7, -9), MapPalette.PlacesGrey20Alpha80, 0.5f);
        }

        /// <summary>A runway with a centre line, threshold bars and a small taxiway.</summary>
        private void Runway()
        {
            DrawRect(new Rect2(-30, -4, 60, 8), MapPalette.PlacesGrey23Alpha90);
            for (float x = -22; x < 22; x += 6) DrawLine(new(x, 0), new(x + 3, 0), MapPalette.PlacesWhite100Alpha75, 0.8f);
            foreach (float x in new[] { -28f, 26f })
                for (int i = -1; i <= 1; i++) DrawLine(new(x, i * 2f), new(x + 2, i * 2f), MapPalette.FxWhite100Alpha70, 0.8f);
            DrawLine(new(10, 4), new(14, 11), MapPalette.PlacesGrey23Alpha90, 3f);
        }

        /// <summary>A capital's landmark standing on y = 0, about 24 px tall; windows glow at night.</summary>
        private void Landmark(LandmarkStyle style, bool night)
        {
            var stone = MapPalette.PlacesGold85;
            var shade = MapPalette.PlacesGold66;
            var roof = MapPalette.PlacesGrey50;
            var glow = night ? MapPalette.PlacesGold72 : MapPalette.PlacesGrey38;
            DrawColoredPolygon(new Vector2[] { new(-12, 1), new(12, 1), new(10, 3), new(-10, 3) }, MapPalette.PlacesBlack0Alpha25);
            DrawRect(new Rect2(-10,-1,20,2),MapPalette.PlacesGrey37);
            DrawRect(new Rect2(-12,1,24,1.4f),stone);
            DrawRect(new Rect2(-10,-5,20,4),MapPalette.PlacesGrey27);
            switch (style)
            {
                case LandmarkStyle.Spire: // a long gothic hall with a clock tower
                    DrawRect(new Rect2(-11, -8, 16, 8), shade);
                    for (int i = 0; i < 5; i++) DrawRect(new Rect2(-10 + i * 3, -6, 1.2f, 3), glow);
                    DrawRect(new Rect2(5, -18, 5, 18), stone);
                    DrawCircle(new(7.5f, -14), 1.5f, MapPalette.PlacesGold92);
                    DrawColoredPolygon(new Vector2[] { new(4.5f, -18), new(10.5f, -18), new(7.5f, -26) }, roof);
                    break;
                case LandmarkStyle.Columns: // a portico with columns under a dome
                    DrawRect(new Rect2(-10,-11,20,10),(night?MapPalette.PlacesOchre34:MapPalette.PlacesGrey35));
                    DrawRect(new Rect2(-11, -2, 22, 2), shade);
                    for (int i = 0; i < 6; i++) DrawRect(new Rect2(-10 + i * 4, -11, 1.6f, 9), stone);
                    DrawColoredPolygon(new Vector2[] { new(-12, -11), new(12, -11), new(0, -15) }, shade);
                    DrawRect(new Rect2(-4, -18, 8, 4), stone);
                    DrawCircle(new(0,-18),4.5f,roof);
                    DrawArc(new(0,-18),4.6f,Mathf.Pi,Mathf.Tau,12,stone,1f,true);
                    DrawLine(new(0,-22),new(0,-25),shade,1.8f);
                    DrawRect(new Rect2(-5,-17,10,2),stone);
                    break;
                case LandmarkStyle.Minarets: // a great dome between two slim minarets
                    DrawRect(new Rect2(-8, -8, 16, 8), stone);
                    DrawCircle(new(0, -9), 6.5f, MapPalette.PlacesAzure46);
                    DrawRect(new Rect2(-8, -9, 16, 2), stone);
                    DrawLine(new(0, -15.5f), new(0, -18), MapPalette.PlacesGold60, 0.8f);
                    foreach (float x in new[] { -11f, 11f })
                    {
                        DrawRect(new Rect2(x - 1, -21, 2, 21), stone);
                        DrawColoredPolygon(new Vector2[] { new(x - 1.4f, -21), new(x + 1.4f, -21), new(x, -25) }, MapPalette.PlacesAzure46);
                    }
                    DrawRect(new Rect2(-1.5f, -5, 3, 5), glow);
                    break;
                case LandmarkStyle.Pagoda: // tiers with upturned eaves
                    for (int i = 0; i < 4; i++)
                    {
                        float w = 10 - i * 2, y = -i * 6;
                        DrawRect(new Rect2(-w * 0.6f, y - 5, w * 1.2f, 5), MapPalette.PlacesOrange48);
                        DrawColoredPolygon(new Vector2[] { new(-w - 1, y - 4), new(w + 1, y - 4), new(w - 2, y - 6.5f), new(-w + 2, y - 6.5f) }, MapPalette.PlacesGrey26);
                        DrawRect(new Rect2(-1, y - 3.5f, 2, 2), glow);
                    }
                    DrawLine(new(0, -24), new(0, -28), MapPalette.PlacesGold60, 0.9f);
                    break;
                case LandmarkStyle.Capitol: // white wings and a tall dome
                    DrawRect(new Rect2(-13, -6, 26, 6), MapPalette.PlacesGold93);
                    for (int i = 0; i < 8; i++) DrawRect(new Rect2(-12 + i * 3.2f, -4.5f, 1.2f, 3), glow);
                    DrawRect(new Rect2(-4, -12, 8, 6), MapPalette.PlacesGold93);
                    DrawCircle(new(0, -13), 4.5f, MapPalette.PlacesGold95);
                    DrawRect(new Rect2(-4.5f, -13, 9, 1.5f), MapPalette.PlacesGold93);
                    DrawLine(new(0, -17.5f), new(0, -21), MapPalette.PlacesGold93, 1f);
                    break;
                default: // a modern broadcast tower beside a glass block
                    DrawRect(new Rect2(-11, -12, 9, 12), MapPalette.PlacesAzure51);
                    for (int i = 0; i < 4; i++) DrawLine(new(-11, -10 + i * 3), new(-2, -10 + i * 3), glow, 0.6f);
                    DrawColoredPolygon(new Vector2[] { new(2, 0), new(8, 0), new(5.5f, -20), new(4.5f, -20) }, stone);
                    DrawCircle(new(5, -16), 2.6f, shade);
                    DrawLine(new(5, -20), new(5, -27), MapPalette.PlacesGold80, 0.8f);
                    DrawCircle(new(5, -27), 0.8f, night ? MapPalette.PlacesRed60 : MapPalette.PlacesGold80);
                    break;
            }
        }
    }
}
