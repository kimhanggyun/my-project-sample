using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Game.Online;
using Newtonsoft.Json;

namespace Game.Server
{
    /// <summary>
    /// 저장소 경계 (docs/impl/server.md 4.5): 공통 계정(플랫폼)과 게임별 데이터를 나눈다.
    /// 계정·토큰·"유저 × 게임" 가입 기록은 한 곳, 세이브는 (게임 코드, 계정)별로. 실제 서비스에서는 공통 DB + 게임별 DB(또는 스키마).
    /// 지금은 개발용 구현 (메모리 / 폴더).
    /// </summary>
    public interface IPlatformStore
    {
        SignInResponse CreateGuest();
        /// <summary>외부 로그인(제공자 + 사용자 id)으로: 처음이면 새 계정, 아니면 그 계정에 새 토큰.</summary>
        /// <param name="email">확인된 이메일 (있으면 계정에 남긴다, 마스터 확인용). 없으면 null.</param>
        SignInResponse SignInExternal(string provider, string subject, string email = null);
        /// <summary>계정에 남은 확인된 이메일 (외부 로그인만, 소문자). 없으면 null.</summary>
        string EmailOf(string accountId);
        /// <summary>토큰 → 계정 id (없으면 null).</summary>
        string AccountOf(string token);
        /// <summary>그 게임에 처음 들어오면 가입 기록을 남긴다. 처음이면 true.</summary>
        bool Join(string accountId, string gameCode, long nowUnixSeconds);
        /// <summary>계정이 가입한 게임 코드.</summary>
        IReadOnlyList<string> GamesOf(string accountId);

        /// <summary>닉네임 (공통 계정). 정하기: 규칙에 맞고 다른 계정과 겹치지 않을 때 (대소문자 무시). 내 이름을 그대로 다시 정하는 건 된다.</summary>
        NicknameResponse SetNickname(string accountId, string nickname);
        /// <summary>계정 등급 (H8, <see cref="AccountRoles"/>, 일반 = null). 설정 마스터는 여기 없고 MasterAccounts가 따로 본다.</summary>
        string RoleOf(string accountId);
        /// <summary>마지막 접속 시각 남기기 (관리자 페이지 표시용, /v1/me 때). 지난 기록이 <see cref="AccountActivity.TouchEverySeconds"/> 안이면 쓰지 않는다 (쓰기 줄이기).</summary>
        void Touch(string accountId, long nowUnixSeconds);
        /// <summary>등급 정하기 (null = 일반). 없는 계정이면 false.</summary>
        bool SetRole(string accountId, string role);
        /// <summary>관리자가 막은 기록 (R-201, 없으면 null). 기한이 지났는지는 <see cref="AccountBlock.Active"/>.</summary>
        AccountBlock BlockOf(string accountId);
        /// <summary>게임 요청의 문지기: 가입했는지 · 막혔는지를 계정 한 번 읽기로 (요청마다 부른다).</summary>
        (bool joined, AccountBlock block) GateOf(string accountId, string gameCode);
        /// <summary>막기 · 풀기 (null). 없는 계정이면 false.</summary>
        bool SetBlock(string accountId, AccountBlock block);
        /// <summary>미리 확인 (H7): SetNickname과 같은 규칙 · 같은 겹침 검사, 저장은 하지 않는다. accountId(없어도 됨)의 지금 이름은 겹침으로 치지 않는다.</summary>
        NicknameResponse CheckNickname(string accountId, string nickname);
        string NicknameOf(string accountId);
        Dictionary<string, string> NicknamesOf(IEnumerable<string> accountIds);

        // ---- 마스터 가짜 계정 (R-181) ----
        /// <summary>그 마스터가 만든 가짜 계정을 새로 (게스트처럼 새 계정 + 토큰, 주인 = 마스터).</summary>
        SignInResponse CreateAlt(string masterAccountId);
        /// <summary>가짜 계정이면 만든 마스터, 아니면 null.</summary>
        string AltOwnerOf(string accountId);
        /// <summary>그 마스터가 만든 가짜 계정 (만든 순서).</summary>
        List<string> AltsOf(string masterAccountId);
        /// <summary>있는 계정에 새 토큰 (가짜 계정으로 바꿔 타기, 권한은 부르는 쪽이 확인).</summary>
        SignInResponse IssueToken(string accountId);

        // ---- 구글 연동 (R-105) ----
        /// <summary>지금 계정에 외부 로그인을 붙인다. 그 외부 로그인이 이미 다른 계정 것이면 Taken (섞지 않음), 이 계정에 다른 외부 로그인이 있으면 AlreadyLinked.</summary>
        string LinkExternal(string accountId, string provider, string subject, string email = null);
        /// <summary>외부 로그인이 하나라도 붙어 있으면 true (게스트가 아님).</summary>
        bool IsLinked(string accountId);

        // ---- 계정 삭제 (R-102) ----
        /// <summary>삭제 요청 (이미 요청 중이면 그 시각 그대로). 영구 삭제 시각을 돌려준다.</summary>
        long RequestDeletion(string accountId, long nowUnixSeconds);
        /// <summary>삭제 요청 중이면 취소하고 true.</summary>
        bool CancelDeletion(string accountId);
        /// <summary>유예가 지난 계정을 모두 지운다 (토큰 · 외부 로그인 · 이메일 · 닉네임 · 가입 · 게임별 세이브 · 고용 등록 · 우편 · 고용 기록 · 영토 · 공유 녹화). 지운 수.</summary>
        int PurgeDeleted(long nowUnixSeconds);

        // ---- 버전 · 점검 안내 (R-118) ----
        /// <summary>관리자 페이지가 정한 값 (없으면 null = 서버 설정 그대로).</summary>
        ServerStatusResponse StatusOverride();
        /// <summary>null이면 지운다 (서버 설정으로 돌아감).</summary>
        void SetStatusOverride(ServerStatusResponse status);
    }

    public interface IGameStore
    {
        /// <summary>마지막 접속 시각 (연합원 소식 R-214, 모르면 0).</summary>
        long LastSeenOf(string accountId);
        CloudSave GetSave(string gameCode, string accountId);
        /// <summary>baseRevision이 지금 세이브와 같을 때만 저장. (성공, 저장 뒤 또는 지금 세이브).</summary>
        (bool ok, CloudSave current) PutSave(string gameCode, string accountId, long baseRevision, string json, long nowUnixSeconds);

        // ---- 고용 등록 (게임별, R-43) ----
        /// <summary>같은 등록자·종류·대상(SourceId)이 있으면 갱신(Id 유지, Version +1), 없으면 새로 (Version 1).</summary>
        HireListing UpsertListing(string gameCode, HireListing listing);
        HireListing GetListing(string gameCode, string listingId);
        /// <summary>kind가 null이면 전부. 등록 시각 순.</summary>
        List<HireListing> Listings(string gameCode, string kind);
        bool RemoveListing(string gameCode, string ownerAccountId, string listingId);
        /// <summary>등록의 이력에 결과를 더한다 (판은 그대로, R-44).</summary>
        void RecordHire(string gameCode, string listingId, Game.Flow.HireOutcome outcome, string stepId, long atUnixSeconds, int recentMax, string replayId = null);
        /// <summary>고용된 전투 녹화를 남긴다 (R-120): 볼 수 있는 계정(등록자들 · 고용한 사람). storeMax를 넘으면 오래된 것부터 지운다. id를 돌려준다.</summary>
        string AddHireReplay(string gameCode, string json, IEnumerable<string> viewers, long atUnixSeconds, int storeMax);
        /// <summary>녹화 JSON (없거나 볼 수 없는 계정이면 null).</summary>
        string HireReplayFor(string gameCode, string id, string accountId);
        /// <summary>고용한 계정의 고용 기록 (24시간 지난 것은 지워도 된다).</summary>
        List<Game.Flow.HireLogEntry> HireLog(string gameCode, string accountId, long nowUnixSeconds);
        void AddHireLog(string gameCode, string accountId, IEnumerable<Game.Flow.HireLogEntry> entries);

