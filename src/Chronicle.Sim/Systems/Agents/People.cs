using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

/// <summary>
/// People, round by round: each walks to an errand, works there for a while, then decides what to do next.
/// Eating comes first, then the job the village gave them, and with nothing to do they stroll about near home.
/// </summary>
public sealed partial class World
{
    public WorldOptions Options { get; }
    public List<Agent> Agents { get; } = [];
    public List<Building> Buildings { get; } = [];
    /// <summary>The building standing on each tile, −1 for none.</summary>
    public int[] BuildingAt { get; } = new int[N];
    /// <summary>Goes up whenever a building is placed, finished or lost, so the map knows to repaint the villages.</summary>
    public int BuildingsVersion { get; private set; }
    /// <summary>People shown to the player per person in the simulation: the formula towns count in bands of fifty.</summary>
    public double PopScale => Options.Agents ? 1 : 50;

    public const int RoundsPerYear = RoundsPerMonth * 12;
    const float WalkSpeed = 0.22f, ChildSpeed = 0.17f;
    /// <summary>
    /// Hunger gained per round. Time on the map runs fast next to a walk (ten tiles take half a year), so a meal of
    /// <see cref="Meal"/> food lasts about a year and a person can go two years before they starve.
    /// </summary>
    const float HungerPerRound = 1f / 200, Meal = 1f, Starving = 1f;
    const int FarmWork = 14, ChopWork = 12, FishWork = 16, GatherWork = 12, BuildChunk = 8, EatTime = 3;
    const float WoodPerChop = 2, WoodPerTrip = 2;
    public const int AdultAge = 14;

    int nextAgentId;
    readonly List<Agent> born = [];

    public double AgeOf(Agent a) => (RoundCount - a.Born) / (double)RoundsPerYear;
    public static int TileOf(Agent a) => Idx(Math.Clamp((int)a.X, 0, W - 1), Math.Clamp((int)a.Y, 0, H - 1));

    void AgentRound()
    {
        foreach (var a in Agents)
        {
            if (a.Dead) continue;
            if (a.Doing == Doing.War) { SoldiersRound(a); continue; }
            a.Hunger += HungerPerRound;
            if (a.Hunger >= Starving)
            {
                a.Hp -= 1f / 48;
                if (a.Hp <= 0) { Die(a); continue; }
            }
            else if (a.Hp < 1) a.Hp = Math.Min(1, a.Hp + 1f / 96);

            // Anyone carrying food eats from it on the road rather than go hungry.
            if (a.Hunger > 0.7f && a.CarryKind == 1 && a.Carry >= Meal * 0.5f)
            {
                a.Hunger = Math.Max(0, a.Hunger - 0.8f);
                a.Carry -= Meal * 0.5f;
                if (a.Carry <= 0.01f) { a.Carry = 0; a.CarryKind = 0; }
            }
            if (a.Doing == Doing.Settle)
            {
                if (a.PathAt < a.Path.Count) Walk(a);
                if (a.PathAt >= a.Path.Count) ArriveToSettle(a);
                continue;
            }

            var c = CityById(a.City);
            if (c == null || c.Stockpile < 0)
            {
                // Their town is gone: they make for the nearest town of their own people, or perish in the wild.
                c = Cities.Where(o => o.Nation == a.Nation && o.Stockpile >= 0).MinBy(o => (o.X - a.X) * (o.X - a.X) + (o.Y - a.Y) * (o.Y - a.Y));
                if (c == null) { Die(a); continue; }
                a.City = c.Id;
                a.Home = -1;
                a.Job = Job.None;
                a.Farm = -1;
            }
            if (a.PathAt < a.Path.Count) { Walk(a); if (a.PathAt >= a.Path.Count) Arrive(a, c); continue; }
            if (a.Timer > 0)
            {
                a.Timer--;
                if (a.Doing == Doing.Build && Buildings[a.Site] is { Done: false, Gone: false } site)
                {
                    site.Work += 1;
                    if (site.Work >= WorkCost(site.Kind)) { Finish(site); a.Timer = 0; }
                }
                if (a.Timer == 0) TimerDone(a, c);
                continue;
            }
            Decide(a, c);
        }
        if (born.Count > 0) { Agents.AddRange(born); born.Clear(); }
        if (Agents.Count > 0 && Tick % 12 == 0 && Round == 0) Agents.RemoveAll(a => a.Dead);
    }

