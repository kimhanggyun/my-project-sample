using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Game.Battle.Model.Simulation;
using Game.Flow;
using Game.Foundation.Geo;
using Game.Online;
using Game.Services;
using Game.Territory;
using Game.Unity.Screens;
using Game.Unity.UI;
using UnityEngine;

namespace Game.Unity.Boot
{
    /// <summary>
    /// 화면 캡처 둘러보기 (개발용, 에디터 메뉴 Game ▸ Capture All Screens): 주요 화면을 차례로 열어 PNG로 저장한다.
    /// 세이브는 바꾸지 않는다 (전투·결과는 세이브 사본으로 만들고, 이어하기 기록은 지운다). 해상도는 Game 뷰 크기 그대로.
    /// </summary>
    public sealed class ScreenTour
    {
        /// <summary>꾸미기 샷 (병사 · 장수 꾸미기, 부품 꾸미기 · 키트): 꾸미기를 다시 할 때 켬 (2026-11-29 사용자: 잠시 캡처에서 뺌).</summary>
        public static bool IncludeLooks = false;
        /// <summary>평원이 아닌 맵 샷 (맵 보기 · 맵마다 전투 · 고지전 · 공성 · 숲 깃발전): 맵 작업 때 켬 (2026-11-29 사용자: 개발 중엔 평원만).</summary>
        public static bool IncludeMaps = false;
        /// <summary>켜면 전투 효과 · 조준선 샷 (37s*)만 찍고 끝낸다 (효과를 다듬을 때).</summary>
        public static bool OnlyEffects = false;

        private readonly GameApp _app;
        private readonly string _folder;
        public string Folder => _folder;
        public bool Done { get; private set; }
        public List<string> Saved { get; } = new List<string>();

        public ScreenTour(GameApp app, string folder) { _app = app; _folder = folder; }

        private GameContext Ctx => _app.Context;

        /// <summary>예전 전투 (16 대결 ~ 20b 결과) 장면도 찍음. 기본 끔 (2026-11-25 사용자 "이전 샘플전투는 캡처할 필요 없음, 시간만 오래 걸림").</summary>

