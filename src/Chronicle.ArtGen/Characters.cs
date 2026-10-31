namespace Chronicle.ArtGen;

/// <summary>
/// Characters are assembled from parts on a 12×13 grid, back to front: cape, legs, body, armour, arms, head, shield, weapon.
/// Tones are chosen by letter (see Designs) and the outline is added around the finished silhouette, so every
/// combination of race, role and pose comes out clean without drawing each frame by hand.
/// Frames: 0–3 walk cycle, 4 wind-up, 5 strike (or hoe up / hoe down for villagers).
/// Soldiers and generals come in four gear tiers that follow the eras (see GearTier in the game).
/// </summary>
public static class Characters
{
    public const int W = 12, H = 13, Frames = 6, Tiers = 4;

    public static readonly string[] Races = ["human", "sylvan", "stonekin", "tusk"];
    public static readonly string[] Roles = ["villager", "soldier", "general"];

    // A layer is a list of rows placed at a starting row; '.' leaves what is underneath.
    sealed record Layer(int Top, string[] Rows);

    // ---------------------------------------------------------------- heads (rows 0–5)

    static readonly string[] Face = ["...2e22e3...", "...222223...", "....2233...."];

    /// <summary>Villagers keep their everyday look; soldiers' headgear changes with the gear tier; generals add gold.</summary>
    static string[] Head(string race, string role, int tier)
    {
        if (role == "villager") return VillagerHead(race);
        var head = SoldierHead(race, tier);
        if (role != "general") return head;
        // A general wears the same kit with a gold crest.
        var crest = head.ToArray();
        crest[0] = new string(crest[0].Select(c => c == '.' ? '.' : 'g').ToArray());
        return crest;
    }

    static string[] VillagerHead(string race) => race switch
    {
        "human" => ["....4444....", "...444445...", "...412225...", .. Face],
        "sylvan" => [".....AB.....", "....ABBC....", "...ABBBBC...", "..2B2e2eC2..", "...B2222C...", "....B23C...."],
        "stonekin" => ["....4444....", "...444444...", "...2e22e3...", "..54444445..", "..54444445..", "...544445..."],
        _ => [".....5......", "....5455....", "...222223...", "...2e22e3...", "...W2222W...", "....2233...."],
    };

    static string[] SoldierHead(string race, int tier) => (race, tier) switch
    {
        ("human", 0) => ["....4444....", "...444445...", "...4xxxx5...", .. Face],
        ("human", 1) => ["....mmmm....", "...mmmmmn...", "...nnnnnn...", .. Face],
        ("human", 2) => ["...BBBBBB...", "..ABBBBBBC..", "...444445...", .. Face],
        ("human", _) => ["....nnnn....", "...nnnnnnn..", "...xxxxxxx..", .. Face],

        ("sylvan", 0) => [".....AB.....", "....ABBC....", "...ABBBBC...", "..2B2e2eC2..", "...B2222C...", "....B23C...."],
        ("sylvan", 1) => [".....vv.....", "....AvvC....", "...ABBBBC...", "..2B2e2eC2..", "...B2222C...", "....B23C...."],
        ("sylvan", 2) => [".....AB.....", "....ABBC....", "...AyyyyC...", "..2B2e2eC2..", "...B2222C...", "....B23C...."],
        ("sylvan", _) => [".W.......W..", "..W.AB..W...", "...WyyyyW...", "..2B2e2eC2..", "...B2222C...", "....B23C...."],

        ("stonekin", 0) => ["....xxxx....", "...444444...", "...2e22e3...", "..54444445..", "..54444445..", "...544445..."],
        ("stonekin", 1) => ["....mmmm....", "...mmmmmn...", "...2e22e3...", "..54444445..", "..54444445..", "...544445..."],
        ("stonekin", 2) => ["....mmmm....", "...mmmmmn...", "...gegge3...", "..54444445..", "..54444445..", "...544445..."],
        ("stonekin", _) => ["....mmmm....", "...mmmmmn...", "...mymmyn...", "..5mmmmmn5..", "..54444445..", "...544445..."],

        ("tusk", 0) => [".....5......", "....5455....", "...222223...", "...2e22e3...", "...W2222W...", "....2233...."],
        ("tusk", 1) => [".....5......", "...mmmmmn...", "...222223...", "...2e22e3...", "...W2222W...", "....2233...."],
        ("tusk", 2) => ["..W......W..", "..WmmmmmnW..", "...222223...", "...2e22e3...", "...W2222W...", "....2233...."],
        _ => [".....m......", "...mmmmmn...", "...nnnnnn...", "...2e22e3...", "...W2222W...", "....2233...."],
    };