    void Decide(Agent a, City c)
    {
        int store = StockpileTile(c);
        if (a.RaidId >= 0 && a.CarryKind == 0) LeaveRaid(a); // the raid fell through: back to everyday life
        if (a.CarryKind != 0) { GoDo(a, Doing.Haul, store); return; }
        if (a.Hunger > 0.5f && c.Food >= Meal * 0.5) { GoDo(a, Doing.Eat, store); return; }
        if (AgeOf(a) < AdultAge) { Wander(a, c); return; }
        switch (a.Job)
        {
            case Job.Farmer when FarmOf(a) is { } farm:
                GoDo(a, Doing.Farm, Idx(farm.X, farm.Y), farm.Id);
                return;
            case Job.Woodcutter when NearestForest(c, a) is int tree and >= 0:
                GoDo(a, Doing.Chop, tree);
                return;
            case Job.Fisher when ShoreNear(c, a.Id) is int shore and >= 0:
                GoDo(a, Doing.Fish, shore);
                return;
            case Job.Gatherer when ForagingSpot(c) is int spot and >= 0:
                GoDo(a, Doing.Gather, spot);
                return;
            case Job.Builder when NextSite(c) is { } site:
                if (site.Wood < WoodCost(site.Kind)) GoDo(a, Doing.Fetch, store, site.Id);
                else GoDo(a, Doing.Build, Idx(site.X, site.Y), site.Id);
                return;
        }
        Wander(a, c);
    }

    void Arrive(Agent a, City c)
    {
        switch (a.Doing)
        {
            case Doing.Eat:
                if (c.Food >= Meal) { c.Food -= Meal; a.Hunger = Math.Max(0, a.Hunger - 0.8f); }
                else if (c.Food > 0) { a.Hunger = Math.Max(0, a.Hunger - 0.8f * (float)(c.Food / Meal)); c.Food = 0; }
                a.Timer = EatTime;
                break;
            case Doing.Farm:
                a.Timer = FarmWork;
                break;
            case Doing.Chop:
                if (Terr[a.Target] == (byte)Terrain.Forest) a.Timer = ChopWork;
                else a.Doing = Doing.Idle;
                break;
            case Doing.Fish:
                a.Timer = FishWork;
                break;
            case Doing.Gather:
                a.Timer = GatherWork;
                break;
            case Doing.Fetch:
            {
                var site = Buildings[a.Site];
                double need = WoodCost(site.Kind) - site.Wood;
                double take = Math.Min(Math.Min(WoodPerTrip, need), c.Wood);
                if (site.Done || site.Gone || take <= 0) { a.Doing = Doing.Idle; a.Timer = 8; break; }
                c.Wood -= take;
                a.CarryKind = 2;
                a.Carry = (float)take;
                GoDo(a, Doing.Deliver, Idx(site.X, site.Y), site.Id);
                break;
            }
            case Doing.Deliver:
            {
                var site = Buildings[a.Site];
                if (site.Done || site.Gone) { GoDo(a, Doing.Haul, StockpileTile(c)); break; }
                site.Wood += a.Carry;
                a.CarryKind = 0;
                a.Carry = 0;
                if (site.Wood >= WoodCost(site.Kind)) { a.Doing = Doing.Build; a.Timer = BuildChunk; }
                break;
            }
            case Doing.Build:
                a.Timer = BuildChunk;
                break;
            case Doing.Haul:
                if (a.CarryKind == 1) c.Food += a.Carry;
                else if (a.CarryKind == 2) c.Wood += a.Carry;
                a.CarryKind = 0;
                a.Carry = 0;
                if (a.RaidId >= 0) LeaveRaid(a);
                break;
            case Doing.Raid:
                ArriveToRaid(a);
                break;
            case Doing.Wander:
                a.Doing = Doing.Idle;
                a.Timer = 4 + Rng.Next(12);
                break;
        }
    }

