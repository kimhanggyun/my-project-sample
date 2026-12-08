# 전체 플로우

> 상태: 기획 확정 (구현 전)
> 게임 전체의 큰 흐름과, 각 단계를 맡는 문서·모듈을 정리한다.
> 2026-12-08: 스토리 탭 · 스텝 · 대사 · 공략 공유는 없앴다 (R-170 · R-81). 1장 그림 · 요약과 2 ~ 4장의 그 항목을 지금 흐름(영토 깃발전)으로 고침. 나머지 표는 기획 때 내용 그대로이고, 지운 문서는 "(지운 문서)"로 표시.
> **큰 흐름은 고정하고, 각 단계(탭·컨텐츠)는 모듈 단위로 교체**할 수 있게 만든다. 테마(옛날 전투 → 판타지 등) 교체는 [theme.md](theme.md).

---

## 1. 전체 흐름도

```mermaid
flowchart TD
    A[스플래시] --> B[버전 확인 / 점검 공지<br/>서버 도입 후]
    B --> C[로그인<br/>자동 로그인 · 게스트]
    C --> D{첫 실행?}
    D -- 예 --> E[약관 · 광고 동의<br/>새 게임 초기 지급]
    D -- 아니오 --> F[타이틀]
    E --> F
    F --> G[메인 화면<br/>상단: 군량·설정 / 배너 / 하단 탭]

    G --> T1[영토 탭<br/>지도 · 깃발]
    G --> T2[장수 키우기<br/>스킬북·특성서·대결 보상]
    G --> T3[부대 키우기 · TO-BE]
    G --> T4[부대 편성]
    G --> T5[군량 충전<br/>광고 · 결제]
    G --> T6[고용 탭<br/>서버 도입 후]
    T2 --> R[서버에 등록]
    T3 --> R
    R --> T6
    T6 --> S3

    T1 --> S1[깃발 고르기<br/>꽂기 · 공격 · 뽑기]
    S1 --> S3[출진 편성<br/>군단 복사본 3 × 3 판]
    S3 --> S4[전투<br/>병사 단위 전투]
    S4 --> S5[결과<br/>손실 · 부상 · 깃발 주인]
    S5 -.-> RP[녹화 저장]
    S5 --> S8[저장 · 서버 검증]
    S8 --> G
```

텍스트 요약:

```
앱 시작:  스플래시 → (버전 확인) → 로그인 → (첫 실행: 약관·초기 지급) → 타이틀 → 메인
메인:     상단(자원·우편·상점·설정) / 띠 배너 / 하단 탭(영토·군대·대전연습·모집·연합·도감)
진행 루프: 영토 탭에서 깃발 고르기 → 출진 편성 → 전투 → 결과 → 저장 · 서버 검증 → 메인
성장 루프: 결과(부대 결속·해금) → 키우기 탭(장수 레벨·부대 훈련, TO-BE) → 편성 → 다음 출진
온라인 루프: 키우기 → 서버 등록 → 다른 유저가 이력 보고 고용 → 등록자 보상 → 다시 키우기 (서버 도입 후)
대전 루프 (확장): 편성 → 매칭 → 1:1 · N:N 대전 → 랭킹·보상
```

---

## 2. 단계별 정리

| # | 단계 | 내용 | 문서 | 상태 |
|---|---|---|---|---|
| 1 | 스플래시·로그인·약관 | 자동 로그인, 게스트, 계정 연동, 약관·광고 동의 | [content/startup.md](content/startup.md) | Step 1 |
| 2 | 새 게임 초기 지급 | 장수 3명, 군단, 진형, 시작 군량, 기본 편성 | [content/formation.md](content/formation.md) | Step 1 |
| 3 | 메인 화면 | 상단 바, 띠 배너, 하단 탭, 설정 | [content/main-screen.md](content/main-screen.md) | Step 1 |
| 4 | 영토 탭 | 지도, 깃발 꽂기 · 추가 파견 · 회수, 깃발전 출진 (스토리 탭 · 스텝은 없앰) | [content/territory-v2.md](content/territory-v2.md) | 구현됨 |
| 5 | 부대 편성 탭 | 군단 구성, 상황별 편성 | [content/formation.md](content/formation.md) | Step 1~2 |
| 6 | 전투 | 병사 단위 전투 (옛 군단 지휘 전투는 없앰) | [content/battle-crowd.md](content/battle-crowd.md) | 구현됨 |
| 7 | 결과·포로 처리 | 부대 결속, (더딘) 장수 경험치, 군량 포획, 숨은 보상, 등용·해방, 구출 | [content/captivity.md](content/captivity.md), [content/economy.md](content/economy.md) | Step 2 |
| 8 | 장수 키우기 | 스킬북·특성서 사용, 대결 전적 보상 (세부 성장은 TO-BE) | [content/general-growth.md](content/general-growth.md) | 일부 먼저 |
| 9 | 부대 키우기 | 병종 승급, 진형 해금 | [content/troop-growth.md](content/troop-growth.md) | TO-BE |
| 10 | 군량·결제 | 군량 획득·소비, 결제 상품 | [content/economy.md](content/economy.md) | 표시 Step 1, 결제 이후 |
| 11 | 광고 | 띠 배너, 보상형 광고, 광고 제거 | [content/ads.md](content/ads.md) | 이후 |
| 12 | 고용 | 장수·부대 등록, 이력 열람, 고용, 등록자 보상 | [content/hiring.md](content/hiring.md) | 서버 도입 후 |
| 15 | 녹화 | 전투 녹화, 재생 (공략 공유는 없앰, R-81) | [content/replay.md](content/replay.md) | 구현됨 |
| 13 | 서버 | 결제 검증, 서버 시간, 클라우드 세이브, **고용·이력·전투 검증** | [planning-notes.md](planning-notes.md) 8장 | 출시 전 |
| 14 | 유저 대전 | 1:1 · N:N (비동기 → 실시간) | [content/pvp.md](content/pvp.md) | 확장 예정 |

