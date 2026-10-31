using System.Text.Json;
using Chronicle.ArtGen;

// Bakes the game's pixel art into sprite sheets under godot/art/.
//   chronicle-artgen [output-dir]
// Every sheet has a fixed grid (see atlas.json), so an artist can repaint the PNGs directly and the game picks them up.

string outDir = args.Length > 0 ? args[0] : Path.Combine(FindRoot(), "godot", "art");
Directory.CreateDirectory(outDir);

// ---------------------------------------------------------------- characters

// One row per race and role (race-major), one column per frame: walk ×4, wind-up, strike.
const int PersonW = Characters.W + 2, PersonH = Characters.H + 2;
string[] races = Characters.Races;
string[] roles = Characters.Roles;

var peopleBody = new Canvas(PersonW * Characters.Frames, PersonH * races.Length * roles.Length);
var peopleCloth = new Canvas(peopleBody.Width, peopleBody.Height);
for (int r = 0; r < races.Length; r++)
    for (int role = 0; role < roles.Length; role++)
        for (int frame = 0; frame < Characters.Frames; frame++)
        {
            var rows = Characters.Compose(races[r], roles[role], frame);
            var (body, cloth) = Bake.Composed(rows, Designs.RacePalette(races[r]));
            int cx = frame * PersonW, cy = (r * roles.Length + role) * PersonH;
            peopleBody.Blit(body, cx, cy);
            peopleCloth.Blit(cloth, cx, cy);
        }
peopleBody.Save(Path.Combine(outDir, "people.png"));
peopleCloth.Save(Path.Combine(outDir, "people_cloth.png"));

var (cartBody, cartCloth) = Bake.Toned(Designs.Cart, Designs.RacePalette("human"));
cartBody.Save(Path.Combine(outDir, "cart.png"));
cartCloth.Save(Path.Combine(outDir, "cart_cloth.png"));

// ---------------------------------------------------------------- buildings

const int BuildW = 13, BuildH = 13;
var buildBody = new Canvas(BuildW * 4, BuildH * races.Length);
var buildCloth = new Canvas(buildBody.Width, buildBody.Height);
for (int r = 0; r < races.Length; r++)
    for (int tier = 0; tier < 4; tier++)
    {
        var (body, cloth) = Bake.Auto(Designs.Buildings[r][tier], Designs.BuildingPalette(races[r]));
        int cx = tier * BuildW + (BuildW - body.Width) / 2, cy = r * BuildH + (BuildH - body.Height);
        buildBody.Blit(body, cx, cy);
        buildCloth.Blit(cloth, cx, cy);
    }
buildBody.Save(Path.Combine(outDir, "buildings.png"));
buildCloth.Save(Path.Combine(outDir, "buildings_cloth.png"));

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
        rows = races.SelectMany(r => roles.Select(role => $"{r}_{role}")),
        columns = new[] { "walk0", "walk1", "walk2", "walk3", "windup", "strike" },
    },
    cart = new { file = "cart.png", cloth = "cart_cloth.png" },
    buildings = new { file = "buildings.png", cloth = "buildings_cloth.png", cell = new[] { BuildW, BuildH }, rows = races, columns = new[] { "hamlet", "town", "city", "capital" } },
    icons = new { file = "icons.png", cell = new[] { IconSize, IconSize }, columns = iconNames },
};
File.WriteAllText(Path.Combine(outDir, "atlas.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));

Preview.Write(Path.Combine(FindRoot(), "docs", "art_preview.png"), peopleBody, peopleCloth, buildBody, buildCloth, cartBody, cartCloth, icons,
    PersonW, PersonH, BuildW, BuildH, Characters.Frames, races.Length, roles.Length);

Console.WriteLine($"Wrote sheets to {outDir}");

static string FindRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ChronicleLands.sln"))) dir = dir.Parent;
    return dir?.FullName ?? Directory.GetCurrentDirectory();
}
