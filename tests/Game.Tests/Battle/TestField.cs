using System.Collections.Generic;
using Game.Battle.Model.Crowd;
using Game.Data.Defs;
using Game.Flow;
using Game.Tests.Campaign;

namespace Game.Tests.Battle
{
    /// <summary>시험용 전투 만들기: 맵을 안 정한 설정은 평원 맵(crowd_plain) 위에서 (전투는 늘 맵 위, 2026-11-29 맵 없는 평지 지움).</summary>
    internal static class TestField
    {
        private static CrowdTerrain _plain;

        public static CrowdTerrain Plain(CrowdRules rules) =>
            _plain ?? (_plain = CrowdSorties.Terrain(Kit.D, Kit.Source, rules, "crowd_plain"));

        public static CrowdBattle Battle(CrowdRules rules, CrowdSetup setup, IReadOnlyDictionary<string, TroopTypeDef> troops = null, IReadOnlyList<TroopCounterRule> counters = null)
        {
            if (setup.Terrain == null) setup.Terrain = Plain(rules);
            return new CrowdBattle(rules, setup, troops, counters);
        }
    }
}