        // ---- 영토 (게임별, R-46) ----
        /// <summary>영토 주인 장부를 잠근 채 읽거나 고친다 (고친 뒤 저장). 우편을 보내도 된다.</summary>
        /// <param name="scope">이번에 필요한 깃발 · 지역 (db.md 4장). 규칙은 이 범위만 담긴 사전을 받는다 — 범위 밖은 보이지 않는다. 더하거나 바꾼 것은 쓰고, 범위에서 지운 것은 지운다.</param>
        T WithTerritory<T>(string gameCode, TerritoryScope scope, Func<Dictionary<string, TerritoryOwner>, T> use);
        /// <summary>
        /// 연합 장부를 잠근 채 읽거나 고친다 (고친 뒤 저장, R-49). 범위에 드는 연합만 사전에 담긴다 (db.md 8.1) — 더하거나 바꾼 것은 쓰고, 범위에서 지운 것은 지운다.
        /// </summary>
        T WithAlliances<T>(string gameCode, AllianceScope scope, Func<Dictionary<string, Alliance>, T> use);
        /// <summary>연합 전체를 읽기만 (목록 · 지도 · 관리자). 잠그지 않는다 — 고칠 때는 <see cref="WithAlliances"/>.</summary>
        Dictionary<string, Alliance> ReadAlliances(string gameCode);
        /// <summary>새 id (연합·우편 등).</summary>
        string NewKey(string prefix);

        // ---- 우편 (게임별) ----
        void AddMail(string gameCode, string accountId, Mail mail);
        List<Mail> MailOf(string gameCode, string accountId);
        /// <summary>우편을 지운다 (받음). 없으면 false.</summary>
        bool TakeMail(string gameCode, string accountId, string mailId);

        // ---- 출석 (게임별, R-112) ----
        /// <summary>계정의 출석 기록을 잠근 채 읽거나 고친다 (고친 뒤 저장, 없으면 새 기록). 우편을 보내도 된다.</summary>
        T WithAttendance<T>(string gameCode, string accountId, Func<Game.Flow.AttendanceRecord, T> use);

        // ---- 수비 · 깃발 기록 (게임별, R-217) ----
        /// <summary>계정의 장수마다 깃발 기록 (없으면 빈 것). 읽기만.</summary>
        FlagRecordBook FlagRecordsOf(string gameCode, string accountId);
        /// <summary>깃발 기록을 잠근 채 고친다 (고친 뒤 저장, 없으면 새 기록).</summary>
        void WithFlagRecords(string gameCode, string accountId, Action<FlagRecordBook> use);

        // ---- 쿠폰 (게임별, R-197) ----
        /// <summary>게임의 쿠폰 목록 + 그 계정이 쓴 코드 (accountId가 null이면 빈 기록 — 관리자가 목록만 고칠 때)를 한 번에 읽고 고친다.</summary>
        T WithCoupons<T>(string gameCode, string accountId, Func<Game.Flow.CouponBook, Game.Flow.CouponUse, T> use);

        // ---- 의심 기록 (게임별, R-199) ----
        /// <summary>계정의 의심 기록 (없으면 빈 것). 읽기만.</summary>
        Game.Flow.SuspicionRecord SuspicionOf(string gameCode, string accountId);
        /// <summary>계정의 의심 기록을 잠근 채 고친다 (고친 뒤 저장, 없으면 새 기록).</summary>
        T WithSuspicion<T>(string gameCode, string accountId, Func<Game.Flow.SuspicionRecord, T> use);
        /// <summary>관리자: sinceUnixSeconds 뒤에 일이 있은 계정, 최근 것 먼저, max개까지.</summary>
        List<(string accountId, Game.Flow.SuspicionRecord record)> Suspicions(string gameCode, long sinceUnixSeconds, int max);

        // ---- 푸시 (게임별, R-119) ----
        /// <summary>계정의 푸시 설정 · 토큰을 잠근 채 읽거나 고친다 (고친 뒤 저장, 없으면 새 것 = 모두 켬 · 토큰 없음).</summary>
        T WithPush<T>(string gameCode, string accountId, Func<PushProfile, T> use);

        // ---- 운영 켜고 끄기 (게임별, R-122) ----
        /// <summary>관리자가 정한 켜고 끄기 (없으면 빈 것 = 데이터 그대로).</summary>
        ContentToggles ContentOf(string gameCode);
        void SetContent(string gameCode, ContentToggles content);
        /// <summary>결제 검증 덮어쓰기 (R-124): null = 서버 설정 그대로, "off" · "fake". 서버 설정 Game:AllowAdminReceiptOverride가 false면 쓰이지 않는다.</summary>
        string ReceiptOverrideOf(string gameCode);
        void SetReceiptOverride(string gameCode, string value);

        // ---- 결제 기록 (게임별, R-116) ----
        /// <summary>반영한 거래 (없으면 null). 같은 거래를 다시 쓰지 못하게 · 복원 때 "이미 반영" 확인.</summary>
        Game.Flow.ReceiptRecord ReceiptOf(string gameCode, string transactionId);
        /// <summary>반영한 결제를 남긴다 (세이브 저장 뒤). 계정을 지워도 남긴다 (같은 거래를 다른 계정에서 다시 못 쓰게).</summary>
        void RecordReceipts(string gameCode, IEnumerable<Game.Flow.ReceiptRecord> records);
        /// <summary>
        /// 결제가 든 행동 묶음 저장 (backlog F, db.md 8.1 약한 곳 3): "아직 안 쓴 거래인지" 확인 · 세이브 저장 · 거래 기록을 **한 번에** (Firestore 트랜잭션 하나, 폴더는 잠금 하나).
        /// 거래 중 하나라도 이미 기록돼 있으면 아무것도 쓰지 않고 receiptTaken = true (서로 다른 계정이 같은 영수증을 같은 순간에 내도 하나만 통과).
        /// 판 번호가 다르면 PutSave와 같이 (false, 지금 세이브, false).
        /// </summary>
        (bool ok, CloudSave current, bool receiptTaken) PutSaveWithReceipts(string gameCode, string accountId, long baseRevision, string json, long nowUnixSeconds, IReadOnlyList<Game.Flow.ReceiptRecord> receipts);
        /// <summary>그 계정이 반영한 결제 (복원 · 관리용).</summary>
        List<Game.Flow.ReceiptRecord> ReceiptsOf(string gameCode, string accountId);
    }

    /// <summary>
    /// 서버 저장소 하나 (공통 + 게임별 + 관리자). 구현: 메모리 · 폴더(store.json) · Firestore (db.md, 설정 Game:Store).
    /// </summary>
    public interface IStore : IPlatformStore, IGameStore
    {
        /// <summary>folder · memory · firestore (관리자 서버 상태).</summary>
        string Kind { get; }
        /// <summary>관리자 페이지 (admin.md): 모든 계정 한 줄씩.</summary>
        List<AdminAccount> AdminAccounts();
    }

