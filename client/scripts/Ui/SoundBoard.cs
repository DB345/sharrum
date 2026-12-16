using System;
using System.Collections.Generic;
using Godot;

namespace Meridian.Client.Ui;

/// <summary>What the map or UI asks to hear.</summary>
public enum Sfx { Click, Alert, Battle, Strike, Nuclear, Intel, Convoy }

/// <summary>
/// Music and sound effects, all synthesised in code at start-up (no audio files): two ambient music loops (a calm major pad for
/// peace and a darker minor one with a slow drum for war) crossfaded by mood, and short effects for clicks, alerts, battles,
/// missile strikes, nuclear tests and intelligence operations. Volumes are 0..1 and persist in the preferences.
/// </summary>
public partial class SoundBoard : Node
{
    private const int Rate = 22050;
    private AudioStreamPlayer _peace = null!, _war = null!;
    private readonly List<AudioStreamPlayer> _pool = new();
    private readonly Dictionary<Sfx, AudioStreamWav> _fx = new();
    private readonly Dictionary<Sfx, ulong> _last = new();
    private float _music = 0.6f, _effects = 0.8f, _warMix;
    private bool _atWar;

    public override void _Ready()
    {
        var rng = new Random(1999);
        _peace = Loop();
        _war = Loop();
        // the music loops take a moment to synthesise: build them off the main thread and start them when ready
        System.Threading.Tasks.Task.Run(() =>
        {
            var r = new Random(2026);
            var calm = Pad(new[] { new[] { 48, 55, 64, 71 }, new[] { 45, 52, 60, 67 }, new[] { 41, 48, 57, 64 }, new[] { 43, 50, 59, 62 } }, 8, false, r);
            var dark = Pad(new[] { new[] { 45, 52, 57, 60 }, new[] { 41, 48, 53, 57 }, new[] { 43, 50, 55, 58 }, new[] { 40, 47, 52, 55 } }, 8, true, r);
            Callable.From(() => { if (IsInstanceValid(this)) { Start(_peace, calm); Start(_war, dark); Apply(); } }).CallDeferred();
        });
        _fx[Sfx.Click] = Wav(Click());
        _fx[Sfx.Alert] = Wav(Chime());
        _fx[Sfx.Battle] = Wav(Artillery(rng));
        _fx[Sfx.Strike] = Wav(Boom(1.6f, 0.7f, rng));
        _fx[Sfx.Nuclear] = Wav(Boom(6f, 1f, rng));
        _fx[Sfx.Intel] = Wav(Radio(rng));
        _fx[Sfx.Convoy] = Wav(Click());
        for (int i = 0; i < 6; i++)
        {
            var p = new AudioStreamPlayer();
            AddChild(p);
            _pool.Add(p);
        }
        Apply();
    }

    public void SetVolumes(float music, float effects)
    {
        _music = Mathf.Clamp(music, 0, 1);
        _effects = Mathf.Clamp(effects, 0, 1);
        Apply();
    }

    /// <summary>War music fades in while the player is at war.</summary>
    public void SetMood(bool atWar) => _atWar = atWar;

    public void Play(Sfx kind)
    {
        if (_effects <= 0 || !_fx.TryGetValue(kind, out var wav)) return;
        // the same effect at most every 120 ms (a raid does not machine-gun the speakers)
        ulong now = Time.GetTicksMsec();
        if (_last.TryGetValue(kind, out ulong t) && now - t < (kind == Sfx.Click ? 40ul : 120ul)) return;
        _last[kind] = now;
        foreach (var p in _pool)
        {
            if (p.Playing) continue;
            p.Stream = wav;
            p.VolumeDb = Linear(_effects * (kind == Sfx.Click ? 0.35f : kind == Sfx.Nuclear ? 1f : 0.7f));
            p.PitchScale = kind is Sfx.Battle or Sfx.Strike ? 0.9f + (float)(now % 20) / 100f : 1f;
            p.Play();
            return;
        }
    }

    public override void _Process(double delta)
    {
        float target = _atWar ? 1 : 0;
        float step = (float)delta / 6f; // six-second crossfade
        float before = _warMix;
        _warMix = Mathf.MoveToward(_warMix, target, step);
        if (_warMix != before) Apply();
    }

    private void Apply()
    {
        if (_peace is null) return;
        _peace.VolumeDb = Linear(_music * 0.55f * (1 - _warMix));
        _war.VolumeDb = Linear(_music * 0.55f * _warMix);
        if (_peace.Stream is null) return;
        _peace.StreamPaused = _music <= 0;
        _war.StreamPaused = _music <= 0;
    }

    private static float Linear(float v) => v <= 0.0001f ? -80 : Mathf.LinearToDb(v);

    private AudioStreamPlayer Loop()
    {
        var p = new AudioStreamPlayer();
        AddChild(p);
        return p;
    }

    private static void Start(AudioStreamPlayer p, float[] samples)
    {
        var w = Wav(samples);
        w.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        w.LoopBegin = 0;
        w.LoopEnd = samples.Length;
        p.Stream = w;
        p.Play();
    }

    private static AudioStreamWav Wav(float[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short v = (short)Math.Clamp(samples[i] * 32767f, -32767f, 32767f);
            bytes[2 * i] = (byte)(v & 0xff);
            bytes[2 * i + 1] = (byte)((v >> 8) & 0xff);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = false, Data = bytes };
    }

