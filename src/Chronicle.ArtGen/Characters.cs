namespace Chronicle.ArtGen;

/// <summary>
/// Characters are assembled from parts on a 12×13 grid, back to front: cape, legs, body, armour, arms, head, shield, weapon.
/// Tones are chosen by letter (see Designs) and the outline is added around the finished silhouette, so every
/// combination of race, role and pose comes out clean without drawing each frame by hand.
/// Frames: 0–3 walk cycle, 4 wind-up, 5 strike (or hoe up / hoe down for villagers).
/// </summary>
public static class Characters
{
    public const int W = 12, H = 13, Frames = 6;

    public static readonly string[] Races = ["human", "sylvan", "stonekin", "tusk"];
    public static readonly string[] Roles = ["villager", "soldier", "general"];

    // A layer is a list of rows placed at a starting row; '.' leaves what is underneath.
    sealed record Layer(int Top, string[] Rows);

    // ---------------------------------------------------------------- heads (rows 0–5)

    static readonly string[] Face = ["...2e22e3...", "...222223...", "....2233...."];

    static string[] Head(string race, string role) => (race, role) switch
    {
        ("human", "villager") => ["....4444....", "...444445...", "...412225...", .. Face],
        ("human", "soldier") => ["....mmmm....", "...mmmmmn...", "...nnnnnn...", .. Face],
        ("human", _) => ["....gggg....", "...gmmmmg...", "...nnnnnn...", .. Face],

        ("sylvan", "general") => [".....AB.....", "....ABBC....", "...AgggBC...", "..2B2e2eC2..", "...B2222C...", "....B23C...."],
        ("sylvan", _) => [".....AB.....", "....ABBC....", "...ABBBBC...", "..2B2e2eC2..", "...B2222C...", "....B23C...."],

        ("stonekin", "villager") => ["....4444....", "...444444...", "...2e22e3...", "..54444445..", "..54444445..", "...544445..."],
        ("stonekin", "soldier") => ["....mmmm....", "...mmmmmn...", "...2e22e3...", "..54444445..", "..54444445..", "...544445..."],
        ("stonekin", _) => ["....gggg....", "...gmmmmg...", "...2e22e3...", "..54444445..", "..54444445..", "...544445..."],

        ("tusk", "villager") => [".....5......", "....5455....", "...222223...", "...2e22e3...", "...W2222W...", "....2233...."],
        ("tusk", "soldier") => [".....5......", "...mmmmmn...", "...222223...", "...2e22e3...", "...W2222W...", "....2233...."],
        _ => ["..W......W..", "..WW5455WW..", "...222223...", "...2e22e3...", "...W2222W...", "....2233...."],
    };

    // Stonekin are short: head and body sit two rows lower and their legs are shorter.
    static int Drop(string race) => race == "stonekin" ? 2 : 0;

    // ---------------------------------------------------------------- bodies (rows 6–9, robes reach row 11)

    static Layer[] Body(string race, string role)
    {
        int d = Drop(race);
        if (race == "sylvan")
            return [new(6, ["...ABBBBC...", "...ABBBBC...", "...ABBBBC...", "...ABBBBC...", "...ABBBBC...", "....BBBC...."])];
        if (race == "stonekin")
            return [new(6 + d, ["..AABBBBCC..", "..ABBBBBBC..", "...xxxxxX..."])];
        var tunic = new Layer(6 + d, ["...ABBBBC...", "...ABBBBC...", "...ABBBBC...", "...xxxxxX..."]);
        if (role != "villager" && race == "human") return [tunic, new(6, ["....mmmn....", "....mmnn...."])];
        if (role != "villager" && race == "tusk") return [tunic, new(6, ["..n......n..", "....WWW....."])];
        return [tunic];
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

    static Layer? Shield(string race, string role) =>
        role != "villager" && race is "human" or "stonekin"
            ? new(7 + Drop(race), [".mn.........", "mmmn........", "mmmn........", ".nn........."])
            : null;

    /// <summary>The weapon (or the villager's hoe) for a race in a pose: carried, raised, or striking.</summary>
    static Layer? Held(string race, string role, string pose)
    {
        int d = Drop(race);
        if (role == "villager")
            return pose switch
            {
                "raise" => new(1 + d, ["........bb..", ".........w..", ".........w..", ".........w.."]),
                "strike" => new(8 + d, ["..........w.", "..........w.", "...........b"]),
                _ => null,
            };
        return (race, pose) switch
        {
            ("human", "raise") => new(0, [".........m..", ".........m..", ".........w..", ".........w..", ".........w..", ".........w..", ".........w.."]),
            ("human", "strike") => new(6, ["...........m"]),
            ("human", _) => new(0, ["..........m.", "..........m.", "..........w.", "..........w.", "..........w.", "..........w.", "..........w.", "..........w.", "..........w.", "..........w.", "..........w."]),

            ("sylvan", "raise") => new(4, ["..........w.", "...........w", "..........Ww", "...........w", "..........w."]),
            ("sylvan", "strike") => new(5, ["..........w.", "...........w", ".........WWm", "...........w", "..........w."]),
            ("sylvan", _) => new(4, ["..........w.", "...........w", "...........w", "...........w", "..........w."]),

            ("stonekin", "raise") => new(1 + d, ["........mm..", "........mw..", ".........w..", ".........w.."]),
            ("stonekin", "strike") => new(6 + d, ["..........wm", "...........m"]),
            ("stonekin", _) => new(4 + d, ["..........mm", "..........mw", "..........w.", "..........w.", "..........w."]),

            ("tusk", "raise") => new(0, ["........ww..", "........ww..", ".........w..", ".........w.."]),
            ("tusk", "strike") => new(5, ["..........ww", "...........w"]),
            _ => new(3, ["..........ww", "..........ww", "..........w.", "..........w.", "..........w.", "..........w."]),
        };
    }

    // ---------------------------------------------------------------- assembly

    static readonly (int legs, string arms, string held)[] Poses =
    [
        (0, "swingR", "carry"), (1, "down", "carry"), (2, "swingL", "carry"), (1, "down", "carry"),
        (1, "raise", "raise"), (0, "strike", "strike"),
    ];

    public static string[] Compose(string race, string role, int frame)
    {
        var grid = Enumerable.Range(0, H).Select(_ => new char[W]).ToArray();
        foreach (var row in grid) Array.Fill(row, '.');
        var (legs, arms, held) = Poses[frame];
        bool acting = frame >= 4;

        Stamp(grid, Cape(race, role));
        Stamp(grid, LegsFor(race, legs));
        foreach (var layer in Body(race, role)) Stamp(grid, layer);
        Stamp(grid, ArmsFor(race, arms));
        if (arms == "raise") Stamp(grid, RaisedArm(race));
        var head = Head(race, role);
        Stamp(grid, new Layer(Drop(race), head));
        Stamp(grid, Shield(race, role));
        Stamp(grid, Held(race, role, acting ? held : "carry"));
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
