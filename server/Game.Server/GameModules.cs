using System;
using System.Collections.Generic;
using Game.Campaign;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Flow;
using Game.Foundation.Time;
using Game.Online;

namespace Game.Server
{
    /// <summary>
    /// 게임 하나의 서버 처리 (docs/impl/server.md 4.5). 게임을 늘리면 이 경계를 구현해 등록표에 더한다 (기존 코드 수정 없음).
    /// 공통 계정·토큰은 플랫폼 저장소, 세이브는 (게임 코드, 계정)별 게임 저장소.
    /// </summary>
    public interface IGameModule
    {
        /// <summary>직접 정한 게임 코드 (주 키, 예: "ancientwar").</summary>
        string Code { get; }
        /// <summary>이 게임으로 연결되는 앱 id (안드로이드 package명·iOS 번들 id). 키로 쓰지 않고 찾기만.</summary>
        IReadOnlyList<string> PackageIds { get; }
        CloudSave LoadOrCreate(string accountId);
        /// <summary>스토어에 아직 알리지 못한 이 계정의 결제를 다시 알린다 (R-116 ④, 세이브를 받을 때). 다시 알린 수.</summary>
        int SettlePending(string accountId);
        BattleVerdict SubmitBattle(string accountId, BattleSubmission submission);
        /// <summary>기기 행동(편성·구매·창설 …)을 서버 세이브에 다시 적용한다 (R-41).</summary>
        ActionVerdict SubmitActions(string accountId, ActionSubmission submission);

        // ---- 고용 (R-43, hiring.md) ----
        /// <summary>내 서버 세이브의 장수·부대를 등록 (같은 대상이면 갱신).</summary>
        HireListingResponse RegisterHire(string accountId, HireListingRequest request);
        /// <summary>등록 목록 (kind = general / unit / null = 전부).</summary>
        /// <param name="accountId">요청한 계정 (하루 고용 수·대기시간을 채운다).</param>
        HireListResponse Listings(string kind, string accountId);
        bool Unregister(string accountId, string listingId);
        MailListResponse MailOf(string accountId);
        /// <summary>출석 (하루 한 번, 서버 시각, R-112): 받으면 보상 우편.</summary>
        AttendanceResponse CheckIn(string accountId);
        /// <summary>출석 상태 보기 (R-185, 받지 않음).</summary>
        AttendanceResponse AttendanceStatus(string accountId);
        /// <summary>내 장수들의 수비 · 깃발 기록 (R-217).</summary>
        FlagRecordResponse FlagRecordsOf(string accountId);
        /// <summary>쿠폰 쓰기 (R-197): 되면 보상 우편.</summary>
        CouponResponse RedeemCoupon(string accountId, string code);
        /// <summary>관리자: 쿠폰 목록 · 만들기(같은 코드면 고침, 답 = ok · badCode · badReward) · 지우기.</summary>
        List<Coupon> AdminCoupons();
        string SaveCoupon(Coupon coupon);
        bool RemoveCoupon(string code);

        // ---- 운영 켜고 끄기 (R-122) ----
        /// <summary>지금 켜고 끄기 (공개, 기기가 시작 때 받는다).</summary>
        ContentToggles Content();
        /// <summary>관리자: 모집 배너마다 데이터 기간 · 덮어쓰기 · 지금 열림.</summary>
        List<AdminBanner> AdminBanners();
        /// <summary>관리자: 배너 켜고 끄기를 통째로 바꾼다 (다른 종류는 그대로). 모르는 배너 id는 무시.</summary>
        List<AdminBanner> SetBanners(List<ContentToggle> banners);
        /// <summary>관리자 (R-124): 결제 검증 — 덮어쓰기 · 서버 설정 · 허용 여부 · 지금 쓰는 것.</summary>
        AdminReceipts AdminReceipts();
        /// <summary>관리자 (R-124): 덮어쓰기 정하기 (null = 서버 설정 그대로, off · fake). 허용이 아니면 notAllowed, 모르는 값이면 badValue.</summary>
        string SetReceiptOverride(string value);
        /// <summary>관리자 (R-123): 상점 상품마다 기본값 · 지금 표출 (결제 상품 + 엽전 · 금괴 치장).</summary>
        List<AdminProduct> AdminProducts();
        /// <summary>관리자 (R-123): 상품 표출을 통째로 바꾼다 (다른 종류는 그대로). 데이터 기본값과 같으면 적지 않는다. 모르는 id는 무시.</summary>
        List<AdminProduct> SetProducts(List<ContentToggle> products);

        // ---- 푸시 (R-119) ----
        PushSettings PushSettingsOf(string accountId);
        PushSettings SetPushSettings(string accountId, PushSettings settings);
        /// <summary>기기 토큰 등록 · 지우기. 토큰이 비었으면 false.</summary>
        bool RegisterPushToken(string accountId, PushTokenRequest request);
        /// <summary>수입이 다 찬 깃발 주인에게 알림 (관리자 · 예약 호출, R-119). 보낸 기기 수.</summary>
        int SweepIncomeFull();
        /// <summary>내 용병이 고용된 전투 녹화 (R-120): 그 전투의 등록자 · 고용한 사람만. 아니면 null.</summary>
        HireReplayResponse HireReplay(string accountId, string id);

        /// <summary>영토 주인 목록 (R-46), 내 지역은 쌓인 수입까지 (R-47).</summary>
        TerritoryResponse Territory(string accountId);
        /// <summary>지도 보기: at("위도,경도") · 반경 안 + 내 깃발 + 연합원 깃발. at이 없거나 반경이 <see cref="StrategyGameModule.MapNearMaxM"/>보다 크면 전체.</summary>
        TerritoryResponse TerritoryAround(string accountId, string at, long radiusM);
        /// <summary>내 지역의 쌓인 수입을 우편으로 (R-47).</summary>
        /// <param name="regionId">이 지역 · 깃발만 (null = 모두).</param>
        MailListResponse CollectTerritory(string accountId, string regionId = null);
        /// <summary>내 지역에 수비 편성 등록 (R-48).</summary>
        DefenseResponse RegisterDefense(string accountId, DefenseRequest request);
        /// <summary>깃발 꽂기 (R-96).</summary>
        PlantResponse PlantFlag(string accountId, PlantRequest request);
        /// <summary>깃발에서 장수 회수 (R-109).</summary>
        RecallResponse RecallFlag(string accountId, RecallRequest request);
        PlantResponse SetFlagBoard(string accountId, FlagBoardRequest request);
        /// <summary>마스터만 (R-169). 아니면 null.</summary>
        TerritoryResponse DevSeedFlags(string accountId, DevSeedRequest request);
        /// <summary>공성전 준비 시작 · 준비 중 취소 (R-113).</summary>
        SiegeResponse StartSiege(string accountId, SiegeRequest request);
        bool CancelSiege(string accountId, string flagKey);

