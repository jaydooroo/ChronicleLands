using Chronicle.Sim;
using Chronicle.Sim.Core;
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

    readonly World w;
    readonly byte[] used = new byte[World.N];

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
    }

    readonly HashSet<int> roadTiles = [];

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
                PutDecor(ax, ay, col);
                PutDecor(ax + 1, ay, col);
                PutDecor(ax, ay + 1, col with { A = 0.5f });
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
    void DrawField(int tx, int ty)
    {
        int ox = tx * P, oy = ty * P;
        int x0 = (int)(Rand(tx, ty, 212) * 2), y0 = (int)(Rand(tx, ty, 213) * 2);
        int x1 = P - 1 - (int)(Rand(tx, ty, 214) * 2), y1 = P - 1 - (int)(Rand(tx, ty, 215) * 2);
        float kind = Rand(tx, ty, 210);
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

public readonly record struct HouseSpot(float X, float Y, int Race, int Nation, int Variant);
