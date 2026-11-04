using Godot;

namespace ChronicleLands;

/// <summary>
/// One frame on a sprite sheet: the body region and the matching greyscale cloth region, tinted with the nation colour.
/// <paramref name="Density"/> sheet pixels make one sprite pixel: 1 for the generated art, more for the hand-drawn HD art.
/// </summary>
public sealed record SpritePair(Texture2D Body, Texture2D Cloth, Rect2 Source, float Density = 1)
{
    public float Width => Source.Size.X / Density;
    public float Height => Source.Size.Y / Density;
}

/// <summary>A sheet in a fixed grid, with its cloth sheet.</summary>
sealed record Sheet(Texture2D Body, Texture2D Cloth, int Cols, int Rows, float Density)
{
    public SpritePair Cell(int col, int row)
    {
        float w = (float)Body.GetWidth() / Cols, h = (float)Body.GetHeight() / Rows;
        return new SpritePair(Body, Cloth, new Rect2(col * w, row * h, w, h), Density);
    }
}

public enum Role { Villager, Soldier, General }

/// <summary>
/// Loads the sprite sheets in res://art (made by src/Chronicle.ArtGen; layout in art/atlas.json).
/// Repainting those PNGs, keeping the grid, changes the game's art without touching code.
/// People sheet: one row per race and role, columns walk0–walk3, wind-up, strike.
/// Buildings, houses, structures, ruins, ships and carts use the hand-drawn "_hd" sheets when they are there
/// (packed by src/Chronicle.ArtGen/import_redraw.py), and the generated ones otherwise. So do people, row by row:
/// a row the HD sheet leaves empty (later-era soldiers, for now) keeps its generated figure.
/// The farm produce sheet is a 4×4 grid of 64 px cells with nothing to tint, read left to right, top to bottom.
/// </summary>
public static class Sprites
{
    const int Tiers = 4;
    const int PersonW = 14, PersonH = 15, WallsW = 44, WallsH = 12, IconSize = 16, HdIconSize = 48, Roles = 3, Races = 4;
    public const int WalkFrames = 4, WindUp = 4, Strike = 5;

    /// <summary>Sheet pixels per sprite pixel in the HD sheets.</summary>
    const float HdDensity = 3;
    static Texture2D people = null!, peopleCloth = null!, walls = null!, wallsCloth = null!, farmProduce = null!, nature = null!;
    static Sheet buildings = null!, houses = null!, structures = null!, ruins = null!, ships = null!, carts = null!;
    static Sheet? peopleHd;
    /// <summary>Rows of the people sheet that have hand-drawn figures.</summary>
    static readonly HashSet<int> hdPeopleRows = [];
    static readonly Dictionary<Tool, Texture2D> icons = [];
    static readonly Dictionary<(int race, Role role, int frame, int tier), SpritePair> personCache = [];
    static readonly Dictionary<(int race, int tier), SpritePair> buildingCache = [];
    static readonly Dictionary<(int race, int variant), SpritePair> houseCache = [];
    static readonly Dictionary<(int race, int kind), SpritePair> structureCache = [];

    public static void Init()
    {
        if (people != null) return;
        people = Load("people");
        peopleCloth = Load("people_cloth");
        if (Exists("people_hd"))
        {
            peopleHd = new Sheet(Load("people_hd"), Load("people_hd_cloth"), WalkFrames + 2, Races * Tiers * Roles, HdDensity);
            var img = peopleHd.Body.GetImage();
            int rowH = img.GetHeight() / peopleHd.Rows;
            for (int r = 0; r < peopleHd.Rows; r++)
                if (!img.GetRegion(new Rect2I(0, r * rowH, img.GetWidth(), rowH)).IsInvisible()) hdPeopleRows.Add(r);
        }
        buildings = LoadSheet("buildings", 8, 4);
        houses = LoadSheet("houses", 3, 4);
        structures = LoadSheet("structures", 7, 4);
        ruins = LoadSheet("ruins", 1, 4);
        ships = LoadSheet("ships", 4, 4);
        carts = LoadSheet("cart", 1, 4);
        walls = Load("walls");
        wallsCloth = Load("walls_cloth");
        farmProduce = Load("farm_produce");
        nature = Load("nature");
        FieldArt.Init();

        // The hand-drawn icons are 48 px and scale down smoothly; the generated 16 px ones are doubled crisply.
        bool hdIcons = Exists("icons_hd");
        var iconSheet = Load(hdIcons ? "icons_hd" : "icons").GetImage();
        int cell = hdIcons ? HdIconSize : IconSize;
        foreach (Tool tool in Enum.GetValues<Tool>())
        {
            int i = (int)tool;
            if ((i + 1) * cell > iconSheet.GetWidth()) continue;
            var img = iconSheet.GetRegion(new Rect2I(i * cell, 0, cell, cell));
            img.Resize(IconSize * 2, IconSize * 2, hdIcons ? Image.Interpolation.Lanczos : Image.Interpolation.Nearest);
            icons[tool] = ImageTexture.CreateFromImage(img);
        }
    }

