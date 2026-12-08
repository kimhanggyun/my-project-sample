# 검증 예시

> 상태: 설계 뼈대 · 누가 구현해도 **같은 규칙이면 같은 답**이 나오는지 확인하는 기준
> 관련: [structure.md](structure.md) 7장(검증 도구), [content/battle-crowd.md](content/battle-crowd.md) (전투) 외 각 컨텐츠 문서
> 2026-11-29: 옛 전투(군단 지휘) · 이야기를 지우면서 그 규칙도 지움 — 피해 계산 · 사기 보정 · 옛 스킬 · 진형 상성표 · 기준 전투 절, 규칙 R-20 · R-23 · R-28 · R-34 · R-36 · R-37 · R-38 · R-56 · R-58 · R-60 · R-63 · R-65 · R-67 · R-68 · R-69 · R-70 · R-71 · R-72 · R-73 · R-74 · R-76 · R-77 · R-78 · R-79 · R-80 · R-81 · R-82 · R-83 · R-84 · R-85 · R-87 · R-88 · R-89 · R-91 · R-92 · R-93 · R-103 · R-106 · R-107, R-1 ~ R-3 · R-11 ~ R-17 (R-4 · R-5 · R-8 ~ R-10은 3 ~ 5장에 남아 있음. R-6 · R-7은 2026-12-08 없앰 — 4장. R-14 · R-15 옛 진형 상성표는 2026-12-08에 데이터 `wins` · 데이터 검사 · 테스트까지 지움 — 새 전투의 진형 상성은 `crowd.json` `formationCounterPp`, 지금은 비어 있음). 지금 전투 규칙은 R-125 ~ R-171

---

## 0. 읽는 법

| 표시 | 종류 | 무엇을 확인하나 | 바뀌는 때 |
|---|---|---|---|
| **R-번호** | 규칙 예시 | **계산 방식·규칙** | 규칙을 바꿀 때만. 바꾸면 **설계 버전을 올린다** (예: `design-v1.1`) |
| **N-번호** | 수치 예시 | **예시 수치로 나온 결과** | 밸런스 조정 때마다. "예시 수치, 확정 아님" |

- 코드 테스트에서 **규칙 예시(R)는 현재 `balance.json` 값을 읽어 계산**한다 → 수치를 바꿔도 테스트가 깨지지 않고, 계산 방식이 틀렸을 때만 실패한다.
- **수치 예시(N)는 아래 "예시 수치"로 고정**해서 돌린다 → 수치를 확정하면 정답을 갱신한다.

**예시 수치 (balance.json 확정 전)**

| 값 | 예시 |
|---|---|
| 병력 한도 | 통솔 1 → 5,000, 통솔 100 → 20,000, 비례 |
| 병사 하루 군량 | 1 (특수 병종 2·3) — 전리품(R-8) · 고용 한도(N-11) 계산에 씀 |
| 전투 시간 환산 | 1분 = 7일 |
| 고용 한도의 군량 분량 | 3분 분량 (N-11. 예전 "출진 군량 자동 계산") |
| 전투 손실 중 부상 비율 | 40% |
| 치료 비용 | 징병(또는 모병) 비용 × 0.5 |
| 고용 가격 상한 | 추천 가격 × 2 |

> 2026-12-08: 지운 규칙의 값(보정 합계 상한 · 하한, 진형 상성, 사기 기준값 · 가산 계수 · 최저 감산, 경상 능력치)은 표에서 뺌. `balance.json` · `balance.example.json`에는 그 키가 남아 있지만 읽기만 하고 계산에 쓰는 곳은 없음.

---

## 3. 병력 한도와 편성 ([formation.md](content/formation.md) 2장)

**R-4** `한도 = 최저 + (통솔 − 1) ÷ 99 × (최고 − 최저)`

**R-5** 군단 병력 = 소부대 칸에 넣은 부대 병력의 합 ≤ 장수 한도. 한 부대는 한 군단에만 들어간다.

**N-5**
| 통솔 | 한도 |
|---|---|
| 1 | 5,000 |
| 50 | **12,424** (약 12,400) |
| 100 | 20,000 |

**N-6** 통솔 50 장수(한도 12,424)에 3,000 + 3,000 + 3,000 + 2,000 + 1,500 = 12,500 → **넣을 수 없음** (76 초과).

---

## 4. 군량 ([economy.md](content/economy.md))

> 2026-12-08 사용자 결정: **전투 중 군량 소비 없음** — R-6(전투 중 소비) · R-7(출진 지참 자동 계산 · 증감) · N-7은 없앰. 출진은 곡식을 가져가지 않고(모자라서 못 나가는 일 없음), 돌려받는 것도 없다. 곡식 부담은 유지비(R-177)가 맡는다. 남는 것은 이긴 뒤의 전리품(R-8)뿐.

**R-8 전리품 (적의 군량)**: 적 군단의 군량 = 수비 스냅샷이면 그 군단 Σ(부대 병력 × 병종 하루 소비량) × 7 × 10분 (올림), 스텝 데이터면 그 값 (전투 중에는 줄지 않는다). 이기면 물러난 적 군단마다 — 가져감 = 군량 × (퇴각 시 병력 ÷ 출전 병력), 몰수 = 군량 − 가져감. 궤멸·포로 군단은 전량 몰수. 얻는 곡식 = Σ 몰수 × `campaign.json` `supply.captureRate` (내림). 지면 없음.

**N-8** 출전 9,000 → 퇴각 시 3,000, 남은 군량 90,000 → 가져감 **30,000**, 몰수 **60,000**.

---

## 5. 손실·치료

**R-9** 손실 = 사망 + 부상. 부상 = 손실 × 부상 비율, 사망 = 나머지. 사망은 회복 불가.

**R-10** 치료 비용 = 그 수만큼 징병(군량) 또는 모병(돈)하는 비용 × 0.5. 플레이어가 자원을 고른다.

**N-9** 손실 1,000 → 부상 **400**, 사망 **600**. 징병 비용이 1명당 군량 10이면, 400명 치료 = **2,000 군량**.

---

## 8. 그 밖의 규칙

