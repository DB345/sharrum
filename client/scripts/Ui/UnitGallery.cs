using Godot;

namespace Meridian.Client.Ui;

/// <summary>Developer view (--unit-gallery): every unit model in every pose, large, for checking the art.</summary>
public partial class UnitGallery : Control
{
    /// <summary>Weather for every model (--gallery-sky clear|rain|snow); anything but clear also makes the seas rough.</summary>
    public static UnitModels.Sky Sky = UnitModels.Sky.Clear;
    /// <summary>Page shown (--gallery-page units|supply).</summary>
    public static string Page = "units";

    private static readonly string[] Land = { "infantry", "mechanized", "armor", "artillery", "special_forces", "air_defense" };
    private static readonly string[] Air = { "fighter", "cas", "bomber", "transport", "drone" };
    private static readonly string[] Missions = { "superiority", "cas", "bombing", "supply", "interdiction" };
    private static readonly string[] Ships = { "carrier", "destroyer", "submarine", "transport", "patrol" };

    public override void _Ready() => Size = GetViewportRect().Size;

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        if (Page == "supply") { DrawSupply(); return; }
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("2f3a2b"));
        float t = Time.GetTicksMsec() / 1000f;
        var font = ThemeDB.FallbackFont;
        var body = new Color("4b5236");
        var side = new Color("ffd23f");
        const float S = 2.6f;
        for (int p = 0; p < 3; p++)
        {
            var pose = (UnitModels.Pose)p;
            DrawString(font, new Vector2(20, 80 + p * 115), pose.ToString(), HorizontalAlignment.Left, -1, 16, Colors.White);
            for (int i = 0; i < Land.Length; i++)
            {
                var at = new Vector2(150 + i * 185, 100 + p * 115);
                DrawSetTransform(at, 0, new Vector2(S, S));
                UnitModels.Shadow(this, 15);
                UnitModels.Land(this, Land[i], pose, t, i * 0.13f, body, side, Sky);
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                if (p == 0) DrawString(font, new Vector2(at.X - 50, 30), Land[i], HorizontalAlignment.Left, -1, 14, Colors.White);
            }
        }
        // aircraft: parked (left of each pair) and flying with its mission (right), seen from above
        DrawString(font, new Vector2(20, 425), "Air", HorizontalAlignment.Left, -1, 16, Colors.White);
        for (int i = 0; i < Air.Length; i++)
        {
            var at = new Vector2(130 + i * 230, 420);
            DrawSetTransform(at, -1.2f, new Vector2(S, S) * 0.55f);
            UnitModels.Aircraft(this, Air[i], t, false, side);
            var fly = at + new Vector2(95, 0);
            DrawSetTransform(fly + new Vector2(18, 40), 0.3f, new Vector2(S, S) * 0.9f);
            UnitModels.Aircraft(this, Air[i], t, true, side, shadow: true);
            DrawSetTransform(fly, 0.3f, new Vector2(S, S) * 0.9f);
            UnitModels.Aircraft(this, Air[i], t, true, side);
            DrawSetTransform(fly, 0, Vector2.One);
            UnitModels.MissionEffect(this, Missions[i], (t * 0.6f + i * 0.2f) % 1f, new Vector2(18, 40));
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            DrawString(font, new Vector2(at.X - 20, 470), Air[i], HorizontalAlignment.Left, -1, 13, Colors.White);
        }
        DrawRect(new Rect2(0, 500, Size.X, Size.Y - 500), new Color("1b3550"));
        // a staged battle: attackers on the left facing right, defenders on the right facing left, bursts between
        var field = new Rect2(1040, 520, 240, 200);
        DrawRect(field, new Color("6d5a45"));
        var mid = field.GetCenter() + new Vector2(0, 10);
        DrawSetTransform(mid, 0, Vector2.One);
        UnitModels.BattleBursts(this, t, 70, 2258);
        foreach (var (dx, face, type, col) in new[] { (-70f, 1, "infantry", side), (70f, -1, "armor", new Color("ff5a4a")) })
        {
            DrawSetTransform(mid + new Vector2(dx, 12), 0, new Vector2(1.6f, 1.6f));
            UnitModels.Shadow(this, 15);
            DrawSetTransform(mid + new Vector2(dx, 12), 0, new Vector2(1.6f * face, 1.6f));
            UnitModels.Land(this, type, UnitModels.Pose.Firing, t, dx, body, col);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        DrawString(font, field.Position + new Vector2(8, 18), "battle", HorizontalAlignment.Left, -1, 13, Colors.White);
        // trails: soldiers and a tank on the march, with their marks behind and their route ahead
        var march = new Rect2(1140, 20, 140, 470);
        DrawRect(march, new Color("6f7a52"));
        foreach (var (y, type, tracks) in new[] { (140f, "infantry", false), (330f, "armor", true) })
        {
            var at = new Vector2(1225, y);
            UnitModels.Trail(this, at + new Vector2(-80, 30), at, at + new Vector2(60, -20), tracks, side, true, 1f);
            DrawSetTransform(at + new Vector2(0, 8), 0, new Vector2(1.6f, 1.6f));
            UnitModels.Land(this, type, UnitModels.Pose.Moving, t, y, body, side);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
        DrawString(font, march.Position + new Vector2(8, 18), "march", HorizontalAlignment.Left, -1, 13, Colors.White);
        for (int p = 0; p < 2; p++)
            for (int i = 0; i < Ships.Length; i++)
            {
                var at = new Vector2(150 + i * 210, 570 + p * 90);
                bool rough = Sky != UnitModels.Sky.Clear;
                DrawSetTransform(at, UnitModels.ShipPitch(t, i * 0.21f, rough), new Vector2(S, S));
                UnitModels.Ship(this, Ships[i], (UnitModels.Pose)p, t, i * 0.21f, side, rough);
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
    }

    /// <summary>Supply lines and veterancy: a land road with trucks, a sea lane with freighters, a raided leg, and chevron ranks.</summary>
    private void DrawSupply()
    {
        float t = Time.GetTicksMsec() / 1000f;
        var font = ThemeDB.FallbackFont;
        var side = new Color("ffd23f");
        var body = new Color("4b5236");
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("2f3a2b"));
        DrawRect(new Rect2(0, 260, Size.X, 200), new Color("1b3550"));
        const float Z = 0.5f; // drawn as if at zoom 0.5: twice the map size
        // depot → front by road, then a sea crossing, then a raided road to the army
        var pts = new[] { new Vector2(80, 120), new Vector2(300, 90), new Vector2(520, 150), new Vector2(560, 300), new Vector2(820, 400), new Vector2(880, 560), new Vector2(1100, 600) };
        bool[] sea = { false, false, true, true, true, false };
        bool[] raided = { false, false, false, true, false, true };
        for (int i = 0; i < pts.Length - 1; i++) UnitModels.SupplyLeg(this, pts[i], pts[i + 1], sea[i], raided[i], t, i * 7, side, Z);
        DrawCircle(pts[0], 10, new Color("8a6a3e"));
        DrawString(font, pts[0] + new Vector2(-20, -18), "depot", HorizontalAlignment.Left, -1, 14, Colors.White);
        DrawSetTransform(pts[^1] + new Vector2(0, 16), 0, new Vector2(2, 2));
        UnitModels.Shadow(this, 15);
        UnitModels.Land(this, "infantry", UnitModels.Pose.Idle, t, 3, body, side);
        DrawSetTransform(pts[^1] + new Vector2(0, 16), 0, Vector2.One * 2);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        UnitModels.SupplyWarning(this, pts[^1] + new Vector2(-50, 30), 0.3, t);
        UnitModels.SupplyWarning(this, pts[^1] + new Vector2(-70, 30), 0, t);
        DrawString(font, new Vector2(20, 30), "Supply lines: trucks on roads, freighters at sea; raided legs flash red", HorizontalAlignment.Left, -1, 16, Colors.White);
        string[] ranks = { "green", "trained", "seasoned", "veteran", "elite" };
        for (int r = 0; r < 5; r++)
        {
            var at = new Vector2(80 + r * 90, 640);
            UnitModels.Chevrons(this, at, r);
            DrawString(font, at + new Vector2(-20, 24), ranks[r], HorizontalAlignment.Left, -1, 13, Colors.White);
        }
    }
}
