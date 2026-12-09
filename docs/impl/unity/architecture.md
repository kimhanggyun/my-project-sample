# Unity 구현: 코드 구조

> 상태: **구현 선택 (잠정)** — 엔진 무관 설계는 [../../design/structure.md](../../design/structure.md), 구현 후보는 [decisions.md](decisions.md).
> 이 문서는 설계 뼈대를 Unity·C#으로 옮길 때의 클래스·폴더 구조다.

## 원칙

0. **규칙 계산의 수는 `Fix`(10진 고정소수점, 소수 4자리)** — float/double 금지 ([../core.md](../core.md)). 능력치 1~100, 소수점 허용. 화면 표시는 정수. **능력치 항목은 데이터로 정의**하고 코드는 이름으로 조회한다. 화면(View)은 표시용으로만 `Fix.ToDisplayDouble()`을 쓴다.

1. **시스템 하나 = 클래스 하나.** 각 시스템은 자기 책임만 가진다 (사기, 보충, 진형 …).
2. **규칙과 화면 분리.** 전투 규칙(Model)은 Unity에 의존하지 않는 순수 C#. 화면(View)은 Model의 상태와 이벤트를 받아 그리기만 한다.
3. **데이터 주도.** 숫자·이름·종류는 JSON. 코드는 규칙만 가진다.
3-1. **테마 분리.** 데이터 키는 영문 id, 화면 문구·그림은 테마 팩 ([theme.md](../../design/theme.md)). 옛날 전투 → 판타지 교체 시 규칙 코드는 그대로.
4. **확장은 "추가"로.** 새 명령·진형·승리 조건·전장 유형은 기존 코드를 고치지 않고 클래스나 데이터를 추가해 붙인다 (인터페이스 + 등록표).
5. **테스트 가능.** Model은 고정 시드 난수로 결정적으로 돌아가며, Unity 에디터 없이 단위 테스트한다.

---

## 0.5 규칙 코드 연결 (Step 1b, 확정)

- 규칙 코드는 `src/` 하나뿐이다. `src/`는 .NET 프로젝트이면서 **Unity 로컬 패키지** `com.myproject.gamecore`이기도 하다 (`src/package.json`). Unity 프로젝트는 `unity/Packages/manifest.json`에서 `"file:../../src"`로 가져온다. 복사본이 없으므로 한 곳만 고친다.
- 모듈마다 asmdef가 csproj 옆에 있다. 참조는 csproj의 프로젝트 참조와 같고, 규칙 어셈블리는 모두 `noEngineReferences: true` (UnityEngine 참조 불가). Newtonsoft는 Unity 패키지 `com.unity.nuget.newtonsoft-json`의 `Newtonsoft.Json.dll`.
- .NET 빌드 결과물은 `build/`로 나간다 (`src/Directory.Build.props`). Unity가 `obj`의 생성 파일을 컴파일하지 않게 하기 위해서다.
- `src/`에 파일·폴더를 추가하면 `python3 tools/unity_meta.py`로 `.meta`를 만든다 (경로에서 정해지는 GUID). `UnityPackageTests`가 빠진 `.meta`, asmdef·csproj 참조 불일치, manifest 연결을 CI에서 잡는다.
- IL2CPP 코드 제거로 리플렉션(세이브·데이터의 Newtonsoft)이 깨지지 않게 `unity/Assets/link.xml`에서 규칙 어셈블리를 보존한다.
- `unity/Assets/Tests/EditMode/GameCoreSmokeTests`: Unity(Mono)에서 데이터 검사와 step01 전투를 돌려 **.NET과 같은 상태 지문**인지 확인한다 (런타임과 무관한 결정성). 규칙·데이터를 바꾸면 기대값을 다시 계산한다.

## 0.6 화면 뼈대 (Step 1b-2, 임시 화면)

목적: 3D·아트 없이 **부팅 → 타이틀 → 메인 → 스토리 → 위임 출진 → 결과** 흐름을 Unity에서 끝까지 돌려 본다. 화면은 코드로 만든 uGUI(기준 1080×1920 세로)이며, 화면 디자인 단계에서 갈아 끼운다.

- 위치: `unity/Assets/Game/Scripts` (어셈블리 `Game.Unity`), `unity/Assets/Game/Editor` (`Game.Unity.Editor`, 에디터 전용).
- 조립 지점: `GameApp`(MonoBehaviour, Boot 씬에 하나) → `GameContext.Create(데이터, 설정, 세이브 저장소, 시간, 서비스 설정 파일)`.
  - 데이터: 에디터는 저장소의 `data/`·`config/`를 그대로 읽는다. 빌드는 빌드 직전(`IPreprocessBuildWithReport`)에 `Assets/GameDataBuild/Resources/GameData/`로 복사한 것을 `ResourcesDataSource`로 읽는다 (Android 압축 패키지 안에서도 동기 읽기). 복사본은 git에서 뺀다.
  - 세이브: `FileSaveStore(Application.persistentDataPath)` + `CampaignSaveService`. 없으면 `StartingKitService.CreateNewGame`.
  - 외부 서비스: `ServiceRegistry.WithBuiltIns()` + `config/services.development.json`(개발 빌드·에디터) 또는 `services.production.json`(출시 빌드). 실제 SDK 구현은 여기서 등록을 더한다.
  - 시간: `SystemTimeProvider`. 출진 시드도 시간 서비스에서 만든다.
