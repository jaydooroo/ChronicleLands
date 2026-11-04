using Chronicle.Sim;
using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;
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
    public Font Font { get; set; } = null!;
    public Vector2I? Hover { get; set; }
    /// <summary>How far the current month has progressed, for smooth army movement.</summary>
    public float Frac { get; set; } = 1;

    World world = null!;
    GroundArt art = null!;
    Sprite2D terrainSprite = null!, territorySprite = null!, decorSprite = null!;
    Image paletteImage = null!;
    ImageTexture groundTexture = null!, waterTexture = null!, decorTexture = null!, ownerTexture = null!, paletteTexture = null!;
    ShaderMaterial territoryMaterial = null!, groundMaterial = null!;

    /// <summary>Tile under the cursor while a terrain brush is selected; drawn as a ring of the brush size.</summary>
    public Vector2I? BrushAt { get; set; }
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
        // Layers bottom to top: painted ground, nation tint and borders, then towns, fields and roads.
        float artScale = TS / GroundArt.P;
        groundMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ground.gdshader") };
        terrainSprite = new Sprite2D
        {
            Centered = false, Scale = new Vector2(artScale, artScale), TextureFilter = TextureFilterEnum.Nearest,
            ShowBehindParent = true, Material = groundMaterial,
        };
        territoryMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/territory.gdshader") };
        territorySprite = new Sprite2D
        {
            Centered = false, Scale = new Vector2(TS, TS), TextureFilter = TextureFilterEnum.Nearest, Material = territoryMaterial,
            ShowBehindParent = true,
        };
        decorSprite = new Sprite2D { Centered = false, Scale = new Vector2(artScale, artScale), TextureFilter = TextureFilterEnum.Nearest, ShowBehindParent = true };
        AddChild(terrainSprite);
        AddChild(territorySprite);
        AddChild(decorSprite);
    }

    /// <summary>Repaints houses, fields and roads from the cities' current sizes.</summary>
    public void RefreshDecor()
    {
        art.PaintDecor();
        decorTexture.Update(Image.CreateFromData(GroundArt.GW, GroundArt.GH, false, Image.Format.Rgba8, art.Decor));
    }

    public void Bind(World w)
    {
        world = w;
        effects.Clear();
        siegeAt.Clear();
        rings.Clear();
        paletteCount = 0;

        art = new GroundArt(w);
        art.PaintAll();
        art.PaintDecor();
        groundTexture = ImageTexture.CreateFromImage(Image.CreateFromData(GroundArt.GW, GroundArt.GH, false, Image.Format.Rgb8, art.Ground));
        waterTexture = ImageTexture.CreateFromImage(Image.CreateFromData(World.W, World.H, false, Image.Format.R8, art.WaterMask));
        decorTexture = ImageTexture.CreateFromImage(Image.CreateFromData(GroundArt.GW, GroundArt.GH, false, Image.Format.Rgba8, art.Decor));
        terrainSprite.Texture = groundTexture;
        decorSprite.Texture = decorTexture;
        groundMaterial.SetShaderParameter("water_mask", waterTexture);
        groundMaterial.SetShaderParameter("grid_size", new Vector2(World.W, World.H));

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
        art.Repaint(changed);
        groundTexture.Update(Image.CreateFromData(GroundArt.GW, GroundArt.GH, false, Image.Format.Rgb8, art.Ground));
        waterTexture.Update(Image.CreateFromData(World.W, World.H, false, Image.Format.R8, art.WaterMask));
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
        else if (cue.Kind is CueKind.Sacked or CueKind.Razed)
            fires.Add((TileCenter(cue.X, cue.Y), Time.GetTicksMsec() / 1000.0, cue.Kind == CueKind.Razed));
        else if (cue.Kind == CueKind.Battle) effects.Add((cue, Time.GetTicksMsec() / 1000.0));
    }

    /// <summary>Cities burning after a sack (or burning to the ground): position, start time, and whether it is being razed.</summary>
    readonly List<(Vector2 pos, double t, bool razed)> fires = [];

    /// <summary>Flames licking over the roofs, smoke rising and drifting, embers: a few seconds after a city falls.</summary>
    void DrawFires(double now, float px)
    {
        fires.RemoveAll(f => now - f.t > (f.razed ? 9 : 6));
        foreach (var (pos, t, razed) in fires)
        {
            float age = (float)(now - t), life = razed ? 9 : 6;
            float strength = Mathf.Clamp(Math.Min(age / 0.4f, (life - age) / 1.5f), 0, 1);
            int flames = razed ? 9 : 6;
            for (int k = 0; k < flames; k++)
            {
                float fx = (k - (flames - 1) / 2f) * TS * 0.22f + Mathf.Sin(k * 1.7f) * TS * 0.1f;
                float flick = Mathf.Sin((float)(now * 13 + k * 2.3f)) * 0.5f + 0.5f;
                float h = TS * (0.35f + 0.35f * flick) * strength, w = TS * 0.13f;
                if (h < 2 * px) continue; // a flat triangle cannot be drawn
                var bottom = pos + new Vector2(fx, TS * 0.35f);
                DrawColoredPolygon([bottom + new Vector2(-w, 0), bottom + new Vector2(w, 0), bottom + new Vector2(w * 0.2f, -h)], new Color(0.95f, 0.45f, 0.15f, 0.85f * strength));
                DrawColoredPolygon([bottom + new Vector2(-w * 0.55f, 0), bottom + new Vector2(w * 0.55f, 0), bottom + new Vector2(0, -h * 0.65f)], new Color(1f, 0.85f, 0.35f, 0.9f * strength));
            }
            // Smoke puffs rise and drift, growing and fading as they go.
            for (int k = 0; k < 7; k++)
            {
                float phase = (float)((now * 0.45 + k / 7.0) % 1.0);
                var p = pos + new Vector2(Mathf.Sin(k * 2.1f) * TS * 0.3f + phase * TS * 0.5f, -TS * (0.3f + phase * 1.6f));
                DrawCircle(p, TS * (0.12f + phase * 0.25f), new Color(0.25f, 0.23f, 0.22f, 0.45f * (1 - phase) * strength));
            }
            // Embers.
            for (int k = 0; k < 6; k++)
            {
                float phase = (float)((now * 0.9 + k / 6.0) % 1.0);
                var p = pos + new Vector2(Mathf.Sin(k * 3.7f + phase * 4) * TS * 0.4f, -TS * phase * 1.2f);
                DrawRect(new Rect2(p, new Vector2(Math.Max(px, TS * 0.04f), Math.Max(px, TS * 0.04f))), new Color(1f, 0.7f, 0.3f, (1 - phase) * strength));
            }
        }
    }

    float winter;

    /// <summary>Passes the season and the rain to the ground shader.</summary>
    public void SetSeason(float spring, float autumn, float snow, float wet)
    {
        // Leaves turn and frost settles along with the ground beneath them.
        treeSeason = new Color(1, 1, 1).Lerp(new Color(1f, 0.74f, 0.42f), autumn * 0.8f).Lerp(new Color(0.82f, 0.88f, 0.95f), snow * 0.8f);
        groundMaterial.SetShaderParameter("spring", spring);
        groundMaterial.SetShaderParameter("autumn", autumn);
        groundMaterial.SetShaderParameter("snow", snow);
        groundMaterial.SetShaderParameter("wet", wet);
        winter = snow;
    }

    public void AddRing(int x, int y, float radiusTiles, Color color) =>
        rings.Add((TileCenter(x, y), radiusTiles * TS, color, Time.GetTicksMsec() / 1000.0));

    static Vector2 TileCenter(float x, float y) => new((x + 0.5f) * TS, (y + 0.5f) * TS);

    /// <summary>World units per building sprite pixel: part of the world, like the ground, but stays readable when zoomed out.</summary>
    public static float BuildingPixel(float zoom) => Mathf.Max(TS * zoom * 0.055f, 0.4f) / zoom;

    /// <summary>World units per street house sprite pixel: a house is a good deal bigger than the person living in it.</summary>
    public static float HousePixel(float zoom) => BuildingPixel(zoom) * 1.5f;

    /// <summary>World units per town building sprite pixel: the seat of a town stands over the houses around it.</summary>
    public static float CityPixel(float zoom) => BuildingPixel(zoom) * 1.3f;

    /// <summary>World units per person sprite pixel.</summary>
    public static float PersonPixel(float zoom) => Mathf.Max(TS * zoom * 0.027f, 0.3f) / zoom;

    SpritePair Building(Chronicle.Sim.Entities.City c)
    {
        var n = world.Nations[c.Nation];
        int tier = n.Capital == c.Id ? 3 : c.Pop < 90 ? 0 : c.Pop < 260 ? 1 : 2;
        return Sprites.Building(n.Race, tier, Sprites.LateEra(n.Era));
    }

    /// <summary>Where a city's building sprite sits, standing on its tile.</summary>
    public Rect2 CityRect(Chronicle.Sim.Entities.City c, float zoom)
    {
        var sprite = Building(c);
        float q = CityPixel(zoom);
        var size = new Vector2(sprite.Width * q, sprite.Height * q);
        // A fixed drop below the tile centre, so taller hand-drawn cells don't move the town.
        var foot = TileCenter(c.X, c.Y) + new Vector2(0, 11 * q);
        return new Rect2(foot - new Vector2(size.X / 2, size.Y), size);
    }

    /// <summary>Dashed lines joining the capitals of each alliance, in the alliance's colour.</summary>
    void DrawAlliances(float px)
    {
        foreach (var al in world.Alliances)
        {
            if (!al.Active) continue;
            var capitals = al.Members.Select(m => world.CityById(world.Nations[m].Capital)).Where(c => c != null).ToList();
            if (capitals.Count < 2) continue;
            var color = Palette.Hsl(al.Hue / 360, 0.65, 0.72) with { A = 0.7f };
            var hub = TileCenter(capitals[0]!.X, capitals[0]!.Y);
            for (int i = 1; i < capitals.Count; i++)
                DrawDashedLine(hub, TileCenter(capitals[i]!.X, capitals[i]!.Y), color, 1.5f * px, 6 * px);
            foreach (var c in capitals) DrawArc(TileCenter(c!.X, c.Y), 5 * px + TS * 0.6f, 0, Mathf.Tau, 24, color, 1.5f * px);
        }
    }

    public override void _Draw()
    {
        if (world == null) return;
        double now = Time.GetTicksMsec() / 1000.0;
        float zoom = Cam.Zoom.X, px = 1f / zoom;
        float s = TS * zoom; // screen pixels per tile
        // A political map from afar; up close the land shows through and borders and flags carry the colours.
        // Under snow the wash is lighter still, so the snow still reads as white.
        territoryMaterial.SetShaderParameter("fill_alpha", (s >= 22 ? 0.03f : s >= 12 ? 0.07f : s >= 7 ? 0.17f : 0.3f) * (1 - winter * 0.6f));
        territoryMaterial.SetShaderParameter("edge", Mathf.Clamp(2 / s, 0.015f, 0.14f));
        territoryMaterial.SetShaderParameter("border_alpha", s >= 22 ? 0.5f : s >= 12 ? 0.65f : 0.88f);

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
        DrawAlliances(px);
        var goals = world.Wars.SelectMany(w => w.Goals).ToHashSet();
        DrawHouses(zoom);

        foreach (var c in world.Cities)
        {
            if (goals.Contains(c.Id))
            {
                // A war goal: a slowly pulsing red ring, so it is clear what the fighting is about.
                var gr = CityRect(c, zoom);
                float pulse = 0.75f + 0.25f * Mathf.Sin((float)now * 3);
                DrawArc(gr.GetCenter(), Math.Max(gr.Size.X, TS * 1.4f) * 0.75f, 0, Mathf.Tau, 40, new Color(0.94f, 0.3f, 0.22f, 0.8f * pulse), Math.Max(2 * px, TS * 0.1f));
            }
            var n = world.Nations[c.Nation];
            var rect = CityRect(c, zoom);
            Sprites.Draw(this, Building(c), new Vector2(rect.GetCenter().X, rect.End.Y), CityPixel(zoom), Palette.Of(n));
            if (c.Has(StructureKind.Walls))
                Sprites.Draw(this, Sprites.Walls(n.Race), new Vector2(rect.GetCenter().X, rect.End.Y + CityPixel(zoom) * 2), CityPixel(zoom), Palette.Of(n));
        }

        DrawArmies(now, s, px);
        DrawFires(now, px);

        foreach (var c in world.Cities)
        {
            var rect = CityRect(c, zoom);
            if (siegeAt.TryGetValue(c.Id, out double st) && now - st < 1.5)
            {
                float z = rect.Size.X / 2;
                for (int k = 0; k < 4; k++)
                {
                    float fl = Mathf.Sin((float)(now * 14 + k * 2)) * 0.5f + 0.5f;
                    DrawRect(new Rect2(rect.Position + new Vector2(k * 0.5f * z, -fl * z * 0.6f), new Vector2(Math.Max(1.5f * px, z * 0.35f), Math.Max(1.5f * px, z * 0.5f + fl * z * 0.4f))),
                        k % 2 == 1 ? new Color("f08a4b") : new Color("ffd36b"));
                }
            }
        }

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
        if (BrushAt is { } b)
            DrawArc(TileCenter(b.X, b.Y), (World.BrushRadius + 0.6f) * TS, 0, Mathf.Tau, 40, new Color(1, 1, 1, 0.8f), 1.5f * px);
    }

    /// <summary>Where the year is, 0 to 1, for the crops; set from the weather so fields agree with the sky.</summary>
    public double SeasonPhase { get; set; }

    /// <summary>What a plot looks like right now: ploughed while it is being made, gone to weeds with no farmer, withered in a famine, else its crop in season.</summary>
    (FieldSoil soil, FieldGrowth growth) FieldLook(FieldSpot f)
    {
        var b = f.Plot;
        if (!b.Done) return (FieldSoil.Earth, FieldGrowth.None);
        if (b.Worker < 0) return (FieldSoil.Fallow, FieldGrowth.Weeds);
        if (world.CityById(b.City) is { } c && c.FamineUntil > world.Year) return (FieldSoil.Parched, FieldGrowth.Withered);
        // Neighbours sow a little apart, so a whole valley does not turn in the same instant.
        double phase = (SeasonPhase + ((b.X * 7 + b.Y * 13) % 8) * 0.006) % 1;
        int season = phase < 2 / 12.0 ? 0 : phase < 5 / 12.0 ? 1 : phase < 8 / 12.0 ? 2 : phase < 11 / 12.0 ? 3 : 0; // winter, spring, summer, autumn, winter
        return f.Crop switch
        {
            Crop.Wheat => (FieldSoil.Earth, season switch { 0 => FieldGrowth.None, 1 => FieldGrowth.Sprouts, 2 => FieldGrowth.Wheat, _ => FieldGrowth.Stubble }),
            Crop.Rice => season switch
            {
                0 => (FieldSoil.Mud, FieldGrowth.None),
                1 => (FieldSoil.Paddy, FieldGrowth.RiceSeedlings),
                2 => (FieldSoil.Paddy, FieldGrowth.RiceGrowing),
                _ => (FieldSoil.Mud, FieldGrowth.RiceRipe),
            },
            Crop.Vegetables => (FieldSoil.Earth, season == 0 ? FieldGrowth.None : FieldGrowth.Vegetables),
            Crop.Potatoes => (FieldSoil.Earth, season == 0 ? FieldGrowth.None : FieldGrowth.Potatoes),
            Crop.Orchard => (FieldSoil.Grove, FieldGrowth.Orchard),
            _ => (FieldSoil.Grove, FieldGrowth.Vines),
        };
    }

    /// <summary>Farmland: all the soil first, so plots join up, then the crops back to front.</summary>
    void DrawFields(Rect2 view)
    {
        foreach (var f in art.Fields)
        {
            var plot = new Rect2(f.Plot.X * TS, f.Plot.Y * TS, TS, TS);
            if (!f.Plot.Gone && view.Intersects(plot)) FieldArt.DrawSoil(this, FieldLook(f).soil, f.Edges, f.Variant, plot, f.Plot.Done ? 1 : 0.6f);
        }
        foreach (var f in art.Fields)
        {
            var plot = new Rect2(f.Plot.X * TS, f.Plot.Y * TS, TS, TS);
            if (!f.Plot.Gone && view.Intersects(plot)) FieldArt.DrawCrop(this, FieldLook(f).growth, f.Variant, plot);
        }
    }

    /// <summary>Street houses around cities, back to front, skipping those off screen.</summary>
    void DrawHouses(float zoom)
    {
        float q = BuildingPixel(zoom);
        var half = GetViewportRect().Size / 2 / zoom;
        var view = new Rect2(Cam.GetScreenCenterPosition() - half, half * 2).Grow(TS * 2);
        DrawFields(view);
        foreach (var h in art.Houses)
        {
            var foot = new Vector2(h.X * TS, h.Y * TS);
            if (!view.HasPoint(foot)) continue;
            Sprites.Draw(this, Sprites.House(h.Race, h.Variant), foot, HousePixel(zoom), Palette.Of(world.Nations[h.Nation]), h.Alpha);
        }
        // Ruins of burned cities: scorched ground, then the broken walls.
        foreach (var r in world.Ruins)
        {
            var foot = new Vector2((r.X + 0.5f) * TS, (r.Y + 0.8f) * TS);
            if (!view.HasPoint(foot)) continue;
            DrawCircle(foot - new Vector2(0, TS * 0.2f), TS * 0.6f, new Color(0.12f, 0.1f, 0.08f, 0.22f));
            Sprites.Draw(this, Sprites.Ruin(r.Race), foot, q * 1.5f, new Color(1, 1, 1));
            // A thin wisp of smoke still rises from the ashes.
            double clock = Time.GetTicksMsec() / 1000.0;
            for (int k = 0; k < 3; k++)
            {
                float phase = (float)((clock * 0.25 + k / 3.0 + r.X * 0.13) % 1.0);
                DrawCircle(foot + new Vector2(phase * TS * 0.4f - TS * 0.1f, -TS * (0.5f + phase * 1.2f)), TS * (0.06f + phase * 0.12f), new Color(0.35f, 0.33f, 0.32f, 0.3f * (1 - phase)));
            }
        }
        // Strategic buildings (walls are drawn with their city).
        foreach (var c in world.Cities)
            foreach (var st in c.Structures)
            {
                if (st.Kind == StructureKind.Walls) continue;
                var foot = new Vector2((st.X + 0.5f) * TS, (st.Y + 0.85f) * TS);
                if (!view.HasPoint(foot)) continue;
                var n = world.Nations[c.Nation];
                Sprites.Draw(this, Sprites.Structure(n.Race, st.Kind), foot, q, Palette.Of(n));
            }
    }

    /// <summary>The soldier picked in the inspector, ringed on the ground.</summary>
    public Soldier? SelectedSoldier { get; set; }

    public UnitLayer Units { get; set; } = null!;

    readonly record struct Standing(SpritePair Sprite, Vector2 Foot, float Pixel, Color Cloth);
    readonly List<Standing> standing = [];
    readonly List<TreeSpot> treesInView = [];
    int nextStanding, nextPerson, nextTree;
    /// <summary>Screen pixels per tile from which the woods are single trees; further out the painted ground stands for them.</summary>
    const float TreesFrom = 14;
    const float TreeHeight = TS * 1.6f;
    Color treeSeason = new(1, 1, 1);

    /// <summary>
    /// Lists the finished buildings in view by where their feet are. They have been drawn once already, under everything;
    /// painting them again in turn with the people is what puts someone behind a house out of sight.
    /// </summary>
    void BeginDepth(float zoom, Rect2 view)
    {
        standing.Clear();
        nextStanding = nextPerson = nextTree = 0;
        Units.BeginPeople(zoom);
        treesInView.Clear();
        if (TS * zoom >= TreesFrom)
            foreach (var t in art.Trees)
                if (view.HasPoint(new Vector2(t.X * TS, t.Y * TS))) treesInView.Add(t);
        foreach (var h in art.Houses)
        {
            var foot = new Vector2(h.X * TS, h.Y * TS);
            if (h.Alpha >= 1 && view.HasPoint(foot))
                standing.Add(new Standing(Sprites.House(h.Race, h.Variant), foot, HousePixel(zoom), Palette.Of(world.Nations[h.Nation])));
        }
        foreach (var c in world.Cities)
        {
            var n = world.Nations[c.Nation];
            var rect = CityRect(c, zoom);
            var foot = new Vector2(rect.GetCenter().X, rect.End.Y);
            if (view.HasPoint(foot))
            {
                standing.Add(new Standing(Building(c), foot, CityPixel(zoom), Palette.Of(n)));
                if (c.Has(StructureKind.Walls))
                    standing.Add(new Standing(Sprites.Walls(n.Race), foot + new Vector2(0, CityPixel(zoom) * 2), CityPixel(zoom), Palette.Of(n)));
            }
            foreach (var st in c.Structures)
            {
                var at = new Vector2((st.X + 0.5f) * TS, (st.Y + 0.85f) * TS);
                if (st.Kind != StructureKind.Walls && view.HasPoint(at))
                    standing.Add(new Standing(Sprites.Structure(n.Race, st.Kind), at, BuildingPixel(zoom), Palette.Of(n)));
            }
        }
        standing.Sort((a, b) => a.Foot.Y.CompareTo(b.Foot.Y));
    }

    /// <summary>Draws the buildings and villagers whose feet are further back than <paramref name="y"/>, back to front.</summary>
    void DrawDepthTo(float y)
    {
        while (true)
        {
            float building = nextStanding < standing.Count ? standing[nextStanding].Foot.Y : float.PositiveInfinity;
            float person = nextPerson < Units.PeopleCount ? Units.PersonFootY(nextPerson) : float.PositiveInfinity;
            float tree = nextTree < treesInView.Count ? treesInView[nextTree].Y * TS : float.PositiveInfinity;
            float first = Math.Min(Math.Min(building, person), tree);
            if (first > y || float.IsPositiveInfinity(first)) return;
            if (tree == first)
            {
                var t = treesInView[nextTree++];
                Sprites.DrawTree(this, t.Kind, new Vector2(t.X * TS, t.Y * TS), TreeHeight * t.Size, new Color(t.Shade * treeSeason.R, t.Shade * treeSeason.G, t.Shade * treeSeason.B));
            }
            else if (building == first)
            {
                var b = standing[nextStanding++];
                Sprites.Draw(this, b.Sprite, b.Foot, b.Pixel, b.Cloth);
            }
            else Units.DrawPerson(this, nextPerson++);
        }
    }

    void DrawArmies(double now, float s, float px)
    {
        if (SelectedSoldier is { Dead: false } picked)
        {
            var at = new Vector2(Mathf.Lerp(picked.PrevX, picked.X, Frac), Mathf.Lerp(picked.PrevY, picked.Y, Frac)) * TS;
            float r = Math.Max(TS * 0.22f, 4 * px);
            DrawArc(at, r, 0, Mathf.Tau, 24, new Color(1, 0.92f, 0.5f, 0.9f), 1.5f * px);
        }
        float uz = Mathf.Clamp(s * 0.3f, 1.3f, 4f) * px;
        float q = PersonPixel(1f / px);
        var half = GetViewportRect().Size / 2 * px;
        var view = new Rect2(Cam.GetScreenCenterPosition() - half, half * 2).Grow(TS * 2);

        // Marching orders first, under everyone's feet.
        foreach (var a in world.Armies)
        {
            if (a.Dead || a.PathIndex >= a.Path.Length - 1) continue;
            var head = new Vector2(Mathf.Lerp(a.PrevFx, a.Fx, Frac), Mathf.Lerp(a.PrevFy, a.Fy, Frac)) * TS;
            // Red dashes towards the enemy; grey for a beaten army falling back; green for a peaceful march home.
            var lineColor = a.State switch
            {
                ArmyState.Retreat => new Color(0.75f, 0.75f, 0.75f, 0.45f),
                ArmyState.Return => new Color(0.45f, 0.8f, 0.55f, 0.45f),
                _ => new Color(0.94f, 0.35f, 0.24f, 0.5f),
            };
            int far = a.Path[Math.Min(a.Path.Length - 1, a.PathIndex + 6)];
            DrawDashedLine(head, TileCenter(far % World.W, far / World.W), lineColor, px, 3 * px);
        }

        // Every soldier, field and garrison alike, back to front: walking, standing in rank, or swinging at an enemy.
        soldierOrder.Clear();
        // Soldiers at sea are aboard their army's ships (drawn below), so only those ashore are drawn one by one.
        foreach (var sd in world.Soldiers)
            if (!sd.Dead && view.HasPoint(new Vector2(sd.X, sd.Y) * TS) && !AtSea(sd.X, sd.Y)) soldierOrder.Add(sd);
        soldierOrder.Sort((a, b) => a.Y.CompareTo(b.Y));
        armyLookup.Clear();
        foreach (var a in world.Armies) armyLookup[a.Id] = a;
        BeginDepth(1f / px, view.Grow(TS * 3)); // tall buildings reach into view from below it
        foreach (var sd in soldierOrder)
        {
            DrawDepthTo(sd.Y * TS);
            var n = world.Nations[sd.Nation];
            var army = sd.Army >= 0 ? armyLookup.GetValueOrDefault(sd.Army) : null;
            var foot = new Vector2(Mathf.Lerp(sd.PrevX, sd.X, Frac), Mathf.Lerp(sd.PrevY, sd.Y, Frac)) * TS;
            long since = world.RoundCount - sd.StruckRound;
            bool moving = Math.Abs(sd.X - sd.PrevX) + Math.Abs(sd.Y - sd.PrevY) > 0.004f;
            int frame = since <= 1 ? Sprites.Strike : since <= 3 ? Sprites.WindUp : moving ? Sprites.WalkFrame(now, sd.Id) : 1;
            if (moving && since > 3) foot.Y -= Math.Abs(Mathf.Sin((float)(now * 11 + sd.Id))) * q * 0.5f;
            var role = army != null && army.General >= 0 && army.Soldiers.Count > 0 && army.Soldiers[0] == sd ? Role.General : Role.Soldier;
            bool retreating = army?.State == ArmyState.Retreat;
            var col = Palette.Of(n);
            Sprites.Draw(this, Sprites.Person(n.Race, role, frame, n.GearTier), foot, q, retreating ? col.Darkened(0.35f) : col, retreating ? 0.85f : 1f, flip: sd.FacesLeft);
            // Rank badges: one or two silver chevrons, a gold star for a legend.
            if (sd.Rank > 0 && s >= 9)
            {
                var top = foot - new Vector2(0, Sprites.Villager(n.Race).Height * q + 3.5f * q);
                if (sd.Rank == 3)
                {
                    var star = new Vector2[10];
                    for (int k = 0; k < 10; k++)
                    {
                        float ang = -Mathf.Pi / 2 + k * Mathf.Pi / 5, rr = (k % 2 == 1 ? 0.45f : 1f) * 2.2f * q;
                        star[k] = top + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rr;
                    }
                    DrawColoredPolygon(star, Palette.Gold);
                }
                else
                    for (int k = 0; k < sd.Rank; k++)
                    {
                        var c = top + new Vector2(0, k * 1.6f * q);
                        DrawPolyline([c + new Vector2(-1.8f * q, -0.9f * q), c, c + new Vector2(1.8f * q, -0.9f * q)], new Color("e2e6ea"), Math.Max(px, 0.9f * q));
                    }
            }
            // A thin health bar over a wounded soldier.
            if (sd.Hp < sd.MaxHp * 0.98f && s >= 10)
            {
                float w = Sprites.Villager(n.Race).Width * q, y = foot.Y - Sprites.Villager(n.Race).Height * q - 2 * q;
                DrawRect(new Rect2(foot.X - w / 2, y, w, Math.Max(px, q)), new Color(0.1f, 0.08f, 0.06f, 0.7f));
                DrawRect(new Rect2(foot.X - w / 2, y, w * Mathf.Clamp(sd.Hp / sd.MaxHp, 0, 1), Math.Max(px, q)), new Color("6cd06a").Lerp(new Color("f0603f"), 1 - sd.Hp / sd.MaxHp));
            }
        }
        DrawDepthTo(float.PositiveInfinity);

        // Armies at sea sail as a small fleet around their standard, bobbing on the waves.
        foreach (var a in world.Armies)
        {
            if (a.Dead) continue;
            var head = new Vector2(Mathf.Lerp(a.PrevFx, a.Fx, Frac), Mathf.Lerp(a.PrevFy, a.Fy, Frac));
            if (!AtSea(head.X, head.Y) || !view.HasPoint(head * TS)) continue;
            var n = world.Nations[a.Nation];
            int next = a.Path[Math.Min(a.Path.Length - 1, a.PathIndex + 1)];
            bool left = next % World.W + 0.5f < head.X - 0.05f;
            int ships = Mathf.Clamp((a.Soldiers.Count + 9) / 10, 1, 4);
            float sq = BuildingPixel(1f / px) * 0.9f;
            for (int k = ships - 1; k >= 0; k--)
            {
                var off = new Vector2((k % 2 == 0 ? -1 : 1) * (k + 1) / 2 * 0.55f, k * 0.28f - 0.2f);
                float bob = Mathf.Sin((float)(now * 2.2 + k * 1.3 + a.Id)) * TS * 0.04f;
                Sprites.Draw(this, Sprites.Ship(n.Race, Sprites.WarRole(n.Era)), (head + off) * TS + new Vector2(0, bob), sq, Palette.Of(n), 1, left);
            }
        }

        // Each army's standard: a retreating army flies a lowered white flag; everyone else the nation's colours.
        foreach (var a in world.Armies)
        {
            if (a.Dead) continue;
            var col = Palette.Of(world.Nations[a.Nation]);
            var head = new Vector2(Mathf.Lerp(a.PrevFx, a.Fx, Frac), Mathf.Lerp(a.PrevFy, a.Fy, Frac)) * TS;
            if (!view.HasPoint(head)) continue;
            float pole = uz * 4.5f, flagTop = a.State == ArmyState.Retreat ? pole * 0.55f : pole;
            DrawLine(head, head - new Vector2(0, pole), Palette.Ink, 1.5f * px);
            Vector2[] flag = [head - new Vector2(0, flagTop), head + new Vector2(uz * 3, -flagTop + uz * 1.1f), head + new Vector2(0, -flagTop + uz * 2.2f)];
            DrawColoredPolygon(flag, a.State == ArmyState.Retreat ? new Color("e8e2d2") : col);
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

    readonly List<Soldier> soldierOrder = [];

    bool AtSea(float x, float y) => world.Terr[World.Idx(Math.Clamp((int)x, 0, World.W - 1), Math.Clamp((int)y, 0, World.H - 1))] <= (int)Terrain.Shallow;
    readonly Dictionary<int, Army> armyLookup = [];
}
