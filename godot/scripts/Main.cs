using Chronicle.Sim;
using Chronicle.Sim.Core;
using Chronicle.Sim.Save;
using Godot;
using FileAccess = Godot.FileAccess;

namespace ChronicleLands;

/// <summary>
/// Owns the World and drives it: one tick per game-month, 12 ticks a second at 1× speed.
/// Command-line user args (after "--"): --seed=N, --years=N (fast-forward), --shot=PATH (save a screenshot and quit), --speed=N.
/// </summary>
public partial class Main : Node
{
    const string SavePath = "user://save.json";

    public World World { get; private set; } = null!;
    public Tool Tool { get; set; } = Tool.Inspect;
    public int PlaceRace { get; set; }
    public int Selected { get; private set; } = -1;
    public int UnitCount => units.Count;

    GameData data = null!;
    Camera2D cam = null!;
    MapView map = null!;
    UnitLayer units = null!;
    LabelLayer labels = null!;
    Hud hud = null!;
    int speed = 1, speedBeforeModal = 1;
    double accumulator, panelTimer, syncTimer;
    int lastYear;

    bool dragging, dragMoved;
    MouseButton dragButton;
    Vector2 dragStart;

    string? shotPath;
    int shotFrames = -1;
    float focusZoom;

    public override void _Ready()
    {
        data = GameData.LoadDefault();
        Sprites.Init();
        cam = new Camera2D();
        AddChild(cam);
        units = new UnitLayer { Cam = cam };
        map = new MapView { Cam = cam, Units = units };
        AddChild(map);
        AddChild(units);
        var labelCanvas = new CanvasLayer { Layer = 1 };
        AddChild(labelCanvas);
        var hudCanvas = new CanvasLayer { Layer = 2 };
        AddChild(hudCanvas);
        hud = new Hud { Main = this };
        hudCanvas.AddChild(hud);
        map.Font = hud.UiFont;
        labels = new LabelLayer { Cam = cam, Map = map, Units = units, Font = hud.UiFont };
        labelCanvas.AddChild(labels);

        ulong? seed = null;
        int fastForward = 0;
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var (key, value) = arg.Split('=', 2) is [var k, var v] ? (k, v) : (arg, "");
            switch (key)
            {
                case "--seed": seed = ulong.Parse(value); break;
                case "--years": fastForward = int.Parse(value); break;
                case "--shot": shotPath = value; shotFrames = 0; break;
                case "--speed": speed = int.Parse(value); break;
                case "--focus": focusZoom = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture); break;
            }
        }

        NewWorld(seed);
        if (fastForward > 0)
        {
            World.AdvanceYears(fastForward);
            World.Cues.Clear(); // centuries of settler cues would mark every city as still being built
            AfterTicks();
            units.Sync();
            for (int i = 0; i < 40; i++) units.Advance(0.25);
            hud.Refresh();
        }
        if (focusZoom > 0) FocusOnLargestCapital(focusZoom);
        hud.SyncSpeed(speed);
    }

    /// <summary>Zooms onto the biggest nation's capital and selects it; used for close-up screenshots.</summary>
    void FocusOnLargestCapital(float zoom)
    {
        var top = World.Nations.Where(n => n.Alive).OrderByDescending(n => n.Pop).FirstOrDefault();
        if (top == null || World.CityById(top.Capital) is not { } c) return;
        cam.Zoom = new Vector2(zoom, zoom);
        cam.Position = new Vector2((c.X + 0.5f) * MapView.TS, (c.Y + 0.5f) * MapView.TS) + new Vector2(206, 0) / zoom;
        Select(top.Id);
    }

    public void NewWorld(ulong? seed = null)
    {
        World = new World(data, seed ?? (ulong)System.Random.Shared.NextInt64());
        lastYear = World.Year;
        Selected = -1;
        map.Bind(World);
        units.Bind(World);
        labels.World = World;
        hud.Bind(World);
        FitCamera();
    }

    void FitCamera()
    {
        var view = GetViewport().GetVisibleRect().Size;
        float mapW = World.W * MapView.TS, mapH = World.H * MapView.TS;
        float usableW = view.X - 420, usableH = view.Y - 64 - 108;
        float zoom = Math.Min(usableW / mapW, usableH / mapH);
        cam.Zoom = new Vector2(zoom, zoom);
        // Centre the map in the area left of the side panel and between the bars.
        cam.Position = new Vector2(mapW / 2, mapH / 2) + new Vector2(206, (108 - 64) / 2f) / zoom;
    }

    public void SetSpeed(int value)
    {
        speed = value;
        hud.SyncSpeed(speed);
    }

    public void PauseForModal(bool open)
    {
        if (open) { speedBeforeModal = speed; SetSpeed(0); }
        else SetSpeed(speedBeforeModal);
    }

    public void Select(int nation)
    {
        Selected = nation;
        map.Selected = nation;
        hud.Refresh();
    }

    public string Save()
    {
        using var f = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        if (f == null) return "저장하지 못했습니다: " + FileAccess.GetOpenError();
        f.StoreString(SaveGame.From(World).ToJson());
        return $"{World.Year}년 세계를 저장했습니다.";
    }

    public string Load()
    {
        if (!FileAccess.FileExists(SavePath)) return "저장된 세계가 없습니다.";
        try
        {
            var save = SaveGame.FromJson(FileAccess.GetFileAsString(SavePath));
            World = save.Load(data);
            lastYear = World.Year;
            Selected = -1;
            map.Bind(World);
            units.Bind(World);
            labels.World = World;
            hud.Bind(World);
            return $"{World.Year}년 세계를 불러왔습니다.";
        }
        catch (Exception e)
        {
            return "불러오지 못했습니다: " + e.Message;
        }
    }

    public override void _Process(double delta)
    {
        if (speed > 0)
        {
            accumulator += delta * 12 * speed;
            int steps = 0;
            while (accumulator >= 1 && steps < 240)
            {
                World.Step();
                accumulator -= 1;
                steps++;
            }
        }
        AfterTicks();

        units.Advance(delta * speed);
        syncTimer += delta;
        if (speed > 0 && syncTimer > 0.5) { units.Sync(); syncTimer = 0; }

        map.Frac = speed > 0 ? (float)Math.Clamp(accumulator, 0, 1) : 1f;
        map.QueueRedraw();
        units.QueueRedraw();
        labels.QueueRedraw();

        panelTimer += delta;
        if (panelTimer > 0.45) { hud.Refresh(); panelTimer = 0; }

        if (shotFrames >= 0 && ++shotFrames == 30)
        {
            var image = GetViewport().GetTexture().GetImage();
            var err = image.SavePng(shotPath!);
            GD.Print(err == Error.Ok ? $"screenshot saved: {shotPath}" : $"screenshot failed: {err}");
            GetTree().Quit();
        }
    }

    /// <summary>Hands the world's renderer queues (terrain edits, ownership changes, cues) to the views.</summary>
    void AfterTicks()
    {
        if (World.TerrainChanges.Count > 0)
        {
            map.ApplyTerrainChanges(World.TerrainChanges);
            World.TerrainChanges.Clear();
        }
        if (World.TerritoryDirty || World.Year != lastYear)
        {
            map.RefreshTerritory();
            World.TerritoryDirty = false;
            lastYear = World.Year;
        }
        foreach (var cue in World.Cues)
        {
            map.AddCue(cue);
            units.OnCue(cue);
        }
        World.Cues.Clear();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventKey { Pressed: true, Echo: false } key:
                if (key.Keycode == Key.Space) SetSpeed(speed == 0 ? 1 : 0);
                else if (key.Keycode == Key.Key1) SetSpeed(1);
                else if (key.Keycode == Key.Key2) SetSpeed(3);
                else if (key.Keycode == Key.Key3) SetSpeed(10);
                else if (key.Keycode == Key.Escape) hud.CloseHistory();
                break;

            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel:
                Zoom(wheel.ButtonIndex == MouseButton.WheelUp ? 1.15f : 1 / 1.15f);
                break;

            case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } button:
                if (button.Pressed)
                {
                    dragging = true;
                    dragMoved = false;
                    dragButton = button.ButtonIndex;
                    dragStart = button.Position;
                }
                else if (dragging)
                {
                    dragging = false;
                    if (!dragMoved && button.ButtonIndex == MouseButton.Left && TileUnderMouse() is { } t) Click(t.X, t.Y);
                }
                break;

            case InputEventMouseMotion motion:
                if (dragging)
                {
                    if (motion.Position.DistanceTo(dragStart) > 5) dragMoved = true;
                    if (dragMoved && (Tool == Tool.Inspect || dragButton == MouseButton.Right))
                        cam.Position -= motion.Relative / cam.Zoom.X;
                }
                UpdateHover(motion.Position);
                break;
        }
    }

    void Zoom(float factor)
    {
        var mouse = map.GetGlobalMousePosition();
        float old = cam.Zoom.X;
        float fit = Math.Min((GetViewport().GetVisibleRect().Size.X - 420) / (World.W * MapView.TS), 1f);
        float z = Mathf.Clamp(old * factor, fit * 0.8f, 8f);
        cam.Zoom = new Vector2(z, z);
        cam.Position = mouse - (mouse - cam.Position) * (old / z);
    }

    Vector2I? TileUnderMouse()
    {
        var p = map.GetLocalMousePosition() / MapView.TS;
        int x = (int)Math.Floor(p.X), y = (int)Math.Floor(p.Y);
        return World.InBounds(x, y) ? new Vector2I(x, y) : null;
    }

    Vector2I? pendingFirst;

    /// <summary>Forgets a half-finished two-nation pick (war, truce, alliance).</summary>
    public void CancelPending()
    {
        pendingFirst = null;
        map.Selected = Selected;
    }

    void Click(int x, int y)
    {
        int owner = World.Owner[World.Idx(x, y)];
        if (Tool == Tool.Inspect)
        {
            Select(owner);
            return;
        }
        var power = Tool switch
        {
            Tool.Bless => GodPower.Bless,
            Tool.Famine => GodPower.Famine,
            Tool.Plague => GodPower.Plague,
            Tool.Inspire => GodPower.Inspire,
            Tool.Discord => GodPower.Discord,
            Tool.Peace => GodPower.Peace,
            Tool.War => GodPower.War,
            Tool.Truce => GodPower.Truce,
            Tool.Ally => GodPower.Ally,
            Tool.BreakAlliance => GodPower.BreakAlliance,
            _ => GodPower.NewTribe,
        };

        GodResult result;
        Vector2I? first = null;
        if (World.NeedsTwoNations(power))
        {
            if (owner < 0) { hud.Flash("국가의 영토를 클릭하세요."); return; }
            if (pendingFirst == null)
            {
                pendingFirst = new Vector2I(x, y);
                map.Selected = owner;
                string name = World.NameOf(World.Nations[owner]);
                hud.Flash($"{name}{Chronicle.Sim.Chronicle.EventText.Josa(name, "을", "를")} 골랐습니다. 이제 상대 국가를 클릭하세요.");
                return;
            }
            first = pendingFirst;
            CancelPending();
            result = World.Apply(power, first.Value.X, first.Value.Y, 0, x, y);
        }
        else result = World.Apply(power, x, y, PlaceRace);

        if (!result.Ok) { hud.Flash(result.Message); return; }
        var (radius, color) = power switch
        {
            GodPower.Bless => (7f, new Color("9fd46a")),
            GodPower.Famine => (7f, new Color("c99a3a")),
            GodPower.Plague => (14f, new Color("9b6fc0")),
            GodPower.Inspire => (5f, new Color("7fc4e8")),
            GodPower.Discord or GodPower.War or GodPower.BreakAlliance => (6f, new Color("e0603f")),
            GodPower.Peace or GodPower.Truce => (6f, Palette.Fg),
            GodPower.Ally => (6f, Palette.Accent),
            _ => (4f, Palette.Accent),
        };
        map.AddRing(x, y, radius, color);
        if (first is { } f) map.AddRing(f.X, f.Y, radius, color);
        AfterTicks();
        if (power == GodPower.NewTribe) Select(World.Nations[^1].Id);
        hud.Refresh();
    }

    void UpdateHover(Vector2 screen)
    {
        var t = TileUnderMouse();
        map.Hover = t;
        if (t is not { } tile) { hud.HideTip(); return; }
        int i = World.Idx(tile.X, tile.Y);
        var lines = new List<string>();
        string res = World.Res[i] != 0 ? $" · {World.Data.Resources[World.Res[i]].Name} 광맥" : "";
        lines.Add(World.Data.Terrain[World.Terr[i]].Name + res);
        if (World.Owner[i] >= 0) lines.Add(World.NameOf(World.Nations[World.Owner[i]]) + " 영토");
        if (World.CityAt[i] >= 0 && World.CityById(World.CityAt[i]) is { } c)
        {
            var n = World.Nations[c.Nation];
            lines.Add($"{(n.Capital == c.Id ? "수도" : "도시")} {c.Name} · 인구 {c.Pop * 50:N0} / {c.Cap * 50:N0}");
        }
        foreach (var a in World.Armies)
        {
            if (a.Dead || a.X != tile.X || a.Y != tile.Y) continue;
            lines.Add($"{World.NameOf(World.Nations[a.Nation])} 군대 · 병력 {a.Str * 10:N0} → {World.NameOf(World.Nations[a.Enemy])}");
            if (a.General >= 0) lines.Add($"장군 {World.People[a.General].Name} · 공적 {World.People[a.General].Deeds}");
        }
        var (f, tr, s) = units.CountAt(tile.X, tile.Y);
        var crowd = new List<string>();
        if (f > 0) crowd.Add($"농부 {f}");
        if (tr > 0) crowd.Add($"상인 {tr}");
        if (s > 0) crowd.Add("개척민 무리");
        if (crowd.Count > 0) lines.Add(string.Join(" · ", crowd));
        hud.ShowTip(string.Join("\n", lines), screen);
    }
}
