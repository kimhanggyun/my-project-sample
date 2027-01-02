using System;
using System.Collections.Generic;

namespace Game.Online
{
    /// <summary>서비스 설정(config/services.*.json)의 온라인 항목: online = off / fake / http, onlineUrl, onlineGame (게임 코드).</summary>
    public static class OnlineConfig
    {
        public const string Key = "online";
        public const string UrlKey = "onlineUrl";
        public const string GameKey = "onlineGame";
        public const string Off = "off";
        /// <summary>기기 안 가짜 서버 (Game.Flow.LocalOnlineService).</summary>
        public const string Fake = "fake";
        /// <summary>참고 서버·실제 서버 (HttpOnlineService).</summary>
        public const string Http = "http";
    }

    /// <summary>기기에 보관하는 온라인 연결 정보 (게스트 토큰, 마지막으로 맞춘 서버 Revision).</summary>
    public sealed class OnlineLink
    {
        public const string SaveKey = "online";
        public string AccountId { get; set; }
        public string Token { get; set; }
        public long Revision { get; set; }
        /// <summary>
        /// 서버에 아직 반영되지 않은 기록 (행동·전투, 한 순서). 서버에 닿지 않으면 남겨 두고 다음에 차례로 보낸다 (R-41, R-42).
        /// </summary>
        public List<JournalEntry> Journal { get; set; } = new List<JournalEntry>();
        /// <summary>예전 형식(행동만). 읽을 때 Journal로 옮긴다.</summary>
        public List<PlayerAction> Pending { get; set; }

        /// <summary>예전 형식을 옮긴다 (읽은 뒤 한 번).</summary>
        public OnlineLink Upgrade()
        {
            if (Journal == null) Journal = new List<JournalEntry>();
            if (Pending != null) foreach (var a in Pending) if (a != null) Journal.Add(new JournalEntry { Action = a });
            Pending = null;
            Journal.RemoveAll(e => e == null || (e.Action == null) == (e.Battle == null));
            return this;
        }
    }

    /// <summary>기록 하나: 행동 또는 전투 (둘 중 하나만).</summary>
    public sealed class JournalEntry
    {
        public PlayerAction Action { get; set; }
        public BattleSubmission Battle { get; set; }
        /// <summary>기록을 버릴 때 한 번 남겨 둔 결제 행동 (CloudSync.KeepPurchases). 다음에 또 버리게 되면 같이 버린다.</summary>
        public bool Kept { get; set; }
    }

    /// <summary>
    /// HTTP 요청 경계 (엔진과 무관). Unity는 UnityWebRequest, 테스트는 HttpClient로 구현한다.
    /// done(상태 코드, 본문): 네트워크 실패면 상태 0.
    /// </summary>
    public interface IOnlineTransport
    {
        void Send(string method, string path, string jsonBody, string bearerToken, Action<int, string> done);
    }

    /// <summary>
    /// 참고 서버(docs/impl/server.md)를 부르는 온라인 서비스. 게임 코드별 주소(/v1/games/{game}/…)를 쓴다.
    /// 게스트 토큰은 기기에 보관해 다음 실행에 다시 쓴다 (<see cref="Restore"/>).
    /// </summary>
    public sealed class HttpOnlineService : IOnlineService
    {
        private readonly IOnlineTransport _transport;
        private readonly string _game;

        public HttpOnlineService(IOnlineTransport transport, string gameCode)
        {
            _transport = new BlockWatch(transport, r => Blocked?.Invoke(r));
            _game = gameCode;
        }

        /// <summary>관리자가 막은 계정 (R-201): 어느 게임 요청이든 서버가 403 blocked로 답하면. 요청 자체는 서버에 닿지 않은 것처럼 실패해 남은 기록은 그대로 있다.</summary>
        public event Action<BlockedResponse> Blocked;