- 화면: `GameScreen`을 상속해 추가한다 (`GameApp.Show(화면)`). 메인 화면의 탭 목록·순서·상태는 `data/Ui/mainTabs.json`, 탭 내용은 `ITabView` 구현을 탭 id로 등록 (`MainScreen.Views`). 등록이 없거나 `tobe`면 "준비 중". 탭 바는 가로 스크롤.
  - 화면은 보여주기·입력만 한다. 출진 준비·확정·결과 반영은 `StoryFlow.Prepare/Confirm/ApplyResult`, 전투는 `BattleSimulation`, 말풍선은 `SpeechPlanner`.
  - 전투 화면은 실제 시간에 맞춰 **몇 틱을 돌릴지만** 정한다 (×1/×2/×4, 일시정지, 끝까지). 틱 계산은 고정이므로 화면 속도·프레임이 결과를 바꾸지 않는다 (R-29). 프레임 시간(float)은 화면 진행에만 쓰고 규칙 계산에 넘기지 않는다.
  - 명령 패널 둘째 줄: [예약 켜기/끄기 (개수)] [휴식] [협공 대기]. 예약을 켜면 빈 땅·적 누름과 휴식·협공이 지금 명령 뒤에 들어가고, 3D 전장에 경유 지점 표식과 이어진 경로선이 보인다. 협공 대기를 오래 하면 전장 아래에 "계속 기다릴까요?" [계속 대기] [공격].
  - 직접 지휘 (출진 화면의 [직접 지휘]): 3D 전장(화면 대부분) + 선택 군단 패널(접기·펴기: 정보 한 줄 / 명령 한 줄 + 스킬 한 줄) + 하단 [전군 진군]·군단 카드(누르면 선택 + 카메라 이동). 전황은 전장 위 알림, 대사·말풍선은 깃발 위. 입력은 모두 `BattleControl`을 거친다. 일시정지 중에도 명령할 수 있고 다음 틱에 적용된다.
  - 3D 전장 첫 단계 (`Scripts/Battle3D`, 아트 없이 단순 도형):
    - `BattleField3D`: 지형 텍스처 바닥(`FieldTexture`, 칸 = 픽셀, 안개 3단계·불 반영), 군단 깃발(기수), 병사(정육면체, `Graphics.RenderMeshInstanced`, 군단 방향으로 정렬), 선택 링, 이동 목적지 표식, 남은 이동 경로선, 지정 중인 스킬의 사거리 원, 안 보이게 된 적의 마지막 목격 위치(흐린 깃발). 보이지 않는 적은 그리지 않는다.
    - 지형 높이: 지형 규칙의 `height`(언덕 1, 산·절벽 2) × 0.8을 꼭짓점마다 맞닿은 칸의 평균으로 → 완만한 경사. 좌표는 전장 (x, y) → 월드 (x, 지형 높이, 깊이 − y). 누른 위치는 그 자리 높이의 평면과 몇 번 다시 만나 보며 맞춘다.
    - `MiniMapView`: 전장 오른쪽 위. 같은 지형 텍스처 + 보이는 군단 점 + 카메라 중심. 누르거나 끌면 카메라가 그곳으로.
    - 화면 병사 수는 `SoldierRatio`(R-28, `balance.display.soldierBudget`)로 한 전투 안에서 같은 비율.
    - `BattleCameraRig`: 고정 쿼터뷰(각도 고정·회전 없음), 끌기 이동, 두 손가락·휠 확대, 전장 안으로 제한.
    - `GestureArea`(uGUI 이벤트): 누름·한 손가락 끌기·두 손가락 확대를 구분. 누른 화면 위치는 땅과의 교점 → 전장 좌표 → `BattleControl.Tap`.
    - 카메라는 전장 영역(UI 사각형)에만 그린다. 그동안 화면 전체 배경을 끈다 (`GameApp.SetBackdrop`).
    - 재질: `Resources/Materials/GameLit.mat`(URP Lit, 인스턴싱 변형 포함)을 복사해 색만 바꾼다. Resources에 두어야 빌드에서 셰이더가 빠지지 않는다.
    - 연출 (`BattleEffects3D` + `BattleField3D`): 소부대 위치는 직전 틱 → 지금 틱 사이를 보간해 부드럽게 움직인다. 걷는 소부대는 위아래로 흔들리고, 근접 공격 중이면 대상 쪽으로 찌르며, 맞고 있는 군단은 몇 명씩 밝게 깜빡인다. 원거리 공격은 포물선 화살, 불타는 칸은 깜빡이는 불꽃과 불티, 스킬 사용은 퍼지는 파동, 말풍선·대사는 깃발 위에 몇 초 뜬다.
      - 연출 시계는 화면이 넘긴다 (일시정지면 멈추고 배속이면 빨라진다). 연출은 전투 상태를 읽기만 한다.
      - 소부대의 이번 틱 공격 대상(`SubUnitState.AttackTarget`)은 화면용 정보다. 규칙 계산·상태 지문에 쓰지 않는다 (`DisplayInfoTests`, 기준 전투 지문 그대로).
    - 임시 아트 (`ArtCatalog`, `Resources/Art/catalog.json`): 병종별 병사 모델·지형 소품을 목록에서 찾고, 없으면 단순 도형 ([art.md](art.md)).
    - 아직 없는 것: 애니메이션·깃발·장수 모델, 소부대 진형 모양 그대로의 배치(지금은 소부대 위치 중심 격자), 스킬 효과 범위(반경) 미리보기, 전사 연출.
  - 결과를 반영하면 바로 저장한다. 전투 중에 앱을 끄면 출진(군량 차감)은 저장되지 않은 상태로 남는다 (전투 이어하기는 이후 단계).
- 전투 직전 대결 (`ContestScreen`, battle.md 2.7): [직접 지휘]로 출진했고 대결이 일어나면(스텝이 허용 + 두 대장의 능력치 차이 조건 + 확률) 대사 뒤에 대결 화면. 라운드마다 행동을 고르고(필살은 기운이 가득 찼을 때만), 5초(화면 값) 안에 안 고르면 시드 난수로 골라 기록한다. [자동]은 남은 라운드를 전투와 같은 AI에 맡긴다. 계산은 `Game.Flow.ContestPlay`가 고른 기록을 넣고 전투를 다시 만들어 읽는다 — 앞 라운드는 앞 선택에만 달려 바뀌지 않고, 같은 기록이 전투에 들어가 리플레이와 같다 (R-29, `ContestPlayTests`). 위임 출진이면 AI가 고른다.
- 온라인 (`Scripts/Online/UnityWebTransport`, `GameContext.StartSync/SubmitBattle`): 서비스 설정 `online` = off / fake / http. 타이틀에서 동기화, 전투 뒤 서버 확인 ([../server.md](../server.md) 5장).
- 시작 흐름 (`Screens/StartupScreens`, `GameApp.NextStartup`): 스플래시 → 로그인 → 약관 → 타이틀. 다음 단계는 `StartupFlow.Next`가 정한다 (전에 쓴 로그인 수단이면 자동 로그인, 동의한 약관 판이면 건너뜀). 기록은 기기 저장소 `startup`.
- 위치 (`Scripts/Online/UnityLocationService`, 설정 `location = device`): 한 번만 켜고 끄는 기기 GPS. Android 권한 요청, iOS 안내 문구(ProjectSettings `locationUsageDescription`). Input.location(구 입력)을 쓰므로 Active Input Handling = Both.
- 영토 (`Screens/TerritoryScreens`, 위치 서비스가 켜져 있을 때): [내 위치 확인] → 지금 지역과 공격할 수 있는 지역 ([../../design/content/territory.md](../../design/content/territory.md) 8.1).
- 고용 (`Screens/HiringScreens`, 온라인일 때만): 고용 탭 = 등록 목록(장수/부대), 내 등록 해제, [내 것 등록] → 가격 정하기(추천 가격에서 10%씩, 최대 = 추천 × 상한), [우편함] → 받기(행동 `mail.claim`). 스토리 출진 화면의 "고용" 카드에서 [장수 고용]/[부대 고용] → 등록과 넣을 군단을 고르면 `HireDraft`가 편성 사본을 만든다 (장수 = 그 군단의 지휘관 교체, 부대 = 첫 빈 칸, 인원은 등록 인원·장수 한도 남은 자리 중 작은 쪽). 가짜 서버(fake)는 `data/Dev/fakeHireMarket.json`의 예시 등록을 보여준다.
- 부대 편성 탭 (`FormationScreens.cs`): 군단 목록 → 군단 편집(장수·진형·역할 바꾸기, 칸 6개) → 부대 고르기. 편집은 `FormationEditor` 사본(`GameContext.Formation`)에, [저장]은 검사 통과 시에만. 보유 부대 목록에서 징병·모병(+500)·치료(군량/돈) (`TroopService`).
- 문구: 화면 문구는 테마 문자열의 `ui.*` 키. `UnityPackageTests`가 화면 코드의 `ui.*` 키가 문자열 파일에 있는지 확인한다.
- 에디터 메뉴 `Game ▸ Setup Boot Scene`: Boot 씬(카메라 + GameApp)을 만들어 빌드 목록 맨 앞에 두고 세로 화면으로 설정한다. `Game ▸ Copy Data For Build`, `Game ▸ Open Save Folder`.
- `unity/Assets`의 `.meta`도 `python3 tools/unity_meta.py`로 만든다 (Unity가 만든 것은 그대로 둔다). `UnityPackageTests`가 빠진 `.meta`를 잡는다.
- 한글 글꼴: 지금은 내장 글꼴 + OS 글꼴 대체. 정식 글꼴(라이선스 확인)은 화면 디자인 단계에서 넣는다.

