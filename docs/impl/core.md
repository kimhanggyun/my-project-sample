# 규칙 핵심 코드 (순수 C#)

> 엔진과 무관한 규칙 모듈. Unity 클라이언트와 서버가 같은 코드를 쓴다.
> 구조 설계: [../design/structure.md](../design/structure.md) · 개발 규칙: [../dev-rules.md](../dev-rules.md) · 검증: [../design/verification.md](../design/verification.md)

## 1. 폴더

```
GameCore.sln
src/                       규칙 모듈 (netstandard2.1, C# 9 — Unity 호환)
├─ Game.Foundation/        고정소수점(Fix), 시드 난수, 시간(ITimeProvider), 세이브 저장소 경계, 위경도(GeoPoint, 백만분의 1도 정수)
├─ Game.Data/              데이터 읽기, 덮어쓰기 병합(BalanceResolver), 규칙 스위치(RuleFlags), 정의, 데이터 검사
├─ Game.Services/          외부 서비스 경계(로그인·결제·광고·위치)와 끔·가짜 구현, 서비스 설정·등록표
├─ Game.Battle.Model/      병사 단위 전투(Crowd/, 5장), 대결 엔진(Contests/), 전투 경계 객체(Simulation/: BattleSetup·BattleResult), 좌표(Geometry/Vec)
├─ Game.Campaign/          보유 장수·부대, 편성·편성 검사, 장수 부대, 병력 한도, 손실·부상병, 장수 부상, 포로·등용, 초기 지급, 세이브(버전·변환기)
├─ Game.Progression/       기록 카운터·성장 보상 규칙 엔진(일기토·논쟁 전적), 부대 사기, 레벨
├─ Game.Economy/           지갑, 군량 계산, 치료 비용
├─ Game.Online/            서버 메시지·온라인 경계, 부대 고용 계산
├─ Game.Territory/         영토(territory.md, territory-v2.md): 지역·깃발 데이터, 좌표 → 지역, 공격할 수 있는 지역, 지도 바탕 타일
└─ Game.Flow/              흐름(조립): 출진 준비 → 병사 단위 전투 → 결과 반영·서버 확인 (6장), 깃발·수비판, 행동, 녹화·이어하기
tests/Game.Tests/          단위·규칙(R)·수치(N)·데이터 검사·의존 방향 테스트, Unity 패키지 검사. 기준 전투 지문은 Battle/CrowdDeterminismTests의 상수 (5.3)
tests/Game.Server.Tests/   참고 서버 HTTP 테스트 (GameCore.sln에 들어 있다)
unity/                     Unity 6.3 LTS 프로젝트. src/를 로컬 패키지로 가져온다 (unity/architecture.md 0.5). 화면 코드는 unity/Assets/Game/ (0.6)
tools/                     unity_meta.py (src/·unity/Assets/ 파일의 Unity .meta 생성), crowd_maps.js (전장 맵 data/Maps/crowd_*.json 생성),
                           naturalearth_tiles.js·naturalearth_detail.js (영토 지도 바탕 타일 data/Territory/geo/), resource_icons.js·troop_pictures.js (재화 아이콘·병종 그림)
server/Game.Server/        참고 서버 (ASP.NET Core): 게스트 계정·클라우드 세이브·전투 검증 (impl/server.md)
build/                     .NET 빌드 결과물 (저장소에 넣지 않음)
data/                      규칙 데이터(Rules/), 맵(Maps/), 영토(Territory/), 화면 데이터(Ui/), 개발용(Dev/), 테마 데이터(Themes/<테마>/) — Unity 빌드 직전 Resources로 복사 (에디터는 직접 읽음)
config/                    외부 서비스 설정 (services.<환경>.json) — 규칙 스위치와 별개
.github/workflows/         core-tests.yml (push·PR마다 빌드·테스트), 서버 이미지·배포 (server-image.yml, deploy-cloudrun.yml, firestore-migrate.yml)
```

## 2. 의존 방향

