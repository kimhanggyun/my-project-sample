using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Economy;
using Game.Flow;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>R-108 · R-198 치장 (cosmetics.md): 갑옷 한 벌 · 말 색, 엽전으로 사기, 계열에 입히기, 전투 설정에 겉모습만 (결과 · 해시 같음).</summary>
    public class CosmeticTests
    {
        private static CosmeticService Svc() => new CosmeticService(Kit.D);

        [Fact(DisplayName = "R-108 데이터: cosmetics.json 검사 통과, 첫 목록(갈색 갑옷 · 진남색 말, 엽전), 계열 = 1단계 병종 (승급해도 같음, 공병은 따로, 투석기 · 배는 없음)")]
        public void DataAndLines()
        {
            var svc = Svc();
            Assert.Empty(svc.Validate());
            Assert.Empty(svc.ValidateRewards()); // 얻는 길 맞춤 검사 (R-111) — 부르는 곳이 없었다 (2026-12-06 검토 1-12)
            var goldShop = svc.Items.Where(i => i.PriceGold != null).Select(i => i.Id);
            Assert.Equal(new[] { "armor_brown", "horse_navy", "armor_iron", "armor_crimson", "armor_coin_white", "armor_coin_black", "armor_coin_gold", "armor_coin_red" }, goldShop); // 첫 목록 (엽전) + 이야기 보상이던 철 · 진홍 갑옷 (이야기 제거, 2026-11-29) + 상품 세트 샘플 (R-150). 결제 치장은 R-111
            Assert.Equal("infantry", CosmeticService.LineOf(Kit.D, "guard"));
            Assert.Equal("spearman", CosmeticService.LineOf(Kit.D, "pikeWall"));
            Assert.Equal("cavalry", CosmeticService.LineOf(Kit.D, "ironCavalry"));
            Assert.Equal("engineer", CosmeticService.LineOf(Kit.D, "engineer"));
            Assert.Null(CosmeticService.LineOf(Kit.D, "catapult"));
            Assert.Null(CosmeticService.LineOf(Kit.D, "towerShip"));
        }

        [Fact(DisplayName = "R-108 사기 · 입히기: 엽전이 모자라면 못 삼, 사면 엽전이 줄고 다시 못 삼. 가진 것만 · 입을 수 있는 계열에만(말은 기병만), 벗기면 기본")]
        public void BuyAndEquip()
        {
            var svc = Svc();
            var s = StartingKitService.CreateNewGame(Kit.D);
            var w = new Wallet(s.Wallet);
            w.TrySpend(ResourceIds.Gold, w.Get(ResourceIds.Gold));
            Assert.False(svc.Buy(s, "armor_brown"));
            Assert.False(svc.Equip(s, "infantry", CosmeticKinds.Armor, "armor_brown")); // 안 가짐
            w.Add(ResourceIds.Gold, 1200);
            Assert.True(svc.Buy(s, "armor_brown"));
            Assert.Equal(700, w.Get(ResourceIds.Gold));
            Assert.False(svc.Buy(s, "armor_brown"));                                   // 이미 가짐
            Assert.True(svc.Equip(s, "infantry", CosmeticKinds.Armor, "armor_brown"));
            Assert.True(svc.Equip(s, "spearman", CosmeticKinds.Armor, "armor_brown")); // 하나 사면 모든 계열에
            Assert.False(svc.Equip(s, "infantry", CosmeticKinds.Armor, "armor_brown")); // 이미 입음
            Assert.False(svc.Equip(s, "infantry", CosmeticKinds.Horse, "armor_brown")); // 종류가 다름
            Assert.True(svc.Buy(s, "horse_navy"));
            Assert.False(svc.Equip(s, "infantry", CosmeticKinds.Horse, "horse_navy"));  // 말은 기병만
            Assert.True(svc.Equip(s, "cavalry", CosmeticKinds.Horse, "horse_navy"));
            Assert.Equal("armor_brown", CosmeticService.Worn(Kit.D, s, "infantry", CosmeticKinds.Armor));
            Assert.True(svc.Equip(s, "infantry", CosmeticKinds.Armor, null));
            Assert.Null(CosmeticService.Worn(Kit.D, s, "infantry", CosmeticKinds.Armor));
            Assert.False(svc.Equip(s, "infantry", CosmeticKinds.Armor, null));          // 벗을 것 없음
        }

        [Fact(DisplayName = "R-108 가진 세트 목록 (2026-11-25): 산 세트는 모두 가진 목록에 (데이터 차례, 입을 수 있는 모든 계열), 언제든 바꿔 입기 · 벗기, 안 가진 것은 더 얻기 목록")]
        public void OwnedList()
        {
            var svc = Svc();
            var s = StartingKitService.CreateNewGame(Kit.D);
            new Wallet(s.Wallet).Add(ResourceIds.Gold, 100000);
            Assert.Empty(svc.OwnedFor(s, "infantry", CosmeticKinds.Armor));
            Assert.Contains(svc.NotOwnedFor(s, "infantry", CosmeticKinds.Armor), d => d.Id == "armor_coin_white");
            Assert.True(svc.Buy(s, "armor_coin_red"));
            Assert.True(svc.Buy(s, "armor_coin_white"));
            Assert.Equal(new[] { "armor_coin_white", "armor_coin_red" }, svc.OwnedFor(s, "infantry", CosmeticKinds.Armor).Select(d => d.Id)); // 데이터 차례
            Assert.Equal(new[] { "armor_coin_white", "armor_coin_red" }, svc.OwnedFor(s, "archer", CosmeticKinds.Armor).Select(d => d.Id));   // 다른 계열에도
            Assert.DoesNotContain(svc.NotOwnedFor(s, "infantry", CosmeticKinds.Armor), d => d.Id == "armor_coin_white");
            Assert.True(svc.Equip(s, "infantry", CosmeticKinds.Armor, "armor_coin_white"));
            Assert.True(svc.Equip(s, "infantry", CosmeticKinds.Armor, "armor_coin_red"));   // 바꿔 입기
            Assert.Equal("armor_coin_red", CosmeticService.Worn(Kit.D, s, "infantry", CosmeticKinds.Armor));
            Assert.Null(CosmeticService.Worn(Kit.D, s, "archer", CosmeticKinds.Armor));             // 계열마다 따로
            Assert.True(svc.Equip(s, "infantry", CosmeticKinds.Armor, null));                // 기본으로
            Assert.Equal(2, svc.OwnedFor(s, "infantry", CosmeticKinds.Armor).Count);          // 벗어도 가진 것은 그대로
        }

        [Fact(DisplayName = "R-108 행동: cosmetic.buy · cosmetic.equip을 기기 · 서버가 같은 처리기로 적용 (세이브에 남음)")]
        public void Actions()
        {
            var runner = new PlayerActionRunner(Kit.D);
            var s = StartingKitService.CreateNewGame(Kit.D);
            new Wallet(s.Wallet).Add(ResourceIds.Gold, 1000);
            Assert.True(runner.Apply(s, PlayerActionRunner.BuyCosmetic("horse_navy")));
            Assert.True(runner.Apply(s, PlayerActionRunner.EquipCosmetic("cavalry", CosmeticKinds.Horse, "horse_navy")));
            Assert.False(runner.Apply(s, PlayerActionRunner.EquipCosmetic("archer", CosmeticKinds.Horse, "horse_navy")));
            var back = SaveJson.Read(SaveJson.Write(s));
            Assert.Contains("horse_navy", back.OwnedCosmetics);
            Assert.Equal("horse_navy", back.EquippedHorse["cavalry"]);
        }

        [Fact(DisplayName = "R-198 병종마다 따로 입기: 방패병에 입혀도 보병 · 근위병은 그대로, 보병을 바꿔도 따라 입던 승급 병종은 예전 모습, 승급 병종만 기본 모습으로, 예전 세이브(계열에만 적힘)는 승급 병종이 따라 입음, 말 색은 기병 계열 병종만")]
        public void PerTroop()
        {
            var svc = Svc();
            var s = StartingKitService.CreateNewGame(Kit.D);
            new Wallet(s.Wallet).Add(ResourceIds.Gold, 100000);
            Assert.True(svc.Buy(s, "armor_coin_white"));
            Assert.True(svc.Buy(s, "armor_coin_red"));
            Assert.True(svc.Buy(s, "horse_navy"));
            const string A = CosmeticKinds.Armor, H = CosmeticKinds.Horse, White = "armor_coin_white", Red = "armor_coin_red";
            string Armor(string troop) => CosmeticService.Worn(Kit.D, s, troop, A);

            // 예전 세이브: 계열 id (= 계열의 첫 병종 id)에만 적혀 있음 → 승급 병종이 따라 입는다
            s.EquippedArmor["infantry"] = White;
            Assert.Equal(White, Armor("infantry"));
            Assert.Equal(White, Armor("shieldbearer"));
            Assert.Equal(White, Armor("guard"));
            Assert.Null(Armor("engineer")); // 공병은 다른 계열
            Assert.Null(Armor("catapult")); // 사람 병사가 아님
            Assert.Null(Armor("nope"));

            // 방패병만 바꾼다: 보병 · 근위병은 그대로
            Assert.True(svc.Equip(s, "shieldbearer", A, Red));
            Assert.Equal(Red, Armor("shieldbearer"));
            Assert.Equal(White, Armor("infantry"));
            Assert.Equal(White, Armor("guard"));
            Assert.False(svc.Equip(s, "shieldbearer", A, Red)); // 이미 그 모습

            // 보병(계열의 첫 병종)을 바꿔도 따라 입던 근위병은 예전 모습 그대로
            Assert.True(svc.Equip(s, "infantry", A, Red));
            Assert.Equal(Red, Armor("infantry"));
            Assert.Equal(White, Armor("guard"));
            Assert.Equal(Red, Armor("shieldbearer"));
            Assert.True(svc.Equip(s, "infantry", A, null)); // 보병만 기본으로
            Assert.Null(Armor("infantry"));
            Assert.Equal(White, Armor("guard"));
            Assert.Equal(Red, Armor("shieldbearer"));

            // 승급 병종을 기본 모습으로
            Assert.True(svc.Equip(s, "shieldbearer", A, null));
            Assert.Null(Armor("shieldbearer"));
            Assert.False(svc.Equip(s, "shieldbearer", A, null)); // 이미 기본

            // 아무것도 안 입은 계열: 첫 병종에 입혀도 승급 병종은 기본 그대로
            Assert.True(svc.Equip(s, "spearman", A, White));
            Assert.Equal(White, Armor("spearman"));
            Assert.Null(Armor("pikeman"));
            Assert.Null(Armor("pikeWall"));

            // 예전 세이브에서 승급 병종만 기본 모습으로 (계열은 입은 채)
            s.EquippedArmor["archer"] = White;
            Assert.Equal(White, Armor("crossbowman"));
            Assert.True(svc.Equip(s, "crossbowman", A, null));
            Assert.Null(Armor("crossbowman"));
            Assert.Equal(White, Armor("archer"));
            Assert.Equal(White, Armor("heavyCrossbow"));

            // 말 색은 기병 계열 병종만, 사람이 아닌 병종 · 모르는 병종은 거절
            Assert.False(svc.Equip(s, "shieldbearer", H, "horse_navy"));
            Assert.True(svc.Equip(s, "heavyCavalry", H, "horse_navy"));
            Assert.Equal("horse_navy", CosmeticService.Worn(Kit.D, s, "heavyCavalry", H));
            Assert.Null(CosmeticService.Worn(Kit.D, s, "cavalry", H));
            Assert.Null(CosmeticService.Worn(Kit.D, s, "ironCavalry", H));
            Assert.False(svc.Equip(s, "catapult", A, White));
            Assert.False(svc.Equip(s, "nope", A, White));

            // 행동 · 세이브: 병종 id로 보내고, 기본 모습을 고른 것("")도 남는다
            var runner = new PlayerActionRunner(Kit.D);
            Assert.True(runner.Apply(s, PlayerActionRunner.EquipCosmetic("guard", A, Red)));
            var back = SaveJson.Read(SaveJson.Write(s));
            Assert.Equal(Red, CosmeticService.Worn(Kit.D, back, "guard", A));
            Assert.Null(CosmeticService.Worn(Kit.D, back, "crossbowman", A));
            Assert.Equal(White, CosmeticService.Worn(Kit.D, back, "archer", A));
        }

    }
}