        public IEnumerator Run()
        {
            Directory.CreateDirectory(_folder);
            if (OnlyEffects) { yield return BattleEffects(); Done = true; yield break; }
            var shots = new List<(string name, Func<GameScreen> make, float wait)>
            {
                ("01_title", () => new TitleScreen(), 0f),
                ("02_signin", () => new SignInScreen(), 0f),
                ("03_terms", () => new TermsScreen(), 0f),
                ("03b_status_update", () => new AppStatusScreen(new AppStatusResult { UpdateRequired = true }, StartupSteps.VersionCheck), 0f), // 버전 · 점검 (R-118, 2026-11-16)
                ("03c_status_maintenance", () => new AppStatusScreen(new AppStatusResult { Maintenance = true, MessageKey = AppStatus.DefaultMaintenanceKey, MaintenanceEndsAtUnixSeconds = Ctx.Clock.UtcNow.ToUnixTimeSeconds() + 7200 }, StartupSteps.VersionCheck), 0f),
                ("03d_blocked", () => new BlockedScreen(new Game.Online.BlockedResponse { Reason = Game.Online.BlockedResponse.Blocked, UntilUnixSeconds = Ctx.Clock.UtcNow.ToUnixTimeSeconds() + 86400 }), 0f), // 막힌 계정 (R-201)
                ("05_main_general", () => new MainScreen("general"), 0f),
                ("06_main_troop", () => new MainScreen("troop"), 0f),
                // [부대] (R-174, 2026-11-30 사용자 그림 · 시안 D): 카드 목록 · 병종 · 인원 판
                ("06u_army_units", () => new MainScreen("unit"), 0f),
                ("06w_army_unit_sheet", () => { Game.Unity.Screens.UnitsTabView.TourSheet = "general_a"; return new MainScreen("unit"); }, 0.2f),
                ("06c_cosmetic", () => new Game.Unity.Screens.CosmeticScreen("infantry"), 0.3f), // 치장 1단계: 꾸미기 (기본)
                ("06d_cosmetic_try", () => Game.Unity.Screens.CosmeticScreen.Trying("cavalry", "armor_brown", "horse_navy"), 0.3f), // 갈색 갑옷 · 진남색 말 입어 보기
                ("07_main_formation", () => { Game.Unity.Screens.FormationTabView.BoardOpen = false; return new MainScreen("formation"); }, 0f),
                ("07b_formation_board", () => { Game.Unity.Screens.FormationTabView.BoardOpen = true; return new MainScreen("formation"); }, 0f),
                ("07c_parts", () => { Game.Unity.Screens.PartsTabView.Pick("button", "button.primary"); return new MainScreen("parts"); }, 0f), // 부품 꾸미기 (ui-kit.md)
                ("07k_kit_theme", () => { Game.Unity.Screens.PartsTabView.Pick("theme", null); return new MainScreen("parts"); }, 0f),
                ("07l_kit_bg", () => { Game.Unity.Screens.PartsTabView.Pick("bg", "bg.page"); return new MainScreen("parts"); }, 0f),
                ("07m_kit_sortie", () => { Game.Unity.Screens.PartsTabView.Pick("button", "button.sortie"); return new MainScreen("parts"); }, 0.6f),
                ("07n_kit_back", () => { Game.Unity.Screens.PartsTabView.Pick("button", "button.back"); return new MainScreen("parts"); }, 0f),
                ("07o_kit_tabs", () => { Game.Unity.Screens.PartsTabView.Pick("tabs", "tabs.bottom"); return new MainScreen("parts"); }, 0f),
                ("07p_kit_list", () => { Game.Unity.Screens.PartsTabView.Pick("list", null); return new MainScreen("parts"); }, 0f),
                ("07q_kit_card_general", () => { Game.Unity.Screens.PartsTabView.Pick("card", "card.general.detail"); return new MainScreen("parts"); }, 0f), // 카드 체계 (ui-kit.md 4.4)
                ("07r_kit_card_troop", () => { Game.Unity.Screens.PartsTabView.Pick("card", "card.troop.compact"); return new MainScreen("parts"); }, 0f),
                ("07s_kit_card_corps", () => { Game.Unity.Screens.PartsTabView.Pick("card", "card.corps.standard"); return new MainScreen("parts"); }, 0f),
                ("07t_kit_card_item", () => { Game.Unity.Screens.PartsTabView.Pick("card", "card.item.standard"); return new MainScreen("parts"); }, 0f),
                ("07u_kit_head", () => { Game.Unity.Screens.PartsTabView.Pick("head", "head.title"); return new MainScreen("parts"); }, 0f), // 머리 · 창 · 움직임 (ui-kit.md 4.7 ~ 4.9)
                ("07v_kit_pop", () => { Game.Unity.Screens.PartsTabView.Pick("pop", "pop.confirm"); return new MainScreen("parts"); }, 0f),
                ("07w_kit_loading", () => { Game.Unity.Screens.PartsTabView.Pick("motion", "anim.loading"); return new MainScreen("parts"); }, 0.5f),
                ("08_main_territory", () => { Game.Unity.Screens.TerritoryTabView.Zoom = 1; Game.Unity.Screens.TerritoryTabView.PanM = Vector2.zero; return new MainScreen("territory"); }, 0f),
                ("08b_territory_mid", () => { Game.Unity.Screens.TerritoryTabView.Zoom = 3; return new MainScreen("territory"); }, 0f), // 지도 바탕: 중간 줌 (한강)
                ("08c_territory_far", () => { Game.Unity.Screens.TerritoryTabView.Zoom = 6; return new MainScreen("territory"); }, 0f), // 멀리 줌 (서해 · 반도)
                // 연합이 없을 때 연합 버튼 → 가입 유도 창 (2026-11-29 사용자, 지도 버튼은 시안 A 둥근 아이콘)
                ("08y_map_join", () => { Game.Unity.Screens.TerritoryTabView.Zoom = 1; return Game.Unity.Screens.TerritoryTabView.JoinPromptForTour(); }, 0.2f),
                ("09_main_hiring", () => { Game.Unity.Screens.TerritoryTabView.Zoom = 1; HiringTabView.Tab = "hire"; return new MainScreen("hiring"); }, 2f), // 목록을 받아 온 뒤 찍기
            };
            if (Ctx.State.Units.Count > 0) shots.Insert(6, ("06b_troop_promote", () => { TroopGrowthTabView.PreparePromote(Ctx.State.Units[0].UnitId); return new MainScreen("troop"); }, 0f)); // 시안 06 승급 화면
            shots.Add(("06h_troop_spearman", () => { TroopGrowthTabView.Prepare("spearman"); return new MainScreen("troop"); }, 0f)); // 다른 계열 (R-204)
            shots.Add(("06i_troop_special", () => { TroopGrowthTabView.Prepare("special"); return new MainScreen("troop"); }, 0f)); // 특수병 계열 (R-204)
            if (Ctx.State.Units.Count > 0) shots.Add(("06g_troop_dismiss", () => { TroopGrowthTabView.TourDismiss = Ctx.State.Units[0].UnitId; return new MainScreen("troop"); }, 0f)); // 병사 해산 판 (R-177, 예전 07d 해산 화면 대신)
            if (Ctx.State.Generals.Count > 0)
            {
                shots.Add(("11_general", () => { GeneralScreen.Tab = "grow"; return new GeneralScreen(Ctx.State.Generals[0].GeneralId); }, 0f));
                shots.Add(("11b_general_skill", () => { GeneralScreen.Tab = "skill"; return new GeneralScreen(Ctx.State.Generals[0].GeneralId); }, 0f)); // 스킬 격자 (2026-12-01)
                shots.Add(("11c_general_record", () => { GeneralScreen.Tab = "record"; return new GeneralScreen(Ctx.State.Generals[0].GeneralId); }, 0f)); // 기록 타일
            }
            shots.Add(("12_gacha", () => new MainScreen("gacha"), 0f)); // 모집 탭 (따로 열던 모집 화면은 없앰)
            shots.Add(("13_codex", () => { CodexScreen.Tab = "generals"; return new CodexScreen(); }, 0f));
            shots.Add(("09b_hiring_mine", () => { HiringTabView.Tab = "mine"; return new MainScreen("hiring"); }, 1f)); // 등록 제한 안내 (원격 #222)
            shots.Add(("14_replays", () => new ReplayListScreen(), 0f));
            shots.Add(("15_settings", () => new SettingsScreen(), 0f));
            // 캡처에 없던 화면 (2026-11-15 사용자 요청)
            shots.Add(("12b_gacha_rates", () => new GachaScreen("standard"), 1.5f)); // 팝업 줄이 다 들어온 뒤
            shots.Add(("13b_codex_rewards", () => { CodexScreen.Tab = "rewards"; return new CodexScreen(); }, 0f));
            shots.Add(("13c_codex_secrets", () => { CodexScreen.Tab = "secrets"; return new CodexScreen(); }, 0f));
            shots.Add(("15b_profile", () => new ProfileScreen(), 0.5f));
            shots.Add(("22_main_practice", () => new MainScreen("practice"), 0f));
            // 대결 화면 (2026-12-03 사용자: 화려하게 · 가운데 카운트): 연습 일기토를 열고 카운트 중 · 공개 뒤를 찍는다 (결과는 반영하지 않음)
            if (Ctx.State.Generals.Count > 0 && Ctx.Defs.Practice != null && Ctx.Defs.Practice.Enabled && Ctx.Defs.Contests.ContainsKey("duel"))
            {
                Game.Unity.Screens.ContestScreen Duel()
                {
                    var match = new PracticeService(Ctx.Defs).Start(Ctx.State, Ctx.State.Generals[0].GeneralId, "duel", Ctx.Defs.Practice.Opponents[0].Id, 7, Ctx.Clock.UtcNow.ToUnixTimeSeconds());
                    return match == null ? null : new Game.Unity.Screens.ContestScreen(new PracticeContestPlay(Ctx.Defs, match), _ => null, () => { }, _ => { });
                }
                shots.Add(("22b_practice_duel_count", () => (GameScreen)Duel() ?? new MainScreen("practice"), 0.6f));
                shots.Add(("22c_practice_duel_clash", () => (GameScreen)Duel() ?? new MainScreen("practice"), 3.8f));
            }
            shots.Add(("24_main_prisoner", () => new MainScreen("prisoner"), 0f));
            shots.Add(("25_mail", () => new MailScreen(null, null), 1f));
            shots.Add(("26_main_alliance", () => new MainScreen("alliance"), 1f));
            shots.Add(("27_main_shop", () => { ShopTabView.Tab = ShopTabView.Gold; return new MainScreen("shop"); }, 0f));
            shots.Add(("27b_shop_gem", () => { ShopTabView.Tab = ShopTabView.Gem; return new MainScreen("shop"); }, 0f)); // 상점 위 탭 (2026-11-16)
            shots.Add(("27c_shop_cash", () => { ShopTabView.Tab = ShopTabView.Cash; return new MainScreen("shop"); }, 0f));

            System.Action endLoading = null;
            shots.Add(("29_loading", () => { endLoading = Game.Unity.UI.Loading.Begin(); return new MainScreen("territory"); }, 0.6f)); // 공통 로딩 표시 (H5): 0.25초 뒤 보임
            if (!IncludeLooks) shots.RemoveAll(s => s.name.StartsWith("07c_") || (s.name.Length > 3 && s.name.StartsWith("07") && s.name[2] >= 'k' && s.name[2] <= 'w')); // 부품 꾸미기 · 키트
            foreach (var s in shots) yield return Shot(s.name, s.make, s.wait);
            endLoading?.Invoke();
            // 가진 세트 목록 (2026-11-25, 로딩 표시를 끈 뒤 — 캡처 06e에 로딩 고리가 덮임): 세트 둘을 가진 · 하나를 입은 모습 — 찍고 나서 세이브를 되돌림
            {
                var keepOwned = new List<string>(Ctx.State.OwnedCosmetics);
                var keepArmor = new Dictionary<string, string>(Ctx.State.EquippedArmor);
                foreach (var id in new[] { "armor_coin_white", "armor_gem_red" }) if (!Ctx.State.OwnedCosmetics.Contains(id)) Ctx.State.OwnedCosmetics.Add(id);
                Ctx.State.EquippedArmor["infantry"] = "armor_coin_white";
                yield return Shot("06e_cosmetic_owned", () => new Game.Unity.Screens.CosmeticScreen("infantry"), 0.5f);
                yield return Shot("06f_cosmetic_owned_archer", () => new Game.Unity.Screens.CosmeticScreen("archer"), 0.5f);
                Ctx.State.OwnedCosmetics.Clear();
                Ctx.State.OwnedCosmetics.AddRange(keepOwned);
                Ctx.State.EquippedArmor.Clear();
                foreach (var kv in keepArmor) Ctx.State.EquippedArmor[kv.Key] = kv.Value;
            }
            CodexScreen.Tab = "generals";

            // 샘플전투2 (R-125, 2026-11-21): 병사 단위 전투 — 시작 화면, 맞붙는 곳 0.1초(1틱) 간격 연속 프레임, 중간 · 끝, V자 vs 두툼
            var s2 = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup
            {
                AllyFormation = Game.Battle.Model.Crowd.CrowdFormations.Wedge, EnemyFormation = Game.Battle.Model.Crowd.CrowdFormations.Line, Seed = 11,
            });
            yield return Shot("30_sample2_setup", () => s2, 0.3f);
            // 걷기 (다리): 다가가는 우리 쐐기 앞쪽을 가까이, 1틱 간격
            s2.StepForTour(40);
            s2.FocusArmyForTour(0, 9f);
            for (int i = 0; i < 8; i++) { s2.StepForTour(1); yield return Shot($"30w_sample2_walk_{i:00}", null, 0f); }
            int guard = 0;
            while (guard++ < 400) { s2.StepForTour(5); if (s2.FightingForTour) break; }
            s2.StepForTour(10);
            s2.FocusFightForTour(14f);
            yield return Shot("30b_sample2_contact", null, 0.2f);
            for (int i = 0; i < 12; i++) { s2.StepForTour(1); yield return Shot($"30f_sample2_{i:00}", null, 0f); }
            s2.StepForTour(60);
            s2.FocusFightForTour(22f);
            yield return Shot("30c_sample2_mid", null, 0.2f);
            s2.OverviewForTour(true); // 전체 보기 (2026-12-03)
            yield return Shot("30o_sample2_overview", null, 0.2f);
            s2.OverviewForTour(false);
            s2.StepForTour(2000);
            yield return Shot("30d_sample2_end", null, 0.2f);
            var s3 = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup
            {
                AllyFormation = Game.Battle.Model.Crowd.CrowdFormations.Vee, EnemyFormation = Game.Battle.Model.Crowd.CrowdFormations.Thick, Seed = 11,
            });
            yield return Shot("31_sample2_vee_setup", () => s3, 0.3f);
            guard = 0;
            while (guard++ < 400) { s3.StepForTour(5); if (s3.FightingForTour) break; }
            s3.StepForTour(60);
            s3.FocusFightForTour(22f);
            yield return Shot("31b_sample2_vee_fight", null, 0.2f);
            // 조작 · 돌격 · 부딪침 (R-126): 셋 대 셋, 중군은 적 중군 공격, 좌 · 우군은 바깥으로 돌아 들어감
            var s4 = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup
            {
                AllyCorps = 3, EnemyCorps = 3, AllyAdvance = false, Seed = 11,
                AllyFormation = Game.Battle.Model.Crowd.CrowdFormations.Wedge, EnemyFormation = Game.Battle.Model.Crowd.CrowdFormations.Line,
            });
            yield return Shot("32_sample2_corps_setup", () => s4, 0.3f);
            s4.StepForTour(1);
            s4.AttackForTour("center", "center");
            s4.MoveForTour("left", 4f, 34f);
            s4.MoveForTour("right", 56f, 34f);
            s4.SelectForTour("center");
            s4.StepForTour(60);
            s4.FocusArmyForTour(0, 40f);
            yield return Shot("32b_sample2_corps_move", null, 0.2f);
            s4.AttackForTour("left", "left");
            s4.AttackForTour("right", "right");
            guard = 0;
            while (guard++ < 600 && !s4.ImpactForTour) s4.StepForTour(1);
            s4.FocusFightForTour(12f);
            for (int i = 0; i < 8; i++) { yield return Shot($"32i_sample2_impact_{i:00}", null, 0f); s4.StepForTour(1); }
            s4.StepForTour(80);
            s4.FocusArmyForTour(0, 40f);
            yield return Shot("32c_sample2_corps_fight", null, 0.2f);
            // [전체] 고르기 · 땅 누르기: 우리 부대마다 노란 고리, 땅마다 흰 목표 고리 (2026-11-21 사용자)
            var s5 = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyCorps = 3, EnemyCorps = 3, AllyAdvance = false, Seed = 11 });
            yield return Shot("33_sample2_all_setup", () => s5, 0.2f);
            s5.StepForTour(1);
            s5.SelectAllAndTapForTour(30f, 28f);
            s5.StepForTour(10);
            s5.FocusArmyForTour(0, 38f);
            yield return Shot("33b_sample2_all_move", null, 0.2f);
            // 말 탄 총대장이 달리는 모습 (말 다리 넷, 2026-11-21 사용자) — 1틱 간격, 카메라가 따라감
            for (int i = 0; i < 6; i++) { s5.StepForTour(1); s5.FocusGeneralForTour(5f); yield return Shot($"33h_sample2_horse_{i:00}", null, 0f); }
            // 병종 · 상성 (R-127): 기병 돌격 → 창병 (받아치기), 궁병 화살, 기병 말 다리
            var s6 = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup
            {
                AllyCorps = 3, EnemyCorps = 3, AllyAdvance = false, EnemyAdvance = true, Seed = 12,
                AllyTroops = SampleBattle2Screen.Preset("mixed"), EnemyTroops = new[] { "spearman", "infantry", "archer" },
                AllyFormation = Game.Battle.Model.Crowd.CrowdFormations.Thick, EnemyFormation = Game.Battle.Model.Crowd.CrowdFormations.Line,
            });
            yield return Shot("34_sample2_troops_setup", () => s6, 0.2f);
            s6.StepForTour(1);
            s6.AttackForTour("left", "left");
            s6.StepForTour(50);
            s6.FocusArmyForTour(0, 30f);
            yield return Shot("34b_sample2_troops_arrows", null, 0.2f);
            for (int i = 0; i < 6; i++) { s6.StepForTour(1); yield return Shot($"34c_sample2_cavalry_{i:00}", null, 0f); }
            s6.StepForTour(60);
            s6.FocusFightForTour(18f);
            yield return Shot("34d_sample2_troops_fight", null, 0.2f);
            // 사기 · 퇴각 (R-128): V자로 두툼을 감싸 무너뜨리고, 무너진 적이 도망치는 모습
            var s7 = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup
            {
                AllyFormation = Game.Battle.Model.Crowd.CrowdFormations.Vee, EnemyFormation = Game.Battle.Model.Crowd.CrowdFormations.Thick, Seed = 1,
            });
            yield return Shot("35_sample2_rout_setup", () => s7, 0.2f);
            guard = 0;
            while (guard++ < 600 && !s7.EnemyRoutedForTour) s7.StepForTour(1);
            s7.FocusFightForTour(24f);
            yield return Shot("35b_sample2_rout_start", null, 0.2f);
            s7.StepForTour(25);
            yield return Shot("35c_sample2_rout_flee", null, 0.2f);
            // 조작 화면 (R-129): 이름표 · 미니맵 · 부대 원형 메뉴 · 예약 이동
            var s8 = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyCorps = 3, EnemyCorps = 3, AllyAdvance = false, Seed = 11,
                AllyTroops = SampleBattle2Screen.Preset("mixed"), EnemyTroops = SampleBattle2Screen.Preset("mixed") });
            yield return Shot("36_sample2_ui_setup", () => s8, 0.2f);
            s8.StepForTour(1);
            s8.FocusArmyForTour(0, 34f);
            s8.OpenCommandForTour("left", "move"); // 조작 화면 (R-132): 원형 메뉴 대신 아래 명령 줄 · 세부 줄
            yield return Shot("36b_sample2_ui_menu", null, 0.4f);
            s8.QueueForTour("left", new[] { 8f, 26f, 8f, 34f, 18f, 38f });
            s8.StepForTour(20);
            yield return Shot("36c_sample2_ui_queue", null, 0.3f);
            // 병사 머리 위 상태 표시 (R-152): 우리 = 사기 충만 ↑ · 공격 강화 칼 · 방어 강화 방패, 적 = 혼란 동그라미 · 사기 저하 ↓ + 패닉 ‼ · 강행군 »
            var smk = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyCorps = 3, EnemyCorps = 3, AllyAdvance = false, EnemyAdvance = false, Seed = 13,
                AllyTroops = SampleBattle2Screen.Preset("mixed"), EnemyTroops = SampleBattle2Screen.Preset("mixed") });
            yield return Shot("37m_marks_setup", () => smk, 0.2f);
            smk.MarksForTour();
            smk.StepForTour(2);
            smk.FocusArmyForTour(0, 20f);
            yield return Shot("37m_marks_ally", null, 0.3f);
            foreach (var (team, idx, tag, des) in new[] { (0, 0, "ally0_inspired", false), (0, 1, "ally1_attack", false), (0, 2, "ally2_defense", false),
                (1, 0, "enemy0_confused", false), (1, 1, "enemy1_moraledown", false), (1, 1, "enemy1_panic", true), (1, 2, "enemy2_march", false) })
            {
                smk.FocusArmyIndexForTour(team, idx, 11f, des);
                yield return Shot("37m_marks_" + tag, null, 0.4f);
            }
            // 스킬 (R-130): 우군 궁병 화살비 (전조 · 떨어짐), 중군 돌격 함성
            var s9 = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyCorps = 3, EnemyCorps = 3, AllyAdvance = false, EnemyAdvance = true, Seed = 11,
                AllyTroops = SampleBattle2Screen.Preset("mixed"), EnemyTroops = SampleBattle2Screen.Preset("mixed") });
            yield return Shot("37_sample2_skill_setup", () => s9, 0.2f);
            // 다가오는 적이 사거리(14칸) 안에 들 때까지 기다렸다가 화살비
            bool rained = false;
            Vector2 rainAt = Vector2.zero;
            for (int w = 0; w < 60 && !rained; w++)
            {
                s9.StepForTour(5);
                rainAt = s9.EnemyNearForTour("right");
                rained = s9.SkillForTour("right", Game.Battle.Model.Crowd.CrowdBattle.ArrowRain, rainAt.x, rainAt.y);
            }
            s9.SkillForTour("center", Game.Battle.Model.Crowd.CrowdBattle.WarCry);
            s9.StepForTour(4);
            s9.FocusPointForTour(rainAt.x, rainAt.y - 5f, 22f); // 화살비 떨어질 곳 (붉은 고리 · 날아가는 화살)
            yield return Shot(rained ? "37b_sample2_skill_rain" : "37b_sample2_skill_rain_outOfRange", null, 0.2f);
            s9.StepForTour(12);
            yield return Shot("37c_sample2_skill_landed", null, 0.2f);
            yield return BattleEffects();
            // 테스트 탭 (R-131): 3×3 칸 설정 화면, 그 설정으로 전투
            yield return Shot("38_test_tab", () => new MainScreen("test"), 0.3f);
            var s10 = new SampleBattle2Screen(TestBattleTabView.Setup(_app.Context), startNow: true, returnTab: "test");
            yield return Shot("38b_test_battle", () => s10, 0.3f);
            s10.StepForTour(60);
            s10.FocusArmyForTour(0, 36f);
            yield return Shot("38c_test_battle_moving", null, 0.2f);
            // 조작 화면 (R-132): ① 부대 줄 · ② 명령 줄 · ③ 세부 줄, 경로 그리기, 위임 · 근접 공격 · 후퇴 · 일시정지 · 끝 창
            var s11 = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyCorps = 3, EnemyCorps = 3, AllyAdvance = false, EnemyAdvance = false, Seed = 11,
                AllyTroops = SampleBattle2Screen.Preset("mixed"), EnemyTroops = SampleBattle2Screen.Preset("mixed") }, startNow: true);
            yield return Shot("39_ctl_open", () => s11, 0.3f); // 화면을 먼저 띄운 뒤 카메라 (띄우기 전엔 전장이 없음)
            s11.FocusArmyForTour(0, 46f);
            yield return Shot("39_ctl_all", null, 0.2f);
            s11.StepForTour(1);
            s11.FocusArmyForTour(0, 46f);
            s11.OpenCommandForTour("right", "formation");
            yield return Shot("39b_ctl_formation", null, 0.2f);
            s11.OpenCommandForTour("right", "skill");
            yield return Shot("39c_ctl_skill", null, 0.2f);
            s11.OpenCommandForTour("left", "attack");
            yield return Shot("39d_ctl_attack", null, 0.2f);
            var foe = s11.EnemyNearForTour("left");
            s11.FocusPointForTour(14f, 30f, 40f); // 그린 길이 보이게
            s11.DrawPathForTour("left", new[] { 14f, 22f, 6f, 28f, 5f, 36f, foe.x, foe.y }, false);
            yield return Shot("39e_ctl_path_drawing", null, 0.2f);
            s11.ReleasePathForTour();
            s11.StepForTour(40);
            yield return Shot("39f_ctl_path_moving", null, 0.2f);
            s11.PressForTour("center", "delegate");
            s11.PressForTour("right", "nearest");
            s11.StepForTour(80);
            s11.SelectForTour("center");
            s11.FocusArmyForTour(0, 40f);
            yield return Shot("39g_ctl_delegate_nearest", null, 0.2f);
            s11.PressForTour(null, "retreat");
            s11.StepForTour(25);
            s11.FocusArmyForTour(0, 46f);
            yield return Shot("39h_ctl_retreat", null, 0.2f);
            s11.PauseForTour(true);
            yield return Shot("39i_ctl_paused", null, 0.2f);
            s11.PauseForTour(false);
            s11.PressForTour(null, "delegate");
            for (int w = 0; w < 40 && !s11.OverForTour; w++) s11.StepForTour(100);
            yield return Shot("39j_ctl_result", null, 0.4f);
            // 지형 (R-133): 맵마다 전체 · 가까이 · 진군 뒤
            yield return Shot("40_test_tab_maps", () => new MainScreen("test"), 0.3f);
            if (IncludeMaps) // 평원이 아닌 맵 (맵 작업 때만, 2026-11-29 사용자: 지금은 평원만)
            {
                yield return Shot("40b_map_view_river", () => new MapViewScreen("crowd_river"), 0.6f); // 맵 보기 (부대 없이)
                yield return Shot("40c_map_view_hills", () => new MapViewScreen("crowd_highland"), 0.6f);
                string[] maps = { "crowd_highland", "crowd_gorge", "crowd_river", "crowd_marsh", "crowd_forest", "crowd_pass" };
                for (int mi = 0; mi < maps.Length; mi++)
                {
                    var units = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                    {
                        new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 0, Troop = "cavalry", Formation = "wedge" },
                        new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Commander = true },
                        new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 2, Troop = "spearman", Formation = "thick" },
                        new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 2, Col = 1, Troop = "archer" },
                    };
                    var foes = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>();
                    foreach (var u in units) foes.Add(new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = u.Row, Col = u.Col, Troop = u.Troop, Formation = u.Formation, Commander = u.Commander });
                    var sm = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = units, EnemyUnits = foes, AllyAdvance = false, EnemyAdvance = true, Seed = 5,
                        Terrain = TestBattleTabView.TerrainOf(_app.Context, maps[mi]) }, startNow: true);
                    string tag = $"41{(char)('a' + mi)}_map_{maps[mi]}";
                    yield return Shot(tag + "_0open", () => sm, 0.5f);
                    sm.StepForTour(1);
                    sm.FocusPointForTour(30f, 50f, 70f);
                    yield return Shot(tag + "_1whole", null, 0.3f);
                    sm.FocusArmyForTour(0, 22f);
                    yield return Shot(tag + "_2near", null, 0.3f);
                    sm.PressForTour(null, "advance");
                    sm.StepForTour(260);
                    sm.FocusArmyForTour(0, 34f);
                    yield return Shot(tag + "_3advance", null, 0.3f);
                    sm.FocusArmyForTour(0, 14f); // 가까이: 나무 · 바위 사이로 비켜 가는지 (R-134)
                    yield return Shot(tag + "_4close", null, 0.3f);
                    if (maps[mi] == "crowd_gorge" || maps[mi] == "crowd_forest")
                    {
                        // 진형 그대로 이동 (막힌 병사는 지름길로, R-137) · 뒤 궁병은 [행군 이동] (R-136)
                        sm.MoveForTour("middle_center", 30f, 86f);
                        sm.MoveForTour("front_left", 30f, 86f);
                        sm.MoveForTour("front_right", 30f, 86f);
                        sm.MoveForTour("back_center", 30f, 86f, march: true);
                        sm.StepForTour(120);
                        sm.FocusArmyForTour(0, 30f);
                        yield return Shot(tag + "_5move", null, 0.3f);
                        sm.StepForTour(200);
                        sm.FocusArmyForTour(0, 30f);
                        yield return Shot(tag + "_6move_later", null, 0.3f);
                    }
                }
            }

            // 장수 성향 (R-138): 왼쪽 맹장(선봉) · 가운데 장수 · 오른쪽 책사(멀리 뒤)
            {
                var gu = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 0, Troop = "infantry", General = "warrior" },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", General = "standard", Commander = true },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 2, Troop = "infantry", General = "strategist" },
                };
                var ge = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>();
                foreach (var u in gu) ge.Add(new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = u.Row, Col = u.Col, Troop = u.Troop, Commander = u.Commander });
                var sgn = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = gu, EnemyUnits = ge, AllyAdvance = false, EnemyAdvance = true, Seed = 9,
                    Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_plain") }, startNow: true);
                yield return Shot("42_generals_open", () => sgn, 0.4f);
                sgn.StepForTour(1);
                sgn.FocusArmyForTour(0, 52f); // 세 부대 모두: 맹장은 대열 앞, 책사는 멀리 뒤
                yield return Shot("42b_generals_roles", null, 0.3f);
                sgn.FocusPlaceGeneralForTour("front_left", 14f);
                yield return Shot("42b_generals_warrior", null, 0.3f);
                sgn.FocusPlaceGeneralForTour("front_right", 14f);
                yield return Shot("42b_generals_strategist", null, 0.3f);
                // R-144 · R-145: 맹장 체력 15% (물러남 30%) → 대열 안으로 빠졌다가 (맞지 않으면) 회복해 80%에 다시 앞줄 — 싸우기 전이라 끝까지 보임
                sgn.WoundGeneralForTour("front_left", 15);
                sgn.StepForTour(15);
                sgn.FocusPlaceGeneralForTour("front_left", 14f);
                yield return Shot("42e_generals_warrior_pulled_back", null, 0.3f);
                sgn.StepForTour(250);
                sgn.FocusPlaceGeneralForTour("front_left", 14f);
                yield return Shot("42e_generals_warrior_healed_front", null, 0.3f);
                sgn.FocusPlaceGeneralForTour("front_center", 16f);
                yield return Shot("42f_generals_standard_middle", null, 0.3f);
                sgn.PressForTour(null, "advance");
                for (int w = 0; w < 400 && !sgn.FightingForTour; w++) sgn.StepForTour(2);
                sgn.StepForTour(15);
                sgn.FocusPlaceGeneralForTour("front_left", 16f);
                yield return Shot("42c_generals_fight", null, 0.3f);
                // 물러나 지휘: 맹장 체력 55% → 앞줄 바로 뒤로 (적 쪽을 본 채), "지휘"
                sgn.WoundGeneralForTour("front_left", 15);
                for (int k = 0; k < 4; k++) { sgn.StepForTour(5); sgn.FocusPlaceGeneralForTour("front_left", 14f); yield return Shot($"42d_generals_commanding_{k}", null, 0.1f); }
            }

            // 공수 교대 (R-139): 고지전 수비 = 맵을 뒤집어 우리가 꼭대기, 적이 올라온다
            if (IncludeMaps)
            {
                var du = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "spearman", Formation = "thick", Commander = true },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Troop = "archer", General = "strategist" },
                };
                var de = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 0, Troop = "infantry", General = "warrior" },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Commander = true },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 2, Troop = "infantry" },
                };
                var sd = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = du, EnemyUnits = de, AllyAdvance = false, EnemyAdvance = true, Seed = 13,
                    Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_highland", true) }, startNow: true);
                yield return Shot("43_defend_open", () => sd, 0.4f);
                sd.StepForTour(1);
                sd.FocusArmyForTour(0, 40f);
                yield return Shot("43b_defend_heights", null, 0.3f);
                sd.StepForTour(450);
                sd.FocusArmyForTour(0, 34f);
                yield return Shot("43c_defend_enemy_climbing", null, 0.3f);
                // R-143 높이: 비탈을 오르는 적은 느려 대열이 늘어지고, 꼭대기 궁병은 멀리서 쏜다
                sd.StepForTour(200);
                sd.FocusArmyForTour(1, 34f);
                yield return Shot("43d_height_climb_slow", null, 0.3f);
                sd.StepForTour(150); // 적이 꼭대기 궁병 사거리에 들어올 때
                sd.FocusArmyForTour(0, 40f);
                yield return Shot("43e_height_archers_far", null, 0.3f);
            }
            // 공성 (R-140): 성문 앞에 모여 치고, 부서지면 들어간다
            if (IncludeMaps)
            {
                var su = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Count = 120, Commander = true, General = "warrior" },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Troop = "archer" },
                };
                var se = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "spearman", Commander = true },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 2, Col = 0, Troop = "archer" },
                };
                var ss = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = su, EnemyUnits = se, AllyAdvance = true, Seed = 17,
                    Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_siege") }, startNow: true);
                yield return Shot("44_siege_open", () => ss, 0.5f);
                ss.StepForTour(1);
                ss.FocusPointForTour(30f, 62f, 50f);
                yield return Shot("44b_siege_castle", null, 0.3f);
                ss.StepForTour(420);
                ss.FocusPointForTour(30f, 60f, 22f);
                yield return Shot("44c_siege_at_gate", null, 0.3f);
                for (int w = 0; w < 100 && !ss.GateOpenForTour; w++) ss.StepForTour(10);
                ss.StepForTour(80);
                ss.FocusPointForTour(30f, 66f, 26f);
                yield return Shot("44d_siege_inside", null, 0.3f);
                // R-142: 성문으로 들어가도 성벽 위로 올라서지 않음 (성벽 위는 계단으로만)
                ss.StepForTour(150);
                ss.FocusPointForTour(30f, 63f, 18f);
                yield return Shot("44e_siege_wall_after", null, 0.3f);
            }
            // 공성전 맵 3개 (원격 PR #282): 맵 보기 (성 전체) · 성문 앞 · 부서진 뒤
            if (IncludeMaps)
            foreach (var sm in new[] { "crowd_siege_plain", "crowd_siege_river", "crowd_siege_mountain" })
            {
                yield return Shot("45_" + sm + "_view", () => new MapViewScreen(sm), 0.6f);
                var su2 = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Count = 120, Commander = true, General = "warrior" },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Troop = "archer" },
                };
                var se2 = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "spearman", Commander = true },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 2, Col = 0, Troop = "archer" },
                };
                var sb2 = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = su2, EnemyUnits = se2, AllyAdvance = true, Seed = 19,
                    Terrain = TestBattleTabView.TerrainOf(_app.Context, sm) }, startNow: true);
                yield return Shot("45_" + sm + "_0open", () => sb2, 0.5f);
                for (int w = 0; w < 120 && !sb2.GateHitForTour; w++) sb2.StepForTour(10);
                sb2.StepForTour(30);
                sb2.FocusGateForTour(22f);
                yield return Shot("45_" + sm + "_1gate", null, 0.3f);
                for (int w = 0; w < 200 && !sb2.GateOpenForTour; w++) sb2.StepForTour(10);
                sb2.StepForTour(80);
                sb2.FocusGateForTour(28f);
                yield return Shot("45_" + sm + "_2inside", null, 0.3f);
            }
            // R-142: 원진 맹장 = 원 가운데, 크게 다쳐도 부대가 버티면 "장수 부상" (맵 끝까지 안 감), 대기 중 진형 바꾸면 바로 바뀜
            {
                var cu = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Count = 150, Formation = "circle", General = "warrior", Commander = true },
                };
                var ce = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Count = 150, Commander = true },
                };
                var sc = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = cu, EnemyUnits = ce, AllyAdvance = false, EnemyAdvance = true, Seed = 23,
                    Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_plain") }, startNow: true);
                yield return Shot("46_circle_open", () => sc, 0.4f);
                sc.StepForTour(1);
                sc.FocusPlaceGeneralForTour("front_center", 22f);
                yield return Shot("46a_circle_general_middle", null, 0.3f);
                for (int w = 0; w < 400 && !sc.FightingForTour; w++) sc.StepForTour(2);
                sc.StepForTour(20);
                sc.FocusPlaceGeneralForTour("front_center", 22f);
                yield return Shot("46b_circle_fight", null, 0.3f);
                sc.WoundGeneralForTour("front_center", 15);
                for (int k = 0; k < 3; k++) { sc.StepForTour(30); sc.FocusPlaceGeneralForTour("front_center", 22f); yield return Shot($"46c_general_wounded_{k}", null, 0.1f); }

                var fu = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Count = 120, Formation = "line", Commander = true },
                };
                var fe = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Commander = true },
                };
                var sf = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = fu, EnemyUnits = fe, AllyAdvance = false, EnemyAdvance = false, Seed = 29,
                    Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_plain") }, startNow: true);
                yield return Shot("46d_formation_hold", () => sf, 0.4f);
                sf.StepForTour(150);
                sf.FocusArmyForTour(0, 30f);
                yield return Shot("46d_formation_hold_line", null, 0.3f);
                sf.FormationForTour("front_center", "circle");
                for (int k = 0; k < 3; k++) { sf.StepForTour(20); sf.FocusArmyForTour(0, 30f); yield return Shot($"46e_formation_now_{k}", null, 0.1f); }
            }
            // 공성 명령 (R-145): 치는 쪽 — 충차 · 사다리 · 성벽 쏘기 · 돌입 대기, 지키는 적은 AI (궁병 · 창병 성벽, 보병 문 막기)
            if (IncludeMaps)
            {
                var au = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Count = 120, Commander = true, General = "warrior" },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 0, Troop = "spearman", Count = 90 },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 2, Troop = "cavalry", Count = 60 },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Troop = "archer", Count = 90, General = "strategist" },
                };
                var ae = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Commander = true },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 0, Troop = "spearman" },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Troop = "archer" },
                };
                var sa = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = au, EnemyUnits = ae, AllyAdvance = false, EnemyAdvance = true, Seed = 31,
                    Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_siege") }, startNow: true);
                yield return Shot("47_siege_attack_open", () => sa, 0.5f);
                sa.SiegeForTour("front_center", "ram");
                sa.SiegeForTour("front_left", "ladder");
                sa.SiegeForTour("front_right", "waitBreach");
                sa.SiegeForTour("middle_center", "shootWall");
                sa.SelectForTour("front_left");
                yield return Shot("47a_siege_attack_commands", null, 0.3f);
                sa.StepForTour(350);
                sa.FocusLadderForTour(16f);
                yield return Shot("47b_siege_ladder", null, 0.3f);
                sa.StepForTour(60);
                sa.FocusLadderForTour(16f);
                yield return Shot("47b_siege_ladder_2", null, 0.3f);
                sa.FocusGateForTour(18f);
                yield return Shot("47c_siege_ram", null, 0.3f);
                sa.FocusGateForTour(34f);
                yield return Shot("47d_siege_walls", null, 0.3f);
                for (int w = 0; w < 300 && !sa.BreachedForTour && !sa.OverForTour; w++) sa.StepForTour(10);
                sa.StepForTour(40);
                sa.FocusGateForTour(26f);
                yield return Shot("47e_siege_breach_field_commands", null, 0.3f);
            }
            // 공성 명령 (R-145): 지키는 쪽 (맵을 뒤집어 우리가 성 안) — 성벽 배치 · 성벽 지키기 · 문 막기, 치는 적은 AI
            if (IncludeMaps)
            {
                var du2 = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Commander = true },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 0, Troop = "spearman" },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Troop = "archer" },
                };
                var de2 = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Count = 120, Commander = true },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 0, Troop = "spearman", Count = 90 },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Troop = "archer", Count = 90 },
                };
                var sdf = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = du2, EnemyUnits = de2, AllyAdvance = false, EnemyAdvance = true, Seed = 37,
                    Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_siege", true) }, startNow: true);
                yield return Shot("48_siege_defend_open", () => sdf, 0.5f);
                sdf.SiegeForTour("middle_center", "wall");
                sdf.SiegeForTour("front_left", "wall");
                sdf.SiegeForTour("front_center", "brace");
                yield return Shot("48a_siege_defend_commands", null, 0.3f);
                sdf.StepForTour(400);
                sdf.FocusGateForTour(30f);
                yield return Shot("48b_siege_defend_walls", null, 0.3f);
                sdf.StepForTour(200);
                sdf.FocusLadderForTour(16f);
                yield return Shot("48c_siege_defend_ladder", null, 0.3f);
                sdf.FocusGateForTour(18f);
                yield return Shot("48d_siege_defend_gate", null, 0.3f);
            }
            // 출격 (R-153): 지키는 쪽은 자기 성문을 지나감 — 기병 [출격], 성문은 닫힌 채
            if (IncludeMaps)
            {
                var su = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Commander = true },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 0, Troop = "cavalry" },
                };
                var se = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Commander = true },
                };
                var sso = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = su, EnemyUnits = se, AllyAdvance = false, EnemyAdvance = false, Seed = 41,
                    Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_siege", true) }, startNow: true);
                yield return Shot("48e_sortie_open", () => sso, 0.5f);
                sso.SelectForTour("middle_left");
                yield return Shot("48f_sortie_commands", null, 0.3f);
                sso.SiegeForTour("middle_left", "sortie");
                sso.StepForTour(500);
                sso.FocusGateForTour(26f);
                yield return Shot("48g_sortie_outside", null, 0.3f);
            }
            // 병사꾸미기 · 장수꾸미기 탭 (R-149 · R-150, 개발용): 부위 칸마다 번호 붙은 부품 → 샘플전투2 우리 편 · 장수 (투어가 바꾼 개발용 고르기는 끝나면 되돌림)
            if (IncludeLooks)
            {
                string keep = Game.Unity.Battle3D.DevLooks.Snapshot();
                Game.Unity.Battle3D.DevLooks.Restore("");
                foreach (var cat in LooksTabView.Categories)
                {
                    if (cat == "M") continue;
                    LooksTabView.ShowForTour("infantry", null, cat, null);
                    yield return Shot("50_slooks_infantry_" + cat, () => new MainScreen("looks"), 0.6f);
                }
                foreach (var (troop, cat) in new[] { ("cavalry", "M"), ("cavalry", "H"), ("archer", "B"), ("shieldbearer", "D"), ("spearman", "P") })
                {
                    LooksTabView.ShowForTour(troop, null, cat, null);
                    yield return Shot("50_slooks_" + troop + "_" + cat, () => new MainScreen("looks"), 0.6f);
                }
                // 부위마다 20개 (R-150 원격 추가): 가운데 · 맨 아래까지 스크롤해서 카드 전부
                foreach (var (troop, cat) in new[] { ("infantry", "H"), ("infantry", "A"), ("infantry", "C"), ("infantry", "S"), ("infantry", "P"), ("infantry", "B"), ("infantry", "D"), ("cavalry", "M") })
                    foreach (var (sc, tag) in new[] { (0.5f, "mid"), (0f, "end") })
                    {
                        LooksTabView.ShowForTour(troop, null, cat, null, sc);
                        yield return Shot("50b_slooks_" + troop + "_" + cat + "_" + tag, () => new MainScreen("looks"), 0.8f);
                    }
                LooksTabView.ShowForTour(null, null, null, null);
                foreach (var set in new[] { "armor_brown", "armor_iron", "armor_crimson", "armor_black", "armor_white", "armor_gold" })
                {
                    LooksTabView.PickForTour("infantry", set);
                    LooksTabView.ShowForTour("infantry", null, "set", null);
                    yield return Shot("50_slooks_set_" + set, () => new MainScreen("looks"), 0.6f);
                }
                // 상품 세트 샘플 (2026-11-25): 엽전 · 금괴 × 흰 · 검은 · 황금 · 붉은 — 보병 전부, 궁병 · 창병은 흰색
                foreach (var tier in new[] { "coin", "gem" })
                    foreach (var col in new[] { "white", "black", "gold", "red" })
                        foreach (var troop in col == "white" ? new[] { "infantry", "archer", "spearman" } : new[] { "infantry" })
                        {
                            Game.Unity.Battle3D.DevLooks.Restore("");
                            LooksTabView.PickForTour(troop, "armor_" + tier + "_" + col);
                            LooksTabView.ShowForTour(troop, null, "set", null);
                            yield return Shot("50c_shopset_" + tier + "_" + col + "_" + troop, () => new MainScreen("looks"), 0.6f);
                        }
                Game.Unity.Battle3D.DevLooks.Restore("");
                foreach (var preset in LooksTabView.Presets)
                    foreach (var cat in new[] { "H", "A", "C", "S", "P", "M" })
                    {
                        if (preset != "warrior" && cat != "H") continue;
                        LooksTabView.ShowForTour(null, preset, null, cat);
                        yield return Shot("51_glooks_" + preset + "_" + cat, () => new MainScreen("generalLooks"), 0.6f);
                    }
                foreach (var cat in new[] { "H", "M" })
                    foreach (var (sc, tag) in new[] { (0.5f, "mid"), (0f, "end") })
                    {
                        LooksTabView.ShowForTour(null, "warrior", null, cat, sc);
                        yield return Shot("51b_glooks_warrior_" + cat + "_" + tag, () => new MainScreen("generalLooks"), 0.8f);
                    }
                LooksTabView.ShowForTour(null, null, null, null);
                // 샘플전투2: 우리 보병 = 진홍 세트, 기병 = 기본, 창병 = 금테 / 장수 = 맹장 · 지장 · 책사 (말에 앉은 모습 가까이)
                LooksTabView.PickForTour("infantry", "armor_crimson");
                LooksTabView.PickForTour("spearman", "armor_gold");
                var lu = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 0, Troop = "infantry", Count = 60, General = "warrior" },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "cavalry", Count = 40, Commander = true, General = "standard" },
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 2, Troop = "spearman", Count = 60, General = "strategist" },
                };
                var le = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                {
                    new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "heavyCavalry", Count = 60, Commander = true, General = "warrior" },
                };
                var sl = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = lu, EnemyUnits = le, AllyAdvance = false, EnemyAdvance = false, Seed = 41,
                    Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_plain") }, startNow: true);
                yield return Shot("52_looks_battle_open", () => sl, 0.5f);
                sl.StepForTour(1);
                sl.FocusArmyForTour(0, 22f);
                yield return Shot("52_looks_battle_close", null, 0.3f);
                sl.FocusPlaceGeneralForTour("front_center", 6f);
                yield return Shot("52_looks_battle_cavalry_general", null, 0.3f);
                sl.FocusPlaceGeneralForTour("front_left", 6f);
                yield return Shot("52_looks_battle_warrior", null, 0.3f);
                sl.FocusPlaceGeneralForTour("front_right", 6f);
                yield return Shot("52_looks_battle_strategist", null, 0.3f);
                sl.StepForTour(400);
                sl.FocusFightForTour(10f);
                yield return Shot("52_looks_battle_fight", null, 0.3f);
                Game.Unity.Battle3D.DevLooks.Restore(keep);
            }
            // 부대 하나면 [전체] 없음 (R-139)
            {
                var one = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup
                {
                    AllyUnits = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Commander = true } },
                    EnemyUnits = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Commander = true } },
                    AllyAdvance = false, Seed = 3, Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_plain"),
                }, startNow: true);
                yield return Shot("43d_single_corps", () => one, 0.4f);
            }
            // 진형 길이 (R-157): 진형 6종 200명씩 · 1000명 부대 (평지 전장이 넓어짐)
            {
                var shapes = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup
                {
                    AllyUnits = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 0, Count = 200, Formation = "line", Commander = true }, new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Count = 200, Formation = "thick" }, new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 2, Count = 200, Formation = "thicker" } },
                    EnemyUnits = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 0, Count = 200, Formation = "wedge", Commander = true }, new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Count = 200, Formation = "vee" }, new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 2, Count = 200, Formation = "circle" } },
                    AllyAdvance = false, Seed = 5,
                }, startNow: false);
                yield return Shot("43e_formation_shapes", () => shapes, 0.5f);
                var big = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup
                {
                    AllyUnits = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 0, Count = 1000, Formation = "line", Commander = true }, new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Count = 1000, Formation = "line" }, new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 2, Count = 1000, Formation = "line" } },
                    EnemyUnits = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Count = 1000, Formation = "thick", Commander = true } },
                    AllyAdvance = false, Seed = 6,
                }, startNow: false);
                yield return Shot("43f_formation_1000", () => big, 1.0f);
            }

            // UI 수정 묶음 (2026-11-27 사용자 캡처 10건): 확인 창 좌우 · 영토 [지도 · 내 깃발] · 위아래 바 색 · ⓘ · 테스트 칸 · 장수 상세 · 전투 조작판 · 꾸미기 · 세그먼트 대 · 중 · 소
            {
                Game.Unity.Screens.GroupTabView.Selected["army"] = "general";
                yield return Shot("70a_army_first_entry", () => new MainScreen("general"), 0.05f); // 처음 들어간 직후 고름 표시 (10)
                yield return Shot("70b_army_troop", () => new MainScreen("troop"), 0.3f); // ⓘ 그림 칸 모서리 · 위 세 영역 색 (4)
                _app.Show(new MainScreen("general"));
                yield return null;
                Ui.Confirm(_app.CurrentRoot, Ctx.T("ui.quit.title"), Ctx.T("ui.quit.body"), Ctx.T("ui.quit.yes"), null, (Ctx.T("ui.common.cancel"), null));
                yield return Shot("70c_confirm_two_buttons", null, 0.3f); // 버튼 좌우 (1)
                // 창으로 바뀐 것 (2027-01-02): 세로로 쌓은 버튼 셋 · 닉네임 · 출석
                _app.Show(new MainScreen("general"));
                yield return null;
                Ui.ConfirmWith(_app.CurrentRoot, Ctx.T("ui.settings.guestLogoutTitle"), Ctx.T("ui.settings.guestLogoutBody"), (Ctx.T("ui.settings.linkGoogleFirst"), null, Ui.ConfirmTone.Primary),
                    (Ctx.T("ui.settings.logoutAnyway"), null, Ui.ConfirmTone.Danger), (Ctx.T("ui.common.cancel"), null, Ui.ConfirmTone.Plain));
                yield return Shot("70c2_confirm_three_buttons", null, 0.3f);
                _app.Show(new ProfileScreen());
                yield return null;
                Game.Unity.Screens.NicknamePopup.Open(_app);
                yield return Shot("70c3_nickname_popup", null, 0.3f);
                _app.Show(new MainScreen("territory"));
                yield return null;
                Game.Unity.Screens.AttendancePopup.Open(_app);
                yield return Shot("25b_attendance", null, 1f);
                _app.Show(new MainScreen("practice"));
                yield return null;
                Game.Unity.Screens.PracticeTabView.PickForTour(_app);
                yield return Shot("22d_practice_pick", null, 0.5f);
                _app.Show(new MainScreen("shop"));
                yield return null;
                Game.Unity.Screens.ShopTabView.ExchangeForTour(_app);
                yield return Shot("27d_shop_exchange", null, 0.3f);
                yield return Shot("70d_recruit_gacha", () => new MainScreen("gacha"), 0.3f);
                yield return Shot("70e_recruit_hiring", () => new MainScreen("hiring"), 0.6f); // 대 · 중 · 소 세그먼트 · 정렬 단추 · 빈 목록 (9)
                Game.Unity.Screens.TerritoryTabView.Seg = "map";
                yield return Shot("70f_territory_map", () => new MainScreen("territory"), 0.8f); // [지도 · 내 깃발] · 오른쪽 띠 (2a · 2b)
                Game.Unity.Screens.TerritoryTabView.Seg = "flags";
                yield return Shot("70g_territory_flags", () => new MainScreen("territory"), 0.8f); // 깃발 카드 목록 (2c)
                Game.Unity.Screens.TerritoryTabView.Seg = "map";
                _app.Show(new MainScreen("territory"));
                yield return null;
                Game.Unity.Screens.TerritoryTabView.FlagSheetForTour(_app, _app.CurrentRoot);
                yield return Shot("70h_territory_flag_sheet", null, 0.4f); // 내 땅 판 (2d)
                _app.Show(new MainScreen("territory"));
                yield return null;
                Game.Unity.Screens.TerritoryTabView.PlantSheetForTour(_app, _app.CurrentRoot);
                yield return Shot("70i_territory_plant_sheet", null, 0.4f); // 깃발 꽂기 판 (2d)
                yield return Shot("70j_test_grid", () => new MainScreen("test"), 0.3f); // 3×3 칸 구분 (5)
                string firstGeneral = Ctx.State.Generals.Count > 0 ? Ctx.State.Generals[0].GeneralId : null;
                if (firstGeneral != null) yield return Shot("70k_general_detail", () => new GeneralScreen(firstGeneral), 0.3f); // 장수 카드 · 넘기기 · 세그먼트 폭 (6)
                var cos = new Game.Unity.Screens.CosmeticScreen("infantry");
                yield return Shot("70l_cosmetic_top", () => cos, 0.4f); // 공통 자원 바 · ⓘ · 아이콘 (8)
                cos.ScrollAndTryForTour(0.35f, 4);
                yield return Shot("70m_cosmetic_scrolled_try", null, 0.4f); // 내려서 입어 보기 → 스크롤 · 미리보기 그대로 (8a)
                yield return Shot("70n_shop", () => new MainScreen("shop"), 0.3f);
                yield return Shot("70o_codex", () => new MainScreen("codex"), 0.3f);
                yield return Shot("70p_settings", () => new SettingsScreen(), 0.3f);
                yield return Shot("70q_parts_tabs", () => { Game.Unity.Screens.PartsTabView.Pick("tabs", "tabs.art"); return new MainScreen("parts"); }, 0.4f);
                yield return Shot("70r_parts_minor", () => { Game.Unity.Screens.PartsTabView.Pick("tabs", "tabs.minor"); return new MainScreen("parts"); }, 0.4f);
                // 전투 조작판 (7): 부대 셋 (장수 이름 · 병종 아이콘) · 위임 불 · [전체] · 명령 아이콘 · 스킬 선택지
                var fight = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup
                {
                    AllyUnits = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                    {
                        new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 0, Troop = "spearman", General = "standard" },
                        new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Troop = "cavalry", General = "warrior", Commander = true },
                        new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 2, Troop = "archer", General = "standard" },
                    },
                    EnemyUnits = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Commander = true } },
                    AllyAdvance = false, Seed = 7,
                }, startNow: true);
                yield return Shot("70s_battle_panel", () => fight, 0.4f);
                fight.OpenCommandForTour("middle_left", "skill");
                yield return Shot("70t_battle_skill", null, 0.3f);
                fight.PressForTour("middle_left", "delegate");
                fight.OpenCommandForTour("middle_left", "move");
                yield return Shot("70u_battle_delegate_move", null, 0.3f);
                fight.SelectAllForTour();
                yield return Shot("70v_battle_all", null, 0.3f);
            }

            // UI 수정 2차 (2026-11-27): 소분류 꽉 참 · 편성 제목 · 위임 끄면 대기 (R-158) · 고르기 안내 띠 · [✕ 취소] · [예약 끝 (n곳)] · 버튼 뒤 아이콘 가운데
            {
                Game.Unity.Screens.CodexScreen.Tab = "generals";
                yield return Shot("71a_codex_generals", () => new MainScreen("codex"), 0.3f);
                Game.Unity.Screens.CodexScreen.Tab = "secrets";
                yield return Shot("71b_codex_secrets", () => new MainScreen("codex"), 0.3f);
                Game.Unity.Screens.CodexScreen.Tab = "generals";
                Game.Unity.Screens.FormationTabView.BoardOpen = false;
                yield return Shot("71c_formation_title", () => new MainScreen("formation"), 0.3f);
                var s2b = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup
                {
                    AllyUnits = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec>
                    {
                        new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 0, Troop = "spearman", General = "standard" },
                        new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Troop = "cavalry", General = "warrior", Commander = true },
                        new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 2, Troop = "archer", General = "standard" },
                    },
                    EnemyUnits = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Commander = true } },
                    AllyAdvance = false, Seed = 7,
                }, startNow: true);
                yield return Shot("71d_battle_start", () => s2b, 0.3f);
                s2b.PressForTour("middle_center", "delegate"); // 위임 켬 → AI가 움직임
                s2b.StepForTour(60);
                s2b.SelectForTour("middle_center");
                yield return Shot("71e_battle_delegated_moving", null, 0.2f);
                s2b.PressForTour("middle_center", "delegate"); // 위임 끔 → 대기 (R-158)
                s2b.StepForTour(40);
                yield return Shot("71f_battle_delegate_off_hold", null, 0.2f);
                s2b.PickForTour("middle_left", "move");
                yield return Shot("71g_battle_pick_move_band", null, 0.3f); // 안내 띠 + [✕ 취소]만
                s2b.QueueForTour("middle_right", new[] { 8f, 26f, 8f, 34f, 18f, 38f });
                yield return Shot("71h_battle_queue_band", null, 0.3f); // [✕ 취소] · [예약 끝 (3곳)]
                s2b.OpenCommandForTour("middle_right", "skill");
                yield return Shot("71i_battle_icons_centered", null, 0.3f); // 버튼 뒤 아이콘 가운데
            }

            // 편성 새 방식 2단계 (R-159): 3 × 3 판 · 고른 군단 — 대장군으로 잠시 올려 자동 편성한 판 (찍은 뒤 되돌림)
            {
                int keepLv = Ctx.State.LordLevel;
                Ctx.DiscardFormationDraft();
                Game.Unity.Screens.FormationTabView.Selected = -1;
                yield return Shot("73a_formation_board", () => new MainScreen("formation"), 0.3f);
                Ctx.State.LordLevel = 21;
                Ctx.Formation.AutoFill();
                yield return Shot("73b_formation_board_full", () => new MainScreen("formation"), 0.3f);
                Game.Unity.Screens.FormationTabView.Selected = 1;
                Game.Unity.Screens.FormationTabView.OpenSheet = true;
                yield return Shot("73c_formation_selected", () => new MainScreen("formation"), 0.3f);
                Ctx.DiscardFormationDraft();
                Ctx.State.LordLevel = keepLv;
                Game.Unity.Screens.FormationTabView.Selected = -1;
            }

            // UI 수정 3차 (2026-11-28): 테스트 탭 맵 분류 [야전 · 성새전 · 수상전]
            {
                TestBattleTabView.MapCategory = "siege";
                yield return Shot("72a_test_maps_siege", () => new MainScreen("test"), 0.3f);
                TestBattleTabView.MapCategory = "naval";
                yield return Shot("72b_test_maps_naval", () => new MainScreen("test"), 0.3f);
                TestBattleTabView.MapCategory = null;
                yield return Shot("72c_test_maps_field", () => new MainScreen("test"), 0.3f);
            }

            // 묶음 A 깃발전 (R-161 ~ R-169, 2026-11-28): 시험 탭 깃발전 · 화계 · 매복 · 함정 · 깃발 게이지 · 영지 결과 고르기 · 수비판 · 정찰 · 공격 화면
            {
                bool keepFlag = TestBattleSetup.FlagBattle; string keepTraps = TestBattleSetup.Traps;
                TestBattleSetup.FlagBattle = true; TestBattleSetup.Traps = "both";
                yield return Shot("74a_test_flag_mode", () => new MainScreen("test"), 0.3f);
                TestBattleSetup.FlagBattle = keepFlag; TestBattleSetup.Traps = keepTraps;

                var CU = (System.Func<int, int, string, int, bool, Game.Battle.Model.Crowd.CrowdUnitSpec>)((r, c, troop, n, cmd) => new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = r, Col = c, Troop = troop, Count = n, Commander = cmd, Behavior = Game.Battle.Model.Crowd.CrowdUnitSpec.Behaviors.Delegate });
                if (IncludeMaps) // 숲 판 (화계 · 매복은 숲 · 풀에서만) — 맵 작업 때만
                {
                    var fa = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { CU(0, 1, "infantry", 160, true), CU(0, 0, "cavalry", 80, false), CU(1, 1, "archer", 120, false) };
                    foreach (var u in fa) u.Behavior = Game.Battle.Model.Crowd.CrowdUnitSpec.Behaviors.Hold;
                    fa[2].General = "strategist";
                    var fe = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { CU(1, 1, "spearman", 140, true), CU(0, 0, "infantry", 100, false), CU(0, 2, "archer", 80, false) };
                    fe[1].Ambush = true;
                    var fsetup = new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = fa, EnemyUnits = fe, AllyAdvance = false, EnemyAdvance = false, Seed = 43, FlagBattle = true,
                        Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_forest") };
                    fsetup.Traps = TestBattleTabView.TrapsBefore(_app.Context, fsetup, Game.Battle.Model.Crowd.CrowdBattle.Enemy, "both");
                    var fb = new SampleBattle2Screen(fsetup, startNow: true);
                    yield return Shot("74b_flag_battle_start", () => fb, 0.5f);
                    fb.FocusFlagForTour(34f);
                    yield return Shot("74c_flag_camp", null, 0.3f); // 진지 깃발 · 원 (매복은 안 보임)
                    var fire = fb.AreaSkillForTour(Game.Battle.Model.Crowd.CrowdBattle.FireAttack);
                    if (fire.HasValue)
                    {
                        fb.StepForTour(40);
                        fb.FocusPointForTour(fire.Value.x, fire.Value.y, 26f);
                        yield return Shot("74d_fire_spreads", null, 0.3f);
                        fb.StepForTour(160);
                        fb.FocusPointForTour(fire.Value.x, fire.Value.y, 26f);
                        yield return Shot("74e_fire_burnt", null, 0.3f);
                    }
                    fb.DelegateAllForTour();
                    for (int k = 0; k < 4; k++) { fb.StepForTour(k == 0 ? 150 : 300); if (k < 2) fb.FocusFrontForTour(30f); else fb.FocusFlagForTour(30f); yield return Shot($"74f_flag_push_{k}", null, 0.2f); } // 앞선 부대 (함정 · 매복 드러남) → 깃발 (게이지)
                }

                // 영지 깃발전 결과: 이기면 [깃발 뺏기][깃발 없애기]
                var wa = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { CU(0, 1, "infantry", 300, true), CU(0, 0, "cavalry", 200, false), CU(0, 2, "spearman", 200, false) };
                var we = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { CU(1, 1, "infantry", 40, true) };
                var tw = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = wa, EnemyUnits = we, AllyAdvance = false, EnemyAdvance = false, Seed = 47, FlagBattle = true,
                    Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_plain") }, startNow: true, returnTab: "territory") { Finish = (b, act) => { } };
                yield return Shot("74g_territory_flag_battle", () => tw, 0.4f);
                tw.RunToEndForTour();
                yield return Shot("74h_territory_result_choice", null, 0.6f);

                // 수비판 · 남의 깃발 정찰 · 깃발 공격 화면
                var comps = Ctx.State.CompositionsFor(null);
                var gids = new System.Collections.Generic.List<string>();
                foreach (var c in comps) if (c.GeneralId != null && gids.Count < 3) gids.Add(c.GeneralId);
                GeoPoint here = FakeLocationService.Default;
                var fdefs = Ctx.Territory.Flags;
                var snap = TerritoryDefenses.SnapshotGenerals(Ctx.Defs, Ctx.State, gids, out _);
                if (snap != null && gids.Count > 0)
                {
                    snap.Version = 2;
                    snap.Board = new DefenseBoard
                    {
                        Places = { new Game.Battle.Model.Crowd.CrowdBoardPlace { GeneralId = gids[0], Row = 1, Col = 1, Stance = Game.Battle.Model.Crowd.CrowdStances.Guard } },
                        Traps = { new BoardTrap { Kind = Game.Battle.Model.Crowd.CrowdTrapKinds.Pit, X = Game.Foundation.Math.Fix.FromInt(30), Y = Game.Foundation.Math.Fix.FromInt(64) } },
                    };
                    if (gids.Count > 1) snap.Board.Places.Add(new Game.Battle.Model.Crowd.CrowdBoardPlace { GeneralId = gids[1], Row = 0, Col = 0, Stance = Game.Battle.Model.Crowd.CrowdStances.Hold, Ambush = true });
                    var mineFlag = new TerritoryOwner { RegionId = FlagDefs.KeyOf(fdefs.CellOf(here)), OwnerAccountId = Ctx.AccountId, GeneralIds = gids, GeneralId = gids[0], RadiusM = 3000, MapId = "crowd_forest", Defense = snap };
                    yield return Shot("74i_defense_board", () => new Game.Unity.Screens.FlagBoardScreen(mineFlag), 0.4f);
                    var rivalFlag = new TerritoryOwner { RegionId = FlagDefs.KeyOf(fdefs.CellOf(new GeoPoint(here.LatE6 + 6000, here.LonE6 + 2000))), OwnerAccountId = "bot-2", GeneralIds = gids, GeneralId = gids[0], RadiusM = 3000, MapId = "crowd_pass", Defense = snap };
                    _app.Show(new MainScreen("territory"));
                    yield return null;
                    Game.Unity.Screens.TerritoryTabView.OtherFlagSheetForTour(_app, _app.CurrentRoot, rivalFlag);
                    yield return Shot("74j_rival_flag_scout", null, 0.4f);
                    // 공격 화면은 받아 둔 깃발 목록에서 주인 · 전장을 찾음 → 잠깐 넣었다 뺌
                    var owners = Game.Unity.Screens.TerritoryTabView.Owners;
                    bool added = owners != null && !owners.ContainsKey(rivalFlag.RegionId);
                    if (added) owners[rivalFlag.RegionId] = rivalFlag;
                    yield return Shot("74k_flag_sortie", () => new TerritorySortieScreen(rivalFlag.RegionId, here.ToString(), snap), 0.5f);
                    if (added) owners.Remove(rivalFlag.RegionId);
                }
            }

            // 화면 스타일 비교 (2026-11-27 사용자: 한지 기본 · 어두움 · 나전칠기 · 백자) — 개발 값은 빼고 데이터 값으로 (테마라 꾸미기와 달리 늘 찍음)
            {
                string keepStyle = UiStyle.Current;
                var data = GameDataPaths.Data();
                UiKit.DataOnly = true;
                foreach (var st in new[] { "hanji", "hanjiDark", "najeon", "baekja" })
                {
                    UiStyle.Apply(data, st);
                    UiKit.Load(data);
                    _app.ApplyBackdrop();
                    yield return Shot("60_style_" + st + "_general", () => new MainScreen("general"), 0.3f);
                    yield return Shot("60_style_" + st + "_troop", () => new MainScreen("troop"), 0.2f);
                    yield return Shot("60_style_" + st + "_formation", () => { Game.Unity.Screens.FormationTabView.BoardOpen = false; return new MainScreen("formation"); }, 0.2f);
                    yield return Shot("60_style_" + st + "_cosmetic", () => new Game.Unity.Screens.CosmeticScreen("infantry"), 0.3f);
                    yield return Shot("60_style_" + st + "_sortie", () => { Game.Unity.Screens.PartsTabView.Pick("button", "button.sortie"); return new MainScreen("parts"); }, 0.4f);
                }
                UiKit.DataOnly = false;
                UiStyle.Apply(data, keepStyle);
                UiKit.Load(data);
                _app.ApplyBackdrop();
            }

            _app.ShowMain(); // 첫 사용 탭 (스토리는 숨김)
            Done = true;
            Debug.Log($"화면 캡처 {Saved.Count}장: {_folder}");
        }

        /// <summary>타격 효과 · 스킬 조준선 (2026-12-30 시안 6 · 7): 조준 (쓸 수 있음 · 너무 멂) → 화살비 · 돌격 · 칼 부딪힘 → 화계 조준 · 불.</summary>
        private IEnumerator BattleEffects()
        {
            var fx = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyCorps = 3, EnemyCorps = 3, AllyAdvance = false, EnemyAdvance = true, Seed = 11,
                AllyTroops = SampleBattle2Screen.Preset("mixed"), EnemyTroops = SampleBattle2Screen.Preset("infantry") }, startNow: true);
            yield return Shot("37s_fx_start", () => fx, 0.3f);
            const string rain = Game.Battle.Model.Crowd.CrowdBattle.ArrowRain, fire = Game.Battle.Model.Crowd.CrowdBattle.FireAttack;
            bool near = false;
            for (int w = 0; w < 160 && !near; w++) { fx.StepForTour(5); near = fx.CanRainForTour("right"); }
            fx.PauseForTour(true);
            fx.AimForTour("right", rain);
            yield return Shot("37s_fx_aim_rain", null, 0.3f);
            fx.AimForTour("right", rain, 0f, 9f);
            yield return Shot("37s_fx_aim_far", null, 0.3f);
            fx.AimForTour("right", rain);
            fx.FireAimForTour();
            yield return Advance(fx, 8);
            yield return Shot("37s_fx_rain_flying", null, 0.2f);
            yield return Advance(fx, 14);
            yield return Shot("37s_fx_rain_stuck", null, 0.2f);
            fx.PressForTour("left", "nearest");
            for (int k = 0; k < 400 && !fx.ImpactForTour; k++) yield return Advance(fx, 1);
            fx.FocusArmyIndexForTour(0, 0, 16f);
            for (int k = 0; k < 4; k++) { yield return Advance(fx, 2); yield return Shot("37s_fx_charge_" + k, null, 0.1f); }
            yield return Advance(fx, 25);
            fx.FocusArmyIndexForTour(0, 0, 11f);
            yield return Advance(fx, 4);
            yield return Shot("37s_fx_melee_near", null, 0.1f);
            fx.FocusArmyIndexForTour(0, 0, 30f);
            yield return Advance(fx, 4);
            yield return Shot("37s_fx_melee_far", null, 0.1f);
            // 화계: 숲 판
            var units = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 0, Col = 1, Troop = "infantry", Count = 120, Commander = true, General = "strategist" } };
            var foes = new System.Collections.Generic.List<Game.Battle.Model.Crowd.CrowdUnitSpec> { new Game.Battle.Model.Crowd.CrowdUnitSpec { Row = 1, Col = 1, Troop = "spearman", Count = 140, Commander = true } };
            var wood = new SampleBattle2Screen(new Game.Battle.Model.Crowd.CrowdSetup { AllyUnits = units, EnemyUnits = foes, AllyAdvance = false, EnemyAdvance = true, Seed = 43,
                Terrain = TestBattleTabView.TerrainOf(_app.Context, "crowd_forest") }, startNow: true);
            yield return Shot("37s_fx_wood", () => wood, 0.3f);
            wood.StepForTour(120);
            wood.PauseForTour(true);
            wood.AimForTour(null, fire);
            yield return Shot("37s_fx_aim_fire", null, 0.3f);
            wood.FireAimForTour();
            yield return Advance(wood, 30);
            yield return Shot("37s_fx_fire", null, 0.2f);
            wood.StepForTour(130);
            yield return Shot("37s_fx_fire_burnt", null, 0.2f);
        }

        /// <summary>한 틱마다 한 번씩 그리며 넘긴다 (효과는 그릴 때 생긴다).</summary>
        private static IEnumerator Advance(SampleBattle2Screen battle, int ticks)
        {
            for (int k = 0; k < ticks; k++) { battle.StepForTour(1); yield return null; }
        }

        private IEnumerator Shot(string name, Func<GameScreen> make, float waitSeconds)
        {
            if (make != null)
            {
                try { _app.Show(make()); }
                catch (Exception e) { Debug.LogWarning($"캡처 '{name}' 화면을 열지 못했습니다: {e.Message}"); yield break; }
            }
            yield return null; // 레이아웃
            yield return null;
            if (waitSeconds > 0f) yield return new WaitForSecondsRealtime(waitSeconds);
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(_folder, name + ".png");
            UnityEngine.ScreenCapture.CaptureScreenshot(path);
            Saved.Add(path);
            yield return null; // 파일 쓰기
            yield return null;
        }
    }
}
