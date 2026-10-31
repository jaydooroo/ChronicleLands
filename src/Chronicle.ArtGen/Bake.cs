namespace Chronicle.ArtGen;

/// <summary>Turns character maps into pixels. Each sprite has a body layer and a greyscale cloth layer tinted in game.</summary>
public static class Bake
{
    // Cloth is stored as grey so multiplying by a nation colour keeps the shading: light, base, shadow.
    static readonly Rgba ClothLight = Rgba.Grey(255), ClothBase = Rgba.Grey(212), ClothShadow = Rgba.Grey(160);

    /// <summary>Hand-shaded maps: every tone is chosen by letter, outlines included.</summary>
    public static (Canvas body, Canvas cloth) Toned(string[] rows, Palette pal)
    {
        int h = rows.Length, w = rows.Max(r => r.Length);
        if (rows.Any(r => r.Length != w)) throw new InvalidDataException($"Ragged sprite rows: {string.Join(" | ", rows)}");
        var body = new Canvas(w, h);
        var cloth = new Canvas(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char ch = rows[y][x];
                switch (ch)
                {
                    case '.': break;
                    case 'A': cloth.Set(x, y, ClothLight); break;
                    case 'B': cloth.Set(x, y, ClothBase); break;
                    case 'C': cloth.Set(x, y, ClothShadow); break;
                    default: body.Set(x, y, pal.Of(ch)); break;
                }
            }
        return (body, cloth);
    }

    /// <summary>Hand-toned parts composed by code: tones come from the letters, the outline is traced around the final silhouette.</summary>
    public static (Canvas body, Canvas cloth) Composed(string[] rows, Palette pal)
    {
        int h = rows.Length + 2, w = rows.Max(r => r.Length) + 2;
        var body = new Canvas(w, h);
        var cloth = new Canvas(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int sx = x - 1, sy = y - 1;
                if (!Filled(rows, sx, sy) && (Filled(rows, sx - 1, sy) || Filled(rows, sx + 1, sy) || Filled(rows, sx, sy - 1) || Filled(rows, sx, sy + 1)))
                    body.Set(x, y, pal.Outline);
            }
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                char ch = rows[y][x];
                switch (ch)
                {
                    case '.': break;
                    case 'A': cloth.Set(x + 1, y + 1, ClothLight); break;
                    case 'B': cloth.Set(x + 1, y + 1, ClothBase); break;
                    case 'C': cloth.Set(x + 1, y + 1, ClothShadow); break;
                    default: body.Set(x + 1, y + 1, pal.Of(ch)); break;
                }
            }
        return (body, cloth);
    }

    static bool Filled(string[] rows, int x, int y) => y >= 0 && y < rows.Length && x >= 0 && x < rows[y].Length && rows[y][x] != '.';

    /// <summary>Flat maps lit automatically: a pixel with open sky above is lifted, one with nothing below is darkened, and a coloured outline rings the shape.</summary>
    public static (Canvas body, Canvas cloth) Auto(string[] rows, Palette pal)
    {
        int h = rows.Length + 2, w = rows.Max(r => r.Length) + 2;
        var body = new Canvas(w, h);
        var cloth = new Canvas(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int sx = x - 1, sy = y - 1;
                if (!Filled(rows, sx, sy) && (Filled(rows, sx - 1, sy) || Filled(rows, sx + 1, sy) || Filled(rows, sx, sy - 1) || Filled(rows, sx, sy + 1)))
                    body.Set(x, y, pal.Outline);
            }
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                char ch = rows[y][x];
                if (ch == '.') continue;
                float shade = !Filled(rows, x, y - 1) ? 1.18f : !Filled(rows, x, y + 1) ? 0.76f : 1f;
                if (ch == 'c') { cloth.Set(x + 1, y + 1, shade > 1 ? ClothLight : shade < 1 ? ClothShadow : ClothBase); continue; }
                var c = pal.Of(ch);
                body.Set(x + 1, y + 1, ch is 'k' or 'd' or 'e' ? c : c.Scale(shade));
            }
        return (body, cloth);
    }

    public static Canvas Icon(string[] rows)
    {
        var (body, _) = Auto(rows, Palette.Icons);
        return body;
    }
}

/// <summary>Colours behind the map letters. Races differ in skin, hair, building material and outline tint.</summary>
public sealed class Palette(Dictionary<char, Rgba> colours, Rgba outline)
{
    public Rgba Outline { get; } = outline;

    public Rgba Of(char ch) => ch == 'o' ? Outline : colours.TryGetValue(ch, out var c) ? c : throw new InvalidDataException($"No colour for '{ch}'");

    public static readonly Palette Icons = new(new()
    {
        ['y'] = Rgba.Hex("d4a84a"), ['Y'] = Rgba.Hex("f3d36b"), ['g'] = Rgba.Hex("7fbf4a"), ['G'] = Rgba.Hex("3f7a34"),
        ['n'] = Rgba.Hex("9a6a3a"), ['N'] = Rgba.Hex("5a3a22"), ['w'] = Rgba.Hex("f0ece0"), ['W'] = Rgba.Hex("b0aca0"),
        ['r'] = Rgba.Hex("e0603f"), ['R'] = Rgba.Hex("a83a28"), ['b'] = Rgba.Hex("7fc4e8"), ['B'] = Rgba.Hex("3a78b0"),
        ['p'] = Rgba.Hex("b48ad8"), ['P'] = Rgba.Hex("5e3a80"), ['m'] = Rgba.Hex("d4dce2"), ['M'] = Rgba.Hex("7a858e"),
        ['k'] = Rgba.Hex("1b1712"),
    }, Rgba.Hex("14100cee"));
}
