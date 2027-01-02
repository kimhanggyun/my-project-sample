# 서버 기반 (백엔드와 무관한 부분)

> 상태: 기반 구현 (2026-11-09). 실제 백엔드 선택(Unity Gaming Services / PlayFab / 자체 서버)은 미정 — [unity/decisions.md](unity/decisions.md).
> 관련: [../design/structure.md](../design/structure.md) 5장(경계), [../design/content/hiring.md](../design/content/hiring.md), [../design/content/secrets.md](../design/content/secrets.md) 4장(공정성), [../design/content/territory.md](../design/content/territory.md)

---

## 1. 원칙

- **세이브는 서버가 주인이다.** 기기는 서버 세이브를 받아 쓰고, 전투 결과는 서버가 검증·반영한 세이브가 정답이다.
- **전투는 서버가 다시 돌려 확인한다** (verification R-40). 전투가 결정적이라(R-29) 같은 입력이면 기기와 서버가 같은 지문을 낸다.
- **백엔드와 무관한 규칙은 순수 C#** 으로 `src/`에 둔다. 백엔드가 정해지면 그쪽(예: Cloud Code C# 모듈, Azure Functions)에서 같은 코드를 부른다.
- 기기 쪽은 `IOnlineService` 경계 뒤 (off / fake / 실제). **꺼도 게임은 기기 세이브로 동작**한다 (dev-rules 4장).

## 2. 코드 위치

| 위치 | 내용 |
|---|---|
| `src/Game.Online/OnlineContracts.cs` | 메시지: `SignInResponse`, `ServerTimeResponse`, `CloudSave`(Revision·세이브 JSON), `BattleSubmission`, `BattleVerdict`. 경계 `IOnlineService`와 서버 없음 구현 `OfflineOnlineService`. JSON 설정 `OnlineJson` (Fix는 원본 정수) |
| `src/Game.Flow/PlayerActions.cs` | 전투 밖 행동(`PlayerAction`: 편성 저장, 스킬북 구매·습득, 징병·모병·치료, 부대 창설·해산)을 규칙대로 적용하는 `PlayerActionRunner`(종류별 처리기 등록) + 서버 쪽 `ActionVerifier` (R-41) |
| `src/Game.Flow/AllianceBook.cs` | 연합 장부: 만들기·가입·탈퇴·목록 (R-49) |
| `src/Game.Flow/TerritoryDefenses.cs` | 수비 편성 스냅샷 (R-48) |
| `src/Game.Flow/TerritoryLedger.cs` | 영토 주인·수입 장부: 차지(이전 주인 정산), 수입 받기(우편), 보기 (R-46, R-47) |
| `src/Game.Flow/HireBook.cs` | 고용 이력(전투 결과 → 고용마다 승·패·퇴각·포로·궤멸, 잃은 병력)·제한(하루 고용 수, 같은 등록 대기시간) 계산 (R-44) |
| `src/Game.Flow/Hiring.cs` | 고용 규칙 `HireRules`: 등록 스냅샷·추천 가격, 고용 해석(`HiredForces`: 고용 장수·부대·비용·등록자별 비용), 등록자 보상 (R-43) |
| `src/Game.Flow/BattleVerifier.cs` | 서버 세이브 + 제출(출진 요청·시드·대결 선택·명령 기록)로 출진 준비 → 전투 재현 → 지문·틱 비교 → 맞으면 출진 확정 + 결과 반영 |
| `server/Game.Server` | **참고 서버** (ASP.NET Core, net8.0). 개발·테스트용. 공통 계정(`IPlatformStore`: 계정·토큰·게임 가입 기록) + 게임별 데이터(`IGameStore`: (게임 코드, 계정)별 세이브), 게임 등록표(`GameRegistry` + `IGameModule`). 저장소는 메모리 · 폴더 · Firestore (`IStore`, [db.md](db.md)) |
| `tests/Game.Server.Tests` | 참고 서버 HTTP 테스트 (`dotnet test GameCore.sln`에 포함) |

의존: `Game.Online` → Foundation·Data·Battle.Model (명령 기록), `Game.Flow` → … + Online (`ArchitectureTests`).

## 3. 참고 서버 API (v1)

주소는 `Game.Online.OnlineRoutes`에 모아 둔다 (기기·서버 공통).

