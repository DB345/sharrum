using System;
using Godot;

namespace Meridian.Client;

/// <summary>Night view modes (F6 cycles them): off, a live day-night line, or the whole world at night.</summary>
public enum NightMode { Off, Live, Full }

/// <summary>
/// The live day-night line: the sun stands over the longitude where it is noon in real UTC time right now, at the
/// declination of the game's season. Land and sea darken smoothly through a twilight band, and city lights come on
/// as each city passes into dusk.
/// </summary>
public partial class MapView
{
    public NightMode Night { get; private set; }
    private double _sunLon, _sunLat;
    private double? _sunHoursOverride;
    private double _sunClock;

    /// <summary>Fixes the sun at this UTC hour instead of the real clock (--sun HOURS, for previews).</summary>
    public void SetSunHours(double hours) => _sunHoursOverride = hours;

    public void SetNightMode(NightMode mode)
    {
        Night = mode;
        ShowNight = mode != NightMode.Off;
        UpdateSun(force: true);
        UpdateUrbanVisibility();
    }

    public void CycleNight() => SetNightMode(Night switch { NightMode.Off => NightMode.Live, NightMode.Live => NightMode.Full, _ => NightMode.Off });

    public override void _Process(double delta)
    {
        // the line moves 15° an hour: a refresh every few seconds is smooth enough
        _sunClock += delta;
        if (Night == NightMode.Live && _sunClock > 5) UpdateSun(force: true);
    }

    private void UpdateSun(bool force)
    {
        _sunClock = 0;
        double hours = _sunHoursOverride ?? DateTime.UtcNow.TimeOfDay.TotalHours;
        _sunLon = (12 - hours) * 15;
        int doy = (_snap.Date.Month - 1) * 30 + _snap.Date.Day;
        _sunLat = 23.44 * Math.Sin(2 * Math.PI * (284 + doy) / 365.0);
        var sun = Direction(_sunLon, _sunLat);
        foreach (var m in new[] { _surface, _ocean })
        {
            m?.SetShaderParameter("live_sun", Night == NightMode.Live);
            m?.SetShaderParameter("sun", sun);
            m?.SetShaderParameter("miller_top", Miller(_geo.LatTop));
        }
        _lights?.QueueRedraw();
    }

    private static float Miller(double lat) => (float)(1.25 * Math.Log(Math.Tan(Math.PI / 4 + 0.4 * Math.Clamp(lat, -89, 89) * Math.PI / 180)));

    private static Vector3 Direction(double lon, double lat)
    {
        double lo = lon * Math.PI / 180, la = lat * Math.PI / 180;
        return new Vector3((float)(Math.Cos(la) * Math.Cos(lo)), (float)(Math.Cos(la) * Math.Sin(lo)), (float)Math.Sin(la));
    }

    /// <summary>How dark it is at a place (0 day .. 1 night), matching the shaders' twilight band.</summary>
    public float Darkness(double lon, double lat)
    {
        if (Night == NightMode.Off) return 0;
        if (Night == NightMode.Full) return 1;
        float d = Direction(lon, lat).Dot(Direction(_sunLon, _sunLat));
        return Mathf.SmoothStep(0.08f, -0.12f, d);
    }
}
