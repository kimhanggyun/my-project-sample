using Game.Foundation.Math;
using System.Collections.Generic;
using Game.Battle.Model.Geometry;
using Game.Battle.Model.Simulation;

namespace Game.Battle.Model.Ai
{
    public static class AiStanceIds
    {
        /// <summary>가장 가까운 적을 찾아 공격.</summary>
        public const string Aggressive = "aggressive";
        /// <summary>제자리 대기, 감지 거리 안에 적이 오면 공격.</summary>
        public const string Defensive = "defensive";
        /// <summary>숨는 지형에서 복병을 치고 기다림 (복병 스킬이 있을 때).</summary>
        public const string Ambusher = "ambusher";
    }

}