| 요청 | 하는 일 | 응답 |
|---|---|---|
| `POST /v1/auth/guest` | (공통) 게스트 계정 만들기 (개발용, 실제 로그인은 백엔드 인증으로 교체) | `SignInResponse` (토큰 → `Authorization: Bearer`) |
| `GET /v1/time` | (공통) 서버 시각 | `ServerTimeResponse` |
| `GET /v1/status` | 버전 확인 · 점검 안내 (인증 없음, R-118): 최소 · 최신 버전, 점검(켬 · 문구 키 · 끝 시각). 설정 `Game:Status:MinVersion` · `LatestVersion` · `Maintenance:On` · `Maintenance:MessageKey` · `Maintenance:EndsAt`(unix 초) 위에 관리자 페이지 값(`/v1/admin/notice`). 점검은 안내만 (요청을 막지 않음). 닿지 않으면 기기는 그대로 시작 | `ServerStatusResponse` |
| `GET /v1/games/{game}/content` | 운영 켜고 끄기 (인증 없음, R-122): 관리자가 끈 · 기간을 덮어쓴 배너 (`ContentToggles`). 기기는 시작 때 받고, 못 받으면 데이터 그대로 | `ContentToggles` |
| `GET /v1/games` | (공통) 서버에 등록된 게임 코드 | `GameListResponse` |
| `GET /v1/games/resolve?app=…` | (공통) 앱 id(package명·번들 id) → 게임 코드. 없으면 404 | `ResolveAppResponse` |
| `GET /v1/me/games` | (공통) 내가 가입한(들어온 적 있는) 게임 | `GameListResponse` |
| `GET /v1/me` · `POST /v1/me/nickname` | (공통) 내 계정·닉네임, 닉네임 정하기 (2~10자·글자·숫자·밑줄, 다른 계정과 겹치면 422) | `ProfileResponse` · `NicknameResponse` |
| `GET /v1/nicknames/check?name=` | (공통, 인증 없어도 됨) 닉네임 미리 확인 (H7): 규칙 · 사용 중(대소문자 무시). 토큰이 맞으면 내 지금 이름은 쓸 수 있음. 저장하지 않음 (저장 때 다시 확인) | `NicknameResponse` |
| `GET /v1/accounts/names?ids=…` | (공통) 계정 id들 → 닉네임 (한 번에 200개까지) | `NamesResponse` |
| `GET /v1/games/{game}/save` | 그 게임 세이브 받기. 처음이면 가입 기록 + 새 게임 (Revision 1). 없는 게임이면 404 | `CloudSave` |
| `POST /v1/games/{game}/actions` | 행동 묶음 제출 (R-41). 서버 세이브에 차례로 적용, 옛 세이브 위면 409(`staleSave`), 하나라도 안 되면 422(`badAction` + 순번, 아무것도 반영 안 함), 맞으면 새 세이브 | `ActionVerdict` |
| `GET /v1/games/{game}/hire/listings?kind=general\|unit` | 고용 등록 목록 + 이력 (R-43, R-44), 요청한 계정의 지난 24시간 고용 수·상한·대기 중인 등록 | `HireListResponse` |
| `POST /v1/games/{game}/hire/listings` | 내 서버 세이브의 장수·부대 등록 (같은 대상이면 갱신, Version +1). 가격이 추천 × 상한을 넘거나 · 내 것이 아니거나 · 출전 불가거나 · 등록 수 상한이면 422 | `HireListingResponse` |
| `GET /v1/games/{game}/hire/replays/{id}` | 내 용병이 고용된 전투 녹화 (R-120): 등록의 `Recent[].ReplayId`. 그 전투의 등록자 · 고용한 사람만, 아니면 404. 게임마다 500개까지 | `HireReplayResponse` (ReplayJson) |
| `DELETE /v1/games/{game}/hire/listings/{id}` | 내 등록 해제 (남의 것·없는 것은 404) | 204 |
| `GET /v1/games/{game}/mail` | 내 우편 (고용 보상). 받기는 행동 `mail.claim`, 받을 것 없는 우편(연합장이 됨) 지우기는 `mail.read` | `MailListResponse` |
| `POST /v1/games/{game}/attendance` | 출석 (하루 한 번, 서버 시각, R-112). 받으면 보상 우편(`attendance`). 기록은 저장소 `WithAttendance` (세이브 밖) | `AttendanceResponse` (`ok` / `already` / `off`) |
| `GET /v1/games/{game}/territory/records` | 내 장수들의 수비 · 깃발 기록 + 지금 파견 중인 장수의 파견 시각 (R-217). 기록은 저장소 `WithFlagRecords` (세이브 밖 — 메모리 `FlagRecords`, Firestore `players` 문서 `flagRec`). 깃발 장부가 바뀐 뒤 계정마다 더한다 | `FlagRecordResponse` |
| `POST /v1/games/{game}/coupon` | 쿠폰 쓰기 (R-197, 본문 `CouponRequest` Code). 되면 보상 우편(`coupon`). 쿠폰 목록 · 계정이 쓴 코드는 저장소 `WithCoupons` (세이브 밖 — 메모리 `Coupons` · `CouponUses`, Firestore `games/{게임}/config/coupons` · 플레이어 문서 `cpn`). 거절도 200 | `CouponResponse` (`ok` / `unknown` / `used` / `expired` / `soldOut`) |
| `GET` · `POST /v1/games/{game}/push/settings` | 푸시 알림 설정 (R-119): attacked · allyHelp · incomeFull 켬 · 끔 (처음 모두 켬) | `PushSettings` |
| `POST /v1/games/{game}/push/token` | 기기 푸시 토큰(FCM) 등록 · 지우기 (`PushTokenRequest`: Token · Platform · Remove). 계정당 5개, 무효 토큰은 보낼 때 지움. 빈 토큰은 422 | 200 / 422 |
| `GET /v1/games/{game}/territory` | 영토 주인 목록 (지역 → 계정·차지 시각), 내 지역은 쌓인 수입(R-47)까지. 차지는 영토 전투 제출이 맞고 이기면 (R-46) · **`?at=위도,경도&r=반경(m)`이면 그 반경 안 + 내 깃발 + 연합원 깃발만** (지도 보기, 상한 150km — 넘거나 at이 없으면 전체, db.md 8.1) | `TerritoryResponse` |
| `POST /v1/games/{game}/territory/collect` | 내 지역의 쌓인 수입을 우편으로 (받은 시각 = 지금, R-47) | `MailListResponse` (보낸 우편) |
| `POST /v1/games/{game}/territory/defense` | 내 지역에 수비 편성 등록 (서버 세이브의 기본 편성 스냅샷, 판 +1, R-48). 내 지역이 아니거나 편성에 문제가 있으면 422 | `DefenseResponse` |
| `POST /v1/games/{game}/territory/siege` | 공성전 준비 시작 (R-113): 서버가 시각 기록, 수비자에게 우편 `siegeAlert`. 준비 시간(`flags.json` `siegePrepSeconds`, 지금 0 = 바로)이 지나기 전 공성전 제출은 거절 | `SiegeResponse` (200 / 422 `badTarget` · `busy`) |
| `POST /v1/games/{game}/territory/plant` | 깃발 꽂기 · 추가 파견 (R-96 · R-115): 병사가 집을 떠나므로 (R-195) 깃발 장부와 내 세이브를 한 묶음에서 바꿈. 기기 판이 서버와 다르면 `staleSave` + 지금 세이브 | `PlantResponse` (200 / 422, 바뀐 세이브 `Save`) |
| `POST /v1/games/{game}/territory/recall` | 깃발에서 장수 회수 (R-109): 남은 병사가 집으로 (R-195), 꽂기처럼 깃발 장부와 세이브를 같이 바꿈 | `RecallResponse` (200 / 422, 바뀐 세이브 `Save`) |
| `POST /v1/games/{game}/territory/board` | 깃발 수비 판(자리 · 진형) 바꾸기 (`FlagBoardRequest`). 내 깃발이 아니거나 · 공성전 중이거나 · 모르는 진형이면 422 | `PlantResponse` (200 / 422) |
| `POST /v1/games/{game}/territory/devSeed` | 개발용 깃발 심기 (R-169, 마스터 계정만). 아니면 403 | `TerritoryResponse` |
| `POST /v1/games/{game}/territory/siege/cancel` | 준비 중 공격 취소 (본문 `SiegeRequest.FlagKey`): 기록 · 수비자 알림 지움 | 200 / 422 |
| `GET /v1/games/{game}/alliances` | 연합 목록, 내 연합 id, 인원 상한 (R-49) | `AllianceListResponse` |
| `POST /v1/games/{game}/alliances` | 연합 만들기 (이름). 이름 규칙·이미 연합원이면 422 | `AllianceResponse` |
| `POST /v1/games/{game}/alliances/{id}/join` · `/alliances/leave` | 가입 (인원 상한) · 탈퇴 (연합장 넘김, 마지막이면 없앰) | `AllianceResponse` |
| `POST /v1/games/{game}/alliances/manage` | 연합장의 관리: open / close / accept / reject / kick (R-50). 연합장이 아니거나 할 수 없으면 422 | `AllianceResponse` |
| `POST /v1/games/{game}/battles` | 전투 제출 (고용이 있으면 `Hires` + 쓴 `Compositions`, 서버가 등록 목록의 같은 판으로 재현하고 등록자에게 우편 보상, 등록 이력에 결과를 쌓는다. 고용 제한을 넘으면 422 `hireLimit`). 옛 세이브 위면 409(`staleSave`), 기록 시각이 범위 밖이면 422(`badTime`, R-42), 출진 불가면 422(`badSortie` — 떠돌이 부대 R-218는 장부에 없고, 겹친 내 깃발 · 서 있는 시간 · 이긴 기록을 본다), 지문이 다르면 422(`mismatch`), 맞으면 반영한 새 세이브 | `BattleVerdict` |

