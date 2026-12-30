using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Game.Flow;
using Game.Foundation.Geo;
using Game.Foundation.Time;
using Game.Online;
using Game.Territory;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Game.Server.Tests
{
    /// <summary>위치 조작 · 과한 호출 방어 (R-199, server.md 5.1): 서버가 기록 · 막기, 관리자가 보고 푼다.</summary>
    public class SuspicionTests
    {
        private const string Key = "test-admin-key";
        private static readonly string Game = ServerSetup.DefaultGame;

        private sealed class Factory : WebApplicationFactory<Program>
        {
            public readonly ManualTimeProvider Time = new ManualTimeProvider(ServerTests.Clock);
            protected override void ConfigureWebHost(IWebHostBuilder builder)
            {
                TestStore.Isolate(builder);
                builder.UseSetting("Game:AdminKey", Key);
                builder.UseSetting("Game:AdminGoogle", "off");
                builder.UseSetting("Game:Limits:PerMinute", "20");
                builder.UseSetting("Game:Limits:PerAddressPerMinute", "50");
                builder.ConfigureServices(s =>
                {
                    s.RemoveAll<ITimeProvider>();
                    s.AddSingleton<ITimeProvider>(Time);
                });
            }
            public long Now => Time.UtcNow.ToUnixTimeSeconds();
            public IStore Store => Services.GetRequiredService<IStore>();
        }

        private static StringContent Body(object o) => new StringContent(OnlineJson.Write(o), Encoding.UTF8, "application/json");
        private static async Task<T> Read<T>(HttpResponseMessage r) where T : class => OnlineJson.Read<T>(await r.Content.ReadAsStringAsync());

        private static HttpClient From(Factory f, string ip)
        {
            var c = f.CreateClient();
            c.DefaultRequestHeaders.Add("X-Forwarded-For", ip);
            return c;
        }

        private static async Task<(HttpClient c, string id, string general)> Guest(Factory f, string ip)
        {
            var c = From(f, ip);
            var who = await Read<SignInResponse>(await c.PostAsync(OnlineRoutes.GuestSignIn, null));
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", who.Token);
            var save = await Read<CloudSave>(await c.GetAsync(OnlineRoutes.Save(Game)));
            return (c, who.AccountId, SaveJson.Read(save.Json).CompositionsFor(null)[0].GeneralId);
        }

        private static HttpClient Admin(Factory f)
        {
            var a = From(f, "10.9.9.9");
            a.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            return a;
        }

        private static string Url => AdminRoutes.Prefix + "/games/" + Game + "/suspicions";

        [Fact(DisplayName = "R-199 뉴욕에 꽂아 둔 계정이 곧바로 부산에서 꽂으면 tooFast, 세 번(10분 간격) 되풀이하면 plantBlocked, 관리자가 지우면 풀린다")]
        public async Task TravelBlocksAndAdminClears()
        {
            using var f = new Factory();
            var (c, id, general) = await Guest(f, "10.1.0.1");
            GeoPoint.TryParse("40.7128,-74.006", out var ny);
            string key = FlagDefs.KeyOf(ny);
            f.Store.WithTerritory(Game, TerritoryScope.Keys(key), o => { o[key] = new TerritoryOwner { RegionId = key, OwnerAccountId = id, GeneralId = "x", RadiusM = 1000, SinceUnixSeconds = f.Now, PlantedUnixSeconds = f.Now }; return 0; });
            async Task<PlantResponse> Plant() => await Read<PlantResponse>(await c.PostAsync(OnlineRoutes.TerritoryPlant(Game), Body(new PlantRequest { Location = "35.1912,128.9001", GeneralId = general })));

            Assert.Equal(PlantReasons.TooFast, (await Plant()).Reason);
            Assert.Equal(PlantReasons.TooFast, (await Plant()).Reason); // 바로 다시 누름 = 같은 한 번
            f.Time.Advance(TimeSpan.FromMinutes(11));
            Assert.Equal(PlantReasons.TooFast, (await Plant()).Reason);
            f.Time.Advance(TimeSpan.FromMinutes(11));
            Assert.Equal(PlantReasons.TooFast, (await Plant()).Reason);
            f.Time.Advance(TimeSpan.FromHours(14)); // 이제 거리로는 되지만 막힌 동안
            Assert.Equal(PlantReasons.PlantBlocked, (await Plant()).Reason);

            var admin = Admin(f);
            string raw = await (await admin.GetAsync(Url)).Content.ReadAsStringAsync();
            var row = Assert.Single(OnlineJson.Read<AdminSuspicionList>(raw).Accounts);
            Assert.Equal(id, row.AccountId);
            Assert.True(row.PlantBlockedUntilUnixSeconds > f.Now);
            Assert.Equal(3, row.Entries.Count);
            Assert.Equal((SuspicionKinds.Travel, 2), (row.Entries[0].Kind, row.Entries[0].Count));
            Assert.InRange(row.Entries[0].A, 10000, 12000);
            Assert.DoesNotContain("35.19", raw); // 좌표는 남기지 않는다

            var cleared = await Read<AdminSuspicionList>(await admin.DeleteAsync(Url + "/" + id));
            Assert.Empty(cleared.Accounts);
            var ok = await Plant();
            Assert.True(ok.Ok, ok.Reason);
            Assert.Equal(f.Now, ok.Flag.PlantedUnixSeconds);
            Assert.Equal(HttpStatusCode.NotFound, (await From(f, "10.9.9.8").GetAsync(Url)).StatusCode); // 키 없이는 못 본다
        }

        [Fact(DisplayName = "R-200 가짜 위치 앱을 켠 채 꽂으면 mockLocation과 의심 기록 한 줄, 여러 번이어도 꽂기를 막지는 않아 끄면 바로 꽂힌다")]
        public async Task MockLocationIsRecordedButNotBlocked()
        {
            using var f = new Factory();
            var (c, id, general) = await Guest(f, "10.1.0.3");
            async Task<PlantResponse> Plant(bool mock) => await Read<PlantResponse>(await c.PostAsync(OnlineRoutes.TerritoryPlant(Game), Body(new PlantRequest { Location = "35.1912,128.9001", GeneralId = general, MockLocation = mock })));
            for (int i = 0; i < 4; i++) { Assert.Equal(PlantReasons.MockLocation, (await Plant(true)).Reason); f.Time.Advance(TimeSpan.FromMinutes(11)); }
            var rec = f.Store.SuspicionOf(Game, id);
            Assert.Equal(4, rec.Entries.Count);
            Assert.All(rec.Entries, e => Assert.Equal(SuspicionKinds.Mock, e.Kind));
            Assert.False(Suspicions.PlantBlocked(rec, f.Now));
            var ok = await Plant(false);
            Assert.True(ok.Ok, ok.Reason);
        }

        [Fact(DisplayName = "R-199 마스터는 [위치 무시]를 꺼도 검사만 받고 기록 · 막기는 없다")]
        public async Task MasterIsNotRecorded()
        {
            using var f = new Factory();
            var (c, id, general) = await Guest(f, "10.1.0.2");
            f.Services.GetRequiredService<MasterAccounts>().Add(id);
            GeoPoint.TryParse("40.7128,-74.006", out var ny);
            string key = FlagDefs.KeyOf(ny);
            f.Store.WithTerritory(Game, TerritoryScope.Keys(key), o => { o[key] = new TerritoryOwner { RegionId = key, OwnerAccountId = id, GeneralId = "x", RadiusM = 1000, PlantedUnixSeconds = f.Now }; return 0; });
            var r = await Read<PlantResponse>(await c.PostAsync(OnlineRoutes.TerritoryPlant(Game), Body(new PlantRequest { Location = "35.1912,128.9001", GeneralId = general, KeepRange = true })));
            Assert.Equal(PlantReasons.TooFast, r.Reason);
            Assert.Empty(f.Store.Suspicions(Game, 0, 10));
        }

        [Fact(DisplayName = "server.md 5.1 주소 전체 제한: 요청마다 가짜 토큰을 바꿔도 한 주소는 분당 정한 수까지, 다른 주소는 그대로, 1분 뒤 다시 됨")]
        public async Task RotatingTokensShareTheAddress()
        {
            using var f = new Factory();
            async Task<HttpStatusCode> Fake(string ip, int i)
            {
                var c = From(f, ip);
                c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "fake-" + ip + "-" + i);
                return (await c.GetAsync(OnlineRoutes.Save(Game))).StatusCode;
            }
            for (int i = 0; i < 50; i++) Assert.Equal(HttpStatusCode.Unauthorized, await Fake("10.2.0.1", i));
            Assert.Equal((HttpStatusCode)429, await Fake("10.2.0.1", 50));
            Assert.Equal(HttpStatusCode.Unauthorized, await Fake("10.2.0.2", 0));
            f.Time.Advance(TimeSpan.FromSeconds(61));
            Assert.Equal(HttpStatusCode.Unauthorized, await Fake("10.2.0.1", 51));
        }

        [Fact(DisplayName = "server.md 5.1 한 사람이 마구 보내도 같은 주소의 다른 사람은 그대로, 그 계정에는 요청 과다가 한 줄로 남는다")]
        public async Task OneAccountOverTheLimit()
        {
            using var f = new Factory();
            var (bad, badId, _) = await Guest(f, "10.3.0.1");
            var (good, goodId, _) = await Guest(f, "10.3.0.1");
            string save = OnlineRoutes.Save(Game);
            int refused = 0;
            for (int i = 0; i < 100; i++) if ((await bad.GetAsync(save)).StatusCode == (HttpStatusCode)429) refused++;
            Assert.Equal(81, refused); // 처음 세이브 받기 1번 + 19번만 됨
            Assert.Equal(HttpStatusCode.OK, (await good.GetAsync(save)).StatusCode);
            var e = Assert.Single(f.Store.SuspicionOf(Game, badId).Entries);
            Assert.Equal((SuspicionKinds.Requests, 1), (e.Kind, e.Count)); // 거절마다 적지 않는다 (1분 창에 한 번)
            Assert.Empty(f.Store.SuspicionOf(Game, goodId).Entries);
            // 목록은 최근 것 먼저, 정한 수까지
            f.Store.WithSuspicion(Game, goodId, r => { Suspicions.Add(r, SuspicionKinds.Travel, f.Now + 5, 600, 1, 1); return 0; });
            Assert.Equal(new[] { goodId, badId }, f.Store.Suspicions(Game, 0, 10).ConvertAll(x => x.accountId));
            Assert.Equal(new[] { goodId }, f.Store.Suspicions(Game, 0, 1).ConvertAll(x => x.accountId));
        }
    }
}