---

## 3. 세이브 데이터가 바뀌는 지점

| 시점 | 바뀌는 것 |
|---|---|
| 새 게임 | 장수 3명, 군단, 배운 진형·스킬, 시작 군량, 기본 편성 |
| 편성 저장 | 상황별 편성 |
| 출진 | 고용 비용 (곡식은 가져가지 않음, 2026-12-08) |
| 전투 종료 | **부대 결속**, 장수 경험치(더디게, 스위치), 포획 군량 (이기면), 장수 상태(부상) |
| 포로 처리 | 등용된 장수 추가, 감금 중인 적 장수, 구출 전투 생성 |
| 녹화 저장 | 내 녹화 목록 |
| 광고·결제 | 군량, 광고 제거 권한 |
| 등록·고용 (서버) | 등록 스냅샷, 고용 기록, 이력, 등록자 보상 |
| 시간 경과 | 구출 기한 → 자동 석방, 등용 재시도 가능, (패키지) 군량 회복 |

---

## 4. 모듈 경계 (교체 단위)

각 단계는 **정해진 입력을 받아 정해진 출력을 내는 모듈**이다. 모듈 안을 바꿔도 흐름은 그대로다.

| 모듈 | 입력 | 출력 | 교체 예 |
|---|---|---|---|
| 앱 시작 (`StartupFlow`) | - | 로그인된 계정 | 로그인 수단 추가, 서버 로그인 |
| 메인 탭 (`IMainTab`) | 세이브 상태 | 세이브 상태 변경 / 출진 요청 | 탭 추가·교체·순서 변경 (`mainTabs.json`) |
| 영토 (`TerritoryTabView`) | 깃발 목록, 위치, 진행 상태 | 고른 깃발 · 할 일 | 다른 진행 방식(전략 지도 등)으로 교체 |
| 출진 편성 (`TerritorySortieScreen`) | 깃발 + 군단 편성 | 출진 계획 (`SortiePlan`) | |
| **전투** | `BattleSetup` | `BattleResult` | 전투 방식 자체 교체도 가능 (입출력만 유지) |
| 결과 처리 (Progression, Campaign, Economy) | `BattleResult` | 세이브 상태 변경 | 보상 규칙 변경 |
| 테마 (`ThemeManager`) | 테마 id | 이름·그림·대사 | 옛날 전투 → 판타지 |

```
[영토/전략 지도] ──깃발──▶ [출진 편성] ──BattleSetup──▶ [전투] ──BattleResult──▶ [결과 처리] ──▶ 세이브
        ▲                                                                                    │
        └────────────────────────────── 메인 화면 ◀───────────────────────────────────────────┘
```

---

## 5. 교체 방법 요약

| 바꾸고 싶은 것 | 방법 | 기존 코드 수정 |
|---|---|---|
| 탭 추가·교체 | `IMainTab` 구현 + `mainTabs.json` | 없음 |
| 탭 컨텐츠 내용 | 해당 탭 모듈과 데이터만 수정 | 다른 탭·전투 없음 |
| 스텝·대사 | JSON 추가·교체 | 없음 |
| 진행 방식 (스토리 → 전략 지도) | 새 모듈이 `BattleSetup` 생성, `BattleResult` 처리 | 전투 없음 |
| 테마 (옛날 전투 → 판타지) | 테마 팩 교체 ([theme.md](theme.md)) | 없음 (새 규칙이 필요하면 확장 지점에 추가) |
| 언어 | 문자열 표 추가 | 없음 |

---

## 6. 문서 지도

```
docs/
├─ README.md                 문서 목록
├─ design/                   ★ 설계 뼈대 (엔진 무관, 계속 보관)
│   ├─ flow.md               ← 이 문서 (전체 흐름)
│   ├─ structure.md          모듈 구조 (입력·출력·책임·확장 지점)
│   ├─ verification.md       검증 예시 (규칙 R, 수치 N, 테스트 위치)
│   ├─ theme.md              테마 교체 원칙
│   ├─ planning-notes.md     논의·결정 기록
│   ├─ review.md             검토 메모
│   └─ content/              단계·탭별 컨텐츠 규칙
│       ├─ startup.md, main-screen.md, story.md, formation.md
│       ├─ generals.md, traits.md, secrets.md, battle.md, troops.md, formations.md, skills.md, ai.md, maps.md, captivity.md, economy.md, ads.md
│       ├─ hiring.md, replay.md, pvp.md (확장)
│       └─ general-growth.md, troop-growth.md (TO-BE)
└─ impl/                     구현 선택 (엔진별)
    └─ unity/
        ├─ decisions.md      Unity 버전·아트·SDK 등 (잠정)
        └─ architecture.md   Unity 코드 구조 (클래스·폴더)
```
