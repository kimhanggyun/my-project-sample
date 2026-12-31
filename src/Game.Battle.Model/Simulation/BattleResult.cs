using System.Collections.Generic;
using Game.Foundation.Math;

namespace Game.Battle.Model.Simulation
{
    /// <summary>
    /// 전투 결과 (경계 객체). 손실의 부상·사망 나누기, 군량 몰수, 포로는 바깥 모듈이 이 값으로 처리한다.
    /// </summary>
    public sealed class BattleResult
    {
        /// <summary>이긴 팀. 무승부면 null.</summary>
        public string Winner { get; internal set; }
        public string EndReason { get; internal set; }
        public long Ticks { get; internal set; }
        public Fix ElapsedSeconds { get; internal set; }
        public IReadOnlyList<CorpsResult> Corps { get; internal set; }
        /// <summary>병사 단위 전투의 명령 기록 (R-166 · R-171, 녹화 · 제출).</summary>
        public IReadOnlyList<Crowd.CrowdCommand> CrowdCommands { get; internal set; }
        public ulong StateHash { get; internal set; }
        /// <summary>팀 → 탐색한 칸 (y × 폭 + x). 세이브에 넣어 같은 스텝 재도전의 탐색 기억으로 쓴다 (fogMemory).</summary>
        public IReadOnlyDictionary<string, bool[]> Explored { get; internal set; }
        /// <summary>전투 직전 대결 결과 (장수 전적·성장 보상용).</summary>
        public IReadOnlyList<Contests.ContestResult> Contests { get; internal set; }
        /// <summary>장수 id → "light"(경상) 또는 "heavy"(중상) (R-23, 스위치 generalInjury).</summary>
        public IReadOnlyDictionary<string, string> GeneralInjuries { get; internal set; }
        /// <summary>포로가 된 장수 (포위·일기토). 전투 뒤 처리(구출·등용·해방)는 캠페인 모듈.</summary>
        public IReadOnlyList<CaptureRecord> Captures { get; internal set; }
        /// <summary>전투 이벤트 기록 (스킬 사용, 퇴각, 포로, 기습, 불 피해, 경고, 증원, 대사).</summary>
        public IReadOnlyList<Events.BattleEvent> Events { get; internal set; }

        public CorpsResult Find(string corpsId)
        {
            foreach (var c in Corps) if (c.Id == corpsId) return c;
            return null;
        }
    }

    public enum CorpsStatus
    {
        /// <summary>싸우는 중.</summary>
        Active,
        /// <summary>퇴각 중.</summary>
        Retreating,
        /// <summary>전장을 빠져나감 (무너짐).</summary>
        Retreated,
        /// <summary>병력 0.</summary>
        Destroyed,
        /// <summary>장수가 포로가 됨.</summary>
        Captured,
        /// <summary>예비 군단 (전투에 안 나옴).</summary>
        Reserve,
    }

    /// <summary>포로 기록 (전투 뒤 등용·구출 처리는 캠페인, captivity.md).</summary>
    public sealed class CaptureRecord
    {
        public string GeneralId { get; internal set; }
        public string CorpsId { get; internal set; }
        public string CapturedByTeam { get; internal set; }
        /// <summary>"encircled"(포위) 또는 "duel"(일기토 패배).</summary>
        public string Cause { get; internal set; }
        public bool BrainwashBonus { get; internal set; }
    }

    public sealed class CorpsResult
    {
        public string Id { get; internal set; }
        public string Team { get; internal set; }
        public CorpsStatus Status { get; internal set; }
        public long StartTroops { get; internal set; }
        public long RemainingTroops { get; internal set; }
        public long Losses => StartTroops - RemainingTroops;
        public long StartSupply { get; internal set; }
        public long RemainingSupply { get; internal set; }
        public Fix FinalMorale { get; internal set; }
        public Fix SkillPointsLeft { get; internal set; }
        public IReadOnlyList<UnitResult> Units { get; internal set; }
    }

    public sealed class UnitResult
    {
        public string UnitId { get; internal set; }
        public string Slot { get; internal set; }
        public string TroopType { get; internal set; }
        public long StartTroops { get; internal set; }
        public long RemainingTroops { get; internal set; }
        public long Losses => StartTroops - RemainingTroops;
        /// <summary>손실 가운데 응급 치료로 살린 병력 (R-206): 전투 뒤 모두 부상병.</summary>
        public long SavedTroops { get; internal set; }
    }
}
