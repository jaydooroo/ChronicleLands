using Godot;

namespace ChronicleLands;

/// <summary>A sprite in two layers: the body keeps its colours, the cloth layer is grey-shaded white tinted with the nation colour.</summary>
public sealed record SpritePair(ImageTexture Body, ImageTexture Cloth, int Width, int Height);

/// <summary>
/// Pixel art authored as character maps and baked into textures at startup, so the game ships without image assets.
/// Baking adds a one-pixel dark outline and simple light-from-above shading to every sprite and icon.
/// Map legend: '.' empty, 'c' nation cloth, 's' skin, 'h' hair, 'w' race material (plaster, bark, stone, hide),
/// 'e' eye, 'p' trousers, 'k' outline, 'b' wood, 'd' door, 'y' light, 'g'/'G' leaves, 't' tusk, 'f' pole, 'm'/'M' stone.
/// </summary>
public static class Sprites
{
    static readonly Dictionary<char, Color> Common = new()
    {
        ['k'] = new("1b1712"), ['b'] = new("6b4a2b"), ['d'] = new("2e2318"), ['y'] = new("f3d36b"),
        ['g'] = new("5b9a42"), ['G'] = new("3b6b2c"), ['t'] = new("efe6cf"), ['f'] = new("3a3a3a"),
        ['m'] = new("8b8f94"), ['M'] = new("5f6368"), ['e'] = new("1b1712"), ['p'] = new("4a3a2a"),
    };

    static readonly Color OutlineColor = new(0.07f, 0.06f, 0.05f, 0.92f);

    // skin, hair, material — indexed like the races in races.json
    static readonly (Color s, Color h, Color w)[] RaceColors =
    [
        (new("e8b98f"), new("5a3a22"), new("d8cfb8")),
        (new("f1dcc0"), new("d9c27a"), new("6b4a2b")),
        (new("d9a77e"), new("b8b2aa"), new("9aa0a6")),
        (new("7d9a4e"), new("2e2a22"), new("a07850")),
    ];

    static readonly string[][] VillagerMaps =
    [
        [ // human: dark hair, tunic, trousers
            "..hhh..",
            ".hhhhh.",
            ".seses.",
            "..sss..",
            ".ccccc.",
            "scccccs",
            "s.ccc.s",
            "..ppp..",
            "..p.p..",
            "..k.k..",
        ],
        [ // sylvan: pointed hood, ears sticking out, long robe
            "...c...",
            "..ccc..",
            ".ccccc.",
            "sseseSs",
            "..sss..",
            ".ccccc.",
            "s.ccc.s",
            "..ccc..",
            "..ccc..",
            "..k.k..",
        ],
        [ // stonekin: steel helm, broad beard, stocky
            "..www..",
            ".wwwww.",
            ".seses.",
            ".hhhhh.",
            ".hhhhh.",
            "ccccccc",
            "scccccs",
            ".ppppp.",
            ".k...k.",
        ],
        [ // tusk: crest of hair, green skin, tusks, bare arms
            "...h...",
            "..hhh..",
            ".sssss.",
            ".seses.",
            ".tssst.",
            "ccccccc",
            "scccccs",
            "s.ccc.s",
            "..p.p..",
            "..k.k..",
        ],
    ];

    // Per race: hamlet, town, city, capital.
    static readonly string[][][] BuildingMaps =
    [
        [ // human: plaster houses, a stone keep for the capital
            ["....c....", "...ccc...", "..ccccc..", ".ccccccc.", "..wwwww..", "..wydww..", "..wwdww.."],
            ["..c.....c..", ".ccc...ccc.", "ccccc.ccccc", ".www...www.", ".wyw...wdw.", ".wdw...wyw."],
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
            ["...f...", "..cwc..", ".cwwwc.", "cwwdwwc"],
            ["..f.....f..", ".cwc...cwc.", "cwwwc.cwwwc", "wwdww.wwdww"],
            [".....f.....", "..f.cwc.f..", ".cwcwwwcwc.", "cwwwwdwwwwc", "wwdwwdwwdww"],
            ["f....f....f", "c...cwc...c", "f..cwwwc..f", "f.cwwwwwc.f", "fcwwwdwwwcf", "wwwwwdwwwww"],
        ],
    ];

    static readonly string[] CartMap = ["...ccc...", "..ccccc..", ".ccccccc.", "bbbbbbbbb", "bbbbbbbbb", ".d.....d."];

    static readonly Dictionary<char, Color> IconColors = new()
    {
        ['y'] = new("d4a84a"), ['Y'] = new("f3d36b"), ['g'] = new("7fbf4a"), ['G'] = new("3f7a34"),
        ['n'] = new("9a6a3a"), ['N'] = new("5a3a22"), ['w'] = new("f0ece0"), ['W'] = new("b0aca0"),
        ['r'] = new("e0603f"), ['R'] = new("a83a28"), ['b'] = new("7fc4e8"), ['B'] = new("3a78b0"),
        ['p'] = new("b48ad8"), ['P'] = new("5e3a80"), ['m'] = new("d4dce2"), ['M'] = new("7a858e"),
        ['k'] = new("1b1712"),
    };

