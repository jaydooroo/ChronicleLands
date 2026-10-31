namespace Chronicle.ArtGen;

/// <summary>A character sprite: its rows (legs apart for the first walk frame) and the two leg rows of the second frame.</summary>
public sealed record Design(string[] Rows, string[] LegsB);

/// <summary>
/// The pixel art itself. Character maps are hand-shaded with explicit tones:
/// o outline · 1 2 3 skin light/base/shadow · 4 5 hair base/shadow · e eye · A B C cloth light/base/shadow (nation colour)
/// x X trousers/leather · m n metal light/shadow · g gold · W bone/white · w wood.
/// Building and icon maps are flat and lit automatically (see Bake.Auto).
/// </summary>
public static class Designs
{
    static readonly string[] LegsTogether = ["..oxoXo..", "..oo.oo.."];

    public static Dictionary<(string race, string role), Design> People() => new()
    {
        [("human", "villager")] = new([
            "..ooooo..",
            ".o44445o.",
            ".o42221o.",
            ".o2e2e3o.",
            "..o223o..",
            ".oAABBCo.",
            "o2ABBBC3o",
            ".oABBBCo.",
            ".oxxxxXo.",
            ".oxo.oXo.",
            ".oo...oo.",
        ], LegsTogether),
        [("human", "soldier")] = new([
            "..ooooo..",
            ".ommmmno.",
            ".onnnnno.",
            ".o2e2e3o.",
            "..o223o..",
            "omnABBCo.",
            "omnBBBC3o",
            "onnBBBCo.",
            ".oxxxxXo.",
            ".oxo.oXo.",
            ".oo...oo.",
        ], LegsTogether),
        [("human", "general")] = new([
            "...ogo...",
            ".ogmmmgo.",
            ".onnnnno.",
            ".o2e2e3o.",
            "..o223o..",
            "omnABBCCo",
            "omnBBBCCo",
            "onnBBBCCo",
            ".oxxxxXCo",
            ".oxo.oXCo",
            ".oo...oo.",
        ], ["..oxoXCo.", "..oo.oo.."]),

        [("sylvan", "villager")] = new([
            "...ooo...",
            "..oABCo..",
            ".oABBBCo.",
            "2oB212Co2",
            ".oBe2eCo.",
            ".oABBBCo.",
            "o2ABBBC3o",
            ".oABBBCo.",
            ".oABBBCo.",
            ".oABBBCo.",
            ".oo...oo.",
        ], ["..oBBBo..", "..oo.oo.."]),
        [("sylvan", "soldier")] = new([
            "...ooo...",
            "..oABCo..",
            ".oABBBCo.",
            "2oB212Co2",
            ".oBe2eCow",
            ".oABBBCow",
            "o2ABBBC3w",
            ".oABBBCow",
            ".oxxxxXow",
            ".oxo.oXo.",
            ".oo...oo.",
        ], LegsTogether),
        [("sylvan", "general")] = new([
            "...ooo...",
            "..oABCo..",
            ".oAgggCo.",
            "2oB212Co2",
            ".oBe2eCo.",
            ".oABBBCCo",
            "o2ABBBCCo",
            ".oABBBCCo",
            ".oABBBCCo",
            ".oABBBCCo",
            ".oo...oo.",
        ], ["..oBBBCo.", "..oo.oo.."]),

        [("stonekin", "villager")] = new([
            "..ooooo..",
            ".o44445o.",
            ".o2e2e3o.",
            "o5444445o",
            ".oA545Co.",
            "oAABBBCCo",
            "o2ABBBC3o",
            ".oxxxxXo.",
            ".oxo.oXo.",
            ".oo...oo.",
        ], LegsTogether),
        [("stonekin", "soldier")] = new([
            "..ooooo..",
            ".ommmmno.",
            ".o2e2e3o.",
            "o5444445o",
            "omn545Co.",
            "omnBBBCCo",
            "onnBBBC3o",
            ".oxxxxXo.",
            ".oxo.oXo.",
            ".oo...oo.",
        ], LegsTogether),
        [("stonekin", "general")] = new([
            "..ogggo..",
            ".ogmmmgo.",
            ".o2e2e3o.",
            "o5444445o",
            "omn545CCo",
            "omnBBBCCo",
            "onnBBBCCo",
            ".oxxxxXCo",
            ".oxo.oXCo",
            ".oo...oo.",
        ], ["..oxoXCo.", "..oo.oo.."]),

        [("tusk", "villager")] = new([
            "....5....",
            "..oo4oo..",
            ".o22222o.",
            ".o2e2e3o.",
            ".oW222Wo.",
            "oAABBBCCo",
            "o2ABBBC3o",
            "o2xxxxX3o",
            ".oxo.oXo.",
            ".oo...oo.",
        ], LegsTogether),
        [("tusk", "soldier")] = new([
            "....5....",
            "..oo4oo..",
            ".onmmmno.",
            ".o2e2e3o.",
            ".oW222Wo.",
            "nAABBBCCn",
            "o2ABWBC3o",
            "o2xxxxX3o",
            ".oxo.oXo.",
            ".oo...oo.",
        ], LegsTogether),
        [("tusk", "general")] = new([
            "W...5...W",
            ".Wo444oW.",
            ".o22222o.",
            ".o2e2e3o.",
            ".oW222Wo.",
            "nAABBBCCn",
            "o2ABgBC3o",
            "o2xxxxX3o",
            ".oxo.oXCo",
            ".oo...oo.",
        ], ["..oxoXCo.", "..oo.oo.."]),
    };

