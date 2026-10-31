namespace Chronicle.ArtGen;

/// <summary>
/// City buildings, painted in code at a finer pixel size than the old letter maps: shaded materials, roofs,
/// windows and doors, then an outline and a soft ground shadow. Grey cloth pixels are tinted with the nation colour.
/// Per race: hamlet, town, city, capital.
/// </summary>
public static class BuildingArt
{
    public const int W = 40, H = 36;

    /// <summary>A material in four tones: lit, base, shadow, deep. Cloth materials are greys for the cloth layer.</summary>
    sealed record Mat(Rgba Light, Rgba Base, Rgba Shadow, Rgba Deep, bool Cloth = false)
    {
        public Rgba Tone(int t) => t <= 0 ? Light : t == 1 ? Base : t == 2 ? Shadow : Deep;
    }

    static Mat M(string l, string b, string s, string d) => new(Rgba.Hex(l), Rgba.Hex(b), Rgba.Hex(s), Rgba.Hex(d));

    static readonly Mat Cloth = new(Rgba.Grey(255), Rgba.Grey(212), Rgba.Grey(160), Rgba.Grey(118), true);
    static readonly Mat Plaster = M("f6ecd4", "e2d4b4", "b9a983", "8a7a5a");
    static readonly Mat Timber = M("8f6842", "6b4a2b", "4e341e", "301f10");
    static readonly Mat Stone = M("d2cfc6", "aaa59a", "817c72", "5a554e");
    static readonly Mat Glow = M("fff4b8", "f3d36b", "e09a3a", "a85a20");
    static readonly Mat Dark = M("4a3a2c", "33271d", "251c15", "16110c");
    static readonly Mat Bark = M("93714c", "6e4e2e", "4c331d", "2e1f10");
    static readonly Mat Leaves = M("9ad866", "64a446", "3f7430", "264a1e");
    static readonly Mat Planks = M("d2ab78", "aa8256", "7e5d3a", "573f26");
    static readonly Mat Granite = M("c9cfd6", "9ca3aa", "71787f", "4b5157");
    static readonly Mat Rock = M("8d9298", "6c7177", "4e5358", "35383c");
    static readonly Mat Gold = M("ffe596", "e3b54a", "b08530", "7a5a1e");
    static readonly Mat Hide = M("ecd0a4", "c9a272", "9b7750", "6a4e32");
    static readonly Mat Bone = M("fffbee", "ebe3ca", "c2b89c", "918870");
    static readonly Mat Brick = M("de9268", "b9633f", "8c4630", "5e2c20");
    static readonly Mat Smoke = M("d8d8d4", "b4b4b0", "8e8e8a", "6a6a66");
    static readonly Mat MagicLeaves = M("a8f2d0", "5cc49a", "3a8a6c", "24544a");
    static readonly Mat Clay = M("d9875a", "b8623f", "8c4530", "5e2c20");     // terracotta tiles
    static readonly Mat Slate = M("8e9aa6", "6c7884", "4f5a66", "343d47");    // slate roofs and spires
    static readonly Mat Thatch = M("e3c37a", "c4a05a", "967540", "65502c");   // straw and reed

    // Swapped while painting a later era: humans build in brick, sylvan canopies take on a magical hue.
    static Mat houseWall = Plaster, houseRoof = Clay, canopy = Leaves;
    static readonly Rgba Outline = Rgba.Hex("1a1612");

    sealed class Painter(int w = W, int h = H)
    {
        public readonly Canvas Body = new(w, h), ClothLayer = new(w, h);
        readonly bool[] filled = new bool[w * h];

        public void Dot(int x, int y, Mat m, int tone)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            var c = m.Tone(tone);
            if (m.Cloth) { Body.Clear(x, y); ClothLayer.Set(x, y, c); }
            else { ClothLayer.Clear(x, y); Body.Set(x, y, c); }
            filled[y * w + x] = true;
        }

        public bool IsFilled(int x, int y) => Filled(x, y);

