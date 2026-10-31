using Godot;

namespace ChronicleLands;

/// <summary>One frame on a sprite sheet: the body region and the matching greyscale cloth region, tinted with the nation colour.</summary>
public sealed record SpritePair(Texture2D Body, Texture2D Cloth, Rect2 Source)
{
    public int Width => (int)Source.Size.X;
    public int Height => (int)Source.Size.Y;
}

public enum Role { Villager, Soldier, General }

/// <summary>
/// Loads the sprite sheets in res://art (made by src/Chronicle.ArtGen; layout in art/atlas.json).
/// Repainting those PNGs, keeping the grid, changes the game's art without touching code.
/// People sheet: one row per race and role, columns walk0–walk3, wind-up, strike.
/// </summary>
public static class Sprites
{
    const int Tiers = 4;
    const int PersonW = 14, PersonH = 15, BuildW = 40, BuildH = 36, HouseW = 14, HouseH = 14, StructW = 24, StructH = 24, WallsW = 44, WallsH = 12, RuinW = 32, RuinH = 20, ShipW = 24, ShipH = 16, IconSize = 16, Roles = 3;
    public const int WalkFrames = 4, WindUp = 4, Strike = 5;

    static Texture2D people = null!, peopleCloth = null!, buildings = null!, buildingsCloth = null!, houses = null!, housesCloth = null!, structures = null!, structuresCloth = null!, walls = null!, wallsCloth = null!, ruins = null!, ruinsCloth = null!, ships = null!, shipsCloth = null!, cart = null!, cartCloth = null!;
    static readonly Dictionary<Tool, Texture2D> icons = [];
    static readonly Dictionary<(int race, Role role, int frame, int tier), SpritePair> personCache = [];
    static readonly Dictionary<(int race, int tier), SpritePair> buildingCache = [];
    static readonly Dictionary<(int race, int variant), SpritePair> houseCache = [];
    static readonly Dictionary<(int race, int kind), SpritePair> structureCache = [];
    static SpritePair cartSprite = null!;

    public static void Init()
    {
        if (people != null) return;
        people = Load("people");
        peopleCloth = Load("people_cloth");
        buildings = Load("buildings");
        buildingsCloth = Load("buildings_cloth");
        houses = Load("houses");
        housesCloth = Load("houses_cloth");
        structures = Load("structures");
        structuresCloth = Load("structures_cloth");
        walls = Load("walls");
        wallsCloth = Load("walls_cloth");
        ruins = Load("ruins");
        ruinsCloth = Load("ruins_cloth");
        ships = Load("ships");
        shipsCloth = Load("ships_cloth");
        cart = Load("cart");
        cartCloth = Load("cart_cloth");
        cartSprite = new SpritePair(cart, cartCloth, new Rect2(0, 0, cart.GetWidth(), cart.GetHeight()));

        var iconSheet = Load("icons").GetImage();
        foreach (Tool tool in Enum.GetValues<Tool>())
        {
            int i = (int)tool;
            if ((i + 1) * IconSize > iconSheet.GetWidth()) continue;
            var img = iconSheet.GetRegion(new Rect2I(i * IconSize, 0, IconSize, IconSize));
            img.Resize(IconSize * 2, IconSize * 2, Image.Interpolation.Nearest);
            icons[tool] = ImageTexture.CreateFromImage(img);
        }
    }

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
            personCache[(race, role, frame, tier)] = s = new SpritePair(people, peopleCloth,
                new Rect2(frame * PersonW, ((race * Tiers + tier) * Roles + (int)role) * PersonH, PersonW, PersonH));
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
            buildingCache[(race, col)] = s = new SpritePair(buildings, buildingsCloth, new Rect2(col * BuildW, race * BuildH, BuildW, BuildH));
        return s;
    }

    /// <summary>A small street house: one row per race, three variants.</summary>
    public static SpritePair House(int race, int variant)
    {
        race = Math.Clamp(race, 0, 3);
        variant = Math.Clamp(variant, 0, 2);
        if (!houseCache.TryGetValue((race, variant), out var s))
            houseCache[(race, variant)] = s = new SpritePair(houses, housesCloth, new Rect2(variant * HouseW, race * HouseH, HouseW, HouseH));
        return s;
    }

    /// <summary>A strategic building; the sheet's columns follow StructureKind from Tower on. Walls use <see cref="Walls"/>.</summary>
    public static SpritePair Structure(int race, Chronicle.Sim.Entities.StructureKind kind)
    {
        race = Math.Clamp(race, 0, 3);
        int col = Math.Clamp((int)kind - 1, 0, 6);
        if (!structureCache.TryGetValue((race, col), out var s))
            structureCache[(race, col)] = s = new SpritePair(structures, structuresCloth, new Rect2(col * StructW, race * StructH, StructW, StructH));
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
            structureCache[(race, -2)] = s = new SpritePair(ruins, ruinsCloth, new Rect2(0, race * RuinH, RuinW, RuinH));
        return s;
    }

    public enum ShipRole { Fishing, Trade, War, LateWar }

    /// <summary>A ship in a race's style for a role; the sheet's columns follow <see cref="ShipRole"/>.</summary>
    public static SpritePair Ship(int race, ShipRole role)
    {
        race = Math.Clamp(race, 0, 3);
        int col = (int)role;
        if (!structureCache.TryGetValue((race, -10 - col), out var s))
            structureCache[(race, -10 - col)] = s = new SpritePair(ships, shipsCloth, new Rect2(col * ShipW, race * ShipH, ShipW, ShipH));
        return s;
    }

    /// <summary>Warships: the late design (steamer, glowing leaf ship, ironclad, iron galley) from the sixth era.</summary>
    public static ShipRole WarRole(int era) => era >= 5 ? ShipRole.LateWar : ShipRole.War;

    public static SpritePair Cart => cartSprite;
    public static Texture2D? Icon(Tool tool) => icons.GetValueOrDefault(tool);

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
        canvas.DrawTextureRectRegion(sprite.Cloth, rect, sprite.Source, cloth with { A = alpha });
        canvas.DrawTextureRectRegion(sprite.Body, rect, sprite.Source, new Color(1, 1, 1, alpha));
    }
}