    public static readonly string[] Cart =
    [
        "....oooo....",
        "...oAABBo...",
        "..oABBBBCo..",
        ".oABBBBBBCo.",
        "owwwwwwwwwwo",
        "oxwwwwwwwwxo",
        ".oXo....oXo.",
        "..o......o..",
    ];

    public static Palette RacePalette(string race)
    {
        var shared = new Dictionary<char, Rgba>
        {
            ['e'] = Rgba.Hex("1b1712"), ['x'] = Rgba.Hex("5a4632"), ['X'] = Rgba.Hex("3e3022"),
            ['m'] = Rgba.Hex("c9d1d7"), ['n'] = Rgba.Hex("7d878f"), ['g'] = Rgba.Hex("e3b54a"),
            ['W'] = Rgba.Hex("f2ecd8"), ['w'] = Rgba.Hex("8a6a40"), ['b'] = Rgba.Hex("3a2a1c"),
        };
        (string s1, string s2, string s3, string h4, string h5, string outline) = race switch
        {
            "sylvan" => ("f8e6cc", "ecd2b0", "c4a382", "e3cd7a", "b89c4f", "2c2218"),
            "stonekin" => ("eab896", "d39b74", "a8724f", "c9c2b8", "948d83", "22201e"),
            "tusk" => ("a9c46a", "7f9c4a", "5a7535", "2e2a22", "1a1714", "1c2414"),
            _ => ("f2cba2", "e0a97f", "b97a55", "6a4428", "452a18", "2a1d16"),
        };
        shared['1'] = Rgba.Hex(s1); shared['2'] = Rgba.Hex(s2); shared['3'] = Rgba.Hex(s3);
        shared['4'] = Rgba.Hex(h4); shared['5'] = Rgba.Hex(h5);
        return new Palette(shared, Rgba.Hex(outline));
    }

    public static Palette BuildingPalette(string race)
    {
        string wall = race switch { "sylvan" => "6b4a2b", "stonekin" => "9aa0a6", "tusk" => "a07850", _ => "d8cfb8" };
        return new Palette(new()
        {
            ['w'] = Rgba.Hex(wall), ['k'] = Rgba.Hex("1b1712"), ['b'] = Rgba.Hex("6b4a2b"), ['d'] = Rgba.Hex("2e2318"),
            ['y'] = Rgba.Hex("f3d36b"), ['g'] = Rgba.Hex("5b9a42"), ['G'] = Rgba.Hex("3b6b2c"), ['f'] = Rgba.Hex("3a3a3a"),
            ['m'] = Rgba.Hex("8b8f94"), ['M'] = Rgba.Hex("5f6368"),
        }, Rgba.Hex("1a1612"));
    }

