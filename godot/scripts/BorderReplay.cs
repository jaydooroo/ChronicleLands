using System.Text;
using Chronicle.Sim;
using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Entities;
using Godot;

namespace ChronicleLands;

/// <summary>
/// "국경의 역사": the map redrawn from the border snapshots taken every five years. A slider scrubs through time,
/// a play button animates it, and beside the map the leading nations of that year and the great events of those
/// five years are listed.
/// </summary>
public partial class BorderReplay : Window
{
    const int Px = 4; // image pixels per tile

    public Hud Hud { get; set; } = null!;
    World world = null!;
    TextureRect view = null!;
    HSlider slider = null!;
    Button play = null!;
    Label yearLabel = null!;
    RichTextLabel info = null!;
    Image image = null!;
    ImageTexture texture = null!;
    bool playing;
    double clock;

    public override void _Ready()
    {
        Title = "국경의 역사";
        Size = new Vector2I(1180, 640);
        Visible = false;
        Transient = true;
        Exclusive = true;
        WrapControls = false;

        var margin = new MarginContainer();
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 14);
        AddChild(margin);
        var split = new HBoxContainer();
        split.AddThemeConstantOverride("separation", 14);
        margin.AddChild(split);

        var left = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        left.AddThemeConstantOverride("separation", 8);
        split.AddChild(left);
        image = Image.CreateEmpty(World.W * Px, World.H * Px, false, Image.Format.Rgb8);
        texture = ImageTexture.CreateFromImage(image);
        view = new TextureRect
        {
            Texture = texture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest, SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(720, 440),
        };
        left.AddChild(view);

        var controls = new HBoxContainer();
        controls.AddThemeConstantOverride("separation", 10);
        left.AddChild(controls);
        play = new Button { Text = "▶ 재생", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(84, 0) };
        play.Pressed += TogglePlay;
        controls.AddChild(play);
        slider = new HSlider { MinValue = 0, Step = 1, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        slider.ValueChanged += _ => Render();
        controls.AddChild(slider);
        yearLabel = new Label { CustomMinimumSize = new Vector2(80, 0) };
        yearLabel.AddThemeFontSizeOverride("font_size", 20);
        controls.AddChild(yearLabel);

        info = new RichTextLabel { BbcodeEnabled = true, CustomMinimumSize = new Vector2(380, 0), SizeFlagsVertical = Control.SizeFlags.ExpandFill, ScrollFollowing = false };
        info.AddThemeFontSizeOverride("normal_font_size", 13);
        info.AddThemeFontSizeOverride("bold_font_size", 14);
        split.AddChild(info);

        CloseRequested += Close;
    }

    /// <summary>Opens on the first snapshot and plays, or holds on snapshot <paramref name="at"/> if one is given.</summary>
    public void Open(World w, int at = -1)
    {
        world = w;
        slider.MaxValue = Math.Max(0, w.BorderHistory.Count - 1);
        slider.SetValueNoSignal(at >= 0 ? Math.Min(at, slider.MaxValue) : 0);
        playing = at < 0; // from the beginning, playing straight away
        play.Text = playing ? "⏸ 정지" : "▶ 재생";
        clock = 0;
        Render();
        PopupCentered();
    }

    public void Close()
    {
        if (!Visible) return;
        playing = false;
        Hide();
        Hud.Main.PauseForModal(false);
    }

    void TogglePlay()
    {
        if (!playing && slider.Value >= slider.MaxValue) slider.SetValueNoSignal(0);
        playing = !playing;
        play.Text = playing ? "⏸ 정지" : "▶ 재생";
    }

    public override void _Process(double delta)
    {
        if (!Visible || !playing || world == null) return;
        clock += delta;
        if (clock < 0.22) return; // about four and a half frames a second: a century in five seconds
        clock = 0;
        if (slider.Value >= slider.MaxValue) { playing = false; play.Text = "▶ 재생"; return; }
        slider.Value += 1;
    }

