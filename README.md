# 연대기의 대지 (Chronicle Lands)

종족별 문명이 정착하고, 과학을 발전시키고, 전쟁하며 역사를 쓰는 것을 지켜보는 관찰형 갓 시뮬레이션.
웹 프로토타입(v4)의 규칙을 C#으로 옮기고 Godot 4로 화면을 붙인 버전이다.

![전체 지도](docs/overview.png)
![확대 화면](docs/closeup.png)

![전투](docs/battle.png)

## In English

Chronicle Lands is an observer-style god game. Races found nations, move through eras, trade, form alliances and go to war, and the game keeps their history as a chronicle. It is a C# port of an earlier web prototype, with Godot 4 as the presentation layer. The in-game text is Korean.

- **Agent simulation:** every person on the map is simulated. People eat, farm, cut wood, build houses, have children and grow old. When land runs short they leave to found new villages. With no hard cap, the world population settles between 5,000 and 10,000 through land, births and plague.
- **Systems:** economy, diplomacy and alliances, warfare with conscripted armies and sieges, politics, and eras. The player can step in with god powers such as famine, plague, war, truce and alliance.
- **Architecture:** the simulation is plain C# with no Godot dependency. Godot only reads the `World` to draw it and sends player actions through `World.Apply`.
- **Deterministic:** all randomness comes from one seeded RNG (xoshiro256\*\*). A seed plus the log of god powers replays the same history, and saves store a state hash to check it.
- **Structured events:** the simulation emits event data, and a separate layer turns it into text.
- **Tests and tooling:** xUnit tests cover determinism, replay, save and load, and 400-year invariants. A headless runner simulates hundreds of years for balance experiments (about 20 seconds for 300 years with 8,000 people).
- **Tech:** C# / .NET 8, Godot 4.3 (.NET), GPU shaders for territory and water, sound effects synthesized in code.

Run on Windows with `.\play.ps1` (needs the .NET 8 SDK and Godot 4.3 .NET; see "필요한 것" below). Run the tests with `dotnet test`.

## 살아있는 세계

- **지형**: 1칸을 8×8 픽셀로 그린다. 초원의 풀포기와 꽃, 숲의 나무, 산봉우리와 눈, 구릉, 사막의 모래 언덕과 선인장, 해안 거품이 있고, 서로 다른 지형의 경계는 섞인다. 바다는 셰이더로 물결이 반짝인다 (`GroundArt.cs`, `ground.gdshader`).
- **사람**: 지도 위의 한 명이 진짜 한 명이다. 각자 배고프면 먹고, 농사짓고, 나무를 베고, 집과 밭을 짓고, 아이를 낳고, 늙어 죽는다. 땅이 모자라면 무리를 지어 새 마을을 세우러 떠난다. 세계 인구는 상한 없이 땅·출생·역병의 균형으로 5,000~10,000명에 머문다 (`docs/agent-sim-design.md`).
- **군대**: 전쟁이 나면 마을 사람이 징집되어 직접 걸어가 싸우고, 포위된 도시는 주민이 성벽에 오른다. 엄니족은 국경 너머로 약탈대를 보낸다.
- **전투**: 군대가 부딪히면 양쪽 병사가 맞붙어 칼을 휘두르고 진 쪽이 쓰러진다. 포위된 도시에는 화살이 날아든다 (`BattleLayer.cs`).
- **시점**: 가장 큰 나라의 수도 근처를 확대한 채로 시작한다. "전체 지도" 버튼이나 Home 키로 전체를 본다. 확대하면 국가 색이 옅어져 마을이 잘 보인다.
- **지형 붓**: 땅 올리기, 땅 낮추기, 숲 심기를 끌면서 칠한다. 도시는 건드리지 않고, 물에 잠긴 땅은 주인을 잃는다. 리플레이에 기록된다.
- **소리**: 칼 부딪힘, 전쟁 뿔나팔, 세계 최초 시대 팡파르, 동맹 종소리, 멸망 북소리, 신의 능력 소리, 잔잔한 배경 음향을 코드로 합성한다 (`AudioFx.cs`). 상단 "소리" 버튼으로 끈다.

## 동맹과 신의 개입

- **동맹**: 공동의 적이 있는 우호국끼리 동맹(최대 6개국)을 맺는다. 동맹국끼리는 싸우지 않고, 거리와 상관없이 자원을 교역하며 기술을 나눈다. 동맹국이 공격받으면 참전하고(동맹 참전), 동맹이 있는 나라는 쉽게 공격받지 않는다. 사이가 틀어지면 탈퇴하고, 둘 미만이 되면 해체된다. 지도에는 동맹국 수도를 잇는 점선으로 보인다.
- **신의 능력**: 풍요, 기근, 역병, 영감, 불화, 평화, 부족 창조에 더해 **전쟁**(두 나라를 차례로 클릭), **휴전**(전쟁 중인 두 나라), **동맹**(두 나라), **동맹 파기**(한 나라).
- **그림**: 외부 에셋 없이 코드 안의 픽셀 지도(`godot/scripts/Sprites.cs`)로 그린다. 종족마다 사람과 건물(인간 집·성, 실반 나무집, 바위족 산중 홀, 엄니족 천막)이 다르고, 도시 규모에 따라 4단계로 바뀐다. 옷과 지붕은 나라 색이다.

