using Chronicle.Sim;
using Chronicle.Sim.Entities;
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
    public BattleLayer Battles { get; set; } = null!;

    static readonly Color Outline = new(0.05f, 0.07f, 0.08f, 0.85f);
    static readonly Color Text = new("f1ecdf");

    Vector2 ToScreen(Vector2 world, Vector2 viewSize) => (world - Cam.GetScreenCenterPosition()) * Cam.Zoom.X + viewSize / 2;

    public override void _Draw()
    {
        if (World == null) return;
        var view = GetViewportRect().Size;
        float zoom = Cam.Zoom.X, s = MapView.TS * zoom;

        foreach (var c in World.Cities)
        {
            if (Units.Settling.Contains(c.Id)) continue;
            bool capital = World.Nations[c.Nation].Capital == c.Id;
            if (!(capital && s >= 3.5f) && s < 10f) continue;
            var rect = Map.CityRect(c, zoom);
            var p = ToScreen(new Vector2(rect.GetCenter().X, rect.Position.Y), view) + new Vector2(0, -3);
            if (p.X < -80 || p.Y < -20 || p.X > view.X + 80 || p.Y > view.Y + 20) continue;
            int size = capital ? 13 : 11;
            DrawStringOutline(Font, p - new Vector2(80, 0), c.Name, HorizontalAlignment.Center, 160, size, 4, Outline);
            DrawString(Font, p - new Vector2(80, 0), c.Name, HorizontalAlignment.Center, 160, size, Text);
            if (World.Tick - c.SiegeTick <= 2 && c.Garrison >= 0)
            {
                // Under siege: how many defenders are left on the walls. The city falls when none remain.
                var below = ToScreen(new Vector2(rect.GetCenter().X, rect.End.Y), view) + new Vector2(0, 14);
                double share = c.Garrison / Math.Max(1, World.GarrisonCap(c));
                var col = share > 0.6 ? new Color("8fc3e8") : share > 0.3 ? new Color("e8c45a") : new Color("f0603f");
                string text = $"수비대 {Soldiers(c.Garrison)}";
                DrawStringOutline(Font, below - new Vector2(80, 0), text, HorizontalAlignment.Center, 160, 12, 4, Outline);
                DrawString(Font, below - new Vector2(80, 0), text, HorizontalAlignment.Center, 160, 12, col);
            }
        }

        foreach (var f in Battles.Floaters)
        {
            var p = ToScreen(f.Pos, view);
            DrawStringOutline(Font, p - new Vector2(60, 0), f.Text, HorizontalAlignment.Center, 120, 15, 5, Outline with { A = 0.85f * f.Alpha });
            DrawString(Font, p - new Vector2(60, 0), f.Text, HorizontalAlignment.Center, 120, 15, f.Color with { A = f.Alpha });
        }

        // Each army carries a plaque: how many soldiers and what it is doing, plus its general when zoomed in.
        if (s < 6) return;
        float uz = Mathf.Clamp(s * 0.3f, 1.3f, 4f);
        foreach (var a in World.Armies)
        {
            if (a.Dead) continue;
            var head = new Vector2(Mathf.Lerp(a.PrevX, a.X, Map.Frac) + 0.5f, Mathf.Lerp(a.PrevY, a.Y, Map.Frac) + 0.5f) * MapView.TS;
            var top = ToScreen(head, view) + new Vector2(0, -uz * 4.5f - 6);
            if (top.X < -80 || top.Y < -20 || top.X > view.X + 80 || top.Y > view.Y + 20) continue;
            var (state, color) = a.State switch
            {
                ArmyState.Siege => ("공성", new Color("f08a4b")),
                ArmyState.Retreat => ("퇴각", new Color("b0aca0")),
                ArmyState.Return => ("귀환", new Color("74b592")),
                ArmyState.Muster => ("집결", new Color("e8c45a")),
                ArmyState.Defend => (World.Tick - a.EngagedTick <= 1 ? "방어전" : "방어", new Color("8fc3e8")),
                _ => ("행군", Palette.Of(World.Nations[a.Nation])),
            };
            string plaque = $"{Soldiers(a.Str)} · {state}";
            DrawStringOutline(Font, top - new Vector2(70, 0), plaque, HorizontalAlignment.Center, 140, 11, 4, Outline);
            DrawString(Font, top - new Vector2(70, 0), plaque, HorizontalAlignment.Center, 140, 11, color);
            if (a.General >= 0 && s >= 16)
            {
                string name = "장군 " + World.People[a.General].Name;
                DrawStringOutline(Font, top - new Vector2(70, 13), name, HorizontalAlignment.Center, 140, 11, 3, Outline);
                DrawString(Font, top - new Vector2(70, 13), name, HorizontalAlignment.Center, 140, 11, Palette.Gold);
            }
        }
    }

    /// <summary>Army strength as a head count: "860명", "1.2천", "3.4만".</summary>
    public static string Soldiers(double str)
    {
        double men = str * 10;
        return men >= 10000 ? $"{men / 10000:0.#}만" : men >= 1000 ? $"{men / 1000:0.#}천" : $"{men:0}명";
    }
}
