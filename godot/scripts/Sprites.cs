using Godot;

namespace ChronicleLands;

/// <summary>
/// One frame in the sprite atlas: the body region and the matching greyscale cloth region, tinted with the nation colour.
/// <paramref name="Density"/> sheet pixels make one sprite pixel: 1 for the generated art, more for the hand-drawn HD art.
/// </summary>
public sealed record SpritePair(Rect2 Source, Rect2 ClothSource, float Density = 1)
{
    public float Width => Source.Size.X / Density;
    public float Height => Source.Size.Y / Density;
}

/// <summary>A sheet in a fixed grid, with its cloth sheet, by where they lie in the atlas.</summary>
sealed record Sheet(Rect2I Body, Rect2I Cloth, int Cols, int Rows, float Density)
{
    public SpritePair Cell(int col, int row)
    {
        float w = (float)Body.Size.X / Cols, h = (float)Body.Size.Y / Rows;
        return new SpritePair(new Rect2(Body.Position.X + col * w, Body.Position.Y + row * h, w, h),
            new Rect2(Cloth.Position.X + col * w, Cloth.Position.Y + row * h, w, h), Density);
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
/// All of them are packed into one atlas at start-up: the renderer can only batch sprites that share a texture, and
/// thousands of people and buildings, each drawn body and cloth, would otherwise cost a draw call apiece.
/// </summary>
public static class Sprites
{
    const int Tiers = 4;
    const int IconSize = 16, HdIconSize = 48, Roles = 3, Races = 4;
    public const int WalkFrames = 4, WindUp = 4, Strike = 5;

    /// <summary>Sheet pixels per sprite pixel in the HD sheets.</summary>
    const float HdDensity = 3;
    static Texture2D atlas = null!;
    static readonly Dictionary<string, Rect2I> places = [];
    static Sheet people = null!, walls = null!, buildings = null!, houses = null!, structures = null!, ruins = null!, ships = null!, carts = null!;
    static Sheet? peopleHd;
    static Rect2I farmProduce, nature;
    /// <summary>Rows of the people sheet that have hand-drawn figures.</summary>
    static readonly HashSet<int> hdPeopleRows = [];
    static readonly Dictionary<Tool, Texture2D> icons = [];
    static readonly Dictionary<(int race, Role role, int frame, int tier), SpritePair> personCache = [];
    static readonly Dictionary<(int race, int tier), SpritePair> buildingCache = [];
    static readonly Dictionary<(int race, int variant), SpritePair> houseCache = [];
    static readonly Dictionary<(int race, int kind), SpritePair> structureCache = [];

    public static void Init()
    {
        if (atlas != null) return;
        var image = PackAtlas();
        people = PlainSheet("people", WalkFrames + 2, Races * Tiers * Roles);
        if (Exists("people_hd"))
        {
            peopleHd = new Sheet(places["people_hd"], places["people_hd_cloth"], WalkFrames + 2, Races * Tiers * Roles, HdDensity);
            var body = peopleHd.Body;
            int rowH = body.Size.Y / peopleHd.Rows;
            for (int r = 0; r < peopleHd.Rows; r++)
                if (!image.GetRegion(new Rect2I(body.Position.X, body.Position.Y + r * rowH, body.Size.X, rowH)).IsInvisible()) hdPeopleRows.Add(r);
        }
        image.GenerateMipmaps();
        atlas = ImageTexture.CreateFromImage(image);
        buildings = LoadSheet("buildings", 8, 4);
        houses = LoadSheet("houses", 3, 4);
        structures = LoadSheet("structures", 7, 4);
        ruins = LoadSheet("ruins", 1, 4);
        ships = LoadSheet("ships", 4, 4);
        carts = LoadSheet("cart", 1, 4);
        walls = PlainSheet("walls", 1, Races);
        farmProduce = places["farm_produce"];
        nature = places["nature"];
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
        if (Exists(name + "_hd")) return new Sheet(places[name + "_hd"], places[name + "_hd_cloth"], cols, rows, HdDensity);
        return PlainSheet(name, cols, name == "cart" ? 1 : rows);
    }

    static Sheet PlainSheet(string name, int cols, int rows) => new(places[name], places[name + "_cloth"], cols, rows, 1);

    /// <summary>Lays every sheet out in rows, tallest first, with a margin so mipmaps of one never bleed into the next.</summary>
    static Image PackAtlas()
    {
        const int MaxWidth = 2048, Margin = 8;
        var names = new List<string> { "farm_produce", "nature" };
        foreach (var plain in new[] { "people", "walls", "buildings", "houses", "structures", "ruins", "ships", "cart" })
        {
            names.Add(plain);
            names.Add(plain + "_cloth");
            if (Exists(plain + "_hd"))
            {
                names.Add(plain + "_hd");
                names.Add(plain + "_hd_cloth");
            }
        }
        var sheets = names.Select(name =>
        {
            var img = Load(name).GetImage();
            if (img.IsCompressed()) img.Decompress();
            img.ClearMipmaps();
            img.Convert(Image.Format.Rgba8);
            return (name, img);
        }).OrderByDescending(s => s.img.GetHeight()).ToList();

        int x = Margin, y = Margin, rowHeight = 0, width = 0;
        foreach (var (name, img) in sheets)
        {
            if (x + img.GetWidth() + Margin > MaxWidth)
            {
                x = Margin;
                y += rowHeight + Margin;
                rowHeight = 0;
            }
            places[name] = new Rect2I(x, y, img.GetWidth(), img.GetHeight());
            x += img.GetWidth() + Margin;
            width = Math.Max(width, x);
            rowHeight = Math.Max(rowHeight, img.GetHeight());
        }
        var image = Image.CreateEmpty(width, y + rowHeight + Margin, false, Image.Format.Rgba8);
        foreach (var (name, img) in sheets)
            image.BlitRect(img, new Rect2I(Vector2I.Zero, img.GetSize()), places[name].Position);
        return image;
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
                : people.Cell(frame, row);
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
            structureCache[(race, -1)] = s = walls.Cell(0, race);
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

    const int NatureW = 64, NatureH = 80;

    /// <summary>A tree from the top row of the nature sheet, standing at <paramref name="foot"/>.</summary>
    public static void DrawTree(CanvasItem canvas, int kind, Vector2 foot, float height, Color tint)
    {
        float width = height * NatureW / NatureH;
        canvas.DrawTextureRectRegion(atlas, new Rect2(foot.X - width / 2, foot.Y - height, width, height),
            new Rect2(nature.Position.X + kind * NatureW, nature.Position.Y, NatureW, NatureH), tint);
    }

    const int FarmCell = 64;

    /// <summary>One thing from the farm produce sheet, filling <paramref name="rect"/>.</summary>
    public static void DrawProduce(CanvasItem canvas, int cell, Rect2 rect) =>
        canvas.DrawTextureRectRegion(atlas, rect, new Rect2(farmProduce.Position.X + cell % 4 * FarmCell, farmProduce.Position.Y + cell / 4 * FarmCell, FarmCell, FarmCell));

    /// <summary>Draws a sprite with its bottom centre at <paramref name="foot"/>, <paramref name="px"/> world units per sprite pixel.</summary>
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
        canvas.DrawTextureRectRegion(atlas, rect, sprite.ClothSource, cloth with { A = alpha });
        canvas.DrawTextureRectRegion(atlas, rect, sprite.Source, new Color(1, 1, 1, alpha));
    }
}
