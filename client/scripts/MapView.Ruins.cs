using System.Collections.Generic;
using Godot;
using Meridian.Sim.Military;

namespace Meridian.Client;

/// <summary>
/// War damage and refugees on the map, drawn when zoomed in with fires and smoke on.
/// Ruined provinces show broken blocks, more of them the worse the damage. Where the owner pays for reconstruction, a crane works
/// over scaffolding. Refugee flows are streams of small walking figures from the ruined province to their shelter: white at home,
/// amber across a border. Families going home walk back in green. Large camps get tents and a count.
/// Everything comes from the military snapshot's WarDamage, Rebuilding and Refugees.
/// </summary>
public partial class MapView
{
    private RuinsLayer _ruins = null!;

    private void BuildRuins()
    {
        _ruins = new RuinsLayer(this);
        AddChild(_ruins);
    }

    private partial class RuinsLayer(MapView map) : Node2D
    {
        // icon scale: drawn in screen pixels, a little larger than the places
        private const float K = 1.8f;
        public override void _Process(double delta)
        {
            if (Visible != map.ShowWarEffects) Visible = map.ShowWarEffects;
            if (Visible && map.Zoom >= 1.2f && map._snap.MilitaryWorld is { } mw && (mw.Refugees.Length > 0 || mw.Refused.Length > 0 || mw.Rebuilding.Contains(true))) QueueRedraw();
        }

