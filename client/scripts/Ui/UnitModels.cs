using Godot;

namespace Meridian.Client.Ui;

/// <summary>
/// Small animated unit models for the map when zoomed in, drawn from primitives (no art assets).
/// Coordinates are design units: a model is about 30 wide, faces +x and stands on y = 0. The caller sets the transform
/// (position, facing and scale). Pose: Moving walks or drives, Firing adds muzzle flashes and recoil, otherwise idle.
/// </summary>
public static class UnitModels
{
    internal static readonly string[] Classes = {
        "infantry", "special_forces", "armor", "mechanized",
        "artillery", "air_defense", "air/fighter", "air/cas",
        "air/bomber", "air/transport", "air/drone", "sea/carrier",
        "sea/destroyer", "sea/submarine", "sea/patrol", "sea/transport"
    };

    public enum Pose { Idle, Moving, Firing }
    public enum Sky { Clear, Rain, Snow }

    // Where snow settles on each land model: the upper edges of helmets, hulls, shields and cabs (design units).
    private static readonly System.Collections.Generic.Dictionary<string, Vector2[][]> SnowLines = new()
    {
        ["armor"] = new[] { new Vector2[] { new(-13, -10), new(16, -9) } },
        ["mechanized"] = new[] { new Vector2[] { new(-12, -12), new(12, -12) } },
        ["artillery"] = new[] { new Vector2[] { new(0, -11), new(6, -10) } },
        ["air_defense"] = new[] { new Vector2[] { new(6, -12), new(10, -12) }, new Vector2[] { new(-13, -7), new(6, -7) } },
    };

    private static readonly Color Skin = MapPalette.ModelOchre64;
    private static readonly Color Dark = MapPalette.ModelLeaf11;
    private static readonly Color Metal = MapPalette.ModelGrey17;
    private static readonly Color Flash = MapPalette.ModelGold74;
    private static readonly Color Dust = MapPalette.ModelGold54Alpha50;

    /// <summary>Draws a land unit model. Seed staggers the animation of neighbouring armies.</summary>
    public static void Land(CanvasItem c, string type, Pose pose, float t, float seed, Color body, Color side, Sky sky = Sky.Clear)
    {
        if (sky == Sky.Snow)
        {
            // trampled snow around the unit
            var pts = new Vector2[14];
            for (int i = 0; i < 14; i++) pts[i] = new Vector2(Mathf.Cos(i * Mathf.Tau / 14) * 19, 0.6f + Mathf.Sin(i * Mathf.Tau / 14) * 4.2f);
            c.DrawColoredPolygon(pts, MapPalette.ModelBlue98Alpha30);
        }
        float tt = t + seed * 3.7f;
        Shadow(c, 15);
        switch (type)
        {
            case "armor": Tank(c, pose, tt, body); break;
            case "mechanized": Apc(c, pose, tt, body); break;
            case "artillery": Gun(c, pose, tt, body); break;
            case "air_defense": AirDefense(c, pose, tt, body); break;
            case "special_forces":
                Soldier(c, Vector2.Zero, pose, tt, body.Darkened(0.35f), 1.25f, true, sky == Sky.Snow);
                break;
            default:
                Soldier(c, Vector2.Zero, pose, tt, body, 1.25f, false, sky == Sky.Snow);
                break;
        }
        Pennant(c, new(-13, -18), tt, side);
        Weather(c, type, sky, tt);
    }

    /// <summary>Snow settling on the model and falling past it, or rain streaking down.</summary>
    public static void PieceEffects(CanvasItem c, Pose pose, float t, Color side, Sky sky, bool effects)
    {
        if (pose == Pose.Moving) DustTrail(c, new(-13, -1), t);
        if (effects && pose == Pose.Firing)
        {
            float pulse = Mathf.Clamp(1 - Mathf.PosMod(t, 1.6f) / 0.16f, 0, 1);
            if (pulse > 0) c.DrawCircle(new(16, -10), 1.2f + 1.5f*pulse, new Color(Flash, pulse));
        }
        if (sky != Sky.Clear) Weather(c, "infantry", sky, t);
        Pennant(c, new(-13, -14), t, side);
    }

    private static void Weather(CanvasItem c, string type, Sky sky, float t)
    {
        if (sky == Sky.Clear) return;
        if (sky == Sky.Snow)
        {
            var white = MapPalette.ModelBlue98Alpha80;
            if (SnowLines.TryGetValue(type, out var lines))
                foreach (var l in lines) c.DrawLine(l[0] + new Vector2(0.6f, 0.3f), l[1] + new Vector2(-0.6f, 0.3f), white, 0.9f);
            for (int i = 0; i < 9; i++)
            {
                float k = Mathf.PosMod(t * 0.25f + i * 0.137f, 1f);
                float x = -18 + Mathf.PosMod(i * 7.3f + Mathf.Sin(t + i) * 2, 36);
                c.DrawCircle(new Vector2(x, -26 + k * 28), 0.7f, new Color(MapPalette.ArmiesWhite100, 0.9f * (1 - k * 0.5f)));
            }
        }
        else
        {
            var rain = MapPalette.ModelBlue88Alpha55;
            for (int i = 0; i < 10; i++)
            {
                float k = Mathf.PosMod(t * 1.6f + i * 0.17f, 1f);
                float x = -18 + Mathf.PosMod(i * 6.1f, 36);
                var p = new Vector2(x + k * 3, -26 + k * 28);
                c.DrawLine(p, p + new Vector2(1.2f, 4), rain, 0.6f);
            }
        }
    }

    /// <summary>How far a ship rolls bow-to-stern now (radians): a slow sway, much larger in rough seas.</summary>
    public static float ShipPitch(float t, float seed, bool rough) => (Mathf.Sin(t * (rough ? 1.69f : 0.84f) + seed * 5.1f)
        + 0.31f * Mathf.Sin(t * 2.12f + seed * 8.6f)) * (rough ? 0.097f : 0.022f);

