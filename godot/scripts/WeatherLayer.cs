using Godot;

namespace ChronicleLands;

/// <summary>
/// Seasons and weather, purely for atmosphere: nothing here touches the simulation. The seasons turn on their own
/// slow clock (a year about every 48 seconds while the game runs), because the game's own year passes in a second at
/// normal speed. Weather is picked to suit the season every so often: rain, snow, falling leaves or a storm, with
/// cloud shadows drifting over the land. Drawn in screen space between the map and the labels.
/// </summary>
public partial class WeatherLayer : Node2D
{
    public enum Sky { Clear, Rain, Snow, Leaves, Storm }

    const double YearSeconds = 48;

    /// <summary>Where we are in the year, 0 to 1 from the start of January.</summary>
    public double Phase { get; private set; } = 0.3;
    public Sky Weather { get; private set; } = Sky.Clear;
    /// <summary>How strongly the current weather shows, easing in and out.</summary>
    public float Intensity { get; private set; }

    public string SeasonName => Phase switch { < 2 / 12.0 => "겨울", < 5 / 12.0 => "봄", < 8 / 12.0 => "여름", < 11 / 12.0 => "가을", _ => "겨울" };

    public string WeatherName => Intensity < 0.3f ? "맑음" : Weather switch
    {
        Sky.Rain => "비", Sky.Snow => "눈", Sky.Leaves => "낙엽", Sky.Storm => "폭풍우", _ => "맑음",
    };

    /// <summary>Season strengths for the ground shader: each peaks in the middle of its season.</summary>
    public float Spring => Peak(0.37, 2);
    public float Autumn => Peak(0.8, 2);
    public float Snow => Peak(0.04, 1.4) * 0.72f; // the far south keeps its green even in midwinter
    public float Wet => Weather is Sky.Rain or Sky.Storm ? Intensity : 0;

    float Peak(double center, double sharp) => (float)Math.Pow(Math.Max(0, Math.Cos(Mathf.Tau * (Phase - center))), sharp);

    struct Mote { public Vector2 Pos; public float Speed, Seed; }

    readonly Mote[] motes = new Mote[260];
    readonly (Vector2 pos, float r)[] clouds = new (Vector2, float)[6];
    readonly Random rng = new();
    Sky next = Sky.Clear;
    double timer = 6, flashUntil, clock;

    public override void _Ready()
    {
        var size = GetViewportRect().Size;
        for (int i = 0; i < motes.Length; i++)
            motes[i] = new Mote { Pos = new Vector2((float)rng.NextDouble() * size.X, (float)rng.NextDouble() * size.Y), Speed = 0.6f + (float)rng.NextDouble() * 0.8f, Seed = (float)rng.NextDouble() * 10 };
        for (int i = 0; i < clouds.Length; i++)
            clouds[i] = (new Vector2((float)rng.NextDouble() * size.X * 1.4f - size.X * 0.2f, (float)rng.NextDouble() * size.Y), 140 + (float)rng.NextDouble() * 220);
    }

    /// <summary>For screenshots: jump to a point in the year and a kind of weather at full strength.</summary>
    public void Force(double phase, Sky sky)
    {
        Phase = phase;
        Weather = next = sky;
        Intensity = sky == Sky.Clear ? 0 : 1;
        timer = 1e9;
    }