    // Stonekin are short: head and body sit two rows lower and their legs are shorter.
    static int Drop(string race) => race == "stonekin" ? 2 : 0;

    // ---------------------------------------------------------------- bodies (rows 6–9, robes reach row 11)

    static Layer[] Body(string race, string role, int tier)
    {
        int d = Drop(race);
        bool armed = role != "villager";
        if (race == "sylvan")
        {
            var robe = new Layer(6, ["...ABBBBC...", "...ABBBBC...", "...ABBBBC...", "...ABBBBC...", "...ABBBBC...", "....BBBC...."]);
            if (!armed || tier == 0) return [robe];
            if (tier == 1) return [robe, new(6, ["...vvvvvv...", "....vvvv...."])];          // leaf mantle
            return [robe, new(6, ["...vvvvvv...", "....vvvv...."]), new(10, ["...yBBBBy..."])]; // and glowing hem
        }
        if (race == "stonekin")
        {
            var coat = new Layer(6 + d, ["..AABBBBCC..", "..ABBBBBBC..", "...xxxxxX..."]);
            return (armed ? tier : 0) switch
            {
                2 => [coat, new(6 + d, ["..mmBBBBmm.."])],                       // steam-age plates
                3 => [coat, new(6 + d, ["..mmmmmmmn..", "..mnmmmmnn.."])],      // rune plate
                _ => [coat],
            };
        }
        var tunic = new Layer(6 + d, ["...ABBBBC...", "...ABBBBC...", "...ABBBBC...", "...xxxxxX..."]);
        if (!armed) return [tunic];
        if (race == "human")
            return tier switch
            {
                0 => [tunic],
                1 => [tunic, new(6, ["....mmmn....", "....mmnn...."])],                    // mail
                2 => [tunic, new(6, ["....W.......", ".....W......", "......W....."])],   // cross-belt
                _ => [tunic, new(6, [".....m......", ".....m......"]), new(9, ["...xxxxxX..."])], // buttoned uniform
            };
        return tier switch // tusk
        {
            0 => [tunic],
            1 => [tunic, new(6, ["..n......n..", "....WWW....."])],                          // pauldrons
            2 => [tunic, new(6, ["..W......W..", "...WWWWW...."])],                          // bone armour
            _ => [tunic, new(5, ["..m......m..", ".mn......nm.", "....nnn....."])],          // spiked iron
        };
    }

    static Layer? Cape(string race, string role) =>
        role == "general" ? new(6 + Drop(race), ["..CCCCCCCC..", "..CCCCCCCC..", "..CC....CC..", "..CC....CC..", "..C......C..", "..C......C.."]) : null;

    // ---------------------------------------------------------------- legs (rows 10–12; stonekin 11–12)

    static readonly string[][] Legs =
    [
        ["...xx..xX...", "..xx....xX..", "..bb....bb.."], // left foot forward
        ["....xx.xX...", "....xx.xX...", "....bb.bb..."], // passing / standing
        ["...xX..xx...", "..xX....xx..", "..bb....bb.."], // right foot forward
    ];

    static Layer LegsFor(string race, int pose)
    {
        if (race == "sylvan") return new(12, [pose == 1 ? "....bb.bb..." : "...bb...bb.."]); // robe hides the legs
        if (race == "stonekin") return new(11, Legs[pose][1..]);
        return new(10, Legs[pose]);
    }

    // ---------------------------------------------------------------- arms (relative to the body top)

    static readonly Dictionary<string, string[]> Arms = new()
    {
        ["down"] = ["..A......C..", "..A......C..", "..2......3.."],
        ["swingL"] = ["..A......C..", ".A.......C..", ".2.......3.."],
        ["swingR"] = ["..A......C..", "..A.......C.", "..2.......3."],
        ["raise"] = ["..A.........", "..A.........", "..2........."], // right arm drawn by the weapon pose
        ["strike"] = ["..A......CC3", "..A.........", "..2........."],
    };

    static Layer ArmsFor(string race, string pose) => new(6 + Drop(race), Arms[pose]);

