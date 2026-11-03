using Chronicle.Sim;
using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;
using Godot;

namespace ChronicleLands;

/// <summary>
/// Farmers, traders, settlers and the standing army (guards, drill squads, border patrols) that make the numbers visible. Purely presentational: it reads the world,
/// never writes it, and uses its own random generator so the simulation stays deterministic.
/// </summary>
public partial class UnitLayer : Node2D
{
    enum Kind { Farmer, Trader, Settler, Patrol, Fisher }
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
        /// <summary>Patrols: soldiers in the file, and whether they are marching off to join a field army.</summary>
        public int Size = 1;
        public bool Joining;
    }

    const int MaxUnits = 1800;
    static readonly Dictionary<Kind, float> Speed = new() { [Kind.Farmer] = 1.2f, [Kind.Trader] = 1.6f, [Kind.Settler] = 2f, [Kind.Patrol] = 1f, [Kind.Fisher] = 0.7f };

    public Camera2D Cam { get; set; } = null!;
    /// <summary>The villager picked in the inspector, ringed on the ground.</summary>
    public Agent? Selected { get; set; }
    /// <summary>Cities whose settlers are still on the road; the map draws them as outlines.</summary>
    public HashSet<int> Settling { get; } = [];
    public int Count => units.Count;

    World world = null!;
    readonly List<Unit> units = [];
    /// <summary>Spearmen standing guard by each city: the visible face of a nation's standing army.</summary>
    readonly List<(int nation, Vector2 pos, float seed)> guards = [];
    static readonly Vector2[] GuardPosts = [new(-0.95f, 0.5f), new(0.95f, 0.5f), new(-0.55f, 0.95f), new(0.55f, 0.95f)];
    /// <summary>Soldiers drilling in ranks on a field beside the capital and big border towns.</summary>
    readonly List<(int nation, Vector2 pos, int size, float seed)> drills = [];
    static readonly (int dx, int dy)[] DrillSpots = [(2, 1), (-2, 1), (1, 2), (-1, 2), (2, -1), (-2, -1)];
    /// <summary>For each border city, the foreign nation it faces (from the last sync).</summary>
    readonly Dictionary<int, int> borderOf = [];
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
        if (cue.Kind != CueKind.Settled || world.Options.Agents) return; // real settlers walk there themselves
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
        if (world.Options.Agents)
        {
            // Every walker on the map is a real person from the simulation; nothing is made up for show.
            units.Clear();
            guards.Clear();
            drills.Clear();
            return;
        }
        var farmers = new Dictionary<int, int>();
        var traders = new Dictionary<int, int>();
        var patrols = new Dictionary<int, int>();
        var fishers = new Dictionary<int, int>();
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
            if (u.Kind == Kind.Fisher)
            {
                if (!home.Has(StructureKind.Port)) { u.Dead = true; continue; }
                fishers[home.Id] = fishers.GetValueOrDefault(home.Id) + 1;
                continue;
            }
            if (u.Kind == Kind.Patrol)
            {
                if (!u.Joining && Busy(world.Nations[u.Nation])) Join(u);
                if (!u.Joining) patrols[home.Id] = patrols.GetValueOrDefault(home.Id) + 1;
                continue;
            }
            var partner = world.CityById(u.Partner);
            if (partner == null || !TradeOk(home, partner)) { u.Dead = true; continue; }
            traders[home.Id] = traders.GetValueOrDefault(home.Id) + 1;
        }
        units.RemoveAll(u => u.Dead);
        PlaceGuards();

        int budget = MaxUnits - units.Count;
        foreach (var c in world.Cities)
        {
            if (budget <= 0) break;
            if (Settling.Contains(c.Id)) continue;
            int wantFarmers = Mathf.Clamp((int)Math.Round(c.Pop / 70), 1, 5);
            for (int k = farmers.GetValueOrDefault(c.Id); k < wantFarmers && budget > 0; k++, budget--)
                units.Add(new Unit { Id = nextId++, Kind = Kind.Farmer, Nation = c.Nation, Home = c.Id, Points = [Center(c.X, c.Y)], Pos = Center(c.X, c.Y), Phase = Phase.Rest, Timer = (float)rng.NextDouble() * 2 });

            var n = world.Nations[c.Nation];
            bool border = borderOf.TryGetValue(c.Id, out int foe);
            if ((border || c.Pop >= 150) && !Busy(n))
            {
                // Border towns send soldiers out to walk the frontier, more of them where the neighbour is hostile;
                // big inland towns keep one patrol walking their own fields.
                int wantPatrols = !border ? 1 : 1 + (world.GetRelation(n, world.Nations[foe]) < -20 ? 1 : 0);
                int size = Mathf.Clamp((int)Math.Round(Math.Sqrt(world.Strength(n)) / 25) + 1, 2, 4);
                for (int k = patrols.GetValueOrDefault(c.Id); k < wantPatrols && budget > 0; k++, budget--)
                    units.Add(new Unit { Id = nextId++, Kind = Kind.Patrol, Nation = c.Nation, Home = c.Id, Size = size, Points = [Center(c.X, c.Y)], Pos = Center(c.X, c.Y), Phase = Phase.Rest, Timer = (float)rng.NextDouble() * 3 });
            }

            // A port keeps a boat or two fishing the waters around it.
            if (c.Structures.FirstOrDefault(st => st.Kind == StructureKind.Port) is { } port)
            {
                int wantBoats = c.Pop >= 200 ? 2 : 1;
                var dock = Center(port.X, port.Y);
                for (int k = fishers.GetValueOrDefault(c.Id); k < wantBoats && budget > 0; k++, budget--)
                    units.Add(new Unit { Id = nextId++, Kind = Kind.Fisher, Nation = c.Nation, Home = c.Id, Points = [dock], Pos = dock, Phase = Phase.Rest, Timer = (float)rng.NextDouble() * 3 });
            }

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

    /// <summary>Capitals keep three guards, border towns two, others one; a border town at war adds one more.</summary>
    void PlaceGuards()
    {
        guards.Clear();
        drills.Clear();
        borderOf.Clear();
        foreach (var c in world.Cities)
        {
            if (Settling.Contains(c.Id)) continue;
            var n = world.Nations[c.Nation];
            int foreign = -1;
            for (int dy = -3; dy <= 3 && foreign < 0; dy++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    int x = c.X + dx, y = c.Y + dy;
                    if (!World.InBounds(x, y)) continue;
                    int o = world.Owner[World.Idx(x, y)];
                    if (o >= 0 && o != n.Id) { foreign = o; break; }
                }
            if (foreign >= 0) borderOf[c.Id] = foreign;
            PlaceDrill(c, n, foreign >= 0);
            if (world.Tick - c.SiegeTick <= 2) continue; // a besieged garrison is drawn fighting on the walls instead
            int count = n.Capital == c.Id ? 3 : foreign >= 0 ? 2 : 1;
            if (foreign >= 0 && world.AtWar(n.Id, foreign)) count++;
            for (int k = 0; k < Math.Min(count, GuardPosts.Length); k++)
                guards.Add((n.Id, (Center(c.X, c.Y) + GuardPosts[k]) * MapView.TS, (float)(c.Id * 1.7 + k)));
        }
    }

    /// <summary>Open water within four tiles of a port, reachable in a straight line over water.</summary>
    Vector2? PickFishingSpot(int px, int py)
    {
        for (int k = 0; k < 16; k++)
        {
            int x = px + rng.Next(-4, 5), y = py + rng.Next(-4, 5);
            if (!World.InBounds(x, y) || world.Terr[World.Idx(x, y)] > (int)Terrain.Shallow) continue;
            var to = Center(x, y);
            var from = Center(px, py);
            bool clear = true;
            for (float t = 0.35f; t < 1 && clear; t += 0.15f)
            {
                var q = from.Lerp(to, t);
                if (world.Terr[World.Idx((int)q.X, (int)q.Y)] > (int)Terrain.Shallow) clear = false;
            }
            if (clear) return to + new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 0.6f;
        }
        return null;
    }

    /// <summary>A nation whose soldiers are away with its field armies: mobilizing or at war.</summary>
    bool Busy(Nation n) => n.MobilizeTarget >= 0 || world.WarsOf(n) > 0;

    /// <summary>Sends a patrol to the nearest of its nation's field armies; it disappears into the army on arrival.</summary>
    void Join(Unit u)
    {
        Vector2? best = null;
        float bd = float.MaxValue;
        foreach (var a in world.Armies)
        {
            if (a.Dead || a.Nation != u.Nation) continue;
            var at = Center(a.X, a.Y);
            float d = at.DistanceSquaredTo(u.Pos);
            if (d < bd) { bd = d; best = at; }
        }
        if (best == null || bd > 30 * 30) return;
        u.Joining = true;
        u.Points = [u.Pos, best.Value];
        u.Index = 0;
        u.Phase = Phase.Go;
    }

    /// <summary>The capital, and big border towns of strong nations, keep a squad drilling on open ground beside the walls.</summary>
    void PlaceDrill(City c, Nation n, bool border)
    {
        double strength = world.Strength(n);
        bool capital = n.Capital == c.Id;
        if (!capital && !(border && c.Pop >= 260 && strength > 1500)) return;
        int size = Mathf.Clamp((int)(Math.Sqrt(strength) / (capital ? 10 : 16)), 3, 9);
        if (Busy(n)) size = Math.Max(2, size / 2); // most of the army is in the field
        foreach (var (dx, dy) in DrillSpots)
        {
            int x = c.X + dx, y = c.Y + dy;
            if (!World.InBounds(x, y)) continue;
            int i = World.Idx(x, y);
            if (world.Owner[i] != n.Id || world.CityAt[i] >= 0 || world.Terr[i] < (int)Terrain.Sand || world.Terr[i] >= (int)Terrain.Mountain) continue;
            drills.Add((n.Id, Center(x, y) * MapView.TS, size, c.Id * 0.37f));
            return;
        }
    }

    /// <summary>A point on this nation's side of the frontier near the city to keep watch from; inland, any of its own land nearby.</summary>
    Vector2? PickFrontier(City c)
    {
        if (!borderOf.ContainsKey(c.Id))
        {
            for (int k = 0; k < 12; k++)
            {
                int x = c.X + rng.Next(-4, 5), y = c.Y + rng.Next(-4, 5);
                if (!World.InBounds(x, y) || (x == c.X && y == c.Y)) continue;
                int i = World.Idx(x, y);
                if (world.Owner[i] == c.Nation && world.Terr[i] >= (int)Terrain.Sand && world.Terr[i] < (int)Terrain.Mountain) return Center(x, y);
            }
            return null;
        }
        for (int k = 0; k < 24; k++)
        {
            int x = c.X + rng.Next(-6, 7), y = c.Y + rng.Next(-6, 7);
            if (x < 1 || y < 1 || x >= World.W - 1 || y >= World.H - 1) continue;
            int i = World.Idx(x, y);
            if (world.Owner[i] != c.Nation || world.Terr[i] < (int)Terrain.Sand) continue;
            foreach (int j in new[] { i - 1, i + 1, i - World.W, i + World.W })
                if (world.Owner[j] >= 0 && world.Owner[j] != c.Nation) return Center(x, y);
        }
        return null;
    }

    /// <summary>Moves units; <paramref name="ts"/> is game-seconds (real seconds times speed).</summary>
    /// <summary>Where each person is drawn: eased towards where the simulation has them, so steps between rounds glide.</summary>
    readonly Dictionary<int, Vector2> shown = [];

    public void Advance(double ts)
    {
        if (ts <= 0) return;
        animTime += ts;
        if (world.Options.Agents)
        {
            float k = 1 - Mathf.Exp(-(float)ts * 6);
            foreach (var a in world.Agents)
            {
                var at = new Vector2(a.X, a.Y);
                shown[a.Id] = shown.TryGetValue(a.Id, out var p) && p.DistanceSquaredTo(at) < 4 ? p.Lerp(at, k) : at;
            }
            if (shown.Count > world.Agents.Count * 2) shown.Clear();
        }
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
                else if (u.Kind == Kind.Fisher)
                {
                    if (u.Phase == Phase.Work) { u.Points.Reverse(); u.Index = 0; u.Phase = Phase.Back; }
                    else
                    {
                        var home = world.CityById(u.Home);
                        var port = home?.Structures.FirstOrDefault(st => st.Kind == StructureKind.Port);
                        var spot = port == null ? null : PickFishingSpot(port.X, port.Y);
                        if (spot == null) { u.Timer = 3; continue; }
                        u.Points = [Center(port!.X, port.Y), spot.Value];
                        u.Index = 0;
                        u.Phase = Phase.Go;
                    }
                }
                else if (u.Kind == Kind.Patrol)
                {
                    if (u.Phase == Phase.Work) { u.Points.Reverse(); u.Index = 0; u.Phase = Phase.Back; }
                    else
                    {
                        var home = world.CityById(u.Home);
                        var post = home == null ? null : PickFrontier(home);
                        if (post == null) { u.Timer = 2; continue; }
                        u.Points = [Center(home!.X, home.Y), post.Value];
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
                case Kind.Fisher:
                    if (u.Phase == Phase.Go) { u.Phase = Phase.Work; u.Timer = 3f + (float)rng.NextDouble() * 4; } // nets out
                    else { u.Phase = Phase.Rest; u.Timer = 2f + (float)rng.NextDouble() * 3; }
                    break;
                case Kind.Patrol:
                    if (u.Joining) u.Dead = true;
                    else if (u.Phase == Phase.Go) { u.Phase = Phase.Work; u.Timer = 2f + (float)rng.NextDouble() * 2; }
                    else { u.Phase = Phase.Rest; u.Timer = 1.5f + (float)rng.NextDouble() * 2; }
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

        if (s >= 6)
        {
            float gq = MapView.PersonPixel(zoom);
            foreach (var (nation, pos, seed) in guards)
            {
                if (!area.HasPoint(pos) || nation >= world.Nations.Count || !world.Nations[nation].Alive) continue;
                var n = world.Nations[nation];
                var person = Sprites.Person(n.Race, Role.Soldier, 1, n.GearTier);
                float sway = Mathf.Sin((float)(animTime * 1.3 + seed)) * gq * 0.4f;
                Sprites.Draw(this, person, pos + new Vector2(sway, 0), gq, Palette.Of(n), flip: pos.X > 0 && ((int)seed & 1) == 1);
            }

            // Drill squads stand in ranks of three and strike in unison, with an officer out front.
            foreach (var (nation, pos, size, seed) in drills)
            {
                if (!area.HasPoint(pos) || !world.Nations[nation].Alive) continue;
                var n = world.Nations[nation];
                float gap = Sprites.Villager(n.Race).Width * gq * 1.1f;
                int strike = Sprites.ActFrame(animTime * 0.8 + seed, 0);
                for (int k = size - 1; k >= 0; k--)
                {
                    var at = pos + new Vector2((k % 3 - 1) * gap, (k / 3 - 0.5f) * gap * 0.75f);
                    Sprites.Draw(this, Sprites.Person(n.Race, Role.Soldier, strike, n.GearTier), at, gq, Palette.Of(n));
                }
                Sprites.Draw(this, Sprites.Person(n.Race, Role.General, 1, n.GearTier), pos + new Vector2(-gap * 2.2f, -gap * 0.2f), gq, Palette.Of(n));
            }
        }

        if (world.Options.Agents && s >= 6) DrawPeople(zoom, area);

        foreach (var u in units)
        {
            var p = u.Pos * MapView.TS;
            if (!area.HasPoint(p)) continue;
            var col = Palette.Of(world.Nations[u.Nation]);
            bool moving = u.Phase is Phase.Go or Phase.Back;
            float bob = moving ? Math.Abs(Mathf.Sin((float)(animTime * 9 + u.Id))) * z * 0.5f : 0;
            if (world.Terr[World.Idx(Math.Clamp((int)u.Pos.X, 0, World.W - 1), Math.Clamp((int)u.Pos.Y, 0, World.H - 1))] <= (int)Terrain.Shallow)
            {
                // Traders and colonists cross the water by ship.
                var ship = Sprites.Ship(world.Nations[u.Nation].Race, u.Kind == Kind.Fisher ? Sprites.ShipRole.Fishing : Sprites.ShipRole.Trade);
                bool shipLeft = u.Index < u.Points.Count - 1 && u.Points[u.Index + 1].X < u.Pos.X - 0.01f;
                float wave = Mathf.Sin((float)(animTime * 2.5 + u.Id)) * MapView.TS * 0.04f;
                Sprites.Draw(this, ship, p + new Vector2(0, wave), MapView.BuildingPixel(zoom) * 0.75f, col, 1, shipLeft);
                continue;
            }
            float q = MapView.PersonPixel(zoom);
            // Walkers cycle their legs and face where they are going; farmers in a field swing their hoes.
            int frame = moving ? Sprites.WalkFrame(animTime, u.Id) : u.Phase == Phase.Work ? Sprites.ActFrame(animTime * 0.6, u.Id) : 1;
            bool faceLeft = moving && u.Index < u.Points.Count - 1 && u.Points[u.Index + 1].X < u.Pos.X - 0.01f;
            var person = Sprites.Person(world.Nations[u.Nation].Race, Role.Villager, frame);
            bob *= 0.4f;
            switch (u.Kind)
            {
                case Kind.Farmer:
                    Sprites.Draw(this, person, p - new Vector2(0, bob), q, col, flip: faceLeft || (u.Phase == Phase.Work && (u.Id & 1) == 1));
                    break;
                case Kind.Trader:
                    Sprites.Draw(this, Sprites.Cart(world.Nations[u.Nation].Race), p - new Vector2(0, bob * 0.5f), q, col);
                    break;
                case Kind.Patrol:
                {
                    // A file of soldiers; on watch at the frontier they stand and face outwards.
                    var heading = u.Points.Count > 1 ? u.Points[^1] - u.Points[0] : Vector2.Right;
                    var dir = moving && u.Index < u.Points.Count - 1 ? u.Points[u.Index + 1] - u.Pos : heading;
                    dir = dir.LengthSquared() < 1e-6f ? Vector2.Right : dir.Normalized();
                    bool left = moving ? dir.X < -0.01f : u.Phase == Phase.Work ? heading.X < 0 : (u.Id & 1) == 1;
                    float gap = Sprites.Villager(world.Nations[u.Nation].Race).Width * q * 1.15f;
                    for (int k = u.Size - 1; k >= 0; k--)
                    {
                        int f = moving ? Sprites.WalkFrame(animTime, u.Id + k) : 1;
                        var at = p - dir * gap * k - new Vector2(0, bob) + (moving ? Vector2.Zero : new Vector2(0, k % 2 * gap * 0.3f));
                        Sprites.Draw(this, Sprites.Person(world.Nations[u.Nation].Race, Role.Soldier, f, world.Nations[u.Nation].GearTier), at, q, col, flip: left);
                    }
                    break;
                }
                default:
                    for (int k = 0; k < 3; k++)
                    {
                        float b = Math.Abs(Mathf.Sin((float)(animTime * 9 + k))) * q * 1.2f;
                        Sprites.Draw(this, person, p + new Vector2((k - 1) * q * 5.5f, -b), q, col);
                    }
                    DrawRect(new Rect2(p.X - q * 4f, p.Y - q * 3f, q * 3f, q * 2.5f), new Color("c9a46a"));
                    break;
            }
        }
    }

    static readonly Color Firewood = new("8a5a32"), Sheaf = new("d8c060");
    readonly List<(Agent a, Vector2 pos)> visible = [];

    /// <summary>
    /// The villagers, back to front: walking where they are going, swinging hoe or axe at work, children smaller,
    /// and whatever they carry home on their shoulder.
    /// </summary>
    void DrawPeople(float zoom, Rect2 area)
    {
        float q = MapView.PersonPixel(zoom);
        visible.Clear();
        foreach (var a in world.Agents)
        {
            if (a.Dead || a.Doing == Doing.War) continue; // soldiers are drawn by the battle layer
            var pos = shown.GetValueOrDefault(a.Id, new Vector2(a.X, a.Y));
            if (area.HasPoint(pos * MapView.TS)) visible.Add((a, pos));
        }
        visible.Sort((l, r) => l.pos.Y.CompareTo(r.pos.Y));
        foreach (var (a, pos) in visible)
        {
            var p = pos * MapView.TS;
            var n = world.Nations[a.Nation];
            bool moving = a.PathAt < a.Path.Count;
            bool working = a.Timer > 0 && a.Doing is Doing.Farm or Doing.Chop or Doing.Build or Doing.Gather or Doing.Fish;
            int frame = moving ? Sprites.WalkFrame(animTime, a.Id) : working ? Sprites.ActFrame(animTime * 0.6, a.Id) : 1;
            bool left = moving ? a.Path[a.PathAt] % World.W + 0.5f < pos.X - 0.05f : (a.Id & 1) == 1;
            float scale = world.AgeOf(a) < World.AdultAge ? q * 0.7f : q;
            // Raiders go armed, in their people's war gear.
            var person = a.RaidId >= 0 ? Sprites.Person(a.Race, Role.Soldier, frame, n.GearTier) : Sprites.Person(a.Race, Role.Villager, frame);
            if (a == Selected) DrawArc(p, MapView.TS * 0.32f, 0, Mathf.Tau, 24, new Color(1, 0.95f, 0.6f, 0.9f), q);
            Sprites.Draw(this, person, p, scale, Palette.Of(n), flip: left);
            if (a.Sick > 0) DrawCircle(p - new Vector2(0, person.Height * scale + q * 2), q * 1.2f, new Color("8fbf3a")); // a sickly green mark
            if (a.CarryKind != 0)
            {
                float h = person.Height * scale;
                DrawRect(new Rect2(p.X - scale * 3, p.Y - h - scale * 2.5f, scale * 6, scale * 2.5f), a.CarryKind == 1 ? Sheaf : Firewood);
            }
        }
    }
}