실행: `dotnet run --project server/Game.Server`. 설정:
- `Game:Store` = `memory` · `folder` · `firestore` (없으면 `Game:StoreRoot`가 있으면 folder, 아니면 memory). `Game:StoreRoot` = 저장 폴더, `Game:Firestore:ProjectId` · `DatabaseId` = Firestore ([db.md](db.md)).
- `Game:Games:0:Code` / `DataRoot` / `Theme` / `PackageIds:0` … = 등록할 게임들. 없으면 이 저장소의 게임 하나(`ancientwar`, data 폴더는 위로 찾음, 앱 id `net.itgold.unitygame1` (2026-11-11 결정)).

### 게임 추가하기
1. 그 게임의 서버 처리를 `IGameModule`로 구현한다 (같은 엔진의 게임이면 `StrategyGameModule`에 그 게임 데이터 폴더만 주면 된다).
2. 등록표에 더한다 (설정 `Game:Games:n:…` 또는 코드). 게임 코드·앱 id가 겹치면 시작할 때 거절한다.
3. 기기는 자기 게임 코드(const)로 `/v1/games/{game}/…`를 부른다. 앱 id로 찾을 때는 `resolve`.

## 4. 시간

- 부상 회복·구출 기한처럼 시간에 달린 규칙은 **서버 시각**으로 계산한다. 기기는 서버 시각을 받아 같은 시각으로 출진 준비를 해야 서버와 같은 출진이 나온다 (다르면 `badSortie`·`mismatch`).

