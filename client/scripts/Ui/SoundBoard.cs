using System;
using System.Collections.Generic;
using Godot;

namespace Meridian.Client.Ui;

public enum Sfx { Click, Alert, Battle, Strike, Nuclear, Intel, Convoy, Province, Army, Join }

/// <summary>Crossfades the title, peace and conflict scores. Quiet tracks pause until needed again.</summary>
public partial class SoundBoard : Node
{
    private readonly AudioStreamPlayer[] _score = new AudioStreamPlayer[3];
    private readonly float[] _gain = new float[3];
    private readonly List<AudioStreamPlayer> _pool = new();
    private readonly Dictionary<Sfx, AudioStream> _fx = new();
    private readonly Dictionary<Sfx, ulong> _last = new();
    private float _music = 0.6f, _effects = 0.8f;
    private bool _atWar, _emergency;
    public bool Title { get; set; }

    public override void _Ready()
    {
        string[] names = { "Dawn", "Accord", "Frontier" };
        for (int i = 0; i < names.Length; i++)
        {
            var stream = GD.Load<AudioStreamOggVorbis>($"res://audio/{names[i]}.ogg");
            if (stream != null) stream.Loop = true;
            _score[i] = new AudioStreamPlayer { Stream = stream, VolumeDb = -80 };
            AddChild(_score[i]);
        }
        foreach (var cue in Enum.GetValues<Sfx>())
            if (GD.Load<AudioStreamOggVorbis>($"res://audio/{cue}.ogg") is { } clip) _fx[cue] = clip;
        for (int i = 0; i < 8; i++)
        {
            var channel = new AudioStreamPlayer();
            AddChild(channel);
            _pool.Add(channel);
        }
    }

    private bool _silent;
    public void Silence()
    {
        if (_silent) return;
        _silent = true;
        SetProcess(false);
        foreach (var channel in _score) Release(channel);
        foreach (var channel in _pool) Release(channel);
        _fx.Clear();

        static void Release(AudioStreamPlayer player)
        {
            if (!IsInstanceValid(player)) return;
            player.StreamPaused = false;
            player.Stop();
            player.Stream = null;
        }
    }

    public override void _ExitTree() => Silence();

    public void SetVolumes(float music, float effects)
    {
        _music = Mathf.Clamp(music, 0, 1);
        _effects = Mathf.Clamp(effects, 0, 1);
        foreach (var channel in _pool)
            if (_effects == 0) channel.Stop();
    }

    public void SetMood(bool atWar,bool emergency=false)
    {
        if(emergency && !_emergency && !Title)Play(Sfx.Intel);
        _emergency=emergency;
        _atWar=atWar;
    }

    public override void _Process(double delta)
    {
        int target = Title ? 0 : _atWar || _emergency ? 2 : 1;
        for (int i = 0; i < _score.Length; i++)
        {
            var channel = _score[i];
            if (channel.Stream == null) continue;
            _gain[i] = Mathf.MoveToward(_gain[i], i == target ? 1 : 0, (float)delta / (Title || _gain[0] > 0 ? 2.5f : 5f));
            // Ease both ends of the equal-power crossfade.
            float g = _gain[i];
            float level = _music * 0.67f * Mathf.Sqrt(g*g*(3f-2f*g));
            if (level < 0.0001f)
            {
                if (channel.Playing) channel.StreamPaused = true;
                continue;
            }
            channel.PitchScale = Mathf.MoveToward(channel.PitchScale, i==2 && _emergency && !_atWar ? 0.90f : 1f, (float)delta*.05f);
            channel.VolumeDb = Mathf.LinearToDb(level);
            if (channel.StreamPaused) channel.StreamPaused = false;
            if (!channel.Playing) channel.Play();
        }
    }

    public void Play(Sfx kind)
    {
        if (_silent || _effects <= 0 || !_fx.TryGetValue(kind, out var clip)) return;
        ulong now = Time.GetTicksMsec();
        if (_last.TryGetValue(kind, out ulong t) && now - t < (kind == Sfx.Click ? 90ul : kind is Sfx.Battle or Sfx.Convoy ? 950ul : 200ul)) return;
        _last[kind] = now;
        foreach (var channel in _pool)
        {
            if (channel.Playing) continue;
            channel.Stream = clip;
            channel.VolumeDb = Mathf.LinearToDb(_effects * (kind == Sfx.Click ? 0.19f : 0.47f));
            channel.PitchScale = kind is Sfx.Strike or Sfx.Battle or Sfx.Click ? 0.96f + (now % 9) * 0.01f : 1;
            channel.Play();
            return;
        }
    }
}
