using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Economy;
using Game.Flow;
using Game.Foundation.Math;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>부대 키우기 (troop-growth.md, verification R-52): 훈련·승급·훈련도 전투 보정.</summary>
    public class TroopGrowthTests
    {
        private static CampaignState Rich()
        {
            // 예전 기준 수치 그대로: 보병 4,000 · 창병 3,000, 병종 최대 5,000 (백부장 Lv3)
            var s = Kit.Veteran();
            s.LordLevel = 3;
            Army.Pool(s, "infantry").Troops = 4000;
            Army.Pool(s, "spearman").Troops = 3000;
            s.Wallet[ResourceIds.Gold] = 100_000;
            return s;
        }

        [Fact(DisplayName = "R-52 훈련: 병력 1,000명당 돈 20(올림)을 내고 훈련도 +0.1, 상한 1.0")]
        public void Train()
        {
            var svc = new TroopGrowthService(Kit.D);
            var s = Rich();
            var u = s.FindUnit("infantry"); // 보병 4,000
            Assert.Equal(80, svc.TrainCost(u));
            Assert.True(svc.Train(s, "infantry"));
            Assert.Equal(Fix.FromRaw(1000), u.Training);
            Assert.Equal(100_000 - 80, new Wallet(s.Wallet).Get(ResourceIds.Gold));
            for (int i = 0; i < 20; i++) svc.Train(s, "infantry");
            Assert.Equal(Fix.OneValue, u.Training);
            Assert.Equal(TroopGrowthService.MaxTraining, svc.CheckTrain(s, "infantry"));
            s.Wallet[ResourceIds.Gold] = 0;
            Assert.Equal(TroopGrowthService.NotEnough, svc.CheckTrain(s, "spearman"));
        }

        [Fact(DisplayName = "R-52 3단계 정예: 전투 2단계 4종마다 하나씩, 승급 조건은 2단계보다 높다 (공병·수군은 3단계 없음)")]
        public void EliteTier()
        {
            var g = Kit.D.TroopGrowth;
            foreach (var t2 in Kit.D.TroopTypes.Values.Where(t => t.Tier == 2 && t.Kind != Game.Data.Defs.TroopTypeDef.KindSpecial && !t.HasTag("naval")))
            {
                var up = g.Promotions.Where(p => p.From == t2.Id).ToList();
                var p3 = Assert.Single(up);
                var t3 = Kit.D.TroopTypes[p3.To];
                Assert.Equal(3, t3.Tier);
                Assert.True(t3.HasTag("elite"), t3.Id);
                var p2 = g.Promotions.Single(p => p.To == t2.Id);
                Assert.True(p3.Training > p2.Training && p3.Gold > p2.Gold, t3.Id);
                Assert.True(Kit.D.Strings.ContainsKey(t3.NameKey) && Kit.D.Strings.ContainsKey("troop.desc." + t3.Id), t3.Id);
            }
        }

        [Fact(DisplayName = "부대 키우기 데이터 검사: 승급의 to는 from의 자식 병종, 같은 승급 두 번 없음")]
        public void Validation()
        {
            var troops = Kit.D.TroopTypes;
            TroopGrowthRules.From(JsonUtil.ParseObject("{\"training\":{\"step\":0.1,\"max\":1,\"goldPer1000\":1},\"promotions\":[{\"from\":\"infantry\",\"to\":\"shieldbearer\"}]}"), troops);
            Assert.Throws<DataException>(() => TroopGrowthRules.From(JsonUtil.ParseObject("{\"training\":{\"step\":0.1,\"max\":1,\"goldPer1000\":1},\"promotions\":[{\"from\":\"archer\",\"to\":\"shieldbearer\"}]}"), troops));
            Assert.Throws<DataException>(() => TroopGrowthRules.From(JsonUtil.ParseObject("{\"training\":{\"step\":0.1,\"max\":2,\"goldPer1000\":1}}"), troops));
        }

    }
}
