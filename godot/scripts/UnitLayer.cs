using Chronicle.Sim;
using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;
using Godot;

namespace ChronicleLands;

/// <summary>
/// Farmers, traders and settlers that make the numbers visible. Purely presentational: it reads the world,
/// never writes it, and uses its own random generator so the simulation stays deterministic.
/// </summary>
public partial class UnitLayer : Node2D
{
    enum Kind { Farmer, Trader, Settler }
    enum Phase { Go, Back, Work, Trade, Rest }

    sealed class Unit
    {
        public int Id;
        public Kind Kind;
        public int Nation, Home, Partner = -1, City = -1;
        public List<Vector2> Points = [];
        public int Index;
        public Vector2 Pos;
        public Phase Phase;
        public float Timer;
        public bool Dead;
    }

    const int MaxUnits = 1800;
    static readonly Dictionary<Kind, float> Speed = new() { [Kind.Farmer] = 1.2f, [Kind.Trader] = 1.6f, [Kind.Settler] = 2f };

    public Camera2D Cam { get; set; } = null!;
    /// <summary>Cities whose settlers are still on the road; the map draws them as outlines.</summary>
    public HashSet<int> Settling { get; } = [];
    public int Count => units.Count;

    World world = null!;
    readonly List<Unit> units = [];
    readonly Dictionary<(int, int), List<Vector2>?> routes = [];
    readonly Random rng = new();
    readonly int[] prev = new int[World.N], queue = new int[World.N];
    int nextId;
    double animTime;

    public void Bind(World w)
    {
        world = w;
        units.Clear();
        routes.Clear();
        Settling.Clear();
        Sync();
    }

    public void OnCue(VisualCue cue)
    {
        if (cue.Kind != CueKind.Settled) return;
        var src = world.CityById(cue.FromCityId);
        var city = world.CityById(cue.CityId);
        if (src == null || city == null) return;
        var path = Path(src.X, src.Y, city.X, city.Y, world.Nations[city.Nation].Era) ?? [Center(src.X, src.Y), Center(city.X, city.Y)];
        Settling.Add(city.Id);
        units.Add(new Unit { Id = nextId++, Kind = Kind.Settler, Nation = city.Nation, Home = src.Id, City = city.Id, Points = path, Pos = path[0] });
    }

    static Vector2 Center(int x, int y) => new(x + 0.5f, y + 0.5f);

    List<Vector2>? Path(int sx, int sy, int gx, int gy, int era)
    {
        int start = World.Idx(sx, sy), goal = World.Idx(gx, gy);
        Array.Fill(prev, -1);
        int qh = 0, qt = 0;
        queue[qt++] = start;
        prev[start] = start;
        while (qh < qt && qt < 8000)
        {
            int i = queue[qh++];
            if (i == goal)
            {
                var pts = new List<Vector2>();
                for (int k = i; k != start; k = prev[k]) pts.Add(Center(k % World.W, k / World.W));
                pts.Add(Center(sx, sy));
                pts.Reverse();
                return pts;
            }
            int x = i % World.W, y = i / World.W;
            if (x > 0) Visit(i - 1, i);
            if (x < World.W - 1) Visit(i + 1, i);
            if (y > 0) Visit(i - World.W, i);
            if (y < World.H - 1) Visit(i + World.W, i);
        }
        return null;

        void Visit(int j, int from)
        {
            if (prev[j] != -1) return;
            int t = world.Terr[j];
            bool ok = j == goal || t >= (int)Terrain.Sand || (t == (int)Terrain.Shallow && era >= 3) || (t == (int)Terrain.Deep && era >= 5);
            if (!ok) return;
            prev[j] = from;
            queue[qt++] = j;
        }
    }

    bool TradeOk(City c, City p)
    {
        if (c.Nation == p.Nation) return true;
        if (world.AtWar(c.Nation, p.Nation)) return false;
        return world.GetRelation(world.Nations[c.Nation], world.Nations[p.Nation]) > 0;
    }

    City? PickPartner(City c)
    {
        City? best = null;
        double bestScore = double.MaxValue;
        foreach (var p in world.Cities)
        {
            if (p == c || Settling.Contains(p.Id)) continue;
            double d = Math.Sqrt((c.X - p.X) * (c.X - p.X) + (c.Y - p.Y) * (c.Y - p.Y));
            if (d > 24 || d < 3) continue;
            bool foreign = p.Nation != c.Nation;
            if (foreign && !(TradeOk(c, p) && world.GetRelation(world.Nations[c.Nation], world.Nations[p.Nation]) > 15)) continue;
            double score = d - (foreign ? 8 : 0) + rng.NextDouble() * 6;
            if (score < bestScore) { bestScore = score; best = p; }
        }
        return best;
    }

