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
        /// <summary>포로로 잡힘 (R-66 — 구현 전, 포로 기능을 미뤄 남겨 둔다).</summary>
        public const string Captured = "captured";
        public const string FireHit = "fireHit";
        /// <summary>용병이 배신 (R-99). 군단 = 돌아선 군단, 값 = 원래 편.</summary>
        public const string Betrayed = "betrayed";
        /// <summary>숨은 적(은신·복병 준비 중)을 찾아냄. 군단 = 찾은 군단, 값 = 숨은 군단.</summary>
        public const string HiddenFound = "hiddenFound";
        /// <summary>복병 기습을 당함. 군단 = 당한 군단, 값 = 복병 군단.</summary>
        public const string Ambushed = "ambushed";
    }
}
