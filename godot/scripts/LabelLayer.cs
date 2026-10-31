using Chronicle.Sim;
using Godot;

namespace ChronicleLands;

/// <summary>
/// City and general names drawn in screen space, so text stays crisp at any zoom.
/// Lives on its own CanvasLayer between the map and the HUD.
/// </summary>
public partial class LabelLayer : Node2D
{
    public Camera2D Cam { get; set; } = null!;
    public MapView Map { get; set; } = null!;
    public UnitLayer Units { get; set; } = null!;
    public Font Font { get; set; } = null!;
    public World World { get; set; } = null!;

    static readonly Color Outline = new(0.05f, 0.07f, 0.08f, 0.85f);
    static readonly Color Text = new("f1ecdf");

    Vector2 ToScreen(Vector2 world, Vector2 viewSize) => (world - Cam.GetScreenCenterPosition()) * Cam.Zoom.X + viewSize / 2;

    public override void _Draw()
    {
        if (World == null) return;
        var view = GetViewportRect().Size;
        float zoom = Cam.Zoom.X, s = MapView.TS * zoom;
        float scale = Mathf.Sqrt(s / 5f) * MapView.CitySize;

        foreach (var c in World.Cities)
        {
            if (Units.Settling.Contains(c.Id)) continue;
            bool capital = World.Nations[c.Nation].Capital == c.Id;
            if (!(capital && s >= 3.5f) && s < 10f) continue;
            float half = Mathf.Clamp(1.6f + Mathf.Sqrt((float)c.Pop) / 5f, 2f, 7f) * scale;
            var p = ToScreen(new Vector2((c.X + 0.5f) * MapView.TS, (c.Y + 0.5f) * MapView.TS), view) + new Vector2(0, -half - 5);
            if (p.X < -80 || p.Y < -20 || p.X > view.X + 80 || p.Y > view.Y + 20) continue;
            int size = capital ? 13 : 11;
            DrawStringOutline(Font, p - new Vector2(80, 0), c.Name, HorizontalAlignment.Center, 160, size, 4, Outline);
            DrawString(Font, p - new Vector2(80, 0), c.Name, HorizontalAlignment.Center, 160, size, Text);
        }

        if (s < 16) return;
        float uz = Mathf.Clamp(s * 0.3f, 1.3f, 4f);
        foreach (var a in World.Armies)
        {
            if (a.Dead || a.General < 0) continue;
            var head = new Vector2(Mathf.Lerp(a.PrevX, a.X, Map.Frac) + 0.5f, Mathf.Lerp(a.PrevY, a.Y, Map.Frac) + 0.5f) * MapView.TS;
            var star = ToScreen(head, view) + new Vector2(uz * 1.4f, -uz * 4.5f - uz * 1.8f);
            var p = star + new Vector2(Math.Max(2.5f, uz * 1.1f) + 3, 4);
            string name = World.People[a.General].Name;
            DrawStringOutline(Font, p, name, HorizontalAlignment.Left, -1, 11, 3, Outline);
            DrawString(Font, p, name, HorizontalAlignment.Left, -1, 11, Palette.Gold);
        }
    }
}
