using Godot;

namespace ChronicleLands;

/// <summary>A sprite in two layers: the body keeps its colours, the cloth layer is white and tinted with the nation colour.</summary>
public sealed record SpritePair(ImageTexture Body, ImageTexture Cloth, int Width, int Height);

/// <summary>
/// Pixel art authored as character maps and baked into textures at startup, so the game ships without image assets.
/// Map legend: '.' empty, 'c' nation cloth, 's' skin, 'h' hair, 'w' race material (plaster, bark, stone, hide),
/// 'k' outline, 'b' wood, 'd' door, 'y' light, 'g'/'G' leaves, 't' tusk, 'f' pole, 'm'/'M' stone.
/// </summary>
public static class Sprites
{
    static readonly Dictionary<char, Color> Common = new()
    {
        ['k'] = new("1b1712"), ['b'] = new("6b4a2b"), ['d'] = new("2e2318"), ['y'] = new("f3d36b"),
        ['g'] = new("5b9a42"), ['G'] = new("3b6b2c"), ['t'] = new("efe6cf"), ['f'] = new("2a2a2a"),
        ['m'] = new("8b8f94"), ['M'] = new("5f6368"),
    };

    // skin, hair, material — indexed like the races in races.json
    static readonly (Color s, Color h, Color w)[] RaceColors =
    [
        (new("e8b98f"), new("5a3a22"), new("d8cfb8")),
        (new("f1dcc0"), new("c9b46a"), new("6b4a2b")),
        (new("d9a77e"), new("b8b2aa"), new("8b8f94")),
        (new("7d8f4e"), new("2e2a22"), new("a07850")),
    ];

    static readonly string[][] VillagerMaps =
    [
        [".hhh.", ".sss.", "ccccc", "scccs", ".ccc.", ".c.c.", ".k.k."],
        ["..c..", ".ccc.", "sssss", ".ccc.", "scccs", ".ccc.", ".k.k."],
        [".www.", ".sss.", ".hhh.", "ccccc", "scccs", ".k.k."],
        [".hhh.", "sssss", ".tst.", "ccccc", "scccs", ".c.c.", ".k.k."],
    ];

    // Per race: hamlet, town, city, capital.
    static readonly string[][][] BuildingMaps =
    [
        [ // human: plaster houses, a stone keep for the capital
            ["....c....", "...ccc...", "..ccccc..", ".ccccccc.", "..wwwww..", "..wwdww..", "..wwdww.."],
            ["..c.....c..", ".ccc...ccc.", "ccccc.ccccc", ".www...www.", ".wyw...wdw.", ".wdw...www."],
            [".....c.....", "....ccc....", "...ccccc...", ".c..wyw..c.", "ccc.www.ccc", "wwwwwdwwwww", "wywwwdwwwyw", "wwwwwwwwwww"],
            ["cc.........", "ccc........", "f..........", "fm.m.m.m.m.", "fmmmmmmmmm.", ".mymMmMmym.", ".mmmmmmmmm.", ".mmmmddmmm.", ".mmmmddmmm."],
        ],
        [ // sylvan: houses grown into trees
            ["..GGG..", ".GgggG.", "GgggggG", ".GgcgG.", "...w...", "..wdw.."],
            ["..GGG..GG..", ".GgggGGggG.", "GgggggGgggG", ".GgcgG.GgG.", "...w....w..", "..wdw..wdw."],
            ["...GGGGG...", ".GGgggggGG.", "GgggggggggG", "GggcgggcggG", ".GgggggggG.", "...GGwGG...", "....www....", "....wdw....", "...wwdww..."],
            [".....cc....", ".....c.....", ".....f.....", "...GGfGG...", ".GGgggggGG.", "GgggggggggG", "GggcgggcggG", ".GgggggggG.", "....www....", "....wdw....", "...wwdww..."],
        ],
        [ // stonekin: halls cut into the mountain
            ["...MMM...", "..MwwwM..", ".MwwwwwM.", "MwwwdwwwM", "MwwwdwwwM"],
            ["....MMM....", "...MwwwM...", "..MwwcwwM..", ".MwwwwwwwM.", "MwwwwdwwwwM", "MwwwwdwwwwM"],
            [".....M.....", "....MwM....", "...MwwwM...", "..MwycywM..", ".MwwwwwwwM.", "MwwdwwwdwwM", "MwwdwwwdwwM"],
            [".....cc....", ".....c.....", ".....f.....", "....MfM....", "...MwwwM...", "..MwycywM..", ".MwwwwwwwM.", "MwwwwddwwwM", "MwwwwddwwwM"],
        ],
        [ // tusk: hide tents and a war camp
            ["...k...", "..cwc..", ".cwwwc.", "cwwdwwc"],
            ["..k.....k..", ".cwc...cwc.", "cwwwc.cwwwc", "wwdww.wwdww"],
            [".....k.....", "..k.cwc.k..", ".cwcwwwcwc.", "cwwwwdwwwwc", "wwdwwdwwdww"],
            ["f....k....f", "c...cwc...c", "f..cwwwc..f", "f.cwwwwwc.f", "fcwwwdwwwcf", "wwwwwdwwwww"],
        ],
    ];