    static Layer RaisedArm(string race) => new(3 + Drop(race), [".........3..", ".........C..", ".........C.."]);

    // ---------------------------------------------------------------- held items

    static Layer? Shield(string race, string role, int tier)
    {
        if (role == "villager") return null;
        int d = Drop(race);
        return (race, tier) switch
        {
            ("human", 0) => new(7, [".ww.........", "wwww........", ".ww........."]),
            ("human", 1) => new(7, [".mn.........", "mmmn........", "mmmn........", ".nn........."]),
            ("stonekin", 1 or 2) => new(7 + d, [".mn.........", "mmmn........", "mmmn........", ".nn........."]),
            ("stonekin", 3) => new(7 + d, [".mn.........", "mymn........", "mmmn........", ".nn........."]),
            _ => null, // muskets, rifles, staves and two-handed weapons leave no hand free
        };
    }

    static string[] Shaft(string top, int length) => [.. top.Split('|'), .. Enumerable.Repeat("..........w.", length)];

    /// <summary>The weapon (or the villager's hoe) for a race, gear tier and pose: carried, raised, or striking.</summary>
    static Layer? Held(string race, string role, string pose, int tier)
    {
        int d = Drop(race);
        if (role == "villager")
            return pose switch
            {
                "raise" => new(1 + d, ["........bb..", ".........w..", ".........w..", ".........w.."]),
                "strike" => new(8 + d, ["..........w.", "..........w.", "...........b"]),
                _ => null,
            };
        return (race, tier, pose) switch
        {
            // Humans: stone-tipped spear, steel spear, musket, bayonet rifle.
            ("human", <= 1, "raise") => new(0, [$".........{(tier == 0 ? 'b' : 'm')}..", $".........{(tier == 0 ? 'b' : 'm')}..", ".........w..", ".........w..", ".........w..", ".........w..", ".........w.."]),
            ("human", <= 1, "strike") => new(6, [$"...........{(tier == 0 ? 'b' : 'm')}"]),
            ("human", <= 1, _) => new(0, Shaft(tier == 0 ? "..........b.|..........b." : "..........m.|..........m.", 9)),
            ("human", 2, "raise") => new(5, ["......wwwnnn"]),
            ("human", 2, "strike") => new(4, ["...........g", "......wwwnnn"]),
            ("human", 2, _) => new(1, ["..........n.", "..........n.", "..........n.", "..........n.", "..........w.", "..........w.", "..........w.", "..........w.", "..........w."]),
            ("human", _, "raise") => new(5, ["......wwnnnm"]),
            ("human", _, "strike") => new(4, ["...........g", "......wwnnnm"]),
            ("human", _, _) => new(0, ["..........m.", "..........n.", "..........n.", "..........n.", "..........n.", "..........w.", "..........w.", "..........w.", "..........w.", "..........w."]),

            // Sylvans: bow, longbow, glowing staff, crystal staff.
            ("sylvan", <= 1, "raise") => new(4 - tier, ["..........w.", "...........w", "..........Ww", "...........w", "..........w.", .. tier == 1 ? new[] { "..........w." } : []]),
            ("sylvan", <= 1, "strike") => new(5 - tier, ["..........w.", "...........w", ".........WWm", "...........w", "..........w.", .. tier == 1 ? new[] { "..........w." } : []]),
            ("sylvan", <= 1, _) => new(4 - tier, ["..........w.", "...........w", "...........w", "...........w", "..........w.", .. tier == 1 ? new[] { "..........w." } : []]),
            ("sylvan", 2, "raise") => new(0, [".........Yy.", ".........yw.", ".........w..", ".........w..", ".........w.."]),
            ("sylvan", 2, "strike") => new(4, ["..........YY", "........wwwy", "..........YY"]),
            ("sylvan", 2, _) => new(1, Shaft("..........y.", 9)),
            ("sylvan", _, "raise") => new(0, [".........YYY", ".........yYy", ".........w..", ".........w..", ".........w.."]),
            ("sylvan", _, "strike") => new(3, ["..........YY", ".........YyY", "........wwwy", ".........YyY", "..........YY"]),
            ("sylvan", _, _) => new(0, Shaft("..........Y.|.........yyy|..........y.", 8)),

            // Stonekin: pick, axe, hand cannon, rune hammer.
            ("stonekin", 0, "raise") => new(1 + d, ["........nmm.", ".........w..", ".........w..", ".........w.."]),
            ("stonekin", 0, "strike") => new(6 + d, ["..........wm", "...........n"]),
            ("stonekin", 0, _) => new(4 + d, ["........nmm.", "..........w.", "..........w.", "..........w."]),
            ("stonekin", 1, "raise") => new(1 + d, ["........mm..", "........mw..", ".........w..", ".........w.."]),
            ("stonekin", 1, "strike") => new(6 + d, ["..........wm", "...........m"]),
            ("stonekin", 1, _) => new(4 + d, ["..........mm", "..........mw", "..........w.", "..........w.", "..........w."]),
            ("stonekin", 2, "raise") => new(6 + d, ["........nnnm"]),
            ("stonekin", 2, "strike") => new(5 + d, ["...........g", "........nnnm"]),
            ("stonekin", 2, _) => new(5 + d, ["..........nn", "..........nm", "..........w.", "..........w."]),
            ("stonekin", _, "raise") => new(0, ["........mmm.", "........mym.", ".........w..", ".........w.."]),
            ("stonekin", _, "strike") => new(5 + d, ["..........mm", "........wwmy", "..........mm"]),
            ("stonekin", _, _) => new(2 + d, [".........mmm", ".........mym", "..........w.", "..........w.", "..........w.", "..........w."]),

            // Tusk: club, axe, bone cleaver, iron glaive.
            ("tusk", 0, "raise") => new(1, ["........ww..", "........ww..", ".........w..", ".........w.."]),
            ("tusk", 0, "strike") => new(5, ["..........ww", "...........w"]),
            ("tusk", 0, _) => new(4, ["..........ww", "..........ww", "..........w.", "..........w."]),
            ("tusk", 1, "raise") => new(0, ["........mm..", "........mw..", ".........w..", ".........w.."]),
            ("tusk", 1, "strike") => new(5, ["..........wm", "...........m"]),
            ("tusk", 1, _) => new(3, ["..........mm", "..........mw", "..........w.", "..........w.", "..........w.", "..........w."]),
            ("tusk", 2, "raise") => new(0, ["........WW..", "........WW..", ".........w..", ".........w.."]),
            ("tusk", 2, "strike") => new(5, ["..........wW", "...........W"]),
            ("tusk", 2, _) => new(2, ["..........WW", "..........WW", "..........Ww", "..........w.", "..........w.", "..........w."]),
            ("tusk", _, "raise") => new(0, ["........mm..", ".........m..", ".........w..", ".........w..", ".........w.."]),
            ("tusk", _, "strike") => new(5, ["..........wm", "...........m"]),
            _ => new(0, Shaft("...........m|..........mm", 9)),
        };
    }

