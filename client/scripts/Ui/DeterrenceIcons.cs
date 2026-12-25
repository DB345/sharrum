using Godot;
using Meridian.Sim.Deterrence;

namespace Meridian.Client.Ui;

/// <summary>Public deterrence standing, as drawn on the Deterrence map mode and in the nation overview.</summary>
public enum DeterrenceMark { None, Program, Minimal, Regional, Strategic, Gap }

/// <summary>One distinct procedural icon per deterrence tier, shared by the map and the overview.</summary>
public static class DeterrenceIcons
{
    public static DeterrenceMark Of(StrategicRow? row) => row?.Marker switch
    {
        "!" => DeterrenceMark.Gap,
        "+" => DeterrenceMark.Program,
        "I" => DeterrenceMark.Minimal,
        "II" => DeterrenceMark.Regional,
        "III" => DeterrenceMark.Strategic,
        _ => DeterrenceMark.None,
    };

    public static Color Colour(DeterrenceMark m) => new(m switch
    {
        DeterrenceMark.Program => "8fb6c9",
        DeterrenceMark.Minimal => "e2c35a",
        DeterrenceMark.Regional => "e88a3c",
        DeterrenceMark.Strategic => "d2453f",
        DeterrenceMark.Gap => "b05bd6",
        _ => "46525a",
    });

    public static string Title(DeterrenceMark m) => m switch
    {
        DeterrenceMark.Program => "Acquisition program",
        DeterrenceMark.Minimal => "Tier I · Minimal deterrent",
        DeterrenceMark.Regional => "Tier II · Regional deterrent",
        DeterrenceMark.Strategic => "Tier III · Strategic deterrent",
        DeterrenceMark.Gap => "Deterrence gap",
        _ => "No deterrent",
    };

    public static string Explain(DeterrenceMark m) => m switch
    {
        DeterrenceMark.Program => "A public program is working toward the next tier. It costs money every month and alarms rivals, but gives no protection until it completes.",
        DeterrenceMark.Minimal => "A small arsenal. Peace deals against this nation cannot take its core, and attackers face a deterrence check. Missile defense of one tier offsets it.",
        DeterrenceMark.Regional => "Credible regional reach. Stronger protection against invasion and coercion; offsetting it needs two tiers of missile defense.",
        DeterrenceMark.Strategic => "Global reach. The strongest protection in the game: only matching missile defense offsets it, and treaties freeze rather than remove it.",
        DeterrenceMark.Gap => "Status is suspended after arrears or a crisis. The nation keeps its tier but has no protection until the gap ends or it pays to restore status.",
        _ => "No arsenal and no public program.",
    };

    /// <summary>Draws the icon centred at c with radius r on any canvas item.</summary>
    public static void Draw(CanvasItem ci, Vector2 c, float r, DeterrenceMark m)
    {
        if (m == DeterrenceMark.None) return;
        var ink = MapPalette.DeterrenceIconsBlue9;
        var col = Colour(m);
        float w = Mathf.Max(1f, r * 0.16f);
        switch (m)
        {
            case DeterrenceMark.Program:
                // An open ring with a plus: work in progress.
                ci.DrawCircle(c, r, ink);
                ci.DrawArc(c, r * 0.78f, 0, Mathf.Tau, 24, col, w, true);
                ci.DrawLine(c - new Vector2(r * 0.45f, 0), c + new Vector2(r * 0.45f, 0), col, w, true);
                ci.DrawLine(c - new Vector2(0, r * 0.45f), c + new Vector2(0, r * 0.45f), col, w, true);
                break;
            case DeterrenceMark.Minimal:
                // A filled shield-like circle with one dot.
                ci.DrawCircle(c, r, ink);
                ci.DrawCircle(c, r * 0.82f, col);
                ci.DrawCircle(c, r * 0.28f, ink);
                break;
            case DeterrenceMark.Regional:
                // A diamond with two notches.
                ci.DrawColoredPolygon(Poly(c, r * 1.1f, 4, -Mathf.Pi / 2), ink);
                ci.DrawColoredPolygon(Poly(c, r * 0.85f, 4, -Mathf.Pi / 2), col);
                ci.DrawCircle(c - new Vector2(r * 0.25f, 0), r * 0.17f, ink);
                ci.DrawCircle(c + new Vector2(r * 0.25f, 0), r * 0.17f, ink);
                break;
            case DeterrenceMark.Strategic:
                // A three-bladed trefoil on a dark disc.
                ci.DrawCircle(c, r * 1.05f, ink);
                for (int i = 0; i < 3; i++)
                {
                    float a = -Mathf.Pi / 2 + i * Mathf.Tau / 3;
                    var blade = new[] { c + Dir(a - 0.42f) * r * 0.3f, c + Dir(a - 0.5f) * r * 0.9f, c + Dir(a) * r * 0.95f,
                        c + Dir(a + 0.5f) * r * 0.9f, c + Dir(a + 0.42f) * r * 0.3f };
                    ci.DrawColoredPolygon(blade, col);
                }
                ci.DrawCircle(c, r * 0.18f, col);
                break;
            case DeterrenceMark.Gap:
                // A warning triangle with an exclamation mark.
                ci.DrawColoredPolygon(Poly(c + new Vector2(0, r * 0.1f), r * 1.15f, 3, -Mathf.Pi / 2), ink);
                ci.DrawColoredPolygon(Poly(c + new Vector2(0, r * 0.1f), r * 0.9f, 3, -Mathf.Pi / 2), col);
                ci.DrawLine(c - new Vector2(0, r * 0.35f), c + new Vector2(0, r * 0.15f), ink, w * 1.3f, true);
                ci.DrawCircle(c + new Vector2(0, r * 0.38f), w * 0.8f, ink);
                break;
        }
    }

    private static Vector2 Dir(float a) => new(Mathf.Cos(a), Mathf.Sin(a));

    private static Vector2[] Poly(Vector2 c, float r, int sides, float start)
    {
        var pts = new Vector2[sides];
        for (int i = 0; i < sides; i++) pts[i] = c + Dir(start + i * Mathf.Tau / sides) * r;
        return pts;
    }
}

/// <summary>A small control that shows one deterrence icon with an explanatory tooltip.</summary>
public partial class DeterrenceBadge : Control
{
    private DeterrenceMark _mark;
    private string _tip = "";

    public DeterrenceBadge()
    {
        CustomMinimumSize = new Vector2(26, 26);
        MouseFilter = MouseFilterEnum.Stop;
        Tooltips.Attach(this, () => _tip);
    }

    public DeterrenceMark Mark => _mark;

    public void Set(DeterrenceMark mark, string detail)
    {
        _mark = mark;
        _tip = $"{DeterrenceIcons.Title(mark)}\n{DeterrenceIcons.Explain(mark)}" + (detail.Length > 0 ? "\n\n" + detail : "");
        QueueRedraw();
    }

    public override void _Draw()
    {
        var c = Size / 2;
        if (_mark == DeterrenceMark.None) DrawArc(c, 9, 0, Mathf.Tau, 24, DeterrenceIcons.Colour(_mark), 1.5f, true);
        else DeterrenceIcons.Draw(this, c, 10, _mark);
    }
}
