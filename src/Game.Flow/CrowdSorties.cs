using System.Collections.Generic;
using Game.Battle.Model.Crowd;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Online;
using Game.Territory;

namespace Game.Flow
{
    /// <summary>
    /// 출진 = 병사 단위 전투 (R-163 · R-166 · R-170 · R-171): 영지 깃발전과 이야기 전투가 같이 쓴다.
    /// 출진 준비(StoryFlow.Prepare)가 만든 군단 · 장수 · 병력을 그대로 쓰고 (CrowdBridge), 전장 = 깃발의 맵 (깃발전) · 스텝의 맵 (이야기).
    /// 깃발전 수비 = 주인의 수비판. 기기 · 서버 같은 코드 — 서버는 명령 기록으로 다시 돌려 확인한다.
    /// </summary>
    public static class CrowdSorties
    {
        /// <summary>깃발의 전장 맵 (모르는 맵이면 기본).</summary>
        public static string MapOf(FlagDefs fd, TerritoryOwner flag) => fd != null && fd.IsMap(flag?.MapId) ? flag.MapId : fd?.DefaultMap ?? "crowd_plain";

        /// <summary>영지 깃발 공성전인가 (깃발 key 스텝).</summary>
        public static bool IsFlagStep(string stepId) =>
            TerritoryBattles.IsTerritoryStep(stepId) && FlagDefs.IsFlagKey(TerritoryBattles.RegionOf(stepId));

        public static CrowdTerrain Terrain(DefinitionSet defs, IDataSource source, CrowdRules rules, string mapId)
        {
            if (string.IsNullOrEmpty(mapId)) return null;
            var map = MapDef.Load(source, mapId);
            return new CrowdTerrain(map, defs.TerrainRules, defs.TerrainCombat, CrowdTerrain.CellSizeFor(map, rules.MapFieldWidth));
        }

        /// <summary>
        /// 출진 준비 → 병사 단위 전투 설정. 깃발전이면 flagMap (깃발의 맵) · 수비판 자리 · 자세 · 매복 · 함정,
        /// 이야기면 스텝의 맵 · 패배 조건 · 시간 제한 (flagMap은 안 봄).
        /// </summary>
        public static CrowdSetup Setup(DefinitionSet defs, IDataSource source, SortiePlan plan, string flagMap = null) =>
            SetupOf(defs, source, plan.Step, plan.Setup, plan.Defense?.Board, flagMap);

        /// <summary>
        /// 설정만으로 (녹화 보기 · 이어하기, R-171): old는 스텝 규칙을 채운 예전 설정.
        /// </summary>
        public static CrowdSetup SetupOf(DefinitionSet defs, IDataSource source, StepDef step, Game.Battle.Model.Simulation.BattleSetup old, DefenseBoard board, string flagMap)
        {
            var rules = CrowdRules.Load(source);
            bool flag = IsFlagStep(step.Id);
            if (!flag) return CrowdBridge.FromOld(old, rules, StoryFlow.PlayerTeam, Terrain(defs, source, rules, step.Map), flagBattle: false);
            List<CrowdTrapSpec> traps = null;
            if (board?.Traps != null && board.Traps.Count > 0)
            {
                traps = new List<CrowdTrapSpec>();
                foreach (var t in board.Traps) traps.Add(new CrowdTrapSpec { Team = CrowdBattle.Enemy, Kind = t.Kind, X = t.X, Y = t.Y });
            }
            var fd = TerritoryBattles.TryLoad(source)?.Flags;
            string map = fd != null && fd.IsMap(flagMap) ? flagMap : fd?.DefaultMap ?? "crowd_plain";
            List<Game.Battle.Model.Geometry.Vec> points = null;
            if (board?.AmbushPoints != null && board.AmbushPoints.Count > 0)
            {
                points = new List<Game.Battle.Model.Geometry.Vec>();
                foreach (var p in board.AmbushPoints) points.Add(new Game.Battle.Model.Geometry.Vec(p.X, p.Y));
            }
            return CrowdBridge.FromOld(old, rules, StoryFlow.PlayerTeam, Terrain(defs, source, rules, map), board?.Places, traps, ambushPoints: points);
        }

