using System.Collections.Generic;
using Game.Campaign.Troops;
using Game.Economy;
using Game.Online;
using Game.Foundation.Math;
using Xunit;
using static Game.Tests.TestData;

namespace Game.Tests
{
    /// <summary>
    /// docs/design/verification.md 의 수치 예시(N). 예시 수치(Fixtures/balance.example.json)로 고정해서 돌린다.
    /// </summary>
    public class VerificationNumericTests
    {

        [Theory(DisplayName = "N-5 병력 한도")]
        [InlineData(1, 5000)]
        [InlineData(50, 12424)]
        [InlineData(100, 20000)]
        public void N5(int leadership, long cap) => Assert.Equal(cap, TroopCapCalculator.Cap(Example(), F(leadership)));

        [Fact(DisplayName = "N-7 군량: 보병 10,000 × 3분 = 210,000 / 보병 8,000 + 철기(3) 2,000 × 1분 = 98,000")]
        public void N7()
        {
            var b = Example();
            long daily1 = SupplyCalculator.DailyConsumption(new[] { (10000L, 1L) });
            Assert.Equal(210000, SupplyCalculator.BattleConsumption(b, daily1, F(3)));
            long daily2 = SupplyCalculator.DailyConsumption(new[] { (8000L, 1L), (2000L, 3L) });
            Assert.Equal(98000, SupplyCalculator.BattleConsumption(b, daily2, F(1)));
        }

        [Fact(DisplayName = "N-8 퇴각 군량: 9,000 → 3,000, 남은 90,000 → 가져감 30,000 / 몰수 60,000")]
        public void N8()
        {
            var (keep, conf) = SupplyCalculator.RetreatSplit(90000, 3000, 9000, false);
            Assert.Equal(30000, keep);
            Assert.Equal(60000, conf);
        }

        [Fact(DisplayName = "N-9 손실 1,000 → 부상 400 / 사망 600, 400명 치료 = 군량 2,000")]
        public void N9()
        {
            var b = Example();
            var (wounded, dead) = CasualtySplitter.Split(b, 1000, true);
            Assert.Equal(400, wounded);
            Assert.Equal(600, dead);
            Assert.Equal(2000, HealCostCalculator.HealCostInSupply(b, 400));
        }

        [Fact(DisplayName = "N-11 고용: 등록 8,000, 군량 84,000(1명 3분 = 21), 한도 남은 5,000 → 4,000명")]
        public void N11() => Assert.Equal(4000, HireCalculator.MaxHireable(Example(), 8000, 84000, 1, 5000));

        [Fact(DisplayName = "N-12 고용 비용: 1명당 2 × 4,000 = 8,000")]
        public void N12() => Assert.Equal(8000, HireCalculator.UnitHireCost(2, 4000));
    }
}