    void TimerDone(Agent a, City c)
    {
        switch (a.Doing)
        {
            case Doing.Farm when a.Site >= 0 && Buildings[a.Site] is { Done: true, Gone: false } farm:
                a.CarryKind = 1;
                a.Carry = (float)FarmYield(farm, Nations[c.Nation]);
                GoDo(a, Doing.Haul, StockpileTile(c));
                break;
            case Doing.Fish:
                a.CarryKind = 1;
                a.Carry = 1.6f * (1 + 0.1f * Nations[c.Nation].Era);
                GoDo(a, Doing.Haul, StockpileTile(c));
                break;
            case Doing.Gather:
                // A basket of berries, roots and mushrooms: richer in the woods than on open grass.
                a.CarryKind = 1;
                a.Carry = Terr[a.Target] == (byte)Terrain.Forest ? 0.6f : 0.35f;
                GoDo(a, Doing.Haul, StockpileTile(c));
                break;
            case Doing.Chop:
                a.CarryKind = 2;
                a.Carry = WoodPerChop;
                // The wood is cut down; sylvans take only dead wood and fallen branches, and the forest stays.
                double felling = RaceOf(Nations[c.Nation]).Key == "sylvan" ? 0.02 : 0.12;
                if (Terr[a.Target] == (byte)Terrain.Forest && Rng.Chance(felling)) SetTerrain(a.Target, Terrain.Grass);
                GoDo(a, Doing.Haul, StockpileTile(c));
                break;
            default:
                a.Doing = Doing.Idle;
                break;
        }
    }

    /// <summary>Sets off on an errand: finds the way there and remembers what it is for.</summary>
    void GoDo(Agent a, Doing doing, int tile, int site = -1, int maxNodes = 4000)
    {
        a.Doing = doing;
        a.Target = tile;
        a.Site = site;
        a.Path.Clear();
        a.PathAt = 0;
        int from = TileOf(a);
        if (from != tile && !FindPath(from, tile, a.Path, maxNodes)) { a.Doing = Doing.Idle; a.Timer = 8; return; }
        // Everyone heads for their own spot on the last tile, so a crowd does not stand on one pixel.
        if (a.Path.Count == 0) a.Path.Add(tile);
    }

    void Wander(Agent a, City c)
    {
        var home = a.Home >= 0 ? Buildings[a.Home] : Buildings[c.Stockpile];
        for (int k = 0; k < 6; k++)
        {
            int x = home.X + Rng.Next(5) - 2, y = home.Y + Rng.Next(5) - 2;
            if (!InBounds(x, y) || Terr[Idx(x, y)] <= (byte)Terrain.Shallow) continue;
            GoDo(a, Doing.Wander, Idx(x, y));
            return;
        }
        a.Doing = Doing.Idle;
        a.Timer = 6;
    }

    void Walk(Agent a)
    {
        int tile = a.Path[a.PathAt];
        bool last = a.PathAt == a.Path.Count - 1;
        // A spot of their own within the last tile; the middle of every tile on the way.
        float jx = last ? Jitter(a.Id, 1) : 0, jy = last ? Jitter(a.Id, 2) : 0;
        float tx = tile % W + 0.5f + jx, ty = tile / W + 0.5f + jy;
        float dx = tx - a.X, dy = ty - a.Y, d = MathF.Sqrt(dx * dx + dy * dy);
        float speed = AgeOf(a) < AdultAge ? ChildSpeed : WalkSpeed;
        if (a.Hunger >= Starving) speed *= 0.6f;
        if (d <= speed) { a.X = tx; a.Y = ty; a.PathAt++; return; }
        a.X += dx / d * speed;
        a.Y += dy / d * speed;
    }

    static float Jitter(int id, int salt)
    {
        uint h = (uint)id * 2654435761u ^ (uint)salt * 40503u;
        h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
        return (h % 1000) / 1000f * 0.6f - 0.3f;
    }

    void Die(Agent a)
    {
        a.Dead = true;
        if (FarmOf(a) is { } farm) farm.Worker = -1;
        a.Farm = -1;
    }

