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

/// <summary>Stripes over occupied provinces.</summary>
public partial class MapView
{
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
}