## 1. 어셈블리(모듈) 구성

의존 방향은 위에서 아래로만 흐른다.

```
Game.UI ─────────┐
Game.Battle.View ┼─▶ Game.Battle.Model ─▶ Game.Data ─▶ (없음)
Game.Core ───────┘          ▲
Game.Tests ─────────────────┘
```

| 어셈블리 | 내용 | Unity 의존 |
|---|---|---|
| Game.Data | JSON과 1:1 데이터 클래스, 덮어쓰기 병합 | 없음 |
| Game.Battle.Model | 전투 규칙, 시스템, AI, 결과 계산 | **없음** |
| Game.Progression | 경험치·레벨·능력치 계산 | 없음 |
| Game.Campaign | 스텝 진행, 장수 상태, 포로·구출·등용 | 없음 |
| Game.Economy | 군량 등 자원, 앱 결제 (Google Play / App Store) | 결제 구현부만 있음 |
| Game.Auth | 로그인, 게스트, 계정 연동 | 플랫폼 로그인 구현부만 있음 |
| Game.Ads | 보상형 광고, 띠 배너, 광고 동의 | 광고 SDK 구현부만 있음 |
| Game.Theme | 테마 선택, 문자열, 테마 에셋 | 에셋 로딩부만 있음 |
| Game.Online | 용병 등록·고용, 이력, 전투 기록 제출 | 없음 (서버 통신은 인터페이스 뒤) |
| Game.Core | 부트, 씬 전환, 세이브, 설정, 데이터 로딩 | 있음 |
| Game.Battle.View | 3D 표시, 카메라, 병사 풀링, 입력 | 있음 |
| Game.UI | 타이틀, 설정, HUD, 결과 화면 | 있음 |
| Game.Tests | Model·Progression 단위 테스트 | 테스트 프레임워크 |

```
Assets/
├─ Scripts/
│   ├─ Data/
│   ├─ Progression/
│   ├─ Battle/Model/
│   ├─ Battle/View/
│   ├─ Core/
│   └─ UI/
├─ Tests/
├─ Scenes/          Boot(스플래시·로그인), Title, Main(하단 탭), Battle, Result
├─ Themes/<테마>/     테마별 그림·모델·UI 스킨·사운드
└─ (빌드) Resources/GameData/data/ Rules/ (공통 규칙) + Themes/<테마>/ (이름·스토리·장수 등)
```

---

## 2. Game.Data

| 클래스 | 역할 |
|---|---|
| `StatDefinition` | 능력치 정의: id, 표시 이름, 최소·최대, 기본값 (`stats.json`) |
| `StatBlock` | 이름-값 목록으로 된 능력치 묶음. 장수·소부대·병종 공통 |
| `GeneralData` | 장수 능력치(`StatBlock`: 통솔·무력·지략 …), **등급**, 성향, 성장률, **기본 스킬**, 스킬 칸, 특성 태그, 숙련 진형, 뽑기 목록 |
| `GachaPoolData` | 뽑기 목록·등급별·장수별 확률, 보장·천장 규칙 (확률 표시 화면이 그대로 읽음) |
| `SkillData` | 스킬: 요구 능력치, 비용, 재사용 대기, 대상, 효과 목록 |
| `InfluenceRuleData` | 장수 능력치 → 소부대 능력치 영향 계수 |
| `TroopTypeData` | 병종: 단계, 상위 병종, 승급 조건, 태그, 기본 능력치(`StatBlock`) |
| `TroopMatchupData` | 태그 간 상성 배율 |
| `FormationData` | 진형: 6개 슬롯 상대 위치, 특성치(정면 폭·돌파력·측면 방어·이동 속도·응집력·전환 시간) |
| `FormationMatchupData` | 진형 상성표와 배율 |
| `TraitData` | 특성: 계열, 희귀도, 조건부 보정 목록, 중첩 그룹 (`traits.json`) |
| `TemperamentData` | 성향: 퇴각 기준, 대결 응답·행동 경향, AI 경향 |
| `TerrainData` | 지형 부품: 이동속도, 방어 보너스, 통과 가능 |
| `MapData` | 맵: 크기, 규칙 격자(지형 부품·높이), 오브젝트, 출현 지점, 목표 구역, 바람·날씨·안개 기본값, 테마 화면 참조 |
| `TerrainPartData` | 지형 부품: 이동 비용, 방어, 시야, 은신, 높이, 통과, 폭, 상태 변화 |
| `MapVisualBuilder` (View) | 규칙 격자 → 테마 3D 모델 자동 배치 |
| `BalanceData` | 공통 수치: 데미지 공식 상수, 퇴각 기준, 일기토 조건, 화면 병사 상한 |
| `LevelTableData` | 레벨별 필요 경험치, 레벨 상한 |
| `StepData` | 스텝별 전투 설정 (전투명, 세력, 맵, 군단, 이벤트, 보상, 덮어쓰기) |
| `DialogueData` | 대사 목록 |
| `RuleFlags` | 규칙 스위치(true/false) 묶음. 공통 → 스텝 → 규칙 세트 순으로 병합. 각 시스템은 실행 전에 자기 스위치를 확인 |
| `BalanceResolver` | `BalanceData` + `StepData.overrides` → 그 스텝에 적용할 최종 수치 |
| `CorpsLimitResolver` | 군단 수 결정: 스텝 값 → 맵 값 → 기본값(3), 출현 지점 수로 상한 |

