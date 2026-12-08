using System.Collections.Generic;
using Game.Battle.Model.Simulation;

namespace Game.Battle.Model.Victory
{
    public static class VictoryConditionIds
    {
        /// <summary>팀의 모든 군단이 전장에서 빠짐 (퇴각·궤멸·포로). 오지 않은 예비 군단은 세지 않는다 (증원은 그 전에 와야 한다).</summary>
        public const string Annihilation = "annihilation";
        /// <summary>대장(commander) 군단이 전장에서 빠짐 (아직 오지 않은 예비 군단은 빠진 것이 아님).</summary>
        public const string Commander = "commander";
    }
}