    private static float Freq(int midi) => 440f * Mathf.Pow(2, (midi - 69) / 12f);

    /// <summary>
    /// An ambient pad: each chord held for <paramref name="seconds"/>, voices slightly detuned and slowly swelling, crossfading into
    /// the next so the loop is seamless. Dark adds a low drone and a soft drum on every second beat.
    /// </summary>
    private static float[] Pad(int[][] chords, float seconds, bool dark, Random rng)
    {
        int per = (int)(seconds * Rate), n = per * chords.Length;
        var o = new float[n];
        for (int c = 0; c < chords.Length; c++)
        {
            int start = c * per;
            int len = per * 2; // overlaps the next chord (wrapping) for a smooth crossfade
            foreach (int note in chords[c])
                for (int d = -1; d <= 1; d += 2)
                {
                    float f = Freq(note) * (1 + d * 0.0025f);
                    float phase = (float)rng.NextDouble() * Mathf.Tau;
                    for (int i = 0; i < len; i++)
                    {
                        float env = Mathf.Sin(Mathf.Pi * i / len); // swells in and out across two chord lengths
                        float t = i / (float)Rate;
                        float s = Mathf.Sin(Mathf.Tau * f * t + phase) + 0.25f * Mathf.Sin(Mathf.Tau * 2 * f * t + phase) * (dark ? 0.5f : 1f);
                        o[(start + i) % n] += s * env * env * 0.035f;
                    }
                }
            if (dark)
            {
                float root = Freq(chords[c][0] - 12);
                for (int i = 0; i < per; i++) o[start + i] += Mathf.Sin(Mathf.Tau * root * i / Rate) * 0.06f;
                // slow drum: a low thump every 1.6 s
                for (int beat = 0; beat < (int)(seconds / 1.6f); beat++)
                {
                    int at = start + (int)(beat * 1.6f * Rate);
                    for (int i = 0; i < Rate / 3 && at + i < n; i++)
                    {
                        float t = i / (float)Rate;
                        o[at + i] += Mathf.Sin(Mathf.Tau * (60 - 30 * t) * t) * Mathf.Exp(-t * 12) * 0.28f;
                    }
                }
            }
        }
        // gentle low-pass for warmth
        float y = 0;
        for (int i = 0; i < n; i++) { y += 0.18f * (o[i] - y); o[i] = y; }
        return o;
    }

    private static float[] Click()
    {
        var o = new float[Rate / 40];
        for (int i = 0; i < o.Length; i++)
        {
            float t = i / (float)Rate;
            o[i] = Mathf.Sin(Mathf.Tau * 1400 * t) * Mathf.Exp(-t * 260) * 0.5f;
        }
        return o;
    }

    private static float[] Chime()
    {
        var o = new float[Rate];
        foreach (var (f, at) in new[] { (880f, 0f), (1320f, 0.12f) })
            for (int i = (int)(at * Rate); i < o.Length; i++)
            {
                float t = i / (float)Rate - at;
                o[i] += (Mathf.Sin(Mathf.Tau * f * t) + 0.3f * Mathf.Sin(Mathf.Tau * 2.01f * f * t)) * Mathf.Exp(-t * 6) * 0.22f;
            }
        return o;
    }

    /// <summary>Filtered noise with a falling thump: a blast. Size stretches the rumble.</summary>
    private static float[] Boom(float seconds, float size, Random rng)
    {
        var o = new float[(int)(seconds * Rate)];
        float y = 0, y2 = 0;
        for (int i = 0; i < o.Length; i++)
        {
            float t = i / (float)Rate;
            float noise = (float)(rng.NextDouble() * 2 - 1);
            float decay = Mathf.Exp(-t * 3.2f / size);
            y += (0.05f / size) * (noise - y);
            y2 += 0.08f * (y - y2);
            float thump = Mathf.Sin(Mathf.Tau * (55 - 35 * Mathf.Min(1, t)) * t) * Mathf.Exp(-t * 5 / size);
            o[i] = (y2 * 9f * decay + thump * 0.8f) * 0.6f * (t < 0.01f ? t / 0.01f : 1);
        }
        return o;
    }

    /// <summary>Distant artillery: four muffled thumps.</summary>
    private static float[] Artillery(Random rng)
    {
        var o = new float[(int)(2.2f * Rate)];
        for (int k = 0; k < 4; k++)
        {
            var b = Boom(0.7f, 0.35f, rng);
            int at = (int)((k * 0.45f + rng.NextDouble() * 0.15f) * Rate);
            for (int i = 0; i < b.Length && at + i < o.Length; i++) o[at + i] += b[i] * 0.6f;
        }
        return o;
    }

    /// <summary>A short radio burst: static and two beeps.</summary>
    private static float[] Radio(Random rng)
    {
        var o = new float[(int)(0.5f * Rate)];
        for (int i = 0; i < o.Length; i++)
        {
            float t = i / (float)Rate;
            float stat = (float)(rng.NextDouble() * 2 - 1) * 0.06f * Mathf.Exp(-t * 4);
            bool beep = t > 0.08f && t < 0.16f || t > 0.24f && t < 0.32f;
            o[i] = stat + (beep ? Mathf.Sin(Mathf.Tau * 1800 * t) * 0.2f : 0);
        }
        return o;
    }
}
