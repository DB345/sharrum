using Meridian.Client.Ui;
using System.Collections.Generic;
using Godot;
using Meridian.Sim.Map;

namespace Meridian.Client;

/// <summary>Draws a procedural flag (pattern + colours + emblem) with simple shapes.</summary>
public partial class FlagView : Control
{
    private FlagDef? _flag;

    private Texture2D? _atlas;
    private Rect2 _source;

    public void SetDesign(FlagDef flag, Texture2D? atlas, Rect2 source)
    {
        if (_flag == flag && _atlas == atlas && _source == source) return;
        _flag = flag;
        _atlas = atlas;
        _source = source;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_atlas != null)
        {
            var size = new Vector2(Size.X, Size.X / 1.5f);
            var target = new Rect2((Size - size) / 2, size);
            DrawTextureRectRegion(_atlas, target, _source);
            DrawRect(target.Grow(-0.5f), UiTheme.FlagViewBlack0Alpha40, false, 1);
            return;
        }
        if (_flag is null || _flag.Colors.Count < 2) return;
        var s = Size;
        float w = s.X, h = s.Y;
        Color C(int i) => new(_flag.Colors[System.Math.Min(i, _flag.Colors.Count - 1)]);
        Color c0 = C(0), c1 = C(1), c2 = C(2);
        Vector2 emblemAt = new(w / 2, h / 2);
        float emblemR = h * 0.22f;

