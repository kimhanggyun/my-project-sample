using System.IO;
using Game.Battle.Model.Crowd;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Data.Validation;
using Game.Flow;
using NUnit.Framework;
using UnityEngine;

namespace Game.Unity.Tests
{
    /// <summary>
    /// Unity 안에서 규칙 코드(src, 로컬 패키지)가 돌아가는지 확인한다.
    /// 같은 입력이면 .NET 테스트(CrowdDeterminismTests)와 같은 상태 지문이 나와야 한다 (기기·런타임과 무관한 결정적 전투, verification R-29).
    /// </summary>
    public class GameCoreSmokeTests
    {
        // .NET(dotnet test, CrowdDeterminismTests)에서 같은 입력으로 계산한 값. 규칙·데이터를 바꾸면 함께 다시 계산한다.
        private const string ExpectedHash = "78cb8284af41ba57";
        private const int ExpectedTicks = 531;

        private static string DataRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));

        private static DefinitionSet Defs() => DefinitionSet.Load(new FileDataSource(DataRoot), "ancientwar");

        [Test]
        public void DataLoadsAndIsValid()
        {
            Assert.IsTrue(Directory.Exists(DataRoot), "저장소의 data 폴더를 찾지 못했습니다: " + DataRoot);
            var errors = DataValidator.Validate(Defs());
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }

        [Test]
        public void CrowdBattleMatchesDotNet()
        {
            var defs = Defs();
            var source = new FileDataSource(DataRoot);
            var rules = CrowdRules.Load(source);
            var setup = new CrowdSetup
            {
                AllyCorps = 3, EnemyCorps = 3, AllyTroops = new[] { "cavalry", "infantry", "archer" }, EnemyTroops = new[] { "cavalry", "infantry", "archer" },
                AllyAdvance = true, EnemyAdvance = true, Seed = 7, Terrain = CrowdSorties.Terrain(defs, source, rules, "crowd_plain"),
            };
            var b = CrowdSorties.New(defs, source, setup);
            while (!b.IsOver) b.Step();
            Assert.AreEqual(ExpectedTicks, b.Tick);
            Assert.AreEqual(ExpectedHash, CrowdBridge.StateHash(b).ToString("x16"),
                "Unity(Mono)와 .NET의 전투 결과가 다릅니다. 결정적 계산이 깨졌습니다.");
        }
    }
}