| 번호 | 규칙 | 정답 예시 | 관련 문서 |
|---|---|---|---|
| R-18 | 덮어쓰기 순서: 공통 기본값 → 스텝 → 규칙 세트(대전 등). 나중 것이 이긴다 | | [structure.md](structure.md) |
| R-19 | 상위 스위치가 꺼지면 하위 스위치는 꺼진 것으로 본다 (예: `capture` 꺼짐 → `duelCapture` 무시) | | [captivity.md](content/captivity.md) 3장 |
| R-21 | 일기토: 퇴각 vs 활쏘기 → 체력 > 50이면 −50, 50 이하면 0 (쓰러짐) | | battle.md (지운 문서) 2.7.3 |
| R-22 | 일기토: 공격 vs 공격 → 무력이 높은 쪽이 차이만큼 상대 체력을 깎음 (무작위 폭 적용 전 기준) | | battle.md (지운 문서) 2.7.3 |
| R-24 | 부대 고용 가능 인원 = 최소(등록 인원, 내 군량으로 먹일 수 있는 인원, 장수 한도의 남은 자리) | | [hiring.md](content/hiring.md) 2.2 |
| R-25 | 부대 고용 비용 = 1명당 가격 × 인원. 등록자 보상은 고용 인원에 비례 | | [hiring.md](content/hiring.md) |
| R-26 | 같은 등록분을 여러 유저가 동시에 고용해도 등록 인원은 줄지 않는다 | | [hiring.md](content/hiring.md) |
| R-27 | 고용 가격 ≤ 추천 가격 × 상한 배수 (R-179부터 추천 가격 = 세트: 장수 1회 + 부대 1명당 × 인원) | | [hiring.md](content/hiring.md) 3.1 |
| R-29 | 같은 입력(시드·편성·명령 기록·데이터 버전)이면 같은 결과 | | [structure.md](structure.md) |
| R-30 | **상점 상품 데이터 검사**: 편의 기능도 치장(kind cosmetic, R-111)도 아닌 상품은 "플레이로 얻는 경로"가 비어 있으면 안 된다 (치장은 결제 전용 허용, 2026-11-15) | | [economy.md](content/economy.md) 0장 |
| R-31 | **스킬북 습득**: 돈으로 산다(가격 = 스킬 단계별). 배우려면 책 1권 + 요구 능력치 + 습득 최소 조건(스킬마다, 없으면 통과; `any`면 하나만)을 모두 채워야 하고, 배우면 책이 1권 줄어든다. 못 배우면 책은 그대로 보관 | | [generals.md](content/generals.md) 4장 |
| R-32 | **전투 기록**: 전투가 끝나면 아군 군단에 일어난 전투 이벤트마다 그 장수의 카운터 `battle.<이벤트 종류>`가 1 오른다 (적 군단 이벤트는 세지 않는다). 숨은 적 발견(`hiddenFound`: 간파를 쓴 군단, 또는 복병 준비를 들킨 경우 가장 가까운 적 군단), 복병 기습 당함(`ambushed`: 닿은 적 군단마다) | | [generals.md](content/generals.md) 4장 |
| R-33 | **병력 보충**: 징병(군량)·모병(돈)은 부대 최대 병력까지만 (병력 + 부상병 ≤ `troopCap.unitMax`). 남은 자리보다 많이 요청하면 남은 자리만큼, 비용이 모자라면 아무것도 바뀌지 않는다 (R-176부터 인원 한도 없음 — 비용만, 많이 가질수록 유지비) | | [formation.md](content/formation.md) 4.1 |
| R-35 | **출진 편성 선택**: 출진할 때 스텝 전장 유형(야전·성새전·수상전 …)의 상황별 편성이 있으면 그것, 없거나 비어 있으면 기본 편성. 상황별 편성은 기본 편성을 복사해 만들고, 지우면 다시 기본 편성을 쓴다. 기본 편성은 지울 수 없고 빈 편성은 저장되지 않는다 (R-175부터: 상황별 편성 대신 번호 군단 — 그 지형 전용 군단이 있으면 그것, 없으면 1군단. 예전 상황별 편성은 세이브를 읽을 때 지움) | | [formation.md](content/formation.md) 4장 |
| R-39 | **부대 창설·해산**: 창설은 기본 병종(1단계)만, 보유 부대 수 상한(`campaign.json` `units.maxCount`)까지, 병력 0·훈련도 0·결속 0으로 생긴다 (징병·모병으로 채움). 해산은 기본·상황별 어느 편성에도 없는 부대만, 병력·부상병은 사라진다 | | [formation.md](content/formation.md) 4.1 |
| R-40 | **서버 전투 검증**: 서버는 자기 세이브(제출이 가리키는 Revision과 같아야 함)에서 같은 출진 요청·시드·대결 선택으로 출진 준비를 하고, 같은 명령 기록으로 전투를 다시 돌린다. 상태 지문·틱 수가 기기 값과 같을 때만 출진 확정 + 결과 반영하고 Revision을 올린다. 다르면 세이브는 그대로 | | [../impl/server.md](../impl/server.md) |
| R-41 | **서버 행동 적용**: 전투 밖 행동(편성 저장·상황별 편성 지우기, 스킬북 구매·습득, 징병·모병·치료, 부대 창설·해산)은 기기와 서버가 같은 규칙으로 적용한다. 서버는 자기 세이브(제출의 Revision과 같아야 함)에 행동을 차례로 적용하고, 하나라도 안 되면 아무것도 반영하지 않는다(세이브 그대로, `badAction` + 순번). **세이브 통째 올리기는 없다** (2026-12-08: 처음 연결 때도 기기 진행을 올리지 않고 서버 세이브를 받아 쓴다 — 올리는 경로 `PUT /save`는 405) | | [../impl/server.md](../impl/server.md) 5장 |
| R-42 | **기록 시각·오프라인 기록**: 행동·전투 기록은 기기가 한 시각(서버 시각 기준)을 달고 오고, 서버는 그 시각으로 다시 계산한다(전투는 그 시각으로 출진 준비·결과 반영). 기기도 출진 시각 하나로: 출진 직전 시간 경과 + 출진 준비 (`StoryFlow.TickAndPrepare`), 결과 반영 (`ApplyResult` — 부상병 회복 예약 · 장수 부상 기한 · 포로/구출 기한 = 출진 시각 기준, 2026-12-08 고침: 기기만 전투가 끝난 시각으로 반영해 전투 길이만큼 서버와 어긋났음). 출진 확정 (곡식 · 고용비 차감)은 바로 기기 세이브에 저장한다 (2026-12-08 고침: 전투 중 앱이 꺼지면 차감 전 세이브로 이어 했음). 행동도 그 시각까지 시간 경과(장수 부상 회복 · 부상병 자연 회복 R-61 · 구출 기한 석방, 유지비 R-176)를 먼저 처리한다 (2026-12-06 고침: 기기만 화면 Tick으로 회복해 서버가 늘어난 인원의 unit.assign을 badAction으로 거절). 서버가 내 세이브를 보고 검사하는 요청(깃발 꽂기 · 추가 파견 · 회수 · 공성전 준비 · 수비 등록 · 고용 등록)도 서버 시각까지 같은 시간 경과를 먼저 처리한다 (기기는 이 요청들과 수비판 저장 전에 남은 기록을 먼저 올린다 — 2026-12-08 고침: 공성전 준비 · 수비 등록 · 고용 등록 · 수비판 저장은 바로 보내 서버가 옛 병력 · 편성을 보았음) — 꽂기 · 추가 파견 · 회수는 그렇게 처리한 세이브를 저장한다 (2026-12-07 고침: 부상 기간이 끝난 장수를 서버가 아직 부상으로 보고 추가 파견을 generalBusy로 거절). 허용: 앞 기록(서버 세이브 시각) 이후 · 지금 이전 · 72시간 이내 (시계 차이 2분은 봐줌), 아니면 `badTime`. 서버 세이브 시각 = 마지막 기록 시각 — 앞 세이브 시각보다 뒤로 가지 않는다 (전투 시각이 시계 차이만큼 앞이어도 새 세이브 · 고용 기록 시각은 앞 세이브 시각, 2026-12-08 고침). 시각 없는 행동(0)은 서버가 받은 시각으로 실행한다 (2026-12-08 고침: 검사만 받은 시각으로 하고 실행은 0으로 해서 날짜 한도가 1970년 기준이 됐음 — 기기는 늘 시각을 단다). 서버에 닿지 않은 기록은 기기에 한 순서로 남겨 두고 다음 연결 때 차례로 올린다. 하나라도 거절되면 남은 기록은 버리고 서버 세이브로 되돌린다 — 결제 행동(영수증이 든 store.purchase · store.restore)만은 남겨 시각 0(= 서버가 받은 시각)으로 그 서버 세이브 위에 한 번 더 보낸다 (서버가 콕 집어 거절한 결제 · 이미 한 번 남겼던 결제는 버림, 2026-12-08). 그사이 서버 세이브가 바뀌었으면(다른 기기) 기록을 버리고 서버 세이브 | | [../impl/server.md](../impl/server.md) 5장 |
| R-43 | **고용 출진·서버 재현**: 등록은 등록자의 서버 세이브에서 스냅샷을 만든다 (장수는 출전 가능 상태로, 부대는 부대원 전부). 고용은 등록 id·판(Version)·부대 인원으로 하고, 판이 바뀌었거나 · 내 등록이거나 · 이미 가진 장수(같은 정의)이거나 · 등록 인원을 넘으면 거절. 비용(장수 1회 가격, 부대 1명당 × 인원)은 출진 확정 때 군량과 함께 낸다 (모자라면 출진 불가). 고용분의 손실·부상·포로·경험은 어디에도 반영하지 않는다. 서버는 같은 스냅샷·편성으로 재현해 맞을 때만 반영하고, 등록자에게 비용 × 보상 비율(내림)을 우편으로 보낸다. 우편은 행동 `mail.claim`으로 받는다 (서버는 우편이 있고 자원·양이 같을 때만). R-179부터 부대만 고용은 없고 세트(장수 + 부대) 하나의 비용 = 세트 가격 | | [hiring.md](content/hiring.md) |
| R-44 | **고용 제한·이력**: 한 계정의 지난 24시간 고용 수 + 이번 전투의 고용 수 ≤ 하루 상한(hire.dailyMax), 같은 등록은 마지막 고용 시각 + 대기시간(hire.cooldownMinutes)이 지나야 다시 고용 (시각 = 전투 기록 시각, R-42 — 그 시각보다 뒤인 고용 기록도 쓴 것 · 대기 중으로 센다, 2026-12-08 고침). 넘으면 `hireLimit`. 이력은 서버가 재현해 확정한 전투로만 쌓는다: 고용이 든 군단(장수 = 지휘한 군단, 부대 = 들어간 군단)의 상태로 포로 → 포로, 궤멸 → 궤멸, 퇴각 → 퇴각, 그 밖은 아군 승리면 승 아니면 패. 잃은 병력은 장수 = 군단 전체, 부대 = 그 부대. 최근 전투는 hire.recentMax개. 다시 등록해도 이력은 이어진다 | | [hiring.md](content/hiring.md) 3·4장 |
| R-45 | **좌표 → 지역·공격 가능 지역** — **깃발 방식으로 바뀜 (2026-12-08 표시)**: 영토는 이제 지역을 차지하는 게 아니라 깃발을 꽂아 얻는다 (R-96 깃발 꽂기 · R-163 ~ R-169 깃발전). 아래는 지역 방식 때의 규칙으로, 깃발 방식이 그대로 쓰는 부분만 살아 있다. 좌표는 백만분의 1도 정수. 지역은 큰 단계(시·도)부터 그 상위 지역 안에서 경계 다각형이 점을 품는(경계선 위 포함) 첫 지역을 찾아 가장 작은 단계까지 내려간다. 공격할 수 있는 지역 = 찾은 단계마다 지금 지역 + 그 이웃(같은 단계, 서로). 차지에 필요한 군단 수 = 지역 값, 없으면 단계 기본값 | | [territory.md](content/territory.md) 2·3장 |
| R-46 | **영토 전투·차지** — **깃발 방식으로 바뀜 (2026-12-08 표시)**: 영토는 이제 지역을 차지하는 게 아니라 깃발을 꽂아 얻는다 (R-96 깃발 꽂기 · R-163 ~ R-169 깃발전). 아래는 지역 방식 때의 규칙으로, 깃발 방식이 그대로 쓰는 부분만 살아 있다. 지역의 수비군(단계 기본값 + 지역 덮어쓰기, 지역 지형)으로 스텝 "territory.<지역>"을 만든다. 출진 조건: 혼자 차지할 수 있는 단계(필요 군단 1, 시즌 행사 단계 아님) · 공격자 위치에서 공격할 수 있는 지역(R-45). 결과 반영은 스토리와 같되 스텝 클리어·첫 보상·탐색 기억·구출은 없다. 서버가 재현해 맞고 아군이 이기면 그 지역 주인 = 공격자 (이전 주인은 바뀐다) | | [territory.md](content/territory.md) 5장 |
| R-47 | **영토 수입** — **깃발 방식으로 바뀜 (2026-12-08 표시)**: 영토는 이제 지역을 차지하는 게 아니라 깃발을 꽂아 얻는다 (R-96 깃발 꽂기 · R-163 ~ R-169 깃발전). 아래는 지역 방식 때의 규칙으로, 깃발 방식이 그대로 쓰는 부분만 살아 있다. 차지한 지역마다 단계의 시간당 자원(income)이 쌓인다. 쌓인 양 = 시간당 양 × 쌓인 초 ÷ 3600 (내림), 쌓인 초 = 지금 − 마지막으로 받은(처음엔 차지한) 시각, 최대 incomeCapHours. 받기는 서버가 우편으로 보내고(받은 시각 = 지금) 우편은 행동 mail.claim으로 받는다. 남에게 빼앗기면 그때까지 쌓인 것을 이전 주인에게 우편으로 정산하고, 새 주인은 차지한 시각부터. 이미 내 지역을 다시 이기면 그대로 | | [territory.md](content/territory.md) 6장 |
| R-48 | **수비 편성** — **깃발 방식으로 바뀜 (2026-12-08 표시)**: 영토는 이제 지역을 차지하는 게 아니라 깃발을 꽂아 얻는다 (R-96 깃발 꽂기 · R-163 ~ R-169 깃발전). 아래는 지역 방식 때의 규칙으로, 깃발 방식이 그대로 쓰는 부분만 살아 있다. 지역 주인만 등록하고, 등록하면 판(Version)이 1 오른다. 스냅샷 = 주인 서버 세이브의 기본 편성(검사 통과), 장수는 출전 가능 상태로·부대는 부상병 없이. 수비 편성이 있으면 그 지역 전투의 적 = 그 편성(군단 D1…, AI 수비 태세, 군량 10분 분량), 없으면 AI 수비군. 서버는 제출의 판이 지금 판과 다르면 거절. 결과의 부상은 내 군단의 장수에게만, 수비 장수는 포로로 오지 않는다(스냅샷). 주인이 바뀌면 수비 편성은 사라진다 | | [territory.md](content/territory.md) 5장 |
| R-49 | **연합**: 한 계정은 한 연합에만. 만들기: 이름은 앞뒤 공백을 뺀 길이가 범위(nameMin~nameMax) 안, 다른 연합과 같으면 안 됨(대소문자 무시), 만든 사람이 연합장. 가입: 인원 상한(memberMax)까지 (지금은 신청 없이 바로). 탈퇴: 연합장이 나가면 남은 사람 중 먼저 들어온 사람이 연합장, 모두 나가면 연합이 없어진다. 영토 목록에는 주인의 연합이 붙는다 | | [territory.md](content/territory.md) 6장 |
| R-50 | **연합 관리**: 가입 방식은 바로(기본) / 신청. 신청 방식이면 가입 = 신청을 남김, 연합장이 수락(인원 상한 안, 그새 다른 연합에 들어갔으면 안 됨)·거절. 연합장만 가입 방식을 바꾸고 수락·거절·내보내기(자기 자신은 못 함). 어느 연합에 들어가거나 만들면 다른 연합에 남긴 신청은 지운다 | | [territory.md](content/territory.md) 6장 |
| R-51 | **장수 모집**: 재화를 내고 1회·10회 (모자라면 아무것도 바뀌지 않음). 한 번마다: 천장 횟수에 닿았으면 천장 등급, 10회의 마지막에 아직 보장 등급 이상이 없으면 보장 등급 이상 중에서(확률 비율), 아니면 등급 확률(누적 비교)로 등급을 고르고, 그 등급의 목록 장수 중 고르게 하나. 천장 등급 이상이 나오면 천장 수를 0으로, 아니면 +1. 이미 있는 장수는 조각 +1, 없으면 레벨 1로 들어온다. 같은 세이브·같은 시드면 같은 결과. 공개 확률 = 등급 확률 ÷ 그 등급 장수 수 | | [generals.md](content/generals.md) 5장 |
| R-52 | **부대 키우기**: 훈련 = 돈(병력+부상병 1,000명당 goldPer1000, 올림)을 내고 훈련도 +step, 상한 max. 승급 = 데이터의 from → to(to의 부모가 from)만, 훈련도 ≥ 조건·돈이 모두 될 때 (스텝 조건 없음, R-170). **인원 N을 골라 갈라 낸다** (2026-11-14): 1 ≤ N ≤ 병력 (0 = 전부), 돈 = ⌈N/1000⌉ × 금액. N명이 기본 부대 아래 승급 부대(그 병종, 위 부대 id)로 옮기고 기본 부대는 남는다 (전부면 병력 0). 승급 부대가 없으면 새로 (부대 수 상한에 듦, 훈련도·결속 = 기본 부대 값), 있으면 합친다 (훈련도·결속 = 인원 가중 평균 내림, 병력+부상병 ≤ unitMax). 부상병은 옮기지 않는다. 예: 보병 4,000·훈련도 0.5에서 800명 → 보병 3,200 + 방패병 800(0.5), 돈 400; 다시 0.8에서 3,000명 → 방패병 4,000, 훈련도 0.725. 전투 보정 = 공격 부대 훈련도 × attackPp − 방어 부대 훈련도 × defensePp (%p, 훈련도 0이면 보정 없음) | | [troop-growth.md](content/troop-growth.md) |
| R-53 | **숨은 보상**: 전투가 끝나면 데이터의 숨은 보상마다 (스텝 지정이면 그 스텝만, victory면 이겼을 때만) 조건을 **모두** 만족하면 받는 장수(지휘 장수 / 일기토로 쓰러뜨린 장수 / 그 스킬을 쓴 장수)에게 스킬·특성. 요구 능력치가 모자라거나 이미 가졌으면 스킬북·특성서로 보관. once면 계정당 한 번. 도감은 찾은 것만 이름·보상, 못 찾은 것은 "???"와 힌트. 예 (2026-12-08, 새 전투에서 판정되는 조건만): 병력 10% 이하만 잃고 이김 → 총대장에게 특성 불굴, 원거리 부대 없이 이김 → 특성 맹장. 불 · 일기토 조건은 새 전투가 그 사건을 내지 않아 목록에서 뺌 | | [content/secrets.md](content/secrets.md) |
| R-54 | **전투 녹화**: 녹화 = 전투 설정(스텝 규칙을 뺀 것: 시드·군단·대결·탐색·연출·환경) + 명령 기록 + 결과 지문. 재생은 스텝 규칙(데이터·맵·보정·스위치)을 **지금 데이터**로 다시 채워 같은 틱에 같은 명령을 넣는다 → 같은 결과 지문. 지문이 다르면 "규칙이 바뀌어 다시 볼 수 없음", 스텝이 없거나 형식이 다르면 "읽을 수 없음". 내 녹화는 새것이 앞, 한도(maxSaved)를 넘으면 가장 오래된 것부터 지움 | | [content/replay.md](content/replay.md) |
| R-55 | **전투 이어하기**: 전투 중 남긴 기록(설정 + 그때까지의 명령 + 멈춘 틱 + 출진 정보)으로 같은 틱까지 다시 돌린 뒤 이어서 끝까지 하면, 꺼지지 않은 전투와 결과 지문·명령 기록·결과 반영·서버 제출이 모두 같다. 스텝이 없거나 형식이 다르거나 기록대로 명령이 들어가지 않으면 이어 하지 않는다. 끝난 전투는 기록을 남기지 않는다. 고용 출진도 이어 하며, 이어서 끝낸 전투를 올리면 서버가 같은 시장으로 재현해 받아들인다 | | content/battle.md (지운 문서) 4.5 |
| R-57 | **한계 돌파**: 장수의 조각(모집에서 겹친 장수)으로 단계를 올린다. 단계마다 조각 1·1·2·2·3개 (끝 단계 5), 레벨 상한 = 기본 50 + 단계 × 5. 조각이 모자라거나 끝 단계면 안 됨. 조각 10개로 5단계 → 상한 75, 조각 1개 남음. 상한에 닿아 경험치가 0이던 장수도 돌파하면 다시 오른다. 행동 general.limitBreak (서버도 같은 규칙), 예전 세이브는 0단계 | | [content/generals.md](content/generals.md) 5장 |
| R-59 | **연습 대결**: 장수·대결·상대·시드·내 선택 차례로 다시 돌려 같은 결과. 결과(승/패/물러남/무)를 전투 대결과 같은 전적에 더하고 같은 성장 보상 (일기토 99승에서 1승 → 무력 +1), 결과별 경험치(승 30 …). 선택이 모자라거나·남거나·그 라운드에 고를 수 없거나(기운 0에서 필살), 없는 상대·장수면 반영하지 않음. 하루 상한 dailyLimit (0 = 없음), 날이 바뀌면 다시 0 (날이 앞으로 갈 때만 — 시각을 어제로 되돌려도 센 횟수 그대로, 2026-12-08 고침) | | [content/general-growth.md](content/general-growth.md) 2.4 |
| R-61 | **부상병 자연 회복·보충**: 부대에 부상병이 새로 생기면 회복 시각 = 지금 + woundedRecoverMinutes(30분, 0이면 자연 회복 없음). 시각이 지나면 그 부대의 부상병 전부가 병력으로 (새 부상이 생기면 시각을 다시 잡는다). 치료로 부상병이 0이 되면 시각도 지운다. 시간 경과 처리는 화면을 열 때와 출진 직전(기기), 전투 검증 직전(서버, 출진 시각 기준)에 한다. 편성 한도까지 보충 = 기본 편성의 군단마다 장수 한도 − (병력 + 부상병)을 **가장 적은 부대부터 고르게**(같은 수면 선봉·중군·좌익·우익·좌후·우후 순) 부대 상한까지 나눠 징병 (부대마다 징병 행동, 2026-11-12 바꿈: 칸 id 순서로 채우면 선봉이 비었다) | | content/battle.md (지운 문서) 2.4.4 |
| R-62 | **처음 안내**: 안내 = id·자리(place)·문장 키들 (`Rules/guides.json`, id 겹침·빈 문장은 읽을 때 거절). 화면이 자리 id로 물으면 아직 안 본 첫 안내. 다 읽고 닫으면 행동 `guide.seen`(GuideId): 없는 안내이거나 이미 봤으면 거절. `guide.reset`은 본 기록을 모두 지운다 (지울 것이 없으면 거절). 본 기록은 세이브(SeenGuides)에 남는다. 화면은 메인 탭을 열 때 자리 `tab.<탭 id>`로만 묻는다 — 지금 데이터의 안내는 대전연습 탭 하나 (2026-12-08: 스토리 · 스텝 · 옛 전투 안내 6묶음은 뜰 자리가 없어 지움) | | content/story.md (지운 문서) 7장 |
| R-64 | **결제 상품 받기**: 행동 `store.purchase`(ProductId, Receipt). 상점 상품(가격 있음)이 아니거나 영수증이 비면 거절. 반영 = grants 자원 더하기 + 광고 제거(adFreeDays 0 = 영구, 아니면 끝나는 시각 = max(지금 끝, 행동 시각) + 일수 × 86400). 서버는 영수증을 먼저 검사: 결제가 아니면 통과, 가짜 영수증(`fake:`)은 서버 설정이 허락할 때만, 같은 영수증은 한 번만 | | [content/economy.md](content/economy.md) 4장 |
| R-66 | **포로 처리 행동** — **구현 전 (2026-12-08 사용자 결정: 미룸)**: 새 전투(깃발 전투)는 포로를 만들지 않는다 (결과의 포로 목록이 늘 비어 있음). 등용 · 해방 행동과 포로 상태 코드는 남겨 두었고, 포로가 생기는 길을 만들 때 다시 본다. prisoner.recruit(GeneralId, Seed) = 등용 시도: 감금 중이고 등용 가능 장수이고 재시도 대기가 끝났을 때만 (아니면 거절). 성공 확률 = 기본 + 성향 + 세뇌 보너스, 시드 난수 한 번. 성공 → 아군 장수(기본 스킬·특성), 실패 → 마지막 시도 시각 = 행동 시각(재시도 대기), 재시도 스위치가 꺼졌으면 해방. prisoner.release(GeneralId) = 해방 + 보상 (없는 포로면 거절). 시각은 행동 시각 | | [content/captivity.md](content/captivity.md) 1.2 |
| R-75 | **전체 난이도·사령관 협공**: 세이브의 난이도 설정(쉬움·보통·어려움, 행동 settings.difficulty)이 스텝 적 군단 난이도를 ai.json difficultyOrder에서 settingShift(−1·0·+1)칸 옮긴다 (끝을 넘지 않음). 어려움(coordinate)인 AI 공격형 군단은 ① 아직 붙지 않았을 때 같은 편 공격형 군단 중 가장 먼 군단보다 적에 coordinateGapCells(4)칸 넘게 가까우면 제자리에서 기다리고, ② 붙으면 aiEngageCells × 1.5 안에서 같은 편이 이미 치는 적을 함께 친다 | | content/ai.md (지운 문서) 4장·7장 |
| R-86 | **마스터 계정·개발 행동**: 행동 `dev.grant`(PayWith = supply·gold·gem, Count 1 ~ 10억 → 그만큼 더함), `dev.unlockAll`(모든 스텝을 깬 것으로, 보상 없음, 바뀔 것이 없으면 거절), `dev.giveGeneral`(GeneralId, 가지지도 잡혀 있지도 않은 장수를 합류 — "*" = 그런 모든 장수, 없으면 거절). 서버는 `dev.`로 시작하는 행동을 마스터 계정(설정 `Game:Masters`, 쉼표 구분)의 것만 받고 아니면 묶음 전체 거절(422). `GET /v1/me`는 IsMaster를 준다. 기기: 개발 줄 탭은 개발 빌드이거나 마스터일 때만 | | [content/main-screen.md](content/main-screen.md) 2.1.1, [../impl/server.md](../impl/server.md) |
| R-90 | **장수 탈것 (보기만)**: 장수 정의 mount(horse·palanquin, stats.json mounts.kinds 밖이면 데이터 오류)가 있으면 그것, 없으면 지금 능력치로 지력 ≥ 무력 + palanquinIntellectOverMight(10)이면 가마, 아니면 말. 전투 규칙에는 영향 없음 (전장 3D 장수 인형·일기토 화면 인형만). 논쟁 화면은 걸어서 | | content/battle.md (지운 문서) 2.7, [../impl/unity/art.md](../impl/unity/art.md) 2.2 |
| R-94 | **군대 개편 (병종 묶음·계급)**: 병사는 병종마다 묶음 하나(보유 부대 id = 병종 id). 계급 = 계정 레벨(`campaign.json lord`): Lv1 십부장 = 출진 군단 1·병종 칸 1·병종 최대 3,000, Lv3 백부장 2·1·5,000, Lv6 천부장 3·1·8,000, Lv10 교위 4·1·12,000, Lv15 장군 6·1·16,000, Lv21 대장군 9·1·20,000 (R-176: 병종 최대 인원은 뺌 — 모집 무제한, 유지비로 막음. R-159: 칸은 모두 1. R-175: 판 하나는 늘 9칸, 계급은 군단 개수 1 · 2 · 2 · 3 · 3 · 4). 새 병사(징병·모병) 훈련도·결속 = min(90, 50 + 2 × (레벨 − 1)), 기존과 인원 가중 평균 내림 (보병 2,000·훈련도 80 + Lv1 500명 → 74). 치료·자연 회복은 값을 안 바꿈. 편성 = 장수 + 병종 칸(병종, 인원): 군단 수·칸 수 ≤ 계급, 한 군단에 같은 병종 두 칸 금지, 병종마다 모든 군단 인원 합 ≤ 그 묶음 병력, 군단 합 ≤ 통솔 한도. 출진 때 계급을 넘는 군단·칸은 뒤에서부터 빼고, 묶음 병력보다 많이 적힌 병종은 비율대로 줄인다. 진형 칸 6개 자동 배치: 근접만/원거리만이면 6칸, 둘 다면 근접 = 선봉·좌익·우익·중군, 원거리 = 좌비·우비 (한쪽 가지 수가 칸보다 많으면 다른 쪽 끝 칸을 빌림), 무리 안에서 큰 병종부터 1칸씩 + 남는 칸은 칸당 인원이 많은 병종, 칸 인원 = 병종 인원 ÷ 칸 수(나머지 앞 칸부터). 보병 3,000 하나 → 6칸 × 500. 전투 결과는 병종 묶음으로 모은다 (결속은 묶음마다 한 번). 예전 세이브는 읽을 때 병종별로 합친다 (병력·부상병 더함, 훈련도·결속 가중 평균, 칸 편성 → 병종 칸). 마스터 `dev.lordLevel`(Count = ±) 1~30 | | [content/army-v2.md](content/army-v2.md) |
| R-95 | **군단 편성 (3×3 포진판)**: 편성마다 자리(줄 0 앞 · 1 가운데 · 2 뒤, 칸 0 왼 · 1 가운데 · 2 오른)와 총대장(★, 하나). 자리가 있으면 진군 역할 = 줄(앞 선봉 · 가운데 측면 · 뒤 후위), 전투 시작 위치 = 팀 시작 위치 + 진영 앞 방향 × spawnSpacingCells × (1 − 줄) + 오른쪽 × spawnSpacingCells × (칸 − 1). 총대장 군단이 대장(없으면 첫 군단). 자리를 겹치거나 3×3 밖, 총대장 둘 이상이면 저장 안 됨. 다른 군단 자리로 옮기면 맞바꿈. 자동 편성 = 계급 군단 수까지 통솔 한도 큰 장수, 군단마다 남은 병력이 많은 병종부터 칸 수·통솔 한도까지, 빈 자리는 앞 가운데 → 가운데 왼·오른 → … 순, 총대장이 없으면 첫 군단. 편성 복사 = 검사 통과한 사본을 다른 상황 편성으로 | | [mockups/07_formation](mockups/07_formation/변경점.md) |
| R-96 | **영토 깃발 꽂기** (territory-v2.md 2.1 · 2.2): 좌표는 칸(cellLatE6 × cellLonE6, 백만분의 1도) 가운데로 맞춘다 (음수는 아래로 내림). 거리² = (Δ위도 × 1도당 m)² + (Δ경도 × 1도당 m)² (정수, 평면 근사). 원 반지름 = 계정 계급 flagRadiusM (모든 깃발 같음, 경계 포함). 꽂기 검사 순서 (R-172로 바뀜): 위치 → 장수 있음 · 출전 가능(CanDeploy) · 다른 내 깃발에 없음 · 기본 편성에 그 장수 군단이 있음 → 같은 칸에 내 · 우리 연합 깃발이면 occupied → 그 칸이 **내 깃발 원 안이면서** 다른 주인(우리 연합 아님) 원 안이면 꽂지 않고 가장 가까운 남의 깃발과 공성전(siege, 같은 거리면 키 순서), 그 깃발이 보호 중이면 protected → 꽂는 칸이 내 위치에서 반지름 안이 아니면 outOfRange → 강 · 호수 위면 water (R-173) → 남의 깃발이 서 있는 칸이면 occupied → 꽂기. 원은 누구 것과도 겹쳐도 된다 (내 원과 겹치지 않는 남의 원 안은 그냥 꽂힘). 꽂으면 키 "flag:위도E6,경도E6", 장수, 반지름, 수비 = 그 장수 군단 하나의 스냅샷(R-48 방식, 판 1) | | [territory-v2.md](content/territory-v2.md) |
| R-97 | **깃발 공성전 · 수입** (territory-v2.md 2.3): 스텝 id = "territory." + 깃발 키, 틀 = flags.json battle, 적 = 깃발 주인의 수비 스냅샷. 출진 검사: 깃발 키가 있고 (R-172: 내 위치는 보지 않음), 서버 · 장부를 아는 기기는 더해서: 깃발이 있고, 내 것이 아니고, 보호 중이 아니며, 그 깃발 원이 내 깃발 원 하나와 겹침 (중심 거리 < 두 반지름의 합). 끝나면 지든 이기든 그 깃발은 지금 + protectMinutes까지 보호. 공격자가 이기면 이전 주인에게 쌓인 수입 우편 → 그 자리에 공격자 깃발 (장수 = 제출 편성 첫 군단 장수, 없으면 기본 편성 첫 군단, 반지름 = 공격자 계급, 수비 = 그 장수 군단 스냅샷). 수입 = 깃발마다 시간당 incomePerHour × 쌓인 초 ÷ 3600 (내림), 최대 incomeCapHours, 받기는 지역 수입(R-47)과 같이 우편 | | [territory-v2.md](content/territory-v2.md) |
| R-98 | **닉네임 장수 · 용병 장수** (hiring-v2.md 1·2장): 닉네임 장수 = 장수 틀 avatar (모든 유저 같은 틀, 화면 이름 = 닉네임). 새 게임은 처음 지급에 있고, 예전 세이브는 행동 avatar.create (없을 때만 합류, 있으면 false). 용병 장수 등록은 avatar만 (다른 장수 = notAvatar, 없으면 notOwned 먼저). 남의 avatar를 고용하면 스냅샷 장수 id를 avatar_hired로 바꿔 내 avatar와 겹치지 않는다 (같은 전투에 고용 avatar는 하나). dev.giveGeneral "*"는 avatar_hired를 주지 않는다 (R-179: 등록은 닉네임 장수 + 그 부대 한 세트) | | [hiring-v2.md](content/hiring-v2.md) |
| R-99 | **용병 배신** (hiring-v2.md 4장) — **구현 전 (2026-12-08)**: 새 전투(깃발 전투)는 배신을 일으키지 않는다 (편 바꾸기 · betrayed 사건 없음). 아래는 옛 전투 때의 규칙으로, 출진 준비의 BetrayToTeam 표시와 결과 반영 코드만 남아 있다. 화면의 반간 낌새 안내는 뺌. 수비 스냅샷에 주인 계정(OwnerAccountId)을 둔다 (깃발 꽂기 · 공성전 뒤 · 수비 등록). 출진 준비에서 고용 장수의 등록자가 이 전투 수비 주인과 같으면 그 군단 BetrayToTeam = 적. 전투: 그 군단의 지금 편 아무 군단이 교전(Engaged)한 틱 끝에 한 번 — 편을 적으로 바꾸고(상태의 편만, 설정은 그대로) AI(공격 성향)가 지휘, 명령 예약 비움, 사건 betrayed(값 = 원래 편). 결과 반영: 배신한 장수의 등록자 몫 고용비를 모두 돌려받고(보고 Refunded · Betrayed), 서버는 그 등록자 보상을 보내지 않는다. 첫 교전이 없으면 배신도 없다 | | [hiring-v2.md](content/hiring-v2.md) |
| R-100 | **무료 모집** (12 시안): 모집마다 하루 freeDaily번 (서버 시각 unix 일, 날이 바뀌면 다시 — 날이 앞으로 갈 때만: 어제 · 시각 0 · 오늘을 번갈아 보내도 쓴 횟수 그대로, 2026-12-08 고침). 재화 없이 1회 모집과 같게 뽑는다 (천장도 센다). 오늘 남은 무료가 없으면 아무것도 바뀌지 않는다. 행동 gacha.free (BannerId · Seed · 시각). 광고는 화면이 (끝까지 본 경우에만, 광고가 꺼져 있거나 광고 제거면 광고 없이) | | [generals.md](content/generals.md) 5장 |
| R-101 | **최근 녹화 자동 보관** (14 시안): 끝난 전투는 저장하지 않아도 최근 목록에 recentKeep개 (replay.json, 새것이 앞, 넘으면 가장 오래된 것이 밀려남, 같은 결과는 한 번). [저장]하면 id 그대로 저장 목록(maxSaved)으로 옮긴다. 분류: 영토 전투 = territory, 고용을 데리고 나감 = merc, 나머지 story. 기기에만 | | [replay.md](content/replay.md) |
| R-102 | **계정 삭제** (15 시안, 스토어 정책): 설정에서 요청하면 서버가 요청 시각을 남기고(다시 눌러도 처음 시각) 7일(AccountDeletion.GraceSeconds) 뒤 영구 삭제 — 토큰 · 외부 로그인 · 이메일 · 닉네임 · 가입 · 게임별 세이브 · 우편 · 고용 기록 · 고용 등록 · 깃발 · 공유 녹화. 그 안에 다시 들어오면(/me) 취소 (DeletionCancelled). 요청한 기기는 로그아웃 | | [startup.md](content/startup.md) |
| R-104 | **패배 팁** (20 시안): 진 전투에서 Rules/defeatTips.json order 차례로 첫 맞는 이유 — commander(아군 총대장 군단이 물러남) · troops(처음 병력 < 적 처음 병력 × troopsRatio) · losses(내 손실 ≥ heavyLossPct %, 적 손실 < enemyLightLossPct %) · time(시간 제한), 없으면 other. 이유마다 바로가기 목록(shortcuts: formation 편성 · general 장수 · troop 충원 — 공략 공유 `shared`는 R-81과 함께, 군량 이유 `supply`와 그 바로가기(곡식 · 상점)는 출진 곡식과 함께 2026-12-08 없앰). 이기면 팁 없음. 보고에 장수마다 경험치 전 · 후(ExpGains, 성장 게이지) | | story.md (지운 문서) 5장 |
| R-105 | **구글 연동 · 로그아웃** (15 설정): 게스트 계정에 구글(Firebase ID 토큰)을 붙이면(POST /v1/me/link/firebase) 계정 번호 · 진행 그대로, 다음 구글 로그인도 그 계정. 그 구글이 이미 다른 계정 것이면 409 taken (섞지 않음) — 화면은 "그 계정으로 바꿀까요?"를 묻고, 바꾸면 이 기기의 게스트 진행을 지우고 구글로 다시 시작해 그 계정의 진행을 받는다. 이 계정에 이미 구글이 있으면 alreadyLinked. /me의 Linked = 외부 로그인이 붙었는지. 로그아웃 = 남은 기록을 올린 뒤(못 올리면 묻고) 이 기기의 계정 토큰 · 세이브 · 로그인 수단을 지움 → 다음 게스트는 새 계정, 같은 구글은 그 계정의 서버 세이브. 게스트 로그아웃은 "다시 찾을 수 없음" 경고 + 구글 연동 추천. 계정 삭제 요청 뒤에도 같은 로그아웃 | | [startup.md](content/startup.md) 2장 |
| R-108 | **치장 1단계** (cosmetics.md): 데이터 Rules/cosmetics.json items (kind armor = 갑옷 한 벌 · horse = 말 색, lines, look = 그림 값, obtain.shop = 가격 하나 gold · gem · priceKRW, playPaths). 계열 = 부모를 따라 올라간 1단계 병종 (공병 태그면 engineer, 투석기 · 배는 없음), 갑옷은 사람 계열 · 말은 말 탄 계열(기병)만. 사기(cosmetic.buy): 안 가진 것만, 엽전 · 금괴 가격만큼 빠짐(모자라면 거절), 결제 가격만이면 거절. 입히기(cosmetic.equip, TroopType = 계열 · Situation = 종류 · CosmeticId, 없으면 벗기): 가진 것 · 입을 수 있는 것만, 이미 그 모습이면 거절, 하나 사면 입을 수 있는 모든 계열에. 출진 때 내 소부대 설정에 입은 갑옷 · 말 id(Armor · Horse, 빌린 부대는 없음)를 싣고 녹화에도 남지만 **규칙 계산 · 상태 해시는 읽지 않는다** (입은 전투와 안 입은 전투의 결과 · 해시가 같다). 데이터 검사: 종류 · 계열 · 가격 하나 · 플레이로 얻는(엽전 가격 또는 playPaths) 공용 갑옷 하나 이상 | | [content/cosmetics.md](content/cosmetics.md) |
| R-109 | **깃발 장수 여럿 · 회수** (R-96을 넓힘, 2026-11-15 사용자): 꽂기 요청 GeneralIds(1명 이상, 겹친 것 빼고 차례대로, 없으면 GeneralId 하나). 장수마다 R-96 검사(있음 · 출전 가능 · 다른 내 깃발에 없음 · 기본 편성 군단), 하나라도 안 되면 꽂지 않음. 기기는 고르는 판에서 같은 검사 (`TerritoryDefenses.CanSend`)로 못 보낼 장수 (군단은 있어도 집에 남은 병력 0 포함)를 미리 흐리게 + "부대 없음" 띠로 보인다 (2026-12-07 사용자, `CanSendMatchesPlant`). 깃발 GeneralIds = 그 장수들(GeneralId = 첫째), 수비 = 그 장수들 군단 스냅샷. 회수(RecallRequest: 깃발 키 · 장수들, 없으면 모두): 없는 깃발 noFlag, 남의 깃발 notMine, 깃발에 없는 장수 notOnFlag. 남는 장수가 있으면 수비를 남은 장수로 다시(판 + 1), 모두 회수하면 쌓인 수입을 우편으로 보내고 깃발을 지운다. 회수한 장수는 다시 다른 깃발에 나갈 수 있다. 공성전에서 이긴 공격자 깃발은 장수 1명 | | [territory-v2.md](content/territory-v2.md) |
| R-110 | **용병 등록 서버 검사** (hiring-v2.md 1장, R-98을 넓힘): ① 등록하는 계정의 영토 깃발(flag: 키, 그 계정 것)에 닉네임 장수가 나가 있으면 장수·부대 모두 거절 (까닭 `onFlag`). 깃발에서 회수하면 다시 된다. ② 부대 등록 = 닉네임 장수가 **기본 편성**(CompositionsFor(null))에서 이끄는 군단의 병종 칸(Picks, 고용 칸 제외)에 있는 병종 묶음만 (아니면 `notAvatarCorps`). 등록 인원 = min(묶음 병력, 그 칸 인원 합). 예전 칸 편성(Slots)만 있으면 그 부대 전부. 서버(StrategyGameModule.RegisterHire)와 가짜 서버(LocalOnlineService)가 같은 규칙(HireRules.Register + TerritoryFlags.GeneralsOnFlags). R-179부터 ②는 없어짐 — 부대만 등록 대신 세트의 부대 = 닉네임 장수 부대 | | [content/hiring-v2.md](content/hiring-v2.md) 1·3장 |
| R-111 | **치장 2단계 — 얻기 · 남의 겉모습** (cosmetics.md 5·7장, R-108을 넓힘): ① 숨은 보상 `reward.cosmetic` (이야기 스텝 첫 클리어 보상은 없음, R-170) → `CosmeticService.GrantOrRefund`: 없으면 얻고(보고 Cosmetics / FoundSecret.Cosmetic), 이미 가졌으면 엽전 + `duplicateGold`(임시 200, 보고 CosmeticRefundGold). 모르는 id는 아무것도 안 함. ② 상품 `kind: cosmetic` + `cosmeticId`: 영수증 결제(R-64)로 같은 GrantOrRefund. 치장 상품은 편의 기능처럼 플레이 경로가 없어도 R-30 통과 (`ProductDef.PlayPathExempt`), cosmeticId 없으면 데이터 오류. ③ 데이터 검사 `ValidateRewards`: 보상 · 상품의 치장 id가 있고, 치장 playPaths(secret:id)가 실제 보상과 맞고 (story: 길은 데이터 오류), priceKRW 치장에 치장 상품이 있다. ④ 용병 부대 등록에 주인의 그 계열 갑옷 · 말 (`HireListing.Armor` · `Horse`) → 고용 출진의 그 부대 `UnitSetup.Armor` · `Horse`. 영토 수비 스냅샷 `DefenseUnit.Armor` · `Horse` → 공성전 적 부대. 겉모습만이라 해시 · 결과에 영향 없음 (R-108) | | [content/cosmetics.md](content/cosmetics.md) 5·7장 |
| R-112 | **출석 · 교환 · 금괴 스킬 해금** (economy.md 1장 · 1.0장 · 3.1장, 값은 `economy.json` 임시): ① 출석 `DailyEconomy.CheckIn`(서버 `POST /attendance`, 가짜 서버 같은 코드): 하루 = 서버 시각 + `dayStartUtcOffsetHours`의 날, 하루 한 번 (같은 날이면 already), `attendance.cycle` 차례대로 우편(`MailKinds.Attendance`), 끝나면 처음, `missedResets`면 하루 빠질 때 처음. 기록은 서버 저장소 (세이브 밖). 우편 받기 `mail.claim`은 금괴도 받는다. ② 교환 행동 `economy.exchange`: 받는 양 = ⌊⌊낸 양 × get ÷ give⌋ × (100 − lossPct) ÷ 100⌋, 0이면 거절. 비율마다 하루 낸 양 ≤ `dailyLimit`(0 = 없음), 날은 행동 시각의 날 (시각 0이면 거절), 날이 바뀌면 다시 센다 (날이 앞으로 갈 때만 — 자정 앞뒤 시각을 번갈아 보내도 낸 양 그대로, 2026-12-08 고침). 금괴로 바꾸는 비율은 없다 (데이터 검사). ③ 행동 `skill.unlockLearn`: 습득 조건이 있는 스킬만, 단계 금괴(`gemByTier`)를 내고 계정에 한 번 기록 → 스킬북 습득(R-31)에서 습득 최소 조건을 보지 않는다 (책 · 요구 능력치는 그대로) | | [content/economy.md](content/economy.md) 1장 · 1.0장 · 3.1장 |
| R-113 | **공성전 준비 1분 · 수비자 알림** (territory-v2.md 2.3, R-97을 넓힘): ① `TerritoryFlags.StartSiege` (서버 `POST /territory/siege`, 가짜 서버 같은 코드): `CheckSiege`를 지나면 깃발 기록에 공격자 · 서버 시각을 남기고 수비자에게 우편 `siegeAlert`(RegionId = 깃발, FromAccountId = 공격자). 준비 · 공격 시간(준비 + window) 안에 다른 공격자면 `busy`, 같은 공격자면 기록 그대로 (알림 한 번). ② 공성전 제출 `CheckSiegeReady`: `siegePrepSeconds` > 0이면 (데이터 0 = 기다림 없음, 2026-11-16 사용자: 서버 기록 · 수비자 알림만 — 60초 대기는 유저 대전과 함께 to-be.md) 내가 준비했고, 지금 ≥ 시작 + 준비, 지금 ≤ 시작 + 준비 + window여야 한다 (아니면 BadSortie). ③ `CancelSiege`: 내 준비이고 준비 시간 안이면 기록 · 수비자 알림을 지움 (준비가 끝나면 취소 없음). ④ `AfterSiege`는 이기든 지든 기록 · 알림을 지운다 | | [content/territory-v2.md](content/territory-v2.md) 2.3 |
| R-114 | **영수증 검증기 뼈대** (economy.md 4장, R-64를 넓힘): 결제 행동의 영수증은 서버의 `IReceiptVerifier.Verify(상품, 영수증)`가 판정 (`ReceiptVerdict`: Valid · Reason · TransactionId). `ReceiptCheck`는 빈 영수증 → empty, 검증 실패 → 검증기 까닭, 통과해도 **같은 거래 id**(없으면 영수증 문자열)를 이미 썼으면 used로 거절. 설정 `Game:ReceiptVerifier`: fake(기본, "fake:"만) · off(모두 거절) · googlePlay(자리, 지금은 notConfigured로 거절) · 모르는 값은 서버 시작 오류. ReceiptVerifier가 없고 `AllowFakeReceipts=false`면 off | | [content/economy.md](content/economy.md) 4장, [../impl/deploy-cloudrun.md](../impl/deploy-cloudrun.md) 7장 |
| R-115 | **깃발 추가 파견** (territory-v2.md 2장, R-109를 넓힘, 2026-11-16 사용자): 꽂기 요청에 `FlagKey`가 있으면 새로 꽂지 않고 그 깃발에 장수를 더 보낸다 (`TerritoryFlags.Reinforce`, 서버 · 가짜 서버 같은 꽂기 길). 위치는 보지 않는다. 깃발이 없으면 `noFlag`, 남의 깃발이면 `notMine`, 공격받는 중(공성전 기록)이면 `underSiege`, 장수 검사는 꽂기와 같다 (없음 · 출전 불가 · 다른 깃발에 있음 → `generalBusy` · 기본 편성 군단 없음). 되면 장수 = 원래 + 새 장수, 수비 = 모두의 군단 스냅샷 (판 + 1), 꽂은 때 · 수입 기록은 그대로. 추가 파견 뒤 원래 장수 회수(R-109) = 장수 바꾸기 | | [content/territory-v2.md](content/territory-v2.md) 2장 |
| R-116 | **Google Play 영수증 실제 검증 · 결제 기록** (economy.md 4장, R-114를 넓힘): ① `GooglePlayReceiptVerifier` (설정 googlePlay + 패키지 + 서비스 계정 키, 없으면 notConfigured): 영수증에서 구매 토큰(그대로 · `purchaseToken` · Unity IAP Payload)을 꺼내 `purchases.products.get` → purchaseState 0 · 소모 안 함만 통과 (1 → rejected, 2 → pending, 소모함 → used, 400/404/410 → rejected, 그 밖 · 예외 → unavailable), 테스트 구매(purchaseType 0)는 AllowTestPurchases일 때만. 거래 id = orderId, 없으면 "gp:"+토큰. ② 서버 `ReceiptCheck`는 쓴 거래를 **저장소**에서 확인하고(같은 묶음 안 두 번도 거절) 통과한 것은 Pending에만 모은다 → 세이브 저장이 성공한 뒤에만 `RecordReceipts`(계정 · 상품 · 영수증 · 시각) → 행동이 거절되면 영수증이 타지 않고, 서버를 다시 띄워도 used. ③ 기록 뒤 `IReceiptSettler.Settle`: 영구 상품(`ProductDef.Permanent` = 광고 영구 제거 · 치장)은 acknowledge, 나머지는 consume. 실패해도 지급은 그대로 (서버 기록). ④ 알리기에 성공하면 기록에 `Settled`를 적는다. 못 알린 결제는 그 계정이 **세이브를 받을 때** (`GET /save`) 다시 알린다 (`SettlePending`) — 결제 뒤 3일까지만 (구글은 그 뒤 환불), 알릴 것이 없는 검증기(가짜 · 끔)는 저장소도 읽지 않는다 (2026-12-08) | | [content/economy.md](content/economy.md) 4장, [../impl/deploy-cloudrun.md](../impl/deploy-cloudrun.md) 7장 |
| R-117 | **결제 복원** (economy.md 4장): 행동 `store.restore`(ProductId, Receipt). 규칙: 상점에 있는 **영구 상품**(`ProductDef.Permanent`: adFreeDays 0 · kind cosmetic)만, 광고 영구 제거는 AdFreeForever = true, 치장은 없으면 얻기(중복 엽전 없음), 이미 있으면 바꾸지 않고 성공. 소모성 · 기간제 · 영수증 없음은 거절. 서버 검사: 스토어에 다시 확인(R-114 · R-116) → 거래가 이 계정에 반영된 것이면 그대로 통과, 다른 계정이면 `otherAccount` 거절, 처음 보는 거래면 기록(Pending → 세이브 저장 뒤 RecordReceipts, 영구라 acknowledge) | | [content/economy.md](content/economy.md) 4장 |
| R-118 | **버전 확인 · 점검 안내** (server.md): `GET /v1/status`(인증 없음) = 설정 + 관리자 값 (버전은 관리자 칸이 있으면 그것, 점검은 관리자 값이 있으면 통째). 기기 판정 `AppStatus.Evaluate`: 앱 < MinVersion → UpdateRequired, 아니고 앱 < LatestVersion → UpdateAvailable, 점검 On이고 (끝 시각 0 또는 지금 < 끝) → Maintenance (문구 키 없으면 `ui.status.maintenance`). 버전은 점으로 나눈 숫자 비교 (모자란 자리 0, `-` 뒤 꼬리 무시), 읽을 수 없으면 검사 안 함. 응답이 없으면 모두 false (그대로 시작) | | [../impl/server.md](../impl/server.md) |
| R-119 | **푸시 알림 서버 쪽** (territory-v2.md 2.4): 종류 attacked · allyHelp · incomeFull. ① 공성전 준비 시작(StartSiege가 수비자 알림 우편을 새로 보낼 때, R-113) → 깃발 주인에게 attacked, 주인 연합원(주인 · 공격자 빼고)에게 allyHelp. ② `PushRules.IncomeFullDue`: 깃발이고, 지금 − 받은 시각 ≥ incomeCapHours, 아직 알리지 않음(알린 시각 ≤ 받은 시각) → 주인별 한 통(깃발 수), 알린 시각을 적음. ③ 받는 사람 설정(`PushSettings`, 처음 모두 켬)에서 끈 종류는 보내지 않음. 기기 토큰은 계정당 5개(오래된 것부터 지움), 무효 토큰은 보낼 때 지움. 글은 테마 문자열 push.{종류}.title · body. 보내기 `IPushSender` off(기본) · fake · fcm | | [content/territory-v2.md](content/territory-v2.md) 2.4, [../impl/deploy-cloudrun.md](../impl/deploy-cloudrun.md) 8장 |
| R-120 | **내 용병이 고용된 전투 녹화** (replay.md 5.1): 서버가 고용이 든 전투를 검증할 때 고용 결과가 있으면 녹화(`ReplayService.Capture` — 출진 설정 · 명령 · 지문)를 떠서 저장, 볼 수 있는 계정 = 고용된 등록의 주인들 + 고용한 사람. 그 등록들의 `HireRecent.ReplayId`에 녹화 id. `GET /hire/replays/{id}`는 볼 수 있는 계정만 (아니면 404), 받은 녹화는 기기 녹화 검사(`ReplayService.Check`)를 통과. 게임마다 500개, 오래된 것부터 지움, 계정 삭제 때 그 계정을 보는 사람에서 빼고 아무도 없으면 지움. `HireBook.HiredBattles` = 내 등록들의 최근 전투를 늦은 것부터 | | [content/replay.md](content/replay.md) 5.1 |
| R-121 | **기간 배너** (generals.md 5장): 배너 `startsAt` · `endsAt`(unix 초, 선택). 열림 = (시작 없음 또는 지금 ≥ 시작) 그리고 (끝 없음 또는 지금 < 끝). 기간 배너(둘 중 하나라도 있음)는 모집 · 무료 모집 행동의 시각이 열린 때여야 하고 시각 0이면 거절(`closed`), 상시 배너는 시각을 보지 않는다. 열린 배너 목록 = 상시(데이터 순) 다음 기간 배너(끝나는 순). 남은 날 = ⌈(끝 − 지금) ÷ 86400⌉. 데이터 검사: 음수 · 끝 ≤ 시작이면 오류 | | [content/generals.md](content/generals.md) 5장 |
| R-122 | **운영 켜고 끄기 — 모집 배너** (generals.md 5장): `ContentToggles`(종류 · id · Off · 기간 덮어쓰기 null = 데이터 그대로). 배너 열림 = 꺼지지 않았고 (덮어쓴 기간 또는 데이터 기간 안). 끈 배너는 상시라도 모집 · 무료 모집 `closed`(시각 없어도), 기간 덮어쓰기가 있으면 그 기간으로 R-121 판정 · 남은 날. 행동 처리기는 `PlayerActionRunner.Toggles`(서버 = 저장소 값, 기기 = 받아 둔 값, 없으면 데이터 그대로). 관리자 저장은 배너 종류를 통째로 바꾸고 모르는 id · 데이터 그대로인 줄은 적지 않는다 | | [content/generals.md](content/generals.md) 5장 |
| R-123 | **운영 켜고 끄기 — 상점 상품 표출** (economy.md 0.2): 종류 `product`, id = 결제 상품 id 또는 엽전 · 금괴 치장 id. 보임 = 관리자 값이 있으면 Off가 아님, 없으면 데이터 기본값 (`defaultOff` = 기본 끔, 새로 등록하는 상품). 결제 상품: 가격이 있고 보이면 상점 목록 · 구매(`store.purchase`), 아니면 목록에서 빠지고 구매 거절. 이미 산 영구 상품 복원(`store.restore`)은 꺼도 된다. 엽전 · 금괴 치장: 보이면 상점 · 꾸미기에서 판매, 끄면 구매(`cosmetic.buy`) 거절이고 안 가진 판매 전용 치장(플레이 경로 없음)은 꾸미기에서도 숨김. 행동 처리기는 R-122와 같은 `Toggles`. 관리자 저장은 상품 종류를 통째로 바꾸고 데이터 기본값과 같은 줄 · 모르는 id는 적지 않는다 | | [content/economy.md](content/economy.md) 0.2 |
| R-124 | **결제 검증 덮어쓰기 (관리자, 개발 중)**: 저장소에 게임별 덮어쓰기 null(서버 설정 그대로) · off · fake. 서버 설정 `Game:AllowAdminReceiptOverride`가 true일 때만 쓰인다 — false(출시)면 무시하고 관리자 API는 422 `notAllowed`. 구매 · 복원 검사는 요청마다 덮어쓰기 → 없으면 서버 설정 검증기로. fake = "fake:" 영수증 통과, off = 모두 거절, googlePlay는 덮어쓰기 값이 아님(422 `badValue`). 바꾸기는 관리자 등급만(서브 관리자 403). 스토어 확인 처리(acknowledge · consume)는 서버 설정이 googlePlay이고 덮어쓰기가 없을 때만 | | [../impl/deploy-cloudrun.md](../impl/deploy-cloudrun.md) 7.1 |
| R-125 | **샘플전투2 — 병사 단위 전투 (시험 중)**: 병사마다 위치 · 체력, `engageRange` 안 가장 가까운 적에게 몰려가 가장자리 사이 `attackReach` 안이면 친다 (피해 1, 쿨다운 `attackSeconds` + 시드 난수 흔들림). 겹친 이웃(편 상관없이)과 겹친 만큼 절반씩 밀려나 섞이지 않는다. 전진 군단은 적 장수 쪽으로, 맞붙은 비율만큼 느려진다. 장수 체력 0(사로잡음) · 전멸이면 패배, 시간 끝은 남은 병사 많은 쪽. id 순서 계산 · 한꺼번에 반영, 같은 시드 = 같은 결과. 기대: 쐐기는 얇은 일자를 두툼보다 빨리 뚫어 적장에 닿고, V자는 일자보다 두툼을 더 많이 잡는다 | | [content/battle-crowd.md](content/battle-crowd.md) |
| R-126 | **샘플전투2 조작 · 돌격 · 부딪침**: 편마다 부대 1 또는 3 (좌 · 중 · 우, 중군 = 총대장, 총대장 사로잡으면 승패, 다른 장수를 잃은 부대는 제자리). 부대 명령 제자리 · 이동(도착하면 제자리) · 공격(대상 부대 병사 가운데로). 적 전진 AI = 1초마다 가장 가까운 우리 부대 공격. 공격 명령으로 대열 가장자리 사이 `chargeRange` 안 → 맞붙기 전까지 돌격(빨라짐), 10% 맞붙으면 끝. 빠르게 달려와 처음 친 한 방 = 피해 +`impactDamage` · 상대 `impactPush` 밀침 | | [content/battle-crowd.md](content/battle-crowd.md) 3.5 |
| R-127 | **샘플전투2 병종 · 상성**: 부대마다 병종 (troopTypes.json). 피해 = hitDamage × (1 + (공격 − 방어) × statPpPerPoint% + 상성% troopCounters.json), 1 이상. 빠르기 = speed ÷ baseSpeedStat 배. 창은 (attackRange − 1) × polearmReach 더 닿음. 궁병은 맞붙지 않았으면 사거리(attackRange × rangeScale) 안 가장 가까운 적에게 shootSeconds마다 화살 (arrowSpeed, 닿는 틱에 살아 있으면 arrowHitChance로 피해 × arrowDamageScale), 공격 명령이면 사거리 80%에서 멈춤. 기병은 반지름 mountedRadius · 부딪침 mountedImpact배, 창병에게 달려들면 받아치기 (기병이 braceDamage배 피해 · 튕김). 기대: 기병은 궁병을 창병보다 많이 잡고 창병에게 더 많이 잃는다, 궁병은 맞붙기 전에 체력 10% 넘게 깎는다 | | [content/battle-crowd.md](content/battle-crowd.md) 3.6 |
| R-128 | **샘플전투2 사기 · 퇴각**: 부대 사기 moraleStart. 쓰러질 때마다 moraleDeathTotal ÷ 처음 병사 수, 옆 · 뒤에서 맞는 동안 초당 flankDrain · rearDrain (옆 · 뒤 = 부대 가운데 기준 방향 · 부대 앞 내적 frontDot · rearDot), 최근 encircleSeconds 안에 앞 아닌 두 방향 이상이면 포위 초당 encircleDrain, 장수 잃음 generalLostMorale, 같은 편 무너짐 allyRoutedMorale, calmSeconds 맞지 않으면 초당 moraleRegen. 옆 · 뒤 피해 +flankPp · +rearPp. waverAt 이하 흔들림 (걸음 × waverSpeed, 칠 간격 × waverAttack), routAt 이하 무너짐 (명령 못 받음 · 자기 쪽 가장자리로 fleeSpeed 도망 · 치지 않음 · 가장자리에서 빠짐). 한 편이 모두 무너지면 routEndSeconds 뒤 끝 (routed). 기대: V자로 감싼 두툼은 일자로 미는 것보다 빨리 무너진다, 무너진 부대는 자기 쪽으로 간다 | | [content/battle-crowd.md](content/battle-crowd.md) 3.7 |
| R-129 | **샘플전투2 명령 예약 (경유 지점)**: 이동 명령에 append면 지금 이동 중일 때 경유 지점으로 붙인다 (부대마다 최대 6, 이동 중이 아니면 바로 그 지점으로 이동). 목표에 닿으면 다음 경유 지점으로, 없으면 제자리. 정지 · 공격 · 새 이동(append 아님)은 경유 지점을 비운다 | | [content/battle-crowd.md](content/battle-crowd.md) 3.8 |
| R-130 | **샘플전투2 스킬 (기본 다섯)**: skills.json의 warCry · rally · holdTheLine · forcedMarch · arrowRain을 부대가 쓴다 (횟수 usesPerBattle, 화살비는 궁병 부대만, 스킬 사이 skillGapSeconds, 장수 잃음 · 무너짐이면 못 씀). 함성 = 공격 +pp%p · 쓸 때 skillContactRange 안 적 부대 사기 −amount, 고무 = allyRadius 안 같은 편 사기 +amount, 철벽 = 맞는 피해 −defensePp%p · 사기 깎임 × (1 + moraleLossPct%), 강행군 = 걸음 +movePct% · 끝에 사기 endMorale, 화살비 = 사거리 안 지점 · telegraphSec 뒤 radius 안 모든 병사에게 arrowRainVolleys번 (arrowRainChance). 적 AI: 사기 40 이하 고무 · 맞붙으면 함성 · 맞붙어 사기 60 이하 철벽 | | [content/battle-crowd.md](content/battle-crowd.md) 3.9 |
| R-131 | **샘플전투2 3×3 배치 (테스트 탭)**: 편마다 부대 0~9를 줄(앞 · 중 · 뒤) · 칸(좌 · 중 · 우)에. 칸 → x = 전장 가운데 + (칸 − 1) × gridColPitch (보는 쪽 기준), 줄 → 편 앞 자리에서 자기 쪽으로 줄 × gridRowPitch. 병사 수 1 ~ gridMaxCount (기본 gridDefaultCount). 총대장은 표시한 첫 부대, 없으면 줄 · 칸 순 첫 부대 | | [content/battle-crowd.md](content/battle-crowd.md) 3.10 |
| R-132 | **샘플전투2 조작 명령**: 위임 = 적 AI와 같은 규칙 (10틱마다 대상 없으면 가장 가까운 적 부대 공격 · AI 스킬, 궁병 화살비 포함), 다른 이동 명령이면 꺼짐. 진군 = x 그대로 적 쪽 끝으로 (돌격 거리 안이면 돌격, 궁병은 가장 가까운 적이 사거리 80% 안이면 멈춤), 끝에 닿으면 대기. 근접 공격 = 가장 가까운 적 부대 공격 + 궁병도 쏘지 않고 붙음. 후퇴 = 자기 쪽 끝 retreatMargin 안쪽까지 전진 걸음 × retreatSpeed, 대열은 그대로, 후퇴 중엔 SideOf 앞뒤를 뒤집음 (앞에서 맞아도 뒤), 병사는 닿은 적만 침, 도착하면 대기. 경로 = 점들 차례로 (MaxPathPoints 16까지), 끝 대상이 있으면 도착 뒤 공격 | | [content/battle-crowd.md](content/battle-crowd.md) 3.11 |
| R-133 | **샘플전투2 지형 1단계**: 맵 1칸 = 전장 칸 2.5 (24 × 40 → 60 × 100, R-135부터 mapFieldWidth ÷ 맵 폭), 맵 위 줄 = 적 쪽. 배치는 spawns (teamA 우리 · teamB 적)를 가운데 줄로. 병사 · 부대 걸음 × 1 ÷ 선 칸 이동 비용 (terrainRules). 못 가는 칸에는 병사가 들어가지 않음 (한 축 미끄러짐 · 제자리), 부대는 곧은 길이 막히면 맵 칸 가장 싼 길 (8방향, 대각선 ×1.4, 모서리 끼기 금지, 같으면 칸 번호 작은 것). 이동 목표가 못 가는 칸이면 가장 가까운 칸. 피해 %p += 치는 병사가 선 지형의 terrainCombat (태그 합) | | [content/battle-crowd.md](content/battle-crowd.md) 3.12 |
| R-134 | **샘플전투2 막는 소품**: crowd.json obstacles의 지형 칸마다 perCell개 (소수 부분 = 해시 확률로 하나 더), 자리 · 크기(× 0.75 ~ 1.25)는 칸 번호 해시 (결정적). 병사 다음 위치가 소품 반지름 + 병사 반지름 안이면 밖으로 (2회, 정면이면 옆으로 비킴), 그래도 안이면 제자리. 평지 맵엔 없음. 제자리 부대 병사: 자리(소품 안이면 테두리 밖)에서 0.2칸 안이면 멈춤, 멈춘 곳에서 0.8칸 넘게 밀리기 전엔 그대로, 15틱 동안 0.02칸 넘게 가까워지지 못하면 그 자리에서 멈춤 | | [content/battle-crowd.md](content/battle-crowd.md) 3.13 |
| R-135 | **샘플전투2 맵 48 × 80**: 맵 1칸 = mapFieldWidth ÷ 맵 폭 (24칸 → 2.5, 48칸 → 1.25, 전장 60 × 100). 맵 높이 층 heights(0 ~ 9)가 있으면 높이 = 값 ÷ 3 단, 없으면 지형 규칙 height. 막는 소품 수 = perCell × 칸 넓이 ÷ 6.25 (2.5 × 2.5 넓이 기준). 길 찾기 = 다익스트라 + 이진 힙 (같은 거리면 칸 번호 작은 것). 샘플전투2 맵 7개 모두: 데이터 검사 통과, 양쪽 시작 자리가 보병 · 기병 · 궁병에게 열려 있고 서로 길이 있음 | | [content/battle-crowd.md](content/battle-crowd.md) 3.14 |
| R-136 | **샘플전투2 행군 대열**: 자동 행군이 켜져 있고 움직이는 명령이며 (돌아가는 길이 있거나 가운데가 marchTerrains 위) 적이 돌격 거리 + marchReformRange 밖이면 행군. 병사 k(살아 있는 병사 id 순) → 줄 k ÷ marchWidth, 칸 k % marchWidth, 자취 위 (줄 + 1) × 간격 × 1.3 뒤 + 자취 직각으로 칸 벌림 (못 가는 땅이면 자취 위). 끄기: 멈춤 · 적 가까움이면 바로, 아니면 marchOffTicks 동안 조건 아님 → 진형 자리 다시 나눔. 자리까지 막힌 병사는 자취의 가까운 점에서 머리 쪽 6점 안, 곧게 갈 수 있는 가장 앞 점으로. 장수의 나무 · 바위 몸집 = 병사 반지름. 협곡 끝까지 150명 이동 → 도착 뒤 95% 이상이 부대 가운데 15칸 안 | | [content/battle-crowd.md](content/battle-crowd.md) 3.15 |
| R-137 | **샘플전투2 지름길 지도 · 행군 이동**: 자리까지 곧은 길이 막힌 병사 → 부대 가운데 칸까지의 다익스트라 거리 지도(부대 칸이 바뀌거나 flowRefreshTicks마다)에서 거리가 줄어드는 이웃 칸(같으면 칸 번호 작은 것), 두 칸 앞이 곧게 보이면 두 칸 앞. 행군은 OrderMove(march = true)일 때 그 이동만 (AutoMarch 기본 끔), 시작할 때 자취 새로 · 줄 순서 = 목표에 가까운 병사부터. 협곡 끝까지 150명: 진형 · 행군 모두 도착 뒤 90% 이상 모임. 행군으로 올라갔다 되돌아오면 예전 꼭대기보다 1칸 넘게 올라가는 병사 없음 | | [content/battle-crowd.md](content/battle-crowd.md) 3.15 |
| R-138 | **샘플전투2 장수 성향 · 병종 적성**: 장수 자리 front = 대열 앞끝 + generalFront, back = 뒤끝 − generalBack, rear = 뒤끝 − generalRear. 체력 = generalHp × 무력 ÷ generalHpMight (반올림). 무력 ≥ generalFightMight면 직접 싸움 (+ (무력 − 50) × generalMightPp %p). 장수 받는 피해 = 피해 × clamp(100 − (무력 − 30) × generalGuardPerMight ÷ 100, generalGuardMinPct, 100)% (1 이상). 체력 × 100 ≤ 최대 × generalEscapeHpPct면 물러남 (자기 쪽 끝 0.5칸 안이면 빠져나감 = FledTick), 총대장이 빠져나가면 끝 까닭 generalFled. 적성 %p (aptitudePp[등급], 등급 = 병종 → * → B) 치는 쪽 + · 맞는 쪽 − (근접 · 화살) | | [content/battle-crowd.md](content/battle-crowd.md) 3.16 |
| R-139 | **샘플전투2 장수 호위 · 공수 교대**: 선봉 장수 체력 × 100 ≤ 최대 × generalPullBackHpPct면 자리 = max(대열 뒤끝 − generalBack, 앞끝 − 간격 × generalPullBackRows). 장수 이번 틱 피해 × generalGuardSharePct ÷ 100을 generalGuardRange 안 자기 병사가 generalGuardMin명 이상이면 가까운 순(같으면 id) 최대 3명에게 나눔 (나머지는 앞 병사부터 1씩). 도망 = 체력 ≤ generalEscapeHpPct% 또는 (흔들림 · 무너짐이고 ≤ generalEscapeWaverHpPct%). 뒤집힌 맵: 행 ↔ 아래에서 줄 = 같은 수, 우리 배치 = 맵 teamB 자리 | | [content/battle-crowd.md](content/battle-crowd.md) 3.17 |
| R-140 | **샘플전투2 공성 1단계**: gate 칸 4방향 덩어리 = 성문 (체력 gateHp), 지키는 편 = 배치 자리가 성문 가운데에 더 가까운 편. 체력 > 0이면 성문 칸은 모두에게 막힘 (부대 가운데도 들어가지 않음). 성을 치는 편 근접 병사가 성문 칸 가운데까지 거리 ≤ 반지름 + 칸 × 3/4 + attackReach면 쿨다운마다 − gateHitDamage (장수 × 2), 0이면 열림 (칸 열고 길 지도 새로). 성을 치는 편 길 찾기는 닫힌 성문 칸을 비용 × gatePlanCost로 지나감. 공성 시험 맵: 부서지기 전 성 안 공격 병사 0, 부서진 뒤 들어감 | | [content/battle-crowd.md](content/battle-crowd.md) 3.18 |
| R-141 | **샘플전투2 진형 11개**: single 1줄 · echelonL/R 2줄 × (y + x × ±0.5) · split 4줄 덩이 둘 ± (덩이 폭 ÷ 2 + 덩이 폭 × 0.3) · circle 정수 격자에서 반지름 r(점 수 ≥ 병사 수인 가장 작은 r) 안 점을 거리 큰 순 (같으면 x, y) · loose 간격 × 1.8 3줄 · column 폭 4. 모든 진형: 자리 수 = 병사 수, 무게중심 (0, 0), 자리끼리 간격 × 0.67 이상. 화살 맞을 확률 × formationArrowHitPct[맞는 진형] %, 포위 사기 × formationEncircleDrainPct %, 부대 걸음 × formationSpeedPct %, 피해 %p += formationCounterPp["공격>맞는"] | | [content/battle-crowd.md](content/battle-crowd.md) 3.19 |
| R-142 | **샘플전투2 성벽 위 · 장수 자리 · 부상**: 칸 a ↔ b 바로 오감 = 같은 지형 또는 서로의 connects(비면 모두)가 허락 (wallTop.connects = [stairs] → 땅 ↔ 성벽 위 불가, 계단 ↔ 성벽 위 가능; 걸음 · Clear · 다익스트라 · NextCell 모두). 땅에 선 병사의 성벽 위 자리 → 가장 가까운 이어진 칸 (같으면 칸 번호 작은 것). 장수 자리 = 부상 ? 대열 뒤 generalRear : 물러남 ? max(대열 뒤 − generalBack, 앞줄 − 간격 × generalPullBackRows) : 만남(적 부대 가운데가 chargeRange + marchReformRange 안) ? 성향 자리 : 대열 뒤 − generalBack. 원진 = 모두 (0, 0), 종대 = 성향 자리도 대열 뒤 − generalBack. 행군 장수 = 대열 가운데. 물러남 · 부상 장수는 반지름 + 기병 반지름 + 손 닿는 거리 안 적만 치고 자리로 걸음. 부상 = 흔들림 · 무너짐 아님 + 체력 ≤ generalEscapeHpPct%, 도망 = 흔들림 · 무너짐 + 체력 ≤ generalEscapeWaverHpPct%. SetFormation은 그 부대 병사 멈춤을 풂, 멈춘 병사는 목표가 UnsettleDistance 넘게 옮겨지면 풀림 | | [content/battle-crowd.md](content/battle-crowd.md) 3.20 |
| R-143 | **샘플전투2 높이 효과**: 높이 = 맵 heights ÷ 3, d = clamp(치는 자리 높이 − 맞는 자리 높이, ±heightMaxLevels). 근접 피해 %p += d × heightMeleePpPerLevel. 궁병은 기본 사거리 × (1 + heightMaxLevels × heightRangePctPerLevel%) 안에서 가장 가까운 적을 찾고, 그 적까지 거리가 기본 × (1 + max(0, d) × heightRangePctPerLevel%) 안이면 쏨. 화살 맞을 확률 × max(0, 100 + d × heightArrowHitPctPerLevel)%. 걸음 (병사 · 부대 가운데): 걸음 방향 한 칸(CellSize) 앞 높이 − 지금 높이 = s, s > 0이면 × (100 − s × uphillSlowPctPerLevel)%, s < 0이면 × (100 + \|s\| × downhillFastPctPerLevel)%, slopeMinPct ~ slopeMaxPct. 공격 쪽(SiegeDefender ≠ 편) 병사: 자리가 connects 지형(성벽 위)이고 그 병사가 그 지형 위가 아니면 → 가장 가까운 connects 없는 갈 수 있는 칸 (같으면 칸 번호 작은 것), 걸음은 connects 없는 칸 → connects 칸 불가, 길 찾기(openGates)는 connects 칸을 막힘으로 | | [content/battle-crowd.md](content/battle-crowd.md) 3.21 |
| R-144 | **샘플전투2 장수 자리 · 회복**: 진형 자리 = Slots(n + 1)에서 장수 설 곳(맹장 (0, 앞줄) · 지장 · 종대 (0, (앞줄 + 뒷줄) ÷ 2) · 원진 (0, 0))에 가장 가까운 자리를 거리 ≤ 간격 × 0.75면 비움 (같으면 번호 작은 것; 책사는 원진 · 종대일 때만). 장수 자리: 맹장 만나기 전 = 빈자리 (없으면 (0, 앞줄 − 간격 ÷ 2)), 만난 뒤 = (0, 앞줄 + generalFront); 지장 = 빈자리 (없으면 대열 가운데); 책사 = (0, 뒷줄 − generalRear); 원진 모두 = 빈자리 또는 (0, 0), 종대 = 빈자리 또는 가운데. 도망 = 무너짐 또는 체력 ≤ generalEscapeHpPct%, 부상 = 체력 ≤ generalWoundedHpPct%. 맹장 물러남 = 체력 ≤ generalPullBackHpPct%; 물러난 동안 마지막으로 맞은 틱에서 generalRegenCalmSeconds 지나면 틱마다 최대 체력 × generalRegenPctPerSec% × 틱초 누적 회복, ≥ generalReturnHpPct%면 선두로. 지장(front가 아닌 무력 ≥ generalFightMight 장수): 쿨다운 0일 때 generalRoamRange 안 가장 가까운 적 중 자리에서 generalRoamRange 안인 적만. 스킬 간격 틱 = round(skillGapTicks × clamp(100 − (지력 − 50) × skillGapIntellectPct, skillGapMinPct, skillGapMaxPct) ÷ 100) | | [content/battle-crowd.md](content/battle-crowd.md) 3.22 |
| R-145 | **샘플전투2 공성 명령**: 공성 중 = 성문 ≥ 1 이고 BreachTick < 0. 명령 목록 = 지키는 쪽 (궁병 [wall] · 기병 [brace] · 그 밖 [brace, wall]) / 치는 쪽 (궁병 [shootWall] · 기병 [waitBreach] · 그 밖 [bash, ladder, ram]). 성문 한 방 = gateHitDamage × (장수 2) × 충차배수 × (100 − 막기%) ÷ 100, 1 미만은 Carry에 누적. 막기% = min(gateBraceMaxPct, Σ(성문 + 안쪽 × 1.5칸 둘레 gateBraceRange 안 지키는 병사 gateBraceWeight[병종], 없으면 1) × gateBracePctPerWeight). 충차배수 = 충차 명령이고 성문 gateBraceRange 안 그 부대 병사 ≥ ramCrew면 gateRamMult. 성문이 처음 0 → BreachTick, 모든 공성 명령 지움 (성벽 궁병은 자리 유지), 치는 쪽 부대 OrderAttack(가장 가까운 적). 성벽 자리: 부대 가운데까지 거리 지도에서 닿는 connects 칸을 가장 가까운 적 부대 무게중심 거리 순(같으면 칸 번호), 살아 있는 병사 id 순으로 칸마다 wallPerCell명. 사다리: wall 칸 중 4방향 이웃(발)이 치는 쪽 거리 지도에서 닿고 맞은편이 wallTop, 모든 성문에서 ladderMinGateCells × 칸 넘게 떨어진 것 중 발이 부대 가운데에 가장 가까운 것. 오르기 시작 = 발에서 ladderReach 안 · FreeTick 지남, ladderClimbSeconds 뒤 꼭대기; 꼭대기 ladderGuardRange 안 적 n명이면 min(ladderPushMaxPct, n × ladderPushPct)% 확률로 떨어짐 (최대 체력 × ladderFallDamagePct% 피해). 돌: 성벽 위 지키는 쪽 비궁병, 쿨다운 0 · 맞붙은 적 없음, stoneRange 안 가장 가까운 적이 1단 이상 낮으면, 0.5초 뒤 stoneHitChance로 stoneDamage, 쿨다운 stoneSeconds. 장수 (R-144 고침): 물러남 = 성향과 관계없이 체력 × 100 ≤ 최대 × generalPullBackHpPct (책사 자리는 대열 뒤 그대로), 회복 · 복귀는 R-144대로; 장수 퇴로 = 무너짐 또는 체력 ≤ max(1, 최대 × generalEscapeHpPct ÷ 100), 무너지지 않았으면 그 부대 OrderRetreat; 부상 상태 없음. 공성 명령이 있는 동안 장수 자리는 성향 자리 대신 만나기 전 자리. 근접 상대: 성문이 있는 맵에서 Clear(병사 → 적)가 아니면 맞붙지 않음. 화살 · 돌 맞은 쪽: 쏜 자리가 connects 칸이면 앞(0). 충차 지붕: 공성 중, 충차 명령 부대 · RamManned인 닫힌 성문 gateBraceRange 안 병사는 맞을 확률 × (100 − ramCoverPct) ÷ 100 | | [content/battle-crowd.md](content/battle-crowd.md) 3.23 |
| R-146 | **샘플전투2 부대 시작 행동**: CrowdUnitSpec.Behavior (hold 기본 · advance · delegate). 전투를 만든 뒤 delegate → Delegated = true, advance → OrderAdvance. 적 부대는 EnemyAdvance이거나 Delegated면 AI가 지휘 (예전: EnemyAdvance만). 시험 탭은 EnemyAdvance = false, 시작 배속 1 · 2 · 4 | | [content/battle-crowd.md](content/battle-crowd.md) 3.24 |
| R-147 | **샘플전투2 부대 퇴각 · 장수 피해**: 장수 살아 있고 퇴로 아님 · 부대 지휘 중이고 살아 있는 병사 × 100 ≤ 처음 × armyRetreatTroopPct → OrderRetreat + 장수 퇴로. 그 밖에 무너짐 또는 장수 체력 ≤ max(1, 최대 × generalEscapeHpPct ÷ 100) → 장수 퇴로만. 장수 받는 피해 % = max(generalGuardMinPct, 100 − (무력 − 30) × generalGuardPerMight ÷ 100). 지장(front · rear 아닌) 자리 = 비워 둔 자리가 있으면 그 자리 (대열 깊이 > 간격 × 2.5이고 가장 가까운 자리가 간격 × 0.75 안), 없으면 (0, 뒷줄 − generalBack) | | [content/battle-crowd.md](content/battle-crowd.md) 3.25 |
| R-148 | **샘플전투2 사기 약화 · 이탈 · 퇴각**: 약화 %p = 사기 ≥ moraleLowAt → 0, waverAt ≤ 사기 < moraleLowAt → moraleLowPct × (moraleLowAt − 사기) ÷ (moraleLowAt − waverAt), 사기 < waverAt → moraleLowPct + (moraleWaverPct − moraleLowPct) × (waverAt − max(0, 사기)) ÷ waverAt. 근접 · 화살 피해 %p += −약화(친 부대) + 약화(맞는 부대). 이탈: Tick % round(desertSeconds ÷ 틱) == 0일 때 흔들리는(사기 ≤ waverAt) 퇴각 아닌 부대마다 n = max(1, round(남은 병사 × (desertMinPct + (desertMaxPct − desertMinPct) × clamp((waverAt − 사기) ÷ waverAt, 0, 1)) ÷ 100))명, 후보 = 살아 있고 장수 아니고 이탈 아니고 마지막 공격이 attackTicks × 2 넘게 전, (자리 − 부대 가운데)·앞 방향이 작은 순 (같으면 id). 퇴각 = 남아 싸우는 병사(이탈 빼고) × 100 ≤ 처음 × armyRetreatTroopPct (사기 routAt 없음). 물러난 장수 자리 = (0, 뒷줄 − generalBack), 책사는 (0, 뒷줄 − generalRear) | | [content/battle-crowd.md](content/battle-crowd.md) 3.26 |
| R-149 | **병사 겉모습 세트** (겉모습만, 전투 계산 · 해시 무관): 갑옷 세트 하나가 병사 전체 색을 정함 — look = body 몸 · legs 다리 · hat 투구 · shield 방패 · trim 장식 · cape 망토 · plume 깃 (`cosmetics.json`). 차림 차례 = 병종 기본 차림 → 세트 look → 말 색 → 개발용 고르기 (`SoldierLook`). 세트의 투구 · 방패 · 갑옷은 병종 것보다 등급이 높을 때만 바뀌고 방패는 방패 든 병종만. 부품 번호 · 모양 검사는 R-150 | | [content/cosmetics.md](content/cosmetics.md) 11 · 12장 |
| R-150 | **겉모습 부품 데이터** (겉모습만, 전투 계산 무관): 부품 번호 = 부위 글자(H 투구 · A 갑옷 · C 등 · S 칼·도끼 · P 창 · B 활 · D 방패 · M 말 갖춤) + 두세 자리 숫자, 겹치지 않음. 도형 1 ~ 24개, 모양 box · sphere · cylinder · capsule · cone · dome, 자리는 부위에 맞게 (H = head, A = chest · waist · back · feet, C = back · chest, S · P = rightHand, B · D = leftHand, M = 말 자리), 색 자리는 정한 목록, pos ±0.6 · size 0 ~ 0.8 · rot ±360. 무기 묶음 L: 오른손 S · P, 왼손 B · D, 등 C. 병종 · 장수 기본 차림 · 세트 look의 번호는 있는 부품 · 맞는 부위. 차림 = 기본 차림 → 세트 (투구 · 방패 · 갑옷은 등급이 높을 때만, 등은 비었을 때만, 방패는 방패 든 병종만) → 말 색 → 개발용 고르기 | | [content/look-parts.md](content/look-parts.md) |
| R-151 | **샘플전투2 장수 책략 게이지**: 장수가 지휘하지 못하거나(Leading 아님) 남은 스킬 횟수 합이 0이면 0, 아니면 since = Tick − LastSkillTick, gap = SkillGapTicksFor(부대) → since ≥ gap이면 1, 아니면 since ÷ gap. 1일 때만 간격 조건을 통과 (CanUseSkill과 같음). 처음은 LastSkillTick = −9999라 1 | | [content/battle-crowd.md](content/battle-crowd.md) 3.27 |
| R-152 | **샘플전투2 사기 충만 · 함성 혼란 · 병사 상태 표시**: 격려 morale 효과를 받은 부대마다 InspiredUntil = Tick + round(inspireSeconds ÷ 틱), 돌격 함성 contactMoraleDamage가 닿은 적 부대마다 ConfusedUntil = Tick + round(confuseSeconds ÷ 틱). MoralePenaltyPp = (Tick < ConfusedUntil ? confusePp : 0) − (Tick < InspiredUntil ? inspirePp : 0) + 사기 약화(R-148). 이탈 판정에서 Tick < InspiredUntil 부대는 뺌. MarkOf(병사): 장수 · 쓰러짐 = 없음, 이탈 · 퇴각 = 패닉, Tick < ConfusedUntil 또는 흔들림 = 혼란, 충만, AttackBuffUntil > Tick = 공격, FortifyUntil > Tick = 방어, MarchUntil > Tick = 강행군, 사기 < moraleLowAt = 사기 저하, 아니면 없음 (이 차례) | | [content/battle-crowd.md](content/battle-crowd.md) 3.28 |
| R-153 | **샘플전투2 출격**: 성문이 있으면 지키는 편(SiegeDefender) 부대의 병종은 GatePass = 참 — 닫힌 성문 칸이 막지 않음 (칸 막힘 · 길 찾기 · 부대 가운데 멈춤 모두), 공격 편은 그대로 막힘. 맞붙기의 성문 너머 판정은 원래 병종(Plain) 기준 = 막힘. 지키는 편 공성 명령: 궁병 = 성벽 · 출격, 기병 = 출격, 그 밖 = 문 막기 · 성벽 · 출격. 출격 = 가장 가까운 성문 가운데 − 안쪽 방향 × 칸 7 로 이동. 기병은 wallTop · stairs 칸에 못 들어감. AI 기본 공성 명령: 지키는 편 기병 = 없음 | | [content/battle-crowd.md](content/battle-crowd.md) 3.29 |
| R-154 | **샘플전투2 병종 뼈대 비율**: 평지 · 스킬 없음 · 서로 진군, 장수 = 책사 · 쓰러지지 않음, 12판 (편 번갈아, 시드 101 ~ 112) — 창병 80 vs 기병 100, 기병 80 vs 궁병 100, 궁병 80 vs 창병 100, 기병 90 vs 보병 100, 보병 90 vs 창병 100, 보병 90 vs 궁병 100 모두 적은 쪽 승리 3 ~ 9판. 100 대 100이면 상성 쪽 10판 이상. 병종 조정 troopTuning(공 · 방 · 근접 간격 · 쏘기 간격)은 그 병종 id에만, counterPp가 있으면 troopCounters.json 대신 (방어 "#id" = 그 병종만). 한 방 피해 = 계산 피해 × (100 + 균등 −damageSpreadPct ~ +damageSpreadPct)% (최소 1) | | [content/battle-crowd.md](content/battle-crowd.md) 3.30 |
| R-155 | **샘플전투2 장수 피해 나누기**: 장수가 이번 틱 받은 피해 D (장수 무력 덜 다침 전)에서 S = D × generalGuardSharePct ÷ 100을 떼어, S × 장수가 받는 % (100 − (무력 − 30) × generalGuardPerMight ÷ 100, generalGuardMinPct ~ 100) ÷ 100을 부대의 살아 있는 병사(장수 · 이탈자 빼고) n명에게 몫 ÷ n씩, 나머지는 GuardTurn부터 돌아가며 1씩. 병사가 없으면 나누지 않음. 장수 자리: 쐐기 지장 = (0, 뒷줄 + (앞줄 − 뒷줄) ÷ 3) 근처 빈자리, 공성 명령 성문 부수기 · 충차 · 사다리 = 지휘 자리 | | [content/battle-crowd.md](content/battle-crowd.md) 3.30 |
| R-156 | **샘플전투2 기병 반복 돌격**: 말 탄 부대가 공격 · 진군 명령이고 맞붙음(병사 10% 이상)이 cavalryContactSeconds 이어지면 (상대가 창병이면 안 함) Wheeling = 참, WheelPoint = 가운데 − 앞 방향 × cavalryWithdrawCells, cavalryWithdrawSeconds 동안 걸음 속도로 그리로 가며 병사는 치지 않음. 끝나면 다시 공격 (돌격 · 부딪침) | | [content/battle-crowd.md](content/battle-crowd.md) 3.30 |
| R-157 | **샘플전투2 진형 길이**: 기준 앞줄 F = formationFront명, 일자 줄 수 = min(formationRows, ⌈n ÷ F⌉), 한 줄 = ⌈n ÷ 줄 수⌉ (100 → 2줄 × 50, 250 → 5 × 50, 400 → 5 × 80). 두툼 F ÷ 2 · 2 × rows줄 (100 → 4 × 25, 600 → 10 × 60), 더 두툼 F ÷ 3 · 3 × rows줄 (100 → 7 × 15, 300 → 15 × 20). 쐐기 줄 k = min(2k + 1, (F ÷ 2) 홀수), V자 팔 길이 F ÷ 2 · 두께 min(rows, ⌈팔 인원 ÷ 팔 길이⌉). 3×3 칸 간격 = max(gridColPitch, 최대 폭 + 3), 줄 간격 = max(gridRowPitch, 최대 깊이 + 2), 전장 = 맵 크기 (맵 없는 평지는 지움, 2026-11-29 — 진형 폭 50명짜리 셋은 평원 맵 60에 다 들어가지 않고 가장자리 안으로 밀림). 고침(2026-12-06): 깊은 진형으로 줄 간격이 넓어져 뒷줄(부대 깊이 포함)이 전장 끝 2칸 안을 넘으면 그 편 3×3 전체를 안으로 옮김 (칸 자리도 같이, 매복 지점 부대는 빼고 잼) 병사 수 1 ~ gridMaxCount(1000) | | [content/battle-crowd.md](content/battle-crowd.md) 3.31 |
| R-158 | **샘플전투2 위임 끄기 = 대기**: 위임 중인 부대의 위임을 끄면 그 순간 명령 = 대기 (목표 · 경유 지점 · 공성 명령 지움, R-145 대기와 같음). 직접 명령(진군 · 이동 · 공격 · 예약 …)으로 위임이 꺼질 때는 끈 뒤에 그 명령이 들어가 명령이 남음. 위임이 아니던 부대에 끄기 = 아무것도 안 바뀜 | | 위임 켜 20틱 → AI 명령(대기 아님) → 끄기 → 대기 · 대상 없음, 20틱 뒤에도 대기. 켬 → 끔 → 진군 = 진군. 끔 상태에서 다시 끄기 = 진군 그대로 |
| R-159 | **한 군단 = 장수 하나 + 병종 하나** (army-v2.md 13장): 계급표 (Lv1 · 3 · 6 · 10 · 15 · 21): 판 하나에 넣는 부대 수(corps)는 모두 9, 군단(판) 개수(armies)는 1 · 2 · 2 · 3 · 3 · 4 (R-175 — 그 전에는 계급마다 출진 부대 수 1 · 2 · 3 · 4 · 6 · 9), 병종 칸 모두 1. 검사: 군단에 병종 2가지 이상이면 오류. 고용 부대는 그 군단의 병종을 대신 (한 군단에 하나, 기본 인원 = 최소(등록 인원, 통솔 한도 − 그 군단 다른 고용 인원)). 세이브: 병종이 여럿인 군단은 인원이 가장 많은 병종 하나만 (같으면 앞), 기본 · 상황별 모두. 자동 편성: 군단마다 병종 하나 | | 천부장(Lv6) = 판에 부대 9까지 · 병종 칸 1 (군단 2개), 군단 0에 병종 하나 있으면 다른 병종 SetPick 거절. 예전 세이브 칸 편성 보병 4,000 + 궁병 2,000 → 보병 4,000 하나. 고용 부대 둘을 한 군단에 → "하나만" 오류. 고용 부대 넣은 군단 = 고용 부대 하나 |
| R-160 | **편성 진형 → 새 전투 진형** (army-v2.md 13.1, `formations.json crowd`): square → thick, column → column, line → line, loose → loose, fishScale → thicker, craneWing → vee, arrowhead → wedge, circle → circle, echelon → echelonL, crescent → split (없으면 line). 모든 편성 진형의 대응은 새 전투가 아는 진형 | | craneWing → vee, square → thick, 10개 모두 CrowdFormations.All 안 |
| R-161 | **깃발전 공포 확산**: 부대 공포 p = 무너짐 1 · 아니면 흩어지는 병사 ÷ 남은 병사. 초마다 부대 a (무너짐 · 사기 충만 아님)의 손실 = panicSpread(6) × (p_a + Σ 같은 편 b: p_b × (r − d) ÷ r) × 틱 초, r = a 크기 + b 크기 + panicRange(4), d = 가운데 거리 (d ≥ r이면 0), 장수가 살아 있으면 × (100 − panicCommandDampPct(50)) ÷ 100 | | 앞 부대 무너짐 → 바로 뒤 부대 30틱 사기 < 무너짐 없을 때, 40칸 떨어진 부대 = 그대로 |
| R-162 | **총대장 = 패배 조건 아님**: commanderDefeats false. 총대장이 쓰러지거나 빠져나가면 그 편 모든 부대(무너짐 아님) 사기 − commanderFallMorale(35) 한 번 | | 총대장 체력 0 → 끝나지 않음, 다른 부대 사기 −35 근처, 다음 틱 추가 −5 미만. 다친 총대장이 빠져나감 → EndReason ≠ generalFled |
| R-163 | **진지 깃발 · 점령**: 깃발 = 수비 총대장 시작 자리. 원(flagRadius 6) 안 공격 a ≥ flagMinAttackers(20) 이고 a > 수비 d면 초마다 min(flagFillMax 8, flagFillPerSec 2 + (a − d) ÷ 10 × flagFillPerTen 1), a = 0이면 − flagDecayPerSec(1), 그 밖엔 그대로. 100 = 공격 승 "flag", flagMaxSeconds(300) = 수비 승 "time". 깃발전 AI: 공격 = flagAiEngageRange(14) 안 적 · 아니면 깃발로, 수비 = 깃발에서 flagGuardRange(24) 안 적 · 곁 적만, 아니면 제자리로. 이기면 뺏기 (주인 = 공격자, 맵 그대로) · 없애기 (깃발 사라짐, 쌓인 수입은 이전 주인) | | 공격 10명 → 0, 40명 · 수비 없음 → 참, 25 vs 30 → 그대로, 떠나면 줄지만 0 아님, 70명 > 25명 빠름, 계속 서 있으면 공격 승 flag, 아무도 안 오면 3000틱에 수비 승 time |
| R-164 | **화계 · 낙석**: 화계 = 숲 · 풀 칸만, 반지름 fireStartRadius(3) 불, fireSpreadSeconds(2)마다 이웃 4칸 fireSpreadChance(0.5) (칸 번호 순서), 놓은 곳에서 fireSpreadRange(12) 안만, fireBurnSeconds(12) 뒤 다 탐 (다시 안 탐), 타는 칸 병사 초마다 fireDamage(3) · 사기 − fireMorale(4) · 혼란. 낙석 = 쓰는 부대 높이 − 그곳 높이 ≥ rockHeightMin(1), telegraphSec 뒤 반지름 rockRadius(3) 병사 rockDamage(30) · 사기 − rockMorale(15). 지력 requires(50) 미만 장수는 못 씀 | | 숲길: 길에는 못 씀, 숲에 쓰면 번짐 (13칸 → 65칸) · 놓은 곳 12 + 한 칸 밖은 안 탐 (다 탄 177칸) · 다 꺼지면 다 탄 칸. 그 안 적 체력 · 사기 줄어듦. 평지 낙석 = 못 씀, 고개 높은 곳 → 낮은 곳 = 돌 · 피해 |
| R-165 | **매복 · 시야 · 함정**: 매복 부대가 숲 · 풀이면 숨음 — 적 편 그림 · 이름표 · 누르기 · 가까운 적 찾기 · AI 목표에서 빠짐. 5틱마다 적 병사가 ambushRevealRange(6) + 부대 반폭 안이면 드러나며 기습 (둘레 적 부대 사기 − ambushMorale(20) · 혼란), 먼저 쳐도 기습, 맞거나 숨는 땅을 벗어나면 기습 없이 드러남. 함정: 구덩이 = trapRadius(1.5) 안을 처음 밟으면 한 번 2배 반지름 안 적 병사 trapPitDamage(25) · 사기 − trapPitMorale(10) · 혼란, 마름쇠 = 2배 반지름 안 적 걸음 × trapSlowPct(50)%. 적 함정은 밟힌 뒤에만 보임 | | 25칸 밖 = 숨음, 5칸 안 = 드러남 · 사기 −20 근처. 평지 매복 = 안 숨음. 구덩이 한 번만 피해, 마름쇠 = 같은 틱 덜 감 |
| R-166 | **명령 기록 · 서버 재현**: 바깥 명령만 (틱, 종류, 부대, 대상, 점, 길, 글) 기록 — 설정 시작 명령 · AI · 명령 안 명령은 안 적음. Replay(설정, 기록, 틱) = 원래 전투와 같은 지문 (FNV-1a: 틱 · 이긴 편 · 깃발 · 병사 x · y · 체력 · 쓰러진 틱 · 빠진 틱 · 부대 사기 · 무너짐). 서버: 제출에 CrowdCommands가 있으면 영지 깃발 스텝만, 서버 세이브 · 수비 스냅샷 · 장부 깃발 맵으로 다시 돌려 지문 · 틱 비교. 끝난 전투만 받는다: 그 틱까지 돌려 끝나지 않았으면 (0틱 · 중간 틱) 지문 · 틱이 맞아도 mismatch, 세이브 그대로 (2026-12-08 고침: 손실 없는 패배로 반영되고 깃발전이면 대상 깃발에 보호 시간이 붙었음) | | 7개 명령 기록 → Replay 지문 같음. 서버 반영 = 병력 줄어듦, 다른 맵 · 고친 지문 = mismatch, 스토리 스텝에 기록 = badSortie |
| R-167 | **수비판 (화면 이름 수비진형)**: 깃발마다 장수 자리(줄 · 칸 0 ~ 2, 겹치지 않음) · 자세(guard 위임 = AI 깃발 지킴 · hold 수비 = 제자리 · advance 요격 = 가장 가까운 적을 찾아감, 2026-12-06 이름 · 요격 AI 바꿈) · 매복(R-188 매복 지점 번호, 숨은 동안은 기다림), 함정 boardTrapsMax(4)개 (pit · slow, 좌표 0 ~ 200). 내 깃발 · 공격받는 중 아님. 저장 = 수비 판 + 1. 장수 추가 = 판 그대로, 회수 = 그 장수 자리만 빠짐 | | 남 깃발 notMine, 모르는 장수 · 같은 칸 · 줄 3 · 모르는 자세 · 함정 5개 = badBoard, 맞으면 판 2, 하나 회수 → 자리 1 · 함정 그대로 |
| R-168 | **깃발 맵 · 오프라인 수비 보호**: 꽂을 때 flags.json maps 중 하나 (모르면 첫째 crowd_plain), 주인 계급 기록. 공격자가 이기면 그 주인의 남은 깃발마다 그날(UTC 일) 잃은 수 + 1 (새 깃발도 이어받음), 잃은 수 ≥ dailyLossCap(3)이면 그날 못 침. 공격자 계급 − 주인 계급 > rankGapMax(10)이면 못 침 (주인 계급 0 = 예전 깃발 = 안 봄). 병사 = 병력 ÷ troopsPerSoldier(20) 올림 1 ~ 1000 | | 숲길로 꽂음 = crowd_forest, 모르는 맵 = crowd_plain. 3개 없앤 뒤 넷째 = 못 침, 다음 날 = 됨. 계급 차 10 = 됨, 11 = 못 침 |
| R-169 | **적 깃발 놓기 (개발 · 마스터)**: 가짜 서버는 누구나, 참고 서버는 마스터 계정만 (아니면 403). 부른 계정의 깃발마다 그 원과 겹치는 자리(그 깃발에서 반지름만큼, 8방향 중 빈 칸)에 bot 깃발 하나 — 반지름 = 그 깃발 반지름, 맵 차례 평원 · 숲길(함정 수비판) · 고개, 수비 = 그 깃발 장수들 사본 (안 되면 군단 장수 중 수비를 만들 수 있는 첫 장수), 이미 겹친 bot 깃발이 있는 깃발은 건너뜀 (2026-12-06 사용자 "내 깃발 주위에 1개씩" — 예전엔 1군단 첫 장수 "나"가 병종 없음이면 하나도 안 놓였음). 내 깃발이 없으면 예전처럼 둘레 세 곳 | | 마스터 아님 = 403 |
| R-170 | **이야기 · 옛 전투 제거**: 전투는 병사 단위 전투뿐 (출진 = 영지 깃발전). 서버는 CrowdCommands가 없는 제출을 badSortie로 거절. 병종 승급의 스텝 조건 · 스텝 숨은 보상 없음, 이야기 보상 치장은 엽전 상점. 위임 AI: 보이는 적이 없으면 가장 가까운 (숨은) 적 자리로 걸어가고, 치던 부대가 무너지면 싸우는 적으로 바꿈 | | 옛 명령 기록만 낸 제출 = badSortie, 평원 3 대 3 시드 7 = 지문 78cb8284af41ba57 · 531틱 (Unity와 같음) |
| R-171 | **녹화 · 이어하기 = 병사 단위 명령 기록**: 녹화 형식 2 = 예전 설정 + CrowdCommands + 깃발 맵 · 수비판, 보기 = 틱마다 그 틱 명령을 넣고 Step, 끝 지문이 다르면 versionChanged, 형식 1 = versionChanged. 이어하기 형식 2 = 예전 설정 + CrowdCommands + 멈춘 틱 + 깃발 맵: 그 틱까지 기록대로 돌려 이어 함 (끝까지 하면 같은 결과 · 같은 기록), 형식 1 · 기록이 안 맞으면 이어 할 수 없음 | | 120틱에 남긴 기록으로 이어 하면 안 꺼진 전투와 지문 같음, 녹화 명령 하나 빼면 versionChanged |
| R-172 | **깃발 공격 = 내 깃발 원과 겹친 곳** (territory-v2.md 2.1 · 2.3, 2026-11-29 사용자): 꽂기는 내 위치에서 계급 반지름 안 (그대로). 공격은 내 위치가 아니라 **내가 꽂아 둔 깃발 원**을 기준으로 — 누른 칸이 내 깃발 원과 남의 원이 겹친 곳이면 공성전(R-96 순서), 공성전 출진 · 준비는 그 깃발 원이 내 깃발 원 하나와 겹쳐야 (R-97). 내 깃발이 없으면 칠 수 없다 (먼저 꽂는다). 서버는 공성전 검사 · 준비에서 그 깃발 + 내 깃발을 읽는다 | | [territory-v2.md](content/territory-v2.md) |
| R-173 | **강 · 호수 위 꽂기 금지** (territory-v2.md 2.1, 2026-11-29 사용자): 꽂는 칸 가운데가 호수 고리 안이거나 강 가운데 선에서 flags.json riverBufferM(예시 150m) 안이면 water로 거절 (공격 · 추가 파견은 그대로). 자료 = data/Territory/geo (Natural Earth 1:10m, 큰 강 · 호수만), 그 점이 든 10도 칸만 본다. 거리는 정수: 점을 원점으로 둔 10m 단위 평면 (1도당 m = flags.json), 선분까지 가장 가까운 거리². 지도 자료가 없으면 검사 없음 | | [territory-v2.md](content/territory-v2.md) |
| R-174 | **장수별 부대** (army-v2.md 14장, 2026-11-30 사용자): 부대 = 장수마다 한 벌(묶음 · 인원 · 진형, 상황 무관, 세이브 GeneralUnits). 없으면 기본 편성의 그 장수 군단. unit.assign 검사: 포로가 아닌 장수 (R-190 고침: 경상 · 중상도 됨) · 묶음 있음 · 1 ≤ 인원 ≤ 통솔 한도 · 인원 ≤ 보유 − 다른 장수 부대 · 배운 진형(없으면 지금 진형 · 배운 첫 진형). 되면 그 장수가 든 모든 군단 편성(기본 · 상황별)의 칸을 그 묶음 · 인원 하나로, 진형도 (고용 칸이 있으면 진형만). unit.formation = 진형만. unit.auto = 남은 인원이 가장 많은 묶음(같으면 id 순)을 통솔 한도까지 + 그 병종에 어울리는 배운 진형(formations.json suits, 계열 맨 위로 맞춤, 지금 진형이 어울리면 그대로). 군단 판에 장수를 놓으면 그 부대를 그대로. campaign.json formationsAllOpen이면 진형 데이터 전부를 익힌 것으로 (R-5 검사 · 부대 · 자동 편성). 전투 손실: 그 군단 장수 부대 인원에서 뺌 (0이면 병종 없음 · 칸 비움). 맞추기: 전투 결과 · 승급 · 해산 · 세이브 읽기 뒤 묶음마다 부대 인원 합 > 보유면 장수 목록 뒤쪽부터 줄이고, 없어진 묶음을 가리키는 부대는 병종 없음 | | [content/army-v2.md](content/army-v2.md) |
| R-175 | **번호 군단 · 전용 지형 · 파견 중** (army-v2.md 15장, 2026-11-30 사용자): 군단 키 1군단 = null(기본 편성), n군단 = "armyN" (그 밖의 키는 군단 아님). 판 하나 = 9칸 (ranks corps 모두 9), 계급 → 군단 개수 armies (Lv1 1 · Lv3 2 · Lv6 2 · Lv10 3 · Lv15 3 · Lv21 4). formation.save: 군단 번호 > 계급 군단 개수면 거절. army.terrain: 있는 군단만, 지형은 formationSituations(field · siege · naval) 중 하나 또는 빈 값(전용 없음). 그 지형 전투의 기본 군단 = 그 지형 전용인 첫 군단(번호 순), 없으면 1군단 (출진 준비 · 고용 판). 세이브 읽기: CompositionPresets에서 군단 키가 아닌 것 지움, ArmyTerrains 유지. 장수 군단 찾기는 1군단부터 모든 군단. 깃발 출진: 편성에 내 깃발에 나간 장수가 있으면 거절 (기기 CloudSync · 서버 SubmitBattle 같은 검사), 깃발 공격은 편성을 늘 보냄. 고침(2026-12-01): 군단 만들기 army.add = 비어 있는 가장 작은 번호로 빈 군단을 바로 저장(계급 개수까지, 빈 군단도 군단 목록에 남고 CompositionsFor는 1군단으로 떨어지지 않음, 그 지형 기본 군단에서는 빈 군단 건너뜀), 군단 지우기 formation.removePreset = 전용 지형도 지움. 군단에서 장수를 바꾸면 그 군단(맞바꾼 군단도)의 병종 · 인원 · 진형이 그 장수 부대로 (부대가 없으면 칸 비움 — 화면은 부대 없는 장수를 막고 알림) | 백부장(Lv3)에서 army2 저장 됨 · army3 거절, 십부장은 army2 거절. army2 = siege 전용이면 ArmyFor(siege) = army2, ArmyFor(field) = 1군단. 깃발에 general_a가 나가 있으면 [general_a, general_b] 출진 거절, [general_b] 통과, 남의 계정이면 상관없음. 편성 없이 보낸 깃발전 출진은 거절 (2026-12-08 고침: 검사를 건너뛰고 서버가 기본 편성으로 출진시켰음 — 기기는 깃발전에 늘 편성을 단다) | [content/army-v2.md](content/army-v2.md) |
| R-176 | **모집 무제한 · 유지비 · 이탈 · 복귀 선물** (army-v2.md 16장, 2026-11-30 사용자): 계급 병종 최대 인원(troopMax) 없음 — 징병 · 모병은 비용만. 유지비(campaign.json upkeep): 하루 소비 = Σ(병력 + 부상병) × 병종 supplyPerDay, 정시마다 그 시간 몫 = 하루 × (h+1)/24 − 하루 × h/24 (h = 그 시간의 하루 안 순번, 하루 합 = 하루 소비). 정산 시작 = 첫 행동 시각의 정시 (화면 열기로는 시작 안 함), 이후 행동 적용 · 화면 열기 · 전투 검증마다 지난 정시까지 (정시 단위라 나눠 해도 같은 답). 곡식이 모자라면 남은 곡식을 다 쓰고 굶기 시작(그 시간의 시작 시각), 다시 다 내면 굶기 끝. 굶은 지 graceHours(24) + 하루마다 병력(부상병 빼고)의 desertPctPerDay(10)% 이탈, 병종마다 같은 비율 (나머지는 앞 병종부터 1명), 전체 병력 floorTroops(3,000) 아래로는 안 감, 장수 부대는 묶음 병력이 모자랄 때만 Clamp로 줄어듦(예비 병력부터). 복귀 선물(economy.json comeback): 출석 때 마지막 출석에서 minDays(7)일 이상 비었고 지난 복귀 선물에서 cooldownDays(30)일이 지났으면 rewards 우편(kind comeback, 곡식 300,000 · 엽전 500), 첫 출석은 아님 | 보병 10,500 · 곡식 0: 정산 시작 T0, T0+47h 이탈 없음, T0+48h 병력 10% 이탈, 200일 뒤 전체 3,000. 7일 비우고 출석 → 복귀 선물, 그 뒤 8일 비워도 30일 안이면 없음 | [content/army-v2.md](content/army-v2.md) |
| R-177 | **병사 해산** (army-v2.md 16장, 2026-12-01 사용자: 유지비가 생겨 남는 병사를 줄이는 길): 행동 `unit.dismiss` (묶음 · 인원). 1 ≤ 인원 ≤ 병력(부상병 빼고)이어야 함, 병력에서 그만큼 뺌, 비용 · 보상 없음. 장수 부대는 그 묶음 병력이 부대 인원 합보다 모자랄 때만 줄어듦 (GeneralUnits.Clamp, 장수 목록 뒤쪽부터). 묶음을 통째로 없애는 `unit.disband`(R-39)와 따로 | 예비 3,000이면 3,000 해산 → 장수 부대 그대로, 남은 병력 전부 해산 → 장수 부대 0, 부상병 50은 그대로, 0명 · 병력+1명은 거절 | [content/army-v2.md](content/army-v2.md) |
| R-178 | **미편성 장수도 깃발에** (territory-v2.md 7장, 2026-12-02 사용자: 꽂기 판 [장수] [군단]): 깃발 꽂기 · 추가 파견의 장수 군단 = 1군단부터 모든 군단에서 그 장수 군단, 어느 군단에도 없으면 **그 장수 부대(장수 = 부대 1:1, R-174)로 만든 군단** (병종 · 인원 · 진형), 부대도 없으면(병종 없음 · 0명) notInFormation. 다른 검사(있음 · 출전 가능 · 다른 깃발에 없음)는 그대로 | 군단에서 general_c를 빼고 부대도 없으면 notInFormation, general_c 부대(그 병종 · 인원)를 두면 꽂힘 · 수비 군단 하나 | [content/territory-v2.md](content/territory-v2.md) |
| R-179 | **용병 = 닉네임 장수 + 부대 한 세트** (hiring-v2.md 6장, 2026-12-02 사용자): 등록은 장수 종류(general)만, **부대만 등록(unit)은 setOnly로 거절**. 등록 = 닉네임 장수 스냅샷 + 그 장수 부대 스냅샷(UnitSnapshotJson, 인원 = min(묶음 병력, 부대 인원), 부상병 0, 겉모습 = 그 계열 치장). 부대가 없으면 noAvatarUnit. 가격 = 세트 1회, 추천 = 장수 1회 + 부대 1명당 × 인원, 상한 = 추천 × 상한 배수(R-27). 고용 = 고른 군단의 장수와 병종을 통째로 용병 장수 + 그 부대(등록 인원 그대로, 고용 칸)로, 비용은 세트 가격 한 번. 목록(서버 · 가짜 서버)은 세트만 보임 — 예전 부대만 · 장수만 등록은 빠지고, 예전 부대만 등록을 고용하면 거절. 깃발에 나간 닉네임 장수 거절(R-110 ①) · 하루 고용 수 · 대기 시간은 그대로 | 닉네임 장수 Lv3 + 기병 6,000 → 세트 기병 6,000, 추천 = 300 + 기병 1명 가격 × 6,000, 추천 × 2 + 1은 badPrice, 부대 칸 2,500이면 2,500, 부대가 없으면 noAvatarUnit, unit 등록 setOnly. 가짜 시장 세트 2개, 세트를 3군단에 넣으면 그 군단 = 용병 장수 + 기병 3,000(고용 칸) · 비용 = 세트 가격 | [content/hiring-v2.md](content/hiring-v2.md) |
| R-180 | **마스터 계정 꽂기 범위 예외** (territory-v2.md 8장, 2026-12-03 사용자): 깃발 꽂기 검사에서 마스터 계정(서버 Game:Masters · 관리자 등급)은 꽂기 범위(내 위치에서 계급 반지름 안, outOfRange)를 보지 않는다. 위치는 여전히 있어야 하고(badLocation), 장수 · 겹침 · 공격 자리 · 물 · 같은 칸 검사는 그대로. 화면도 마스터면 범위 밖을 눌러도 꽂기 판 | 십부장 1km: 내 위치에서 2.2km 떨어진 곳은 일반 계정 outOfRange, 마스터는 꽂힘, 마스터라도 위치가 없으면 badLocation | [content/territory-v2.md](content/territory-v2.md) |
| R-181 | **마스터 가짜 계정** (server.md 5.7, 2026-12-03 사용자: 마스터 계정 하나로 공격하면 티 나니 다른 계정인 척): 마스터만 가짜 계정 목록(GET /v1/master/alts) · 만들기(POST, 닉네임 — 닉네임 규칙 · 중복 검사, 마스터 한 명당 20개) · 바꿔 타기(POST /v1/master/alts/{id}/switch = 그 계정의 새 토큰). 바꿔 타기는 **그 마스터가 만든 계정만** (실제 유저 · 남의 가짜 계정 · 마스터가 아니면 403). 가짜 계정은 일반 계정 (마스터 아님 · R-180 범위 예외 없음 · 마스터 기능 403), 전투 규칙은 보통 계정끼리와 같다 (마스터 계정 공격도 됨, 같은 연합이면 공격 안 됨). 기기는 마스터 토큰을 따로 두고 그 계정 세이브로 다시 시작, 가짜 계정 중에는 구글 자동 로그인이 서버 계정을 바꾸지 않음, [마스터로 돌아가기]로 되돌림 (바꾸기 · 돌아가기 전에 남은 기록을 올리고, 못 올리면 바꾸지 않음) | 게스트 → 목록 403, 마스터로 정한 뒤 닉네임 "x"(1자)는 422, 만들면 목록 1개, 바꿔 타기 토큰으로 /v1/me = 그 계정 · 그 닉네임 · IsMaster false, 그 계정으로 목록 403, 마스터가 실제 유저로 바꾸기 403, 다른 계정이 가짜 계정으로 바꾸기 403 | [../impl/server.md](../impl/server.md) |
| R-182 | **나 = 신화 · 늘 맨 앞** (generals.md 9장, 2026-12-03 사용자: 내 아이디인데 신화면 기분 좋지 않을까): 등급 myth(신화)를 gacha.json grades 맨 뒤(가장 높음)에 확률 0으로 — 모집 · 보장 · 천장에 나오지 않고 확률표 · 도감 등급 칸에도 없다. 닉네임 장수 avatar · 고용한 남의 닉네임 장수 avatar_hired = myth. 등급은 정렬 · 표시만 바뀌고 능력치 · 성장은 그대로. 장수 정렬은 어느 기준이든 나 먼저 (GeneralRoster.Sorted), 부대 · 군단 · 깃발 꽂기 목록도 나 먼저 (GeneralRoster.MineFirst) | 새 게임 + 모든 장수: 등급순 · 레벨순 모두 [0] = avatar, MineFirst [0] = avatar, avatar 등급 myth, myth 확률 0 | [content/generals.md](content/generals.md) |
| R-183 | **장수 No.1 ~ No.1000 · 모집 목록 = 모든 장수** (generals.md 10장, 2026-12-03 사용자): 장수 이름 = No.N (예전 12명 = No.1~12, 새 988명 gen_0013~gen_1000 = 예시 데이터, 정해진 난수 — 등급 전설 15 · 영웅 50 · 희귀 150 · 고급 300 · 일반 485). 배너 poolAll: true = 확률이 있는 등급의 모든 장수 (닉네임 장수 틀 빼고, id 차례), 목록을 적지 않음. 장수 한 명 확률 = 등급 확률 ÷ 그 등급 장수 수 (R-51 그대로) | 기본 배너 목록 = 1000명(확률 0 등급 · avatar 빼고), 전설 한 명 = 0.5% ÷ 전설 수, 확률 합은 1에서 장수 수만큼 안 (끝자리 버림) | [content/generals.md](content/generals.md) |
| R-184 | **출진 군단 한도 = 계급 판 한도** (2026-12-03 사용자 "공격이 안 돼"): 출진 준비의 군단 수 한도는 스텝의 maxCorps, 없으면 계급의 군단 판 한도 (ranks corps, R-175부터 9). 예전 campaign.json defaultMaxCorps(3)는 R-175 판 9칸과 맞지 않아 깃발 공격 5군단이 "한도 3개" 오류로 막혔음 | 깃발전 스텝에 군단 5개 → 한도 오류 없음, 계급 판 한도 9 | [content/army-v2.md](content/army-v2.md) |
| R-185 | **출석 상태 보기** (2026-12-03 사용자 "오늘 출석하는데 이전까지 완료가 되지? 버그 아닌가?"): 출석 화면을 열 때 서버에 묻는다 (`GET /attendance`, `DailyEconomy.Status`, 기록 · 우편은 그대로). 오늘 받았으면 already + 받은 차례, 아니면 ready + 오늘 받을 차례. 출석은 누적 (missedResets false = 날짜가 아니라 출석한 횟수대로) — 화면은 "누적 출석 n / 30일", 오늘 받을 칸 = 초록 테두리 "오늘". 예전엔 누르기 전까지 상태를 몰라 0 / 30으로 보이다가 누르면 예전 칸이 한꺼번에 찍혔음 | 처음 = ready 0, 받은 뒤 같은 날 = already 0, 다음 날 = ready 1, 보기만으로 우편 없음 | [content/economy.md](content/economy.md) |
| R-186 | **출진판 = 군단 복사본** (2026-12-06 사용자 "복사본 개념이 맞아"): 깃발 공격 화면의 3 × 3 판은 고른 군단의 복사본 — 장수 자리를 옮기거나 빼고 더해도 군단 편성은 그대로, 보내는 편성만 바뀜. 보낼 수 없는 장수(파견 중 · 부상 · 포로 · 병력 없음)는 흐리게 보이고 빠짐, 대장은 하나(맨 앞). 판 한도 = 계급 군단 판 한도. 출진이 되면 복사본을 버림 | 군단 편성 그대로, 병력 0 장수는 출진 편성에 없음 | [content/battle-crowd.md](content/battle-crowd.md) |
| R-187 | **깃발 맵 바꾸기** (2026-12-06 사용자): 수비진형 저장에 MapId를 실으면 맵 바꾸기 — flags.json maps에 있어야 (아니면 badBoard), 지난 바꾸기에서 mapChangeHours(24)시간이 지나야 (아니면 mapCooldown, 처음은 늘 됨), 공격받는 중이면 underSiege. 바뀌면 함정 · 매복 지점 · 자리의 매복이 지워지고 (자리 · 자세는 남음) 바꾼 시각을 적음. 같은 맵이면 바꾸기 아님 (그냥 판 저장). 비용 없음 (예시) | 같은 맵 = 판 저장 · 시각 0, 없는 맵 = badBoard, 숲으로 바꿈 → 함정 0 · 지점 0, 1시간 뒤 고개 = mapCooldown, 24시간 뒤 = 됨, 공격받는 중 = underSiege | [content/battle-crowd.md](content/battle-crowd.md) |
| R-188 | **매복 지점** (2026-12-06 사용자 "번호 방식"): 수비진형에 매복 지점 boardAmbushMax(3)개 (좌표 0 ~ 200, 화면은 수비 쪽 숲 · 풀에만 찍음), 자리마다 매복 번호 0(끔) ~ 지점 수, 한 지점에 한 부대. 전투: 번호가 있는 부대는 그 지점에서 숨어 시작 (진의 가운데 = 지점, 장 안으로), 숨은 동안은 위임이어도 움직이지 않고 기다림 (드러나면 원래 자세대로). 깃발은 대장 칸 자리 그대로 (대장이 매복해도). 회수 · 장수 추가해도 지점은 남음. 예전 판의 지점 없는 매복 = 끔 | 한 지점에 둘 · 없는 번호 · 지점 4개 · 좌표 300 = badBoard, 숲 맵 지점 → 그 자리에서 숨어 시작, 공격 부대가 깃발 10칸 앞이어도 숨은 동안 그대로 | [content/battle-crowd.md](content/battle-crowd.md) |
| R-189 | **장수 바로 치료** (2026-12-06 사용자 "중상 치료는 불가한가?"): 행동 general.heal (장수 · 행동 시각). 경상 · 중상만, 비용 = 남은 시간(시간 단위 올림) × campaign.json injury.healGoldPerHourLeft(50) 엽전, 엽전이 모자라면 거절 (그대로). 되면 출전 가능 · 회복 시각 0. 화면: 따로 단추 없이 상태 표시를 누르면 확인 창 → 치료 (장수 카드 상태 띠 "중상 · 남은 시간", [부대] 탭 · 부대 판 공용 부대 카드의 부상 띠) | 중상 5시간 59분 50초 남음 · 엽전 299 = 거절, 1,000 → 700 · 출전 가능, 다시 = 거절 (안 다침), 경상 40분 = 50, 시각 없음 = 거절 | [content/generals.md](content/generals.md) |
| R-190 | **군단 판에 못 나가는 군단도 둠** (2026-12-06 사용자 "병사가 0이면 회색 처리"): 군단 판 저장(formation.save) 검사는 출전 불가 장수(부상 · 포로) · 병력 0 군단(병종 없음)을 막지 않음 — 판에는 흐리게 + 띠(파견 중 · 경상/중상 · 포로 · 병력 없음), 출진(R-186 출진판)할 때 빠짐. 출진 · 깃발 수비 사본 검사는 그대로 (막음). 부대 정하기(unit.assign · unit.formation · unit.auto)도 다친 장수는 됨 (사용자 "중상은 전쟁을 할 수 없지, 부대 편성은 가능해야"), 포로만 막음. 예전엔 싸움으로 병력이 0이 되거나 다친 장수가 있으면 "장수 general_a 군단: 병종 칸이 비어 있음" 오류로 판을 저장할 수 없었음 | 중상 장수 + 병력 0 군단 판 저장 = 됨, 같은 편성 출진 검사 = 두 군단 모두 오류, 중상 장수 부대 정하기 = 됨 · 포로 = 거절 | [content/army-v2.md](content/army-v2.md) |
| R-191 | **파견 장수 진형 바꾸기** (2026-12-06 사용자 "진형만 풀자"): 깃발에 나간 장수도 진형은 바꿀 수 있다 — 수비진형 저장(FlagBoardRequest)에 Formations(장수 → 진형)를 실으면 그 깃발 수비 사본(Defense.Corps)의 그 장수 진형만 바뀜 (병종 · 인원은 병사가 나가 있어 그대로 — 화면도 막음). 그 깃발 장수 · 주인이 쓸 수 있는 진형이어야 (아니면 badBoard), 공격받는 중이면 underSiege, 판 없이 진형만 보내면 판은 그대로. 되면 수비 판 + 1. 화면은 깃발 사본 먼저, 되면 집 부대 기록(unit.formation)도 같은 진형 | 다른 깃발 장수 · 없는 진형 = badBoard, 남 깃발 = notMine, general_a 진형 바꿈 → general_a만 바뀜 · general_b 그대로 · 판 자세 그대로 · 판 2 → 3, 판과 함께 보내도 됨, 공격받는 중 = underSiege | [content/battle-crowd.md](content/battle-crowd.md) |
| R-192 | **수비 총대장 고르기** (2026-12-06 사용자 "총대장 부여가 안 되네"): 수비진형 판에 총대장(Commander = 장수 id)을 저장 — 그 깃발 장수여야 (아니면 badBoard). 깃발전 수비 총대장 = 그 장수, 고르지 않았거나 사본에 없으면 첫 장수 (예전과 같음). 총대장을 회수하면 판의 총대장은 지워짐 (첫 장수로) | 다른 장수 = badBoard, general_b 고름 → 깃발전 총대장 general_b, 안 고름 · 없는 장수 → general_a, general_b 회수 → 판 총대장 없음 | [content/battle-crowd.md](content/battle-crowd.md) |
| R-193 | **깃발 수비 손실** (2026-12-06 사용자 "줄어들게 + 수동 충원", R-195로 다시 씀): 깃발 병사는 집을 떠나 있다 (R-195). 깃발전에서 수비가 이기면 서버 재현 결과(BattleVerdict.DefenseLeft, "D{군단 순번}_{칸}" → 남은 인원)로 깃발 부대 인원을 줄임 — 늘리는 값은 무시, 바뀌면 수비 판 + 1. 주인 세이브는 건드리지 않는다 (집에는 그 병사가 없으므로 — 다른 계정 세이브를 쓰지 않음). 공격이 이기면 깃발 병사는 사라짐 (깃발이 넘어가거나 없어짐) | 수비 승 + 절반 남음 → 깃발 인원 = 절반 · 가득(통솔 한도) 그대로 · 판 + 1, 남은 값이 더 크면 = 바뀜 없음, 서버 재현의 DefenseLeft 키 = D1_ · 합 ≤ 처음, 집 병력 그대로 | [content/battle-crowd.md](content/battle-crowd.md) |
| R-194 | **깃발 충원 · 줄이기** (2026-12-06 사용자 "수비진형에서 보충은 내 병력내에서 충원, 드래그로 줄이면 다시 집 예비로", R-195로 다시 씀 — 곡식 충원은 없앰): 행동 flag.troops(FlagKey · GeneralId · UnitId = 집 병종 묶음 · Count = +깃발로 / −집으로), 곡식 없음 (모병 · 징병은 군대 › 병력에서만). 기기 = 집 묶음만: + 는 남는 예비(GeneralUnits.Left — 파견 장수의 집 부대는 비어 있음)보다 많으면 거절, − 는 더함. 서버 검사: 내 깃발 (아니면 거절) · 공격받는 중 아님 · 그 장수 군단이 FromHome · 같은 묶음 · Count ≠ 0 · 결과 1 ≤ 인원 ≤ 그 장수 사본 통솔 한도 (한 묶음 안의 같은 장수 행동은 이어서 봄). 세이브 저장 뒤 깃발 인원 = 지금 + 옮긴 합 (1 아래로 안 감), 진형 칸에 다시 나눔 (Army.Layout) · 판 + 1. 깃발 판 맨 아래 [전군 충원] (2026-12-07 사용자: 징수 위 병력 줄 · 설명 없앰 · 판의 [깃발 꽂기]도 없앰) → 창: [전체] 막대 (처음 = 모두 채움) · 집 예비 (병종마다) · 장수마다 막대 (지금 ~ 한도). 모두 채움 = FromHome 군단마다 한도까지, 같은 묶음의 예비가 모자라면 모자란 만큼에 비례 (나머지는 앞 장수부터), 전체 막대는 그 비율 그대로 줄임, 한 줄의 여유 = min(한도 − 지금, 예비 − 같은 묶음의 다른 줄). [충원] = 장수마다 flag.troops(+). 채울 것이 없거나 공격받는 중이면 단추 흐림. 부대 카드(부대 탭 · 수비진형 · 군단 판) 인원 슬라이더 = 깃발 인원, 최대 = min(한도, 지금 + 예비), 놓으면 flag.troops. 예전 사본 깃발(FromHome 아님)은 바꿀 수 없음 (흐림) | − 10 = 집 예비 + 10, 예비보다 많이 + = 거절, 곡식 그대로, 남 · 다른 묶음 · 0명 · 한도 넘음 · 사본 군단 = 서버 거절, −10 다음 +4 = 이어서 봄 → 반영 = 지금 − 6 · 판 + 1, 전군 충원: 장창병 예비 6,212에 모자란 3,154 · 5,000 → 2,403 · 3,809, 전체 막대 4,735 = 줄 합 4,735 | [content/battle-crowd.md](content/battle-crowd.md) |
| R-195 | **파견 = 병사가 집을 떠남** (2026-12-06 사용자 "파견하면 집을 떠나는 방식으로"): 깃발 꽂기 · 추가 파견 = 그 장수 군단 스냅샷(R-96)을 깃발에 두고 (DefenseCorps.FromHome) 그 인원만큼 주인 세이브의 집 병종 묶음에서 뺀다 (집에 모자라면 깃발 쪽을 있는 만큼으로), 장수 부대는 비움 (진형은 그대로). 추가 파견은 원래 군단을 다시 찍지 않고 그대로 둔다. 회수 = 회수한 FromHome 군단의 남은 인원을 집 묶음에 더하고 (묶음이 없어졌으면 그 병종 묶음을 다시 만듦) 장수 부대 = 그 인원 (통솔 한도 · 남은 인원 안) · 깃발 진형. 남은 장수 군단은 그대로. 깃발을 빼앗으면 공격 장수 군단도 집을 떠남 (서버가 공격자 세이브를 저장하기 전에 CaptureGarrison) — 빼앗긴 쪽 깃발 병사는 사라짐. 서버: 꽂기 · 회수 요청에 기기 세이브 판(BaseRevision, 0 = 보지 않음)이 서버와 다르면 staleSave, 아니면 깃발 장부와 세이브를 한 묶음에서 바꿔 저장 (판 + 1)하고 Save로 돌려줌 → 기기는 먼저 기록을 올리고 보낸 뒤 그 세이브로 바꿈. 예전 사본 깃발(FromHome 아님)은 그대로 — 회수해도 집 병력이 늘지 않고, 회수 뒤 다시 보내면 새 규칙 | 꽂기 → FromHome · 집 묶음 − 군단 인원 · 장수 부대 0, 추가 파견 → 원래 군단 같은 객체 · 새 군단도 FromHome, 수비 손실 → 집 그대로, 회수 → 집 + 남은 인원 · 장수 부대 = 남은 인원, 사본 군단 회수 → 집 그대로, 서버: 낡은 판 = staleSave (깃발 없음) · 꽂기 = 판 + 1 · 회수 = 판 + 1 · 집 병력 원래대로 | [content/territory-v2.md](content/territory-v2.md) |