```
                ┌─ Game.Battle.Model ─┐
                ├─ Game.Campaign ─────┤
                ├─ Game.Economy ──────┤
Game.Flow ──────┼─ Game.Progression ──┼─▶ Game.Data ─▶ Game.Foundation
                ├─ Game.Territory ────┤
                └─ Game.Online ───────┘      Game.Online ─▶ Game.Battle.Model
                   Game.Services ───────────────────▶ Game.Foundation
```

- 규칙 모듈끼리는 서로 모른다. 서로 이어야 하는 곳(출진·결과 반영)은 **Game.Flow**가 경계 객체(`BattleSetup`, `BattleResult`, `CampaignState`)로만 잇는다. 한 모듈 안에서 끝나는 규칙은 그 모듈에 둔다. 세이브 · 온라인 계약 · 전투를 같이 봐야 하는 규칙 — 깃발 · 공성전(`TerritoryFlags`), 일일 경제(`DailyEconomy`), 고용(`Hiring`), 모집(`Gacha`), 유지비(`Upkeep`), 전투 밖 행동(`PlayerActions`) — 은 Flow에 있다 (예전 문장 "규칙은 Flow에 두지 않는다"는 실제와 달랐다, 2026-12-06 검토 4-9).
- 규칙이 "안 되는 까닭"을 돌려줄 때는 문장이 아니라 까닭 코드로 (`Game.Foundation.Why`: `코드|인자…`). 화면이 문구 키 `ui.why.코드`로 바꿔 보여 준다 (`WhyText`). 코드마다 문구가 있는지는 테스트가 본다 (`DataAndServiceTests.WhyCodesHaveText`).
- 예외 하나: `Game.Online`은 `Game.Battle.Model`을 참조한다. 서버와 주고받는 메시지에 전투 명령 기록(`CrowdCommand`)과 수비판 자리(`CrowdBoardPlace`)가 들어가기 때문이다.
- Flow는 `Game.Data`·`Game.Foundation`도 직접 참조한다. 참고 서버(`server/Game.Server`)는 Foundation·Data·Campaign·Online·Flow를 참조한다.
- `ArchitectureTests`가 허용되지 않은 참조(다른 규칙 모듈, Unity)를 잡는다. 허용 표는 위 그림과 같다 (`Game.Services`는 Foundation만).

## 3. 핵심 결정

| 항목 | 결정 | 이유 |
|---|---|---|
| 숫자 | **`Fix`: 10진 고정소수점, 소수 4자리** (값 × 10,000, long) | 기기 간 같은 결과(서버 재현·대전). 10진이라 0.4·0.25·72.5가 정확 |
| 반올림 | 곱셈 내림, 나눗셈 0 쪽 버림. 결과별 규칙은 각 계산기에 명시 (예: 병력 한도 내림, 치료 비용 올림) | 결정적 |
| JSON | Newtonsoft.Json 13 (Unity는 `com.unity.nuget.newtonsoft-json` 패키지) | Unity·서버 공통. 소수는 decimal로 읽음 |
| 난수 | SplitMix64 (`SeededRandom`) | 단순·결정적, 상태 저장 가능 |

## 4. 테스트 실행

```bash
dotnet test GameCore.sln
```

- 규칙 테스트(R)는 `data/`의 현재 값으로 계산한다 → 밸런스를 바꿔도 깨지지 않는다.
- 수치 테스트(N)는 `tests/Game.Tests/Fixtures/balance.example.json`(verification.md의 예시 수치)으로 고정한다.

## 5. 병사 단위 전투 (`Game.Battle.Model/Crowd/`)

> 규칙 설계: [../design/content/battle-crowd.md](../design/content/battle-crowd.md). 예전 군단 단위 전투 시뮬레이션은 지웠다. 깃발전과 시험 전투가 모두 이 전투다.

### 5.1 경계