    static readonly Dictionary<Tool, string[]> IconMaps = new()
    {
        [Tool.Inspect] =
        [
            "..............", "...MMMMM......", "..MbbbbbM.....", ".MbwwbbbbM....", ".MbwbbbbbM....", ".MbbbbbbbM....", ".MbbbbbbbM....",
            ".MbbbbbbbM....", "..MbbbbbM.....", "...MMMMMnn....", ".........nnN..", "..........nnN.", "...........nN.", "..............",
        ],
        [Tool.RaiseLand] =
        [
            "......Y.......", ".....YYY......", "....YYYYY.....", "...YYYYYYY....", "......Y.......", "......Y.......", "..............",
            "....gggggg....", "..gggggggggg..", ".gnnnnnnnnnng.", "nnnnnnnnnnnnnn", "nnnnNnnnnnNnnn", "NNNNNNNNNNNNNN", "..............",
        ],
        [Tool.LowerLand] =
        [
            "......Y.......", "......Y.......", "...YYYYYYY....", "....YYYYY.....", ".....YYY......", "......Y.......", "..............",
            "..b...b...b...", ".bBb.bBb.bBb..", "Bb.bBb.bBb.bB.", "..............", ".b...b...b...b", "bBb.bBb.bBb.bB", "..............",
        ],
        [Tool.PlantForest] =
        [
            "......G.......", ".....GgG......", "....GgggG.....", "...GgggggG....", ".....GgG......", "....GgggG.....", "...GgggggG....",
            "..GgggggggG...", "....GgggG.....", "..GgggggggG...", ".GgggggggggG..", "......n.......", "......n.......", ".....NnN......",
        ],
        [Tool.Bless] =
        [
            "..Y...Y...Y...", ".YyY.YyY.YyY..", "..Y...Y...Y...", ".YyY.YyY.YyY..", "..Y...Y...Y...", "...y..y..y....", "....y.y.y.....",
            ".....yyy......", ".....nnn......", ".....yyy......", "....y.y.y.....", "...y..y..y....", "..y...y...y...", "..............",
        ],
        [Tool.Famine] =
        [
            "..............", ".......n......", "......nn......", ".....n.n......", "....n..n..n...", ".......n.n....", ".......nn.....",
            ".......n......", "..nnnnnnnnnn..", ".NnnnnNnnnnnN.", ".NnnnN.NnnnnN.", ".NnnN...NnnnN.", "..NNNNNNNNNN..", "..............",
        ],
        [Tool.Plague] =
        [
            "..............", "....wwwwww....", "...wwwwwwww...", "..wwwwwwwwww..", "..wwPPwwPPww..", "..wwPPwwPPww..", "..wwwwPPwwww..",
            "...wwwwwwww...", "....wPwPwPw...", "....wwwwwww...", "..p.......p...", ".ppp.....ppp..", "..p.......p...", "..............",
        ],
        [Tool.Inspire] =
        [
            "......Y.......", "......Y.......", ".....YyY......", "..YYYYyyYYYY..", "...YyyyyyyY...", "....YyyyyY....", "....YyyyyY....",
            "...YyyY.YyyY..", "...YyY...YyY..", "..YY.......YY.", "..............", "..b........b..", ".bbb......bbb.", "..b........b..",
        ],
        [Tool.Discord] =
        [
            "........RRR...", ".......Rrr....", "......Rrr.....", ".....Rrr......", "....RrrrrrR...", "........RrR...", ".......Rrr....",
            "......Rrr.....", ".....Rr.......", "....Rr........", "...R..........", "..............", "..............", "..............",
        ],
        [Tool.Peace] =
        [
            "..............", "..ww..........", ".wwww.........", ".wkwww....G...", "..wwwww..GgG..", "...wwwwwwGG...", "....wwwwwwww..",
            "....wWwwwwwww.", ".....WWwwwww..", "......WWww....", ".......Ww.....", "..............", "..............", "..............",
        ],
        [Tool.War] =
        [
            "m............m", ".m..........m.", "..m........m..", "...m......m...", "....m....m....", ".....m..m.....", "......mm......",
            "......mm......", ".....m..m.....", "...yyy..yyy...", "...n......n...", "..Y........Y..", "..............", "..............",
        ],
        [Tool.Truce] =
        [
            "..............", "..Mwwwwwwww...", "..Mwwwwwwwww..", "..MwwwwwwwwW..", "..MwwwwwwwW...", "..MwwwwwW.....", "..M...........",
            "..M...........", "..M...........", "..M...........", "..M...........", ".MMM..........", "..............", "..............",
        ],
        [Tool.Ally] =
        [
            "..............", "..............", "..............", "..yyyy..yyyy..", ".y....yy....y.", "y....y..y....y", "y....y..y....y",
            "y....y..y....y", ".y....yy....y.", "..yyyy..yyyy..", "..............", "..............", "..............", "..............",
        ],
        [Tool.BreakAlliance] =
        [
            "..............", "......Y.......", "..............", ".rrrr....rrrr.", "r....r..r....r", "r....r..r....r", "r....R..R....r",
            "r....r..r....r", ".rrrr....rrrr.", ".......Y......", "..............", "..............", "..............", "..............",
        ],
        [Tool.NewTribe] =
        [
            "......yy......", ".....yYYy.....", ".....yYYy.....", "......yy......", "....yyyyyy....", "...yyyyyyyy...", "..yy.yyyy.yy..",
            "..y..yyyy..y..", ".....yyyy.....", ".....y..y.....", ".....y..y.....", "....yy..yy....", "..............", "..............",
        ],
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

    static bool Filled(string[] rows, int x, int y) =>
        y >= 0 && y < rows.Length && x >= 0 && x < rows[y].Length && rows[y][x] != '.';

    /// <summary>Shading from the silhouette: pixels with open sky above catch the light, pixels with nothing below sit in shadow.</summary>
    static float Shade(string[] rows, int x, int y) =>
        !Filled(rows, x, y - 1) ? 1.18f : !Filled(rows, x, y + 1) ? 0.78f : 1f;

    static void Write(byte[] data, int width, int x, int y, Color c)
    {
        int k = (y * width + x) * 4;
        data[k] = (byte)(Mathf.Clamp(c.R, 0, 1) * 255);
        data[k + 1] = (byte)(Mathf.Clamp(c.G, 0, 1) * 255);
        data[k + 2] = (byte)(Mathf.Clamp(c.B, 0, 1) * 255);
        data[k + 3] = (byte)(Mathf.Clamp(c.A, 0, 1) * 255);
    }

    /// <summary>Writes a dark one-pixel ring around the silhouette into <paramref name="data"/> (already padded by one pixel).</summary>
    static void Outline(string[] rows, byte[] data, int width, int height)
    {
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int sx = x - 1, sy = y - 1;
                if (Filled(rows, sx, sy)) continue;
                if (Filled(rows, sx - 1, sy) || Filled(rows, sx + 1, sy) || Filled(rows, sx, sy - 1) || Filled(rows, sx, sy + 1))
                    Write(data, width, x, y, OutlineColor);
            }
    }

