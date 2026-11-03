namespace Chronicle.Sim.Chronicle;

/// <summary>
/// Korean sentences for chronicle events. Kept apart from the simulation so wording and
/// localization can change without touching game logic.
/// </summary>
public static class EventText
{
    /// <summary>Picks the particle that follows a word, e.g. Josa("왕국", "이", "가") → "이".</summary>
    public static string Josa(string word, string withFinal, string withoutFinal)
    {
        if (string.IsNullOrEmpty(word)) return withFinal;
        char ch = word[^1];
        if (ch < 0xAC00 || ch > 0xD7A3) return withFinal;
        int final = (ch - 0xAC00) % 28;
        if (withFinal == "으로") return final == 0 || final == 8 ? "로" : "으로";
        return final != 0 ? withFinal : withoutFinal;
    }

    /// <summary>
    /// Formats an event. <paramref name="decorate"/> wraps nation names (e.g. BBCode colour and links);
    /// it gets the nation id and the name, and particles are chosen from the plain name.
    /// </summary>
    public static string Format(SimEvent e, Func<int, string, string>? decorate = null)
    {
        decorate ??= (_, name) => name;
        string A = decorate(e.A, e.AName), B = decorate(e.B, e.BName);
        string Aj(string a, string b) => A + Josa(e.AName, a, b);
        string J(string w, string a, string b) => w + Josa(w, a, b);
        string sage = e.Person.Length > 0 ? $"현자 {e.Person}의 발견으로 " : "";

        return e.Type switch
        {
            EventType.WorldCreated => $"세계가 빚어졌다. {e.Count}개 부족이 저마다의 땅에서 깨어난다.",
            EventType.TribeFounded => $"{e.Text2}의 첫 부족 {Aj("이", "가")} {e.Text}에 자리를 잡았다.",
            EventType.GodNewTribe => $"{e.Text2}의 새 부족 {Aj("이", "가")} {e.Text}에 나타났다.",
            EventType.EraEntered => $"{sage}{Aj("이", "가")} {Era(e.Text)}에 들어섰다.",
            EventType.EraFirst => $"{sage}{Aj("이", "가")} 세계 최초로 {Era(e.Text)}({e.Num:0}단계)에 들어섰다.",
            EventType.ResearchStalled => $"{A}의 학자들이 {Era(e.Text)}{Josa(Era(e.Text), "을", "를")} 눈앞에 두었지만 {J(e.Text2, "이", "가")} 부족해 발전이 멈췄다.",
            EventType.Settled => $"{e.Text}의 젊은이 {e.Count}명이 길을 떠나 {A}의 새 마을 {J(e.City, "을", "를")} 세웠다.",
            EventType.Outbreak => $"{A}의 {J(e.City, "을", "를")} 덮친 역병이 {e.Count}명의 목숨을 앗아갔다.",
            EventType.Raid => $"{A}의 약탈대가 {B}의 {J(e.City, "을", "를")} 습격해 식량 {e.Num:0}을 빼앗았다."
                + (e.Count + e.Num2 > 0 ? $" 주민 {e.Count}명이 죽고 약탈자 {e.Num2:0}명이 쓰러졌다." : ""),
            EventType.Abandoned => $"{A}의 {J(e.City, "이", "가")} 텅 비어 버려졌다.",
            EventType.Colony => $"{Aj("이", "가")} 바다를 건너 식민 도시 {J(e.City, "을", "를")} 세웠다.",
            EventType.WarDeclared => $"{Aj("이", "가")} {B}에 전쟁을 선포했다. {e.War}의 시작이다. {WarReason(e)}{(e.City.Length > 0 ? $" 목표는 {e.City}." : "")}",
            EventType.Mobilized => $"{Aj("이", "가")} {B}{Josa(e.BName, "과", "와")}의 국경 도시 {e.City}에 군대를 모으고 있다. 전운이 감돈다.",
            EventType.StoodDown => $"{Aj("이", "가")} 군대를 물렸다. {(e.BName.Length > 0 ? B + Josa(e.BName, "과", "와") + "의 " : "")}전쟁은 피했다.",
            EventType.WarEnded =>
                $"{Aj("과", "와")} {B} 사이의 {J(e.War, "이", "가")} {(e.Num > 0 ? $"{e.Num:0}년 만에" : "같은 해에")} 끝났다({e.Text}). " +
                $"{(e.Count > 0 ? $"도시 {e.Count}곳이 주인을 바꿨고, " : "")}전사자는 약 {e.Num2:N0}명. {e.Text2}.",
            EventType.GreatBattle => $"{(e.City.Length > 0 ? e.City + " 근교" : "황야")}에서 대전투가 벌어져 {Aj("이", "가")} {B}의 군대를 격파했다.{(e.War.Length > 0 ? $" ({e.War})" : "")}",
            EventType.CityCaptured => $"{Aj("이", "가")} {(e.Person.Length > 0 ? $"장군 {e.Person}의 지휘로 " : "")}{B}의 {(e.Flag ? "수도 " : "")}{J(e.City, "을", "를")} 함락했다.",
            EventType.CapitalMoved => $"{Aj("은", "는")} {J(e.City, "으로", "로")} 수도를 옮겼다.",
            EventType.NationFell => $"{Aj("이", "가")} 멸망했다. ({e.Num:0}년 ~ {e.Year}년)",
            EventType.Independence => $"{A}에서 {J(e.Text, "이", "가")} 일어나 도시 {e.Count}곳이 {B}{Josa(e.BName, "으로", "로")} 독립했다. {J(e.War, "이", "가")} 시작됐다.",
            EventType.LeaderCrowned => $"{A}에 새 지도자 {J(e.Person, "이", "가")} 즉위했다. 사람들은 '{e.Text}'라 부른다.",
            EventType.Collapse => $"{Aj("이", "가")} 혼란 속에 무너져 {Era(e.Text)}{Josa(Era(e.Text), "으로", "로")} 퇴보했다. 많은 지식이 사라졌다.",
            EventType.GovChanged => $"{A}의 정치 체제가 {J(e.Text, "으로", "로")} 바뀌었다.",
            EventType.Revolution => $"{A}에서 혁명이 일어나 {J(e.Text, "이", "가")} 세워졌다.",
            EventType.TechAbsorbed => $"{Aj("이", "가")} {(e.Flag ? "정복" : "교류")}으로 {e.Text}의 기술을 받아들였다.",
            EventType.Industrialized => $"{A}의 공장 굴뚝이 숲을 삼키기 시작했다. 숲의 종족들이 분노한다.",
            EventType.VeinExhausted => $"{A}의 마지막 {e.Text} 광맥이 바닥났다.",
            EventType.KhanRises => $"{J(e.Person, "이", "가")} {A}의 대족장으로 일어섰다. 초원의 씨족들이 술렁인다.",
            EventType.ClanJoined => $"{e.Person} 대족장의 부름에 {Aj("이", "가")} {B}에 합류했다. 씨족들이 하나로 뭉친다.",
            EventType.ClansScatter => $"{A}의 대족장이 죽자 씨족들이 다시 흩어졌다.",
            EventType.GeneralFamous => $"{A}의 장군 {J(e.Person, "이", "가")} 거듭된 승리로 명장의 이름을 얻었다.",
            EventType.GeneralFell => $"{A}의 명장 {J(e.Person, "이", "가")} {(e.Flag ? "전장에서 쓰러졌다" : "패배하고 자취를 감췄다")}.",
            EventType.GodBless => $"하늘이 {e.City} 일대에 풍요를 내렸다. 들판이 황금빛으로 물든다.",
            EventType.GodFamine => $"{e.City} 일대에 대기근이 들었다.",
            EventType.GodPlague => $"{e.City}에서 시작된 역병이 도시 {e.Count}곳을 휩쓸었다.",
            EventType.GodSage => $"{A}에 위대한 현자 {J(e.Person, "이", "가")} 태어났다. 학문이 꽃피기 시작한다.",
            EventType.GodDiscord => $"불화의 신탁이 {A}{Josa(e.AName, "을", "를")} 뒤흔들었다. 이웃들이 의심의 눈초리를 보낸다.",
            EventType.GodPeace => $"신의 뜻으로 {A}에 평화가 찾아왔다.{(e.Count > 0 ? $" 전쟁 {e.Count}건이 끝났다." : "")}",
            EventType.AllianceFormed => $"{(e.Flag ? "신의 뜻으로 " : "")}{Aj("과", "와")} {B}{Josa(e.BName, "이", "가")} 손을 잡고 {J(e.Text, "을", "를")} 맺었다.",
            EventType.AllianceJoined => $"{(e.Flag ? "신의 뜻으로 " : "")}{Aj("이", "가")} {e.Text}에 합류했다.",
            EventType.AllianceLeft => $"{Aj("이", "가")} {e.Text}에서 탈퇴했다({e.Text2}).",
            EventType.AllianceDissolved => $"{J(e.Text, "이", "가")} {e.Num:0}년 만에 해체되었다.",
            EventType.TechFirst => $"{Aj("이", "가")} 처음으로 '{e.Text}'{Josa(e.Text, "을", "를")} 완성했다({e.Text2}).",
            EventType.CityRazed => $"{Aj("이", "가")} {B}의 {J(e.City, "을", "를")} 불태워 잿더미로 만들었다. 이제 그곳엔 폐허만 남았다.",
            EventType.GodArmy => e.Flag
                ? $"하늘에서 내려온 군대가 {A}의 {e.City}에 모였다. {e.War}에 나선다."
                : $"신의 뜻으로 {A}의 {e.City} 성벽에 수비병이 가득 찼다.",
            EventType.GodHero => $"하늘이 {A}에 영웅 {J(e.Person, "을", "를")} 내려 보냈다. 그가 이끄는 군대는 기세가 꺾이지 않는다.",
            EventType.GodSmite => $"{(e.City.Length > 0 ? e.City + " 근처에" : "황야에")} 신의 번개가 떨어져 {A}의 병사 {e.Count}명이 쓰러졌다.",
            EventType.GodQuake => $"{e.City} 일대에 대지진이 일어났다. 도시 {e.Count}곳의 성벽과 건물이 무너졌다.",
            EventType.LegendSoldier => $"{A}의 병사 {J(e.Person, "이", "가")} 적 {e.Count}명을 쓰러뜨려 전설이 되었다{(e.War.Length > 0 ? $" ({e.War})" : "")}.",
            EventType.CallToArms => $"{Aj("이", "가")} 동맹국 {e.Text}의 부름에 응해 {B}에 맞서 {e.War}에 참전했다.",
            _ => e.Type.ToString(),
        };
    }

    /// <summary>"철기" → "철기 시대", but "대정령의 시대" stays as it is.</summary>
    public static string Era(string name) => name.EndsWith("시대") ? name : name + " 시대";

    static string WarReason(SimEvent e) => e.Text switch
    {
        "Border" => "국경 분쟁이 끝내 전쟁으로 번졌다.",
        "Conquest" => "약해진 이웃을 노린 정복 전쟁이다.",
        "Mine" => $"{e.Text2} 광맥을 노린 광산 전쟁이다.",
        "Horde" => "인구가 넘친 씨족 전체가 대이동을 시작했다.",
        "Divine" => "신의 뜻이 두 나라를 전쟁으로 몰아넣었다.",
        _ => "",
    };
}
