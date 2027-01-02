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
            /// <summary>다음 행동 제출 하나에만 답하고 그 뒤로 끊긴다.</summary>
            public bool CutAfterNextActions;
            public Flaky(IOnlineService inner) { _inner = inner; }
            public bool IsAvailable => !Down;
            public string AccountId => _inner.AccountId;
            public void SignIn(Action<bool> done) { if (Down) done(false); else _inner.SignIn(done); }
            public void GetTime(Action<ServerTimeResponse> done) { if (Down) done(null); else _inner.GetTime(done); }
            public void GetStatus(Action<ServerStatusResponse> done) { if (Down) done(null); else _inner.GetStatus(done); }
            public void GetContent(Action<ContentToggles> done) { if (Down) done(null); else _inner.GetContent(done); }
            public void LoadSave(Action<CloudSave> done) { if (Down) done(null); else _inner.LoadSave(done); }
            public void SubmitBattle(BattleSubmission s, Action<BattleVerdict> done) { if (Down) done(null); else _inner.SubmitBattle(s, done); }
            public void SubmitActions(ActionSubmission s, Action<ActionVerdict> done) { if (Down) { done(null); return; } if (CutAfterNextActions) { CutAfterNextActions = false; Down = true; } _inner.SubmitActions(s, done); }
            public void GetListings(string kind, Action<HireListResponse> done) { if (Down) done(null); else _inner.GetListings(kind, done); }
            public void RegisterHire(HireListingRequest r, Action<HireListingResponse> done) { if (Down) done(null); else _inner.RegisterHire(r, done); }
            public void Unregister(string id, Action<bool?> done) { if (Down) done(null); else _inner.Unregister(id, done); }
            public void GetMail(Action<MailListResponse> done) { if (Down) done(null); else _inner.GetMail(done); }
            public void CheckIn(Action<AttendanceResponse> done) { if (Down) done(null); else _inner.CheckIn(done); }
            public void AttendanceStatus(Action<AttendanceResponse> done) { if (Down) done(null); else _inner.AttendanceStatus(done); }
            public void RedeemCoupon(string code, Action<CouponResponse> done) { if (Down) done(null); else _inner.RedeemCoupon(code, done); }
            public void GetPushSettings(Action<PushSettings> done) { if (Down) done(null); else _inner.GetPushSettings(done); }
            public void SetPushSettings(PushSettings settings, Action<PushSettings> done) { if (Down) done(null); else _inner.SetPushSettings(settings, done); }
            public void RegisterPushToken(PushTokenRequest request, Action<bool?> done) { if (Down) done(null); else _inner.RegisterPushToken(request, done); }
            public void GetHireReplay(string id, Action<HireReplayResponse> done) { if (Down) done(null); else _inner.GetHireReplay(id, done); }
            public void GetFlagRecords(Action<FlagRecordResponse> done) { if (Down) done(null); else _inner.GetFlagRecords(done); }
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

        private static long Gold(CampaignState s) => s.Wallet.TryGetValue(Game.Economy.ResourceIds.Gold, out var g) ? g : 0;

        [Fact(DisplayName = "무작위를 서버가 정하는 행동 (모집, 검토 7-3): 기기는 먼저 적용하지 않고 보내 서버가 쓴 시드 · 세이브를 받는다 — 그 시드로 다시 구하면 서버 세이브와 같음. 기록이 남아 있거나 닿지 않으면 Offline (아무것도 안 바뀜), 서버가 안 받으면 Rejected + 서버 세이브")]
        public void ServerSeeded()
        {
            var w = new World();
            long now = w.Clock.UtcNow.ToUnixTimeSeconds();
            string before = SaveJson.Write(w.State);
            SyncResult Ask(PlayerAction a) { SyncResult r = null; w.Sync.SubmitSeeded(w.Link, a, x => r = x); Assert.NotNull(r); return r; }

            // 닿지 않음: 아무것도 바뀌지 않는다 (기록에도 남지 않음)
            w.Net.Down = true;
            long rev0 = w.Link.Revision;
            Assert.Equal(SyncOutcomes.Offline, Ask(PlayerActionRunner.DrawGachaFree("standard", 7, now)).Outcome);
            Assert.Empty(w.Link.Journal);
            w.Net.Down = false;
            Assert.Equal(before, w.ServerSave().Json);

            // 기록이 남아 있으면 보내지 않는다 (서버 세이브와 자리가 다름)
            w.Do(ChangeFormation(w.State));
            Assert.Equal(SyncOutcomes.Offline, Ask(PlayerActionRunner.DrawGachaFree("standard", 7, now)).Outcome);
            Assert.Equal(SyncOutcomes.Accepted, w.Flush().Outcome);
            string synced = w.ServerSave().Json;

            // 보냄: 서버가 시드를 정해 반영
            var ok = Ask(PlayerActionRunner.DrawGachaFree("standard", 7, now));
            Assert.Equal(SyncOutcomes.Accepted, ok.Outcome);
            Assert.NotEqual(7UL, ok.Seed);
            Assert.Equal(w.ServerSave().Revision, w.Link.Revision);
            Assert.True(w.Link.Revision > rev0);
            var again = SaveJson.Read(synced);
            Assert.True(new PlayerActionRunner(Kit.D).Apply(again, PlayerActionRunner.DrawGachaFree("standard", ok.Seed, now)));
            Assert.Equal(SaveJson.Write(ok.State), SaveJson.Write(again));

            // 오늘 무료를 다 써서 서버가 받지 않음: Rejected + 서버 세이브 그대로
            var no = Ask(PlayerActionRunner.DrawGachaFree("standard", 8, now));
            Assert.Equal(SyncOutcomes.Rejected, no.Outcome);
            Assert.Equal(SaveJson.Write(ok.State), SaveJson.Write(no.State));
        }

        [Fact(DisplayName = "기록을 버릴 때 결제 행동은 남겨 서버 세이브 위에 다시 보낸다: 다른 기기가 앞서 가 기록이 거절돼도 결제는 반영, 결과는 Rejected")]
        public void PurchaseSurvivesRejection()
        {
            var w = new World();
            long gold0 = Gold(w.State);
            // 다른 기기가 서버 세이브를 앞서 가게 함 (이 기기의 판은 낡음)
            w.Server.SubmitActions(new ActionSubmission { BaseRevision = w.Link.Revision, Actions = { PlayerActionRunner.CreateUnit("catapult") } }, _ => { });
            w.Do(ChangeFormation(w.State));
            w.Do(PlayerActionRunner.Purchase("gold_pack_small", ReceiptCheck.FakePrefix + "gold_pack_small:keep1"));
            long bought = Gold(w.State) - gold0;
            Assert.True(bought > 0);

            var r = w.Flush();
            Assert.Equal(SyncOutcomes.Rejected, r.Outcome); // 편성 바꾸기는 버려짐
            Assert.Empty(w.Link.Journal);
            Assert.Equal(gold0 + bought, Gold(r.State));    // 결제는 서버 세이브에 들어감
            Assert.Equal(w.ServerSave().Revision, r.Revision);
            Assert.Equal(w.ServerSave().Revision, w.Link.Revision);
            Assert.Equal(gold0 + bought, Gold(SaveJson.Read(w.ServerSave().Json)));
        }

        [Fact(DisplayName = "서버가 콕 집어 거절한 결제 · 한 번 남겼던 결제는 다시 남기지 않는다 (되풀이 없음), 서버에 닿지 않으면 남긴 결제는 기록에 남는다")]
        public void PurchaseKeptOnce()
        {
            // 거절된 그 결제는 버린다
            var w = new World();
            w.Link.Journal.Add(new JournalEntry { Action = PlayerActionRunner.Purchase("no_such_product", ReceiptCheck.FakePrefix + "x") });
            Assert.Equal(SyncOutcomes.Rejected, w.Flush().Outcome);
            Assert.Empty(w.Link.Journal);

            // 남기기: 결제만, 시각은 0으로, 두 번째에는 버림
            var a = PlayerActionRunner.Purchase("gold_pack_small", ReceiptCheck.FakePrefix + "gold_pack_small:keep2");
            a.DoneAtUnixSeconds = 123;
            var journal = new System.Collections.Generic.List<JournalEntry>
            {
                new JournalEntry { Action = PlayerActionRunner.CreateUnit("catapult") },
                new JournalEntry { Action = a },
                new JournalEntry { Action = PlayerActionRunner.Purchase("gold_pack_small", null) }, // 영수증 없음
            };
            Assert.Equal(1, CloudSync.KeepPurchases(journal));
            Assert.Same(a, journal[0].Action);
            Assert.True(journal[0].Kept);
            Assert.Equal(0, a.DoneAtUnixSeconds);
            Assert.Equal(0, CloudSync.KeepPurchases(journal));
            Assert.Empty(journal);

            // 거절된 뒤 서버에 닿지 않으면: 결과는 Rejected(서버 세이브), 남긴 결제는 기록에 남아 다음에 보냄
            var w2 = new World();
            long gold0 = Gold(w2.State);
            w2.Server.SubmitActions(new ActionSubmission { BaseRevision = w2.Link.Revision, Actions = { PlayerActionRunner.CreateUnit("catapult") } }, _ => { });
            w2.Do(PlayerActionRunner.Purchase("gold_pack_small", ReceiptCheck.FakePrefix + "gold_pack_small:keep3"));
            long bought = Gold(w2.State) - gold0;
            w2.Net.CutAfterNextActions = true; // 첫 제출(거절)에는 답하고 그 뒤로 끊김
            var r = w2.Flush();
            Assert.Equal(SyncOutcomes.Rejected, r.Outcome);
            Assert.Equal(gold0, Gold(r.State));
            Assert.Single(w2.Link.Journal);
            w2.State = r.State;
            w2.Net.Down = false;
            var again = w2.Flush();
            Assert.Equal(SyncOutcomes.Accepted, again.Outcome);
            Assert.Equal(gold0 + bought, Gold(again.State));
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