        public override void _Draw()
        {
            if (map._snap.MilitaryWorld is not { } mw || mw.WarDamage.IsDefaultOrEmpty) return;
            float z = map.Zoom;
            if (z < 1.2f) return;
            float now = map.AnimateUnits ? Time.GetTicksMsec() / 1000f : 0;
            var view = (GetCanvasTransform().AffineInverse() * GetViewportRect()).Grow(80 / z);
            var font = ThemeDB.FallbackFont;
            for (int i = 0; i < mw.WarDamage.Length; i++)
            {
                float d = mw.WarDamage[i];
                if (d < 0.03f) continue;
                var c = map.ProvinceCentre(i + 1) + new Vector2(-24, 20) / z;
                if (!map.InWorldView(view,c)) continue;
                DrawSetTransform(c, 0, Vector2.One * K / z);
                Rubble(d, i + 1);
                if (i < mw.Rebuilding.Length && mw.Rebuilding[i]) Crane(now, i);
            }
            var camps = new Dictionary<int, double>();
            foreach (var f in mw.Refugees)
            {
                var a = map.ProvinceCentre(f.From);
                var b = map.ProvinceCentre(f.To);
                if (Mathf.Abs(a.X - b.X) > map._geo.Width / 2) continue;
                if (!map.InWorldView(view,a) && !map.InWorldView(view,b)) continue;
                if (f.Returning) (a, b) = (b, a);
                var col = f.Returning ? new Color("8fe09a") : f.Abroad ? new Color("f2b45a") : new Color("e8e4da");
                Stream(a, b, f.People, col, now, f.From * 7 + f.To, z);
                if (!f.Returning) camps[f.To] = camps.GetValueOrDefault(f.To) + f.People;
            }
            // turned back at a closed border: a barrier, with the crowd stopped before it
            foreach (var f in mw.Refused)
            {
                var b = map.ProvinceCentre(f.To);
                var a = map.ProvinceCentre(f.From);
                if (Mathf.Abs(a.X - b.X) > map._geo.Width / 2 || !map.InWorldView(view,b)) continue;
                var at = a.Lerp(b, 0.5f);
                Stream(a, at, f.People, new Color("f28a5a"), now, f.From * 3 + f.To, z);
                DrawSetTransform(at, (b - a).Angle() + Mathf.Pi / 2, Vector2.One * K / z);
                Barrier();
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
            foreach (var (prov, people) in camps)
            {
                if (people < 20000) continue;
                var c = map.ProvinceCentre(prov) + new Vector2(26, 24) / z;
                if (!map.InWorldView(view,c)) continue;
                DrawSetTransform(c, 0, Vector2.One * K / z);
                Camp(people, font);
            }
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        /// <summary>Broken blocks with jagged tops on scorched ground: one to five, by damage.</summary>
        private void Rubble(float damage, int seed)
        {
            int n = Mathf.Clamp(1 + (int)(damage * 8), 1, 5);
            DrawCircle(new Vector2(0, 1), 9 + n * 2, new Color(0.12f, 0.1f, 0.09f, 0.35f));
            for (int k = 0; k < n; k++)
            {
                uint h = (uint)(seed * 2654435761u + (uint)k * 40503u);
                float x = -8 + k * 5 + (h % 5) - 2, hgt = 6 + (h >> 4) % 7;
                var wall = new Color(0.45f, 0.43f, 0.41f).Darkened(((h >> 8) % 30) / 100f);
                var top = new[] { new Vector2(x, 0), new(x, -hgt), new(x + 1.5f, -hgt + 2.5f), new(x + 3, -hgt - 1), new(x + 4.5f, -hgt + 3), new(x + 4.5f, 0) };
                DrawColoredPolygon(top, wall);
                DrawPolyline(top, new Color(0.08f, 0.07f, 0.06f, 0.9f), 0.7f);
                DrawRect(new Rect2(x + 1, -hgt + 4, 1.2f, 1.2f), new Color(0.1f, 0.1f, 0.1f));
            }
            for (int k = 0; k < 4; k++) DrawCircle(new Vector2(-9 + k * 6, 1), 1.6f, new Color(0.5f, 0.47f, 0.43f));
        }

        /// <summary>A tower crane over scaffolding, its hook swinging.</summary>
        private void Crane(float now, int seed)
        {
            var yellow = new Color("e0b030");
            for (int k = 0; k < 3; k++) DrawLine(new Vector2(10, -k * 4), new Vector2(18, -k * 4), new Color(0.75f, 0.6f, 0.4f), 0.8f);
            DrawLine(new Vector2(10, 0), new Vector2(10, -10), new Color(0.75f, 0.6f, 0.4f), 0.8f);
            DrawLine(new Vector2(18, 0), new Vector2(18, -10), new Color(0.75f, 0.6f, 0.4f), 0.8f);
            DrawLine(new Vector2(22, 0), new Vector2(22, -26), yellow, 1.6f);
            float swing = Mathf.Sin(now * 0.8f + seed) * 0.25f;
            var jibEnd = new Vector2(22, -26) + new Vector2(-16, 0).Rotated(swing);
            DrawLine(new Vector2(22, -26), jibEnd, yellow, 1.3f);
            DrawLine(new Vector2(22, -26), new Vector2(27, -26), yellow, 1.3f);
            DrawRect(new Rect2(26, -27.5f, 3, 3), new Color(0.3f, 0.3f, 0.3f));
            float drop = 8 + 5 * Mathf.Sin(now * 1.3f + seed);
            DrawLine(jibEnd, jibEnd + new Vector2(0, drop), new Color(0.2f, 0.2f, 0.2f), 0.6f);
            DrawRect(new Rect2(jibEnd + new Vector2(-2, drop), new Vector2(4, 2.5f)), new Color(0.55f, 0.5f, 0.45f));
        }

        /// <summary>Walkers (one per ~25k people, up to 8) strung along a gentle arc from a to b, with a faint path.</summary>
        private void Stream(Vector2 a, Vector2 b, double people, Color col, float now, int seed, float z)
        {
            var mid = (a + b) / 2 + (b - a).Orthogonal() * 0.12f;
            Vector2 At(float t) => a.Lerp(mid, t).Lerp(mid.Lerp(b, t), t);
            for (int i = 0; i < 16; i += 2) DrawLine(At(i / 16f), At((i + 1) / 16f), new Color(col, 0.45f), 2f / z);
            int n = Mathf.Clamp((int)(people / 25000) + 1, 1, 8);
            float len = a.DistanceTo(b);
            float speed = len > 0 ? 10f / z / len : 0;
            for (int k = 0; k < n; k++)
            {
                float t = ((now * speed + k / (float)n + (seed % 13) / 13f) % 1f + 1f) % 1f;
                var p = At(t);
                float step = Mathf.Sin(now * 9 + k * 1.7f);
                DrawSetTransform(p, 0, Vector2.One * K / z);
                // a walker with a bundle: legs, body, head
                DrawLine(new Vector2(0, -3), new Vector2(-1.2f * step, 0), col.Darkened(0.4f), 0.9f);
                DrawLine(new Vector2(0, -3), new Vector2(1.2f * step, 0), col.Darkened(0.4f), 0.9f);
                DrawLine(new Vector2(0, -3), new Vector2(0, -6.5f), col, 1.6f);
                DrawCircle(new Vector2(0, -7.8f), 1.2f, col);
                DrawRect(new Rect2(-2.8f, -6.8f, 1.8f, 2.2f), new Color("8a6a3e"));
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
        }

        /// <summary>A closed border: a striped barrier across the path.</summary>
        private void Barrier()
        {
            DrawRect(new Rect2(-11, -2, 22, 4), new Color(0.95f, 0.95f, 0.95f));
            for (int k = 0; k < 4; k++) DrawRect(new Rect2(-11 + k * 6, -2, 3, 4), new Color("d23a2a"));
            DrawRect(new Rect2(-12, -2, 1.5f, 7), new Color(0.3f, 0.3f, 0.3f));
            DrawRect(new Rect2(10.5f, -2, 1.5f, 7), new Color(0.3f, 0.3f, 0.3f));
        }

        /// <summary>A refugee camp: rows of tents with the number sheltering.</summary>
        private void Camp(double people, Font font)
        {
            int tents = Mathf.Clamp((int)(people / 40000) + 1, 1, 6);
            for (int k = 0; k < tents; k++)
            {
                var o = new Vector2((k % 3) * 7, (k / 3) * 5);
                DrawColoredPolygon(new[] { o + new Vector2(-3, 0), o + new Vector2(0, -4.5f), o + new Vector2(3, 0) }, new Color("d8d2c0"));
                DrawLine(o + new Vector2(0, -4.5f), o, new Color(0.4f, 0.38f, 0.33f), 0.6f);
            }
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string text = people >= 1e6 ? (people / 1e6).ToString("0.0", inv) + "M" : (people / 1000).ToString("0", inv) + "k";
            DrawString(font, new Vector2(-1, 15), text, HorizontalAlignment.Left, -1, 10, new Color(0, 0, 0, 0.85f));
            DrawString(font, new Vector2(-2, 14), text, HorizontalAlignment.Left, -1, 10, new Color("fff2cf"));
        }
    }
}
