using Godot;

namespace ChronicleLands;

/// <summary>The ground of a farm plot. Earth furrows run the same way everywhere, so neighbouring plots join into one field.</summary>
public enum FieldSoil { Earth, Paddy, Mud, Fallow, Parched, Grove }

/// <summary>What stands on a plot.</summary>
public enum FieldGrowth { None, Sprouts, Wheat, Stubble, RiceSeedlings, RiceGrowing, RiceRipe, Vegetables, Potatoes, Orchard, Vines, Weeds, Withered }

/// <summary>
/// Farmland painted pixel by pixel at start-up instead of drawn as framed pictures: soil that reaches its neighbours
/// and frays where the field ends, and crops that stand up over the plot behind them.
/// Pixels are chosen from a position hash, so the same plot always looks the same.
/// </summary>
public static class FieldArt
{
    /// <summary>Neighbouring plots, as bits of a plot's edge mask.</summary>
    public const int West = 1, East = 2, North = 4, South = 8;

    public const int Variants = 4;
    /// <summary>Art pixels per tile, and how far crops may stand above their tile.</summary>
    const int Cell = 16, Overhang = 8;
    /// <summary>Each cell repeats its edge pixels around itself, so filtering never picks up the cell next door.</summary>
    const int Gutter = 2, SoilPitch = Cell + Gutter * 2, CropPitch = Cell + Overhang + Gutter * 2, CropPitchX = Cell + Gutter * 2;
    const int SoilVariants = 2, Masks = 16;

    static Texture2D soilSheet = null!, cropSheet = null!;

    static readonly Color Earth = new("7a5a36"), Furrow = new("5f4529"), Ridge = new("8c6c46");
    static readonly Color Water = new("5f8f9e"), WaterLight = new("8cb7c0"), Silt = new("6b5a40"), Puddle = new("56696a");
    static readonly Color Weedy = new("7f7a45"), WeedyDark = new("6c6c3c"), Dry = new("a8885a"), Crack = new("7a5f3a");
    static readonly Color Turf = new("5d7f3e"), TurfDark = new("4f6f36");
    static readonly Color Leaf = new("6ea83a"), LeafDark = new("4f7f32"), LeafLight = new("9cc75a");
    static readonly Color Gold = new("c2a846"), GoldDark = new("9c8436"), GoldLight = new("e8d478"), Straw = new("d8c060");
    static readonly Color Bark = new("5a3a22"), Crown = new("3d6a44"), CrownLight = new("5b8a58"), Apple = new("c9503a");
    static readonly Color Carrot = new("e08a30"), Flower = new("f0ead0"), Grape = new("6a3f8f"), Stake = new("7a5a3a"), Dead = new("8a6e42");

    public static void Init()
    {
        var soil = Image.CreateEmpty(SoilPitch * Masks * SoilVariants, SoilPitch * Enum.GetValues<FieldSoil>().Length, false, Image.Format.Rgba8);
        foreach (var kind in Enum.GetValues<FieldSoil>())
            for (int mask = 0; mask < Masks; mask++)
                for (int v = 0; v < SoilVariants; v++)
                    Blit(soil, PaintSoil(kind, mask, v), (mask * SoilVariants + v) * SoilPitch, (int)kind * SoilPitch);
        soil.GenerateMipmaps();
        soilSheet = ImageTexture.CreateFromImage(soil);

        var crops = Image.CreateEmpty(CropPitchX * Variants, CropPitch * Enum.GetValues<FieldGrowth>().Length, false, Image.Format.Rgba8);
        foreach (var growth in Enum.GetValues<FieldGrowth>())
            for (int v = 0; v < Variants; v++)
                Blit(crops, PaintCrop(growth, v), v * CropPitchX, (int)growth * CropPitch);
        crops.GenerateMipmaps();
        cropSheet = ImageTexture.CreateFromImage(crops);
    }

    public static void DrawSoil(CanvasItem canvas, FieldSoil kind, int mask, int variant, Rect2 tile, float alpha = 1) =>
        canvas.DrawTextureRectRegion(soilSheet, tile,
            new Rect2((mask * SoilVariants + variant % SoilVariants) * SoilPitch + Gutter, (int)kind * SoilPitch + Gutter, Cell, Cell), new Color(1, 1, 1, alpha));

    public static void DrawCrop(CanvasItem canvas, FieldGrowth growth, int variant, Rect2 tile)
    {
        if (growth == FieldGrowth.None) return;
        float over = tile.Size.Y * Overhang / Cell;
        canvas.DrawTextureRectRegion(cropSheet, new Rect2(tile.Position.X, tile.Position.Y - over, tile.Size.X, tile.Size.Y + over),
            new Rect2(variant * CropPitchX + Gutter, (int)growth * CropPitch + Gutter, Cell, Cell + Overhang));
    }

