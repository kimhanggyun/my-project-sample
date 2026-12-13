using System.Linq;
using Game.Campaign;
using Game.Flow;
using Game.Online;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>R-86 개발 행동 (마스터): 자원 지급·모든 스텝 해금·장수 주기.</summary>
    public class DevActionTests
    {
        [Fact(DisplayName = "R-86 dev.grant: 군량·금·옥을 1 ~ 10억만큼 더한다. 음수면 빼고 0에서 멈춘다 (이미 0이면 안 됨). 다른 자원·0·상한 넘으면 안 됨")]
        public void Grant()
        {
            var runner = new PlayerActionRunner(Kit.D);
            var s = StartingKitService.CreateNewGame(Kit.D);
            long supply = s.Wallet["supply"];
            Assert.True(runner.Apply(s, PlayerActionRunner.DevGrant("supply", 50000)));
            Assert.Equal(supply + 50000, s.Wallet["supply"]);
            Assert.True(runner.Apply(s, PlayerActionRunner.DevGrant("gem", 10)));
            Assert.False(runner.Apply(s, PlayerActionRunner.DevGrant("wood", 10)));
            Assert.False(runner.Apply(s, PlayerActionRunner.DevGrant("gold", 0)));
            Assert.False(runner.Apply(s, PlayerActionRunner.DevGrant("gold", PlayerActionRunner.DevGrantMax + 1)));
            // 빼기: 가진 만큼만
            Assert.True(runner.Apply(s, PlayerActionRunner.DevGrant("supply", -20000)));
            Assert.Equal(supply + 30000, s.Wallet["supply"]);
            Assert.True(runner.Apply(s, PlayerActionRunner.DevGrant("supply", -PlayerActionRunner.DevGrantMax)));
            Assert.Equal(0, s.Wallet["supply"]);
            Assert.False(runner.Apply(s, PlayerActionRunner.DevGrant("supply", -1))); // 이미 0
            Assert.False(runner.Apply(s, PlayerActionRunner.DevGrant("gold", -PlayerActionRunner.DevGrantMax - 1)));
            Assert.False(runner.Apply(s, PlayerActionRunner.DevGrant("wood", -10)));
        }

        [Fact(DisplayName = "R-98 avatar.create: 닉네임 장수가 없을 때만 합류 (예전 세이브), 있으면 false")]
        public void AvatarCreate()
        {
            var runner = new PlayerActionRunner(Kit.D);
            var s = StartingKitService.CreateNewGame(Kit.D);
            Assert.False(runner.Apply(s, PlayerActionRunner.AvatarCreate())); // 새 게임은 처음 지급에 있음
            s.Generals.RemoveAll(g => g.GeneralId == AvatarGeneral.GeneralId);
            Assert.True(runner.Apply(s, PlayerActionRunner.AvatarCreate()));
            Assert.Equal(1, s.Generals.Count(g => g.GeneralId == AvatarGeneral.GeneralId));
        }

        [Fact(DisplayName = "R-86 dev.giveGeneral: 없는 장수를 합류시킨다 (\"*\" = 아직 없는 모든 장수, 쉼표로 이으면 여러 명), 이미 있으면 false")]
        public void GiveGeneral()
        {
            var runner = new PlayerActionRunner(Kit.D);
            var s = StartingKitService.CreateNewGame(Kit.D);
            Assert.False(runner.Apply(s, PlayerActionRunner.DevGiveGeneral(s.Generals[0].GeneralId)));
            Assert.False(runner.Apply(s, PlayerActionRunner.DevGiveGeneral("no_such_general")));
            // 고른 장수 여럿: 없는 사람만 합류, 모르는 id · 이미 있는 사람은 건너뜀
            var missing = Kit.D.Generals.Keys.Where(id => !AvatarGeneral.IsAvatar(id) && s.FindGeneral(id) == null).OrderBy(id => id, System.StringComparer.Ordinal).Take(3).ToList();
            Assert.Equal(3, missing.Count);
            int had = s.Generals.Count;
            Assert.True(runner.Apply(s, PlayerActionRunner.DevGiveGenerals(new[] { missing[0], "no_such_general", s.Generals[0].GeneralId, missing[1], missing[0] })));
            Assert.Equal(had + 2, s.Generals.Count);
            Assert.NotNull(s.FindGeneral(missing[0]));
            Assert.NotNull(s.FindGeneral(missing[1]));
            Assert.Null(s.FindGeneral(missing[2]));
            Assert.False(runner.Apply(s, PlayerActionRunner.DevGiveGenerals(new[] { missing[0], missing[1] })));
            Assert.True(runner.Apply(s, PlayerActionRunner.DevGiveGeneral("*")));
            foreach (var id in Kit.D.Generals.Keys) if (id != AvatarGeneral.HiredId) Assert.NotNull(s.FindGeneral(id)); // 고용 틀(avatar_hired)은 주지 않는다
            Assert.Null(s.FindGeneral(AvatarGeneral.HiredId));
            Assert.False(runner.Apply(s, PlayerActionRunner.DevGiveGeneral("*")));
            Assert.True(ActionKinds.IsDev(ActionKinds.DevGrant));
            Assert.False(ActionKinds.IsDev(ActionKinds.MailClaim));
        }
    }
}