```
CrowdSetup (3×3 칸 배치 CrowdUnitSpec: 병종·진형·병사 수·총대장·장수 성향/능력치·시작 행동·매복 — 또는 편마다 부대 수·병사 수,
            시드, 지형 CrowdTerrain(반드시 있어야 함), 깃발전 여부·수비 편, 함정)
   + 바깥 명령 (OrderMove · OrderAttack · SetFormation · UseSkill … → CrowdCommand로 기록: 틱·종류·부대·대상/좌표/경로)
        │
        ▼
CrowdBattle  ── Step() 한 틱 / Apply(기록 하나) / Replay(설정, 기록) / IsOver · Winner · EndReason
        │
        ▼
CrowdBridge.ToResult → BattleResult (이긴 팀·끝난 까닭·틱·군단별 남은 병력·부대별 병력·장수 부상·명령 기록 CrowdCommands·지문 StateHash)
```

- 출진은 예전 경계 객체를 그대로 쓴다. 출진 준비가 `BattleSetup`(군단 `CorpsSetup`·장수 `GeneralSnapshot`·부대 `UnitSetup`)을 만들고 `CrowdBridge.FromOld`가 `CrowdSetup`으로 바꾼다: 군단 하나 = 부대 하나 (병력이 가장 많은 병종, 병력은 합), 병사 수 = 병력 ÷ `troopsPerSoldier` 올림 (1 ~ `gridMaxCount`), 자리 = 포진판 칸, 진형 = `formations.json`의 `crowd`. 깃발전 수비는 수비판(`CrowdBoardPlace`)의 칸·자세(위임·수비·요격)·매복.
- `FromOld`가 읽는 것: 팀, 총대장 역할, 포진판 칸, 진형, 위임, 장수 무력·지력·병종 적성(R-209), 부대 병종·병력·사기·훈련도(R-210, 인원 가중 평균), 시드 (깃발전이 아니면 패배 조건·시간 제한도). 장수 특성, 군량은 넘기지 않는다 (7장).
- `ToResult`: 남은 병력 = 처음 병력 × 남은 병사 ÷ 처음 병사. 병사가 없으면 `Destroyed`, 퇴각이면 `Retreated`. 장수가 쓰러지면 중상, 빠져나가면 경상. 남은 군량 = 처음 군량 (내 군단은 0). `Captures`·`Contests`·`Events`·`Explored`는 빈 목록.
- 전투는 경제·포로·고용을 모른다. 손실의 부상·사망 나누기(R-9), 군량 몰수(R-8)는 바깥 모듈이 결과로 처리한다.
- 화면(Unity)은 상태(`Armies`·`Soldiers`·`Arrows` …)를 읽고, 입력은 명령 메서드로 넣는다. 기록되는 것은 바깥 명령뿐이다 (전투 안 AI 명령, 설정의 시작 명령은 다시 돌리면 다시 생기므로 적지 않는다).

### 5.2 한 틱 (`CrowdBattle.Step`, 고정 0.1초 — `crowd.json` `tickSeconds`)

1. 부대: AI 판단 (10틱마다 `AiThink` — 공성 → 깃발 → 가까운 적), 맞붙은 병사 수, 부대 가운데 옮기기 (`MoveArmy`: 명령·돌격·기병 반복 돌격), 행군 대열 (`UpdateMarch`)
→ 2. 병사 (id 순서로 계산만 하고 반영은 7에서): 퇴각·이탈자·달아나는 장수는 도망, 나머지는 가까운 적 찾기 → 궁병은 자리를 지킨 채 쏘고 (`Shoot`), 적이 없고 닫힌 성문에 닿으면 성문을 치고 (`HitGate`), 적에게 닿으면 치고 (`Strike`), 아니면 다가가거나 대열 자리로 (`ToSlot`)
→ 3. 스킬·위험: AI 스킬 (10틱마다 `AiSkills`), 화살비·끝난 효과 (`StepSkills`), 낙석·불 (`StepHazards`), 함정 (`StepTraps`)
→ 4. 겹침 풀기 (`Relax` 두 번), 나무·바위 밖으로 → 5. 화살 도착 (맞을 확률) → 6. 장수 호위 (`GuardGenerals`)
→ 7. 반영: 위치 (전장 안·비탈·못 가는 땅), 피해, 쓰러짐, 도망친 병사는 전장 밖으로
→ 8. 사다리 마무리, 사기 (`UpdateMorale`), 공포 확산 (`SpreadPanic`), 장수 물러남·회복·도망, 총대장 쓰러짐 (`CheckCommanderFall`), 매복 (`UpdateAmbush`), 깃발 (`UpdateFlag`)
→ 9. 승패.

