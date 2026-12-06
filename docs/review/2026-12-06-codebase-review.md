# 코드베이스 전체 검토 (2026-12-06)

> 상태: **보고서만** — 코드 · 데이터 · 리소스는 하나도 고치거나 지우지 않았다. 정리는 사용자 · 데스크탑이 보고 다음 묶음에서 한다.
> 기준: `main` 507f6f3 (#353). 작성: 원격. 범위: `src/` · `server/` · `unity/Assets/Game/Scripts/` · `data/` · `unity/Assets/Game/Resources/` · `docs/`.
> `dotnet test GameCore.sln`: **통과** — Game.Tests 383 통과 · 6 건너뜀 (측정용), Game.Server.Tests 55 통과 · 7 건너뜀 (Firestore 에뮬레이터 필요). 빌드 경고 0.

## 읽는 법

- 판정은 셋: **지워도 됨** (쓰는 곳이 없음을 확인) / **확인 필요** (검색에 안 걸렸거나, 의도인지 알 수 없음) / **버그 의심** (실패 상황을 코드에서 따라갈 수 있음). "—"는 확인했고 문제 없음.
- "미사용"은 검색에 안 걸렸다는 뜻이다. Unity 리소스 · 리플렉션 · 데이터 id로 부르는 것은 못 잡으므로 확실하지 않으면 "확인 필요"로 뒀다.
- 확인 방법은 분류마다 맨 위에 적었다. 대부분 **코드 읽기와 검색**이고, 실행해서 재현한 것은 "실행 확인"이라고 적은 줄뿐이다 (7-1 · 7-2 · 7-6 · 7-12). Unity는 돌릴 수 없어 화면 쪽은 모두 읽기로만 봤다.
- 분류 5 · 6 · 7은 범위가 넓어 갈래를 나눠 읽었고, 급한 항목(요약의 5개와 5-1 ~ 5-3 · 6-1 · 6-9 · 7-5 · 7-7 · 7-11 · 7-12 · 7-21 · 7-23)은 해당 줄을 한 번 더 열어 확인했다. 나머지는 한 번 읽은 결과다. 다 읽지 못한 파일은 7.1 · 7.2 머리에 적었다.
- 깃발 파견 병력 · 출진판 · 적 깃발 카드(`TerritoryScreens.cs` · `FlagViews.cs` · `FormationScreens.cs`)는 버그만 적고 설계 제안은 하지 않았다. 사용자 PC 전용 파일(ProjectSettings · `*.mat` · `Assets/Settings`)은 정리 제안을 하지 않았다.

## 요약

| 분류 | 항목 | 지워도 됨 | 확인 필요 | 버그 의심 | 문제 없음 |
|---|---|---|---|---|---|
| 1. 미사용 코드 | 33 | 20 | 13 | 0 | 0 |
| 2. 데이터 짝 맞추기 | 13 | 4 | 7 | 0 | 2 |
| 3. 미사용 리소스 후보 | 7 | 0 | 5 | 0 | 2 |
| 4. 규칙 위반 | 10 | 0 | 6 | 0 | 4 |
| 5. 기기 · 서버 어긋남 | 13 | 0 | 10 | 3 | 0 |
| 6. 문서 어긋남 | 28 | 11 | 12 | 5 | 0 |
| 7. 그 밖의 버그 | 55 | 2 | 28 | 25 | 0 |
| 합 | 159 | 37 | 81 | 33 | 8 |

한 항목이 여러 파일 · 여러 이름을 묶은 경우가 많다 (예: 2-1 = 문구 키 428개, 1-1 = 상수 38개).

### 가장 급한 5개

1. **하루 한도 우회 (7-1 · 7-2)** — 무료 모집 · 교환 · 연습의 하루 한도가 "날이 다르면 초기화"라서, 행동 시각을 0과 지금으로 번갈아 보내면 매번 초기화된다. 실행해 보니 무료 모집 20개가 한 제출에서 모두 통과했고, 하루 5,000 한도인 교환이 10번 통과했다. 서버가 그대로 받는다.
2. **서버가 전투가 끝났는지 확인하지 않음 (7-5)** — `ClaimedTicks = 0`인 제출도 지문만 맞으면 통과해 손실 없는 "패배"가 반영된다. 깃발전이면 대상 깃발에 보호 시간이 붙어, 부계정으로 손실 없이 보호를 계속 걸 수 있다.
3. **출진 확정을 기기에 저장하지 않음 + 결과 반영 시각이 기기와 서버에서 다름 (5-3 · 5-1)** — 전투 중 앱이 꺼지면 곡식 · 고용비가 차감 전 세이브로 남는다 (온라인 꺼짐 · 대기 동안 공짜 출진). 또 부상병 회복 · 부상 기한이 기기는 전투 끝 시각, 서버는 출진 시각 기준이라 #352와 같은 종류의 거절이 오프라인 기록에서 다시 날 수 있다.
4. **출진 전투 중 뒤로 키가 확인 없이 나감 (7-21)** — 전투 화면이 뒤로 키를 처리하지 않아 물러나기 확인 없이 메인으로 가고, 결과는 반영되지 않는다. 폰에서 누르기 쉬운 키다.
5. **깃발 요청이 남은 행동 기록을 먼저 올리지 않음 (5-2)** — 꽂기 · 추가 파견 · 회수 · 수비판 · 용병 등록을 서버가 옛 세이브로 처리해, 방금 바꾼 병력 · 편성이 빠지거나 `notInFormation`으로 거절된다.

그다음으로 볼 것: 깃발에 나간 장수 출진 금지 우회(7-7), 고용 한도 우회(7-6), 담은 용병이 사라지거나 다시 들어감(7-23), 계정을 바꿔도 화면 정적 상태가 남음(7-24), 전투 중 군량 소비가 없음(6-1), 패배 팁이 없는 탭으로 감(6-9).

### 크게 보면

- **옛 전투의 흔적이 가장 큰 덩어리다.** 병사 단위 전투로 바뀐 뒤에도 옛 전투의 이벤트 상수 · 수치 읽기 · 규칙 스위치 26개 · 스킬 효과 속성 30개 · 문구 97개 · 원형 메뉴 · 구현 문서 5 · 6장이 남아 있다 (1.1 · 2-7 ~ 2-9 · 6-19).
- **새 전투 결과가 비워 두는 값에 기대는 기능이 조용히 멈춰 있다.** 포로 잡기 · 용병 배신 · 숨은 보상 · 전투 중 군량 소비 · 군량 패배 팁 (1-2 · 6-1 ~ 6-4). 새 전투 연결 전이라 의도일 수 있으니, 남길 것과 지울 것을 정하면 된다.
- **규칙 위반은 거의 없다.** `src/`에 float / double · `DateTime.Now` · 시드 없는 난수 · 엔진 참조가 없다. 걸리는 것은 규칙 코드 안의 한국어 오류 문구가 화면에 그대로 나가는 것(4-6)이다.
- **verification.md의 수치는 코드 · 데이터와 맞는다** (표본 43개 모두 일치). 어긋난 것은 번호 정리와 옛 전투 행이다.

## 1. 미사용 코드

찾은 방법: `src/` · `server/` · `unity/Assets/Game/Scripts/` · `unity/Assets/Game/Editor/`의 주석을 뺀 코드에서 선언된 이름(클래스 · 메서드 · 속성 · 필드)을 뽑고, 같은 범위 전체에서 그 이름이 **선언 한 번 말고는 나오지 않는 것**을 추렸다. "테스트만"은 `tests/`에서만 쓰인다는 뜻이다. Unity 메시지(`Update` 등) · `[MenuItem]` · 직렬화되는 응답 속성은 뺐다. 이름이 겹치는 것(오버로드)과 리플렉션 · 데이터 id로 부르는 것은 이 방법으로 못 잡으므로, 여기 없다고 쓰이는 것은 아니다.

### 1.1 옛 전투(병사 단위 전투 이전)에서 남은 것

| # | 파일:줄 | 무엇 | 근거 | 판정 | 제안 |
|---|---|---|---|---|---|
| 1-1 | `src/Game.Battle.Model/Events/BattleEvents.cs:22-98` | `EventKinds` 상수 38개 (RetreatStarted · DuelOffered · TrapSprung · Flooded · Rammed …) | 이름 검색: 선언 말고 쓰는 곳 없음. 쓰이는 것은 `SkillUsed` · `FireHit` · `Betrayed` (Flow) 와 `HiddenFound` · `Ambushed` (테스트)뿐 | 지워도 됨 | 옛 전투 이벤트 종류를 지우고 쓰는 5개만 남김. 짝인 문구 `ui.event.*` 35개(2-1)도 같이 |
| 1-2 | `src/Game.Battle.Model/Crowd/CrowdBridge.cs:222-228` | 새 전투 결과의 `Events` · `Captures` · `Contests` · `Explored`가 늘 빈 목록 | `ToResult`가 빈 목록을 넣음. 이 값을 읽는 곳: `StoryFlow.cs:496`(포로 `result.Captures`) · `StoryFlow.cs:515`(배신 이벤트) · `Secrets.cs:262,305`(숨은 보상 조건 · 받는 장수) | 확인 필요 | 지금 전투에서는 **포로 잡기 · 전투 중 일기토 기록 · 이벤트로 판정하는 숨은 보상이 일어날 수 없다**. 의도(새 전투 연결 전)인지 확인하고, 아니면 남길 기능과 지울 기능을 정함 |
| 1-3 | `src/Game.Battle.Model/Victory/VictoryConditions.cs:13,15,17` | `SupplyOut` · `HoldOut` · `Zone` | 선언 말고 쓰는 곳 없음 | 지워도 됨 | 지움 |
| 1-4 | `src/Game.Data/Defs/BattleDefs.cs:180,219,221,224,232,249,430` | `TicksPerMinute` · `Discipline` · `Valor` · `FormationChangeSecondsFor` · `ValorMoraleLossMultiplier` · `FormationScale` · `CostFor` | 선언 말고 쓰는 곳 없음 (테스트에도 없음) | 지워도 됨 | 옛 전투 수치 읽기 — 지우고 데이터 키도 같이 정리 |
| 1-5 | `src/Game.Battle.Model/Contests/ContestEngine.cs:328-353` | `ContestTrigger` · `ContestRunner` (`Occurs`) | 클래스 이름이 선언 말고 안 나옴 (테스트에도 없음) | 지워도 됨 | 전투 중 대결 발생 판정 — 연습 대결만 남았으면 지움 |
| 1-6 | `src/Game.Data/Defs/ContestDefs.cs:39,56,95,260` | `WhenEncounter` · `AcceptChance` · `ByBase` · `DelegationDifficulty` | 선언 말고 쓰는 곳 없음 | 지워도 됨 | 1-5와 같이. `contests.json`의 `accept` · `battleEffects` · `actionMap`(2-9)도 읽는 곳이 없어짐 |
| 1-7 | `src/Game.Battle.Model/Simulation/BattleResult.cs:61` | `Cause` | 선언 말고 쓰는 곳 없음 | 지워도 됨 | 지움 |
| 1-8 | `src/Game.Data/Defs/DefinitionSet.cs:19,27,29,30,37,38,42` | `FormationWins` · `RuleFlagDefinitions` · `BalanceCommon` · `CombatCommon` · `Weathers` · `TimesOfDay` · `Speech` — 읽어 두지만 `Game.Data` 밖(규칙 · 서버 · 화면 · 테스트)에서 아무도 안 읽음 | `\.이름\b` 검색: `src/Game.Data/` 밖 0건 | 확인 필요 | 진형 상성표 · 날씨 · 시간대 · 대사 규칙이 지금 게임에 안 쓰임. 지울지(데이터 `conditions.json` · `speech.json` · `formations.json`의 `wins` 포함) 새 전투에 다시 붙일지 정함 |
| 1-9 | `unity/Assets/Game/Scripts/UI/RadialMenu.cs` (파일 전체, 137줄) | 원형 메뉴 부품 | `RadialMenu`가 이 파일 밖에서 0건 | 지워도 됨 | 지움. 문구 `ui.radial.*` 12개도 같이 |
| 1-10 | `src/Game.Economy/SupplyCalculator.cs:11,19` | `DailyConsumption` · `BattleConsumption` | 테스트만 (각 3 · 4곳) | 확인 필요 | 군량 계산기가 실제 게임 경로에서 안 불림. 유지비(`Upkeep`)가 대신하는지 확인 |

### 1.2 규칙 · 흐름 · 온라인 (`src/`)

| # | 파일:줄 | 무엇 | 근거 | 판정 | 제안 |
|---|---|---|---|---|---|
| 1-11 | `src/Game.Data/Validation/DataValidator.cs:10` (파일 전체) · `:171 ValidateStep` | 데이터 검사기 | `DataValidator`가 `src/` · `server/` · 화면에서 0건, 테스트에서만 7건. `ValidateStep`은 테스트에도 없음 | 확인 필요 | 데이터 검사가 **테스트에서만** 돈다 (앱 · 서버 시작 때는 안 돎). 의도면 그대로, `ValidateStep`은 지워도 됨 |
| 1-12 | `src/Game.Flow/Cosmetics.cs:253` | `ValidateRewards()` | 선언 말고 쓰는 곳 없음 (테스트에도 없음) | 확인 필요 | 치장 보상 데이터 검사가 아무 데서도 안 불림. 데이터 검사 테스트에 넣거나 지움 |
| 1-13 | `src/Game.Flow/PlayerActions.cs:285` `RestorePurchase` · `src/Game.Flow/Purchases.cs:73` `Restorable` | 결제 복원 행동 | 테스트만 (16 · 2곳). 화면에서 `PlayerActionRunner.RestorePurchase(` 0건 | 확인 필요 | 서버 · 규칙은 복원을 받지만 **화면에 복원 버튼이 없다**. 스토어 심사에 필요한지 확인 |
| 1-14 | `src/Game.Flow/PlayerActions.cs:294` `DisbandUnit` | 부대 해산 행동 | 테스트만 (5곳). 화면 0건. 짝 문구 `ui.formation.disband*` 3개도 미사용 | 확인 필요 | 해산 기능을 화면에서 뺐으면 행동 · 문구 · 서버 처리도 같이 정리 |
| 1-15 | `src/Game.Flow/PlayerActions.cs:237` | `ApplyAll` | 선언 말고 쓰는 곳 없음 | 지워도 됨 | 지움 |
| 1-16 | `src/Game.Flow/SortieAdvice.cs:40` `AffordableMinutes` · `src/Game.Flow/Hiring.cs:148` `AvatarLeads` · `src/Game.Flow/CrowdSorties.cs:81` `RunTo` · `src/Game.Flow/CloudSync.cs:553` `SeedFlag` · `src/Game.Flow/TroopService.cs:101` `NextUnitId` | 공개 메서드 | 선언 말고 쓰는 곳 없음 (테스트에도 없음) | 지워도 됨 | 지움 |
| 1-17 | `src/Game.Flow/StoryFlow.cs:197` `StepTeam` · `:604` `TeamOf` | private 메서드 | 같은 파일 안에서도 부르는 곳 없음 | 지워도 됨 | 지움 |
| 1-18 | `src/Game.Flow/TroopService.cs:115` `RefillPlan` · `src/Game.Online/HireCalculator.cs:13,23` `MaxHireable` · `UnitHireCost` · `src/Game.Online/OnlineContracts.cs:53` `ResolveApp` · `src/Game.Territory/GeoTiles.cs:71,83` `ForView` · `OnLand` · `src/Game.Foundation/Random/SeededRandom.cs:17` `FromState` · `src/Game.Battle.Model/Crowd/CrowdField.cs:248,526` `CommanderFell` · `IsBurnt` · `src/Game.Battle.Model/Crowd/CrowdBattle.cs:2433` `Fingerprint` | 공개 메서드 | 테스트만 | 확인 필요 | 테스트용으로 남길지(`Fingerprint` · `FromState`는 그럴 만함), 규칙째 지울지(`HireCalculator`의 부대 고용 계산은 "부대만 고용은 없어졌습니다"와 맞물림 — `Hiring.cs:205`) 정함 |
| 1-19 | `src/Game.Online/OnlineContracts.cs:854` | `HireResults.NotAvatarCorps` | 선언 말고 쓰는 곳 없음. 문구 `ui.hire.result.notAvatarCorps`만 남음 | 지워도 됨 | 상수 · 문구 같이 지움 |
| 1-20 | `src/Game.Online/HttpOnlineService.cs:75` `GameCode` · `src/Game.Data/Json/JsonUtil.cs:103` `Invariant` · `src/Game.Foundation/Math/Fix.cs:14` `Decimals` · `src/Game.Battle.Model/Geometry/Vec.cs:31` `RightOf` · `src/Game.Battle.Model/Crowd/CrowdField.cs:219,524` `TickLimit` · `IsBurning` · `src/Game.Data/Defs/GachaDefs.cs:37` `OpenAt` | 공개 멤버 | 선언 말고 쓰는 곳 없음 | 지워도 됨 | 지움 |
| 1-21 | `src/Game.Online/OnlineContracts.cs:1170` `IOnlineService.PutSave` (구현 `HttpOnlineService.cs:139` · `CloudSync.cs:290`) | 세이브 통째 올리기 | 기기 쪽(`src/Game.Flow` · 화면)에서 `.PutSave(` 0건. 서버 경로 `PUT /v1/games/{game}/save`(`Program.cs:154`)는 살아 있음 | 확인 필요 | 5-6 참고: 서버가 새 계정(판 1)이면 형식만 맞는 세이브를 그대로 받는다. 기기가 안 쓰면 경로를 닫는 것을 검토 |
| 1-22 | `src/Game.Online/OnlineContracts.cs:1189` `IOnlineService.RegisterPushToken` | 푸시 토큰 등록 | 기기 쪽에서 `.RegisterPushToken(` 0건 (서버 경로 `Program.cs:210`은 있음) | 확인 필요 | 기기가 토큰을 보내지 않아 푸시가 갈 수 없다. FCM 연결을 아직 안 한 것이면 backlog에 적어 둠 |

### 1.3 서버 (`server/`)

| # | 파일:줄 | 무엇 | 근거 | 판정 | 제안 |
|---|---|---|---|---|---|
| 1-23 | `server/Game.Server/Admin.cs:77` | `GuardWith` (private) | 선언 말고 쓰는 곳 없음 | 지워도 됨 | 지움 |
| 1-24 | `server/Game.Server/GooglePlay.cs:139` | `FromKey` | 테스트만 (1곳) | 확인 필요 | 테스트용이면 그대로 |

- 서버 경로 61개(`Program.cs` 45 · `Admin.cs` 16)를 기기 호출(`HttpOnlineService`) · 관리 화면(`wwwroot`)과 맞춰 봤다. 기기가 부르지 않는 경로는 1-21 · 1-22 두 개다.

### 1.4 화면 (`unity/Assets/Game/Scripts/`)

| # | 파일:줄 | 무엇 | 근거 | 판정 | 제안 |
|---|---|---|---|---|---|
| 1-25 | `unity/Assets/Game/Scripts/Screens/FormationScreens.cs:629` | `CreateUnitScreen` (GameScreen) | `new CreateUnitScreen` 0건 — 여는 곳 없음. 다른 GameScreen은 모두 1곳 이상에서 엶 | 지워도 됨 | 지움 (문구 `ui.formation.createUnit` · `noUnit*`도 미사용) |
| 1-26 | `unity/Assets/Game/Scripts/Boot/GameContext.cs:981` | `SaveReplay` | 부르는 곳 없음 | 확인 필요 | 새 전투가 끝나도 **녹화를 저장하지 않는다**. 녹화 화면(`ReplayScreens`)에 새 기록이 안 쌓임 — 의도 확인 |
| 1-27 | `unity/Assets/Game/Scripts/Boot/GameContext.cs:193,195` | `SoundOn` · `SetSound` | 부르는 곳 없음 (음량은 `SetBgmVolume` · `SetSfxVolume` 사용) | 지워도 됨 | 지움 |
| 1-28 | `unity/Assets/Game/Scripts/Boot/GameContext.cs:516,1041` · `Boot/GameApp.cs:244` | `ClearHires` · `Tobe` · `CurrentScreen` | 부르는 곳 없음 | 지워도 됨 | 지움 |
| 1-29 | `unity/Assets/Game/Scripts/UI/Sfx.cs:49,59` | `Ambience` · `StopAmbience` | 부르는 곳 없음 → 합성음 `"battle"`(전투 배경음)도 안 쓰임 | 확인 필요 | 전투 배경음을 뺀 것인지 확인 후 지움 |
| 1-30 | `unity/Assets/Game/Scripts/UI/UiParts.cs:555,784,1275` · `UI/UiCards.cs:26` · `UI/UiKit.cs:285` | `ResTag` · `GeneralDetailCard` · `OldSegmentTabs` · `TierName` · `DataColor` | 부르는 곳 없음 | 지워도 됨 | 지움 (`OldSegmentTabs`는 이름대로 옛 부품) |
| 1-31 | `unity/Assets/Game/Scripts/Battle3D/ArtCatalog.cs:87,95,97,327` | `TryGet(key, out ArtModel)` · `RiderYOf` · `TintOf` · `Tinted` | 부르는 곳 없음. 카탈로그는 `CrowdGround.cs:429`에서 소품(`prop.*`)만 읽음 | 지워도 됨 | 병사 · 장수 모델을 카탈로그에서 읽던 코드 — 3-1과 같이 정리 |
| 1-32 | `unity/Assets/Game/Scripts/Battle3D/SoldierMeshes.cs:17,267,376` · `Battle3D/CrowdField3D.cs:596` · `Battle3D/CosmeticLooks.cs:73` | `Hat` · `PalanquinWoodColor` · `FallenScale` · `TroopOf` · `AwayFromTeams` | 부르는 곳 없음 | 지워도 됨 | 지움 (`SoldierMeshes` 투구는 사용자 PC 쪽 작업이었으니 데스크탑 확인) |
| 1-33 | `unity/Assets/Game/Scripts/Screens/SortiePrep.cs:24` `Enemies` · `Screens/ResultScreen.cs:20` `StoryTabShown` · `Screens/SecretScreens.cs:35` `FoundCount` · `Screens/FormationScreens.cs:1135` `Corner` · `Screens/TerritoryScreens.cs:479` `GeneralNames` · `Screens/LooksTabView.cs:309` `LooksTabExt` | 메서드 · 클래스 | 부르는 곳 없음 | 지워도 됨 | 지움 |

- 행동 종류(`ActionKinds`) 39개는 모두 `PlayerActionRunner.Apply`에 처리가 있다. 기기 화면이 만들지 않는 행동은 `store.restore`(1-13) · `unit.disband`(1-14) 둘이다.

## 2. 데이터 짝 맞추기

찾은 방법: (가) `strings.ko.json` 키 3,011개마다 코드 문자열(그대로 일치) · 다른 데이터 JSON의 값 · 코드의 접두어 조립(`"ui.x." + id`, `$"ui.x.{id}"`)에 걸리는지 봤다. (나) 코드의 `T("...")` 글자 키가 문구에 있는지 봤다. (다) `data/` JSON의 속성 이름마다 코드 문자열에 있는지 봤다 (id가 키인 사전은 손으로 걸렀다).

| # | 파일:줄 | 무엇 | 근거 | 판정 | 제안 |
|---|---|---|---|---|---|
| 2-1 | `data/Themes/ancientwar/strings.ko.json` | 코드 · 데이터 어디에도 안 걸리는 문구 키 **428개** (전체 3,011개의 14%). 많은 묶음: `ui.formation.` 39 · `ui.event.` 35 · `ui.terr.` 32 · `ui.territory.` 31 · `ui.cmd.` 28 · `ui.sortie.` 23 · `ui.gacha.` 18 · `ui.general.` 16 · `ui.sample2.` 16 · `ui.hire.` 14 · `ui.merc.` 13 · `ui.radial.` 12 | 방법 (가). 전체 목록은 부록 A | 확인 필요 | 묶음째 지울 수 있는 것부터: `ui.event.*` · `ui.cmd.*` · `ui.radial.*` · `ui.order.*` · `ui.aim.*` · `ui.quick.*` (옛 전투 화면, 97개)는 화면 코드가 없어 **지워도 됨**. 나머지는 데스크탑이 화면 기준으로 확인 |
| 2-2 | `data/Themes/ancientwar/strings.ko.json` | 접두어 조립으로만 걸리는 키 447개 | 방법 (가)의 "아마 쓰임" — id가 실제로 그 값을 내는지는 못 봄 | 확인 필요 | 정리 대상 아님. 다만 접두어 뒤 id가 없어진 것(예: 옛 맵 `map.lake_naval`)이 섞여 있을 수 있음 |
| 2-3 | 화면 코드 전체 | 코드가 찾는데 문구에 없는 **글자 그대로의 키: 0개** | 방법 (나): `T("...")` 호출 가운데 없는 것은 모두 접두어(`"ui.terr.plant."` 등)였음 | — | 문제 없음 |
| 2-4 | `data/Ui/dialogue.json` (파일 전체) | 대사 장면 설정 (`typeCharsPerSecond` 등 4개) | `dialogue.json` · 그 키들이 `src/` · 화면에서 0건 | 지워도 됨 | 대사 장면 화면이 없어졌으면 지움 |
| 2-5 | `data/Maps/lake_naval.json` · `marsh_lake.json` · `test_ambush.json` | 맵 3개 | 맵 id가 코드 · 테스트 · 다른 데이터 어디에도 없음 (문구 `map.*`만 있음) | 지워도 됨 | 지움 (문구 `map.lake_naval` 등도) |
| 2-6 | `data/Maps/hills_valley.json` · `river_ford.json` · `test_forest.json` · `test_mountain_pass.json` · `test_plain.json` | 맵 5개 | 테스트(`CrowdBattleTests` · `TerritoryBattleTests`)와 `data/Territory/*.json`에서만 | 확인 필요 | 영토 데이터가 가리키는 것은 남기고, 테스트 전용은 `tests/` 쪽 Fixtures로 옮길지 검토 |
| 2-7 | `data/Rules/ruleFlags.json` | 규칙 스위치 48개 가운데 **26개**가 코드에 이름이 없음: fogOfWar · fogMemory · skillPointRegen · formationCounters · formationStats · unitAutonomy · holdDefense · restSurprise · flankBonus · terrainRules · terrainCombat · heightBonus · fireSpread · ambushConfusion · supplyConsumption · pauseAllowed · speedControl · retreatChoice · generalSpeech · duelGrowth · windRange · windMove · friendlyFire · formationSynergy · battleCapture · duelCapture | 방법 (다). 스위치는 `IsEnabled("이름")` 또는 상수로 읽는데 이 26개는 어느 쪽에도 없음 | 지워도 됨 | 옛 전투 스위치 — 지움. 새 전투는 스위치를 거의 안 봄 (dev-rules 5장 "규칙 스위치"와 어긋남, 6장에서 다룸) |
| 2-8 | `data/Rules/skills.json` | 스킬 효과 속성 30개가 코드에 이름이 없음: setupSec · surprisePp · confusionRatio · moraleDamage · damagePerSourceTroop · fallCells · captureRiskPct · baseChance · perIntellect · stealPct · floodSec · mudSec · sacrificePct … | 방법 (다) | 확인 필요 | 새 전투(`CrowdSkills`)가 안 읽는 옛 스킬 효과. 그 스킬 자체가 지금 전투에서 동작하는지 확인 |
| 2-9 | `data/Rules/contests.json` | `battleEffects`(winnerMorale · loserMorale · loserRetreats · loserInjury · winnerPoints …) · `actionMap` | 방법 (다) | 지워도 됨 | 전투 중 대결 효과 — 1-5 · 1-6과 같이 |
| 2-10 | `data/Rules/troopTypes.json` | 병종 능력치 `pursuit` · `detection` · `judgment` | 방법 (다). 능력치는 `stats.json` 정의로 읽히므로 이름이 코드에 없을 수 있음 | 확인 필요 | 새 전투가 이 값을 쓰는지 확인 |
| 2-11 | `data/Rules/conditions.json` (날씨 · 시간대) · `data/Rules/speech.json` · `data/Rules/formations.json`의 `wins` | 읽기는 하지만 쓰는 곳 없음 | 1-8과 같은 근거 | 확인 필요 | 1-8과 같이 정함 |
| 2-12 | `data/Ui/uiKit.json` · `data/Ui/styles.json` | 역할 `card.*.compact` · `card.*.detail` · `card.*.mini` 8개, 종류 `loading` · `picture`, 스타일 `temp1` · `ink` · `jaju` | 방법 (다). 부품 꾸미기는 id를 데이터에서 돌려 읽으므로 이름이 코드에 없을 수 있음 | 확인 필요 | 데스크탑 확인 (부품 꾸미기 담당) |
| 2-13 | `config/services.*.json` | `auth.google` · `auth.apple` | 방법 (다). `ServiceIds.AuthFor(...)`가 `"auth." + 수단`으로 조립 — 쓰임 | — | 문제 없음 |

## 3. 미사용 리소스 후보

찾은 방법: `unity/Assets/Game/Resources/` 파일 67개(`.meta` 제외)를 `Resources.Load` 호출 24곳 · `Art/catalog.json` · `.mtl`의 `map_Kd`와 이름으로 맞췄다. LFS 원본은 못 받으므로 내용(FBX 안의 재질 참조 등)은 못 봤다. 씬 · 프리팹은 화면을 코드로 만들어 GUID 참조가 없다고 보고 확인하지 않았다 (데스크탑 확인 필요).

| # | 파일:줄 | 무엇 | 근거 | 판정 | 제안 |
|---|---|---|---|---|---|
| 3-1 | `unity/Assets/Game/Resources/Art/catalog.json` | 카탈로그 키 12개 가운데 6개만 쓰임. 안 쓰이는 키: `soldier.catapult` · `soldier.warship` · `general.default` · `general.commander` · `mount.horse` · `prop.building` | 카탈로그를 읽는 곳은 `CrowdGround.cs:402-409`의 `prop.forest/grass/hill/mountain/marsh/burnt`뿐. 병사 · 장수 · 말은 지금 코드 도형(`SoldierMeshes` · `LookMeshes`) | 확인 필요 | 아래 3-2 모델과 같이 정리 |
| 3-2 | `Resources/Art/Models/`: `general.fbx` · `general_commander.fbx` · `Anim/Rig_Medium_General.fbx` · `horse.obj/.mtl` · `soldier_catapult.obj/.mtl` · `ship.obj/.mtl` · `house.obj/.mtl` · `knight_texture.png` · `barbarian_texture.png` · `Textures/castle_colormap.png` · `Textures/pirate_colormap.png` · `Textures/kaykit_medieval.png` | 3-1의 안 쓰이는 키만 가리키는 모델 · 텍스처 16개 | 카탈로그 → 모델, `.mtl` → 텍스처로 이어 봄. `knight_texture` · `barbarian_texture`는 `docs/impl/unity/art.md:101-102`에 장수 FBX용으로 적혀 있음 | 확인 필요 | 지우면 빌드 크기가 줆 (`Resources`는 통째로 빌드에 들어감, collab.md 6장 "Resources에는 쓰는 것만"). 다시 쓸 계획이면 `Resources` 밖으로 |
| 3-3 | `Resources/Audio/alert.ogg` | 효과음 | `Sfx.Play("alert"` 0건. `Sfx.Play`에 글자로 오는 id: click · clash · drum · cheer · gong | 확인 필요 | 변수로 부르는 한 곳(`Sfx.cs`의 `Play(id, vol)`)이 있어 확정은 못 함. 안 쓰면 지움 |
| 3-4 | `Resources/Ui/icons/lock.png` | 아이콘 | `"lock"` · `icons/lock` 0건. 아이콘은 `"Ui/icons/" + id`로 부르고 id는 자원 · 능력치 · `bell` · `settings` · `shop` | 확인 필요 | 안 쓰면 지움 |
| 3-5 | `Resources/Ui/troops/engineer.png` 등 병종 그림 7개 | 병종 그림 | `UiParts.cs:954` · `CosmeticScreens.cs:108,306`이 병종 id로 부름 — 쓰임 | — | 문제 없음 |
| 3-6 | `unity/Assets/Game/Scripts/UI/UiParts.cs:217` · `UI/SegmentArt.cs:65,93` · `UI/UiKit.cs:98,518` | 코드가 찾는데 **파일이 없는** 그림: `Ui/title_art` · `Ui/seg_<id>_on/off` · `Ui/<uiKit 그림 id>` (`scene.army` 등 22개) | `Resources/Ui/` 아래에는 `icons/` · `troops/`뿐 | 확인 필요 | 없으면 코드 그림으로 대신하게 되어 있음 (`UiKit.cs:98`은 경고 로그). 받을 그림 목록으로 관리하거나 로그를 끔 |
| 3-7 | `Resources/Materials/GameLit.mat` · `GameUnlit.mat` · `Fonts/body.ttf` · `title.otf` · `Art/portraits/_default.png` · `Audio/click · clash · drum · gong.ogg` | — | 각각 `Resources.Load` 글자 경로로 부름 — 쓰임 | — | 문제 없음 (재질은 사용자 PC 파일이라 언급만) |

## 4. 규칙 위반 (CLAUDE.md 핵심 규칙)

| # | 파일:줄 | 무엇 | 근거 | 판정 | 제안 |
|---|---|---|---|---|---|
| 4-1 | `src/` 전체 | 규칙 코드의 `float` / `double` | `\b(float\|double)\b` 검색: 걸리는 것은 `Services.cs:110,118`(배너 광고 높이 픽셀 — 서비스 경계)과 `Fix.cs:118 ToDisplayDouble`(화면 표시용)뿐 | — | 위반 없음 |
| 4-2 | `src/` 전체 | `DateTime.Now` · `UtcNow` 직접 사용 | 검색: `ITimeProvider.cs:15`(기본 구현)뿐 | — | 위반 없음 |
| 4-3 | `src/` 전체 | 시드 없는 난수 | `new Random` · `Guid.NewGuid` · `UnityEngine.Random` 0건 | — | 위반 없음 |
| 4-4 | `src/*.csproj` · `tests/Game.Tests/ArchitectureTests.cs:13-25` | 의존 방향 | csproj 참조를 손으로 확인 — 허용표와 같고 Unity 참조 없음. 테스트가 통과 | — | 위반 없음. 다만 `docs/impl/core.md` 2장 그림의 "Territory — Flow는 아직 쓰지 않음"은 낡음 (`Game.Flow.csproj`가 Territory를 참조) |
| 4-5 | `server/Game.Server/FirestoreStore.cs:116` · `Stores.cs:935` · `FirebaseAuth.cs:97,107,109` | 서버가 `DateTime.UtcNow`를 직접 씀 | 검색. `FirestoreStore.cs:116`은 넣은 순서 번호, `Stores.cs:935`는 파일 저장, `FirebaseAuth`는 키 캐시 | 확인 필요 | 규칙 계산이 아니라 기반 코드라 급하지 않음. 테스트에서 시간을 못 바꾸는 곳이므로 서버 시계(`Now()`)로 모으는 것을 검토 |
| 4-6 | `src/Game.Flow/TerritoryFlags.cs:541,603-612,654-656` · `TerritoryBattles.cs:50-56` · `StoryFlow.cs:220,301` · `Hiring.cs:176-206` · `HireBook.cs:134,136` · `HireDraft.cs:55,72` · `src/Game.Campaign/Roster/CorpsValidator.cs` (17곳) | 규칙 코드 안의 **한국어 문구**가 화면에 그대로 나감 | 한글 문자열 검색 239줄 가운데 데이터 오류 예외를 뺀 것. 화면이 그대로 보여 주는 곳: `TerritoryScreens.cs:1752,2012`(`plan.Errors[0]`) · `FormationScreens.cs:569`(`ed.Errors()`) · `TerritoryScreens.cs:1053,1064`(`CheckSiege`) | 확인 필요 | "문구는 데이터" 위반. 규칙은 이유 코드(영문 id)를 돌려주고 화면이 `ui.*` 키로 바꾸게 (`PlantResults` 방식과 같게) |
| 4-7 | `src/Game.Battle.Model/Crowd/CrowdBattle.cs:529,824,1709,2006,2060,2107,2111` | 코드에 박힌 전투 수치: 장수의 성문 타격 ×2, 지력 기준 50, 걸음 ×1.1, 진군 목표 10칸, 간격 ×1.3, 멈춤 거리 0.2 · 풀림 거리 0.8 | `Fix.From(Int\|Ratio)(숫자` 검색 47곳 가운데 100(퍼센트) · 초기값을 뺀 것 | 확인 필요 | "수치는 데이터" — `crowd.json`으로 옮길지 정함 (움직임 다듬기 값이라 그대로 둘 수도 있음) |
| 4-8 | `src/Game.Flow/PlayerActions.cs:25,181,341,343` · `SortieAdvice.cs:15-16` · `Upkeep.cs:21` · `src/Game.Online/OnlineContracts.cs:102-103,167,211` · `src/Game.Campaign/Roster/Army.cs:32` | 코드 상수로 둔 규칙 수치: 한 번에 낼 행동 200 · 오프라인 72시간 · 시각 오차 120초 · 출진 군량 1 ~ 10분(기본 3) · 유지비 최대 400일 · 닉네임 2 ~ 10자 · 탈퇴 유예 7일 · 부계정 20 · 군단 칸 6 | `const (int\|long)` 검색 | 확인 필요 | 서버와 기기가 같은 코드를 쓰므로 어긋나지는 않음. 운영 중 바꿀 값(오프라인 시간 · 유예 · 부계정 수)만 데이터로 |
| 4-9 | `src/Game.Flow/*` (합 약 6,900줄: `TerritoryFlags.cs` 715 · `StoryFlow.cs` 613 · `CloudSync.cs` 599 …) | `docs/impl/core.md` 2장 "규칙은 Flow에 두지 않는다"와 달리 영토 · 깃발 · 일일 경제 · 고용 · 뽑기 규칙이 Flow에 있음 | 파일 크기와 내용 (예: `TerritoryFlags.CheckSiege` · `Refill` · `DailyEconomy`) | 확인 필요 | 문서를 지금 구조에 맞게 고치거나(쉬움), 규칙을 모듈로 옮김(큼). 6장 문서 어긋남과 같이 |
| 4-10 | `unity/Assets/Game/Scripts/Screens/GachaScreen.cs:155` · `TerritoryScreens.cs:1260` | `new System.Random(문자열.GetHashCode())` | `string.GetHashCode()`는 실행 환경마다 값이 다를 수 있음 (같은 배너 · 문장이 기기마다 다른 모양) | 확인 필요 | 겉모습뿐이라 급하지 않음. 고정 해시(FNV 등)로 |
## 5. 기기 · 서버 어긋남 후보

찾은 방법: 기기 접착 코드(`GameContext.cs`) · 흐름(`src/Game.Flow/`) · 화면에서 세이브 상태를 바꾸는 곳마다 호출 경로를 따라가, 서버(`GameModules.cs` · `BattleVerifier.cs`)가 같은 상태에 닿는지 읽어서 확인했다. 진짜 서버와 기기 안 가짜 서버(`CloudSync.cs`)의 검사도 나란히 읽었다. 실행해서 재현하지는 않았다. 5-1 ~ 5-3은 해당 줄을 한 번 더 열어 확인했다.

| # | 파일:줄 | 무엇 | 근거 (읽은 호출 경로) | 판정 | 제안 |
|---|---|---|---|---|---|
| 5-1 | `src/Game.Flow/StoryFlow.cs:459,484-495,527` | **전투 결과 반영 시각이 기기와 서버에서 다름.** 부상병 회복 예약 · 장수 부상 기한 · 포로/구출 기한 · 숨은 보상 시각이 모두 `_time.UtcNow` 기준 | 기기는 전투가 **끝난** 시각의 시계로 `ApplyResult`를 부름 (`CrowdSortie.cs:62`). 서버는 `BattleVerifier.VerifySave`(`BattleVerifier.cs:42,61`)가 `PlayedAt`(= 출진 준비 시각)으로 고정한 시계로 같은 함수를 부름. 차이 = 전투 길이 (깃발전 최대 300초). 서버가 받으면 서버 세이브로 맞춰지지만, 서버에 닿지 않아 기록이 남은 동안 `unit.heal` · `general.heal`을 하면 서버는 이미 회복된 뒤라 처리가 실패하고 남은 기록 전체가 거절됨 | 버그 의심 (#352와 같은 종류, 오프라인 기록 때) | `ApplyResult`의 시각을 모두 `plan.PreparedAtUnixSeconds`로 통일 |
| 5-2 | `unity/Assets/Game/Scripts/Boot/GameContext.cs:703,728,731,744,748,750` | **서버 세이브를 읽는 요청이 남은 행동 기록을 먼저 올리지 않음**: 용병 등록 · 수비 등록 · 깃발 꽂기/추가 파견 · 공성전 준비 · 회수 · 수비판 진형 | 서버는 이 요청에서 서버 세이브로 사본을 만듦 (`GameModules.cs:342,548,556,564,589,595`). 기기는 `Online.X`로 바로 넘김. 직전 행동의 올리기가 진행 중이거나 대기(Queued)면 서버는 옛 병력 · 편성으로 깃발 사본을 만들거나 `notInFormation`으로 거절. 먼저 `Flush`하는 곳은 충원(`TerritoryScreens.cs:1006`)뿐 | 버그 의심 | 이 요청들이 `Flush`를 먼저 하고 기록이 비었을 때만 보내게 |
| 5-3 | `unity/Assets/Game/Scripts/Screens/TerritoryScreens.cs:2007-2009` · `Screens/SampleBattle2Screen.cs:136` | **출진 확정(곡식 · 고용비 차감)을 기기 세이브에 저장하지 않음** | `Sortie()`는 `Tick → Prepare → Confirm` 뒤 `Ctx.Save()` 없이 전투로 감. 저장은 전투 끝(`CrowdSortie.cs:63`)뿐. 전투 중 앱이 꺼지면 디스크 세이브는 차감 전이고, 이어하기 → `ApplyResult`가 남은 곡식을 지갑에 더함. 온라인이면 서버가 다시 계산해 덮지만 온라인 꺼짐 · 대기 동안은 곡식 · 고용비가 공짜. `GameContext.cs:1008` · `ResumeScreens.cs`의 "가져간 군량은 이미 썼다" 주석과 다름 | 버그 의심 | `Confirm` 직후 `Ctx.Save()` |
| 5-4 | `src/Game.Flow/StoryFlow.cs:164-170` · `Upkeep.cs:79-96` · `PlayerActions.cs:225-229` | 화면 `Tick`과 서버의 정산 순서가 달라 **이탈 병력 수**가 달라질 수 있음 | `Upkeep.Desert`는 `u.Troops`만 셈 (부상병 제외). 기기는 화면을 열 때마다(`MainScreen.cs:121`) 정산 → 회복, 서버는 다음 행동 시각에 한 번에 정산 → 회복. 부상병이 회복된 뒤 이탈 시각이 오면 기기는 회복된 병력 포함 10%, 서버는 회복 전 병력의 10%. `Upkeep.cs:14` "몇 번 나눠 정산해도 같은 답"이 회복이 끼면 깨짐 | 확인 필요 | 정산 칸마다 그 시각까지의 회복을 먼저 하거나, 이탈 기준을 병력 + 부상병으로 |
| 5-5 | `src/Game.Flow/CloudSync.cs:95-112` · `GameContext.cs:408,609` · `docs/impl/server.md:102` | 처음 연결 때 **기기 진행을 올리는 길이 코드에 없음** | `CloudSync.Start`는 `FromServer` · `Offline`만 냄. `SyncOutcomes.Uploaded`를 만드는 곳이 없고 기기에서 `PutSave`를 부르는 곳도 없음. 온라인 꺼짐으로 진행하다 켜면 서버의 새 게임이 기기 세이브를 덮음. 문서와 `GameContext.cs:609` 주석은 "진행이 앞선 쪽이 남는다" | 확인 필요 | 의도면 죽은 것(`Uploaded` 분기 · `IOnlineService.PutSave` · 서버 `Put`)을 지우고 문서를 고침. 아니면 올리기를 다시 넣음 |
| 5-6 | `server/Game.Server/GameModules.cs:220-226` · `Program.cs:154` | 서버 `PUT /save`: **새 계정(판 1)이면 형식만 맞는 세이브를 그대로 받음** | `Put`은 `save.Revision == 1`이고 `FromJson`이 읽히면 저장. 내용(자원 · 장수) 검사는 없음. 기기는 이 경로를 안 씀 (5-5, 1-21) | 확인 필요 | 기기가 안 쓰면 경로를 닫음 (새 계정이 만든 세이브를 올릴 수 있는 길) |
| 5-7 | `src/Game.Flow/CloudSync.cs:147` · `GameContext.cs:420` · `Screens/ShopScreens.cs:264` | 행동 기록을 통째로 버릴 때 **결제 행동도 같이 버려짐** | `FlushJournal`은 하나라도 거절되면 `Journal.Clear()`, `StartSync`도 판이 다르면 Clear. `store.purchase`(영수증 포함)가 같은 묶음 뒤쪽에 있으면 지급 없이 사라짐. 소모성 상품은 복원 대상도 아님. 지금은 가짜 영수증이라 실제 피해 없음 | 확인 필요 (실제 결제 전에) | 결제 행동은 버릴 때 따로 남겨 다시 보냄 |
| 5-8 | `src/Game.Flow/PlayerActions.cs:222-231` · `GameContext.cs:430-433` | 실패한 행동도 상태를 바꿈: 유지비 시작 시각이 기기에만 찍힐 수 있음 | `Apply`는 처리 전에 `Upkeep.Settle(start: true)` · `CatchUp`을 함. 처리가 실패하면 기기는 기록에 안 넣지만 `UpkeepAtUnixSeconds`는 이미 찍힘. 계정당 처음 한 번, 서버가 받으면 맞춰짐. `Do`의 "아무것도 바뀌지 않음" 주석과 다름 | 확인 필요 (영향 작음) | 사본에 적용해 보고 성공하면 바꾸거나, 실패 때 되돌림 |
| 5-9 | `src/Game.Flow/CloudSync.cs:257` ↔ `server/Game.Server/GameModules.cs:191` | 가짜 서버의 행동 처리에 **운영 켜고 끄기(배너 · 상품)가 연결 안 됨** | 진짜 서버는 `Toggles = () => _store.ContentOf(Code)`. 가짜는 `new PlayerActionRunner(defs)`뿐이라 꺼진 배너 · 상품을 받음 | 확인 필요 (개발 전용) | `_actions.Toggles = () => Content` 한 줄 |
| 5-10 | `src/Game.Flow/CloudSync.cs:337` ↔ `GameModules.cs:291,312-320` | 영수증 "사용됨" 처리 시점이 다름 | 진짜 서버는 세이브가 저장된 뒤에만 기록. 가짜는 검사 순간 `_used.Add` — 같은 묶음 뒤 행동이 거절돼도 영수증이 쓴 것으로 남음 | 확인 필요 (개발 전용) | 가짜도 통과했을 때만 넣음 |
| 5-11 | `src/Game.Flow/CloudSync.cs:241-242,329,428-430,579` | 가짜 서버는 세이브만 디스크에 남김 | 깃발 장부 · 우편 · 출석 · 고용 이력 · 쓴 영수증은 메모리. 앱을 다시 켜면 출석을 또 받고, 안 받은 수입 우편과 깃발이 사라짐 | 확인 필요 (개발 전용, 의도일 수 있음) | 주석으로 한계를 밝히거나 같이 저장 |
| 5-12 | `unity/Assets/Game/Scripts/Screens/PracticeScreens.cs:184-192` · `GameContext.cs:667-689` | 미리보기와 실제 적용의 상태가 다를 수 있음 (연습 대결 · 모집) | 미리보기는 `CatchUp` 없이, 실제 `Do`는 `CatchUp` 뒤에 돌림. 그 사이 경상이 회복되면 다시 돌린 판이 달라지거나 "저장 안 됨". 모집은 `Do` 결과를 보지 않음(`GameContext.cs:675,687`). 기기와 서버끼리는 같음 | 확인 필요 (드묾) | 미리보기도 `Actions.Apply`를 사본에 씀 |
| 5-13 | `unity/Assets/Game/Scripts/Screens/TerritoryScreens.cs:2007-2008` | 출진 직전 `Tick`과 `Prepare`가 시계를 따로 읽음 | 서버는 `PreparedAt` 하나로 `Tick`(`BattleVerifier.cs:98`). 두 읽기 사이에 초가 넘어가고 그 초에 회복 · 정시가 걸리면 출진 준비가 달라져 불일치 | 확인 필요 (극히 드묾) | 5-1과 같이 출진 시각 하나로 `Tick` · `Prepare` · `ApplyResult`를 묶음 |

확인했고 문제 없어 보인 것:
- 화면이 세이브를 직접 고치는 곳은 없다. 징병 · 치료 · 훈련 · 승급 · 스킬 · 치장 · 길잡이 · 교환 · 포로 · 난이도 · 우편은 모두 `ctx.Do`(행동)를 거친다. 예외는 위의 출진과 개발 도구 `ScreenTour.cs`(잠깐 바꾸고 되돌림)뿐이다.
- 행동 시각은 서버 시각 보정된 시계로 찍는다. 모집 · 무료 모집 · 연습 · 교환 · 장수 치료 · 포로 · 광고 제거 기간 · 하루 한도(교환 · 연습)가 모두 행동 시각 기준이라 양쪽이 같다. 출석은 서버 기록 · 서버 시각이다.
- 전투 제출(`SubmitBattle`)은 진짜 · 가짜 서버가 같은 검사를 같은 순서로 한다. 행동 제출의 우편 받기 · 깃발 충원 검사도 같다. `dev.*`의 마스터 검사는 진짜 서버만 한다 (가짜는 개발용).
- 영토 범위(`TerritoryScope`)는 꽂기 · 추가 파견 · 공성전 · 회수 · 수비판 · 충원 · 용병 등록에서 규칙이 실제로 보는 깃발을 모두 담는다.
- 깃발 파견은 세이브를 고치지 않고 서버 장부의 사본으로만 둔다 — 기기 쪽 변경이 없다.
- 음량 · 알림 · 지도 색 · 플레이 시간 · 도감 NEW · 녹화 · 이어하기는 세이브 밖이라 서버 검증과 무관하다.
## 6. 문서 어긋남

찾은 방법: `verification.md`의 번호(R 144개 · N 8개)를 뽑아 `tests/` · `src/` · `server/` · 화면 주석에서 번호로 찾았다 (R-1이 R-10에 걸리지 않게 단어 경계로). 30개 남짓 행은 코드 · 데이터와 직접 맞춰 봤다 — 괄호 안 수치 43개(`crowd.json` · `flags.json` · `campaign.json` · `economy.json` · `gacha.json`)는 **모두 일치**했다. 어긋남은 수치가 아니라 "옛 전투에 기대던 동작이 지금 전투에서 안 일어남" 쪽에 몰려 있다. 구현 · 구조 문서는 실제 폴더 · 선언과 맞췄다.

### 6.1 규칙 행과 실제 동작이 다른 곳

| # | 파일:줄 | 무엇 | 근거 | 판정 | 제안 |
|---|---|---|---|---|---|
| 6-1 | `docs/design/verification.md:58` (R-6) ↔ `src/Game.Battle.Model/Crowd/CrowdBridge.cs:211` | **전투 중 군량 소비가 일어나지 않음** | 결과를 만들 때 `StartSupply = c.Supply, RemainingSupply = c.Supply`로 같은 값. `SupplyCalculator.BattleConsumption`은 테스트만 부름(1-10). 그래서 `StoryFlow.cs:471`이 지참 곡식을 전량 돌려줌 | 버그 의심 | 소비를 넣을지, R-6을 "출진 지참량 계산용"으로 고칠지 결정 |
| 6-2 | `docs/design/verification.md:132` (R-104) ↔ `src/Game.Flow/DefeatAdvice.cs:70` | 패배 팁 `supply`(군량 0)는 절대 안 뜸 | 조건이 `StartSupply > 0 && RemainingSupply <= 0`인데 6-1 때문에 둘이 늘 같음 | 버그 의심 | 6-1 결정에 따라 팁을 빼거나 살림 |
| 6-3 | `docs/design/verification.md:128` (R-99) ↔ `src/Game.Flow/StoryFlow.cs:257,515` | **용병 배신이 실제 전투에서 일어나지 않음** | `BetrayToTeam`은 채우지만 `Crowd/` · `CrowdSorties.cs`에 "Betray"가 없음. 결과 `Events`가 늘 비어(1-2) 환불 처리에 못 들어감. 테스트도 없음 | 버그 의심 | 새 전투에 넣거나 R-99를 "구현 전"으로 표시. 화면 문구 `ui.merc.hint`("돌아서면 고용비는 돌려받음", `TerritoryScreens.cs:1722`)도 같이 |
| 6-4 | `docs/design/verification.md:112` (R-53) ↔ `data/Rules/secrets.json` · `src/Game.Flow/Secrets.cs:251,261` | 숨은 보상 2개(불 · 일기토) 모두 실제 전투에서 못 얻음. 행의 예시(step04 · step05)는 없는 스텝 | 조건이 `Result.Events` · `Result.Contests`를 보는데 둘 다 늘 빈 목록(1-2). R-170(`:195`)은 스텝 숨은 보상 "없음" | 확인 필요 | 행의 예시를 고치고 조건을 지금 전투 기준으로 다시 정함 |
| 6-5 | `docs/design/verification.md:105` (R-46) ↔ `src/Game.Flow/BattleVerifier.cs:113` | "지역 차지(혼자 리 단계)" 전투는 서버에서 통과할 수 없음 | 명령 기록(CrowdCommands)이 없으면 `badSortie`. R-166(`:191`)은 영지 깃발 스텝만 받음 | 확인 필요 | R-45 ~ R-48(지역 방식)에 "깃발 방식으로 바뀜" 표시 |
| 6-6 | `docs/design/verification.md:111` (R-52) ↔ `src/Game.Flow/TroopGrowth.cs:11` · `data/Rules/troopGrowth.json` `_comment` | 승급 조건에 "조건 스텝 클리어"가 남음 | R-170은 "병종 승급의 스텝 조건 없음". 승급 12개에 step 값 없음 | 지워도 됨 | 행 · 코드 주석 · 데이터 주석에서 문구 삭제 |
| 6-7 | `docs/design/verification.md:137` (R-111 ①) ↔ `src/Game.Flow/Cosmetics.cs:275` | "스텝 첫 클리어 보상"이 규칙으로 남음 | 코드는 `story:` 경로를 데이터 오류로 처리 | 지워도 됨 | R-170에 맞게 고침 |
| 6-8 | `docs/design/verification.md:60` (R-7) ↔ `unity/Assets/Game/Scripts/Screens/TerritoryScreens.cs:1726-1737` | "플레이어가 증감할 수 있다"인데 화면에 증감 단추 없음 | 곡식 카드는 이름표 + 값만. 규칙 쪽 `request.Supply`(`StoryFlow.cs:299`)는 남아 있음 | 확인 필요 | 화면에 넣을지 문장을 뺄지 (데스크탑이 출진판을 고칠 때 같이) |
| 6-9 | `docs/design/verification.md:132` (R-104) ↔ `src/Game.Flow/DefeatAdvice.cs:35-37` · `Screens/ResultScreen.cs:110-116` · `data/Ui/mainTabs.json` | 패배 팁 바로가기 `shared`("공략 보기 ›")가 **없는 탭**으로 감 | `Go("shared")` → `ShowMain("shared")`. `mainTabs.json`에 `shared` 탭 없음. 공략 공유(R-81)는 지운 규칙 | 버그 의심 | `defeatTips.json` · `DefeatAdvice` 기본값에서 `shared`를 뺌. 문구 `ui.result.tip.other` · `ui.result.go.shared`도 |
| 6-10 | `docs/design/verification.md:184` (R-159) | "계급 출진 군단 수 1 · 2 · 3 · 4 · 6 · 9"는 옛 값 | `campaign.json` 계급표는 corps 모두 9, armies 1 · 2 · 2 · 3 · 3 · 4 (R-175와 같음) | 확인 필요 | 본문 값을 지금 값으로 |

### 6.2 번호 · 표 · 테스트 안내

| # | 파일:줄 | 무엇 | 근거 | 판정 | 제안 |
|---|---|---|---|---|---|
| 6-11 | `docs/design/verification.md` | **테스트에서 번호로 찾을 수 없는 R 17개**: R-21 · 22 · 25 · 26 · 53 · 54 · 55 · 99 · 101 · 104 · 126 · 146 · 151 · 155 · 156 · 183 · 186 | 번호 검색. 그 코드를 부르는 테스트도 없는 것 10개: R-21 · 22 · 99 · 101 · 104 · 126 · 151 · 155 · 156 · 183. 테스트는 있을 수 있으나 번호가 안 붙은 것 6개: R-25 · 26 · 53 · 54 · 55 · 146. R-186은 화면 규칙. N은 모두 테스트 있음 | 확인 필요 | 10개는 테스트 추가 또는 "테스트 없음" 표시, 6개는 테스트 이름에 번호 |
| 6-12 | `docs/design/verification.md` (전체) | R-149 행이 없음 | 코드 10곳(`CrowdField3D.cs:34` · `LooksTabView.cs:12` 등) · `cosmetics.json:4` · `content/cosmetics.md:170`에서 씀 | 확인 필요 | R-149(병사 겉모습 세트) 행 추가 |
| 6-13 | `docs/design/verification.md:5` | 지운 규칙 목록에 R-1 ~ 3 · R-11 ~ 17이 빠짐. R-14 · R-15는 검사와 테스트가 살아 있음 | `DataValidator.cs:33,38` · `tests/Game.Tests/VerificationRuleTests.cs:105,108` | 확인 필요 | R-14 · R-15 행을 되살리거나 검사 · 테스트를 지움 |
| 6-14 | `docs/design/verification.md:86-87,215-219` | 표 머리는 3칸인데 R-175 ~ R-194 · R-185 행은 4칸, R-143은 5칸. 순서도 R-194 뒤에 R-185 → R-173 → R-172 → R-171 | 줄마다 칸 수를 셈: 3칸 111행 · 4칸 20행 · 5칸 1행 | 지워도 됨 (정리) | 머리에 "정답 예시" 칸을 넣고 번호 순으로 |
| 6-15 | `docs/design/verification.md:237-254` (8.1 테스트 위치) | 없는 테스트 파일 · 이름을 가리킴: `BattleSimulationTests` · `VisionSkillTests` · `AiContestTests` · `EnvironmentCaptureTests` · `EventSpeechTests` · `OrderQueueTests` · `RoleAdvanceTests` · `BattleControlTests` · `StepBalanceTests`, 서버 `ServerTests.BattleTimeWindow` · `TerritoryCapture` · `HireFlow`. 지운 번호(R-16 · 17 · 20 · 11 ~ 13 · 23 · 34 · 36 ~ 38, N-10)도 남음 | `tests/`에 해당 파일 · 메서드 없음 | 지워도 됨 | 그 줄을 지우고 Crowd 테스트 안내로 |
| 6-16 | `docs/design/verification.md:20-27` | "예시 수치" 표에 지운 규칙 값(보정 상한 · 진형 상성 ±25 · 사기 계수) | 해당 절은 `:5`에서 지웠다고 함 | 확인 필요 | 쓰는 값만 남김 |
| 6-17 | `src/Game.Data/Defs/BattleDefs.cs:19-220` · `data/Rules/combat.json:10-174` · `BattleEvents.cs:21-95` · `VictoryConditions.cs:12-16` | 지운 규칙 번호(R-56 · 58 · 60 · 65 · 73 · 77 ~ 80 · 82 ~ 85 · 92 · 93 · 103) 주석과 옛 전투 데이터 정의가 남음 | 번호별 검색 | 확인 필요 | 1.1의 죽은 코드 정리와 같이 |
| 6-18 | `src/Game.Flow/CloudSync.cs:586` · `src/Game.Online/OnlineContracts.cs:1157` · `server/Game.Server/GameModules.cs:94` · `Stores.cs:110` | "녹화 공유 (R-81)" 머리 주석만 남고 내용 없음 | `SharedReplay` · `ShareReplay` 선언 없음 | 지워도 됨 | 주석 삭제 |

### 6.3 구현 · 구조 문서가 실제와 다른 곳

| # | 파일:줄 | 무엇 | 근거 | 판정 | 제안 |
|---|---|---|---|---|---|
| 6-19 | `docs/impl/core.md:65-138` (5장 전체) · `:14` · `:142-156` (6장) · `:163,170` | **옛 전투 시뮬레이션을 지금 있는 것처럼 설명** | `BattleSimulation` · `BattleControl` · `AiPlanner` · `SpeechPlanner` · `CommandRegistry` · `VictoryRegistry` · `SkillRegistry` · `StepProgress` · `StepSimulator` 모두 `src/`에 선언 없음. 지금 전투는 `src/Game.Battle.Model/Crowd/` | 지워도 됨 | 5 · 6장을 병사 단위 전투 · 깃발전 흐름으로 다시 씀 |
| 6-20 | `docs/impl/core.md:21,26` · `docs/design/structure.md:189` · `CLAUDE.md:28` · `docs/README.md:26` · `docs/dev-rules.md:85` | "기준 전투(Golden/)" · "스텝(Steps/)" | `tests/Game.Tests/Golden` · `data/Steps` 없음. 지금은 지문 상수 하나(`CrowdDeterminismTests.cs:16-17`). `tests/Game.Server.Tests`는 폴더 목록에 없음 | 확인 필요 | "기준 전투 지문"으로 바꾸고 폴더 목록을 실제대로 |
| 6-21 | `docs/impl/core.md:33-39` | 의존 그림: Territory "(Flow는 아직 쓰지 않음)", Online → Data만 | `Game.Flow.csproj`가 Online · Territory 참조, `Game.Online.csproj`가 Battle.Model 참조 (`ArchitectureTests.cs:22,26`도 허용) | 지워도 됨 | 그림 고침 |
| 6-22 | `docs/impl/core.md:172,180,23` | "세이브 형식 v3" · "일기토 · 논쟁 엔진 — 아직 하지 않은 것" · tools에 `unity_meta.py`만 | `CampaignSaveService.cs:23` `CurrentVersion = 5`. 엔진은 있음(`ContestEngine.cs:181,189`). `tools/`에 `crowd_maps.js` · `naturalearth_*.js` · `resource_icons.js` · `troop_pictures.js`도 있음 | 지워도 됨 | 고침 |
| 6-23 | `docs/impl/server.md:53-57,40-75,65,102` | 없는 경로 `/replays` 3개(녹화 공유)가 표에 있고, 있는 경로 `/territory/plant` · `/recall` · `/board` · `/devSeed`가 없음. "준비 1분 전 공성전 거절"(지금 `siegePrepSeconds: 0`), "기기 쪽 클리어 스텝이 더 많으면"(5-5) | `Program.cs:240,264,273,282` · `data/Territory/flags.json` | 확인 필요 | 표와 문장을 지금대로 |
| 6-24 | `docs/design/structure.md:24-51,48,72` · `docs/design/flow.md:21,65` · `docs/impl/unity/architecture.md:476` | 모듈 지도에 영토(Territory) 없음, Replay "공략 공유 · 검색 · 추천", "스토리 스텝 + 편성", "스토리 탭" 흐름, "새 스텝 = Steps/stepNN.json" | `src/Game.Territory` 있음. 스토리 탭 · 스텝 · 공략 공유는 없어짐 | 확인 필요 | 영토 한 줄 추가, 스토리 · 공유는 삭제 또는 TO-BE 표시 |

- `CLAUDE.md`의 나머지(테스트 명령 · fixture 경로 · `GameCoreSmokeTests` · 서버 테스트가 sln에 포함 · Unity 버전)는 실제와 맞았다.

### 6.4 화면 도움말 문구 (화면 코드로 확인한 것)

| # | 파일:줄 | 무엇 | 근거 | 판정 | 제안 |
|---|---|---|---|---|---|
| 6-25 | `data/Themes/ancientwar/strings.ko.json:1328` (`ui.sortie.info.supply`) | "[−] [+]로 바꿀 수 있습니다" · "곡식이 떨어지면 사기가 떨어지고" | `TerritoryScreens.cs:1726-1737`: 카드에 이름표 + 값만, 단추 없음. 전투 중 소비도 없음(6-1) | 버그 의심 (문구) | 두 문장 삭제 (6-1 · 6-8 결정과 같이) |
| 6-26 | `strings.ko.json:1326-1330` (`ui.sortie.info.power` · `.enemies` · `.hire` · `.defense`) | 전력 · 적 병력 · 용병 · 수비군 설명 | `power`를 쓰는 `SortiePrep.Power`(`SortiePrep.cs:69`)를 부르는 곳이 없고, 나머지 3개는 키 검색 0건. `enemies`의 "대략의 병력 · 척후"는 "적은 보이지 않는다" 결정(`SortiePrep.cs:66`)과 반대 | 지워도 됨 | 메서드와 문구 삭제 |
| 6-27 | `data/Rules/guides.json:5-46` · `strings.ko.json:2664-2677` | 처음 안내 6묶음(welcome · step · battle · formation · care · general)이 **절대 안 뜸**. 문구도 스토리 탭 · step01 · [직접 지휘] · [위임 출진] 설명 | `GuideOverlay.Show`는 `MainScreen.cs:301` 한 곳, 자리 = "tab." + 탭 id. story · care 탭이 없고 formation · general은 묶음 `army` 탭으로 열림(`MainScreen.cs:61-65,83`). 뜨는 것은 `tab.practice`뿐 | 지워도 됨 | 6묶음을 지우거나 지금 탭(territory · army) 기준으로 다시 씀 |
| 6-28 | `strings.ko.json:1674,1800,1722-1725,2140,3008` (`ui.sample2.desc` · `ui.sample2.hint` · `ui.defBoard.tapHint` · `trapDesc.*` · `moveHint` · `ui.board.hint` · `ui.formation.boardHint`) | 코드에서 안 쓰는 설명 문구 | 키 · 앞머리 검색 0건 | 지워도 됨 | 삭제 (2-1과 같이) |

- `ui.terr.unitsOutHint`(− 복귀, + 파견)는 `TerritoryScreens.cs:645,661-662`의 카드와 맞았고, `ui.attend.hint`는 `economy.json` `missedResets: false`와 맞았다.
## 7. 그 밖에 버그로 보이는 것

### 7.1 규칙 · 서버 (`src/` · `server/`)

읽은 범위: `src/Game.Flow` · `Game.Campaign` · `Game.Online` · `Game.Foundation` · `Game.Territory`의 주요 파일과 `server/Game.Server` 전체. **덜 본 곳(검색만)**: `CrowdTerrain.cs` · `CrowdSiege.cs` · `CrowdFormations.cs` · `CrowdRules.cs` · `ContestEngine.cs` · `Game.Data/Defs/*` · `Secrets.cs` · `Cosmetics.cs` · `FormationEditor.cs` · `GeoTiles.cs`. 전투(Crowd)에서 결과를 바꾸는 비결정 순서는 찾지 못했다.
"실행 확인"은 검토 중에 이미 빌드된 테스트 DLL과 `data/`를 불러 작은 프로그램으로 돌려 본 것이다 (저장소에 남기지 않음). 7-1 · 7-5 · 7-7 · 7-11 · 7-12는 해당 줄을 한 번 더 열어 확인했다.

| # | 파일:줄 | 무엇 | 근거 (실패 상황) | 판정 | 제안 |
|---|---|---|---|---|---|
| 7-1 | `src/Game.Flow/Gacha.cs:136-140` · `src/Game.Flow/PlayerActions.cs:102,225` | **무료 모집 하루 한도 우회** | 날이 "다르면"(`!=`) 사용 기록을 지움. 행동 시각을 `0`과 지금으로 번갈아 보내면 매번 초기화. 서버 시간 검사는 0을 지금으로 바꿔 통과시키지만(`RecordTime.Resolve`) 실행은 원래 값 0으로 함. **실행 확인: 무료 모집 20개가 한 제출에서 모두 통과** (정상은 2번째에서 거절). 자정 ±120초에 어제 / 오늘을 번갈아도 같음 | 버그 의심 | 날이 앞으로 갈 때만(`day > GachaFreeDay`) 초기화하고, 서버는 바꾼 시각을 행동에 넣어 실행 (시각 0 거절) |
| 7-2 | `src/Game.Flow/DailyEconomy.cs:202` · `src/Game.Flow/Practice.cs:177` | 교환 · 연습 하루 한도도 같은 방식 | 같은 `!=` 초기화. **실행 확인: 하루 한도 5,000짜리 교환이 10번(50,000) 통과.** 연습은 코드만 확인 | 버그 의심 | 7-1과 같이 |
| 7-3 | `src/Game.Flow/PlayerActions.cs:101-102,109` · `Gacha.cs:146` · `src/Game.Campaign/Captivity/CaptivityService.cs:101,117` | 모집 · 포로 등용 결과를 **기기가 준 시드**로 정함 | 고친 기기는 좋은 결과가 나오는 시드를 골라 보낼 수 있음. 포로 등용은 행동 시각 0이면 실패 시각도 0으로 적혀 재시도 대기가 안 걸림 | 버그 의심 (설계 확인) | 시드는 서버가 정하거나 서버 값과 섞음 |
| 7-4 | `src/Game.Flow/PlayerActions.cs:225-229` · `Upkeep.cs:45-48` | 행동 시각 0이면 유지비 정산 · 회복을 건너뜀 | 유지비는 시각 있는 행동에서만 시작. 시각을 늘 0으로 보내는 기기는 유지비가 시작되지 않음 | 확인 필요 | 서버에서 바꾼 시각으로 항상 정산 |
| 7-5 | `src/Game.Flow/BattleVerifier.cs:109-115` · `CrowdSorties.cs:72-76` | **서버가 전투가 끝났는지 확인하지 않음** | 서버는 `ClaimedTicks`까지만 다시 돌려 지문 · 틱만 비교. `ClaimedTicks = 0`도 통과해 손실 없는 "패배"가 반영됨. 깃발전이면 진 것으로 처리돼 대상 깃발에 보호 시간이 붙음(`TerritoryFlags.cs:690`) → 부계정으로 손실 없이 보호를 계속 걸 수 있음 | 버그 의심 | 다시 돌린 전투가 끝나지 않았으면(`IsOver` 아님) 거절 |
| 7-6 | `src/Game.Flow/HireBook.cs:149` · `BattleVerifier.cs:42-43,66` | 고용 하루 한도 · 대기시간 우회 | 고용 기록 중 전투 시각보다 뒤인 것은 세지 않음. 전투 시각은 세이브 시각보다 120초 앞까지 허용. **실행 확인: 기록 시각 1000, 전투 시각 900이면 사용 0 · 대기 0** | 버그 의심 | 미래 기록도 세고, 세이브 시각이 뒤로 가지 않게 |
| 7-7 | `server/Game.Server/GameModules.cs:237` · `src/Game.Flow/TerritoryFlags.cs:537-543` | 깃발에 나간 장수 출진 금지(R-175) 우회 | 검사가 `s.Compositions == null`이면 통과. 편성을 빼고 보내면 기본 편성으로 출진하고, 이기면 그 장수가 두 번째 깃발의 수비가 됨 | 버그 의심 | 서버가 실제 쓴 편성으로 검사 |
| 7-8 | `src/Game.Flow/TerritoryFlags.cs:577-593` | 회수(Recall)에 공성전 중 검사가 없음 | 추가 파견(`:493`) · 수비판(`:198`) · 충원(`:115`)은 `UnderSiege`로 막는데 회수만 없음. 수비자가 준비 중에 회수하면 공격이 거절됨. 일부만 회수할 때 스냅샷이 null이면(`:588-589`) 장수 목록만 바뀌고 옛 수비가 남음 | 확인 필요 | 회수에도 공성전 검사, 스냅샷 실패 시 거절 |
| 7-9 | `server/Game.Server/GameModules.cs:301-303,323` | 깃발 충원이 검사 → 세이브 → 채우기 세 단계 | 저장 뒤 채울 때 주인을 다시 보지 않음. 그 사이 깃발이 넘어가면 새 주인 수비가 채워지거나, 값만 내고 채워지지 않음 | 확인 필요 | 채우기 단계에서 주인 · 필요 인원 재검사 |
| 7-10 | `server/Game.Server/GameModules.cs:329-337` | 스토어 확인(acknowledge / consume) 실패 시 기록만 남김 | 다시 시도하는 곳이 없음. 로그에 "3일 안에 다시 확인 필요"만 찍힘. 구글은 미확인 결제를 자동 환불하므로 지급은 됐는데 환불될 수 있음 | 확인 필요 (미완성) | 미확인 거래 재시도 작업 |
| 7-11 | `server/Game.Server/GameModules.cs:548-550` | 수비 등록에서 null 참조 → 500 | 요청 몸이 비거나 JSON이 틀리면 `req`가 null. `req?.Situation`으로 스냅샷은 만들어질 수 있고 이어서 `req.RegionId`에서 예외 | 버그 의심 | `req == null`이면 먼저 거절 |
| 7-12 | `src/Game.Foundation/Geo/GeoPoint.cs:33` | `TryParse`가 예외를 던짐 | **실행 확인: `"1e15,0"` · `"1e25,0"` 모두 OverflowException.** `GET /territory?at=1e15,0&r=100` · 꽂기 · devSeed가 500 | 버그 의심 | 범위를 먼저 검사하거나 예외를 false로 |
| 7-13 | `server/Game.Server/GooglePlay.cs:105-111` | 영수증 파싱이 `JsonException`만 잡음 | `{"purchaseToken":{}}` 같은 영수증은 InvalidCastException → 행동 제출 500 | 확인 필요 | `Exception`으로 잡아 null |
| 7-14 | `server/Game.Server/FirestoreStore.cs:563-564` | 영토 장부는 읽은 문서를 전부 다시 씀 | 연합 쪽(`:607`)은 바뀐 것만 쓰는데 영토는 무조건. 전체 범위 지도 보기(`GameModules.cs:517,523`) · 관리자 보기(`Admin.cs:202`)는 조회인데도 모든 깃발을 쓰는 트랜잭션이 됨 (비용 · 충돌) | 버그 의심 | 연합처럼 바뀐 것만 씀 |
| 7-15 | `server/Game.Server/FirestoreStore.cs:728` (비교 `:148,177`) | 옮기기(Import)가 `altOwner` 칸을 안 씀 | 가짜 계정 목록은 그 칸으로 찾음. 옮긴 뒤 마스터의 가짜 계정 목록이 비고 개수 한도도 0으로 봄 | 버그 의심 | Import도 `PutAccount`와 같은 칸으로 |
| 7-16 | `server/Game.Server/Push.cs:173-184,119` · `GameModules.cs:566-573` | 푸시 전송을 저장소 잠금 · 트랜잭션 안에서 함 | 메모리 · 폴더 저장소는 FCM 응답(최대 10초) 동안 전체 잠금. Firestore는 트랜잭션이 다시 돌면 중복 전송. `INVALID_ARGUMENT`도 무효 토큰으로 보고 지움 | 확인 필요 | 토큰만 읽고 잠금 밖에서 전송 |
| 7-17 | `server/Game.Server/Stores.cs:393-421` · `FirestoreStore.cs:336-373` · `Program.cs:72` | 계정 영구 삭제가 연합을 정리하지 않음 | 지운 계정이 연합 구성원 · 대표 · 신청 목록에 남음. 대표가 지워지면 관리할 사람이 없음. `/v1/me`마다 인증 전에 삭제 훑기가 돎 | 확인 필요 | 삭제 때 연합에서 뺌, 훑기는 예약 작업으로 |
| 7-18 | `server/Game.Server/Program.cs:47,328-333` · `Stores.cs:270-279` | 입력 크기 · 요청 수 제한이 없음 | 전투 제출의 명령 기록 길이에 상한이 없고 제출마다 전투를 다시 돌림. 게스트 계정은 무제한 생성. 토큰은 만료 · 회수가 없음 | 확인 필요 (출시 전) | 몸 크기 · 명령 수 상한, 요청 수 제한, 토큰 만료 |
| 7-19 | `src/Game.Territory/FlagDefs.cs:118,128` | 깃발 키의 숫자 ↔ 글자가 현재 문화권을 따름 | 음수 좌표에서 음수 기호가 다른 로캘이면 기기 키와 서버 키가 어긋남. 한국 좌표는 양수라 지금은 안 드러남 | 확인 필요 | `InvariantCulture` 지정 |
| 7-20 | `src/Game.Flow/Practice.cs:114` · `TerritoryFlags.cs:19` · `DailyEconomy.cs:101` | "하루" 계산이 세 군데 | 연습 · 무료 모집 · 깃발 잃은 수는 UTC 자정, 출석 · 교환은 `dayStartUtcOffsetHours`(9시간). 무료 모집은 한국 09시에, 출석은 00시에 바뀜 | 확인 필요 | 한 함수로 합침 |
| 7-20a | `src/Game.Foundation/Save/ISaveStore.cs:45-46` | 세이브 쓰기가 지우고 옮김 | 주석은 "끊겨도 안 깨지게"인데 지운 직후 끊기면 `.tmp`만 남고 세이브가 없음 | 버그 의심 | `File.Replace`를 쓰거나 읽을 때 `.tmp` 복구 |
| 7-20b | `src/Game.Flow/TerritoryLedger.cs:58-60` | 받을 것이 0이어도 받은 시각을 갱신 | 쌓인 양이 내림으로 0이면 빈 사전이 돌아오는데 null만 검사. 자주 받으면 수입이 사라짐 | 확인 필요 | 받은 것이 있을 때만 갱신 |
| 7-20c | `src/Game.Battle.Model/Crowd/CrowdSkills.cs:181` | 광역 피해가 늘 화살비 정의를 씀 | 대기 중인 모든 `areaDamage`에 화살비 반지름을 적용. 화살비 정의가 없으면 null 참조 | 확인 필요 | 대기 항목에 스킬 id를 담음 |
| 7-20d | `src/Game.Campaign/Roster/GeneralUnits.cs:79,222` | 기본 진형이 사전 열거 순서에 달림 | 진형을 안 적으면 `Known()[0]`. 기기와 서버 런타임에서 순서가 같아야 같은 결과 | 확인 필요 | 정렬한 목록 사용 |
| 7-20e | `src/Game.Flow/TerritoryFlags.cs:599-600,628-631` | `CheckSiege`의 `location` 매개변수를 쓰지 않음 | 공성전 검사가 겹치는 원만 봄. 위치 검사를 뺀 것인지 빠뜨린 것인지 알 수 없음 | 확인 필요 | 의도면 매개변수 삭제 |
| 7-20f | `src/Game.Foundation/Math/Fix.cs:52` (비교 `:57,62`) | 곱셈은 내림, 나눗셈은 0 쪽으로 버림 | 음수에서 반올림 방향이 다름 (`core.md` 3장에는 적혀 있음) | 확인 필요 | 그대로 두되 음수를 쓰는 계산이 있는지 확인 |
| 7-20g | `src/Game.Flow/CloudSync.cs:299-356` (비교 `GameModules.cs:228-326`) | 기기 안 가짜 서버가 서버 로직을 따로 구현 | 이미 어긋난 곳: 녹화 저장 조건(`:322` vs 서버 `:262`), 등록자 보상 우편 없음, 개발 행동 검사 없음 (5-9 ~ 5-11과 같은 뿌리) | 확인 필요 | 공통 부분을 한 함수로 |
| 7-20h | `server/Game.Server/wwwroot/unitygame1.html:147` | Firebase 웹 API 키가 페이지에 있음 | 공개용 키지만 제한 설정은 확인 못 함 | 확인 필요 | 콘솔에서 키 제한 확인 |

끝나지 않았음을 알리는 주석 (`TODO` · `FIXME` · `NotImplementedException`은 `src/` · `server/`에 0건):
- `server/Game.Server/Admin.cs:20` — `Game:AdminGoogle=off`면 키만으로 관리자 ("개발 중 … 출시 전에 켬").
- `src/Game.Data/Defs/CampaignDefs.cs:45` — 진형을 모두 열어 둠 ("익히는 길이 생길 때까지 … 나중에 닫음").
- `src/Game.Data/Defs/Definitions.cs:164` · `src/Game.Flow/Cosmetics.cs:157` · `DailyEconomy.cs:42` — 원화 가격 · 중복 보상 엽전 · economy.json 수치 "임시값".
- `src/Game.Battle.Model/Crowd/CrowdBattle.cs:62,948,2055` — "지금은 generalPresets, 나중에 캠페인 장수에서", 진형 상성표 "지금은 비어 있음", 행군 중 장수 자리 "나중에 성향으로".
- `server/Game.Server/TerritoryScope.cs:30` — 전체 범위 "DB 단계에서 지도는 화면 범위로 바꾼다" (7-14와 연결).
- 낡은 주석 (구현은 이미 있음): `src/Game.Online/OnlineContracts.cs:261` · `src/Game.Flow/Purchases.cs:105,149` · `server/Game.Server/Stores.cs:13` · `src/Game.Foundation/Time/ITimeProvider.cs:6`.
- 주인 없는 문서 주석 (다른 멤버 위에 남음): `src/Game.Battle.Model/Crowd/CrowdBattle.cs:451-454,694-699,782,845-849,1957-1960` · `server/Game.Server/Program.cs:359` · `Admin.cs:314`.

### 7.2 화면 코드 (`unity/Assets/Game/Scripts/`)

읽은 범위: 정독 = `Boot/GameApp` · `GameContext` · `TerritoryScreens` · `HiringScreens` · `SettingsScreen` · `MainScreen`(앞 400줄) · Title · Startup · Resume · `CrowdSortie` · `Online/` 3개 · `Loading` · `Toast`. 부분 = `SampleBattle2Screen` · `CrowdField3D` · `FlagBoardScreens` · `FormationScreens` · Gacha · Shop · Replay · Practice · Master · `UiParts`. **거의 못 본 곳(검색만)** = `ContestScreen` · `UiKit` · `UiCards` · `TroopGrowthScreens` · `GeneralScreen` · `CosmeticScreens` · `SecretScreens` · `TestBattleScreens` · `LooksTabView` · `FlagViews` · `Battle3D` 나머지 · `Editor/`. Unity를 돌릴 수 없어 모두 코드 읽기로만 확인했다. 7-21 · 7-23은 해당 줄을 한 번 더 열어 확인했다. 경로는 `unity/Assets/Game/Scripts/` 기준.

| # | 파일:줄 | 무엇 | 근거 (실패 상황) | 판정 | 제안 |
|---|---|---|---|---|---|
| 7-21 | `Screens/SampleBattle2Screen.cs:28` (OnBack 없음) · `:1155` | **출진 전투 중 안드로이드 뒤로 키가 확인 없이 메인으로 나감** | 이 화면은 `OnBack`을 재정의하지 않아 기본값(`App.ShowMain()`, `GameScreen.cs:32`)이 실행됨. [닫기]의 물러나기 확인(`CloseOrWithdraw`)을 건너뛰고 `Finish`도 안 불림. 곡식은 이미 썼고 결과는 반영 안 되며 이어하기 기록만 남음 | 버그 의심 | `OnBack`에서 `CloseOrWithdraw()`를 부르고 true 반환 |
| 7-22 | `Boot/GameApp.cs:157` | 뒤로 키로 닫는 판 목록에 `ActionDim` · `RatesDim` · `Guide`가 빠짐. `CondDim`은 만드는 코드가 없음 | `Ui.ActionPopup`(`UI/UiParts.cs:1604`) · 모집 확률 팝업(`Screens/GachaScreen.cs:276`) · 처음 안내(`UI/GuideOverlay.cs:26`)가 열린 채 뒤로 키를 누르면 판은 그대로이고 화면이 메인으로 바뀌거나 종료 확인 창이 뜸 | 버그 의심 | 세 이름을 목록에 넣고 `CondDim`은 뺌 |
| 7-23 | `Boot/GameContext.cs:500-516` | 고용 초안(`_hires`)을 비우는 `ClearHires()`를 아무도 안 부름 | ① 용병을 담은 뒤 깃발 A 공격 준비를 열기만 하면 담은 것이 A 초안으로 옮겨짐. 나와서 깃발 B를 공격하면 새 빈 초안이라 **담은 용병이 말없이 사라짐**. ② A를 공격한 뒤 같은 A를 다시 공격하면 **지난 고용이 그대로 다시 들어감** | 버그 의심 | 전투 시작 때 `ClearHires()`, 출진 화면을 떠날 때 담은 것을 되돌림 |
| 7-24 | `Screens/TerritoryScreens.cs:29,56,482,1111,1663-1664` · `Screens/HiringScreens.cs:567` | **화면 정적 상태가 계정이 바뀌어도 남음** | 로그아웃 · 구글로 바꾸기 · 가짜 계정 바꿔 타기는 `App.Reboot()`으로 새 `GameContext`만 만들고 정적 필드는 그대로. 남는 것: `Owners` · `MyAllianceId` · `_plantPick` · 연합 목록 `_cache` · 출진판 `_board` · 출석 `_lastAttendance`. 예: 가짜 계정으로 바꾼 뒤 지도에 마스터의 연합이 내 연합으로 칠해짐 | 버그 의심 | `Boot()`에서 화면 정적 상태를 한 번에 비우는 함수 호출 |
| 7-25 | `Screens/TerritoryScreens.cs:56-57,93,1423` | `MyAllianceId` · `AllianceChecked`가 앱 실행 중 한 번만 받아짐 | 연합 탭에서 가입 · 탈퇴 · 창설해도 갱신되지 않아 지도의 연합 색 · 연합 단추가 옛 상태. 첫 조회가 실패해도 다시 묻지 않음 | 버그 의심 | 연합 응답을 받을 때마다 갱신, 실패 시 `AllianceChecked = false` |
| 7-26 | `Screens/TerritoryScreens.cs:953-972` · `Online/UnityLocationService.cs:86` | 위치 확인 중 공통 로딩이 없음 | GPS 최대 20초 · 권한 창 최대 60초 동안 화면을 누를 수 있음. 지도를 한 번 더 누르면 두 번째 요청이 `_busy`로 바로 실패 → 실패 토스트와 다시 그리기. 그 뒤 첫 요청이 성공해도 `root == null`이라 꽂기 판이 안 열림 | 버그 의심 | `WithLocation`의 요청을 `Loading.Begin()`으로 감쌈 |
| 7-27 | `Screens/TerritoryScreens.cs:1060-1073` | [공격] 뒤 위치 콜백이 화면이 닫혔는지 안 봄 | 대기 중에 다른 탭으로 가도 콜백이 `ctx.StartSiege`를 보내고 공성전 준비 화면으로 바꿔 버림. 실패 갈래만 `root != null`을 검사 | 버그 의심 | 콜백 첫 줄에 `if (root == null) return;` |
| 7-28 | `Screens/TerritoryScreens.cs:1006-1010` | 충원: 서버에 닿지 않아도 "충원 완료" | `ctx.Do(FlagRefill)`로 곡식은 기기에서 먼저 빠짐. `Flush` 결과가 대기(Queued)여도 거절(Rejected)만 보므로 완료 문구가 뜸. 깃발은 안 채워짐 | 버그 의심 | 대기면 "나중에 반영" 안내 또는 실패 처리 |
| 7-29 | `Screens/TerritoryScreens.cs:820-827` | [내 깃발] 목록: 불러오기 실패가 "깃발 없음"으로 보임 | `res == null`이어도 `Owners`를 빈 목록으로 넣어 `ui.terr.flagsEmpty`가 뜨고, 다시 받지도 않음 | 버그 의심 | 실패면 `Owners`를 그대로 두고 실패 문구 |
| 7-30 | `Screens/TerritoryScreens.cs:1651` (OnBack 없음) · `:1673` · `:1625-1629` | 공격 준비 화면에서 뒤로 가면 공성전 준비가 서버에 남음. 취소 결과도 안 봄 | `StartSiege`가 성공한 뒤 뒤로 나가면 `CancelSiege`를 안 부름 → 그 깃발은 창 시간이 지날 때까지 다른 사람에게 "공격 중". `CancelSiege`가 실패해도 "취소했습니다" | 확인 필요 | 뒤로 갈 때 취소 호출, 실패면 실패 토스트 |
| 7-31 | `Screens/HiringScreens.cs:184,376` · `Screens/FormationScreens.cs:66,658,775,862` · `Screens/SortiePrep.cs:105` | "깃발에 나간 장수" 판정이 영토 탭의 정적 캐시에만 의존 | 이번 실행에서 영토 탭을 안 열었으면 `TerritoryTabView.Owners == null` → 파견 중이 아닌 것으로 봄 (용병 등록 버튼이 켜지고 편성 불가 표시가 빠짐). 같은 반복문이 7곳에 복사돼 있음 | 확인 필요 | 깃발 목록을 `GameContext`에 두고 한 곳에서 판정 |
| 7-32 | `Screens/FormationScreens.cs:511,517` | 편성 저장 실패 때 알림 없음 | 511: 오류가 있거나 `Do`가 false면 토스트 없이 다시 그림. 517: [저장하고 나가기]인데 오류가 있으면 저장 없이 초안을 버림 | 버그 의심 | 실패 까닭 토스트, 517은 오류면 나가지 않음 |
| 7-33 | `Boot/GameContext.cs:855-863` | 서버 답이 오면 고치던 편성 초안이 말없이 사라짐 | `Adopt()`가 `_formation = null`. 앞선 행동의 올리기 답이 편성을 고치는 도중에 오면 초안이 없어지고 묻지도 않음 | 확인 필요 | 고친 초안이 있으면 새 상태에 다시 얹음 |
| 7-34 | `Boot/GameContext.cs:221-226` · `Screens/SettingsScreen.cs:291,157` | 알림 스위치: 서버 저장 실패를 버림. 설정을 다시 그릴 때마다 서버 요청 2건 | `SetPushSettings` 결과를 무시 → 기기 값만 바뀐 채 다음 그리기에서 서버 값으로 되돌아감. 음량 [−][+] 한 번마다 내 정보 · 알림 설정 GET이 나감 | 버그 의심 | 실패면 기기 값을 되돌리고 토스트. 요청은 화면을 처음 열 때만 |
| 7-35 | `Screens/ShopScreens.cs:260-266` · `Screens/HiringScreens.cs:206` | 결제에 공통 로딩 · 두 번 누름 방지 · 결과 알림이 없음. 등록 해제 결과도 안 봄 | 답이 오기 전에 버튼을 다시 누를 수 있고, 실패 · 취소 때 아무 말 없이 다시 그림 | 확인 필요 | `Loading.Wrap` + 결과 토스트 |
| 7-36 | `Screens/HiringScreens.cs:371` | 가격 화면의 [‹]가 예전 "등록" 목록 화면으로 감 | [내 용병] → [용병 등록] → `HirePriceScreen` → 뒤로 = `HireRegisterScreen`. 이 화면은 여기 말고 여는 곳이 없음 | 버그 의심 | 뒤로 = 용병 탭 |
| 7-37 | `Battle3D/CrowdField3D.cs:616,658,698,719` · `Battle3D/SoldierLook.cs:56-75` · `UI/Loading.cs:201-205` | 전투 중 매 프레임 병사 수만큼 문자열 할당. 로딩이 없을 때도 매 프레임 목록 생성 | `Draw()`가 병사마다 묶음 키 문자열을 만들고 `look.Key`는 부를 때마다 `StringBuilder` 2개. 병사 수천 × 60fps → GC 끊김 | 버그 의심 (성능) | 부대마다 묶음을 미리 찾아 두고 `Key`는 한 번 만들어 저장 |
| 7-38 | `Screens/TerritoryScreens.cs:191,212,431-437` | 지도를 그릴 때마다 JSON을 반복 파싱 | `Troops(o)`가 부대마다 `OnlineJson.Read<UnitState>`, 정렬 비교 한 번에 최대 4번 | 확인 필요 (성능) | 깃발별 병력 합을 한 번 구해 두고 정렬 |
| 7-39 | `Boot/GameApp.cs:83` | 자동 로그인이 실패하면 시작 단계마다 다시 시도 | 구글 계정 창을 취소한 뒤 다음 시작 단계(스플래시 → 버전 확인 → 약관 → 타이틀)가 또 `AutoSignIn`을 불러 창이 다시 뜰 수 있음 | 확인 필요 (폰에서) | 실패면 재시도는 타이틀의 [다시 로그인]만 |
| 7-40 | `Boot/GameApp.cs:127-132,144` · `Boot/GameContext.cs:280` | 플레이 시간: 앱이 뒤로 갈 때 기록 안 함 | 주석은 "앱이 뒤로 갈 때 기록"인데 `AddPlayTime(…, flush: true)`를 부르는 곳이 없음 → 끌 때마다 최대 30초 빠짐 | 버그 의심 (작음) | 뒤로 갈 때 기록 |
| 7-41 | `UI/Portrait.cs:296-300` · `Boot/GameContext.cs:946-963,301-317,837-847` | 계정이 바뀌어도 남는 것: 프로필 사진(주소가 바뀌어도 옛 사진) · 도감 "본 것"(`prefs.codexSeen`) | 새 사진 받기가 실패하면 앞 계정 사진으로 그림. 앞 계정이 본 id는 새 계정에서 NEW가 안 뜸 | 확인 필요 | 주소가 바뀌면 사진 비움, 로그아웃 때 키 삭제 |
| 7-42 | `Screens/SettingsScreen.cs:415-426` | 개발용 [세이브 초기화] 뒤처리 없음 | 토큰까지 비우는데 다시 시작하지 않아 메모리의 서버 연결 · 화면은 옛 상태. 이어하기 기록도 안 지움 | 확인 필요 (개발용) | 이어하기 지우고 다시 시작 |
| 7-43 | `Screens/PracticeScreens.cs:30,33,126` | `ctx.Defs.Practice` null 검사 없음 | 연습 규칙 파일이 없으면 `Practice`는 null인데 탭은 바로 `.DailyLimit`을 읽음. 지금 데이터에는 파일이 있음 | 확인 필요 | null이면 준비 중 안내 |
| 7-44 | `UI/Ui.cs:60` · `UI/Sfx.cs:69` · `UI/TroopPictureRenderer.cs:109` · `Battle3D/CrowdField3D.cs:1008` · `Screens/CosmeticScreens.cs:61,108,306` · `Screens/FormationScreens.cs:128` | Unity 객체에 `??` · `?.` | `Resources.Load<…>() ?? …` · `Shader.Find() ?? …` · `transform.Find(…)?.…` — "Unity 객체는 `== null`" 규칙 위반 | 확인 필요 (규칙) | `== null` 삼항으로 |
| 7-45 | `Screens/FormationScreens.cs:532` `CorpsEditScreen` · `:590` `UnitPickerScreen` · `Screens/HiringScreens.cs:674` `HirePickScreen` · `:323` `HireRegisterScreen` | **바깥에서 여는 곳이 없는 화면** | `CorpsEditScreen` ↔ `UnitPickerScreen`은 서로만 엶 (`:562,583`). `HirePickScreen`은 자기 자신만 엶 (`:696`). `HireRegisterScreen`은 7-36의 뒤로로만 닿음. `CreateUnitScreen`은 1-25 | 지워도 됨 | 삭제 (`CorpsEditScreen`은 주석에도 "07 시안 전 임시 화면") |
| 7-46 | `Screens/TerritoryScreens.cs:449,453-459` | 안 쓰는 함수 `Rough` · `Pending` | 부르는 곳 없음. `Rough`에는 한글("1천 미만")이 박혀 있음 | 지워도 됨 | 삭제 |
| 7-47 | `Boot/GameContext.cs:715,728` | 안 쓰는 `CollectTerritory` · `RegisterDefense` | 화면에서 부르는 곳 없음 | 확인 필요 | 지역 방식(R-45 ~ 48, 6-5)과 같이 정리 |

하드코딩 문구 (사용자에게 보이는 것):
- `Boot/GameApp.cs:69,152,219` 오류 화면 문구 ("데이터를 불러오지 못했습니다." · "화면 처리 중 오류가 났습니다." 등 — 152 · 219는 `ctx.T`를 쓸 수 있음), `Screens/TitleScreen.cs:144` "오류", `Screens/MasterScreens.cs:156` "설정".
- `"Lv."` 접두: `SettingsScreen.cs:155,460` · `HiringScreens.cs:244` · `TerritoryScreens.cs:1477` · `SortiePrep.cs:148` · `GeneralScreen.cs:120,122` · `PracticeScreens.cs:52,81` · `FormationScreens.cs:956` · `UI/UiCards.cs:178` · `ResultScreen.cs:310` (여기만 "Lv ").
- 단위 · 기호: `TerritoryScreens.cs:451` ("km" · "m"), `SettingsScreen.cs:251` ("×1/×2/×4"), `FormationScreens.cs:565-566` ("−500" · "+500", 열리지 않는 화면).
- 한자 아이콘 글자: `SettingsScreen.cs:166-396` · `TerritoryScreens.cs:1216` · `SecretScreens.cs:130-131`. 아이콘이면 데이터로 뺄지는 판단 필요.
- 코드에 있는 데이터 id: `GachaScreen.cs:24` 기본 배너 "standard", `TerritoryScreens.cs:530` 기본 맵 "crowd_plain".
- 개발용(정리 대상 아님): `MasterScreens.cs:143-205` · `PartsKitView.cs` · `ScreenTour.cs` · `LooksTabView.cs:102` · `Editor/GameEditorMenu.cs` · Debug.Log 문구.

끝나지 않았음을 알리는 주석 (`TODO` · `FIXME` 글자는 0건):
- `Screens/ShopScreens.cs:14,262-264` — 가격 · 구성 "임시 테스트 값", "실제 스토어는 영수증을 돌려준다 … 지금은 개발용 가짜 영수증" (실제 스토어를 붙여도 가짜 영수증 접두를 보냄).
- `Screens/ReplayScreens.cs:194` — 메뉴 "영상 저장"이 늘 꺼져 있음 (기능 없음).
- `Screens/TestBattleScreens.cs:117,359` — "수상전 맵은 아직 없음", "나중에 캠페인 장수 · 병종 적성".
- `Screens/ContestScreen.cs:22,333` · `Battle3D/ArtCatalog.cs:9` · `Battle3D/FieldTexture.cs:13` · `Battle3D/SoldierMeshes.cs:10` · `UI/Sfx.cs:8` · `UI/UiArt.cs:6` — "임시 인형 · 임시 도형 · 임시 3D 아트 · 임시 합성 효과음".
- 낡은 주석: `Boot/GameContext.cs:578` ("지금은 게스트만" — 구글은 이미 구현), `Screens/TerritoryScreens.cs:21` ("Natural Earth 바탕은 다음 단계" — 이미 구현), `<summary>`가 두 번 겹친 곳 `TerritoryScreens.cs:974-975` · `GameContext.cs:935-936` · `TitleScreen.cs:80-81`.

## 다음에 할 정리 순서 제안

1. **서버가 받는 우회부터** (규칙 · 서버, 테스트를 먼저 추가): 7-1 · 7-2 하루 한도 → 7-5 끝나지 않은 전투 → 7-7 편성 없는 출진 → 7-6 고용 한도 → 7-11 · 7-12 서버 500. 합치면 바로 배포되므로 한 PR씩.
2. **기기 · 서버 어긋남**: 5-3 출진 저장 → 5-1 · 5-13 출진 시각 하나로 → 5-2 요청 전 올리기. 5-5 · 5-6(기기 진행 올리기)은 남길지 먼저 정함.
3. **폰에서 바로 보이는 화면 버그** (데스크탑): 7-21 뒤로 키 → 7-22 판 목록 → 7-23 고용 초안 → 7-24 · 7-25 정적 상태 → 7-26 ~ 7-29 영토 탭.
4. **새 전투에 붙일 것과 지울 것 정하기** (사용자 결정): 포로 · 배신 · 숨은 보상 · 군량 소비 · 날씨 · 진형 상성 (1-2 · 1-8 · 6-1 ~ 6-4). 이 결정이 5 · 6의 범위를 정한다.
5. **옛 전투 흔적 지우기** (한 묶음, 동작 변화 없음): 1.1 코드 → 2-7 ~ 2-9 데이터 → 2-1의 옛 전투 문구 97개 → 1-9 원형 메뉴 → 7-45 열리지 않는 화면. 지운 뒤 `dotnet test`와 Unity 컴파일 확인.
6. **문서 맞추기**: 6-19 ~ 6-24 구현 · 구조 문서, 6-11 ~ 6-16 verification.md 번호 · 표 · 테스트 안내, 6-25 ~ 6-28 화면 문구.
7. **나머지 미사용 문구 · 리소스** (데스크탑이 화면 · 에디터에서 확인): 부록 A의 남은 키, 3-1 ~ 3-4.
8. **출시 전 점검으로 미룰 것**: 7-18 입력 · 요청 제한, 7-10 스토어 확인 재시도, 5-7 결제 행동 보존, 1-13 결제 복원 버튼, 1-22 푸시 토큰, `Admin.cs:20` 관리자 로그인.

## 부록 A. 코드 · 데이터에 안 걸리는 문구 키 (428개)

`data/Themes/ancientwar/strings.ko.json` 기준. 찾은 방법은 2장 (가). 묶음 이름 뒤 숫자는 개수다. 접두어 조립(`"ui.x." + id`)으로 쓰이는 키는 여기서 빠져 있지만, 조립하는 코드가 다른 모양이면 잘못 들어왔을 수 있으니 지우기 전에 화면에서 확인한다.

- `ui.formation.` (39): corpsHeader, unsaved, corpsLine, addCorps, unitsHeader, unitLine, conscript, recruit, healSupply, healGold, slots, empty, copy, copied, copyFailed, board, troopsHeader, lockedCorps, lockedPick, autoFill, corpsNo, roleFromBoard, corpsTroops, max, remove, default, usingDefault, presetOf, removePreset, createUnit, disband, disbandTitle, disbandConfirm, count, countOf, noUnit, noUnitGeneral, boardHint, swapWith
- `ui.event.` (35): destroyed, captured, retreatStarted, reinforced, queuedSkipped, pathBlocked, duelStarted, duelRefused, discorded, discordFailed, counterIntrigued, supplyRaided, firstAid, fireShipHit, rammed, damBroken, flooded, palisadeBuilt, palisadeBurned, bridgeDestroyed, trapSprung, trapFound, rockfallHit, decoyExposed, feignSprung, duelOffered, duelEnded, duelEncounter, duelChancePassed, duelChance, retreatStarted.troops, retreatStarted.order, retreatStarted.rout, retreatAsked, standFast
- `ui.terr.` (32): noLocation, here, legend, plantTitle, plantNote, plant, onFlag, onThisFlag, onOtherFlag, nearHeader, flagLine, ally, nobody, myFlag, myFlagLine, noMine, noAlliance, allyFlags, myFlagTag, pendingTitle, troops, manage, flagSheet, recall, recallAll, collectOne, reinforce, flagMap, flagBoardLine, flagRules, flagRadius, generalsOut
- `ui.territory.` (31): othersNamed, locate, locating, outside, here, attackable, regionLine, current, season, note, level.sido, level.sigungu, level.eupmyeondong, level.ri, ownerUnknown, owner, mine, others, attack, defense, captureNote, collect, collected, defenseAi, defenseOwner, defenseOwnerTitle, registerDefense, defenseRegistered, defense.notOwner, defense.badFormation, ownerAlliance
- `ui.cmd.` (28): advanceAll, advance, hold, delegateOn, delegateOff, moveMode, formation, noSkills, selectFirst, selectedLine, accepted, cancelled, pickTarget, done.attack, done.move, done.skill, expand, collapse, selectedShort, rest, coordinate, queueOn, queueOff, keepWaiting, attackNow, coordinatePrompt, fallBack, withdraw
- `ui.sortie.` (23): winShort, perDay, info.enemies, info.defense, note, judge.favorable, judge.even, judge.unfavorable, judge.dangerous, firstClear, kindFlag, kindRegion, heroTitle, ifWin, winWhat, ifLose, loseWhat, go, support, win, lose, addGeneral, flagField
- `ui.gacha.` (18): button, balance, one, ten, rules, rates, ratesTitle, gradeRate, generalRate, new, ratesHead, ratesTitle2, ratesMore, free, freeNote, freeGet, again, discount
- `terrain.` (17): plain, grass, road, forest, burnt, hill, mountain, cliff, pass, river, ford, bridge, marsh, building, flood, water, mud
- `ui.general.` (16): unlock, knownSkills, skillBooks, owned, anyOf, allOf, buy, traits, noTraits, temperament, canLearn, growthPerLv, contestGrowth, levelNext, practice, shards
- `ui.sample2.` (16): open, formation, stop, again, count, flag, charge, hint, enemyMorale, queueDone, on, off, recommended, pause, resume, march
- `ui.hire.` (14): unitLimit, generals, register, mail, refresh, note, mine, sortieTitle, hireGeneral, hireUnit, pickGeneral, pickUnit, remove, cost
- `ui.merc.` (13): detailUnits, unit.both, unit.troops, noCorps, myCorps, unitRule, setRule, mySet, noUnit, toUnit, toTerritory, registerGeneral, registerUnit
- `ui.radial.` (12): back, wait, move, skill, formation, stay, pickPoint, nextPoint, via, thenSkill, cancel, moveCancelled
- `ui.replay.` (11): short, count, empty, line, play, playing, stop, viewEnemy, viewAlly, fogOff, fogOn
- `ui.defBoard.` (11): open, mapLine, clearTraps, generals, mapTitle, traps, tapHint, trapDesc.pit, trapDesc.slow, moveHint, troops
- `ui.troops.` (10): wounded, trainShort, cost.gold, promoteCount, noPromotion, promoteCountLine, promoteAll, cond.gold, dismissAmount, dismissSaves
- `ui.cos.` (10): armor, horse, worn, wornTag, wear, price.gold, price.gem, price.shop, buyConfirm, ownedNone
- `ui.board.` (9): count, generals, row.0, row.1, row.2, cannot, hint, done, full
- `ui.order.` (8): hold, moveTo, attack, advance, skill, rest, coordinate, queued
- `ui.practice.` (8): pickGeneral, records, recordLine, progress, fightHeader, opponent, vs, status
- `ui.aim.` (8): confirm, cancel, pickPoint, pickCorps, pickPlace, placeChosen, inRange, outOfRange
- `slot.` (6): vanguard, center, leftWing, rightWing, leftGuard, rightGuard
- `ui.quick.` (6): fallBack, rest, hold, withdraw, regroup, close
- `ui.corps.` (5): active, retreating, retreated, destroyed, captured
- `ui.alliance.` (5): button, mine, others, line, request
- `ui.map.` (5): usedBy, size, orientation, legend, steps
- `ui.army.` (4): saveNewFirst, pick, pickNone, sendCount
- `ui.codex.` (3): short, count, reward
- `ui.test.` (3): col.left, col.center, col.right
- `ui.moveMode.` (3): normal, forced, attackMove
- `ui.enemyInfo.` (3): none, hidden, line
- `ui.shop.` (2): cosmeticItem, paid
- `ui.looks.` (2): wear, on
- `ui.top.` (2): seal.gold, seal.gem
- `ui.waypoint.` (2): removed, moved
- `ui.retreatAsk.` (2): troops, hold
- `camp.` (1): camp_north
- `ui.common.` (1): none
- `ui.unit.` (1): refill
- `ui.mail.` (1): attendance
- `ui.guide.` (1): continue
- `ui.master.` (1): done
