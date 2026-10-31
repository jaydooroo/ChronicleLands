# 연대기의 대지 (Chronicle Lands)

종족별 문명이 정착하고, 과학을 발전시키고, 전쟁하며 역사를 쓰는 것을 지켜보는 관찰형 갓 시뮬레이션.
웹 프로토타입(v4)의 규칙을 C#으로 옮기고 Godot 4로 화면을 붙인 버전이다.

![전체 지도](docs/overview.png)
![확대 화면](docs/closeup.png)

## 실행

```powershell
.\play.ps1            # 새 세계로 게임 실행
.\play.ps1 -Seed 42   # 같은 시드는 같은 역사를 만든다
.\play.ps1 -Editor    # Godot 에디터로 열기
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
- **표시용 유닛은 결과에 영향이 없다.** 농부·상인·개척민은 자체 난수를 쓰는 화면 장식이다.

## 개발

```powershell
dotnet test                                   # 테스트 15개
dotnet run --project src/Chronicle.Headless -c Release -- --seed 1 --runs 3 --years 500 --story
dotnet run --project src/Chronicle.Headless -c Release -- --runs 20 --csv out/balance.csv
```

헤드리스는 `--data 폴더`로 다른 races.json/rules.json을 읽을 수 있어 밸런스 실험에 쓴다.
500년 시뮬레이션은 약 1초 걸린다.

스크린샷 자동화 (Godot 사용자 인자):

```powershell
Godot_v4.3-stable_mono_win64.exe --path godot -- --seed=42 --years=300 --speed=0 --focus=3.2 --shot=C:/temp/shot.png
```

## 필요한 것

- .NET 8 SDK
- Godot 4.3 .NET 버전 (`tools/godot/` 아래에 풀어 두면 `play.ps1`이 찾는다. 이 폴더는 git에 포함하지 않는다)
  - https://github.com/godotengine/godot/releases/tag/4.3-stable 의 `Godot_v4.3-stable_mono_win64.zip`
