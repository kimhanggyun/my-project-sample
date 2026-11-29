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
        /// <summary>퇴각 조건이 되어 플레이어에게 퇴각/버티기를 묻는다 (R-93). 값 = 까닭.</summary>
        public const string RetreatAsked = "retreatAsked";
        /// <summary>버티기로 함 (R-93).</summary>
        public const string StandFast = "standFast";
        public const string Captured = "captured";
        public const string Destroyed = "destroyed";
        public const string AmbushSprung = "ambushSprung";
        public const string FireHit = "fireHit";
        public const string SupplyLow = "supplyLow";
        public const string MoraleCritical = "moraleCritical";
        public const string Reinforced = "reinforced";
        public const string Dialogue = "dialogue";
        /// <summary>용병이 배신 (R-99). 군단 = 돌아선 군단, 값 = 원래 편.</summary>
        public const string Betrayed = "betrayed";
        /// <summary>돌격이 첫 접전에 상대 사기를 깎음 (R-103): 군단 · 대상.</summary>
        public const string Charge = "charge";
        /// <summary>유인: 맞붙어 지점으로 물러나기 시작 (R-103): 군단 · 대상.</summary>
        public const string Lure = "lure";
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
        /// <summary>플레이어 군단이 일기토 신청을 받음, 답을 기다림 (R-79). 군단 = 받은 쪽, 값 = 건 쪽.</summary>
        public const string DuelOffered = "duelOffered";
        /// <summary>마주침 일기토 기회 (R-89·R-91): CorpsId = 거는 쪽, Data = 상대.</summary>
        public const string DuelEncounter = "duelEncounter";
        /// <summary>직접 지휘하는 플레이어 군단에 일기토 기회, 걸지 말지 기다림 (R-91): CorpsId = 거는 쪽(내 군단), Data = 상대.</summary>
        public const string DuelChance = "duelChance";
        /// <summary>일기토 기회를 넘김 (R-91): CorpsId = 거는 쪽, Data = 상대.</summary>
        public const string DuelChancePassed = "duelChancePassed";
        /// <summary>일기토 신청을 받아들임 (R-71). 군단 = 건 쪽, 값 = 받은 쪽.</summary>
        public const string DuelStarted = "duelStarted";
        /// <summary>일기토 신청을 거절 (그 군단 사기↓). 군단 = 거절한 쪽, 값 = 건 쪽.</summary>
        public const string DuelRefused = "duelRefused";
        /// <summary>전투 중 일기토가 끝남. 군단 = 건 쪽, 값 = "끝 종류:이긴 쪽 또는 물러난 쪽(A/B)".</summary>
        public const string DuelEnded = "duelEnded";
        /// <summary>함정을 밟음 (R-80). 군단 = 밟은 쪽, 값 = 놓은 군단.</summary>
        public const string TrapSprung = "trapSprung";
        /// <summary>함정이 간파에 걸려 사라짐. 군단 = 놓은 군단.</summary>
        public const string TrapFound = "trapFound";
        /// <summary>낙석에 맞음. 군단 = 맞은 쪽, 값 = 쓴 군단.</summary>
        public const string RockfallHit = "rockfallHit";
        /// <summary>위장 깃발이 들킴 (간파·가까이 감). 값 = 깃발을 세운 팀.</summary>
        public const string DecoyExposed = "decoyExposed";
        /// <summary>거짓 퇴각에 속아 추격하다 흐트러짐. 군단 = 속은 쪽, 값 = 거짓 퇴각한 군단.</summary>
        public const string FeignSprung = "feignSprung";
        /// <summary>이간에 걸림 (R-82). 군단 = 걸린 쪽, 값 = 건 군단.</summary>
        public const string Discorded = "discorded";
        /// <summary>이간 실패. 군단 = 대상, 값 = 건 군단.</summary>
        public const string DiscordFailed = "discordFailed";
        /// <summary>반간이 교란을 막음. 군단 = 막은 쪽, 값 = 건 군단.</summary>
        public const string CounterIntrigued = "counterIntrigued";
        /// <summary>군량 습격당함. 군단 = 당한 쪽, 값 = 잃은 군량.</summary>
        public const string SupplyRaided = "supplyRaided";
        /// <summary>응급 치료. 값 = 되돌린 병력.</summary>
        public const string FirstAid = "firstAid";
        /// <summary>목책을 세움 (R-83). 군단 = 세운 쪽.</summary>
        public const string PalisadeBuilt = "palisadeBuilt";
        /// <summary>목책이 불탐.</summary>
        public const string PalisadeBurned = "palisadeBurned";
        /// <summary>다리를 끊음. 군단 = 끊은 쪽.</summary>
        public const string BridgeDestroyed = "bridgeDestroyed";
        /// <summary>둑을 터뜨림 (R-84). 군단 = 쓴 쪽, 값 = 둑 id.</summary>
        public const string DamBroken = "damBroken";
        /// <summary>물에 휩쓸림. 군단 = 맞은 쪽, 값 = 쓴 군단.</summary>
        public const string Flooded = "flooded";
        /// <summary>화선에 맞음 (R-85). 군단 = 맞은 쪽, 값 = 보낸 군단.</summary>
        public const string FireShipHit = "fireShipHit";
        /// <summary>충각에 들이받힘. 군단 = 받힌 쪽, 값 = 들이받은 군단.</summary>
        public const string Rammed = "rammed";
    }
}
