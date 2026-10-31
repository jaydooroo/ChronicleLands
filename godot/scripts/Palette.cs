using Chronicle.Sim;
using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Entities;
using Godot;

namespace ChronicleLands;

/// <summary>The cartographer's-table palette carried over from the web prototype, plus nation colours.</summary>
public static class Palette
{
    public static readonly Color Bg = new("141c21");
    public static readonly Color Panel = new("1a252b");
    public static readonly Color Panel2 = new("213038");
    public static readonly Color Line = new("2f4049");
    public static readonly Color Fg = new("e8e2d2");
    public static readonly Color Muted = new("93a1a3");
    public static readonly Color Accent = new("d4a84a");
    public static readonly Color War = new("e0603f");
    public static readonly Color Peace = new("74b592");
    public static readonly Color Ink = new("10161a");
    public static readonly Color Gold = new("f3d36b");

    public static Color Hsl(double h, double s, double l)
    {
        double k(double n) => (n + h * 12) % 12;
        double a = s * Math.Min(l, 1 - l);
        double f(double n) => l - a * Math.Max(-1, Math.Min(k(n) - 3, Math.Min(9 - k(n), 1)));
        return new Color((float)f(0), (float)f(8), (float)f(4));
    }

    /// <summary>Text and marker colour for a nation.</summary>
    public static Color Of(Nation n) => Hsl(n.Hue / 360, 0.72, 0.62);

    /// <summary>Slightly deeper colour for territory fills.</summary>
    public static Color FillOf(Nation n) => Hsl(n.Hue / 360, 0.72, 0.56);

    public static string Hex(Color c) => c.ToHtml(false);

    public static Color Terrain(World w, int i)
    {
        var c = w.Data.Terrain[w.Terr[i]].Color;
        float sh = w.Shade[i];
        return new Color(Math.Min(1, c[0] * sh / 255f), Math.Min(1, c[1] * sh / 255f), Math.Min(1, c[2] * sh / 255f));
    }

    public static Color ForEvent(EventType t) => t switch
    {
        EventType.WarDeclared or EventType.GreatBattle or EventType.CityCaptured or EventType.GeneralFamous or EventType.Industrialized => War,
        EventType.WarEnded => Peace,
        EventType.EraEntered or EventType.EraFirst or EventType.ResearchStalled or EventType.TechAbsorbed or EventType.VeinExhausted => Accent,
        EventType.NationFell or EventType.Collapse or EventType.GeneralFell => new Color("8a5a9e"),
        EventType.Independence or EventType.Revolution or EventType.ClansScatter => new Color("c77d3a"),
        EventType.KhanRises or EventType.ClanJoined => new Color("5fb3a1"),
        EventType.GodBless or EventType.GodFamine or EventType.GodPlague or EventType.GodSage or EventType.GodDiscord
            or EventType.GodPeace or EventType.GodNewTribe or EventType.WorldCreated => new Color("7fa7d6"),
        _ => Line,
    };
}
