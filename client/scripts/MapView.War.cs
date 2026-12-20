using System.Collections.Generic;
using Godot;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

public partial class MapView
{
    private FrontLayer _front = null!;
    private object? _frontFor;

    private void BuildFront()
    {
        _front = new FrontLayer(this);
        AddChild(_front);
    }

    /// <summary>Rebuilds the front lines when control of provinces or the set of wars changes.</summary>
    private void UpdateFront()
    {
        var key = (_snap.MilitaryWorld, _snap.ProvinceController);
        if (Equals(_frontFor, key)) return;
        _frontFor = key;
        _front.Rebuild();
    }

    /// <summary>Who holds a province now: its controller under occupation, else its owner.</summary>
    private int HolderOf(int provinceId)
    {
        var control = _snap.ProvinceController;
        int c = control.IsDefault ? 0 : control[provinceId - 1];
        return c != 0 ? c : OwnerOf(provinceId);
    }

    /// <summary>
    /// Front lines: every border between provinces held by two nations at war (or in a border conflict) is drawn as a
    /// glowing red line with small teeth pointing from each side toward the enemy, in every map mode.
    /// </summary>
    private partial class FrontLayer(MapView map) : Node2D
    {
        private readonly List<(Vector2 A, Vector2 B, Vector2 Normal)> _segments = new();

        public void Rebuild()
        {
            _segments.Clear();
            if (map._snap.MilitaryWorld is not { } mw) { QueueRedraw(); return; }
            var hostile = new HashSet<(int, int)>();
            void Add(int a, int b) { hostile.Add((a, b)); hostile.Add((b, a)); }
            foreach (var w in mw.Wars)
                foreach (int a in w.Attackers)
                    foreach (int d in w.Defenders) Add(a, d);
            if (!mw.Conflicts.IsDefault)
                foreach (var c in mw.Conflicts) Add(c.A, c.B);
            if (hostile.Count == 0) { QueueRedraw(); return; }
            foreach (var b in map._geo.Borders)
            {
                if (b.A == 0 || b.B == 0) continue;
                int ha = map.HolderOf(b.A), hb = map.HolderOf(b.B);
                if (ha == hb || !hostile.Contains((ha, hb))) continue;
                var ca = map.ProvinceCentre(b.A);
                for (int i = 0; i + 1 < b.Points.Length; i++)
                {
                    var p = b.Points[i];
                    var q = b.Points[i + 1];
                    if (Mathf.Abs(p.X - q.X) > map._geo.Width / 2) continue; // antimeridian
                    var n = (q - p).Orthogonal().Normalized();
                    if (n.Dot(ca - p) < 0) n = -n; // normal points into province A
                    _segments.Add((p, q, n));
                }
            }
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_segments.Count == 0) return;
            float z = map.Zoom;
            var glow = new List<Vector2>(_segments.Count * 2);
            foreach (var s in _segments) { glow.Add(s.A); glow.Add(s.B); }
            var pts = glow.ToArray();
            DrawMultiline(pts, new Color(0.9f, 0.1f, 0.05f, 0.22f), 9f / z);
            DrawMultiline(pts, new Color(0.15f, 0.02f, 0.02f, 0.8f), 3.6f / z);
            DrawMultiline(pts, new Color(1f, 0.28f, 0.18f, 0.95f), 2f / z);
            if (z < 2.5f) return;
            // teeth: small triangles every few pixels on both sides, like a front on a staff map
            float step = 18f / z, size = 5f / z;
            var tooth = new Color(1f, 0.28f, 0.18f, 0.9f);
            // Already a triangle. Polygon triangulation loses the signed area of
            // a sub-map-unit tooth at large world coordinates and high zoom.
            var colors = new[] { tooth, tooth, tooth };
            var uv = new Vector2[3];
            var corners = new Vector2[3];
            float carry = 0;
            foreach (var (a, b, n) in _segments)
            {
                float len = a.DistanceTo(b);
                var d = (b - a) / Mathf.Max(len, 1e-6f);
                for (float s = carry; s < len; s += step)
                {
                    var m = a + d * s;
                    float side = ((int)(s / step) % 2 == 0) ? 1 : -1;
                    corners[0] = m - d * size * 0.7f;
                    corners[1] = m + d * size * 0.7f;
                    corners[2] = m + n * side * size;
                    DrawPrimitive(corners, colors, uv);
                }
                carry = Mathf.PosMod(carry - len, step);
            }
        }
    }
}