    /// <summary>계정 활동 기록 (관리자 표시용).</summary>
    public static class AccountActivity
    {
        /// <summary>마지막 접속 시각은 이만큼 지나야 다시 쓴다 (10분).</summary>
        public const long TouchEverySeconds = 600;
    }

    /// <summary>개발용 메모리 저장소 (공통 + 게임별을 한 객체에). 테스트·로컬 실행용.</summary>
    public class InMemoryStore : IStore
    {
        private readonly object _lock = new object();

        public virtual string Kind => "memory";

        /// <summary>옮기기 도구 (db.md 6장): 지금 내용 전체 (store.json과 같은 모양). 읽기만 할 것.</summary>
        public Snapshot Export() { lock (Fresh()) return Data; }

        public sealed class Snapshot
        {
            /// <summary>토큰 → 계정.</summary>
            public Dictionary<string, string> Tokens { get; set; } = new Dictionary<string, string>();
            /// <summary>"제공자:사용자 id" → 계정 id (외부 로그인).</summary>
            public Dictionary<string, string> External { get; set; } = new Dictionary<string, string>();
            /// <summary>계정 → (게임 코드 → 가입 시각).</summary>
            public Dictionary<string, Dictionary<string, long>> Memberships { get; set; } = new Dictionary<string, Dictionary<string, long>>();
            /// <summary>계정 → 확인된 이메일 (외부 로그인, 마스터 확인용).</summary>
            public Dictionary<string, string> Emails { get; set; } = new Dictionary<string, string>();
            /// <summary>계정 → 닉네임.</summary>
            public Dictionary<string, string> Nicknames { get; set; } = new Dictionary<string, string>();
            /// <summary>계정 → 삭제 요청 시각 (R-102).</summary>
            public Dictionary<string, long> Deletions { get; set; } = new Dictionary<string, long>();
            /// <summary>계정 → 등급 (H8, 일반은 적지 않음).</summary>
            public Dictionary<string, string> Roles { get; set; } = new Dictionary<string, string>();
            /// <summary>계정 → 관리자가 막은 기록 (R-201).</summary>
            public Dictionary<string, AccountBlock> Blocks { get; set; } = new Dictionary<string, AccountBlock>();
            /// <summary>가짜 계정 → 만든 마스터 (R-181).</summary>
            public Dictionary<string, string> AltOwners { get; set; } = new Dictionary<string, string>();
            /// <summary>게임 코드 → 결제 검증 덮어쓰기 (R-124, off · fake).</summary>
            public Dictionary<string, string> ReceiptOverride { get; set; } = new Dictionary<string, string>();
            /// <summary>계정 → 마지막 접속 시각 (/v1/me, 관리자 표시용).</summary>
            public Dictionary<string, long> LastSeen { get; set; } = new Dictionary<string, long>();
            /// <summary>게임 코드 → (계정 → 세이브).</summary>
            public Dictionary<string, Dictionary<string, CloudSave>> Saves { get; set; } = new Dictionary<string, Dictionary<string, CloudSave>>();
            /// <summary>게임 코드 → 고용 등록 목록.</summary>
            public Dictionary<string, List<HireListing>> Listings { get; set; } = new Dictionary<string, List<HireListing>>();
            /// <summary>게임 코드 → (계정 → 우편).</summary>
            public Dictionary<string, Dictionary<string, List<Mail>>> Mail { get; set; } = new Dictionary<string, Dictionary<string, List<Mail>>>();
            /// <summary>게임 코드 → (계정 → 고용 기록).</summary>
            public Dictionary<string, Dictionary<string, List<Game.Flow.HireLogEntry>>> HireLogs { get; set; } = new Dictionary<string, Dictionary<string, List<Game.Flow.HireLogEntry>>>();
            /// <summary>게임 코드 → (지역 → 주인).</summary>
            public Dictionary<string, Dictionary<string, TerritoryOwner>> Territory { get; set; } = new Dictionary<string, Dictionary<string, TerritoryOwner>>();
            /// <summary>게임 코드 → (연합 id → 연합).</summary>
            public Dictionary<string, Dictionary<string, Alliance>> Alliances { get; set; } = new Dictionary<string, Dictionary<string, Alliance>>();
            /// <summary>게임 코드 → 공유 녹화 (올린 순서).</summary>
            /// <summary>게임 코드 → (계정 → 출석 기록, R-112).</summary>
            public Dictionary<string, Dictionary<string, Game.Flow.AttendanceRecord>> Attendance { get; set; } = new Dictionary<string, Dictionary<string, Game.Flow.AttendanceRecord>>();
            /// <summary>게임 코드 → 쿠폰 목록 (R-197).</summary>
            public Dictionary<string, Game.Flow.CouponBook> Coupons { get; set; } = new Dictionary<string, Game.Flow.CouponBook>();
            /// <summary>게임 코드 → (계정 → 쓴 쿠폰 코드, R-197).</summary>
            public Dictionary<string, Dictionary<string, Game.Flow.CouponUse>> CouponUses { get; set; } = new Dictionary<string, Dictionary<string, Game.Flow.CouponUse>>();
            /// <summary>게임 코드 → (계정 → 의심 기록, R-199).</summary>
            public Dictionary<string, Dictionary<string, FlagRecordBook>> FlagRecords { get; set; } = new Dictionary<string, Dictionary<string, FlagRecordBook>>();
            public Dictionary<string, Dictionary<string, Game.Flow.SuspicionRecord>> Suspicions { get; set; } = new Dictionary<string, Dictionary<string, Game.Flow.SuspicionRecord>>();
            /// <summary>게임 코드 → 고용된 전투 녹화 (오래된 것 먼저, R-120).</summary>
            public Dictionary<string, List<HireReplayEntry>> HireReplays { get; set; } = new Dictionary<string, List<HireReplayEntry>>();
            /// <summary>게임 코드 → (계정 → 푸시 설정 · 토큰, R-119).</summary>
            public Dictionary<string, Dictionary<string, PushProfile>> Push { get; set; } = new Dictionary<string, Dictionary<string, PushProfile>>();
            /// <summary>게임 코드 → 운영 켜고 끄기 (R-122).</summary>
            public Dictionary<string, ContentToggles> Content { get; set; } = new Dictionary<string, ContentToggles>();
            /// <summary>관리자 페이지가 정한 버전 · 점검 안내 (R-118, null = 서버 설정).</summary>
            public ServerStatusResponse StatusOverride { get; set; }
            /// <summary>게임 코드 → (거래 id → 반영한 결제, R-116).</summary>
            public Dictionary<string, Dictionary<string, Game.Flow.ReceiptRecord>> Receipts { get; set; } = new Dictionary<string, Dictionary<string, Game.Flow.ReceiptRecord>>();
        }

        protected Snapshot Data = new Snapshot();

        public SignInResponse CreateGuest()
        {
            var r = new SignInResponse { AccountId = "acct-" + NewId(8), Token = NewId(24) };
            lock (Fresh())
            {
                Data.Tokens[r.Token] = r.AccountId;
                Data.Memberships[r.AccountId] = new Dictionary<string, long>();
                Persist();
            }
            return r;
        }

