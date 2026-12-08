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
    }
}