## 실행

```powershell
.\play.ps1            # 새 세계로 게임 실행
.\play.ps1 -Seed 42   # 같은 시드는 같은 역사를 만든다
.\play.ps1 -Editor    # Godot 에디터로 열기
.\play.ps1 -Sandbox   # 마을 하나만 있는 세계
```

조작: 끌어서 이동, 휠로 확대, 스페이스로 일시정지, 1·2·3으로 속도. 아래 도구줄로 신의 개입(풍요, 기근, 역병, 영감, 불화, 평화, 부족 창조).
국가 이름을 누르면 연표가 열리고, "여기까지의 역사"는 세계사를 장으로 나눠 보여준다.

## 구조

```
src/Chronicle.Sim/         시뮬레이션 (순수 C#, Godot 의존 없음)
  Core/        SimRng(xoshiro256**), GameData(JSON 로더)
  Data/        races.json, rules.json — 종족, 시대 트랙, 특성, 지형, 자원
  Map/         값 노이즈, 월드 생성
  Entities/    Nation, City, Army, Person, War
  Systems/     Economy, Diplomacy, Warfare, Politics, ChronicleKeeping
  Races/       IRaceRules: Human, Sylvan, Tusk (바위족 광맥 고갈은 맵 단위)
  Chronicle/   SimEvent(구조화된 사건), EventText(한국어 문장), NationText
  Commands/    GodPower 적용과 리플레이
  Save/        SaveGame (시드 + 명령 기록 + 상태 해시)
src/Chronicle.Sim.Tests/   xUnit: 결정론, 리플레이, 저장, 400년 불변식, 조사(josa)
src/Chronicle.Headless/    화면 없이 N년 실행해 통계와 주요 사건 출력
godot/                     Godot 4.3 .NET 프로젝트 (표현 계층)
  scripts/     Main(루프·입력), MapView(지형 텍스처·영토 셰이더·도시·군대),
               UnitLayer(표시용 유닛), LabelLayer(화면 공간 글자), Hud(UI)
  shaders/     territory.gdshader — 영토 채우기·국경·전선을 GPU에서
```

핵심 규칙:
- **시뮬레이션은 Godot을 모른다.** Godot은 `World`를 읽어 그리고, 신의 개입만 `World.Apply`로 넘긴다.
- **결정론.** 모든 난수는 `SimRng` 하나에서 나온다. 시드와 신의 개입 기록만 있으면 세계가 그대로 재현되고, 저장 파일도 그렇게 만든다.
- **사건은 구조화된 데이터.** 시뮬레이션은 문장을 만들지 않는다. `EventText`가 한국어로 옮긴다.
- **화면은 세계를 읽기만 한다.** 지도 위 사람은 모두 시뮬레이션 속 사람이고, 화면은 그들의 위치를 부드럽게 이어 그릴 뿐이다.
- **저장은 세계를 통째로.** 지금 상태를 그대로 저장해 0.5초 안에 불러오고, 시드와 신의 개입 기록도 함께 남겨 예비로 쓴다.

## 개발

```powershell
dotnet test                                   # 테스트
dotnet run --project src/Chronicle.Headless -c Release -- --seed 1 --runs 3 --years 500 --story
dotnet run --project src/Chronicle.Headless -c Release -- --runs 20 --csv out/balance.csv
```

헤드리스는 `--data 폴더`로 다른 races.json/rules.json을 읽을 수 있어 밸런스 실험에 쓴다.
300년 시뮬레이션은 약 20초 걸린다(사람 8,000명 기준).

스크린샷 자동화 (Godot 사용자 인자):

```powershell
Godot_v4.3-stable_mono_win64.exe --path godot -- --seed=42 --years=300 --speed=0 --focus=3.2 --shot=C:/temp/shot.png
```

## 필요한 것

- .NET 8 SDK (`tools/dotnet/`에 두면 `play.ps1`이 가장 먼저 찾는다. 없으면 `%LOCALAPPDATA%\Microsoft\dotnet`, `Program Files\dotnet` 순)
  - Claude 데스크톱 앱처럼 패키지 앱이 띄운 프로세스가 `AppData\Local`에 설치하면 다른 터미널에서는 보이지 않으니, 그럴 땐 `tools/dotnet`에 둔다.
- Godot 4.3 .NET 버전 (`tools/godot/` 아래에 풀어 두면 `play.ps1`이 찾는다. `tools/`는 git에 포함하지 않는다)
  - https://github.com/godotengine/godot/releases/tag/4.3-stable 의 `Godot_v4.3-stable_mono_win64.zip`