| 갈래 | 내용 | 파일 |
|---|---|---|
| 부대·병사 | 병사마다 자리·체력. 서로 밀어내 겹치지 않고, `engageRange` 안의 적에게 몰려가 닿으면 친다. 장수도 병사 하나 (자리는 성향 `generalPresets`, 다치면 물러나 회복하거나 달아남) | `CrowdBattle.cs` |
| 명령 | `hold`, `move`(경유 예약·행군 이동), `path`, `advance`, `retreat`, `attack`, `attackNearest`, `delegate`, `autoMarch`, `formation`, `siege`, `skill`, `clearWaypoints` (`CrowdBattle.Apply`) | `CrowdField.cs` |
| 피해 | 한 방 = `hitDamage` × (1 + ((공격 − 방어) × `statPpPerPoint` + 보정 합)%), 한 방마다 ± `damageSpreadPct`%. 보정: 병종 상성, 옆·뒤, 스킬 버프, 지형, 높이, 장수 무력·병종 적성, 진형 상성, 사기. 달려와 처음 친 한 방은 부딪침 (기병은 더 세고, 창병에게 달려들면 받아치기). 화살은 날아가 닿는 틱에 확률로 맞음 | `CrowdBattle.cs` |
| 병종 | `troopTypes.json`에서 빠르기·닿는 거리·공격·방어·원거리를 뽑고 `crowd.json` `troopTuning`으로 덮어씀. 상성은 `crowd.json` `counterPp`, 비어 있으면 `troopCounters.json` | `CrowdTroop.cs` |
| 진형 | 병사 수만큼 대열 자리를 만든다. 12종 (`CrowdFormations.All`) | `CrowdFormations.cs` |
| 사기 | 병사가 쓰러질 때, 옆·뒤에서 맞을 때, 포위되면 깎이고 맞지 않으면 회복. `waverAt` 이하 = 흔들림 (느려지고 덜 치고 이탈자가 나옴). 퇴각은 사기가 아니라 남아 싸우는 병사가 `armyRetreatTroopPct`% 이하일 때. 공포 확산. 총대장이 쓰러지면 그 편 사기가 한 번 꺾임 (패배 조건은 `commanderDefeats`가 켜졌을 때만) | `CrowdBattle.cs`, `CrowdField.cs` |
| 깃발전 | 수비 총대장 시작 자리에 진지 깃발. 원 안 공격 병사가 `flagMinAttackers` 이상이고 수비보다 많으면 게이지가 차고, 공격 병사가 없으면 줄어듦. 100 = 공격 승, 시간 끝 (`flagMaxSeconds`) = 수비 승 | `CrowdField.cs` |
| 매복·함정 | 숨는 땅 (`coverTerrains`)에 놓인 매복 부대는 적이 가까이 오거나 먼저 칠 때까지 안 보임. 기습이면 둘레 적 사기·혼란. 함정은 구덩이 (`pit`)·마름쇠 (`slow`) | `CrowdField.cs` |
| 스킬 | 전투가 아는 것은 `CrowdBattle.KnownSkills` 7종: 돌격 함성, 고무, 철벽, 강행군, 화살비 (궁병만), 화계, 낙석. 정의·수치는 `skills.json`, 부대마다 `usesPerBattle`번 | `CrowdSkills.cs`, `CrowdField.cs` |
| 지형 | 맵 (`Maps/*.json`)을 전장에 깐다. 이동 비용·못 가는 지형·높이는 `terrainRules.json`, 병종 전투 보정은 `terrainCombat.json`. 못 가는 땅 돌아가기, 나무·바위 (`obstacles`), 높이 (사거리·명중·내려치기) | `CrowdTerrain.cs`, `CrowdBattle.cs` |
| 공성 | 맵에 성문이 있으면: 성문 (체력, 부서지면 열림), 성벽, 사다리, 충차, 돌. 공성 명령 (`SiegeTasks`)은 성문이 하나라도 부서지기 전까지 | `CrowdSiege.cs`, `CrowdBattle.cs` |
| 승패 | `EndReason`: `flag`, `wiped`, `routed`, `general`·`generalFled` (`commanderDefeats`일 때), `time` (깃발전이면 수비 승, 아니면 남은 병사 많은 쪽) | `CrowdBattle.cs` |
| 대결 | 일기토·논쟁 엔진 (`Contests/ContestEngine.cs`: `ContestSession`, `AiContestChooser`, `RecordedChooser`). 행동·결과표는 `contests.json`. 전투 중 대결 발생 판정은 옛 전투와 함께 지움 (2026-12-08) — 지금 대결은 연습 대결만 (`PracticeService`·`PracticeMatch`, `practice.json`). 전적 · 점수 → 성장 보상은 `ContestRecords` → `GrowthEngine` (숨은 보상으로 이어진 규칙은 `SecretEngine.GrantByGrowth`), 점수제 이전 세이브는 `ContestPoints` | `ContestEngine.cs`, Flow `Practice.cs` |