        /// <summary>모든 답을 지켜보다 403 + Reason blocked면 알린다.</summary>
        private sealed class BlockWatch : IOnlineTransport
        {
            private readonly IOnlineTransport _inner;
            private readonly Action<BlockedResponse> _blocked;
            public BlockWatch(IOnlineTransport inner, Action<BlockedResponse> blocked) { _inner = inner; _blocked = blocked; }
            public void Send(string method, string path, string jsonBody, string bearerToken, Action<int, string> done) =>
                _inner.Send(method, path, jsonBody, bearerToken, (status, body) =>
                {
                    done?.Invoke(status, body);
                    if (status != 403 || string.IsNullOrEmpty(body)) return;
                    var r = Parse<BlockedResponse>(body);
                    if (r?.Reason == BlockedResponse.Blocked) _blocked(r);
                });
        }

        public string Token { get; private set; }
        public string AccountId { get; private set; }
        /// <summary>로그인되어 있으면 true (요청은 그래도 실패할 수 있다).</summary>
        public bool IsAvailable => Token != null;

        /// <summary>보관해 둔 계정으로 (로그인 없이) 이어서 쓴다.</summary>
        public void Restore(string accountId, string token)
        {
            AccountId = accountId;
            Token = token;
        }

        public void SignIn(Action<bool> done)
        {
            if (Token != null) { done?.Invoke(true); return; }
            _transport.Send("POST", OnlineRoutes.GuestSignIn, null, null, (status, body) =>
            {
                var r = status == 200 ? Parse<SignInResponse>(body) : null;
                if (r?.Token != null) { Token = r.Token; AccountId = r.AccountId; }
                done?.Invoke(r?.Token != null);
            });
        }

        /// <summary>
        /// Firebase 로그인 (POST /v1/auth/firebase): 서버가 ID 토큰을 확인하고 그 사용자의 계정 토큰을 준다. 지금 토큰(게스트 등)을 바꾼다.
        /// 서버가 Firebase를 쓰지 않으면(404) 실패.
        /// </summary>
        public void SignInWithFirebase(string idToken, Action<bool> done)
        {
            _transport.Send("POST", OnlineRoutes.FirebaseSignIn, OnlineJson.Write(new ExternalSignInRequest { IdToken = idToken }), null, (status, body) =>
            {
                var r = status == 200 ? Parse<SignInResponse>(body) : null;
                if (r?.Token != null) { Token = r.Token; AccountId = r.AccountId; }
                done?.Invoke(r?.Token != null);
            });
        }

        // ---- 마스터 가짜 계정 (R-181): 서버 전용 (가짜 · 끔 서버에는 없음) ----
        public void GetAlts(Action<AltListResponse> done) =>
            _transport.Send("GET", OnlineRoutes.MasterAlts, null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<AltListResponse>(body) : null));

        /// <summary>만들기: 200 · 422(까닭)는 응답, 그 밖(마스터 아님 등)은 null.</summary>
        public void CreateAlt(string nickname, Action<AltCreateResponse> done) =>
            _transport.Send("POST", OnlineRoutes.MasterAlts, OnlineJson.Write(new AltCreateRequest { Nickname = nickname }), Token, (status, body) =>
                done?.Invoke(status == 200 || status == 422 ? Parse<AltCreateResponse>(body) : null));