        /// <summary>새 전투 (스킬 데이터 포함).</summary>
        public static CrowdBattle New(DefinitionSet defs, IDataSource source, CrowdSetup setup)
        {
            var b = new CrowdBattle(CrowdRules.Load(source), setup, defs.TroopTypes, defs.TroopCounters);
            b.UseSkillData(defs.Skills);
            return b;
        }

        /// <summary>명령 기록으로 다시 돌린다 (서버 확인, R-166). maxTicks = 기기가 낸 틱 수.</summary>
        public static CrowdBattle Replay(DefinitionSet defs, IDataSource source, CrowdSetup setup, IReadOnlyList<CrowdCommand> commands, long maxTicks)
        {
            int cap = (int)System.Math.Max(0, System.Math.Min(int.MaxValue, maxTicks));
            return CrowdBattle.Replay(CrowdRules.Load(source), setup, defs.TroopTypes, defs.TroopCounters, defs.Skills, commands, cap);
        }

        /// <summary>
        /// 그 틱까지 다시 돌린 전투 (이어하기 · 녹화 보기를 앞에서부터): 기록의 그 틱 명령까지 내린 상태 (다음은 Step).
        /// </summary>
        public static CrowdBattle RunTo(DefinitionSet defs, IDataSource source, CrowdSetup setup, IReadOnlyList<CrowdCommand> commands, long tick)
        {
            var b = Replay(defs, source, setup, commands, tick);
            foreach (var c in commands ?? new List<CrowdCommand>()) if (c.Tick == b.Tick && b.Tick >= tick) b.Apply(c);
            return b;
        }

        /// <summary>끝난 전투 → 결과 반영용 결과 (명령 기록 포함).</summary>
        public static Game.Battle.Model.Simulation.BattleResult Result(CrowdBattle b, SortiePlan plan) =>
            CrowdBridge.ToResult(b, plan.Setup, StoryFlow.PlayerTeam, StoryFlow.EnemyTeam);

        /// <summary>제출 (기기): 출진 준비 + 명령 기록 + 기기 결과. flagAction은 깃발전에서 이겼을 때만 (take · remove).</summary>
        public static BattleSubmission SubmissionOf(SortiePlan plan, CrowdBattle b, long baseRevision, string flagAction = null)
        {
            var s = new BattleSubmission
            {
                BaseRevision = baseRevision,
                StepId = plan.Step.Id,
                Seed = plan.Setup.Seed,
                Supply = plan.SupplyTaken,
                ClaimedHash = CrowdBridge.StateHash(b).ToString("x16"),
                ClaimedTicks = b.Tick,
                PlayedAtUnixSeconds = plan.PreparedAtUnixSeconds,
                Location = plan.Location,
                DefenseVersion = plan.Defense?.Version ?? 0,
                CrowdCommands = new List<CrowdCommand>(b.Commands),
            };
            if (IsFlagStep(plan.Step.Id)) s.FlagAction = FlagActions.IsRemove(flagAction) ? FlagActions.Remove : FlagActions.Take;
            if (plan.Hired != null && !plan.Hired.IsEmpty)
            {
                s.Hires = new List<HireUse>(plan.Hired.Uses);
                s.Compositions = PlayerActionRunner.ToActionCorps(plan.Compositions);
            }
            else if (IsFlagStep(plan.Step.Id)) s.Compositions = PlayerActionRunner.ToActionCorps(plan.Compositions); // 고른 군단 (R-175): 서버가 같은 군단으로 출진 준비 · 파견 중 장수 검사
            // 서버가 같은 출진 준비를 하도록 위임 선택도
            bool all = true;
            foreach (var c in plan.Setup.Corps)
                if (c.Team == StoryFlow.PlayerTeam)
                {
                    if (c.Delegated) s.DelegateGenerals.Add(c.General.Id);
                    else all = false;
                }
            if (all && s.DelegateGenerals.Count > 0) { s.Delegate = true; s.DelegateGenerals.Clear(); }
            return s;
        }
    }
}