---

## 3. Game.Battle.Model

### 3.1 상태 객체

| 클래스 | 역할 |
|---|---|
| `BattleState` | 전투 전체 상태 (시간, 양측, 전장) |
| `Side` | 진영: 대장, 군단 목록 |
| `Corps` | 군단: 장수, 총병력, 예비 병력, 사기, 진형, 군단 명령, 명령 예약(`CorpsOrderQueue`) |
| `CorpsOrderQueue` | 순서대로 실행할 명령 목록 (예: 이동 → 스킬). 항목: 진군·이동·강행·공격 이동·경유·스킬·진형·휴식·협공 대기·후퇴 |
| `SubUnit` | 소부대: 슬롯(`SlotPosition`), 병종, 능력치(`SubUnitStats`), 현재 행동, 화면 병사 목록 |
| `SubUnitStats` | 소부대 최종 능력치. `StatBlock` 기반이라 항목이 늘어나도 클래스 수정 없음 |
| `StatModifier` | 보정 1개: 출처, 대상 능력치, 더하기/곱하기 값 |
| `CommandAuthority` | 장수 능력치 → 규율·용맹 계산, 지휘 범위, 반응 지연, 독자 행동 확률 |
| `StatModifierPipeline` | 기본 능력치에 `StatModifier` 목록(장수 영향·진형·명령·특성·스킬)을 순서대로 적용 |
| `Soldier` | 화면 병사 1명: 위치, 목표, 전열/후열 위치. **체력 없음** (전투는 병력 숫자로 계산) |
| `TroopRepresentation` | 병력 ↔ 화면 병사 비율(N), 손실 누적에 따른 병사 쓰러짐 처리 |
| `BattleGeneral` | 전투 중 장수: 레벨 반영된 최종 능력치, 상태(정상·퇴각·부상·포로) |
| `Battlefield` | 지형 격자 조회 (이동 비용, 방어 보너스, 시야 보정) |
| `VisibilityGrid` | 진영별 격자 칸의 상태: 미탐색 / 탐색됨 / 보임 |
| `SideKnowledge` | 진영이 알고 있는 적 목록과 마지막 목격 위치 (아군 전체 공유, AI 판단에 사용) |
| `SlotPosition` (enum) | Vanguard, Center, LeftWing, RightWing, LeftGuard, RightGuard |

### 3.2 진행

| 클래스 | 역할 |
|---|---|
| `BattleSimulation` | 고정 간격 틱(`Tick(dt)`)으로 시스템들을 순서대로 실행 |
| `BattleClock` | 일시정지, 배속(1~3배), 제한 시간 |
| `BattleContext` | 시스템들이 공유하는 상태·규칙·난수·이벤트 버스 |
| `CommandLog` | 플레이어·AI 명령을 틱 번호와 함께 기록 (서버 재현·리플레이용) |
| `ReplayRecord` | 전투 설정 + 시드 + `CommandLog` + 규칙·데이터 버전 (녹화 파일) |
| `ReplayPlayer` | 녹화를 같은 Model로 다시 돌려 재생 (배속, 카메라, 시점, 안개 끄기) |
| `ExplorationMemory` | 스텝별 확보한 시야 저장, 재도전 시 초기 보임 상태로 적용 |
| `BattleEventBus` | Model → View 알림 (교전 시작, 병사 사망, 군단 퇴각, 대사 …) |
| `BattleFactory` | `StepData`(적군·맵) + 플레이어 편성 → `BattleSetup` → `BattleState` 생성 |

### 3.3 시스템 (각각 `IBattleSystem` 구현)

```csharp
public interface IBattleSystem { void Tick(BattleContext ctx, float dt); }
```

| 시스템 | 책임 |
|---|---|
| `CommandSystem` | 군단의 명령 예약(`CorpsOrderQueue`)을 순서대로 실행 |
| `FormationSystem` | 장수 위치·방향 기준으로 소부대 진형 자리 계산, 진형 변경·회전, 좁은 길에서 종대 전환 |
| `SubUnitAISystem` | 소부대마다 행동 후보 점수를 매겨 가장 높은 행동 선택 (능력치 기반 자율 판단) |
| `TargetingSystem` | 선택된 행동에 따라 병사 단위 공격 대상 선정 |
| `CorpsNavigator` | 장수 기준 군단 경로 탐색 (지형 비용, 다른 군단은 움직이는 장애물) |
| `MovementSystem` | 소부대는 진형 자리를, 병사는 소부대를 따라 이동. 병사 간 밀어내기 회피 |
| `CombatSystem` | 교전 판정, 병력 숫자에 피해 적용 (`DamageCalculator` 사용) |
| `ReinforcementSystem` | 사망한 화면 병사를 예비 병력에서 보충 |
| `VisionSystem` | 소부대별 시야 계산 → 진영별 보임 격자(아군 전체 공유), 마지막 목격 위치 갱신. 일정 주기로 실행 |
| `RangedAttackSystem` | 사거리(능력치 + 보정) 안의 보이는 적에게 원거리 공격, 곡사, 오사 옵션 |
| `StealthSystem` | 은신 상태 관리: 간파 스킬(범위는 탐지 능력치 보정)·공격·숨은 곳 소멸 시 노출 |
| `MoraleSystem` | 사기 증감 (손실, 기습, 문관 피격, 일기토, 주변 퇴각·포로). 사기 보정은 `MoraleModifier`(가산)로 피해 계산에 반영 |
| `WeatherSystem` | 바람(방향·세기, 사거리·이동 보정)과 날씨(무더위·혹한·비·안개·강풍) 보정, 변화 이벤트 |
| `SupplySystem` | 군단 군량 소비(병력 × 병종 하루 소비량 × 경과 일수, 1분 = 7일, 게임 시간 기준), 바닥 시 사기 하락 → 퇴각, 종료 시 포획 가능 군량 집계 (궤멸·포로 군단 전량, 퇴각 군단은 생존 병력 비율만큼 제외) |
| `RetreatSystem` | 퇴각 판정(사기·병력 기준 + 장수 성향, 후퇴 명령), 퇴각 이동, 전장 이탈 처리 |
| `CaptureSystem` | 장수 포위 판정(방향 비율·주변 아군 병력), 포로 확률 누적, 무력 기반 탈출, 포로 시 군단 궤멸 |
| `SkillSystem` | 스킬 사용 조건 확인, 책략 점수(= 지략)·비용·전투당 횟수 관리, 준비 시간, 효과 실행 (위임 시 자동 사용) |
| `InfluenceSystem` | 장수 능력치를 영향표·지휘 범위에 따라 소부대 보정으로 변환 |
| `AISystem` | 적 군단과 위임 상태의 아군 군단에 **군단 명령**을 내림. 내부: `CommanderAI`(작전 방침·페이즈·역할·협공), `CorpsAI`(성향별 행동 점수), `GeneralDecision`(스킬·대결·퇴각), `AIDifficultyProfile`, `StepScriptRunner`(스텝 연출) |
| `EventTriggerSystem` | 스텝 JSON의 이벤트(대사, 증원) 조건 감시 |
| `VictorySystem` | 승리·패배 조건 판정 → 종료 |