    static uint Hash(int x, int y, int k)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + k * 1442695041);
        h = (h ^ (h >> 13)) * 1274126177u;
        return h ^ (h >> 16);
    }

    static float Rand(int x, int y, int k) => (Hash(x, y, k) & 0xFFFF) / 65535f;

    static void Blit(Image sheet, Color[,] cell, int ox, int oy)
    {
        int w = cell.GetLength(0), h = cell.GetLength(1);
        for (int y = -Gutter; y < h + Gutter; y++)
            for (int x = -Gutter; x < w + Gutter; x++)
                sheet.SetPixel(ox + Gutter + x, oy + Gutter + y, cell[Math.Clamp(x, 0, w - 1), Math.Clamp(y, 0, h - 1)]);
    }

    // ---------------------------------------------------------------- soil

    static Color[,] PaintSoil(FieldSoil kind, int mask, int v)
    {
        var px = new Color[Cell, Cell];
        for (int y = 0; y < Cell; y++)
            for (int x = 0; x < Cell; x++)
            {
                // How far inside the field this pixel lies, on the sides with no plot next door; the edge wanders a little.
                int west = (mask & West) != 0 ? 99 : x - 1 - (int)(Rand(y / 2, v, 301) * 3);
                int east = (mask & East) != 0 ? 99 : Cell - 2 - x - (int)(Rand(y / 2, v, 302) * 3);
                int north = (mask & North) != 0 ? 99 : y - 1 - (int)(Rand(x / 2, v, 303) * 3);
                int south = (mask & South) != 0 ? 99 : Cell - 2 - y - (int)(Rand(x / 2, v, 304) * 3);
                int inside = Math.Min(Math.Min(west, east), Math.Min(north, south));
                if (inside < 0) continue;
                var c = SoilPixel(kind, x, y, v);
                px[x, y] = inside == 0 ? c.Darkened(0.18f) : c;
            }
        return px;
    }

    static Color SoilPixel(FieldSoil kind, int x, int y, int v)
    {
        float r = Rand(x, y, 310 + v);
        switch (kind)
        {
            case FieldSoil.Earth: return y % 4 == 0 ? Furrow : y % 4 == 1 ? (r < 0.5f ? Ridge : Earth) : r < 0.12f ? Furrow : Earth;
            case FieldSoil.Paddy: return r < 0.1f ? WaterLight : Water;
            case FieldSoil.Mud: return r < 0.18f ? Puddle : y % 4 == 0 ? Furrow : Silt;
            case FieldSoil.Fallow: return r < 0.3f ? WeedyDark : r < 0.42f ? Earth : Weedy;
            case FieldSoil.Parched: return r < 0.16f || (x + y * 2) % 7 == 0 && r < 0.6f ? Crack : Dry;
            default: return r < 0.3f ? TurfDark : Turf;
        }
    }

    // ---------------------------------------------------------------- crops

    static Color[,] PaintCrop(FieldGrowth growth, int v)
    {
        var px = new Color[Cell, Cell + Overhang];
        void Put(int x, int y, Color c)
        {
            y += Overhang; // y is measured from the top of the tile, and crops may stand above it
            if (x >= 0 && y >= 0 && x < Cell && y < Cell + Overhang) px[x, y] = c;
        }
        void Stalk(int x, int foot, int height, Color stem, Color head)
        {
            for (int k = 0; k < height; k++) Put(x, foot - k, k == height - 1 ? head : stem);
        }
        float R(int x, int y, int k) => Rand(x, y, 320 + k + v * 40);

        switch (growth)
        {
            case FieldGrowth.Sprouts:
                for (int y = 2; y < Cell; y += 4)
                    for (int x = (y / 4 + v) % 3; x < Cell; x += 3)
                        if (R(x, y, 0) < 0.8f) Stalk(x, y, 2, Leaf, LeafLight);
                break;
            case FieldGrowth.Wheat:
                for (int y = 3; y < Cell + 1; y += 2)
                    for (int x = y % 4 == 1 ? 1 : 0; x < Cell; x += 2)
                    {
                        var stem = R(x, y, 1) < 0.5f ? Gold : GoldDark;
                        Stalk(x, y, 5 + (int)(R(x, y, 2) * 4), stem, R(x, y, 3) < 0.6f ? GoldLight : Straw);
                    }
                break;
            case FieldGrowth.Stubble:
                for (int y = 2; y < Cell; y += 4)
                    for (int x = (y / 4 + v) % 2; x < Cell; x += 2)
                        Put(x, y, R(x, y, 4) < 0.5f ? Straw : GoldDark);
                if (v == 0) // a sheaf left standing to dry
                {
                    Stalk(7, 11, 7, Gold, GoldLight); Stalk(8, 11, 7, GoldDark, GoldLight); Stalk(6, 11, 5, Gold, Straw); Stalk(9, 11, 5, Gold, Straw);
                    Put(7, 8, GoldDark); Put(8, 8, GoldDark);
                }
                break;
            case FieldGrowth.RiceSeedlings:
                for (int y = 2 + v % 2; y < Cell; y += 4)
                    for (int x = 1 + v % 2; x < Cell; x += 4)
                        Stalk(x, y, 2, Leaf, LeafLight);
                break;
            case FieldGrowth.RiceGrowing:
                for (int y = 2; y < Cell + 1; y += 3)
                    for (int x = (y + v) % 3; x < Cell; x += 3)
                    {
                        int h = 3 + (int)(R(x, y, 5) * 3);
                        Stalk(x, y, h, LeafDark, Leaf);
                        Put(x + 1, y - h + 1, LeafLight);
                    }
                break;
            case FieldGrowth.RiceRipe:
                for (int y = 2; y < Cell + 1; y += 2)
                    for (int x = (y + v) % 2 * 2; x < Cell; x += 3)
                    {
                        int h = 4 + (int)(R(x, y, 6) * 3);
                        Stalk(x, y, h, new Color("8a9a48"), Gold);
                        Put(x + 1, y - h + 1, GoldLight); // the heavy ear droops
                        Put(x + 1, y - h + 2, Straw);
                    }
                break;
            case FieldGrowth.Vegetables:
                for (int y = 3; y < Cell; y += 4)
                    for (int x = (y / 4 + v) % 2; x < Cell; x += 4)
                    {
                        Put(x, y, LeafDark); Put(x + 1, y, Leaf); Put(x + 2, y, LeafDark);
                        Put(x, y - 1, Leaf); Put(x + 1, y - 1, LeafLight); Put(x + 2, y - 1, Leaf); Put(x + 1, y - 2, Leaf);
                        float kind = R(x, y, 7);
                        if (kind < 0.25f) Put(x + 1, y, Apple);
                        else if (kind < 0.5f) Put(x + 1, y, Carrot);
                    }
                break;
            case FieldGrowth.Potatoes:
                for (int y = 3; y < Cell; y += 4)
                    for (int x = 0; x < Cell; x++)
                    {
                        Put(x, y, R(x, y, 8) < 0.5f ? LeafDark : Leaf);
                        if (R(x, y, 9) < 0.7f) Put(x, y - 1, LeafDark);
                        if (R(x, y, 10) < 0.1f) Put(x, y - 1, Flower);
                    }
                break;
            case FieldGrowth.Orchard:
                foreach (var (tx, ty) in new[] { (3 + v % 2, 7), (11 - v % 2, 8), (7, 15) })
                {
                    Stalk(tx, ty, 3, Bark, Bark);
                    for (int dy = -3; dy <= 3; dy++)
                        for (int dx = -3; dx <= 3; dx++)
                            if (dx * dx + dy * dy <= 10)
                            {
                                float roll = R(tx + dx, ty + dy, 11);
                                Put(tx + dx, ty - 5 + dy, roll < 0.14f ? Apple : dx - dy < 0 ? CrownLight : Crown);
                            }
                }
                break;
            case FieldGrowth.Vines:
                for (int y = 5; y < Cell + 1; y += 5)
                    for (int x = 0; x < Cell; x++)
                    {
                        if (x % 5 == 2) Stalk(x, y, 4, Stake, Stake);
                        for (int k = 1; k <= 3; k++)
                            if (R(x, y + k, 12) < 0.8f) Put(x, y - k, R(x, y + k, 13) < 0.5f ? LeafDark : Leaf);
                        if (R(x, y, 14) < 0.22f) { Put(x, y - 1, Grape); Put(x, y, Grape); }
                    }
                break;
            case FieldGrowth.Weeds:
                for (int k = 0; k < 14; k++)
                {
                    int x = (int)(R(k, 1, 15) * Cell), y = 1 + (int)(R(k, 2, 15) * (Cell - 1));
                    Stalk(x, y, 1 + (int)(R(k, 3, 15) * 3), LeafDark, R(k, 4, 15) < 0.15f ? Straw : Leaf);
                }
                break;
            case FieldGrowth.Withered:
                for (int k = 0; k < 12; k++)
                {
                    int x = (int)(R(k, 1, 16) * Cell), y = 1 + (int)(R(k, 2, 16) * (Cell - 1));
                    Stalk(x, y, 2 + (int)(R(k, 3, 16) * 3), Dead, Crack);
                }
                break;
        }
        return px;
    }
}
