using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Data.Validation;
using Game.Economy;
using Game.Flow;
using Game.Online;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>R-111 치장 2단계: 스텝·숨은 보상, 중복이면 엽전, 치장 상품(결제 전용 허용), 남의 군대 겉모습.</summary>
    public class CosmeticRewardTests
    {
        private static CampaignState StartOf(string stepId)
        {
            var s = Kit.Veteran();
            // R-159: 군단마다 병종 하나 → 옛 전투(스토리, 지금 숨김)에서 step06(군단 3 상한, 적 약 6만)을 이기려면 장수를 키워 통솔 한도까지 채움.
            // 이 시험은 보상(치장)을 보는 것 — 새 전투 연결 뒤에는 그 전투로 다시
            foreach (var (i, unit) in new[] { (0, "spearman"), (1, "infantry"), (2, "archer") })
            {
                s.FindGeneral(s.Compositions[i].GeneralId).StatGrowth["leadership"] = Game.Foundation.Math.Fix.FromInt(60);
                Army.EnsurePool(Kit.D, s, unit).Troops = 20_000;
                s.Compositions[i].Picks[0].Troops = 20_000;
            }
            foreach (var id in Kit.D.StepIndex.Order) { if (id == stepId) break; if (!s.ClearedSteps.Contains(id)) s.ClearedSteps.Add(id); }
            s.ClearedSteps.Remove(stepId);
            return s;
        }

        [Fact(DisplayName = "R-111 치장 상품: 결제(영수증)하면 치장을 얻고, 이미 가졌으면 엽전. 플레이 경로 없이 팔아도 R-30 통과, 얻는 길 맞춤 검사 통과")]
        public void ProductAndData()
        {
            var p = Kit.D.Products["cosmetic_armor_gold"];
            Assert.Equal("armor_gold", p.CosmeticId);
            Assert.True(p.PlayPathExempt);
            Assert.DoesNotContain(DataValidator.Validate(Kit.D), e => e.Contains("R-30"));
            var svc = new CosmeticService(Kit.D);
            Assert.Empty(svc.Validate());
            Assert.Empty(svc.ValidateRewards(new StoryFlow(Kit.D, Kit.Source, Kit.Clock()).LoadStep));

            var s = Game.Campaign.StartingKitService.CreateNewGame(Kit.D);
            var shop = new PurchaseService(Kit.D);
            Assert.True(shop.Apply(s, PlayerActionRunner.Purchase("cosmetic_armor_gold", "fake:1")));
            Assert.Contains("armor_gold", s.OwnedCosmetics);
            long gold = new Wallet(s.Wallet).Get(ResourceIds.Gold);
            Assert.True(shop.Apply(s, PlayerActionRunner.Purchase("cosmetic_armor_gold", "fake:2")));
            Assert.Equal(gold + svc.DuplicateGold, new Wallet(s.Wallet).Get(ResourceIds.Gold));
        }

    }
}