전투 시작 전 단계:

| 클래스 | 책임 |
|---|---|
| `ContestEngine` | 대결 공통 엔진: 일기토·논쟁 (행동·결과표는 `contests.json`). 라운드 진행 — 지금은 연습 대결만 (전투 중 발생 판정 · 전투 영향은 옛 전투와 함께 지움) |

### 3.4 확장 지점 (인터페이스 + 등록표)

JSON에 적힌 문자열 id로 구현 클래스를 찾는다. 새 종류는 클래스를 만들고 등록만 하면 된다.

| 인터페이스 | 구현 예 | JSON 키 |
|---|---|---|
| `ICorpsCommand` | Charge, Attack, HoldFormation, Wall, Defend, Retreat | 명령 id |
| `ICorpsOrder` | MoveOrder(지점 이동), AttackOrder(대상 적 군단), SkillOrder(스킬 사용), ApproachThenSkill(접근 후 사용) | 입력에서 생성 |
| `ISkillTargeting` | Self, AllyCorps, EnemyCorps, Point, Area, Direction | `skills.json`의 `target.type` |
| `IDamageModifier` | 병종 상성, 측면·배후, 지형, 진형 상성, 진형 돌파력, 용맹, 사기 | `balance.json`에서 on/off·보정값(%p) |
| `ICorpsAI` | Aggressive, Defensive, DefendWall, Delegate | `"ai"` |
| `IVisionModifier` | 병종, 장수, 지형(언덕·숲), 진형·명령, 날씨 | 보정 목록으로 시야·탐지에 적용 |
| `ISubUnitBehavior` | HoldFormation(진형 위치 유지), EngageNearest(반경 내 최근접 처리), EngageFavorable(유리한 상대), FillGap(빈 곳 메우기), SupportAlly(아군 지원), Flank(측면·배후), Retreat | 행동 목록·가중치는 `balance.json` |
| `IVictoryCondition` | DefeatCommander, CaptureCastle, Survive, TimeOver, SupplyExhausted(군량 소진), HoldZone(구역 점령), DestroyStructure(수용소 파괴) | `"victory"`, `"defeat"` |
| `ISkillEffect` | Damage, Buff, Debuff, Morale, Disrupt(진형 혼란), Move, Stealth(매복), SurpriseAttack(기습) … | `skills.json`의 `effects[].type` |
| `ISkillCondition` | StatAtLeast(지략 ≥ 70), LevelAtLeast, TroopTag … | `skills.json`의 `requires` |
| `IBattleTypeRules` | FieldRules(야전), SiegeRules(성새전), NavalRules(수상전) | `"battleType"` |

`DamageCalculator`는 등록된 `IDamageModifier`들의 보정값(%p)을 **더한 뒤** 상·하한을 적용하고, 기본 피해에 한 번만 곱한다 (가산 방식). 새 보정 요소는 Modifier 하나를 추가하면 된다. 결과와 함께 보정 내역(어떤 요소가 몇 %p)을 반환해 조정 패널과 시뮬레이터에서 볼 수 있게 한다.

### 3.5 소부대 자율 판단 구조

```csharp
public interface ISubUnitBehavior {
    string Id { get; }
    float Score(SubUnit unit, BattleContext ctx);   // 지금 이 행동이 얼마나 적절한가
    void Execute(SubUnit unit, BattleContext ctx, float dt);
}
```

- `SubUnitAISystem`이 매 판단 주기마다 각 행동의 `Score`를 계산하고 가장 높은 행동을 실행한다.
- 점수에는 소부대 능력치가 반영된다. 예: `FillGap`은 판단력이 낮으면 점수가 거의 0이라 기본 부대는 고르지 않는다.
- 군단 명령은 `SubUnitStats`에 보정을 거는 방식으로만 영향을 준다. 그래서 명령과 행동이 서로 독립적이다.
- 새 행동은 `ISubUnitBehavior` 구현 클래스를 추가하고 등록하면 된다.

### 3.6 입구와 출구

| 클래스 | 역할 |
|---|---|
| `BattleSetup` | 전투 시작에 필요한 모든 값. 지금은 스텝 JSON에서, 나중에는 전략 화면에서 만든다 |
| `BattleResult` | 승패, 군단별 남은 병력·**사망·부상 수**, 장수 상태(퇴각·포로), 공적(격파 수·생존·승리 기여), 포획 군량 |
| `BattleResultBuilder` | 종료 시점의 `BattleState` → `BattleResult` |

---

## 4. Game.Progression (스텝별 레벨링)

플레이어 장수는 스텝을 거치며 성장하고, 적은 스텝 JSON에서 레벨을 지정한다. **양쪽 모두 같은 계산기**를 써서 밸런스를 일관되게 맞춘다.

| 클래스 | 역할 |
|---|---|
| `GeneralProgress` | 세이브되는 장수 성장 상태: 레벨, 경험치 |
| `StatCalculator` | 기본 능력치 + 성장률 × 레벨 (+ 스텝 배율) → 최종 능력치 |
| `ExpCalculator` | `BattleResult`의 공적 + 스텝 보상 배율 → 장수별 획득 경험치. 스위치 `battleLevelUp`이 켜졌을 때만, 낮은 배율로 |
| `LevelUpService` | 경험치 반영, 레벨업 처리, 레벨 상한 적용, 레벨업 내역 반환 |
| `TroopProgress` | 부대 성장 처리 (`UnitRoster`의 부대에 대해): 승급, 훈련도, 결속 |
| `CohesionService` | 승리·패배 시 결속 증감 (스위치 `cohesionGain`), 결속 → 상태이상 회복·저항 보정 |
| `PromotionService` | 승급 조건 확인 → 상위 병종으로 승급 |
| `GrowthCounterStore` | 장수·부대별 기록 카운터 (일기토 승·패·연승, 전투 승리 수 등) |
| `SecretRewardService` | 숨은 보상 조건 판정 (전투 결과·명령 기록·카운터), 계정당 1회 기록, 발견 연출 요청 (`secrets.json`) |
| `GrowthRuleEngine` | `growthTracks.json`의 조건 → 보상 적용 (능력치, 스킬·진형, 특성, 칭호, 자원) |
| `ProgressionReport` | 결과 화면에 보여줄 부대 결속 변화, 장수 경험치·레벨업(스위치), 숨은 보상 |

