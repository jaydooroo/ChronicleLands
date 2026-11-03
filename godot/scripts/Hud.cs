using System.Text;
using Chronicle.Sim;
using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Entities;
using Godot;

namespace ChronicleLands;

public enum Tool { Inspect, Bless, Famine, Plague, Inspire, Discord, Peace, War, Truce, Ally, BreakAlliance, NewTribe, RaiseLand, LowerLand, PlantForest, Summon, Hero, Smite, Revolt, Quake }

/// <summary>Top bar, nation panel, chronicle, god-power toolbar and the "history so far" window, all built in code.</summary>
public partial class Hud : Control
{
    static readonly (Tool tool, string label, string color, string hint)[] Tools =
    [
        (Tool.Inspect, "살펴보기", "e8e2d2", "끌어서 이동, 휠로 확대. 작은 사람은 농부, 수레는 상인, 깃발 든 무리는 군대입니다."),
        (Tool.Bless, "풍요", "9fd46a", "클릭한 곳 주변 도시의 식량 한도가 25년 동안 크게 오릅니다."),
        (Tool.Famine, "기근", "c99a3a", "클릭한 곳 주변 도시의 인구가 줄고 6년 동안 식량이 부족해집니다."),
        (Tool.Plague, "역병", "9b6fc0", "클릭한 도시에서 역병이 시작되어 주변으로 번집니다."),
        (Tool.Inspire, "영감", "7fc4e8", "클릭한 국가에 현자가 태어나 연구가 크게 앞당겨집니다."),
        (Tool.Discord, "불화", "e0603f", "클릭한 국가와 이웃들의 관계가 크게 악화됩니다."),
        (Tool.Peace, "평화", "e8e2d2", "클릭한 국가의 모든 전쟁을 끝내고 이웃과의 관계를 개선합니다."),
        (Tool.War, "전쟁", "e0603f", "공격할 국가를 클릭한 뒤 상대 국가를 클릭하면 전쟁이 시작됩니다. 동맹국이 참전할 수 있습니다."),
        (Tool.Truce, "휴전", "e8e2d2", "전쟁 중인 두 국가를 차례로 클릭하면 그 전쟁과 동맹 참전이 함께 끝납니다."),
        (Tool.Ally, "동맹", "d4a84a", "두 국가를 차례로 클릭하면 동맹을 맺거나 한쪽 동맹에 합류시킵니다."),
        (Tool.BreakAlliance, "동맹 파기", "e0603f", "클릭한 국가가 동맹에서 탈퇴합니다. 옛 동맹국과의 관계가 나빠집니다."),
        (Tool.NewTribe, "부족 창조", "d4a84a", "종족을 고른 뒤 비어 있는 땅을 클릭하면 새 부족이 나타납니다."),
        (Tool.RaiseLand, "땅 올리기", "9fd46a", "끌면서 칠하세요. 바다는 해안으로, 평지는 구릉과 산으로 솟아오릅니다. 도시는 건드리지 않습니다."),
        (Tool.LowerLand, "땅 낮추기", "7fc4e8", "끌면서 칠하세요. 산은 낮아지고 해안은 바다가 됩니다. 물에 잠긴 땅은 주인을 잃습니다."),
        (Tool.PlantForest, "숲 심기", "5b9a42", "끌면서 칠하세요. 초원, 해안, 사막, 툰드라에 숲이 자랍니다. 실반이 좋아합니다."),
        (Tool.Summon, "군대 소환", "7fc4e8", "국가의 땅을 클릭하면 가장 가까운 도시에 군대가 내려옵니다. 전쟁 중이면 바로 출정하고, 평화로울 땐 수비대가 가득 찹니다."),
        (Tool.Hero, "영웅 강림", "f3d36b", "국가의 땅을 클릭하면 가장 가까운 장군 없는 군대에 영웅이 내려와 지휘하고, 병사들의 체력이 넘칩니다."),
        (Tool.Smite, "번개", "fff3c4", "클릭한 곳에 번개가 떨어져 주변 병사가 모두 쓰러집니다. 도시에 떨어지면 불이 납니다."),
        (Tool.Revolt, "반란 선동", "e0603f", "도시를 클릭하면 그 도시와 주변 도시들이 독립을 선언하고 독립 전쟁이 시작됩니다. 수도는 반란하지 않습니다."),
        (Tool.Quake, "지진", "c99a3a", "클릭한 곳 주변 도시의 성벽과 건물이 무너지고, 인구와 수비대가 줄어듭니다."),
    ];

    static readonly Tool[] LandTools = [Tool.Inspect, Tool.RaiseLand, Tool.LowerLand, Tool.PlantForest];
    static readonly Tool[] HandTools = [Tool.Summon, Tool.Hero, Tool.Smite, Tool.Revolt, Tool.Quake];
    static readonly Tool[] PowerTools = [Tool.Bless, Tool.Famine, Tool.Plague, Tool.Inspire, Tool.Discord, Tool.Peace, Tool.War, Tool.Truce, Tool.Ally, Tool.BreakAlliance, Tool.NewTribe];

    public Main Main { get; set; } = null!;
    public Font UiFont { get; private set; } = null!;
    public bool Modal => historyWindow.Visible || helpWindow.Visible || borderWindow.Visible;
    BorderReplay borderWindow = null!;

    World world = null!;
    Label yearLabel = null!, hint = null!, tipLabel = null!;
    PanelContainer tipBox = null!;
    RichTextLabel detail = null!, nations = null!, chronicle = null!, historyText = null!;
    Button tabNow = null!, tabHistory = null!, tabTech = null!, tabCity = null!, tabUnit = null!, tabPerson = null!, soundButton = null!, slowButton = null!, musicButton = null!, peopleButton = null!;
    Label slowLabel = null!, skyLabel = null!;
    readonly List<Button> speedButtons = [], toolButtons = [];
    OptionButton raceSelect = null!;
    Window historyWindow = null!, helpWindow = null!;
    string detailTab = "now";
    double flashUntil;