    Vector2? PickField(City c)
    {
        for (int k = 0; k < 8; k++)
        {
            int x = c.X + rng.Next(-3, 4), y = c.Y + rng.Next(-3, 4);
            if (!World.InBounds(x, y) || (x == c.X && y == c.Y)) continue;
            int i = World.Idx(x, y);
            if (world.Owner[i] == c.Nation && world.Terr[i] >= (int)Terrain.Sand && world.Fert((Terrain)world.Terr[i]) > 0.1)
                return new Vector2(x + 0.2f + (float)rng.NextDouble() * 0.6f, y + 0.2f + (float)rng.NextDouble() * 0.6f);
        }
        return null;
    }

    /// <summary>Drops units whose home changed hands and tops each city up to its share of farmers and traders.</summary>
    public void Sync()
    {
        var farmers = new Dictionary<int, int>();
        var traders = new Dictionary<int, int>();
        foreach (var u in units)
        {
            if (u.Dead) continue;
            if (u.Kind == Kind.Settler)
            {
                if (world.CityById(u.City) == null) { u.Dead = true; Settling.Remove(u.City); }
                continue;
            }
            var home = world.CityById(u.Home);
            if (home == null || home.Nation != u.Nation) { u.Dead = true; continue; }
            if (u.Kind == Kind.Farmer) { farmers[home.Id] = farmers.GetValueOrDefault(home.Id) + 1; continue; }
            var partner = world.CityById(u.Partner);
            if (partner == null || !TradeOk(home, partner)) { u.Dead = true; continue; }
            traders[home.Id] = traders.GetValueOrDefault(home.Id) + 1;
        }
        units.RemoveAll(u => u.Dead);

        int budget = MaxUnits - units.Count;
        foreach (var c in world.Cities)
        {
            if (budget <= 0) break;
            if (Settling.Contains(c.Id)) continue;
            int wantFarmers = Mathf.Clamp((int)Math.Round(c.Pop / 70), 1, 5);
            for (int k = farmers.GetValueOrDefault(c.Id); k < wantFarmers && budget > 0; k++, budget--)
                units.Add(new Unit { Id = nextId++, Kind = Kind.Farmer, Nation = c.Nation, Home = c.Id, Points = [Center(c.X, c.Y)], Pos = Center(c.X, c.Y), Phase = Phase.Rest, Timer = (float)rng.NextDouble() * 2 });

            int wantTraders = c.Pop >= 300 ? 2 : c.Pop >= 90 ? 1 : 0;
            for (int k = traders.GetValueOrDefault(c.Id); k < wantTraders && budget > 0; k++, budget--)
            {
                var p = PickPartner(c);
                if (p == null) break;
                if (!routes.TryGetValue((c.Id, p.Id), out var route))
                    routes[(c.Id, p.Id)] = route = Path(c.X, c.Y, p.X, p.Y, world.Nations[c.Nation].Era);
                if (route == null || route.Count > 70) break;
                units.Add(new Unit { Id = nextId++, Kind = Kind.Trader, Nation = c.Nation, Home = c.Id, Partner = p.Id, Points = [.. route], Pos = route[0] });
            }
        }
    }

    /// <summary>Moves units; <paramref name="ts"/> is game-seconds (real seconds times speed).</summary>
    public void Advance(double ts)
    {
        if (ts <= 0) return;
        animTime += ts;
        foreach (var u in units)
        {
            if (u.Dead) continue;
            if (u.Phase is Phase.Rest or Phase.Work or Phase.Trade)
            {
                u.Timer -= (float)ts;
                if (u.Timer > 0) continue;
                if (u.Kind == Kind.Farmer)
                {
                    if (u.Phase == Phase.Work) { u.Points.Reverse(); u.Index = 0; u.Phase = Phase.Back; }
                    else
                    {
                        var home = world.CityById(u.Home);
                        var field = home == null ? null : PickField(home);
                        if (field == null) { u.Timer = 1; continue; }
                        u.Points = [Center(home!.X, home.Y), field.Value];
                        u.Index = 0;
                        u.Phase = Phase.Go;
                    }
                }
                else if (u.Kind == Kind.Trader)
                {
                    u.Points.Reverse();
                    u.Index = 0;
                    u.Phase = u.Phase == Phase.Trade ? Phase.Back : Phase.Go;
                }
                continue;
            }

            float remaining = Speed[u.Kind] * (float)ts;
            while (remaining > 0 && u.Index < u.Points.Count - 1)
            {
                var target = u.Points[u.Index + 1];
                float d = u.Pos.DistanceTo(target);
                if (d <= remaining) { u.Pos = target; u.Index++; remaining -= d; }
                else { u.Pos += (target - u.Pos) / d * remaining; remaining = 0; }
            }
            if (u.Index < u.Points.Count - 1) continue;

            switch (u.Kind)
            {
                case Kind.Settler:
                    Settling.Remove(u.City);
                    u.Dead = true;
                    break;
                case Kind.Farmer:
                    if (u.Phase == Phase.Go) { u.Phase = Phase.Work; u.Timer = 1.5f + (float)rng.NextDouble() * 2; }
                    else { u.Phase = Phase.Rest; u.Timer = 0.4f + (float)rng.NextDouble(); }
                    break;
                default:
                    if (u.Phase == Phase.Go) { u.Phase = Phase.Trade; u.Timer = 0.8f; }
                    else { u.Phase = Phase.Rest; u.Timer = 1 + (float)rng.NextDouble(); }
                    break;
            }
        }
        units.RemoveAll(u => u.Dead);
    }

