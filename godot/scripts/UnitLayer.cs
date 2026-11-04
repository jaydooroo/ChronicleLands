using Chronicle.Sim;
using Chronicle.Sim.Entities;
using Godot;

namespace ChronicleLands;

/// <summary>
/// The people of the world, every one a real person from the simulation: walking their errands, working fields and
/// woods, carrying their harvest home. Purely presentational: it reads the world and never writes it.
/// The map draws them, in turn with its buildings, so that a house can hide whoever is behind it.
/// </summary>
public partial class UnitLayer : Node2D
{
    public Camera2D Cam { get; set; } = null!;
    /// <summary>The villager picked in the inspector, ringed on the ground.</summary>
    public Agent? Selected { get; set; }

    World world = null!;
    double animTime;
    /// <summary>Where each person is drawn: eased towards where the simulation has them, so steps between rounds glide.</summary>
    readonly Dictionary<int, Vector2> shown = [];

    public void Bind(World w)
    {
        world = w;
        shown.Clear();
    }

    /// <summary>Moves people towards where they are; <paramref name="ts"/> is game-seconds (real seconds times speed).</summary>
    public void Advance(double ts)
    {
        if (ts <= 0) return;
        animTime += ts;
        float k = 1 - Mathf.Exp(-(float)ts * 6);
        foreach (var a in world.Agents)
        {
            var at = new Vector2(a.X, a.Y);
            shown[a.Id] = shown.TryGetValue(a.Id, out var p) && p.DistanceSquaredTo(at) < 4 ? p.Lerp(at, k) : at;
        }
        if (shown.Count > world.Agents.Count * 2) shown.Clear();
    }

    /// <summary>Living people standing on a tile, for the map tooltip.</summary>
    public int CountAt(int x, int y) => world.Agents.Count(a => !a.Dead && a.Doing != Doing.War && (int)a.X == x && (int)a.Y == y);

    static readonly Color Firewood = new("8a5a32");
    const int WheatBundle = 1, GrainSack = 3, Apples = 8; // cells of the farm produce sheet
    readonly List<(Agent a, Vector2 pos)> visible = [];

    float personPixel;

    public int PeopleCount => visible.Count;

    public float PersonFootY(int i) => visible[i].pos.Y * MapView.TS;

    /// <summary>Lists the villagers in view, back to front, for the map to draw.</summary>
    public void BeginPeople(float zoom)
    {
        visible.Clear();
        if (world == null || MapView.TS * zoom < 6) return; // too far out to tell one person from another
        personPixel = MapView.PersonPixel(zoom);
        var view = GetViewportRect();
        var tl = Cam.GetScreenCenterPosition() - view.Size / 2 / zoom;
        var area = new Rect2(tl, view.Size / zoom).Grow(16 / zoom);
        foreach (var a in world.Agents)
        {
            if (a.Dead || a.Doing == Doing.War) continue; // soldiers are drawn by the battle layer
            var pos = shown.GetValueOrDefault(a.Id, new Vector2(a.X, a.Y));
            if (area.HasPoint(pos * MapView.TS)) visible.Add((a, pos));
        }
        visible.Sort((l, r) => l.pos.Y.CompareTo(r.pos.Y));
    }

    /// <summary>
    /// One villager: walking where they are going, swinging hoe or axe at work, children smaller,
    /// and whatever they carry home on their shoulder.
    /// </summary>
    public void DrawPerson(CanvasItem canvas, int i)
    {
        var (a, pos) = visible[i];
        float q = personPixel;
        var p = pos * MapView.TS;
        {
            var n = world.Nations[a.Nation];
            bool moving = a.PathAt < a.Path.Count;
            bool working = a.Timer > 0 && a.Doing is Doing.Farm or Doing.Chop or Doing.Build or Doing.Gather or Doing.Fish;
            int frame = moving ? Sprites.WalkFrame(animTime, a.Id) : working ? Sprites.ActFrame(animTime * 0.6, a.Id) : 1;
            bool left = moving ? a.Path[a.PathAt] % World.W + 0.5f < pos.X - 0.05f : (a.Id & 1) == 1;
            float scale = world.AgeOf(a) < World.AdultAge ? q * 0.7f : q;
            // Raiders go armed, in their people's war gear.
            var person = a.RaidId >= 0 ? Sprites.Person(a.Race, Role.Soldier, frame, n.GearTier) : Sprites.Person(a.Race, Role.Villager, frame);
            if (a == Selected) canvas.DrawArc(p, MapView.TS * 0.32f, 0, Mathf.Tau, 24, new Color(1, 0.95f, 0.6f, 0.9f), q);
            Sprites.Draw(canvas, person, p, scale, Palette.Of(n), flip: left);
            if (a.Sick > 0) canvas.DrawCircle(p - new Vector2(0, person.Height * scale + q * 2), q * 1.2f, new Color("8fbf3a")); // a sickly green mark
            if (a.CarryKind != 0)
            {
                float h = person.Height * scale;
                if (a.CarryKind == 1)
                {
                    float size = scale * 7;
                    Sprites.DrawProduce(canvas, a.Job switch { Job.Farmer => WheatBundle, Job.Gatherer => Apples, _ => GrainSack },
                        new Rect2(p.X - size / 2, p.Y - h - size * 0.7f, size, size));
                }
                else canvas.DrawRect(new Rect2(p.X - scale * 3, p.Y - h - scale * 2.5f, scale * 6, scale * 2.5f), Firewood);
            }
        }
    }
}
