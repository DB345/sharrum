using Godot;

namespace Meridian.Client.Ui;

/// <summary>Developer view (--unit-gallery): every unit model in every pose, large, for checking the art.</summary>
public partial class UnitGallery : Control
{
    private static readonly string[] Land = { "infantry", "mechanized", "armor", "artillery", "special_forces", "air_defense" };
    private static readonly string[] Ships = { "carrier", "destroyer", "submarine", "transport", "patrol" };

    public override void _Ready() => Size = GetViewportRect().Size;

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("2f3a2b"));
        float t = Time.GetTicksMsec() / 1000f;
        var font = ThemeDB.FallbackFont;
        var body = new Color("4b5236");
        var side = new Color("ffd23f");
        const float S = 3.2f;
        for (int p = 0; p < 3; p++)
        {
            var pose = (UnitModels.Pose)p;
            DrawString(font, new Vector2(20, 90 + p * 150), pose.ToString(), HorizontalAlignment.Left, -1, 16, Colors.White);
            for (int i = 0; i < Land.Length; i++)
            {
                var at = new Vector2(150 + i * 185, 120 + p * 150);
                DrawSetTransform(at, 0, new Vector2(S, S));
                UnitModels.Shadow(this, 15);
                UnitModels.Land(this, Land[i], pose, t, i * 0.13f, body, side);
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                if (p == 0) DrawString(font, new Vector2(at.X - 50, 30), Land[i], HorizontalAlignment.Left, -1, 14, Colors.White);
            }
        }
        DrawRect(new Rect2(0, 500, Size.X, Size.Y - 500), new Color("1b3550"));
        for (int p = 0; p < 2; p++)
            for (int i = 0; i < Ships.Length; i++)
            {
                var at = new Vector2(150 + i * 210, 570 + p * 90);
                DrawSetTransform(at, 0, new Vector2(S, S));
                UnitModels.Ship(this, Ships[i], (UnitModels.Pose)p, t, i * 0.21f, side);
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
    }
}
