using Chronicle.Sim;
using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Godot;

namespace ChronicleLands;

/// <summary>
/// Terrain as a one-texel-per-tile texture, territory through a shader, and cities, armies and effects drawn on top.
/// Everything is in world units where one tile is <see cref="TS"/> units wide.
/// </summary>
public partial class MapView : Node2D
{
    public const float TS = 8f;
    /// <summary>City marker scale relative to the web prototype's.</summary>
    public const float CitySize = 0.8f;
    const int PaletteSize = 2048;

    public Camera2D Cam { get; set; } = null!;
    public UnitLayer Units { get; set; } = null!;
    public Font Font { get; set; } = null!;
    public Vector2I? Hover { get; set; }
    /// <summary>How far the current month has progressed, for smooth army movement.</summary>
    public float Frac { get; set; } = 1;

    World world = null!;
    Sprite2D terrainSprite = null!, territorySprite = null!;
    Image terrainImage = null!, paletteImage = null!;
    ImageTexture terrainTexture = null!, ownerTexture = null!, paletteTexture = null!;
    ShaderMaterial territoryMaterial = null!;
    readonly byte[] ownerBytes = new byte[World.N * 4];
    int paletteCount;
    int selected = -1;
    readonly List<(VisualCue cue, double t)> effects = [];
    readonly Dictionary<int, double> siegeAt = [];
    readonly List<(Vector2 pos, float radius, Color color, double t)> rings = [];

    public int Selected
    {
        get => selected;
        set { selected = value; territoryMaterial?.SetShaderParameter("selected", value); }
    }

    public override void _Ready()
    {
        // A node's own _Draw renders under its children, so the map textures are pushed behind it.
        terrainSprite = new Sprite2D { Centered = false, Scale = new Vector2(TS, TS), TextureFilter = TextureFilterEnum.Nearest, ShowBehindParent = true };
        territoryMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/territory.gdshader") };
        territorySprite = new Sprite2D
        {
            Centered = false, Scale = new Vector2(TS, TS), TextureFilter = TextureFilterEnum.Nearest, Material = territoryMaterial,
            ShowBehindParent = true,
        };
        AddChild(terrainSprite);
        AddChild(territorySprite);
    }

    public void Bind(World w)
    {
        world = w;
        effects.Clear();
        siegeAt.Clear();
        rings.Clear();
        paletteCount = 0;

        var rgb = new byte[World.N * 3];
        for (int i = 0; i < World.N; i++)
        {
            var c = Palette.Terrain(w, i);
            rgb[i * 3] = (byte)(c.R * 255);
            rgb[i * 3 + 1] = (byte)(c.G * 255);
            rgb[i * 3 + 2] = (byte)(c.B * 255);
        }
        terrainImage = Image.CreateFromData(World.W, World.H, false, Image.Format.Rgb8, rgb);
        terrainTexture = ImageTexture.CreateFromImage(terrainImage);
        terrainSprite.Texture = terrainTexture;

        paletteImage = Image.CreateFromData(PaletteSize, 1, false, Image.Format.Rgba8, new byte[PaletteSize * 4]);
        paletteTexture = ImageTexture.CreateFromImage(paletteImage);
        Array.Clear(ownerBytes);
        ownerTexture = ImageTexture.CreateFromImage(Image.CreateFromData(World.W, World.H, false, Image.Format.Rgba8, ownerBytes));
        territorySprite.Texture = ownerTexture;
        territoryMaterial.SetShaderParameter("owner_tex", ownerTexture);
        territoryMaterial.SetShaderParameter("palette", paletteTexture);
        territoryMaterial.SetShaderParameter("grid_size", new Vector2(World.W, World.H));
        territoryMaterial.SetShaderParameter("palette_size", (float)PaletteSize);
        Selected = -1;
        RefreshTerritory();
    }

    public void ApplyTerrainChanges(List<int> changed)
    {
        foreach (int i in changed) terrainImage.SetPixel(i % World.W, i / World.W, Palette.Terrain(world, i));
        terrainTexture.Update(terrainImage);
    }