    /// <summary>Draws a ship model; moving ships push a bow wave and trail a wake, idle ones bob.</summary>
    public static void Ship(CanvasItem c, string type, Pose pose, float t, float seed, Color side, bool rough = false, Texture2D? model = null)
    {
        float tt = t + seed * 2.9f;
        float bob = (Mathf.Sin(tt * 1.41f) + 0.24f*Mathf.Cos(tt * 2.77f))
            * (pose == Pose.Moving ? 0.44f : 0.72f) * (rough ? 1.8f : 1f);
        if (rough)
        {
            // whitecaps around the hull and spray thrown off the bow as it digs in
            for (int i = 0; i < 6; i++)
            {
                float x = -22 + Mathf.PosMod(i * 9.7f - tt * 4f, 44);
                c.DrawLine(new(x, 3 + (i % 3)), new(x + 3, 2.4f + (i % 3)), MapPalette.ModelWhite100Alpha55, 0.9f);
            }
            float spray = Mathf.Max(0, Mathf.Sin(tt * 1.9f));
            for (int i = 0; i < 4; i++)
                c.DrawCircle(new Vector2(16 + i * 1.5f, -2 - spray * (3 + i * 2)), 0.9f + spray * 0.5f, new Color(MapPalette.ArmiesWhite100, 0.7f * spray));
        }
        var hull = MapPalette.ModelGrey40;
        var deck = MapPalette.ModelGrey57;
        var foam = MapPalette.ModelWhite100Alpha55;
        if (pose == Pose.Moving)
        {
            // a V-shaped wake opening behind the stern, with foam sliding back along it, and a bow wave
            var stern = new Vector2(-16, 0.5f + bob*0.45f);
            foreach (float side2 in new[] { -1f, 1f })
            {
                var end = stern + new Vector2(-24, side2 * (5.5f + Mathf.Sin(tt*1.33f + side2)*0.53f));
                c.DrawLine(stern, end, MapPalette.ModelWhite100Alpha22, 1.4f);
                for (int i = 0; i < 3; i++)
                {
                    float k = Mathf.PosMod(tt * 0.8f + i / 3f, 1f);
                    var a = stern.Lerp(end, k);
                    c.DrawLine(a, stern.Lerp(end, Mathf.Min(1, k + 0.12f)), new Color(MapPalette.ModelAzure91, 0.49f * Mathf.Sin(k*Mathf.Pi)), 1.3f);
                }
            }
            c.DrawLine(stern, stern + new Vector2(-12, 0), MapPalette.ModelWhite100Alpha35, 2.2f);
            float surge = Mathf.Sin(tt * 5f) * 0.6f;
            c.DrawColoredPolygon(new Vector2[] { new(14, -1), new(18.5f + surge, 1.2f), new(13, 1.6f) }, foam);
        }
        else
        {
            // gentle ripples spreading from the hull
            float k = Mathf.PosMod(tt * 0.35f, 1f);
            var pts = new Vector2[25];
            for (int i = 0; i < 25; i++) pts[i] = new Vector2(Mathf.Cos(i * Mathf.Tau / 24) * (17 + k * 5), 1 + Mathf.Sin(i * Mathf.Tau / 24) * (3 + k * 2));
            c.DrawPolyline(pts, new Color(MapPalette.ModelAzure94, 0.22f * Mathf.Sin(k*Mathf.Pi)), 0.8f);
        }
        var o = new Vector2(0, bob);
        if (model != null)
        {
            float width = type switch { "carrier" => 45f, "patrol" => 29f, "submarine" => 35f, _ => 40f };
            c.DrawTextureRect(model, new Rect2(-width/2, bob-width*0.54f, width, width*0.75f), false);
            Pennant(c, o + new Vector2(-12,-10), tt, side);
            return;
        }
        switch (type)
        {
            case "carrier":
                c.DrawColoredPolygon(Shift(o, new(-17, 0), new(17, 0), new(19, -3), new(-18, -3)), hull);
                c.DrawColoredPolygon(Shift(o, new(-19, -3), new(19, -3), new(17, -5), new(-17, -5)), deck);
                c.DrawRect(new Rect2(o + new Vector2(5, -10), new(4, 5)), hull.Darkened(0.2f));
                c.DrawLine(o + new Vector2(-14, -4), o + new Vector2(12, -4), MapPalette.ModelWhite100Alpha50, 0.6f);
                for (int i = 0; i < 3; i++) PlaneIcon(c, o + new Vector2(-13 + i * 5.5f, -5.8f), MapPalette.ModelGrey31);
                break;
            case "submarine":
                c.DrawColoredPolygon(Shift(o, new(-15, 1), new(13, 1), new(16, -1), new(13, -3), new(-14, -3)), Metal);
                c.DrawRect(new Rect2(o + new Vector2(-2, -7), new(5, 4)), Metal);
                c.DrawLine(o + new Vector2(1, -7), o + new Vector2(1, -10), Metal, 0.8f);
                break;
            case "transport":
                c.DrawColoredPolygon(Shift(o, new(-15, 0), new(15, 0), new(17, -4), new(-16, -4)), MapPalette.PlacesOchre36);
                for (int i = 0; i < 4; i++)
                    c.DrawRect(new Rect2(o + new Vector2(-10 + i * 5, -8), new(4, 4)), new Color[] { MapPalette.PlacesOrange48, MapPalette.ModelBlue48, MapPalette.ModelGold51, MapPalette.ModelMint44 }[i]);
                c.DrawRect(new Rect2(o + new Vector2(10, -9), new(4, 5)), deck);
                break;
            case "patrol":
                c.DrawColoredPolygon(Shift(o, new(-10, 0), new(9, 0), new(12, -3), new(-10, -3)), hull);
                c.DrawRect(new Rect2(o + new Vector2(-3, -6), new(6, 3)), deck);
                break;
            default: // destroyer
                c.DrawColoredPolygon(Shift(o, new(-16, 0), new(14, 0), new(18, -4), new(-17, -4)), hull);
                c.DrawRect(new Rect2(o + new Vector2(-6, -8), new(9, 4)), deck);
                c.DrawRect(new Rect2(o + new Vector2(-3, -11), new(4, 3)), deck);
                c.DrawLine(o + new Vector2(-1, -11), o + new Vector2(-1, -15), Metal, 0.8f);
                c.DrawLine(o + new Vector2(8, -5), o + new Vector2(13, -6.5f), Metal, 1.2f);
                break;
        }
        if (pose == Pose.Firing && Blink(tt, 2.2f)) c.DrawCircle(o + new Vector2(14, -6.5f), 1.8f, Flash);
        Pennant(c, o + new Vector2(-12, -9), tt, side);
    }