## 4.5 여러 게임을 한 서버에서 (2026-11-09 결정 방향)

- 나중에 게임을 늘려도 **서버 한 곳**에서 관리한다. 구조는 **공통 계정 + 게임별 데이터**.
  - **공통(플랫폼) DB**: 유저, 로그인 수단(구글·애플·게스트), "유저 × 게임" 가입 기록, 결제 원장.
  - **게임별 DB(또는 스키마)**: 그 게임의 세이브·영토·고용·대전 기록. 한 게임의 버그·부하·구조 변경이 다른 게임에 번지지 않고, 백업·삭제도 게임별로.
- **게임 구분 키 = 직접 정한 게임 코드** (const, 예: `ancientwar`). 안드로이드 package명·iOS 번들 id는 플랫폼마다 다르고 바뀔 수 있어 키로 쓰지 않고, 게임 코드에 연결만 한다.
- 주소에 게임 코드를 넣는다: `/v1/games/{game}/save` … 저장소는 (게임, 계정)으로 나눈다 (구현됨, `MultiGameTests`).
- 이 구조는 백엔드 선택에도 영향: UGS는 게임(프로젝트)마다 계정이 따로라 공통 계정이 어렵고, PlayFab은 같은 namespace 안에서 공유 가능, 자체 서버는 자유. **추천: 자체 서버(이 참고 서버를 키움) + 관리형 DB(PostgreSQL)**.
- 한 사람이 여러 계정을 쓰는 것을 허용할지는 정책으로 따로 정한다.

## 5. 기기 쪽 연결 (2026-11-09)

