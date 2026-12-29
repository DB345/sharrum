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
    private sealed record LabelFit(string[] Lines, Vector2 Pos, float Angle, float Bend, float Size, float Track);

    private partial class LabelLayer(MapView map) : Node2D
    {
        private const float LineGap = 1.0f, CapHeight = 0.74f, Margin = 0.29f, EndMargin = 0.53f;
        private readonly List<Vector2> _capitals = new();
        private readonly List<LabelFit> _labels = new();
        private readonly List<(Ui.DeterrenceMark Mark, Vector2 Pos)> _marks = new();
        private readonly Dictionary<int, (long Key, LabelFit? Fit)> _cache = new();
        private readonly Dictionary<char, float> _advance = new();

        private readonly Font _atlasFont = GD.Load<FontFile>("res://fonts/LiberationSerif-Regular.ttf") ?? ThemeDB.FallbackFont;
        private Font Font => _atlasFont;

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
                if (o == 0 || map.IsDrowned(p.Id)) continue;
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
                var near = Mainland(owner, ps);
                string name = map._snap.Nation(owner).Name.ToUpperInvariant();
                long key = name.GetHashCode();
                foreach (var p in near) key = key * 1_000_003 + p.Id;
                if (!_cache.TryGetValue(owner, out var c) || c.Key != key)
                    _cache[owner] = c = (key, Fit(name, near));
                if (c.Fit is not { } fit) continue;
                if (!marked && ps.Count >= minProvinces) _labels.Add(fit);
                if (marked) _marks.Add((mark, fit.Pos));
            }
            // Stable priority only needs to be established when territory changes.
            var sorted = _labels.OrderByDescending(l => l.Size).ToArray();
            _labels.Clear();
            _labels.AddRange(sorted);
            QueueRedraw();
        }

        // ------------------------------------------------------------------ layout

        /// <summary>
        /// The land a name belongs on: the largest block of owned provinces joined by land or a strait. Outlying islands and
        /// overseas territories would stretch the mask and squeeze the real country (Chile's Pacific islands, for one).
        /// </summary>
        private List<ProvinceDef> Mainland(int owner, List<ProvinceDef> ps)
        {
            var m = map._mapData;
            var seen = new HashSet<int>();
            List<ProvinceDef>? best = null;
            double bestArea = -1;
            foreach (var start in ps)
            {
                if (!seen.Add(start.Id)) continue;
                var block = new List<ProvinceDef>();
                var queue = new Queue<ProvinceDef>();
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    var p = queue.Dequeue();
                    block.Add(p);
                    foreach (var q in p.Neighbors.Concat(p.Straits))
                        if (map.OwnerOf(q) == owner && !map.IsDrowned(q) && seen.Add(q)) queue.Enqueue(m.Province(q));
                }
                double area = block.Sum(p => (double)p.AreaKm2);
                if (area > bestArea) { bestArea = area; best = block; }
            }
            return best ?? ps;
        }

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
            // Cell size from the land itself (about 2,000 cells of land), not its bounding box: one province can carry a far-off
            // island (Easter Island in Chile's Valparaíso) that would otherwise make the cells wider than the mainland.
            double land = 0;
            foreach (var x in parts)
                for (int i = 0; i < x.Indices.Length; i += 3)
                {
                    Vector2 a = x.Vertices[x.Indices[i]], b = x.Vertices[x.Indices[i + 1]], c = x.Vertices[x.Indices[i + 2]];
                    land += Mathf.Abs((b - a).Cross(c - a)) / 2;
                }
            float cell = Mathf.Max((float)Math.Sqrt(land / 2000), Mathf.Max(box.Size.X, box.Size.Y) / 320f);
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

        /// <summary>
        /// A point on a label's baseline curve: <paramref name="s"/> along the curve from its centre, <paramref name="n"/> across it
        /// (positive is down the letters). The curve is a circular arc through <paramref name="c"/> with direction u and curvature
        /// <paramref name="k"/>; zero curvature is a straight line.
        /// </summary>
        private static Vector2 Along(Vector2 c, Vector2 u, Vector2 v, float k, float s, float n)
        {
            float th = k * s;
            if (Mathf.Abs(th) < 1e-4f) return c + u * s + v * (n + k * s * s / 2);
            float sin = Mathf.Sin(th), cos = Mathf.Cos(th);
            return c + u * (sin / k) + v * ((1 - cos) / k) + (-u * sin + v * cos) * n;
        }

        private float BlockHeight(string[] lines, float size) => (CapHeight + LineGap * (lines.Length - 1)) * size;

        /// <summary>Does a label of this size, angle, bend and spacing stay inside the padded land mask?</summary>
        private bool Fits(Mask k, Vector2 c, float angle, float bend, string[] lines, float size, float track)
        {
            float text = lines.Max(l => Width(l, size, track));
            // More room at the ends than above and below, so neighbouring names don't run together.
            float w = text + 2 * EndMargin * size, h = BlockHeight(lines, size) + 2 * Margin * size;
            float curve = text > 0 ? bend / text : 0;
            var u = Vector2.FromAngle(angle);
            var v = new Vector2(-u.Y, u.X);
            int nx = Math.Clamp((int)Mathf.Ceil(w / k.Cell) + 1, 3, 30), ny = Math.Clamp((int)Mathf.Ceil(h / k.Cell) + 1, 2, 7);
            // Require the padded text block to stay on the same mainland.
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    float along = (i / (float)(nx - 1) - 0.5f) * w, across = (j / (float)(ny - 1) - 0.5f) * h;
                    if (!k.Inside(Along(c, u, v, curve, along, across))) return false;
                }
            return true;
        }

        private readonly record struct Candidate(float Score, string[] Lines, Vector2 Pos, float Angle, float Bend, float Size, float Dist);

        /// <summary>
        /// Readability cost of a layout: level text reads best; a tilt has to win about a sixth more size, and a vertical name
        /// almost half more, so only tall, thin countries read vertically; a bend has to win about a tenth; a wrap about a sixth.
        /// </summary>
        private static float Penalty(float angle, float bend, int lines) =>
            (angle == 0 ? 1f : 0.86f - 0.18f * Mathf.Pow(Mathf.Abs(angle) / (Mathf.Pi / 2), 2))
            * (bend == 0 ? 1f : 0.9f - 0.06f * Mathf.Abs(bend) / Mathf.DegToRad(60))
            * (lines > 1 ? 0.85f : 1f);

        /// <summary>The largest size at which this layout fits around this centre, or 0 if it can't beat <paramref name="floor"/>.</summary>
        private float Largest(Mask k, Vector2 c, float dist, float angle, float bend, string[] lines, float cap, float floor)
        {
            float penalty = Penalty(angle, bend, lines.Length);
            // The block's height can't exceed the roomy disc around its centre (with a sliver of slack for coasts).
            float room = 2.4f * dist * k.Cell / (CapHeight + LineGap * (lines.Length - 1) + 2 * Margin);
            float hi = Math.Min(Math.Min(Mathf.Max(k.W, k.H) * k.Cell, cap), room), lo = 0;
            if (hi * penalty <= floor) return 0;
            if (Fits(k, c, angle, bend, lines, hi, 0)) return hi;
            float need = floor / penalty;
            if (need > 0)
            {
                if (!Fits(k, c, angle, bend, lines, need * 1.001f, 0)) return 0;
                lo = need;
            }
            for (int it = 0; it < 7; it++)
            {
                float mid = (lo + hi) / 2;
                if (Fits(k, c, angle, bend, lines, mid, 0)) lo = mid; else hi = mid;
            }
            return lo;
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
                if (centres.Count >= 10) break;
                if (centres.Exists(c => (k.Centre(c) - k.Centre(i)).Length() < k.Cell * Mathf.Max(3, k.Dist[order[0]]))) continue;
                centres.Add(i);
            }
            var layouts = new List<string[]> { new[] { name } };
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 1)
                layouts.Add(Enumerable.Range(1, words.Length - 1)
                    .Select(s => new[] { string.Join(' ', words.Take(s)), string.Join(' ', words.Skip(s)) })
                    .MinBy(ls => ls.Max(l => Width(l, 1, 0)))!);
            // Reading angles from bottom-to-top (-90°) through level to a steep downhill slope: text never reads upside down.
            float maxAngle = Mathf.DegToRad(Mathf.Clamp(map.DefFloat("client.map.label_max_angle"), 0, 90));
            var angles = new List<float> { 0 };
            for (float a = Mathf.DegToRad(15); a <= maxAngle + 1e-4f; a += Mathf.DegToRad(15))
            {
                angles.Add(-a);
                if (a < Mathf.Pi / 2 - 1e-3f) angles.Add(a);
            }
            // The land's own main axis, from its second moments, read in the same half-turn.
            {
                double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0, cnt = 0;
                for (int i = 0; i < k.In.Length; i++)
                {
                    if (!k.In[i]) continue;
                    var q = k.Centre(i);
                    sx += q.X; sy += q.Y; sxx += q.X * q.X; syy += q.Y * q.Y; sxy += q.X * q.Y; cnt++;
                }
                double mx = sx / cnt, my = sy / cnt;
                float axis = 0.5f * Mathf.Atan2((float)(2 * (sxy / cnt - mx * my)), (float)(sxx / cnt - mx * mx - (syy / cnt - my * my)));
                if (axis >= Mathf.Pi / 2) axis -= Mathf.Pi;
                if (axis < -Mathf.Pi / 2) axis += Mathf.Pi;
                if (Mathf.Abs(axis) <= maxAngle && angles.TrueForAll(x => Mathf.Abs(x - axis) > Mathf.DegToRad(4))) angles.Add(axis);
            }
            // A mild pull toward the middle of the land, so names sit centred rather than wedged into a corner.
            var mid = Vector2.Zero;
            int land = 0;
            for (int i = 0; i < k.In.Length; i++) if (k.In[i]) { mid += k.Centre(i); land++; }
            mid /= land;
            float reach = Mathf.Sqrt(land) * k.Cell;
            float Central(Vector2 c) => 1 - 0.25f * Mathf.Min(1, (c - mid).Length() / reach);
            float cap = map.DefFloat("client.map.label_max_size");
            float maxBend = Mathf.DegToRad(map.DefFloat("client.map.label_max_bend"));
            // Straight layouts first: the best angle and wrap around each candidate centre. Then, from every centre, try finer
            // angles and bends, so a curved country (Vietnam, Norway) can find an arc through its middle.
            var seeds = new List<Candidate>();
            foreach (var ci in centres)
            {
                var c = k.Centre(ci);
                float central = Central(c);
                Candidate? here = null;
                foreach (var lines in layouts)
                    foreach (var angle in angles)
                    {
                        float size = Largest(k, c, k.Dist[ci], angle, 0, lines, cap, (here?.Score ?? 0) / central);
                        float score = size * Penalty(angle, 0, lines.Length) * central;
                        if (size > 0 && score > (here?.Score ?? 0)) here = new Candidate(score, lines, c, angle, 0, size, k.Dist[ci]);
                    }
                if (here is { } h) seeds.Add(h);
            }
            if (seeds.Count == 0) return null;
            var best = seeds.MaxBy(x => x.Score);
            float step = Mathf.DegToRad(7.5f);
            foreach (var seed in seeds.OrderByDescending(x => x.Score).ToList())
            {
                float central = Central(seed.Pos);
                foreach (var da in new[] { 0f, -step, step })
                {
                    float angle = seed.Angle + da;
                    if (angle < -Mathf.Pi / 2 - 1e-3f || angle > maxAngle + 1e-3f) continue;
                    foreach (var bend in new[] { 0f, -maxBend / 2, maxBend / 2, -maxBend, maxBend })
                    {
                        if (bend == 0 && da == 0) continue;
                        float size = Largest(k, seed.Pos, seed.Dist, angle, bend, seed.Lines, cap, best.Score / central);
                        float score = size * Penalty(angle, bend, seed.Lines.Length) * central;
                        if (score > best.Score) best = new Candidate(score, seed.Lines, seed.Pos, angle, bend, size, seed.Dist);
                    }
                }
            }
            // Letter spacing: trade a little size for a name that spans the country, as on printed atlases.
            float fitSize = best.Size, track = 0;
            foreach (var (t, shrink) in new[] { (0.32f, 0.92f), (0.2f, 0.95f), (0.1f, 1f) })
            {
                float s = best.Size >= cap ? cap : best.Size * shrink;
                if (Fits(k, best.Pos, best.Angle, best.Bend, best.Lines, s, t)) { fitSize = s; track = t; break; }
            }
            return new LabelFit(best.Lines, best.Pos, best.Angle, best.Bend, fitSize, track);
        }

        // ------------------------------------------------------------------ drawing

        private Rect2 _drawnView;
        public override void _Process(double delta)
        {
            if (map.Mode is not (MapMode.Political or MapMode.Deterrence)) return;
            if (!_drawnView.Encloses(GetCanvasTransform().AffineInverse() * GetViewportRect())) QueueRedraw();
        }

        public override void _Draw()
        {
            if (map.Mode is not (MapMode.Political or MapMode.Deterrence)) return;
            float z = map.Zoom;
            _drawnView = (GetCanvasTransform().AffineInverse() * GetViewportRect()).Grow(128f/z);
            var markers = _drawnView.Grow(12f/z);
            if (map.Mode == MapMode.Political && z >= 1.4f)
            {
                var ink = MapPalette.LabelsBlue14;
                if (z >= 2.4f)
                    foreach (var city in Cities)
                    {
                        var point = map._geo.Project(city.Lon, city.Lat);
                        if (!map.InWorldView(markers,point)) continue;
                        if (_capitals.Exists(c => c.DistanceSquaredTo(point) * z * z < 100)) continue;
                        DrawCircle(point, 3.3f / z, ink);
                        DrawCircle(point, 2f / z, MapPalette.LabelsGold91);
                    }
                foreach (var point in _capitals)
                {
                    if (!map.InWorldView(markers,point)) continue;
                    DrawCircle(point, 5.5f / z, ink);
                    DrawCircle(point, 4.2f / z, MapPalette.LabelsGold74);
                    DrawCircle(point, 2.5f / z, ink);
                }
            }
            var occupied = new List<(Rect2 Box, Vector2[] Shape)>();
            float period = map._geo.Width * z;
            if (map.Mode == MapMode.Deterrence)
            {
                // Icons keep a fixed screen size and are never culled, so small armed states stay visible.
                foreach (var (mark, pos) in _marks)
                {
                    DrawSetTransform(pos, 0, Vector2.One / z);
                    Ui.DeterrenceIcons.Draw(this, Vector2.Zero, 9, mark);
                    var box = new Rect2(pos * z - new Vector2(11, 11), new Vector2(22, 22));
                    occupied.Add((box, new[] { box.Position, box.Position + new Vector2(22, 0), box.End, box.Position + new Vector2(0, 22) }));
                }
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
            // Names fade out as the player zooms in to province level and are gone past label_max_zoom.
            float fadeFrom = map.DefFloat("client.map.label_fade_zoom"), fadeTo = map.DefFloat("client.map.label_max_zoom");
            if (map.Mode == MapMode.Political) (fadeFrom, fadeTo) = (3.6f, 5.1f);
            float fade = 1 - Mathf.Clamp((z - fadeFrom) / Mathf.Max(fadeTo - fadeFrom, 1e-3f), 0, 1);
            if (fade <= 0) return;
            float minPx = map.DefFloat("client.map.label_min_px"), maxPx = map.DefFloat("client.map.label_max_px");
            maxPx = Mathf.Min(maxPx, 30f);
            var font = Font;
            var outline = new Color(MapPalette.LabelsBlue8, 0.93f * fade);
            foreach (var fit in _labels)
            {
                float fs = fit.Size * z;
                if (fs < minPx) continue; // waits for the player to zoom in rather than spilling over the border
                fs = Mathf.Min(fs, maxPx);
                int px = Mathf.FloorToInt(fs);
                fs = px;
                var u = Vector2.FromAngle(fit.Angle);
                var v = new Vector2(-u.Y, u.X);
                float w = fit.Lines.Max(l => Width(l, fs, fit.Track)), h = BlockHeight(fit.Lines, fs);
                float curve = w > 0 ? fit.Bend / w : 0;
                var centre = fit.Pos * z;
                // The label's true outline (following its tilt and curve), so a slanted name doesn't claim a whole square.
                var shape = new Vector2[14];
                for (int i = 0; i <= 6; i++)
                {
                    float along = (i / 6f - 0.5f) * (w + 10);
                    shape[i] = centre + Along(Vector2.Zero, u, v, curve, along, -h / 2 - 3);
                    shape[13 - i] = centre + Along(Vector2.Zero, u, v, curve, along, h / 2 + 3);
                }
                var bounds = new Rect2(shape[0], Vector2.Zero);
                foreach (var q in shape) bounds = bounds.Expand(q);
                // Test the nearest wrapped copy at the date line. Only allocate a
                // translated outline for rectangles that actually overlap.
                bool blocked = false;
                foreach (var (box, polygon) in occupied)
                {
                    float dx = box.GetCenter().X - bounds.GetCenter().X;
                    float wrap = dx > period * .5f ? period : dx < -period * .5f ? -period : 0;
                    var offset = new Vector2(wrap, 0);
                    if (!box.Intersects(new Rect2(bounds.Position + offset, bounds.Size))) continue;
                    var candidate = wrap == 0 ? shape : shape.Select(p => p + offset).ToArray();
                    if (Geometry2D.IntersectPolygons(polygon, candidate).Count == 0) continue;
                    blocked = true;
                    break;
                }
                if (blocked) continue;
                occupied.Add((bounds, shape));
                // Keep collision priorities global so panning cannot change
                // which label wins. Only submit visible glyphs to Godot.
                var margin = (Mathf.Max(bounds.Size.X, bounds.Size.Y) * .5f + 8f) / z;
                if (!map.InWorldView(_drawnView.Grow(margin), bounds.GetCenter()/z)) continue;
                // Large names are lightly translucent so the land and borders read through them.
                var ink = new Color(MapPalette.Lettering, Mathf.Lerp(1f, 0.82f, Mathf.Clamp((fs - 18) / 20, 0, 1)) * fade);
                int ol = Mathf.Max(2, px / 9);
                var origin = fit.Pos;
                // Letter by letter along the curve: each sits on the arc, turned to its tangent.
                for (int pass = 0; pass < 2; pass++)
                    for (int li = 0; li < fit.Lines.Length; li++)
                    {
                        string line = fit.Lines[li];
                        float x = -Width(line, fs, fit.Track) / 2;
                        float n = (li - (fit.Lines.Length - 1) / 2f) * LineGap * fs;
                        foreach (char ch in line)
                        {
                            float adv = Advance(ch) * fs, mid = x + adv / 2;
                            var at = Along(Vector2.Zero, u, v, curve, mid, n);
                            DrawSetTransform(origin + at / z, fit.Angle + curve * mid, Vector2.One / z);
                            var glyph = new Vector2(-adv / 2, CapHeight * fs / 2);
                            if (pass == 0) DrawStringOutline(font, glyph, ch.ToString(), HorizontalAlignment.Left, -1, px, ol, outline);
                            else DrawString(font, glyph, ch.ToString(), HorizontalAlignment.Left, -1, px, ink);
                            x += adv + fit.Track * fs;
                        }
                    }
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
        }
    }
}