    // ---------------------------------------------------------------- air

    private static readonly Color Airframe = MapPalette.ModelGrey62;

    /// <summary>
    /// An aircraft seen from above, nose along +x, about 22 units long (the caller rotates it to its heading).
    /// Flying adds a small engine glow; the side colour marks the tail and wingtips.
    /// </summary>
    public static void Aircraft(CanvasItem c, string role, float t, bool flying, Color side, bool shadow = false, Color? silhouette = null, Texture2D? model = null)
    {
        if (model != null)
        {
            float span = role switch { "bomber" or "transport" => 38, "drone" => 26, _ => 34 };
            var tint = silhouette ?? (shadow ? MapPalette.ModelBlack0Alpha38 : Colors.White);
            c.DrawTextureRect(model, new Rect2(-span/2,-span*0.375f,span,span*0.75f),false,tint);
            if (!shadow && silhouette == null)
            {
                c.DrawLine(new(-span*0.29f,-0.45f),new(-span*0.19f,-0.45f),side,1.35f);
                if (flying && role == "fighter") c.DrawCircle(new(-span*0.31f,0),0.96f+Mathf.Sin(t*31)*0.24f,Flash);
            }
            return;
        }
        if (silhouette is not null) shadow = true;
        var body = silhouette ?? (shadow ? MapPalette.ModelBlack0Alpha22 : Airframe);
        var line = shadow ? body : Airframe.Darkened(0.3f);
        switch (role)
        {
            case "bomber":
                c.DrawColoredPolygon(Sym(new(14, 0), new(11, -1.4f), new(2, -1.6f), new(-4, -13), new(-7, -13), new(-3, -1.6f), new(-10, -1.4f), new(-13, -5), new(-15, -5), new(-14, 0)), body);
                if (!shadow)
                {
                    foreach (var e in new Vector2[] { new(-1, -5), new(-3, -9), new(-1, 5), new(-3, 9) }) c.DrawCircle(e, 0.9f, line);
                    c.DrawLine(new(-14.5f, -4.6f), new(-13.2f, -4.6f), side, 1.2f);
                    c.DrawLine(new(-14.5f, 4.6f), new(-13.2f, 4.6f), side, 1.2f);
                }
                break;
            case "cas":
                c.DrawColoredPolygon(Sym(new(10, 0), new(8, -1.3f), new(3, -1.5f), new(2, -10), new(-1.5f, -10), new(-2, -1.6f), new(-7, -1.4f), new(-8, -5), new(-10, -5), new(-10, 0)), body);
                if (!shadow)
                {
                    c.DrawCircle(new(-5, -2.4f), 1.1f, line);
                    c.DrawCircle(new(-5, 2.4f), 1.1f, line);
                    c.DrawLine(new(1, -9.6f), new(-1, -9.6f), side, 1.1f);
                    c.DrawLine(new(1, 9.6f), new(-1, 9.6f), side, 1.1f);
                }
                break;
            case "transport":
                c.DrawColoredPolygon(Sym(new(12, 0), new(10, -2.2f), new(3, -2.4f), new(2.5f, -14), new(-0.5f, -14), new(-1.5f, -2.4f), new(-10, -1.6f), new(-11, -6), new(-13, -6), new(-13, 0)), body);
                if (!shadow)
                {
                    foreach (var e in new Vector2[] { new(2.6f, -5), new(2.3f, -9.5f), new(2.6f, 5), new(2.3f, 9.5f) }) c.DrawCircle(e, 1f, line);
                    c.DrawLine(new(-12.5f, -5.6f), new(-11.4f, -5.6f), side, 1.2f);
                    c.DrawLine(new(-12.5f, 5.6f), new(-11.4f, 5.6f), side, 1.2f);
                }
                break;
            case "drone":
                c.DrawColoredPolygon(Sym(new(7, 0), new(6, -0.9f), new(1.2f, -1), new(1, -11), new(-0.6f, -11), new(-0.8f, -1), new(-5, -0.8f), new(-7, -3.5f), new(-7.8f, -3.5f), new(-6.8f, 0)), shadow ? body : Airframe.Lightened(0.15f));
                if (!shadow) c.DrawCircle(new(-7, 0), 0.9f, side);
                break;
            default: // fighter: a swept delta with twin fins
                c.DrawColoredPolygon(Sym(new(11, 0), new(7, -1.1f), new(1, -1.6f), new(-5, -8.5f), new(-7, -8.5f), new(-6, -2), new(-9, -4.5f), new(-10.5f, -4.5f), new(-10, 0)), body);
                if (!shadow)
                {
                    c.DrawLine(new(-6.2f, -8.2f), new(-4.6f, -8.2f), side, 1.2f);
                    c.DrawLine(new(-6.2f, 8.2f), new(-4.6f, 8.2f), side, 1.2f);
                    c.DrawCircle(new(5.5f, 0), 0.8f, MapPalette.ModelBlue22);
                }
                break;
        }
        if (!shadow && flying)
        {
            float x = role switch { "bomber" => -14.5f, "transport" => -13, "drone" => -7.5f, "cas" => -10.5f, _ => -10.5f };
            if (role is "fighter" or "") c.DrawCircle(new(x, 0), 0.9f + Mathf.Sin(t * 30f) * 0.2f, MapPalette.ModelOchre65Alpha90);
        }
    }

