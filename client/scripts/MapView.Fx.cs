using System.Collections.Generic;
using Godot;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

/// <summary>
/// One-off war explosions, detected by comparing snapshots (client only, no sim state):
/// a nuclear test at a remote site when a nation climbs a deterrence tier, and a missile strike on a province whose bomb
/// damage rises. Effects are drawn at a fixed on-screen size so they read at any zoom, and fade after a few seconds.
/// </summary>
public partial class MapView
{
    private FxLayer _fx = null!;
    private Dictionary<int, int> _tiers = new();
    private Dictionary<int, double> _bombSeen = new();
    private bool _fxPrimed;

    /// <summary>Test hook (--nuke-test PROVINCE / --strike PROVINCE): plays an effect over and over.</summary>
    public void PlayEffect(bool nuclear, int province) => _fx.Add(nuclear, ProvinceCentre(province), loop: true);

    private readonly HashSet<int> _battlesSeen = new();

    private void BuildFx()
    {
        _fx = new FxLayer(this);
        AddChild(_fx);
    }

    private void DetectFx()
    {
        var tiers = new Dictionary<int, int>();
        if (_snap.Strategic is { } st)
            foreach (var r in st.Rows)
                tiers[r.Nation] = System.Enum.TryParse<Meridian.Sim.Deterrence.Tier>(r.Tier, out var t) ? (int)t : 0;
        var bombs = new Dictionary<int, double>();
        if (_snap.MilitaryWorld is { Bombed.IsDefault: false } mw)
            foreach (var b in mw.Bombed) bombs[b.Province] = b.Damage;
        // the first snapshot only primes the comparison: nothing explodes on load
        if (_fxPrimed && ShowWarEffects)
        {
            foreach (var (nation, tier) in tiers)
                if (tier > _tiers.GetValueOrDefault(nation, tier) && TestSite(nation) is int site and > 0 && InSight(site))
                { _fx.Add(true, ProvinceCentre(site)); Hear(Ui.Sfx.Nuclear); }
            foreach (var (prov, dmg) in bombs)
                if (InSight(prov) && dmg > _bombSeen.GetValueOrDefault(prov) + 1e-6) { _fx.Add(false, ProvinceCentre(prov)); Hear(Ui.Sfx.Strike); }
            // a new battle for one of our armies
            if (Contacts is { Battles.IsDefault: false } mw2)
                foreach (var b in mw2.Battles)
                    if (!_battlesSeen.Contains(b.Province) && (b.Attacker == _snap.PlayerNation || b.Defender == _snap.PlayerNation)) { Hear(Ui.Sfx.Battle); break; }
        }
        _battlesSeen.Clear();
        if (Contacts is { Battles.IsDefault: false } mw3) foreach (var b in mw3.Battles) _battlesSeen.Add(b.Province);
        _fxPrimed = true;
        _tiers = tiers;
        _bombSeen = bombs;
    }

    /// <summary>A nation's test site: its owned province farthest from its capital (deterministic, usually remote).</summary>
    private int TestSite(int nation)
    {
        int capital = _snap.Nation(nation).Capital;
        if (capital <= 0) return 0;
        var c = ProvinceCentre(capital);
        int best = 0;
        float bestD = -1;
        for (int id = 1; id <= _snap.ProvinceOwner.Length; id++)
        {
            if (_snap.ProvinceOwner[id - 1] != nation) continue;
            float d = ProvinceCentre(id).DistanceSquaredTo(c);
            if (d > bestD) { bestD = d; best = id; }
        }
        return best;
    }

    private partial class FxLayer(MapView map) : Node2D
    {
        private readonly List<(bool Nuclear, Vector2 At, float Start, bool Loop)> _live = new();
        private static float Now => Time.GetTicksMsec() / 1000f;

        public void Add(bool nuclear, Vector2 at, bool loop = false)
        {
            if (_live.Count > 40) _live.RemoveAt(0); // a heavy raid never floods the screen
            // stagger strikes landing together so a raid reads as a salvo
            _live.Add((nuclear, at, Now + (nuclear ? 0 : _live.Count % 5 * 0.35f), loop));
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (_live.Count == 0) return;
            float now = Now;
            _live.RemoveAll(e => !e.Loop && now - e.Start > Length(e.Nuclear));
            QueueRedraw();
        }

        private static float Length(bool nuclear) => nuclear ? 9f : 3f;

