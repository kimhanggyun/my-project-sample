using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Events;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Campaign.Save;
using Game.Data.Defs;
using Game.Flow;
using Game.Foundation.Math;
using Game.Foundation.Save;
using Game.Progression;
using Xunit;
using static Game.Tests.TestData;

namespace Game.Tests.Campaign
{
    /// <summary>장수 레벨 (성장률 방식, battle.md 2.19.1).</summary>
    public class LevelTests
    {
        private static readonly LevelRules L = Kit.D.Levels;

        [Fact(DisplayName = "경험치가 필요치를 넘으면 레벨업, 능력치는 성장률 × 오른 레벨 (무작위 없음)")]
        public void LevelUp()
        {
            var rates = Kit.D.Generals["general_a"].GrowthRates;
            long need = L.ExpToNext(1) + L.ExpToNext(2);
            var r = LevelEngine.AddExp(L, rates, 1, 0, need + 7);
            Assert.Equal(3, r.Level);
            Assert.Equal(7, r.Exp);
            Assert.Equal(2, r.LevelsGained);
            Assert.Equal(rates["leadership"] * 2, r.StatGains["leadership"]);
            var none = LevelEngine.AddExp(L, rates, 1, 0, L.ExpToNext(1) - 1);
            Assert.Equal(1, none.Level);
            Assert.Empty(none.StatGains);
        }

        [Fact(DisplayName = "최대 레벨이면 더 오르지 않는다")]
        public void MaxLevel()
        {
            var r = LevelEngine.AddExp(L, Kit.D.Generals["general_a"].GrowthRates, L.MaxLevel, 0, 1_000_000);
            Assert.Equal(L.MaxLevel, r.Level);
            Assert.Equal(0, r.LevelsGained);
        }

    }

    /// <summary>스텝 연출이 전투 설정으로 넘어간다.</summary>
    public class StepEventFlowTests
    {
    }

    /// <summary>숨은 보상 (secrets.md).</summary>
    public class SecretTests
    {
        [Fact(DisplayName = "숨은 보상 데이터의 조건·받는 장수 종류는 모두 등록되어 있다")]
        public void Registered() => Assert.Empty(new SecretEngine().Validate(Kit.D));

        [Fact(DisplayName = "장수 도감: 닉네임 장수 틀 빼고 모든 장수, 가진 것 표시, 얻는 곳 (모집 · 처음 · 스토리)")]
        public void GeneralCodex()
        {
            var state = StartingKitService.CreateNewGame(Kit.D);
            var codex = SecretEngine.GeneralCodex(Kit.D, state);
            Assert.DoesNotContain(codex, e => AvatarGeneral.IsAvatar(e.GeneralId));
            Assert.Equal(Kit.D.Generals.Count - 2, codex.Count);
            Assert.All(codex, e => Assert.Equal(state.FindGeneral(e.GeneralId) != null, e.Owned));
            Assert.Contains(codex, e => e.GeneralId == "general_h" && e.Sources.Contains("gacha") && !e.Owned);
            Assert.All(codex, e => Assert.NotEmpty(e.Sources));
            Assert.Contains(codex, e => e.Sources.Contains("start") && e.Owned);
        }

        [Fact(DisplayName = "숨은 보상마다 이름·힌트 문구가 있고, 보상 스킬은 있는 스킬, 특성은 이름이 있다")]
        public void Strings()
        {
            foreach (var s in Kit.D.Secrets)
            {
                Assert.True(Kit.D.Strings.ContainsKey("secret." + s.Id), s.Id + ": 이름");
                Assert.True(s.HintKey != null && Kit.D.Strings.ContainsKey(s.HintKey), s.Id + ": 힌트");
                Assert.True(s.RewardSkill != null || s.RewardTrait != null, s.Id + ": 보상 없음");
                if (s.RewardSkill != null) Assert.True(Kit.D.Skills.ContainsKey(s.RewardSkill), s.Id + ": 스킬 " + s.RewardSkill);
                if (s.RewardTrait != null) Assert.True(Kit.D.Strings.ContainsKey("trait." + s.RewardTrait), s.Id + ": 특성 " + s.RewardTrait);
                if (s.Step != null) Assert.Contains(s.Step, Kit.D.StepIndex.Order);
            }
        }

        private static CampaignState StartOf(string stepId)
        {
            var s = Kit.Veteran();
            foreach (var id in Kit.D.StepIndex.Order) { if (id == stepId) break; s.ClearedSteps.Add(id); }
            return s;
        }

        [Fact(DisplayName = "v2 세이브는 v3로 바뀌고 도감·보관함은 빈 값")]
        public void SaveV3()
        {
            var store = new InMemorySaveStore();
            store.Write("campaign", "{\"version\":2,\"campaign\":{\"Generals\":[],\"Prisoners\":[],\"ExploredBySteps\":{}}}");
            var loaded = new CampaignSaveService(store).Load();
            Assert.Empty(loaded.FoundSecrets);
            Assert.Empty(loaded.SkillBooks);
        }
    }
}