| 코드 | 내용 |
|---|---|
| `Game.Online.IOnlineTransport` | HTTP 경계. Unity = `UnityWebTransport`(UnityWebRequest, 시간 초과 10초), 테스트 = HttpClient |
| `Game.Online.HttpOnlineService` | 게임 코드별 주소로 서버를 부른다. 게스트 토큰은 `OnlineLink`로 기기에 보관해 다음 실행에 다시 쓴다 |
| `Game.Flow.CloudSync` | 시작: 로그인 → 서버 시각(`ServerClock`) → 서버 세이브. 서버 세이브를 받아 쓴다 (기기 세이브를 올리는 길은 없다 — 2026-12-08 사용자 결정으로 서버 경로도 닫음). 전투 뒤: 제출(`SubmissionOf`: 출진 준비 + 명령 기록 + 기기 결과) → 맞으면 서버 세이브를 받아 쓰고, 거절되면 서버 세이브로 되돌린다. 서버에 닿지 않으면 기기 결과 그대로 |
| `GameContext.Do(행동)` | 화면은 세이브를 직접 고치지 않고 행동을 만든다 → 기기에서 적용·저장 → 온라인이면 기록(`OnlineLink.Journal`)에 더해 올린다 |
| 기록 (`OnlineLink.Journal`, `CloudSync.FlushJournal`) | 행동·전투를 한 순서로 남긴다 (R-42). 이어진 행동은 한 묶음, 전투는 하나씩 차례로 올리고, 받아들여질 때마다 지운다. 다 맞으면 서버 세이브를 받아 쓰고, 하나라도 거절되면 남은 기록을 버리고 서버 세이브로 되돌린다 — **결제 행동만은 남겨** (`CloudSync.KeepPurchases`: 영수증이 든 `store.purchase` · `store.restore`, 시각을 0으로) 받은 서버 세이브 위에 바로 한 번 더 보낸다 (같은 영수증은 서버가 한 번만 반영. 서버가 콕 집어 거절한 결제와 한 번 남겼던 결제는 버림). 서버에 닿지 않으면 기기 세이브와 남은 기록을 그대로 두고(결과 화면 "다음 연결 때 서버에 올립니다") 다음 시작·다음 행동·다음 전투 때 이어서 올린다. 시작할 때 서버 세이브가 마지막으로 맞춘 Revision 그대로면 기록을 이어서 올리고, 바뀌었으면(다른 기기) 기록을 버리고 (결제 행동은 같은 방식으로 남겨 다시 보냄) 서버 세이브 |
| 서버가 무작위를 정하는 행동 (`ActionKinds.ServerSeeded`, `CloudSync.SubmitSeeded`, `GameContext.DrawGacha` · `DrawGachaFree` · `RecruitPrisoner`) | 모집 · 무료 모집 · 포로 등용 (R-51, 2026-12-08 검토 보고서 7-3). 서버(`ActionVerifier.Apply`의 `serverSeed`)가 기기 시드를 자기 무작위 값과 섞어 쓰고, 쓴 시드를 판정 `Seeds`에 담는다. 기기는 `Do`로 먼저 적용하지 않는다: 남은 기록을 다 올린 뒤 이 행동 하나만 보내고, 받은 시드로 행동 전 사본에서 결과를 다시 구해 화면에 보여 준 뒤 서버 세이브를 받아 쓴다 (기다리는 동안 로딩). 닿지 않으면 아무것도 바뀌지 않고 기록에도 남기지 않는다 (나중에 올리면 서버가 다른 결과를 내므로) — 화면은 확인 창. 답을 못 받았는데 서버에는 반영된 경우는 다음 동기화에서 서버 세이브를 받아 맞춰진다 (결과 연출만 못 봄). 온라인 끔이면 예전처럼 기기 시드로 바로. 연습 대결(R-59)의 시드는 그대로 기기가 정한다 (기기에서 한 수씩 두는 대결이라) |
| 기록 시각 (`RecordTime`) | 행동은 `DoneAt`, 전투는 출진 준비 시각(`SortiePlan.PreparedAt` → `PlayedAt`)을 서버 시각 기준으로 단다. 서버는 그 시각으로 다시 계산하고, 앞 기록 이후 · 지금 이전 · 72시간 이내만 받는다 (`badTime`). 서버 세이브 시각 = 마지막 기록 시각 |
| `Game.Flow.HireDraft` | 출진 전 고용 고르기: 고른 등록을 편성 사본에 넣고(장수 = 지휘관 교체, 부대 = 첫 빈 칸) 고용 해석까지 (R-43) |
| `Game.Flow.LocalOnlineService` | **가짜 서버** (online = fake): 기기 안에서 같은 규칙(Revision·전투 검증). 세이브는 기기 저장소의 `fake-server`에 남는다. 고용 시장은 `data/Dev/fakeHireMarket.json`의 예시 등록(계정 `npc`) + 내 등록(메모리만), 우편은 내 것만 (다른 유저가 없다). 전투 · 행동 묶음을 받아 하는 일(공성전 검사 · 빼앗은 깃발 수비 · 고용 뒤처리 · 행동 서버 검사 · 병력 옮기기 반영)은 참고 서버와 같은 함수 `Game.Flow.ServerSteps` · `ActionGate`를 부른다 — 저장소만 다르다. 개발 행동(dev.*)은 기본으로 받는다 (`AllowDev`, 참고 서버는 마스터만) |
| `Game.Flow.ServerClock` | 기기 시각 + 서버 시각과의 차이. 시간 규칙(부상 회복·구출 기한)을 서버와 같게 |