    public override void _Ready()
    {
        // Under a CanvasLayer there is no parent Control to size against, so take the viewport's size explicitly.
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Size = GetViewportRect().Size;
        GetViewport().SizeChanged += () => Size = GetViewportRect().Size;
        MouseFilter = MouseFilterEnum.Ignore;
        UiFont = new SystemFont { FontNames = ["Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "sans-serif"] };
        Theme = MakeTheme(UiFont);
        BuildTopBar();
        BuildSidePanel();
        BuildToolbar();
        BuildTooltip();
        BuildHistoryWindow();
        BuildHelpWindow();
    }

    const string HelpText =
        "[font_size=22][b]이 세계는 어떻게 돌아가나요?[/b][/font_size]\n\n" +
        "[b]1년 = 12개월.[/b] 1× 속도에서 1초가 1년, ¼×에서는 4초가 1년입니다. 군대는 매달, 경제·연구·외교는 매년 움직입니다.\n\n" +
        "[b]계절과 날씨[/b]: 봄엔 들판이 짙푸르고, 가을엔 숲이 물들고, 겨울엔 북쪽부터 눈이 덮입니다. 비, 눈, 낙엽, 폭풍우가 계절에 맞게 지나갑니다. 계절은 약 48초에 한 바퀴 도는 분위기 연출이라 역사에는 영향이 없습니다.\n\n" +
        "[font_size=17][b]군대와 전쟁[/b][/font_size]\n" +
        "• [b]상비군[/b]: 평소에도 군대가 보입니다. 도시마다 창병이 지키고(수도 3명, 국경 도시 2명), 수도 옆에서는 병사들이 줄 맞춰 [b]훈련[/b]하며, 국경 도시의 [b]순찰대[/b]가 국경선을 따라 걷습니다. 사이가 나쁜 이웃과 맞닿은 국경에는 순찰대가 더 많습니다. 강한 나라일수록 훈련대와 순찰대가 큽니다.\n" +
        "• [b]출정[/b]: 집결이나 전쟁이 시작되면 순찰대가 자기 나라 군대로 걸어가 합류하고, 훈련장도 절반으로 줄어듭니다. 전쟁이 끝나면 다시 순찰과 훈련으로 돌아갑니다.\n" +
        "• [b]집결[/b]: 전쟁은 갑자기 터지지 않습니다. 침략국은 먼저 국경 도시에 군대를 모읍니다(노란 [b]집결[/b] 깃발). 1~2년 뒤에도 사이가 나쁘고 힘이 앞서면 선전포고하고, 형세가 바뀌면 군대를 물립니다. 신의 [b]평화[/b]로 집결을 풀 수 있습니다.\n" +
        "• [b]전쟁 목표[/b]: 선전포고와 함께 노리는 도시 1~2곳이 정해집니다. 지도에서 [b]빨간 고리[/b]가 깜빡이는 도시입니다. 공격군은 목표로 행군하고, 방어군은 목표 앞을 지킵니다(파란 [b]방어[/b] 깃발, 방어 시 전투력 +25%).\n" +
        "• [b]전투[/b]: 군대는 병사 하나하나로 이루어져 있습니다. 적과 마주치면 병사마다 가장 가까운 적을 골라 달려들어 싸우고, 체력(머리 위 막대)이 다한 병사는 쓰러집니다. 병사의 절반 이상을 잃은 군대는 [b]흰 깃발을 내리고 퇴각[/b]합니다(회색 점선). 지형과 자기 영토, 방어 자세가 유리함을 줍니다.\n" +
        "• [b]공성[/b]: 도시마다 [b]수비대[/b]가 있습니다(인구·시대·수도일수록 많음, 평화 시 천천히 다시 채워짐). 적이 도시에 닿으면 수비대가 성벽에 나와 맞서 싸우고, 도시 아래에 남은 수비대 수가 표시됩니다. [b]마지막 수비병이 쓰러지면 함락[/b]됩니다. 성벽 위 병사는 잘 죽지 않고, 산 위 도시(특히 바위족 요새)는 훨씬 단단합니다. 공격군이 너무 약해지면 포위를 풉니다.\n" +
        "• [b]바다[/b]: 군대는 [b]항구[/b]가 있는 나라만 바다를 건널 수 있습니다(얕은 바다는 4시대, 먼바다는 6시대부터). 바다에서는 병사들이 배에 올라 함대로 항해합니다. 군대는 군함(6시대부터는 증기선·빛나는 잎배·철갑선·철 갤리선)을, 상인과 개척민은 상선을 타고, 항구 앞바다에서는 고깃배가 그물을 내립니다. 배 모양은 종족마다 다릅니다.\n" +
        "• [b]약탈과 폐허[/b]: 함락된 도시는 한동안 불길과 연기에 휩싸입니다. 대이동 중인 엄니족 무리는 작은 도시를 불태워 [b]폐허[/b]로 만들기도 합니다. 폐허에서는 연기가 오르고, 누군가 그 자리에 새 도시를 세울 때까지 남아 있습니다.\n" +
        "• [b]베테랑[/b]: 적을 쓰러뜨린 병사는 계급이 오릅니다. 3명이면 [b]숙련병[/b](은빛 갈매기 하나), 8명이면 [b]정예병[/b](둘), 15명이면 [b]전설[/b](금별). 계급마다 공격력 +10%, 오를 때 체력이 회복됩니다. 살아서 귀환한 베테랑은 나라의 베테랑 명단에 남았다가 다음 전쟁에 다시 출정합니다.\n" +
        "• [b]전사[/b]: 쓰러진 병사는 잠시 누워 있다가 사라집니다. 전사자는 연대기의 전쟁 기록에 쌓입니다.\n" +
        "• [b]전쟁 점수[/b]: 승리한 전투, 함락, 목표를 오래 쥐고 있는 것이 점수를 올리고, 시간은 방어 측 편입니다. 국가 정보 창에서 점수 막대를 볼 수 있습니다.\n" +
        "• [b]조약[/b]: 점수가 한쪽으로 기울면 조약으로 끝납니다. 공격 측 승리는 [b]목표 도시 할양과 10년 조공[/b], 방어 측 승리는 [b]점령지 반환과 5년 배상[/b], 오래 교착되면 [b]현상 유지[/b]. 이후 20년 휴전과 15년 평화가 이어지고, 군대는 초록 점선을 따라 귀환합니다.\n" +
        "• [b]지형[/b]: 인간은 평지, 실반은 숲, 바위족은 산, 엄니족은 초원과 사막에서 더 강합니다.\n\n" +
        "[font_size=17][b]기술[/b][/font_size]\n" +
        "시대마다 종족 고유의 기술이 3개 있습니다. 나라는 기술을 하나씩 연구하고, [b]한 시대의 기술을 모두 익히면 그 시대에 들어섭니다[/b]. 위협받는 나라는 군사 기술을, 도시가 꽉 찬 나라는 성장 기술을, 나머지는 학문을 먼저 연구합니다. " +
        "기술마다 공격·병력·수비대·성벽·성장·인구 한도·연구 보너스가 쌓이고, 일부는 [b]건물을 지을 수 있게[/b] 하거나 [b]병사 장비를 바꿉니다[/b](머스킷, 수정 지팡이, 룬 갑주 등). 국가 정보의 [b]기술[/b] 탭에서 전체 트리를 볼 수 있습니다. 문명이 무너지면 그 시대의 기술을 잃습니다.\n\n" +
        "[font_size=17][b]건물[/b][/font_size]\n" +
        "도시는 자라면서 집과 밭 말고도 필요한 곳에 [b]전략 건물[/b]을 짓습니다. 적대적인 국경에는 성벽과 망루를 먼저, 수도에는 병영을, 광석이 있으면 광산을 짓습니다. " +
        "[b]성벽[/b] 수비병이 훨씬 잘 버팀 · [b]망루[/b] 국경에 서서 수비대와 방어를 높임 · [b]병영[/b] 수비대와 여기서 꾸린 군대 +20% · [b]대장간[/b] 나라 전체 병사 공격력 +15% · " +
        "[b]서고[/b] 연구 +30% · [b]시장[/b] 인구 한도 +12% · [b]광산[/b] 연구 +10% · [b]항구[/b] 해안 도시, 인구 한도 +8%, 바다 건너 출정과 식민지 개척. 함락된 도시는 절반의 확률로 성벽을 잃습니다. 건물에 마우스를 올리면 효과가 보입니다.\n\n" +
        "[font_size=17][b]동맹[/b][/font_size]\n" +
        "공동의 적이 있는 우호국끼리 동맹을 맺습니다. 동맹국은 서로 싸우지 않고, 자원과 기술을 나누며, 공격받으면 함께 참전합니다. 지도에서 수도를 잇는 점선이 동맹입니다.\n\n" +
        "[font_size=17][b]신의 개입[/b][/font_size]\n" +
        "아래 도구줄의 [b]대지[/b] 줄은 지형 붓(끌면서 칠하기), [b]신의 개입[/b] 줄은 국가에 거는 능력입니다. 전쟁·휴전·동맹은 두 나라를 차례로 클릭합니다.\n" +
        "[b]신의 손[/b] 줄은 전쟁에 직접 손대는 능력입니다. [b]군대 소환[/b](전쟁 중이면 출정, 평화 시엔 수비대 충원) · [b]영웅 강림[/b](장군 없는 군대에 영웅, 병사 체력 +30%) · [b]번개[/b](주변 병사 전멸, 도시엔 불) · [b]반란 선동[/b](그 도시 일대가 독립 전쟁) · [b]지진[/b](성벽·건물 붕괴, 인구·수비대 감소).\n\n" +
        "[font_size=17][b]조작[/b][/font_size]\n" +
        "[b]살펴보기[/b]: 확대한 상태에서 병사를 클릭하면 이름·체력·처치 수·소속 군대가, 도시를 클릭하면 인구·수비대·건물·도시의 역사가 오른쪽 창에 나옵니다. 땅을 클릭하면 그 나라를 봅니다.\n" +
        "끌기: 이동 · 휠: 확대 · 스페이스: 일시정지 · 전투 슬로: 확대해서 전투나 공성을 보고 있으면 저절로 아주 느려졌다가 끝나면 원래 속도로 돌아갑니다(위쪽 버튼으로 끄기) · 1/2/3/4: 속도(¼×·1×·3×·10×). ¼×로 두면 전투와 공성을 자세히 볼 수 있습니다 · Home: 전체 지도 · Esc: 선택 취소";

    void BuildHelpWindow()
    {
        helpWindow = new Window { Title = "도움말", Visible = false, Size = new Vector2I(780, 720), Transient = true, Exclusive = true, WrapControls = false };
        helpWindow.CloseRequested += CloseHelp;
        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 22);
        var text = MakeRich(0, true);
        text.AddThemeFontSizeOverride("normal_font_size", 14);
        text.AddThemeFontSizeOverride("bold_font_size", 14);
        text.Text = HelpText;
        margin.AddChild(text);
        helpWindow.AddChild(margin);
        AddChild(helpWindow);
    }

    public void OpenHelp()
    {
        Main.PauseForModal(true);
        helpWindow.PopupCentered();
    }

    public void CloseHelp()
    {
        if (!helpWindow.Visible) return;
        helpWindow.Hide();
        Main.PauseForModal(false);
    }

    // ---------------------------------------------------------------- construction

    static StyleBoxFlat Box(Color bg, int radius = 6, int margin = 10, Color? border = null)
    {
        var b = new StyleBoxFlat { BgColor = bg };
        b.SetCornerRadiusAll(radius);
        b.SetContentMarginAll(margin);
        if (border is { } c) { b.BorderColor = c; b.SetBorderWidthAll(1); }
        return b;
    }

    static Theme MakeTheme(Font font)
    {
        var t = new Theme { DefaultFont = font, DefaultFontSize = 14 };
        t.SetColor("font_color", "Label", Palette.Fg);
        t.SetColor("default_color", "RichTextLabel", Palette.Fg);
        t.SetColor("font_color", "Button", Palette.Fg);
        t.SetColor("font_pressed_color", "Button", new Color("1b1608"));
        t.SetColor("font_hover_pressed_color", "Button", new Color("1b1608"));
        t.SetStylebox("normal", "Button", Box(Palette.Panel2, 5, 7, Palette.Line));
        t.SetStylebox("hover", "Button", Box(Palette.Panel2, 5, 7, Palette.Accent));
        t.SetStylebox("pressed", "Button", Box(Palette.Accent, 5, 7, Palette.Accent));
        t.SetStylebox("hover_pressed", "Button", Box(Palette.Accent, 5, 7, Palette.Accent));
        t.SetStylebox("focus", "Button", new StyleBoxEmpty());
        t.SetStylebox("normal", "OptionButton", Box(Palette.Panel2, 5, 7, Palette.Line));
        t.SetStylebox("hover", "OptionButton", Box(Palette.Panel2, 5, 7, Palette.Accent));
        t.SetStylebox("panel", "PanelContainer", Box(Palette.Panel, 8, 12, Palette.Line));
        t.SetStylebox("normal", "RichTextLabel", new StyleBoxEmpty());
        t.SetColor("title_color", "Window", Palette.Fg);
        t.SetStylebox("embedded_border", "Window", Box(Palette.Panel, 8, 0, Palette.Line));
        t.SetStylebox("panel", "Window", Box(Palette.Panel, 0, 0));
        return t;
    }

    static Label MakeLabel(string text, int size = 14, Color? color = null)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        return l;
    }

