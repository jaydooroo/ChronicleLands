using System.Text.Json;
using Chronicle.ArtGen;

// Bakes the game's pixel art into sprite sheets under godot/art/.
//   chronicle-artgen [output-dir]
// Every sheet has a fixed grid (see atlas.json), so an artist can repaint the PNGs directly and the game picks them up.

string outDir = args.Length > 0 ? args[0] : Path.Combine(FindRoot(), "godot", "art");
Directory.CreateDirectory(outDir);

// ---------------------------------------------------------------- characters

// One row per race, gear tier and role (in that order), one column per frame: walk ×4, wind-up, strike.
const int PersonW = Characters.W + 2, PersonH = Characters.H + 2;
string[] races = Characters.Races;
string[] roles = Characters.Roles;
int tiers = Characters.Tiers;

var peopleBody = new Canvas(PersonW * Characters.Frames, PersonH * races.Length * tiers * roles.Length);
var peopleCloth = new Canvas(peopleBody.Width, peopleBody.Height);
// The contact sheet shows tier 1 (the classic look); the era sheet below shows every tier.
var previewBody = new Canvas(peopleBody.Width, PersonH * races.Length * roles.Length);
var previewCloth = new Canvas(previewBody.Width, previewBody.Height);
for (int r = 0; r < races.Length; r++)
    for (int tier = 0; tier < tiers; tier++)
        for (int role = 0; role < roles.Length; role++)
            for (int frame = 0; frame < Characters.Frames; frame++)
            {
                var rows = Characters.Compose(races[r], roles[role], frame, tier);
                var (body, cloth) = Bake.Composed(rows, Designs.RacePalette(races[r]));
                int cx = frame * PersonW, cy = ((r * tiers + tier) * roles.Length + role) * PersonH;
                peopleBody.Blit(body, cx, cy);
                peopleCloth.Blit(cloth, cx, cy);
                if (tier != 1) continue;
                previewBody.Blit(body, cx, (r * roles.Length + role) * PersonH);
                previewCloth.Blit(cloth, cx, (r * roles.Length + role) * PersonH);
            }
peopleBody.Save(Path.Combine(outDir, "people.png"));
peopleCloth.Save(Path.Combine(outDir, "people_cloth.png"));

// Era sheet: each race's soldier and general through the four gear tiers, standing and striking.
{
    const int Scale = 5, Pad = 16, Gap = 6;
    Rgba[] tints = [Rgba.Hex("5fd08a"), Rgba.Hex("e86aa8"), Rgba.Hex("6a8ee8"), Rgba.Hex("e8a04a")];
    int cellW = PersonW * Scale + Gap, cellH = PersonH * Scale + Gap;
    var sheet = new Canvas(Pad * 2 + tiers * 4 * cellW, Pad * 2 + races.Length * cellH);
    sheet.Fill(Rgba.Hex("141c21"));
    for (int r = 0; r < races.Length; r++)
        for (int tier = 0; tier < tiers; tier++)
        {
            int k = 0;
            foreach (var (role, frame) in new[] { ("soldier", 1), ("soldier", 5), ("general", 1), ("general", 4) })
            {
                var (body, cloth) = Bake.Composed(Characters.Compose(races[r], role, frame, tier), Designs.RacePalette(races[r]));
                int x = Pad + (tier * 4 + k++) * cellW, y = Pad + r * cellH;
                sheet.Blit(cloth, x, y, Scale, tints[r]);
                sheet.Blit(body, x, y, Scale);
            }
        }
    sheet.Save(Path.Combine(FindRoot(), "docs", "era_gear_preview.png"));
}

var (cartBody, cartCloth) = Bake.Toned(Designs.Cart, Designs.RacePalette("human"));
cartBody.Save(Path.Combine(outDir, "cart.png"));
cartCloth.Save(Path.Combine(outDir, "cart_cloth.png"));

// ---------------------------------------------------------------- buildings

