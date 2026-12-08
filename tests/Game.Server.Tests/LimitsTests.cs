using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Game.Battle.Model.Crowd;
using Game.Flow;
using Game.Foundation.Time;
using Game.Online;
using Game.Server;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Game.Server.Tests
{
    /// <summary>입력 크기 · 요청 수 제한 (server.md 5.1, 검토 보고서 7-18): 설정 Game:Limits:*.</summary>
    public class LimitsTests : IClassFixture<LimitsTests.Factory>
    {
        public sealed class Factory : WebApplicationFactory<Program>
        {
            public readonly ManualTimeProvider Time = new ManualTimeProvider(ServerTests.Clock);

            protected override void ConfigureWebHost(IWebHostBuilder builder)
            {
                TestStore.Isolate(builder);
                builder.UseSetting("Game:Limits:MaxBodyBytes", "2000");
                builder.UseSetting("Game:Limits:PerMinute", "8");
                builder.UseSetting("Game:Limits:GuestSignInsPerHour", "3");
                builder.UseSetting("Game:Limits:BattlesPerMinute", "2");
                builder.ConfigureServices(s =>
                {
                    s.RemoveAll<ITimeProvider>();
                    s.AddSingleton<ITimeProvider>(Time);
                });
            }
        }

        private readonly Factory _f;
        public LimitsTests(Factory f) { _f = f; }

        private static StringContent Body(object o) => new StringContent(OnlineJson.Write(o), Encoding.UTF8, "application/json");

        /// <summary>주소가 다른 기기 (X-Forwarded-For의 마지막 값).</summary>
        private HttpClient From(string ip)
        {
            var c = _f.CreateClient();
            c.DefaultRequestHeaders.Add("X-Forwarded-For", "1.1.1.1, " + ip);
            return c;
        }

        private static async Task<SignInResponse> Guest(HttpClient c)
        {
            var r = await c.PostAsync(OnlineRoutes.GuestSignIn, null);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var who = OnlineJson.Read<SignInResponse>(await r.Content.ReadAsStringAsync());
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", who.Token);
            return who;
        }

        [Fact(DisplayName = "게스트 계정 만들기는 한 주소에서 시간당 정한 수까지: 넘으면 429 + Retry-After, 다른 주소는 그대로, 시간이 지나면 다시 됨")]
        public async Task GuestSignInsPerAddress()
        {
            for (int i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.OK, (await From("10.0.0.1").PostAsync(OnlineRoutes.GuestSignIn, null)).StatusCode);
            var over = await From("10.0.0.1").PostAsync(OnlineRoutes.GuestSignIn, null);
            Assert.Equal((HttpStatusCode)429, over.StatusCode);
            Assert.True(over.Headers.RetryAfter.Delta.Value.TotalSeconds > 0);
            Assert.Equal(HttpStatusCode.OK, (await From("10.0.0.2").PostAsync(OnlineRoutes.GuestSignIn, null)).StatusCode);
            _f.Time.Advance(System.TimeSpan.FromSeconds(3601));
            Assert.Equal(HttpStatusCode.OK, (await From("10.0.0.1").PostAsync(OnlineRoutes.GuestSignIn, null)).StatusCode);
        }

        [Fact(DisplayName = "한 토큰의 분당 요청 수: 넘으면 429, 다른 토큰은 그대로 · 전투 제출은 따로 더 적게")]
        public async Task PerTokenAndBattles()
        {
            var a = From("10.0.1.1");
            await Guest(a);
            var b = From("10.0.1.1");
            await Guest(b);
            string save = OnlineRoutes.Save(ServerSetup.DefaultGame);
            for (int i = 0; i < 8; i++) Assert.Equal(HttpStatusCode.OK, (await a.GetAsync(save)).StatusCode);
            Assert.Equal((HttpStatusCode)429, (await a.GetAsync(save)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await b.GetAsync(save)).StatusCode); // 같은 주소라도 토큰이 다르면 따로
            // 전투 제출 (틀린 제출이어도 센다): 분당 2번
            string battles = OnlineRoutes.Battles(ServerSetup.DefaultGame);
            var bad = new BattleSubmission { BaseRevision = 999 };
            Assert.NotEqual((HttpStatusCode)429, (await b.PostAsync(battles, Body(bad))).StatusCode);
            Assert.NotEqual((HttpStatusCode)429, (await b.PostAsync(battles, Body(bad))).StatusCode);
            Assert.Equal((HttpStatusCode)429, (await b.PostAsync(battles, Body(bad))).StatusCode);
            _f.Time.Advance(System.TimeSpan.FromSeconds(61));
            Assert.Equal(HttpStatusCode.OK, (await a.GetAsync(save)).StatusCode);
        }

        [Fact(DisplayName = "요청 몸이 상한보다 크면 413 (읽지 않고 거절)")]
        public async Task BodyTooLarge()
        {
            var c = From("10.0.2.1");
            await Guest(c);
            var big = new StringContent("{\"Json\":\"" + new string('x', 3000) + "\"}", Encoding.UTF8, "application/json");
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await c.PostAsync(OnlineRoutes.Actions(ServerSetup.DefaultGame), big)).StatusCode);
        }

        [Fact(DisplayName = "전투 제출의 명령 기록 · 길 점 · 목록이 상한을 넘으면 크기 초과로 본다")]
        public void SubmissionTooLarge()
        {
            Assert.False(BattleVerifier.TooLarge(new BattleSubmission { CrowdCommands = new List<CrowdCommand> { new CrowdCommand { Points = new List<Game.Battle.Model.Geometry.Vec>(new Game.Battle.Model.Geometry.Vec[BattleVerifier.MaxCommandPoints]) } } }));
            Assert.True(BattleVerifier.TooLarge(new BattleSubmission { CrowdCommands = new List<CrowdCommand>(new CrowdCommand[BattleVerifier.MaxCommands + 1]) }));
            Assert.True(BattleVerifier.TooLarge(new BattleSubmission { CrowdCommands = new List<CrowdCommand> { new CrowdCommand { Points = new List<Game.Battle.Model.Geometry.Vec>(new Game.Battle.Model.Geometry.Vec[BattleVerifier.MaxCommandPoints + 1]) } } }));
            Assert.True(BattleVerifier.TooLarge(new BattleSubmission { DelegateGenerals = new List<string>(new string[BattleVerifier.MaxListed + 1]) }));
        }

        [Fact(DisplayName = "요청 수 세기: 창 안에서는 상한까지, 창이 지나면 새로, 0이면 제한 없음")]
        public void Counter()
        {
            var c = new RateCounter();
            Assert.True(c.Allow("k", 2, 60, 100, out _));
            Assert.True(c.Allow("k", 2, 60, 130, out _));
            Assert.False(c.Allow("k", 2, 60, 150, out int wait));
            Assert.Equal(10, wait); // 창 = 100 ~ 160
            Assert.True(c.Allow("k", 2, 60, 160, out _));
            for (int i = 0; i < 100; i++) Assert.True(c.Allow("free", 0, 60, 100, out _));
        }
    }
}