        switch (_flag.Pattern)
        {
            case "bicolor_h":
                DrawRect(new Rect2(0, 0, w, h / 2), c0); DrawRect(new Rect2(0, h / 2, w, h / 2), c1); break;
            case "bicolor_v":
                DrawRect(new Rect2(0, 0, w / 2, h), c0); DrawRect(new Rect2(w / 2, 0, w / 2, h), c1); break;
            case "tricolor_h":
                DrawRect(new Rect2(0, 0, w, h / 3), c0); DrawRect(new Rect2(0, h / 3, w, h / 3), c1); DrawRect(new Rect2(0, 2 * h / 3, w, h / 3 + 1), c2); break;
            case "tricolor_v":
                DrawRect(new Rect2(0, 0, w / 3, h), c0); DrawRect(new Rect2(w / 3, 0, w / 3, h), c1); DrawRect(new Rect2(2 * w / 3, 0, w / 3 + 1, h), c2); break;
            case "canton":
                DrawRect(new Rect2(0, 0, w, h), c0); DrawRect(new Rect2(0, h / 2, w, h / 2), c1); DrawRect(new Rect2(0, 0, w * 0.42f, h / 2), c2);
                emblemAt = new Vector2(w * 0.21f, h / 4); emblemR = h * 0.15f; break;
            case "nordic_cross":
                DrawRect(new Rect2(0, 0, w, h), c0); DrawRect(new Rect2(w * 0.3f, 0, h * 0.2f, h), c1); DrawRect(new Rect2(0, h * 0.4f, w, h * 0.2f), c1);
                emblemAt = new Vector2(w * 0.3f + h * 0.1f, h / 2); emblemR = h * 0.08f; break;
            case "hoist_triangle":
                DrawRect(new Rect2(0, 0, w, h / 2), c0); DrawRect(new Rect2(0, h / 2, w, h / 2), c1);
                DrawColoredPolygon(new[] { new Vector2(0, 0), new Vector2(w * 0.45f, h / 2), new Vector2(0, h) }, c2);
                emblemAt = new Vector2(w * 0.15f, h / 2); emblemR = h * 0.14f; break;
            case "diagonal":
                DrawColoredPolygon(new[] { new Vector2(0, 0), new Vector2(w, 0), new Vector2(0, h) }, c0);
                DrawColoredPolygon(new[] { new Vector2(w, 0), new Vector2(w, h), new Vector2(0, h) }, c1); break;
            case "border":
                DrawRect(new Rect2(0, 0, w, h), c1); DrawRect(new Rect2(h * 0.12f, h * 0.12f, w - h * 0.24f, h * 0.76f), c0); break;
            case "quartered":
                DrawRect(new Rect2(0, 0, w / 2, h / 2), c0); DrawRect(new Rect2(w / 2, h / 2, w / 2, h / 2), c0);
                DrawRect(new Rect2(w / 2, 0, w / 2, h / 2), c1); DrawRect(new Rect2(0, h / 2, w / 2, h / 2), c2); break;
            case "chevron":
                DrawRect(new Rect2(0, 0, w, h), c0);
                DrawColoredPolygon(new[] { new Vector2(0, 0), new Vector2(w * 0.35f, h / 2), new Vector2(0, h), new Vector2(w * 0.15f, h), new Vector2(w * 0.5f, h / 2), new Vector2(w * 0.15f, 0) }, c1);
                DrawColoredPolygon(new[] { new Vector2(0, 0), new Vector2(w * 0.15f, 0), new Vector2(w * 0.5f, h / 2), new Vector2(w * 0.15f, h), new Vector2(0, h) }, c2);
                emblemAt = new Vector2(w * 0.72f, h / 2); break;
            default: // centre_band
                DrawRect(new Rect2(0, 0, w, h), c0); DrawRect(new Rect2(0, h * 0.25f, w, h * 0.5f), c1); break;
        }
        DrawEmblem(_flag.Emblem, emblemAt, emblemR, new Color(_flag.EmblemColor));
        DrawRect(new Rect2(0, 0, w, h), UiTheme.FlagViewBlack0Alpha60, false, 1f);
    }

    private void DrawEmblem(string emblem, Vector2 c, float r, Color col)
    {
        switch (emblem)
        {
            case "star": DrawColoredPolygon(Star(c, r, 5), col); break;
            case "twin_stars":
                DrawColoredPolygon(Star(c - new Vector2(r * 0.9f, 0), r * 0.6f, 5), col);
                DrawColoredPolygon(Star(c + new Vector2(r * 0.9f, 0), r * 0.6f, 5), col); break;
            case "disc": DrawCircle(c, r * 0.8f, col); break;
            case "ring": DrawArc(c, r * 0.7f, 0, Mathf.Tau, 32, col, r * 0.25f); break;
            case "diamond": DrawColoredPolygon(new[] { c + new Vector2(0, -r), c + new Vector2(r * 0.7f, 0), c + new Vector2(0, r), c + new Vector2(-r * 0.7f, 0) }, col); break;
            case "sun":
                DrawCircle(c, r * 0.5f, col);
                for (int i = 0; i < 12; i++)
                {
                    float a = i * Mathf.Tau / 12;
                    DrawLine(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * 0.6f, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, col, r * 0.12f);
                }
                break;
            case "triangle": DrawColoredPolygon(new[] { c + new Vector2(0, -r), c + new Vector2(r * 0.9f, r * 0.7f), c + new Vector2(-r * 0.9f, r * 0.7f) }, col); break;
            case "cross":
                DrawRect(new Rect2(c.X - r * 0.2f, c.Y - r, r * 0.4f, r * 2), col);
                DrawRect(new Rect2(c.X - r, c.Y - r * 0.2f, r * 2, r * 0.4f), col); break;
            case "crescent":
                DrawArc(c, r * 0.7f, Mathf.Pi * 0.35f, Mathf.Pi * 1.65f, 24, col, r * 0.3f); break;
        }
    }

    private static Vector2[] Star(Vector2 c, float r, int points)
    {
        var pts = new List<Vector2>();
        for (int i = 0; i < points * 2; i++)
        {
            float rad = i % 2 == 0 ? r : r * 0.42f;
            float a = -Mathf.Pi / 2 + i * Mathf.Pi / points;
            pts.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad);
        }
        return pts.ToArray();
    }
}