    static RichTextLabel MakeRich(int minHeight, bool expand)
    {
        var r = new RichTextLabel
        {
            BbcodeEnabled = true, ScrollActive = true, MetaUnderlined = false,
            CustomMinimumSize = new Vector2(0, minHeight),
            SizeFlagsVertical = expand ? SizeFlags.ExpandFill : SizeFlags.Fill,
        };
        r.AddThemeFontSizeOverride("normal_font_size", 13);
        r.AddThemeFontSizeOverride("bold_font_size", 13);
        return r;
    }

    void BuildTopBar()
    {
        var bar = new PanelContainer { AnchorRight = 1, OffsetLeft = 8, OffsetTop = 8, OffsetRight = -8, OffsetBottom = 56 };
        AddChild(bar);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        bar.AddChild(row);

        row.AddChild(MakeLabel("연대기의 대지", 20, Palette.Fg));
        row.AddChild(MakeLabel("종족 · 문명 · 과학 · 전쟁", 12, Palette.Muted));
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        slowLabel = MakeLabel("전투 중 · 느리게", 13, new Color("f0603f"));
        slowLabel.Visible = false;
        row.AddChild(slowLabel);
        yearLabel = MakeLabel("1년", 22, Palette.Accent);
        row.AddChild(yearLabel);
        skyLabel = MakeLabel("", 13, Palette.Muted);
        row.AddChild(skyLabel);

        foreach (var (speed, label) in new[] { (0f, "정지"), (0.25f, "¼×"), (1f, "1×"), (3f, "3×"), (10f, "10×") })
        {
            var b = new Button { Text = label, ToggleMode = true, ButtonPressed = speed == 1, FocusMode = FocusModeEnum.None };
            b.Pressed += () => Main.SetSpeed(speed);
            b.SetMeta("speed", speed);
            speedButtons.Add(b);
            row.AddChild(b);
        }
        AddButton(row, "전체 지도", () => Main.ShowWholeMap());
        slowButton = new Button { Text = "전투 슬로 켬", FocusMode = FocusModeEnum.None, TooltipText = "화면에 전투나 공성이 보이면 자동으로 아주 느려집니다." };
        slowButton.Pressed += () => Main.ToggleBattleSlowMo();
        row.AddChild(slowButton);
        musicButton = new Button { Text = "음악 켬", FocusMode = FocusModeEnum.None, TooltipText = "평화로울 땐 시대에 맞는 음악, 전쟁이 보이면 전쟁 음악이 흐릅니다." };
        musicButton.Pressed += () => Main.ToggleMusic();
        row.AddChild(musicButton);
        soundButton = new Button { Text = "소리 켬", FocusMode = FocusModeEnum.None };
        soundButton.Pressed += () => Main.ToggleSound();
        row.AddChild(soundButton);
        AddButton(row, "도움말", OpenHelp);
        AddButton(row, "여기까지의 역사", OpenHistory);
        AddButton(row, "저장", () => Flash(Main.Save()));
        AddButton(row, "불러오기", () => Flash(Main.Load()));
        peopleButton = new Button
        {
            Text = "개인 단위 끔", FocusMode = FocusModeEnum.None,
            TooltipText = "켜면 다음 새 세계부터 모든 사람이 한 명 한 명 살아갑니다. 농사짓고, 집을 짓고, 이주하고, 직접 싸웁니다.",
        };
        peopleButton.Pressed += () => { Main.TogglePeopleMode(); Refresh(); };
        row.AddChild(peopleButton);
        AddButton(row, "새 세계", () => Main.NewWorld());
    }

    static void AddButton(Container parent, string text, Action onPressed)
    {
        var b = new Button { Text = text, FocusMode = FocusModeEnum.None };
        b.Pressed += onPressed;
        parent.AddChild(b);
    }

    void BuildSidePanel()
    {
        var side = new PanelContainer { AnchorLeft = 1, AnchorRight = 1, AnchorBottom = 1, OffsetLeft = -404, OffsetRight = -8, OffsetTop = 64, OffsetBottom = -8 };
        AddChild(side);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        side.AddChild(col);

        var tabs = new HBoxContainer();
        tabNow = new Button { Text = "현황", ToggleMode = true, ButtonPressed = true, FocusMode = FocusModeEnum.None };
        tabHistory = new Button { Text = "연표", ToggleMode = true, FocusMode = FocusModeEnum.None };
        tabNow.Pressed += () => { detailTab = "now"; Refresh(); };
        tabHistory.Pressed += () => { detailTab = "hist"; Refresh(); };
        tabTech = new Button { Text = "기술", ToggleMode = true, FocusMode = FocusModeEnum.None };
        tabTech.Pressed += () => { detailTab = "tech"; Refresh(); };
        tabCity = new Button { Text = "도시", ToggleMode = true, FocusMode = FocusModeEnum.None, Visible = false };
        tabCity.Pressed += () => { detailTab = "city"; Refresh(); };
        tabUnit = new Button { Text = "병사", ToggleMode = true, FocusMode = FocusModeEnum.None, Visible = false };
        tabUnit.Pressed += () => { detailTab = "unit"; Refresh(); };
        tabPerson = new Button { Text = "사람", ToggleMode = true, FocusMode = FocusModeEnum.None, Visible = false };
        tabPerson.Pressed += () => { detailTab = "person"; Refresh(); };
        tabs.AddChild(tabNow);
        tabs.AddChild(tabHistory);
        tabs.AddChild(tabTech);
        tabs.AddChild(tabCity);
        tabs.AddChild(tabUnit);
        tabs.AddChild(tabPerson);
        col.AddChild(tabs);

        detail = MakeRich(300, false);
        detail.MetaClicked += meta => OnMeta(meta.AsString());
        col.AddChild(detail);

        col.AddChild(MakeLabel("국가", 13, Palette.Muted));
        nations = MakeRich(170, false);
        nations.MetaClicked += meta => OnMeta(meta.AsString());
        col.AddChild(nations);

        col.AddChild(MakeLabel("연대기", 13, Palette.Muted));
        chronicle = MakeRich(120, true);
        chronicle.MetaClicked += meta => OnMeta(meta.AsString());
        col.AddChild(chronicle);
    }