    void Render()
    {
        if (world == null || world.BorderHistory.Count == 0) return;
        var snap = world.BorderHistory[(int)Math.Clamp(slider.Value, 0, world.BorderHistory.Count - 1)];
        yearLabel.Text = $"{snap.Year}년";

        // Land in its terrain colour washed with the owner's colour, darker along every border; cities as dots.
        for (int y = 0; y < World.H; y++)
            for (int x = 0; x < World.W; x++)
            {
                int i = World.Idx(x, y), o = snap.Owner[i];
                var c = Palette.Terrain(world, i);
                if (world.Terr[i] <= (int)Chronicle.Sim.Core.Terrain.Shallow) c = c.Darkened(0.15f);
                else if (o < 0) c = c.Darkened(0.25f);
                else
                {
                    c = c.Lerp(Palette.Of(world.Nations[o]), 0.62f);
                    bool edge = (x > 0 && snap.Owner[i - 1] != o) || (x < World.W - 1 && snap.Owner[i + 1] != o)
                             || (y > 0 && snap.Owner[i - World.W] != o) || (y < World.H - 1 && snap.Owner[i + World.W] != o);
                    if (edge) c = c.Darkened(0.35f);
                }
                image.FillRect(new Rect2I(x * Px, y * Px, Px, Px), c);
            }
        for (int k = 0; k < snap.CityTiles.Length; k++)
        {
            int t = snap.CityTiles[k], x = t % World.W, y = t / World.W;
            if (snap.Capitals[k])
            {
                image.FillRect(new Rect2I(x * Px - 1, y * Px - 1, Px + 2, Px + 2), new Color("1b1712"));
                image.FillRect(new Rect2I(x * Px, y * Px, Px, Px), new Color("ffe596"));
            }
            else image.FillRect(new Rect2I(x * Px + 1, y * Px + 1, Px - 2, Px - 2), new Color("f1ecdf"));
        }
        texture.Update(image);

        // The leading nations of that year, and what happened over those five years.
        var tiles = new Dictionary<int, int>();
        foreach (short o in snap.Owner) if (o >= 0) tiles[o] = tiles.GetValueOrDefault(o) + 1;
        var cities = new Dictionary<int, int>();
        foreach (int n in snap.CityNations) cities[n] = cities.GetValueOrDefault(n) + 1;
        var sb = new StringBuilder();
        sb.AppendLine($"[font_size=20][b]{snap.Year}년의 세계[/b][/font_size]");
        sb.AppendLine($"[color=#{Palette.Hex(Palette.Muted)}]나라 {tiles.Count}곳 · 도시 {snap.CityTiles.Length}곳 · 노란 점은 수도[/color]\n");
        foreach (var (id, count) in tiles.OrderByDescending(kv => kv.Value).Take(8))
        {
            var n = world.Nations[id];
            sb.AppendLine($"[color=#{Palette.Hex(Palette.Of(n))}]■[/color] [b]{Escape(world.NameOf(n))}[/b] [color=#{Palette.Hex(Palette.Muted)}]· {world.RaceOf(n).Name} · 도시 {cities.GetValueOrDefault(id)} · 영토 {count}칸{(n.Alive ? "" : $" · {n.FallYear}년 멸망")}[/color]");
        }
        int from = snap.Year - 5;
        var events = world.History.Where(e => e.Year > from && e.Year <= snap.Year && e.Importance >= 2).Take(12).ToList();
        sb.AppendLine($"\n[b]{Math.Max(1, from + 1)}~{snap.Year}년에 일어난 일[/b]");
        if (events.Count == 0) sb.AppendLine($"[color=#{Palette.Hex(Palette.Muted)}]큰일 없이 조용한 시절이었다.[/color]");
        foreach (var e in events) sb.AppendLine($"[color=#{Palette.Hex(Palette.Muted)}]{e.Year}년[/color] {EventText.Format(e)}");
        info.Text = sb.ToString();
    }

    static string Escape(string s) => s.Replace("[", "[lb]");
}