스텝별로 설정할 수 있는 값 (`StepData`):

| 값 | 의미 |
|---|---|
| `corps[].level` | 적 군단 장수 레벨 |
| `enemyStatMultiplier` | 적 능력치 배율 |
| `rewards.exp`, `rewards.expMultiplier` | 기본 경험치, 배율 |
| `rewards.levelCap` | 이 스텝까지 오를 수 있는 레벨 상한 |
| `recommendedLevel` | 권장 레벨 (표시용) |

흐름:

```
StepData ─▶ BattleFactory ─(StatCalculator)─▶ 전투 ─▶ BattleResult
                                                        │
                       SaveData ◀─ LevelUpService ◀─ ExpCalculator
```

---

## 4.5 Game.Campaign (전투 밖 진행 상태)

전투 결과를 받아 스토리 진행·장수 상태를 관리한다. 전투 모듈은 결과만 넘기고, 이후 처리는 여기서 한다.

| 클래스 | 역할 |
|---|---|
| `CampaignState` | 스텝 해금 상태, 장수 상태 목록, 열려 있는 구출 전투 |
| `GeneralStatus` | 장수 상태: 출전 가능 / 포로(수용소 id) / 등용됨 |
| `PrisonCampData` | 수용소: id, 이름, 소속 세력, 구출 전투 데이터(맵·수비 병력) |
| `CaptivityService` | 아군 장수 포로 처리 → 수용소 배정, 구출 기한(기본 30일) 설정, 구출 전투 생성, 구출 성공 또는 기한 경과(자동 석방) 시 복귀 |
| `PrisonerDecisionService` | 적 장수 포로 처리: 등용(성공률 계산, 실패 시 감금 유지·재시도 대기시간) / 해방(보상 지급) |
| `ITimeProvider` | 현재 시각 조회 한 곳 (기기 시계 → 나중에 서버 시간으로 교체) |
| `CaptivityTimerService` | 구출 기한, 등용 재시도 대기시간 계산 |
| `IRecruitRule` | 등용 가능 여부(`recruitable`)와 성공률 계산 규칙 (성향·충성 등). 규칙 추가로 확장 |
| `RosterService` | 출전 가능한 장수 목록 (포로 제외, 등용 장수 포함) |
| `TroopManagementService` | 군단 병력 한도(통솔 기반 5,000~20,000), 징병(군량)·모병(돈), 치료(절반 비용), 부상병 시간 회복 |
| `UnitRoster` | 세이브되는 **보유 부대 목록**. 부대마다 병종·병력·부상병(회복 시각)·훈련도·결속·익힌 진형 |
| `CorpsComposition` | 편성: 장수 + 소부대 칸 6개 → 부대 id. 합계 ≤ 장수 통솔 한도, 한 부대는 한 군단에만 |
| `StartingKitService` | 새 게임 시 `startingKit.json`대로 장수 3명·군단·진형·스킬·군량·기본 편성 지급 |
| `FormationPresetStore` | 상황별 편성(야전·공성·공격·수비) 저장·조회 |
| `UnlockService` | 배운 진형·스킬 목록 (초기 지급 + 스토리 보상 + 나중에 키우기) |

## 4.6 Game.Economy (자원·결제)

| 클래스 | 역할 |
|---|---|
| `Wallet` | 보유 자원 (군량 `supply`, 돈 `gold`, 뽑기 재화 `gem` …). 자원 종류는 데이터로 정의해 추가 가능 |
| `SupplyService` | 출진 군량 자동 계산(기본 3분 분량)·증감, 차감, 전투 후 남은 군량 반환, 적 군량 포획분 지급, 패키지 보유 시 시간 회복 |
| `IStoreService` | 앱 결제 추상화. 구현: `UnityIapStoreService` (Google Play + App Store). 테스트용 `FakeStoreService` |
| `IReceiptValidator` | 결제 영수증 검증. 처음에는 기기 검증, 나중에 서버 검증으로 교체 |

- 결제 상품 목록은 데이터(`products.json`)로 둔다.
- 결제 연동과 서버 검증은 추후 단계. 지금은 인터페이스 자리만 둔다.

## 4.7 Game.Auth (로그인)

| 클래스 | 역할 |
|---|---|
| `IAuthService` | 로그인 추상화: 자동 로그인, 게스트 로그인, 계정 연동, 로그아웃 |
| `LocalGuestAuthService` | 서버 없는 동안 쓰는 기기 게스트 계정 (Step 1) |
| `UgsAuthService` | 서버 도입 후: Unity Gaming Services 인증 (게스트 + 연동) |
| `IPlatformSignIn` | 로그인 수단. 출시 구현: `GooglePlayGamesSignIn`, `GameCenterSignIn`, `AppleSignIn`. 나중에 `KakaoSignIn` 등을 추가 |
| `SignInProviderRegistry` | 플랫폼별로 보여줄 로그인 버튼 목록 (데이터). 새 로그인 수단은 구현 추가 + 목록 등록 |
| `AccountLinkService` | 게스트 계정에 구글/Apple 계정 연동 |

## 4.8 Game.Ads (광고)

| 클래스 | 역할 |
|---|---|
| `IAdService` | 광고 추상화: 초기화, 동의 상태 반영 |
| `IRewardedAdService` | 보상형 광고 보기 → 끝까지 본 경우만 보상 콜백. 구현: LevelPlay / AdMob, 테스트용 `FakeRewardedAd` |
| `IBannerAdService` | 띠 배너 표시·숨김, 배너 높이 알려주기 (화면 배치 조정용) |
| `AdRewardService` | 보상 지급(군량), 하루 최대 횟수, 재시청 대기시간 관리 (`ITimeProvider` 사용) |
| `AdPlacementData` | 광고 위치·보상량·횟수 제한 데이터 (`ads.json`) |
| `AdConsentService` | 아이폰 추적 허용 요청(ATT), 지역별 광고 동의 |

- 서버 도입 후에는 광고 보상 **서버 검증**(광고망이 서버로 보상 완료를 알려주는 방식)으로 바꿔 부정 보상을 막는다.
- 광고 제거 구매 시 배너를 끈다. 배너 표시 규칙·광고 제거 상품은 [ads.md](../../design/content/ads.md) 참고.

| 추가 클래스 | 역할 |
|---|---|
| `BannerVisibilityController` | 현재 화면·광고 제거 상태로 배너 표시 결정 (탭 화면에서만 노출) |
| `AdRemovalEntitlement` | 광고 제거 권한: 영구 / 만료 시각 (30일 이용권, 중복 시 기간 연장) |
| `PurchaseHandler` | 구매 완료 → `products.json` 효과 적용, 구매 복원 |

## 4.9 Game.Theme (테마)

원칙은 [theme.md](../../design/theme.md).

