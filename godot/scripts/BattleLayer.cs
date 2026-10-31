using Chronicle.Sim;
using Chronicle.Sim.Chronicle;
using Godot;

namespace ChronicleLands;

/// <summary>
/// Short staged fights for battle cues (two lines close, clash, the losers fall) and arrows arcing onto besieged cities.
/// Runs on real time so a skirmish plays out the same at any game speed.
/// </summary>
public partial class BattleLayer : Node2D
{
    sealed class Fighter
    {
        public int Nation, Race;
        /// <summary>-1 for the winners' line, +1 for the losers'.</summary>
        public float Side;
        /// <summary>Position along the line, in slots from its middle.</summary>
        public float Slot;
        public bool Loser;
        public float FallAt;
        public float Seed;
    }

    sealed class Skirmish
    {
        public List<Fighter> Fighters = [];
        public Vector2 Center, Axis, Across;
        public double Start;
    }

    sealed record Arrow(Vector2 From, Vector2 To, double Start, float Flight);

    /// <summary>One soldier killed at a siege: strikes, topples, lies a moment and fades.</summary>
    sealed record Faller(Vector2 Pos, int Nation, int Race, double Start, bool Left);

    const int MaxSkirmishes = 30;
    public Camera2D Cam { get; set; } = null!;
    public World World { get; set; } = null!;

    /// <summary>"격파!" text rising over a won battle, drawn crisply by the label layer.</summary>
    public readonly record struct Floater(Vector2 Pos, string Text, Color Color, float Alpha);

    public IEnumerable<Floater> Floaters => skirmishes.Select(s =>
    {
        float t = (float)(now - s.Start);
        var winner = s.Fighters[0];
        float alpha = t < 0.6f ? 0 : Mathf.Clamp(1 - (t - 1.6f) / 0.8f, 0, 1);
        return new Floater(s.Center - new Vector2(0, MapView.TS * (1.6f + Math.Max(0, t - 0.6f) * 0.5f)), "격파!", Palette.Of(World.Nations[winner.Nation]).Lightened(0.35f), alpha);
    }).Where(f => f.Alpha > 0);

    readonly List<Skirmish> skirmishes = [];
    readonly List<Arrow> arrows = [];
    readonly List<Faller> fallers = [];
    const int MaxFallers = 240;
    readonly Dictionary<int, double> lastVolley = [];
    readonly Random rng = new();
    double now;

    public void Clear()
    {
        skirmishes.Clear();
        arrows.Clear();
        fallers.Clear();
        lastVolley.Clear();
    }

    static Vector2 Tile(float x, float y) => new((x + 0.5f) * MapView.TS, (y + 0.5f) * MapView.TS);

    public void OnCue(VisualCue cue)
    {
        if (cue.Kind == CueKind.Battle && cue.NationA >= 0 && skirmishes.Count < MaxSkirmishes) SpawnSkirmish(cue);
        else if (cue.Kind == CueKind.Siege && cue.NationA >= 0) SpawnVolley(cue);
    }

    /// <summary>How many figures to show falling for a month's losses: about one per 4 strength (40 men), rounded at random.</summary>
    int Deaths(double loss)
    {
        double d = loss / 4;
        return (int)d + (rng.NextDouble() < d - (int)d ? 1 : 0);
    }

    void SpawnSkirmish(VisualCue cue)
    {
        int perSide = Mathf.Clamp(2 + (int)(cue.Size / 80), 2, 5);
        // Each side loses as many figures as it lost men this month; the side that came off worse always loses someone.
        int winnerFalls = Math.Min(perSide - 1, Deaths(cue.LossA)), loserFalls = Mathf.Clamp(Deaths(cue.LossB), 1, perSide);
        // Lines face each other across a mostly horizontal axis so the figures stay readable.
        float angle = (float)((rng.NextDouble() - 0.5) * 0.8) + (rng.NextDouble() < 0.5 ? 0 : Mathf.Pi);
        var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        var s = new Skirmish { Center = Tile(cue.X, cue.Y), Axis = axis, Across = new Vector2(-axis.Y, axis.X), Start = now };
        for (int side = 0; side < 2; side++)
        {
            int nation = side == 0 ? cue.NationA : cue.NationB;
            for (int k = 0; k < perSide; k++)
                s.Fighters.Add(new Fighter
                {
                    Nation = nation, Race = World.Nations[nation].Race, Loser = k < (side == 1 ? loserFalls : winnerFalls), Side = side == 0 ? -1 : 1,
                    Slot = k - (perSide - 1) / 2f,
                    FallAt = 0.8f + (float)rng.NextDouble() * 0.6f,
                    Seed = (float)rng.NextDouble() * 10,
                });
        }
        skirmishes.Add(s);
    }

