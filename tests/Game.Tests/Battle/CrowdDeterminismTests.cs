using Game.Battle.Model.Crowd;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Tests.Campaign;
using Game.Flow;
using Xunit;
using Xunit.Abstractions;

namespace Game.Tests.Battle
{
    /// <summary>
    /// 결정적 전투 (R-29): 같은 입력이면 같은 상태 지문. Unity(Mono) 쪽 <c>GameCoreSmokeTests.CrowdBattleMatchesDotNet</c>이 같은 값을 본다 — 규칙 · 데이터를 바꾸면 둘을 같이 고친다.
    /// </summary>
    public class CrowdDeterminismTests
    {
        public const string ExpectedHash = "78cb8284af41ba57";
        public const int ExpectedTicks = 531;

        private readonly ITestOutputHelper _out;
        public CrowdDeterminismTests(ITestOutputHelper output) { _out = output; }

        /// <summary>평원 · 3 대 3 (기병 · 보병 · 궁병) · 양쪽 진군 · 시드 7.</summary>
        public static CrowdBattle Run(DefinitionSet defs, IDataSource source)
        {
            var rules = CrowdRules.Load(source);
            var setup = new CrowdSetup
            {
                AllyCorps = 3, EnemyCorps = 3, AllyTroops = new[] { "cavalry", "infantry", "archer" }, EnemyTroops = new[] { "cavalry", "infantry", "archer" },
                AllyAdvance = true, EnemyAdvance = true, Seed = 7, Terrain = CrowdSorties.Terrain(defs, source, rules, "crowd_plain"),
            };
            var b = CrowdSorties.New(defs, source, setup);
            while (!b.IsOver) b.Step();
            return b;
        }

        [Fact(DisplayName = "R-29 같은 입력이면 같은 지문 (Unity 쪽과 같은 값)")]
        public void SameInputSameHash()
        {
            var b = Run(Kit.D, Kit.Source);
            string hash = CrowdBridge.StateHash(b).ToString("x16");
            _out.WriteLine($"hash {hash} ticks {b.Tick} winner {b.Winner}");
            Assert.Equal(hash, CrowdBridge.StateHash(Run(Kit.D, Kit.Source)).ToString("x16"));
            Assert.Equal(ExpectedHash, hash);
            Assert.Equal(ExpectedTicks, b.Tick);
        }
    }
}
