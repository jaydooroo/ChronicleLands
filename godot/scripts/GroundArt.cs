using Chronicle.Sim;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;
using Godot;

namespace ChronicleLands;

/// <summary>
/// Paints the world at 8×8 pixels per tile: terrain detail (tufts, trees, peaks, surf) into <see cref="Ground"/>,
/// and the visible life of cities (fields, roads) into <see cref="Decor"/>. Street houses are listed in <see cref="Houses"/>
/// and drawn as sprites by the map, at the same pixel size as the city buildings.
/// Pixels are chosen from a position hash, so the same world always looks the same.
/// </summary>
public sealed class GroundArt
{
    public const int P = 8;
    public const int GW = World.W * P, GH = World.H * P;

    public byte[] Ground { get; } = new byte[GW * GH * 3];
    public byte[] Decor { get; } = new byte[GW * GH * 4];
    public byte[] WaterMask { get; } = new byte[World.N];

    /// <summary>Street houses around cities: foot position in tiles, race, owning nation and art variant, back to front.</summary>
    public List<HouseSpot> Houses { get; } = [];
    /// <summary>The farm plots of lived-in towns, drawn as sprites by the map because they change with the seasons.</summary>
    public List<FieldSpot> Fields { get; } = [];
    /// <summary>Single trees, back to front, drawn as sprites by the map once it is close enough to tell them apart.</summary>
    public List<TreeSpot> Trees { get; } = [];

    readonly World w;
    readonly byte[] used = new byte[World.N];
    /// <summary>Ground pixels painted as river, so roads crossing them get bridges.</summary>
    readonly bool[] riverPix = new bool[GW * GH];
    static readonly Color RiverWater = new("4f86a8"), RiverLight = new("8cc0d8"), RiverBank = new("5f6a46");

    static readonly Color TreeDark = new("2b4a30"), TreeMid = new("3d6a44"), TreeLight = new("5b8a58"), Trunk = new("5a3a22");
    static readonly Color Soil = new("7a5a36"), Wheat = new("c2b04e"), Greens = new("7aa83a"), Road = new("8a6a44");
    static readonly Color Foam = new("cfe3ea"), Rock = new("6e665c"), RockLight = new("a39a8c"), SnowCap = new("eeeeea");

    static readonly string[] Tree = [".ggg.", "gLggg", "ggggd", ".gdd.", "..t..", "..t.."];

    // Tile offsets around a city, nearest first, out to radius 4.
    static readonly (int dx, int dy)[] Ring = Enumerable.Range(-4, 9)
        .SelectMany(dy => Enumerable.Range(-4, 9).Select(dx => (dx, dy)))
        .Where(o => (o.dx != 0 || o.dy != 0) && o.dx * o.dx + o.dy * o.dy <= 17)
        .OrderBy(o => o.dx * o.dx + o.dy * o.dy).ThenBy(o => o.dy).ThenBy(o => o.dx).ToArray();

    public GroundArt(World world) => w = world;

