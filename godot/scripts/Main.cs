using Chronicle.Sim;
using Chronicle.Sim.Core;
using Chronicle.Sim.Save;
using Godot;
using FileAccess = Godot.FileAccess;

namespace ChronicleLands;

/// <summary>
/// Owns the World and drives it: one tick per game-month, 12 ticks a second at 1× speed, each split into combat rounds.
/// Command-line user args (after "--"): --seed=N, --years=N (fast-forward), --shot=PATH (save a screenshot and quit),
/// --speed=N, --focus=ZOOM (centre on the largest capital), --whole (start on the whole map), --mute,
/// --agents (towns lived in by individual people), --sandbox (one such village and nothing else).
/// </summary>
public partial class Main : Node
{
    /// <summary>The save slot; the engine save check (--savetest) uses one of its own so it never touches the player's.</summary>
    static string SavePath = "user://save.json";
    /// <summary>Zoom a new world opens at: close enough to see people and houses.</summary>
    const float StartZoom = 2.2f;

    public World World { get; private set; } = null!;
    public Tool Tool { get; set; } = Tool.Inspect;
    public int PlaceRace { get; set; }
    public int Selected { get; private set; } = -1;
    public int UnitCount => units.Count;
    public bool SoundOn => audio.Enabled;

    GameData data = null!;
    Camera2D cam = null!;
    MapView map = null!;
    UnitLayer units = null!;
    BattleLayer battles = null!;
    LabelLayer labels = null!;
    AudioFx audio = null!;
    Music music = null!;
    WeatherLayer weather = null!;
    /// <summary>"봄 · 비": the season and the weather, for the top bar.</summary>
    public string SkyLabel => $"{weather.SeasonName} · {weather.WeatherName}";
    double warMusicUntil;
    public bool MusicOn { get; private set; } = true;
    Hud hud = null!;
    float speed = 1, speedBeforeModal = 1;
    /// <summary>The speed the world actually runs at: eases down to <see cref="BattleSpeed"/> while fighting is on screen.</summary>
    float effectiveSpeed = 1;
    const float BattleSpeed = 0.12f;
    double fightSeenUntil;
    public bool BattleSlowMo { get; private set; } = true;
    public bool InBattleSlowMo => BattleSlowMo && speed > BattleSpeed && Time.GetTicksMsec() / 1000.0 < fightSeenUntil;
    double accumulator, panelTimer, syncTimer;
    int lastYear, lastDecorYear, lastBuildings;
    Chronicle.Sim.Entities.WorldOptions options = new();
    /// <summary>Seconds a year takes at 1× in a world of individual people, slow enough to watch them work.</summary>
    const double AgentYearSeconds = 15;
    bool decorDirty;

    bool dragging, dragMoved, painting;
    MouseButton dragButton;
    Vector2 dragStart;
    Vector2I? lastBrushTile, pendingFirst;

    string? shotPath;
    int shotFrames = -1, shotAt = 30;
    float focusZoom;
    /// <summary>For screenshots: "city" opens the focused city's tab, "soldier" the first fighting soldier's.</summary>
    string? pickAfterStart;
    bool focusRuin, focusFleet, focusRiver;
    double shakeUntil;
    /// <summary>For screenshots: smite or quake, cast on the largest capital once the world is shown.</summary>
    string? powerAtStart;
    /// <summary>For screenshots: spring, summer-storm, autumn or winter.</summary>
    string? skyAtStart;
    /// <summary>For screenshots: open the border replay on this snapshot.</summary>
    int bordersAtStart = -1;
    bool focusWar;
    /// <summary>For checking saves in the engine: save after the fast-forward, load it back and print what happened.</summary>
    bool saveTest, loadedState;
    bool startWhole, demoBattle;

