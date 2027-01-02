using System.Collections.Generic;
using System.Linq;
using Game.Campaign.Roster;
using Game.Flow;
using Game.Foundation.Geo;
using Game.Online;
using Game.Territory;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>영토 깃발 (territory-v2.md 2장, verification R-96 깃발 꽂기 · R-97 공성전 · 깃발 수입).</summary>
    public class TerritoryFlagTests
    {
        private const string Here = "37.5665,126.978";
        private const long Now = 1_800_000_000;
        private static TerritoryDefs Defs => TerritoryDefs.Load(Kit.Source);
        private static FlagDefs Flags => Defs.Flags;

        private static PlantRequest Req(string general, string target = null) => new PlantRequest { Location = Here, Target = target, GeneralId = general };

        private static TerritoryOwner Other(string account, string at, long radius, long protectedUntil = 0)
        {
            GeoPoint.TryParse(at, out var p);
            return new TerritoryOwner { RegionId = FlagDefs.KeyOf(Flags.CellOf(p)), OwnerAccountId = account, GeneralId = "x", RadiusM = radius, ProtectedUntilUnixSeconds = protectedUntil, SinceUnixSeconds = Now, CollectedUnixSeconds = Now };
        }

        [Fact(DisplayName = "R-96 칸 맞춤: 같은 칸의 점은 같은 가운데, 키로 오가며, 음수 좌표도 아래로 내림")]
        public void CellSnapping()
        {
            var f = Flags;
            Assert.Equal(f.CellOf(new GeoPoint(37_566_500, 126_978_000)), f.CellOf(new GeoPoint(37_566_100, 126_977_500)));
            var c = f.CellOf(new GeoPoint(37_566_500, 126_978_000));
            Assert.Equal(0, (c.LatE6 - f.CellLatE6 / 2) % f.CellLatE6);
            Assert.True(FlagDefs.TryParseKey(FlagDefs.KeyOf(c), out var back));
            Assert.Equal(c, back);
            var neg = f.CellOf(new GeoPoint(-100, -100));
            Assert.Equal(-f.CellLatE6 / 2, neg.LatE6);
            Assert.False(FlagDefs.TryParseKey("flag:abc", out _));
            // 키의 숫자는 기기 언어 설정과 무관 (검토 7-19): 음수 기호가 다른 문화권에서도 같은 키 · 다시 읽힘
            var was = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                var odd = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
                odd.NumberFormat.NegativeSign = "~";
                System.Globalization.CultureInfo.CurrentCulture = odd;
                string key = FlagDefs.KeyOf(neg);
                Assert.DoesNotContain("~", key);
                Assert.Contains("-", key);
                Assert.True(FlagDefs.TryParseKey(key, out var negBack));
                Assert.Equal(neg, negBack);
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = was; }
        }

        [Fact(DisplayName = "R-96 거리: 위도 0.0089도(약 991m)는 1km 안, 0.0091도(약 1,013m)는 밖")]
        public void Distance()
        {
            var f = Flags;
            var a = new GeoPoint(37_566_500, 126_978_000);
            Assert.True(f.Within(a, new GeoPoint(37_575_400, 126_978_000), 1000));
            Assert.False(f.Within(a, new GeoPoint(37_575_600, 126_978_000), 1000));
        }

        [Fact(DisplayName = "R-110 닉네임 장수를 깃발에 꽂으면 그 계정의 용병 등록(장수·부대)이 깃발 까닭(onFlag)으로 거절, 회수하면 다시 된다")]
        public void AvatarOnFlagBlocksHire()
        {
            var state = Kit.Veteran();
            state.Compositions.Add(new CorpsComposition { GeneralId = AvatarGeneral.GeneralId, Formation = "square", Role = "rear", Picks = { new TroopPick { UnitId = "cavalry", Troops = 1000 } } });
            var owners = new Dictionary<string, TerritoryOwner>();
            var plant = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req(AvatarGeneral.GeneralId), Now);
            Assert.True(plant.Ok, plant.Reason);
            owners[plant.Flag.RegionId] = plant.Flag;
            var busy = TerritoryFlags.GeneralsOnFlags(owners, "me");
            Assert.Contains(AvatarGeneral.GeneralId, busy);
            Assert.Empty(TerritoryFlags.GeneralsOnFlags(owners, "someoneElse"));
            var rules = new HireRules(Kit.D);
            var gen = new HireListingRequest { Kind = HireKinds.General, GeneralId = AvatarGeneral.GeneralId, Price = 1, PayWith = "gold" };
            Assert.Equal(HireReasons.OnFlag, rules.Register(state, gen, 0, busy).Reason);
            Assert.True(TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = plant.Flag.RegionId }, Now + 10, (w, m) => { }).Ok); // 회수 (깃발이 거두어지고 병사는 집으로, R-195)
            Assert.True(rules.Register(state, gen, 0, TerritoryFlags.GeneralsOnFlags(owners, "me")).Ok);
        }

        [Fact(DisplayName = "R-96 꽂기: 빈 땅이면 그 칸에 깃발 (반지름 = 계급, 수비 = 그 장수 군단 하나)")]
        public void PlantEmpty()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var r = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a"), Now);
            Assert.True(r.Ok, r.Reason);
            Assert.Equal(10000, r.Flag.RadiusM); // 대장군
            Assert.Equal("general_a", r.Flag.GeneralId);
            Assert.Single(r.Flag.Defense.Corps);
            Assert.Equal(1, r.Flag.Defense.Version);
            Assert.True(owners.ContainsKey(r.Flag.RegionId));
        }

        [Fact(DisplayName = "R-96 장수: 없으면 noGeneral, 다른 깃발에 있거나 출전 못 하면(중상 · 포로) generalBusy, 군단에도 없고 부대도 없으면 notInFormation, R-178 미편성이라도 부대가 있으면 꽂힘")]
        public void GeneralChecks()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            Assert.Equal(PlantReasons.NoGeneral, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("nobody"), Now).Reason);
            Assert.True(TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a"), Now).Ok);
            Assert.Equal(PlantReasons.GeneralBusy, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a", "37.57,126.98"), Now).Reason);
            state.FindGeneral("general_b").Status = GeneralStatus.SeriousInjury;
            Assert.Equal(PlantReasons.GeneralBusy, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_b", "37.57,126.98"), Now).Reason);
            var unitC = GeneralUnits.Of(state, "general_c");
            state.Compositions.RemoveAll(c => c.GeneralId == "general_c");
            Assert.Equal(PlantReasons.NotInFormation, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_c", "37.57,126.98"), Now).Reason);
            // R-178: 어느 군단에도 없어도 자기 부대가 있으면 그 부대로 꽂힘
            state.GeneralUnits["general_c"] = new GeneralUnit { UnitId = unitC.UnitId, Troops = unitC.Troops, Formation = unitC.Formation };
            var r = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_c", "37.57,126.98"), Now);
            Assert.True(r.Ok, r.Reason);
            Assert.Single(r.Flag.Defense.Corps);
        }

        /// <summary>데이터 위에 파일 몇 개를 덮어쓴 자료 (지도 칸 시험용).</summary>
        private sealed class Overlay : Game.Data.Json.IDataSource
        {
            private readonly Game.Data.Json.IDataSource _base;
            private readonly Dictionary<string, string> _files;
            public Overlay(Game.Data.Json.IDataSource b, Dictionary<string, string> files) { _base = b; _files = files; }
            public bool Exists(string path) => _files.ContainsKey(path) || _base.Exists(path);
            public string ReadText(string path) => _files.TryGetValue(path, out var t) ? t : _base.ReadText(path);
        }

        [Fact(DisplayName = "R-173 물: 호수 고리 안 · 강 가운데 선에서 riverBufferM 안에는 꽂을 수 없음 (water), 그 밖은 꽂힘")]
        public void NoPlantOnWater()
        {
            // 서울 근처 칸(ne_12_30)을 작은 시험 칸으로: 호수 = 경도 126.99 ~ 127.01 · 위도 37.59 ~ 37.61 네모, 강 = 위도 37.55 동서 선
            var tile = "{\"land\":[],\"lake\":[[1269900,375900,200,0,0,200,-200,0]],\"river\":[[1269500,375500,1000,0]]}";
            var defs = TerritoryDefs.Load(new Overlay(Kit.Source, new Dictionary<string, string> { [GeoTiles.FileOf(12, 30)] = tile }));
            var fd = defs.Flags;
            Assert.Equal(150, fd.RiverBufferM);
            GeoPoint P(string s) { GeoPoint.TryParse(s, out var p); return p; }
            Assert.True(fd.IsWater(P("37.600,127.000")));   // 호수 안
            Assert.False(fd.IsWater(P("37.620,127.000")));  // 호수 밖
            Assert.True(fd.IsWater(P("37.551,127.000")));   // 강에서 약 110m
            Assert.False(fd.IsWater(P("37.553,127.000")));  // 강에서 약 330m
            Assert.False(fd.IsWater(P("37.551,127.060")));  // 강 끝을 지나 동쪽 (약 900m)

            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            PlantRequest At(string g, string p) => new PlantRequest { Location = p, GeneralId = g };
            Assert.Equal(PlantReasons.Water, TerritoryFlags.Plant(defs, Kit.D, state, "me", null, owners, At("general_a", "37.600,127.000"), Now).Reason);
            Assert.Equal(PlantReasons.Water, TerritoryFlags.Plant(defs, Kit.D, state, "me", null, owners, At("general_a", "37.5505,127.000"), Now).Reason);
            Assert.Empty(owners);
            Assert.True(TerritoryFlags.Plant(defs, Kit.D, state, "me", null, owners, At("general_a", "37.620,127.000"), Now).Ok);
            Assert.True(Kit.D.Strings.ContainsKey("ui.terr.plant.water"));
        }

        [Fact(DisplayName = "R-96 범위: 꽂는 곳은 내 위치에서 계급 반지름 안 (십부장 1km), R-180 마스터는 범위 밖도")]
        public void Range()
        {
            var state = Kit.Veteran();
            state.LordLevel = 1;
            var owners = new Dictionary<string, TerritoryOwner>();
            Assert.Equal(PlantReasons.OutOfRange, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a", "37.5865,126.978"), Now).Reason);
            Assert.True(TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a", "37.5705,126.978"), Now).Ok);
            Assert.Equal(PlantReasons.BadLocation, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { GeneralId = "general_b" }, Now).Reason);
            // R-180: 마스터는 범위 밖에도 꽂음 (위치 자체는 있어야 함)
            Assert.True(TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_b", "37.5865,126.978"), Now, master: true).Ok);
            Assert.Equal(PlantReasons.BadLocation, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { GeneralId = "general_c" }, Now, master: true).Reason);
        }

        [Fact(DisplayName = "R-96 겹침: 내 · 우리 연합 원과는 겹쳐도 되고, 같은 칸이면 occupied")]
        public void FriendlyOverlap()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            Assert.True(TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a"), Now).Ok);
            Assert.True(TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_b", "37.5705,126.978"), Now).Ok);
            Assert.Equal(PlantReasons.Occupied, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_c"), Now).Reason);
            var ally = Other("friend", "37.58,126.99", 5000);
            owners[ally.RegionId] = ally;
            string Al(string a) => a == "me" || a == "friend" ? "al" : null;
            Assert.True(TerritoryFlags.Plant(Defs, Kit.D, state, "me", Al, owners, Req("general_c", "37.578,126.988"), Now).Ok);
        }

        [Fact(DisplayName = "R-97 · R-172 내 깃발 원과 남의 원이 겹친 곳: 꽂지 않고 가장 가까운 남의 깃발과 공성전, 보호 중이면 protected")]
        public void Siege()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var far = Other("rival", "37.575,126.978", 3000);
            var near = Other("rival2", "37.568,126.978", 3000);
            var mine = Other("me", "37.5675,126.978", 3000); // 내 깃발 (원이 지금 자리를 덮음)
            owners[far.RegionId] = far;
            owners[near.RegionId] = near;
            owners[mine.RegionId] = mine;
            var r = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a"), Now);
            Assert.False(r.Ok);
            Assert.Equal(PlantReasons.Siege, r.Reason);
            Assert.Equal(near.RegionId, r.AttackKey);
            Assert.Equal(3, owners.Count); // 꽂지 않았다
            near.ProtectedUntilUnixSeconds = Now + 10;
            Assert.Equal(PlantReasons.Protected, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a"), Now).Reason);
        }

        [Fact(DisplayName = "R-97 · R-172 공성전 검사: 내 깃발 · 보호 중 · 내 깃발 원과 안 겹치면 못 치고 (내 위치는 안 봄), 기기(장부 모름)는 깃발 키만")]
        public void SiegeCheck()
        {
            var state = Kit.Veteran();
            var rival = Other("rival", "37.568,126.978", 3000);
            var owners = new Dictionary<string, TerritoryOwner> { [rival.RegionId] = rival };
            Assert.NotNull(TerritoryFlags.CheckSiege(Defs, Kit.D, state, "me", owners, rival.RegionId, Now)); // 내 깃발이 없다
            var mine = Other("me", "37.62,126.978", 3000); // 약 5.8km 떨어짐: 3km + 3km 원이 겹침
            owners[mine.RegionId] = mine;
            Assert.Null(TerritoryFlags.CheckSiege(Defs, Kit.D, state, "me", owners, rival.RegionId, Now)); // 내 위치가 멀어도 됨
            mine.RadiusM = 1000; // 1km + 3km < 5.8km: 안 겹침
            Assert.NotNull(TerritoryFlags.CheckSiege(Defs, Kit.D, state, "me", owners, rival.RegionId, Now));
            mine.RadiusM = 3000;
            Assert.NotNull(TerritoryFlags.CheckSiege(Defs, Kit.D, state, "rival", owners, rival.RegionId, Now));
            rival.ProtectedUntilUnixSeconds = Now + 1;
            Assert.NotNull(TerritoryFlags.CheckSiege(Defs, Kit.D, state, "me", owners, rival.RegionId, Now));
            Assert.Null(TerritoryFlags.CheckSiege(Defs, Kit.D, state, "me", null, rival.RegionId, Now));
            Assert.NotNull(TerritoryFlags.CheckSiege(Defs, Kit.D, state, "me", null, "region:x", Now));
        }

        [Fact(DisplayName = "R-172 내 깃발 원과 안 겹친 남의 원 안: 공격이 아니라 그냥 꽂힘 (원은 겹쳐도 됨) → 그 다음엔 겹친 곳을 칠 수 있음, 남의 깃발이 선 칸은 occupied")]
        public void PlantInsideRivalWithoutMyCircle()
        {
            var state = Kit.Veteran();
            var rival = Other("rival", "37.568,126.978", 3000);
            var owners = new Dictionary<string, TerritoryOwner> { [rival.RegionId] = rival };
            Assert.Equal(PlantReasons.Occupied, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a", "37.568,126.978"), Now).Reason);
            var r = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a"), Now);
            Assert.True(r.Ok, r.Reason);
            Assert.Equal(2, owners.Count);
            Assert.Null(TerritoryFlags.CheckSiege(Defs, Kit.D, state, "me", owners, rival.RegionId, Now)); // 이제 겹침
            var hit = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_b", "37.5675,126.978"), Now);
            Assert.Equal((PlantReasons.Siege, rival.RegionId), (hit.Reason, hit.AttackKey));
        }

        [Fact(DisplayName = "R-113 공성전 준비 1분: 서버가 시작 시각 기록 + 수비자 알림, 1분 전 · 시간 지난 제출은 거절, 다른 공격자는 busy, 준비 중엔 취소(알림도 거둠), 끝나면 정리")]
        public void SiegePrep()
        {
            var me = Kit.Veteran();
            var rival = Other("rival", "37.568,126.978", 3000);
            var mine = Other("me", Here, 3000);
            var theirs = Other("other", "37.570,126.978", 3000);
            var owners = new Dictionary<string, TerritoryOwner> { [rival.RegionId] = rival, [mine.RegionId] = mine, [theirs.RegionId] = theirs }; // 공격자마다 겹친 깃발 (R-172)
            var mails = new List<(string who, Mail m)>();
            var taken = new List<(string who, string flag)>();
            var req = new SiegeRequest { FlagKey = rival.RegionId, Location = Here };
            // 데이터 = 0 (2026-11-16 사용자: 기다림 없이 바로, 기록 · 알림만). 규칙은 60초로도 본다
            Assert.Null(TerritoryFlags.CheckSiegeReady(Defs, owners, rival.RegionId, "me", Now)); // 0이면 준비 없이 바로
            var defs = Defs;
            typeof(FlagDefs).GetProperty(nameof(FlagDefs.SiegePrepSeconds)).SetValue(defs.Flags, 60L);
            long prep = defs.Flags.SiegePrepSeconds, window = defs.Flags.SiegeWindowSeconds;

            Assert.Equal("siege.notReady", TerritoryFlags.CheckSiegeReady(defs, owners, rival.RegionId, "me", Now)); // 준비 없이 낸 공성전
            var r = TerritoryFlags.StartSiege(defs, Kit.D, me, "me", owners, req, Now, (w, m) => mails.Add((w, m)));
            Assert.True(r.Ok, r.Message);
            Assert.Equal((Now + prep, Now + prep + window), (r.StartsAtUnixSeconds, r.ExpiresAtUnixSeconds));
            var alert = Assert.Single(mails);
            Assert.Equal(("rival", MailKinds.SiegeAlert, rival.RegionId, "me"), (alert.who, alert.m.Kind, alert.m.RegionId, alert.m.FromAccountId));
            Assert.True(Kit.D.Strings.ContainsKey("ui.mail.siegeAlert"));

            Assert.NotNull(TerritoryFlags.CheckSiegeReady(defs, owners, rival.RegionId, "me", Now + prep - 1)); // 1분 전
            Assert.Null(TerritoryFlags.CheckSiegeReady(defs, owners, rival.RegionId, "me", Now + prep));
            Assert.NotNull(TerritoryFlags.CheckSiegeReady(defs, owners, rival.RegionId, "other", Now + prep));
            Assert.NotNull(TerritoryFlags.CheckSiegeReady(defs, owners, rival.RegionId, "me", Now + prep + window + 1)); // 시간 지남
            Assert.Equal(SiegeReasons.Busy, TerritoryFlags.StartSiege(defs, Kit.D, Kit.Veteran(), "other", owners, req, Now + 10, (w, m) => mails.Add((w, m))).Reason);
            Assert.True(TerritoryFlags.StartSiege(defs, Kit.D, me, "me", owners, req, Now + 10, (w, m) => mails.Add((w, m))).Ok); // 같은 공격자: 기록 그대로
            Assert.Single(mails);

            Assert.False(TerritoryFlags.CancelSiege(defs, owners, rival.RegionId, "other", Now + 10, (w, f) => taken.Add((w, f))));
            Assert.True(TerritoryFlags.CancelSiege(defs, owners, rival.RegionId, "me", Now + 10, (w, f) => taken.Add((w, f))));
            Assert.Equal(("rival", rival.RegionId), Assert.Single(taken));
            Assert.Null(rival.SiegeAttackerId);

            // 다시 준비 → 준비가 끝나면 취소 없음 → 공성전이 끝나면 기록 · 알림 정리
            Assert.True(TerritoryFlags.StartSiege(defs, Kit.D, me, "me", owners, req, Now + 20, (w, m) => mails.Add((w, m))).Ok);
            Assert.False(TerritoryFlags.CancelSiege(defs, owners, rival.RegionId, "me", Now + 20 + prep, (w, f) => taken.Add((w, f))));
            TerritoryFlags.AfterSiege(defs, Kit.D, owners, rival.RegionId, false, "me", me, "general_a", Now + 200, (w, m) => mails.Add((w, m)), (w, f) => taken.Add((w, f)));
            Assert.Equal(2, taken.Count);
            Assert.Null(owners[rival.RegionId].SiegeAttackerId);
            Assert.Equal(SiegeReasons.BadTarget, TerritoryFlags.StartSiege(defs, Kit.D, me, "me", owners, req, Now + 300, null).Reason); // 보호 중
        }

        [Fact(DisplayName = "R-97 · R-216 공성전 뒤: 이기면 징수하지 않은 창고는 이긴 사람에게 우편, 진 주인에게는 잃은 양 알림 + 그 자리에 내 깃발(공격 장수 · 내 계급 반지름), 지든 이기든 보호 시간")]
        public void AfterSiege()
        {
            var me = Kit.Veteran();
            var rival = Other("rival", "37.568,126.978", 3000);
            rival.CollectedUnixSeconds = Now - 7200;
            var owners = new Dictionary<string, TerritoryOwner> { [rival.RegionId] = rival };
            var mails = new List<(string who, Mail m)>();
            TerritoryFlags.AfterSiege(Defs, Kit.D, owners, rival.RegionId, false, "me", me, "general_a", Now, (w, m) => mails.Add((w, m)));
            Assert.Equal("rival", owners[rival.RegionId].OwnerAccountId);
            Assert.Equal(Now + Flags.ProtectSeconds, owners[rival.RegionId].ProtectedUntilUnixSeconds);
            Assert.Empty(mails);
            TerritoryFlags.AfterSiege(Defs, Kit.D, owners, rival.RegionId, true, "me", me, "general_a", Now, (w, m) => mails.Add((w, m)));
            var f = owners[rival.RegionId];
            Assert.Equal("me", f.OwnerAccountId);
            Assert.Equal("general_a", f.GeneralId);
            Assert.Equal(10000, f.RadiusM);
            Assert.Equal(Now + Flags.ProtectSeconds, f.ProtectedUntilUnixSeconds);
            Assert.Single(f.Defense.Corps);
            // R-216: 두 시간 쌓인 창고 (군량 3,000 · 돈 16)는 빼앗은 사람 것, 진 주인은 받을 것 없는 알림 한 통
            Assert.Equal(new[] { ("gold", 16L), ("supply", 3000L) }, mails.Where(x => x.who == "me").Select(x => (x.m.Resource, x.m.Amount)).OrderBy(x => x.Resource));
            Assert.All(mails.Where(x => x.who == "me"), x => Assert.Equal((MailKinds.TerritoryLoot, rival.RegionId), (x.m.Kind, x.m.RegionId)));
            var lost = Assert.Single(mails, x => x.who == "rival").m;
            Assert.Equal((MailKinds.FlagLost, 0L, "gold:16,supply:3000"), (lost.Kind, lost.Amount, lost.Note));
            Assert.Equal(3000, MailKinds.ReadAmounts(lost.Note)["supply"]);
            Assert.Equal(Now, f.CollectedUnixSeconds); // 새 창고는 0부터
        }

        [Fact(DisplayName = "R-216 스스로 거두면 창고는 그대로 주인 것, 창고가 비었으면 이긴 사람에게 우편 없음 · 진 주인 알림에 잃은 양 없음")]
        public void LootEdges()
        {
            var mine = Other("rival", "37.568,126.978", 3000);
            mine.CollectedUnixSeconds = Now - 7200;
            var owners = new Dictionary<string, TerritoryOwner> { [mine.RegionId] = mine };
            var mails = new List<(string who, Mail m)>();
            TerritoryLedger.Release(Defs, owners, mine.RegionId, Now, (w, m) => mails.Add((w, m)));
            Assert.All(mails, x => Assert.Equal(("rival", MailKinds.TerritoryIncome), (x.who, x.m.Kind)));
            Assert.Contains(mails, x => x.m.Resource == "supply" && x.m.Amount == 3000);

            mails.Clear();
            var empty = Other("rival", "37.568,126.978", 3000);
            empty.CollectedUnixSeconds = Now;
            owners[empty.RegionId] = empty;
            TerritoryFlags.AfterSiege(Defs, Kit.D, owners, empty.RegionId, true, "me", Kit.Veteran(), "general_a", Now, (w, m) => mails.Add((w, m)));
            var only = Assert.Single(mails);
            Assert.Equal(("rival", MailKinds.FlagLost, (string)null), (only.who, only.m.Kind, only.m.Note));
            Assert.True(MailKinds.ReadOnly(MailKinds.FlagLost));
            Assert.Empty(MailKinds.ReadAmounts(null));
        }

        [Fact(DisplayName = "R-97 깃발 수입: 깃발마다 시간당 (군량 1,500 · 돈 8), 받으면 우편, 최대 24시간")]
        public void Income()
        {
            var flag = Other("me", "37.568,126.978", 3000);
            flag.CollectedUnixSeconds = Now - 7200;
            var owners = new Dictionary<string, TerritoryOwner> { [flag.RegionId] = flag };
            var view = TerritoryLedger.View(Defs, owners, "me", Now);
            Assert.Equal(3000, view.Owners[0].Pending["supply"]);
            Assert.Equal(16, view.Owners[0].Pending["gold"]);
            var sent = TerritoryLedger.Collect(Defs, owners, "me", Now, (w, m) => { });
            Assert.Equal(2, sent.Count);
            Assert.Equal(Now, flag.CollectedUnixSeconds);
            Assert.Equal(1500 * 24, Flags.Accrued(0, 100 * 3600)["supply"]);
        }

        [Fact(DisplayName = "R-97 공성전 스텝: 깃발 키 → flags.json 틀, 출진 준비는 상대 수비 스냅샷으로 (기기는 내 위치를 보지 않음 — 겹침은 서버가, R-172)")]
        public void SiegeStep()
        {
            var rivalState = Kit.Veteran();
            var rival = Other("rival", "37.568,126.978", 3000);
            rival.Defense = TerritoryDefenses.SnapshotGeneral(Kit.D, rivalState, "general_b", out _);
            var step = TerritoryBattles.StepFor(Defs, rival.RegionId);
            Assert.True(step.IsTerritory);
            Assert.Equal("territory." + rival.RegionId, step.Id);
            var flow = new StoryFlow(Kit.D, Kit.Source, Kit.Clock());
            var plan = flow.Prepare(Kit.Veteran(), new SortieRequest { StepId = step.Id, Seed = 1, Delegate = true, Location = Here, Defense = rival.Defense });
            Assert.True(plan.Ok, string.Join("\n", plan.Errors));
            var low = Kit.Veteran();
            low.LordLevel = 1;
            var far = Other("rival", "37.60,126.978", 1000);
            var away = flow.Prepare(low, new SortieRequest { StepId = "territory." + far.RegionId, Seed = 1, Delegate = true, Location = Here, Defense = rival.Defense });
            Assert.True(away.Ok, string.Join("\n", away.Errors)); // 멀어도 기기 준비는 됨 (R-172)
        }

        [Fact(DisplayName = "R-109 장수 여럿: 한 깃발에 2명 (수비 = 두 군단), 그 장수들은 다른 깃발에 못 감, 한 명이라도 안 되면 꽂지 않음")]
        public void PlantMany()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var bad = new PlantRequest { Location = Here, GeneralIds = new List<string> { "general_a", "nobody" } };
            Assert.Equal(PlantReasons.NoGeneral, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, bad, Now).Reason);
            Assert.Empty(owners);
            var r = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralIds = new List<string> { "general_a", "general_b", "general_a" } }, Now);
            Assert.True(r.Ok, r.Reason);
            Assert.Equal(new[] { "general_a", "general_b" }, r.Flag.GeneralIds);
            Assert.Equal("general_a", r.Flag.GeneralId);
            Assert.Equal(2, r.Flag.Defense.Corps.Count);
            Assert.Equal(PlantReasons.GeneralBusy, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_b", "37.57,126.98"), Now).Reason);
            // 목록 보기(지도)에도 장수들이 그대로 (예전에는 첫 장수만 보였다)
            var view = TerritoryLedger.View(Defs, owners, "me", Now);
            Assert.Equal(new[] { "general_a", "general_b" }, view.Owners.Find(o => o.RegionId == r.Flag.RegionId).GeneralIds);
        }

        [Fact(DisplayName = "R-115 추가 파견: 내 깃발에 장수를 더 보내면 수비 = 모두의 군단 (판 + 1), 위치 없이 됨, 이미 나간 장수 · 남의 깃발 · 없는 깃발 · 공격받는 중은 거절, 보낸 뒤 원래 장수 회수 = 바꾸기")]
        public void Reinforce()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a"), Now).Flag;
            PlantRequest Add(string key, params string[] ids) => new PlantRequest { FlagKey = key, GeneralIds = new List<string>(ids) }; // Location 없음
            Assert.Equal(PlantReasons.GeneralBusy, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Add(flag.RegionId, "general_a"), Now).Reason);
            Assert.Equal(PlantReasons.NotMine, TerritoryFlags.Plant(Defs, Kit.D, state, "other", null, owners, Add(flag.RegionId, "general_b"), Now).Reason);
            Assert.Equal(PlantReasons.NoFlag, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Add("flag:1,2", "general_b"), Now).Reason);
            Assert.Equal(PlantReasons.NoGeneral, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Add(flag.RegionId), Now).Reason);

            var r = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Add(flag.RegionId, "general_b"), Now + 60);
            Assert.True(r.Ok, r.Reason);
            Assert.Equal(new[] { "general_a", "general_b" }, owners[flag.RegionId].GeneralIds);
            Assert.Equal(2, owners[flag.RegionId].Defense.Corps.Count);
            Assert.Equal(2, owners[flag.RegionId].Defense.Version);
            Assert.Equal(Now, owners[flag.RegionId].SinceUnixSeconds); // 깃발은 그대로 (꽂은 때 · 수입)

            // 바꾸기 = 추가 파견 뒤 원래 장수 회수
            var swap = TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId, GeneralIds = new List<string> { "general_a" } }, Now + 120, (w, m) => { });
            Assert.Equal(new[] { "general_b" }, swap.Flag.GeneralIds);

            owners[flag.RegionId].SiegeAttackerId = "enemy"; owners[flag.RegionId].SiegeStartedAtUnixSeconds = Now + 170; // 지금 살아 있는 공성전
            Assert.False(TerritoryFlags.SiegeActive(Defs.Flags, owners[flag.RegionId], Now + 170 + Defs.Flags.SiegePrepSeconds + Defs.Flags.SiegeWindowSeconds + 1)); // 시간이 지나면 풀림
            Assert.Equal(PlantReasons.UnderSiege, TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Add(flag.RegionId, "general_a"), Now + 180).Reason);
        }

        [Fact(DisplayName = "R-109 회수: 한 명 회수하면 남은 장수로 수비 다시 (판 + 1), 모두 회수하면 깃발이 사라지고 쌓인 수입 우편, 남의 깃발 · 없는 장수는 거절")]
        public void Recall()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralIds = new List<string> { "general_a", "general_b" } }, Now).Flag;
            var mail = new List<Mail>();
            void Send(string who, Mail m) { Assert.Equal("me", who); mail.Add(m); }
            Assert.Equal(RecallReasons.NotMine, TerritoryFlags.Recall(Defs, Kit.D, state, "other", owners, new RecallRequest { FlagKey = flag.RegionId }, Now, Send).Reason);
            Assert.Equal(RecallReasons.NotOnFlag, TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId, GeneralIds = new List<string> { "general_c" } }, Now, Send).Reason);
            var one = TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId, GeneralIds = new List<string> { "general_a" } }, Now + 60, Send);
            Assert.True(one.Ok);
            Assert.Equal(new[] { "general_b" }, one.Flag.GeneralIds);
            Assert.Single(one.Flag.Defense.Corps);
            Assert.Equal(2, one.Flag.Defense.Version);
            Assert.True(TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a", "37.57,126.98"), Now).Ok); // 회수한 장수는 다시 나갈 수 있다
            var all = TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId }, Now + 3 * 3600, Send);
            Assert.True(all.Ok);
            Assert.Null(all.Flag);
            Assert.False(owners.ContainsKey(flag.RegionId));
            Assert.NotEmpty(all.Mail);
            Assert.Equal(RecallReasons.NoFlag, TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId }, Now, Send).Reason);
        }

        [Fact(DisplayName = "깃발 하나만 수입 받기: 고른 깃발만 우편 · 받은 시각 갱신, 다른 깃발은 그대로 쌓임")]
        public void CollectOne()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var a = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_a"), Now).Flag;
            var b = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, Req("general_b", "37.57,126.98"), Now).Flag;
            var mail = new List<Mail>();
            var sent = TerritoryLedger.Collect(Defs, owners, "me", Now + 3 * 3600, (who, m) => mail.Add(m), a.RegionId);
            Assert.NotEmpty(sent);
            Assert.Equal(Now + 3 * 3600, owners[a.RegionId].CollectedUnixSeconds);
            Assert.Equal(Now, owners[b.RegionId].CollectedUnixSeconds);
        }
    }
}