**N-11** 고용: 등갑병 8,000명 등록, 내 군량으로 3분 동안 4,000명까지 먹일 수 있음, 장수 한도에 5,000명 남음 → 최대 **4,000명** 고용.

**N-12** 1명당 가격 2, 4,000명 고용 → 비용 **8,000**.

**N-13** 복병 스킬북(초급) 300돈, 지략 62 장수, 돈 1,000: 사면 돈 **700**. 복병 기습을 당한 적도, 숨은 적을 찾은 적도 없으면 **못 배움**(책 보관) → 복병 기습을 1번 당한 뒤 **배움**, 책 0권.

---

## 8.1 테스트 위치

- 테스트 이름표(`DisplayName`)에 규칙 번호가 붙어 있다. 번호로 찾는다: `dotnet test GameCore.sln --filter "DisplayName~R-42"`.
- 아래 목록은 `tests/`의 이름표에서 뽑은 것이다 (2026-12-08 다시 만듦 — 전에는 지운 옛 전투 테스트 파일 · 번호를 가리켰음). 테스트를 더하거나 옮기면 같이 고친다.
- 규칙 R은 `data/`의 지금 값으로, 수치 N은 `tests/Game.Tests/Fixtures/balance.example.json`으로 돈다 (0장).

| 테스트 파일 (`tests/` 아래) | 이름표에 있는 번호 |
|---|---|
| `Game.Server.Tests/AdminTests.cs` | R-118 · R-122 · R-123 · R-124 |
| `Game.Server.Tests/FirebaseAuthTests.cs` | R-86 · R-105 |
| `Game.Server.Tests/FirestoreStoreTests.cs` | R-124 · R-181 |
| `Game.Server.Tests/GooglePlayTests.cs` | R-116 |
| `Game.Server.Tests/PushTests.cs` | R-119 |
| `Game.Server.Tests/ReceiptVerifierTests.cs` | R-114 |
| `Game.Server.Tests/ServerTests.cs` | R-41 · R-42 · R-49 · R-64 · R-86 · R-102 · R-112 · R-113 · R-116 · R-117 · R-163 · R-166 · R-167 · R-169 · R-172 · R-181 · R-195 |
| `Game.Tests/AppStatusTests.cs` | R-118 |
| `Game.Tests/Battle/CrowdBattleTests.cs` | R-158 |
| `Game.Tests/Battle/CrowdDeterminismTests.cs` | R-29 |
| `Game.Tests/Battle/CrowdFormationLengthTests.cs` | R-157 |
| `Game.Tests/Battle/CrowdTerrainRatioReport.cs` | R-154 |
| `Game.Tests/Battle/CrowdTroopRatioTests.cs` | R-154 |
| `Game.Tests/Campaign/AllianceTests.cs` | R-49 · R-50 |
| `Game.Tests/Campaign/ArmyNumberTests.cs` | R-174 · R-175 |
| `Game.Tests/Campaign/ArmyTests.cs` | R-94 |
| `Game.Tests/Campaign/CampaignFlowTests.cs` | N-9 |
| `Game.Tests/Campaign/CorpsBoardTests.cs` | R-95 · R-160 |
| `Game.Tests/Campaign/CosmeticTests.cs` | R-108 |
| `Game.Tests/Campaign/CrowdReplayResumeTests.cs` | R-42 · R-171 |
| `Game.Tests/Campaign/DailyEconomyTests.cs` | R-112 · R-185 |
| `Game.Tests/Campaign/DevActionTests.cs` | R-86 · R-98 |
| `Game.Tests/Campaign/FlagBattleFlowTests.cs` | R-109 · R-163 · R-166 · R-167 · R-168 · R-169 · R-184 · R-187 · R-188 · R-191 · R-192 · R-193 · R-194 · R-195 |
| `Game.Tests/Campaign/FormationEditorTests.cs` | R-5 · R-10 · R-33 · R-94 · R-175 · R-176 |
| `Game.Tests/Campaign/GachaTests.cs` | R-51 · R-57 · R-100 · R-121 · R-122 |
| `Game.Tests/Campaign/GeneralHealTests.cs` | R-189 · R-190 |
| `Game.Tests/Campaign/GeneralUnitTests.cs` | R-42 · R-61 · R-174 · R-190 |
| `Game.Tests/Campaign/HireBookTests.cs` | R-44 |
| `Game.Tests/Campaign/HireDraftTests.cs` | R-179 |
| `Game.Tests/Campaign/HiringTests.cs` | R-27 · R-98 · R-110 · R-120 · R-179 |
| `Game.Tests/Campaign/MountTests.cs` | R-90 |
| `Game.Tests/Campaign/PlayerActionTests.cs` | R-41 |
| `Game.Tests/Campaign/PracticeTests.cs` | R-59 |
| `Game.Tests/Campaign/PurchaseTests.cs` | R-114 · R-117 · R-123 |
| `Game.Tests/Campaign/ScreenDataTests.cs` | R-182 |
| `Game.Tests/Campaign/SkillBookTests.cs` | R-31 · N-13 |
| `Game.Tests/Campaign/TerritoryBattleTests.cs` | R-46 |
| `Game.Tests/Campaign/TerritoryDefenseTests.cs` | R-48 |
| `Game.Tests/Campaign/TerritoryFlagTests.cs` | R-96 · R-97 · R-109 · R-110 · R-113 · R-115 · R-172 · R-173 · R-178 · R-180 |
| `Game.Tests/Campaign/TerritoryIncomeTests.cs` | R-46 · R-47 |
| `Game.Tests/Campaign/TroopGrowthTests.cs` | R-52 |
| `Game.Tests/Campaign/UnitRosterTests.cs` | R-39 |
| `Game.Tests/Campaign/UpkeepTests.cs` | R-176 · R-177 |
| `Game.Tests/Campaign/WoundedRecoveryTests.cs` | R-61 · R-94 · R-176 |
| `Game.Tests/DataAndServiceTests.cs` | R-98 |
| `Game.Tests/LookPartsDataTests.cs` | R-150 |
| `Game.Tests/TerritoryTests.cs` | R-45 |
| `Game.Tests/Territory/PushRulesTests.cs` | R-119 |
| `Game.Tests/VerificationNumericTests.cs` | N-5 · N-8 · N-9 · N-11 · N-12 |
| `Game.Tests/VerificationRuleTests.cs` | R-4 · R-5 · R-8 · R-9 · R-10 · R-18 · R-19 · R-24 · R-27 · R-29 · R-30 · R-94 · N-6 |