    Building? FarmOf(Agent a) => a.Farm >= 0 && Buildings[a.Farm] is { Gone: false } f && f.Worker == a.Id ? f : null;

    int StockpileTile(City c) => Idx(Buildings[c.Stockpile].X, Buildings[c.Stockpile].Y);

    int NearestForest(City c, Agent a)
    {
        var s = Buildings[c.Stockpile];
        int best = -1;
        double bd = double.MaxValue;
        const int R = 12;
        for (int dy = -R; dy <= R; dy++)
            for (int dx = -R; dx <= R; dx++)
            {
                int x = s.X + dx, y = s.Y + dy;
                if (!InBounds(x, y) || dx * dx + dy * dy > R * R) continue;
                int i = Idx(x, y);
                if (Terr[i] != (byte)Terrain.Forest || (Owner[i] != -1 && Owner[i] != c.Nation)) continue;
                double d = Math.Sqrt(dx * dx + dy * dy) + Jitter(a.Id ^ i, 3) * 3;
                if (d < bd) { bd = d; best = i; }
            }
        return best;
    }

    /// <summary>A patch of open country or woodland a little beyond the houses and fields, somewhere different each time.</summary>
    int ForagingSpot(City c)
    {
        var s = Buildings[c.Stockpile];
        int R = (int)VillageReach(c) + 4;
        for (int k = 0; k < 8; k++)
        {
            int x = s.X + Rng.Next(2 * R + 1) - R, y = s.Y + Rng.Next(2 * R + 1) - R;
            if (!InBounds(x, y)) continue;
            int i = Idx(x, y);
            var t = (Terrain)Terr[i];
            if (BuildingAt[i] >= 0 || t is not (Terrain.Forest or Terrain.Grass or Terrain.Hills or Terrain.Tundra)) continue;
            if (Owner[i] != -1 && Owner[i] != c.Nation) continue;
            return i;
        }
        return -1;
    }

    double FarmYield(Building farm, Nation n)
    {
        int i = Idx(farm.X, farm.Y);
        bool river = false;
        for (int d = 0; d < 4 && !river; d++)
        {
            int x = farm.X + (d == 0 ? 1 : d == 1 ? -1 : 0), y = farm.Y + (d == 2 ? 1 : d == 3 ? -1 : 0);
            river = InBounds(x, y) && IsRiver(Idx(x, y));
        }
        var c = CityById(farm.City);
        double heaven = c == null ? 1 : c.FamineUntil > Year ? 0.35 : c.BlessUntil > Year ? 1.6 : 1;
        return 1.2 * (FarmSoil(n, (Terrain)Terr[i]) + 0.2) * (river ? 1.25 : 1) * (1 + 0.1 * n.Era) * heaven;
    }

    // ---------------------------------------------------------------- paths

    readonly int[] pathSeen = new int[N], pathPrev = new int[N], pathQueue = new int[N];
    int pathStamp;

    /// <summary>Breadth-first over land (fording rivers) to <paramref name="goal"/>; the tiles to walk, start excluded.</summary>
    bool FindPath(int start, int goal, List<int> path, int maxNodes = 4000)
    {
        if (++pathStamp == int.MaxValue) { Array.Clear(pathSeen); pathStamp = 1; }
        int qh = 0, qt = 0;
        pathQueue[qt++] = start;
        pathSeen[start] = pathStamp;
        pathPrev[start] = start;
        while (qh < qt && qt < maxNodes)
        {
            int i = pathQueue[qh++];
            if (i == goal)
            {
                for (int k = i; k != start; k = pathPrev[k]) path.Add(k);
                path.Reverse();
                return true;
            }
            int x = i % W, y = i / W;
            if (x > 0) Visit(i - 1, i);
            if (x < W - 1) Visit(i + 1, i);
            if (y > 0) Visit(i - W, i);
            if (y < H - 1) Visit(i + W, i);
        }
        return false;

        void Visit(int j, int from)
        {
            if (pathSeen[j] == pathStamp) return;
            if (j != goal && Terr[j] <= (byte)Terrain.Shallow) return;
            pathSeen[j] = pathStamp;
            pathPrev[j] = from;
            pathQueue[qt++] = j;
        }
    }
}