### 5.3 결정성·데이터

- 소수는 `Fix`, 무작위는 `SeededRandom` 하나 (`CrowdSetup.Seed`). 병사는 id 순서로 계산한 뒤 한꺼번에 반영한다.
- 지문 `CrowdBridge.StateHash` (FNV-1a 64): 틱, 이긴 편, 깃발 게이지, 병사마다 자리·체력·쓰러진 틱·빠져나간 틱, 부대마다 사기·퇴각.
- 같은 `CrowdSetup` + 같은 명령 기록 → 같은 지문 (R-29). 다시 돌리기는 `CrowdBattle.Replay(rules, setup, troops, counters, skills, commands, maxTicks)`: 틱마다 그 틱까지의 기록을 `Apply`한 뒤 `Step`. 서버 확인·녹화·이어하기가 모두 이것을 쓴다 (6장).
- 기준 지문: `CrowdDeterminismTests`의 `ExpectedHash`·`ExpectedTicks` (평원, 3 대 3, 시드 7). Unity 쪽 `GameCoreSmokeTests.CrowdBattleMatchesDotNet`이 같은 값을 따로 들고 있다 — 규칙·데이터를 바꾸면 둘을 같이 고친다.
- 데이터: 수치는 `data/Rules/crowd.json` (`CrowdRules.Load`). `CrowdSorties.New`가 `troopTypes.json`·`troopCounters.json`·`skills.json` 정의를 같이 넘긴다. 깃발전 틀·맵 목록은 `data/Territory/flags.json`.

## 6. 출진 흐름 (Game.Flow, Game.Campaign, Game.Progression)

스토리 모드는 없다. 스텝은 영토 전투 (`"territory."` + 지역·깃발 키)뿐이고 (`StoryFlow.LoadStep`), 깃발 스텝의 틀은 `flags.json`의 `battle`이다 (`TerritoryBattles.StepFor`). 시험 전투는 이 흐름을 거치지 않고 화면이 `CrowdSetup`을 직접 만든다.