    /// <summary>Re-encodes ownership and war fronts into the owner texture and adds colours for new nations.</summary>
    public void RefreshTerritory()
    {
        var owner = world.Owner;
        for (int i = 0; i < World.N; i++)
        {
            int o = owner[i], k = i * 4;
            if (o < 0) { ownerBytes[k] = ownerBytes[k + 1] = ownerBytes[k + 2] = 0; ownerBytes[k + 3] = 255; continue; }
            int v = o + 1, x = i % World.W;
            bool front = Front(o, x > 0 ? owner[i - 1] : -1) || Front(o, x < World.W - 1 ? owner[i + 1] : -1)
                      || Front(o, i >= World.W ? owner[i - World.W] : -1) || Front(o, i + World.W < World.N ? owner[i + World.W] : -1);
            ownerBytes[k] = (byte)(v & 255);
            ownerBytes[k + 1] = (byte)(v >> 8);
            ownerBytes[k + 2] = front ? (byte)255 : (byte)0;
            ownerBytes[k + 3] = 255;
        }
        ownerTexture.Update(Image.CreateFromData(World.W, World.H, false, Image.Format.Rgba8, ownerBytes));

        if (world.Nations.Count != paletteCount)
        {
            for (int id = paletteCount; id < Math.Min(world.Nations.Count, PaletteSize); id++)
                paletteImage.SetPixel(id, 0, Palette.FillOf(world.Nations[id]));
            paletteCount = world.Nations.Count;
            paletteTexture.Update(paletteImage);
        }

        bool Front(int o, int m) => m >= 0 && m != o && world.AtWar(o, m);
    }

    public void AddCue(VisualCue cue)
    {
        if (cue.Kind == CueKind.Siege) siegeAt[cue.CityId] = Time.GetTicksMsec() / 1000.0;
        else if (cue.Kind == CueKind.Battle) effects.Add((cue, Time.GetTicksMsec() / 1000.0));
    }

    public void AddRing(int x, int y, float radiusTiles, Color color) =>
        rings.Add((TileCenter(x, y), radiusTiles * TS, color, Time.GetTicksMsec() / 1000.0));

    static Vector2 TileCenter(float x, float y) => new((x + 0.5f) * TS, (y + 0.5f) * TS);

    public override void _Draw()
    {
        if (world == null) return;
        double now = Time.GetTicksMsec() / 1000.0;
        float zoom = Cam.Zoom.X, px = 1f / zoom;
        float s = TS * zoom; // screen pixels per tile

        if (s >= 7)
        {
            for (int i = 0; i < World.N; i++)
            {
                int r = world.Res[i];
                if (r == 0) continue;
                var c = TileCenter(i % World.W, i / World.W);
                float z = Math.Max(1.5f * px, TS * 0.18f);
                DrawColoredPolygon([c + new Vector2(0, -z), c + new Vector2(z, 0), c + new Vector2(0, z), c + new Vector2(-z, 0)],
                    new Color(world.Data.Resources[r].Color));
            }
        }

        float scale = Mathf.Sqrt(s / 5f) / zoom * CitySize;
        foreach (var c in world.Cities)
        {
            var n = world.Nations[c.Nation];
            var p = TileCenter(c.X, c.Y);
            float z = Mathf.Clamp(1.6f + Mathf.Sqrt((float)c.Pop) / 5f, 2f, 7f) * scale;
            if (Units.Settling.Contains(c.Id))
            {
                DrawRect(new Rect2(p - new Vector2(z, z), new Vector2(2 * z, 2 * z)), Palette.Of(n), false, 1.25f * px);
                continue;
            }
            DrawRect(new Rect2(p - new Vector2(z + px, z + px), new Vector2(2 * z + 2 * px, 2 * z + 2 * px)), Palette.Ink);
            DrawRect(new Rect2(p - new Vector2(z, z), new Vector2(2 * z, 2 * z)), Palette.Of(n));
            bool capital = n.Capital == c.Id;
            if (capital)
                DrawRect(new Rect2(p - new Vector2(z + 3 * px, z + 3 * px), new Vector2(2 * z + 6 * px, 2 * z + 6 * px)), new Color("f3e6b8"), false, 1.5f * px);
            if (siegeAt.TryGetValue(c.Id, out double st) && now - st < 1.5)
                for (int k = 0; k < 4; k++)
                {
                    float fl = Mathf.Sin((float)(now * 14 + k * 2)) * 0.5f + 0.5f;
                    DrawRect(new Rect2(p + new Vector2(-z + k * 0.5f * z, -z - fl * z * 0.9f), new Vector2(Math.Max(1.5f * px, z * 0.45f), Math.Max(1.5f * px, z * 0.6f + fl * z * 0.5f))),
                        k % 2 == 1 ? new Color("f08a4b") : new Color("ffd36b"));
                }
        }

        DrawArmies(now, s, px);

        effects.RemoveAll(e => now - e.t > 1.1);
        foreach (var (cue, t) in effects)
        {
            float p = (float)((now - t) / 1.1);
            var c = TileCenter(cue.X, cue.Y);
            float len = (4 + 10 * p) * scale;
            var col = (p < 0.5f ? new Color("fff3c4") : new Color("f08a4b")) with { A = 1 - p };
            for (int k = 0; k < 8; k++)
            {
                float ang = k * Mathf.Pi / 4 + 0.3f;
                var d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                DrawLine(c + d * len * 0.35f, c + d * len, col, 1.5f * px);
            }
        }
        siegeAt.Keys.Where(k => now - siegeAt[k] > 2).ToList().ForEach(k => siegeAt.Remove(k));

        rings.RemoveAll(r => now - r.t > 1.1);
        foreach (var (pos, radius, color, t) in rings)
        {
            float p = (float)((now - t) / 1.1);
            DrawArc(pos, radius * (0.3f + 0.7f * p), 0, Mathf.Tau, 48, color with { A = 1 - p }, 2 * px);
        }

        if (Hover is { } h)
            DrawRect(new Rect2(h.X * TS, h.Y * TS, TS, TS), new Color(1, 1, 1, 0.7f), false, px);
    }