        public override void _Draw()
        {
            float now = Now, z = map.Zoom;
            foreach (var (nuclear, at, start, loop) in _live)
            {
                float t = now - start;
                if (loop) t %= Length(nuclear) + 1;
                if (t < 0) continue;
                DrawSetTransform(at, 0, Vector2.One / z);
                if (nuclear) Mushroom(t);
                else Strike(t);
            }
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        /// <summary>Flash, fireball, shock ring, then a mushroom cloud that rises and drifts away (9 s).</summary>
        private void Mushroom(float t)
        {
            float fade = Mathf.Clamp(1 - (t - 6f) / 3f, 0, 1);
            if (t < 0.5f)
            {
                float f = t / 0.5f;
                DrawCircle(Vector2.Zero, 20 + f * 70, new Color(1, 1, 0.95f, 0.9f * (1 - f)));
            }
            // shock ring racing outward
            if (t < 2.5f)
            {
                float f = t / 2.5f;
                DrawArc(Vector2.Zero, 10 + f * 120, 0, Mathf.Tau, 48, new Color(1, 0.95f, 0.85f, 0.7f * (1 - f)), 3f * (1 - f) + 1);
            }
            float rise = Mathf.Min(t / 3f, 1);
            float h = 18 + rise * 62;
            var stemTop = new Vector2(0, -h);
            var dark = new Color(0.36f, 0.31f, 0.28f, 0.9f * fade);
            var mid = new Color(0.58f, 0.51f, 0.45f, 0.9f * fade);
            var lit = new Color(0.86f, 0.8f, 0.72f, 0.85f * fade);
            float heat = Mathf.Max(0, 1 - t / 3.5f);
            var hot = new Color(1f, 0.5f + 0.4f * heat, 0.15f, 0.95f * heat);
            // stem: a column of puffs narrowing upward, darker on the shadow side
            for (int i = 0; i < 9; i++)
            {
                float k = i / 8f;
                var p = new Vector2(Mathf.Sin(t * 1.5f + i) * 1.2f, -k * h);
                DrawCircle(p + new Vector2(1.5f, 0), 6.5f - k * 3, dark);
                DrawCircle(p - new Vector2(1.2f, 0.5f), 5f - k * 2.5f, mid);
            }
            // base surge: a low ring of dust spreading along the ground
            float surge = Mathf.Min(t / 4f, 1);
            for (int i = 0; i < 12; i++)
            {
                float a = i / 12f * Mathf.Tau;
                DrawCircle(new Vector2(Mathf.Cos(a) * (8 + surge * 34), Mathf.Sin(a) * (3 + surge * 10)), 5 + surge * 4, mid * new Color(1, 1, 1, 0.7f));
            }
            // cap: dark underside, billows, a sunlit top and the hot core showing through at first
            float cap = 14 + rise * 22;
            DrawCircle(stemTop + new Vector2(0, cap * 0.25f), cap * 0.8f, dark);
            for (int i = 0; i < 10; i++)
            {
                float a = i / 10f * Mathf.Tau + t * 0.4f;
                var p = stemTop + new Vector2(Mathf.Cos(a) * cap, Mathf.Sin(a) * cap * 0.42f);
                DrawCircle(p, cap * 0.45f, Mathf.Sin(a) > 0 ? dark : mid);
            }
            DrawCircle(stemTop - new Vector2(0, cap * 0.12f), cap * 0.72f, mid);
            DrawCircle(stemTop - new Vector2(cap * 0.2f, cap * 0.35f), cap * 0.42f, lit);
            DrawCircle(stemTop + new Vector2(0, cap * 0.1f), cap * 0.45f, hot);
            DrawCircle(new Vector2(0, -4), 12 * heat, hot);
        }

        /// <summary>A missile arcs in from off to one side, then a blast and a rising smoke puff (3 s).</summary>
        private void Strike(float t)
        {
            var from = new Vector2(-140, -110);
            if (t < 1.1f)
            {
                float f = t / 1.1f;
                Vector2 Arc(float x) => from.Lerp(Vector2.Zero, x) + new Vector2(0, -Mathf.Sin(x * Mathf.Pi) * 40);
                var head = Arc(f);
                for (int i = 1; i < 12; i++)
                {
                    float x = Mathf.Max(0, f - i * 0.03f);
                    DrawLine(Arc(x), Arc(Mathf.Max(0, x - 0.03f)), new Color(0.9f, 0.9f, 0.9f, 0.5f * (1 - i / 12f)), 2f);
                }
                DrawCircle(head, 2.2f, new Color(1, 0.8f, 0.4f));
                return;
            }
            float e = (t - 1.1f) / 1.9f;
            if (e < 0.25f)
            {
                float f = e / 0.25f;
                DrawCircle(Vector2.Zero, 6 + f * 18, new Color(1f, 0.6f, 0.2f, 0.85f * (1 - f)));
                DrawCircle(Vector2.Zero, 4 + f * 9, new Color(1f, 0.95f, 0.7f, 1 - f));
            }
            DrawCircle(new Vector2(e * 6, -e * 26), 6 + e * 10, new Color(0.25f, 0.23f, 0.22f, 0.6f * (1 - e)));
        }
    }
}