        public SignInResponse CreateAlt(string masterAccountId)
        {
            var r = new SignInResponse { AccountId = "acct-" + NewId(8), Token = NewId(24) };
            lock (Fresh())
            {
                Data.Tokens[r.Token] = r.AccountId;
                Data.Memberships[r.AccountId] = new Dictionary<string, long>();
                if (Data.AltOwners == null) Data.AltOwners = new Dictionary<string, string>(); // 예전 저장 파일
                Data.AltOwners[r.AccountId] = masterAccountId;
                Persist();
            }
            return r;
        }

        public string AltOwnerOf(string accountId)
        {
            lock (Fresh()) return accountId != null && Data.AltOwners != null && Data.AltOwners.TryGetValue(accountId, out var m) ? m : null;
        }

        public List<string> AltsOf(string masterAccountId)
        {
            var list = new List<string>();
            lock (Fresh())
                if (Data.AltOwners != null)
                    foreach (var kv in Data.AltOwners) if (kv.Value == masterAccountId) list.Add(kv.Key);
            return list;
        }

        public SignInResponse IssueToken(string accountId)
        {
            var r = new SignInResponse { AccountId = accountId, Token = NewId(24) };
            lock (Fresh())
            {
                Data.Tokens[r.Token] = accountId;
                Persist();
            }
            return r;
        }

        public SignInResponse SignInExternal(string provider, string subject, string email = null)
        {
            string key = provider + ":" + subject;
            lock (Fresh())
            {
                if (!Data.External.TryGetValue(key, out var accountId))
                {
                    accountId = "acct-" + NewId(8);
                    Data.External[key] = accountId;
                    Data.Memberships[accountId] = new Dictionary<string, long>();
                }
                if (Data.Emails == null) Data.Emails = new Dictionary<string, string>(); // 예전 저장 파일
                if (!string.IsNullOrEmpty(email)) Data.Emails[accountId] = email.Trim().ToLowerInvariant();
                var r = new SignInResponse { AccountId = accountId, Token = NewId(24) };
                Data.Tokens[r.Token] = accountId;
                Persist();
                return r;
            }
        }

        public string LinkExternal(string accountId, string provider, string subject, string email = null)
        {
            string key = provider + ":" + subject;
            lock (Fresh())
            {
                if (Data.External.TryGetValue(key, out var owner)) return owner == accountId ? LinkReasons.Ok : LinkReasons.Taken;
                foreach (var kv in Data.External)
                    if (kv.Value == accountId && kv.Key.StartsWith(provider + ":", StringComparison.Ordinal)) return LinkReasons.AlreadyLinked;
                Data.External[key] = accountId;
                if (Data.Emails == null) Data.Emails = new Dictionary<string, string>();
                if (!string.IsNullOrEmpty(email)) Data.Emails[accountId] = email.Trim().ToLowerInvariant();
                Persist();
                return LinkReasons.Ok;
            }
        }

        public bool IsLinked(string accountId)
        {
            lock (Fresh())
            {
                foreach (var v in Data.External.Values) if (v == accountId) return true;
                return false;
            }
        }

        public long RequestDeletion(string accountId, long nowUnixSeconds)
        {
            lock (Fresh())
            {
                if (Data.Deletions == null) Data.Deletions = new Dictionary<string, long>();
                if (!Data.Deletions.TryGetValue(accountId, out var at)) { Data.Deletions[accountId] = at = nowUnixSeconds; Persist(); }
                return at + AccountDeletion.GraceSeconds;
            }
        }

        public ContentToggles ContentOf(string gameCode)
        {
            lock (Fresh())
                return Data.Content != null && Data.Content.TryGetValue(gameCode ?? "", out var c) && c != null
                    ? OnlineJson.Read<ContentToggles>(OnlineJson.Write(c)) : new ContentToggles();
        }

        public string ReceiptOverrideOf(string gameCode)
        {
            lock (Fresh()) return Data.ReceiptOverride != null && Data.ReceiptOverride.TryGetValue(gameCode ?? "", out var v) ? v : null;
        }

        public void SetReceiptOverride(string gameCode, string value)
        {
            lock (Fresh())
            {
                if (Data.ReceiptOverride == null) Data.ReceiptOverride = new Dictionary<string, string>(); // 예전 저장 파일
                if (value == null) Data.ReceiptOverride.Remove(gameCode); else Data.ReceiptOverride[gameCode] = value;
                Persist();
            }
        }

        public void SetContent(string gameCode, ContentToggles content)
        {
            lock (Fresh())
            {
                if (Data.Content == null) Data.Content = new Dictionary<string, ContentToggles>(); // 예전 저장 파일
                if (content == null || content.Items == null || content.Items.Count == 0) Data.Content.Remove(gameCode);
                else Data.Content[gameCode] = OnlineJson.Read<ContentToggles>(OnlineJson.Write(content));
                Persist();
            }
        }

        public ServerStatusResponse StatusOverride()
        {
            lock (Fresh()) return Data.StatusOverride == null ? null : OnlineJson.Read<ServerStatusResponse>(OnlineJson.Write(Data.StatusOverride));
        }

        public void SetStatusOverride(ServerStatusResponse status)
        {
            lock (Fresh())
            {
                Data.StatusOverride = status;
                Persist();
            }
        }

        public bool CancelDeletion(string accountId)
        {
            lock (Fresh())
            {
                if (Data.Deletions == null || accountId == null || !Data.Deletions.Remove(accountId)) return false;
                Persist();
                return true;
            }
        }

        public int PurgeDeleted(long nowUnixSeconds)
        {
            lock (Fresh())
            {
                if (Data.Deletions == null || Data.Deletions.Count == 0) return 0;
                var gone = new HashSet<string>();
                foreach (var kv in Data.Deletions) if (nowUnixSeconds >= kv.Value + AccountDeletion.GraceSeconds) gone.Add(kv.Key);
                if (gone.Count == 0) return 0;
                Drop(Data.Tokens, (k, v) => gone.Contains(v));
                Drop(Data.External, (k, v) => gone.Contains(v));
                Drop(Data.Emails, (k, v) => gone.Contains(k));
                Drop(Data.AltOwners, (k, v) => gone.Contains(k));
                Drop(Data.Nicknames, (k, v) => gone.Contains(k));
                Drop(Data.Memberships, (k, v) => gone.Contains(k));
                Drop(Data.Deletions, (k, v) => gone.Contains(k));
                if (Data.Roles != null) Drop(Data.Roles, (k, v) => gone.Contains(k));
                if (Data.LastSeen != null) Drop(Data.LastSeen, (k, v) => gone.Contains(k));
                if (Data.Blocks != null) Drop(Data.Blocks, (k, v) => gone.Contains(k));
                foreach (var g in Data.Saves.Values) Drop(g, (k, v) => gone.Contains(k));
                foreach (var g in Data.Mail.Values) Drop(g, (k, v) => gone.Contains(k));
                foreach (var g in Data.HireLogs.Values) Drop(g, (k, v) => gone.Contains(k));
                if (Data.Attendance != null) foreach (var g in Data.Attendance.Values) Drop(g, (k, v) => gone.Contains(k));
                if (Data.FlagRecords != null) foreach (var g in Data.FlagRecords.Values) Drop(g, (k, v) => gone.Contains(k));
                if (Data.CouponUses != null) foreach (var g in Data.CouponUses.Values) Drop(g, (k, v) => gone.Contains(k));
                if (Data.Suspicions != null) foreach (var g in Data.Suspicions.Values) Drop(g, (k, v) => gone.Contains(k));
                if (Data.Push != null) foreach (var g in Data.Push.Values) Drop(g, (k, v) => gone.Contains(k));
                if (Data.HireReplays != null) foreach (var l in Data.HireReplays.Values) { foreach (var e in l) e.Viewers.RemoveAll(gone.Contains); l.RemoveAll(e => e.Viewers.Count == 0); }
                foreach (var g in Data.Territory.Values) Drop(g, (k, v) => v != null && gone.Contains(v.OwnerAccountId));
                // 연합에서도 뺀다: 예전에는 지운 계정이 구성원 · 대표 · 신청 목록에 남았다 (2026-12-06 검토 7-17)
                if (Data.Alliances != null) foreach (var g in Data.Alliances.Values) foreach (var a in gone) Game.Flow.AllianceBook.Purge(g, a);
                foreach (var l in Data.Listings.Values) l.RemoveAll(x => gone.Contains(x.OwnerAccountId));
                Persist();
                return gone.Count;
            }
        }