| 클래스 | 역할 |
|---|---|
| `ThemeManager` | 사용할 테마 선택 (빌드 설정 또는 앱 설정), 테마 데이터 경로 제공 |
| `ILocalizedText` / `StringTable` | `nameKey` → 화면 문구 (테마 × 언어) |
| `ThemeAssetProvider` | 초상화, 3D 모델, 아이콘, UI 스킨, 사운드를 테마 폴더에서 로딩 |
| `RuleDataMerger` | 공통 규칙 데이터 + 테마별 덮어쓰기 병합 (`BalanceResolver`와 같은 방식) |

- 규칙 코드(전투·성장·경제)는 영문 id만 다루고, 화면 문구·그림은 항상 이 모듈을 거친다.

## 4.10 Game.Online (용병 등록·고용)

기획: [content/hiring.md](../../design/content/hiring.md). 서버 필수.

| 클래스 | 역할 |
|---|---|
| `GeneralSnapshot` | 장수 등록용 복사본: 능력치·레벨·특성·스킬·진형 숙련. 버전 번호 |
| `UnitSnapshot` | 부대 등록용 복사본: 병종·병력·훈련도·부대 능력치·익힌 진형. 버전 번호 |
| `IListingService` | 내 장수·부대 등록(가격·지불 자원 지정)·갱신·해제, 등록 목록 검색·정렬 |
| `HirePriceAdvisor` | 전투력으로 추천 가격 계산, 최대 가격 제한 확인 |
| `IHireService` | 장수 고용 / 부대 고용(인원 지정, 고용자 군량으로 감당할 수 있는 인원·장수 병력 한도 확인, 1명당 가격 × 인원 지불), 출진 편성에 넣기, 하루 한도·대기시간 |
| `IBattleRecordService` | 전투 입력(시드·편성·명령 기록) 제출, 확정 결과 조회, 장수별 이력 조회 |
| `MercenaryHistory` | 장수·부대별 이력: 고용 횟수, 승·패·퇴각·포로, 평균 격파·손실, 최근 전투 (부대는 이끈 장수별 성적 포함) |
| `IGachaService` | 뽑기 (서버 결정, 개발용 로컬 구현) |
| `SkillBookService` | 스킬북 사용 → 요구 능력치 확인 → 스킬 칸에 습득 |
| `OwnerRewardService` | 등록자 보상 수령 (부대는 고용 인원 비례) |
| `BattleReplayVerifier` (서버) | 같은 C# Model로 전투 입력을 재현해 결과 확정 (조작 방지) |

- 전투 Model이 Unity에 의존하지 않는 순수 C#이고 결정적(고정 시드)이라, 서버에서 그대로 재현할 수 있다.
- 명령 입력을 시간 순서대로 기록하는 `CommandLog`를 전투 Model에 둔다.

## 5. Game.Core

| 클래스 | 역할 |
|---|---|
| `GameBootstrap` | 최초 실행: 서비스 생성, 데이터 로딩 후 `StartupFlow` 실행 |
| `StartupFlow` | 앱 시작 순서: 스플래시 → 버전 확인(`IVersionCheck`, 서버 전까지 건너뜀) → 로그인 → 약관 동의 → 타이틀 → 메인 |
| `ConsentService` | 첫 실행 약관 동의 기록 |
| `GameServices` | 서비스 묶음 (간단한 의존성 주입 지점) |
| `IDataRepository` / `JsonDataRepository` | JSON 로딩·캐시 (빌드: Resources, 에디터: 저장소 data/) |
| `ISaveService` / `JsonSaveService` | 세이브 슬롯 저장·불러오기 |
| `SaveData` | 현재 스텝, 장수별 `GeneralProgress`, `CampaignState`(장수 상태·포로·구출 전투), 플레이 기록 |
| `SettingsService` | 사운드, 배속 기본값, 언어 |
| `SceneFlow` | 씬 전환 (타이틀 → 메인 → 전투 → 결과 → 메인) |
| `StepFlow` | 스텝 진행 순서 관리. 나중에 전략 화면이 이 자리를 대신하거나 감싼다 |

---

## 6. Game.Battle.View / Game.UI

| 클래스 | 역할 |
|---|---|
| `BattleController` | Model과 View 연결: 틱 구동, 입력 → 명령, 이벤트 → 연출 |
| `CorpsView`, `SoldierView` | 3D 모델 표시, 애니메이션 |
| `SoldierPool` | 병사 오브젝트 재사용 (성능) |
| `QualityBudget` | 기기 품질 단계별 화면 병사 예산, 첫 몇 초 프레임 측정으로 자동 조정 |
| `SoldierLodRenderer` | 거리별 단순 모델, GPU 인스턴싱으로 대량 병사 표시 |
| `DebugTuningPanel` | (개발 빌드 전용) 전투 중 보정값 실시간 변경 |
| `BattleCameraController` | 드래그 이동, 핀치 확대, 연출 클로즈업 |
| `BattleInputController` | 터치 입력을 받아 터치·드래그·핀치로 구분 (`GestureRecognizer`) |
| `CorpsPicker` | 터치 지점에서 군단 찾기. 부대원 위치를 감싼 영역 + 여유 반경으로 판정, 겹치면 우선순위 적용. 병사마다 충돌체를 두지 않고 Model의 위치 데이터로 계산해 성능 확보 |
| `SelectionService` | 선택된 아군·적 군단(과 강조할 소부대)을 한 곳에서 관리. 변경 이벤트를 HUD·카드·3D 표시가 함께 구독 |
| `SelectionHighlightView` | 선택된 군단 부대원 발밑 링 표시 |
| `SoldierStatusVisuals` | 사기·버프·디버프·은신 상태를 병사 몸 색·테두리(셰이더 값)와 자세·동작으로 표시 |
| `CorpsRadialMenu` | 군단 원형 메뉴 (진군·대기·이동·스킬·진형·후퇴·위임), 이동 방식 선택 (이동·강행·공격·경유·스킬) |
| `AllAdvanceButton` | 전군 진군: 모든 군단을 기본 진군 목표로 |
| `CollapsiblePanel` | ③④ 패널 접기·펴기 |
| `GeneralSpeechSystem` (Model) | 전투 이벤트 → 말풍선 요청 생성 (보고·경고·외침), 우선순위·간격, 보고의 기본 동작·응답 시간 처리. **구현 전** — `speech.json`과 읽기 코드는 2026-12-08에 지움 (새 전투에 말풍선 없음) |
| `GeneralSpeechView` | 군단 카드 색 강조 + 말풍선 + 빠른 버튼 표시, (설정) 깃발 위 표시 |
| `OrderInputController` | 선택 상태에서 터치를 명령으로 변환: 적 → 공격, 빈 땅 → 이동 |
| `SkillTargetingController` | 스킬 지정 모드: 사거리·범위 미리보기, 대상 검증, 지점 스킬의 "이동만 / 도착 후 사용" 선택 |
| `OrderMarkerView` | 예약된 명령의 경로선과 목적지 표식 |
| `MinimapView` | 탭하면 펼치는 미니맵 (안개 반영) |
| `FogOfWarView` | 보임 격자를 텍스처로 그려 3단계(미탐색·탐색됨·보임) 표시 |
| `LastKnownMarkerView` | 안 보이게 된 적의 마지막 목격 위치 흐린 표시 |
| `BattleHUD` | 전투명, 군단 선택, 사기·예비 병력 게이지 |
| `CommandPanel`, `FormationPanel` | 명령 6개 + 위임, 진형 선택 |
| `SubUnitCardBar` | 소부대 6개 카드 |
| `SpeedControl` | 일시정지, 배속 |
| `DialoguePopup` | 초상화 + 대사 |
| `PrisonerScreen` | 결과 화면 다음, 잡은 적 장수별 등용·해방 선택 |
| `TitleScreen`, `SettingsScreen`, `ResultScreen` | 각 화면 (설정은 상단 톱니바퀴에서 여는 팝업) |
| `MainScreen` | 상단 바(군량·충전·설정) + 띠 배너 자리 + 탭 화면 영역 + 하단 탭 바. 시작 시 탭 목록의 첫 번째 탭을 연다 |
| `MainTabRegistry` | `mainTabs.json`을 읽어 탭 목록·순서·상태(사용/TO-BE/숨김)·해금 조건 관리 |
| `IMainTab` | 탭 화면 모듈 인터페이스. 구현: `StoryTab`·`FormationTab`(이번 범위), `GeneralGrowthTab`(일부: 스킬북·특성서·대결 보상), `TroopGrowthTab`(TO-BE), `ComingSoonTab` |
| `FormationTab` | 보유 장수 → 군단 슬롯 배치, 소부대 병종, 진형 선택, 상황별 편성 저장 |
| `SortiePrepScreen` | 출진 준비: 전장 유형에 맞는 편성 자동 선택·변경, 군량 조정 |
| `StoryTab` | 스텝 목록, 해금 상태, 스텝 선택 → 대사 → 전투 |
| `BadgeService` | 탭 알림 표시(빨간 점) |

