using System;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Flow;
using Game.Foundation.Time;
using Game.Online;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>오프라인 기록 나중에 올리기 (verification R-42, docs/impl/server.md 5장) — 가짜 서버 + 끊었다 이었다 하는 연결.</summary>
    public class JournalTests
    {
        /// <summary>서버 연결을 끊었다 이었다 한다 (끊기면 모든 요청이 null = 닿지 않음).</summary>
        private sealed class Flaky : IOnlineService
        {
            private readonly IOnlineService _inner;
            public bool Down = false;
            public Flaky(IOnlineService inner) { _inner = inner; }
            public bool IsAvailable => !Down;
            public string AccountId => _inner.AccountId;
            public void SignIn(Action<bool> done) { if (Down) done(false); else _inner.SignIn(done); }
            public void GetTime(Action<ServerTimeResponse> done) { if (Down) done(null); else _inner.GetTime(done); }
            public void GetStatus(Action<ServerStatusResponse> done) { if (Down) done(null); else _inner.GetStatus(done); }
            public void GetContent(Action<ContentToggles> done) { if (Down) done(null); else _inner.GetContent(done); }
            public void LoadSave(Action<CloudSave> done) { if (Down) done(null); else _inner.LoadSave(done); }
            public void PutSave(SavePutRequest r, Action<SavePutResponse> done) { if (Down) done(null); else _inner.PutSave(r, done); }
            public void SubmitBattle(BattleSubmission s, Action<BattleVerdict> done) { if (Down) done(null); else _inner.SubmitBattle(s, done); }
            public void SubmitActions(ActionSubmission s, Action<ActionVerdict> done) { if (Down) done(null); else _inner.SubmitActions(s, done); }
            public void GetListings(string kind, Action<HireListResponse> done) { if (Down) done(null); else _inner.GetListings(kind, done); }
            public void RegisterHire(HireListingRequest r, Action<HireListingResponse> done) { if (Down) done(null); else _inner.RegisterHire(r, done); }
            public void Unregister(string id, Action<bool?> done) { if (Down) done(null); else _inner.Unregister(id, done); }
            public void GetMail(Action<MailListResponse> done) { if (Down) done(null); else _inner.GetMail(done); }
            public void CheckIn(Action<AttendanceResponse> done) { if (Down) done(null); else _inner.CheckIn(done); }
            public void GetPushSettings(Action<PushSettings> done) { if (Down) done(null); else _inner.GetPushSettings(done); }
            public void SetPushSettings(PushSettings settings, Action<PushSettings> done) { if (Down) done(null); else _inner.SetPushSettings(settings, done); }
            public void RegisterPushToken(PushTokenRequest request, Action<bool?> done) { if (Down) done(null); else _inner.RegisterPushToken(request, done); }
            public void ShareReplay(ShareReplayRequest r, Action<ShareReplayResponse> done) { if (Down) done(null); else _inner.ShareReplay(r, done); }
            public void GetSharedReplays(string s, Action<SharedReplayListResponse> done) { if (Down) done(null); else _inner.GetSharedReplays(s, done); }
            public void GetSharedReplay(string id, Action<SharedReplayResponse> done) { if (Down) done(null); else _inner.GetSharedReplay(id, done); }
            public void GetHireReplay(string id, Action<HireReplayResponse> done) { if (Down) done(null); else _inner.GetHireReplay(id, done); }
            public void GetTerritory(Action<TerritoryResponse> done) { if (Down) done(null); else _inner.GetTerritory(done); }
            public void GetTerritoryAround(string at, long r, Action<TerritoryResponse> done) { if (Down) done(null); else _inner.GetTerritoryAround(at, r, done); }
            public void GetProfile(Action<ProfileResponse> done) { if (Down) done(null); else _inner.GetProfile(done); }
            public void SetNickname(string n, Action<NicknameResponse> done) { if (Down) done(null); else _inner.SetNickname(n, done); }
            public void CheckNickname(string n, Action<NicknameResponse> done) { if (Down) done(null); else _inner.CheckNickname(n, done); }
            public void DeleteAccount(Action<DeleteAccountResponse> done) { if (Down) done(null); else _inner.DeleteAccount(done); }
            public void LinkFirebase(string t, Action<LinkResponse> done) { if (Down) done(null); else _inner.LinkFirebase(t, done); }
            public void GetNames(System.Collections.Generic.IReadOnlyCollection<string> ids, Action<NamesResponse> done) { if (Down) done(null); else _inner.GetNames(ids, done); }
            public void CollectTerritory(Action<MailListResponse> done) { if (Down) done(null); else _inner.CollectTerritory(done); }
            public void CollectFlag(string regionId, Action<MailListResponse> done) { if (Down) done(null); else _inner.CollectFlag(regionId, done); }
            public void RegisterDefense(DefenseRequest r, Action<DefenseResponse> done) { if (Down) done(null); else _inner.RegisterDefense(r, done); }
            public void PlantFlag(PlantRequest request, Action<PlantResponse> done) => done?.Invoke(null);
            public void RecallFlag(RecallRequest request, Action<RecallResponse> done) => done?.Invoke(null);
            public void SetFlagBoard(FlagBoardRequest request, Action<PlantResponse> done) => done?.Invoke(null);
            public void DevSeedFlags(DevSeedRequest request, Action<TerritoryResponse> done) => done?.Invoke(null);
            public void StartSiege(SiegeRequest request, Action<SiegeResponse> done) => done?.Invoke(null);
            public void CancelSiege(string flagKey, Action<bool?> done) => done?.Invoke(null);
            public void GetAlliances(Action<AllianceListResponse> done) { if (Down) done(null); else _inner.GetAlliances(done); }
            public void CreateAlliance(string n, Action<AllianceResponse> done) { if (Down) done(null); else _inner.CreateAlliance(n, done); }
            public void JoinAlliance(string id, Action<AllianceResponse> done) { if (Down) done(null); else _inner.JoinAlliance(id, done); }
            public void LeaveAlliance(Action<AllianceResponse> done) { if (Down) done(null); else _inner.LeaveAlliance(done); }
            public void ManageAlliance(AllianceManageRequest r, Action<AllianceResponse> done) { if (Down) done(null); else _inner.ManageAlliance(r, done); }
        }

        private sealed class World
        {
            public ManualTimeProvider ServerTime = Kit.Clock();
            public LocalOnlineService Server;
            public Flaky Net;
            public CloudSync Sync;
            public ServerClock Clock;
            public OnlineLink Link = new OnlineLink();
            public CampaignState State;

            public World()
            {
                Server = new LocalOnlineService(Kit.D, Kit.Source, ServerTime);
                Net = new Flaky(Server);
                Clock = new ServerClock(ServerTime); // 기기 시계 = 서버 시계 (차이 0)
                Sync = new CloudSync(Net, Clock);
                SyncResult start = null;
                Sync.Start(null, 0, r => start = r);
                State = start.State;
                Link.Revision = start.Revision;
            }

            public void Do(PlayerAction a)
            {
                Assert.True(new PlayerActionRunner(Kit.D).Apply(State, a));
                a.DoneAtUnixSeconds = Clock.UtcNow.ToUnixTimeSeconds();
                Link.Journal.Add(new JournalEntry { Action = a });
            }

            public SyncResult Flush()
            {
                SyncResult r = null;
                Sync.FlushJournal(Link, State, x => r = x);
                Assert.NotNull(r);
                return r;
            }

            public CloudSave ServerSave()
            {
                CloudSave s = null;
                Server.LoadSave(x => s = x);
                return s;
            }
        }

        private static PlayerAction ChangeFormation(CampaignState state)
        {
            var draft = new Game.Campaign.Roster.FormationEditor(Kit.D, state).Draft;
            draft[0].Formation = draft[0].Formation == "craneWing" ? "column" : "craneWing";
            return PlayerActionRunner.SaveFormation(null, draft);
        }

        [Fact(DisplayName = "예전 형식(행동만 남긴 기록)은 읽을 때 새 기록으로 옮긴다")]
        public void LinkUpgrade()
        {
            var json = "{\"Revision\":4,\"Pending\":[{\"Kind\":\"unit.create\",\"TroopType\":\"cavalry\"}]}";
            var link = OnlineJson.Read<OnlineLink>(json).Upgrade();
            Assert.Single(link.Journal);
            Assert.Equal(ActionKinds.UnitCreate, link.Journal[0].Action.Kind);
            Assert.Null(link.Pending);
        }
    }
}