    static SpritePair Bake(string[] rows, (Color s, Color h, Color w) race)
    {
        int h = rows.Length + 2, w = rows.Max(r => r.Length) + 2;
        var body = new byte[w * h * 4];
        var cloth = new byte[w * h * 4];
        Outline(rows, body, w, h);
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                char ch = rows[y][x];
                if (ch == '.') continue;
                float shade = Shade(rows, x, y);
                if (ch == 'c')
                {
                    float grey = Math.Min(1f, 0.86f * shade);
                    Write(cloth, w, x + 1, y + 1, new Color(grey, grey, grey));
                    continue;
                }
                var c = ch switch
                {
                    's' => race.s, 'S' => race.s.Darkened(0.15f), 'h' => race.h, 'w' => race.w,
                    _ => Common.GetValueOrDefault(ch, Colors.Magenta),
                };
                if (ch is not ('e' or 'k')) c = new Color(c.R * shade, c.G * shade, c.B * shade);
                Write(body, w, x + 1, y + 1, c);
            }
        return new SpritePair(
            ImageTexture.CreateFromImage(Image.CreateFromData(w, h, false, Image.Format.Rgba8, body)),
            ImageTexture.CreateFromImage(Image.CreateFromData(w, h, false, Image.Format.Rgba8, cloth)), w, h);
    }

    static Texture2D BakeIcon(string[] rows)
    {
        int h = rows.Length + 2, w = rows.Max(r => r.Length) + 2;
        var data = new byte[w * h * 4];
        Outline(rows, data, w, h);
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                if (!IconColors.TryGetValue(rows[y][x], out var c)) continue;
                float shade = Shade(rows, x, y);
                Write(data, w, x + 1, y + 1, new Color(c.R * shade, c.G * shade, c.B * shade));
            }
        var img = Image.CreateFromData(w, h, false, Image.Format.Rgba8, data);
        img.Resize(w * 2, h * 2, Image.Interpolation.Nearest);
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>Draws a two-layer sprite with its bottom centre at <paramref name="foot"/>, <paramref name="px"/> world units per sprite pixel.</summary>
    public static void Draw(CanvasItem canvas, SpritePair sprite, Vector2 foot, float px, Color cloth, float alpha = 1)
    {
        var size = new Vector2(sprite.Width * px, sprite.Height * px);
        var rect = new Rect2(foot - new Vector2(size.X / 2, size.Y), size);
        canvas.DrawTextureRect(sprite.Body, rect, false, new Color(1, 1, 1, alpha));
        canvas.DrawTextureRect(sprite.Cloth, rect, false, cloth with { A = alpha });
    }
}
