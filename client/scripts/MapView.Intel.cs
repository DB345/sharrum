using System.Collections.Generic;
using System.Linq;
using Godot;
using Meridian.Sim.Intelligence;

namespace Meridian.Client;

/// <summary>
/// The intelligence map mode (\): our networks abroad, the network we are building, claims, exposed operations, disrupted
/// nuclear command and every domestic movement. An overlay draws spy threads from our capital to each network (pulses run along
/// the one under construction), an eye over every finished network, a fist where a movement fights, and a flash at the target
/// of each new covert operation: green for success, red when exposed. Exposure against us flashes at our own capital.
/// Everything comes from <see cref="IntelMap"/> in the snapshot.
/// </summary>
public partial class MapView
{
    private IntelLayer _intel = null!;
    private IntelMap? _drawnIntel;

    private void BuildIntel()
    {
        _intel = new IntelLayer(this);
        AddChild(_intel);
    }

    /// <summary>Province colour in the intelligence map mode.</summary>
    private Color IntelColour(int provinceId)
    {
        int holder = OwnerOf(provinceId);
        var im = _snap.IntelMap;
        _drawnIntel = im;
        var dim = MapPalette.IntelBlue15;
        if (holder == 0) return Colors.Gray.Darkened(0.5f);
        var muted = PoliticalInk(holder).Lerp(dim, 0.8f);
        if (im is null || im.Nation == 0)
            return im is not null && im.Disrupted.Contains(holder) ? MapPalette.IntelViolet50 : muted;
        if (holder == im.Nation) return im.Defense ? MapPalette.IntelBlue39 : MapPalette.IntelBlue29;
        int months = holder < im.Network.Length ? im.Network[holder] : 0;
        Color c = muted;
        if (months > 0)
        {
            float k = Mathf.Clamp(months / (float)System.Math.Max(1, im.Required), 0, 1);
            c = muted.Lerp(k >= 1 ? MapPalette.IntelTeal43 : MapPalette.IntelIce36, 0.35f + 0.55f * k);
        }
        if (holder == im.Focus) c = c.Lerp(MapPalette.IntelIce58, 0.45f);
        if (im.Claims.Contains(holder)) c = c.Lerp(MapPalette.IntelOchre52, 0.45f);
        if (im.ClaimedBy.Contains(holder)) c = c.Lerp(MapPalette.IntelRed48, 0.55f);
        if (im.Disrupted.Contains(holder)) c = c.Lerp(MapPalette.IntelViolet50, 0.5f);
        return c;
    }

    private partial class IntelLayer(MapView map) : Node2D
    {
        private int _ops = -1, _claimedBy = -1;
        private readonly List<(Vector2 At, float Start, Color Col, string Text)> _flashes = new();

        public override void _Process(double delta)
        {
            var im = map._snap.IntelMap;
            if (im is not null && im.Nation > 0)
            {
                // a new covert operation: flash its target (only after the first snapshot primes the counters)
                if (_ops >= 0 && im.Operations > _ops && im.LastTarget > 0 && map._snap.Nation(im.LastTarget).Capital > 0)
                {
                    bool exposed = im.Report.Contains("exposed"), ok = im.Report.Contains("succeeded");
                    Flash(map.ProvinceCentre(map._snap.Nation(im.LastTarget).Capital), ok ? MapPalette.IntelTeal59 : MapPalette.IntelGold59,
                        (ok ? "success" : "failed") + (exposed ? ", exposed" : ""), exposed ? MapPalette.IntelRed61 : (Color?)null);
                }
                if (_claimedBy >= 0 && im.ClaimedBy.Length > _claimedBy && map._snap.Nation(im.Nation).Capital > 0)
                    Flash(map.ProvinceCentre(map._snap.Nation(im.Nation).Capital), MapPalette.IntelRed61, "foreign agents exposed", null);
                _ops = im.Operations;
                _claimedBy = im.ClaimedBy.Length;
            }
            float now = Time.GetTicksMsec() / 1000f;
            _flashes.RemoveAll(f => now - f.Start > 4f);
            if (map.Mode == MapMode.Intelligence || _flashes.Count > 0) QueueRedraw();
        }