        // ---- 연합 (R-49) ----
        AllianceListResponse Alliances(string accountId);
        AllianceResponse CreateAlliance(string accountId, AllianceRequest request);
        AllianceResponse JoinAlliance(string accountId, string allianceId);
        AllianceResponse LeaveAlliance(string accountId);
        AllianceResponse ManageAlliance(string accountId, AllianceManageRequest request);
    }

    /// <summary>게임 등록표: 게임 코드·앱 id → 게임.</summary>
    public sealed class GameRegistry
    {
        private readonly Dictionary<string, IGameModule> _byCode = new Dictionary<string, IGameModule>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _byPackage = new Dictionary<string, string>(StringComparer.Ordinal);

        public GameRegistry Register(IGameModule game)
        {
            if (_byCode.ContainsKey(game.Code)) throw new ArgumentException("같은 게임 코드가 두 번 등록됨: " + game.Code);
            _byCode[game.Code] = game;
            foreach (var p in game.PackageIds)
            {
                if (_byPackage.ContainsKey(p)) throw new ArgumentException("같은 앱 id가 두 게임에 연결됨: " + p);
                _byPackage[p] = game.Code;
            }
            return this;
        }

        public IGameModule Find(string code) => code != null && _byCode.TryGetValue(code, out var g) ? g : null;
        public string CodeOfPackage(string packageId) => packageId != null && _byPackage.TryGetValue(packageId, out var c) ? c : null;

        public IReadOnlyList<string> Codes
        {
            get
            {
                var list = new List<string>(_byCode.Keys);
                list.Sort(StringComparer.Ordinal);
                return list;
            }
        }
    }

    /// <summary>
    /// 이 저장소의 전략 전투 게임. 세이브는 서버가 주인: 새 가입이면 새 게임, 전투 결과는 서버가 검증·반영 (R-40).
    /// </summary>
    public sealed class StrategyGameModule : IGameModule
    {
        private readonly DefinitionSet _defs;
        private readonly IDataSource _source;
        private readonly ITimeProvider _time;
        private readonly IGameStore _store;
        private readonly PlayerActionRunner _actions;
        private readonly HireRules _hire;
        private readonly Game.Territory.TerritoryDefs _territory;

        /// <summary>
        /// 결제 영수증 검증기 (R-64 · R-114): 설정 Game:ReceiptVerifier (fake 기본 · off · googlePlay). 참고 · 테스트 서버는 가짜 영수증("fake:")을 받는다.
        /// </summary>
        public IReceiptVerifier Receipts { get; set; } = new FakeReceiptVerifier();
        /// <summary>서버 설정의 검증기 이름 (fake · off · googlePlay, 관리자 표시용).</summary>
        public string ReceiptVerifierId { get; set; } = ReceiptVerifierIds.Fake;
        /// <summary>
        /// 관리자 덮어쓰기 허용 (R-124, 설정 Game:AllowAdminReceiptOverride, 기본 false). false면 저장소의 덮어쓰기를 무시한다 — 출시 서버는 끈다.
        /// </summary>
        public bool AllowReceiptOverride { get; set; }

        /// <summary>덮어쓸 수 있는 값 (googlePlay는 서버 설정으로만).</summary>
        public static bool IsOverrideValue(string v) => v == ReceiptVerifierIds.Off || v == ReceiptVerifierIds.Fake;

        /// <summary>이번 요청에 쓸 검증기 (R-124): 허용이면 덮어쓰기 값 → 없으면 서버 설정.</summary>
        public IReceiptVerifier ActiveReceipts(out string id)
        {
            string o = AllowReceiptOverride ? _store.ReceiptOverrideOf(Code) : null;
            if (o == ReceiptVerifierIds.Fake) { id = o; return new FakeReceiptVerifier(); }
            if (o == ReceiptVerifierIds.Off) { id = o; return new RejectAllReceiptVerifier(); }
            id = ReceiptVerifierId;
            return Receipts;
        }

        public string SetReceiptOverride(string value)
        {
            if (!AllowReceiptOverride) return "notAllowed";
            if (value != null && !IsOverrideValue(value)) return "badValue";
            _store.SetReceiptOverride(Code, value);
            return "ok";
        }

        public AdminReceipts AdminReceipts()
        {
            ActiveReceipts(out var active);
            return new AdminReceipts { Override = _store.ReceiptOverrideOf(Code), Server = ReceiptVerifierId, Allowed = AllowReceiptOverride, Active = active };
        }

        /// <summary>마스터 계정 (R-86, 설정 Game:Masters). 개발 행동 dev.*은 여기 있는 계정의 것만 받는다.</summary>
        public MasterAccounts Masters { get; set; } = new MasterAccounts();

        public StrategyGameModule(string code, IReadOnlyList<string> packageIds, IDataSource source, string theme, ITimeProvider time, IGameStore store)
        {
            Code = code;
            PackageIds = packageIds ?? Array.Empty<string>();
            _source = source;
            _defs = DefinitionSet.Load(source, theme);
            _time = time;
            _store = store;
            _actions = new PlayerActionRunner(_defs) { Toggles = () => _store.ContentOf(Code) }; // 꺼진 배너 모집은 서버에서도 거절 (R-122)
            _hire = new HireRules(_defs);
            _territory = TerritoryBattles.TryLoad(source);
            _replays = new ReplayService(new StoryFlow(_defs, source, time));
            _replayRules = ReplayRules.Load(source);
        }

        private readonly ReplayService _replays;
        private readonly ReplayRules _replayRules;




        public string Code { get; }
        public IReadOnlyList<string> PackageIds { get; }
        private long Now => _time.UtcNow.ToUnixTimeSeconds();

        public CloudSave LoadOrCreate(string accountId)
        {
            var save = _store.GetSave(Code, accountId);
            if (save != null) return save;
            var (ok, current) = _store.PutSave(Code, accountId, 0, ToJson(StartingKitService.CreateNewGame(_defs)), Now);
            return ok ? current : _store.GetSave(Code, accountId);
        }

