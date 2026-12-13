using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Game.Flow;
using Game.Foundation.Time;
using Game.Online;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Game.Server.Tests
{
    /// <summary>관리자 페이지 (docs/impl/admin.md): 관리자 키 + 마스터 계정 둘 다 있어야, 키 설정이 없으면 꺼짐.</summary>
    public class AdminTests : IClassFixture<AdminTests.Factory>, IClassFixture<ServerTests.Factory>, IClassFixture<AdminTests.KeyOnlyFactory>,
        IClassFixture<AdminTests.ReceiptOpenFactory>, IClassFixture<AdminTests.ReceiptLockedFactory>
    {
        private const string Key = "test-admin-key";

        public sealed class Factory : WebApplicationFactory<Program>
        {
            protected override void ConfigureWebHost(IWebHostBuilder builder)
            {
                TestStore.Isolate(builder);
                builder.UseSetting("Game:AdminKey", Key);
                builder.ConfigureServices(s =>
                {
                    s.RemoveAll<ITimeProvider>();
                    s.AddSingleton<ITimeProvider>(new ManualTimeProvider(ServerTests.Clock));
                });
            }
        }

        /// <summary>개발 중 설정: Game:AdminGoogle=off → 키만으로.</summary>
        public sealed class KeyOnlyFactory : WebApplicationFactory<Program>
        {
            protected override void ConfigureWebHost(IWebHostBuilder builder)
            {
                TestStore.Isolate(builder);
                builder.UseSetting("Game:AdminKey", Key);
                builder.UseSetting("Game:AdminGoogle", "off");
            }
        }

        /// <summary>결제 검증 덮어쓰기 (R-124): 서버 설정 off + 관리자 덮어쓰기 허용 (지금 개발 서버와 같음).</summary>
        public sealed class ReceiptOpenFactory : WebApplicationFactory<Program>
        {
            protected override void ConfigureWebHost(IWebHostBuilder builder)
            {
                TestStore.Isolate(builder);
                builder.UseSetting("Game:AdminKey", Key);
                builder.UseSetting("Game:AdminGoogle", "off");
                builder.UseSetting("Game:ReceiptVerifier", "off");
                builder.UseSetting("Game:AllowAdminReceiptOverride", "true");
            }
        }

        /// <summary>출시 서버: 서버 설정 off, 덮어쓰기 허용 없음.</summary>
        public sealed class ReceiptLockedFactory : WebApplicationFactory<Program>
        {
            protected override void ConfigureWebHost(IWebHostBuilder builder)
            {
                TestStore.Isolate(builder);
                builder.UseSetting("Game:AdminKey", Key);
                builder.UseSetting("Game:AdminGoogle", "off");
                builder.UseSetting("Game:ReceiptVerifier", "off");
            }
        }

        private readonly ReceiptOpenFactory _rcOpen;
        private readonly ReceiptLockedFactory _rcLocked;
        private readonly Factory _factory;
        private readonly ServerTests.Factory _noKey;
        private readonly KeyOnlyFactory _keyOnly;
        public AdminTests(Factory f, ServerTests.Factory noKey, KeyOnlyFactory keyOnly, ReceiptOpenFactory rcOpen, ReceiptLockedFactory rcLocked)
        { _factory = f; _noKey = noKey; _keyOnly = keyOnly; _rcOpen = rcOpen; _rcLocked = rcLocked; }

        private static async Task<HttpStatusCode> Buy(HttpClient player)
        {
            var save = await Read<CloudSave>(await player.GetAsync(OnlineRoutes.Save(ServerSetup.DefaultGame)));
            var buy = PlayerActionRunner.Purchase("gem_pack_small", ReceiptCheck.FakePrefix + System.Guid.NewGuid().ToString("N"));
            return (await player.PostAsync(OnlineRoutes.Actions(ServerSetup.DefaultGame), Body(new ActionSubmission { BaseRevision = save.Revision, Actions = { buy } }))).StatusCode;
        }

        [Fact(DisplayName = "R-124 결제 검증 덮어쓰기: 서버 설정 off에서 관리자가 fake면 가짜 영수증 구매 통과, off · 지우기면 거절, googlePlay는 덮어쓰기로 못 고름")]
        public async Task ReceiptOverride()
        {
            var (player, _) = await Guest(_rcOpen);
            var admin = _rcOpen.CreateClient();
            admin.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            string url = AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/receipts";
            var now = await Read<AdminReceipts>(await admin.GetAsync(url));
            Assert.Equal(("off", true, "off", (string)null), (now.Server, now.Allowed, now.Active, now.Override));
            Assert.Equal((HttpStatusCode)422, await Buy(player));

            var fake = await Read<AdminReceipts>(await admin.PostAsync(url, Body(new AdminReceiptsRequest { Override = "fake" })));
            Assert.Equal(("fake", "fake", "ok"), (fake.Override, fake.Active, fake.Reason));
            Assert.Equal(HttpStatusCode.OK, await Buy(player));

            Assert.Equal("off", (await Read<AdminReceipts>(await admin.PostAsync(url, Body(new AdminReceiptsRequest { Override = "off" })))).Active);
            Assert.Equal((HttpStatusCode)422, await Buy(player));
            Assert.Equal((HttpStatusCode)422, (await admin.PostAsync(url, Body(new AdminReceiptsRequest { Override = "googlePlay" }))).StatusCode);
            var cleared = await Read<AdminReceipts>(await admin.PostAsync(url, Body(new AdminReceiptsRequest { Override = null })));
            Assert.Equal(((string)null, "off"), (cleared.Override, cleared.Active)); // 서버 설정 그대로
            Assert.Equal((HttpStatusCode)422, await Buy(player));
        }

        [Fact(DisplayName = "R-124 출시 서버 (AllowAdminReceiptOverride 없음): 관리자 API 422 notAllowed, 저장소에 fake가 있어도 무시")]
        public async Task ReceiptOverrideLocked()
        {
            var (player, _) = await Guest(_rcLocked);
            var admin = _rcLocked.CreateClient();
            admin.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            string url = AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/receipts";
            var res = await admin.PostAsync(url, Body(new AdminReceiptsRequest { Override = "fake" }));
            Assert.Equal((HttpStatusCode)422, res.StatusCode);
            Assert.Equal("notAllowed", (await Read<AdminReceipts>(res)).Reason);
            _rcLocked.Services.GetRequiredService<IStore>().SetReceiptOverride(ServerSetup.DefaultGame, "fake"); // 예전에 남은 값이 있어도
            var now = await Read<AdminReceipts>(await admin.GetAsync(url));
            Assert.Equal((false, "off"), (now.Allowed, now.Active));
            Assert.Equal((HttpStatusCode)422, await Buy(player));
        }

        [Fact(DisplayName = "R-124 결제 검증 바꾸기는 관리자만: 서브 관리자는 보기 200 · 바꾸기 403")]
        public async Task ReceiptOverrideSubAdmin()
        {
            var (boss, me) = await Guest(_factory);
            _factory.Services.GetRequiredService<MasterAccounts>().Add(me.AccountId);
            boss.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            var (sub, them) = await Guest(_factory);
            sub.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            Assert.Equal(HttpStatusCode.OK, (await boss.PostAsync(AdminRoutes.Prefix + "/accounts/" + them.AccountId + "/role", Body(new AdminRoleRequest { Role = Game.Online.AccountRoles.SubAdmin }))).StatusCode);
            string url = AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/receipts";
            Assert.Equal(HttpStatusCode.OK, (await sub.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await sub.PostAsync(url, Body(new AdminReceiptsRequest { Override = "fake" }))).StatusCode);
        }

        [Fact(DisplayName = "관리자 (개발 중 AdminGoogle=off): 키만 맞으면 로그인 없이 상태 · 우편, 키가 틀리면 그대로 404")]
        public async Task KeyOnlyWhenGoogleOff()
        {
            var (player, them) = await Guest(_keyOnly);
            var admin = _keyOnly.CreateClient();
            admin.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, "wrong");
            Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(AdminRoutes.Prefix + "/status")).StatusCode);
            admin.DefaultRequestHeaders.Remove(AdminRoutes.KeyHeader);
            admin.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            Assert.False((await Read<AdminKeyResponse>(await admin.PostAsync(AdminRoutes.Prefix + "/key", null))).Google);
            Assert.Equal(AdminRoutes.KeyOnlyAdmin, (await Read<AdminStatus>(await admin.GetAsync(AdminRoutes.Prefix + "/status"))).You);
            var sent = await Read<AdminMailResponse>(await admin.PostAsync(AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/mail",
                Body(new AdminMailRequest { AccountIds = new List<string> { them.AccountId }, Resource = "supply", Amount = 100 })));
            Assert.Equal((true, 1), (sent.Ok, sent.Sent));
            var box = await Read<MailListResponse>(await player.GetAsync(OnlineRoutes.Mail(ServerSetup.DefaultGame)));
            Assert.Single(box.Mail, m => m.Kind == MailKinds.AdminGift && m.Amount == 100);
        }