        private static void Drop<V>(Dictionary<string, V> d, Func<string, V, bool> hit)
        {
            if (d == null) return;
            var keys = new List<string>();
            foreach (var kv in d) if (hit(kv.Key, kv.Value)) keys.Add(kv.Key);
            foreach (var k in keys) d.Remove(k);
        }

        public string AccountOf(string token)
        {
            if (token == null) return null;
            lock (Fresh()) return Data.Tokens.TryGetValue(token, out var id) ? id : null;
        }

        public bool Join(string accountId, string gameCode, long nowUnixSeconds)
        {
            lock (Fresh())
            {
                if (!Data.Memberships.TryGetValue(accountId, out var games)) Data.Memberships[accountId] = games = new Dictionary<string, long>();
                if (games.ContainsKey(gameCode)) return false;
                games[gameCode] = nowUnixSeconds;
                Persist();
                return true;
            }
        }

        public IReadOnlyList<string> GamesOf(string accountId)
        {
            lock (Fresh())
            {
                var list = new List<string>();
                if (Data.Memberships.TryGetValue(accountId, out var games)) list.AddRange(games.Keys);
                list.Sort(StringComparer.Ordinal);
                return list;
            }
        }

        public NicknameResponse SetNickname(string accountId, string nickname)
        {
            var n = NicknameRules.Normalize(nickname);
            if (n == null) return new NicknameResponse { Ok = false, Reason = NicknameRules.BadName };
            lock (Fresh())
            {
                if (Data.Nicknames == null) Data.Nicknames = new Dictionary<string, string>();
                foreach (var kv in Data.Nicknames)
                    if (kv.Key != accountId && string.Equals(kv.Value, n, StringComparison.OrdinalIgnoreCase)) return new NicknameResponse { Ok = false, Reason = NicknameRules.Taken };
                Data.Nicknames[accountId] = n;
                Persist();
                return new NicknameResponse { Ok = true, Reason = NicknameRules.Ok, Nickname = n };
            }
        }

        public string EmailOf(string accountId)
        {
            lock (Fresh()) return Data.Emails != null && accountId != null && Data.Emails.TryGetValue(accountId, out var e) ? e : null;
        }

        public long LastSeenOf(string accountId)
        {
            lock (Fresh()) return Data.LastSeen != null && accountId != null && Data.LastSeen.TryGetValue(accountId, out var t) ? t : 0;
        }

        public void Touch(string accountId, long nowUnixSeconds)
        {
            if (accountId == null) return;
            lock (Fresh())
            {
                if (!Data.Memberships.ContainsKey(accountId)) return;
                if (Data.LastSeen == null) Data.LastSeen = new Dictionary<string, long>();
                if (Data.LastSeen.TryGetValue(accountId, out var last) && nowUnixSeconds - last < AccountActivity.TouchEverySeconds) return;
                Data.LastSeen[accountId] = nowUnixSeconds;
                Persist();
            }
        }

        public string RoleOf(string accountId)
        {
            lock (Fresh()) return Data.Roles != null && accountId != null && Data.Roles.TryGetValue(accountId, out var r) ? r : null;
        }

        public AccountBlock BlockOf(string accountId)
        {
            lock (Fresh())
                return Data.Blocks != null && accountId != null && Data.Blocks.TryGetValue(accountId, out var b) && b != null
                    ? new AccountBlock { UntilUnixSeconds = b.UntilUnixSeconds, AtUnixSeconds = b.AtUnixSeconds, Note = b.Note } : null;
        }

        public (bool joined, AccountBlock block) GateOf(string accountId, string gameCode)
        {
            lock (Fresh()) return (accountId != null && Data.Memberships.TryGetValue(accountId, out var games) && games.ContainsKey(gameCode), BlockOf(accountId));
        }

        public bool SetBlock(string accountId, AccountBlock block)
        {
            if (accountId == null) return false;
            lock (Fresh())
            {
                if (!Data.Memberships.ContainsKey(accountId)) return false;
                if (Data.Blocks == null) Data.Blocks = new Dictionary<string, AccountBlock>(); // 예전 저장 파일
                if (block == null) Data.Blocks.Remove(accountId); else Data.Blocks[accountId] = block;
                Persist();
                return true;
            }
        }

        public bool SetRole(string accountId, string role)
        {
            if (accountId == null || !AccountRoles.IsValid(role)) return false;
            lock (Fresh())
            {
                if (!Data.Memberships.ContainsKey(accountId)) return false;
                if (Data.Roles == null) Data.Roles = new Dictionary<string, string>();
                if (role == null) Data.Roles.Remove(accountId); else Data.Roles[accountId] = role;
                Persist();
                return true;
            }
        }

        public NicknameResponse CheckNickname(string accountId, string nickname)
        {
            var n = NicknameRules.Normalize(nickname);
            if (n == null) return new NicknameResponse { Ok = false, Reason = NicknameRules.BadName };
            lock (Fresh())
                if (Data.Nicknames != null)
                    foreach (var kv in Data.Nicknames)
                        if (kv.Key != accountId && string.Equals(kv.Value, n, StringComparison.OrdinalIgnoreCase)) return new NicknameResponse { Ok = false, Reason = NicknameRules.Taken, Nickname = n };
            return new NicknameResponse { Ok = true, Reason = NicknameRules.Ok, Nickname = n };
        }

        public string NicknameOf(string accountId)
        {
            lock (Fresh()) return Data.Nicknames != null && accountId != null && Data.Nicknames.TryGetValue(accountId, out var n) ? n : null;
        }

        public Dictionary<string, string> NicknamesOf(IEnumerable<string> accountIds)
        {
            var r = new Dictionary<string, string>();
            lock (Fresh())
                foreach (var id in accountIds)
                    if (id != null && Data.Nicknames != null && Data.Nicknames.TryGetValue(id, out var n)) r[id] = n;
            return r;
        }

        public CloudSave GetSave(string gameCode, string accountId)
        {
            lock (Fresh()) return Data.Saves.TryGetValue(gameCode, out var g) && g.TryGetValue(accountId, out var s) ? Copy(s) : null;
        }

        public (bool ok, CloudSave current) PutSave(string gameCode, string accountId, long baseRevision, string json, long nowUnixSeconds)
        {
            lock (Fresh())
            {
                if (!Data.Saves.TryGetValue(gameCode, out var g)) Data.Saves[gameCode] = g = new Dictionary<string, CloudSave>();
                g.TryGetValue(accountId, out var cur);
                long rev = cur?.Revision ?? 0;
                if (rev != baseRevision) return (false, cur == null ? null : Copy(cur));
                var next = new CloudSave { Revision = rev + 1, Json = json, SavedAtUnixSeconds = nowUnixSeconds };
                g[accountId] = next;
                Persist();
                return (true, Copy(next));
            }
        }