---

## 6.5 개발용 도구 (서버 없이 확인)

레벨링·세이브·시간 규칙은 서버 없이 기기 안에서 계산·저장한다. 서버는 나중에 `ISaveService`·`ITimeProvider` 구현만 바꿔 붙인다.

| 도구 | 역할 |
|---|---|
| `JsonSaveService` | 세이브를 기기에 JSON 파일로 저장 (웹 시안은 브라우저 저장소). 사람이 읽을 수 있는 형식 |
| `DevMenu` (개발 빌드 전용) | 경험치 지급, 레벨 직접 설정, 스텝 해금, 군량 지급, 세이브 초기화 |
| 세이브 내보내기·불러오기 | 세이브를 텍스트로 복사·붙여넣기. "스텝 5 진행 상태" 같은 테스트용 세이브를 저장해 두고 재사용 |
| `DebugTimeProvider` | 시간 빨리 감기 (구출 기한 30일, 등용 대기 3시간 등을 바로 확인) |
| 성장 곡선 시뮬레이션 | 스텝 1부터 N까지 자동으로 진행시켜 스텝별 아군 레벨과 권장 레벨을 표로 비교 |

## 7. 확장 시나리오별 작업 범위

| 추가하고 싶은 것 | 해야 할 일 | 전투 코어 수정 |
|---|---|---|
| 새 전장 맵 | `data/Maps/`에 맵 추가 (스토리 스텝 `Steps/stepNN.json`은 없앰, R-170) | 없음 |
| 새 장수 | `generals.json`에 항목 추가 | 없음 |
| 새 진형 | `formations.json`에 항목 추가 | 없음 |
| 새 메인 탭 | `IMainTab` 구현 + `mainTabs.json` 등록 | 없음 |
| 새 능력치 | `stats.json` 추가 + 사용하는 규칙 추가 | 없음 |
| 새 스킬 | `skills.json` 추가 (새 효과 종류면 `ISkillEffect` 구현) | 없음 |
| 새 병종·특화 | `troopTypes.json` 추가 (태그로 상성 자동 적용) | 없음 |
| 새 명령 | `ICorpsCommand` 구현 + 등록 + 버튼 | 없음 |
| 새 소부대 행동 | `ISubUnitBehavior` 구현 + 등록 | 없음 |
| 새 승리 조건 | `IVictoryCondition` 구현 + 등록 | 없음 |
| 성새전·수상전 | `IBattleTypeRules` 구현 + 지형 부품 + 맵 | 없음 |
| 전략(국가 경영) 화면 | 새 모듈이 `BattleSetup` 생성, `BattleResult` 반영 | 없음 |

---

## 8. 테스트 계획

### 밸런스 시뮬레이터 (`Game.Tools.BalanceSim`)
- Model만 사용해 화면 없이 전투를 빠르게 실행하는 도구.
- 입력: 스텝 JSON 또는 조건 조합. 출력: 승률, 평균 손실, 평균 전투 시간, 보정 요소별 기여도.
- 수치 변경 시 자동 실행해 이전 결과와 비교한다.

### 단위 테스트

- `StatCalculator`, `ExpCalculator`, `LevelUpService`: 레벨·경험치 계산
- `DamageCalculator`: 보정 가산, 상·하한, 보정 내역
- `TroopRepresentation`: 비율 계산, 손실 누적 시 병사 쓰러짐
- `MoraleSystem`, `RetreatSystem`: 기준값에서 퇴각 발생, 성향별 퇴각 시점
- `CaptureSystem`: 포위 비율 경계값, 무력에 따른 탈출 확률
- `FormationSystem`: 좁은 길 종대 전환과 복귀
- `BalanceResolver`: 스텝 덮어쓰기 병합
- `BattleSimulation`: 고정 시드로 같은 입력 → 같은 결과
- **진형 상성 회귀 테스트**: 같은 능력치·병력으로 진형 36개 조합을 시뮬레이션해 상성표대로 승패가 나오는지 확인
- `CommandAuthority`: 규율·용맹 값에 따른 반응 지연·독자 행동 확률
- `CorpsPicker`: 겹친 군단, 여유 반경 경계, 같은 자리 재터치 순환
- `VisionSystem`: 지형·병종 보정, 진영 공유 / `StealthSystem`: 간파·공격 시 노출
- `RangedAttackSystem`: 사거리 보정 합산, 안 보이는 적 제외
- `CorpsOrderQueue`: 이동 → 스킬 순서 실행, 사거리 밖 자동 접근, 대상 소실 시 처리