    void DrawArmies(double now, float s, float px)
    {
        float uz = Mathf.Clamp(s * 0.3f, 1.3f, 4f) * px;
        foreach (var a in world.Armies)
        {
            if (a.Dead) continue;
            var n = world.Nations[a.Nation];
            var col = Palette.Of(n);
            var pos = new Vector2(Mathf.Lerp(a.PrevX, a.X, Frac) + 0.5f, Mathf.Lerp(a.PrevY, a.Y, Frac) + 0.5f);
            int next = a.Path[Math.Min(a.Path.Length - 1, a.PathIndex + 1)];
            var dir = new Vector2(next % World.W + 0.5f, next / World.W + 0.5f) - pos;
            dir = dir.Length() < 0.05f ? Vector2.Right : dir.Normalized();
            var perp = new Vector2(-dir.Y, dir.X);
            var head = pos * TS;

            if (a.PathIndex < a.Path.Length - 1)
            {
                int far = a.Path[Math.Min(a.Path.Length - 1, a.PathIndex + 6)];
                DrawDashedLine(head, TileCenter(far % World.W, far / World.W), new Color(0.94f, 0.35f, 0.24f, 0.5f), px, 3 * px);
            }

            int soldiers = Mathf.Clamp((int)Math.Round(Math.Sqrt(a.Str) / 2), 3, 16);
            for (int k = soldiers - 1; k >= 0; k--)
            {
                int row = k / 4;
                float colOff = k % 4 - 1.5f;
                var sp = (pos - dir * (row * 0.38f + 0.35f) + perp * colOff * 0.3f) * TS;
                float bob = Math.Abs(Mathf.Sin((float)(now * 11 + k + a.Id))) * uz * 0.4f;
                DrawRect(new Rect2(sp.X - uz / 2 - 0.6f * px, sp.Y - uz * 1.3f - bob - 0.6f * px, uz + 1.2f * px, uz * 1.4f + 1.2f * px), Palette.Ink);
                DrawRect(new Rect2(sp.X - uz / 2, sp.Y - uz * 1.3f - bob, uz, uz * 1.4f), col);
                if (uz >= 2 * px)
                    DrawLine(new Vector2(sp.X + uz * 0.8f, sp.Y - uz * 2.2f - bob), new Vector2(sp.X + uz * 0.8f, sp.Y + uz * 0.1f - bob), new Color("d9d3c1"), px);
            }

            float pole = uz * 4.5f;
            DrawLine(head, head - new Vector2(0, pole), Palette.Ink, 1.5f * px);
            Vector2[] flag = [head - new Vector2(0, pole), head + new Vector2(uz * 3, -pole + uz * 1.1f), head + new Vector2(0, -pole + uz * 2.2f)];
            DrawColoredPolygon(flag, col);
            DrawPolyline([flag[0], flag[1], flag[2], flag[0]], Palette.Ink, px);

            if (a.General >= 0)
            {
                var g = head + new Vector2(uz * 1.4f, -pole - uz * 1.8f);
                float r = Math.Max(2.5f * px, uz * 1.1f);
                var star = new Vector2[10];
                for (int k = 0; k < 10; k++)
                {
                    float ang = -Mathf.Pi / 2 + k * Mathf.Pi / 5, rr = k % 2 == 1 ? r * 0.45f : r;
                    star[k] = g + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rr;
                }
                DrawColoredPolygon(star, Palette.Gold);
            }
        }
    }
}