```
깃발 키 + 고른 군단 편성 + 수비 스냅샷 (TerritoryDefense: 수비 군단·수비판)
   │ StoryFlow.TickAndPrepare  (출진 시각 하나로 시간 경과 Tick + 출진 준비 Prepare: 출진 검사·편성 검사·군단 수·고용. 출진은 곡식을 가져가지 않는다)
   ▼
SortiePlan (Setup = BattleSetup, PreparedAtUnixSeconds) ── StoryFlow.Confirm (고용 비용 차감)
   │ CrowdSorties.Setup → CrowdSorties.New → 화면이 Step
   ▼
CrowdSorties.Result (BattleResult) ── StoryFlow.ApplyResult (반영 시각 = 출진 시각, R-42)
   ├ 손실 → 부상병·사망 (R-9)·회복 예약, 장수 부대 인원, 부대 사기 (승 +, 패 −, moraleGain)
   ├ 승리 시 적 군량 포획 (R-8 전리품, 궤멸 군단은 전량)
   ├ 장수 부상 (경상·중상, 회복 시각) — 내 군단 장수만
   ├ 승리 시 출전 장수 경험치 (battleLevelUp), 숨은 보상 (SecretEngine)
   └ 포로·배신 환불·대결 전적·전투 기록 카운터 반영도 여기 있지만, 지금 결과는 그 목록이 비어 있다 (5.1)
   ▼
CrowdSorties.SubmissionOf (BattleSubmission: 스텝·시드·편성·위임·수비 판 번호·명령 기록·지문·틱·출진 시각) → 서버
```

- **서버 확인** (`BattleVerifier`, R-40): 기록 시각 검사 (`RecordTime`, R-42) → 서버의 지금 수비 판 번호가 제출과 같은지 → 출진 시각으로 고정한 시계로 `Tick` + `Prepare` → `CrowdSorties.Replay`로 제출한 틱까지 다시 돌림 → **끝나지 않은 전투는 거절** → 지문·틱 비교 → 같으면 `Confirm` + `ApplyResult`. 깃발전 전장은 서버 장부의 깃발 맵. 명령 기록이 없는 제출 (옛 전투)은 받지 않는다.
- **깃발 장부** (`TerritoryFlags`, 참고 서버와 기기 안 가짜 서버 `LocalOnlineService`가 같이 씀): 공격 준비 `StartSiege` → 제출 때 `CheckSiegeReady`·`SortieOnFlag` → 반영 뒤 `AfterSiege` (이기면 깃발이 공격자 것이 되거나 없어짐, 지면 수비 손실 `ApplyLosses`, 어느 쪽이든 보호 시간). 꽂기 `Plant`, 추가 파견 `Reinforce`, 회수 `Recall`, 수비판 `SetBoard`. 수비 스냅샷은 `TerritoryDefenses`. 두 서버가 전투 · 행동 묶음을 받아 하는 순서(공성전 검사 → 검증 → 빼앗은 깃발 수비 → 저장 → 고용 뒤처리, 행동 서버 검사 → 저장 → 병력 옮기기 반영 · 못 하면 돌려주기)는 `ServerSteps` · `ActionGate`에 한 벌 — 서버 규칙을 고칠 때는 여기를 고친다.
- **이어하기** (`BattleResume`, R-55): `SuspendedBattle` = 스텝 규칙을 뺀 설정 + 명령 기록 + 멈춘 틱 + 출진 정보. `Prepare` (데이터 읽기) → `Run` (그 틱까지 다시 돌림, 기록과 다르게 흐르면 null). 끝까지 하면 꺼지지 않은 전투와 같은 결과다.
- **녹화** (`ReplayService`): `ReplayRecord` = 설정 + 명령 기록 + 지문 (깃발전이면 맵·수비판). `Check`가 지금 데이터로 끝까지 돌려 지문이 다르면 `versionChanged`. 형식 2만 본다 (형식 1 = 옛 전투). 보관 수는 `replay.json`.
- **행동** (`PlayerActionRunner`·`ActionVerifier`, R-41): 전투 밖 행동 (편성 저장, 장수 부대, 징병·치료, 모집, 연습 대결, 구매 …)은 종류마다 처리기 하나 (`IPlayerActionHandler`, `Register`로 더함). 기기와 서버가 같은 처리기로 적용하고, 행동 시각까지의 시간 경과 (`CatchUp`: 유지비, 부상 회복, 부상병 회복, 석방)를 먼저 한다. 서버는 시각 검사 (R-42) 뒤 자기 세이브 사본에 차례로 적용한다.