    /// <summary>Moves the seasons and the weather on; <paramref name="running"/> is false while the game is paused.</summary>
    public void Advance(double delta, bool running)
    {
        clock += delta;
        if (running)
        {
            Phase = (Phase + delta / YearSeconds) % 1.0;
            timer -= delta;
            if (timer <= 0) { next = Pick(); timer = 10 + rng.NextDouble() * 14; }
        }
        // Ease out of the old weather before easing into the new one.
        if (next != Weather) { Intensity = Mathf.MoveToward(Intensity, 0, (float)delta * 0.5f); if (Intensity <= 0) Weather = next; }
        else Intensity = Mathf.MoveToward(Intensity, Weather == Sky.Clear ? 0 : 1, (float)delta * 0.4f);

        var size = GetViewportRect().Size;
        for (int i = 0; i < motes.Length; i++)
        {
            ref var m = ref motes[i];
            var vel = Weather switch
            {
                Sky.Rain => new Vector2(-60, 620),
                Sky.Storm => new Vector2(-220, 760),
                Sky.Snow => new Vector2(Mathf.Sin((float)clock * 0.8f + m.Seed) * 25, 55),
                Sky.Leaves => new Vector2(70 + Mathf.Sin((float)clock * 1.3f + m.Seed) * 40, 45 + Mathf.Cos((float)clock * 2f + m.Seed) * 25),
                _ => new Vector2(0, 40),
            };
            m.Pos += vel * m.Speed * (float)delta;
            if (m.Pos.Y > size.Y + 10) m.Pos = new Vector2((float)rng.NextDouble() * (size.X + 200) - 100, -10);
            if (m.Pos.X < -20) m.Pos.X += size.X + 40;
            if (m.Pos.X > size.X + 20) m.Pos.X -= size.X + 40;
        }
        for (int i = 0; i < clouds.Length; i++)
        {
            var (pos, r) = clouds[i];
            pos.X += (float)delta * (Weather == Sky.Storm ? 30 : 9);
            if (pos.X - r > size.X) pos = new Vector2(-r, (float)rng.NextDouble() * size.Y);
            clouds[i] = (pos, r);
        }
        if (Weather == Sky.Storm && Intensity > 0.6f && rng.NextDouble() < delta * 0.12) flashUntil = clock + 0.12;
        QueueRedraw();
    }

    /// <summary>Weather to suit the season: snow in winter, showers in spring, storms in summer, leaves in autumn.</summary>
    Sky Pick()
    {
        double r = rng.NextDouble();
        return SeasonName switch
        {
            "겨울" => r < 0.55 ? Sky.Snow : Sky.Clear,
            "봄" => r < 0.4 ? Sky.Rain : Sky.Clear,
            "여름" => r < 0.15 ? Sky.Storm : r < 0.3 ? Sky.Rain : Sky.Clear,
            _ => r < 0.45 ? Sky.Leaves : r < 0.65 ? Sky.Rain : Sky.Clear,
        };
    }

    public override void _Draw()
    {
        var size = GetViewportRect().Size;
        float cloudy = Weather is Sky.Rain or Sky.Storm or Sky.Snow ? 0.05f + 0.07f * Intensity : 0.03f;
        // Cloud shadows: overlapping rings of very faint shade, so the edges are soft.
        foreach (var (pos, r) in clouds)
            for (int k = 0; k < 3; k++)
                for (int ring = 0; ring < 5; ring++)
                    DrawCircle(pos + new Vector2(k * r * 0.45f - r * 0.45f, (k % 2) * r * 0.12f), r * (0.6f + 0.15f * k) * (1 - ring * 0.16f), new Color(0.05f, 0.07f, 0.1f, cloudy * 0.12f));
        if (Weather is Sky.Rain or Sky.Storm) DrawRect(new Rect2(Vector2.Zero, size), new Color(0.08f, 0.1f, 0.16f, (Weather == Sky.Storm ? 0.16f : 0.08f) * Intensity));

        int count = (int)(motes.Length * Intensity * (Weather == Sky.Leaves ? 0.25f : Weather == Sky.Snow ? 0.7f : 1f));
        for (int i = 0; i < count; i++)
        {
            var m = motes[i];
            switch (Weather)
            {
                case Sky.Rain or Sky.Storm:
                    var dir = Weather == Sky.Storm ? new Vector2(-0.28f, 1) : new Vector2(-0.1f, 1);
                    DrawLine(m.Pos, m.Pos + dir * 12 * m.Speed, new Color(0.75f, 0.82f, 0.95f, 0.35f), 1);
                    break;
                case Sky.Snow:
                    float sz = 2.5f + m.Speed * 2f;
                    DrawRect(new Rect2(m.Pos, new Vector2(sz, sz)), new Color(1, 1, 1, 0.9f));
                    break;
                case Sky.Leaves:
                    var leaf = new Color(m.Seed % 2 < 1 ? "d98a3a" : m.Seed % 3 < 1 ? "c9503a" : "e8b84a");
                    float a = (float)clock * 3 + m.Seed;
                    var w = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 5.5f;
                    DrawColoredPolygon([m.Pos - w, m.Pos + new Vector2(-w.Y, w.X) * 0.45f, m.Pos + w, m.Pos - new Vector2(-w.Y, w.X) * 0.45f], leaf);
                    break;
            }
        }
        if (clock < flashUntil) DrawRect(new Rect2(Vector2.Zero, size), new Color(1, 1, 1, 0.18f));
    }
}