    static readonly string[] CartMap = ["...ccc...", "..ccccc..", ".ccccccc.", "bbbbbbbbb", "bkbbbbbkb", ".k.....k."];

    static readonly Dictionary<char, Color> IconColors = new()
    {
        ['k'] = new("1b1712"), ['w'] = new("e8e2d2"), ['y'] = new("d4a84a"), ['g'] = new("9fd46a"), ['n'] = new("c99a3a"),
        ['p'] = new("9b6fc0"), ['b'] = new("7fc4e8"), ['r'] = new("e0603f"), ['m'] = new("b9c4cc"),
    };

    static readonly Dictionary<Tool, string[]> IconMaps = new()
    {
        [Tool.Inspect] = ["..wwww....", ".w....w...", "w......w..", "w......w..", "w......w..", ".w....w...", "..wwwwww..", ".......ww.", "........ww", ".........w"],
        [Tool.Bless] = ["....y.....", "...yyy....", "..y.y.y...", "...yyy....", "..y.y.y...", "...yyy....", "....g.....", "..g.g.g...", "...ggg....", "....g....."],
        [Tool.Famine] = ["..........", ".....n....", "....nn....", "...n.n....", "..n..n.n..", ".....nn...", ".....n....", "...nnnnn..", "..nnnnnnn.", ".........."],
        [Tool.Plague] = ["..pppppp..", ".pppppppp.", "pppppppppp", "pkkppppkkp", "pkkppppkkp", "pppppkpppp", ".pppppppp.", "..pkpkpk..", "..pppppp..", ".........."],
        [Tool.Inspire] = ["....bb....", "....bb....", ".bbbbbbbb.", "..bbbbbb..", "...bbbb...", "..bbbbbb..", "..bb..bb..", ".bb....bb.", "..........", ".........."],
        [Tool.Discord] = [".....rrr..", "....rrr...", "...rrr....", "..rrrrrr..", ".....rr...", "....rr....", "...rr.....", "..rr......", ".r........", ".........."],
        [Tool.Peace] = ["..........", ".ww.......", "wwww...g..", ".wwwwwgg..", "..wwwwwww.", "...wwwwww.", "....www...", ".....w....", "..........", ".........."],
        [Tool.War] = ["r........r", ".m......m.", "..m....m..", "...m..m...", "....mm....", "....mm....", "...m..m...", ".rm....mr.", ".r......r.", "r........r"],
        [Tool.Truce] = [".m........", ".mwwwwww..", ".mwwwwwww.", ".mwwwwww..", ".mwwwww...", ".m........", ".m........", ".m........", ".m........", "mmm......."],
        [Tool.Ally] = ["..........", "..........", ".yyy..yyy.", "y...yy...y", "y..y..y..y", "y..y..y..y", "y...yy...y", ".yyy..yyy.", "..........", ".........."],
        [Tool.BreakAlliance] = ["..........", "..........", ".rrr...rr.", "r...r....r", "r....r...r", "r....r...r", "r...r....r", ".rrr...rr.", "..........", ".........."],
        [Tool.RaiseLand] = ["....g.....", "...ggg....", "..ggggg...", "....g.....", "....g.....", "..........", "...nnnn...", "..nnnnnn..", ".nnnnnnnn.", "nnnnnnnnnn"],
        [Tool.LowerLand] = ["....b.....", "....b.....", "..bbbbb...", "...bbb....", "....b.....", "..........", "bbbbbbbbbb", ".b.b.b.b.b", "bbbbbbbbbb", ".........."],
        [Tool.PlantForest] = ["....g.....", "...ggg....", "..ggggg...", ".ggggggg..", "..ggggg...", ".ggggggg..", "ggggggggg.", "....n.....", "....n.....", "...nnn...."],
        [Tool.NewTribe] =["....yy....", "...yyyy...", "....yy....", "..yyyyyy..", ".y.yyyy.y.", "...yyyy...", "...y..y...", "...y..y...", "..yy..yy..", ".........."],
    };