[Fact(DisplayName = "R-118 버전 · 점검: /v1/status는 인증 없이, 관리자가 바꾸면 바로 반영 (버전은 있는 칸만, 점검은 통째), Clear면 서버 설정으로")]
        public async Task StatusNotice()
        {
            var anyone = _keyOnly.CreateClient();
            var first = await Read<ServerStatusResponse>(await anyone.GetAsync(OnlineRoutes.Status));
            Assert.Null(first.MinVersion);
            Assert.False(first.Maintenance.On);

            var admin = _keyOnly.CreateClient();
            admin.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            var set = await admin.PostAsync(AdminRoutes.Prefix + "/notice", Body(new AdminStatusNotice { Override = new ServerStatusResponse { MinVersion = "1.2.0", Maintenance = new MaintenanceInfo { On = true, EndsAtUnixSeconds = 2_000_000_000 } } }));
            Assert.Equal(HttpStatusCode.OK, set.StatusCode);
            var now = await Read<ServerStatusResponse>(await anyone.GetAsync(OnlineRoutes.Status));
            Assert.Equal(("1.2.0", true, 2_000_000_000L), (now.MinVersion, now.Maintenance.On, now.Maintenance.EndsAtUnixSeconds));
            Assert.True(Game.Flow.AppStatus.Evaluate(now, "1.1.9", 1_900_000_000).UpdateRequired);

            var wrong = _keyOnly.CreateClient();
            wrong.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, "wrong");
            Assert.Equal(HttpStatusCode.NotFound, (await wrong.PostAsync(AdminRoutes.Prefix + "/notice", Body(new AdminStatusNotice { Clear = true }))).StatusCode);

            await admin.PostAsync(AdminRoutes.Prefix + "/notice", Body(new AdminStatusNotice { Clear = true }));
            var cleared = await Read<ServerStatusResponse>(await anyone.GetAsync(OnlineRoutes.Status));
            Assert.Null(cleared.MinVersion);
            Assert.False(cleared.Maintenance.On);
        }

        [Fact(DisplayName = "R-122 모집 배너 켜고 끄기: 관리자가 끄면 공개 /content에 실리고 서버가 그 배너 모집을 거절(422), 다시 켜면 됨, 키가 틀리면 404")]
        public async Task BannerToggles()
        {
            var (player, them) = await Guest(_keyOnly);
            var admin = _keyOnly.CreateClient();
            admin.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            string url = AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/banners";
            var list = await Read<AdminBannerList>(await admin.GetAsync(url));
            Assert.Contains(list.Banners, b => b.Id == "standard" && !b.Off);

            var off = await Read<AdminBannerList>(await admin.PostAsync(url, Body(new AdminBannersRequest { Items = { new ContentToggle { Id = "standard", Off = true }, new ContentToggle { Id = "noSuch", Off = true } } })));
            Assert.True(off.Banners.Single(b => b.Id == "standard").Off);
            var content = await Read<ContentToggles>(await _keyOnly.CreateClient().GetAsync(OnlineRoutes.Content(ServerSetup.DefaultGame)));
            Assert.True(content.IsOff(ContentKinds.Banner, "standard"));
            Assert.DoesNotContain(content.Items, x => x.Id == "noSuch"); // 모르는 배너는 무시

            var actions = OnlineRoutes.Actions(ServerSetup.DefaultGame);
            var save = await Read<CloudSave>(await player.GetAsync(OnlineRoutes.Save(ServerSetup.DefaultGame)));
            var draw = Game.Flow.PlayerActionRunner.DrawGacha("standard", 1, 7);
            var rejected = await player.PostAsync(actions, Body(new ActionSubmission { BaseRevision = save.Revision, Actions = { draw } }));
            Assert.Equal((HttpStatusCode)422, rejected.StatusCode);

            await admin.PostAsync(url, Body(new AdminBannersRequest()));
            Assert.Empty((await Read<ContentToggles>(await _keyOnly.CreateClient().GetAsync(OnlineRoutes.Content(ServerSetup.DefaultGame)))).Items);
            var ok = await player.PostAsync(actions, Body(new ActionSubmission { BaseRevision = save.Revision, Actions = { draw } }));
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            var verdict = await Read<ActionVerdict>(ok);
            Assert.NotEqual(7UL, verdict.Seeds.Single()); // 모집 시드는 서버가 자기 값과 섞어 정하고, 쓴 시드를 돌려준다 (검토 7-3)

            var wrong = _keyOnly.CreateClient();
            wrong.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, "wrong");
            Assert.Equal(HttpStatusCode.NotFound, (await wrong.GetAsync(url)).StatusCode);
        }

        [Fact(DisplayName = "R-197 쿠폰: 관리자가 만들면 유저가 코드로 받는다 (보상 우편 → mail.claim으로 지갑에), 같은 계정 두 번째는 used, 없는 코드 unknown, 기한 expired, 전체 횟수 soldOut, 잘못 만들면 422, 지우면 unknown, 키가 틀리면 404")]
        public async Task CouponFlow()
        {
            var (player, me) = await Guest(_keyOnly);
            var (second, _) = await Guest(_keyOnly);
            var admin = _keyOnly.CreateClient();
            admin.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            string url = AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/coupons";
            string redeem = OnlineRoutes.Coupon(ServerSetup.DefaultGame);
            long now = ServerTests.Clock.ToUnixTimeSeconds();
            Game.Flow.Coupon Make(string code, long ends = 0, long max = 0) => new Game.Flow.Coupon
            {
                Code = code, EndsAtUnixSeconds = ends, MaxUses = max, Note = "시험",
                Rewards = { new CouponReward { Resource = "gem", Amount = 70 }, new CouponReward { Resource = "supply", Amount = 900 } },
            };

            var wrong = _keyOnly.CreateClient();
            wrong.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, "wrong");
            Assert.Equal(HttpStatusCode.NotFound, (await wrong.GetAsync(url)).StatusCode);
            var bad = await admin.PostAsync(url, Body(Make("ab")));
            Assert.Equal((HttpStatusCode)422, bad.StatusCode);
            Assert.Equal(CouponResults.BadCode, (await Read<AdminCouponList>(bad)).Reason);
            Assert.Equal((HttpStatusCode)422, (await admin.PostAsync(url, Body(new Game.Flow.Coupon { Code = "NOREWARD" }))).StatusCode);

            string code = "T" + System.Guid.NewGuid().ToString("N").Substring(0, 10).ToUpperInvariant();
            var made = await Read<AdminCouponList>(await admin.PostAsync(url, Body(Make(code.ToLowerInvariant()))));
            Assert.Contains(made.Coupons, c => c.Code == code && c.Used == 0);
            await admin.PostAsync(url, Body(Make(code + "-OLD", ends: now)));
            await admin.PostAsync(url, Body(Make(code + "-ONE", max: 1)));

            Assert.Equal(HttpStatusCode.Unauthorized, (await _keyOnly.CreateClient().PostAsync(redeem, Body(new CouponRequest { Code = code }))).StatusCode);
            Assert.Equal(CouponResults.Unknown, (await Read<CouponResponse>(await player.PostAsync(redeem, Body(new CouponRequest { Code = "NO-SUCH" })))).Result);
            var got = await Read<CouponResponse>(await player.PostAsync(redeem, Body(new CouponRequest { Code = " " + code.ToLowerInvariant() })));
            Assert.Equal((CouponResults.Ok, 2), (got.Result, got.Rewards.Count));
            Assert.Equal(CouponResults.Used, (await Read<CouponResponse>(await player.PostAsync(redeem, Body(new CouponRequest { Code = code })))).Result);
            Assert.Equal(CouponResults.Expired, (await Read<CouponResponse>(await player.PostAsync(redeem, Body(new CouponRequest { Code = code + "-OLD" })))).Result);
            Assert.Equal(CouponResults.Ok, (await Read<CouponResponse>(await second.PostAsync(redeem, Body(new CouponRequest { Code = code + "-ONE" })))).Result);
            Assert.Equal(CouponResults.SoldOut, (await Read<CouponResponse>(await player.PostAsync(redeem, Body(new CouponRequest { Code = code + "-ONE" })))).Result);

            // 보상은 우편으로 → 받기
            var box = await Read<MailListResponse>(await player.GetAsync(OnlineRoutes.Mail(ServerSetup.DefaultGame)));
            var mine = box.Mail.Where(m => m.Kind == MailKinds.Coupon).ToList();
            Assert.Equal(new[] { ("gem", 70L, code), ("supply", 900L, code) }, mine.Select(m => (m.Resource, m.Amount, m.Note)).OrderBy(x => x.Resource));
            var save = await Read<CloudSave>(await player.GetAsync(OnlineRoutes.Save(ServerSetup.DefaultGame)));
            long gem = SaveJson.Read(save.Json).Wallet.TryGetValue("gem", out var g0) ? g0 : 0;
            var claim = await player.PostAsync(OnlineRoutes.Actions(ServerSetup.DefaultGame), Body(new ActionSubmission { BaseRevision = save.Revision, Actions = { PlayerActionRunner.ClaimMail(mine.Single(m => m.Resource == "gem")) } }));
            Assert.True(claim.StatusCode == HttpStatusCode.OK, await claim.Content.ReadAsStringAsync());
            Assert.Equal(gem + 70, SaveJson.Read((await Read<CloudSave>(await player.GetAsync(OnlineRoutes.Save(ServerSetup.DefaultGame)))).Json).Wallet["gem"]);

            // 관리자 목록에 쓴 횟수, 고쳐도 그대로, 지우면 없는 코드
            var list = await Read<AdminCouponList>(await admin.GetAsync(url));
            Assert.Equal(1, list.Coupons.Single(c => c.Code == code).Used);
            var edited = await Read<AdminCouponList>(await admin.PostAsync(url, Body(Make(code, max: 5))));
            Assert.Equal((1L, 5L), (edited.Coupons.Single(c => c.Code == code).Used, edited.Coupons.Single(c => c.Code == code).MaxUses));
            var gone = await Read<AdminCouponList>(await admin.DeleteAsync(url + "/" + code));
            Assert.DoesNotContain(gone.Coupons, c => c.Code == code);
            Assert.Equal(CouponResults.Unknown, (await Read<CouponResponse>(await second.PostAsync(redeem, Body(new CouponRequest { Code = code })))).Result);
        }

        [Fact(DisplayName = "R-123 상점 상품 (관리자): 목록에 결제 상품 · 엽전 · 금괴 치장, 끄면 공개 content에 실리고 서버가 구매 거절, 기본 끔 상품은 켜야 구매")]
        public async Task ProductToggles()
        {
            var (player, them) = await Guest(_keyOnly);
            var admin = _keyOnly.CreateClient();
            admin.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            string url = AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/products";
            var list = await Read<AdminProductList>(await admin.GetAsync(url));
            Assert.Contains(list.Products, p => p.Id == "supply_pack_small" && p.Shown && !p.DefaultOff);
            Assert.Contains(list.Products, p => p.Id == "gem_pack_medium" && !p.Shown && p.DefaultOff);
            Assert.Contains(list.Products, p => p.Id == "armor_brown" && p.Kind == "cosmetic:armor");

            var set = await Read<AdminProductList>(await admin.PostAsync(url, Body(new AdminBannersRequest { Items = {
                new ContentToggle { Id = "supply_pack_small", Off = true }, new ContentToggle { Id = "gem_pack_medium", Off = false },
                new ContentToggle { Id = "gold_pack_small", Off = false }, new ContentToggle { Id = "noSuch", Off = true } } })));
            Assert.False(set.Products.Single(p => p.Id == "supply_pack_small").Shown);
            Assert.True(set.Products.Single(p => p.Id == "gem_pack_medium").Shown);
            var content = await Read<ContentToggles>(await _keyOnly.CreateClient().GetAsync(OnlineRoutes.Content(ServerSetup.DefaultGame)));
            Assert.True(content.IsOff(ContentKinds.Product, "supply_pack_small"));
            Assert.DoesNotContain(content.Items, x => x.Id == "gold_pack_small" || x.Id == "noSuch"); // 기본값 그대로 · 모르는 id는 적지 않음

            var actions = OnlineRoutes.Actions(ServerSetup.DefaultGame);
            var save = await Read<CloudSave>(await player.GetAsync(OnlineRoutes.Save(ServerSetup.DefaultGame)));
            var off = Game.Flow.PlayerActionRunner.Purchase("supply_pack_small", "fake:" + System.Guid.NewGuid().ToString("N"));
            Assert.Equal((HttpStatusCode)422, (await player.PostAsync(actions, Body(new ActionSubmission { BaseRevision = save.Revision, Actions = { off } }))).StatusCode);
            var on = Game.Flow.PlayerActionRunner.Purchase("gem_pack_medium", "fake:" + System.Guid.NewGuid().ToString("N"));
            Assert.Equal(HttpStatusCode.OK, (await player.PostAsync(actions, Body(new ActionSubmission { BaseRevision = save.Revision, Actions = { on } }))).StatusCode);

            await admin.PostAsync(url, Body(new AdminBannersRequest()));
            Assert.Empty((await Read<ContentToggles>(await _keyOnly.CreateClient().GetAsync(OnlineRoutes.Content(ServerSetup.DefaultGame)))).Items);
        }

                private static StringContent Body(object o) => new StringContent(OnlineJson.Write(o), Encoding.UTF8, "application/json");
        private static async Task<T> Read<T>(HttpResponseMessage r) => OnlineJson.Read<T>(await r.Content.ReadAsStringAsync());

        private static async Task<(HttpClient c, SignInResponse who)> Guest(WebApplicationFactory<Program> f)
        {
            var c = f.CreateClient();
            var who = await Read<SignInResponse>(await c.PostAsync(OnlineRoutes.GuestSignIn, null));
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", who.Token);
            await c.GetAsync(OnlineRoutes.Save(ServerSetup.DefaultGame)); // 게임에 들어옴
            return (c, who);
        }

        [Fact(DisplayName = "관리자: 키 설정이 없으면 관리자 주소는 404, 페이지 파일은 열리지만 키가 들어 있지 않다")]
        public async Task OffWithoutKey()
        {
            var (c, who) = await Guest(_noKey);
            _noKey.Services.GetRequiredService<MasterAccounts>().Add(who.AccountId);
            c.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, "anything");
            Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync(AdminRoutes.Prefix + "/key", null)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(AdminRoutes.Prefix + "/status")).StatusCode);
            var page = await c.GetAsync("/unitygame1.html");
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.DoesNotContain(Key, await page.Content.ReadAsStringAsync());
        }

        [Fact(DisplayName = "관리자: 키가 틀리면 404, 토큰 없으면 401, 마스터가 아니면 403, 둘 다 맞으면 상태 · 계정 · 세이브 · 영토")]
        public async Task KeyAndMasterRequired()
        {
            var (c, who) = await Guest(_factory);
            var bare = _factory.CreateClient();
            bare.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, "wrong");
            Assert.Equal(HttpStatusCode.NotFound, (await bare.PostAsync(AdminRoutes.Prefix + "/key", null)).StatusCode);
            var keyOnly = _factory.CreateClient();
            keyOnly.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            var k = await keyOnly.PostAsync(AdminRoutes.Prefix + "/key", null);
            Assert.Equal(HttpStatusCode.OK, k.StatusCode);
            Assert.True((await Read<AdminKeyResponse>(k)).Google);
            Assert.Equal(HttpStatusCode.Unauthorized, (await keyOnly.GetAsync(AdminRoutes.Prefix + "/status")).StatusCode);
            c.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(AdminRoutes.Prefix + "/status")).StatusCode);

            _factory.Services.GetRequiredService<MasterAccounts>().Add(who.AccountId);
            var st = await Read<AdminStatus>(await c.GetAsync(AdminRoutes.Prefix + "/status"));
            Assert.Equal(who.AccountId, st.You);
            Assert.Contains(ServerSetup.DefaultGame, st.Games);
            await c.GetAsync(OnlineRoutes.Me); // 앱이 켜질 때 → 마지막 접속
            var list = await Read<AdminAccountList>(await c.GetAsync(AdminRoutes.Prefix + "/accounts"));
            Assert.Contains(list.Accounts, a => a.AccountId == who.AccountId && a.Games.ContainsKey(ServerSetup.DefaultGame));
            Assert.Equal(ServerTests.Clock.ToUnixTimeSeconds(), list.Accounts.Single(a => a.AccountId == who.AccountId).LastSeenAtUnixSeconds);
            var d = await Read<AdminAccountDetail>(await c.GetAsync(AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/accounts/" + who.AccountId));
            Assert.True(d.Revision > 0);
            Assert.NotNull(d.Wallet);
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/territory")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(AdminRoutes.Prefix + "/games/nope/territory")).StatusCode);
        }

        [Fact(DisplayName = "H8 계정 등급: 관리자가 정함, 서브 관리자 = 보기 · 우편 · 공지만 (운영 켜고 끄기 · 등급 지정 403, 개발 행동 없음), 저장소 관리자 = 마스터와 같음, 처음 관리자는 바꿀 수 없음")]
        public async Task AccountRoles()
        {
            var (boss, me) = await Guest(_factory);
            _factory.Services.GetRequiredService<MasterAccounts>().Add(me.AccountId);
            boss.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            var (sub, them) = await Guest(_factory);
            sub.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            string Role(string id) => AdminRoutes.Prefix + "/accounts/" + id + "/role";
            string banners = AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/banners";

            Assert.Equal(HttpStatusCode.Forbidden, (await sub.GetAsync(AdminRoutes.Prefix + "/status")).StatusCode); // 일반
            Assert.Equal(HttpStatusCode.OK, (await boss.PostAsync(Role(them.AccountId), Body(new AdminRoleRequest { Role = Game.Online.AccountRoles.SubAdmin }))).StatusCode);
            var st = await Read<AdminStatus>(await sub.GetAsync(AdminRoutes.Prefix + "/status"));
            Assert.Equal(Game.Online.AccountRoles.SubAdmin, st.YourRole);
            Assert.Equal(HttpStatusCode.OK, (await sub.GetAsync(AdminRoutes.Prefix + "/accounts")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await sub.GetAsync(AdminRoutes.Prefix + "/notice")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await sub.PostAsync(AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/mail", Body(new AdminMailRequest { AccountIds = new List<string> { me.AccountId }, Resource = "gold", Amount = 1 }))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await sub.GetAsync(banners)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await sub.PostAsync(Role(them.AccountId), Body(new AdminRoleRequest { Role = Game.Online.AccountRoles.Admin }))).StatusCode);
            var subMe = await Read<ProfileResponse>(await sub.GetAsync(OnlineRoutes.Me));
            Assert.Equal((Game.Online.AccountRoles.SubAdmin, false), (subMe.Role, subMe.IsMaster)); // 개발 행동 없음

            Assert.Equal(HttpStatusCode.OK, (await boss.PostAsync(Role(them.AccountId), Body(new AdminRoleRequest { Role = Game.Online.AccountRoles.Admin }))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await sub.GetAsync(banners)).StatusCode);
            Assert.True((await Read<ProfileResponse>(await sub.GetAsync(OnlineRoutes.Me))).IsMaster);
            var list = await Read<AdminAccountList>(await boss.GetAsync(AdminRoutes.Prefix + "/accounts"));
            Assert.Contains(list.Accounts, a => a.AccountId == me.AccountId && a.Fixed && a.Role == Game.Online.AccountRoles.Admin);
            Assert.Contains(list.Accounts, a => a.AccountId == them.AccountId && !a.Fixed && a.Role == Game.Online.AccountRoles.Admin);

            var fixedRes = await sub.PostAsync(Role(me.AccountId), Body(new AdminRoleRequest { Role = null }));
            Assert.Equal((HttpStatusCode)422, fixedRes.StatusCode);
            Assert.Equal("fixed", (await Read<AdminRoleResponse>(fixedRes)).Reason);
            Assert.Equal((HttpStatusCode)422, (await boss.PostAsync(Role(them.AccountId), Body(new AdminRoleRequest { Role = "king" }))).StatusCode);
            Assert.Equal((HttpStatusCode)422, (await boss.PostAsync(Role("acct-nobody"), Body(new AdminRoleRequest { Role = Game.Online.AccountRoles.SubAdmin }))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await boss.PostAsync(Role(them.AccountId), Body(new AdminRoleRequest { Role = null }))).StatusCode); // 일반으로
            Assert.Equal(HttpStatusCode.Forbidden, (await sub.GetAsync(AdminRoutes.Prefix + "/status")).StatusCode);
            Assert.Null((await Read<ProfileResponse>(await sub.GetAsync(OnlineRoutes.Me))).Role);
        }

        [Fact(DisplayName = "관리자 우편: 지정 계정에 운영 선물 → 받는 사람이 mail.claim으로 지갑에, 틀린 자원 · 양은 422, 없는 계정만이면 noTarget")]
        public async Task GiftMail()
        {
            var (admin, me) = await Guest(_factory);
            _factory.Services.GetRequiredService<MasterAccounts>().Add(me.AccountId);
            admin.DefaultRequestHeaders.Add(AdminRoutes.KeyHeader, Key);
            var (player, them) = await Guest(_factory);
            string url = AdminRoutes.Prefix + "/games/" + ServerSetup.DefaultGame + "/mail";

            Assert.Equal((HttpStatusCode)422, (await admin.PostAsync(url, Body(new AdminMailRequest { AccountIds = new List<string> { them.AccountId }, Resource = "wood", Amount = 5 }))).StatusCode);
            Assert.Equal((HttpStatusCode)422, (await admin.PostAsync(url, Body(new AdminMailRequest { AccountIds = new List<string> { them.AccountId }, Resource = "gem", Amount = AdminRoutes.MaxAmount + 1 }))).StatusCode);
            var none = await Read<AdminMailResponse>(await admin.PostAsync(url, Body(new AdminMailRequest { AccountIds = new List<string> { "acct-nobody" }, Resource = "gem", Amount = 5 })));
            Assert.Equal(("noTarget", 0), (none.Reason, none.Sent));

            var sent = await Read<AdminMailResponse>(await admin.PostAsync(url, Body(new AdminMailRequest { AccountIds = new List<string> { them.AccountId }, Resource = "gem", Amount = 30, Note = "점검 보상" })));
            Assert.Equal((true, 1), (sent.Ok, sent.Sent));
            var box = await Read<MailListResponse>(await player.GetAsync(OnlineRoutes.Mail(ServerSetup.DefaultGame)));
            var gift = Assert.Single(box.Mail, m => m.Kind == MailKinds.AdminGift);
            Assert.Equal(("gem", 30L, "점검 보상"), (gift.Resource, gift.Amount, gift.Note));

            var save = await Read<CloudSave>(await player.GetAsync(OnlineRoutes.Save(ServerSetup.DefaultGame)));
            var claim = await player.PostAsync(OnlineRoutes.Actions(ServerSetup.DefaultGame), Body(new ActionSubmission { BaseRevision = save.Revision, Actions = { PlayerActionRunner.ClaimMail(gift) } }));
            Assert.True(claim.StatusCode == HttpStatusCode.OK, await claim.Content.ReadAsStringAsync());
            var before = SaveJson.Read(save.Json);
            var after = SaveJson.Read((await Read<ActionVerdict>(claim)).Save.Json);
            long had = before.Wallet.TryGetValue("gem", out var g) ? g : 0;
            Assert.Equal(had + 30, after.Wallet["gem"]);
        }
    }
}