        private List<HireListing> ListingsOf(string gameCode)
        {
            if (Data.Listings == null) Data.Listings = new Dictionary<string, List<HireListing>>();
            if (!Data.Listings.TryGetValue(gameCode, out var list)) Data.Listings[gameCode] = list = new List<HireListing>();
            return list;
        }

        private List<Mail> Box(string gameCode, string accountId)
        {
            if (Data.Mail == null) Data.Mail = new Dictionary<string, Dictionary<string, List<Mail>>>();
            if (!Data.Mail.TryGetValue(gameCode, out var g)) Data.Mail[gameCode] = g = new Dictionary<string, List<Mail>>();
            if (!g.TryGetValue(accountId, out var box)) g[accountId] = box = new List<Mail>();
            return box;
        }

        public HireListing UpsertListing(string gameCode, HireListing listing)
        {
            lock (Fresh())
            {
                var list = ListingsOf(gameCode);
                var old = list.Find(l => l.OwnerAccountId == listing.OwnerAccountId && l.Kind == listing.Kind && l.SourceId == listing.SourceId);
                var next = Copy(listing);
                if (old != null) { next.Id = old.Id; next.Version = old.Version + 1; list[list.IndexOf(old)] = next; }
                else { next.Id = "h-" + NewId(6); next.Version = 1; list.Add(next); }
                Persist();
                return Copy(next);
            }
        }

        public HireListing GetListing(string gameCode, string listingId)
        {
            lock (Fresh()) { var l = ListingsOf(gameCode).Find(x => x.Id == listingId); return l == null ? null : Copy(l); }
        }

        public List<HireListing> Listings(string gameCode, string kind)
        {
            lock (Fresh()) return ListingsOf(gameCode).FindAll(l => kind == null || l.Kind == kind).ConvertAll(Copy);
        }

        public bool RemoveListing(string gameCode, string ownerAccountId, string listingId)
        {
            lock (Fresh())
            {
                int n = ListingsOf(gameCode).RemoveAll(l => l.Id == listingId && l.OwnerAccountId == ownerAccountId);
                if (n > 0) Persist();
                return n > 0;
            }
        }

        public string AddHireReplay(string gameCode, string json, IEnumerable<string> viewers, long atUnixSeconds, int storeMax)
        {
            lock (Fresh())
            {
                if (Data.HireReplays == null) Data.HireReplays = new Dictionary<string, List<HireReplayEntry>>(); // 예전 저장 파일
                if (!Data.HireReplays.TryGetValue(gameCode, out var list)) Data.HireReplays[gameCode] = list = new List<HireReplayEntry>();
                var e = new HireReplayEntry { Id = "hr-" + NewId(8), Json = json, Viewers = new List<string>(viewers), AtUnixSeconds = atUnixSeconds };
                list.Add(e);
                if (storeMax > 0 && list.Count > storeMax) list.RemoveRange(0, list.Count - storeMax);
                Persist();
                return e.Id;
            }
        }

        public string HireReplayFor(string gameCode, string id, string accountId)
        {
            lock (Fresh())
            {
                if (Data.HireReplays == null || !Data.HireReplays.TryGetValue(gameCode, out var list)) return null;
                var e = list.Find(x => x.Id == id);
                return e != null && e.Viewers.Contains(accountId) ? e.Json : null;
            }
        }

        public void RecordHire(string gameCode, string listingId, Game.Flow.HireOutcome outcome, string stepId, long atUnixSeconds, int recentMax, string replayId = null)
        {
            lock (Fresh())
            {
                var l = ListingsOf(gameCode).Find(x => x.Id == listingId);
                if (l == null) return; // 그사이 해제됨
                Game.Flow.HireBook.Record(l, outcome, stepId, atUnixSeconds, recentMax, replayId);
                Persist();
            }
        }

        private List<Game.Flow.HireLogEntry> LogOf(string gameCode, string accountId)
        {
            if (Data.HireLogs == null) Data.HireLogs = new Dictionary<string, Dictionary<string, List<Game.Flow.HireLogEntry>>>();
            if (!Data.HireLogs.TryGetValue(gameCode, out var g)) Data.HireLogs[gameCode] = g = new Dictionary<string, List<Game.Flow.HireLogEntry>>();
            if (!g.TryGetValue(accountId, out var log)) g[accountId] = log = new List<Game.Flow.HireLogEntry>();
            return log;
        }

        public List<Game.Flow.HireLogEntry> HireLog(string gameCode, string accountId, long nowUnixSeconds)
        {
            lock (Fresh())
            {
                var log = LogOf(gameCode, accountId);
                log.RemoveAll(e => nowUnixSeconds - e.AtUnixSeconds >= Game.Flow.HireBook.DaySeconds);
                return log.ConvertAll(e => new Game.Flow.HireLogEntry { ListingId = e.ListingId, AtUnixSeconds = e.AtUnixSeconds });
            }
        }

        public void AddHireLog(string gameCode, string accountId, IEnumerable<Game.Flow.HireLogEntry> entries)
        {
            lock (Fresh())
            {
                LogOf(gameCode, accountId).AddRange(entries);
                Persist();
            }
        }

        private Dictionary<string, TerritoryOwner> OwnersOf(string gameCode)
        {
            if (Data.Territory == null) Data.Territory = new Dictionary<string, Dictionary<string, TerritoryOwner>>();
            if (!Data.Territory.TryGetValue(gameCode, out var g)) Data.Territory[gameCode] = g = new Dictionary<string, TerritoryOwner>();
            return g;
        }

        private Dictionary<string, Alliance> AlliancesOf(string gameCode)
        {
            if (Data.Alliances == null) Data.Alliances = new Dictionary<string, Dictionary<string, Alliance>>();
            if (!Data.Alliances.TryGetValue(gameCode, out var g)) Data.Alliances[gameCode] = g = new Dictionary<string, Alliance>();
            return g;
        }

        public T WithAlliances<T>(string gameCode, AllianceScope scope, Func<Dictionary<string, Alliance>, T> use)
        {
            lock (Fresh())
            {
                var full = AlliancesOf(gameCode);
                var part = new Dictionary<string, Alliance>();
                foreach (var kv in full) if (scope.Matches(kv.Key, kv.Value)) part[kv.Key] = kv.Value;
                var loaded = new List<string>(part.Keys);
                var r = use(part);
                foreach (var k in loaded) if (!part.ContainsKey(k)) full.Remove(k);
                foreach (var kv in part) full[kv.Key] = kv.Value;
                Persist();
                return r;
            }
        }

        public Dictionary<string, Alliance> ReadAlliances(string gameCode)
        {
            lock (Fresh())
            {
                var copy = new Dictionary<string, Alliance>();
                foreach (var kv in AlliancesOf(gameCode)) copy[kv.Key] = OnlineJson.Read<Alliance>(OnlineJson.Write(kv.Value));
                return copy;
            }
        }

        public string NewKey(string prefix) => prefix + NewId(6);

        private Dictionary<string, Game.Flow.ReceiptRecord> ReceiptBook(string gameCode)
        {
            if (Data.Receipts == null) Data.Receipts = new Dictionary<string, Dictionary<string, Game.Flow.ReceiptRecord>>(); // 예전 저장 파일
            if (!Data.Receipts.TryGetValue(gameCode, out var g)) Data.Receipts[gameCode] = g = new Dictionary<string, Game.Flow.ReceiptRecord>();
            return g;
        }

