using Chronicle.Sim;
using Chronicle.Sim.Core;
using Godot;

namespace ChronicleLands;

/// <summary>
/// Paints the world at 8×8 pixels per tile: terrain detail (tufts, trees, peaks, surf) into <see cref="Ground"/>,
/// and the visible life of cities (houses, fields, roads) into <see cref="Decor"/>.
/// Pixels are chosen from a position hash, so the same world always looks the same.
/// </summary>
public sealed class GroundArt
{
    public const int P = 8;
    public const int GW = World.W * P, GH = World.H * P;

    public byte[] Ground { get; } = new byte[GW * GH * 3];
    public byte[] Decor { get; } = new byte[GW * GH * 4];
    public byte[] WaterMask { get; } = new byte[World.N];

    readonly World w;
    readonly byte[] used = new byte[World.N];

    static readonly Color TreeDark = new("2f5a28"), TreeMid = new("3f7a34"), TreeLight = new("5b9a42"), Trunk = new("5a3a22");
    static readonly Color Soil = new("7a5a36"), Wheat = new("c2b04e"), Greens = new("7aa83a"), Road = new("8a6a44");
    static readonly Color Foam = new("cfe3ea"), Rock = new("6e665c"), RockLight = new("a39a8c"), SnowCap = new("eeeeea");

    static readonly string[] Tree = [".ggg.", "gLggg", "ggggd", ".gdd.", "..t..", "..t.."];

    // Small houses per race for the streets around a city; 'c' is the nation colour.
    static readonly string[][] Houses =
    [
        ["..c..", ".ccc.", "ccccc", ".wdw.", ".www."],
        [".gLg.", "gggdg", ".gcg.", "..w..", ".wdw."],
        ["..M..", ".MwM.", "MwwwM", "MwdwM"],
        ["..k..", ".cwc.", "cwdwc", "wwwww"],
    ];
    static readonly Color[] HouseWall = [new("d8cfb8"), new("6b4a2b"), new("8b8f94"), new("a07850")];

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
                for (int k = 0; k < 4; k++)
                {
                    int x = ox + (int)(Rand(tx, ty, 10 + k) * 7), y = oy + 1 + (int)(Rand(tx, ty, 20 + k) * 6);
                    Put(x, y, b.Darkened(0.22f));
                    Put(x, y - 1, b.Lightened(0.12f));
                }
                if (Rand(tx, ty, 30) < 0.1f)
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
        foreach (var c in w.Cities) used[World.Idx(c.X, c.Y)] = 1;

        foreach (var c in w.Cities)
        {
            var near = w.Cities.Where(o => o != c && o.Nation == c.Nation)
                .Select(o => (o, d: (o.X - c.X) * (o.X - c.X) + (o.Y - c.Y) * (o.Y - c.Y)))
                .Where(x => x.d <= 14 * 14).OrderBy(x => x.d).Take(2);
            foreach (var (o, _) in near) DrawRoad(c.X, c.Y, o.X, o.Y);
        }

        foreach (var c in w.Cities)
        {
            var n = w.Nations[c.Nation];
            int houses = Mathf.Clamp((int)(c.Pop / 28), 1, 16);
            int fields = Mathf.Clamp((int)(c.Pop / 40), 0, 10);
            var nationColor = Palette.Of(n);
            foreach (var (dx, dy) in Ring)
            {
                if (houses <= 0 && fields <= 0) break;
                int x = c.X + dx, y = c.Y + dy;
                if (!World.InBounds(x, y)) continue;
                int i = World.Idx(x, y);
                var t = (Terrain)w.Terr[i];
                if (used[i] != 0 || w.Owner[i] != n.Id || t <= Terrain.Shallow || t is Terrain.Mountain or Terrain.Snow) continue;
                if (houses > 0)
                {
                    used[i] = 1;
                    DrawHouse(n.Race, x * P + 1 + (int)(Rand(x, y, 200) * 2), y * P + 2, nationColor);
                    if (houses > 1) DrawHouse(n.Race, x * P + 4, y * P + 4 - (int)(Rand(x, y, 201) * 3), nationColor);
                    houses -= 2;
                }
                else if (fields > 0 && t is Terrain.Grass or Terrain.Sand or Terrain.Desert or Terrain.Tundra)
                {
                    used[i] = 1;
                    DrawField(x, y);
                    fields--;
                }
            }
        }
    }

    void DrawRoad(int x0, int y0, int x1, int y1)
    {
        int ax = x0 * P + P / 2, ay = y0 * P + P / 2, bx = x1 * P + P / 2, by = y1 * P + P / 2;
        int dx = Math.Abs(bx - ax), dy = -Math.Abs(by - ay), sx = ax < bx ? 1 : -1, sy = ay < by ? 1 : -1, err = dx + dy;
        var col = Road with { A = 0.85f };
        while (true)
        {
            int tile = World.Idx(Math.Clamp(ax / P, 0, World.W - 1), Math.Clamp(ay / P, 0, World.H - 1));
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

    void DrawField(int tx, int ty)
    {
        var crop = Rand(tx, ty, 210) < 0.5f ? Wheat : Greens;
        bool rowsAcross = Rand(tx, ty, 211) < 0.5f;
        for (int py = 1; py < P - 1; py++)
            for (int px = 1; px < P - 1; px++)
            {
                bool cropLine = (rowsAcross ? py : px) % 2 == 1;
                PutDecor(tx * P + px, ty * P + py, cropLine ? crop : Soil);
            }
    }

    void DrawHouse(int race, int x0, int y0, Color nation)
    {
        var map = Houses[Math.Clamp(race, 0, Houses.Length - 1)];
        var wall = HouseWall[Math.Clamp(race, 0, HouseWall.Length - 1)];
        for (int y = 0; y < map.Length; y++)
            for (int x = 0; x < map[y].Length; x++)
            {
                char ch = map[y][x];
                if (ch == '.') continue;
                var c = ch switch
                {
                    'c' => nation, 'w' => wall, 'd' => new Color("2e2318"), 'k' => new Color("1b1712"),
                    'g' => TreeMid, 'L' => TreeLight, 'M' => new Color("5f6368"), _ => wall,
                };
                PutDecor(x0 + x, y0 + y, c);
            }
    }
}
