using System.Linq;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Flow;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>디자인 시안 04·05가 쓰는 값 (스토리 카드, 장수 정렬·할 일 점, 약관 다시 동의).</summary>
    public class ScreenDataTests
    {
        [Fact(DisplayName = "장수 정렬: 나(신화)는 늘 맨 앞, 그다음 등급(높은 순)·레벨·출전 가능 먼저, 할 일 점은 탭 할 일 점과 같은 조건 (R-182)")]
        public void GeneralSortAndAttention()
        {
            var s = StartingKitService.CreateNewGame(Kit.D);
            new PlayerActionRunner(Kit.D).Apply(s, PlayerActionRunner.DevGiveGeneral("*"));
            var byGrade = GeneralRoster.Sorted(Kit.D, s.Generals, GeneralSorts.Grade);
            // R-182: 나(닉네임 장수)는 어느 정렬이든 맨 앞, 등급 = 신화(뽑기 확률 0)
            Assert.Equal(AvatarGeneral.GeneralId, byGrade[0].GeneralId);
            Assert.Equal(AvatarGeneral.GeneralId, GeneralRoster.Sorted(Kit.D, s.Generals, GeneralSorts.Level)[0].GeneralId);
            Assert.Equal(AvatarGeneral.GeneralId, GeneralRoster.MineFirst(s.Generals)[0].GeneralId);
            Assert.Equal("myth", Kit.D.Generals[AvatarGeneral.GeneralId].Grade);
            Assert.Equal(Game.Foundation.Math.Fix.Zero, Kit.D.Gacha.Grade("myth").Rate);
            for (int i = 2; i < byGrade.Count; i++)
                Assert.True(GeneralRoster.GradeRank(Kit.D, byGrade[i - 1].GeneralId) >= GeneralRoster.GradeRank(Kit.D, byGrade[i].GeneralId));
            s.Generals[0].Status = GeneralStatus.SeriousInjury;
            var ready = GeneralRoster.Sorted(Kit.D, s.Generals, GeneralSorts.Ready);
            Assert.Equal(GeneralStatus.SeriousInjury, ready.Last().Status); // 나머지는 모두 출전 가능
            Assert.NotEqual(s.Generals[0].GeneralId, ready[0].GeneralId);
            // 등급 거르기 (2026-12-31): 전체 = 그대로, 고르면 그 등급만 · 등급을 다 더하면 전체
            Assert.Equal(s.Generals.Count, GeneralRoster.OfGrade(Kit.D, s.Generals, null).Count);
            Assert.All(GeneralRoster.OfGrade(Kit.D, s.Generals, "rare"), g => Assert.Equal("rare", Kit.D.Generals[g.GeneralId].Grade));
            Assert.Equal(s.Generals.Count, Kit.D.Gacha.Grades.Sum(g => GeneralRoster.OfGrade(Kit.D, s.Generals, g.Id).Count));
            // 편성 · 미편성 거르기 (2026-12-31): 둘을 더하면 전체, 깃발에 나간 장수는 편성
            var none = new System.Collections.Generic.HashSet<string>();
            var with = GeneralRoster.WithUnit(s, s.Generals, none, true); var without = GeneralRoster.WithUnit(s, s.Generals, none, false);
            Assert.Equal(s.Generals.Count, with.Count + without.Count);
            Assert.All(with, g => Assert.True(Game.Campaign.Roster.GeneralUnits.Of(s, g.GeneralId).Troops > 0));
            Game.Campaign.Roster.GeneralUnits.SendOut(s, with[0].GeneralId);
            Assert.Contains(GeneralRoster.WithUnit(s, s.Generals, none, false), g => g.GeneralId == with[0].GeneralId);
            none.Add(with[0].GeneralId);
            Assert.Contains(GeneralRoster.WithUnit(s, s.Generals, none, true), g => g.GeneralId == with[0].GeneralId);
            bool any = s.Generals.Any(g => GeneralRoster.NeedsAttention(Kit.D, s, g.GeneralId));
            var tabs = TabAlerts.Compute(Kit.D, s, new StoryFlow(Kit.D, Kit.Source, Kit.Clock()), 0);
            Assert.Equal(tabs.Contains("general"), any);
        }

        [Fact(DisplayName = "약관 다시 동의: 예전 판으로 동의했으면 true, 처음(기록 없음·0)이면 false")]
        public void TermsReagree()
        {
            var f = StartupFlow.Load(Kit.Source);
            Assert.False(f.IsReagree(null));
            Assert.False(f.IsReagree(new StartupRecord { TermsVersion = 0 }));
            Assert.False(f.IsReagree(new StartupRecord { TermsVersion = f.TermsVersion }));
            Assert.True(f.IsReagree(new StartupRecord { TermsVersion = f.TermsVersion - 1 }) || f.TermsVersion == 1);
        }
    }
}