        public T WithPush<T>(string gameCode, string accountId, Func<PushProfile, T> use)
        {
            lock (Fresh())
            {
                if (Data.Push == null) Data.Push = new Dictionary<string, Dictionary<string, PushProfile>>(); // 예전 저장 파일
                if (!Data.Push.TryGetValue(gameCode, out var g)) Data.Push[gameCode] = g = new Dictionary<string, PushProfile>();
                if (!g.TryGetValue(accountId ?? "", out var p)) g[accountId ?? ""] = p = new PushProfile();
                if (p.Settings == null) p.Settings = new PushSettings();
                if (p.Tokens == null) p.Tokens = new List<PushTokenEntry>();
                var r = use(p);
                Persist();
                return r;
            }
        }

        public (bool ok, CloudSave current, bool receiptTaken) PutSaveWithReceipts(string gameCode, string accountId, long baseRevision, string json, long nowUnixSeconds, IReadOnlyList<Game.Flow.ReceiptRecord> receipts)
        {
            lock (Fresh())
            {
                var book = ReceiptBook(gameCode);
                foreach (var r in receipts)
                    if (r?.TransactionId != null && book.ContainsKey(r.TransactionId))
                        return (false, GetSave(gameCode, accountId), true);
                var (ok, current) = PutSave(gameCode, accountId, baseRevision, json, nowUnixSeconds);
                if (!ok) return (false, current, false);
                RecordReceipts(gameCode, receipts);
                return (true, current, false);
            }
        }

        public Game.Flow.ReceiptRecord ReceiptOf(string gameCode, string transactionId)
        {
            if (transactionId == null) return null;
            lock (Fresh()) return ReceiptBook(gameCode).TryGetValue(transactionId, out var r) ? r : null;
        }

        public void RecordReceipts(string gameCode, IEnumerable<Game.Flow.ReceiptRecord> records)
        {
            lock (Fresh())
            {
                var book = ReceiptBook(gameCode);
                bool any = false;
                foreach (var r in records) if (r?.TransactionId != null) { book[r.TransactionId] = r; any = true; }
                if (any) Persist();
            }
        }

        public List<Game.Flow.ReceiptRecord> ReceiptsOf(string gameCode, string accountId)
        {
            lock (Fresh())
            {
                var list = new List<Game.Flow.ReceiptRecord>();
                foreach (var r in ReceiptBook(gameCode).Values) if (r.AccountId == accountId) list.Add(r);
                list.Sort((x, y) => x.AtUnixSeconds.CompareTo(y.AtUnixSeconds));
                return list;
            }
        }

        public T WithCoupons<T>(string gameCode, string accountId, Func<Game.Flow.CouponBook, Game.Flow.CouponUse, T> use)
        {
            lock (Fresh())
            {
                if (Data.Coupons == null) Data.Coupons = new Dictionary<string, Game.Flow.CouponBook>(); // 예전 저장 파일
                if (Data.CouponUses == null) Data.CouponUses = new Dictionary<string, Dictionary<string, Game.Flow.CouponUse>>();
                if (!Data.Coupons.TryGetValue(gameCode, out var book) || book == null) Data.Coupons[gameCode] = book = new Game.Flow.CouponBook();
                var mine = new Game.Flow.CouponUse();
                if (accountId != null)
                {
                    if (!Data.CouponUses.TryGetValue(gameCode, out var g)) Data.CouponUses[gameCode] = g = new Dictionary<string, Game.Flow.CouponUse>();
                    if (!g.TryGetValue(accountId, out mine) || mine == null) g[accountId] = mine = new Game.Flow.CouponUse();
                }
                var r = use(book, mine);
                Persist();
                return r;
            }
        }

        public FlagRecordBook FlagRecordsOf(string gameCode, string accountId)
        {
            lock (Fresh())
                return Data.FlagRecords != null && Data.FlagRecords.TryGetValue(gameCode, out var g) && g.TryGetValue(accountId, out var b) && b != null
                    ? OnlineJson.Read<FlagRecordBook>(OnlineJson.Write(b)) : new FlagRecordBook();
        }

        public void WithFlagRecords(string gameCode, string accountId, Action<FlagRecordBook> use)
        {
            lock (Fresh())
            {
                if (Data.FlagRecords == null) Data.FlagRecords = new Dictionary<string, Dictionary<string, FlagRecordBook>>(); // 예전 저장 파일
                if (!Data.FlagRecords.TryGetValue(gameCode, out var g)) Data.FlagRecords[gameCode] = g = new Dictionary<string, FlagRecordBook>();
                if (!g.TryGetValue(accountId, out var b) || b == null) g[accountId] = b = new FlagRecordBook();
                use(b);
                Persist();
            }
        }

        public Game.Flow.SuspicionRecord SuspicionOf(string gameCode, string accountId)
        {
            lock (Fresh())
                return Data.Suspicions != null && Data.Suspicions.TryGetValue(gameCode, out var g) && g.TryGetValue(accountId, out var rec) && rec != null
                    ? OnlineJson.Read<Game.Flow.SuspicionRecord>(OnlineJson.Write(rec)) : new Game.Flow.SuspicionRecord();
        }

        public T WithSuspicion<T>(string gameCode, string accountId, Func<Game.Flow.SuspicionRecord, T> use)
        {
            lock (Fresh())
            {
                if (Data.Suspicions == null) Data.Suspicions = new Dictionary<string, Dictionary<string, Game.Flow.SuspicionRecord>>(); // 예전 저장 파일
                if (!Data.Suspicions.TryGetValue(gameCode, out var g)) Data.Suspicions[gameCode] = g = new Dictionary<string, Game.Flow.SuspicionRecord>();
                if (!g.TryGetValue(accountId, out var rec) || rec == null) g[accountId] = rec = new Game.Flow.SuspicionRecord();
                var r = use(rec);
                Persist();
                return r;
            }
        }

        public List<(string accountId, Game.Flow.SuspicionRecord record)> Suspicions(string gameCode, long sinceUnixSeconds, int max)
        {
            lock (Fresh())
            {
                var list = new List<(string accountId, Game.Flow.SuspicionRecord record)>();
                if (Data.Suspicions == null || !Data.Suspicions.TryGetValue(gameCode, out var g)) return list;
                foreach (var kv in g)
                    if (kv.Value != null && kv.Value.LastAtUnixSeconds > sinceUnixSeconds) list.Add((kv.Key, OnlineJson.Read<Game.Flow.SuspicionRecord>(OnlineJson.Write(kv.Value))));
                list.Sort((a, b) => a.record.LastAtUnixSeconds != b.record.LastAtUnixSeconds ? b.record.LastAtUnixSeconds.CompareTo(a.record.LastAtUnixSeconds) : string.CompareOrdinal(a.accountId, b.accountId));
                if (list.Count > max) list.RemoveRange(max, list.Count - max);
                return list;
            }
        }

        public T WithAttendance<T>(string gameCode, string accountId, Func<Game.Flow.AttendanceRecord, T> use)
        {
            lock (Fresh())
            {
                if (Data.Attendance == null) Data.Attendance = new Dictionary<string, Dictionary<string, Game.Flow.AttendanceRecord>>(); // 예전 저장 파일
                if (!Data.Attendance.TryGetValue(gameCode, out var g)) Data.Attendance[gameCode] = g = new Dictionary<string, Game.Flow.AttendanceRecord>();
                if (!g.TryGetValue(accountId, out var rec)) g[accountId] = rec = new Game.Flow.AttendanceRecord();
                var r = use(rec);
                Persist();
                return r;
            }
        }