    void SpawnVolley(VisualCue cue)
    {
        if (lastVolley.TryGetValue(cue.CityId, out double t) && now - t < 0.35) return;
        lastVolley[cue.CityId] = now;
        var target = Tile(cue.X, cue.Y);
        float baseAngle = (float)(rng.NextDouble() * Mathf.Tau);
        for (int k = 0; k < 3; k++)
        {
            float a = baseAngle + (k - 1) * 0.35f;
            var from = target + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 2.2f * MapView.TS;
            var to = target + new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 0.6f * MapView.TS;
            arrows.Add(new Arrow(from, to, now + k * 0.08, 0.7f));
        }
        if (cue.CityId < 0) return;
        // Besiegers fall below the walls, defenders on them, one figure per few dozen men lost.
        int attackers = Math.Min(3, Deaths(cue.LossA)), defenders = Math.Min(3, Deaths(cue.LossB));
        for (int k = 0; k < attackers + defenders && fallers.Count < MaxFallers; k++)
        {
            bool attacker = k < attackers;
            int nation = attacker ? cue.NationA : cue.NationB;
            float ang = (float)(rng.NextDouble() * Mathf.Tau);
            var off = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) * 0.6f + 0.25f) * MapView.TS * (attacker ? 1.35f : 0.85f);
            fallers.Add(new Faller(target + off, nation, World.Nations[nation].Race, now + rng.NextDouble() * 0.4, attacker ? off.X > 0 : off.X < 0));
        }
    }

    public void Advance(double realDelta)
    {
        now += realDelta;
        skirmishes.RemoveAll(s => now - s.Start > 2.6);
        arrows.RemoveAll(a => now - a.Start > a.Flight);
        fallers.RemoveAll(f => now - f.Start > 3);
    }

    public override void _Draw()
    {
        if (World == null) return;
        float zoom = Cam.Zoom.X, px = 1f / zoom;
        float q = MapView.PersonPixel(zoom);

        foreach (var s in skirmishes)
        {
            float t = (float)(now - s.Start);
            if (t is > 0.5f and < 1.7f)
                for (int k = 0; k < 2; k++)
                {
                    float a = k * 2.6f + t * 2;
                    var p = s.Center + new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.5f) * MapView.TS * 0.4f;
                    DrawCircle(p, MapView.TS * 0.16f, new Color(0.78f, 0.68f, 0.5f, 0.14f));
                }

            foreach (var f in s.Fighters)
            {
                int frame = t < 0.5f ? Sprites.WalkFrame(now, (int)f.Seed) : Sprites.ActFrame(now, (int)(f.Seed * 3));
                var person = Sprites.Person(f.Race, Role.Soldier, frame);
                bool faceLeft = f.Side * s.Axis.X > 0; // each line faces the other
                // Spacing follows the sprite size at the current zoom so figures never pile into one blob.
                float width = person.Width * q;
                float spread = Math.Max(0.32f * MapView.TS, width * 1.15f);
                var lineOffset = s.Across * f.Slot * spread;
                var from = s.Center + s.Axis * f.Side * (1.4f * MapView.TS + width) + lineOffset;
                var to = s.Center + s.Axis * f.Side * (0.2f * MapView.TS + width * 0.55f) + lineOffset;
                float approach = Mathf.Clamp(t / 0.5f, 0, 1);
                var pos = from.Lerp(to, approach);
                var color = Palette.Of(World.Nations[f.Nation]);
                bool fallen = f.Loser && t > f.FallAt;
                float fade = f.Loser ? Mathf.Clamp(1 - (t - 2.0f) / 0.6f, 0, 1) : Mathf.Clamp(1 - (t - 1.8f) / 0.6f, 0, 1);
                if (fade <= 0) continue;

                if (fallen)
                {
                    // Lying on the ground, greyed out.
                    DrawSetTransform(pos, faceLeft ? -Mathf.Pi / 2 : Mathf.Pi / 2, Vector2.One);
                    Sprites.Draw(this, Sprites.Person(f.Race, Role.Soldier), Vector2.Zero, q, color.Darkened(0.5f), 0.75f * fade);
                    DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                    continue;
                }
                if (t > 0.5f) pos += new Vector2(Mathf.Sin(t * 13 + f.Seed), 0) * q * 0.8f;
                Sprites.Draw(this, person, pos, q, color, fade, faceLeft);
                // A spark where blades meet on the strike frame.
                if (frame == Sprites.Strike && t is > 0.5f and < 1.7f && ((int)(now * 10 + f.Seed) % 3 == 0))
                    DrawCircle(pos + new Vector2((faceLeft ? -1 : 1) * width * 0.55f, -person.Height * q * 0.5f), q * 1.3f, new Color(1f, 0.95f, 0.7f, 0.85f * fade));
            }
        }

        foreach (var f in fallers)
        {
            float t = (float)(now - f.Start);
            if (t < 0) continue;
            var color = Palette.Of(World.Nations[f.Nation]);
            if (t < 0.35f)
            {
                Sprites.Draw(this, Sprites.Person(f.Race, Role.Soldier, Sprites.ActFrame(now, f.Nation)), f.Pos, q, color, 1, f.Left);
                continue;
            }
            // Topples backwards over a quarter second, then lies greyed out and fades.
            float tip = Mathf.Clamp((t - 0.35f) / 0.25f, 0, 1), fade = Mathf.Clamp(1 - (t - 2.4f) / 0.6f, 0, 1);
            if (tip >= 1) DrawCircle(f.Pos + new Vector2(0, q), q * 2.2f, new Color(0.35f, 0.08f, 0.06f, 0.45f * fade));
            // Mirroring goes into the transform: Sprites.Draw's own flip would replace the rotation.
            DrawSetTransform(f.Pos, (f.Left ? 1 : -1) * tip * Mathf.Pi / 2, new Vector2(f.Left ? -1 : 1, 1));
            Sprites.Draw(this, Sprites.Person(f.Race, Role.Soldier), Vector2.Zero, q, color.Darkened(0.5f * tip), (1 - 0.25f * tip) * fade);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        foreach (var a in arrows)
        {
            float t = (float)((now - a.Start) / a.Flight);
            if (t < 0) continue;
            float lift = 4 * t * (1 - t) * MapView.TS * 0.9f;
            var p = a.From.Lerp(a.To, t) - new Vector2(0, lift);
            float t2 = Math.Min(1, t + 0.05f);
            var p2 = a.From.Lerp(a.To, t2) - new Vector2(0, 4 * t2 * (1 - t2) * MapView.TS * 0.9f);
            var dir = (p2 - p).Normalized();
            DrawLine(p - dir * MapView.TS * 0.28f, p, new Color("e8e2d2"), Math.Max(px, MapView.TS * 0.06f));
        }
    }
}