        /// <summary>그 가짜 계정의 새 토큰 (이 서비스의 토큰은 바꾸지 않는다 — 부르는 쪽이 저장하고 다시 시작).</summary>
        public void SwitchToAlt(string accountId, Action<SignInResponse> done) =>
            _transport.Send("POST", OnlineRoutes.MasterAltSwitch(accountId), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<SignInResponse>(body) : null));

        /// <summary>가짜 계정 지우기 (R-181): 됐으면 true, 서버가 거절하면 false, 닿지 않으면 null.</summary>
        public void DeleteAlt(string accountId, Action<bool?> done) =>
            _transport.Send("DELETE", OnlineRoutes.MasterAlt(accountId), null, Token, (status, body) => done?.Invoke(status == 200 ? true : status == 403 ? false : (bool?)null));

        public void GetTime(Action<ServerTimeResponse> done) =>
            _transport.Send("GET", OnlineRoutes.Time, null, null, (status, body) => done?.Invoke(status == 200 ? Parse<ServerTimeResponse>(body) : null));

        public void GetContent(Action<ContentToggles> done) =>
            _transport.Send("GET", OnlineRoutes.Content(_game), null, null, (status, body) => done?.Invoke(status == 200 ? Parse<ContentToggles>(body) : null));

        public void GetStatus(Action<ServerStatusResponse> done) =>
            _transport.Send("GET", OnlineRoutes.Status, null, null, (status, body) => done?.Invoke(status == 200 ? Parse<ServerStatusResponse>(body) : null));

        public void LoadSave(Action<CloudSave> done) =>
            _transport.Send("GET", OnlineRoutes.Save(_game), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<CloudSave>(body) : null));

        /// <summary>200 = 반영, 409 = 옛 세이브, 422 = 거절. 그 밖(네트워크 실패 등)은 null.</summary>
        public void SubmitBattle(BattleSubmission submission, Action<BattleVerdict> done) =>
            _transport.Send("POST", OnlineRoutes.Battles(_game), OnlineJson.Write(submission), Token, (status, body) =>
                done?.Invoke(status == 200 || status == 409 || status == 422 ? Parse<BattleVerdict>(body) : null));

        /// <summary>200 = 반영, 409 = 옛 세이브, 422 = 적용 불가. 그 밖은 null.</summary>
        public void SubmitActions(ActionSubmission submission, Action<ActionVerdict> done) =>
            _transport.Send("POST", OnlineRoutes.Actions(_game), OnlineJson.Write(submission), Token, (status, body) =>
                done?.Invoke(status == 200 || status == 409 || status == 422 ? Parse<ActionVerdict>(body) : null));

        public void GetListings(string kind, Action<HireListResponse> done) =>
            _transport.Send("GET", OnlineRoutes.HireListings(_game) + (kind == null ? "" : "?kind=" + Uri.EscapeDataString(kind)), null, Token, (status, body) =>
                done?.Invoke(status == 200 ? Parse<HireListResponse>(body) : null));

        /// <summary>200 = 등록, 422 = 거절(까닭). 그 밖은 null.</summary>
        public void RegisterHire(HireListingRequest request, Action<HireListingResponse> done) =>
            _transport.Send("POST", OnlineRoutes.HireListings(_game), OnlineJson.Write(request), Token, (status, body) =>
                done?.Invoke(status == 200 || status == 422 ? Parse<HireListingResponse>(body) : null));

        public void Unregister(string listingId, Action<bool?> done) =>
            _transport.Send("DELETE", OnlineRoutes.HireListing(_game, listingId), null, Token, (status, body) =>
                done?.Invoke(status == 204 ? true : status == 404 ? false : (bool?)null));



        public void GetHireReplay(string id, Action<HireReplayResponse> done) =>
            _transport.Send("GET", OnlineRoutes.HireReplay(_game, id), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<HireReplayResponse>(body) : null));


        public void GetMail(Action<MailListResponse> done) =>
            _transport.Send("GET", OnlineRoutes.Mail(_game), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<MailListResponse>(body) : null));

        public void GetPushSettings(Action<PushSettings> done) =>
            _transport.Send("GET", OnlineRoutes.PushSettings(_game), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<PushSettings>(body) : null));

        public void SetPushSettings(PushSettings settings, Action<PushSettings> done) =>
            _transport.Send("POST", OnlineRoutes.PushSettings(_game), OnlineJson.Write(settings), Token, (status, body) => done?.Invoke(status == 200 ? Parse<PushSettings>(body) : null));

        public void RegisterPushToken(PushTokenRequest request, Action<bool?> done) =>
            _transport.Send("POST", OnlineRoutes.PushToken(_game), OnlineJson.Write(request), Token, (status, body) =>
                done?.Invoke(status == 200 ? true : status == 422 ? false : (bool?)null));

        public void CheckIn(Action<AttendanceResponse> done) =>
            _transport.Send("POST", OnlineRoutes.Attendance(_game), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<AttendanceResponse>(body) : null));

        public void AttendanceStatus(Action<AttendanceResponse> done) =>
            _transport.Send("GET", OnlineRoutes.Attendance(_game), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<AttendanceResponse>(body) : null));

        public void RedeemCoupon(string code, Action<CouponResponse> done) =>
            _transport.Send("POST", OnlineRoutes.Coupon(_game), OnlineJson.Write(new CouponRequest { Code = code }), Token, (status, body) => done?.Invoke(status == 200 ? Parse<CouponResponse>(body) : null));

        public void GetTerritory(Action<TerritoryResponse> done) =>
            _transport.Send("GET", OnlineRoutes.Territory(_game), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<TerritoryResponse>(body) : null));

        public void GetFlagRecords(Action<FlagRecordResponse> done) =>
            _transport.Send("GET", OnlineRoutes.FlagRecords(_game), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<FlagRecordResponse>(body) : null));

        public void GetTerritoryAround(string at, long radiusM, Action<TerritoryResponse> done) =>
            _transport.Send("GET", OnlineRoutes.TerritoryAround(_game, at, radiusM), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<TerritoryResponse>(body) : null));

        public void CollectFlag(string regionId, Action<MailListResponse> done) =>
            _transport.Send("POST", OnlineRoutes.TerritoryCollect(_game), OnlineJson.Write(new CollectRequest { RegionId = regionId }), Token, (status, body) => done?.Invoke(status == 200 ? Parse<MailListResponse>(body) : null));

        public void CollectTerritory(Action<MailListResponse> done) =>
            _transport.Send("POST", OnlineRoutes.TerritoryCollect(_game), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<MailListResponse>(body) : null));

        /// <summary>200 = 등록, 422 = 거절(까닭). 그 밖은 null.</summary>
        public void RegisterDefense(DefenseRequest request, Action<DefenseResponse> done) =>
            _transport.Send("POST", OnlineRoutes.TerritoryDefense(_game), OnlineJson.Write(request), Token, (status, body) =>
                done?.Invoke(status == 200 || status == 422 ? Parse<DefenseResponse>(body) : null));

        /// <summary>200 = 꽂음, 422 = 못 꽂음(까닭 · 공성전 대상). 그 밖은 null.</summary>
        public void RecallFlag(RecallRequest request, Action<RecallResponse> done) =>
            _transport.Send("POST", OnlineRoutes.TerritoryRecall(_game), OnlineJson.Write(request), Token, (status, body) =>
                done?.Invoke(status == 200 || status == 422 ? Parse<RecallResponse>(body) : null));

        /// <summary>200 = 저장, 422 = 거절(까닭). 그 밖은 null.</summary>
        public void SetFlagBoard(FlagBoardRequest request, Action<PlantResponse> done) =>
            _transport.Send("POST", OnlineRoutes.TerritoryBoard(_game), OnlineJson.Write(request), Token, (status, body) =>
                done?.Invoke(status == 200 || status == 422 ? Parse<PlantResponse>(body) : null));

        /// <summary>200 = 놓은 깃발들. 마스터가 아니면 403 → null.</summary>
        public void DevSeedFlags(DevSeedRequest request, Action<TerritoryResponse> done) =>
            _transport.Send("POST", OnlineRoutes.TerritoryDevSeed(_game), OnlineJson.Write(request), Token, (status, body) =>
                done?.Invoke(status == 200 ? Parse<TerritoryResponse>(body) : null));

        /// <summary>200 = 준비 시작, 422 = 거절(까닭). 그 밖은 null.</summary>
        public void StartSiege(SiegeRequest request, Action<SiegeResponse> done) =>
            _transport.Send("POST", OnlineRoutes.TerritorySiege(_game), OnlineJson.Write(request), Token, (status, body) =>
                done?.Invoke(status == 200 || status == 422 ? Parse<SiegeResponse>(body) : null));

        public void CancelSiege(string flagKey, Action<bool?> done) =>
            _transport.Send("POST", OnlineRoutes.TerritorySiegeCancel(_game), OnlineJson.Write(new SiegeRequest { FlagKey = flagKey }), Token, (status, body) =>
                done?.Invoke(status == 200 ? true : status == 422 ? false : (bool?)null));

        public void PlantFlag(PlantRequest request, Action<PlantResponse> done) =>
            _transport.Send("POST", OnlineRoutes.TerritoryPlant(_game), OnlineJson.Write(request), Token, (status, body) =>
                done?.Invoke(status == 200 || status == 422 ? Parse<PlantResponse>(body) : null));

        public void GetAlliances(Action<AllianceListResponse> done) =>
            _transport.Send("GET", OnlineRoutes.Alliances(_game), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<AllianceListResponse>(body) : null));

        /// <summary>200 = 됨, 422 = 거절(까닭). 그 밖은 null.</summary>
        public void CreateAlliance(string name, Action<AllianceResponse> done) =>
            _transport.Send("POST", OnlineRoutes.Alliances(_game), OnlineJson.Write(new AllianceRequest { Name = name }), Token, (status, body) => done?.Invoke(AllianceParse(status, body)));

        public void JoinAlliance(string allianceId, Action<AllianceResponse> done) =>
            _transport.Send("POST", OnlineRoutes.AllianceJoin(_game, allianceId), null, Token, (status, body) => done?.Invoke(AllianceParse(status, body)));

        public void LeaveAlliance(Action<AllianceResponse> done) =>
            _transport.Send("POST", OnlineRoutes.AllianceLeave(_game), null, Token, (status, body) => done?.Invoke(AllianceParse(status, body)));

        public void ManageAlliance(AllianceManageRequest request, Action<AllianceResponse> done) =>
            _transport.Send("POST", OnlineRoutes.AllianceManage(_game), OnlineJson.Write(request), Token, (status, body) => done?.Invoke(AllianceParse(status, body)));

        private static AllianceResponse AllianceParse(int status, string body) => status == 200 || status == 422 ? Parse<AllianceResponse>(body) : null;

        public void GetProfile(Action<ProfileResponse> done) =>
            _transport.Send("GET", OnlineRoutes.Me, null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<ProfileResponse>(body) : null));

        /// <summary>200 = 정함, 422 = 거절(까닭). 그 밖은 null.</summary>
        public void SetNickname(string nickname, Action<NicknameResponse> done) =>
            _transport.Send("POST", OnlineRoutes.MyNickname, OnlineJson.Write(new NicknameRequest { Nickname = nickname }), Token, (status, body) =>
                done?.Invoke(status == 200 || status == 422 ? Parse<NicknameResponse>(body) : null));

        /// <summary>200 = 결과 (Ok · Reason). 그 밖은 null.</summary>
        public void CheckNickname(string nickname, Action<NicknameResponse> done) =>
            _transport.Send("GET", OnlineRoutes.NicknameCheck + "?name=" + Uri.EscapeDataString(nickname ?? ""), null, Token, (status, body) =>
                done?.Invoke(status == 200 ? Parse<NicknameResponse>(body) : null));

        public void LinkFirebase(string idToken, Action<LinkResponse> done) =>
            _transport.Send("POST", OnlineRoutes.LinkFirebase, OnlineJson.Write(new ExternalSignInRequest { IdToken = idToken }), Token, (status, body) =>
                done?.Invoke(status == 200 || status == 409 ? Parse<LinkResponse>(body) : null));

        /// <summary>로그아웃 (R-105): 이 기기에서 계정 토큰을 잊는다 (다음 게스트 로그인은 새 계정).</summary>
        public void Forget()
        {
            AccountId = null;
            Token = null;
        }

        public void DeleteAccount(Action<DeleteAccountResponse> done) =>
            _transport.Send("POST", OnlineRoutes.MyDelete, null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<DeleteAccountResponse>(body) : null));

        public void GetNames(IReadOnlyCollection<string> accountIds, Action<NamesResponse> done) =>
            _transport.Send("GET", OnlineRoutes.Names(accountIds), null, Token, (status, body) => done?.Invoke(status == 200 ? Parse<NamesResponse>(body) : null));

        private static T Parse<T>(string body) where T : class
        {
            if (string.IsNullOrEmpty(body)) return null;
            try { return OnlineJson.Read<T>(body); } catch (Exception) { return null; }
        }
    }
}