    // ---------------------------------------------------------------- assembly

    static readonly (int legs, string arms, string held)[] Poses =
    [
        (0, "swingR", "carry"), (1, "down", "carry"), (2, "swingL", "carry"), (1, "down", "carry"),
        (1, "raise", "raise"), (0, "strike", "strike"),
    ];

    public static string[] Compose(string race, string role, int frame, int tier = 1)
    {
        var grid = Enumerable.Range(0, H).Select(_ => new char[W]).ToArray();
        foreach (var row in grid) Array.Fill(row, '.');
        var (legs, arms, held) = Poses[frame];
        bool acting = frame >= 4;

        Stamp(grid, Cape(race, role));
        Stamp(grid, LegsFor(race, legs));
        foreach (var layer in Body(race, role, tier)) Stamp(grid, layer);
        Stamp(grid, ArmsFor(race, arms));
        if (arms == "raise") Stamp(grid, RaisedArm(race));
        var head = Head(race, role, tier);
        Stamp(grid, new Layer(Drop(race), head));
        Stamp(grid, Shield(race, role, tier));
        Stamp(grid, Held(race, role, acting ? held : "carry", tier));
        return grid.Select(r => new string(r)).ToArray();
    }

    static void Stamp(char[][] grid, Layer? layer)
    {
        if (layer == null) return;
        for (int y = 0; y < layer.Rows.Length; y++)
        {
            int gy = layer.Top + y;
            if (gy < 0 || gy >= H) continue;
            var row = layer.Rows[y];
            if (row.Length != W) throw new InvalidDataException($"Part row must be {W} wide: '{row}'");
            for (int x = 0; x < W; x++)
                if (row[x] != '.') grid[gy][x] = row[x];
        }
    }
}
