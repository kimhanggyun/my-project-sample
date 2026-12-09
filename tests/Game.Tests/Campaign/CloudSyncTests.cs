using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Flow;
using Game.Online;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>기기 쪽 동기화 흐름 (docs/impl/server.md 5장) — 서버 대신 기기 안 가짜(LocalOnlineService)로.</summary>
    public class CloudSyncTests
    {
        private static (CloudSync sync, LocalOnlineService online, ServerClock clock) Make()
        {
            var clock = new ServerClock(Kit.Clock());
            var online = new LocalOnlineService(Kit.D, Kit.Source, Kit.Clock());
            return (new CloudSync(online, clock), online, clock);
        }

        private static SyncResult Run(System.Action<System.Action<SyncResult>> call)
        {
            SyncResult r = null;
            call(x => r = x);
            Assert.NotNull(r); // 가짜는 바로 답한다
            return r;
        }

        [Fact(DisplayName = "시작: 서버에 연결 못 하면 기기 세이브 그대로, 연결되면 서버 세이브를 받아 쓴다")]
        public void StartPaths()
        {
            var local = Kit.Veteran();
            var off = Run(done => new CloudSync(new OfflineOnlineService(), null).Start(local, 0, done));
            Assert.Equal((SyncOutcomes.Offline, 0L), (off.Outcome, off.Revision));
            Assert.Same(local, off.State);

            var (sync, _, _) = Make();
            var on = Run(done => sync.Start(local, 0, done));
            Assert.Equal(SyncOutcomes.FromServer, on.Outcome);
            Assert.Equal(1, on.Revision);
            Assert.NotSame(local, on.State);
        }

        [Fact(DisplayName = "가짜 서버는 저장소를 주면 앱을 다시 켜도 세이브가 남는다")]
        public void FakePersists()
        {
            var store = new Game.Foundation.Save.InMemorySaveStore();
            var a = new LocalOnlineService(Kit.D, Kit.Source, Kit.Clock(), store);
            CloudSave first = null;
            a.LoadSave(x => first = x);
            a.SubmitActions(new ActionSubmission { BaseRevision = first.Revision, Actions = { PlayerActionRunner.CreateUnit("catapult") } }, _ => { });
            var b = new LocalOnlineService(Kit.D, Kit.Source, Kit.Clock(), store);
            CloudSave again = null;
            b.LoadSave(x => again = x);
            Assert.Equal(2, again.Revision);
        }

        [Fact(DisplayName = "가짜 서버도 참고 서버처럼 (검토 5-9 · 5-10): 꺼진 상품은 거절, 영수증은 묶음이 통과했을 때만 쓴 것으로")]
        public void FakeServerLikeReference()
        {
            var fake = new LocalOnlineService(Kit.D, Kit.Source, Kit.Clock());
            CloudSave save = null;
            fake.SignIn(_ => { });
            fake.LoadSave(x => save = x);
            string receipt = ReceiptCheck.FakePrefix + "gold_pack_small:once";
            ActionVerdict v = null;
            // 같은 묶음의 뒤 행동이 거절되면 영수증은 타지 않는다
            fake.SubmitActions(new ActionSubmission { BaseRevision = save.Revision, Actions = { PlayerActionRunner.Purchase("gold_pack_small", receipt), PlayerActionRunner.DismissTroops("no_such_unit", 1) } }, x => v = x);
            Assert.False(v.Valid);
            fake.SubmitActions(new ActionSubmission { BaseRevision = v.Save.Revision, Actions = { PlayerActionRunner.Purchase("gold_pack_small", receipt) } }, x => v = x);
            Assert.True(v.Valid, v.Reason);
            // 통과한 뒤에는 쓴 영수증
            fake.SubmitActions(new ActionSubmission { BaseRevision = v.Save.Revision, Actions = { PlayerActionRunner.Purchase("gold_pack_small", receipt) } }, x => v = x);
            Assert.False(v.Valid);
            // 운영에서 끈 상품은 가짜 서버도 받지 않는다
            fake.Content = new ContentToggles { Items = { new ContentToggle { Kind = ContentKinds.Product, Id = "gold_pack_small", Off = true } } };
            fake.SubmitActions(new ActionSubmission { BaseRevision = v.Save.Revision, Actions = { PlayerActionRunner.Purchase("gold_pack_small", ReceiptCheck.FakePrefix + "gold_pack_small:off") } }, x => v = x);
            Assert.False(v.Valid);
            fake.Content = new ContentToggles();
            fake.SubmitActions(new ActionSubmission { BaseRevision = v.Save.Revision, Actions = { PlayerActionRunner.Purchase("gold_pack_small", ReceiptCheck.FakePrefix + "gold_pack_small:off") } }, x => v = x);
            Assert.True(v.Valid, v.Reason);
        }
    }
}
