using System.Linq;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Flow;
using Game.Online;
using Xunit;

namespace Game.Tests.Campaign
{
    public class GeneralHealTests
    {
        private const long Now = 1_800_000_000;

        private static PlayerAction Heal(string id, long at) => PlayerActionRunner.HealGeneral(id, at);

        [Fact(DisplayName = "R-189 장수 바로 치료: general.heal = 남은 시간(시간 올림) × healGoldPerHourLeft 엽전, 다치지 않음 · 엽전 모자람 · 시각 없음 = 거절")]
        public void HealNowWithGold()
        {
            var s = Kit.Veteran();
            var runner = new PlayerActionRunner(Kit.D);
            var g = s.FindGeneral("general_a");
            g.Status = GeneralStatus.SeriousInjury;
            g.StatusUntilUnixSeconds = Now + 6 * 3600 - 10; // 5시간 59분 50초 남음 → 6시간
            long per = Kit.D.Campaign.HealGoldPerHourLeft;
            Assert.Equal(50, per);
            s.Wallet["gold"] = 6 * per - 1;
            Assert.False(runner.Apply(s, Heal("general_a", Now))); // 엽전 모자람
            Assert.Equal(GeneralStatus.SeriousInjury, g.Status);
            s.Wallet["gold"] = 1000;
            Assert.False(runner.Apply(s, Heal("general_a", 0))); // 행동 시각 없음
            Assert.True(runner.Apply(s, Heal("general_a", Now)));
            Assert.Equal(GeneralStatus.Available, g.Status);
            Assert.Equal(1000 - 6 * per, s.Wallet["gold"]);
            Assert.False(runner.Apply(s, Heal("general_a", Now))); // 다치지 않음
            // 경상: 40분 남음 → 1시간 값
            var b = s.FindGeneral("general_b");
            b.Status = GeneralStatus.LightInjury;
            b.StatusUntilUnixSeconds = Now + 40 * 60;
            Assert.True(runner.Apply(s, Heal("general_b", Now)));
            Assert.Equal(1000 - 7 * per, s.Wallet["gold"]);
            Assert.False(runner.Apply(s, Heal("nobody", Now)));
        }

        [Fact(DisplayName = "R-190 군단 판 저장: 부상 장수 · 병력 0 군단도 판에 둘 수 있음 (출진 · 깃발 수비 검사는 그대로 거절)")]
        public void BoardKeepsInjuredAndEmptyCorps()
        {
            var s = Kit.Veteran();
            var ed = new FormationEditor(Kit.D, s, null);
            Assert.True(ed.Draft.Count >= 2);
            s.FindGeneral(ed.Draft[0].GeneralId).Status = GeneralStatus.SeriousInjury;
            ed.Draft[1].Picks.Clear(); // 병력 0 (병종 없음)
            Assert.Empty(ed.Errors());
            Assert.True(ed.Apply());
            // 출진 검사는 그대로
            var strict = CorpsValidator.Validate(Kit.D, s, ed.Draft);
            Assert.Contains(strict, e => e.Contains(ed.Draft[0].GeneralId));
            Assert.Contains(strict, e => e.Contains(ed.Draft[1].GeneralId));
        }
    }
}
