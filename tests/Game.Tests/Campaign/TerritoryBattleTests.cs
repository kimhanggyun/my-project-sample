using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Flow;
using Game.Online;
using Game.Services;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>영토 전투 (territory.md 5장, verification R-46): 지역 → 스텝, 출진 검사, 결과 반영, 이기면 차지.</summary>
    public class TerritoryBattleTests
    {
        private static readonly string Here = FakeLocationService.Default.ToString();

        [Fact(DisplayName = "R-46 지역 → 스텝: 단계 기본 수비군 + 지역 지형, 종류 territory, 이름 = 지역 이름")]
        public void StepForRegion()
        {
            var defs = Game.Territory.TerritoryDefs.Load(Kit.Source);
            var step = TerritoryBattles.StepFor(defs, "dev_zone_a2");
            Assert.True(step.IsTerritory);
            Assert.Equal("territory.dev_zone_a2", step.Id);
            Assert.Equal("test_forest", step.Map);
            Assert.Equal("region.dev_zone_a2", step.NameKey);
            Assert.Single(step.Enemy);
            Assert.Equal(6000, step.Enemy[0].Units.Sum(u => u.Troops));
            Assert.Null(TerritoryBattles.StepFor(defs, "nowhere"));
        }

        [Fact(DisplayName = "R-46 출진 검사: 혼자 차지할 수 있는 단계(필요 군단 1)만, 지금 위치에서 공격할 수 있는 지역만, 위치가 있어야")]
        public void SortieChecks()
        {
            var defs = Game.Territory.TerritoryDefs.Load(Kit.Source);
            Assert.Null(TerritoryBattles.CheckSortie(defs, "dev_zone_a3", Here));
            Assert.StartsWith("region.needAlliance|", TerritoryBattles.CheckSortie(defs, "dev_dong_a", Here));
            Assert.Equal("region.noLocation", TerritoryBattles.CheckSortie(defs, "dev_zone_a1", null));
            Assert.StartsWith("region.tooFar|", TerritoryBattles.CheckSortie(defs, "dev_zone_a1", "37.51,126.96")); // 나동 (구역 없음)
            var flow = new StoryFlow(Kit.D, Kit.Source, Kit.Clock());
            var bad = flow.Prepare(Kit.Veteran(), new SortieRequest { StepId = "territory.dev_dong_a", Seed = 1, Location = Here });
            Assert.False(bad.Ok);
        }

    }
}