        bool Filled(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && filled[y * w + x];

        /// <summary>A wall seen slightly from the left: lit left edge, base front, a darker right-hand side face.</summary>
        public void Box(int x0, int y0, int w, int h, Mat m, int side = 2)
        {
            for (int y = y0; y < y0 + h; y++)
                for (int x = x0; x < x0 + w; x++)
                    Dot(x, y, m, x == x0 ? 0 : x >= x0 + w - side ? 2 : y == y0 + h - 1 ? 2 : 1);
        }

        /// <summary>A stone wall: like <see cref="Box"/> with mortar courses and staggered joints.</summary>
        public void Masonry(int x0, int y0, int w, int h, Mat m, int side = 2)
        {
            for (int y = y0; y < y0 + h; y++)
                for (int x = x0; x < x0 + w; x++)
                {
                    int row = y - y0, tone = x >= x0 + w - side ? 2 : 1;
                    bool mortar = row % 3 == 2 || (x - x0 + (row / 3 % 2) * 2) % 5 == 0;
                    if (x == x0 && !mortar) tone = 0;
                    Dot(x, y, m, mortar ? tone + 1 : tone);
                }
        }

        /// <summary>A pitched roof seen from the front: narrower at the ridge, shingle courses, a dark eave line.</summary>
        public void Roof(int x0, int y0, int w, int h, Mat m, int slope = 1)
        {
            for (int r = 0; r < h; r++)
            {
                int inset = (h - 1 - r) * slope;
                int left = x0 + inset, right = x0 + w - 1 - inset;
                if (right < left) continue;
                for (int x = left; x <= right; x++)
                {
                    int tone = r == h - 1 ? 3 : x == left || r == 0 ? 0 : x >= right - 1 ? 2 : 1;
                    if (tone == 1 && r % 2 == 1 && (x + r) % 4 == 0) tone = 2;
                    Dot(x, y0 + r, m, tone);
                }
            }
        }

        /// <summary>A triangle (gable, spire, tent): lit on the left of the centre line, shaded on the right.</summary>
        public void Peak(int cx, int apexY, int halfW, int h, Mat m, bool stripes = false)
        {
            for (int r = 0; r < h; r++)
            {
                int half = (int)Math.Round((r + 0.5) * halfW / h);
                for (int x = cx - half; x <= cx + half; x++)
                {
                    int tone = x < cx ? 0 : x == cx ? 1 : 2;
                    if (x == cx + half && half > 1) tone = 3;
                    if (stripes && tone < 3 && (x - cx + 64) / 2 % 2 == 1) tone++;
                    if (!stripes && r % 2 == 1 && tone == 1) tone = 2;
                    Dot(x, apexY + r, m, tone);
                }
            }
        }

        /// <summary>A rounded mass (canopy, mound, dome), lit from the upper left with a little texture.</summary>
        public void Blob(int cx, int cy, int rx, int ry, Mat m, int maxY = int.MaxValue, bool texture = true)
        {
            for (int y = cy - ry; y <= Math.Min(cy + ry, maxY); y++)
                for (int x = cx - rx; x <= cx + rx; x++)
                {
                    double dx = (x - cx) / (rx + 0.5), dy = (y - cy) / (ry + 0.5);
                    if (dx * dx + dy * dy > 1) continue;
                    double light = -dx * 0.8 - dy;
                    int n = texture ? Hash(x, y) % 7 : 3;
                    int tone = light > 0.55 ? 0 : light > -0.25 ? 1 : light > -0.85 ? 2 : 3;
                    if (n == 0 && tone < 3) tone++;
                    else if (n == 1 && tone > 0) tone--;
                    Dot(x, y, m, tone);
                }
        }

        public void Window(int x, int y, int w = 2, int h = 3)
        {
            for (int yy = y; yy < y + h; yy++)
                for (int xx = x; xx < x + w; xx++)
                    Dot(xx, yy, Glow, xx == x && yy == y ? 0 : yy == y + h - 1 ? 2 : 1);
            for (int xx = x - 1; xx <= x + w; xx++) Dot(xx, y + h, Timber, 3); // sill
        }

        public void Door(int x, int y, int w, int h, Mat m, bool arched = true)
        {
            for (int yy = y; yy < y + h; yy++)
                for (int xx = x; xx < x + w; xx++)
                {
                    if (arched && yy == y && (xx == x || xx == x + w - 1)) continue;
                    Dot(xx, yy, m, xx == x ? 2 : (xx - x) % 2 == 1 ? 3 : 2);
                }
        }

        public void Line(int x0, int y0, int x1, int y1, Mat m, int tone)
        {
            int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
            while (true)
            {
                Dot(x0, y0, m, tone);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        public void Crenels(int x0, int y, int w, Mat m)
        {
            for (int x = x0; x < x0 + w; x++)
                if ((x - x0) % 3 != 2) { Dot(x, y, m, x == x0 ? 0 : 1); Dot(x, y - 1, m, 0); }
        }

        /// <summary>A pole with a pennant in the nation colour.</summary>
        public void Flag(int x, int top, int pole, int len = 5)
        {
            for (int y = top; y < top + pole; y++) Dot(x, y, Timber, 3);
            for (int r = 0; r < 4; r++)
                for (int k = 0; k < len - Math.Abs(r - 1) * 2 + (r == 1 ? 0 : 1); k++)
                    Dot(x + 1 + k, top + r, Cloth, r == 0 ? 0 : r == 3 ? 2 : 1);
        }

        /// <summary>A hanging banner in the nation colour with a notched tail.</summary>
        public void Banner(int x, int y, int w, int h)
        {
            for (int xx = x - 1; xx <= x + w; xx++) Dot(xx, y, Timber, 3);
            for (int yy = y + 1; yy <= y + h; yy++)
                for (int xx = x; xx < x + w; xx++)
                {
                    if (yy == y + h && xx == x + w / 2) continue;
                    Dot(xx, yy, Cloth, xx == x ? 0 : xx == x + w - 1 ? 2 : 1);
                }
        }

        /// <summary>Sharpened stakes standing side by side.</summary>
        public void Palisade(int x0, int x1, int baseY, int h)
        {
            for (int x = x0; x <= x1; x += 2)
            {
                int top = baseY - h + (Hash(x, h) % 2);
                Dot(x, top - 1, Timber, 0);
                for (int y = top; y <= baseY; y++) { Dot(x, y, Timber, 1); Dot(x + 1, y, Timber, 2); }
            }
            for (int x = x0; x <= x1 + 1; x++) Dot(x, baseY - h / 2, Timber, 3);
        }

        public void Lantern(int x, int y) { Dot(x, y - 1, Dark, 3); Dot(x, y, Glow, 0); Dot(x, y + 1, Glow, 2); }

        /// <summary>Traces an outline around everything painted and lays a soft shadow on the ground beneath.</summary>
        public (Canvas body, Canvas cloth) Finish()
        {
            var edge = new List<(int, int)>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (!Filled(x, y) && (Filled(x - 1, y) || Filled(x + 1, y) || Filled(x, y - 1) || Filled(x, y + 1))) edge.Add((x, y));
            foreach (var (x, y) in edge) { Body.Set(x, y, Outline); filled[y * w + x] = true; }
            for (int y = h - 4; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double dx = (x - w / 2.0) / (w * 0.5), dy = (y - (h - 1.5)) / 2.5;
                    if (Filled(x, y) || dx * dx + dy * dy > 1) continue;
                    Body.Set(x, y, new Rgba(20, 16, 12, 70));
                }
            return (Body, ClothLayer);
        }
    }

    static int Hash(int x, int y) => (int)((uint)(x * 73856093 ^ y * 19349663 ^ 0x5bd1e995) % 1009);

    /// <summary>A city building. <paramref name="late"/> paints it as it looks from the fifth era on.</summary>
    public static (Canvas body, Canvas cloth) Paint(string race, int tier, bool late = false)
    {
        var p = new Painter();
        houseWall = late ? Brick : Plaster;
        houseRoof = late ? Slate : Clay;
        canopy = late ? MagicLeaves : Leaves;
        switch (race)
        {
            case "sylvan": Sylvan(p, tier); break;
            case "stonekin": Stonekin(p, tier); break;
            case "tusk": Tusk(p, tier); break;
            default: Human(p, tier); break;
        }
        if (late) LateTouches(p, race, tier);
        // Every settlement flies its nation's flag (the capitals' own flags already do).
        if (tier < 3 && race != "stonekin") p.Flag(race == "sylvan" ? 3 : 37, 20, 15, 4);
        if (tier < 3 && race == "stonekin") p.Flag(36, 17, 18, 4);
        houseWall = Plaster;
        houseRoof = Clay;
        canopy = Leaves;
        return p.Finish();
    }

    /// <summary>
    /// What a later era adds: smokestacks for industrial humans, glowing motes in the sylvans' magic trees,
    /// steam pipes and brass gears for the stonekin, iron-banded tents and war banners for the tusk empire.
    /// </summary>
    static void LateTouches(Painter p, string race, int tier)
    {
        switch (race)
        {
            case "sylvan":
                for (int k = 0; k < 6 + tier * 3; k++)
                {
                    int x = 4 + Hash(k, tier) % 32, y = 1 + Hash(tier, k) % 18;
                    if (p.IsFilled(x, y)) p.Dot(x, y, Glow, k % 2);
                }
                p.Lantern(3, 30); p.Lantern(37, 30);
                break;
            case "stonekin":
                foreach (int x in tier >= 2 ? new[] { 4, 34 } : new[] { 32 })
                {
                    p.Masonry(x, 16, 2, 19, Rock, 1);
                    p.Dot(x, 15, Glow, 0); p.Dot(x + 1, 15, Glow, 1);
                    p.Blob(x + 1, 12, 2, 2, Smoke, int.MaxValue, false);
                }
                if (tier >= 2)
                    foreach (int x in new[] { 9, 31 })
                    {
                        p.Blob(x, 24, 2, 2, Gold, int.MaxValue, false);
                        p.Dot(x, 24, Dark, 3);
                    }
                break;
            case "tusk":
                for (int y = 22; y <= 32; y += 5)
                    for (int x = 2; x < 38; x++)
                        if (p.IsFilled(x, y) && p.IsFilled(x, y - 1) && p.IsFilled(x, y + 1)) p.Dot(x, y, Granite, x % 3 == 0 ? 2 : 1);
                p.Flag(2, 16, 19);
                p.Flag(37, 16, 19, 2);
                break;
            default:
                if (tier >= 2)
                {
                    // A factory chimney smoking beside the town.
                    p.Masonry(35, 8, 3, 27, Brick, 1);
                    p.Blob(36, 5, 2, 2, Smoke, int.MaxValue, false);
                    p.Blob(38, 2, 2, 2, Smoke, int.MaxValue, false);
                }
                if (tier == 3)
                    foreach (int x in new[] { 6, 30 })
                    {
                        p.Box(x, 19, 4, 2, Dark, 1); // cannon on the walls
                        p.Dot(x + (x < 20 ? -1 : 4), 19, Dark, 3);
                    }
                break;
        }
    }

    // ---------------------------------------------------------------- strategic buildings

    public const int StructW = 24, StructH = 24;
    /// <summary>Columns of the structures sheet, matching StructureKind from Tower onwards (walls have their own strip).</summary>
    public static readonly string[] StructureKinds = ["tower", "barracks", "forge", "library", "market", "mine", "port"];

    public const int ShipW = 24, ShipH = 16, ShipTiers = 4;
    /// <summary>Columns of the ships sheet: what each ship is for.</summary>
    public static readonly string[] ShipRoles = ["fishing", "trade", "war", "war_late"];

    static readonly Mat Sailcloth = M("f4ead0", "dccda6", "b4a37e", "80715a");
    static readonly Mat Iron = M("9aa2aa", "6e767e", "4c535a", "30363c");

    /// <summary>A hull from x0 to x1, narrowing towards the keel over <paramref name="depth"/> rows below the rail.</summary>
    static void Hull(Painter p, int x0, int x1, int rail, int depth, Mat m, bool banded = false)
    {
        for (int r = 0; r < depth; r++)
            for (int x = x0 + r; x <= x1 - r; x++)
                p.Dot(x, rail + r, m, r == 0 ? 0 : r == depth - 1 ? 3 : x > (x0 + x1) / 2 + 3 ? 2 : 1);
        for (int x = x0; x <= x1; x++) p.Dot(x, rail, Dark, 2);
        if (banded) for (int x = x0 + 3; x < x1 - 2; x += 4) for (int r = 1; r < depth - 1; r++) p.Dot(x, rail + r, Iron, 1);
    }

    static void Sail(Painter p, int mast, int top, int bottom, int half, Mat m)
    {
        for (int y = top; y <= bottom; y++)
            for (int x = mast - half; x <= mast + half; x++)
                p.Dot(x, y, m, x == mast - half ? 0 : x >= mast + half - 1 ? 2 : 1);
    }

    static void Oars(Painter p, int x0, int x1, int rail)
    {
        for (int x = x0; x <= x1; x += 3) p.Line(x, rail + 2, x - 2, rail + 5, Timber, 2);
    }

    /// <summary>
    /// A ship for a role, in a race's style. Fishing boats work near ports; trade ships carry merchants and colonists;
    /// warships carry armies, and from the sixth era the late warship (steamer, glowing leaf ship, ironclad, iron galley).
    /// The nation's colour shows on flags, sail bands and the warships' sails. The waterline is row 14.
    /// </summary>
    public static (Canvas body, Canvas cloth) PaintShip(string race, int role)
    {
        var p = new Painter(ShipW, ShipH);
        switch (race, role)
        {
            // Humans: a rowing boat with a net, a cog with a cream sail, a warship with a striped sail and shields, a steamer.
            case ("human", 0):
                Hull(p, 4, 19, 10, 4, Planks);
                p.Line(9, 3, 9, 10, Timber, 1);
                for (int y = 4; y < 9; y++) for (int x = 10; x <= 13; x++) if ((x + y) % 2 == 0) p.Dot(x, y, Bone, 2); // the net
                p.Box(15, 8, 3, 2, Planks, 1);
                break;
            case ("human", 1):
                Hull(p, 2, 21, 10, 4, Planks);
                p.Line(11, 0, 11, 10, Timber, 1);
                Sail(p, 11, 1, 8, 5, Sailcloth);
                p.Box(3, 8, 3, 2, Planks, 1); p.Box(17, 8, 3, 2, Cloth, 1); // cargo, one bale in the nation's colour
                p.Flag(11, 0, 1, 3);
                break;
            case ("human", 2):
                Hull(p, 1, 22, 10, 4, Planks);
                foreach (int m in new[] { 8, 15 }) { p.Line(m, 0, m, 10, Timber, 1); Sail(p, m, 1, 8, 3, Sailcloth); }
                for (int y = 1; y <= 8; y++) { p.Dot(8, y, Cloth, 1); p.Dot(15, y, Cloth, 1); } // a band of the nation's colour
                for (int x = 3; x <= 19; x += 3) p.Dot(x, 11, Cloth, 0); // shields along the rail
                p.Flag(15, 0, 1, 3);
                break;
            case ("human", _):
                Hull(p, 1, 22, 10, 4, Iron);
                p.Box(6, 6, 9, 4, Plaster, 1);
                p.Window(8, 7, 1, 1); p.Window(11, 7, 1, 1);
                p.Box(16, 2, 3, 8, Dark, 1);
                for (int x = 16; x <= 18; x++) p.Dot(x, 4, Cloth, 1);
                p.Blob(18, 0, 2, 1, Smoke, int.MaxValue, false);
                break;

            // Sylvans: a leaf canoe, a curved hull under a green leaf sail, a twin-hulled war boat, a glowing leaf ship.
            case ("sylvan", 0):
                Hull(p, 3, 20, 11, 3, Bark);
                p.Dot(2, 10, Leaves, 1); p.Dot(21, 10, Leaves, 1); p.Dot(1, 9, Leaves, 0); p.Dot(22, 9, Leaves, 0);
                p.Blob(10, 9, 2, 1, Leaves, int.MaxValue, false); // a basket of greens
                break;
            case ("sylvan", 1):
                Hull(p, 2, 21, 10, 4, Bark);
                p.Dot(1, 9, Leaves, 1); p.Dot(22, 9, Leaves, 1);
                p.Line(11, 0, 11, 10, Bark, 1);
                Sail(p, 11, 1, 8, 5, Leaves);
                for (int y = 2; y <= 7; y++) p.Dot(11 + (y - 4) / 2, y, Leaves, 0); // the leaf's vein
                p.Flag(11, 0, 1, 3);
                break;
            case ("sylvan", 2):
                Hull(p, 1, 22, 12, 2, Bark);
                Hull(p, 1, 22, 9, 2, Bark); // twin hulls
                p.Line(11, 0, 11, 9, Bark, 1);
                Sail(p, 11, 1, 7, 6, Leaves);
                for (int y = 1; y <= 7; y++) p.Dot(11, y, Cloth, 1);
                for (int x = 4; x <= 19; x += 5) p.Line(x, 6, x, 9, Granite, 0); // spears
                break;
            case ("sylvan", _):
                Hull(p, 2, 21, 10, 4, Bark);
                p.Line(11, 0, 11, 10, Bark, 1);
                Sail(p, 11, 1, 8, 6, MagicLeaves);
                for (int k = 0; k < 5; k++) p.Dot(7 + k * 2, 2 + k % 2 * 3, Glow, 0);
                for (int y = 1; y <= 8; y++) p.Dot(11, y, Cloth, 1);
                break;

            // Stonekin: a boxy iron-banded boat with a crane, an ore barge, an armoured oared warship, a steam ironclad.
            case ("stonekin", 0):
                Hull(p, 4, 19, 10, 4, Planks, banded: true);
                p.Line(16, 4, 16, 10, Iron, 1); p.Line(16, 4, 12, 6, Iron, 1); p.Dot(12, 7, Bone, 1); // crane and net
                break;
            case ("stonekin", 1):
                Hull(p, 1, 22, 10, 4, Planks, banded: true);
                for (int x = 4; x <= 16; x += 4) { p.Box(x, 7, 3, 3, Planks, 1); p.Dot(x + 1, 6, Rock, 0); p.Dot(x, 6, Rock, 1); } // ore crates
                p.Flag(20, 3, 7, 3);
                break;
            case ("stonekin", 2):
                Hull(p, 1, 22, 9, 5, Planks, banded: true);
                Oars(p, 4, 20, 10);
                p.Line(10, 0, 10, 9, Iron, 1);
                Sail(p, 10, 1, 7, 4, Iron);
                for (int y = 3; y <= 5; y++) p.Dot(10, y, Cloth, 1); // the emblem in the nation's colour
                p.Box(17, 5, 3, 4, Granite, 1);
                break;
            case ("stonekin", _):
                Hull(p, 1, 22, 9, 5, Iron, banded: true);
                p.Box(5, 5, 10, 4, Granite, 1);
                p.Box(16, 1, 3, 8, Dark, 1);
                for (int x = 16; x <= 18; x++) p.Dot(x, 3, Cloth, 1);
                p.Blob(18, 0, 2, 1, Smoke, int.MaxValue, false);
                p.Blob(4, 7, 2, 2, Gold, int.MaxValue, false); p.Dot(4, 7, Dark, 3);
                break;

            // Tusk: a tusk-prowed boat under a hide awning, a longboat with a hide sail and bales, a red-sailed longship, an iron galley.
            case ("tusk", 0):
                Hull(p, 3, 20, 10, 4, Planks);
                p.Line(20, 10, 22, 6, Bone, 0); p.Line(3, 10, 1, 6, Bone, 1);
                for (int x = 8; x <= 15; x++) p.Dot(x, 6, Hide, x % 2); // the awning
                p.Line(8, 6, 8, 10, Timber, 2); p.Line(15, 6, 15, 10, Timber, 2);
                break;
            case ("tusk", 1):
                Hull(p, 2, 21, 10, 4, Planks);
                p.Line(21, 10, 23, 6, Bone, 0); p.Line(2, 10, 0, 6, Bone, 1);
                p.Line(11, 0, 11, 10, Timber, 1);
                Sail(p, 11, 1, 8, 5, Hide);
                for (int x = 6; x <= 16; x++) p.Dot(x, 5, Cloth, 1); // a zigzag of the nation's colour
                p.Box(4, 8, 3, 2, Hide, 1); p.Box(16, 8, 3, 2, Hide, 1);
                break;
            case ("tusk", 2):
                Hull(p, 1, 22, 10, 4, Planks);
                p.Line(22, 10, 23, 5, Bone, 0); p.Line(1, 10, 0, 5, Bone, 1);
                Oars(p, 4, 19, 10);
                p.Line(11, 0, 11, 10, Timber, 1);
                Sail(p, 11, 1, 8, 6, Cloth); // the war sail is all nation colour
                for (int x = 4; x <= 19; x += 3) p.Dot(x, 11, Bone, 0); // round shields
                break;
            default:
                Hull(p, 1, 22, 10, 4, Planks, banded: true);
                p.Line(22, 10, 23, 5, Bone, 0); p.Line(1, 10, 0, 5, Bone, 1);
                Oars(p, 4, 19, 10);
                p.Line(11, 0, 11, 10, Iron, 1);
                Sail(p, 11, 1, 8, 6, Cloth);
                for (int x = 4; x <= 19; x += 3) p.Dot(x, 11, Granite, 0);
                break;
        }
        return p.Finish();
    }

    /// <summary>A race's building materials: walls, roofs, trim.</summary>
    static (Mat wall, Mat roof, Mat trim) Materials(string race) => race switch
    {
        "sylvan" => (Planks, Leaves, Bark),
        "stonekin" => (Granite, Rock, Gold),
        "tusk" => (Hide, Hide, Timber),
        _ => (Plaster, Clay, Timber),
    };

    /// <summary>A strategic building in the race's style. Ground is row 22.</summary>
    public static (Canvas body, Canvas cloth) PaintStructure(string race, string kind)
    {
        var p = new Painter(StructW, StructH);
        var (wall, roof, trim) = Materials(race);
        switch (kind)
        {
            case "tower":
                if (race == "sylvan")
                {
                    p.Box(10, 8, 4, 15, Bark, 1);
                    p.Blob(12, 4, 7, 4, Leaves);
                    for (int x = 6; x <= 18; x++) { p.Dot(x, 9, Planks, x == 6 ? 0 : 1); p.Dot(x, 10, Planks, 3); }
                    p.Banner(16, 10, 2, 4);
                    p.Lantern(7, 11);
                }
                else if (race == "tusk")
                {
                    foreach (int x in new[] { 7, 16 }) p.Line(x, 22, x + (x < 12 ? 2 : -2), 10, Timber, x < 12 ? 1 : 2);
                    p.Line(8, 16, 15, 16, Timber, 2);
                    p.Box(6, 7, 12, 3, Planks, 1);
                    p.Peak(12, 1, 7, 6, Hide, stripes: true);
                    p.Blob(12, 12, 2, 2, Bone, StructH, false);
                    p.Dot(11, 12, Dark, 3); p.Dot(13, 12, Dark, 3);
                }
                else
                {
                    var m = race == "stonekin" ? Granite : Stone;
                    p.Masonry(8, 6, 8, 17, m);
                    p.Crenels(8, 5, 8, m);
                    p.Window(11, 10, 2, 3);
                    if (race == "stonekin") for (int x = 8; x < 16; x++) p.Dot(x, 15, Gold, x % 2);
                    p.Flag(12, 0, 5);
                }
                break;

            case "barracks":
                if (race == "tusk")
                {
                    p.Peak(12, 5, 10, 18, Hide, stripes: true);
                    p.Door(10, 17, 4, 6, Dark);
                    foreach (int s in new[] { -1, 1 }) for (int k = 0; k < 7; k++) p.Dot(12 + s * (6 + k / 3), 22 - k, Bone, s < 0 ? 0 : 2);
                }
                else
                {
                    p.Box(2, 13, 20, 10, wall);
                    for (int y = 13; y <= 22; y++) { p.Dot(2, y, trim, 1); p.Dot(21, y, trim, 2); }
                    p.Roof(1, 8, 22, 5, roof);
                    p.Door(10, 17, 4, 6, Dark);
                    p.Window(5, 15, 2, 2); p.Window(17, 15, 2, 2);
                }
                // A rack of spears by the door.
                for (int x = 0; x < 3; x++) p.Line(x * 2 + 1, 22, x * 2 + 1, 14, Timber, 2);
                for (int x = 0; x < 3; x++) p.Dot(x * 2 + 1, 13, Granite, 0);
                p.Flag(22, 4, 9, 2);
                break;

            case "forge":
                p.Masonry(15, 4, 3, 10, race == "stonekin" ? Granite : Stone, 1);
                p.Dot(16, 3, Glow, 0); p.Dot(15, 2, Glow, 1); p.Dot(17, 1, Glow, 2);
                p.Box(4, 13, 14, 10, wall);
                p.Roof(3, 9, 16, 4, roof);
                p.Door(6, 17, 4, 6, Glow);
                // The anvil outside, with sparks.
                p.Box(19, 19, 4, 2, Granite, 1);
                p.Box(20, 21, 2, 2, Rock, 1);
                p.Dot(21, 17, Glow, 0); p.Dot(19, 16, Glow, 1); p.Dot(22, 15, Glow, 0);
                break;

            case "library":
                if (race == "sylvan")
                {
                    p.Box(8, 8, 8, 15, Bark, 2);
                    p.Blob(12, 6, 10, 6, Leaves);
                    p.Door(10, 16, 4, 7, Glow);
                    p.Lantern(5, 13); p.Lantern(19, 13); p.Lantern(12, 3);
                }
                else if (race == "tusk")
                {
                    p.Peak(12, 6, 8, 17, Hide, stripes: true);
                    p.Door(11, 18, 3, 5, Glow);
                    foreach (int x in new[] { 2, 20 }) { p.Box(x, 10, 2, 13, Timber, 1); p.Blob(x + 1, 9, 2, 2, Bone, StructH, false); }
                    for (int y = 10; y < 16; y++) p.Dot(12, y, Cloth, y % 2);
                }
                else
                {
                    var m = race == "stonekin" ? Granite : Stone;
                    p.Masonry(3, 11, 18, 12, m);
                    p.Peak(12, 3, 10, 8, race == "stonekin" ? Gold : Slate);
                    for (int x = 5; x < 20; x += 4) p.Window(x, 14, 2, 3);
                    p.Door(10, 18, 4, 5, Dark);
                }
                break;

            case "market":
                foreach (int x0 in new[] { 1, 13 })
                {
                    p.Box(x0 + 1, 17, 9, 6, Planks, 1);
                    for (int x = x0; x < x0 + 11; x++)
                        for (int y = 11; y < 15; y++) p.Dot(x, y, Cloth, (x / 2 % 2 == 0 ? 0 : 2) + (y == 14 ? 1 : 0));
                    p.Line(x0, 15, x0, 22, Timber, 2); p.Line(x0 + 10, 15, x0 + 10, 22, Timber, 2);
                    for (int k = 0; k < 3; k++) p.Dot(x0 + 3 + k * 2, 16, k == 1 ? Gold : Leaves, 0);
                }
                p.Box(10, 19, 3, 4, Planks, 1); // a crate between the stalls
                break;

            case "port":
                // A pier running into the water with a boat tied up, a shed and cargo on the quay.
                for (int x = 0; x < 24; x++) { p.Dot(x, 19, Planks, x % 3 == 0 ? 2 : 0); p.Dot(x, 20, Planks, 3); }
                for (int x = 2; x < 24; x += 5) p.Line(x, 21, x, 23, Timber, 2);
                p.Box(1, 12, 9, 7, wall);
                p.Roof(0, 8, 11, 4, roof);
                p.Door(4, 14, 3, 5, Dark);
                for (int r = 0; r < 3; r++) for (int x = 12 + r; x <= 22 - r; x++) p.Dot(x, 15 + r, Planks, r == 2 ? 3 : 1); // the moored boat
                p.Line(17, 8, 17, 15, Timber, 1);
                for (int y = 9; y < 13; y++) for (int x = 14; x <= 20; x++) p.Dot(x, y, Cloth, x == 14 ? 0 : x == 20 ? 2 : 1);
                p.Box(11, 16, 2, 3, Planks, 1); // crates
                p.Lantern(10, 10);
                break;

            default: // mine
                p.Blob(12, 22, 11, 11, race == "sylvan" ? Leaves : Rock, 22);
                p.Masonry(8, 14, 8, 9, Granite, 1);
                p.Door(10, 16, 4, 7, Dark);
                p.Line(9, 15, 9, 22, Timber, 1); p.Line(14, 15, 14, 22, Timber, 2); p.Line(9, 14, 14, 14, Timber, 1);
                p.Box(17, 19, 5, 3, Planks, 1); // the ore cart
                p.Dot(18, 18, Gold, 0); p.Dot(20, 18, Gold, 1);
                p.Dot(18, 22, Dark, 3); p.Dot(21, 22, Dark, 3);
                p.Lantern(15, 14);
                break;
        }
        return p.Finish();
    }

    public const int RuinW = 32, RuinH = 20;

    /// <summary>A burned city: broken wall stubs in the race's material, charred beams, rubble and ash. Ground is row 18.</summary>
    public static (Canvas body, Canvas cloth) PaintRuin(string race)
    {
        var p = new Painter(RuinW, RuinH);
        var (wall, _, _) = Materials(race);
        var stone = race == "stonekin" ? Granite : race == "tusk" ? Bone : Stone;
        // Broken wall stubs of uneven height.
        foreach (var (x, h) in new[] { (3, 7), (8, 4), (20, 9), (26, 5) })
        {
            if (race == "human" || race == "stonekin") p.Masonry(x, 19 - h, 4, h, stone, 1);
            else p.Box(x, 19 - h, 3, h, wall, 1);
            for (int k = 0; k < 4; k++) if (Hash(x, k) % 2 == 0) p.Dot(x + k, 19 - h, Dark, 2); // jagged, scorched tops
        }
        // Charred beams fallen across the rubble.
        p.Line(9, 16, 18, 11, Dark, 2);
        p.Line(12, 18, 21, 14, Dark, 3);
        p.Line(22, 10, 25, 7, Dark, 2);
        // Rubble heaps and ash.
        p.Blob(14, 18, 4, 2, stone, 18);
        p.Blob(25, 18, 3, 1, stone, 18);
        for (int k = 0; k < 14; k++)
        {
            int x = 1 + Hash(k, 7) % 30, y = 15 + Hash(7, k) % 4;
            if (!p.IsFilled(x, y)) p.Dot(x, y, Smoke, 2 + k % 2);
        }
        if (race == "tusk") { p.Blob(5, 10, 2, 2, Bone, RuinH, false); p.Dot(4, 10, Dark, 3); p.Dot(6, 10, Dark, 3); } // a skull on a post
        if (race == "sylvan") p.Box(22, 4, 2, 6, Bark, 1); // a burned trunk
        return p.Finish();
    }

    public const int WallsW = 44, WallsH = 12;

    /// <summary>The front of a city's walls, drawn across the foot of its buildings. Ground is row 10.</summary>
    public static (Canvas body, Canvas cloth) PaintWalls(string race)
    {
        var p = new Painter(WallsW, WallsH);
        switch (race)
        {
            case "sylvan":
                for (int x = 2; x < 42; x += 5) p.Blob(x + 2, 7, 3, 3, Leaves, 10);
                for (int x = 1; x < 43; x += 5) p.Box(x, 4, 2, 7, Bark, 1);
                p.Door(19, 5, 6, 6, Planks);
                break;
            case "tusk":
                p.Palisade(1, 41, 10, 7);
                for (int x = 5; x < 40; x += 9) p.Dot(x, 2, Bone, 0);
                p.Door(19, 5, 6, 6, Dark);
                break;
            default:
                var m = race == "stonekin" ? Granite : Stone;
                p.Masonry(1, 4, 42, 7, m, 1);
                p.Crenels(1, 3, 42, m);
                if (race == "stonekin") for (int x = 1; x < 43; x++) p.Dot(x, 7, Gold, x % 2);
                p.Door(19, 5, 6, 6, Dark);
                p.Banner(15, 4, 2, 3); p.Banner(27, 4, 2, 3);
                break;
        }
        return p.Finish();
    }

    public const int HouseW = 14, HouseH = 14, HouseVariants = 3;

    /// <summary>A small house for the streets around a city, in the same style and pixel size as the city buildings. Ground is row 12.</summary>
    public static (Canvas body, Canvas cloth) PaintHouse(string race, int variant)
    {
        var p = new Painter(HouseW, HouseH);
        switch (race, variant)
        {
            case ("human", 0):
                p.Masonry(8, 2, 2, 4, Stone, 1);
                p.Box(3, 7, 8, 6, Plaster);
                for (int y = 7; y <= 12; y++) { p.Dot(3, y, Timber, 1); p.Dot(10, y, Timber, 2); }
                p.Roof(1, 3, 12, 4, Clay);
                p.Door(4, 9, 2, 4, Dark, false);
                p.Window(7, 8, 2, 2);
                break;
            case ("human", 1):
                p.Box(2, 7, 10, 6, Timber);
                for (int x = 3; x < 11; x += 2) p.Dot(x, 8, Timber, 2);
                p.Roof(1, 4, 12, 3, Thatch);
                p.Door(5, 9, 3, 4, Dark);
                break;
            case ("human", _):
                p.Box(4, 5, 6, 8, Plaster);
                p.Peak(7, 1, 4, 4, Slate);
                p.Window(5, 6, 1, 2);
                p.Door(7, 10, 2, 3, Dark, false);
                break;

            case ("sylvan", 0):
                p.Box(6, 7, 3, 6, Bark, 1);
                p.Blob(7, 4, 5, 4, Leaves);
                p.Door(7, 10, 1, 3, Glow, false);
                break;
            case ("sylvan", 1):
                p.Box(4, 8, 7, 5, Planks, 1);
                p.Peak(7, 3, 4, 5, Thatch);
                p.Door(7, 10, 1, 3, Glow, false);
                break;
            case ("sylvan", _):
                p.Blob(7, 9, 5, 5, Leaves, 12);
                p.Dot(4, 6, Cloth, 1); p.Dot(4, 7, Cloth, 2);
                p.Door(6, 9, 2, 4, Glow);
                break;

            case ("stonekin", 0):
                p.Blob(7, 12, 6, 6, Rock, 12);
                p.Masonry(5, 8, 5, 5, Granite, 1);
                p.Door(6, 10, 2, 3, Gold, false);
                break;
            case ("stonekin", 1):
                p.Masonry(3, 7, 8, 6, Granite);
                p.Peak(7, 3, 5, 4, Rock);
                p.Door(6, 9, 2, 4, Gold);
                break;
            case ("stonekin", _):
                p.Masonry(9, 3, 2, 4, Granite, 1);
                p.Dot(9, 2, Glow, 0);
                p.Blob(6, 12, 5, 6, Rock, 12);
                p.Door(5, 9, 2, 4, Gold);
                p.Dot(9, 9, Cloth, 1); p.Dot(9, 10, Cloth, 2);
                break;

            case ("tusk", 2):
                p.Blob(7, 12, 6, 6, Hide, 12);
                for (int x = 2; x <= 12; x++) p.Dot(x, 9, Cloth, x % 3 == 0 ? 2 : 1);
                p.Door(6, 10, 2, 3, Dark);
                break;
            case ("tusk", _):
                p.Line(5, 0, 7, 2, Timber, 1);
                p.Line(9, 0, 7, 2, Timber, 2);
                p.Peak(7, 2, 6, 11, variant == 0 ? Thatch : Hide, stripes: true);
                for (int r = 0; r < 4; r++)
                    for (int x = 7 - r / 2; x <= 7 + r / 2; x++) p.Dot(x, 9 + r, Dark, 2 + r % 2);
                break;
        }
        return p.Finish();
    }

    // ---------------------------------------------------------------- humans: timber houses, a church, a stone castle

    static void Cottage(Painter p, int x, int w, int wallTop, int roofH, bool chimney)
    {
        int ground = 34, h = ground - wallTop + 1;
        if (chimney) p.Masonry(x + w - 5, wallTop - roofH - 2, 3, roofH + 2, Stone, 1);
        p.Box(x, wallTop, w, h, houseWall);
        if (houseWall == Brick)
            for (int y = wallTop + 1; y <= ground; y += 2)
                for (int xx = x + (y / 2 % 2) * 2; xx < x + w; xx += 4) p.Dot(xx, y, Brick, 2); // brick courses
        for (int y = wallTop; y <= ground; y++) { p.Dot(x, y, Timber, 1); p.Dot(x + w - 1, y, Timber, 2); }
        for (int xx = x; xx < x + w; xx++) p.Dot(xx, wallTop, Timber, 2);
        int mid = wallTop + h / 2;
        for (int xx = x; xx < x + w; xx++) p.Dot(xx, mid, Timber, 2);
        p.Roof(x - 2, wallTop - roofH, w + 4, roofH, houseRoof);
        p.Door(x + 2, ground - 4, 3, 5, Dark);
        for (int wx = x + 7; wx + 2 < x + w - 1; wx += 5) p.Window(wx, mid - 3, 2, 2);
    }

    static void Human(Painter p, int tier)
    {
        switch (tier)
        {
            case 0:
                p.Palisade(3, 9, 34, 4);
                Cottage(p, 13, 15, 25, 8, true);
                break;
            case 1:
                Cottage(p, 3, 16, 23, 9, true);
                Cottage(p, 22, 14, 26, 7, false);
                break;
            case 2:
                p.Masonry(16, 9, 9, 26, Stone);
                p.Peak(20, 0, 5, 10, Slate);
                p.Door(18, 12, 3, 4, Glow);
                Cottage(p, 2, 13, 24, 8, true);
                Cottage(p, 26, 12, 23, 8, false);
                p.Door(18, 29, 3, 6, Dark);
                break;
            default:
                // Two towers with conical roofs, a crenellated curtain wall and a central keep flying the nation's flag.
                p.Masonry(13, 9, 14, 26, Stone);
                p.Crenels(13, 8, 14, Stone);
                p.Flag(20, 0, 8);
                p.Window(16, 13, 2, 3); p.Window(23, 13, 2, 3);
                p.Masonry(3, 22, 34, 13, Stone);
                p.Crenels(3, 21, 34, Stone);
                foreach (int tx in new[] { 2, 29 })
                {
                    p.Masonry(tx, 12, 9, 23, Stone);
                    p.Peak(tx + 4, 3, 5, 9, Slate);
                    p.Window(tx + 3, 16, 2, 3);
                }
                p.Door(17, 26, 6, 9, Dark);
                for (int x = 18; x <= 21; x += 2) for (int y = 27; y <= 34; y++) p.Dot(x, y, Granite, 2); // portcullis
                p.Banner(13, 23, 3, 5); p.Banner(24, 23, 3, 5);
                break;
        }
    }

    // ---------------------------------------------------------------- sylvan: living trees with platforms, lanterns and banners

    static void Tree(Painter p, int cx, int trunkW, int top, int rx, int ry)
    {
        for (int y = top + ry; y <= 34; y++)
        {
            int flare = y >= 32 ? 34 - y == 0 ? 2 : 1 : 0;
            p.Box(cx - trunkW / 2 - flare, y, trunkW + flare * 2, 1, Bark, 1);
        }
        p.Blob(cx, top + ry / 2 + 1, rx, ry, canopy);
    }

    static void Platform(Painter p, int x0, int x1, int y)
    {
        for (int x = x0; x <= x1; x++) { p.Dot(x, y, Planks, x == x0 ? 0 : 1); p.Dot(x, y + 1, Planks, 3); }
        for (int x = x0; x <= x1; x += 3) p.Dot(x, y - 1, Planks, 2);
        p.Line(x0 + 1, y + 2, x0 + 4, y + 5, Bark, 2);
        p.Line(x1 - 1, y + 2, x1 - 4, y + 5, Bark, 2);
    }

    static void Pod(Painter p, int cx, int baseY, int half)
    {
        p.Box(cx - half, baseY - 4, half * 2 + 1, 4, Planks, 1);
        p.Peak(cx, baseY - 4 - half - 1, half + 1, half + 1, Thatch);
        p.Door(cx, baseY - 3, 1, 3, Glow, false);
    }

    static void Sylvan(Painter p, int tier)
    {
        switch (tier)
        {
            case 0:
                Tree(p, 22, 4, 6, 10, 9);
                p.Door(21, 29, 3, 5, Glow);
                p.Banner(28, 20, 2, 5);
                p.Blob(9, 31, 5, 3, Leaves, 34);
                break;
            case 1:
                Tree(p, 10, 3, 6, 8, 8);
                Tree(p, 27, 5, 2, 11, 9);
                Platform(p, 19, 36, 24);
                Pod(p, 31, 23, 3);
                p.Door(26, 30, 3, 5, Glow);
                p.Lantern(21, 26); p.Lantern(12, 21);
                break;
            case 2:
                Tree(p, 20, 8, 0, 17, 10);
                Platform(p, 4, 35, 24);
                Pod(p, 9, 23, 3); Pod(p, 31, 23, 3);
                p.Door(18, 28, 4, 7, Glow);
                p.Banner(13, 26, 2, 5); p.Banner(25, 26, 2, 5);
                p.Lantern(6, 26); p.Lantern(34, 26); p.Lantern(20, 18);
                break;
            default:
                Tree(p, 20, 10, 0, 19, 11);
                Platform(p, 2, 37, 26);
                Platform(p, 8, 31, 17);
                Pod(p, 6, 25, 3); Pod(p, 34, 25, 3); Pod(p, 12, 16, 2); Pod(p, 28, 16, 2);
                p.Door(17, 28, 6, 7, Glow);
                for (int y = 29; y <= 34; y++) p.Dot(20, y, Gold, 1);
                p.Banner(13, 27, 3, 6); p.Banner(24, 27, 3, 6);
                p.Lantern(4, 28); p.Lantern(36, 28); p.Lantern(20, 19); p.Lantern(15, 8); p.Lantern(25, 6);
                break;
        }
    }

    // ---------------------------------------------------------------- stonekin: halls carved into rock, gold doors, forge glow

    static void Mound(Painter p, int cx, int rx, int ry, bool chimney)
    {
        if (chimney)
        {
            p.Masonry(cx + rx / 2, 34 - ry - 4, 3, 5, Granite, 1);
            p.Dot(cx + rx / 2 + 1, 34 - ry - 5, Glow, 1);
        }
        p.Blob(cx, 34, rx, ry, Rock, 34);
        p.Blob(cx - rx / 3, 34 - ry + 1, rx / 2, 2, Leaves, 34); // moss on the crown
        p.Masonry(cx - 3, 34 - ry / 2 - 3, 7, ry / 2 + 4, Granite, 1);
        p.Peak(cx, 34 - ry / 2 - 6, 4, 3, Granite);
        p.Door(cx - 1, 34 - 4, 3, 5, Gold);
        p.Lantern(cx + 4, 34 - 4);
    }

    static void Hall(Painter p, int apex, int halfW, int facadeTop, bool grand)
    {
        p.Peak(20, apex, halfW, 35 - apex, Rock);
        if (grand) p.Peak(20, apex, 5, 5, Granite); // snow and bare granite at the summit
        int fw = grand ? 22 : 18, fx = 20 - fw / 2;
        p.Masonry(fx, facadeTop, fw, 35 - facadeTop, Granite, 1);
        p.Peak(20, facadeTop - 6, fw / 2 + 1, 6, Granite);
        for (int x = fx + 1; x < fx + fw - 1; x += 4)
            for (int y = facadeTop + 1; y <= 34; y++) p.Dot(x, y, Granite, 0); // columns
        for (int x = fx; x < fx + fw; x++) p.Dot(x, facadeTop, Gold, x % 2); // rune band
        p.Door(17, 26, 6, 9, Gold);
        for (int y = 27; y <= 34; y++) p.Dot(20, y, Gold, 3);
        p.Window(fx + 2, facadeTop + 3, 2, 2);
        p.Window(fx + fw - 4, facadeTop + 3, 2, 2);
    }

    static void Stonekin(Painter p, int tier)
    {
        switch (tier)
        {
            case 0:
                Mound(p, 20, 11, 9, true);
                p.Banner(26, 27, 2, 4);
                break;
            case 1:
                Mound(p, 11, 9, 8, true);
                Mound(p, 28, 10, 10, false);
                p.Masonry(19, 22, 3, 13, Granite, 1);
                p.Dot(20, 21, Glow, 0);
                break;
            case 2:
                Hall(p, 3, 18, 19, false);
                p.Banner(12, 21, 2, 5); p.Banner(26, 21, 2, 5);
                break;
            default:
                Hall(p, 1, 19, 17, true);
                p.Flag(20, 0, 5);
                foreach (int tx in new[] { 2, 32 })
                {
                    p.Masonry(tx, 20, 6, 15, Granite, 1);
                    p.Crenels(tx, 19, 6, Granite);
                    p.Window(tx + 2, 24, 2, 2);
                }
                p.Banner(11, 19, 2, 6); p.Banner(27, 19, 2, 6);
                break;
        }
    }

    // ---------------------------------------------------------------- tusk: tents of hide and cloth, tusks, totems, palisades

    static void Tent(Painter p, int cx, int halfW, int h, Mat m)
    {
        int apex = 35 - h;
        p.Line(cx - 2, apex - 3, cx, apex + 1, Timber, 1);
        p.Line(cx + 2, apex - 3, cx, apex + 1, Timber, 2);
        p.Peak(cx, apex, halfW, h, m, stripes: true);
        for (int r = 0; r < Math.Min(6, h - 2); r++)
            for (int x = cx - r / 2; x <= cx + r / 2; x++) p.Dot(x, 34 - Math.Min(6, h - 2) + 1 + r, Dark, 2 + r % 2);
    }

    static void Tusks(Painter p, int cx, int gap, int baseY, int h)
    {
        foreach (int s in new[] { -1, 1 })
            for (int k = 0; k < h; k++)
            {
                int x = cx + s * (gap + (k < h / 2 ? k / 3 : (h - k) / 3));
                p.Dot(x, baseY - k, Bone, s < 0 ? 0 : 2);
                if (k < h - 2) p.Dot(x + s, baseY - k, Bone, s < 0 ? 1 : 3);
            }
    }

    static void Totem(Painter p, int x, int top)
    {
        p.Box(x, top + 3, 3, 35 - top - 3, Timber, 1);
        p.Blob(x + 1, top + 1, 2, 2, Bone, H, false);
        p.Dot(x, top + 1, Dark, 3); p.Dot(x + 2, top + 1, Dark, 3);
        p.Dot(x - 1, top + 6, Cloth, 1); p.Dot(x + 3, top + 6, Cloth, 2);
    }

    static void Tusk(Painter p, int tier)
    {
        switch (tier)
        {
            case 0:
                Tent(p, 20, 9, 16, Hide);
                Tusks(p, 20, 11, 34, 7);
                break;
            case 1:
                Totem(p, 4, 18);
                Tent(p, 14, 8, 15, Hide);
                Tent(p, 27, 9, 18, Thatch);
                break;
            case 2:
                p.Palisade(1, 7, 34, 9);
                p.Palisade(32, 38, 34, 9);
                p.Blob(20, 34, 13, 14, Hide, 34);
                for (int x = 8; x <= 32; x++) p.Dot(x, 26, Cloth, x % 3 == 0 ? 2 : 1);
                for (int x = 9; x <= 31; x++) p.Dot(x, 27, Cloth, 2);
                p.Door(17, 28, 6, 7, Dark);
                Tusks(p, 20, 4, 34, 9);
                p.Flag(20, 15, 6);
                break;
            default:
                p.Palisade(0, 8, 34, 11);
                p.Palisade(31, 39, 34, 11);
                Tent(p, 20, 15, 28, Hide);
                Tusks(p, 20, 6, 34, 13);
                Totem(p, 9, 16);
                Totem(p, 29, 16);
                p.Flag(20, 1, 6);
                for (int x = 17; x <= 23; x++) p.Dot(x, 34, Glow, x % 2 == 0 ? 1 : 2); // hearth glow at the doorway
                break;
        }
    }
}