| 서비스 | 내용 | 스위치 |
|---|---|---|
| `CaptivityService` | 아군 포로(수용소·구출 기한·자동 석방), 적 포로(등용 성공률 = 기본 + 성향 + 세뇌, 실패 시 재시도 대기 또는 해방, 등용 불가 장수, 해방 보상) | capture, rescueDeadline, recruitment, recruitRetry, releaseReward |
| `InjuryService` | 경상(능력치 × 배율, 출전 가능)·중상(출전 불가), 회복 시각, 돈으로 즉시 치료 | generalInjury |
| `CasualtyService` | 손실 → 부상병·사망, 부상병 자연 회복 (R-61), 치료 → 병력 복귀 (비용은 Economy `HealCostCalculator`) | woundedRecovery |
| `GrowthEngine` | 기록 카운터(승·패·퇴각·무승부·연승·승패 차·점수), "몇마다"·"몇 이상(한 번만)" 보상, 받은 횟수 기록 | duelGrowth |
| `UnitMorale` | 승리 +, 패배 −, 최대까지 (R-210) | moraleGain |
| `LevelEngine` | 경험치 → 레벨업, 능력치 = 장수 성장률 × 오른 레벨 (무작위 없음), 최대 레벨. 전투 경험치 = 스텝 경험치 × 전투 배율 (아주 더디게, 승리 시 출전 장수) | battleLevelUp |
| `SecretEngine` (Flow) | 숨은 보상: 조건 4종 (`lossRatioAtMost`, `noPlayerTroopTag`, `duelWonByFall`, `fireHitEnemyCorpsAtLeast`) + 받는 장수(대장·일기토 승자·그 스킬을 쓴 장수) → 스킬·특성·치장. 요구 능력치가 모자라거나 이미 가졌으면 스킬북·특성서로 보관, 한 번만, 도감(못 찾은 것은 ???와 힌트). `result` `growth`는 전투가 아니라 성장 보상이 염 | — |

- **위임 출진** (`SortieRequest.Delegate`, `DelegateGenerals`): 그 군단은 시작부터 AI가 지휘한다 (`CorpsSetup.Delegated`). 전투 중에는 `delegate` 명령으로 켜고 끈다.
- 시간은 `ITimeProvider`, 무작위(등용·대결 판정)는 시드 난수에서만. 수치는 `campaign.json`, `growthTracks.json`, `levels.json`.
- 세이브 형식 v5 (`CampaignSaveService.CurrentVersion`. v2: 포로·탐색 기억·장수 기록, v3: 도감·스킬북·특성서 보관함, v4: 상황별 편성, v5: 모집 천장·장수 조각). 예전 세이브는 변환기(`ISaveMigration`)로 차례로 올린다.

## 7. 아직 하지 않은 것

- 장수 키우기 탭의 경험치 사용처(성장 자원, general-growth.md 미결), 스킬 칸 수(등급별)·스킬 교체
- 병사 단위 전투가 아직 읽지 않는 것: 장수 특성 (`GeneralSnapshot.Traits`) — 출진 준비는 채우지만 `CrowdBridge.FromOld`가 넘기지 않는다. 전투 중 군량 소비는 없애기로 함 (2026-12-08, 적 군량은 전리품 R-8용으로만)
- 전투 결과에 아직 없는 것: 포로 (`Captures`), 전투 이벤트 (`Events`), 대결 (`Contests`). 그래서 불 · 일기토 조건의 숨은 보상과 전투 기록 카운터 (`BattleRecords`)는 채워지지 않는다 (`secrets.json`은 2026-12-08에 판정되는 조건 2개 — 적은 손실 · 원거리 부대 없이 — 로 바꿈)
- 스킬: `skills.json`에는 34개가 정의돼 있고, 전투가 아는 것은 그 가운데 7종 (5.2)
- 첫 버전 숨은 보상 목록 (secrets.md 미결, 지금은 예시 2개)
- 결제·광고의 실제 구현 (지금은 끔·가짜 구현뿐). 로그인 (`GoogleFirebaseAuthService`)·위치 (`UnityLocationService`)는 Unity 쪽에 있다
