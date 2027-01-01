using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Events;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Campaign.Roster;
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

        [Fact(DisplayName = "장수 도감: 닉네임 장수 틀 빼고 모든 장수, 가진 것 표시, 계열 (무장 · 책사)")]
        public void GeneralCodex()
        {
            var state = StartingKitService.CreateNewGame(Kit.D);
            var codex = SecretEngine.GeneralCodex(Kit.D, state);
            Assert.DoesNotContain(codex, e => AvatarGeneral.IsAvatar(e.GeneralId));
            Assert.Equal(Kit.D.Generals.Count - 2, codex.Count);
            Assert.All(codex, e => Assert.Equal(state.FindGeneral(e.GeneralId) != null, e.Owned));
            Assert.All(codex, e => Assert.Equal(GeneralLine.Of(Kit.D.Generals[e.GeneralId]), e.Line));
            Assert.Contains(codex, e => e.Line == GeneralLine.Warrior);
            Assert.Contains(codex, e => e.Line == GeneralLine.Strategist);
        }

        [Fact(DisplayName = "R-215 수집 보상: 등급마다 정한 수를 모으면 차례로 하나씩, 모자라면 못 받고, 나는 세지 않고, 도감 탭에 점")]
        public void CollectionRewardSteps()
        {
            var s = StartingKitService.CreateNewGame(Kit.D);
            s.Generals.RemoveAll(g => !AvatarGeneral.IsAvatar(g.GeneralId));
            Assert.All(CollectionRewards.Progress(Kit.D, s), p => Assert.Equal(0, p.Owned));
            var rare = Kit.D.Collection.StepsOf("rare");
            var pool = Kit.D.Generals.Values.Where(g => g.Grade == "rare").ToList();
            for (int i = 0; i < rare[0].Count - 1; i++) s.Generals.Add(GeneralState.Join(pool[i]));
            var run = new PlayerActionRunner(Kit.D);
            Assert.False(run.Apply(s, PlayerActionRunner.ClaimCollection("rare")));
            Assert.False(run.Apply(s, PlayerActionRunner.ClaimCollection("nope")));
            Assert.False(CollectionRewards.AnyReady(Kit.D, s));
            s.Generals.Add(GeneralState.Join(pool[rare[0].Count - 1]));
            Assert.Contains("codex", TabAlerts.Compute(Kit.D, s, new StoryFlow(Kit.D, Kit.Source, Kit.Clock()), 0));
            s.Wallet.TryGetValue(rare[0].Resource, out long before);
            Assert.True(run.Apply(s, PlayerActionRunner.ClaimCollection("rare")));
            Assert.Equal(before + rare[0].Amount, s.Wallet[rare[0].Resource]);
            Assert.False(run.Apply(s, PlayerActionRunner.ClaimCollection("rare"))); // 다음 단계는 아직
            Assert.Equal(rare[1].Count, CollectionRewards.Progress(Kit.D, s).Single(p => p.Grade == "rare").Next.Count);
            Assert.Equal(1, SaveJson.Read(SaveJson.Write(s)).CollectionClaimed["rare"]);
            // 단계의 마지막 수는 그 등급 장수 수를 넘지 않는다 (다 모을 수 있게)
            foreach (var p in CollectionRewards.Progress(Kit.D, s))
                Assert.True(Kit.D.Collection.StepsOf(p.Grade).Last().Count <= p.Total, p.Grade + " " + p.Total);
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