    /// <summary>What a flying wing does below itself on its mission, drawn at its position in screen-scaled units; k cycles 0..1.</summary>
    public static void MissionEffect(CanvasItem c, string mission, float k, Vector2 ground)
    {
        switch (mission)
        {
            case "bombing":
            case "interdiction":
                // a stick of bombs falling toward the shadow, then bursts on the ground
                if (k < 0.6f)
                    for (int i = 0; i < 3; i++)
                        c.DrawCircle(Vector2.Zero.Lerp(ground, k / 0.6f) + new Vector2(-i * 3.5f, 0), 0.9f, Metal);
                else
                    for (int i = 0; i < 3; i++)
                    {
                        float r = (k - 0.6f) / 0.4f;
                        c.DrawCircle(ground + new Vector2(-i * 3.5f, 0), 1.5f + r * 3, MapPalette.Exhaust(r));
                    }
                break;
            case "cas":
                // short tracer bursts at the ground
                if (k % 0.5f < 0.15f)
                    c.DrawLine(new(4, 0), ground + new Vector2(6, 0), MapPalette.ModelGold70Alpha80, 0.8f);
                break;
            case "supply":
                // a crate drifting down under a parachute
                {
                    var p = Vector2.Zero.Lerp(ground, k);
                    c.DrawArc(p + new Vector2(0, -3), 2.6f, Mathf.Pi, Mathf.Tau, 8, MapPalette.ModelGold88, 1.2f);
                    c.DrawLine(p + new Vector2(-2.6f, -3), p, MapPalette.ModelWhite100Alpha60, 0.4f);
                    c.DrawLine(p + new Vector2(2.6f, -3), p, MapPalette.ModelWhite100Alpha60, 0.4f);
                    c.DrawRect(new Rect2(p - new Vector2(1, 0), new(2, 2)), MapPalette.RuinsOchre39);
                }
                break;
        }
    }

    // ---------------------------------------------------------------- movement

    /// <summary>
    /// Movement in map units at zoom z: dashes run ahead from the unit (at) to where it is going (to); on the ground,
    /// boot prints or twin track marks lie behind it, fading back toward where it set out (from).
    /// </summary>
    public static void Trail(CanvasItem c, Vector2 from, Vector2 at, Vector2 to, bool tracks, Color col, bool ground, float z)
    {
            // ahead: short dashes in the side colour
            float ahead = at.DistanceTo(to);
            if (ahead > 1e-4f)
            {
                var d = (to - at) / ahead;
                float dash = 4f / z, gap = 5f / z;
                var faint = new Color(col, 0.55f);
                for (float s = 14f / z; s < ahead; s += dash + gap)
                    c.DrawLine(at + d * s, at + d * Mathf.Min(s + dash, ahead), faint, 1.4f / z);
                c.DrawCircle(to, 2.2f / z, faint);
            }
            if (!ground) return;
            float behind = from.DistanceTo(at);
            if (behind < 1e-4f) return;
            var b = (from - at) / behind;
            var n = b.Orthogonal();
            float step = (tracks ? 3f : 4.5f) / z, fadeLen = 60f / z;
            int i = 0;
            for (float s = 12f / z; s < Mathf.Min(behind, fadeLen); s += step, i++)
            {
                float a = 0.45f * (1 - s / fadeLen);
                var p = at + b * s + new Vector2(0, 8f / z);
                var mark = new Color(MapPalette.ModelOchre10, a);
                if (tracks)
                {
                    c.DrawLine(p + n * 3.5f / z, p + n * 3.5f / z + b * step * 0.6f, mark, 1.6f / z);
                    c.DrawLine(p - n * 3.5f / z, p - n * 3.5f / z + b * step * 0.6f, mark, 1.6f / z);
                }
                else c.DrawCircle(p + n * ((i % 2 == 0 ? 1.5f : -1.5f) / z), 0.9f / z, mark);
            }
        }

    // ---------------------------------------------------------------- supply

