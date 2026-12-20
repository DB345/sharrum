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
        stage.Call("city_context", StyleOf(id).ToString(), capital,
            p.Climate.ToString() == "Arid" || p.Terrain.ToString() == "Desert",
            fraction > 0.15 ? 2 : fraction > 0.05 ? 1 : 0, damage,
            Darkness(p.Lon, p.Lat) > 0.52f, lights, ShowCities);
        stage.Call("inspect", "city", id, density, PoliticalInk(owner), damage > 0, p.Terrain.ToString(), p.Coastal);
    }

    private partial class PlacesLayer(MapView map) : Node2D
    {
        private object? _drawnFor;

        public override void _Process(double delta)
        {
            // redraw when the zoom or the data behind the places changes
            var key = (map.Zoom, GetCanvasTransform().Origin, map._snap.Urban, map.Contacts, map.ShowCities, map.ShowNight, map.Mode, map.ShowWarEffects);
            if (Equals(key, _drawnFor)) return;
            _drawnFor = key;
            QueueRedraw();
        }

        public override void _Draw()
        {
            float z = map.Zoom;
            if (z < map.DefFloat("client.unit_model_zoom") * 0.7f || map.Mode is not (MapMode.Political or MapMode.Terrain)) return;
            var view = (GetCanvasTransform().AffineInverse() * GetViewportRect()).Grow(60 / z);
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
                            DrawSetTransform(point,0,Vector2.One/z);
                            District(i,population/min,u.IndustrialKm2[i]/u.FootprintKm2[i],light,damage);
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
            if (z < map.DefFloat("client.unit_model_zoom") * 1.15f) return;
            foreach (var n in map._snap.Nations)
            {
                if (n.Capital <= 0 || map.OwnerOf(n.Capital) != n.Id) continue;
                var c = map.ProvinceCentre(n.Capital) + new Vector2(26, -2) / z;
                if (!map.InWorldView(view,c)) continue;
                DrawSetTransform(c, 0, Vector2.One / z * 1.25f);
                Landmark(map.StyleOf(n.Capital), map.ShowNight);
            }
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        /// <summary>Piers reaching out to sea (along +x) with a crane and two docked hulls.</summary>
        // Small illustrative clusters. Province urban footprint and industrial share
        // are local. National factories and unplaced projects never produce markers.
        private void District(int seed,double scale,double industry,float light,float damage)
        {
            int count=scale>=12?9:scale>=4?6:scale>=1?4:2;
            var roof=new Color("b4b8b2").Darkened(damage*0.63f);
            var shade=new Color("263242c7");
            var windows=new Color("ffda8b",Mathf.Clamp(light*1.4f,0,1));
            for(int i=0;i<count;i++)
            {
                int hash=(seed*113+i*47)%31;
                float x=-9-(i%3)*5+(hash%4), y=-6+i/3*4;
                float height=(3+hash%5+(count>5?hash%9:0))*(1-0.65f*damage);
                bool works=i==0 && industry>0.15;
                float width=works?8:4;
                if(works)height=4;
                DrawLine(new(x,y),new(x+height*0.6f,y+height*0.37f),new Color("11162862"),width);
                DrawRect(new Rect2(x,y-height,width,height),shade);
                DrawRect(new Rect2(x,y-height,width*0.57f,height),roof.Darkened(0.32f));
                DrawRect(new Rect2(x,y-height,width,1.7f),roof);
                if(works)DrawRect(new Rect2(x+2,y-9,1.5f,6),new Color("975845"));
                if(light>0.02f)
                    for(float dy=3;dy<height;dy+=3) DrawRect(new Rect2(x+1,y-dy,2,1),windows);
            }
        }

        private void Port(int seed)
        {
            var quay = new Color("8c8f91");
            DrawRect(new Rect2(-3, -9, 5, 18), quay);
            for (int i = -1; i <= 1; i++) DrawRect(new Rect2(1, i * 6 - 1, 13, 2.4f), quay);
            DrawRect(new Rect2(4, -5.5f, 9, 2.6f), new Color("4f5a63"));
            if (seed % 2 == 0) DrawRect(new Rect2(3, 3.4f, 7, 2.4f), new Color("6f5a4a"));
            // crane: mast and jib
            DrawLine(new(-1, -9), new(-1, -16), new Color("d9a640"), 1.4f);
            DrawLine(new(-1, -16), new(9, -14), new Color("d9a640"), 1.2f);
            DrawLine(new(7, -14.3f), new(7, -9), new Color(0.2f, 0.2f, 0.2f, 0.8f), 0.5f);
        }

        /// <summary>A runway with a centre line, threshold bars and a small taxiway.</summary>
        private void Runway()
        {
            DrawRect(new Rect2(-30, -4, 60, 8), new Color(0.22f, 0.23f, 0.24f, 0.9f));
            for (float x = -22; x < 22; x += 6) DrawLine(new(x, 0), new(x + 3, 0), new Color(1, 1, 1, 0.75f), 0.8f);
            foreach (float x in new[] { -28f, 26f })
                for (int i = -1; i <= 1; i++) DrawLine(new(x, i * 2f), new(x + 2, i * 2f), new Color(1, 1, 1, 0.7f), 0.8f);
            DrawLine(new(10, 4), new(14, 11), new Color(0.22f, 0.23f, 0.24f, 0.9f), 3f);
        }

        /// <summary>A capital's landmark standing on y = 0, about 24 px tall; windows glow at night.</summary>
        private void Landmark(LandmarkStyle style, bool night)
        {
            var stone = new Color("e4dccb");
            var shade = new Color("b9ae98");
            var roof = new Color("6f8a8f");
            var glow = night ? new Color(1f, 0.8f, 0.45f) : new Color("5a5f66");
            DrawColoredPolygon(new Vector2[] { new(-12, 1), new(12, 1), new(10, 3), new(-10, 3) }, new Color(0, 0, 0, 0.25f));
            switch (style)
            {
                case LandmarkStyle.Spire: // a long gothic hall with a clock tower
                    DrawRect(new Rect2(-11, -8, 16, 8), shade);
                    for (int i = 0; i < 5; i++) DrawRect(new Rect2(-10 + i * 3, -6, 1.2f, 3), glow);
                    DrawRect(new Rect2(5, -18, 5, 18), stone);
                    DrawCircle(new(7.5f, -14), 1.5f, new Color("f3efe2"));
                    DrawColoredPolygon(new Vector2[] { new(4.5f, -18), new(10.5f, -18), new(7.5f, -26) }, roof);
                    break;
                case LandmarkStyle.Columns: // a portico with columns under a dome
                    DrawRect(new Rect2(-11, -2, 22, 2), shade);
                    for (int i = 0; i < 6; i++) DrawRect(new Rect2(-10 + i * 4, -11, 1.6f, 9), stone);
                    DrawColoredPolygon(new Vector2[] { new(-12, -11), new(12, -11), new(0, -15) }, shade);
                    DrawRect(new Rect2(-4, -18, 8, 4), stone);
                    DrawArc(new(0, -18), 4.5f, Mathf.Pi, Mathf.Tau, 10, roof, 3f);
                    break;
                case LandmarkStyle.Minarets: // a great dome between two slim minarets
                    DrawRect(new Rect2(-8, -8, 16, 8), stone);
                    DrawCircle(new(0, -9), 6.5f, new Color("4f8f9a"));
                    DrawRect(new Rect2(-8, -9, 16, 2), stone);
                    DrawLine(new(0, -15.5f), new(0, -18), new Color("d9b45a"), 0.8f);
                    foreach (float x in new[] { -11f, 11f })
                    {
                        DrawRect(new Rect2(x - 1, -21, 2, 21), stone);
                        DrawColoredPolygon(new Vector2[] { new(x - 1.4f, -21), new(x + 1.4f, -21), new(x, -25) }, new Color("4f8f9a"));
                    }
                    DrawRect(new Rect2(-1.5f, -5, 3, 5), glow);
                    break;
                case LandmarkStyle.Pagoda: // tiers with upturned eaves
                    for (int i = 0; i < 4; i++)
                    {
                        float w = 10 - i * 2, y = -i * 6;
                        DrawRect(new Rect2(-w * 0.6f, y - 5, w * 1.2f, 5), new Color("b4553f"));
                        DrawColoredPolygon(new Vector2[] { new(-w - 1, y - 4), new(w + 1, y - 4), new(w - 2, y - 6.5f), new(-w + 2, y - 6.5f) }, new Color("3d4a44"));
                        DrawRect(new Rect2(-1, y - 3.5f, 2, 2), glow);
                    }
                    DrawLine(new(0, -24), new(0, -28), new Color("d9b45a"), 0.9f);
                    break;
                case LandmarkStyle.Capitol: // white wings and a tall dome
                    DrawRect(new Rect2(-13, -6, 26, 6), new Color("f1efe8"));
                    for (int i = 0; i < 8; i++) DrawRect(new Rect2(-12 + i * 3.2f, -4.5f, 1.2f, 3), glow);
                    DrawRect(new Rect2(-4, -12, 8, 6), new Color("f1efe8"));
                    DrawCircle(new(0, -13), 4.5f, new Color("f7f5ef"));
                    DrawRect(new Rect2(-4.5f, -13, 9, 1.5f), new Color("f1efe8"));
                    DrawLine(new(0, -17.5f), new(0, -21), new Color("f1efe8"), 1f);
                    break;
                default: // a modern broadcast tower beside a glass block
                    DrawRect(new Rect2(-11, -12, 9, 12), new Color("6d8796"));
                    for (int i = 0; i < 4; i++) DrawLine(new(-11, -10 + i * 3), new(-2, -10 + i * 3), glow, 0.6f);
                    DrawColoredPolygon(new Vector2[] { new(2, 0), new(8, 0), new(5.5f, -20), new(4.5f, -20) }, stone);
                    DrawCircle(new(5, -16), 2.6f, shade);
                    DrawLine(new(5, -20), new(5, -27), new Color("d6d1c4"), 0.8f);
                    DrawCircle(new(5, -27), 0.8f, night ? new Color(1, 0.2f, 0.2f) : new Color("d6d1c4"));
                    break;
            }
        }
    }
}