        public BattleVerdict SubmitBattle(string accountId, BattleSubmission s)
        {
            var save = LoadOrCreate(accountId);
            if (s == null || s.BaseRevision != save.Revision)
                return new BattleVerdict { Valid = false, Reason = VerdictReasons.StaleSave, Save = save };
            string flagKey = ServerSteps.FlagKeyOf(s);
            var allies = flagKey != null ? _store.ReadAlliances(Code) : null; // 같은 연합원의 깃발은 못 친다 (R-214)
            // 깃발 공성전: 깃발 · 보호 · 범위 (R-97) · 준비 1분 (R-113) · 파견 중 장수 출진 금지 (R-175) — 기기 안 가짜 서버와 같은 함수 (검토 7-20g)
            if (flagKey != null && _store.WithTerritory(Code, TerritoryScope.Keys(flagKey).Or(TerritoryScope.Owner(accountId)),
                    owners => ServerSteps.SiegeRefusal(_territory, _defs, save.Json, accountId, owners, flagKey, s, Now, who => AllianceBook.Of(allies, who)?.Id)) != null)
                return new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie, Save = save };
            // 떠돌이 부대 (R-218): 내 깃발 원과 겹침 · 파견 중 장수
            if (Bands.IsStep(s.StepId) && _store.WithTerritory(Code, TerritoryScope.Owner(accountId), owners => ServerSteps.BandRefusal(_territory, accountId, owners, s)) != null)
                return new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie, Save = save };
            var verdict = BattleVerifier.VerifySave(_defs, _source, save, s, Now, out var json, out var at, out var hired, id => _store.GetListing(Code, id), accountId,
                _store.HireLog(Code, accountId, Now), region => _store.WithTerritory(Code, TerritoryScope.Keys(region), owners => TerritoryLedger.DefenseOf(owners, region)),
                region => _store.WithTerritory(Code, TerritoryScope.Keys(region), owners => CrowdSorties.MapOf(_territory?.Flags, owners.TryGetValue(region ?? "", out var fo) ? fo : null)));
            if (!verdict.Valid) { verdict.Save = save; return verdict; }
            // 깃발을 빼앗으면 공격 장수 병사가 그 깃발로 (R-195): 세이브를 저장하기 전에 집에서 뺀다
            var garrison = ServerSteps.GarrisonOnCapture(_defs, s, verdict, flagKey, ref json);
            var (ok, current) = _store.PutSave(Code, accountId, save.Revision, json, at);
            if (!ok) return new BattleVerdict { Valid = false, Reason = VerdictReasons.StaleSave, Save = current };
            if (flagKey != null)
            {
                var after = FromJson(json);
                var deeds = new List<FlagDeed>(); // 수비 · 깃발 기록 (R-217): 장부가 바뀐 뒤 계정마다 더한다
                // 하루 잃는 상한 (R-168): 잃은 주인 · 공격자의 다른 깃발도 같이
                string loser = _store.WithTerritory(Code, TerritoryScope.Keys(flagKey), owners => owners.TryGetValue(flagKey, out var lf) ? lf.OwnerAccountId : null);
                _store.WithTerritory(Code, TerritoryScope.Keys(flagKey).Or(TerritoryScope.Owner(loser)).Or(TerritoryScope.Owner(accountId)), owners => { deeds.Clear(); TerritoryFlags.AfterSiege(_territory, _defs, owners, flagKey, verdict.Winner == StoryFlow.PlayerTeam, accountId, after, TerritoryFlags.AttackerGeneral(s, after), at, (who, m) => _store.AddMail(Code, who, m), TakeAlert, FlagActions.IsRemove(s.FlagAction), verdict.DefenseLeft, garrison, deeds); return 0; });
                KeepDeeds(deeds);
            }
            else if (TerritoryBattles.Captures(s, verdict))
                _store.WithTerritory(Code, TerritoryScope.Keys(TerritoryBattles.RegionOf(s.StepId)), owners => { TerritoryLedger.Capture(_territory, owners, TerritoryBattles.RegionOf(s.StepId), accountId, at, (who, m) => _store.AddMail(Code, who, m)); return 0; });
            // 고용 뒤처리: 횟수 기록 · 녹화 (R-120) · 이력 · 등록자 보상 우편 (등록자 세이브는 직접 고치지 않는다 — 받을 때 행동 mail.claim).
            // 기기 안 가짜 서버와 같은 함수 (검토 7-20g)
            ServerSteps.SettleHire(_defs, _hire, hired, accountId, at, Now,
                log => _store.AddHireLog(Code, accountId, log), id => _store.GetListing(Code, id),
                (replay, viewers) => _store.AddHireReplay(Code, replay, viewers, at, HireReplayMax),
                (o, replayId) => _store.RecordHire(Code, o.ListingId, o, hired.StepId, at, _defs.Balance.HireRecentMax, replayId),
                (who, m) => _store.AddMail(Code, who, m));
            verdict.Save = current;
            return verdict;
        }

        public ActionVerdict SubmitActions(string accountId, ActionSubmission s)
        {
            var save = LoadOrCreate(accountId);
            if (s == null || s.BaseRevision != save.Revision)
                return new ActionVerdict { Valid = false, Reason = VerdictReasons.StaleSave, Save = save };
            // 우편 받기: 내 우편함에 같은 자원·양으로 있어야 하고, 한 묶음에서 두 번 받을 수 없다
            var box = _store.MailOf(Code, accountId);
            var verifier = ActiveReceipts(out _);
            var receipts = new ReceiptCheck(verifier, tx => _store.ReceiptOf(Code, tx) != null) // 쓴 거래는 저장소에 (서버를 다시 띄워도 남음, R-116)
            {
                OwnerOf = tx => _store.ReceiptOf(Code, tx)?.AccountId, // 복원: 이미 반영한 계정 (R-117)
                AccountId = accountId,
            };
            var moves = new TerritoryFlags.TroopMoves(); // 깃발 병력 옮기기 (R-195): 세이브가 저장되면 깃발 인원을 바꿈
            // 영수증 · 개발 행동 (마스터만, R-86) · 깃발 병력 · 우편 받기 — 기기 안 가짜 서버와 같은 검사 (검토 7-20g)
            var gate = new ActionGate(receipts, () => Masters.Contains(accountId),
                a => _store.WithTerritory(Code, TerritoryScope.Keys(a.FlagKey), owners => moves.Check(_territory, _defs, owners, accountId, a, Now)),
                id => box.Find(x => x.Id == id));
            var v = ActionVerifier.Apply(_actions, save, s, Now, out var json, out var at, gate.Check, ServerSeed);
            if (!v.Valid) { v.Save = save; return v; }
            bool ok;
            CloudSave current;
            if (receipts.Pending.Count == 0) (ok, current) = _store.PutSave(Code, accountId, save.Revision, json, at);
            else
            {
                // 결제: 쓴 거래 확인 · 세이브 · 거래 기록을 한 번에 (같은 영수증이 동시에 와도 하나만, backlog F)
                foreach (var r in receipts.Pending) { r.AccountId = accountId; r.AtUnixSeconds = at; }
                var put = _store.PutSaveWithReceipts(Code, accountId, save.Revision, json, at, receipts.Pending);
                if (put.receiptTaken) return new ActionVerdict { Valid = false, Reason = VerdictReasons.BadAction, Save = put.current ?? save };
                (ok, current) = (put.ok, put.current);
            }
            if (!ok) return new ActionVerdict { Valid = false, Reason = VerdictReasons.StaleSave, Save = current };
            foreach (var id in gate.Claimed) _store.TakeMail(Code, accountId, id);
            // 검사와 반영 사이에 사라졌거나 넘어간 깃발로 보낸 병사는 집으로 돌려준다 (검토 7-9)
            var lost = new List<string>();
            foreach (var key in moves.Flags)
                if (!_store.WithTerritory(Code, TerritoryScope.Keys(key), owners => ServerSteps.ApplyTroopMove(_defs, moves, owners, key, accountId))) lost.Add(key);
            current = GiveBackTroops(accountId, current, moves, lost, at);
            if (receipts.Pending.Count > 0) SettleReceipts(verifier, receipts.Pending);
            return new ActionVerdict { Valid = true, Reason = VerdictReasons.Ok, Save = current, Seeds = v.Seeds };
        }

        /// <summary>
        /// 반영하지 못한 깃발 병력 옮기기 (검토 7-9): 집에서 뺀 병사를 세이브에 돌려준다 (판 + 1). 그 사이 세이브가 또 바뀌었으면 새 세이브에 다시 (3번까지).
        /// 돌려줄 것이 없으면 그대로.
        /// </summary>
        private CloudSave GiveBackTroops(string accountId, CloudSave current, TerritoryFlags.TroopMoves moves, List<string> lost, long at)
        {
            for (int i = 0; i < 3 && lost.Count > 0 && current != null; i++)
            {
                string back = ServerSteps.GiveBackTroops(moves, lost, current.Json);
                if (back == null) break;
                var (ok, now) = _store.PutSave(Code, accountId, current.Revision, back, at);
                current = now ?? _store.GetSave(Code, accountId);
                if (ok) break;
            }
            return current;
        }

        /// <summary>모집 · 포로 등용의 시드에 섞는 서버 값 (기기가 모르는 무작위 64비트, 검토 7-3).</summary>
        private static ulong ServerSeed()
        {
            Span<byte> b = stackalloc byte[8];
            System.Security.Cryptography.RandomNumberGenerator.Fill(b);
            return BitConverter.ToUInt64(b);
        }

        /// <summary>반영한 결제를 스토어에 알린다 (영구 = acknowledge, 소모성 = consume, R-116). 기록은 세이브와 함께 이미 저장소에. 알리기 실패는 지급에 영향 없음 — 기록에 Settled = false로 남아 SettlePending이 다시 알린다. 알린 수.</summary>
        private int SettleReceipts(IReceiptVerifier verifier, List<ReceiptRecord> pending)
        {
            if (!(verifier is IReceiptSettler settler)) return 0; // 가짜 · 끔은 스토어에 알릴 것이 없다
            var done = new List<ReceiptRecord>();
            foreach (var r in pending)
            {
                _defs.Products.TryGetValue(r.ProductId ?? "", out var p);
                if (settler.Settle(r.ProductId, r.Receipt, consumable: p == null || !p.Permanent)) { r.Settled = true; done.Add(r); }
                else Console.Error.WriteLine($"[결제] 스토어 확인 처리 실패: 상품 {r.ProductId}, 거래 {r.TransactionId} (그 계정이 다음에 세이브를 받을 때 다시 시도, {SettleRetrySeconds / 86400}일 안)");
            }
            if (done.Count > 0) _store.RecordReceipts(Code, done); // 알렸다고 적어 둠 (다시 알리지 않게)
            return done.Count;
        }

        /// <summary>다시 알려 보는 기간: 구글은 3일 안에 확인하지 않은 결제를 환불하므로 그 뒤에는 알릴 것이 없다.</summary>
        public const long SettleRetrySeconds = 3 * 86400;

        public int SettlePending(string accountId)
        {
            var verifier = ActiveReceipts(out _);
            if (!(verifier is IReceiptSettler)) return 0; // 가짜 · 끔: 저장소도 읽지 않는다
            var pending = new List<ReceiptRecord>();
            foreach (var r in _store.ReceiptsOf(Code, accountId))
                if (!r.Settled && Now - r.AtUnixSeconds <= SettleRetrySeconds) pending.Add(r);
            return pending.Count == 0 ? 0 : SettleReceipts(verifier, pending);
        }

        public HireListingResponse RegisterHire(string accountId, HireListingRequest req)
        {
            var state = StateNow(accountId);
            string source = req?.Kind == HireKinds.General ? req.GeneralId : req?.UnitId;
            int existing = _store.Listings(Code, req?.Kind).FindAll(l => l.OwnerAccountId == accountId && l.SourceId != source).Count;
            var onFlags = _store.WithTerritory(Code, TerritoryScope.Owner(accountId), owners => TerritoryFlags.GeneralsOnFlags(owners, accountId)); // 깃발에 나간 닉네임 장수는 등록 불가 (R-110)
            var r = _hire.Register(state, req, existing, onFlags);
            if (!r.Ok) return r;
            r.Listing.OwnerAccountId = accountId;
            r.Listing.CreatedAtUnixSeconds = Now;
            r.Listing = _store.UpsertListing(Code, r.Listing);
            return r;
        }

        public HireListResponse Listings(string kind, string accountId)
        {
            var (used, cooldowns) = HireBook.Status(_defs.Balance, _store.HireLog(Code, accountId, Now), Now);
            // 세트(장수 + 부대)만 보임 (R-179): 예전 부대만 · 장수만 등록은 목록에서 빠짐 (등록자가 다시 등록하면 세트로)
            var listings = _store.Listings(Code, kind).FindAll(l => l.IsSet);
            if (kind == null || kind == HireKinds.General) listings.AddRange(Wanderers.Today(_defs, StateNow(accountId), accountId, Now)); // 떠돌이 용병 (R-212)
            return new HireListResponse { Listings = listings, DailyUsed = used, DailyMax = _defs.Balance.HireDailyMax, CooldownUntil = cooldowns };
        }
        public bool Unregister(string accountId, string listingId) => _store.RemoveListing(Code, accountId, listingId);
        public MailListResponse MailOf(string accountId) => new MailListResponse { Mail = _store.MailOf(Code, accountId) };

        /// <summary>푸시 보내기 (R-119, 설정 Game:Push, 기본 꺼짐).</summary>
        public IPushSender PushSender { get => _pushSender; set { _pushSender = value; _push = null; } }
        private IPushSender _pushSender = new OffPushSender();
        private PushService _push;
        private PushService Push => _push ?? (_push = new PushService(Code, _store, _pushSender, _defs));

        /// <summary>한 계정이 둘 수 있는 기기 토큰 수 (오래된 것부터 지움).</summary>
        public const int MaxPushTokens = 5;

        public PushSettings PushSettingsOf(string accountId) => _store.WithPush(Code, accountId, p => p.Settings);

        public PushSettings SetPushSettings(string accountId, PushSettings settings) =>
            _store.WithPush(Code, accountId, p => { if (settings != null) p.Settings = settings; return p.Settings; });

        public bool RegisterPushToken(string accountId, PushTokenRequest req)
        {
            string token = req?.Token?.Trim();
            if (string.IsNullOrEmpty(token) || token.Length > 4096) return false;
            return _store.WithPush(Code, accountId, p =>
            {
                p.Tokens.RemoveAll(t => t.Token == token);
                if (!req.Remove)
                {
                    p.Tokens.Add(new PushTokenEntry { Token = token, Platform = req.Platform, AtUnixSeconds = Now });
                    while (p.Tokens.Count > MaxPushTokens) p.Tokens.RemoveAt(0);
                }
                return true;
            });
        }

        /// <summary>남겨 두는 고용된 전투 녹화 수 (게임마다, 오래된 것부터 지움, R-120).</summary>
        public const int HireReplayMax = 500;

        public HireReplayResponse HireReplay(string accountId, string id)
        {
            string json = _store.HireReplayFor(Code, id, accountId);
            return json == null ? null : new HireReplayResponse { Id = id, ReplayJson = json };
        }

        // ---- 영토 장부 범위 (db.md 4장): 요청마다 필요한 깃발만 ----
        /// <summary>가장 큰 깃발 반지름 (모든 계급 중) — 이 거리 안의 깃발만 꽂기 · 공성전 대상이 될 수 있다.</summary>
        private long MaxFlagRadiusM
        {
            get
            {
                long max = 0;
                foreach (var r in _defs.Campaign.Ranks) max = Math.Max(max, r.FlagRadiusM);
                return max;
            }
        }

        /// <summary>
        /// 꽂기: 꽂을 칸에서 가장 큰 반지름 안의 깃발(같은 칸 · 남의 원 안 · 우리 연합) + 내 깃발(장수가 다른 깃발에 있는지).
        /// 추가 파견(FlagKey)은 그 깃발 + 내 깃발.
        /// </summary>
        private TerritoryScope PlantScope(string accountId, PlantRequest req)
        {
            var mine = TerritoryScope.Owner(accountId);
            if (!string.IsNullOrEmpty(req?.FlagKey)) return mine.Or(TerritoryScope.Keys(req.FlagKey));
            string at = !string.IsNullOrEmpty(req?.Target) ? req.Target : req?.Location;
            if (_territory?.Flags == null || !Game.Foundation.Geo.GeoPoint.TryParse(at, out var p)) return mine;
            return mine.Or(TerritoryScope.Near(_territory.Flags, p, MaxFlagRadiusM));
        }

        /// <summary>수입 가득 훑기: 받은 지 쌓이는 최대 시간이 지난 깃발만.</summary>
        private TerritoryScope IncomeDueScope() =>
            _territory?.Flags == null ? TerritoryScope.Keys() : TerritoryScope.IncomeDue(Now - _territory.Flags.IncomeCapHours * 3600);

        public int SweepIncomeFull() => Push.Send(_store.WithTerritory(Code, IncomeDueScope(), owners => PushRules.IncomeFullDue(_territory, owners, Now)));

        public ContentToggles Content() => _store.ContentOf(Code);

        public List<AdminBanner> AdminBanners()
        {
            var svc = new GachaService(_defs) { Toggles = _store.ContentOf(Code) };
            var list = new List<AdminBanner>();
            if (_defs.Gacha?.Banners == null) return list;
            foreach (var b in _defs.Gacha.Banners.Values)
            {
                if (b.Group != null) continue; // 계열은 으뜸 모집과 함께 켜고 끈다 (R-213)
                var t = svc.Toggles.Find(ContentKinds.Banner, b.Id);
                list.Add(new AdminBanner
                {
                    Id = b.Id,
                    Name = _defs.Strings.TryGetValue(b.NameKey, out var n) ? n : b.NameKey,
                    DataStartsAtUnixSeconds = b.StartsAtUnixSeconds,
                    DataEndsAtUnixSeconds = b.EndsAtUnixSeconds,
                    Off = t?.Off == true,
                    StartsAtUnixSeconds = t?.StartsAtUnixSeconds,
                    EndsAtUnixSeconds = t?.EndsAtUnixSeconds,
                    OpenNow = svc.IsOpen(b, Now),
                });
            }
            return list;
        }

        public List<AdminBanner> SetBanners(List<ContentToggle> banners)
        {
            var content = _store.ContentOf(Code);
            content.Items.RemoveAll(x => x == null || x.Kind == ContentKinds.Banner);
            foreach (var t in banners ?? new List<ContentToggle>())
            {
                if (t?.Id == null || _defs.Gacha?.Banners == null || !_defs.Gacha.Banners.ContainsKey(t.Id)) continue;
                if (!t.Off && t.StartsAtUnixSeconds == null && t.EndsAtUnixSeconds == null) continue; // 데이터 그대로면 적지 않는다
                content.Items.Add(new ContentToggle { Kind = ContentKinds.Banner, Id = t.Id, Off = t.Off, StartsAtUnixSeconds = t.StartsAtUnixSeconds, EndsAtUnixSeconds = t.EndsAtUnixSeconds });
            }
            _store.SetContent(Code, content);
            return AdminBanners();
        }

        public List<AdminProduct> AdminProducts()
        {
            var content = _store.ContentOf(Code);
            var shop = new PurchaseService(_defs) { Toggles = content };
            var cos = new CosmeticService(_defs) { Toggles = content };
            string Name(string key) => key != null && _defs.Strings.TryGetValue(key, out var n) ? n : key;
            var list = new List<AdminProduct>();
            foreach (var p in _defs.Products.Values)
                if (p.PriceKrw.HasValue)
                    list.Add(new AdminProduct { Id = p.Id, Kind = p.Kind, Name = Name("product." + p.Id), Price = p.PriceKrw.Value.ToString("N0") + "원", DefaultOff = p.DefaultOff, Shown = shop.OnSale(p), Overridden = content.Find(ContentKinds.Product, p.Id) != null });
            foreach (var d in cos.Items)
                if (d.PriceGold != null || d.PriceGem != null)
                    list.Add(new AdminProduct { Id = d.Id, Kind = "cosmetic:" + d.Kind, Name = Name(d.NameKey), Price = d.PriceGold != null ? "엽전 " + d.PriceGold.Value.ToString("N0") : "금괴 " + d.PriceGem.Value.ToString("N0"), DefaultOff = d.ShopDefaultOff, Shown = cos.OnSale(d), Overridden = content.Find(ContentKinds.Product, d.Id) != null });
            return list;
        }

        public List<AdminProduct> SetProducts(List<ContentToggle> products)
        {
            var known = new Dictionary<string, bool>(); // id → 데이터 기본 끔
            foreach (var p in _defs.Products.Values) if (p.PriceKrw.HasValue) known[p.Id] = p.DefaultOff;
            foreach (var d in new CosmeticService(_defs).Items) if (d.PriceGold != null || d.PriceGem != null) known[d.Id] = d.ShopDefaultOff;
            var content = _store.ContentOf(Code);
            content.Items.RemoveAll(x => x == null || x.Kind == ContentKinds.Product);
            foreach (var t in products ?? new List<ContentToggle>())
            {
                if (t?.Id == null || !known.TryGetValue(t.Id, out bool defaultOff)) continue;
                if (t.Off == defaultOff) continue; // 데이터 기본값 그대로면 적지 않는다
                content.Items.Add(new ContentToggle { Kind = ContentKinds.Product, Id = t.Id, Off = t.Off });
            }
            _store.SetContent(Code, content);
            return AdminProducts();
        }

        public AttendanceResponse CheckIn(string accountId) =>
            _store.WithAttendance(Code, accountId, rec => new DailyEconomy(_defs).CheckIn(rec, Now, m => _store.AddMail(Code, accountId, m)));
        public AttendanceResponse AttendanceStatus(string accountId) =>
            _store.WithAttendance(Code, accountId, rec => new DailyEconomy(_defs).Status(rec, Now));

        // ---- 쿠폰 (R-197) ----
        public CouponResponse RedeemCoupon(string accountId, string code) =>
            _store.WithCoupons(Code, accountId, (book, mine) => Coupons.Redeem(book, mine, code, Now, m => _store.AddMail(Code, accountId, m)));
        public List<Coupon> AdminCoupons() => _store.WithCoupons(Code, null, (book, _) => new List<Coupon>(book.Items));
        public string SaveCoupon(Coupon coupon) => _store.WithCoupons(Code, null, (book, _) => Coupons.Save(book, coupon));
        public bool RemoveCoupon(string code) => _store.WithCoupons(Code, null, (book, _) => Coupons.Remove(book, code));
        public TerritoryResponse Territory(string accountId) => TerritoryAround(accountId, null, 0);

        /// <summary>지도 주변 읽기 반경의 상한 (m). 이보다 넓게 보면(많이 축소) 전체를 읽는다 — 드문 경우.</summary>
        public const long MapNearMaxM = 150_000;

        public TerritoryResponse TerritoryAround(string accountId, string at, long radiusM)
        {
            var alliances = _store.ReadAlliances(Code);
            return _store.WithTerritory(Code, MapScope(accountId, at, radiusM, alliances), owners => TerritoryLedger.View(_territory, owners, accountId, Now, who => AllianceBook.Of(alliances, who)));
        }

        /// <summary>지도 범위 (db.md 8.1 약한 곳 2): 보는 곳 주변 + 내 깃발 + 연합원 깃발 (멀리 있어도 연합 보기에 나오게).</summary>
        internal TerritoryScope MapScope(string accountId, string at, long radiusM, Dictionary<string, Alliance> alliances)
        {
            if (_territory?.Flags == null || at == null || radiusM <= 0 || radiusM > MapNearMaxM || !Game.Foundation.Geo.GeoPoint.TryParse(at, out var p)) return TerritoryScope.All();
            var scope = TerritoryScope.Owner(accountId).Or(TerritoryScope.Near(_territory.Flags, p, radiusM));
            var mine = AllianceBook.Of(alliances, accountId);
            if (mine?.Members != null) foreach (var m in mine.Members) if (m != accountId) scope = scope.Or(TerritoryScope.Owner(m));
            return scope;
        }

        public AllianceListResponse Alliances(string accountId) => _territory == null ? new AllianceListResponse() : AllianceBook.List(_territory, _store.ReadAlliances(Code), accountId, MemberInfo);

        /// <summary>연합원 소식을 다시 읽지 않는 시간 (초): 연합 탭을 열 때마다 연합원마다 세이브를 읽지 않게.</summary>
        private const long MemberInfoSeconds = 120;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long at, AllianceMemberInfo info)> _memberInfo = new System.Collections.Concurrent.ConcurrentDictionary<string, (long, AllianceMemberInfo)>();

        /// <summary>연합원 소식 (R-214): 닉네임 장수 레벨 · 깃발 수 · 마지막 접속. 계정마다 <see cref="MemberInfoSeconds"/>초 기억.</summary>
        private List<AllianceMemberInfo> MemberInfo(IReadOnlyList<string> members)
        {
            long now = Now;
            if (_memberInfo.Count > 5000) _memberInfo.Clear();
            var stale = new List<string>();
            foreach (var m in members) if (!_memberInfo.TryGetValue(m, out var c) || now - c.at >= MemberInfoSeconds || now < c.at) stale.Add(m);
            if (stale.Count > 0)
            {
                var scope = new TerritoryScope();
                foreach (var m in stale) scope = scope.Or(TerritoryScope.Owner(m));
                var flags = _store.WithTerritory(Code, scope, owners => { var n = new Dictionary<string, int>(); foreach (var m in stale) n[m] = TerritoryLedger.FlagsOf(owners, m); return n; });
                foreach (var m in stale)
                {
                    var save = _store.GetSave(Code, m);
                    int level = save?.Json == null ? 1 : FromJson(save.Json).FindGeneral(AvatarGeneral.GeneralId)?.Level ?? 1;
                    _memberInfo[m] = (now, new AllianceMemberInfo { AccountId = m, Level = level, Flags = flags[m],
                        LastSeenUnixSeconds = Math.Max(_store.LastSeenOf(m), save?.SavedAtUnixSeconds ?? 0) }); // 앱을 켠 때와 마지막으로 무엇을 한 때 중 나중
                }
            }
            var list = new List<AllianceMemberInfo>();
            foreach (var m in members) if (_memberInfo.TryGetValue(m, out var c)) list.Add(c.info);
            return list;
        }

        public AllianceResponse CreateAlliance(string accountId, AllianceRequest req) =>
            _territory == null ? new AllianceResponse { Ok = false, Reason = AllianceReasons.NotFound }
                : _store.WithAlliances(Code, AllianceScope.Account(accountId).Name(req?.Name), a => AllianceBook.Create(_territory, a, accountId, req?.Name, _store.NewKey("a-"), Now));

        public AllianceResponse JoinAlliance(string accountId, string allianceId) =>
            _territory == null ? new AllianceResponse { Ok = false, Reason = AllianceReasons.NotFound }
                : _store.WithAlliances(Code, AllianceScope.Account(accountId).Id(allianceId), a => AllianceBook.Join(_territory, a, accountId, allianceId));

        public AllianceResponse LeaveAlliance(string accountId) => _store.WithAlliances(Code, AllianceScope.Account(accountId), a => AllianceBook.Leave(a, accountId, Now, (who, m) => _store.AddMail(Code, who, m)));

        public AllianceResponse ManageAlliance(string accountId, AllianceManageRequest req) =>
            _territory == null ? new AllianceResponse { Ok = false, Reason = AllianceReasons.NotFound }
                : _store.WithAlliances(Code, AllianceScope.Account(accountId).And(req?.AccountId), a => AllianceBook.Manage(_territory, a, accountId, req, Now, (who, m) => _store.AddMail(Code, who, m)));

        public DefenseResponse RegisterDefense(string accountId, DefenseRequest req)
        {
            if (req == null) return new DefenseResponse { Ok = false, Reason = TerritoryDefenses.NotOwner }; // 몸이 비거나 JSON이 틀림: 아래 req.RegionId에서 500이었다 (2026-12-06 검토 7-11)
            var d = TerritoryDefenses.Snapshot(_defs, StateNow(accountId), req.Situation, out var error);
            if (d == null) return new DefenseResponse { Ok = false, Reason = error };
            var r = _store.WithTerritory(Code, TerritoryScope.Keys(req.RegionId), owners => TerritoryLedger.RegisterDefense(owners, req.RegionId, accountId, d, Now));
            return r == null ? new DefenseResponse { Ok = false, Reason = TerritoryDefenses.NotOwner } : new DefenseResponse { Ok = true, Reason = "ok", Defense = r };
        }

        /// <summary>
        /// 깃발 꽂기 · 추가 파견 (R-96 · R-115). 병사가 집을 떠나므로 (R-195) 깃발 장부와 내 세이브를 한 묶음에서 바꾼다:
        /// 기기 판(BaseRevision ≠ 0)이 서버와 다르면 staleSave + 지금 세이브, 되면 병사를 뺀 세이브를 저장해 Save로 돌려준다.
        /// </summary>
        public PlantResponse PlantFlag(string accountId, PlantRequest req)
        {
            LoadOrCreate(accountId);
            var alliances = _store.ReadAlliances(Code);
            bool isMaster = Masters.Contains(accountId), master = isMaster && !(req?.KeepRange ?? false); // 마스터는 꽂기 범위 밖도 (R-180) — 마스터 탭 [위치 무시]를 끄면 범위를 본다
            Travel.Result travel = default;
            var res = _store.WithTerritory(Code, PlantScope(accountId, req), owners =>
            {
                var cur = _store.GetSave(Code, accountId);
                if (req != null && req.BaseRevision != 0 && req.BaseRevision != cur.Revision) return new PlantResponse { Ok = false, Reason = PlantReasons.StaleSave, Save = cur };
                var state = FromJson(cur.Json);
                string j0 = ToJson(state), key = req?.FlagKey;
                _actions.CatchUp(state, Now); // 부상 회복 등 시간 경과를 먼저 (R-42) — 기기는 화면에서 이미 회복해 보인다
                var old = key != null && owners.TryGetValue(key, out var o0) ? OnlineJson.Read<TerritoryOwner>(OnlineJson.Write(o0)) : null;
                var r = TerritoryFlags.Plant(_territory, _defs, state, accountId, who => AllianceBook.Of(alliances, who)?.Id, owners, req, Now, master, isMaster);
                if (r.Reason == PlantReasons.TooFast && Game.Foundation.Geo.GeoPoint.TryParse(req.Location, out var from)) travel = Travel.Check(_territory.Flags, owners, accountId, from, Now);
                if (!r.Ok) return r;
                string j1 = ToJson(state);
                if (j1 == j0) return r;
                var (ok, current) = _store.PutSave(Code, accountId, cur.Revision, j1, Now);
                if (!ok)
                {
                    if (old != null) owners[key] = old; else if (r.Flag?.RegionId != null) owners.Remove(r.Flag.RegionId);
                    return new PlantResponse { Ok = false, Reason = PlantReasons.StaleSave, Save = current };
                }
                r.Save = current;
                return r;
            });
            // 의심 기록만 남긴다 (R-199 · R-200): 계정을 막는 것은 관리자가 자료를 보고 (R-201). 마스터는 검사하지 않으므로 기록도 없다
            if (res.Reason == PlantReasons.MockLocation) _store.WithSuspicion(Code, accountId, rec => { Suspicions.Add(rec, SuspicionKinds.Mock, Now, _territory.Flags.TravelRecordGapSeconds); return 0; });
            if (res.Reason == PlantReasons.TooFast) _store.WithSuspicion(Code, accountId, rec => { Suspicions.Add(rec, SuspicionKinds.Travel, Now, _territory.Flags.TravelRecordGapSeconds, travel.Km, travel.Minutes); return 0; });
            return res;
        }

        /// <summary>
        /// 검사용으로 읽은 내 세이브 (저장하지 않음): 서버 시각까지 시간 경과를 먼저 (R-42 — 기기는 화면에서 이미 회복해 보이므로,
        /// 서버가 옛 부상 상태로 검사하면 기기에서 되는 것이 거절된다).
        /// </summary>
        private CampaignState StateNow(string accountId)
        {
            var state = FromJson(LoadOrCreate(accountId).Json);
            _actions.CatchUp(state, Now);
            return state;
        }

        public SiegeResponse StartSiege(string accountId, SiegeRequest req)
        {
            var state = StateNow(accountId);
            var pushes = new List<PushMessage>();
            var alliances = _store.ReadAlliances(Code);
            var res = _store.WithTerritory(Code, TerritoryScope.Keys(req?.FlagKey).Or(TerritoryScope.Owner(accountId)), owners => TerritoryFlags.StartSiege(_territory, _defs, state, accountId, owners, req, Now, (who, m) =>
            {
                _store.AddMail(Code, who, m);
                // 공성전 준비 시작 = 수비자 · 그 연합원에게 푸시 (R-119)
                if (m.Kind == MailKinds.SiegeAlert && owners.TryGetValue(m.RegionId ?? "", out var flag))
                    pushes.AddRange(PushRules.ForSiegeStart(flag, accountId, AllianceBook.Of(alliances, who), null));
            }, who => AllianceBook.Of(alliances, who)?.Id));
            Push.Send(pushes);
            return res;
        }

        public bool CancelSiege(string accountId, string flagKey) =>
            _store.WithTerritory(Code, TerritoryScope.Keys(flagKey), owners => TerritoryFlags.CancelSiege(_territory, owners, flagKey, accountId, Now, TakeAlert));

        /// <summary>수비자의 그 깃발 공성전 알림 우편을 지운다 (공성전이 끝나거나 취소, R-113).</summary>
        private void TakeAlert(string who, string flagKey)
        {
            foreach (var m in _store.MailOf(Code, who))
                if (m.Kind == MailKinds.SiegeAlert && m.RegionId == flagKey) _store.TakeMail(Code, who, m.Id);
        }

        /// <summary>장수 회수 (R-109): 남은 병사가 집으로 (R-195) — 꽂기처럼 깃발 장부와 내 세이브를 한 묶음에서 바꾸고, 바뀐 세이브를 Save로.</summary>
        public RecallResponse RecallFlag(string accountId, RecallRequest req)
        {
            LoadOrCreate(accountId);
            var deeds = new List<FlagDeed>();
            var res = _store.WithTerritory(Code, TerritoryScope.Keys(req?.FlagKey), owners =>
            {
                deeds.Clear(); // 겹쳐 다시 돌 때 두 번 세지 않게
                var cur = _store.GetSave(Code, accountId);
                if (req != null && req.BaseRevision != 0 && req.BaseRevision != cur.Revision) return new RecallResponse { Ok = false, Reason = RecallReasons.StaleSave, Save = cur };
                var state = FromJson(cur.Json);
                string j0 = ToJson(state);
                _actions.CatchUp(state, Now); // 시간 경과를 먼저 (R-42)
                var r = TerritoryFlags.Recall(_territory, _defs, state, accountId, owners, req, Now, (who, m) => _store.AddMail(Code, who, m), deeds);
                if (!r.Ok) return r;
                string j1 = ToJson(state);
                if (j1 != j0) { var (ok, current) = _store.PutSave(Code, accountId, cur.Revision, j1, Now); if (ok) r.Save = current; }
                return r;
            });
            if (res.Ok) KeepDeeds(deeds);
            return res;
        }

        /// <summary>깃발에서 일어난 일을 그 계정들의 기록에 더한다 (R-217).</summary>
        private void KeepDeeds(List<FlagDeed> deeds)
        {
            foreach (var who in FlagRecords.Accounts(deeds)) _store.WithFlagRecords(Code, who, book => FlagRecords.Apply(book, deeds, who));
        }

        public FlagRecordResponse FlagRecordsOf(string accountId)
        {
            var book = _store.FlagRecordsOf(Code, accountId);
            return _store.WithTerritory(Code, TerritoryScope.Owner(accountId), owners => FlagRecords.View(book, owners, accountId, Now));
        }

        public PlantResponse SetFlagBoard(string accountId, FlagBoardRequest req)
        {
            var state = req?.Formations != null ? FromJson(LoadOrCreate(accountId).Json) : null; // 진형 바꾸기만 계정 진형을 봄 (R-191)
            return _store.WithTerritory(Code, TerritoryScope.Keys(req?.FlagKey), owners =>
                TerritoryFlags.SetBoard(_territory, accountId, owners, req, Now, state != null ? f => Game.Campaign.Roster.FormationAccess.Knows(_defs, state, f) : (Func<string, bool>)null));
        }

        public TerritoryResponse DevSeedFlags(string accountId, DevSeedRequest req)
        {
            if (!Masters.Contains(accountId) || _territory?.Flags == null || req == null || !Game.Foundation.Geo.GeoPoint.TryParse(req.Location, out var at)) return null;
            var state = FromJson(LoadOrCreate(accountId).Json);
            var made = _store.WithTerritory(Code, TerritoryScope.Near(_territory.Flags, at, 30000), owners => TerritoryFlags.DevSeed(_territory, _defs, state, owners, accountId, at, Now));
            return new TerritoryResponse { Owners = made };
        }

        public MailListResponse CollectTerritory(string accountId, string regionId = null) =>
            new MailListResponse { Mail = _store.WithTerritory(Code, TerritoryScope.Owner(accountId), owners => TerritoryLedger.Collect(_territory, owners, accountId, Now, (who, m) => _store.AddMail(Code, who, m), regionId)) };

        public static string ToJson(CampaignState state) => SaveJson.Write(state);
        public static CampaignState FromJson(string json) => SaveJson.Read(json);
    }
}
