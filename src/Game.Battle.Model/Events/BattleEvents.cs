using System.Collections.Generic;
using Game.Battle.Model.Simulation;
using Game.Foundation.Math;

namespace Game.Battle.Model.Events
{
    /// <summary>전투 중 일어난 일 하나. 화면(말풍선·연출)·리플레이·숨은 보상 판정이 같은 기록을 쓴다.</summary>
    public sealed class BattleEvent
    {
        public long Tick { get; internal set; }
        /// <summary><see cref="EventKinds"/>.</summary>
        public string Kind { get; internal set; }
        public string CorpsId { get; internal set; }
        /// <summary>종류별 추가 값 (스킬 id, 대사 키, 팀 …).</summary>
        public string Data { get; internal set; }
    }

    public static class EventKinds
    {
        public const string SkillUsed = "skillUsed";
        /// <summary>퇴각 시작. 값 = 까닭 (morale·troops·order·rout·other, R-93).</summary>
        public const string RetreatStarted = "retreatStarted";
        public const string Captured = "captured";
        public const string AmbushSprung = "ambushSprung";
        public const string FireHit = "fireHit";
        public const string SupplyLow = "supplyLow";
        public const string MoraleCritical = "moraleCritical";
        public const string Reinforced = "reinforced";
        /// <summary>용병이 배신 (R-99). 군단 = 돌아선 군단, 값 = 원래 편.</summary>
        public const string Betrayed = "betrayed";
        /// <summary>숨은 적(은신·복병 준비 중)을 찾아냄. 군단 = 찾은 군단, 값 = 숨은 군단.</summary>
        public const string HiddenFound = "hiddenFound";
        /// <summary>복병 기습을 당함. 군단 = 당한 군단, 값 = 복병 군단.</summary>
        public const string Ambushed = "ambushed";
        /// <summary>협공 대기가 길어짐 (한 번 묻는다, battle.md 4.3.4). 응답이 없으면 곧 단독 공격.</summary>
        public const string CoordinateWaiting = "coordinateWaiting";
        /// <summary>예약을 꺼냈는데 받을 수 없어 건너뜀 (battle.md 4.3.6). 값 = 스킬 id 또는 명령 종류.</summary>
        public const string QueuedSkipped = "queuedSkipped";
        /// <summary>지점 이동인데 길이 막혀 더 갈 수 없음 → 멈추고 다음 예약으로 (battle.md 4.3.6).</summary>
        public const string PathBlocked = "pathBlocked";
        /// <summary>일기토 신청을 받아들임 (R-71). 군단 = 건 쪽, 값 = 받은 쪽.</summary>
        public const string DuelStarted = "duelStarted";
        /// <summary>일기토 신청을 거절 (그 군단 사기↓). 군단 = 거절한 쪽, 값 = 건 쪽.</summary>
        public const string DuelRefused = "duelRefused";
    }
}
