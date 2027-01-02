using System;
using System.Collections.Generic;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Campaign.Save;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Foundation.Save;
using Game.Foundation.Time;
using Game.Online;

namespace Game.Flow
{
    /// <summary>세이브 ↔ 클라우드 세이브 JSON (기기·서버 공통 형식).</summary>
    public static class SaveJson
    {
        public static string Write(CampaignState state)
        {
            var mem = new InMemorySaveStore();
            new CampaignSaveService(mem).Save(state);
            return mem.Read(CampaignSaveService.DefaultKey);
        }

        public static CampaignState Read(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                var mem = new InMemorySaveStore();
                mem.Write(CampaignSaveService.DefaultKey, json);
                return new CampaignSaveService(mem).Load();
            }
            catch (Exception) { return null; }
        }
    }

    /// <summary>서버 시각 = 기기 시각 + 차이 (서버 시각을 받으면 맞춘다). 시간에 달린 규칙(부상 회복 …)이 서버와 같게 계산된다.</summary>
    public sealed class ServerClock : ITimeProvider
    {
        private readonly ITimeProvider _device;
        public long OffsetSeconds { get; private set; }

        public ServerClock(ITimeProvider device) { _device = device; }

        public DateTimeOffset UtcNow => _device.UtcNow.AddSeconds(OffsetSeconds);

        public void Sync(long serverUnixSeconds) => OffsetSeconds = serverUnixSeconds - _device.UtcNow.ToUnixTimeSeconds();
    }

    public static class SyncOutcomes
    {
        /// <summary>서버 세이브를 받아 씀.</summary>
        public const string FromServer = "fromServer";
        /// <summary>서버에 연결하지 못함: 기기 세이브 그대로.</summary>
        public const string Offline = "offline";
        /// <summary>전투가 서버에서 반영됨.</summary>
        public const string Accepted = "accepted";
        /// <summary>서버가 전투를 거절: 서버 세이브로 되돌림.</summary>
        public const string Rejected = "rejected";
        /// <summary>서버에 닿지 않아 기록(행동·전투)을 기기에 남겨 둠: 다음 연결 때 차례로 올린다 (R-42).</summary>
        public const string Queued = "queued";
    }

    public sealed class SyncResult
    {
        public string Outcome { get; internal set; }
        /// <summary>앞으로 쓸 진행 상태 (Offline이면 넘긴 기기 상태 그대로).</summary>
        public CampaignState State { get; internal set; }
        /// <summary>서버 Revision (Offline이면 그대로).</summary>
        public long Revision { get; internal set; }
        public BattleVerdict Verdict { get; internal set; }
        /// <summary>거절됐을 때 까닭 (진단용, 화면의 "서버가 받지 않았습니다"에 보임): 행동이면 "까닭 · 순번 · 행동 종류", 전투면 판정 까닭.</summary>
        public string RejectReason { get; internal set; }
        /// <summary>서버가 실제로 쓴 시드 (<see cref="CloudSync.SubmitSeeded"/>가 받아들여졌을 때).</summary>
        public ulong Seed { get; internal set; }
    }

    /// <summary>
    /// 기기 쪽 동기화 흐름 (docs/impl/server.md 5장). 서버가 세이브의 주인이다 (R-40).
    /// 시작: 로그인 → 서버 시각 → 서버 세이브. 서버 세이브를 받아 쓴다 (기기 세이브를 통째로 올리는 길은 없음, R-41).
    /// 전투 뒤: 결과를 제출하고, 서버가 반영한 세이브를 받아 쓴다. 거절되면 서버 세이브로 되돌린다. 서버에 닿지 않으면 기기 결과를 그대로 둔다.
    /// </summary>
    public sealed class CloudSync
    {
        private readonly IOnlineService _online;
        private readonly ServerClock _clock;

        public CloudSync(IOnlineService online, ServerClock clock)
        {
            _online = online;
            _clock = clock;
        }

        /// <param name="localRevision">이 기기가 마지막으로 맞춘 서버 Revision (한 번도 안 맞췄으면 0).</param>
        public void Start(CampaignState local, long localRevision, Action<SyncResult> done)
        {
            var offline = new SyncResult { Outcome = SyncOutcomes.Offline, State = local, Revision = localRevision };
            _online.SignIn(ok =>
            {
                if (!ok) { done(offline); return; }
                _online.GetTime(t =>
                {
                    if (t != null) _clock?.Sync(t.UnixSeconds);
                    _online.LoadSave(save =>
                    {
                        var server = save == null ? null : SaveJson.Read(save.Json);
                        if (server == null) { done(offline); return; }
                        done(new SyncResult { Outcome = SyncOutcomes.FromServer, State = server, Revision = save.Revision });
                    });
                });
            });
        }

        /// <summary>
        /// 기기 행동 제출 (R-41): 서버가 자기 세이브에 다시 적용한 세이브를 받는다. 거절되면 서버 세이브로 되돌린다. 서버에 닿지 않으면 Offline (행동은 기기에 남겨 두고 나중에 다시).
        /// </summary>
        /// <param name="local">기기에서 행동을 적용한 상태 (서버에 닿지 않으면 그대로 쓴다).</param>
        public void SubmitActions(ActionSubmission submission, CampaignState local, Action<SyncResult> done)
        {
            _online.SubmitActions(submission, verdict =>
            {
                var server = verdict?.Save == null ? null : SaveJson.Read(verdict.Save.Json);
                if (verdict == null || server == null) { done(new SyncResult { Outcome = SyncOutcomes.Offline, State = local, Revision = submission.BaseRevision }); return; }
                done(new SyncResult { Outcome = verdict.Valid ? SyncOutcomes.Accepted : SyncOutcomes.Rejected, State = server, Revision = verdict.Save.Revision });
            });
        }

        /// <summary>
        /// 무작위를 서버가 정하는 행동 하나 (<see cref="ActionKinds.ServerSeeded"/>: 모집 · 무료 모집 · 포로 등용, 검토 7-3).
        /// 기기는 먼저 적용하지 않고 보낸다 — 남은 기록을 다 올린 뒤에 부른다 (기록이 남아 있으면 서버 세이브와 자리가 달라 Offline으로 돌려준다).
        /// Accepted = 서버가 반영한 세이브 + 서버가 쓴 시드 (같은 시드로 기기가 결과를 다시 구해 보여 준다), Rejected = 서버 세이브로 되돌림,
        /// Offline = 서버에 닿지 않음 (아무것도 바뀌지 않음 · 기록에도 남기지 않는다 — 다음에 올리면 서버가 다른 결과를 내므로).
        /// </summary>
        public void SubmitSeeded(OnlineLink link, PlayerAction action, Action<SyncResult> done)
        {
            if (link.Journal.Count > 0 || action == null) { done(new SyncResult { Outcome = SyncOutcomes.Offline, Revision = link.Revision }); return; }
            _online.SubmitActions(new ActionSubmission { BaseRevision = link.Revision, Actions = new List<PlayerAction> { action } }, v =>
            {
                var server = v?.Save == null ? null : SaveJson.Read(v.Save.Json);
                if (v == null || server == null) { done(new SyncResult { Outcome = SyncOutcomes.Offline, Revision = link.Revision }); return; }
                link.Revision = v.Save.Revision;
                done(new SyncResult
                {
                    Outcome = v.Valid ? SyncOutcomes.Accepted : SyncOutcomes.Rejected, State = server, Revision = v.Save.Revision,
                    Seed = v.Valid && v.Seeds != null && v.Seeds.Count > 0 ? v.Seeds[0] : action.Seed,
                    RejectReason = v.Valid ? null : v.Reason + " " + action.Kind + " (rev " + v.Save.Revision + ")",
                });
            });
        }

        /// <summary>
        /// 남은 기록(link.Journal: 행동·전투, 한 순서)을 차례로 보낸다 (R-41, R-42). 이어진 행동은 한 묶음으로, 전투는 하나씩.
        /// 받아들여질 때마다 기록을 지우고 link.Revision을 올린다. 끝까지 맞으면 Accepted + 마지막 서버 세이브.
        /// 하나라도 거절되면 남은 기록을 버리고 Rejected + 서버 세이브 (기기 세이브가 서버와 갈라졌으므로).
        /// 다만 결제 행동은 남겨 (KeepPurchases) 받은 서버 세이브 위에 바로 한 번 더 보낸다 — 결과는 그대로 Rejected, 세이브는 결제가 들어간 것.
        /// 서버에 닿지 않으면 남은 기록을 그대로 두고 Queued + 기기 상태 (다음에 이어서).
        /// </summary>
        public void FlushJournal(OnlineLink link, CampaignState local, Action<SyncResult> done)
        {
            CampaignState lastServer = null;
            BattleVerdict lastBattle = null;

            string rejectReason = null;
            bool rejected = false;      // 한 번 거절돼 서버 세이브로 되돌린 뒤 (남긴 결제를 다시 보내는 중)
            PlayerAction failed = null; // 서버가 콕 집어 거절한 행동

            // 닿지 않거나 다 보냈을 때: 거절된 적이 있으면 Rejected + 마지막 서버 세이브 (기기 상태는 이미 갈라졌다)
            SyncResult Stopped(string outcome) => rejected
                ? new SyncResult { Outcome = SyncOutcomes.Rejected, State = lastServer, Revision = link.Revision, Verdict = lastBattle, RejectReason = rejectReason }
                : new SyncResult { Outcome = outcome, State = outcome == SyncOutcomes.Accepted ? lastServer ?? local : local, Revision = link.Revision, Verdict = lastBattle };

            void Handle(int count, bool valid, CloudSave save, BattleVerdict battle)
            {
                if (battle != null) lastBattle = battle;
                var server = save == null ? null : SaveJson.Read(save.Json);
                if (!valid)
                {
                    int kept = KeepPurchases(link.Journal, failed);
                    if (server != null && kept > 0)
                    {
                        // 남긴 결제를 받은 서버 세이브 위에 바로 다시 (또 거절되면 Kept라 그때는 버려진다)
                        rejected = true;
                        link.Revision = save.Revision;
                        lastServer = server;
                        Next();
                        return;
                    }
                    if (server != null) { done(new SyncResult { Outcome = SyncOutcomes.Rejected, State = server, Revision = save.Revision, Verdict = lastBattle, RejectReason = rejectReason }); return; }
                    _online.LoadSave(s =>
                    {
                        var st = s == null ? null : SaveJson.Read(s.Json);
                        done(st == null
                            ? new SyncResult { Outcome = SyncOutcomes.Queued, State = local, Revision = link.Revision, Verdict = lastBattle }
                            : new SyncResult { Outcome = SyncOutcomes.Rejected, State = st, Revision = s.Revision, Verdict = lastBattle, RejectReason = rejectReason });
                    });
                    return;
                }
                if (server == null) { done(Stopped(SyncOutcomes.Queued)); return; }
                link.Journal.RemoveRange(0, Math.Min(count, link.Journal.Count));
                link.Revision = save.Revision;
                lastServer = server;
                Next();
            }

            void Next()
            {
                if (link.Journal.Count == 0)
                {
                    done(Stopped(SyncOutcomes.Accepted));
                    return;
                }
                var head = link.Journal[0];
                if (head.Battle != null)
                {
                    head.Battle.BaseRevision = link.Revision;
                    _online.SubmitBattle(head.Battle, v =>
                    {
                        if (v == null) { done(Stopped(SyncOutcomes.Queued)); return; }
                        failed = null;
                        if (!v.Valid) rejectReason = "battle " + v.Reason;
                        Handle(1, v.Valid, v.Save, v);
                    });
                    return;
                }
                var actions = new List<PlayerAction>();
                while (actions.Count < link.Journal.Count && actions.Count < PlayerActionRunner.MaxPerSubmission && link.Journal[actions.Count].Action != null)
                    actions.Add(link.Journal[actions.Count].Action);
                int n = actions.Count;
                _online.SubmitActions(new ActionSubmission { BaseRevision = link.Revision, Actions = actions }, v =>
                {
                    if (v == null) { done(Stopped(SyncOutcomes.Queued)); return; }
                    failed = !v.Valid && v.FailedIndex >= 0 && v.FailedIndex < actions.Count ? actions[v.FailedIndex] : null;
                    if (!v.Valid) rejectReason = v.Reason + (v.FailedIndex >= 0 && v.FailedIndex < actions.Count ? " #" + v.FailedIndex + " " + actions[v.FailedIndex].Kind : "") + " (rev " + link.Revision + ")";
                    Handle(n, v.Valid, v.Save, null);
                });
            }

            Next();
        }

        /// <summary>
        /// 기록을 버릴 때 결제 행동(store.purchase · store.restore, 영수증 있음)만 남긴다 (검토 보고서 5-7): 돈을 낸 것은 서버 세이브 위에 다시 보낸다
        /// (같은 영수증은 서버가 한 번만 반영하므로 두 번 지급되지 않는다). 남기는 것은 시각을 0(= 서버가 받은 시각)으로 바꾸고 Kept 표시.
        /// 이미 한 번 남겼던 것(Kept)과 서버가 콕 집어 거절한 것(failed)은 버린다 — 끝없이 되풀이하지 않게. 남긴 수.
        /// </summary>
        public static int KeepPurchases(List<JournalEntry> journal, PlayerAction failed = null)
        {
            var keep = new List<JournalEntry>();
            foreach (var e in journal)
            {
                var a = e?.Action;
                if (a == null || e.Kept || ReferenceEquals(a, failed) || string.IsNullOrEmpty(a.Receipt)) continue;
                if (a.Kind != ActionKinds.StorePurchase && a.Kind != ActionKinds.StoreRestore) continue;
                a.DoneAtUnixSeconds = 0;
                e.Kept = true;
                keep.Add(e);
            }
            journal.Clear();
            journal.AddRange(keep);
            return keep.Count;
        }

        /// <param name="localAfter">기기에서 결과를 반영한 상태 (서버에 닿지 않으면 그대로 쓴다).</param>
        public void SubmitBattle(BattleSubmission submission, CampaignState localAfter, Action<SyncResult> done)
        {
            _online.SubmitBattle(submission, verdict =>
            {
                if (verdict == null) { done(new SyncResult { Outcome = SyncOutcomes.Offline, State = localAfter, Revision = submission.BaseRevision }); return; }
                var server = verdict.Save == null ? null : SaveJson.Read(verdict.Save.Json);
                if (verdict.Valid && server != null)
                {
                    done(new SyncResult { Outcome = SyncOutcomes.Accepted, State = server, Revision = verdict.Save.Revision, Verdict = verdict });
                    return;
                }
                if (server != null)
                {
                    done(new SyncResult { Outcome = SyncOutcomes.Rejected, State = server, Revision = verdict.Save.Revision, Verdict = verdict });
                    return;
                }
                // 거절 + 세이브 없음(지문 불일치 등): 서버 세이브를 다시 받아 되돌린다
                _online.LoadSave(save =>
                {
                    var s = save == null ? null : SaveJson.Read(save.Json);
                    done(s == null
                        ? new SyncResult { Outcome = SyncOutcomes.Offline, State = localAfter, Revision = submission.BaseRevision, Verdict = verdict }
                        : new SyncResult { Outcome = SyncOutcomes.Rejected, State = s, Revision = save.Revision, Verdict = verdict });
                });
            });
        }
    }

    /// <summary>
    /// 가짜 온라인 (서비스 설정 online = fake): 서버 없이 기기 안에서 같은 규칙(세이브 Revision, 전투 검증 R-40)을 흉내 낸다.
    /// 화면 흐름을 서버 없이 확인할 때 쓴다.
    /// 한계 (2026-12-06 검토 5-11, 일부러 둠): 기기에 남기는 것은 세이브뿐이다 — 깃발 장부 · 우편 · 출석 · 고용 이력 · 쓴 영수증은 메모리라,
    /// 앱을 다시 켜면 출석을 또 받고 안 받은 우편 · 깃발이 사라진다. 다시 켠 뒤에도 이어지는 것을 확인하려면 참고 서버(online = http)로.
    /// </summary>
    public sealed class LocalOnlineService : IOnlineService
    {
        private readonly DefinitionSet _defs;
        private readonly IDataSource _source;
        private readonly ITimeProvider _time;
        private readonly ISaveStore _persist;
        private readonly PlayerActionRunner _actions;
        private readonly HireRules _hire;
        /// <summary>고용 시장: 가짜 등록(data/Dev/fakeHireMarket.json, 계정 "npc") + 내가 등록한 것. 메모리만.</summary>
        private readonly List<HireListing> _market = new List<HireListing>();
        private readonly List<HireLogEntry> _hireLog = new List<HireLogEntry>();
        private CloudSave _save;

        public const string FakeMarketFile = "Dev/fakeHireMarket.json";
        public const string NpcAccount = "npc";

        public const string PersistKey = "fake-server";

        /// <param name="persist">가짜 서버의 세이브를 남겨 둘 곳 (없으면 메모리만: 앱을 다시 켜면 새 서버).</param>
        public LocalOnlineService(DefinitionSet defs, IDataSource source, ITimeProvider time, ISaveStore persist = null)
        {
            _defs = defs;
            _source = source;
            _time = time;
            _persist = persist;
            _actions = new PlayerActionRunner(defs) { Toggles = () => Content }; // 꺼진 배너 · 상품은 여기서도 거절 (참고 서버와 같게, 검토 5-9)
            _hire = new HireRules(defs);
            LoadFakeMarket();
            if (persist != null && persist.Exists(PersistKey))
                try { _save = OnlineJson.Read<CloudSave>(persist.Read(PersistKey)); } catch (Exception) { _save = null; }
        }

        private void Keep(CloudSave s)
        {
            _save = s;
            _persist?.Write(PersistKey, OnlineJson.Write(s));
        }

        public bool IsAvailable => true;
        public string AccountId => "local";
        public void SignIn(Action<bool> done) => done?.Invoke(true);
        public void GetTime(Action<ServerTimeResponse> done) => done?.Invoke(new ServerTimeResponse { UnixSeconds = _time.UtcNow.ToUnixTimeSeconds() });

        /// <summary>가짜 서버: 버전 검사 · 점검 없음 (시험용으로 바꿀 수 있다).</summary>
        public ServerStatusResponse Status { get; set; } = new ServerStatusResponse();
        /// <summary>가짜 서버: 운영 켜고 끄기 없음 (시험용으로 바꿀 수 있다, R-122).</summary>
        public ContentToggles Content { get; set; } = new ContentToggles();
        public void GetContent(Action<ContentToggles> done) => done?.Invoke(Content);
        /// <summary>
        /// 개발 행동(dev.*)을 받는가. 가짜 서버는 개발 · 시험용이라 기본은 받는다 — 참고 서버는 마스터 계정의 것만 받는다 (R-86).
        /// false로 두면 참고 서버의 보통 계정처럼 거절한다 (시험용).
        /// </summary>
        public bool AllowDev { get; set; } = true;

        public void GetStatus(Action<ServerStatusResponse> done) { Status.NowUnixSeconds = _time.UtcNow.ToUnixTimeSeconds(); done?.Invoke(Status); }

        public void LoadSave(Action<CloudSave> done)
        {
            if (_save == null) Keep(new CloudSave { Revision = 1, Json = SaveJson.Write(StartingKitService.CreateNewGame(_defs)), SavedAtUnixSeconds = Now });
            done?.Invoke(Copy(_save));
        }

        public void SubmitBattle(BattleSubmission s, Action<BattleVerdict> done)
        {
            LoadSave(_ => { });
            if (s == null || s.BaseRevision != _save.Revision) { done?.Invoke(new BattleVerdict { Valid = false, Reason = VerdictReasons.StaleSave, Save = Copy(_save) }); return; }
            _hireLog.RemoveAll(e => Now - e.AtUnixSeconds >= HireBook.DaySeconds);
            string flagKey = ServerSteps.FlagKeyOf(s);
            if (flagKey != null && ServerSteps.SiegeRefusal(TerritoryData, _defs, _save.Json, AccountId, _owners, flagKey, s, Now, AllianceIdOf) != null)
            { done?.Invoke(new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie, Save = Copy(_save) }); return; }
            if (ServerSteps.BandRefusal(TerritoryData, AccountId, _owners, s) != null) // 떠돌이 부대 (R-218)
            { done?.Invoke(new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie, Save = Copy(_save) }); return; }
            var v = BattleVerifier.VerifySave(_defs, _source, _save, s, Now, out var json, out var at, out var hired, FindListing, AccountId, _hireLog,
                region => TerritoryLedger.DefenseOf(_owners, region), region => CrowdSorties.MapOf(TerritoryData?.Flags, _owners.TryGetValue(region ?? "", out var fo) ? fo : null));
            // 전투 뒤처리는 참고 서버와 같은 함수로 (ServerSteps, 검토 7-20g)
            var garrison = v.Valid ? ServerSteps.GarrisonOnCapture(_defs, s, v, flagKey, ref json) : null;
            if (v.Valid) Keep(new CloudSave { Revision = _save.Revision + 1, Json = json, SavedAtUnixSeconds = at });
            if (v.Valid && flagKey != null)
            {
                var after = SaveJson.Read(json);
                var deeds = new List<FlagDeed>();
                TerritoryFlags.AfterSiege(TerritoryData, _defs, _owners, flagKey, v.Winner == StoryFlow.PlayerTeam, AccountId, after, TerritoryFlags.AttackerGeneral(s, after), at, SendMail, TakeAlert, FlagActions.IsRemove(s.FlagAction), v.DefenseLeft, garrison, deeds);
                FlagRecords.Apply(_flagRecords, deeds, AccountId);
            }
            else if (v.Valid && TerritoryBattles.Captures(s, v)) TerritoryLedger.Capture(TerritoryData, _owners, TerritoryBattles.RegionOf(s.StepId), AccountId, at, SendMail);
            if (v.Valid)
                ServerSteps.SettleHire(_defs, _hire, hired, AccountId, at, Now,
                    log => _hireLog.AddRange(log), FindListing,
                    (replay, viewers) => { string id = "hr-" + (_hireReplays.Count + 1); _hireReplays[id] = replay; return id; },
                    (o, replayId) => { var l = FindListing(o.ListingId); if (l != null) HireBook.Record(l, o, hired.StepId, at, _defs.Balance.HireRecentMax, replayId); },
                    SendMail);
            v.Save = Copy(_save);
            done?.Invoke(v);
        }

        private readonly HashSet<string> _usedReceipts = new HashSet<string>(StringComparer.Ordinal);
        private ulong _seedCount;

        public void SubmitActions(ActionSubmission s, Action<ActionVerdict> done)
        {
            LoadSave(_ => { });
            if (s == null || s.BaseRevision != _save.Revision) { done?.Invoke(new ActionVerdict { Valid = false, Reason = VerdictReasons.StaleSave, Save = Copy(_save) }); return; }
            // 기기 안 가짜 서버: 가짜 영수증만 (R-64). 쓴 것으로 적는 것은 참고 서버처럼 묶음이 통과해 세이브를 바꾼 뒤에만 (검토 5-10) —
            // 예전에는 검사하는 순간 적어, 같은 묶음의 뒤 행동이 거절돼도 영수증이 쓴 것으로 남았다
            var receipts = new ReceiptCheck(new FakeReceiptVerifier(), tx => _usedReceipts.Contains(tx));
            var moves = new TerritoryFlags.TroopMoves(); // 깃발 병력 옮기기 (R-195, 참고 서버와 같은 검사)
            // 서버 검사는 참고 서버와 같은 것 (ActionGate, 검토 7-20g): 영수증 · 개발 행동 · 깃발 병력 · 우편 받기
            var gate = new ActionGate(receipts, () => AllowDev, x => moves.Check(TerritoryData, _defs, _owners, AccountId, x, Now), id => _mail.Find(y => y.Id == id));
            // 참고 서버처럼 모집 · 포로 등용의 시드를 서버 값과 섞는다 (기기 안 가짜 서버라 값은 시각 + 차례)
            var v = ActionVerifier.Apply(_actions, _save, s, Now, out var json, out var at, gate.Check, () => ActionVerifier.MixSeed((ulong)_time.UtcNow.Ticks, ++_seedCount));
            if (v.Valid)
            {
                Keep(new CloudSave { Revision = _save.Revision + 1, Json = json, SavedAtUnixSeconds = at });
                _mail.RemoveAll(m => gate.Claimed.Contains(m.Id));
                foreach (var r in receipts.Pending) _usedReceipts.Add(r.TransactionId);
                // 그 사이 사라진 깃발로 보낸 병사는 집으로 돌려준다 (참고 서버와 같은 순서, 검토 7-9 — 여기서는 사이에 끼어드는 것이 없어 실제로는 나지 않는다)
                var lost = new List<string>();
                foreach (var key in moves.Flags) if (!ServerSteps.ApplyTroopMove(_defs, moves, _owners, key, AccountId)) lost.Add(key);
                string back = ServerSteps.GiveBackTroops(moves, lost, _save.Json);
                if (back != null) Keep(new CloudSave { Revision = _save.Revision + 1, Json = back, SavedAtUnixSeconds = at });
            }
            v.Save = Copy(_save);
            done?.Invoke(v);
        }

        private void LoadFakeMarket()
        {
            if (_source == null || !_source.Exists(FakeMarketFile)) return;
            try
            {
                int n = 0;
                foreach (Newtonsoft.Json.Linq.JObject o in (Newtonsoft.Json.Linq.JArray)Newtonsoft.Json.Linq.JObject.Parse(_source.ReadText(FakeMarketFile))["listings"])
                {
                    var l = new HireListing
                    {
                        Id = "npc-" + (++n), Version = 1, OwnerAccountId = NpcAccount, Kind = o.Value<string>("kind"),
                        Price = o.Value<long>("price"), PayWith = o.Value<string>("payWith"),
                    };
                    if (l.Kind == HireKinds.General)
                    {
                        var g = new Game.Campaign.Roster.GeneralState { GeneralId = o.Value<string>("generalId"), Level = o.Value<int?>("level") ?? 1 };
                        if (!_defs.Generals.ContainsKey(g.GeneralId ?? "")) continue;
                        l.GeneralId = g.GeneralId; l.Level = g.Level; l.SourceId = g.GeneralId;
                        l.SnapshotJson = OnlineJson.Write(g);
                        // 세트의 부대 (R-179)
                        var su = new Game.Campaign.Roster.UnitState { UnitId = "npc" + n, TroopType = o.Value<string>("troopType"), Troops = o.Value<long?>("troops") ?? 0, Training = JsonUtil.FixOr(o, "training", Game.Foundation.Math.Fix.Zero, FakeMarketFile) };
                        if (!_defs.TroopTypes.ContainsKey(su.TroopType ?? "") || su.Troops <= 0) continue;
                        l.UnitSnapshotJson = OnlineJson.Write(su);
                        l.TroopType = su.TroopType; l.Troops = su.Troops; l.TrainingRaw = su.Training.Raw;
                    }
                    else
                    {
                        var u = new Game.Campaign.Roster.UnitState { UnitId = "npc" + n, TroopType = o.Value<string>("troopType"), Troops = o.Value<long>("troops"), Training = JsonUtil.FixOr(o, "training", Game.Foundation.Math.Fix.Zero, FakeMarketFile) };
                        if (!_defs.TroopTypes.ContainsKey(u.TroopType ?? "")) continue;
                        l.TroopType = u.TroopType; l.Troops = u.Troops; l.TrainingRaw = u.Training.Raw; l.SourceId = u.UnitId;
                        l.SnapshotJson = OnlineJson.Write(u);
                    }
                    _market.Add(l);
                }
            }
            catch (Exception) { _market.Clear(); }
        }

        private HireListing FindListing(string id) => _market.Find(l => l.Id == id);

        public void GetListings(string kind, Action<HireListResponse> done)
        {
            var (used, cooldowns) = HireBook.Status(_defs.Balance, _hireLog, Now);
            var r = new HireListResponse { DailyUsed = used, DailyMax = _defs.Balance.HireDailyMax, CooldownUntil = cooldowns };
            foreach (var l in _market) if ((kind == null || l.Kind == kind) && l.IsSet) r.Listings.Add(OnlineJson.Read<HireListing>(OnlineJson.Write(l))); // 세트만 (R-179)
            if (kind == null || kind == HireKinds.General) { LoadSave(_ => { }); r.Listings.AddRange(Wanderers.Today(_defs, StateNow(), AccountId, Now)); } // 떠돌이 용병 (R-212)
            done?.Invoke(r);
        }

        public void RegisterHire(HireListingRequest req, Action<HireListingResponse> done)
        {
            LoadSave(_ => { });
            string source = req?.Kind == HireKinds.General ? req.GeneralId : req?.UnitId;
            int existing = _market.FindAll(l => l.OwnerAccountId == AccountId && l.Kind == req?.Kind && l.SourceId != source).Count;
            var r = _hire.Register(StateNow(), req, existing, TerritoryFlags.GeneralsOnFlags(_owners, AccountId));
            if (r.Ok)
            {
                var old = _market.Find(l => l.OwnerAccountId == AccountId && l.Kind == r.Listing.Kind && l.SourceId == r.Listing.SourceId);
                r.Listing.OwnerAccountId = AccountId;
                r.Listing.CreatedAtUnixSeconds = Now;
                r.Listing.Id = old?.Id ?? "mine-" + (_market.Count + 1);
                r.Listing.Version = (old?.Version ?? 0) + 1;
                if (old != null) _market[_market.IndexOf(old)] = r.Listing; else _market.Add(r.Listing);
            }
            done?.Invoke(r);
        }

        public void Unregister(string listingId, Action<bool?> done) =>
            done?.Invoke(_market.RemoveAll(l => l.Id == listingId && l.OwnerAccountId == AccountId) > 0);

        /// <summary>영토 주인 (가짜: 메모리만, 이긴 영토 전투로).</summary>
        private readonly Dictionary<string, TerritoryOwner> _owners = new Dictionary<string, TerritoryOwner>();

        private readonly List<Mail> _mail = new List<Mail>();
        private Game.Territory.TerritoryDefs _territory;
        private Game.Territory.TerritoryDefs TerritoryData => _territory ?? (_territory = TerritoryBattles.TryLoad(_source));

        public void GetTerritory(Action<TerritoryResponse> done) => done?.Invoke(TerritoryLedger.View(TerritoryData, _owners, AccountId, Now, a => AllianceBook.Of(_alliances, a)));
        private readonly FlagRecordBook _flagRecords = new FlagRecordBook();
        /// <summary>수비 · 깃발 기록 (R-217): 참고 서버와 같은 함수.</summary>
        public void GetFlagRecords(Action<FlagRecordResponse> done) => done?.Invoke(FlagRecords.View(_flagRecords, _owners, AccountId, Now));
        public void GetTerritoryAround(string at, long radiusM, Action<TerritoryResponse> done) => GetTerritory(done); // 가짜 서버는 깃발이 적어 전체

        /// <summary>닉네임 (가짜: 나 하나, 시장의 npc는 "상인").</summary>
        private string _nickname;

        public void GetProfile(Action<ProfileResponse> done) => done?.Invoke(new ProfileResponse { AccountId = AccountId, Nickname = _nickname });

        public void SetNickname(string nickname, Action<NicknameResponse> done)
        {
            var n = NicknameRules.Normalize(nickname);
            if (n == null) { done?.Invoke(new NicknameResponse { Ok = false, Reason = NicknameRules.BadName }); return; }
            _nickname = n;
            done?.Invoke(new NicknameResponse { Ok = true, Reason = NicknameRules.Ok, Nickname = n });
        }

        public void CheckNickname(string nickname, Action<NicknameResponse> done)
        {
            var n = NicknameRules.Normalize(nickname);
            done?.Invoke(n == null ? new NicknameResponse { Ok = false, Reason = NicknameRules.BadName } : new NicknameResponse { Ok = true, Reason = NicknameRules.Ok, Nickname = n });
        }

        /// <summary>가짜 서버: 계정이 하나라 연동은 늘 된 것으로 (R-105 흐름 확인용).</summary>
        public void LinkFirebase(string idToken, Action<LinkResponse> done) =>
            done?.Invoke(new LinkResponse { Ok = idToken != null, Reason = idToken != null ? LinkReasons.Ok : LinkReasons.Taken });

        /// <summary>가짜 서버: 삭제 요청만 받아 둔다 (유예 · 영구 삭제는 진짜 서버, R-102).</summary>
        public void DeleteAccount(Action<DeleteAccountResponse> done) =>
            done?.Invoke(new DeleteAccountResponse { Ok = true, PurgeAtUnixSeconds = _time.UtcNow.ToUnixTimeSeconds() + AccountDeletion.GraceSeconds });

        public void GetNames(IReadOnlyCollection<string> ids, Action<NamesResponse> done)
        {
            var r = new NamesResponse();
            foreach (var id in ids)
            {
                if (id == AccountId && _nickname != null) r.Names[id] = _nickname;
                else if (id == NpcAccount) r.Names[id] = "NPC";
            }
            done?.Invoke(r);
        }

        /// <summary>연합 (가짜: 메모리만, 나 혼자).</summary>
        private readonly Dictionary<string, Alliance> _alliances = new Dictionary<string, Alliance>();
        private string AllianceIdOf(string accountId) => AllianceBook.Of(_alliances, accountId)?.Id;

        /// <summary>연합원 소식 (R-214, 가짜: 내 것만 안다).</summary>
        private List<AllianceMemberInfo> MemberInfo(IReadOnlyList<string> members)
        {
            LoadSave(_ => { });
            var list = new List<AllianceMemberInfo>();
            foreach (var m in members)
            {
                var info = new AllianceMemberInfo { AccountId = m, Flags = TerritoryLedger.FlagsOf(_owners, m) };
                if (m == AccountId) { info.Level = SaveJson.Read(_save.Json).FindGeneral(AvatarGeneral.GeneralId)?.Level ?? 1; info.LastSeenUnixSeconds = Now; }
                list.Add(info);
            }
            return list;
        }

        public void GetAlliances(Action<AllianceListResponse> done) =>
            done?.Invoke(TerritoryData == null ? null : AllianceBook.List(TerritoryData, _alliances, AccountId, MemberInfo));

        public void CreateAlliance(string name, Action<AllianceResponse> done) =>
            done?.Invoke(TerritoryData == null ? null : AllianceBook.Create(TerritoryData, _alliances, AccountId, name, "a-" + (_alliances.Count + 1) + "-" + Now, Now));

        public void JoinAlliance(string allianceId, Action<AllianceResponse> done) =>
            done?.Invoke(TerritoryData == null ? null : AllianceBook.Join(TerritoryData, _alliances, AccountId, allianceId));

        public void LeaveAlliance(Action<AllianceResponse> done) => done?.Invoke(AllianceBook.Leave(_alliances, AccountId, Now, SendMail));

        public void ManageAlliance(AllianceManageRequest req, Action<AllianceResponse> done) =>
            done?.Invoke(TerritoryData == null ? null : AllianceBook.Manage(TerritoryData, _alliances, AccountId, req, Now, SendMail));

        public void CollectFlag(string regionId, Action<MailListResponse> done) =>
            done?.Invoke(new MailListResponse { Mail = TerritoryLedger.Collect(TerritoryData, _owners, AccountId, Now, (who, m) => SendMail(who, m), regionId) });

        public void CollectTerritory(Action<MailListResponse> done) =>
            done?.Invoke(new MailListResponse { Mail = TerritoryLedger.Collect(TerritoryData, _owners, AccountId, Now, (who, m) => SendMail(who, m)) });

        public void RegisterDefense(DefenseRequest req, Action<DefenseResponse> done)
        {
            LoadSave(_ => { });
            var d = TerritoryDefenses.Snapshot(_defs, StateNow(), req?.Situation, out var error);
            if (d == null) { done?.Invoke(new DefenseResponse { Ok = false, Reason = error }); return; }
            var r = TerritoryLedger.RegisterDefense(_owners, req.RegionId, AccountId, d, Now);
            done?.Invoke(r == null ? new DefenseResponse { Ok = false, Reason = TerritoryDefenses.NotOwner } : new DefenseResponse { Ok = true, Reason = "ok", Defense = r });
        }

        /// <summary>깃발 꽂기 (R-96): 내 서버 세이브의 장수 · 기본 편성으로.</summary>
        public void PlantFlag(PlantRequest req, Action<PlantResponse> done)
        {
            LoadSave(_ => { });
            if (req != null && req.BaseRevision != 0 && req.BaseRevision != _save.Revision) { done?.Invoke(new PlantResponse { Ok = false, Reason = PlantReasons.StaleSave, Save = Copy(_save) }); return; }
            var state = StateNow();
            var r = TerritoryFlags.Plant(TerritoryData, _defs, state, AccountId, a => AllianceBook.Of(_alliances, a)?.Id, _owners, req, Now);
            if (r.Ok) r.Save = KeepIfChanged(state); // 병사가 집을 떠남 (R-195)
            done?.Invoke(r);
        }

        /// <summary>검사 · 깃발 파견용으로 읽은 내 세이브: 서버 시각까지 시간 경과(부상 회복 등)를 먼저 (R-42, 서버와 같게).</summary>
        private CampaignState StateNow()
        {
            var state = SaveJson.Read(_save.Json);
            _actions.CatchUp(state, Now);
            return state;
        }

        /// <summary>깃발 파견 · 회수로 바뀐 세이브를 판 + 1로 저장하고 사본을 돌려준다 (R-195). 바뀐 것이 없으면 null.</summary>
        private CloudSave KeepIfChanged(CampaignState state)
        {
            string json = SaveJson.Write(state);
            if (json == SaveJson.Write(SaveJson.Read(_save.Json))) return null;
            Keep(new CloudSave { Revision = _save.Revision + 1, Json = json, SavedAtUnixSeconds = Now });
            return Copy(_save);
        }

        /// <summary>공성전 준비 시작 (R-113): 서버와 같은 코드 · 서버 시각.</summary>
        public void StartSiege(SiegeRequest req, Action<SiegeResponse> done)
        {
            LoadSave(_ => { });
            done?.Invoke(TerritoryFlags.StartSiege(TerritoryData, _defs, StateNow(), AccountId, _owners, req, Now, SendMail, AllianceIdOf));
        }

        public void CancelSiege(string flagKey, Action<bool?> done) =>
            done?.Invoke(TerritoryFlags.CancelSiege(TerritoryData, _owners, flagKey, AccountId, Now, TakeAlert));

        private void TakeAlert(string account, string flagKey)
        {
            if (account == AccountId) _mail.RemoveAll(m => m.Kind == MailKinds.SiegeAlert && m.RegionId == flagKey);
        }

        /// <summary>깃발에서 장수 회수 (R-109).</summary>
        public void RecallFlag(RecallRequest req, Action<RecallResponse> done)
        {
            LoadSave(_ => { });
            if (req != null && req.BaseRevision != 0 && req.BaseRevision != _save.Revision) { done?.Invoke(new RecallResponse { Ok = false, Reason = RecallReasons.StaleSave, Save = Copy(_save) }); return; }
            var state = StateNow();
            var deeds = new List<FlagDeed>();
            var r = TerritoryFlags.Recall(TerritoryData, _defs, state, AccountId, _owners, req, Now, (who, m) => SendMail(who, m), deeds);
            FlagRecords.Apply(_flagRecords, deeds, AccountId);
            if (r.Ok) r.Save = KeepIfChanged(state); // 남은 병사가 집으로 (R-195)
            done?.Invoke(r);
        }

        /// <summary>수비판 저장 (R-167).</summary>
        public void SetFlagBoard(FlagBoardRequest req, Action<PlantResponse> done)
        {
            LoadSave(_ => { });
            var state = SaveJson.Read(_save.Json);
            done?.Invoke(TerritoryFlags.SetBoard(TerritoryData, AccountId, _owners, req, Now, f => Game.Campaign.Roster.FormationAccess.Knows(_defs, state, f))); // 진형 = 주인이 쓸 수 있는 것 (R-191)
        }

        /// <summary>개발 적 깃발 (R-169): 가짜 서버는 누구나 (개발용).</summary>
        public void DevSeedFlags(DevSeedRequest req, Action<TerritoryResponse> done)
        {
            LoadSave(_ => { });
            if (req == null || !Game.Foundation.Geo.GeoPoint.TryParse(req.Location, out var at)) { done?.Invoke(null); return; }
            done?.Invoke(new TerritoryResponse { Owners = TerritoryFlags.DevSeed(TerritoryData, _defs, SaveJson.Read(_save.Json), _owners, AccountId, at, Now) });
        }

        private void SendMail(string account, Mail m)
        {
            if (account != AccountId) return; // 가짜 서버에는 나 말고 다른 유저가 없다
            m.Id = "m-" + (_mail.Count + 1) + "-" + m.CreatedAtUnixSeconds;
            _mail.Add(m);
        }

        /// <summary>우편: 영토 수입만 (가짜 시장의 등록자는 내 등록을 고용하지 않는다).</summary>
        public void GetMail(Action<MailListResponse> done) => done?.Invoke(new MailListResponse { Mail = new List<Mail>(_mail) });

        /// <summary>푸시 설정 · 토큰 (가짜: 메모리만, 보내지는 않는다, R-119).</summary>
        private PushSettings _push = new PushSettings();
        public readonly List<string> PushTokens = new List<string>();
        public void GetPushSettings(Action<PushSettings> done) => done?.Invoke(_push);
        public void SetPushSettings(PushSettings settings, Action<PushSettings> done) { if (settings != null) _push = settings; done?.Invoke(_push); }
        public void RegisterPushToken(PushTokenRequest req, Action<bool?> done)
        {
            if (string.IsNullOrWhiteSpace(req?.Token)) { done?.Invoke(false); return; }
            PushTokens.Remove(req.Token);
            if (!req.Remove) PushTokens.Add(req.Token);
            done?.Invoke(true);
        }

        /// <summary>출석 기록 (가짜: 메모리, 서버와 같은 규칙 · 서버 시각, R-112).</summary>
        private readonly AttendanceRecord _attendance = new AttendanceRecord();

        public void CheckIn(Action<AttendanceResponse> done) =>
            done?.Invoke(new DailyEconomy(_defs).CheckIn(_attendance, Now, m => SendMail(AccountId, m)));

        public void AttendanceStatus(Action<AttendanceResponse> done) => done?.Invoke(new DailyEconomy(_defs).Status(_attendance, Now));

        /// <summary>쿠폰 (가짜: 메모리, 서버와 같은 규칙 — R-197). 시험용 쿠폰은 여기에 넣어 둔다 (<see cref="Coupons.Save"/>).</summary>
        public CouponBook TestCoupons { get; } = new CouponBook();
        private readonly CouponUse _couponUse = new CouponUse();

        public void RedeemCoupon(string code, Action<CouponResponse> done) =>
            done?.Invoke(Coupons.Redeem(TestCoupons, _couponUse, code, Now, m => SendMail(AccountId, m)));

        /// <summary>고용된 전투 녹화 (가짜: 메모리, R-120).</summary>
        private readonly Dictionary<string, string> _hireReplays = new Dictionary<string, string>();
        public void GetHireReplay(string id, Action<HireReplayResponse> done) =>
            done?.Invoke(id != null && _hireReplays.TryGetValue(id, out var json) ? new HireReplayResponse { Id = id, ReplayJson = json } : null);


        private long Now => _time.UtcNow.ToUnixTimeSeconds();
        private static CloudSave Copy(CloudSave s) => new CloudSave { Revision = s.Revision, Json = s.Json, SavedAtUnixSeconds = s.SavedAtUnixSeconds };
    }
}
