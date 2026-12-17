using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Meridian.Sim.Map;

namespace Meridian.Client;

/// <summary>
/// Country names fitted to the country's shape. Each country's owned land (the part near its capital) is rasterised from the
/// province meshes into a small mask, and a distance transform finds its roomiest points. Around those points the layout search
/// tries a set of angles (straight preferred) and, for long names, a two-line wrap, and keeps the largest label whose box,
/// with a margin, stays inside the land. Wide countries get letter spacing. A name that cannot fit at a readable size waits
/// until the player zooms in instead of spilling over its neighbours. Layouts are cached until the country's provinces change.
/// </summary>
public partial class MapView
{
    private sealed record LabelFit(string[] Lines, Vector2 Pos, float Angle, float Size, float Track);

    private partial class LabelLayer(MapView map) : Node2D
    {
        private const float LineGap = 1.0f, CapHeight = 0.74f, Margin = 0.18f;
        private readonly List<Vector2> _capitals = new();
        private readonly List<(LabelFit Fit, bool Show)> _labels = new();
        private readonly List<(Ui.DeterrenceMark Mark, Vector2 Pos)> _marks = new();
        private readonly Dictionary<int, (long Key, LabelFit? Fit)> _cache = new();
        private readonly Dictionary<char, float> _advance = new();

        private Font Font => ThemeDB.FallbackFont;

        /// <summary>Width of a character at font size 1, without kerning: drawing goes letter by letter to allow spacing.</summary>
        private float Advance(char c)
        {
            if (!_advance.TryGetValue(c, out var a)) _advance[c] = a = Font.GetCharSize(c, 64).X / 64f;
            return a;
        }

        private readonly Dictionary<string, float> _unit = new();

        private float Width(string line, float size, float track)
        {
            if (!_unit.TryGetValue(line, out var u)) _unit[line] = u = line.Sum(Advance);
            return u * size + track * size * Math.Max(0, line.Length - 1);
        }

        public void Rebuild()
        {
            _labels.Clear();
            _capitals.Clear();
            _marks.Clear();
            QueueRedraw();
            if (map.Mode is not (MapMode.Political or MapMode.Deterrence)) return;
            var m = map._mapData;
            var groups = new Dictionary<int, List<ProvinceDef>>();
            foreach (var p in m.Provinces)
            {
                int o = map.OwnerOf(p.Id);
                if (o == 0) continue;
                if (!groups.TryGetValue(o, out var l)) groups[o] = l = new();
                l.Add(p);
            }
            int minProvinces = (int)map.DefFloat("client.map.label_min_provinces");
            bool deterrence = map.Mode == MapMode.Deterrence;
            foreach (var (owner, ps) in groups.OrderBy(g => g.Key))
            {
                int capital = map._snap.Nation(owner).Capital;
                if (capital > 0 && map.OwnerOf(capital) == owner)
                    _capitals.Add(map.ProvinceCentre(capital));
                var mark = Ui.DeterrenceIcons.Of(map._snap.Strategic?.Rows.FirstOrDefault(r => r.Nation == owner));
                bool marked = deterrence && mark != Ui.DeterrenceMark.None;
                if (ps.Count < minProvinces && !marked) continue;
                // Exclude distant overseas provinces: the name belongs on the home territory.
                var cap = capital > 0 ? m.Province(capital) : ps[0];
                var near = ps.Where(p => Mathf.Abs(p.Lon - cap.Lon) < 60 && Mathf.Abs(p.Lat - cap.Lat) < 24).ToList();
                if (near.Count == 0) near = ps;
                string name = map._snap.Nation(owner).Name.ToUpperInvariant();
                long key = name.GetHashCode();
                foreach (var p in near) key = key * 1_000_003 + p.Id;
                if (!_cache.TryGetValue(owner, out var c) || c.Key != key)
                    _cache[owner] = c = (key, Fit(name, near));
                if (c.Fit is not { } fit) continue;
                _labels.Add((fit, ps.Count >= minProvinces));
                if (marked) _marks.Add((mark, fit.Pos));
            }
            QueueRedraw();
        }

        // ------------------------------------------------------------------ layout

        private sealed class Mask
        {
            public Vector2 Origin;
            public float Cell;
            public int W, H;
            public bool[] In = Array.Empty<bool>();
            public float[] Dist = Array.Empty<float>();

