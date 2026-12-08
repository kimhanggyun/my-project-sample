using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Flow;
using Game.Online;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>고용 이력·제한 (hiring.md 3·4장, verification R-44).</summary>
    public class HireBookTests
    {
        [Fact(DisplayName = "R-44 고용 제한: 지난 24시간 고용 수 + 이번 고용 ≤ 하루 상한, 같은 등록은 대기시간(30분) 뒤에")]
        public void Limits()
        {
            var b = Kit.D.Balance;
            long now = 1_000_000;
            var log = new List<HireLogEntry>();
            Assert.Null(HireBook.CheckLimits(b, log, new[] { new HireUse { ListingId = "a" } }, now));
            log.Add(new HireLogEntry { ListingId = "a", AtUnixSeconds = now - 29 * 60 });
            Assert.NotNull(HireBook.CheckLimits(b, log, new[] { new HireUse { ListingId = "a" } }, now)); // 대기 중
            Assert.Null(HireBook.CheckLimits(b, log, new[] { new HireUse { ListingId = "b" } }, now));
            Assert.Null(HireBook.CheckLimits(b, log, new[] { new HireUse { ListingId = "a" } }, now + 60)); // 30분 지남

            var full = Enumerable.Range(0, b.HireDailyMax).Select(i => new HireLogEntry { ListingId = "x" + i, AtUnixSeconds = now - 3600 * 23 }).ToList();
            Assert.NotNull(HireBook.CheckLimits(b, full, new[] { new HireUse { ListingId = "z" } }, now));
            Assert.Null(HireBook.CheckLimits(b, full, new[] { new HireUse { ListingId = "z" } }, now + 3600)); // 24시간 지남
            var (used, cooldowns) = HireBook.Status(b, log, now);
            Assert.Equal(1, used);
            Assert.Equal(now - 29 * 60 + 30 * 60, cooldowns["a"]);

            // 전투 시각보다 뒤인 기록도 센다: 전에는 건너뛰어, 전투 시각을 앞 기록보다 조금 앞으로 달면 사용 0 · 대기 0이 됐다 (시계 차이 허용 120초 안)
            var later = new List<HireLogEntry> { new HireLogEntry { ListingId = "a", AtUnixSeconds = now + 100 } };
            var (usedLater, coolLater) = HireBook.Status(b, later, now);
            Assert.Equal(1, usedLater);
            Assert.Equal(now + 100 + 30 * 60, coolLater["a"]);
            Assert.NotNull(HireBook.CheckLimits(b, later, new[] { new HireUse { ListingId = "a" } }, now));
            var fullLater = Enumerable.Range(0, b.HireDailyMax).Select(i => new HireLogEntry { ListingId = "x" + i, AtUnixSeconds = now + 100 }).ToList();
            Assert.NotNull(HireBook.CheckLimits(b, fullLater, new[] { new HireUse { ListingId = "z" } }, now));
        }

        [Fact(DisplayName = "이력: 결과별 횟수·잃은 병력이 쌓이고, 최근 전투는 새것이 앞에 최대 recentMax개")]
        public void Record()
        {
            var l = new HireListing { Id = "L" };
            for (int i = 0; i < 12; i++)
                HireBook.Record(l, new HireOutcome { ListingId = "L", Result = i % 3 == 0 ? HireResults.Win : HireResults.Retreat, TroopsStart = 100, TroopsLost = 10 }, "step01", 1000 + i, Kit.D.Balance.HireRecentMax);
            Assert.Equal((12L, 4L, 8L, 120L, 1200L), (l.Stats.Hires, l.Stats.Wins, l.Stats.Retreats, l.Stats.TroopsLost, l.Stats.TroopsHired));
            Assert.Equal(10, l.Recent.Count);
            Assert.Equal(1011, l.Recent[0].AtUnixSeconds);
        }

    }
}