const int BuildW = BuildingArt.W, BuildH = BuildingArt.H;
// Columns: hamlet, town, city, capital, then the same four as they look from the fifth era on.
var buildBody = new Canvas(BuildW * 8, BuildH * races.Length);
var buildCloth = new Canvas(buildBody.Width, buildBody.Height);
for (int r = 0; r < races.Length; r++)
    for (int tier = 0; tier < 4; tier++)
    {
        foreach (bool late in new[] { false, true })
        {
            var (body, cloth) = BuildingArt.Paint(races[r], tier, late);
            int col = tier + (late ? 4 : 0);
            buildBody.Blit(body, col * BuildW, r * BuildH);
            buildCloth.Blit(cloth, col * BuildW, r * BuildH);
        }
    }
buildBody.Save(Path.Combine(outDir, "buildings.png"));
{
    // Early and later-era cities side by side, enlarged and tinted.
    const int Scale = 3, Pad = 16;
    Rgba[] tints = [Rgba.Hex("5fd08a"), Rgba.Hex("e86aa8"), Rgba.Hex("6a8ee8"), Rgba.Hex("e8a04a")];
    var sheet = new Canvas(Pad * 3 + buildBody.Width * Scale, Pad * 2 + buildBody.Height * Scale);
    sheet.Fill(Rgba.Hex("141c21"));
    for (int r = 0; r < races.Length; r++)
    {
        var rowB = new Canvas(buildBody.Width, BuildH);
        var rowC = new Canvas(buildBody.Width, BuildH);
        for (int y = 0; y < BuildH; y++)
            for (int x = 0; x < buildBody.Width; x++)
            {
                rowB.Set(x, y, buildBody.Get(x, r * BuildH + y));
                rowC.Set(x, y, buildCloth.Get(x, r * BuildH + y));
            }
        sheet.Blit(rowC, Pad, Pad + r * BuildH * Scale, Scale, tints[r]);
        sheet.Blit(rowB, Pad, Pad + r * BuildH * Scale, Scale);
    }
    sheet.Save(Path.Combine(FindRoot(), "docs", "era_buildings_preview.png"));
}
buildCloth.Save(Path.Combine(outDir, "buildings_cloth.png"));

// Small houses for the streets around cities: one row per race, one column per variant.
var houseBody = new Canvas(BuildingArt.HouseW * BuildingArt.HouseVariants, BuildingArt.HouseH * races.Length);
var houseCloth = new Canvas(houseBody.Width, houseBody.Height);
for (int r = 0; r < races.Length; r++)
    for (int v = 0; v < BuildingArt.HouseVariants; v++)
    {
        var (body, cloth) = BuildingArt.PaintHouse(races[r], v);
        houseBody.Blit(body, v * BuildingArt.HouseW, r * BuildingArt.HouseH);
        houseCloth.Blit(cloth, v * BuildingArt.HouseW, r * BuildingArt.HouseH);
    }
houseBody.Save(Path.Combine(outDir, "houses.png"));
houseCloth.Save(Path.Combine(outDir, "houses_cloth.png"));

// Strategic buildings: one row per race, one column per kind; and each race's wall front, one per row.
var structBody = new Canvas(BuildingArt.StructW * BuildingArt.StructureKinds.Length, BuildingArt.StructH * races.Length);
var structCloth = new Canvas(structBody.Width, structBody.Height);
var wallBody = new Canvas(BuildingArt.WallsW, BuildingArt.WallsH * races.Length);
var wallCloth = new Canvas(wallBody.Width, wallBody.Height);
for (int r = 0; r < races.Length; r++)
{
    for (int k = 0; k < BuildingArt.StructureKinds.Length; k++)
    {
        var (body, cloth) = BuildingArt.PaintStructure(races[r], BuildingArt.StructureKinds[k]);
        structBody.Blit(body, k * BuildingArt.StructW, r * BuildingArt.StructH);
        structCloth.Blit(cloth, k * BuildingArt.StructW, r * BuildingArt.StructH);
    }
    var (wb, wc) = BuildingArt.PaintWalls(races[r]);
    wallBody.Blit(wb, 0, r * BuildingArt.WallsH);
    wallCloth.Blit(wc, 0, r * BuildingArt.WallsH);
}
structBody.Save(Path.Combine(outDir, "structures.png"));
structCloth.Save(Path.Combine(outDir, "structures_cloth.png"));
wallBody.Save(Path.Combine(outDir, "walls.png"));