    static uint Hash(int x, int y, int k)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + k * 1442695041);
        h = (h ^ (h >> 13)) * 1274126177u;
        return h ^ (h >> 16);
    }

    static float Rand(int x, int y, int k) => (Hash(x, y, k) & 0xFFFF) / 65535f;

    Color Base(int i) => Palette.Terrain(w, i);

    void Put(int x, int y, Color c)
    {
        if (x < 0 || y < 0 || x >= GW || y >= GH) return;
        int k = (y * GW + x) * 3;
        Ground[k] = (byte)(Mathf.Clamp(c.R, 0, 1) * 255);
        Ground[k + 1] = (byte)(Mathf.Clamp(c.G, 0, 1) * 255);
        Ground[k + 2] = (byte)(Mathf.Clamp(c.B, 0, 1) * 255);
    }

    void PutDecor(int x, int y, Color c)
    {
        if (x < 0 || y < 0 || x >= GW || y >= GH) return;
        int k = (y * GW + x) * 4;
        Decor[k] = (byte)(c.R * 255);
        Decor[k + 1] = (byte)(c.G * 255);
        Decor[k + 2] = (byte)(c.B * 255);
        Decor[k + 3] = (byte)(c.A * 255);
    }

    // ---------------------------------------------------------------- terrain

    public void PaintAll()
    {
        for (int i = 0; i < World.N; i++) PaintTile(i);
    }

    /// <summary>Repaints changed tiles and their neighbours (whose edges blend into them).</summary>
    public void Repaint(IEnumerable<int> tiles)
    {
        RebuildTrees();
        var set = new HashSet<int>();
        foreach (int i in tiles)
        {
            int x = i % World.W, y = i / World.W;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (World.InBounds(x + dx, y + dy)) set.Add(World.Idx(x + dx, y + dy));
        }
        foreach (int i in set) PaintTile(i);
    }

    void PaintTile(int i)
    {
        int tx = i % World.W, ty = i / World.W, ox = tx * P, oy = ty * P;
        var t = (Terrain)w.Terr[i];
        var b = Base(i);
        WaterMask[i] = t == Terrain.Deep ? (byte)255 : t == Terrain.Shallow ? (byte)140 : (byte)0;

        for (int py = 0; py < P; py++)
            for (int px = 0; px < P; px++)
            {
                int gx = ox + px, gy = oy + py;
                var c = b * (0.95f + 0.08f * Rand(gx, gy, 1));
                c.A = 1;
                // Soften borders between terrains by borrowing the neighbour's colour on edge pixels.
                int nx = px == 0 ? tx - 1 : px == P - 1 ? tx + 1 : tx;
                int ny = py == 0 ? ty - 1 : py == P - 1 ? ty + 1 : ty;
                if ((nx != tx || ny != ty) && World.InBounds(nx, ny))
                {
                    int j = World.Idx(nx, ny);
                    if (w.Terr[j] != w.Terr[i] && Rand(gx, gy, 2) < 0.45f) c = Base(j);
                }
                Put(gx, gy, c);
            }

        switch (t)
        {
            case Terrain.Grass:
                // A few soft tufts, not a carpet of them: open grass reads calmer.
                for (int k = 0; k < 2; k++)
                {
                    int x = ox + (int)(Rand(tx, ty, 10 + k) * 7), y = oy + 1 + (int)(Rand(tx, ty, 20 + k) * 6);
                    Put(x, y, b.Darkened(0.14f));
                    Put(x, y - 1, b.Lightened(0.08f));
                }
                if (Rand(tx, ty, 30) < 0.05f)
                    Put(ox + 1 + (int)(Rand(tx, ty, 31) * 6), oy + 1 + (int)(Rand(tx, ty, 32) * 6), Rand(tx, ty, 33) < 0.5f ? new Color("e8d36a") : new Color("e7a0c0"));
                break;
            case Terrain.Sand:
                for (int k = 0; k < 3; k++) Put(ox + (int)(Rand(tx, ty, 40 + k) * 8), oy + (int)(Rand(tx, ty, 50 + k) * 8), b.Darkened(0.12f));
                break;
            case Terrain.Desert:
                for (int k = 0; k < 2; k++)
                {
                    int x = ox + (int)(Rand(tx, ty, 60 + k) * 4), y = oy + 2 + k * 3;
                    for (int d = 0; d < 4; d++) Put(x + d, y, b.Lightened(0.12f));
                }
                if (Rand(tx, ty, 65) < 0.08f)
                {
                    int x = ox + 3, y = oy + 3;
                    for (int d = 0; d < 3; d++) Put(x, y + d, new Color("5f8a3a"));
                    Put(x - 1, y + 1, new Color("5f8a3a"));
                }
                break;
            case Terrain.Tundra:
            case Terrain.Snow:
                for (int k = 0; k < 4; k++)
                    Put(ox + (int)(Rand(tx, ty, 70 + k) * 8), oy + (int)(Rand(tx, ty, 80 + k) * 8), t == Terrain.Snow ? new Color("c9d4dc") : b.Lightened(0.2f));
                break;
            case Terrain.Forest:
                DrawTree(ox + (int)(Rand(tx, ty, 90) * 2), oy + 1 + (int)(Rand(tx, ty, 91) * 2), Rand(tx, ty, 92));
                if (Rand(tx, ty, 93) < 0.6f) DrawTree(ox + 3 + (int)(Rand(tx, ty, 94) * 1), oy + (int)(Rand(tx, ty, 95) * 2), Rand(tx, ty, 96));
                break;
            case Terrain.Hills:
                for (int x = 1; x < 7; x++)
                {
                    int h = x is 1 or 6 ? 1 : x is 2 or 5 ? 2 : 3;
                    for (int y = 0; y < h; y++) Put(ox + x, oy + 5 - y, x < 4 ? b.Lightened(0.14f) : b.Darkened(0.12f));
                }
                break;
            case Terrain.Mountain:
                for (int y = 0; y < 7; y++)
                    for (int x = 3 - y / 2; x <= 4 + y / 2; x++)
                    {
                        var c = x <= 3 ? RockLight : Rock;
                        if (y < 2 && w.Shade[i] > 1.0f) c = SnowCap;
                        Put(ox + x, oy + y + 1, c);
                    }
                break;
            case Terrain.Deep:
            case Terrain.Shallow:
                PaintSurf(i, tx, ty, ox, oy, b);
                break;
        }
        if (w.IsRiver(i)) PaintRiver(i, tx, ty);
    }

    /// <summary>
    /// A river tile: from a wandering point near its middle, a channel runs to the edge it flows out of and to every
    /// edge a tributary flows in by. Edge crossings are shared with the neighbour, so the channel joins up; it widens
    /// with the water it carries and has a darker bank and a glint of light.
    /// </summary>
    void PaintRiver(int i, int tx, int ty)
    {
        int ox = tx * P, oy = ty * P;
        var mid = new Vector2(3.5f + (Rand(tx, ty, 300) - 0.5f) * 2.2f, 3.5f + (Rand(tx, ty, 301) - 0.5f) * 2.2f);
        float width = 2f + Math.Min(2.6f, w.RiverFlow[i] / 7f);
        var ends = new List<(Vector2 at, float width)>();
        void ToNeighbour(int j, float wdt)
        {
            int dx = j % World.W - tx, dy = j / World.W - ty;
            if (Math.Abs(dx) + Math.Abs(dy) != 1) return;
            // The crossing point along the shared edge, the same for both tiles.
            int a = Math.Min(i, j), b2 = Math.Max(i, j);
            float along = 3.5f + (Rand(a, b2, 302) - 0.5f) * 3f;
            var edge = dx != 0 ? new Vector2(dx > 0 ? 7.99f : 0f, along) : new Vector2(along, dy > 0 ? 7.99f : 0f);
            ends.Add((edge, wdt));
        }
        ToNeighbour(w.RiverNext[i], width);
        foreach (int j in new[] { i - 1, i + 1, i - World.W, i + World.W })
            if (j >= 0 && j < World.N && w.RiverNext[j] == i) ToNeighbour(j, 2f + Math.Min(2.6f, w.RiverFlow[j] / 7f));
        foreach (var (at, wdt) in ends)
            for (float t = 0; t <= 1; t += 0.08f)
            {
                var c = mid.Lerp(at, t);
                float r = wdt / 2;
                for (int py = (int)(c.Y - r - 1); py <= (int)(c.Y + r + 1); py++)
                    for (int px = (int)(c.X - r - 1); px <= (int)(c.X + r + 1); px++)
                    {
                        if (px < 0 || py < 0 || px >= P || py >= P) continue;
                        float d = new Vector2(px + 0.5f, py + 0.5f).DistanceTo(c);
                        int gx = ox + px, gy = oy + py;
                        if (d <= r) { Put(gx, gy, Rand(gx, gy, 303) < 0.12f ? RiverLight : RiverWater); riverPix[gy * GW + gx] = true; }
                        else if (d <= r + 0.8f && !riverPix[gy * GW + gx]) Put(gx, gy, RiverBank);
                    }
            }
    }

    void DrawTree(int x0, int y0, float variant)
    {
        var mid = variant < 0.5f ? TreeMid : TreeMid.Lerp(TreeLight, 0.3f);
        for (int y = 0; y < Tree.Length; y++)
            for (int x = 0; x < Tree[y].Length; x++)
            {
                char ch = Tree[y][x];
                if (ch == '.') continue;
                Put(x0 + x, y0 + y, ch switch { 'L' => TreeLight, 'd' => TreeDark, 't' => Trunk, _ => mid });
            }
    }

    void PaintSurf(int i, int tx, int ty, int ox, int oy, Color b)
    {
        for (int k = 0; k < 2; k++)
            Put(ox + (int)(Rand(tx, ty, 100 + k) * 8), oy + (int)(Rand(tx, ty, 110 + k) * 8), b.Lightened(0.08f));
        (int dx, int dy)[] dirs = [(-1, 0), (1, 0), (0, -1), (0, 1)];
        foreach (var (dx, dy) in dirs)
        {
            int nx = tx + dx, ny = ty + dy;
            if (!World.InBounds(nx, ny) || w.Terr[World.Idx(nx, ny)] <= (byte)Terrain.Shallow) continue;
            for (int s = 0; s < P; s++)
            {
                if (Rand(tx * 8 + s, ty * 8 + dx + dy * 3, 120) > 0.6f) continue;
                int px = dx == -1 ? 0 : dx == 1 ? P - 1 : s;
                int py = dy == -1 ? 0 : dy == 1 ? P - 1 : s;
                Put(ox + px, oy + py, Foam);
                int ix = dx == -1 ? 1 : dx == 1 ? P - 2 : s, iy = dy == -1 ? 1 : dy == 1 ? P - 2 : s;
                if (Rand(ox + ix, oy + iy, 121) < 0.35f) Put(ox + ix, oy + iy, Foam.Lerp(b, 0.5f));
            }
        }
    }

    // ---------------------------------------------------------------- settlements

    /// <summary>Redraws roads, fields and houses for every city from its current size and land.</summary>
    public void PaintDecor()
    {
        Array.Clear(Decor);
        Array.Clear(used);
        Houses.Clear();
        Fields.Clear();
        foreach (var c in w.Cities)
        {
            used[World.Idx(c.X, c.Y)] = 1;
            foreach (var s in c.Structures) used[World.Idx(s.X, s.Y)] = 1; // keep houses and fields off the buildings
        }
        foreach (var r in w.Ruins)
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (World.InBounds(r.X + dx, r.Y + dy)) used[World.Idx(r.X + dx, r.Y + dy)] = 1; // nobody farms the ashes

        roadTiles.Clear();
        foreach (var c in w.Cities)
        {
            var near = w.Cities.Where(o => o != c && o.Nation == c.Nation)
                .Select(o => (o, d: (o.X - c.X) * (o.X - c.X) + (o.Y - c.Y) * (o.Y - c.Y)))
                .Where(x => x.d <= 14 * 14).OrderBy(x => x.d).Take(2);
            foreach (var (o, _) in near) DrawRoad(c.X, c.Y, o.X, o.Y);
        }

        // Villages grow like real ones: a little square with a well beside the town, houses strung along the roads
        // and gathered near the centre, then fields of every size, fenced, beyond them.
        foreach (var c in w.Cities)
        {
            var n = w.Nations[c.Nation];
            if (c.Stockpile >= 0)
            {
                PaintVillage(c, n);
                continue;
            }
            int houses = Mathf.Clamp((int)(c.Pop / 28), 1, 16);
            int fields = Mathf.Clamp((int)(c.Pop / 40), 0, 10);
            bool Free(int x, int y)
            {
                if (!World.InBounds(x, y)) return false;
                int i = World.Idx(x, y);
                var t = (Terrain)w.Terr[i];
                return used[i] == 0 && w.Owner[i] == n.Id && t > Terrain.Shallow && t is not (Terrain.Mountain or Terrain.Snow);
            }

            if (c.Pop >= 60)
                foreach (var (dx, dy) in new[] { (0, 1), (1, 0), (-1, 0), (0, -1) })
                    if (Free(c.X + dx, c.Y + dy)) { DrawSquare(c.X + dx, c.Y + dy); used[World.Idx(c.X + dx, c.Y + dy)] = 1; break; }

            // Nearest first, but a tile on a road counts as two steps closer.
            var order = Ring.Select(o => (o, score: o.dx * o.dx + o.dy * o.dy - (roadTiles.Contains(World.InBounds(c.X + o.dx, c.Y + o.dy) ? World.Idx(c.X + o.dx, c.Y + o.dy) : -1) ? 4 : 0) + Rand(c.X + o.dx, c.Y + o.dy, 205) * 1.5f))
                .OrderBy(o => o.score).Select(o => o.o);
            foreach (var (dx, dy) in order)
            {
                if (houses <= 0) break;
                int x = c.X + dx, y = c.Y + dy;
                if (!Free(x, y)) continue;
                used[World.Idx(x, y)] = 1;
                // One to three houses to a tile, wherever they fit, never in a grid.
                int here = Math.Min(houses, 1 + (int)(Rand(x, y, 206) * 2.6f));
                for (int k = 0; k < here; k++)
                    Houses.Add(new HouseSpot(x + 0.18f + Rand(x, y, 210 + k) * 0.64f, y + 0.5f + Rand(x, y, 220 + k) * 0.55f, n.Race, n.Id, (int)(Hash(x, y, 230 + k) % 3)));
                houses -= here;
            }
            foreach (var (dx, dy) in Ring)
            {
                if (fields <= 0) break;
                int x = c.X + dx, y = c.Y + dy;
                if (!Free(x, y) || (Terrain)w.Terr[World.Idx(x, y)] is not (Terrain.Grass or Terrain.Sand or Terrain.Desert or Terrain.Tundra)) continue;
                used[World.Idx(x, y)] = 1;
                DrawField(x, y);
                fields--;
            }
        }
        Houses.Sort((a, b) => a.Y.CompareTo(b.Y));
        JoinFields();
        RebuildTrees();
    }

    const int OakSmall = 0, OakLarge = 1, Pine = 2, Birch = 3;

    /// <summary>
    /// Trees where the land is wooded, thinning out onto the grass around it and now and then standing alone,
    /// but never where someone has built.
    /// </summary>
    void RebuildTrees()
    {
        Trees.Clear();
        var clearings = new bool[World.N]; // a town's seat is wider than its tile, and no tree should stand in front of it
        foreach (var c in w.Cities)
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    if (World.InBounds(c.X + dx, c.Y + dy)) clearings[World.Idx(c.X + dx, c.Y + dy)] = true;
        for (int i = 0; i < World.N; i++)
        {
            if (used[i] != 0 || clearings[i]) continue;
            int x = i % World.W, y = i / World.W, count;
            var terrain = (Terrain)w.Terr[i];
            if (terrain == Terrain.Forest) count = 2 + (int)(Rand(x, y, 240) * 2);
            else if (terrain == Terrain.Grass) count = Rand(x, y, 241) < (NextToForest(x, y) ? 0.3f : 0.012f) ? 1 : 0;
            else continue;
            // Woods are of one kind for a stretch: pine in places, oak with some birch in others.
            bool pines = Rand(x / 7, y / 7, 242) < 0.35f;
            for (int k = 0; k < count; k++)
            {
                float roll = Rand(x, y, 250 + k);
                int kind = pines ? (roll < 0.85f ? Pine : OakSmall) : roll < 0.45f ? OakSmall : roll < 0.85f ? OakLarge : Birch;
                Trees.Add(new TreeSpot(x + 0.15f + Rand(x, y, 260 + k) * 0.7f, y + 0.3f + Rand(x, y, 270 + k) * 0.7f, kind,
                    0.8f + Rand(x, y, 280 + k) * 0.45f, 0.76f + Rand(x, y, 290 + k) * 0.14f));
            }
        }
        Trees.Sort((a, b) => a.Y.CompareTo(b.Y));
    }

    bool NextToForest(int x, int y)
    {
        for (int d = 0; d < 4; d++)
        {
            int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
            if (World.InBounds(nx, ny) && (Terrain)w.Terr[World.Idx(nx, ny)] == Terrain.Forest) return true;
        }
        return false;
    }

    /// <summary>Tells each plot which sides touch another plot, so they read as one field, and orders them back to front.</summary>
    void JoinFields()
    {
        var plots = Fields.Select(f => World.Idx(f.Plot.X, f.Plot.Y)).ToHashSet();
        bool Plot(int x, int y) => World.InBounds(x, y) && plots.Contains(World.Idx(x, y));
        for (int i = 0; i < Fields.Count; i++)
        {
            var b = Fields[i].Plot;
            int edges = (Plot(b.X - 1, b.Y) ? FieldArt.West : 0) | (Plot(b.X + 1, b.Y) ? FieldArt.East : 0)
                | (Plot(b.X, b.Y - 1) ? FieldArt.North : 0) | (Plot(b.X, b.Y + 1) ? FieldArt.South : 0);
            Fields[i] = Fields[i] with { Edges = edges };
        }
        Fields.Sort((a, b) => a.Plot.Y.CompareTo(b.Plot.Y));
    }

    /// <summary>A lived-in town: its fields, houses and building sites exactly where its people put them.</summary>
    void PaintVillage(City c, Nation n)
    {
        foreach (int id in c.Buildings)
        {
            var b = w.Buildings[id];
            if (b.Gone || b.Kind == BuildingKind.Stockpile) continue;
            used[World.Idx(b.X, b.Y)] = 1;
            if (b.Kind == BuildingKind.Farm)
            {
                Fields.Add(new FieldSpot(b, CropOn(b, n), 0, (int)(Hash(b.X, b.Y, 222) % FieldArt.Variants)));
            }
            else
            {
                if (!b.Done) DrawSite(b.X, b.Y);
                Houses.Add(new HouseSpot(b.X + 0.5f, b.Y + 0.85f, n.Race, n.Id, b.Variant, b.Done ? 1 : 0.35f));
            }
        }
    }

    /// <summary>What a plot grows, fixed by where it lies: rice beside a river, fruit for sylvans, grain and vegetables elsewhere.</summary>
    Crop CropOn(Building b, Nation n)
    {
        float roll = Rand(b.X / 3, b.Y / 3, 210); // judged over a small area, so neighbours tend to sow the same crop
        if (w.RaceOf(n).Key == "sylvan") return roll < 0.7f ? Crop.Orchard : Crop.Vineyard; // sylvans tend fruit groves, not ploughed rows
        for (int d = 0; d < 4; d++)
        {
            int x = b.X + (d == 0 ? 1 : d == 1 ? -1 : 0), y = b.Y + (d == 2 ? 1 : d == 3 ? -1 : 0);
            if (World.InBounds(x, y) && w.IsRiver(World.Idx(x, y))) return Crop.Rice;
        }
        return roll < 0.6f ? Crop.Wheat : roll < 0.8f ? Crop.Vegetables : Crop.Potatoes;
    }

    /// <summary>A building site: the plot marked out with stakes and planks laid ready.</summary>
    void DrawSite(int tx, int ty)
    {
        int ox = tx * P, oy = ty * P;
        var stake = new Color("6a4a2c");
        for (int py = 1; py < P - 1; py++)
            for (int px = 1; px < P - 1; px++)
                PutDecor(ox + px, oy + py, (px == 1 || py == 1 || px == P - 2 || py == P - 2) && (px + py) % 2 == 0 ? stake : Soil with { A = 0.55f });
        for (int px = 2; px < 6; px++) PutDecor(ox + px, oy + 5, Plank);
    }

    readonly HashSet<int> roadTiles = [];
    static readonly Color Plank = new("a8845a"), Rail = new("4a3424");

    /// <summary>A small packed-earth square with a stone well in the middle.</summary>
    void DrawSquare(int tx, int ty)
    {
        int ox = tx * P, oy = ty * P;
        var ground = Road.Lightened(0.25f);
        for (int py = 1; py < P - 1; py++)
            for (int px = 1; px < P - 1; px++)
                if ((px - 3.5f) * (px - 3.5f) + (py - 3.5f) * (py - 3.5f) <= 9.5f) PutDecor(ox + px, oy + py, ground with { A = 0.9f });
        var stone = new Color("8e8a80");
        foreach (var (px, py) in new[] { (3, 2), (4, 2), (2, 3), (5, 3), (2, 4), (5, 4), (3, 5), (4, 5) }) PutDecor(ox + px, oy + py, stone);
        foreach (var (px, py) in new[] { (3, 3), (4, 3), (3, 4), (4, 4) }) PutDecor(ox + px, oy + py, new Color("2b3a44"));
        PutDecor(ox + 3, oy + 1, new Color("5a3a22")); PutDecor(ox + 4, oy + 1, new Color("5a3a22")); // the winch
    }

    void DrawRoad(int x0, int y0, int x1, int y1)
    {
        int ax = x0 * P + P / 2, ay = y0 * P + P / 2, bx = x1 * P + P / 2, by = y1 * P + P / 2;
        int dx = Math.Abs(bx - ax), dy = -Math.Abs(by - ay), sx = ax < bx ? 1 : -1, sy = ay < by ? 1 : -1, err = dx + dy;
        var col = Road with { A = 0.85f };
        while (true)
        {
            int tile = World.Idx(Math.Clamp(ax / P, 0, World.W - 1), Math.Clamp(ay / P, 0, World.H - 1));
            roadTiles.Add(tile);
            if (w.Terr[tile] > (byte)Terrain.Shallow)
            {
                bool overRiver = ax >= 0 && ay >= 0 && ax < GW && ay < GH && riverPix[ay * GW + ax];
                if (overRiver)
                {
                    // A little wooden bridge: planks with a dark rail either side.
                    PutDecor(ax, ay, Plank); PutDecor(ax + 1, ay, Plank); PutDecor(ax, ay + 1, Plank); PutDecor(ax + 1, ay + 1, Plank);
                    PutDecor(ax - 1, ay, Rail); PutDecor(ax + 2, ay, Rail); PutDecor(ax, ay - 1, Rail); PutDecor(ax + 1, ay + 2, Rail);
                }
                else
                {
                    PutDecor(ax, ay, col);
                    PutDecor(ax + 1, ay, col);
                    PutDecor(ax, ay + 1, col with { A = 0.5f });
                }
            }
            if (ax == bx && ay == by) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; ax += sx; }
            if (e2 <= dx) { err += dx; ay += sy; }
        }
    }

    /// <summary>
    /// A field of its own size within the tile: wheat or greens in rows, a vegetable patch or a small orchard,
    /// most of them fenced with a gap for the gate.
    /// </summary>
    void DrawField(int tx, int ty, bool grove = false)
    {
        int ox = tx * P, oy = ty * P;
        int x0 = (int)(Rand(tx, ty, 212) * 2), y0 = (int)(Rand(tx, ty, 213) * 2);
        int x1 = P - 1 - (int)(Rand(tx, ty, 214) * 2), y1 = P - 1 - (int)(Rand(tx, ty, 215) * 2);
        float kind = grove ? 0.9f : Rand(tx, ty, 210); // sylvans tend fruit groves, not ploughed rows
        bool rowsAcross = Rand(tx, ty, 211) < 0.5f;
        for (int py = y0 + 1; py < y1; py++)
            for (int px = x0 + 1; px < x1; px++)
            {
                Color c;
                if (kind < 0.45f) c = (rowsAcross ? py : px) % 2 == 1 ? Wheat : Soil;                                    // wheat
                else if (kind < 0.7f) c = (rowsAcross ? py : px) % 2 == 1 ? Greens : Soil;                               // greens
                else if (kind < 0.85f) c = Rand(ox + px, oy + py, 216) < 0.35f ? new Color("c9503a") : Rand(ox + px, oy + py, 217) < 0.5f ? Greens : Soil; // vegetables
                else c = Soil.Lerp(Greens, 0.6f);                                                                        // orchard grass
                PutDecor(ox + px, oy + py, c);
            }
        if (kind >= 0.85f)
            for (int k = 0; k < 3; k++)
            {
                int px = ox + x0 + 2 + k * 2, py = oy + y0 + 2 + (k % 2) * 2;
                PutDecor(px, py, TreeMid); PutDecor(px + 1, py, TreeLight); PutDecor(px, py - 1, TreeLight); PutDecor(px, py + 1, Trunk);
            }
        if (Rand(tx, ty, 218) < 0.7f)
        {
            var fence = new Color("7a5a3a");
            int gate = (int)(Rand(tx, ty, 219) * 4);
            for (int px = x0; px <= x1; px++)
            {
                if (!(gate == 0 && px == (x0 + x1) / 2)) PutDecor(ox + px, oy + y0, fence);
                if (!(gate == 1 && px == (x0 + x1) / 2)) PutDecor(ox + px, oy + y1, fence);
            }
            for (int py = y0; py <= y1; py++)
            {
                if (!(gate == 2 && py == (y0 + y1) / 2)) PutDecor(ox + x0, oy + py, fence);
                if (!(gate == 3 && py == (y0 + y1) / 2)) PutDecor(ox + x1, oy + py, fence);
            }
        }
    }
}

public enum Crop : byte { Wheat, Rice, Vegetables, Potatoes, Orchard, Vineyard }

public readonly record struct FieldSpot(Building Plot, Crop Crop, int Edges, int Variant);

public readonly record struct TreeSpot(float X, float Y, int Kind, float Size, float Shade);

public readonly record struct HouseSpot(float X, float Y, int Race, int Nation, int Variant, float Alpha = 1);
