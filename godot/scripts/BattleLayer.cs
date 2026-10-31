using Chronicle.Sim;
using Chronicle.Sim.Chronicle;
using Godot;

namespace ChronicleLands;

/// <summary>
/// What a fight leaves behind on screen: soldiers toppling where they were killed, arrows arcing onto besieged cities,
/// and "격파!" rising over an army that breaks. The fighting itself is the simulation's soldiers, drawn by the map.
/// Runs on real time so the effects play out the same at any game speed.
/// </summary>
public partial class BattleLayer : Node2D
{
    sealed record Arrow(Vector2 From, Vector2 To, double Start, float Flight);

    /// <summary>One soldier killed: it topples, lies a moment and fades.</summary>
    sealed record Faller(Vector2 Pos, int Nation, int Race, int Tier, double Start, bool Left);

    sealed record Rout(Vector2 Pos, int Winner, double Start);

    /// <summary>A soldier rising a rank: its new title floats up from it.</summary>
    sealed record Promotion(Vector2 Pos, int Rank, double Start);

    /// <summary>A lightning strike: a jagged bolt from the sky, a flash, a scorch mark.</summary>
    sealed record Bolt(Vector2 Pos, Vector2[] Path, double Start);

    const int MaxFallers = 400;
    public Camera2D Cam { get; set; } = null!;
    public World World { get; set; } = null!;

    /// <summary>"격파!" text rising over a won battle, drawn crisply by the label layer.</summary>
    public readonly record struct Floater(Vector2 Pos, string Text, Color Color, float Alpha);

    public IEnumerable<Floater> Floaters => routs.Select(r =>
    {
        float t = (float)(now - r.Start);
        float alpha = Mathf.Clamp(1 - (t - 1.4f) / 0.8f, 0, 1);
        return new Floater(r.Pos - new Vector2(0, MapView.TS * (1.4f + t * 0.5f)), "격파!", Palette.Of(World.Nations[r.Winner]).Lightened(0.35f), alpha);
    }).Concat(promotions.Select(p =>
    {
        float t = (float)(now - p.Start);
        float alpha = Mathf.Clamp(1 - (t - 1.0f) / 0.6f, 0, 1);
        return new Floater(p.Pos - new Vector2(0, MapView.TS * (0.6f + t * 0.4f)), Hud.RankName(p.Rank) + "!", p.Rank == 3 ? Palette.Gold : new Color("e2e6ea"), alpha);
    })).Where(f => f.Alpha > 0);

    readonly List<Arrow> arrows = [];
    readonly List<Faller> fallers = [];
    readonly List<Rout> routs = [];
    readonly List<Bolt> bolts = [];
    readonly List<Promotion> promotions = [];
    readonly Dictionary<int, double> lastVolley = [];
    readonly Random rng = new();
    double now;

    public void Clear()
    {
        arrows.Clear();
        fallers.Clear();
        routs.Clear();
        bolts.Clear();
        promotions.Clear();
        lastVolley.Clear();
    }

    static Vector2 Tile(float x, float y) => new((x + 0.5f) * MapView.TS, (y + 0.5f) * MapView.TS);

    public void OnCue(VisualCue cue)
    {
        switch (cue.Kind)
        {
            case CueKind.Death when cue.NationA >= 0 && fallers.Count < MaxFallers:
                fallers.Add(new Faller(new Vector2(cue.Fx, cue.Fy) * MapView.TS, cue.NationA, World.Nations[cue.NationA].Race, World.Nations[cue.NationA].GearTier, now, cue.FacesLeft));
                break;
            case CueKind.Battle when cue.NationA >= 0:
                routs.Add(new Rout(new Vector2(cue.Fx, cue.Fy) * MapView.TS, cue.NationA, now));
                break;
            case CueKind.Promoted when promotions.Count < 40:
                promotions.Add(new Promotion(new Vector2(cue.Fx, cue.Fy) * MapView.TS, (int)cue.Size, now));
                break;
            case CueKind.Lightning:
            {
                var at = Tile(cue.X, cue.Y);
                var path = new Vector2[9];
                for (int k = 0; k < path.Length; k++)
                {
                    float t = k / (float)(path.Length - 1);
                    path[k] = at + new Vector2(k == path.Length - 1 ? 0 : ((float)rng.NextDouble() - 0.5f) * MapView.TS * 1.2f, -(1 - t) * MapView.TS * 9);
                }
                bolts.Add(new Bolt(at, path, now));
                break;
            }
            case CueKind.Siege when cue.NationA >= 0:
                SpawnVolley(cue);
                break;
        }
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
    }

    public void Advance(double realDelta)
    {
        now += realDelta;
        arrows.RemoveAll(a => now - a.Start > a.Flight);
        fallers.RemoveAll(f => now - f.Start > 3);
        routs.RemoveAll(r => now - r.Start > 2.4);
        bolts.RemoveAll(b => now - b.Start > 3);
        promotions.RemoveAll(p => now - p.Start > 1.6);
    }

    public override void _Draw()
    {
        if (World == null) return;
        float zoom = Cam.Zoom.X, px = 1f / zoom;
        float q = MapView.PersonPixel(zoom);

        foreach (var f in fallers)
        {
            float t = (float)(now - f.Start);
            var color = Palette.Of(World.Nations[f.Nation]);
            // Topples backwards over a quarter second, then lies greyed out and fades.
            float tip = Mathf.Clamp(t / 0.25f, 0, 1), fade = Mathf.Clamp(1 - (t - 2.4f) / 0.6f, 0, 1);
            if (tip >= 1) DrawCircle(f.Pos + new Vector2(0, q), q * 2.2f, new Color(0.35f, 0.08f, 0.06f, 0.45f * fade));
            // Mirroring goes into the transform: Sprites.Draw's own flip would replace the rotation.
            DrawSetTransform(f.Pos, (f.Left ? 1 : -1) * tip * Mathf.Pi / 2, new Vector2(f.Left ? -1 : 1, 1));
            Sprites.Draw(this, Sprites.Person(f.Race, Role.Soldier, 1, f.Tier), Vector2.Zero, q, color.Darkened(0.5f * tip), (1 - 0.25f * tip) * fade);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        foreach (var b in bolts)
        {
            float t = (float)(now - b.Start);
            float scorch = Mathf.Clamp(1 - (t - 2) / 1, 0, 1);
            DrawCircle(b.Pos + new Vector2(0, MapView.TS * 0.2f), MapView.TS * 0.9f, new Color(0.1f, 0.08f, 0.06f, 0.4f * scorch));
            if (t > 0.45f) continue;
            // The bolt flickers twice; a wide glow, then the white core.
            float on = t < 0.12f || (t > 0.2f && t < 0.32f) ? 1 : 0.25f;
            DrawPolyline(b.Path, new Color(0.75f, 0.85f, 1f, 0.5f * on), Math.Max(3 * px, MapView.TS * 0.3f));
            DrawPolyline(b.Path, new Color(1f, 1f, 0.92f, on), Math.Max(1.5f * px, MapView.TS * 0.1f));
            DrawCircle(b.Pos, MapView.TS * (0.6f + t * 4), new Color(1f, 1f, 0.85f, 0.5f * (1 - t / 0.45f)));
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