**설정** (`config/services.development.json`): `online` = `off`(기본, 지금처럼 기기 세이브만) / `fake` / `http`, `onlineUrl`(http일 때 서버 주소), `onlineGame`(게임 코드, 기본 `ancientwar`).

**화면**: 타이틀에서 연결 상태를 보여 주고 동기화가 끝나면 [시작]. 전투 뒤 "서버에서 확인하는 중…" → 결과 화면 위에 확인 결과(확인됨 / 되돌림 / 오프라인).

### 직접 해 보기
1. **가짜 서버로** (서버 없이): `online`을 `fake`로 → Play. 타이틀에 "서버 세이브를 받았습니다", 전투 뒤 "서버에서 전투 결과를 확인했습니다".
2. **참고 서버로** (같은 PC):
   1. 터미널에서 `dotnet run --project server/Game.Server --urls http://localhost:5000` (세이브를 남기려면 `--Game:StoreRoot=server-data`).
   2. `online` = `http`, `onlineUrl` = `http://localhost:5000`.
   3. Unity ▸ Project Settings ▸ Player ▸ Other Settings ▸ **Allow downloads over HTTP** = *Allowed in development builds* (http:// 주소를 쓰려면 필요. 실제 서비스는 https).
3. **폰에서 참고 서버로**: `onlineUrl`을 PC의 같은 와이파이 주소(예: `http://192.168.0.10:5000`)로, 서버는 `--urls http://0.0.0.0:5000`로 실행하고 PC 방화벽에서 5000 포트를 허용.

### 알아둘 점
- 진행은 전투 제출(R-40)과 행동 제출(R-41)로만 바뀐다. **세이브를 통째로 올리는 길은 없다** (2026-12-08 사용자 결정: 처음 연결 때도 기기 진행을 올리지 않음 — `PUT /save` 경로 · `SavePutRequest` · `IOnlineService.PutSave`를 지움. 기기 세이브를 고쳐 올릴 틈이 없어짐).
- 새 행동(예: 장비, 상점)을 더할 때는 `ActionKinds`에 종류를, `PlayerActionRunner`에 처리기를 더하고 화면은 `Ctx.Do`를 부른다. 세이브를 직접 고치고 `Save()`만 부르면 서버에 반영되지 않아 다음 전투가 거절될 수 있다.
- 서버에 닿지 않을 때 한 전투·행동은 기록으로 남았다가 다음 연결 때 올라간다 (R-42). 72시간 안에 연결되지 않거나, 그사이 다른 기기로 진행했으면 그 기록은 버려진다. 72시간은 처음 값 (나중에 데이터로).
- 기록 시각 범위 안에서는 기기가 시각을 고를 수 있다 (예: 시계를 돌려 구출 기한 직전으로). 앞 기록 이후로만 갈 수 있어 이득은 작지만, 실제 서비스 전에 다시 본다.

## 5.1 입력 크기 · 요청 수 제한 (2026-12-08, 검토 보고서 7-18)

`server/Game.Server/Limits.cs` — 모든 요청 앞에서 본다. 설정 `Game:Limits:*` (환경 변수 `Game__Limits__PerMinute` …), **0이면 그 제한을 끈다**. 수치는 예시.

| 설정 | 기본 | 무엇 | 넘으면 |
|---|---|---|---|
| `MaxBodyBytes` | 1048576 (1MB) | 요청 몸 크기 | 413 (읽지 않고 거절) |
| `PerMinute` | 300 | 한 토큰의 분당 요청 수 (토큰이 없으면 한 주소) | 429 + `Retry-After` |
| `PerAddressPerMinute` | 3000 | 한 주소의 분당 요청 수 (토큰과 상관없이 모두 더함, 2026-12-30): 요청마다 가짜 토큰을 바꿔 위의 제한을 피하지 못하게. 통신사는 여러 사람이 한 주소를 쓰므로 넉넉하게 | 429 + `Retry-After`, 창마다 한 번 서버 기록(경고) |
| `GuestSignInsPerHour` | 60 | 한 주소가 시간당 만드는 게스트 계정 | 429 |
| `BattlesPerMinute` | 20 | 한 토큰의 분당 전투 제출 (서버가 전투를 다시 돌리므로 따로) | 429 |
| `ForwardedFromRight` | 1 | 기기 주소를 `X-Forwarded-For`의 오른쪽 몇 번째에서 읽는지 (Cloud Run에 바로 붙으면 1, 앞에 부하 분산기를 두면 2, 0 = 연결 주소) | |

- 전투 제출 하나의 크기 (`BattleVerifier.TooLarge`, 기기 안 가짜 서버도 같음): 명령 기록 5,000개 · 명령 하나의 길 점 64개 · 편성 · 고용 · 위임 목록 100개를 넘으면 다시 돌려 보지 않고 `badSortie`. 행동 묶음은 원래 200개까지 (`PlayerActionRunner.MaxPerSubmission`).
- 기기는 429를 "서버에 닿지 않음"과 같이 다룬다 (기록은 남고 다음에 이어서 올림).
- 주소 제한은 토큰별 제한을 지난 요청만 센다: 한 사람이 마구 보내도 같은 주소의 다른 사람 몫을 쓰지 않는다. 이미 찬 주소는 토큰을 보기 전에 거절한다.
- 토큰별 제한(`PerMinute` · `BattlesPerMinute`)을 넘은 실제 계정은 의심 기록에 남는다 (R-199, 1분 창에 한 번만 쓰고 10분 안은 한 줄). 거절 말고 다른 벌은 없고, 마스터 계정은 기록하지 않는다. 저장소 `WithSuspicion` · `SuspicionOf` · `Suspicions`.
- 관리자가 막은 계정 (R-201, 계정 문서 `Block`): 게임 요청(`/v1/games/{game}/…`)은 모두 403 + `{ "Reason": "blocked", "UntilUnixSeconds" }`. 가입 · 막힘 확인은 계정 문서 한 번 읽기 (`GateOf`).
- 세는 곳은 서버 인스턴스의 메모리 — 인스턴스가 여럿이면 인스턴스마다 따로 센다 (대략의 방어선). 테스트 서버는 요청 수 제한을 끈다 (`TestStore.Isolate`, `LimitsTests`만 켬).
- **남은 것 (출시 전 결정)**: 토큰 만료 · 회수 (지금 토큰은 끝나지 않는다), `ForwardedFromRight`가 실제 배포에서 기기 주소를 가리키는지 로그로 확인.

## 5.5 컨테이너 (2026-11-10)

어느 클라우드든 서버는 **컨테이너**로 올린다 (클라우드 선택과 무관). `server/Game.Server/Dockerfile`, 빌드 확인은 CI `server-image`.

```
docker build -f server/Game.Server/Dockerfile -t game-server .     # 저장소 루트에서
docker run -p 8080:8080 -v game-store:/data/store game-server
```

- 포트 8080, 게임 데이터 `/app/data` (이미지에 포함), 세이브 저장 폴더 `/data/store` (볼륨, 컨테이너를 다시 만들어도 남는다).
- root가 아닌 `app` 사용자로 실행한다. 저장 폴더 권한은 이미지에서 맞춰 둔다.
- 지금 저장소는 폴더 저장(`FolderStore`, 한 대용). 여러 대·관리형 DB는 클라우드를 정한 뒤 (6장 4번).
- 개발 중 PC 테스트: 컨테이너 없이 서버 실행 파일 묶음(`start-server.bat`)으로도 된다 — 같은 서버 코드.

## 5.6 클라우드 배포 (2026-11-11)

- **Google Cloud Run + Firebase 로그인**으로 정했다. 배포 순서·사용자가 할 일·로그인 흐름은 [deploy-cloudrun.md](deploy-cloudrun.md).
- 서버 설정 `Game:Firebase:ProjectId`가 있으면 `POST /v1/auth/firebase`(Firebase ID 토큰 → 계정 토큰)가 열린다. 푸시 보내기는 `Game:Push` (`off` 기본 · `fake` · `fcm` — `Game:Push:ServiceAccountJson` 비밀 + `Game:Firebase:ProjectId`, R-119, [deploy-cloudrun.md](deploy-cloudrun.md) 8장). 결제 영수증 검증기는 `Game:ReceiptVerifier` (`fake` 기본 · `off` · `googlePlay` 실제 검증 R-116, 서비스 계정 키 `Game:GooglePlay:ServiceAccountJson` · 패키지 `Game:GooglePlay:PackageName` · 테스트 구매 `Game:GooglePlay:AllowTestPurchases`(기본 true), R-114, [deploy-cloudrun.md](deploy-cloudrun.md) 7장). 예전 설정 `Game:AllowFakeReceipts=false`는 ReceiptVerifier가 없을 때 `off`. `Game:Masters`(쉼표로 나눈 **계정 id 또는 구글 로그인 이메일** — 구글이 확인한 이메일만, 대소문자 무시, 섞어 적어도 됨. 게스트는 이메일이 없어 계정 id로)는 마스터 계정(처음 관리자, 고정): 개발 행동 `dev.*`을 받아 주고 `/v1/me`에 IsMaster (R-86). 관리자 페이지에서 정한 등급 admin도 같고, subAdmin은 관리자 페이지 일부만 (H8, [admin.md](admin.md) 5장, `/v1/me`의 Role). Cloud Run은 환경 변수 `Game__Masters`.

## 5.7 마스터 가짜 계정 (2026-12-03, R-181)

> 사용자: "마스터 계정 하나로 누군가를 공격하면 티 나잖아? 다른 계정인 척 공격하려고."

- 서버 길 (마스터만, 아니면 403): `GET /v1/master/alts` 내가 만든 가짜 계정 (id · 닉네임), `POST /v1/master/alts` 만들기 (본문 `{ "nickname" }`, 닉네임 규칙 · 중복은 422, 20개까지), `POST /v1/master/alts/{id}/switch` 그 계정의 새 토큰 (**그 마스터가 만든 계정만** — 실제 유저 계정으로는 절대 못 바꿈), `DELETE /v1/master/alts/{id}` 지우기 (2026-12-13, 그 마스터가 만든 계정만 · 유예 없이 바로: `RequestDeletion`을 유예가 끝난 시각으로 적고 `PurgeDeleted` — 계정 삭제와 같은 정리).
- 저장소: 계정 → 만든 마스터 (메모리 `AltOwners`, Firestore 계정 문서 `altOwner` 필드 · 쿼리). `IPlatformStore.CreateAlt · AltOwnerOf · AltsOf · IssueToken`.
- 가짜 계정은 일반 계정이다: 마스터 아님(개발 행동 · R-180 범위 예외 · 가짜 계정 기능 없음), 다른 유저에게는 그 닉네임의 평범한 유저. 전투 규칙도 같아 마스터 계정 깃발을 공격할 수 있다 (같은 연합이면 안 됨).
- 기기: 마스터 탭 [가짜 계정] 카드 — 목록 (n / 20) · [이 계정으로 플레이] · 지우기 (붉은 휴지통, 확인 뒤) · 닉네임 + [만들기]. 바꿀 때 남은 기록을 올리고(못 올리면 멈춤) 마스터 토큰을 기기(`prefs.masterReturn`)에 두고 그 계정 세이브로 다시 시작. 가짜 계정 중에는 위에 빨간 띠 "○○(가짜 계정)으로 플레이 중 · [마스터로 돌아가기]"(출시 빌드에서도), 구글 자동 로그인이 서버 계정을 마스터로 되돌리지 않는다. 로그아웃하면 돌아갈 곳도 지움.
- 운영 메모: 출시 뒤 운영 계정이 일반 유저인 척 다른 유저를 공격하는 것은 공정성 문제가 될 수 있다 — 개발 · 시험 용도 또는 약관에 운영 계정이 있음을 적는다.

## 6. 다음 단계

- **저장소를 진짜 DB로**: 설계 제안 [db.md](db.md) (Firestore 제안, 사용자 결정 뒤 구현).

1. ~~기기 쪽 HTTP 구현 + 서비스 설정 `online` + 로그인 → 세이브 받기 → 전투 제출 흐름~~ (5장, 완료).
2. ~~전투 밖 행동을 서버가 같은 규칙으로 적용 (R-41), 세이브 통째 올리기는 처음 가져오기만~~ (완료 — 통째 올리기는 2026-12-08에 아예 없앰).
3. ~~오프라인 기록(행동·전투) 나중에 올리기, 기록 시각 (R-42)~~ (완료).
4. 백엔드 선택 후 저장소·인증을 그쪽으로 (`IAccountStore` 대신 백엔드 저장소, 게스트 로그인 대신 백엔드 인증).
5. ~~고용 서버 기반: 등록·목록·고용 출진·재현·등록자 우편 보상 (R-43)~~ (완료). 기기 쪽 고용 화면·우편 받기도 완료 (임시 화면). 고용 이력·하루 고용 수·대기시간 제한(R-44), 고용 인원 고르기(25~100%)도 완료. 다음: 목록 검색·정렬, 이력의 격파 병력·재생.
6. ~~영토 전투·차지 (R-46)~~ (완료, 혼자 리 단계 + AI 수비군). 다음: 연합·수비 편성, 숨은 보상 확정, 대전(pvp.md)을 같은 검증 위에.