            public bool Inside(Vector2 pt)
            {
                int x = (int)Mathf.Floor((pt.X - Origin.X) / Cell), y = (int)Mathf.Floor((pt.Y - Origin.Y) / Cell);
                return x >= 0 && y >= 0 && x < W && y < H && In[y * W + x];
            }

            public Vector2 Centre(int i) => Origin + new Vector2(i % W + 0.5f, i / W + 0.5f) * Cell;
        }

        private Mask? Rasterise(List<ProvinceDef> provinces)
        {
            var parts = provinces.Select(p => map._partById.GetValueOrDefault(p.Id))
                .Where(x => x is not null && x.Bounds.Size.X < map._geo.Width / 2).Select(x => x!).ToList();
            if (parts.Count == 0) return null;
            var box = parts[0].Bounds;
            foreach (var x in parts) box = box.Merge(x.Bounds);
            float cell = Mathf.Max(box.Size.X, box.Size.Y) / 72f;
            if (cell <= 0) return null;
            var k = new Mask { Origin = box.Position - Vector2.One * cell, Cell = cell };
            k.W = (int)Mathf.Ceil(box.Size.X / cell) + 2;
            k.H = (int)Mathf.Ceil(box.Size.Y / cell) + 2;
            k.In = new bool[k.W * k.H];
            foreach (var x in parts)
                for (int i = 0; i < x.Indices.Length; i += 3)
                {
                    Vector2 a = x.Vertices[x.Indices[i]], b = x.Vertices[x.Indices[i + 1]], c = x.Vertices[x.Indices[i + 2]];
                    int x0 = Math.Max(0, (int)((Mathf.Min(a.X, Mathf.Min(b.X, c.X)) - k.Origin.X) / cell));
                    int x1 = Math.Min(k.W - 1, (int)((Mathf.Max(a.X, Mathf.Max(b.X, c.X)) - k.Origin.X) / cell));
                    int y0 = Math.Max(0, (int)((Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y)) - k.Origin.Y) / cell));
                    int y1 = Math.Min(k.H - 1, (int)((Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y)) - k.Origin.Y) / cell));
                    for (int gy = y0; gy <= y1; gy++)
                        for (int gx = x0; gx <= x1; gx++)
                        {
                            int idx = gy * k.W + gx;
                            if (!k.In[idx] && Geometry2D.PointIsInsideTriangle(k.Centre(idx), a, b, c)) k.In[idx] = true;
                        }
                }
            // Chamfer distance to the nearest outside cell, in cells.
            k.Dist = new float[k.W * k.H];
            const float D = 1f, Diag = 1.414f;
            float At(int x, int y) => x < 0 || y < 0 || x >= k.W || y >= k.H ? 0 : k.Dist[y * k.W + x];
            for (int y = 0; y < k.H; y++)
                for (int x = 0; x < k.W; x++)
                {
                    int i = y * k.W + x;
                    k.Dist[i] = !k.In[i] ? 0 : Mathf.Min(Mathf.Min(At(x - 1, y) + D, At(x, y - 1) + D), Mathf.Min(At(x - 1, y - 1) + Diag, At(x + 1, y - 1) + Diag));
                }
            for (int y = k.H - 1; y >= 0; y--)
                for (int x = k.W - 1; x >= 0; x--)
                {
                    int i = y * k.W + x;
                    if (k.In[i])
                        k.Dist[i] = Mathf.Min(k.Dist[i], Mathf.Min(Mathf.Min(At(x + 1, y) + D, At(x, y + 1) + D), Mathf.Min(At(x + 1, y + 1) + Diag, At(x - 1, y + 1) + Diag)));
                }
            return k;
        }

        /// <summary>Does a label of this size, angle and spacing stay inside the land (allowing a sliver for jagged coasts)?</summary>
        private bool Fits(Mask k, Vector2 c, float angle, string[] lines, float size, float track)
        {
            float w = lines.Max(l => Width(l, size, track)) + 2 * Margin * size;
            float h = (CapHeight + LineGap * (lines.Length - 1)) * size + 2 * Margin * size;
            var u = Vector2.FromAngle(angle);
            var v = new Vector2(-u.Y, u.X);
            int nx = Math.Clamp((int)Mathf.Ceil(w / k.Cell) + 1, 3, 26), ny = Math.Clamp((int)Mathf.Ceil(h / k.Cell) + 1, 2, 7);
            int misses = 0, allowed = (nx * ny) / 30;
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    var p = c + u * ((i / (float)(nx - 1) - 0.5f) * w) + v * ((j / (float)(ny - 1) - 0.5f) * h);
                    if (!k.Inside(p) && ++misses > allowed) return false;
                }
            return true;
        }

        private LabelFit? Fit(string name, List<ProvinceDef> provinces)
        {
            if (Rasterise(provinces) is not { } k) return null;
            // Candidate centres: the roomiest cells, kept apart so they cover the country's different parts.
            var order = Enumerable.Range(0, k.Dist.Length).Where(i => k.In[i]).OrderByDescending(i => k.Dist[i]).ThenBy(i => i).ToList();
            if (order.Count == 0) return null;
            var centres = new List<int>();
            foreach (var i in order)
            {
                if (centres.Count >= 8) break;
                if (centres.Exists(c => (k.Centre(c) - k.Centre(i)).Length() < k.Cell * 3)) continue;
                centres.Add(i);
            }
            var layouts = new List<string[]> { new[] { name } };
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 1)
                layouts.Add(Enumerable.Range(1, words.Length - 1)
                    .Select(s => new[] { string.Join(' ', words.Take(s)), string.Join(' ', words.Skip(s)) })
                    .MinBy(ls => ls.Max(l => Width(l, 1, 0)))!);
            float maxAngle = Mathf.DegToRad(map.DefFloat("client.map.label_max_angle"));
            var angles = new List<float> { 0 };
            for (float a = Mathf.DegToRad(12.5f); a <= maxAngle + 1e-4f; a += Mathf.DegToRad(12.5f)) { angles.Add(a); angles.Add(-a); }
            float top = Mathf.Max(k.W, k.H) * k.Cell;
            float cap = map.DefFloat("client.map.label_max_size");
            (float Score, string[] Lines, Vector2 Pos, float Angle, float Size) best = (0, layouts[0], k.Centre(order[0]), 0, 0);
            foreach (var lines in layouts)
                foreach (var angle in angles)
                {
                    // Tilted and wrapped names read less easily: a tilt must win at least a quarter more size, so compact countries stay level.
                    float penalty = (angle == 0 ? 1f : 0.8f - 0.25f * Mathf.Pow(Mathf.Abs(angle) / Mathf.Max(maxAngle, 1e-3f), 2)) * (lines.Length > 1 ? 0.85f : 1f);
                    foreach (var ci in centres)
                    {
                        var c = k.Centre(ci);
                        // The box's height can't exceed the roomy disc around its centre (with a sliver of slack for coasts).
                        float room = 2.4f * k.Dist[ci] * k.Cell / (CapHeight + LineGap * (lines.Length - 1) + 2 * Margin);
                        float hi = Math.Min(Math.Min(top, cap), room), lo = 0;
                        if (Fits(k, c, angle, lines, hi, 0)) lo = hi;
                        else
                        {
                            if (hi * penalty <= best.Score) continue;
                            // Only a label larger than the best so far can win: if that size doesn't fit here, move on.
                            float need = best.Score / penalty;
                            if (need > 0)
                            {
                                if (!Fits(k, c, angle, lines, need * 1.001f, 0)) continue;
                                lo = need;
                            }
                            for (int it = 0; it < 7; it++)
                            {
                                float mid = (lo + hi) / 2;
                                if (Fits(k, c, angle, lines, mid, 0)) lo = mid; else hi = mid;
                            }
                        }
                        if (lo * penalty > best.Score) best = (lo * penalty, lines, c, angle, lo);
                    }
                }
            if (best.Size <= 0) return null;
            // Letter spacing: trade a little size for a name that spans the country, as on printed atlases.
            float size = best.Size, track = 0;
            foreach (var (t, shrink) in new[] { (0.32f, 0.92f), (0.2f, 0.95f), (0.1f, 1f) })
            {
                float s = best.Size >= cap ? cap : best.Size * shrink;
                if (Fits(k, best.Pos, best.Angle, best.Lines, s, t)) { size = s; track = t; break; }
            }
            return new LabelFit(best.Lines, best.Pos, best.Angle, size, track);
        }

        // ------------------------------------------------------------------ drawing

        public override void _Draw()
        {
            if (map.Mode is not (MapMode.Political or MapMode.Deterrence)) return;
            float z = map.Zoom;
            if (map.Mode == MapMode.Political && z >= 1.4f)
            {
                var ink = new Color("132232");
                if (z >= 2.4f)
                    foreach (var city in Cities)
                    {
                        var point = map._geo.Project(city.Lon, city.Lat);
                        if (_capitals.Exists(c => c.DistanceSquaredTo(point) * z * z < 100)) continue;
                        DrawCircle(point, 3.3f / z, ink);
                        DrawCircle(point, 2f / z, new Color("ffefd3"));
                    }
                foreach (var point in _capitals)
                {
                    DrawCircle(point, 5.5f / z, ink);
                    DrawCircle(point, 4.2f / z, new Color("ffd27a"));
                    DrawCircle(point, 2.5f / z, ink);
                }
            }
            var occupied = new List<Rect2>();
            float shift = 0;
            if (map.Mode == MapMode.Deterrence)
            {
                // Icons keep a fixed screen size and are never culled, so small armed states stay visible.
                foreach (var (mark, pos) in _marks)
                {
                    DrawSetTransform(pos, 0, Vector2.One / z);
                    Ui.DeterrenceIcons.Draw(this, Vector2.Zero, 9, mark);
                    occupied.Add(new Rect2(pos * z - new Vector2(11, 11), new Vector2(22, 22)));
                }
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                shift = 20;
            }
            if (z > map.DefFloat("client.map.label_max_zoom")) return;
            float minPx = map.DefFloat("client.map.label_min_px"), maxPx = map.DefFloat("client.map.label_max_px");
            var font = Font;
            var outline = new Color(0.05f, 0.07f, 0.1f, 0.5f);
            foreach (var (fit, show) in _labels.Where(l => l.Show).OrderByDescending(l => l.Fit.Size))
            {
                float fs = fit.Size * z;
                if (fs < minPx) continue; // waits for the player to zoom in rather than spilling over the border
                fs = Mathf.Min(fs, maxPx);
                int px = Mathf.RoundToInt(fs);
                var u = Vector2.FromAngle(fit.Angle);
                var v = new Vector2(-u.Y, u.X);
                float w = fit.Lines.Max(l => Width(l, fs, fit.Track)), h = (CapHeight + LineGap * (fit.Lines.Length - 1)) * fs;
                var centre = fit.Pos * z + new Vector2(0, shift);
                var corners = new[] { u * w / 2 + v * h / 2, u * w / 2 - v * h / 2, -u * w / 2 + v * h / 2, -u * w / 2 - v * h / 2 };
                var bounds = new Rect2(centre + corners[0], Vector2.Zero);
                foreach (var c in corners) bounds = bounds.Expand(centre + c);
                bounds = bounds.Grow(3);
                if (occupied.Exists(b => b.Intersects(bounds))) continue;
                occupied.Add(bounds);
                // Large names are lightly translucent so the land and borders read through them.
                var ink = new Color("fff5df", Mathf.Lerp(1f, 0.82f, Mathf.Clamp((fs - 18) / 20, 0, 1)));
                int ol = Mathf.Max(2, px / 7);
                DrawSetTransform(fit.Pos + new Vector2(0, shift / z), fit.Angle, Vector2.One / z);
                for (int pass = 0; pass < 2; pass++)
                    for (int li = 0; li < fit.Lines.Length; li++)
                    {
                        string line = fit.Lines[li];
                        float x = -Width(line, fs, fit.Track) / 2;
                        float y = (li - (fit.Lines.Length - 1) / 2f) * LineGap * fs + CapHeight * fs / 2;
                        foreach (char ch in line)
                        {
                            var at = new Vector2(x, y);
                            if (pass == 0) DrawStringOutline(font, at, ch.ToString(), HorizontalAlignment.Left, -1, px, ol, outline);
                            else DrawString(font, at, ch.ToString(), HorizontalAlignment.Left, -1, px, ink);
                            x += (Advance(ch) + fit.Track) * fs;
                        }
                    }
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
        }
    }
}
