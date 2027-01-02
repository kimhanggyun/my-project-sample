using System;
using System.Collections.Generic;
using Game.Foundation.Math;
using Newtonsoft.Json;

namespace Game.Online
{
    // 서버와 주고받는 메시지 (백엔드 종류와 무관, docs/impl/server.md). JSON은 OnlineJson.Settings로 (Fix는 원본 정수).

    /// <summary>게스트 로그인 결과. 토큰은 다음 요청의 Authorization: Bearer.</summary>
    /// <summary>외부 로그인 요청: Firebase ID 토큰.</summary>
    public sealed class ExternalSignInRequest
    {
        public string IdToken { get; set; }
    }

    public sealed class SignInResponse
    {
        public string AccountId { get; set; }
        public string Token { get; set; }
    }

    /// <summary>
    /// 서버 주소 (docs/impl/server.md 3장). 계정·시각은 공통, 세이브·전투는 게임 코드별 (여러 게임을 서버 한 곳에서, 4.5).
    /// </summary>
    public static class OnlineRoutes
    {
        public const string GuestSignIn = "/v1/auth/guest";
        /// <summary>Firebase 로그인 (POST, 본문 <see cref="ExternalSignInRequest"/>): 서버가 ID 토큰을 확인하고 계정 토큰을 준다. 설정이 없으면 404.</summary>
        public const string FirebaseSignIn = "/v1/auth/firebase";
        /// <summary>지금 계정(게스트)에 구글(Firebase) 로그인을 붙인다 (R-105): 계정 번호 · 진행 그대로.</summary>
        public const string LinkFirebase = "/v1/me/link/firebase";
        public const string Time = "/v1/time";
        /// <summary>운영 켜고 끄기 (GET, 인증 없음, R-122).</summary>
        public static string Content(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/content";
        /// <summary>버전 확인 · 점검 안내 (GET, 인증 없음, R-118).</summary>
        public const string Status = "/v1/status";
        public const string Games = "/v1/games";
        public const string MyGames = "/v1/me/games";
        /// <summary>내 계정 (GET), 닉네임 정하기 (POST /v1/me/nickname).</summary>
        public const string Me = "/v1/me";
        public const string MyNickname = "/v1/me/nickname";
        /// <summary>마스터 가짜 계정 (R-181): 목록 (GET) · 만들기 (POST, 본문 <see cref="AltCreateRequest"/>). 마스터만.</summary>
        public const string MasterAlts = "/v1/master/alts";
        /// <summary>가짜 계정으로 바꿔 타기 (POST): 그 마스터가 만든 계정이면 그 계정의 새 토큰 (<see cref="SignInResponse"/>).</summary>
        public static string MasterAltSwitch(string accountId) => "/v1/master/alts/" + Uri.EscapeDataString(accountId ?? "") + "/switch";
        /// <summary>가짜 계정 지우기 (DELETE): 그 마스터가 만든 계정만, 유예 없이 바로 (R-181).</summary>
        public static string MasterAlt(string accountId) => "/v1/master/alts/" + Uri.EscapeDataString(accountId ?? "");
        /// <summary>닉네임 미리 확인 (H7, 인증 없음 · 토큰이 있으면 내 이름은 사용 중으로 치지 않음): GET ?name=.</summary>
        public const string NicknameCheck = "/v1/nicknames/check";
        /// <summary>계정 삭제 요청 (15 시안, R-102): 7일 유예, 그 안에 다시 로그인하면 취소.</summary>
        public const string MyDelete = "/v1/me/delete";
        /// <summary>계정 id들 → 닉네임 (GET ?ids=a,b,c).</summary>
        public static string Names(IEnumerable<string> ids) => "/v1/accounts/names?ids=" + Uri.EscapeDataString(string.Join(",", ids));
        public static string ResolveApp(string appId) => "/v1/games/resolve?app=" + Uri.EscapeDataString(appId ?? "");
        public static string Save(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/save";
        public static string Battles(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/battles";
        public static string Actions(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/actions";
        /// <summary>고용 등록 목록 (GET ?kind=general|unit) / 등록 (POST).</summary>
        public static string HireListings(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/hire/listings";
        /// <summary>내 용병이 고용된 전투의 녹화 하나 (GET, R-120): 그 전투의 등록자 · 고용한 사람만.</summary>
        public static string HireReplay(string game, string id) => "/v1/games/" + Uri.EscapeDataString(game) + "/hire/replays/" + Uri.EscapeDataString(id);
        /// <summary>등록 하나 (DELETE = 해제).</summary>
        public static string HireListing(string game, string id) => HireListings(game) + "/" + Uri.EscapeDataString(id);
        public static string Mail(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/mail";
        /// <summary>푸시 알림 설정 (GET · POST, R-119).</summary>
        public static string PushSettings(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/push/settings";
        /// <summary>푸시 기기 토큰 등록 · 지우기 (POST, R-119).</summary>
        public static string PushToken(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/push/token";
        /// <summary>출석 (POST, R-112).</summary>
        public static string Attendance(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/attendance";
        /// <summary>내 장수들의 수비 · 깃발 기록 (GET, R-217).</summary>
        public static string FlagRecords(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/territory/records";
        /// <summary>쿠폰 쓰기 (POST, 본문 <see cref="CouponRequest"/>, R-197).</summary>
        public static string Coupon(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/coupon";
        /// <summary>영토 주인 목록 (차지는 영토 전투 제출로, R-46).</summary>
        public static string Territory(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/territory";
        /// <summary>지도 보기: 가운데 · 반경 주변만 (없으면 전체).</summary>
        public static string TerritoryAround(string game, string at, long radiusM) => Territory(game) + "?at=" + Uri.EscapeDataString(at ?? "") + "&r=" + radiusM;
        /// <summary>내 지역의 쌓인 수입을 우편으로 받기 (POST).</summary>
        public static string TerritoryCollect(string game) => Territory(game) + "/collect";
        /// <summary>내 지역에 수비 편성 등록 (POST, R-48).</summary>
        public static string TerritoryDefense(string game) => Territory(game) + "/defense";
        /// <summary>깃발 꽂기 (POST, R-96). 남의 원 안이면 꽂지 않고 공성전 대상을 알려 준다.</summary>
        public static string TerritoryPlant(string game) => Territory(game) + "/plant";
        /// <summary>깃발에서 장수 회수 (R-109).</summary>
        public static string TerritoryRecall(string game) => Territory(game) + "/recall";
        /// <summary>수비판 저장 (R-167).</summary>
        public static string TerritoryBoard(string game) => Territory(game) + "/board";
        /// <summary>개발 · 마스터: 둘레에 적 깃발 놓기 (R-169).</summary>
        public static string TerritoryDevSeed(string game) => Territory(game) + "/devSeed";
        /// <summary>공성전 준비 시작 · 취소 (POST, R-113).</summary>
        public static string TerritorySiege(string game) => Territory(game) + "/siege";
        public static string TerritorySiegeCancel(string game) => Territory(game) + "/siege/cancel";
        /// <summary>연합 목록 (GET) / 만들기 (POST, R-49).</summary>
        public static string Alliances(string game) => "/v1/games/" + Uri.EscapeDataString(game) + "/alliances";
        public static string AllianceJoin(string game, string id) => Alliances(game) + "/" + Uri.EscapeDataString(id) + "/join";
        public static string AllianceLeave(string game) => Alliances(game) + "/leave";
        public static string AllianceManage(string game) => Alliances(game) + "/manage";
    }

    /// <summary>
    /// 닉네임 (공통 계정, 모든 게임에서 같은 이름): 앞뒤 공백을 뺀 2~10자, 글자·숫자·밑줄만, 다른 계정과 같으면 안 된다(대소문자 무시).
    /// 계정 단위 규칙이라 게임 데이터가 아니라 여기 둔다.
    /// </summary>
    public static class NicknameRules
    {
        public const int Min = 2;
        public const int Max = 10;
        public const string Ok = "ok";
        public const string BadName = "badName";
        public const string Taken = "taken";

        /// <summary>정리한 이름 (규칙에 맞지 않으면 null).</summary>
        public static string Normalize(string name)
        {
            string n = (name ?? "").Trim();
            if (n.Length < Min || n.Length > Max) return null;
            foreach (char c in n) if (!char.IsLetterOrDigit(c) && c != '_') return null;
            return n;
        }
    }

    public sealed class ProfileResponse
    {
        public string AccountId { get; set; }
        /// <summary>아직 없으면 null.</summary>
        public string Nickname { get; set; }
        /// <summary>마스터 계정이면 true (R-86: 개발 행동 dev.*을 서버가 받아 준다).</summary>
        public bool IsMaster { get; set; }
        /// <summary>삭제 요청 중이던 계정이 다시 들어와 삭제가 취소되었다 (R-102).</summary>
        public bool DeletionCancelled { get; set; }
        /// <summary>외부 로그인(구글 등)이 붙어 있다 (R-105). false = 게스트 (이 기기에만 묶임).</summary>
        public bool Linked { get; set; }
        /// <summary>계정 등급 (H8, <see cref="AccountRoles"/>): admin · subAdmin, 일반이면 null.</summary>
        public string Role { get; set; }
    }

    /// <summary>
    /// 관리자가 막은 계정 (R-201). 막힌 동안 게임 요청(/v1/games/{게임}/…)은 모두 403 + <see cref="BlockedResponse"/>. 로그인 · 내 정보 · 계정 삭제는 된다.
    /// </summary>
    public sealed class AccountBlock
    {
        /// <summary>풀 때까지 계속 (9999년 끝).</summary>
        public const long Forever = 253402300799L;
        public long UntilUnixSeconds { get; set; }
        public long AtUnixSeconds { get; set; }
        /// <summary>관리자만 보는 까닭. 기기에는 보내지 않는다.</summary>
        public string Note { get; set; }

        public static bool Active(AccountBlock b, long now) => b != null && b.UntilUnixSeconds > now;
    }

    /// <summary>막힌 계정의 게임 요청에 대한 답 (403).</summary>
    public sealed class BlockedResponse
    {
        public const string Blocked = "blocked";
        public string Reason { get; set; }
        /// <summary>풀리는 시각 (<see cref="AccountBlock.Forever"/> = 관리자가 풀 때까지).</summary>
        public long UntilUnixSeconds { get; set; }
    }

    /// <summary>
    /// 계정 등급 (H8, admin.md 5장). 관리자(admin) = 관리자 페이지 전부 · 등급 지정 · 개발 행동(마스터, R-86).
    /// 서브 관리자(subAdmin) = 관리자 페이지 보기 · 우편 · 공지(버전 · 점검)만, 개발 행동 없음. 일반 = null.
    /// 서버 설정 Game:Masters의 계정은 처음 관리자로 언제나 admin (바꿀 수 없음).
    /// </summary>
    public static class AccountRoles
    {
        public const string Admin = "admin";
        public const string SubAdmin = "subAdmin";

        /// <summary>저장할 수 있는 값 (null = 일반).</summary>
        public static bool IsValid(string role) => role == null || role == Admin || role == SubAdmin;
    }

    /// <summary>구글 연동 결과 (R-105).</summary>
    public sealed class LinkResponse
    {
        public bool Ok { get; set; }
        /// <summary>LinkReasons.</summary>
        public string Reason { get; set; }
    }

    public static class LinkReasons
    {
        public const string Ok = "ok";
        /// <summary>그 구글 계정은 이미 다른 계정(다른 진행)에 붙어 있다 — 연동하지 않는다 (진행이 섞이지 않게).</summary>
        public const string Taken = "taken";
        /// <summary>이 계정에는 이미 다른 구글 계정이 붙어 있다.</summary>
        public const string AlreadyLinked = "alreadyLinked";
    }

    /// <summary>계정 삭제 (15 시안, R-102): 요청하면 유예 뒤 영구 삭제, 유예 안에 다시 로그인하면 취소.</summary>
    public static class AccountDeletion
    {
        public const long GraceSeconds = 7 * 86400;
        /// <summary>서버가 유예 끝난 삭제 요청을 훑는 간격 (초). 예전에는 내 계정 조회(/me)마다 훑었다 (2026-12-06 검토 7-17).</summary>
        public const long PurgeEverySeconds = 600;
    }

    public sealed class DeleteAccountResponse
    {
        public bool Ok { get; set; }
        /// <summary>이 시각이 지나면 영구 삭제 (그 전에 다시 로그인하면 취소).</summary>
        public long PurgeAtUnixSeconds { get; set; }
    }

    public sealed class NicknameRequest
    {
        public string Nickname { get; set; }
    }

    /// <summary>마스터가 만든 가짜 계정 하나 (R-181).</summary>
    public sealed class AltAccount
    {
        public string AccountId { get; set; }
        public string Nickname { get; set; }
    }

    public sealed class AltListResponse
    {
        public List<AltAccount> Alts { get; set; } = new List<AltAccount>();
    }

    public sealed class AltCreateRequest
    {
        public string Nickname { get; set; }
    }

    public sealed class AltCreateResponse
    {
        public bool Ok { get; set; }
        /// <summary>ok / tooMany / 닉네임 까닭 (badName · taken).</summary>
        public string Reason { get; set; }
        public AltAccount Alt { get; set; }
    }

    /// <summary>마스터 가짜 계정 규칙 (R-181).</summary>
    public static class AltAccounts
    {
        /// <summary>마스터 한 명이 만들 수 있는 가짜 계정 수.</summary>
        public const int MaxPerMaster = 20;
        public const string TooMany = "tooMany";
    }

    public sealed class NicknameResponse
    {
        public bool Ok { get; set; }
        /// <summary><see cref="NicknameRules"/> (ok / badName / taken).</summary>
        public string Reason { get; set; }
        public string Nickname { get; set; }
    }

    /// <summary>계정 id → 닉네임 (없는 계정·닉네임 없는 계정은 빠진다).</summary>
    public sealed class NamesResponse
    {
        public Dictionary<string, string> Names { get; set; } = new Dictionary<string, string>();
    }

    /// <summary>게임 코드 목록 (서버에 등록된 게임 / 내가 가입한 게임).</summary>
    public sealed class GameListResponse
    {
        public List<string> Games { get; set; } = new List<string>();
    }

    /// <summary>앱 id(package명·번들 id) → 게임 코드.</summary>
    public sealed class ResolveAppResponse
    {
        public string Game { get; set; }
    }

    /// <summary>서버 시각 (unix 초). 부상 회복·구출 기한 등 시간 규칙은 서버 시각을 쓴다.</summary>
    public sealed class ServerTimeResponse
    {
        public long UnixSeconds { get; set; }
    }

    /// <summary>
    /// 버전 확인 · 점검 안내 (GET /v1/status, 인증 없음, R-118). 값은 서버 설정(Game:Status:*) 또는 관리자 페이지가 바꾼 값.
    /// 기기는 시작 때 한 번 묻는다. 닿지 않으면 확인 없이 그대로 시작한다 (서버가 꺼져도 게임은 동작).
    /// </summary>
    public sealed class ServerStatusResponse
    {
        public long NowUnixSeconds { get; set; }
        /// <summary>이보다 낮은 앱은 업데이트해야 들어갈 수 있다 ("1.2.3", 없으면 검사 없음).</summary>
        public string MinVersion { get; set; }
        /// <summary>최신 앱 버전 (낮으면 "업데이트가 있습니다" 안내만).</summary>
        public string LatestVersion { get; set; }
        public MaintenanceInfo Maintenance { get; set; } = new MaintenanceInfo();
    }

    /// <summary>운영 켜고 끄기의 대상 종류 (R-122). 지금은 모집 배너, 나중에 상점 상품도 같은 틀로.</summary>
    public static class ContentKinds
    {
        public const string Banner = "banner";
        public const string Product = "product";
    }

    /// <summary>운영 켜고 끄기 하나 (R-122): 데이터의 그 항목을 끄거나, 기간을 덮어쓴다 (null = 데이터 값 그대로).</summary>
    public sealed class ContentToggle
    {
        public string Kind { get; set; }
        public string Id { get; set; }
        public bool Off { get; set; }
        public long? StartsAtUnixSeconds { get; set; }
        public long? EndsAtUnixSeconds { get; set; }
    }

    /// <summary>
    /// 운영 켜고 끄기 (R-122, GET /v1/games/{game}/content, 인증 없음): 관리자 페이지가 배포 없이 바꾼다. 없으면 데이터 그대로.
    /// 기기는 시작 때 받아 목록 · 판정에 쓰고, 닿지 않으면 데이터 그대로 (꺼도 게임이 돈다). 서버는 행동 검사에 쓴다.
    /// </summary>
    public sealed class ContentToggles
    {
        public List<ContentToggle> Items { get; set; } = new List<ContentToggle>();

        public ContentToggle Find(string kind, string id)
        {
            if (Items == null) return null;
            foreach (var t in Items) if (t != null && t.Kind == kind && t.Id == id) return t;
            return null;
        }

        public bool IsOff(string kind, string id) => Find(kind, id)?.Off == true;

        /// <summary>
        /// 보이나 (R-123 상점 상품): 관리자가 정한 값이 있으면 그것 (Off가 아니면 보임), 없으면 데이터 기본값 (defaultOff면 숨김).
        /// toggles가 없으면(서버에 닿지 않음) 데이터 기본값.
        /// </summary>
        public static bool IsShown(ContentToggles toggles, string kind, string id, bool defaultOff)
        {
            var t = toggles?.Find(kind, id);
            return t != null ? !t.Off : !defaultOff;
        }
    }

    public sealed class MaintenanceInfo
    {
        public bool On { get; set; }
        /// <summary>안내 문구 키 (테마 문자열, 없으면 기본 ui.status.maintenance).</summary>
        public string MessageKey { get; set; }
        /// <summary>끝나는 예정 시각 (unix 초, 0 = 모름). 지나면 점검이 아닌 것으로 본다.</summary>
        public long EndsAtUnixSeconds { get; set; }
    }

    /// <summary>
    /// 클라우드 세이브 한 벌. Revision은 저장할 때마다 1 오른다 (0 = 아직 없음).
    /// SavedAt = 이 세이브가 반영한 마지막 기록의 시각 (전투 출진 시각·행동 시각). 다음 기록은 이보다 이를 수 없다 (R-42).
    /// </summary>
    public sealed class CloudSave
    {
        public long Revision { get; set; }
        /// <summary>CampaignSaveService가 쓰는 세이브 JSON 그대로 (버전 포함).</summary>
        public string Json { get; set; }
        public long SavedAtUnixSeconds { get; set; }
    }

    /// <summary>
    /// 전투 결과 제출 (verification R-40): 서버가 같은 입력(서버 세이브 + 출진 요청 + 시드 + 대결 선택 + 명령 기록)으로 다시 돌려
    /// 결과가 같으면 반영한다. 기기 결과를 그대로 믿지 않는다 (secrets.md 4장, hiring.md).
    /// </summary>
    public sealed class BattleSubmission
    {
        /// <summary>이 세이브 위에서 출진했다 (서버 세이브와 다르면 거절).</summary>
        public long BaseRevision { get; set; }
        public string StepId { get; set; }
        public ulong Seed { get; set; }
        public bool Delegate { get; set; }
        public List<string> DelegateGenerals { get; set; } = new List<string>();
        /// <summary>대결 id → 내가 고른 행동 기록.</summary>
        public Dictionary<string, List<string>> ContestChoices { get; set; } = new Dictionary<string, List<string>>();
        /// <summary>기기가 계산한 상태 지문(16진)·틱 수.</summary>
        public string ClaimedHash { get; set; }
        public long ClaimedTicks { get; set; }
        /// <summary>출진 준비를 한 시각 (서버 시각 기준 unix 초, 0 = 지금). 서버는 이 시각으로 출진 준비·결과 반영을 다시 한다 (R-42, 오프라인 전투를 나중에 올릴 때).</summary>
        public long PlayedAtUnixSeconds { get; set; }
        /// <summary>고용한 장수·부대 (R-43). 서버는 등록 목록에서 같은 판(Version)의 스냅샷을 찾아 같은 출진을 만든다.</summary>
        public List<HireUse> Hires { get; set; } = new List<HireUse>();
        /// <summary>이 전투에 쓴 편성 (고용이 있으면 필수: 고용 장수·부대가 들어간 자리). 없으면 서버 세이브의 편성.</summary>
        public List<ActionCorps> Compositions { get; set; }
        /// <summary>영토 전투: 공격자 위치 "위도,경도" (서버가 공격할 수 있는 지역인지 본다, R-46).</summary>
        public string Location { get; set; }
        /// <summary>영토 전투: 상대한 수비 편성의 판 (0 = AI 수비군). 서버의 지금 판과 다르면 거절 (R-48).</summary>
        public long DefenseVersion { get; set; }
        /// <summary>
        /// 깃발전 (R-166): 병사 단위 전투의 명령 기록. 있으면 서버는 예전 전투 대신 깃발전을 다시 돌려 ClaimedHash · ClaimedTicks와 비교한다.
        /// </summary>
        public List<Game.Battle.Model.Crowd.CrowdCommand> CrowdCommands { get; set; }
        /// <summary>깃발전에서 이기면 (R-163): take 깃발 뺏기 (내 깃발, 기본) · remove 깃발 없애기 (<see cref="FlagActions"/>).</summary>
        public string FlagAction { get; set; }
    }

    /// <summary>깃발전 승리 뒤 (R-163): 뺏기 · 없애기.</summary>
    public static class FlagActions
    {
        public const string Take = "take";
        public const string Remove = "remove";
        public static bool IsRemove(string a) => a == Remove;
    }

    /// <summary>지역 하나의 주인 (다른 유저의 위치는 담지 않는다, territory.md 4장).</summary>
    public sealed class TerritoryOwner
    {
        public string RegionId { get; set; }
        public string OwnerAccountId { get; set; }
        public long SinceUnixSeconds { get; set; }
        /// <summary>마지막으로 수입을 받은 시각 (처음엔 차지한 시각).</summary>
        public long CollectedUnixSeconds { get; set; }
        /// <summary>요청한 계정이 주인일 때만: 지금 받을 수 있는 수입 (자원 id → 양).</summary>
        public Dictionary<string, long> Pending { get; set; }
        /// <summary>주인이 등록한 수비 편성 (없으면 null = AI 수비군, R-48). 공격하는 사람도 본다 (고용 등록처럼).</summary>
        public TerritoryDefense Defense { get; set; }
        /// <summary>주인이 든 연합 (없으면 null, R-49).</summary>
        public string OwnerAllianceId { get; set; }
        public string OwnerAllianceName { get; set; }
        /// <summary>깃발 (RegionId = "flag:위도E6,경도E6", territory-v2.md, R-96): 꽂은 장수 id (여럿이면 첫째, 예전 깃발과 맞춤).</summary>
        public string GeneralId { get; set; }
        /// <summary>깃발에 나간 장수들 (R-109, 1명 이상). 예전 깃발은 null → GeneralId 하나.</summary>
        public List<string> GeneralIds { get; set; }
        /// <summary>깃발 원 반지름 (m, 꽂을 때 주인 계급).</summary>
        public long RadiusM { get; set; }
        /// <summary>이 시각까지 공격받지 않음 (공성전 뒤 보호, R-97).</summary>
        public long ProtectedUntilUnixSeconds { get; set; }
        /// <summary>수입 가득 알림을 보낸 시각 (R-119). 받은 뒤(CollectedUnixSeconds가 더 늦음) 다시 찰 때 또 보낸다.</summary>
        public long IncomeFullNotifiedUnixSeconds { get; set; }
        /// <summary>공성전 준비 중인 공격자와 준비 시작 시각 (R-113, 없으면 null · 0). 서버가 기록한다.</summary>
        public string SiegeAttackerId { get; set; }
        public long SiegeStartedAtUnixSeconds { get; set; }
        /// <summary>깃발전 전장 맵 (꽂을 때 고름, R-168 · 수비진형에서 바꿈 R-187). 없으면 flags.json maps의 첫째.</summary>
        public string MapId { get; set; }
        /// <summary>마지막으로 맵을 바꾼 시각 (R-187, 0 = 안 바꿈): 이 시각 + mapChangeHours 전엔 다시 못 바꿈.</summary>
        public long MapChangedAtUnixSeconds { get; set; }
        /// <summary>주인 계급 (꽂거나 뺏을 때의 군주 레벨, 계급 차 검사 R-168). 0 = 모름 (예전 깃발).</summary>
        public int OwnerRank { get; set; }
        /// <summary>주인이 이 날(UTC 일 번호)에 잃은 깃발 수 (하루 잃는 상한 R-168). 주인의 남은 깃발마다 같은 값.</summary>
        public long LossDay { get; set; }
        public int LossCount { get; set; }
        /// <summary>주인이 그 자리에 와서 꽂은 시각 (이동 속도 검사 R-199). 0 = 모름 · 뺏은 깃발 · 마스터가 범위 밖에 꽂음. 기기에는 보내지 않는다.</summary>
        public long PlantedUnixSeconds { get; set; }
        /// <summary>장수 id → 이 깃발에 파견된 시각 (지킨 시간 R-217). 없으면 SinceUnixSeconds부터. 지도 보기에는 싣지 않는다.</summary>
        public Dictionary<string, long> GeneralSince { get; set; }
    }

    /// <summary>장수 한 명의 수비 · 깃발 기록 (R-217).</summary>
    public sealed class FlagRecord
    {
        public long DefenseWins { get; set; }
        public long DefenseLosses { get; set; }
        /// <summary>빼앗아 남은 깃발 · 잃은 깃발 수.</summary>
        public long Taken { get; set; }
        public long Lost { get; set; }
        /// <summary>끝난 파견의 지킨 시간 합 · 가장 긴 것 (초).</summary>
        public long HeldSeconds { get; set; }
        public long LongestSeconds { get; set; }
    }

    /// <summary>계정의 장수마다 깃발 기록 (서버가 쌓음, R-217).</summary>
    public sealed class FlagRecordBook
    {
        public Dictionary<string, FlagRecord> Generals { get; set; } = new Dictionary<string, FlagRecord>();
    }

    /// <summary>깃발 기록 보기 (R-217).</summary>
    public sealed class FlagRecordResponse
    {
        public Dictionary<string, FlagRecord> Generals { get; set; } = new Dictionary<string, FlagRecord>();
        /// <summary>지금 내 깃발에 나가 있는 장수 → 파견된 시각.</summary>
        public Dictionary<string, long> OnFlagSince { get; set; } = new Dictionary<string, long>();
        public long NowUnixSeconds { get; set; }
    }

    /// <summary>연합 하나 (territory.md 6장, R-49). 한 계정은 한 연합에만.</summary>
    public sealed class Alliance
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string LeaderAccountId { get; set; }
        /// <summary>연합원 계정 (들어온 순서, 첫째가 처음 만든 사람).</summary>
        public List<string> Members { get; set; } = new List<string>();
        public long CreatedAtUnixSeconds { get; set; }
        /// <summary>true = 누구나 바로 가입, false = 가입 신청 → 연합장이 수락 (R-50).</summary>
        public bool Open { get; set; } = true;
        /// <summary>가입 신청한 계정 (Open이 false일 때).</summary>
        public List<string> Requests { get; set; } = new List<string>();
        /// <summary>연합장이 쓴 한 줄 공지 (R-214, 없으면 null). 연합원에게만 보낸다.</summary>
        public string Notice { get; set; }
    }

    /// <summary>연합원 한 명 (R-214): 닉네임 장수 레벨 · 꽂은 깃발 수 · 마지막 접속. 같은 연합원에게만 보낸다.</summary>
    public sealed class AllianceMemberInfo
    {
        public string AccountId { get; set; }
        public int Level { get; set; }
        public int Flags { get; set; }
        /// <summary>마지막 접속 (0 = 모름).</summary>
        public long LastSeenUnixSeconds { get; set; }
    }

    public static class AllianceActions
    {
        public const string Open = "open";
        public const string Close = "close";
        public const string Accept = "accept";
        public const string Reject = "reject";
        public const string Kick = "kick";
        /// <summary>연합장 넘기기 (R-214): AccountId = 새 연합장 (연합원만).</summary>
        public const string Transfer = "transfer";
        /// <summary>공지 쓰기 (R-214): Text (빈 글 = 지움).</summary>
        public const string Notice = "notice";
    }

    /// <summary>연합장의 관리 (R-50): 가입 방식 바꾸기, 신청 수락·거절, 내보내기.</summary>
    public sealed class AllianceManageRequest
    {
        /// <summary><see cref="AllianceActions"/>.</summary>
        public string Action { get; set; }
        /// <summary>수락·거절·내보내기·넘겨받을 계정.</summary>
        public string AccountId { get; set; }
        /// <summary>공지 글.</summary>
        public string Text { get; set; }
    }

    public sealed class AllianceListResponse
    {
        public List<Alliance> Alliances { get; set; } = new List<Alliance>();
        /// <summary>요청한 계정의 연합 id (없으면 null).</summary>
        public string MineId { get; set; }
        public int MemberMax { get; set; }
        /// <summary>내 연합원들 (R-214, 연합이 없으면 빈 것).</summary>
        public List<AllianceMemberInfo> Members { get; set; } = new List<AllianceMemberInfo>();
    }

    public sealed class AllianceRequest
    {
        public string Name { get; set; }
    }

    public static class AllianceReasons
    {
        public const string Ok = "ok";
        public const string BadName = "badName";
        public const string NameTaken = "nameTaken";
        public const string AlreadyMember = "alreadyMember";
        public const string Full = "full";
        public const string NotFound = "notFound";
        public const string NotMember = "notMember";
        /// <summary>가입 신청을 남겼다 (연합장이 수락하면 들어간다).</summary>
        public const string Requested = "requested";
        public const string NotLeader = "notLeader";
        public const string BadRequest = "badRequest";
    }

    public sealed class AllianceResponse
    {
        public bool Ok { get; set; }
        /// <summary><see cref="AllianceReasons"/>.</summary>
        public string Reason { get; set; }
        /// <summary>지금 내 연합 (탈퇴했거나 없으면 null).</summary>
        public Alliance Alliance { get; set; }
    }

    /// <summary>수비 편성 스냅샷 (R-48): 등록할 때 주인의 서버 세이브에서 만든다. 다시 등록하면 Version이 오른다.</summary>
    public sealed class TerritoryDefense
    {
        public long Version { get; set; }
        /// <summary>수비 주인 계정 (깃발 공성전에서 그 주인의 용병이 배신, R-99). 예전 스냅샷은 null.</summary>
        public string OwnerAccountId { get; set; }
        public long RegisteredAtUnixSeconds { get; set; }
        public List<DefenseCorps> Corps { get; set; } = new List<DefenseCorps>();
        /// <summary>수비판 (R-167): 군단 자리 · 자세 · 매복, 함정. 없으면 포진판 자리 · 지킴 · 함정 없음. 장수를 더하거나 회수해도 남는다.</summary>
        public DefenseBoard Board { get; set; }
    }

    /// <summary>수비판 (R-167): 주인이 깃발전 수비를 미리 짠다 (주인은 오프라인 — AI가 이대로 싸움).</summary>
    public sealed class DefenseBoard
    {
        public List<Game.Battle.Model.Crowd.CrowdBoardPlace> Places { get; set; } = new List<Game.Battle.Model.Crowd.CrowdBoardPlace>();
        /// <summary>함정 (수비 쪽 기준 칸: 공격 쪽이 아래인 전장 좌표 그대로).</summary>
        public List<BoardTrap> Traps { get; set; } = new List<BoardTrap>();
        /// <summary>매복 지점 (R-188, 놓은 차례 = 번호 1 · 2 · 3, 최대 boardAmbushMax): 함정과 같은 전장 좌표. 자리의 AmbushPoint가 가리킨다.</summary>
        public List<BoardPoint> AmbushPoints { get; set; } = new List<BoardPoint>();
        /// <summary>수비 총대장 장수 id (R-192, 2026-12-06 사용자 "총대장 부여가 안 되네"): 그 깃발 장수여야. null · 없는 장수 = 첫 장수 (예전과 같음).</summary>
        public string Commander { get; set; }
    }

    /// <summary>수비판 지점 (매복 지점, R-188): 전장 좌표.</summary>
    public sealed class BoardPoint
    {
        public Game.Foundation.Math.Fix X { get; set; }
        public Game.Foundation.Math.Fix Y { get; set; }
    }

    public sealed class BoardTrap
    {
        /// <summary>pit 구덩이 · slow 마름쇠.</summary>
        public string Kind { get; set; }
        public Game.Foundation.Math.Fix X { get; set; }
        public Game.Foundation.Math.Fix Y { get; set; }
    }

    /// <summary>개발 · 마스터 적 깃발 놓기 (R-169): 이 위치 둘레에.</summary>
    public sealed class DevSeedRequest
    {
        public string Location { get; set; }
    }

    /// <summary>수비판 저장 (R-167): 내 깃발 하나의 판.</summary>
    public sealed class FlagBoardRequest
    {
        public string FlagKey { get; set; }
        public DefenseBoard Board { get; set; }
        /// <summary>맵 바꾸기 (R-187, null = 그대로): 지금과 다르면 mapChangeHours마다 한 번 · 함정 · 매복 지점은 지워짐.</summary>
        public string MapId { get; set; }
        /// <summary>
        /// 파견 장수 진형 바꾸기 (R-191, 2026-12-06 사용자 "진형만 풀자"): 장수 id → 진형 id. 깃발 수비 사본(Defense.Corps)의 그 장수 진형만 바뀐다 (병종 · 인원은 그대로).
        /// Board가 null이고 이것만 있으면 판은 그대로 두고 진형만. null = 진형 그대로.
        /// </summary>
        public Dictionary<string, string> Formations { get; set; }
    }

    public sealed class DefenseCorps
    {
        /// <summary>장수 상태 JSON (출전 가능 상태로).</summary>
        public string GeneralJson { get; set; }
        public string Formation { get; set; }
        public List<DefenseUnit> Units { get; set; } = new List<DefenseUnit>();
        /// <summary>
        /// 병사가 집을 떠나 깃발에 있다 (R-195, 2026-12-06 사용자 "파견하면 집을 떠나는 방식"): 파견 때 주인 세이브의 병력에서 뺐고, 회수하면 남은 인원이 돌아간다.
        /// 충원 · 줄이기(행동 flag.troops)는 이 군단만. false = 예전 사본 깃발 (집 병력은 그대로, 인원을 바꿀 수 없음 — 회수 뒤 다시 파견하면 새 규칙).
        /// </summary>
        public bool FromHome { get; set; }
    }

    public sealed class DefenseUnit
    {
        public string Slot { get; set; }
        /// <summary>부대 상태 JSON (부상병 없이).</summary>
        public string UnitJson { get; set; }
        /// <summary>주인이 그 병종 계열에 입힌 갑옷 · 말 색 (겉모습만, R-111). 예전 스냅샷은 null = 기본 모습.</summary>
        public string Armor { get; set; }
        public string Horse { get; set; }
        /// <summary>예전 기록 (곡식 충원 R-194 v2.43~v2.44가 쓰던 처음 인원). 이제 쓰지 않는다 — 충원은 집 예비에서 통솔 한도까지 (R-195). 예전 깃발 JSON을 읽기 위해 둠.</summary>
        public long FullTroops { get; set; }
    }

    /// <summary>수비 편성 등록: 내 지역에, 내 서버 세이브의 편성(상황, null = 기본)으로.</summary>
    public sealed class DefenseRequest
    {
        public string RegionId { get; set; }
        public string Situation { get; set; }
    }

    public sealed class DefenseResponse
    {
        public bool Ok { get; set; }
        /// <summary>ok / notOwner / badFormation.</summary>
        public string Reason { get; set; }
        public TerritoryDefense Defense { get; set; }
    }

    /// <summary>깃발 꽂기 (R-96): 내 위치(GPS)에서 반지름 안의 지점에, 장수 하나(기본 편성의 그 장수 군단 병력)로.</summary>
    public sealed class PlantRequest
    {
        public string Location { get; set; }
        /// <summary>꽂을 지점 "위도,경도" (칸 가운데로 맞춘다). 없으면 내 위치.</summary>
        public string Target { get; set; }
        public string GeneralId { get; set; }
        /// <summary>꽂을 장수들 (R-109, 1명 이상). 없으면 GeneralId 하나.</summary>
        public List<string> GeneralIds { get; set; }
        /// <summary>마스터 계정도 꽂기 범위를 본다 (R-180, 마스터 탭 [위치 무시]를 끈 것). 일반 계정은 늘 범위를 보므로 뜻이 없다.</summary>
        public bool KeepRange { get; set; }
        /// <summary>기기가 가짜 위치 앱을 감지함 (R-200): 새로 꽂기를 거절한다. 고친 앱은 싣지 않을 수 있다 — 그쪽은 이동 속도 검사(R-199) 몫.</summary>
        public bool MockLocation { get; set; }
        /// <summary>있으면 새로 꽂지 않고 이 내 깃발에 장수를 더 보낸다 (추가 파견, R-115). 위치는 보지 않는다.</summary>
        public string FlagKey { get; set; }
        /// <summary>깃발전 전장 (R-168, flags.json maps 중 하나). 없거나 모르는 맵이면 기본 맵.</summary>
        public string MapId { get; set; }
        /// <summary>기기가 아는 세이브 판 (R-195): 파견하면 서버가 내 세이브에서 병사를 빼고 저장하므로, 0이 아니면 서버 세이브 판과 같아야 한다 (아니면 staleSave).</summary>
        public long BaseRevision { get; set; }
    }

    public static class PlantReasons
    {
        public const string Ok = "ok";
        public const string BadLocation = "badLocation";
        public const string OutOfRange = "outOfRange";
        public const string NoGeneral = "noGeneral";
        public const string GeneralBusy = "generalBusy";
        public const string NotInFormation = "notInFormation";
        public const string Occupied = "occupied";
        /// <summary>강 · 호수 위 (R-173): 꽂을 수 없다.</summary>
        public const string Water = "water";
        /// <summary>남의 원 안: 꽂지 않았다. AttackKey의 깃발과 공성전을 해야 한다.</summary>
        public const string Siege = "siege";
        public const string Protected = "protected";
        public const string NoFlags = "noFlags";
        /// <summary>추가 파견 (R-115): 그 깃발이 없다 · 내 깃발이 아니다 · 공격받는 중.</summary>
        public const string NoFlag = "noFlag";
        public const string NotMine = "notMine";
        public const string UnderSiege = "underSiege";
        /// <summary>수비판 저장 (R-167): 판이 잘못됨 (모르는 장수 · 칸 · 자세 · 함정 수 · 매복 지점 · 모르는 맵).</summary>
        public const string BadBoard = "badBoard";
        /// <summary>맵 바꾸기 (R-187): 바꾼 지 mapChangeHours가 안 지났다.</summary>
        public const string MapCooldown = "mapCooldown";
        /// <summary>파견 · 회수 (R-195): 기기 세이브 판이 서버와 다르다 (먼저 올리고 다시).</summary>
        public const string StaleSave = "staleSave";
        /// <summary>이동 속도 검사 (R-199): 앞서 꽂은 깃발에서 그 시간에 올 수 없는 위치.</summary>
        public const string TooFast = "tooFast";
        /// <summary>가짜 위치 앱이 켜져 있음 (R-200).</summary>
        public const string MockLocation = "mockLocation";
    }

    /// <summary>깃발에서 장수 회수 (R-109): 깃발 키, 회수할 장수들 (null = 모두). 모두 회수하면 깃발이 사라진다.</summary>
    /// <summary>수입 받기 요청: 지역 · 깃발 하나 (없으면 모두).</summary>
    public sealed class CollectRequest
    {
        public string RegionId { get; set; }
    }

    public sealed class RecallRequest
    {
        public string FlagKey { get; set; }
        public List<string> GeneralIds { get; set; }
        /// <summary>기기가 아는 세이브 판 (R-195, 꽂기와 같음): 회수하면 서버가 남은 병사를 내 세이브로 돌려 저장한다.</summary>
        public long BaseRevision { get; set; }
    }

    /// <summary>푸시 알림 종류 (R-119, 기기 설정 화면의 세 칸과 같다).</summary>
    public static class PushKinds
    {
        /// <summary>내 깃발이 공격받음 (공성전 준비 시작 = 서버 기록 시점, R-113).</summary>
        public const string Attacked = "attacked";
        /// <summary>연합원의 깃발이 공격받음 (도와 달라는 알림).</summary>
        public const string AllyHelp = "allyHelp";
        /// <summary>깃발 수입이 다 참 (쌓이는 최대 시간).</summary>
        public const string IncomeFull = "incomeFull";
        public static readonly string[] All = { Attacked, AllyHelp, IncomeFull };
    }

    /// <summary>푸시 알림 설정 (R-119): 종류마다 켬 · 끔. 처음엔 모두 켬. 서버에 저장해 서버가 보낼지 고른다.</summary>
    public sealed class PushSettings
    {
        public bool Attacked { get; set; } = true;
        public bool AllyHelp { get; set; } = true;
        public bool IncomeFull { get; set; } = true;

        public bool Allows(string kind) => kind == PushKinds.Attacked ? Attacked : kind == PushKinds.AllyHelp ? AllyHelp : kind == PushKinds.IncomeFull && IncomeFull;
    }

    /// <summary>기기 푸시 토큰 등록 (R-119): FCM 등록 토큰. Remove면 지운다 (로그아웃 · 알림 끄기).</summary>
    public sealed class PushTokenRequest
    {
        public string Token { get; set; }
        /// <summary>android / ios.</summary>
        public string Platform { get; set; }
        public bool Remove { get; set; }
    }

    /// <summary>공성전 준비 시작 (R-113): 칠 깃발과 내 위치.</summary>
    public sealed class SiegeRequest
    {
        public string FlagKey { get; set; }
        public string Location { get; set; }
    }

    public static class SiegeReasons
    {
        public const string Ok = "ok";
        /// <summary>칠 수 없는 깃발 (없음 · 내 것 · 보호 중 · 반지름 밖, Message에 까닭).</summary>
        public const string BadTarget = "badTarget";
        /// <summary>다른 공격자가 이미 준비 · 공격 중.</summary>
        public const string Busy = "busy";
    }

    public sealed class SiegeResponse
    {
        public bool Ok { get; set; }
        /// <summary><see cref="SiegeReasons"/>.</summary>
        public string Reason { get; set; }
        public string Message { get; set; }
        /// <summary>준비가 끝나 공성전을 낼 수 있는 시각, 그 뒤 이 시각까지 내야 함 (unix 초).</summary>
        public long StartsAtUnixSeconds { get; set; }
        public long ExpiresAtUnixSeconds { get; set; }
    }

    public static class RecallReasons
    {
        public const string Ok = "ok";
        public const string NoFlag = "noFlag";
        public const string NotMine = "notMine";
        public const string NotOnFlag = "notOnFlag";
        /// <summary>기기 세이브 판이 서버와 다르다 (R-195).</summary>
        public const string StaleSave = "staleSave";
        /// <summary>공성전 준비 · 전투 중인 깃발 (추가 파견 · 수비판과 같게 막는다).</summary>
        public const string UnderSiege = "underSiege";
    }

    public sealed class RecallResponse
    {
        public bool Ok { get; set; }
        /// <summary><see cref="RecallReasons"/>.</summary>
        public string Reason { get; set; }
        /// <summary>남은 깃발 (모두 회수해 사라졌으면 null).</summary>
        public TerritoryOwner Flag { get; set; }
        /// <summary>깃발이 사라지며 보낸 쌓인 수입 우편.</summary>
        public List<Mail> Mail { get; set; } = new List<Mail>();
        /// <summary>돌아온 병사를 더해 저장한 내 세이브 (R-195). 기기는 이것으로 바꾼다. 바뀐 것이 없으면 null.</summary>
        public CloudSave Save { get; set; }
    }

    public sealed class PlantResponse
    {
        public bool Ok { get; set; }
        /// <summary><see cref="PlantReasons"/>.</summary>
        public string Reason { get; set; }
        /// <summary>꽂은 깃발 (Ok일 때).</summary>
        public TerritoryOwner Flag { get; set; }
        /// <summary>Reason = siege · protected일 때 그 깃발 키.</summary>
        public string AttackKey { get; set; }
        /// <summary>파견한 병사를 빼고 저장한 내 세이브 (R-195) · staleSave면 지금 서버 세이브. 기기는 이것으로 바꾼다. 없으면 null.</summary>
        public CloudSave Save { get; set; }
    }

    public sealed class TerritoryResponse
    {
        public List<TerritoryOwner> Owners { get; set; } = new List<TerritoryOwner>();
    }

    public static class HireKinds
    {
        public const string General = "general";
        public const string Unit = "unit";
    }

    /// <summary>
    /// 고용 등록 하나 (hiring.md 2·3장): 등록 시점의 스냅샷. 서버가 등록자의 서버 세이브에서 만든다 (기기가 보낸 값을 믿지 않는다).
    /// 같은 등록을 여러 유저가 동시에 고용해도 줄지 않는다 (R-26).
    /// </summary>
    public sealed class HireListing
    {
        public string Id { get; set; }
        /// <summary><see cref="HireKinds"/>.</summary>
        public string Kind { get; set; }
        public string OwnerAccountId { get; set; }
        /// <summary>등록자 세이브의 장수 id·부대 id (같은 대상을 다시 등록하면 갱신).</summary>
        public string SourceId { get; set; }
        /// <summary>스냅샷 판. 다시 등록(갱신)하면 오른다. 고용은 이 판을 가리킨다.</summary>
        public long Version { get; set; }
        /// <summary>스냅샷 JSON (장수 상태 또는 부대 상태).</summary>
        public string SnapshotJson { get; set; }
        /// <summary>장수: 1회 고용 가격, 부대: 1명당 가격.</summary>
        public long Price { get; set; }
        /// <summary>지불 자원: gold / supply (등록자가 고름).</summary>
        public string PayWith { get; set; }
        /// <summary>목록 표시용: 장수 정의 id·레벨 / 병종·등록 인원·훈련도(원본 정수).</summary>
        public string GeneralId { get; set; }
        public int Level { get; set; }
        public string TroopType { get; set; }
        public long Troops { get; set; }
        public long TrainingRaw { get; set; }
        /// <summary>부대 등록: 주인이 그 병종 계열에 입힌 갑옷 · 말 색 (겉모습만, R-111). 없으면 기본 모습.</summary>
        public string Armor { get; set; }
        public string Horse { get; set; }
        /// <summary>
        /// 용병 세트의 부대 스냅샷 (R-179, 2026-12-02 사용자: 용병 = 닉네임 장수 + 그 부대 한 세트). 장수 등록에만, TroopType · Troops · TrainingRaw · Armor · Horse가 그 부대.
        /// 없으면 예전 장수만 등록 (목록에서 빠짐).
        /// </summary>
        public string UnitSnapshotJson { get; set; }
        /// <summary>용병 세트인가 (장수 + 부대, R-179).</summary>
        [Newtonsoft.Json.JsonIgnore]
        public bool IsSet => Kind == HireKinds.General && !string.IsNullOrEmpty(UnitSnapshotJson);
        /// <summary>떠돌이 용병 (R-212): 이름 문구 키 · 초상으로 쓸 장수 id. 유저 용병은 없음 (닉네임).</summary>
        public string NameKey { get; set; }
        public string Face { get; set; }
        public long CreatedAtUnixSeconds { get; set; }
        /// <summary>이력 (hiring.md 4장): 서버가 재현해 확정한 전투로만 쌓인다. 다시 등록해도 이어진다.</summary>
        public HireStats Stats { get; set; } = new HireStats();
        /// <summary>최근 전투 (새것이 앞, 개수는 balance hire.recentMax).</summary>
        public List<HireRecent> Recent { get; set; } = new List<HireRecent>();
    }

    /// <summary>고용 이력 집계.</summary>
    public sealed class HireStats
    {
        public long Hires { get; set; }
        public long Wins { get; set; }
        public long Losses { get; set; }
        public long Retreats { get; set; }
        public long Captured { get; set; }
        public long Destroyed { get; set; }
        /// <summary>고용된 전투에서 잃은 병력 합계 (장수는 그 군단 전체, 부대는 그 부대).</summary>
        public long TroopsLost { get; set; }
        /// <summary>고용된 병력 합계 (장수는 그 군단 시작 병력, 부대는 고용 인원).</summary>
        public long TroopsHired { get; set; }
    }

    public static class HireResults
    {
        public const string Win = "win";
        public const string Loss = "loss";
        public const string Retreat = "retreat";
        public const string Captured = "captured";
        public const string Destroyed = "destroyed";
    }

    /// <summary>최근 전투 하나.</summary>
    public sealed class HireRecent
    {
        public long AtUnixSeconds { get; set; }
        public string StepId { get; set; }
        /// <summary><see cref="HireResults"/>.</summary>
        public string Result { get; set; }
        public long TroopsStart { get; set; }
        public long TroopsLost { get; set; }
        /// <summary>그 전투 녹화 (R-120, 서버가 검증할 때 떠 둔 것, 오래되면 지워져 없을 수 있다). <see cref="OnlineRoutes.HireReplay"/>로 받는다.</summary>
        public string ReplayId { get; set; }
    }

    /// <summary>고용된 전투 녹화 (R-120): ReplayJson = 녹화(ReplayRecord) JSON, 기기 녹화 보기로 그대로 튼다.</summary>
    public sealed class HireReplayResponse
    {
        public string Id { get; set; }
        public string ReplayJson { get; set; }
    }

    /// <summary>등록 요청: 내 서버 세이브의 장수 또는 부대를 이 가격으로.</summary>
    public sealed class HireListingRequest
    {
        public string Kind { get; set; }
        public string GeneralId { get; set; }
        public string UnitId { get; set; }
        public long Price { get; set; }
        public string PayWith { get; set; }
    }

    public static class HireReasons
    {
        public const string Ok = "ok";
        public const string NotOwned = "notOwned";
        public const string NotAvailable = "notAvailable";
        public const string BadPrice = "badPrice";
        public const string TooMany = "tooMany";
        public const string BadRequest = "badRequest";
        /// <summary>장수는 닉네임 장수만 용병으로 등록 (hiring-v2.md 1장, R-98).</summary>
        public const string NotAvatar = "notAvatar";
        /// <summary>닉네임 장수가 영토 깃발에 나가 있어 장수·부대 모두 등록할 수 없다 (hiring-v2.md 1장, R-110).</summary>
        public const string OnFlag = "onFlag";
        /// <summary>부대만 등록은 없음 — 용병은 닉네임 장수 + 그 부대 한 세트 (R-179).</summary>
        public const string SetOnly = "setOnly";
        /// <summary>닉네임 장수에게 부대가 없음 (병종 없음 · 0명, R-179).</summary>
        public const string NoAvatarUnit = "noAvatarUnit";
    }

    public sealed class HireListingResponse
    {
        public bool Ok { get; set; }
        /// <summary><see cref="HireReasons"/>.</summary>
        public string Reason { get; set; }
        public HireListing Listing { get; set; }
        /// <summary>추천 가격 (등록 화면 안내).</summary>
        public long RecommendedPrice { get; set; }
    }

    public sealed class HireListResponse
    {
        public List<HireListing> Listings { get; set; } = new List<HireListing>();
        /// <summary>요청한 계정의 지난 24시간 고용 수 / 하루 상한 (R-44).</summary>
        public int DailyUsed { get; set; }
        public int DailyMax { get; set; }
        /// <summary>등록 id → 다시 고용할 수 있는 시각 (대기 중인 것만).</summary>
        public Dictionary<string, long> CooldownUntil { get; set; } = new Dictionary<string, long>();
    }

    /// <summary>전투에 고용 하나: 등록 id·판, 부대면 인원.</summary>
    public sealed class HireUse
    {
        public string ListingId { get; set; }
        public long Version { get; set; }
        /// <summary>부대 고용 인원 (장수는 0).</summary>
        public long Count { get; set; }
    }

    /// <summary>우편 하나 (고용 보상 등). 받으면(mail.claim) 세이브 지갑에 더해진다.</summary>
    public sealed class Mail
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public string Resource { get; set; }
        public long Amount { get; set; }
        /// <summary>고용 보상이면 등록 id.</summary>
        public string ListingId { get; set; }
        /// <summary>영토 수입이면 지역 id.</summary>
        public string RegionId { get; set; }
        /// <summary>공성전 알림이면 공격자 계정.</summary>
        public string FromAccountId { get; set; }
        /// <summary>운영 선물이면 관리자가 적은 짧은 말 (없으면 null).</summary>
        public string Note { get; set; }
        public long CreatedAtUnixSeconds { get; set; }
    }

    public static class MailKinds
    {
        public const string HireReward = "hireReward";
        /// <summary>영토 수입 (차지한 지역에서 쌓인 자원, R-47). ListingId 칸 대신 RegionId.</summary>
        public const string TerritoryIncome = "territoryIncome";
        /// <summary>출석 보상 (하루 한 번, 서버 시각, R-112).</summary>
        public const string Attendance = "attendance";
        /// <summary>내 깃발이 공격받는다 (공성전 준비 시작, R-113): RegionId = 깃발 키, FromAccountId = 공격자, Amount 0 (받을 것 없음). 공성전이 끝나거나 취소되면 지워진다.</summary>
        public const string SiegeAlert = "siegeAlert";
        /// <summary>운영 선물 (관리자 페이지에서 보냄, docs/impl/admin.md): 자원 · 양 · Note. [받기] = mail.claim.</summary>
        public const string AdminGift = "adminGift";
        /// <summary>복귀 선물 (R-176): 오래 출석하지 않다 출석하면 (economy.json comeback). 자원 · 양.</summary>
        public const string Comeback = "comeback";
        /// <summary>쿠폰 보상 (R-197): 자원 · 양, Note = 쿠폰 코드.</summary>
        public const string Coupon = "coupon";
        /// <summary>연합장이 됨 (R-214): 앞 연합장이 넘겼거나 나감. Note = 연합 이름, Amount 0. [확인] = mail.read로 지운다.</summary>
        public const string AllianceLeader = "allianceLeader";
        /// <summary>깃발을 빼앗아 얻은 창고 (R-216): 자원 · 양 · RegionId. 전투 결과 화면이 곧바로 받는다.</summary>
        public const string TerritoryLoot = "territoryLoot";
        /// <summary>내 깃발을 빼앗김 (R-216): RegionId, Note = 잃은 창고 (<see cref="WriteAmounts"/>), Amount 0. [확인] = mail.read로 지운다.</summary>
        public const string FlagLost = "flagLost";

        /// <summary>받을 것 없이 읽고 지우는 우편 (mail.read).</summary>
        public static bool ReadOnly(string kind) => kind == AllianceLeader || kind == FlagLost;

        /// <summary>자원 · 양을 한 줄로 ("gold:16,supply:3000", 없으면 null) — 받을 것 없는 우편의 Note에 적는다.</summary>
        public static string WriteAmounts(IReadOnlyDictionary<string, long> amounts)
        {
            if (amounts == null || amounts.Count == 0) return null;
            var parts = new List<string>();
            foreach (var kv in amounts) parts.Add(kv.Key + ":" + kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return string.Join(",", parts);
        }

        /// <summary><see cref="WriteAmounts"/>를 되읽는다 (모르는 조각은 건너뜀).</summary>
        public static SortedDictionary<string, long> ReadAmounts(string note)
        {
            var sum = new SortedDictionary<string, long>(StringComparer.Ordinal);
            foreach (var part in (note ?? "").Split(','))
            {
                int at = part.IndexOf(':');
                if (at > 0 && long.TryParse(part.Substring(at + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long v) && v > 0) sum[part.Substring(0, at)] = v;
            }
            return sum;
        }
    }

    /// <summary>출석 결과 (R-112). 받았으면 Mail이 우편함에 들어가 있다.</summary>
    public sealed class AttendanceResponse
    {
        /// <summary>받음 / already(오늘 이미) / off(출석 없음).</summary>
        public string Result { get; set; }
        /// <summary>받은 날의 차례 (0부터), 보낸 우편 (받기는 우편 목록에서: 서버는 Id를 우편함에 넣을 때 정한다).</summary>
        public int Index { get; set; }
        public Mail Mail { get; set; }
        /// <summary>이번 출석에 복귀 선물(R-176)도 보냈나.</summary>
        public bool Comeback { get; set; }
        /// <summary>다음 하루가 시작하는 시각 (unix 초, 화면 남은 시간용).</summary>
        public long NextDayAtUnixSeconds { get; set; }
    }

    /// <summary>가짜 계정 지우기 답 (R-181).</summary>
    public sealed class AltDeleteResponse
    {
        public bool Ok { get; set; }
    }

    /// <summary>쿠폰 쓰기 (R-197).</summary>
    public sealed class CouponRequest
    {
        public string Code { get; set; }
    }

    public sealed class CouponReward
    {
        public string Resource { get; set; }
        public long Amount { get; set; }
    }

    public sealed class CouponResponse
    {
        /// <summary>ok · unknown(없는 코드) · used(이 계정이 이미 씀) · expired(기한 지남) · soldOut(전체 횟수 다 참).</summary>
        public string Result { get; set; }
        /// <summary>보낸 보상 (우편으로 감, 받기는 우편 목록에서).</summary>
        public List<CouponReward> Rewards { get; set; } = new List<CouponReward>();
    }

    public static class CouponResults
    {
        public const string Ok = "ok";
        public const string Unknown = "unknown";
        public const string Used = "used";
        public const string Expired = "expired";
        public const string SoldOut = "soldOut";
        /// <summary>관리자 만들기 거절: 코드 모양 · 보상.</summary>
        public const string BadCode = "badCode";
        public const string BadReward = "badReward";
    }

    public static class AttendanceResults
    {
        public const string Ok = "ok";
        public const string Already = "already";
        public const string Off = "off";
        /// <summary>상태 보기(R-185)만: 오늘 아직 안 받음, Index = 오늘 받을 차례.</summary>
        public const string Ready = "ready";
    }






    public sealed class MailListResponse
    {
        public List<Mail> Mail { get; set; } = new List<Mail>();
    }

    public static class VerdictReasons
    {
        public const string Ok = "ok";
        public const string StaleSave = "staleSave";
        public const string BadSortie = "badSortie";
        public const string Mismatch = "mismatch";
        /// <summary>기기 행동을 서버 세이브에 적용할 수 없음 (R-41).</summary>
        public const string BadAction = "badAction";
        /// <summary>기록 시각이 허용 범위 밖 (서버 세이브 시각보다 이르거나, 미래이거나, 너무 오래됨, R-42).</summary>
        public const string BadTime = "badTime";
        /// <summary>고용 제한 (하루 고용 수, 같은 등록 대기시간, R-44).</summary>
        public const string HireLimit = "hireLimit";
    }

    public sealed class BattleVerdict
    {
        public bool Valid { get; set; }
        /// <summary><see cref="VerdictReasons"/>.</summary>
        public string Reason { get; set; }
        public string Hash { get; set; }
        public long Ticks { get; set; }
        public string Winner { get; set; }
        /// <summary>반영한 뒤의 세이브 (Valid일 때). 기기는 이것을 받아 쓴다.</summary>
        public CloudSave Save { get; set; }
        /// <summary>깃발전 수비 남은 병력 (R-193): 수비 부대 id("D1_슬롯") → 남은 인원. 수비가 이기면 깃발 수비 사본에 반영. 깃발전이 아니면 null.</summary>
        public Dictionary<string, long> DefenseLeft { get; set; }
    }

    /// <summary>기기 행동 종류 (verification R-41). 새 행동은 종류를 더하고 처리기를 등록한다.</summary>
    public static class ActionKinds
    {
        public const string FormationSave = "formation.save";
        public const string FormationRemovePreset = "formation.removePreset";
        /// <summary>장수 부대 정하기 (R-174): GeneralId · UnitId · Count(인원) · Formation(없으면 지금 진형).</summary>
        public const string UnitAssign = "unit.assign";
        /// <summary>장수 부대 진형만 (R-174): GeneralId · Formation.</summary>
        public const string UnitFormation = "unit.formation";
        /// <summary>장수 부대 자동 편성 (R-174): GeneralId.</summary>
        public const string UnitAuto = "unit.auto";
        /// <summary>군단 전용 지형 (R-175): Situation = 군단 키 (null = 1군단) · Terrain (null · 빈 값 = 전용 없음).</summary>
        public const string ArmyTerrain = "army.terrain";
        /// <summary>군단 만들기 (R-175 고침): 비어 있는 가장 작은 번호로 빈 군단, 계급의 군단 개수까지.</summary>
        public const string ArmyAdd = "army.add";
        public const string SkillBookBuy = "skillBook.buy";
        public const string SkillLearn = "skill.learn";
        public const string UnitConscript = "unit.conscript";
        public const string UnitRecruit = "unit.recruit";
        public const string UnitHeal = "unit.heal";
        /// <summary>장수 바로 치료 (R-189): GeneralId, 경상 · 중상을 엽전(남은 시간 올림 × campaign.json injury.healGoldPerHourLeft)으로. 시각 = 행동 시각.</summary>
        public const string GeneralHeal = "general.heal";
        /// <summary>
        /// 깃발 병력 옮기기 (R-194 · R-195): FlagKey · GeneralId · UnitId(집 병종 묶음) · Count = 깃발로 보낼 인원(+, 충원) 또는 집으로 돌릴 인원(−, 줄이기). 곡식은 들지 않는다.
        /// 기기 = 집 병력만 바꿈 (+면 남는 예비에서 뺌, −면 더함). 서버는 그 깃발 군단(내 것 · 공격받는 중 아님 · FromHome · 같은 묶음 · 결과 1 ≤ 인원 ≤ 통솔 한도)을 보고, 세이브가 저장되면 깃발 인원을 바꾼다.
        /// </summary>
        public const string FlagTroops = "flag.troops";
        public const string UnitCreate = "unit.create";
        public const string UnitDisband = "unit.disband";
        /// <summary>병사 해산 (R-177): UnitId · Count명을 내보낸다 (병력에서, 부상병은 그대로). 장수 부대는 남는 병력이 모자랄 때만 줄어듦.</summary>
        public const string UnitDismiss = "unit.dismiss";
        /// <summary>우편 받기: MailId, Resource(SkillId 칸 대신 PayWith), Count = 양. 서버는 우편이 있는지 먼저 확인한다.</summary>
        public const string MailClaim = "mail.claim";
        /// <summary>받을 것 없는 우편을 읽고 지우기 (R-214): MailId. 서버는 <see cref="MailKinds.ReadOnly"/> 우편인지 확인한다.</summary>
        public const string MailRead = "mail.read";
        /// <summary>장수 도감 수집 보상 받기 (R-215): Grade = 등급 id. 그 등급의 다음 단계 하나.</summary>
        public const string CollectionClaim = "codex.collect";
        /// <summary>장수 모집: BannerId, Count(1·10), Seed (R-51).</summary>
        public const string GachaDraw = "gacha.draw";
        /// <summary>무료 모집 1회: BannerId, Seed, DoneAtUnixSeconds (R-100). 하루 freeDaily번.</summary>
        public const string GachaFree = "gacha.free";
        /// <summary>부대 훈련: UnitId (R-52).</summary>
        public const string UnitTrain = "unit.train";
        /// <summary>병종 승급: UnitId, TroopType = 승급할 병종 (R-52).</summary>
        public const string UnitPromote = "unit.promote";
        /// <summary>장수 한계 돌파 (GeneralId, R-57): 조각으로 레벨 상한을 올린다.</summary>
        public const string GeneralLimitBreak = "general.limitBreak";
        /// <summary>연습 대결 (GeneralId·ContestId·OpponentId·Seed·Choices, R-59): 서버가 같은 시드·선택으로 다시 돌려 전적·보상을 반영한다.</summary>
        public const string ContestPractice = "contest.practice";
        /// <summary>처음 안내를 봤다 (GuideId, R-62). guide.reset은 본 기록을 모두 지운다 (설정의 "안내 다시 보기").</summary>
        public const string GuideSeen = "guide.seen";
        public const string GuideReset = "guide.reset";
        /// <summary>결제 상품 받기 (ProductId, Receipt, R-64): 서버가 영수증을 검증한 뒤에만 반영한다.</summary>
        public const string StorePurchase = "store.purchase";
        /// <summary>결제 복원 (ProductId, Receipt, R-117): 영구 상품만. 서버가 영수증을 다시 확인하고, 세이브에 없으면 반영 · 있으면 그대로 (지급 없이 성공).</summary>
        public const string StoreRestore = "store.restore";
        /// <summary>잡은 적 장수 등용 시도 (GeneralId, Seed, R-66): 성공하면 아군 장수, 실패하면 재시도 대기(또는 해방).</summary>
        public const string PrisonerRecruit = "prisoner.recruit";
        /// <summary>잡은 적 장수 해방 (GeneralId, R-66): 해방 보상.</summary>
        public const string PrisonerRelease = "prisoner.release";
        /// <summary>개발 행동 접두어 (R-86). 서버는 마스터 계정의 것만 받는다.</summary>
        public const string DevPrefix = "dev.";
        /// <summary>자원 지급 (마스터): PayWith = 자원 id, Count = 양 (1 ~ 10억).</summary>
        public const string DevGrant = "dev.grant";
        /// <summary>모든 스텝 깬 것으로 (마스터, 보상 없음).</summary>
        /// <summary>장수 주기 (마스터): GeneralId (없는 장수만, "*" = 아직 없는 모든 장수).</summary>
        public const string DevGiveGeneral = "dev.giveGeneral";
        /// <summary>계급(계정 레벨) 바꾸기: Count = 더할 양 (음수면 내림), 1 ~ 최대 안으로 (army-v2.md 2장).</summary>
        public const string DevLordLevel = "dev.lordLevel";
        /// <summary>닉네임 장수 만들기 (hiring-v2.md 2장, R-98): 없으면 avatar 틀로 합류. 예전 세이브용 (새 게임은 처음 지급에 있음).</summary>
        public const string AvatarCreate = "avatar.create";

        /// <summary>치장 사기 (CosmeticId, R-108): 엽전 · 금괴로.</summary>
        public const string CosmeticBuy = "cosmetic.buy";
        /// <summary>치장 입히기 (TroopType = 계열 id, Situation = 종류 armor/horse, CosmeticId = 치장 id, 없으면 벗기, R-108).</summary>
        public const string CosmeticEquip = "cosmetic.equip";

        /// <summary>자원 교환 (R-112): PayWith = 내는 자원, Situation = 받는 자원, Count = 내는 양. 하루 한도는 DoneAtUnixSeconds의 날로 센다.</summary>
        public const string Exchange = "economy.exchange";
        /// <summary>금괴로 스킬 얻기 조건 해금 (SkillId, R-112).</summary>
        public const string SkillUnlockLearn = "skill.unlockLearn";

        public static bool IsDev(string kind) => kind != null && kind.StartsWith(DevPrefix, System.StringComparison.Ordinal);

        /// <summary>
        /// 무작위를 서버가 정하는 행동 (모집 · 무료 모집 · 포로 등용, 2026-12-06 검토 7-3): 기기가 보낸 시드를 서버가 자기 값과 섞어 쓴다
        /// (기기가 좋은 시드를 고르지 못하게). 온라인이면 기기는 먼저 적용하지 않고 보내서, 서버가 쓴 시드(<see cref="ActionVerdict.Seeds"/>)로 결과를 본다.
        /// </summary>
        public static bool ServerSeeded(string kind) => kind == GachaDraw || kind == GachaFree || kind == PrisonerRecruit;
    }

    /// <summary>편성 저장 행동의 군단 하나 (캠페인 편성과 같은 내용).</summary>
    public sealed class ActionCorps
    {
        public string GeneralId { get; set; }
        public string Formation { get; set; }
        public string Role { get; set; }
        /// <summary>예전 칸 편성 (칸 id → 부대 id). 새 편성은 Picks (army-v2.md).</summary>
        public Dictionary<string, string> Slots { get; set; } = new Dictionary<string, string>();
        /// <summary>병종 칸: 병종 묶음 id → 인원 (차례대로).</summary>
        public List<ActionPick> Picks { get; set; } = new List<ActionPick>();
        public int? BoardRow { get; set; }
        public int? BoardCol { get; set; }
        public bool Commander { get; set; }
    }

    /// <summary>편성 행동의 병종 칸 하나.</summary>
    public sealed class ActionPick
    {
        public string UnitId { get; set; }
        public long Troops { get; set; }
        public bool Hired { get; set; }
    }

    /// <summary>
    /// 전투 밖에서 기기가 한 행동 하나 (편성 저장, 스킬북 구매·습득, 징병·모병·치료, 부대 창설·해산).
    /// 서버는 세이브를 통째로 받지 않고 같은 규칙 코드로 행동을 다시 적용한다 (R-41). 종류마다 쓰는 칸만 채운다.
    /// </summary>
    public sealed class PlayerAction
    {
        /// <summary><see cref="ActionKinds"/>.</summary>
        public string Kind { get; set; }
        /// <summary>편성: 상황 id (null = 기본 편성).</summary>
        public string Situation { get; set; }
        public List<ActionCorps> Corps { get; set; }
        public string GeneralId { get; set; }
        /// <summary>등급 id (codex.collect, R-215).</summary>
        public string Grade { get; set; }
        public string SkillId { get; set; }
        public string UnitId { get; set; }
        public string TroopType { get; set; }
        public long Count { get; set; }
        /// <summary>치료 비용: supply / gold. 우편 받기: 받는 자원.</summary>
        public string PayWith { get; set; }
        /// <summary>우편 받기: 우편 id.</summary>
        public string MailId { get; set; }
        /// <summary>모집: 모집 id, 시드 (서버가 있으면 서버가 자기 값과 섞어 정한다 — <see cref="ActionKinds.ServerSeeded"/>).</summary>
        public string BannerId { get; set; }
        public ulong Seed { get; set; }
        /// <summary>연습 대결: 대결 id (duel/debate), 상대 id, 내가 고른 행동 차례 (R-59).</summary>
        public string ContestId { get; set; }
        public string OpponentId { get; set; }
        public List<string> Choices { get; set; }
        /// <summary>연습 대결: 끝나기 전에 나감 = 물러남으로 진다 (Choices = 나갈 때까지 고른 것).</summary>
        public bool Quit { get; set; }
        /// <summary>처음 안내 id (R-62).</summary>
        public string GuideId { get; set; }
        /// <summary>결제: 상품 id, 스토어 영수증 (R-64).</summary>
        public string ProductId { get; set; }
        public string Receipt { get; set; }
        /// <summary>치장 id (R-108).</summary>
        public string CosmeticId { get; set; }
        /// <summary>지형 id (army.terrain, R-175).</summary>
        public string Terrain { get; set; }
        /// <summary>진형 id (unit.assign · unit.formation, R-174).</summary>
        public string Formation { get; set; }
        /// <summary>깃발 키 (flag.refill, R-194).</summary>
        public string FlagKey { get; set; }
        /// <summary>행동한 시각 (서버 시각 기준 unix 초, 0 = 지금, R-42).</summary>
        public long DoneAtUnixSeconds { get; set; }
    }

    /// <summary>행동 묶음 제출: 이 세이브 위에서 차례로 했다.</summary>
    public sealed class ActionSubmission
    {
        public long BaseRevision { get; set; }
        public List<PlayerAction> Actions { get; set; } = new List<PlayerAction>();
    }

    public sealed class ActionVerdict
    {
        public bool Valid { get; set; }
        /// <summary><see cref="VerdictReasons"/> (ok / staleSave / badAction).</summary>
        public string Reason { get; set; }
        /// <summary>적용하지 못한 첫 행동의 순번 (없으면 -1). 하나라도 실패하면 아무것도 반영하지 않는다.</summary>
        public int FailedIndex { get; set; } = -1;
        /// <summary>반영한 뒤의 세이브 (Valid), 아니면 서버에 있는 세이브.</summary>
        public CloudSave Save { get; set; }
        /// <summary>서버가 실제로 쓴 시드 (Valid일 때, 보낸 행동과 같은 차례 · 서버가 정하지 않는 행동은 0). 없으면 null.</summary>
        public List<ulong> Seeds { get; set; }
    }

    /// <summary>
    /// 온라인 서비스 경계 (structure.md 5장 "서버", dev-rules 4장). 구현: off(서버 없음) / fake(기기 안) / 실제(HTTP·백엔드 SDK).
    /// 꺼져 있어도 게임은 기기 세이브로 동작한다. 콜백은 실패하면 null.
    /// </summary>
    public interface IOnlineService
    {
        bool IsAvailable { get; }

        /// <summary>내 용병이 고용된 전투의 녹화 (R-120, 등록 Recent의 ReplayId). 없거나 볼 수 없으면 null.</summary>
        void GetHireReplay(string id, Action<HireReplayResponse> done);
        string AccountId { get; }
        void SignIn(Action<bool> done);
        void GetTime(Action<ServerTimeResponse> done);
        /// <summary>버전 확인 · 점검 안내 (R-118, 인증 없음). 닿지 않으면 null (그대로 시작).</summary>
        void GetStatus(Action<ServerStatusResponse> done);
        /// <summary>운영 켜고 끄기 (R-122, 인증 없음). 닿지 않으면 null (데이터 그대로).</summary>
        void GetContent(Action<ContentToggles> done);
        void LoadSave(Action<CloudSave> done);
        void SubmitBattle(BattleSubmission submission, Action<BattleVerdict> done);
        void SubmitActions(ActionSubmission submission, Action<ActionVerdict> done);

        // ---- 고용·우편 (R-43). 서버에 닿지 않으면 null ----
        /// <param name="kind">general / unit / null = 전부.</param>
        void GetListings(string kind, Action<HireListResponse> done);
        void RegisterHire(HireListingRequest request, Action<HireListingResponse> done);
        /// <summary>해제: 되면 true, 아니면 false, 닿지 않으면 null.</summary>
        void Unregister(string listingId, Action<bool?> done);
        void GetMail(Action<MailListResponse> done);
        /// <summary>출석 (하루 한 번, 서버 시각, R-112): 받으면 보상 우편. 닿지 않으면 null.</summary>
        void CheckIn(Action<AttendanceResponse> done);
        /// <summary>출석 상태 보기 (R-185, 받지 않음): ready(오늘 받을 차례) · already(오늘 받은 차례) · off. 닿지 않으면 null.</summary>
        void AttendanceStatus(Action<AttendanceResponse> done);
        /// <summary>쿠폰 쓰기 (R-197): 되면 보상 우편. 닿지 않으면 null.</summary>
        void RedeemCoupon(string code, Action<CouponResponse> done);
        /// <summary>푸시 알림 설정 읽기 · 저장 (R-119). 닿지 않으면 null.</summary>
        void GetPushSettings(Action<PushSettings> done);
        void SetPushSettings(PushSettings settings, Action<PushSettings> done);
        /// <summary>기기 푸시 토큰 등록 · 지우기 (R-119). 되면 true, 닿지 않으면 null.</summary>
        void RegisterPushToken(PushTokenRequest request, Action<bool?> done);

        // ---- 계정 (닿지 않으면 null) ----
        void GetProfile(Action<ProfileResponse> done);
        void SetNickname(string nickname, Action<NicknameResponse> done);
        /// <summary>닉네임 미리 확인 (H7): Ok = 쓸 수 있음, 아니면 Reason badName / taken. 저장 때도 서버가 다시 확인한다. 닿지 않으면 null.</summary>
        void CheckNickname(string nickname, Action<NicknameResponse> done);
        /// <summary>계정 삭제 요청 (R-102). 닿지 않으면 null.</summary>
        void DeleteAccount(Action<DeleteAccountResponse> done);
        /// <summary>지금 계정에 구글(Firebase ID 토큰)을 붙인다 (R-105). 닿지 않으면 null.</summary>
        void LinkFirebase(string idToken, Action<LinkResponse> done);
        /// <summary>계정 id들 → 닉네임.</summary>
        void GetNames(IReadOnlyCollection<string> accountIds, Action<NamesResponse> done);

        /// <summary>영토 주인 목록 (닿지 않으면 null).</summary>
        void GetTerritory(Action<TerritoryResponse> done);
        /// <summary>내 장수들의 수비 · 깃발 기록 (R-217). 닿지 않으면 null.</summary>
        void GetFlagRecords(Action<FlagRecordResponse> done);
        /// <summary>
        /// 지도 보기 (db.md 8.1 약한 곳 2): 보는 가운데("위도,경도") · 반경(m) 안 깃발 + 내 깃발 + 연합원 깃발만. 서버가 반경이 너무 크면 전체.
        /// 가짜 · 오프라인은 <see cref="GetTerritory"/>와 같다.
        /// </summary>
        void GetTerritoryAround(string at, long radiusM, Action<TerritoryResponse> done);
        /// <summary>내 지역의 쌓인 수입을 우편으로 (보낸 우편, 닿지 않으면 null).</summary>
        void CollectTerritory(Action<MailListResponse> done);
        /// <summary>깃발 · 지역 하나만 수입 받기 (지도에서 깃발마다). 서버에 닿지 않으면 null.</summary>
        void CollectFlag(string regionId, Action<MailListResponse> done);
        /// <summary>내 지역에 수비 편성 등록 (닿지 않으면 null).</summary>
        void RegisterDefense(DefenseRequest request, Action<DefenseResponse> done);
        /// <summary>깃발 꽂기 (R-96, 닿지 않으면 null).</summary>
        void PlantFlag(PlantRequest request, Action<PlantResponse> done);
        /// <summary>깃발에서 장수 회수 (R-109). 서버에 닿지 않으면 null.</summary>
        void RecallFlag(RecallRequest request, Action<RecallResponse> done);
        /// <summary>내 깃발의 수비판 저장 (R-167). 서버에 닿지 않으면 null.</summary>
        void SetFlagBoard(FlagBoardRequest request, Action<PlantResponse> done);
        /// <summary>개발 · 마스터 (R-169): 내 위치 둘레에 시험용 적 깃발 몇 개. 마스터가 아니거나 닿지 않으면 null.</summary>
        void DevSeedFlags(DevSeedRequest request, Action<TerritoryResponse> done);
        /// <summary>공성전 준비 시작 (R-113): 서버가 시각을 기록하고 수비자에게 알림 우편. 닿지 않으면 null.</summary>
        void StartSiege(SiegeRequest request, Action<SiegeResponse> done);
        /// <summary>준비 중 공격 취소: 되면 true, 아니면 false, 닿지 않으면 null.</summary>
        void CancelSiege(string flagKey, Action<bool?> done);

        // ---- 연합 (R-49). 닿지 않으면 null ----
        void GetAlliances(Action<AllianceListResponse> done);
        void CreateAlliance(string name, Action<AllianceResponse> done);
        void JoinAlliance(string allianceId, Action<AllianceResponse> done);
        void LeaveAlliance(Action<AllianceResponse> done);
        void ManageAlliance(AllianceManageRequest request, Action<AllianceResponse> done);
    }

    /// <summary>서버 없음: 모든 요청이 곧바로 실패(null). 게임은 기기 세이브만 쓴다.</summary>
    public sealed class OfflineOnlineService : IOnlineService
    {
        public bool IsAvailable => false;
        public string AccountId => null;
        public void SignIn(Action<bool> done) => done?.Invoke(false);
        public void GetTime(Action<ServerTimeResponse> done) => done?.Invoke(null);
        public void GetStatus(Action<ServerStatusResponse> done) => done?.Invoke(null);
        public void GetContent(Action<ContentToggles> done) => done?.Invoke(null);
        public void LoadSave(Action<CloudSave> done) => done?.Invoke(null);
        public void SubmitBattle(BattleSubmission submission, Action<BattleVerdict> done) => done?.Invoke(null);
        public void SubmitActions(ActionSubmission submission, Action<ActionVerdict> done) => done?.Invoke(null);
        public void GetListings(string kind, Action<HireListResponse> done) => done?.Invoke(null);
        public void RegisterHire(HireListingRequest request, Action<HireListingResponse> done) => done?.Invoke(null);
        public void Unregister(string listingId, Action<bool?> done) => done?.Invoke(null);
        public void GetMail(Action<MailListResponse> done) => done?.Invoke(null);
        public void CheckIn(Action<AttendanceResponse> done) => done?.Invoke(null);
        public void AttendanceStatus(Action<AttendanceResponse> done) => done?.Invoke(null);
        public void RedeemCoupon(string code, Action<CouponResponse> done) => done?.Invoke(null);
        public void GetPushSettings(Action<PushSettings> done) => done?.Invoke(null);
        public void SetPushSettings(PushSettings settings, Action<PushSettings> done) => done?.Invoke(null);
        public void RegisterPushToken(PushTokenRequest request, Action<bool?> done) => done?.Invoke(null);
        public void GetTerritory(Action<TerritoryResponse> done) => done?.Invoke(null);
        public void GetFlagRecords(Action<FlagRecordResponse> done) => done?.Invoke(null);
        public void GetTerritoryAround(string at, long radiusM, Action<TerritoryResponse> done) => done?.Invoke(null);
        public void GetProfile(Action<ProfileResponse> done) => done?.Invoke(null);
        public void SetNickname(string nickname, Action<NicknameResponse> done) => done?.Invoke(null);
        public void CheckNickname(string nickname, Action<NicknameResponse> done) => done?.Invoke(null);
        public void DeleteAccount(Action<DeleteAccountResponse> done) => done?.Invoke(null);
        public void LinkFirebase(string idToken, Action<LinkResponse> done) => done?.Invoke(null);
        public void GetNames(IReadOnlyCollection<string> accountIds, Action<NamesResponse> done) => done?.Invoke(null);
        public void CollectTerritory(Action<MailListResponse> done) => done?.Invoke(null);
        public void CollectFlag(string regionId, Action<MailListResponse> done) => done?.Invoke(null);
        public void RegisterDefense(DefenseRequest request, Action<DefenseResponse> done) => done?.Invoke(null);
        public void PlantFlag(PlantRequest request, Action<PlantResponse> done) => done?.Invoke(null);
        public void RecallFlag(RecallRequest request, Action<RecallResponse> done) => done?.Invoke(null);
        public void SetFlagBoard(FlagBoardRequest request, Action<PlantResponse> done) => done?.Invoke(null);
        public void DevSeedFlags(DevSeedRequest request, Action<TerritoryResponse> done) => done?.Invoke(null);
        public void StartSiege(SiegeRequest request, Action<SiegeResponse> done) => done?.Invoke(null);
        public void CancelSiege(string flagKey, Action<bool?> done) => done?.Invoke(null);
        public void GetAlliances(Action<AllianceListResponse> done) => done?.Invoke(null);
        public void CreateAlliance(string name, Action<AllianceResponse> done) => done?.Invoke(null);
        public void JoinAlliance(string allianceId, Action<AllianceResponse> done) => done?.Invoke(null);
        public void LeaveAlliance(Action<AllianceResponse> done) => done?.Invoke(null);
        public void ManageAlliance(AllianceManageRequest request, Action<AllianceResponse> done) => done?.Invoke(null);
        public void GetHireReplay(string id, Action<HireReplayResponse> done) => done?.Invoke(null);
    }

    /// <summary>온라인 메시지 JSON 설정 (기기·서버 공통). Fix는 원본 정수로.</summary>
    public static class OnlineJson
    {
        public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            Converters = { new FixRawConverter() },
            NullValueHandling = NullValueHandling.Ignore,
            FloatParseHandling = FloatParseHandling.Decimal,
        };

        public static string Write(object o) => JsonConvert.SerializeObject(o, Settings);
        public static T Read<T>(string json) => JsonConvert.DeserializeObject<T>(json, Settings);

        private sealed class FixRawConverter : JsonConverter<Fix>
        {
            public override void WriteJson(JsonWriter writer, Fix value, JsonSerializer serializer) => writer.WriteValue(value.Raw);
            public override Fix ReadJson(JsonReader reader, Type objectType, Fix existingValue, bool hasExistingValue, JsonSerializer serializer) =>
                Fix.FromRaw(Convert.ToInt64(reader.Value));
        }
    }
}