    void BuildToolbar()
    {
        var bar = new PanelContainer { AnchorTop = 1, AnchorBottom = 1, AnchorRight = 1, OffsetLeft = 8, OffsetTop = -184, OffsetRight = -412, OffsetBottom = -8 };
        AddChild(bar);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        bar.AddChild(col);
        HBoxContainer Row(string title)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 4);
            var label = MakeLabel(title, 12, Palette.Muted);
            label.CustomMinimumSize = new Vector2(52, 0);
            row.AddChild(label);
            col.AddChild(row);
            return row;
        }
        var landRow = Row("대지");
        var powerRow = Row("신의 개입");
        var handRow = Row("신의 손");
        foreach (var (tool, label, color, _) in Tools)
        {
            var b = new Button { Text = label, ToggleMode = true, ButtonPressed = tool == Tool.Inspect, FocusMode = FocusModeEnum.None, Icon = Sprites.Icon(tool) };
            b.AddThemeConstantOverride("h_separation", 5);
            if (tool != Tool.Inspect) b.AddThemeColorOverride("font_color", new Color(color));
            b.Pressed += () => SelectTool(tool);
            b.SetMeta("tool", (int)tool);
            toolButtons.Add(b);
            (LandTools.Contains(tool) ? landRow : HandTools.Contains(tool) ? handRow : powerRow).AddChild(b);
        }
        raceSelect = new OptionButton { Visible = false, FocusMode = FocusModeEnum.None };
        raceSelect.ItemSelected += idx => { Main.PlaceRace = (int)idx; Flash(world.Data.Races[(int)idx].Desc); };
        landRow.AddChild(raceSelect);
        hint = MakeLabel(Tools[0].hint, 12, Palette.Muted);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(hint);
    }

    void BuildTooltip()
    {
        tipBox = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        tipBox.AddThemeStyleboxOverride("panel", Box(new Color(0.06f, 0.09f, 0.1f, 0.94f), 6, 8, Palette.Line));
        tipLabel = MakeLabel("", 12);
        tipBox.AddChild(tipLabel);
        AddChild(tipBox);
    }

    void BuildHistoryWindow()
    {
        historyWindow = new Window { Title = "여기까지의 역사", Visible = false, Size = new Vector2I(860, 780), Transient = true, Exclusive = true, WrapControls = false };
        historyWindow.CloseRequested += CloseHistory;
        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 20);
        historyText = MakeRich(0, true);
        historyText.AddThemeFontSizeOverride("normal_font_size", 14);
        historyText.AddThemeFontSizeOverride("bold_font_size", 15);
        historyText.MetaClicked += meta => { CloseHistory(); OnMeta(meta.AsString()); };
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 10);
        var borders = new Button { Text = "국경 변화 다시 보기", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        borders.Pressed += () => { CloseHistory(); OpenBorders(); };
        stack.AddChild(borders);
        stack.AddChild(historyText);
        margin.AddChild(stack);
        historyWindow.AddChild(margin);
        AddChild(historyWindow);
        borderWindow = new BorderReplay { Hud = this };
        AddChild(borderWindow);
    }

    // ---------------------------------------------------------------- behaviour

    public void Bind(World w)
    {
        world = w;
        raceSelect.Clear();
        foreach (var r in w.Data.Races) raceSelect.AddItem(r.Name);
        raceSelect.Select(Math.Clamp(Main.PlaceRace, 0, w.Data.Races.Length - 1));
        Refresh();
    }

    /// <summary>Back to the nation's own tabs once nothing on the map is picked.</summary>
    public void LeaveDetailTabs()
    {
        if (detailTab is "city" or "unit" or "person") detailTab = "now";
    }

    /// <summary>Opens a tab of the nation panel: now, hist, tech, city or unit.</summary>
    public void ShowTab(string tab)
    {
        detailTab = tab;
        if (world != null) Refresh();
    }

    public void ShowSlowMo(bool on)
    {
        if (slowLabel.Visible != on) slowLabel.Visible = on;
    }

    public void SyncSpeed(float speed)
    {
        foreach (var b in speedButtons) b.SetPressedNoSignal(Mathf.IsEqualApprox((float)b.GetMeta("speed"), speed));
    }

    void SelectTool(Tool tool)
    {
        Main.CancelPending();
        Main.Tool = tool;
        foreach (var b in toolButtons) b.SetPressedNoSignal((int)b.GetMeta("tool") == (int)tool);
        raceSelect.Visible = tool == Tool.NewTribe;
        hint.Text = Tools[(int)tool].hint;
        flashUntil = 0;
    }

    public void Flash(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        hint.Text = message;
        flashUntil = Time.GetTicksMsec() / 1000.0 + 3.2;
    }

    void OnMeta(string meta)
    {
        if (meta.StartsWith("n:") && int.TryParse(meta[2..], out int id))
        {
            detailTab = "hist";
            Main.Select(id);
        }
    }

    public void ShowTip(string text, Vector2 screen)
    {
        if (string.IsNullOrEmpty(text)) { tipBox.Visible = false; return; }
        tipLabel.Text = text;
        tipBox.Visible = true;
        tipBox.ResetSize();
        var size = tipBox.Size;
        var view = GetViewportRect().Size;
        tipBox.Position = new Vector2(Math.Min(screen.X + 16, view.X - size.X - 8), Math.Min(screen.Y + 16, view.Y - size.Y - 8));
    }

    public void HideTip() => tipBox.Visible = false;

    string N(int id, string name)
    {
        if (id < 0 || id >= world.Nations.Count) return name;
        return $"[url=n:{id}][color=#{Palette.Hex(Palette.Of(world.Nations[id]))}]{Escape(name)}[/color][/url]";
    }

    string N(Nation n) => N(n.Id, world.NameOf(n));

    static string Escape(string s) => s.Replace("[", "[lb]");

    static string Muted(string s) => $"[color=#{Palette.Hex(Palette.Muted)}]{s}[/color]";

    static Color AllianceColor(Alliance al) => Palette.Hsl(al.Hue / 360, 0.65, 0.72);

    string AllianceTag(Nation n) =>
        world.AllianceOf(n) is { } al ? $" [color=#{Palette.Hex(AllianceColor(al))}]⟨{Escape(al.Name)}⟩[/color]" : "";

    public void Refresh()
    {
        if (world == null) return;
        yearLabel.Text = $"{world.Year:N0}년";
        skyLabel.Text = Main.SkyLabel;
        soundButton.Text = Main.SoundOn ? "소리 켬" : "소리 끔";
        musicButton.Text = Main.MusicOn ? "음악 켬" : "음악 끔";
        slowButton.Text = Main.BattleSlowMo ? "전투 슬로 켬" : "전투 슬로 끔";
        peopleButton.Text = Main.PeopleMode ? "개인 단위 켬" : "개인 단위 끔";
        if (flashUntil > 0 && Time.GetTicksMsec() / 1000.0 > flashUntil) { hint.Text = Tools[(int)Main.Tool].hint; flashUntil = 0; }
        tabNow.SetPressedNoSignal(detailTab == "now");
        tabHistory.SetPressedNoSignal(detailTab == "hist");
        tabTech.SetPressedNoSignal(detailTab == "tech");
        tabCity.Visible = Main.SelectedCity >= 0 && world.CityById(Main.SelectedCity) != null;
        tabUnit.Visible = Main.SelectedSoldier != null;
        tabCity.SetPressedNoSignal(detailTab == "city");
        tabUnit.SetPressedNoSignal(detailTab == "unit");
        tabPerson.Visible = Main.SelectedPerson != null;
        tabPerson.SetPressedNoSignal(detailTab == "person");
        if ((detailTab == "city" && !tabCity.Visible) || (detailTab == "unit" && !tabUnit.Visible) || (detailTab == "person" && !tabPerson.Visible)) detailTab = "now";

        var alive = world.Nations.Where(n => n.Alive).OrderByDescending(n => n.Pop).ToList();
        var sb = new StringBuilder();
        foreach (var n in alive)
        {
            string war = world.WarsOf(n) > 0 ? $" [color=#{Palette.Hex(Palette.War)}]전쟁[/color]" : "";
            string sel = n.Id == Main.Selected ? "▶ " : "";
            sb.AppendLine($"{sel}{N(n)}{war}{AllianceTag(n)}  {Muted($"{world.RaceOf(n).Name} · {world.EraName(n)} · 도시 {n.NCity} · {n.Pop * world.PopScale:N0}명")}");
        }
        if (alive.Count == 0) sb.Append(Muted("살아남은 문명이 없습니다. 부족 창조로 새 역사를 시작하세요."));
        nations.Text = sb.ToString();

        detail.Text = Main.Selected >= 0 && Main.Selected < world.Nations.Count
            ? detailTab switch
            {
                "hist" => NationHistory(world.Nations[Main.Selected]),
                "tech" => NationTechs(world.Nations[Main.Selected]),
                "city" => CityView(world.CityById(Main.SelectedCity)!),
                "unit" => SoldierView(Main.SelectedSoldier!),
                "person" => PersonView(Main.SelectedPerson!),
                _ => NationNow(world.Nations[Main.Selected]),
            }
            : WorldSummary(alive);

        sb.Clear();
        foreach (var e in world.History.TakeLast(90).Reverse())
            sb.AppendLine($"[color=#{Palette.Hex(Palette.ForEvent(e.Type))}]▌[/color]{Muted($"{e.Year}년")}  {EventText.Format(e, N)}");
        chronicle.Text = sb.ToString();
    }

    string WorldSummary(List<Nation> alive)
    {
        int top = alive.Count > 0 ? alive.Max(n => n.Era) : 0;
        return $"[b]세계 현황[/b]\n" +
               $"{Muted("국가")} {alive.Count}개   {Muted("도시")} {world.Cities.Count}곳   {Muted("전쟁")} {world.Wars.Count}건\n" +
               $"{Muted("가장 앞선 단계")} {top + 1}단계 / {world.Data.Eras.Length}   {Muted("총인구")} {alive.Sum(n => n.Pop) * world.PopScale:N0}\n" +
               $"{Muted("동맹")} {world.Alliances.Count(a => a.Active)}개   {Muted("지도 위 유닛")} {Main.UnitCount:N0}\n" +
               string.Concat(world.Alliances.Where(a => a.Active).Select(a =>
                   $"[color=#{Palette.Hex(AllianceColor(a))}]⟨{Escape(a.Name)}⟩[/color] {string.Join(", ", a.Members.Select(m => N(world.Nations[m])))}\n")) + "\n" +
               Muted("지도나 목록에서 국가를 클릭하면 지도자, 연구, 자원, 외교 상태와 연표를 볼 수 있습니다.");
    }

    /// <summary>What a race's soldiers carry at each gear tier (see Sprites.Tier).</summary>
    static string GearName(string race, int tier) => (race, tier) switch
    {
        ("human", 0) => "돌창과 나무 방패",
        ("human", 1) => "투구, 쇠창, 철 방패",
        ("human", 2) => "삼각모와 머스킷",
        ("human", _) => "군모와 총검 소총",
        ("sylvan", 0) => "두건과 짧은 활",
        ("sylvan", 1) => "잎 관과 긴 활",
        ("sylvan", 2) => "빛나는 지팡이",
        ("sylvan", _) => "사슴뿔 관과 수정 지팡이",
        ("stonekin", 0) => "가죽 모자와 곡괭이",
        ("stonekin", 1) => "투구, 도끼, 방패",
        ("stonekin", 2) => "증기 고글과 수포",
        ("stonekin", _) => "룬 갑주와 전쟁 망치",
        ("tusk", 0) => "몽둥이",
        ("tusk", 1) => "투구와 도끼",
        ("tusk", 2) => "뿔 투구, 뼈 갑옷, 식칼",
        _ => "가시 철갑과 언월도",
    };

    string NationNow(Nation n)
    {
        var race = world.RaceOf(n);
        var sb = new StringBuilder();
        sb.AppendLine($"[font_size=18][b]{N(n)}[/b][/font_size]");
        sb.AppendLine(Muted($"{race.Name} · {race.Desc}" + (n.Parent >= 0 ? $" · {world.NameOf(world.Nations[n.Parent])}에서 독립" : "")));
        if (!n.Alive) sb.AppendLine($"[color=#{Palette.Hex(Palette.War)}]이미 사라진 나라입니다.[/color]");
        sb.AppendLine($"{Muted("지도자")} {n.Leader.Name} ({world.Data.Traits[n.Leader.Trait].Name})");
        sb.AppendLine($"{Muted("인구")} {n.Pop * world.PopScale:N0}   {Muted("도시")} {n.NCity}곳   {Muted("영토")} {n.Tiles:N0}칸");
        sb.AppendLine($"{Muted("군사력")} {world.Strength(n):N0}   {Muted("장비")} {GearName(race.Key, n.GearTier)}");
        if (n.Era < world.Data.MaxEra)
        {
            double cost = world.TechCost(n, n.Era + 1);
            int pct = (int)Math.Clamp(n.Rp / cost * 100, 0, 100);
            string bar = new string('█', pct / 5) + new string('░', 20 - pct / 5);
            var techs = race.Techs[n.Era + 1];
            int known = techs.Count(t => n.Techs.Contains(t.Key));
            sb.AppendLine($"{Muted("시대")} {world.EraName(n)} → {world.EraName(n, n.Era + 1)} {Muted($"(기술 {known}/{techs.Length})")}");
            string studying = world.TechByKey(n, n.Researching)?.Name ?? (known == techs.Length ? "다음 시대 준비" : "-");
            sb.AppendLine($"{Muted("연구 중")} {studying}");
            sb.AppendLine($"[color=#{Palette.Hex(Palette.Accent)}]{bar}[/color] {n.Rp:N0}/{cost:N0} (연 +{n.RpRate:0.0})");
            if (n.Stalled != null) sb.AppendLine($"[color=#{Palette.Hex(Palette.War)}]{n.Stalled} 부족으로 연구 정체[/color]");
        }
        else sb.AppendLine($"{Muted("시대")} {world.EraName(n)} (최종)");
        var res = Enumerable.Range(1, world.Data.Resources.Length - 1).Select(r =>
            n.Res.Contains(r) ? world.Data.Resources[r].Name : n.TradeRes.Contains(r) ? $"{world.Data.Resources[r].Name}(교역)" : Muted(world.Data.Resources[r].Name + " 없음"));
        sb.AppendLine($"{Muted("자원")} {string.Join(", ", res)}");
        sb.AppendLine($"{Muted("고유 특성")} {NationText.Traits(world, n, N)}");
        if (world.AllianceOf(n) is { } al)
            sb.AppendLine($"{Muted("동맹")} [color=#{Palette.Hex(AllianceColor(al))}]{Escape(al.Name)}[/color] ({al.Founded}년~) · {string.Join(", ", world.AlliesOf(n).Select(N))}");
        else sb.AppendLine($"{Muted("동맹")} 없음");
        var built = n.Cities.SelectMany(c => c.Structures).GroupBy(st => st.Kind).OrderBy(g => g.Key)
            .Select(g => $"{World.StructureInfo(g.Key).Name} {g.Count()}").ToList();
        sb.AppendLine($"{Muted("건물")} {(built.Count > 0 ? string.Join(", ", built) : "없음")}");
        if (n.Veterans.Count > 0)
        {
            var best = n.Veterans.MaxBy(v => v.Kills)!;
            int legends = n.Veterans.Count(v => World.RankFor(v.Kills) == 3);
            sb.AppendLine($"{Muted("베테랑")} {n.Veterans.Count}명{(legends > 0 ? $" (전설 {legends})" : "")} {Muted($"· 최고 {best.Name}, 적 {best.Kills}명")}");
        }
        if (n.MobilizeTarget >= 0)
            sb.AppendLine($"[color=#e8c45a]{N(world.Nations[n.MobilizeTarget])} 국경에 군대 집결 중 ({n.MobilizeUntil}년 결정)[/color]");
        if (n.TributeTo >= 0 && n.TributeUntil > world.Year)
            sb.AppendLine($"{Muted("조공")} {N(world.Nations[n.TributeTo])}에 연구의 15% ({n.TributeUntil}년까지)");
        foreach (var w in world.Wars.Where(w => w.A == n.Id || w.B == n.Id))
        {
            // The score bar reads from this nation's side: full means it is about to win the treaty.
            bool attacker = w.A == n.Id;
            double mine = attacker ? w.Score : -w.Score;
            int filled = (int)Math.Round(Math.Clamp((mine + 100) / 200, 0, 1) * 20);
            var barColor = mine >= 0 ? Palette.Peace : Palette.War;
            string goals = string.Join(", ", w.Goals.Select(g => world.CityById(g)).Where(c => c != null).Select(c => c!.Name + (c.Nation == w.A ? "(점령)" : "")));
            sb.AppendLine($"[color=#{Palette.Hex(Palette.War)}][b]{Escape(w.Name)}[/b][/color] {Muted($"{w.Start}년~ · {(attacker ? "공격" : "방어")}")}");
            if (goals.Length > 0) sb.AppendLine($"  {Muted("목표")} {goals}");
            sb.AppendLine($"  [color=#{Palette.Hex(barColor)}]{new string('█', filled)}[/color]{Muted(new string('░', 20 - filled))} {Muted("점수")} {mine:+0;-0;0}");
        }
        var rel = n.Neighbors.Select(m => world.Nations[m]).Where(m => m.Alive)
            .Concat(world.Wars.Where(w => w.A == n.Id || w.B == n.Id).Select(w => world.Nations[w.A == n.Id ? w.B : w.A]))
            .Distinct().Take(8);
        foreach (var m in rel)
        {
            string status = NationText.Relation(world, n, m);
            var c = status == "전쟁" ? Palette.War : status == "우호" ? Palette.Peace : status == "긴장" ? Palette.Accent : Palette.Muted;
            sb.AppendLine($"  {N(m)}  [color=#{Palette.Hex(c)}]{status} {world.GetRelation(n, m):0}[/color]");
        }
        return sb.ToString();
    }

    /// <summary>The nation's technology tree: every era of its race, each technology learned, in progress or still ahead.</summary>
    string NationTechs(Nation n)
    {
        var race = world.RaceOf(n);
        var sb = new StringBuilder();
        sb.AppendLine($"[font_size=18][b]{N(n)}[/b][/font_size]");
        sb.AppendLine(Muted($"{race.Name}의 기술 · 한 시대의 기술을 모두 익히면 그 시대에 들어섭니다."));
        sb.AppendLine($"{Muted("장비")} {GearName(race.Key, n.GearTier)}");
        string Pct(string k) => World.Tech(n, k) > 0 ? $"{World.Tech(n, k) * 100:0}%" : "";
        var bonus = new[] { ("공격", "atk"), ("병력", "hp"), ("수비대", "garrison"), ("성벽", "walls"), ("성장", "growth"), ("인구 한도", "cap"), ("연구", "research") }
            .Where(b => World.Tech(n, b.Item2) > 0).Select(b => $"{b.Item1} +{Pct(b.Item2)}");
        sb.AppendLine($"{Muted("누적 효과")} {(bonus.Any() ? string.Join(", ", bonus) : "없음")}");
        for (int e = 1; e < race.Techs.Length; e++)
        {
            bool done = e <= n.Era, next = e == n.Era + 1;
            var head = done ? Palette.Peace : next ? Palette.Accent : Palette.Muted;
            sb.AppendLine();
            sb.AppendLine($"[color=#{Palette.Hex(head)}][b]{world.EraName(n, e)}[/b][/color]{(done ? Muted(" · 완료") : next ? Muted(" · 연구 중인 시대") : "")}");
            foreach (var t in race.Techs[e])
            {
                bool learned = n.Techs.Contains(t.Key), studying = n.Researching == t.Key;
                string mark = learned ? $"[color=#{Palette.Hex(Palette.Peace)}]✔[/color]" : studying ? $"[color=#{Palette.Hex(Palette.Accent)}]▶[/color]" : Muted("·");
                string name = learned || studying ? t.Name : Muted(t.Name);
                string progress = studying ? $" {Muted($"{n.Rp / world.TechCost(n, e) * 100:0}%")}" : "";
                sb.AppendLine($" {mark} {name}{progress}  {Muted(World.TechSummary(t))}");
            }
        }
        return sb.ToString();
    }

    /// <summary>One city up close: its people, walls and garrison, buildings, the armies it raised and its own history.</summary>
    string CityView(City c)
    {
        var n = world.Nations[c.Nation];
        bool capital = n.Capital == c.Id;
        var sb = new StringBuilder();
        sb.AppendLine($"[font_size=18][b]{Escape(c.Name)}[/b][/font_size] {Muted(capital ? "수도" : "도시")}");
        sb.AppendLine($"{N(n)} {Muted($"· {world.RaceOf(n).Name} · {c.Founded}년 세워짐")}");
        int pct = (int)Math.Clamp(c.Pop / Math.Max(1, c.Cap) * 100, 0, 100);
        sb.AppendLine($"{Muted("인구")} {c.Pop * world.PopScale:N0} / {c.Cap * world.PopScale:N0} {Bar(pct, Palette.Peace)}");
        double cap = world.GarrisonCap(c), g = Math.Max(0, c.Garrison);
        bool besieged = world.Tick - c.SiegeTick <= 2;
        if (c.Stockpile >= 0)
        {
            // The townsfolk themselves defend the walls.
            int able = world.Agents.Count(a => !a.Dead && a.City == c.Id && a.Doing != Doing.War && world.AgeOf(a) is >= 16 and <= 50);
            sb.AppendLine($"{Muted("성벽을 지킬 사람")} 약 {(int)Math.Round(able * world.WallShare(c))}명{(besieged ? "" : Muted(" (포위되면 올라갑니다)"))}");
        }
        else sb.AppendLine($"{Muted("수비대")} {LabelLayer.Soldiers(g)} / {LabelLayer.Soldiers(cap)} {Bar((int)Math.Clamp(g / Math.Max(1, cap) * 100, 0, 100), besieged ? Palette.War : Palette.Accent)}");
        if (besieged) sb.AppendLine($"[color=#{Palette.Hex(Palette.War)}]포위되어 있습니다. 마지막 수비병이 쓰러지면 함락됩니다.[/color]");
        if (c.Stockpile >= 0) sb.Append(TownLife(c));
        if (c.BlessUntil > world.Year) sb.AppendLine(Muted($"신의 축복 ({c.BlessUntil}년까지)"));
        if (c.FamineUntil > world.Year) sb.AppendLine($"[color=#{Palette.Hex(Palette.War)}]기근 ({c.FamineUntil}년까지)[/color]");

        sb.AppendLine();
        sb.AppendLine("[b]건물[/b]");
        if (c.Structures.Count == 0) sb.AppendLine(Muted("  아직 집과 밭뿐입니다."));
        foreach (var st in c.Structures)
        {
            var (name, effect) = World.StructureInfo(st.Kind);
            sb.AppendLine($"  {name} {Muted($"{st.Built}년 · {effect}")}");
        }

        var armies = world.Armies.Where(a => !a.Dead && a.Home == c.Id).ToList();
        if (armies.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("[b]이 도시의 군대[/b]");
            foreach (var a in armies)
            {
                string general = a.General >= 0 ? $"장군 {world.People[a.General].Name} · " : "";
                sb.AppendLine($"  {general}{LabelLayer.Soldiers(a.Str)} {Muted($"· 병사 {a.Soldiers.Count}명 · {ArmyDoing(a)}")}");
            }
        }

        var events = world.History.Where(e => e.City == c.Name).TakeLast(14).Reverse().ToList();
        sb.AppendLine();
        sb.AppendLine("[b]이 도시의 역사[/b]");
        if (events.Count == 0) sb.AppendLine(Muted("  조용한 도시입니다. 연대기에 남은 일이 없습니다."));
        foreach (var e in events) sb.AppendLine($"  {Muted($"{e.Year}년")} {EventText.Format(e, N)}");
        return sb.ToString();
    }

    static string Bar(int pct, Color color)
    {
        int filled = Math.Clamp(pct / 10, 0, 10);
        return $"[color=#{Palette.Hex(color)}]{new string('█', filled)}[/color]{Muted(new string('░', 10 - filled))}";
    }

    string ArmyDoing(Army a) => a.State switch
    {
        ArmyState.Siege => $"{world.CityById(a.Target)?.Name} 공성 중",
        ArmyState.Retreat => "퇴각 중",
        ArmyState.Return => "귀환 중",
        ArmyState.Muster => "국경에 집결 중",
        ArmyState.Defend => $"{world.CityById(a.Target)?.Name} 방어 중",
        _ => $"{world.CityById(a.Target)?.Name}(으)로 행군 중",
    };

    public static string RankName(int rank) => rank switch { 1 => "숙련병", 2 => "정예병", 3 => "전설", _ => "신병" };

    /// <summary>One soldier up close: who they are, what they carry, how hurt they are, their tally and their army's orders.</summary>
    static string JobName(Job j, bool child) => child ? "아이" : j switch
    {
        Job.Farmer => "농부", Job.Woodcutter => "나무꾼", Job.Builder => "목수", Job.Fisher => "어부", Job.Gatherer => "채집꾼", _ => "일 없음",
    };

    static string DoingName(Agent a) => a.Doing switch
    {
        Doing.Wander => "마을을 거닐고 있습니다",
        Doing.Eat => a.Timer > 0 ? "밥을 먹고 있습니다" : "밥 먹으러 창고에 가는 중입니다",
        Doing.Farm => a.Timer > 0 ? "밭을 갈고 있습니다" : "밭으로 가는 중입니다",
        Doing.Chop => a.Timer > 0 ? "나무를 베고 있습니다" : "숲으로 가는 중입니다",
        Doing.Fetch => "창고에 목재를 가지러 가는 중입니다",
        Doing.Deliver => "목재를 공사장으로 나르는 중입니다",
        Doing.Build => "집을 짓고 있습니다",
        Doing.Haul when a.RaidId >= 0 => "약탈한 식량을 지고 돌아가는 중입니다",
        Doing.Haul => a.CarryKind == 1 ? "거둔 식량을 창고로 나르는 중입니다" : "목재를 창고로 나르는 중입니다",
        Doing.Raid => "이웃 마을을 약탈하러 가는 중입니다",
        Doing.Fish => a.Timer > 0 ? "물고기를 잡고 있습니다" : "물가로 가는 중입니다",
        Doing.Settle => "새 마을을 세우러 길을 떠났습니다",
        Doing.Gather => a.Timer > 0 ? "열매와 버섯을 따고 있습니다" : "들과 숲으로 채집하러 가는 중입니다",
        Doing.War => "전쟁에 나가 있습니다",
        _ => "쉬고 있습니다",
    };

    /// <summary>One villager: who they are, what they do, how they are.</summary>
    string PersonView(Agent a)
    {
        var n = world.Nations[a.Nation];
        var race = world.Data.Races[a.Race];
        int age = (int)world.AgeOf(a);
        bool child = age < World.AdultAge;
        var sb = new StringBuilder();
        sb.AppendLine($"[font_size=18][b]{Escape(a.Name)}[/b][/font_size] {Muted($"{race.Name} · {(a.Female ? "여" : "남")} · {age}세")}");
        sb.AppendLine($"{N(n)} {Muted($"· {(world.CityById(a.City) is { } town ? town.Name : "떠돌이")}")}");
        if (a.Dead)
        {
            sb.AppendLine();
            sb.AppendLine($"[b]세상을 떠났습니다.[/b] {Muted(a.Soldier is { Fell: true } ? "전장에서 쓰러졌습니다." : a.Hunger >= 1 ? "굶주림 끝에 숨졌습니다." : age >= a.Lifespan ? "천수를 누렸습니다." : "")}");
            return sb.ToString();
        }
        sb.AppendLine($"{Muted("일")} {JobName(a.Job, child)}   {Muted("지금")} {DoingName(a)}");
        int food = (int)Math.Clamp((1 - a.Hunger) * 100, 0, 100), hp = (int)Math.Clamp(a.Hp * 100, 0, 100);
        sb.AppendLine($"{Muted("배부름")} {Bar(food, food > 30 ? Palette.Peace : Palette.War)} {food}%");
        sb.AppendLine($"{Muted("건강")} {Bar(hp, hp > 50 ? Palette.Peace : Palette.War)} {hp}%");
        if (a.Sick > 0) sb.AppendLine($"[color=#{Palette.Hex(Palette.War)}]역병에 걸렸습니다 ({a.Sick}개월째).[/color]");
        else if (a.ImmuneUntil > world.RoundCount) sb.AppendLine(Muted("역병을 이겨내 한동안 걸리지 않습니다."));
        if (a.CarryKind != 0) sb.AppendLine(Muted($"{(a.CarryKind == 1 ? "식량" : "목재")} {a.Carry:0.#}을 지고 있습니다."));
        sb.AppendLine(Muted(a.Home >= 0 ? "집이 있습니다." : "아직 집이 없어 밖에서 잡니다."));
        if (a.Kills > 0) sb.AppendLine($"{Muted("전쟁에서 쓰러뜨린 적")} {a.Kills}명 · {RankName(World.RankFor(a.Kills))}");
        sb.AppendLine(Muted($"타고난 수명은 {a.Lifespan:0}년쯤입니다."));
        return sb.ToString();
    }

    /// <summary>A lived-in town's larder, buildings and who does what.</summary>
    string TownLife(City c)
    {
        var people = world.Agents.Where(a => !a.Dead && a.City == c.Id).ToList();
        var built = c.Buildings.Select(id => world.Buildings[id]).Where(b => !b.Gone).ToList();
        int houses = built.Count(b => b.Kind == BuildingKind.House && b.Done), fields = built.Count(b => b.Kind == BuildingKind.Farm && b.Done);
        int sites = built.Count(b => !b.Done);
        var sb = new StringBuilder();
        sb.AppendLine($"{Muted("창고")} 식량 {c.Food:0} · 목재 {c.Wood:0}");
        sb.AppendLine($"{Muted("집")} {houses}채 · {Muted("밭")} {fields}곳{(sites > 0 ? Muted($" · 짓는 중 {sites}") : "")}");
        int children = people.Count(a => world.AgeOf(a) < World.AdultAge);
        var jobs = people.Where(a => world.AgeOf(a) >= World.AdultAge && a.Doing != Doing.War).GroupBy(a => a.Job).OrderBy(g => g.Key)
            .Select(g => $"{JobName(g.Key, false)} {g.Count()}");
        sb.AppendLine($"{Muted("사람들")} {string.Join(" · ", jobs)} · 아이 {children}");
        int away = people.Count(a => a.Doing == Doing.War), sick = people.Count(a => a.Sick > 0);
        if (away > 0) sb.AppendLine(Muted($"전쟁에 나간 사람 {away}명"));
        if (sick > 0) sb.AppendLine($"[color=#{Palette.Hex(Palette.War)}]역병 환자 {sick}명[/color]");
        return sb.ToString();
    }

    string SoldierView(Soldier s)
    {
        var n = world.Nations[s.Nation];
        var army = s.Army >= 0 ? world.Armies.FirstOrDefault(a => a.Id == s.Army && !a.Dead) : null;
        bool general = army != null && army.General >= 0 && army.Soldiers.Count > 0 && army.Soldiers[0] == s;
        var person = general ? world.People[army!.General] : null;
        var sb = new StringBuilder();
        string title = person != null ? $"장군 {person.Name}" : s.City >= 0 ? $"수비병 {s.Name}" : $"병사 {s.Name}";
        sb.AppendLine($"[font_size=18][b]{Escape(title)}[/b][/font_size]");
        sb.AppendLine($"{N(n)} {Muted($"· {world.RaceOf(n).Name} · {world.EraName(n)}")}");
        sb.AppendLine($"{Muted("장비")} {GearName(world.RaceOf(n).Key, n.GearTier)}");
        if (s.Person is { } villager)
            sb.AppendLine(Muted($"{(world.CityById(villager.City) is { } town ? town.Name + " 주민" : "떠돌이")} · {(int)world.AgeOf(villager)}세 · {s.Enlisted}년에 무기를 들었습니다."));
        else sb.AppendLine(Muted($"병사 한 명은 약 50명의 무리를 나타냅니다. {s.Enlisted}년 입대, 복무 {world.Year - s.Enlisted}년."));
        if (s.Dead)
        {
            sb.AppendLine();
            string fate = s.Fell ? $"[color=#{Palette.Hex(Palette.War)}][b]전사했습니다.[/b][/color]"
                : s.City >= 0 ? "[b]포위가 풀려 성벽에서 내려왔습니다.[/b]" : "[b]군대가 해산해 고향으로 돌아갔습니다.[/b]";
            sb.AppendLine($"{fate} {Muted($"쓰러뜨린 적 {s.Kills}명")}");
            return sb.ToString();
        }
        int hp = (int)Math.Clamp(s.Hp / s.MaxHp * 100, 0, 100);
        sb.AppendLine($"{Muted("체력")} {Bar(hp, hp > 50 ? Palette.Peace : Palette.War)} {hp}%");
        sb.AppendLine($"{Muted("쓰러뜨린 적")} {s.Kills}명   {Muted("계급")} {RankName(s.Rank)}{(s.Rank > 0 ? Muted($" (공격 +{s.Rank * 10}%)") : "")}");
        int nextAt = s.Rank switch { 0 => 3, 1 => 8, 2 => 15, _ => 0 };
        if (nextAt > 0) sb.AppendLine(Muted($"  {RankName(s.Rank + 1)}까지 {nextAt - s.Kills}명 더"));
        if (s.Target is { Dead: false } foe) sb.AppendLine($"{Muted("싸우는 상대")} {N(world.Nations[foe.Nation])}의 {(foe.City >= 0 ? "수비병" : "병사")} {foe.Name}");
        if (person != null) sb.AppendLine($"{Muted("공적")} {person.Deeds}{(person.Famous ? " · 명장" : "")}");

        sb.AppendLine();
        if (army != null)
        {
            sb.AppendLine("[b]소속 군대[/b]");
            if (army.General >= 0 && !general) sb.AppendLine($"  지휘관: 장군 {world.People[army.General].Name}");
            sb.AppendLine($"  {LabelLayer.Soldiers(army.Str)} · 병사 {army.Soldiers.Count}명 · {ArmyDoing(army)}");
            if (world.CityById(army.Home) is { } home) sb.AppendLine(Muted($"  {home.Name}에서 출정"));
        }
        else if (world.CityById(s.City) is { } walls) sb.AppendLine($"[b]{Escape(walls.Name)}[/b]의 성벽을 지키고 있습니다.");
        return sb.ToString();
    }

    string NationHistory(Nation n)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"[font_size=18][b]{N(n)}[/b][/font_size]");
        sb.AppendLine($"{Muted("존속")} {NationText.Lifespan(world, n)}");
        sb.AppendLine($"{Muted("전성기")} " + (n.PeakCities > 0 ? $"{n.PeakYear}년 · 도시 {n.PeakCities}곳 · 인구 {n.PeakPop * world.PopScale:N0}" : "기록 없음"));
        sb.AppendLine($"\n[b]역대 지도자[/b]");
        foreach (int pid in n.Rulers.TakeLast(8).Reverse())
        {
            var p = world.People[pid];
            sb.AppendLine($"{Muted($"{p.Born}~{(p.Died > 0 ? p.Died.ToString() : "")}")}  {p.Name} {Muted((p.Role == "대족장" ? "대족장 · " : "") + p.Trait)}");
        }
        var people = world.People.Where(p => p.Nation == n.Id && ((p.Role == "장군" && p.Deeds >= 2) || p.Role == "현자")).TakeLast(8).Reverse().ToList();
        if (people.Count > 0)
        {
            sb.AppendLine($"\n[b]인물[/b]");
            foreach (var p in people)
                sb.AppendLine($"{Muted($"{p.Born}년")}  {p.Role} {p.Name}" + (p.Role == "장군" ? Muted($" 공적 {p.Deeds}{(p.Fate.Length > 0 ? " · " + p.Fate : "")}") : ""));
        }
        var wars = NationText.WarsOf(world, n).TakeLast(8).Reverse().ToList();
        if (wars.Count > 0)
        {
            sb.AppendLine($"\n[b]전쟁[/b]");
            foreach (var r in wars) sb.AppendLine($"{Muted($"{r.Start}~{(r.End > 0 ? r.End.ToString() : "")}")}  [i]{r.Name}[/i] {Muted(r.Result)}");
        }
        sb.AppendLine($"\n[b]주요 사건[/b]");
        var events = world.History.Where(e => e.Importance >= 1 && e.Involves(n.Id)).TakeLast(30).Reverse().ToList();
        if (events.Count == 0) sb.AppendLine(Muted("아직 기록된 사건이 없습니다."));
        foreach (var e in events) sb.AppendLine($"{Muted($"{e.Year}년")}  {EventText.Format(e, N)}");
        return sb.ToString();
    }

    // ---------------------------------------------------------------- history window

    /// <summary>Opens the border replay (on snapshot <paramref name="at"/>, or playing from the start).</summary>
    public void OpenBorders(int at = -1)
    {
        Main.PauseForModal(true);
        borderWindow.Open(world, at);
    }

    public void OpenHistory()
    {
        Main.PauseForModal(true);
        historyWindow.Title = $"{world.Year:N0}년까지의 역사";
        historyText.Text = HistoryReport();
        historyWindow.PopupCentered();
    }

    public void CloseHistory()
    {
        if (!historyWindow.Visible) return;
        historyWindow.Hide();
        Main.PauseForModal(false);
    }

    string HistoryReport()
    {
        var all = world.Nations;
        int Life(Nation n) => (n.Alive ? world.Year : n.FallYear) - n.Founded;
        var biggest = all.Where(n => n.PeakCities > 0).OrderByDescending(n => n.PeakCities).FirstOrDefault();
        var oldest = all.OrderByDescending(Life).FirstOrDefault();
        var worst = world.WarRecords.Select(r => (r.Name, r.Dead)).Concat(world.Wars.Select(w => (w.Name, w.Dead))).OrderByDescending(x => x.Dead).FirstOrDefault();
        var general = world.People.Where(p => p.Role == "장군").OrderByDescending(p => p.Deeds).FirstOrDefault();

        var sb = new StringBuilder();
        sb.AppendLine($"[font_size=24][b]{world.Year:N0}년까지의 역사[/b][/font_size]\n");
        void Stat(string k, string v) => sb.AppendLine($"{Muted(k)}  {v}");
        Stat("나타난 나라", $"{all.Count}곳 · 사라진 나라 {all.Count(n => !n.Alive)}곳");
        Stat("가장 큰 제국", biggest != null ? $"{N(biggest)} · {biggest.PeakYear}년 도시 {biggest.PeakCities}곳" : "아직 없음");
        Stat("가장 오래 이어진 나라", oldest != null ? $"{N(oldest)} · {Life(oldest)}년" : "아직 없음");
        Stat("가장 참혹한 전쟁", worst.Dead > 0 ? $"[i]{worst.Name}[/i] · 전사 {worst.Dead:N0}명" : "아직 없음");
        Stat("최고의 명장", general is { Deeds: > 0 } ? $"{general.Name} · {N(world.Nations[general.Nation])} · 공적 {general.Deeds}" : "아직 없음");
        var bigPact = world.Alliances.OrderByDescending(a => a.PeakMembers).ThenByDescending(a => (a.Active ? world.Year : a.Ended) - a.Founded).FirstOrDefault();
        Stat("가장 큰 동맹", bigPact != null
            ? $"{Escape(bigPact.Name)} · {bigPact.PeakMembers}개국 · {bigPact.Founded}년~{(bigPact.Active ? "현재" : bigPact.Ended + "년")}"
            : "아직 없음");

        var firsts = world.FirstEra.Select((f, i) => (f, i)).Where(x => x.f != null).ToList();
        if (firsts.Count > 0)
        {
            sb.AppendLine($"\n[b]세계 최초의 기록[/b]");
            foreach (var (f, i) in firsts)
                sb.AppendLine($"{Muted($"{f!.Year}년")}  {i + 1}단계 · {N(world.Nations[f.Nation])}의 {world.EraName(world.Nations[f.Nation], i)}");
        }

        var chapters = world.Chapters();
        if (chapters.Count == 0) sb.AppendLine("\n" + Muted("첫 10년이 지나면 역사가 장으로 나뉩니다."));
        for (int i = 0; i < chapters.Count; i++)
        {
            var c = chapters[i];
            sb.AppendLine($"\n[color=#{Palette.Hex(Palette.Accent)}]제{i + 1}장[/color]");
            sb.AppendLine($"[font_size=19][b]{c.Title}[/b][/font_size]");
            sb.AppendLine(Muted($"{c.Start}년 ~ {c.End}년 · 나라 {c.AliveStart}곳 → {c.AliveEnd}곳 · 평균 전쟁 {c.AvgWars:0.0}건"));
            if (c.Highlights.Count == 0) sb.AppendLine(Muted("큰 사건 없이 흘러간 시간이었다."));
            foreach (var e in c.Highlights) sb.AppendLine($"{Muted($"{e.Year}년")}  {EventText.Format(e, N)}");
        }
        return sb.ToString();
    }
}