    // Per race: hamlet, town, city, capital. 'c' is the nation colour.
    public static readonly string[][][] Buildings =
    [
        [
            ["....c....", "...ccc...", "..ccccc..", ".ccccccc.", "..wwwww..", "..wydww..", "..wwdww.."],
            ["..c.....c..", ".ccc...ccc.", "ccccc.ccccc", ".www...www.", ".wyw...wdw.", ".wdw...wyw."],
            [".....c.....", "....ccc....", "...ccccc...", ".c..wyw..c.", "ccc.www.ccc", "wwwwwdwwwww", "wywwwdwwwyw", "wwwwwwwwwww"],
            ["cc.........", "ccc........", "f..........", "fm.m.m.m.m.", "fmmmmmmmmm.", ".mymMmMmym.", ".mmmmmmmmm.", ".mmmmddmmm.", ".mmmmddmmm."],
        ],
        [
            ["..GGG..", ".GgggG.", "GgggggG", ".GgcgG.", "...w...", "..wdw.."],
            ["..GGG..GG..", ".GgggGGggG.", "GgggggGgggG", ".GgcgG.GgG.", "...w....w..", "..wdw..wdw."],
            ["...GGGGG...", ".GGgggggGG.", "GgggggggggG", "GggcgggcggG", ".GgggggggG.", "...GGwGG...", "....www....", "....wdw....", "...wwdww..."],
            [".....cc....", ".....c.....", ".....f.....", "...GGfGG...", ".GGgggggGG.", "GgggggggggG", "GggcgggcggG", ".GgggggggG.", "....www....", "....wdw....", "...wwdww..."],
        ],
        [
            ["...MMM...", "..MwwwM..", ".MwwwwwM.", "MwwwdwwwM", "MwwwdwwwM"],
            ["....MMM....", "...MwwwM...", "..MwwcwwM..", ".MwwwwwwwM.", "MwwwwdwwwwM", "MwwwwdwwwwM"],
            [".....M.....", "....MwM....", "...MwwwM...", "..MwycywM..", ".MwwwwwwwM.", "MwwdwwwdwwM", "MwwdwwwdwwM"],
            [".....cc....", ".....c.....", ".....f.....", "....MfM....", "...MwwwM...", "..MwycywM..", ".MwwwwwwwM.", "MwwwwddwwwM", "MwwwwddwwwM"],
        ],
        [
            ["...f...", "..cwc..", ".cwwwc.", "cwwdwwc"],
            ["..f.....f..", ".cwc...cwc.", "cwwwc.cwwwc", "wwdww.wwdww"],
            [".....f.....", "..f.cwc.f..", ".cwcwwwcwc.", "cwwwwdwwwwc", "wwdwwdwwdww"],
            ["f....f....f", "c...cwc...c", "f..cwwwc..f", "f.cwwwwwc.f", "fcwwwdwwwcf", "wwwwwdwwwww"],
        ],
    ];