    /// <summary>The HD sheet of that name when there is one; else the generated sheet (the cart's has a single row).</summary>
    static Sheet LoadSheet(string name, int cols, int rows)
    {
        if (Exists(name + "_hd")) return new Sheet(Load(name + "_hd"), Load(name + "_hd_cloth"), cols, rows, HdDensity);
        return new Sheet(Load(name), Load(name + "_cloth"), cols, name == "cart" ? 1 : rows, 1);
    }

    static bool Exists(string name) =>
        ResourceLoader.Exists($"res://art/{name}.png") || Godot.FileAccess.FileExists($"res://art/{name}.png");

    /// <summary>
    /// Uses the imported texture when Godot has imported the art, and reads the PNG directly otherwise.
    /// Mipmaps let people shrink smoothly when the map is zoomed out.
    /// </summary>
    static Texture2D Load(string name)
    {
        string path = $"res://art/{name}.png";
        if (ResourceLoader.Exists(path)) return GD.Load<Texture2D>(path);
        var img = Image.LoadFromFile(ProjectSettings.GlobalizePath(path));
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>A frame of a person: 0–3 walking, <see cref="WindUp"/> and <see cref="Strike"/> for fighting or hoeing.</summary>
    public static SpritePair Person(int race, Role role, int frame = 1, int tier = 1)
    {
        race = Math.Clamp(race, 0, 3);
        frame = Math.Clamp(frame, 0, 5);
        tier = Math.Clamp(tier, 0, Tiers - 1);
        if (!personCache.TryGetValue((race, role, frame, tier), out var s))
        {
            int row = (race * Tiers + tier) * Roles + (int)role;
            personCache[(race, role, frame, tier)] = s = peopleHd != null && hdPeopleRows.Contains(row)
                ? peopleHd.Cell(frame, row)
                : new SpritePair(people, peopleCloth, new Rect2(frame * PersonW, row * PersonH, PersonW, PersonH));
        }
        return s;
    }

    /// <summary>
    /// Which kit soldiers carry in an era: 0 the first two eras (stone and bronze), 1 the next two (iron and steel),
    /// 2 the fifth (gunpowder, nature magic, steam, blood rites), 3 the last two.
    /// </summary>
    public static int Tier(int era) => era <= 1 ? 0 : era <= 3 ? 1 : era == 4 ? 2 : 3;

    /// <summary>Later-era cities are drawn in the second half of the buildings sheet.</summary>
    public static bool LateEra(int era) => era >= 4;

    /// <summary>The walk cycle frame for a moment in time; <paramref name="offset"/> keeps neighbours out of step.</summary>
    public static int WalkFrame(double time, int offset) => (int)((time * 8 + offset) % WalkFrames + WalkFrames) % WalkFrames;

    /// <summary>Alternates wind-up and strike.</summary>
    public static int ActFrame(double time, int offset) => ((int)(time * 5) + offset) % 2 == 0 ? WindUp : Strike;

    public static SpritePair Villager(int race) => Person(race, Role.Villager);

    public static SpritePair Building(int race, int tier, bool late = false)
    {
        race = Math.Clamp(race, 0, 3);
        int col = Math.Clamp(tier, 0, 3) + (late ? 4 : 0);
        if (!buildingCache.TryGetValue((race, col), out var s))
            buildingCache[(race, col)] = s = buildings.Cell(col, race);
        return s;
    }

    /// <summary>A small street house: one row per race, three variants.</summary>
    public static SpritePair House(int race, int variant)
    {
        race = Math.Clamp(race, 0, 3);
        variant = Math.Clamp(variant, 0, 2);
        if (!houseCache.TryGetValue((race, variant), out var s))
            houseCache[(race, variant)] = s = houses.Cell(variant, race);
        return s;
    }

    /// <summary>A strategic building; the sheet's columns follow StructureKind from Tower on. Walls use <see cref="Walls"/>.</summary>
    public static SpritePair Structure(int race, Chronicle.Sim.Entities.StructureKind kind)
    {
        race = Math.Clamp(race, 0, 3);
        int col = Math.Clamp((int)kind - 1, 0, 6);
        if (!structureCache.TryGetValue((race, col), out var s))
            structureCache[(race, col)] = s = structures.Cell(col, race);
        return s;
    }

    /// <summary>The front of a race's city walls.</summary>
    public static SpritePair Walls(int race)
    {
        race = Math.Clamp(race, 0, 3);
        if (!structureCache.TryGetValue((race, -1), out var s))
            structureCache[(race, -1)] = s = new SpritePair(walls, wallsCloth, new Rect2(0, race * WallsH, WallsW, WallsH));
        return s;
    }

    /// <summary>The ruins of a burned city, in the style of the race that built it.</summary>
    public static SpritePair Ruin(int race)
    {
        race = Math.Clamp(race, 0, 3);
        if (!structureCache.TryGetValue((race, -2), out var s))
            structureCache[(race, -2)] = s = ruins.Cell(0, race);
        return s;
    }

    public enum ShipRole { Fishing, Trade, War, LateWar }

    /// <summary>A ship in a race's style for a role; the sheet's columns follow <see cref="ShipRole"/>.</summary>
    public static SpritePair Ship(int race, ShipRole role)
    {
        race = Math.Clamp(race, 0, 3);
        int col = (int)role;
        if (!structureCache.TryGetValue((race, -10 - col), out var s))
            structureCache[(race, -10 - col)] = s = ships.Cell(col, race);
        return s;
    }

    /// <summary>Warships: the late design (steamer, glowing leaf ship, ironclad, iron galley) from the sixth era.</summary>
    public static ShipRole WarRole(int era) => era >= 5 ? ShipRole.LateWar : ShipRole.War;

    /// <summary>A trader's cart in a race's style (one shared cart with the generated art).</summary>
    public static SpritePair Cart(int race)
    {
        race = Math.Clamp(race, 0, 3);
        if (!structureCache.TryGetValue((race, -20), out var s))
            structureCache[(race, -20)] = s = carts.Cell(0, carts.Rows == 1 ? 0 : race);
        return s;
    }

    public static Texture2D? Icon(Tool tool) => icons.GetValueOrDefault(tool);

    /// <summary>Draws a sprite with its bottom centre at <paramref name="foot"/>, <paramref name="px"/> world units per sprite pixel.</summary>
    const int NatureW = 64, NatureH = 80;

    /// <summary>A tree from the top row of the nature sheet, standing at <paramref name="foot"/>.</summary>
    public static void DrawTree(CanvasItem canvas, int kind, Vector2 foot, float height, Color tint)
    {
        float width = height * NatureW / NatureH;
        canvas.DrawTextureRectRegion(nature, new Rect2(foot.X - width / 2, foot.Y - height, width, height), new Rect2(kind * NatureW, 0, NatureW, NatureH), tint);
    }

    const int FarmCell = 64;
    static Rect2 FarmSource(int cell) => new(cell % 4 * FarmCell, cell / 4 * FarmCell, FarmCell, FarmCell);

    /// <summary>One thing from the farm produce sheet, filling <paramref name="rect"/>.</summary>
    public static void DrawProduce(CanvasItem canvas, int cell, Rect2 rect) =>
        canvas.DrawTextureRectRegion(farmProduce, rect, FarmSource(cell));

    public static void Draw(CanvasItem canvas, SpritePair sprite, Vector2 foot, float px, Color cloth, float alpha = 1, bool flip = false)
    {
        if (flip)
        {
            // Mirror around the sprite's own foot point; sheets are drawn facing right.
            canvas.DrawSetTransform(foot, 0, new Vector2(-1, 1));
            Draw(canvas, sprite, Vector2.Zero, px, cloth, alpha);
            canvas.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            return;
        }
        var size = new Vector2(sprite.Width * px, sprite.Height * px);
        var rect = new Rect2(foot - new Vector2(size.X / 2, size.Y), size);
        canvas.DrawTextureRectRegion(sprite.Cloth, rect, sprite.Source, cloth with { A = alpha });
        canvas.DrawTextureRectRegion(sprite.Body, rect, sprite.Source, new Color(1, 1, 1, alpha));
    }
}