    /// <summary>
    /// One leg of a supply line in map units at zoom z: a dotted road (or shipping lane at sea) from a to b, and convoys running
    /// along it toward the army: trucks on land, a freighter at sea. A raided leg is drawn red, flashing, with a burning wreck.
    /// </summary>
    public static void SupplyLeg(CanvasItem c, Vector2 a, Vector2 b, bool sea, bool raided, float t, int seed, Color col, float z)
    {
        float len = a.DistanceTo(b);
        if (len < 1e-4f) return;
        var d = (b - a) / len;
        var road = raided ? new Color(MapPalette.ModelRed55, 0.55f + 0.35f * Mathf.Sin(t * 6)) : sea ? MapPalette.ModelBlue88Alpha45 : new Color(col.Lightened(0.3f), 0.55f);
        float dot = (sea ? 2.5f : 3.5f) / z, gap = (sea ? 4f : 3f) / z;
        for (float s = 0; s < len; s += dot + gap) c.DrawLine(a + d * s, a + d * Mathf.Min(s + dot, len), road, (sea ? 1.1f : 1.6f) / z);
        // convoys: evenly spaced, looping toward the army
        float speed = 18f / z, spacing = sea ? 90f / z : 55f / z;
        float phase = ((t * speed + (seed % 97) * 3f / z) % spacing + spacing) % spacing;
        float scale = 1.7f / z;
        for (float s = phase; s < len; s += spacing)
        {
            var p = a + d * s;
            int face = d.X < 0 ? -1 : 1;
            c.DrawSetTransform(p, 0, new Vector2(face * scale, scale));
            if (sea) Freighter(c, t + s);
            else Truck(c, t + s);
            c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
        if (raided)
        {
            var w = (a + b) / 2;
            c.DrawSetTransform(w, 0, new Vector2(scale, scale));
            float f = 0.5f + 0.5f * Mathf.Sin(t * 11 + seed);
            c.DrawCircle(new Vector2(0, -2), 4.5f, new Color(MapPalette.ModelOchre55, 0.35f + 0.3f * f));
            c.DrawColoredPolygon(new[] { new Vector2(-2.5f, 0), new(0, -6 - 2 * f), new(2.5f, 0) }, MapPalette.ModelGold60Alpha90);
            for (int i = 0; i < 3; i++)
            {
                float k = (t * 0.6f + i / 3f) % 1f;
                c.DrawCircle(new Vector2(1.5f + k * 5, -7 - k * 12), 1.5f + k * 3, new Color(MapPalette.ModelGrey24, 0.5f * (1 - k)));
            }
            c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
    }

    /// <summary>A small supply truck facing +x, wheels on y=0, about 10 px long.</summary>
    private static void Truck(CanvasItem c, float t)
    {
        float bob = Mathf.Sin(t * 14) * 0.2f;
        c.DrawRect(new Rect2(-5, -5 + bob, 6.5f, 4.2f), MapPalette.ModelLime32);
        c.DrawRect(new Rect2(-5, -5 + bob, 6.5f, 1.1f), MapPalette.ModelLime39);
        c.DrawRect(new Rect2(1.8f, -4 + bob, 3.2f, 3.2f), MapPalette.ModelLime23);
        c.DrawRect(new Rect2(3.2f, -3.6f + bob, 1.4f, 1.2f), MapPalette.ModelBlue82Alpha80);
        c.DrawCircle(new Vector2(-3.3f, -0.4f), 1.1f, MapPalette.ModelGrey11);
        c.DrawCircle(new Vector2(3.3f, -0.4f), 1.1f, MapPalette.ModelGrey11);
    }

    /// <summary>A small cargo ship facing +x on its waterline (y=0), about 14 px long.</summary>
    private static void Freighter(CanvasItem c, float t)
    {
        float roll = Mathf.Sin(t * 2) * 0.4f;
        c.DrawColoredPolygon(new[] { new Vector2(-7, -2 + roll), new(6, -2 - roll), new(8, -3.2f - roll), new(5, 0.6f), new(-6, 0.6f) }, MapPalette.ModelGrey28);
        c.DrawRect(new Rect2(-4.5f, -4.4f, 2.2f, 2.4f), MapPalette.ModelOrange47);
        c.DrawRect(new Rect2(-2f, -4.4f, 2.2f, 2.4f), MapPalette.ModelAzure43);
        c.DrawRect(new Rect2(0.5f, -4.4f, 2.2f, 2.4f), MapPalette.ModelGold51S57);
        c.DrawRect(new Rect2(-6.5f, -6f, 2f, 4f), MapPalette.ModelGold87);
        c.DrawLine(new Vector2(-8.5f, 0.2f), new Vector2(-13, 0.6f), MapPalette.ModelWhite100Alpha45, 0.6f);
    }

    /// <summary>Veterancy chevrons (0..4) stacked upward from p, in screen pixels.</summary>
    public static void Chevrons(CanvasItem c, Vector2 p, int rank)
    {
        var gold = MapPalette.ModelGold62;
        for (int i = 0; i < rank; i++)
        {
            var o = p + new Vector2(0, -i * 4.2f);
            var v = new[] { o + new Vector2(-5, 0), o + new Vector2(0, -3.6f), o + new Vector2(5, 0) };
            c.DrawPolyline(v, MapPalette.ModelBlack0Alpha75, 3.4f);
            c.DrawPolyline(v, gold, 1.8f);
        }
    }

    /// <summary>Veterancy rank 0..4 from average experience (green, trained, seasoned, veteran, elite).</summary>
    public static int Rank(double xp) => xp >= 0.6 ? 4 : xp >= 0.35 ? 3 : xp >= 0.15 ? 2 : xp >= 0.05 ? 1 : 0;

    /// <summary>A supply warning crate in screen pixels: amber when short, red and blinking when cut off.</summary>
    public static void SupplyWarning(CanvasItem c, Vector2 p, double supply, float t)
    {
        bool cut = supply <= 0;
        var col = cut ? new Color(MapPalette.ModelRed57, 0.6f + 0.4f * Mathf.Sin(t * 7)) : MapPalette.ModelOchre60;
        c.DrawRect(new Rect2(p - new Vector2(5, 5), new Vector2(10, 10)), MapPalette.ModelGrey8Alpha85);
        c.DrawRect(new Rect2(p - new Vector2(5, 5), new Vector2(10, 10)), col, false, 1.2f);
        c.DrawRect(new Rect2(p - new Vector2(3, 1), new Vector2(6, 4)), MapPalette.RuinsOchre39);
        c.DrawLine(p + new Vector2(-3, -2.5f), p + new Vector2(3, -2.5f), col, 1.2f);
        if (cut) { c.DrawLine(p + new Vector2(-4, -4), p + new Vector2(4, 4), col, 1.4f); }
    }

    // ---------------------------------------------------------------- battle

    /// <summary>
    /// The ground between two battle lines, in screen pixels around the battle's centre: shell bursts (a flash, then a
    /// dirt cloud) and tracer both ways. g is half the gap between the lines. Burst spots are hashed from the seed and
    /// each shell's cycle, so every battle looks different but stays stable on screen.
    /// </summary>
    public static void BattleBursts(CanvasItem c, float now, float g, int seed)
    {
        for (int j = 0; j < 6; j++)
        {
            float phase = now * 0.7f + j * 0.173f + (seed * 0.6180339f % 1f);
            int cycle = (int)Mathf.Floor(phase);
            float k = phase - cycle;
            uint h = (uint)(seed * 73856093 ^ cycle * 19349663 ^ j * 83492791);
            float hx = (h & 1023) / 1023f - 0.5f, hy = ((h >> 10) & 1023) / 1023f - 0.5f;
            var at = new Vector2(hx * g * 1.3f, hy * 22 + 8);
            if (k < 0.16f)
            {
                float f = k / 0.16f;
                c.DrawCircle(at, 5 + f * 9, new Color(MapPalette.ModelOchre57, 0.55f * (1 - f)));
                c.DrawCircle(at, 3 + f * 5, new Color(MapPalette.ModelGold78, 1 - f * 0.5f));
            }
            if (k > 0.06f && k < 0.85f)
            {
                float r = (k - 0.06f) / 0.79f;
                var smoke = new Color(MapPalette.ModelGrey15, 0.7f * (1 - r));
                c.DrawCircle(at + new Vector2(r * 3, -r * 10), 4 + r * 8, smoke);
                c.DrawCircle(at + new Vector2(-r * 4, -r * 5), 3 + r * 6, smoke * MapPalette.ModelGrey130Alpha90);
                // flung earth
                for (int d = 0; d < 3; d++)
                {
                    float ang = -0.6f - d * 0.9f;
                    var p = at + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r * 12 + new Vector2(0, r * r * 10);
                    c.DrawCircle(p, 1.1f, new Color(MapPalette.ModelOchre20, 1 - r));
                }
            }
        }
        for (int j = 0; j < 4; j++)
        {
            float k = Mathf.PosMod(now * 2.3f + j * 0.37f + seed * 0.123f, 1f);
            float dir = j % 2 == 0 ? 1 : -1;
            float x = dir * (-g * 0.6f + k * g * 1.2f);
            float y = -8 + j * 4;
            c.DrawLine(new Vector2(x, y), new Vector2(x + dir * 8, y - 0.5f), new Color(MapPalette.ModelGold70, 0.95f * (1 - k)), 1.4f);
        }
    }

    // ---------------------------------------------------------------- land

    private static void Soldier(CanvasItem c, Vector2 at, Pose pose, float t, Color body, float s, bool crouch, bool snow = false)
    {
        float swing = pose == Pose.Moving ? Mathf.Sin(t * 9f) * 0.55f : 0;
        float bob = pose == Pose.Moving ? Mathf.Abs(Mathf.Cos(t * 9f)) * 0.8f : Mathf.Sin(t * 2f) * 0.25f;
        float hip = (crouch && pose != Pose.Moving ? 6f : 8f) * s;
        var h = at + new Vector2(0, -hip - bob);
        float leg = 8.5f * s;
        // legs
        c.DrawLine(h, h + new Vector2(Mathf.Sin(swing) * leg, Mathf.Cos(swing) * leg * (hip / (8f * s))), Dark, 1.9f * s);
        c.DrawLine(h, h + new Vector2(Mathf.Sin(-swing) * leg, Mathf.Cos(swing) * leg * (hip / (8f * s))), Dark, 1.9f * s);
        // torso, leaning forward when walking
        float lean = pose == Pose.Moving ? 1.4f : 0;
        var neck = h + new Vector2(lean, -7.5f * s);
        c.DrawLine(h, neck, body, 3.4f * s);
        // head and helmet
        c.DrawCircle(neck + new Vector2(0.3f, -2.2f * s), 1.6f * s, Skin);
        c.DrawCircle(neck + new Vector2(0.2f, -2.9f * s), 1.9f * s, body.Darkened(0.25f));
        if (snow)
        {
            c.DrawArc(neck + new Vector2(0.2f, -2.9f * s), 1.5f * s, Mathf.Pi * 1.1f, Mathf.Pi * 1.9f, 6, MapPalette.ModelNavy98Alpha95, 1f * s);
            c.DrawLine(neck + new Vector2(-1.4f * s, 0.3f), neck + new Vector2(1.6f * s, 0.3f), MapPalette.ModelNavy98Alpha80, 0.8f * s);
        }
        // rifle: at the shoulder when firing, carried across the chest otherwise
        var shoulder = neck + new Vector2(0.4f, 1.6f * s);
        if (pose == Pose.Firing)
        {
            float kick = Blink(t, 3f) ? -0.8f : 0;
            c.DrawLine(shoulder + new Vector2(-1.5f + kick, 0), shoulder + new Vector2(7.5f * s + kick, -0.3f), Metal, 1.1f * s);
            if (Blink(t, 3f)) c.DrawCircle(shoulder + new Vector2(8.6f * s, -0.3f), 1.3f * s, Flash);
        }
        else
        {
            float sway = pose == Pose.Moving ? Mathf.Sin(t * 9f) * 0.4f : 0;
            c.DrawLine(shoulder + new Vector2(-2.5f, 3.5f * s), shoulder + new Vector2(4.5f * s, -2.5f * s + sway), Metal, 1.1f * s);
        }
    }

    private static void Tank(CanvasItem c, Pose pose, float t, Color body)
    {
        bool moving = pose == Pose.Moving;
        float bob = moving ? Mathf.Sin(t * 14f) * 0.35f : 0;
        if (moving) DustTrail(c, new(-14, -1), t);
        // tracks with sliding tread marks
        c.DrawColoredPolygon(new Vector2[] { new(-13, -1), new(-14, -3.5f), new(-12, -6), new(12, -6), new(14, -3.5f), new(13, -1), new(11, 0), new(-11, 0) }, Dark);
        float roll = moving ? Mathf.PosMod(t * 10f, 3f) : 0;
        for (float x = -12 + roll; x < 12; x += 3) c.DrawLine(new(x, 0), new(x, -1.2f), Metal.Lightened(0.15f), 0.7f);
        for (int i = 0; i < 5; i++) c.DrawCircle(new(-9 + i * 4.5f, -2.8f), 1.5f, Metal.Lightened(0.1f));
        // hull and turret
        var o = new Vector2(0, bob);
        c.DrawColoredPolygon(Shift(o, new(-14, -6), new(14, -6), new(16, -9), new(-13, -10)), body);
        c.DrawColoredPolygon(Shift(o, new(-6, -10), new(5, -10), new(7, -13), new(-5, -14.5f)), body.Darkened(0.12f));
        float recoil = pose == Pose.Firing && Blink(t, 1.6f) ? -2f : 0;
        float elev = pose == Pose.Idle ? Mathf.Sin(t * 0.7f) * 0.06f : 0;
        var b0 = o + new Vector2(6 + recoil, -12);
        var b1 = b0 + new Vector2(13, -13 * Mathf.Tan(elev));
        c.DrawLine(b0, b1, body.Darkened(0.3f), 1.6f);
        if (recoil < 0) { c.DrawCircle(b1 + new Vector2(2, 0), 2.6f, Flash); c.DrawCircle(b1 + new Vector2(4, -1), 1.8f, MapPalette.ModelGrey80Alpha60); }
        c.DrawCircle(o + new Vector2(-2, -14.8f), 1.2f, body.Darkened(0.35f));
    }

    private static void Apc(CanvasItem c, Pose pose, float t, Color body)
    {
        bool moving = pose == Pose.Moving;
        float bob = moving ? Mathf.Sin(t * 11f) * 0.45f : 0;
        if (moving) DustTrail(c, new(-13, -1), t);
        var o = new Vector2(0, bob);
        c.DrawColoredPolygon(Shift(o, new(-13, -3), new(11, -3), new(15, -7), new(12, -12), new(-12, -12), new(-14, -8)), body);
        c.DrawRect(new Rect2(o + new Vector2(5, -10.5f), new(4, 2.5f)), MapPalette.ModelBlue15);
        c.DrawRect(new Rect2(o + new Vector2(-6, -14.5f), new(6, 2.5f)), body.Darkened(0.15f));
        c.DrawLine(o + new Vector2(0, -13.5f), o + new Vector2(8, -14.5f), Metal, 1f);
        float spin = moving ? t * 9f : 0;
        foreach (float x in new[] { -9f, -2.5f, 4f, 10f })
        {
            var w = new Vector2(x, -2.2f);
            c.DrawCircle(w, 2.3f, Dark);
            c.DrawCircle(w, 0.9f, Metal.Lightened(0.25f));
            var d = new Vector2(Mathf.Cos(spin), Mathf.Sin(spin)) * 1.8f;
            c.DrawLine(w - d, w + d, Metal.Lightened(0.15f), 0.5f);
        }
        if (pose == Pose.Firing && Blink(t, 4f)) c.DrawCircle(o + new Vector2(9.5f, -14.5f), 1.4f, Flash);
    }

    private static void Gun(CanvasItem c, Pose pose, float t, Color body)
    {
        bool moving = pose == Pose.Moving;
        // moving: barrel lowered and travelling; otherwise emplaced, barrel raised, firing with recoil and smoke
        float angle = moving ? -0.08f : -0.55f - (pose == Pose.Idle ? Mathf.Sin(t * 0.5f) * 0.04f : 0);
        float recoil = pose == Pose.Firing ? Mathf.Max(0, 1 - Mathf.PosMod(t * 0.8f, 1f) * 5f) * 2.5f : 0;
        if (moving) DustTrail(c, new(-14, -1), t);
        // trail legs
        c.DrawLine(new(-2, -4), new(-14, 0), body.Darkened(0.2f), 1.6f);
        if (!moving) c.DrawLine(new(-2, -4), new(-12, 0.5f), body.Darkened(0.35f), 1.4f);
        // shield and cradle
        c.DrawColoredPolygon(new Vector2[] { new(-1, -4), new(5, -4), new(6, -10), new(0, -11) }, body);
        var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        var root = new Vector2(2, -8) - dir * recoil;
        c.DrawLine(root - dir * 4, root + dir * 16, body.Darkened(0.3f), 1.8f);
        c.DrawCircle(root + dir * 16, 1.1f, body.Darkened(0.4f));
        // wheel
        float spin = moving ? t * 8f : 0;
        c.DrawCircle(new(1, -3), 3f, Dark);
        c.DrawCircle(new(1, -3), 1.1f, Metal.Lightened(0.25f));
        var sp = new Vector2(Mathf.Cos(spin), Mathf.Sin(spin)) * 2.4f;
        c.DrawLine(new Vector2(1, -3) - sp, new Vector2(1, -3) + sp, Metal.Lightened(0.15f), 0.6f);
        if (recoil > 1.2f)
        {
            var m = root + dir * 18;
            c.DrawCircle(m, 3f, Flash);
            c.DrawCircle(m + dir * 3 + new Vector2(0, -2), 2.5f, MapPalette.ModelGrey85Alpha70);
        }
        else if (pose == Pose.Firing)
        {
            // lingering smoke drifting up after each shot
            float k = Mathf.PosMod(t * 0.8f, 1f);
            var m = root + dir * 18 + new Vector2(k * 3, -k * 8);
            c.DrawCircle(m, 2 + k * 3, new Color(MapPalette.ModelGrey80, 0.5f * (1 - k)));
        }
    }

    private static void AirDefense(CanvasItem c, Pose pose, float t, Color body)
    {
        bool moving = pose == Pose.Moving;
        float bob = moving ? Mathf.Sin(t * 11f) * 0.4f : 0;
        if (moving) DustTrail(c, new(-13, -1), t);
        var o = new Vector2(0, bob);
        // truck: cab and flatbed
        c.DrawRect(new Rect2(o + new Vector2(-13, -7), new(19, 3.5f)), body.Darkened(0.1f));
        c.DrawColoredPolygon(Shift(o, new(6, -4), new(13, -4), new(13, -9), new(10, -12), new(6, -12)), body);
        c.DrawRect(new Rect2(o + new Vector2(9.5f, -10.5f), new(2.5f, 3f)), MapPalette.ModelBlue15);
        // missile rack: raised and tracking when stationary, stowed when moving
        float raise = moving ? 0.02f : 0.6f + Mathf.Sin(t * 0.9f) * 0.08f;
        var pivot = o + new Vector2(-4, -7.5f);
        var dir = new Vector2(Mathf.Cos(-raise), Mathf.Sin(-raise));
        var up = new Vector2(dir.Y, -dir.X);
        for (int i = 0; i < 2; i++)
        {
            var a = pivot + up * (i * 2.2f + 0.8f) - dir * 6;
            c.DrawLine(a, a + dir * 13, MapPalette.ModelGrey85, 1.7f);
            c.DrawLine(a + dir * 12, a + dir * 13.5f, MapPalette.PlacesOrange48, 1.7f);
        }
        // radar dish on the cab, always turning
        var mast = o + new Vector2(9, -12);
        c.DrawLine(mast, mast + new Vector2(0, -3), Metal, 0.8f);
        float w = Mathf.Cos(t * 3f) * 3f;
        c.DrawLine(mast + new Vector2(-w, -3.5f), mast + new Vector2(w, -3.5f), Metal.Lightened(0.3f), 1.4f);
        foreach (float x in new[] { -9f, -3f, 9.5f }) { c.DrawCircle(new(x, -2), 2f, Dark); c.DrawCircle(new(x, -2), 0.8f, Metal.Lightened(0.25f)); }
        if (pose == Pose.Firing)
        {
            // a missile streaking away from the rack every couple of seconds
            float k = Mathf.PosMod(t * 0.5f, 1f);
            var m = pivot + up * 0.8f + dir * (12 + k * 40);
            c.DrawLine(m - dir * 3, m, MapPalette.ModelGrey85, 1.3f);
            c.DrawLine(m - dir * (3 + k * 14), m - dir * 3, new Color(MapPalette.FxGrey90, 0.45f * (1 - k)), 1.6f);
            c.DrawCircle(m - dir * 3.4f, 0.9f, Flash);
        }
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>A soft ground shadow (two stacked ellipses).</summary>
    public static void Shadow(CanvasItem c, float r)
    {
        foreach (var (k, a) in new[] { (1.15f, 0.07f), (0.8f, 0.1f) })
        {
            var pts = new Vector2[16];
            for (int i = 0; i < 16; i++) pts[i] = new Vector2(Mathf.Cos(i * Mathf.Tau / 16) * r * k, 0.5f + Mathf.Sin(i * Mathf.Tau / 16) * r * k * 0.22f);
            c.DrawColoredPolygon(pts, new Color(MapPalette.IntelBlack0, a));
        }
    }

    private static void Pennant(CanvasItem c, Vector2 at, float t, Color side)
    {
        c.DrawLine(at, at + new Vector2(0, -9), MapPalette.PlacesGold80, 0.8f);
        var pts = new Vector2[6];
        for (int i = 0; i < 3; i++)
        {
            float x = i * 3.2f;
            float wave = Mathf.Sin(t * 5f - i * 1.3f) * 0.7f * i / 2f;
            pts[i] = at + new Vector2(x, -9 + wave);
            pts[5 - i] = at + new Vector2(x, -5.2f + wave * 0.6f + i * 0.9f);
        }
        c.DrawColoredPolygon(pts, side);
    }

    private static void DustTrail(CanvasItem c, Vector2 at, float t)
    {
        for (int i = 0; i < 3; i++)
        {
            float k = Mathf.PosMod(t * 1.4f + i / 3f, 1f);
            c.DrawCircle(at + new Vector2(-k * 9, -k * 4), 1.4f + k * 2.6f, Dust * new Color(MapPalette.ArmiesWhite100, 1 - k));
        }
    }

    /// <summary>A jet parked on the deck, seen from the side: fuselage, swept wing and tail fin.</summary>
    private static void PlaneIcon(CanvasItem c, Vector2 at, Color col)
    {
        c.DrawColoredPolygon(new Vector2[] { at + new Vector2(-2, 0), at + new Vector2(2.5f, 0), at + new Vector2(1.5f, -0.9f), at + new Vector2(-2, -0.9f) }, col);
        c.DrawColoredPolygon(new Vector2[] { at + new Vector2(-2, -0.8f), at + new Vector2(-1.2f, -0.8f), at + new Vector2(-2, -2.2f) }, col);
    }

    /// <summary>A symmetric top-down outline from its upper half (nose first, ending on the axis at the tail).</summary>
    private static Vector2[] Sym(params Vector2[] half)
    {
        var pts = new Vector2[half.Length * 2 - 2];
        for (int i = 0; i < half.Length; i++) pts[i] = half[i];
        for (int i = half.Length - 2, j = half.Length; i >= 1; i--, j++) pts[j] = new Vector2(half[i].X, -half[i].Y);
        return pts;
    }

    private static bool Blink(float t, float period) => Mathf.PosMod(t, period) < 0.12f;

    private static Vector2[] Shift(Vector2 o, params Vector2[] pts)
    {
        for (int i = 0; i < pts.Length; i++) pts[i] += o;
        return pts;
    }
}