// Ships: one row per race, one column per tier.
var shipBody = new Canvas(BuildingArt.ShipW * BuildingArt.ShipTiers, BuildingArt.ShipH * races.Length);
var shipCloth = new Canvas(shipBody.Width, shipBody.Height);
for (int r = 0; r < races.Length; r++)
    for (int t = 0; t < BuildingArt.ShipTiers; t++)
    {
        var (body, cloth) = BuildingArt.PaintShip(races[r], t);
        shipBody.Blit(body, t * BuildingArt.ShipW, r * BuildingArt.ShipH);
        shipCloth.Blit(cloth, t * BuildingArt.ShipW, r * BuildingArt.ShipH);
    }
shipBody.Save(Path.Combine(outDir, "ships.png"));
shipCloth.Save(Path.Combine(outDir, "ships_cloth.png"));
{
    var sheet = new Canvas(shipBody.Width * 5 + 32, shipBody.Height * 5 + 32);
    sheet.Fill(Rgba.Hex("2c5a78"));
    Rgba[] tints = [Rgba.Hex("5fd08a"), Rgba.Hex("e86aa8"), Rgba.Hex("6a8ee8"), Rgba.Hex("e8a04a")];
    for (int r = 0; r < races.Length; r++)
    {
        var rowB = new Canvas(shipBody.Width, BuildingArt.ShipH);
        var rowC = new Canvas(shipBody.Width, BuildingArt.ShipH);
        for (int y = 0; y < BuildingArt.ShipH; y++)
            for (int x = 0; x < shipBody.Width; x++)
            {
                rowB.Set(x, y, shipBody.Get(x, r * BuildingArt.ShipH + y));
                rowC.Set(x, y, shipCloth.Get(x, r * BuildingArt.ShipH + y));
            }
        sheet.Blit(rowC, 16, 16 + r * BuildingArt.ShipH * 5, 5, tints[r]);
        sheet.Blit(rowB, 16, 16 + r * BuildingArt.ShipH * 5, 5);
    }
    sheet.Save(Path.Combine(FindRoot(), "docs", "ships_preview.png"));
}

// Ruins of burned cities, one per race in a column.
var ruinBody = new Canvas(BuildingArt.RuinW, BuildingArt.RuinH * races.Length);
for (int r = 0; r < races.Length; r++) ruinBody.Blit(BuildingArt.PaintRuin(races[r]).body, 0, r * BuildingArt.RuinH);
ruinBody.Save(Path.Combine(outDir, "ruins.png"));
new Canvas(ruinBody.Width, ruinBody.Height).Save(Path.Combine(outDir, "ruins_cloth.png")); // ruins carry no nation colour
{
    var sheet = new Canvas(ruinBody.Width * 6 + 32, ruinBody.Height * 6 + 32);
    sheet.Fill(Rgba.Hex("3f5a30"));
    sheet.Blit(ruinBody, 16, 16, 6);
    sheet.Save(Path.Combine(FindRoot(), "docs", "ruins_preview.png"));
}
wallCloth.Save(Path.Combine(outDir, "walls_cloth.png"));

