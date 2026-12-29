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

/// <summary>National, regional and province borders.</summary>
public partial class MapView
{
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
            _province.SetShaderParameter("ink",Atlas ? MapPalette.BordersBlue15 : map.DefColor("client.map.province_border_color"));
            _province.SetShaderParameter("width_px",Atlas ? .8f : map.DefFloat("client.map.province_border_px"));
            _coast.SetShaderParameter("ink",Atlas ? MapPalette.BordersIce70 : map.DefColor("client.map.coast_color"));
            _coast.SetShaderParameter("rule",MapPalette.BordersGold83);
            _coast.SetShaderParameter("width_px",Atlas ? 3f : map.DefFloat("client.map.coast_px"));
            _coast.SetShaderParameter("core_px",Atlas ? 1.15f : 0f);
            _country.SetShaderParameter("ink",Atlas ? (political?MapPalette.BordersBlue8:MapPalette.BordersBlue9) : map.DefColor("client.map.country_border_color"));
            _country.SetShaderParameter("rule",(political?MapPalette.BordersGold92:MapPalette.BordersGold88));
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
}
