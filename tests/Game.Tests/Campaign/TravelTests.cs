using System.Collections.Generic;
using Game.Flow;
using Game.Foundation.Geo;
using Game.Online;
using Game.Territory;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>이동 속도 검사 · 의심 기록 (verification R-199). 데이터 값: 1,000km/h · 여유 3km · 10분 안은 한 번 · 24시간에 3번이면 24시간 막음.</summary>
    public class TravelTests
    {
        private const string Seoul = "37.5665,126.978", Busan = "35.1796,129.0756", NewYork = "40.7128,-74.006";
        private const long Now = 1_800_000_000;
        private static TerritoryDefs Defs => TerritoryDefs.Load(Kit.Source);

        private static GeoPoint P(string at) { Assert.True(GeoPoint.TryParse(at, out var p)); return p; }

        private static Dictionary<string, TerritoryOwner> FlagAt(FlagDefs fd, string at, long planted, string owner = "me")
        {
            string key = FlagDefs.KeyOf(fd.CellOf(P(at)));
            return new Dictionary<string, TerritoryOwner> { [key] = new TerritoryOwner { RegionId = key, OwnerAccountId = owner, GeneralId = "x", RadiusM = 1000, SinceUnixSeconds = planted, PlantedUnixSeconds = planted } };
        }

        [Fact(DisplayName = "R-199 서울에 꽂고 5분 뒤 부산(약 320km)이면 걸리고, 20분 뒤(시속 1,000km로 갈 수 있음)면 통과")]
        public void SeoulToBusan()
        {
            var fd = Defs.Flags;
            var owners = FlagAt(fd, Seoul, Now);
            var fast = Travel.Check(fd, owners, "me", P(Busan), Now + 300);
            Assert.True(fast.TooFast);
            Assert.InRange(fast.Km, 305, 335);
            Assert.Equal(5, fast.Minutes);
            Assert.False(Travel.Check(fd, owners, "me", P(Busan), Now + 1200).TooFast);
        }

        [Fact(DisplayName = "R-199 가까운 곳은 바로 꽂아도 통과 (깃발 반지름 1km + 여유 3km), 5km 밖은 바로는 걸리고 1분 뒤면 통과")]
        public void NearbyIsFine()
        {
            var fd = Defs.Flags;
            var owners = FlagAt(fd, Seoul, Now);
            Assert.False(Travel.Check(fd, owners, "me", P("37.5975,126.978"), Now).TooFast);  // 약 3.4km
            Assert.True(Travel.Check(fd, owners, "me", P("37.6165,126.978"), Now).TooFast);   // 약 5.5km
            Assert.False(Travel.Check(fd, owners, "me", P("37.6165,126.978"), Now + 60).TooFast);
        }

        [Fact(DisplayName = "R-199 비행기는 통과: 서울 → 뉴욕(약 11,000km) 14시간 뒤 · 날짜 변경선을 넘어도 가까운 쪽으로 잰다")]
        public void Planes()
        {
            var fd = Defs.Flags;
            var owners = FlagAt(fd, Seoul, Now);
            Assert.False(Travel.Check(fd, owners, "me", P(NewYork), Now + 14 * 3600).TooFast);
            Assert.True(Travel.Check(fd, owners, "me", P(NewYork), Now + 3600).TooFast);
            Assert.InRange(Travel.DistanceSquaredM(P("0,179.9"), P("0,-179.9")), 21_000L * 21_000L, 23_000L * 23_000L);
        }

        [Fact(DisplayName = "R-199 보는 깃발은 내가 직접 꽂은 것만: 뺏은 깃발(꽂은 시각 0) · 남의 깃발은 보지 않는다. 기기 시계가 뒤로 가도 0초로")]
        public void OnlyMyPlantedFlags()
        {
            var fd = Defs.Flags;
            Assert.False(Travel.Check(fd, FlagAt(fd, Seoul, 0), "me", P(Busan), Now).TooFast);
            Assert.False(Travel.Check(fd, FlagAt(fd, Seoul, Now, "other"), "me", P(Busan), Now).TooFast);
            Assert.True(Travel.Check(fd, FlagAt(fd, Seoul, Now), "me", P(Busan), Now - 100000).TooFast);
        }

        [Fact(DisplayName = "R-199 꽂기: 걸리면 tooFast(깃발 · 세이브 그대로), 시간이 지나면 꽂히고 꽂은 시각을 적는다. 마스터는 보지 않고 꽂은 시각도 0")]
        public void Planting()
        {
            var defs = Defs;
            var state = Kit.Veteran();
            var owners = FlagAt(defs.Flags, Busan, Now);
            var req = new PlantRequest { Location = Seoul, GeneralId = "general_a" };
            string before = SaveJson.Write(state);
            Assert.Equal(PlantReasons.TooFast, TerritoryFlags.Plant(defs, Kit.D, state, "me", null, owners, req, Now + 300).Reason);
            Assert.Single(owners);
            Assert.Equal(before, SaveJson.Write(state));
            // 다른 까닭이 있으면 그 까닭이 먼저 (의심 기록이 쌓이지 않게)
            Assert.Equal(PlantReasons.NoGeneral, TerritoryFlags.Plant(defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Seoul, GeneralId = "nobody" }, Now + 300).Reason);
            var ok = TerritoryFlags.Plant(defs, Kit.D, state, "me", null, owners, req, Now + 1200);
            Assert.True(ok.Ok, ok.Reason);
            Assert.Equal(Now + 1200, ok.Flag.PlantedUnixSeconds);

            var asMaster = TerritoryFlags.Plant(defs, Kit.D, Kit.Veteran(), "me", null, FlagAt(defs.Flags, Busan, Now), req, Now + 1, master: true);
            Assert.True(asMaster.Ok, asMaster.Reason);
            Assert.Equal(0, asMaster.Flag.PlantedUnixSeconds);
        }

        [Fact(DisplayName = "R-200 가짜 위치 앱 표시가 있으면 mockLocation(깃발 · 세이브 그대로), 끄면 꽂힌다. 다른 까닭이 먼저, 추가 파견 · 범위를 무시하는 마스터는 보지 않는다")]
        public void MockLocation()
        {
            var defs = Defs;
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            PlantRequest Req(string general, bool mock) => new PlantRequest { Location = Seoul, GeneralId = general, MockLocation = mock };
            string before = SaveJson.Write(state);
            Assert.Equal(PlantReasons.MockLocation, TerritoryFlags.Plant(defs, Kit.D, state, "me", null, owners, Req("general_a", true), Now).Reason);
            Assert.Empty(owners);
            Assert.Equal(before, SaveJson.Write(state));
            Assert.Equal(PlantReasons.NoGeneral, TerritoryFlags.Plant(defs, Kit.D, state, "me", null, owners, Req("nobody", true), Now).Reason);
            var ok = TerritoryFlags.Plant(defs, Kit.D, state, "me", null, owners, Req("general_a", false), Now);
            Assert.True(ok.Ok, ok.Reason);
            var add = Req("general_b", true);
            add.FlagKey = ok.Flag.RegionId;
            var more = TerritoryFlags.Plant(defs, Kit.D, state, "me", null, owners, add, Now);
            Assert.True(more.Ok, more.Reason);
            Assert.True(TerritoryFlags.Plant(defs, Kit.D, Kit.Veteran(), "me", null, new Dictionary<string, TerritoryOwner>(), Req("general_a", true), Now, master: true).Ok);
        }

        [Fact(DisplayName = "R-199 되풀이: 10분 안에 연달아 걸린 것은 한 번, 24시간 안에 3번이면 24시간 막고, 풀린 뒤에는 처음부터 센다")]
        public void StrikesAndBlock()
        {
            var fd = Defs.Flags;
            var rec = new SuspicionRecord();
            var t = new Travel.Result(true, 320, 5);
            for (int i = 0; i < 5; i++) Suspicions.AddTravel(fd, rec, t, Now + i * 60);
            Assert.Equal(5, Assert.Single(rec.Entries).Count);
            Suspicions.AddTravel(fd, rec, t, Now + 700);
            Assert.False(Suspicions.PlantBlocked(rec, Now + 700));
            Suspicions.AddTravel(fd, rec, t, Now + 1400);
            Assert.True(Suspicions.PlantBlocked(rec, Now + 1400));
            Assert.True(Suspicions.PlantBlocked(rec, Now + 1400 + 86399));
            Assert.False(Suspicions.PlantBlocked(rec, Now + 1400 + 86400));
            Suspicions.AddTravel(fd, rec, t, Now + 1400 + 86400); // 막힘이 풀린 뒤 한 번은 다시 막지 않음
            Assert.False(Suspicions.PlantBlocked(rec, Now + 1400 + 86400));
            // 하루에 한 번씩은 막지 않음
            var slow = new SuspicionRecord();
            for (int i = 0; i < 6; i++) Suspicions.AddTravel(fd, slow, t, Now + i * 86400L);
            Assert.False(Suspicions.PlantBlocked(slow, Now + 5 * 86400L));
        }

        [Fact(DisplayName = "R-199 의심 기록은 종류마다 10줄 · 30일까지, 지우면 막힘도 풀린다")]
        public void KeepsLittle()
        {
            var rec = new SuspicionRecord();
            for (int i = 0; i < 15; i++) Suspicions.Add(rec, SuspicionKinds.Requests, Now + i * 1000, 600);
            Suspicions.Add(rec, SuspicionKinds.Travel, Now + 15000, 600, 10, 1);
            Assert.Equal(Suspicions.KeepPerKind + 1, rec.Entries.Count);
            Suspicions.Add(rec, SuspicionKinds.Battles, Now + 15000 + Suspicions.KeepSeconds + 1, 600);
            Assert.Equal(SuspicionKinds.Battles, Assert.Single(rec.Entries).Kind);
            rec.PlantBlockedUntilUnixSeconds = long.MaxValue;
            Suspicions.Clear(rec);
            Assert.Empty(rec.Entries);
            Assert.False(Suspicions.PlantBlocked(rec, Now));
        }
    }
}
