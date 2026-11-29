using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Flow;
using Game.Online;
using Game.Services;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>수비 편성 (territory.md 5장, verification R-48): 주인이 등록한 편성과 싸운다, 판이 같아야 서버가 받는다.</summary>
    public class TerritoryDefenseTests
    {
        private static readonly string Here = FakeLocationService.Default.ToString();

        [Fact(DisplayName = "R-48 수비 스냅샷: 주인 세이브의 편성(검사 통과)에서, 장수는 출전 가능 상태로, 부대는 부상병 없이")]
        public void Snapshot()
        {
            var owner = Kit.Veteran();
            owner.Units[0].Wounded = 50;
            owner.Generals[0].Status = Game.Campaign.Roster.GeneralStatus.LightInjury;
            var d = TerritoryDefenses.Snapshot(Kit.D, owner, null, out var error);
            Assert.Null(error);
            Assert.Equal(owner.Compositions.Count, d.Corps.Count);
            Assert.Equal(6, d.Corps[0].Units.Count); // 병종 칸 → 진형 칸 6개 자동 배치 (R-94)
            Assert.DoesNotContain("lightInjury", d.Corps[0].GeneralJson);
            Assert.DoesNotContain(d.Corps.SelectMany(c => c.Units), u => u.UnitJson.Contains("\"Wounded\":50"));

            var empty = Kit.Veteran();
            empty.Compositions.Clear();
            Assert.Null(TerritoryDefenses.Snapshot(Kit.D, empty, null, out var e2));
            Assert.Equal(TerritoryDefenses.BadFormation, e2);
        }

        [Fact(DisplayName = "R-48 장부: 주인만 등록, 다시 등록하면 판 +1, 빼앗기면 수비 편성은 사라진다")]
        public void Ledger()
        {
            var owners = new Dictionary<string, TerritoryOwner>();
            var d = TerritoryDefenses.Snapshot(Kit.D, Kit.Veteran(), null, out _);
            Assert.Null(TerritoryLedger.RegisterDefense(owners, "dev_zone_a1", "A", d, 0)); // 주인 없음
            TerritoryLedger.Capture(null, owners, "dev_zone_a1", "A", 0, (_, __) => { });
            Assert.Null(TerritoryLedger.RegisterDefense(owners, "dev_zone_a1", "B", d, 0));
            Assert.Equal(1, TerritoryLedger.RegisterDefense(owners, "dev_zone_a1", "A", d, 10).Version);
            Assert.Equal(2, TerritoryLedger.RegisterDefense(owners, "dev_zone_a1", "A", TerritoryDefenses.Snapshot(Kit.D, Kit.Veteran(), null, out _), 20).Version);
            Assert.NotNull(TerritoryLedger.DefenseOf(owners, "dev_zone_a1"));
            TerritoryLedger.Capture(null, owners, "dev_zone_a1", "B", 30, (_, __) => { });
            Assert.Null(TerritoryLedger.DefenseOf(owners, "dev_zone_a1"));
        }

    }
}