    public override void _Ready()
    {
        data = GameData.LoadDefault();
        Sprites.Init();
        cam = new Camera2D();
        AddChild(cam);
        units = new UnitLayer { Cam = cam };
        map = new MapView { Cam = cam, Units = units };
        battles = new BattleLayer { Cam = cam };
        AddChild(map);
        AddChild(units);
        AddChild(battles);
        audio = new AudioFx();
        AddChild(audio);
        music = new Music();
        AddChild(music);
        var labelCanvas = new CanvasLayer { Layer = 1 };
        AddChild(labelCanvas);
        var hudCanvas = new CanvasLayer { Layer = 2 };
        AddChild(hudCanvas);
        hud = new Hud { Main = this };
        hudCanvas.AddChild(hud);
        map.Font = hud.UiFont;
        labels = new LabelLayer { Cam = cam, Map = map, Units = units, Font = hud.UiFont, Battles = battles };
        labelCanvas.AddChild(labels);
        weather = new WeatherLayer();
        labelCanvas.AddChild(weather);
        labelCanvas.MoveChild(weather, 0); // under the labels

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
                case "--speed": speed = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture); break;
                case "--focus": focusZoom = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture); break;
                case "--whole": startWhole = true; break;
                case "--shotat": shotAt = int.Parse(value); break;
                case "--demo-battle": demoBattle = true; break;
                case "--war": focusWar = true; break;
                case "--tab": hud.ShowTab(value); break;
                case "--pick": pickAfterStart = value; break;
                case "--ruin": focusRuin = true; break;
                case "--fleet": focusFleet = true; break;
                case "--river": focusRiver = true; break;
                case "--power": powerAtStart = value; break;
                case "--season": skyAtStart = value; break;
                case "--borders": bordersAtStart = int.Parse(value); break;
                case "--export-music": Music.ExportAll(value); GetTree().Quit(); return;
                case "--agents": options = options with { Agents = true }; break;
                case "--sandbox": options = new Chronicle.Sim.Entities.WorldOptions(Agents: true, Sandbox: true); break;
                case "--savetest": saveTest = true; SavePath = "user://savetest.json"; break;
                case "--mute": audio.SetEnabled(false); music.SetEnabled(false); MusicOn = false; break;
            }
        }

        NewWorld(seed);
        if (fastForward > 0)
        {
            World.AdvanceYears(fastForward);
            World.Cues.Clear(); // centuries of settler cues would mark every city as still being built
            AfterTicks();
            map.RefreshDecor();
            units.Sync();
            for (int i = 0; i < 40; i++) units.Advance(0.25);
            hud.Refresh();
            OpeningView();
        }
        if (saveTest)
        {
            ulong before = World.StateHash();
            GD.Print($"savetest: {Save()} / {Load()} / same world: {World.StateHash() == before} / from state: {loadedState}");
        }
        if (focusZoom > 0 && focusWar) FocusOnWar(focusZoom);
        else if (focusZoom > 0) FocusOnLargestCapital(focusZoom);
        if (demoBattle) StageDemoBattle();
        if (bordersAtStart >= 0) hud.OpenBorders(bordersAtStart);
        if (skyAtStart != null)
            weather.Force(skyAtStart switch { "winter" => 0.04, "spring" => 0.37, "autumn" => 0.8, _ => 0.6 },
                skyAtStart switch { "winter" => WeatherLayer.Sky.Snow, "spring" => WeatherLayer.Sky.Rain, "autumn" => WeatherLayer.Sky.Leaves, _ => WeatherLayer.Sky.Storm });
        if (powerAtStart != null && World.Nations.Where(n => n.Alive).OrderByDescending(n => n.Pop).FirstOrDefault() is { } target
            && World.CityById(target.Capital) is { } at)
        {
            var power = powerAtStart == "quake" ? GodPower.Quake : GodPower.Smite;
            World.Apply(power, at.X, at.Y);
            AfterTicks();
        }
        if (focusFleet)
        {
            // Run on (up to fifty years) until an army is at sea, then look at it.
            bool AtSea(Chronicle.Sim.Entities.Army a) => a.X > 0 && a.Y > 0 && a.X < Chronicle.Sim.World.W - 1 && a.Y < Chronicle.Sim.World.H - 1 && new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1) }.All(d => World.Terr[World.Idx(a.X + d.Item1, a.Y + d.Item2)] <= (int)Chronicle.Sim.Core.Terrain.Shallow);
            for (int r = 0; r < 50 * 12 * Chronicle.Sim.World.RoundsPerMonth && !World.Armies.Any(a => !a.Dead && AtSea(a)); r++) World.StepRound();
            World.Cues.Clear();
            AfterTicks();
            units.Sync();
            if (World.Armies.FirstOrDefault(a => !a.Dead && AtSea(a)) is { } fleet)
            {
                cam.Zoom = new Vector2(Math.Max(focusZoom, 8), Math.Max(focusZoom, 8));
                cam.Position = new Vector2(fleet.Fx, fleet.Fy) * MapView.TS + new Vector2(206, 0) / cam.Zoom.X;
                Select(fleet.Nation);
            }
        }
        if (focusRiver)
        {
            // The busiest stretch of river that has a road (and so a bridge) nearby, else the busiest of all.
            int best = Enumerable.Range(0, Chronicle.Sim.World.N).Where(World.IsRiver).OrderByDescending(i => World.RiverFlow[i]).FirstOrDefault();
            cam.Zoom = new Vector2(Math.Max(focusZoom, 6), Math.Max(focusZoom, 6));
            cam.Position = new Vector2(best % Chronicle.Sim.World.W + 0.5f, best / Chronicle.Sim.World.W + 0.5f) * MapView.TS + new Vector2(206, 0) / cam.Zoom.X;
        }
        if (focusRuin && World.Ruins.Count > 0)
        {
            var r = World.Ruins[0];
            cam.Zoom = new Vector2(Math.Max(focusZoom, 6), Math.Max(focusZoom, 6));
            cam.Position = new Vector2((r.X + 0.5f) * MapView.TS, (r.Y + 0.5f) * MapView.TS) + new Vector2(206, 0) / cam.Zoom.X;
        }
        if (pickAfterStart == "soldier" && World.Soldiers.Where(s => !s.Dead && s.Army >= 0).OrderByDescending(s => s.Kills).FirstOrDefault() is { } first)
        {
            SelectedSoldier = first;
            map.SelectedSoldier = first;
            hud.ShowTab("unit");
            Select(first.Nation);
        }
        else if (pickAfterStart == "city" && World.Nations.Where(n => n.Alive).OrderByDescending(n => n.Pop).FirstOrDefault() is { } big
                 && World.CityById(big.Capital) is { } capital)
        {
            SelectedCity = capital.Id;
            hud.ShowTab("city");
            Select(capital.Nation);
        }
        else if (pickAfterStart == "person" && World.Nations.Where(n => n.Alive).OrderByDescending(n => n.Pop).FirstOrDefault() is { } home
                 && World.CityById(home.Capital) is { } town
                 && World.Agents.Where(a => !a.Dead && a.City == town.Id && a.Job != Chronicle.Sim.Entities.Job.None).OrderBy(a => a.Id).FirstOrDefault() is { } someone)
        {
            SelectedPerson = someone;
            units.Selected = someone;
            hud.ShowTab("person");
            Select(someone.Nation);
        }
        hud.SyncSpeed(speed);
    }

    /// <summary>Stages a skirmish and a siege volley beside the largest capital, for screenshots of the battle visuals.</summary>
    void StageDemoBattle()
    {
        var alive = World.Nations.Where(n => n.Alive).OrderByDescending(n => n.Pop).ToList();
        if (alive.Count < 2 || World.CityById(alive[0].Capital) is not { } c) return;
        battles.OnCue(new Chronicle.Sim.Chronicle.VisualCue(Chronicle.Sim.Chronicle.CueKind.Battle, c.X + 2, c.Y + 1, NationA: alive[0].Id, NationB: alive[1].Id, Size: 400));
        battles.OnCue(new Chronicle.Sim.Chronicle.VisualCue(Chronicle.Sim.Chronicle.CueKind.Siege, c.X, c.Y, c.Id, NationA: alive[1].Id, NationB: alive[0].Id, Size: 200));
        map.AddCue(new Chronicle.Sim.Chronicle.VisualCue(Chronicle.Sim.Chronicle.CueKind.Razed, c.X, c.Y, c.Id, NationA: alive[1].Id, NationB: alive[0].Id));
    }

    public void NewWorld(ulong? seed = null) => Attach(new World(data, seed ?? (ulong)System.Random.Shared.NextInt64(), options));

    void Attach(World w)
    {
        World = w;
        World.EventRaised += audio.OnEvent;
        lastYear = lastDecorYear = World.Year;
        Selected = -1;
        SelectedCity = -1;
        SelectedSoldier = null;
        map.SelectedSoldier = null;
        SelectedPerson = null;
        units.Selected = null;
        pendingFirst = null;
        map.Bind(World);
        units.Bind(World);
        battles.World = World;
        battles.Clear();
        labels.World = World;
        hud.Bind(World);
        OpeningView();
    }

    // ---------------------------------------------------------------- camera

    float FitZoom()
    {
        var view = GetViewport().GetVisibleRect().Size;
        return Math.Min((view.X - 420) / (World.W * MapView.TS), (view.Y - 64 - 150) / (World.H * MapView.TS));
    }

    /// <summary>Shows the whole map, centred in the area between the bars and left of the side panel.</summary>
    public void ShowWholeMap()
    {
        float zoom = FitZoom();
        cam.Zoom = new Vector2(zoom, zoom);
        cam.Position = new Vector2(World.W * MapView.TS / 2, World.H * MapView.TS / 2) + new Vector2(206, (150 - 64) / 2f) / zoom;
    }

    void OpeningView()
    {
        if (startWhole || shotPath != null && focusZoom <= 0) { ShowWholeMap(); return; }
        var top = World.Nations.Where(n => n.Alive).OrderByDescending(n => n.Pop).ThenBy(n => n.Id).FirstOrDefault();
        var city = top != null ? World.CityById(top.Capital) : null;
        if (city == null) { ShowWholeMap(); return; }
        cam.Zoom = new Vector2(StartZoom, StartZoom);
        cam.Position = new Vector2((city.X + 0.5f) * MapView.TS, (city.Y + 0.5f) * MapView.TS) + new Vector2(206, 0) / StartZoom;
    }

    void FocusOnLargestCapital(float zoom)
    {
        var top = World.Nations.Where(n => n.Alive).OrderByDescending(n => n.Pop).FirstOrDefault();
        if (top == null || World.CityById(top.Capital) is not { } c) return;
        cam.Zoom = new Vector2(zoom, zoom);
        cam.Position = new Vector2((c.X + 0.5f) * MapView.TS, (c.Y + 0.5f) * MapView.TS) + new Vector2(206, 0) / zoom;
        Select(top.Id);
    }

    /// <summary>Runs on until a war with goals is under way, then centres on its first goal and selects the defender, for screenshots.</summary>
    void FocusOnWar(float zoom)
    {
        for (int t = 0; t < 1200 && !World.Wars.Any(w => w.Goals.Count > 0 && w.Kind != Chronicle.Sim.Entities.WarKind.Independence && World.Armies.Any(a => !a.Dead && a.Nation == w.A)); t++) World.Step();
        for (int t = 0; t < 8; t++) World.Step();
        World.Cues.Clear();
        AfterTicks();
        units.Sync();
        var war = World.Wars.Where(w => w.Goals.Count > 0).OrderBy(w => w.Kind == Chronicle.Sim.Entities.WarKind.Independence).FirstOrDefault();
        if (war == null || World.CityById(war.Goals[0]) is not { } c) { FocusOnLargestCapital(zoom); return; }
        cam.Zoom = new Vector2(zoom, zoom);
        cam.Position = new Vector2((c.X + 0.5f) * MapView.TS, (c.Y + 0.5f) * MapView.TS) + new Vector2(206, 0) / zoom;
        Select(war.B);
        hud.Refresh();
    }

    /// <summary>Keeps the view centre over the map so the world can't be scrolled away.</summary>
    void ClampCamera()
    {
        float mapW = World.W * MapView.TS, mapH = World.H * MapView.TS;
        cam.Position = new Vector2(Mathf.Clamp(cam.Position.X, 0, mapW + 400 / cam.Zoom.X), Mathf.Clamp(cam.Position.Y, 0, mapH));
    }

    void Zoom(float factor)
    {
        var mouse = map.GetGlobalMousePosition();
        float old = cam.Zoom.X;
        float z = Mathf.Clamp(old * factor, FitZoom() * 0.8f, 8f);
        cam.Zoom = new Vector2(z, z);
        cam.Position = mouse - (mouse - cam.Position) * (old / z);
    }

    // ---------------------------------------------------------------- controls used by the HUD

    public void SetSpeed(float value)
    {
        speed = value;
        hud.SyncSpeed(speed);
    }

    public void PauseForModal(bool open)
    {
        if (open) { speedBeforeModal = speed; SetSpeed(0); }
        else SetSpeed(speedBeforeModal);
    }

    public void ToggleBattleSlowMo()
    {
        BattleSlowMo = !BattleSlowMo;
        hud.Refresh();
    }

    /// <summary>
    /// War music while a battle is on screen or the selected nation is at war (and for a while after);
    /// otherwise the peace theme of the age the world has reached.
    /// </summary>
    void UpdateMusic()
    {
        double now = Time.GetTicksMsec() / 1000.0;
        bool war = InBattleSlowMo || (Selected >= 0 && Selected < World.Nations.Count && World.WarsOf(World.Nations[Selected]) > 0);
        if (war) warMusicUntil = now + 12;
        int age = 0;
        foreach (var n in World.Nations) if (n.Alive && n.Era > age) age = n.Era;
        music.SetMood(now < warMusicUntil ? Music.Mood.War : age >= 4 ? Music.Mood.PeaceModern : Music.Mood.PeaceAncient);
    }

    /// <summary>True when a tile is on screen and the camera is close enough to see soldiers.</summary>
    bool WatchingFight(int x, int y)
    {
        if (cam.Zoom.X * MapView.TS < 8) return false; // from far away the whole map would always be slowed
        var half = GetViewport().GetVisibleRect().Size / 2 / cam.Zoom.X;
        var view = new Rect2(cam.GetScreenCenterPosition() - half, half * 2);
        return view.HasPoint(new Vector2((x + 0.5f) * MapView.TS, (y + 0.5f) * MapView.TS));
    }

    public void ToggleMusic()
    {
        MusicOn = !MusicOn;
        music.SetEnabled(MusicOn);
        hud.Refresh();
    }

    public void ToggleSound()
    {
        audio.SetEnabled(!audio.Enabled);
        hud.Refresh();
    }

    public void Select(int nation)
    {
        Selected = nation;
        map.Selected = nation;
        hud.Refresh();
    }

    /// <summary>The city whose tab is open, or −1.</summary>
    public int SelectedCity { get; private set; } = -1;
    /// <summary>The soldier whose tab is open; it stays readable after it falls.</summary>
    public Chronicle.Sim.Entities.Soldier? SelectedSoldier { get; private set; }

    /// <summary>The villager whose tab is open; it stays readable after they die.</summary>
    public Chronicle.Sim.Entities.Agent? SelectedPerson { get; private set; }

    /// <summary>Whether the next new world is lived in by individual people.</summary>
    public bool PeopleMode => options.Agents;

    public void TogglePeopleMode() => options = new Chronicle.Sim.Entities.WorldOptions(Agents: !options.Agents);

    /// <summary>The villager nearest the mouse, like <see cref="SoldierUnderMouse"/>; soldiers are found by that instead.</summary>
    Chronicle.Sim.Entities.Agent? PersonUnderMouse()
    {
        if (!World.Options.Agents || cam.Zoom.X * MapView.TS < 8) return null;
        var p = map.GetLocalMousePosition() / MapView.TS;
        Chronicle.Sim.Entities.Agent? best = null;
        float bd = 0.4f * 0.4f;
        foreach (var a in World.Agents)
        {
            if (a.Dead || a.Doing == Chronicle.Sim.Entities.Doing.War) continue;
            float dx = a.X - p.X, dy = a.Y - 0.25f - p.Y, d = dx * dx + dy * dy;
            if (d < bd) { bd = d; best = a; }
        }
        return best;
    }

    /// <summary>The soldier nearest the mouse, if one stands within half a tile and the camera is close enough to see them.</summary>
    Chronicle.Sim.Entities.Soldier? SoldierUnderMouse()
    {
        if (cam.Zoom.X * MapView.TS < 8) return null;
        var p = map.GetLocalMousePosition() / MapView.TS;
        Chronicle.Sim.Entities.Soldier? best = null;
        float bd = 0.45f * 0.45f;
        foreach (var s in World.Soldiers)
        {
            // Figures stand on their feet: aim a little above the foot point.
            float dx = s.X - p.X, dy = s.Y - 0.25f - p.Y, d = dx * dx + dy * dy;
            if (!s.Dead && d < bd) { bd = d; best = s; }
        }
        return best;
    }

    /// <summary>Inspect click: a soldier first, then a city (its tile or the tile it is drawn over), then the land's nation.</summary>
    void Inspect(int x, int y)
    {
        SelectedPerson = null;
        units.Selected = null;
        if (SoldierUnderMouse() is { } s)
        {
            SelectedSoldier = s;
            SelectedCity = -1;
            map.SelectedSoldier = s;
            hud.ShowTab("unit");
            Select(s.Nation);
            return;
        }
        SelectedSoldier = null;
        map.SelectedSoldier = null;
        if (PersonUnderMouse() is { } person)
        {
            SelectedPerson = person;
            units.Selected = person;
            SelectedCity = -1;
            hud.ShowTab("person");
            Select(person.Nation);
            return;
        }
        var city = World.CityAt[World.Idx(x, y)] >= 0 ? World.CityById(World.CityAt[World.Idx(x, y)])
            : World.InBounds(x, y + 1) && World.CityAt[World.Idx(x, y + 1)] >= 0 ? World.CityById(World.CityAt[World.Idx(x, y + 1)]) : null;
        if (city != null)
        {
            SelectedCity = city.Id;
            hud.ShowTab("city");
            Select(city.Nation);
            return;
        }
        SelectedCity = -1;
        hud.LeaveDetailTabs();
        Select(World.Owner[World.Idx(x, y)]);
    }

    public void CancelPending()
    {
        pendingFirst = null;
        map.Selected = Selected;
    }

    /// <summary>The world as it stands, loaded in an instant; the replayable save beside it is the fallback.</summary>
    static string StatePath => SavePath + ".state";

    public string Save()
    {
        using (var f = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write))
        {
            if (f == null) return "저장하지 못했습니다: " + FileAccess.GetOpenError();
            f.StoreString(SaveGame.From(World).ToJson());
        }
        var state = new MemoryStream();
        WorldState.Write(World, state);
        using (var f = FileAccess.Open(StatePath, FileAccess.ModeFlags.Write))
            f?.StoreBuffer(state.ToArray());
        return $"{World.Year}년 세계를 저장했습니다.";
    }

    public string Load()
    {
        if (!FileAccess.FileExists(SavePath) && !FileAccess.FileExists(StatePath)) return "저장된 세계가 없습니다.";
        string? why = null;
        if (FileAccess.FileExists(StatePath))
        {
            try
            {
                Attach(WorldState.Read(data, new MemoryStream(FileAccess.GetFileAsBytes(StatePath))));
                loadedState = true;
                return $"{World.Year}년 세계를 불러왔습니다.";
            }
            catch (Exception e) { why = e.Message; } // from an older build: fall back to replaying the history
        }
        try
        {
            Attach(SaveGame.FromJson(FileAccess.GetFileAsString(SavePath)).Load(data));
            return $"{World.Year}년 세계를 불러왔습니다.";
        }
        catch (Exception e)
        {
            return "불러오지 못했습니다: " + (why ?? e.Message);
        }
    }

    // ---------------------------------------------------------------- frame

    public override void _Process(double delta)
    {
        if (World == null) return; // quitting straight after --export-music
        // Slow to a crawl while a battle or siege is on screen, then ease back up when it is over.
        float target = InBattleSlowMo ? BattleSpeed : speed;
        effectiveSpeed = speed <= 0 ? 0 : Mathf.Lerp(effectiveSpeed, target, 1 - Mathf.Exp(-(float)delta * (target < effectiveSpeed ? 8 : 2)));
        if (speed > 0)
        {
            // One step is a combat round: 12 months a second at 1×, each split into rounds so fights play out smoothly.
            accumulator += delta * 12 * World.RoundsPerMonth * effectiveSpeed / (World.Options.Agents ? AgentYearSeconds : 1);
            int steps = 0;
            while (accumulator >= 1 && steps < 240 * World.RoundsPerMonth)
            {
                World.StepRound();
                accumulator -= 1;
                steps++;
            }
        }
        AfterTicks();

        // Towns are repainted every couple of years (every year at normal speed) and after terrain edits.
        if (World.BuildingsVersion != lastBuildings) { lastBuildings = World.BuildingsVersion; decorDirty = true; }
        if (decorDirty || World.Year - lastDecorYear >= (speed > 3 ? 2 : 1))
        {
            map.RefreshDecor();
            lastDecorYear = World.Year;
            decorDirty = false;
        }

        units.Advance(delta * effectiveSpeed);
        hud.ShowSlowMo(InBattleSlowMo);
        weather.Advance(delta, speed > 0);
        map.SetSeason(weather.Spring, weather.Autumn, weather.Snow, weather.Wet);
        UpdateMusic();
        battles.Advance(delta);
        syncTimer += delta;
        if (speed > 0 && syncTimer > 0.5) { units.Sync(); syncTimer = 0; }

        ClampCamera();
        // An earthquake shakes the view for a moment, settling as it ends.
        double shakeLeft = shakeUntil - Time.GetTicksMsec() / 1000.0;
        cam.Offset = shakeLeft > 0
            ? new Vector2((float)(System.Random.Shared.NextDouble() - 0.5), (float)(System.Random.Shared.NextDouble() - 0.5)) * MapView.TS * 0.6f * (float)Math.Min(1, shakeLeft)
            : Vector2.Zero;
        // People are smaller than one screen pixel per sprite pixel when zoomed out: filter smoothly there, crisply up close.
        var peopleFilter = cam.Zoom.X * MapView.TS < 16 ? CanvasItem.TextureFilterEnum.LinearWithMipmaps : CanvasItem.TextureFilterEnum.Nearest;
        // Zoomed in, the HD people, buildings and ships are still drawn smaller than their sheets: mipmaps keep them from
        // shimmering, while the small generated sprites, drawn larger, stay crisp.
        var artFilter = peopleFilter == CanvasItem.TextureFilterEnum.Nearest ? CanvasItem.TextureFilterEnum.NearestWithMipmaps : peopleFilter;
        units.TextureFilter = artFilter;
        battles.TextureFilter = artFilter;
        map.TextureFilter = artFilter; // buildings and armies; the ground sprites keep their own nearest filter
        map.Frac = speed > 0 ? (float)Math.Clamp(accumulator, 0, 1) : 1f;
        map.QueueRedraw();
        units.QueueRedraw();
        battles.QueueRedraw();
        labels.QueueRedraw();

        panelTimer += delta;
        if (panelTimer > 0.45) { hud.Refresh(); panelTimer = 0; }

        if (shotFrames >= 0 && ++shotFrames == shotAt)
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
            decorDirty = true;
        }
        if (World.TerritoryDirty || World.Year != lastYear)
        {
            map.RefreshTerritory();
            World.TerritoryDirty = false;
            lastYear = World.Year;
        }
        foreach (var cue in World.Cues)
        {
            if (cue.Kind == Chronicle.Sim.Chronicle.CueKind.Quake)
            {
                shakeUntil = Time.GetTicksMsec() / 1000.0 + 1.4;
                foreach (var c in World.Cities.Where(c => Math.Abs(c.X - cue.X) <= 4 && Math.Abs(c.Y - cue.Y) <= 4))
                    map.AddRing(c.X, c.Y, 2.2f, new Color(0.8f, 0.65f, 0.45f));
                audio.Play("earth", -6, 0.2);
            }
            if (cue.Kind == Chronicle.Sim.Chronicle.CueKind.Lightning) audio.Play("clash", -4, 0.1);
            if (cue.Kind is Chronicle.Sim.Chronicle.CueKind.Battle or Chronicle.Sim.Chronicle.CueKind.Siege or Chronicle.Sim.Chronicle.CueKind.Death && WatchingFight(cue.X, cue.Y))
                fightSeenUntil = Time.GetTicksMsec() / 1000.0 + 1.5;
            map.AddCue(cue);
            units.OnCue(cue);
            battles.OnCue(cue);
            audio.OnCue(cue);
        }
        World.Cues.Clear();
    }

    // ---------------------------------------------------------------- input

    static GodPower? PowerFor(Tool tool) => tool switch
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
        Tool.NewTribe => GodPower.NewTribe,
        Tool.RaiseLand => GodPower.RaiseLand,
        Tool.LowerLand => GodPower.LowerLand,
        Tool.PlantForest => GodPower.PlantForest,
        Tool.Summon => GodPower.Summon,
        Tool.Hero => GodPower.Hero,
        Tool.Smite => GodPower.Smite,
        Tool.Revolt => GodPower.Revolt,
        Tool.Quake => GodPower.Quake,
        _ => null,
    };

    bool BrushSelected => PowerFor(Tool) is { } p && World.IsBrush(p);

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventKey { Pressed: true, Echo: false } key:
                if (key.Keycode == Key.Space) SetSpeed(speed == 0 ? 1 : 0);
                else if (key.Keycode == Key.Key1) SetSpeed(0.25f);
                else if (key.Keycode == Key.Key2) SetSpeed(1);
                else if (key.Keycode == Key.Key3) SetSpeed(3);
                else if (key.Keycode == Key.Key4) SetSpeed(10);
                else if (key.Keycode == Key.Home) ShowWholeMap();
                else if (key.Keycode == Key.Escape) { hud.CloseHistory(); hud.CloseHelp(); CancelPending(); }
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
                    if (button.ButtonIndex == MouseButton.Left && BrushSelected)
                    {
                        painting = true;
                        lastBrushTile = null;
                        PaintAt(TileUnderMouse());
                    }
                }
                else if (dragging)
                {
                    dragging = false;
                    painting = false;
                    if (!dragMoved && button.ButtonIndex == MouseButton.Left && !BrushSelected && TileUnderMouse() is { } t) Click(t.X, t.Y);
                }
                break;

            case InputEventMouseMotion motion:
                if (dragging)
                {
                    if (motion.Position.DistanceTo(dragStart) > 5) dragMoved = true;
                    // Left-drag paints with a brush and pans with any other tool; right-drag always pans.
                    if (painting) PaintAt(TileUnderMouse());
                    else if (dragMoved) cam.Position -= motion.Relative / cam.Zoom.X;
                }
                UpdateHover(motion.Position);
                break;
        }
    }

    Vector2I? TileUnderMouse()
    {
        var p = map.GetLocalMousePosition() / MapView.TS;
        int x = (int)Math.Floor(p.X), y = (int)Math.Floor(p.Y);
        return World.InBounds(x, y) ? new Vector2I(x, y) : null;
    }

    void PaintAt(Vector2I? tile)
    {
        if (tile is not { } t || t == lastBrushTile || PowerFor(Tool) is not { } power) return;
        lastBrushTile = t;
        var result = World.Apply(power, t.X, t.Y);
        if (result.Ok) { audio.Play("earth", -14, 0.12); AfterTicks(); }
    }

    void Click(int x, int y)
    {
        int owner = World.Owner[World.Idx(x, y)];
        if (PowerFor(Tool) is not { } power)
        {
            Inspect(x, y);
            return;
        }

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
                audio.Play("click", -12);
                return;
            }
            first = pendingFirst;
            CancelPending();
            result = World.Apply(power, first.Value.X, first.Value.Y, 0, x, y);
        }
        else result = World.Apply(power, x, y, PlaceRace);

        if (!result.Ok) { hud.Flash(result.Message); return; }
        var (radius, color, sound) = power switch
        {
            GodPower.Bless => (7f, new Color("9fd46a"), "bless"),
            GodPower.Famine => (7f, new Color("c99a3a"), "dark"),
            GodPower.Plague => (14f, new Color("9b6fc0"), "dark"),
            GodPower.Inspire => (5f, new Color("7fc4e8"), "bless"),
            GodPower.Discord or GodPower.BreakAlliance => (6f, new Color("e0603f"), "dark"),
            GodPower.War => (6f, new Color("e0603f"), "horn"),
            GodPower.Peace or GodPower.Truce => (6f, Palette.Fg, "chime"),
            GodPower.Ally => (6f, Palette.Accent, "chime"),
            _ => (4f, Palette.Accent, "bless"),
        };
        audio.Play(sound, -6, 0);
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
        map.BrushAt = BrushSelected ? t : null;
        if (t is not { } tile) { hud.HideTip(); return; }
        int i = World.Idx(tile.X, tile.Y);
        var lines = new List<string>();
        string res = World.Res[i] != 0 ? $" · {World.Data.Resources[World.Res[i]].Name} 광맥" : "";
        lines.Add(World.Data.Terrain[World.Terr[i]].Name + (World.IsRiver(i) ? " · 강 (비옥한 강가)" : "") + res);
        foreach (var r in World.Ruins)
            if (Math.Abs(r.X - tile.X) <= 0 && Math.Abs(r.Y - tile.Y) <= 0)
                lines.Add($"{r.Name}의 폐허 · {r.Year}년 {(r.By.Length > 0 ? $"{r.By}에게 불탔다" : "버려졌다")}");
        if (World.Owner[i] >= 0)
        {
            var owner = World.Nations[World.Owner[i]];
            lines.Add(World.NameOf(owner) + " 영토" + (World.AllianceOf(owner) is { } al ? $" · {al.Name}" : ""));
        }
        if (World.CityAt[i] >= 0 && World.CityById(World.CityAt[i]) is { } c)
        {
            var n = World.Nations[c.Nation];
            lines.Add($"{(n.Capital == c.Id ? "수도" : "도시")} {c.Name} · 인구 {c.Pop * World.PopScale:N0} / {c.Cap * World.PopScale:N0}");
            if (c.Structures.Count > 0)
                lines.Add("건물: " + string.Join(", ", c.Structures.Select(st => Chronicle.Sim.World.StructureInfo(st.Kind).Name)));
            if (c.Garrison >= 0)
                lines.Add($"수비대 {LabelLayer.Soldiers(c.Garrison)} / {LabelLayer.Soldiers(World.GarrisonCap(c))}" +
                          (World.Tick - c.SiegeTick <= 2 ? " · 포위됨: 수비대가 모두 쓰러지면 함락" : ""));
        }
        foreach (var city in World.Cities)
            foreach (var st in city.Structures)
                if (st.Kind != Chronicle.Sim.Entities.StructureKind.Walls && st.X == tile.X && st.Y == tile.Y)
                {
                    var (name, effect) = Chronicle.Sim.World.StructureInfo(st.Kind);
                    lines.Add($"{name} ({city.Name}, {st.Built}년) · {effect}");
                }
        foreach (var a in World.Armies)
        {
            if (a.Dead || a.X != tile.X || a.Y != tile.Y) continue;
            string doing = a.State switch
            {
                Chronicle.Sim.Entities.ArmyState.Siege => $"{World.CityById(a.Target)?.Name} 공성 중",
                Chronicle.Sim.Entities.ArmyState.Retreat => $"패배 후 {World.CityById(a.Home)?.Name}(으)로 퇴각 중",
                Chronicle.Sim.Entities.ArmyState.Return => $"{World.CityById(a.Home)?.Name}(으)로 귀환 중",
                Chronicle.Sim.Entities.ArmyState.Muster => $"{World.NameOf(World.Nations[a.Enemy])} 국경에 집결 중 · 선전포고를 기다린다",
                Chronicle.Sim.Entities.ArmyState.Defend => $"목표가 된 {World.CityById(a.Target)?.Name} 앞을 지키는 중",
                _ => $"{World.NameOf(World.Nations[a.Enemy])}의 {World.CityById(a.Target)?.Name}(으)로 행군 중",
            };
            lines.Add($"{World.NameOf(World.Nations[a.Nation])} 군대 · {LabelLayer.Soldiers(a.Str)}");
            lines.Add(doing);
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