    static SpritePair[] villagers = [];
    static SpritePair[][] buildings = [];
    static SpritePair cart = null!;
    static readonly Dictionary<Tool, Texture2D> icons = [];

    public static void Init()
    {
        if (villagers.Length > 0) return;
        villagers = VillagerMaps.Select((m, r) => Bake(m, RaceColors[r])).ToArray();
        buildings = BuildingMaps.Select((tiers, r) => tiers.Select(m => Bake(m, RaceColors[r])).ToArray()).ToArray();
        cart = Bake(CartMap, RaceColors[0]);
        foreach (var (tool, map) in IconMaps) icons[tool] = BakeIcon(map);
    }

    public static SpritePair Villager(int race) => villagers[Math.Clamp(race, 0, villagers.Length - 1)];
    public static SpritePair Building(int race, int tier) => buildings[Math.Clamp(race, 0, buildings.Length - 1)][Math.Clamp(tier, 0, 3)];
    public static SpritePair Cart => cart;
    public static Texture2D? Icon(Tool tool) => icons.GetValueOrDefault(tool);

    static SpritePair Bake(string[] rows, (Color s, Color h, Color w) race)
    {
        int h = rows.Length, w = rows.Max(r => r.Length);
        var body = new byte[w * h * 4];
        var cloth = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                char ch = rows[y][x];
                if (ch == '.') continue;
                int k = (y * w + x) * 4;
                if (ch == 'c') { cloth[k] = cloth[k + 1] = cloth[k + 2] = cloth[k + 3] = 255; continue; }
                var c = ch switch { 's' => race.s, 'h' => race.h, 'w' => race.w, _ => Common.GetValueOrDefault(ch, Colors.Magenta) };
                body[k] = (byte)(c.R * 255);
                body[k + 1] = (byte)(c.G * 255);
                body[k + 2] = (byte)(c.B * 255);
                body[k + 3] = 255;
            }
        return new SpritePair(
            ImageTexture.CreateFromImage(Image.CreateFromData(w, h, false, Image.Format.Rgba8, body)),
            ImageTexture.CreateFromImage(Image.CreateFromData(w, h, false, Image.Format.Rgba8, cloth)), w, h);
    }

    static Texture2D BakeIcon(string[] rows)
    {
        int h = rows.Length, w = rows.Max(r => r.Length);
        var data = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                if (!IconColors.TryGetValue(rows[y][x], out var c)) continue;
                int k = (y * w + x) * 4;
                data[k] = (byte)(c.R * 255);
                data[k + 1] = (byte)(c.G * 255);
                data[k + 2] = (byte)(c.B * 255);
                data[k + 3] = 255;
            }
        var img = Image.CreateFromData(w, h, false, Image.Format.Rgba8, data);
        img.Resize(w * 2, h * 2, Image.Interpolation.Nearest);
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>Draws a two-layer sprite with its bottom centre at <paramref name="foot"/>, <paramref name="px"/> world units per sprite pixel.</summary>
    public static void Draw(CanvasItem canvas, SpritePair sprite, Vector2 foot, float px, Color cloth, float alpha = 1, bool outline = false)
    {
        var size = new Vector2(sprite.Width * px, sprite.Height * px);
        var rect = new Rect2(foot - new Vector2(size.X / 2, size.Y), size);
        if (outline)
        {
            // A one-pixel dark silhouette keeps buildings readable on territory of the same colour.
            var ink = new Color(0.07f, 0.06f, 0.05f, 0.85f * alpha);
            foreach (var d in new[] { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down })
            {
                var r = new Rect2(rect.Position + d * px, rect.Size);
                canvas.DrawTextureRect(sprite.Body, r, false, ink);
                canvas.DrawTextureRect(sprite.Cloth, r, false, ink);
            }
        }
        canvas.DrawTextureRect(sprite.Body, rect, false, new Color(1, 1, 1, alpha));
        canvas.DrawTextureRect(sprite.Cloth, rect, false, cloth with { A = alpha });
    }
}