    public (int farmers, int traders, int settlers) CountAt(int x, int y)
    {
        int f = 0, t = 0, s = 0;
        foreach (var u in units)
        {
            if ((int)u.Pos.X != x || (int)u.Pos.Y != y) continue;
            if (u.Kind == Kind.Farmer) f++; else if (u.Kind == Kind.Trader) t++; else s++;
        }
        return (f, t, s);
    }

    public override void _Draw()
    {
        if (world == null) return;
        float zoom = Cam.Zoom.X, px = 1f / zoom, s = MapView.TS * zoom;
        float z = Mathf.Clamp(s * 0.3f, 1.3f, 4f) * px;
        var view = GetViewportRect();
        var tl = Cam.GetScreenCenterPosition() - view.Size / 2 / zoom;
        var area = new Rect2(tl, view.Size / zoom).Grow(16 * px);

        foreach (var u in units)
        {
            var p = u.Pos * MapView.TS;
            if (!area.HasPoint(p)) continue;
            var col = Palette.Of(world.Nations[u.Nation]);
            bool moving = u.Phase is Phase.Go or Phase.Back;
            float bob = moving ? Math.Abs(Mathf.Sin((float)(animTime * 9 + u.Id))) * z * 0.5f : 0;
            if (world.Terr[World.Idx(Math.Clamp((int)u.Pos.X, 0, World.W - 1), Math.Clamp((int)u.Pos.Y, 0, World.H - 1))] <= (int)Terrain.Shallow)
            {
                DrawRect(new Rect2(p.X - z * 1.6f, p.Y - z * 0.3f, z * 3.2f, z * 0.9f), new Color("5e4026"));
                DrawRect(new Rect2(p.X - z * 0.3f, p.Y - z * 1.7f, z * 0.6f, z * 1.4f), col);
                continue;
            }
            switch (u.Kind)
            {
                case Kind.Farmer:
                    DrawRect(new Rect2(p.X - z / 2 - 0.5f * px, p.Y - z * 1.2f - bob - 0.5f * px, z + px, z * 1.4f + px), Palette.Ink);
                    DrawRect(new Rect2(p.X - z / 2, p.Y - z * 1.2f - bob, z, z * 1.4f), col);
                    if (u.Phase == Phase.Work) DrawRect(new Rect2(p.X - z * 0.7f, p.Y - z * 1.55f, z * 1.4f, z * 0.4f), new Color("e9d27a"));
                    break;
                case Kind.Trader:
                    DrawRect(new Rect2(p.X - z * 1.3f - 0.5f * px, p.Y - z * 0.8f - bob - 0.5f * px, z * 2.6f + px, z * 1.2f + px), Palette.Ink);
                    DrawRect(new Rect2(p.X - z * 1.3f, p.Y - z * 0.8f - bob, z * 2.6f, z * 1.2f), new Color("a87a45"));
                    DrawRect(new Rect2(p.X - z * 0.5f, p.Y - z * 1.6f - bob, z, z * 0.8f), col);
                    break;
                default:
                    for (int k = 0; k < 3; k++)
                    {
                        float ox = (k - 1) * z * 1.3f, b = Math.Abs(Mathf.Sin((float)(animTime * 9 + k))) * z * 0.5f;
                        DrawRect(new Rect2(p.X + ox - z / 2 - 0.5f * px, p.Y - z * 1.2f - b - 0.5f * px, z + px, z * 1.4f + px), Palette.Ink);
                        DrawRect(new Rect2(p.X + ox - z / 2, p.Y - z * 1.2f - b, z, z * 1.4f), col);
                    }
                    DrawRect(new Rect2(p.X - z * 0.9f, p.Y + z * 0.3f, z * 1.8f, z * 0.6f), Palette.Fg);
                    break;
            }
        }
    }
}