// A separate contact sheet for the strategic buildings, enlarged and tinted.
{
    const int Scale = 4, Pad = 16;
    Rgba[] tints = [Rgba.Hex("5fd08a"), Rgba.Hex("e86aa8"), Rgba.Hex("6a8ee8"), Rgba.Hex("e8a04a")];
    var sheet = new Canvas(Pad * 2 + structBody.Width * Scale + Pad + wallBody.Width * Scale, Pad * 2 + structBody.Height * Scale);
    sheet.Fill(Rgba.Hex("141c21"));
    for (int r = 0; r < races.Length; r++)
    {
        var rowB = new Canvas(structBody.Width, BuildingArt.StructH);
        var rowC = new Canvas(structBody.Width, BuildingArt.StructH);
        for (int y = 0; y < BuildingArt.StructH; y++)
            for (int x = 0; x < structBody.Width; x++)
            {
                rowB.Set(x, y, structBody.Get(x, r * BuildingArt.StructH + y));
                rowC.Set(x, y, structCloth.Get(x, r * BuildingArt.StructH + y));
            }
        sheet.Blit(rowC, Pad, Pad + r * BuildingArt.StructH * Scale, Scale, tints[r]);
        sheet.Blit(rowB, Pad, Pad + r * BuildingArt.StructH * Scale, Scale);
        var wB = new Canvas(BuildingArt.WallsW, BuildingArt.WallsH);
        var wC = new Canvas(BuildingArt.WallsW, BuildingArt.WallsH);
        for (int y = 0; y < BuildingArt.WallsH; y++)
            for (int x = 0; x < BuildingArt.WallsW; x++)
            {
                wB.Set(x, y, wallBody.Get(x, r * BuildingArt.WallsH + y));
                wC.Set(x, y, wallCloth.Get(x, r * BuildingArt.WallsH + y));
            }
        int wx = Pad * 2 + structBody.Width * Scale, wy = Pad + r * BuildingArt.StructH * Scale + (BuildingArt.StructH - BuildingArt.WallsH) * Scale;
        sheet.Blit(wC, wx, wy, Scale, tints[r]);
        sheet.Blit(wB, wx, wy, Scale);
    }
    sheet.Save(Path.Combine(FindRoot(), "docs", "structures_preview.png"));
}

// ---------------------------------------------------------------- icons

const int IconSize = 16;
var iconNames = Designs.Icons.Keys.ToArray();
var icons = new Canvas(IconSize * iconNames.Length, IconSize);
for (int i = 0; i < iconNames.Length; i++)
{
    var icon = Bake.Icon(Designs.Icons[iconNames[i]]);
    icons.Blit(icon, i * IconSize + (IconSize - icon.Width) / 2, (IconSize - icon.Height) / 2);
}
icons.Save(Path.Combine(outDir, "icons.png"));

// ---------------------------------------------------------------- manifest and preview

var manifest = new
{
    note = "Grid layout of each sheet. Repaint the PNGs keeping these cell sizes and orders; cloth sheets are greyscale and get tinted with the nation colour in game.",
    people = new
    {
        file = "people.png", cloth = "people_cloth.png", cell = new[] { PersonW, PersonH },
        rows = races.SelectMany(r => Enumerable.Range(0, tiers).SelectMany(t => roles.Select(role => $"{r}_tier{t}_{role}"))),
        columns = new[] { "walk0", "walk1", "walk2", "walk3", "windup", "strike" },
    },
    cart = new { file = "cart.png", cloth = "cart_cloth.png" },
    buildings = new { file = "buildings.png", cloth = "buildings_cloth.png", cell = new[] { BuildW, BuildH }, rows = races, columns = new[] { "hamlet", "town", "city", "capital", "hamlet_late", "town_late", "city_late", "capital_late" } },
    houses = new { file = "houses.png", cloth = "houses_cloth.png", cell = new[] { BuildingArt.HouseW, BuildingArt.HouseH }, rows = races, columns = Enumerable.Range(0, BuildingArt.HouseVariants).Select(v => $"variant{v}") },
    structures = new { file = "structures.png", cloth = "structures_cloth.png", cell = new[] { BuildingArt.StructW, BuildingArt.StructH }, rows = races, columns = BuildingArt.StructureKinds },
    walls = new { file = "walls.png", cloth = "walls_cloth.png", cell = new[] { BuildingArt.WallsW, BuildingArt.WallsH }, rows = races },
    icons = new { file = "icons.png", cell = new[] { IconSize, IconSize }, columns = iconNames },
};
File.WriteAllText(Path.Combine(outDir, "atlas.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));

Preview.Write(Path.Combine(FindRoot(), "docs", "art_preview.png"), previewBody, previewCloth, buildBody, buildCloth, houseBody, houseCloth, cartBody, cartCloth, icons,
    PersonW, PersonH, BuildW, BuildH, Characters.Frames, races.Length, roles.Length);

Console.WriteLine($"Wrote sheets to {outDir}");

static string FindRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ChronicleLands.sln"))) dir = dir.Parent;
    return dir?.FullName ?? Directory.GetCurrentDirectory();
}