        public T WithTerritory<T>(string gameCode, TerritoryScope scope, Func<Dictionary<string, TerritoryOwner>, T> use)
        {
            lock (Fresh())
            {
                var full = OwnersOf(gameCode);
                var part = new Dictionary<string, TerritoryOwner>();
                foreach (var kv in full) if (scope.Matches(kv.Key, kv.Value)) part[kv.Key] = kv.Value;
                var loaded = new List<string>(part.Keys);
                var r = use(part);
                foreach (var k in loaded) if (!part.ContainsKey(k)) full.Remove(k); // 범위 안에서 지운 것
                foreach (var kv in part) full[kv.Key] = kv.Value;                   // 고치거나 새로 더한 것
                Persist();
                return r;
            }
        }

        /// <summary>고용된 전투 녹화 하나 (R-120).</summary>
        public sealed class HireReplayEntry
        {
            public string Id { get; set; }
            public string Json { get; set; }
            public List<string> Viewers { get; set; } = new List<string>();
            public long AtUnixSeconds { get; set; }
        }







        public void AddMail(string gameCode, string accountId, Mail mail)
        {
            lock (Fresh())
            {
                var m = Copy(mail);
                m.Id = "m-" + NewId(6);
                Box(gameCode, accountId).Add(m);
                Persist();
            }
        }

        /// <summary>관리자 페이지 (admin.md): 모든 계정 한 줄씩 (닉네임 · 확인된 이메일 · 구글 연동 · 가입한 게임 · 삭제 요청 시각).</summary>
        public List<AdminAccount> AdminAccounts()
        {
            lock (Fresh())
            {
                var linked = new HashSet<string>(Data.External.Values, StringComparer.Ordinal);
                var list = new List<AdminAccount>();
                foreach (var kv in Data.Memberships)
                    list.Add(new AdminAccount
                    {
                        AccountId = kv.Key,
                        Nickname = Data.Nicknames != null && Data.Nicknames.TryGetValue(kv.Key, out var n) ? n : null,
                        Email = Data.Emails != null && Data.Emails.TryGetValue(kv.Key, out var e) ? e : null,
                        Linked = linked.Contains(kv.Key),
                        Games = new Dictionary<string, long>(kv.Value),
                        DeletionRequestedAtUnixSeconds = Data.Deletions != null && Data.Deletions.TryGetValue(kv.Key, out var d) ? d : 0,
                        Role = Data.Roles != null && Data.Roles.TryGetValue(kv.Key, out var role) ? role : null,
                        LastSeenAtUnixSeconds = Data.LastSeen != null && Data.LastSeen.TryGetValue(kv.Key, out var seen) ? seen : 0,
                        BlockedUntilUnixSeconds = Data.Blocks != null && Data.Blocks.TryGetValue(kv.Key, out var block) && block != null ? block.UntilUnixSeconds : 0,
                    });
                list.Sort((a, b) => string.CompareOrdinal(a.AccountId, b.AccountId));
                return list;
            }
        }

        public List<Mail> MailOf(string gameCode, string accountId)
        {
            lock (Fresh()) return Box(gameCode, accountId).ConvertAll(Copy);
        }

        public bool TakeMail(string gameCode, string accountId, string mailId)
        {
            lock (Fresh())
            {
                int n = Box(gameCode, accountId).RemoveAll(m => m.Id == mailId);
                if (n > 0) Persist();
                return n > 0;
            }
        }

        private static HireListing Copy(HireListing l) => OnlineJson.Read<HireListing>(OnlineJson.Write(l));
        private static Mail Copy(Mail m) => OnlineJson.Read<Mail>(OnlineJson.Write(m));

        /// <summary>바뀐 뒤 (잠금 안에서) 부른다. 폴더 저장소가 디스크에 쓴다.</summary>
        protected virtual void Persist() { }

        /// <summary>
        /// 저장소를 쓰기 전에 (잠금 안에서) 부른다. 폴더 저장소는 다른 서버(배포가 바뀌는 동안의 옛 · 새 판)가 파일을 바꿨으면 다시 읽는다.
        /// </summary>
        protected virtual void Sync() { }

        /// <summary>잠금 + 최신으로: <c>lock (Fresh())</c>.</summary>
        private object Fresh()
        {
            lock (_lock) Sync();
            return _lock;
        }

        private static CloudSave Copy(CloudSave s) => new CloudSave { Revision = s.Revision, Json = s.Json, SavedAtUnixSeconds = s.SavedAtUnixSeconds };

        private static string NewId(int bytes)
        {
            var b = new byte[bytes];
            RandomNumberGenerator.Fill(b);
            return Convert.ToHexString(b).ToLowerInvariant();
        }
    }

    /// <summary>
    /// 개발용 폴더 저장소: 바뀔 때마다 store.json으로 쓴다 (서버를 껐다 켜도 남는다).
    /// 배포가 바뀌는 동안 옛 · 새 서버가 같은 폴더(Cloud Storage 버킷)를 잠깐 함께 쓴다 (2026-11-16: 새 서버가 켜질 때 읽은 옛 내용으로 덮어써
    /// 방금 받은 우편 · 세이브가 사라짐 → staleSave). 그래서 쓸 때마다 작은 판 표시 파일 store.gen에 새 값을 남기고,
    /// 저장소를 쓰기 전에 store.gen이 내가 마지막에 본 값과 다르면 store.json을 다시 읽는다 (CheckEvery마다 한 번까지).
    /// </summary>
    public sealed class FolderStore : InMemoryStore
    {
        public override string Kind => "folder";
        private readonly string _file;
        private readonly string _genFile;
        private string _gen;
        private DateTime _checkedAt = DateTime.MinValue;

        /// <summary>판 표시를 다시 보는 간격 (기본 1초, 테스트는 0).</summary>
        public TimeSpan CheckEvery { get; set; } = TimeSpan.FromSeconds(1);

        public FolderStore(string root)
        {
            Directory.CreateDirectory(root);
            _file = Path.Combine(root, "store.json");
            _genFile = Path.Combine(root, "store.gen");
            _gen = ReadGen();
            Load();
        }

        private void Load()
        {
            if (File.Exists(_file)) Data = JsonConvert.DeserializeObject<Snapshot>(File.ReadAllText(_file)) ?? new Snapshot();
        }

        private string ReadGen()
        {
            try { return File.Exists(_genFile) ? File.ReadAllText(_genFile).Trim() : null; }
            catch (IOException) { return _gen; }
        }

        protected override void Sync()
        {
            var now = DateTime.UtcNow; // 파일을 얼마나 자주 볼지 = 벽시계 (게임 시각이 아니다 — 멈춘 테스트 시계로는 다시 읽지 못한다, 검토 4-5)
            if (now - _checkedAt < CheckEvery) return;
            _checkedAt = now;
            string gen = ReadGen();
            if (gen == null || gen == _gen) return;
            _gen = gen; // 다른 서버가 썼다
            Load();
        }

        protected override void Persist()
        {
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(Data, Formatting.Indented));
            File.Move(tmp, _file, true);
            _gen = Guid.NewGuid().ToString("N");
            File.WriteAllText(_genFile, _gen);
        }
    }
}