**번호가 붙은 테스트가 없는 규칙** (18개, 2026-12-08): R-21 · R-22 · R-25 · R-26 · R-53 · R-54 · R-55 · R-99 · R-101 · R-104 · R-126 · R-146 · R-149 · R-151 · R-155 · R-156 · R-183 · R-186. 테스트를 더할 때 이름표에 번호를 단다. 이 가운데 R-149 · R-186은 화면 규칙이다.

## 10. 변경 기록

| 버전 | 날짜 | 바뀐 규칙 |
|---|---|---|
| v1 | 2026-11-03 | 최초 (`design-v1` 태그) |
| v1.1 | 2026-11-09 | R-31 스킬북 습득 최소 조건, R-32 전투 기록 카운터, N-13 추가 |
| v1.2 | 2026-11-09 | R-33 병력 보충 상한 추가 |
| v1.3 | 2026-11-09 | R-34 역할 진군 추가 |
| v1.4 | 2026-11-09 | R-35 상황별 편성 선택 추가 |
| v1.5 | 2026-11-09 | R-36 명령 예약, R-37 협공 대기, R-38 휴식 추가 |
| v1.6 | 2026-11-09 | R-39 부대 창설·해산 추가 |
| v1.7 | 2026-11-09 | R-40 서버 전투 검증 추가 |
| v1.8 | 2026-11-09 | R-41 서버 행동 적용 추가 (세이브 통째 올리기는 처음 가져오기만) |
| v1.9 | 2026-11-09 | R-42 기록 시각·오프라인 기록 나중에 올리기 추가 |
| v1.10 | 2026-11-09 | R-43 고용 출진·서버 재현·등록자 우편 보상 추가 |
| v1.11 | 2026-11-09 | R-44 고용 제한(하루 고용 수·대기시간)·이력 추가 |
| v1.12 | 2026-11-09 | R-45 좌표 → 지역·공격 가능 지역 추가 |
| v1.13 | 2026-11-09 | R-46 영토 전투·차지 추가 |
| v1.14 | 2026-11-09 | R-47 영토 수입 추가 |
| v1.15 | 2026-11-09 | R-48 수비 편성 추가 |
| v1.16 | 2026-11-09 | R-49 연합 만들기·가입·탈퇴 추가 |
| v1.17 | 2026-11-09 | R-50 연합 관리(가입 신청·수락·내보내기) 추가 |
| v1.18 | 2026-11-09 | R-51 장수 모집 추가 |
| v1.19 | 2026-11-09 | R-52 부대 키우기(훈련·승급·훈련도 보정) 추가 |
| v1.20 | 2026-11-09 | R-53 숨은 보상(조건·받는 장수·보관·한 번만·도감) 추가 |
| v1.21 | 2026-11-09 | R-54 전투 녹화(저장·재생·버전 확인) 추가 |
| v1.22 | 2026-11-09 | R-55 전투 이어하기 추가 |
| v1.23 | 2026-11-09 | R-56 규율·용맹 1차 추가 (기준 전투 3개 갱신: 진형 전환 시간) |
| v1.24 | 2026-11-09 | R-57 한계 돌파 추가 |
| v1.25 | 2026-11-09 | R-58 병종 태그 효과 추가 |
| v1.26 | 2026-11-10 | R-59 연습 대결 추가 |
| v1.27 | 2026-11-10 | R-60 진군·후퇴를 행위 그대로 (직진·뒤로 곧게), 퇴각(이탈) 분리 |
| v1.28 | 2026-11-10 | R-61 부상병 자연 회복·편성 한도까지 보충 추가 |
| v1.29 | 2026-11-10 | R-62 처음 안내 추가 |
| v1.30 | 2026-11-10 | R-63 곧은 진군에 역할 반영 (측면 벌리기, 후위 지원 이동) |
| v1.31 | 2026-11-10 | R-64 결제 상품 받기 (임시 테스트 가격, 서버 영수증 검사) |
| v1.32 | 2026-11-11 | R-63 측면도 곧게 (벌리기 뺌), R-65 AI 진군은 자기 줄로. 기준 전투 2개 갱신, 스텝 적 병력·군량 보상 조정 |
| v1.33 | 2026-11-11 | R-66 포로 처리 행동 (등용 시도·해방) |
| v1.34 | 2026-11-11 | R-67 장수 특성 효과 (스텝 적 편성·특성 수치 조정) |
| v1.35 | 2026-11-11 | R-68 장수 합류 보상 (step03·05·07·09·11·12), 새 장수는 기본 스킬·특성과 함께 |
| v1.36 | 2026-11-11 | R-69 예약 스킬의 조건은 꺼낼 때, 복병 지점 지정 (이동 후 매복) |
| v1.37 | 2026-11-11 | R-70 예약 고치기(취소·옮기기), 길 막힘 알림 |
| v1.38 | 2026-11-12 | R-71 전투 중 일기토 (스킬 challenge) |
| v1.39 | 2026-11-12 | R-72 진형 특성치, R-61 보충을 가장 적은 부대부터 고르게 (스텝 03·05·07·10·11 적 편성 조정) |
| v1.40 | 2026-11-12 | R-73 전열과 후열 (스텝 02·05·06·10·11 적 편성 조정) |
| v1.41 | 2026-11-12 | R-74 소부대 자율 판단 (스텝 03·05·07·09·11 적 편성 조정) |
| v1.42 | 2026-11-12 | R-75 전체 난이도 설정·어려움(사령관 협공) |
| v1.43 | 2026-11-12 | R-76 2차 스킬 6종 (혼란·철벽·진형 급변·집중 사격·화전 일제사격·척후 파견), 재정비 범위 |
| v1.44 | 2026-11-12 | R-77 수비 방어·휴식 기습·지휘 범위 (step05 조정) |
| v1.45 | 2026-11-12 | R-78 승리 조건(버티기·구역 점령·군량 소진)·맵 오브젝트(보급소·망루) |
| v1.86 | 2026-11-17 | R-122 운영 켜고 끄기 (모집 배너, 관리자 · 공개 /content) |
| v1.87 | 2026-11-17 | R-123 상점 상품 표출 (관리자 [상점 상품], 데이터 기본 끔, 꺼진 상품 구매 거절) |
| v1.88 | 2026-11-20 | R-124 결제 검증 덮어쓰기 (관리자 [상점 상품] → 결제 검증, ALLOW_ADMIN_RECEIPT로 출시 서버 잠금) |
| v1.89 | 2026-11-21 | R-125 샘플전투2 병사 단위 전투 (시험 중, 기존 전투와 따로) |
| v1.90 | 2026-11-21 | R-126 샘플전투2 부대 셋 · 이동 · 공격 명령 · 돌격 · 부딪침 |
| v1.91 | 2026-11-21 | R-127 샘플전투2 병종 · 상성 (창 · 궁 · 기병, 화살, 받아치기), 병사 체력 10 |
| v1.92 | 2026-11-21 | R-128 샘플전투2 사기 · 옆 · 뒤 · 포위 · 흔들림 · 무너짐(도망) |
| v1.93 | 2026-11-21 | R-129 샘플전투2 명령 예약 (경유 지점) · 조작 화면 (이름표 · 미니맵 · 원형 메뉴) |
| v1.94 | 2026-11-21 | R-130 샘플전투2 스킬 다섯 (함성 · 고무 · 철벽 · 강행군 · 화살비) |
| v1.95 | 2026-11-21 | R-131 샘플전투2 3×3 배치 · 테스트 탭 |
| v1.96 | 2026-11-21 | R-132 샘플전투2 조작 명령 (위임 · 진군 · 근접 공격 · 후퇴 · 경로) · 조작 화면 아래 3단 |
| v1.97 | 2026-11-22 | R-133 샘플전투2 지형 1단계 (맵 60 × 100, 이동 비용 · 못 가는 땅 · 길 찾기 · 지형 전투 보정) |
| v1.98 | 2026-11-22 | R-134 샘플전투2 나무 · 바위가 병사를 막음, 테스트 탭 기본 맵 평원 |
| v1.99 | 2026-11-22 | R-135 샘플전투2 맵 7개 (48 × 80, 높이 층, tools/crowd_maps.js) |
| v2.00 | 2026-11-22 | R-136 샘플전투2 자동 행군 대열 · 자취 따라가기 · 장수 바위 틈, 큰 강 왼쪽 넓힘 |
| v2.01 | 2026-11-22 | R-137 막힌 병사 지름길 지도, 행군은 [행군 이동]으로만 (자동 행군 기본 끔) |
| v2.02 | 2026-11-22 | R-138 샘플전투2 장수 성향 (맹장 · 장수 · 책사: 자리 · 버티기 · 도망) · 병종 적성 %p |
| v2.03 | 2026-11-22 | R-139 장수 호위 · 선봉 물러남 · 도망 기준, 공수 교대(맵 뒤집기), 부대 하나면 [전체] 숨김 |
| v2.04 | 2026-11-22 | R-140 샘플전투2 공성 1단계 (성벽 · 성벽 위 · 계단 · 성문 부수기), 공성 시험 맵 |
| v2.05 | 2026-11-22 | R-141 샘플전투2 진형 11개 (1줄 · 사선 · 분진 · 원진 · 산개 · 종대 추가) · 진형 특성 · 상성 표 자리, 아이콘 |
| v2.06 | 2026-11-22 | R-142 성벽 위는 계단으로만, 장수 자리는 적과 만난 뒤 성향대로 (원진 = 가운데), 장수 부상 (부대가 버티면 맵 끝까지 안 감), 진형 바로 바꾸기 |
| v2.07 | 2026-11-23 | R-143 샘플전투2 높이 효과 (내려치기 · 높은 곳 궁병 사거리 · 명중, 비탈 걸음) |
| v2.08 | 2026-11-23 | R-144 샘플전투2 장수 선두 · 중위 · 후위 (원진 · 종대 가운데, 장수 빈자리), 도망 5%, 맹장 물러나 회복, 지장 한 대씩, 책사 스킬 간격 |
| v2.09 | 2026-11-23 | R-145 샘플전투2 공성 명령 (성벽 배치 · 문 막기 · 성문 부수기 · 충차 · 사다리 · 성벽 쏘기 · 돌입 대기), 돌, 성문 500 · 막기 40%, 부서지면 야전 명령. 장수 20%에 물러나 회복 · 5%면 부대 후퇴 (부상 상태 없앰) |
| v2.10 | 2026-11-23 | R-146 시험 탭 시작 배속 · 적 부대별 시작 행동 (위임 · 진군 · 대기) |
| v2.11 | 2026-11-24 | R-147 부대 퇴각 = 병력 5% (장수 체력 5%는 장수만), 이름표 장수 체력 막대 · 맨 위 아장 체력, 장수 피해 감소 낮춤, 얇은 대열 지장은 뒤, 물러남 30% |
| v2.12 | 2026-11-24 | R-148 사기로 무너지지 않음 — 약화 · 이탈자, 퇴각은 병력 5%, 물러난 장수는 대열 뒤 |
| v2.13 | 2026-11-24 | R-150 겉모습 부품: 번호 붙은 투구 · 갑옷 · 등 · 칼 · 창 · 활 · 방패 · 말 갖춤 데이터, 새 말 · 안장에 앉은 사람, [병사꾸미기] · [장수꾸미기] |
| v2.14 | 2026-11-25 | R-151 장수 게이지: 체력 · 책략 (다시 쓰기 간격만큼 참), 병사 수 막대 없앰 |
| v2.15 | 2026-11-25 | R-152 사기 충만 · 함성 혼란 (새 규칙), 병사 머리 위 상태 표시 (패닉 · 혼란 · 충만 · 공격 · 방어 · 강행군 · 사기 저하) |
| v2.16 | 2026-11-26 | R-153 출격: 지키는 쪽은 자기 성문을 지나감, [출격] 명령, 지키는 쪽 기병 문 막기 없앰 |
| v2.17 | 2026-11-26 | R-154 병종 뼈대 비율 (평원 기준): 상성 80 = 100 · 보병 90 = 100, 병종별 공격 간격 · 상성 보정 · 피해 흔들림 · 체력 · 피해 10배. R-155 장수 피해를 부대 전체가 나눠 받음. R-156 기병 반복 돌격 |
| v2.18 | 2026-11-27 | R-157 진형 길이 (정해진 길이 50명 · 사람이 늘면 두꺼워짐, 더 두툼 진형), 테스트 병사 수 1000 · 3×3 칸 간격 · 전장 자동 |
| v2.19 | 2026-11-27 | R-158 위임을 끄면 대기 (AI가 내린 진군 · 공격이 남지 않음) |
| v2.20 | 2026-11-28 | R-159 한 군단 = 장수 하나 + 병종 하나 (계급 = 군단 수 1 · 2 · 3 · 4 · 6 · 9, 고용 부대는 병종을 대신, 세이브 바꾸기) |
| v2.21 | 2026-11-28 | R-160 편성 진형 → 새 전투 진형 대응, 편성 화면 3 × 3 판 |
| v2.22 | 2026-11-28 | R-161 ~ R-169 깃발전 (공포 확산 · 총대장 사기 꺾임 · 진지 깃발 점령 · 화계 · 낙석 · 매복 · 함정 · 명령 기록 재현 · 수비판 · 깃발 맵 · 하루 잃는 상한 · 계급 차 · 적 깃발 놓기), 총대장은 패배 조건 아님 |
| v2.23 | 2026-11-29 | R-170 이야기 · 옛 전투 제거 (전투 = 병사 단위 전투뿐, 옛 제출 거절, 위임 AI 매복 찾기 · 무너진 적 대신 싸우는 적), R-171 녹화 · 이어하기 형식 2 (병사 단위 명령 기록). 옛 전투 규칙 행(R-번호)은 기록으로 남김 |
| v2.24 | 2026-11-29 | 옛 전투 · 이야기 규칙 정리: 피해 · 사기 · 옛 스킬 · 진형 상성 · 기준 전투 절과 지운 기능의 R 행을 뺌 (지운 번호는 머리에 적음), 녹화 공유(R-81) 없음 |
| v2.25 | 2026-11-29 | 맵 없는 평지(녹색 전장) 지움: 전투는 늘 맵 위 (CrowdSetup.Terrain 필수), 전장 = 맵 크기, 평지 전장 넓히기 · fieldWidth/fieldDepth 없음. R-154 기준은 평원 맵으로 옮김 (비율 다시 맞추기는 사용자 결정) |
| v2.26 | 2026-11-29 | R-172 깃발 공격 = 내 깃발 원과 남의 원이 겹친 곳 (내 위치 기준 → 내 깃발 원 기준), R-96 꽂기 순서 · R-97 출진 검사 고침 |
| v2.27 | 2026-11-29 | R-173 강 · 호수 위 꽂기 금지 (water, riverBufferM), R-96 꽂기 순서에 넣음 |
| v2.28 | 2026-11-30 | R-174 장수별 부대 (군대 탭 [장수][병력][부대][군단], unit.assign · unit.formation · unit.auto, 군단 편성 동기화) |
| v2.29 | 2026-11-30 | R-175 번호 군단 (1군단 · 2군단 …, 계급 = 군단 개수 · 판 9칸, 전용 지형, 파견 중 장수 출진 금지) |
| v2.30 | 2026-11-30 | R-176 모집 무제한 · 유지비 · 이탈 · 최저 병력 · 복귀 선물 (계급 병종 최대 인원 뺌) |
| v2.31 | 2026-12-01 | R-177 병사 해산 (인원 골라, [병력] 충원 메뉴) |
| v2.32 | 2026-12-02 | R-178 미편성 장수도 깃발에 (그 장수 부대로) · R-179 용병 = 닉네임 장수 + 부대 한 세트 (부대만 등록 · 고용 없앰) |
| v2.33 | 2026-12-03 | R-180 마스터 계정은 깃발 꽂기 범위를 보지 않음 |
| v2.34 | 2026-12-03 | R-181 마스터 가짜 계정 (만들기 · 바꿔 타기 · 돌아가기) |
| v2.35 | 2026-12-03 | R-182 나 = 신화 등급(뽑기 확률 0) · 장수 목록 늘 맨 앞 |
| v2.36 | 2026-12-03 | R-183 장수 No.1~No.1000 · 모집 배너 poolAll |
| v2.37 | 2026-12-03 | R-184 출진 군단 한도 = 계급 판 한도 (기본 3 → 9) |
| v2.38 | 2026-12-03 | R-185 출석 상태 보기 (화면을 열 때 서버에 묻기, 누적 출석 표시) |
| v2.39 | 2026-12-06 | R-169 적 깃발 놓기 = 내 깃발마다 하나 · R-157 뒷줄이 전장 밖이면 편 전체를 안으로 · R-167 자세 이름 위임 · 수비 · 요격 (요격 = 가까운 적 찾아감) · R-186 출진판 복사본 · R-187 깃발 맵 바꾸기 · R-188 매복 지점 |
| v2.40 | 2026-12-06 | R-189 장수 바로 치료 (엽전, 장수 카드 · 부대 판 공용 단추) · R-190 군단 판에 부상 · 병력 0 군단도 둠 (흐리게 + 띠) |
| v2.41 | 2026-12-06 | R-191 파견 장수 진형 바꾸기 (깃발 수비 사본도) · R-192 수비 총대장 고르기 |
| v2.42 | 2026-12-06 | R-193 깃발 수비 손실 (수비가 이겨도 사본 인원이 줆) · R-194 깃발 충원 (곡식 = 징병 값 × 모자란 인원) |
| v2.43 | 2026-12-06 | R-42 행동도 그 시각까지 부상 · 부상병 회복 · 석방을 먼저 (기기 Tick과 서버가 어긋나 unit.assign 거절되던 것) |
| v2.44 | 2026-12-06 | R-194 충원 = 통솔 한도까지 (손실 + 처음 모자란 인원) |
| v2.45 | 2026-12-07 | R-195 파견 = 병사가 집을 떠남 (꽂기 · 추가 파견 · 빼앗음 = 집 병력에서 뺌, 회수 = 돌아옴, 서버가 세이브를 같이 저장) · R-193 손실은 깃발만 · R-194 충원 · 줄이기 = 집 예비 ↔ 깃발 (곡식 없음, 행동 flag.troops) |
| v2.46 | 2026-12-07 | R-42 서버가 세이브를 보고 검사하는 깃발 요청(꽂기 · 추가 파견 · 회수 · 공성전 준비 · 수비 등록 · 고용 등록)도 서버 시각까지 부상 회복 등 시간 경과를 먼저 (부상이 끝난 장수의 추가 파견이 generalBusy로 거절되던 것) |
| v2.47 | 2026-12-07 | R-194 깃발 판 [전군 충원] 창 (전체 막대 + 장수마다 막대, 같은 묶음 예비가 모자라면 비례), 징수 위 병력 줄 · 설명 없앰 |
| v2.48 | 2026-12-08 | 문서 맞추기 (검토 보고서 6장): R-104 패배 팁 바로가기에서 공략 공유(shared) 뺌 · R-62 뜰 자리 없는 안내 6묶음 지움 · R-149 행 추가 · R-159 계급표 값을 지금 값으로 · R-52 · R-111 이야기 스텝 문구 정리 · 8장 표 4칸(정답 예시) · 번호 순 · 8.1 테스트 위치를 실제 테스트 파일로 다시 만듦 · 예시 수치 표에서 지운 규칙 값 뺌 |
| v2.49 | 2026-12-08 | 멈춘 기능 정리 (사용자 결정 8건): 전투 중 군량 소비 · 출진 지참 없앰 (R-6 · R-7 · N-7 지움, R-8은 전리품으로 남음, 패배 팁 supply 지움) · R-99 용병 배신 구현 전 표시 (반간 낌새 안내 뺌) · R-53 숨은 보상 목록을 새 전투에서 판정되는 조건 2개로 · 날씨 · 시간대 · 바람 · 장수 말풍선 데이터와 읽기 코드 지움 (특성 nightRaid · rainMarch 포함) · R-14 · R-15 옛 진형 상성표 · 데이터 검사 · 테스트 지움 · R-41 세이브 통째 올리기 없앰 (`PUT /save` 닫음) · R-66 포로 구현 전 표시 · R-45 ~ R-48 깃발 방식으로 바뀜 표시 |
| v2.50 | 2026-12-08 | 출시 전 점검 (검토 보고서 7-18 · 7-10 · 5-7): R-116 ④ 못 알린 결제 다시 알리기 (`Settled`, 세이브 받을 때, 3일) · R-42 기록을 버릴 때 결제 행동은 남겨 다시 보냄 · 서버 입력 크기 · 요청 수 제한 (server.md 5.1, 규칙 번호 없음) |
| v1.85 | 2026-11-17 | R-121 기간 배너 (startsAt · endsAt, 기간 밖 모집 거절, n일 남음) |
| v1.84 | 2026-11-16 | R-120 내 용병이 고용된 전투 녹화 (서버가 떠 둠, 등록자 · 고용한 사람만) |
| v1.83 | 2026-11-16 | R-119 푸시 알림 서버 쪽 (설정 · 토큰, 공성전 · 연합 · 수입 가득, IPushSender) |
| v1.82 | 2026-11-16 | R-118 버전 확인 · 점검 안내 (/v1/status, 관리자 값) |
| v1.81 | 2026-11-16 | R-117 결제 복원 (영구 상품만, 같은 계정이면 지급 없이 Ok, 다른 계정 거절) |
| v1.80 | 2026-11-16 | R-116 Google Play 영수증 실제 검증 · 결제 기록(저장소) · 반영 뒤 확인 · 소모 |
| v1.79 | 2026-11-16 | R-115 깃발 추가 파견 (바꾸기 = 추가 파견 + 회수) |
| v1.78 | 2026-11-15 | R-114 영수증 검증기 뼈대 (fake · off · googlePlay 자리) |
| v1.77 | 2026-11-15 | R-113 공성전 준비 1분 · 수비자 알림 · 준비 중 취소 |
| v1.76 | 2026-11-15 | R-112 출석 · 교환 · 금괴 스킬 해금 (구조 + 임시값, 선호 구매는 미결) |
| v1.75 | 2026-11-15 | R-111 치장 2단계 (스텝 · 숨은 보상 · 결제 치장 상품, 중복이면 엽전, 용병 · 수비 스냅샷에 주인 겉모습) |
| v1.74 | 2026-11-15 | R-110 용병 등록 서버 검사 (깃발에 나간 닉네임 장수 거절, 부대는 닉네임 장수 군단의 병종 칸만) |
| v1.73 | 2026-11-15 | R-109 깃발 장수 여럿 · 회수 (모두 회수하면 깃발 거두기) |
| v1.72 | 2026-11-15 | R-108 치장 1단계 (갑옷 한 벌 · 말 색, 엽전으로 사기 · 입히기, 겉모습만) |
| v1.71 | 2026-11-15 | R-106 위임 켜면 바로 AI 지휘, R-107 근접 공격 |
| v1.70 | 2026-11-15 | R-105 구글 연동 · 진짜 로그아웃 (게스트 경고) |
| v1.69 | 2026-11-15 | R-104 패배 팁 (defeatTips.json), 보고 ExpGains |
| v1.68 | 2026-11-15 | R-103 새 명령 (돌격 · 사격만 · 유인 · 은밀 · 지키기 · 엄호, 일제 공격 · 집결 · 경로) |
| v1.67 | 2026-11-15 | R-102 계정 삭제 (7일 유예, 다시 들어오면 취소, 지나면 모두 지움) |
| v1.66 | 2026-11-15 | R-101 최근 녹화 자동 보관 (recentKeep, 저장하면 옮김, 분류) |
| v1.65 | 2026-11-15 | R-100 무료 모집 (하루 freeDaily번, 천장 셈) |
| v1.64 | 2026-11-15 | R-99 용병 배신(첫 교전 직후 적 편 · AI, 고용비 돌려받음, 등록자 보상 없음) |
| v1.63 | 2026-11-15 | R-98 닉네임 장수(avatar) · 용병 장수 등록은 닉네임 장수만 · 고용 시 avatar_hired |
| v1.62 | 2026-11-15 | R-96 영토 깃발 꽂기(칸 · 거리 · 계급 반지름 · 장수 · 겹침 · 남의 원 안 = 공성전), R-97 깃발 공성전(보호 시간 · 깃발 교체) · 깃발 수입 |
| v1.61 | 2026-11-14 | R-95 군단 편성 3×3 포진판(자리 → 역할·시작 위치), 총대장 ★, 자동 편성, 편성 복사 |
| v1.60 | 2026-11-14 | R-94 군대 개편: 병종 묶음, 계급(계정 레벨)으로 군단·칸·최대 병력, 새 병사 평균, 진형 칸 자동 배치. R-5·R-33·R-39·R-61은 R-94 기준으로 (편성 = 병종 칸, 최대 병력 = 계급, 창설 = 없는 병종의 묶음, 보충 = 편성 인원까지) |
| v1.59 | 2026-11-14 | R-52 승급을 인원 갈라 내기로 (부분·전체 승급, 기본 부대는 남음, 비용은 인원 비례) |
| v1.58 | 2026-11-14 | R-92 진형 전환 중 자리 옮기기·전환 중 공격 −10%p, R-93 퇴각 선택(퇴각/버티기, 까닭). 기준 전투 3개 다시 저장 (forest_ambush 2개: 퇴각 묻기 8초, mountain_2v2_commands: 진형 전환 이동) |
| v1.57 | 2026-11-13 | R-91 일기토는 신청·응답으로 (마주침 기회, 모든 장수 신청 가능, 성향대로 응함/거절, 거절 벌칙). 재조정 step04 ×0.96·step06 ×0.846·step10 ×0.752·step12 ×0.93, 숨은 보상 step04 손실 5% → 8.5% |
| v1.56 | 2026-11-13 | R-90 장수 탈것 (말·가마, 보기만) |
| v1.55 | 2026-11-13 | R-88 접전 중 빼기 (플레이어 보통 이동), R-89 일기토를 전투 중 대장끼리 마주칠 때로 (step04 ×1.05, step12 ×0.9, 숨은 보상 step06 손실 10% → 17%) |
| v1.54 | 2026-11-13 | R-87 샘플전투(세이브 사본, 결과 없음)·맵 목록 |
| v1.53 | 2026-11-13 | R-86 마스터 계정·개발 행동 (자원 지급·전체 해금·장수 주기) |
| v1.52 | 2026-11-13 | R-85 수상전 (물·수군·난전·화선·충각·수군 훈련) |
| v1.51 | 2026-11-13 | R-84 둑·수공 (물 → 진흙 → 원래), step07 서쪽 둑 |
| v1.50 | 2026-11-13 | R-83 공병·투석기 병종, 목책·다리 파괴·집중 포격 |
| v1.49 | 2026-11-12 | R-82 3·4차 스킬 9종 (강행군·은밀 행군·선두 돌파·이간·유언비어·반간·군량 습격·군량 보급·응급 치료) |
| v1.48 | 2026-11-12 | R-81 녹화 공유 (공략): 서버 검증·고르기 |
| v1.47 | 2026-11-12 | R-80 계략 4종 (함정·낙석·위장 깃발·거짓 퇴각) |
| v1.46 | 2026-11-12 | R-79 적이 거는 일기토(플레이어가 응함/거절)·AI 2차 스킬 판단, 일기토 신청 무력 60 → 55 |