    // Toolbar icons in the order of the game's Tool enum.
    public static readonly Dictionary<string, string[]> Icons = new()
    {
        ["Inspect"] = ["..............", "...MMMMM......", "..MbbbbbM.....", ".MbwwbbbbM....", ".MbwbbbbbM....", ".MbbbbbbbM....", ".MbbbbbbbM....", ".MbbbbbbbM....", "..MbbbbbM.....", "...MMMMMnn....", ".........nnN..", "..........nnN.", "...........nN.", ".............."],
        ["Bless"] = ["..Y...Y...Y...", ".YyY.YyY.YyY..", "..Y...Y...Y...", ".YyY.YyY.YyY..", "..Y...Y...Y...", "...y..y..y....", "....y.y.y.....", ".....yyy......", ".....nnn......", ".....yyy......", "....y.y.y.....", "...y..y..y....", "..y...y...y...", ".............."],
        ["Famine"] = ["..............", ".......n......", "......nn......", ".....n.n......", "....n..n..n...", ".......n.n....", ".......nn.....", ".......n......", "..nnnnnnnnnn..", ".NnnnnNnnnnnN.", ".NnnnN.NnnnnN.", ".NnnN...NnnnN.", "..NNNNNNNNNN..", ".............."],
        ["Plague"] = ["..............", "....wwwwww....", "...wwwwwwww...", "..wwwwwwwwww..", "..wwPPwwPPww..", "..wwPPwwPPww..", "..wwwwPPwwww..", "...wwwwwwww...", "....wPwPwPw...", "....wwwwwww...", "..p.......p...", ".ppp.....ppp..", "..p.......p...", ".............."],
        ["Inspire"] = ["......Y.......", "......Y.......", ".....YyY......", "..YYYYyyYYYY..", "...YyyyyyyY...", "....YyyyyY....", "....YyyyyY....", "...YyyY.YyyY..", "...YyY...YyY..", "..YY.......YY.", "..............", "..b........b..", ".bbb......bbb.", "..b........b.."],
        ["Discord"] = ["........RRR...", ".......Rrr....", "......Rrr.....", ".....Rrr......", "....RrrrrrR...", "........RrR...", ".......Rrr....", "......Rrr.....", ".....Rr.......", "....Rr........", "...R..........", "..............", "..............", ".............."],
        ["Peace"] = ["..............", "..ww..........", ".wwww.........", ".wkwww....G...", "..wwwww..GgG..", "...wwwwwwGG...", "....wwwwwwww..", "....wWwwwwwww.", ".....WWwwwww..", "......WWww....", ".......Ww.....", "..............", "..............", ".............."],
        ["War"] = ["m............m", ".m..........m.", "..m........m..", "...m......m...", "....m....m....", ".....m..m.....", "......mm......", "......mm......", ".....m..m.....", "...yyy..yyy...", "...n......n...", "..Y........Y..", "..............", ".............."],
        ["Truce"] = ["..............", "..Mwwwwwwww...", "..Mwwwwwwwww..", "..MwwwwwwwwW..", "..MwwwwwwwW...", "..MwwwwwW.....", "..M...........", "..M...........", "..M...........", "..M...........", "..M...........", ".MMM..........", "..............", ".............."],
        ["Ally"] = ["..............", "..............", "..............", "..yyyy..yyyy..", ".y....yy....y.", "y....y..y....y", "y....y..y....y", "y....y..y....y", ".y....yy....y.", "..yyyy..yyyy..", "..............", "..............", "..............", ".............."],
        ["BreakAlliance"] = ["..............", "......Y.......", "..............", ".rrrr....rrrr.", "r....r..r....r", "r....r..r....r", "r....R..R....r", "r....r..r....r", ".rrrr....rrrr.", ".......Y......", "..............", "..............", "..............", ".............."],
        ["NewTribe"] = ["......yy......", ".....yYYy.....", ".....yYYy.....", "......yy......", "....yyyyyy....", "...yyyyyyyy...", "..yy.yyyy.yy..", "..y..yyyy..y..", ".....yyyy.....", ".....y..y.....", ".....y..y.....", "....yy..yy....", "..............", ".............."],
        ["RaiseLand"] = ["......Y.......", ".....YYY......", "....YYYYY.....", "...YYYYYYY....", "......Y.......", "......Y.......", "..............", "....gggggg....", "..gggggggggg..", ".gnnnnnnnnnng.", "nnnnnnnnnnnnnn", "nnnnNnnnnnNnnn", "NNNNNNNNNNNNNN", ".............."],
        ["LowerLand"] = ["......Y.......", "......Y.......", "...YYYYYYY....", "....YYYYY.....", ".....YYY......", "......Y.......", "..............", "..b...b...b...", ".bBb.bBb.bBb..", "Bb.bBb.bBb.bB.", "..............", ".b...b...b...b", "bBb.bBb.bBb.bB", ".............."],
        ["PlantForest"] = ["......G.......", ".....GgG......", "....GgggG.....", "...GgggggG....", ".....GgG......", "....GgggG.....", "...GgggggG....", "..GgggggggG...", "....GgggG.....", "..GgggggggG...", ".GgggggggggG..", "......n.......", "......n.......", ".....NnN......"],
    };
}