        private void Flash(Vector2 at, Color col, string text, Color? ring)
        {
            map.Hear(Ui.Sfx.Intel);
            float now = Time.GetTicksMsec() / 1000f;
            _flashes.Add((at, now, col, text));
            if (ring is { } r) _flashes.Add((at, now + 0.25f, r, ""));
        }

        /// <summary>Preview (--intel-flash PROVINCE): an operation flash that repeats.</summary>
        public void Preview(int province)
        {
            Flash(map.ProvinceCentre(province), MapPalette.IntelTeal59, "success, exposed", MapPalette.IntelRed61);
            GetTree().CreateTimer(4.2).Timeout += () => Preview(province);
        }

        public override void _Draw()
        {
            float z = map.Zoom;
            float now = Time.GetTicksMsec() / 1000f;
            var font = ThemeDB.FallbackFont;
            var im = map._snap.IntelMap;
            if (map.Mode == MapMode.Intelligence && im is not null)
            {
                if (im.Nation > 0 && map._snap.Nation(im.Nation).Capital is int home and > 0)
                {
                    var from = map.ProvinceCentre(home);
                    for (int n = 1; n < im.Network.Length; n++)
                    {
                        int months = im.Network[n];
                        if (months <= 0 && n != im.Focus) continue;
                        int cap = map._snap.Nation(n).Capital;
                        if (cap <= 0) continue;
                        var to = map.ProvinceCentre(cap);
                        if (Mathf.Abs(from.X - to.X) > map._geo.Width / 2) continue;
                        bool done = months >= im.Required;
                        Thread(from, to, done, n == im.Focus, months / (float)System.Math.Max(1, im.Required), now, z);
                        if (done) Eye(to, z, now + n);
                    }
                    if (im.Defense) Shield(from, z);
                }
                foreach (var m in im.Movements) Fist(map.ProvinceCentre(m.Province), m, z, font);
                foreach (int n in im.Disrupted)
                    if (map._snap.Nation(n).Capital is int c and > 0) Broken(map.ProvinceCentre(c), z, now);
            }
            foreach (var f in _flashes)
            {
                float k = (now - f.Start) / 4f;
                if (k < 0) continue;
                DrawSetTransform(f.At, 0, Vector2.One / z);
                float r = 8 + 70 * Mathf.Sqrt(k);
                DrawArc(Vector2.Zero, r, 0, Mathf.Tau, 48, new Color(f.Col, 0.9f * (1 - k)), 2.5f);
                DrawArc(Vector2.Zero, r * 0.6f, 0, Mathf.Tau, 36, new Color(f.Col, 0.5f * (1 - k)), 1.5f);
                if (f.Text.Length > 0)
                {
                    var w = font.GetStringSize(f.Text, HorizontalAlignment.Left, -1, 13);
                    DrawString(font, new Vector2(-w.X / 2 + 1, -24 - 18 * k + 1), f.Text, HorizontalAlignment.Left, -1, 13, new Color(MapPalette.IntelBlack0, 0.8f * (1 - k)));
                    DrawString(font, new Vector2(-w.X / 2, -24 - 18 * k), f.Text, HorizontalAlignment.Left, -1, 13, new Color(f.Col, 1 - k));
                }
            }
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        /// <summary>A curved dashed thread; progress fills it from home; pulses run along the one being built.</summary>
        private void Thread(Vector2 a, Vector2 b, bool done, bool focus, float progress, float now, float z)
        {
            var mid = (a + b) / 2 + (b - a).Orthogonal() * 0.18f;
            Vector2 At(float t) => a.Lerp(mid, t).Lerp(mid.Lerp(b, t), t);
            var col = done ? MapPalette.IntelTeal59 : focus ? MapPalette.IntelIce58 : MapPalette.IntelIce55;
            const int N = 40;
            for (int i = 0; i < N; i += 2)
            {
                float t0 = i / (float)N, t1 = (i + 1) / (float)N;
                float alpha = t0 <= progress || done ? 0.85f : 0.25f;
                DrawLine(At(t0), At(t1), new Color(col, alpha), (focus ? 2.2f : 1.4f) / z);
            }
            if (focus && !done)
                for (int k = 0; k < 3; k++)
                {
                    float t = (now * 0.35f + k / 3f) % 1f;
                    DrawCircle(At(t), 3.2f / z, MapPalette.IntelCyan86);
                }
        }

        /// <summary>An eye: a finished network watching this capital.</summary>
        private void Eye(Vector2 at, float z, float now)
        {
            DrawSetTransform(at + new Vector2(0, -16) / z, 0, Vector2.One / z);
            float blink = Mathf.Sin(now * 1.3f) > 0.985f ? 0.15f : 1f;
            var lid = new List<Vector2>();
            for (int i = 0; i <= 16; i++) { float t = i / 16f * Mathf.Pi; lid.Add(new Vector2(-9 * Mathf.Cos(t), -5 * blink * Mathf.Sin(t))); }
            for (int i = 0; i <= 16; i++) { float t = i / 16f * Mathf.Pi; lid.Add(new Vector2(9 * Mathf.Cos(t), 5 * blink * Mathf.Sin(t))); }
            DrawColoredPolygon(lid.ToArray(), MapPalette.IntelIce6Alpha90);
            DrawPolyline(lid.Append(lid[0]).ToArray(), MapPalette.IntelTeal59, 1.4f);
            if (blink > 0.5f)
            {
                DrawCircle(Vector2.Zero, 3.4f, MapPalette.IntelTeal59);
                DrawCircle(Vector2.Zero, 1.5f, MapPalette.IntelCyan4);
            }
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        /// <summary>Counterintelligence: a shield over our capital.</summary>
        private void Shield(Vector2 at, float z)
        {
            DrawSetTransform(at + new Vector2(0, -18) / z, 0, Vector2.One / z);
            var s = new[] { new Vector2(-8, -9), new(8, -9), new(8, 0), new(0, 9), new(-8, 0) };
            DrawColoredPolygon(s, MapPalette.IntelBlue39);
            DrawPolyline(s.Append(s[0]).ToArray(), MapPalette.IntelBlue81, 1.5f);
            DrawLine(new(0, -6), new(0, 6), MapPalette.IntelBlue81, 1.2f);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        /// <summary>A domestic movement: a raised fist in a red disc with its unit count.</summary>
        private void Fist(Vector2 at, MovementMark m, float z, Font font)
        {
            DrawSetTransform(at, 0, Vector2.One / z);
            var red = m.Kind == "Separatists" ? MapPalette.IntelOchre52 : MapPalette.IntelRed48;
            DrawCircle(Vector2.Zero, 10, MapPalette.IntelGrey6Alpha85);
            DrawArc(Vector2.Zero, 10, 0, Mathf.Tau, 24, red, 1.6f);
            DrawRect(new Rect2(-4.5f, -4, 9, 6), red);
            for (int i = 0; i < 3; i++) DrawLine(new(-2.2f + i * 2.2f, -4), new(-2.2f + i * 2.2f, -1), MapPalette.IntelGrey6, 0.8f);
            DrawRect(new Rect2(-3, 2, 6, 5), red);
            string text = m.Units.ToString(System.Globalization.CultureInfo.InvariantCulture);
            DrawString(font, new Vector2(11, 5), text, HorizontalAlignment.Left, -1, 11, red);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        /// <summary>Disrupted nuclear command: a broken violet ring that flickers.</summary>
        private void Broken(Vector2 at, float z, float now)
        {
            DrawSetTransform(at, 0, Vector2.One / z);
            float a = 0.6f + 0.4f * Mathf.Sin(now * 9);
            var v = new Color(MapPalette.IntelViolet74, a);
            for (int i = 0; i < 4; i++) DrawArc(Vector2.Zero, 14, i * Mathf.Pi / 2 + 0.25f, i * Mathf.Pi / 2 + 1.25f, 8, v, 2f);
            DrawLine(new(-5, -5), new(5, 5), v, 1.6f);
            DrawLine(new(5, -5), new(-5, 5), v, 1.6f);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
    }

    /// <summary>Loops an operation flash over a province (developer preview).</summary>
    public void PreviewIntelFlash(int province) => _intel.Preview(province);
}
