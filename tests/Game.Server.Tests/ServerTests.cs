using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Game.Battle.Model.Simulation;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Flow;
using Game.Foundation.Time;
using Game.Online;
using Game.Server;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Game.Server.Tests
{
    /// <summary>참고 서버: 게스트 계정, 클라우드 세이브(Revision 충돌), 전투 검증·반영 (verification R-40).</summary>
    public class ServerTests : IClassFixture<ServerTests.Factory>
    {
        /// <summary>서버 시각을 고정해 기기 쪽 계산과 같게 한다.</summary>
        public static readonly DateTimeOffset Clock = new DateTimeOffset(2026, 11, 9, 0, 0, 0, TimeSpan.Zero);

        public sealed class Factory : WebApplicationFactory<Program>
        {
            protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
            {
                TestStore.Isolate(builder);
                builder.ConfigureServices(s =>
                {
                    s.RemoveAll<ITimeProvider>();
                    s.AddSingleton<ITimeProvider>(new ManualTimeProvider(Clock));
                });
            }
        }

        private readonly Factory _factory;
        public ServerTests(Factory f) { _factory = f; }

        private static string DataRoot => ServerPaths.DataRoot(null);
        private static readonly string Save = OnlineRoutes.Save(ServerSetup.DefaultGame);
        private static readonly string Battles = OnlineRoutes.Battles(ServerSetup.DefaultGame);

        private async Task<HttpClient> SignedIn()
        {
            var c = _factory.CreateClient();
            var r = await c.PostAsync(OnlineRoutes.GuestSignIn, null);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var who = OnlineJson.Read<SignInResponse>(await r.Content.ReadAsStringAsync());
            Assert.NotNull(who.Token);
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", who.Token);
            return c;
        }

        private static StringContent Body(object o) => new StringContent(OnlineJson.Write(o), Encoding.UTF8, "application/json");

        private static async Task<T> Read<T>(HttpResponseMessage r) => OnlineJson.Read<T>(await r.Content.ReadAsStringAsync());

        /// <summary>
        /// 그 계정의 깃발 하나를 장부에 바로 둔다 (장수 · 편성 없이). R-172: 공격하려면 상대 원과 겹친 내 깃발이 있어야 해서,
        /// 공성전을 보는 시험의 공격자에게 근처 깃발을 준다 (꽂기로 두면 유일한 편성 장수가 깃발에 묶임).
        /// </summary>
        internal static async Task OwnFlagNear(IServiceProvider services, HttpClient c, string at, long radiusM = 3000)
        {
            string me = OnlineJson.Read<ProfileResponse>(await (await c.GetAsync(OnlineRoutes.Me)).Content.ReadAsStringAsync()).AccountId;
            Game.Foundation.Geo.GeoPoint.TryParse(at, out var p);
            var fd = Game.Territory.TerritoryDefs.Load(new FileDataSource(DataRoot)).Flags;
            string key = Game.Territory.FlagDefs.KeyOf(fd.CellOf(p));
            long now = Clock.ToUnixTimeSeconds();
            services.GetRequiredService<IGameStore>().WithTerritory(ServerSetup.DefaultGame, TerritoryScope.Keys(key), owners =>
            {
                owners[key] = new TerritoryOwner { RegionId = key, OwnerAccountId = me, GeneralId = "x", RadiusM = radiusM, SinceUnixSeconds = now, CollectedUnixSeconds = now };
                return 0;
            });
        }

        [Fact(DisplayName = "인증 없으면 401, 시각은 서버 시각")]
        public async Task AuthAndTime()
        {
            var c = _factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(Save)).StatusCode);
            var t = await Read<ServerTimeResponse>(await c.GetAsync(OnlineRoutes.Time));
            Assert.Equal(Clock.ToUnixTimeSeconds(), t.UnixSeconds);
        }

        [Fact(DisplayName = "틀린 요청은 500이 아니라 거절: 몸이 빈 수비 등록 = 422, 터무니없는 좌표의 영지 조회 = 서버 오류 아님 (2026-12-06 검토 7-11 · 7-12)")]
        public async Task BadRequestsAreNotServerErrors()
        {
            var c = await SignedIn();
            string game = ServerSetup.DefaultGame;
            var empty = await c.PostAsync(OnlineRoutes.TerritoryDefense(game), new StringContent("", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, empty.StatusCode);
            var broken = await c.PostAsync(OnlineRoutes.TerritoryDefense(game), new StringContent("{", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, broken.StatusCode);
            var far = await c.GetAsync(OnlineRoutes.Territory(game) + "?at=1e15,0&r=100");
            Assert.True((int)far.StatusCode < 500, "status " + (int)far.StatusCode);
            var plant = await c.PostAsync(OnlineRoutes.TerritoryPlant(game), Body(new PlantRequest { Location = "1e25,0", GeneralId = "general_a" }));
            Assert.True((int)plant.StatusCode < 500, "status " + (int)plant.StatusCode);
        }

        [Fact(DisplayName = "클라우드 세이브: 처음엔 새 게임(Revision 1), 세이브 통째 올리기 경로는 없다 (R-41, PUT은 405) — 세이브는 그대로")]
        public async Task CloudSave()
        {
            var c = await SignedIn();
            var first = await Read<CloudSave>(await c.GetAsync(Save));
            Assert.Equal(1, first.Revision);
            Assert.NotNull(StrategyGameModule.FromJson(first.Json));

            var put = await c.PutAsync(Save, Body(new { BaseRevision = 1, Json = first.Json }));
            Assert.Equal(HttpStatusCode.MethodNotAllowed, put.StatusCode);
            Assert.Equal(1, (await Read<CloudSave>(await c.GetAsync(Save))).Revision);
        }

        [Fact(DisplayName = "R-64 결제: 가짜 영수증(fake:)은 참고 서버가 받고 자원을 반영, 같은 영수증 다시·영수증 없음·다른 형식은 422")]
        public async Task Purchase()
        {
            var c = await SignedIn();
            var actions = OnlineRoutes.Actions(ServerSetup.DefaultGame);
            var first = await Read<CloudSave>(await c.GetAsync(Save));
            long gold = StrategyGameModule.FromJson(first.Json).Wallet["gold"];
            string receipt = "fake:gold_pack_small:" + System.Guid.NewGuid();
            var ok = await c.PostAsync(actions, Body(new ActionSubmission { BaseRevision = first.Revision, Actions = { Game.Flow.PlayerActionRunner.Purchase("gold_pack_small", receipt) } }));
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            var v = await Read<ActionVerdict>(ok);
            Assert.Equal(gold + 1000, StrategyGameModule.FromJson(v.Save.Json).Wallet["gold"]);
            foreach (var r in new[] { receipt, "", "store:real-receipt" })
            {
                var bad = await c.PostAsync(actions, Body(new ActionSubmission { BaseRevision = v.Save.Revision, Actions = { Game.Flow.PlayerActionRunner.Purchase("gold_pack_small", r) } }));
                Assert.Equal((HttpStatusCode)422, bad.StatusCode);
            }
        }

        /// <summary>스토어에 알리기가 실패하기도 하는 검증기 (영수증은 모두 받음, 거래 id = 영수증).</summary>
        private sealed class FlakySettler : IReceiptVerifier, IReceiptSettler
        {
            public bool Down = true;
            public int Calls;
            public ReceiptVerdict Verify(string productId, string receipt) => ReceiptVerdict.Ok(receipt);
            public bool Settle(string productId, string receipt, bool consumable) { Calls++; return !Down; }
        }

        [Fact(DisplayName = "R-116 ④ 스토어 확인 다시 시도: 알리기가 실패한 결제는 지급은 되고 기록에 남아, 세이브를 받을 때 다시 알린다 · 알린 것과 3일 지난 것은 다시 알리지 않는다")]
        public async Task SettleRetry()
        {
            var module = (StrategyGameModule)_factory.Services.GetRequiredService<GameRegistry>().Find(ServerSetup.DefaultGame);
            var store = _factory.Services.GetRequiredService<IGameStore>();
            var before = module.Receipts;
            var flaky = new FlakySettler();
            module.Receipts = flaky;
            try
            {
                var c = _factory.CreateClient();
                var who = OnlineJson.Read<SignInResponse>(await (await c.PostAsync(OnlineRoutes.GuestSignIn, null)).Content.ReadAsStringAsync());
                c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", who.Token);
                var first = await Read<CloudSave>(await c.GetAsync(Save));
                string receipt = "tx-" + Guid.NewGuid();
                var bought = await c.PostAsync(OnlineRoutes.Actions(ServerSetup.DefaultGame), Body(new ActionSubmission { BaseRevision = first.Revision, Actions = { PlayerActionRunner.Purchase("gold_pack_small", receipt) } }));
                Assert.Equal(HttpStatusCode.OK, bought.StatusCode); // 알리기가 실패해도 지급은 됨
                Assert.Equal(1, flaky.Calls);
                Assert.False(store.ReceiptOf(ServerSetup.DefaultGame, receipt).Settled);

                await c.GetAsync(Save); // 아직 스토어에 닿지 않음: 다시 해 보고 그대로 남음
                Assert.Equal(2, flaky.Calls);
                Assert.False(store.ReceiptOf(ServerSetup.DefaultGame, receipt).Settled);

                flaky.Down = false;
                await c.GetAsync(Save);
                Assert.Equal(3, flaky.Calls);
                Assert.True(store.ReceiptOf(ServerSetup.DefaultGame, receipt).Settled);
                await c.GetAsync(Save); // 알린 것은 다시 알리지 않는다
                Assert.Equal(3, flaky.Calls);

                // 3일이 지난 못 알린 결제는 다시 알리지 않는다 (스토어가 이미 환불)
                long now = Clock.ToUnixTimeSeconds();
                store.RecordReceipts(ServerSetup.DefaultGame, new[] { new ReceiptRecord { TransactionId = "old-" + receipt, ProductId = "gold_pack_small", AccountId = who.AccountId, Receipt = "old", AtUnixSeconds = now - StrategyGameModule.SettleRetrySeconds - 1 } });
                Assert.Equal(0, module.SettlePending(who.AccountId));
                Assert.Equal(3, flaky.Calls);
            }
            finally { module.Receipts = before; }
        }

        [Fact(DisplayName = "R-117 결제 복원: 영구 상품은 같은 계정이면 지급 없이 Ok (세이브에 있으면 그대로), 다른 계정이면 otherAccount로 422, 소모성은 422")]
        public async Task RestorePurchase()
        {
            var a = await SignedIn();
            var b = await SignedIn();
            var actions = OnlineRoutes.Actions(ServerSetup.DefaultGame);
            string receipt = "fake:remove_banner_permanent:" + System.Guid.NewGuid();
            var first = await Read<CloudSave>(await a.GetAsync(Save));
            var bought = await Read<ActionVerdict>(await a.PostAsync(actions, Body(new ActionSubmission { BaseRevision = first.Revision, Actions = { PlayerActionRunner.Purchase("remove_banner_permanent", receipt) } })));
            Assert.True(bought.Valid, bought.Reason);
            Assert.True(StrategyGameModule.FromJson(bought.Save.Json).AdFreeForever);

            var again = await a.PostAsync(actions, Body(new ActionSubmission { BaseRevision = bought.Save.Revision, Actions = { PlayerActionRunner.RestorePurchase("remove_banner_permanent", receipt) } }));
            Assert.Equal(HttpStatusCode.OK, again.StatusCode);
            var restored = await Read<ActionVerdict>(again);
            Assert.Equal(StrategyGameModule.FromJson(bought.Save.Json).Wallet["gold"], StrategyGameModule.FromJson(restored.Save.Json).Wallet["gold"]);

            var bSave = await Read<CloudSave>(await b.GetAsync(Save));
            var stolen = await b.PostAsync(actions, Body(new ActionSubmission { BaseRevision = bSave.Revision, Actions = { PlayerActionRunner.RestorePurchase("remove_banner_permanent", receipt) } }));
            Assert.Equal((HttpStatusCode)422, stolen.StatusCode);

            // 처음 보는 영구 상품 영수증의 복원 = 반영 + 기록 (다시 사기로는 못 씀)
            string fresh = "fake:remove_banner_permanent:" + System.Guid.NewGuid();
            var newOne = await Read<ActionVerdict>(await b.PostAsync(actions, Body(new ActionSubmission { BaseRevision = bSave.Revision, Actions = { PlayerActionRunner.RestorePurchase("remove_banner_permanent", fresh) } })));
            Assert.True(newOne.Valid, newOne.Reason);
            Assert.True(StrategyGameModule.FromJson(newOne.Save.Json).AdFreeForever);
            var buyAfter = await b.PostAsync(actions, Body(new ActionSubmission { BaseRevision = newOne.Save.Revision, Actions = { PlayerActionRunner.Purchase("remove_banner_permanent", fresh) } }));
            Assert.Equal((HttpStatusCode)422, buyAfter.StatusCode);
            var consumable = await b.PostAsync(actions, Body(new ActionSubmission { BaseRevision = newOne.Save.Revision, Actions = { PlayerActionRunner.RestorePurchase("gold_pack_small", "fake:g:" + System.Guid.NewGuid()) } }));
            Assert.Equal((HttpStatusCode)422, consumable.StatusCode);
        }

        [Fact(DisplayName = "R-86 마스터: 개발 행동 dev.*은 마스터 계정만 (아니면 422), 프로필에 IsMaster")]
        public async Task MasterOnlyDevActions()
        {
            var c = _factory.CreateClient();
            var who = OnlineJson.Read<SignInResponse>(await (await c.PostAsync(OnlineRoutes.GuestSignIn, null)).Content.ReadAsStringAsync());
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", who.Token);
            var actions = OnlineRoutes.Actions(ServerSetup.DefaultGame);
            var first = await Read<CloudSave>(await c.GetAsync(Save));
            Assert.False((await Read<ProfileResponse>(await c.GetAsync(OnlineRoutes.Me))).IsMaster);
            var denied = await c.PostAsync(actions, Body(new ActionSubmission { BaseRevision = first.Revision, Actions = { PlayerActionRunner.DevGrant("supply", 1000) } }));
            Assert.Equal((HttpStatusCode)422, denied.StatusCode);

            _factory.Services.GetRequiredService<MasterAccounts>().Add(who.AccountId);
            Assert.True((await Read<ProfileResponse>(await c.GetAsync(OnlineRoutes.Me))).IsMaster);
            long supply = StrategyGameModule.FromJson(first.Json).Wallet["supply"];
            var ok = await c.PostAsync(actions, Body(new ActionSubmission { BaseRevision = first.Revision, Actions = { PlayerActionRunner.DevGrant("supply", 1000) } }));
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            var after = StrategyGameModule.FromJson((await Read<ActionVerdict>(ok)).Save.Json);
            Assert.Equal(supply + 1000, after.Wallet["supply"]);
        }

        [Fact(DisplayName = "R-181 마스터 가짜 계정: 마스터만 목록 · 만들기 · 바꿔 타기, 바꾸면 그 계정(마스터 아님)으로, 실제 유저 · 남의 가짜 계정으로는 못 바꿈")]
        public async Task MasterAlts()
        {
            async Task<(HttpClient c, SignInResponse who)> Guest()
            {
                var cl = _factory.CreateClient();
                var w = OnlineJson.Read<SignInResponse>(await (await cl.PostAsync(OnlineRoutes.GuestSignIn, null)).Content.ReadAsStringAsync());
                cl.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", w.Token);
                return (cl, w);
            }
            var (c, master) = await Guest();
            var (other, user) = await Guest();
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(OnlineRoutes.MasterAlts)).StatusCode); // 아직 마스터 아님
            _factory.Services.GetRequiredService<MasterAccounts>().Add(master.AccountId);

            string name = "가" + System.Guid.NewGuid().ToString("N").Substring(0, 6);
            Assert.Equal((HttpStatusCode)422, (await c.PostAsync(OnlineRoutes.MasterAlts, Body(new AltCreateRequest { Nickname = "x" }))).StatusCode); // 닉네임 규칙
            var created = await Read<AltCreateResponse>(await c.PostAsync(OnlineRoutes.MasterAlts, Body(new AltCreateRequest { Nickname = name })));
            Assert.True(created.Ok, created.Reason);
            Assert.Equal(name, created.Alt.Nickname);
            var list = await Read<AltListResponse>(await c.GetAsync(OnlineRoutes.MasterAlts));
            Assert.Equal(created.Alt.AccountId, Assert.Single(list.Alts).AccountId);

            // 바꿔 타기: 그 계정 토큰 → /me = 가짜 계정, 마스터 아님
            var sw = await Read<SignInResponse>(await c.PostAsync(OnlineRoutes.MasterAltSwitch(created.Alt.AccountId), null));
            Assert.Equal(created.Alt.AccountId, sw.AccountId);
            var alt = _factory.CreateClient();
            alt.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sw.Token);
            var me = await Read<ProfileResponse>(await alt.GetAsync(OnlineRoutes.Me));
            Assert.Equal((created.Alt.AccountId, name, false), (me.AccountId, me.Nickname, me.IsMaster));
            Assert.Equal(HttpStatusCode.Forbidden, (await alt.GetAsync(OnlineRoutes.MasterAlts)).StatusCode); // 가짜 계정은 마스터 기능 없음

            // 실제 유저 · 남이 바꿔 타기는 안 됨
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync(OnlineRoutes.MasterAltSwitch(user.AccountId), null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync(OnlineRoutes.MasterAltSwitch(created.Alt.AccountId), null)).StatusCode);

            // 지우기 (2026-12-13): 남 · 실제 유저 · 가짜 계정 자신은 못 지움, 만든 마스터가 지우면 바로 사라지고 그 토큰도 끝
            Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync(OnlineRoutes.MasterAlt(created.Alt.AccountId))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.DeleteAsync(OnlineRoutes.MasterAlt(user.AccountId))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await alt.DeleteAsync(OnlineRoutes.MasterAlt(created.Alt.AccountId))).StatusCode);
            await alt.GetAsync(OnlineRoutes.Save(ServerSetup.DefaultGame)); // 게임 자료가 있는 계정
            Assert.True((await Read<AltDeleteResponse>(await c.DeleteAsync(OnlineRoutes.MasterAlt(created.Alt.AccountId)))).Ok);
            Assert.Empty((await Read<AltListResponse>(await c.GetAsync(OnlineRoutes.MasterAlts))).Alts);
            Assert.Equal(HttpStatusCode.Unauthorized, (await alt.GetAsync(OnlineRoutes.Me)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.DeleteAsync(OnlineRoutes.MasterAlt(created.Alt.AccountId))).StatusCode); // 이미 없음
            Assert.Equal(HttpStatusCode.OK, (await other.GetAsync(OnlineRoutes.Me)).StatusCode); // 다른 계정은 그대로
            var again = await Read<AltCreateResponse>(await c.PostAsync(OnlineRoutes.MasterAlts, Body(new AltCreateRequest { Nickname = name }))); // 그 이름을 다시 쓸 수 있다
            Assert.True(again.Ok, again.Reason);
        }

        [Fact(DisplayName = "R-180 마스터 꽂기 범위: 마스터는 범위 밖도 꽂고, 요청에 KeepRange(위치 무시 끔)를 실으면 일반 계정처럼 outOfRange. 일반 계정은 늘 범위를 본다")]
        public async Task MasterPlantRange()
        {
            string game = ServerSetup.DefaultGame;
            async Task<(HttpClient c, SignInResponse who, string gid, long rev)> Guest()
            {
                var cl = _factory.CreateClient();
                var w = OnlineJson.Read<SignInResponse>(await (await cl.PostAsync(OnlineRoutes.GuestSignIn, null)).Content.ReadAsStringAsync());
                cl.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", w.Token);
                var cloud = await Read<CloudSave>(await cl.GetAsync(OnlineRoutes.Save(game)));
                return (cl, w, SaveJson.Read(cloud.Json).CompositionsFor(null)[0].GeneralId, cloud.Revision);
            }
            const string here = "35.1012,128.9001", far = "35.1912,128.9001"; // 약 10km (첫 계급 반지름 1km)
            var (user, _, ugid, urev) = await Guest();
            var no = await Read<PlantResponse>(await user.PostAsync(OnlineRoutes.TerritoryPlant(game), Body(new PlantRequest { Location = here, Target = far, GeneralId = ugid, BaseRevision = urev })));
            Assert.Equal(PlantReasons.OutOfRange, no.Reason);

            var (master, who, gid, rev) = await Guest();
            _factory.Services.GetRequiredService<MasterAccounts>().Add(who.AccountId);
            var kept = await Read<PlantResponse>(await master.PostAsync(OnlineRoutes.TerritoryPlant(game), Body(new PlantRequest { Location = here, Target = far, GeneralId = gid, BaseRevision = rev, KeepRange = true })));
            Assert.Equal(PlantReasons.OutOfRange, kept.Reason);
            var ok = await Read<PlantResponse>(await master.PostAsync(OnlineRoutes.TerritoryPlant(game), Body(new PlantRequest { Location = here, Target = far, GeneralId = gid, BaseRevision = rev })));
            Assert.True(ok.Ok, ok.Reason);
        }

        [Fact(DisplayName = "R-41 행동 제출: 서버가 같은 규칙으로 적용(200), 안 되는 행동은 422, 옛 세이브는 409")]
        public async Task Actions()
        {
            var c = await SignedIn();
            var actions = OnlineRoutes.Actions(ServerSetup.DefaultGame);
            var first = await Read<CloudSave>(await c.GetAsync(Save));
            var create = new ActionSubmission { BaseRevision = first.Revision, Actions = { Game.Flow.PlayerActionRunner.CreateUnit("catapult") } };
            var ok = await c.PostAsync(actions, Body(create));
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            var v = await Read<ActionVerdict>(ok);
            Assert.Equal(2, v.Save.Revision);
            var state = StrategyGameModule.FromJson(v.Save.Json);
            Assert.Equal(StrategyGameModule.FromJson(first.Json).Units.Count + 1, state.Units.Count);

            var bad = await c.PostAsync(actions, Body(new ActionSubmission { BaseRevision = 2, Actions = { Game.Flow.PlayerActionRunner.DisbandUnit("u99") } }));
            Assert.Equal((HttpStatusCode)422, bad.StatusCode);
            Assert.Equal(VerdictReasons.BadAction, (await Read<ActionVerdict>(bad)).Reason);
            Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync(actions, Body(create))).StatusCode);
        }

[Fact(DisplayName = "R-163 · R-166 · R-167 깃발전 (서버): 맵 골라 꽂기 → 수비판 저장 (판 + 1) → 공격자가 기기에서 깃발전 → 서버가 명령 기록으로 다시 돌려 반영, 이기고 없애기면 깃발이 사라짐 · R-169 적 깃발 놓기는 마스터만")]
        public async Task CrowdFlagBattle()
        {
            var attacker = await SignedIn();
            var defender = await SignedIn();
            const string here = "37.3012,127.3101";
            var game = ServerSetup.DefaultGame;
            var dSave = SaveJson.Read((await Read<CloudSave>(await defender.GetAsync(Save))).Json);
            string dGen = dSave.CompositionsFor(null)[0].GeneralId;
            var plant = await Read<PlantResponse>(await defender.PostAsync(OnlineRoutes.TerritoryPlant(game), Body(new PlantRequest { Location = here, GeneralId = dGen, MapId = "crowd_forest" })));
            Assert.True(plant.Ok, plant.Reason);
            Assert.Equal("crowd_forest", plant.Flag.MapId);
            string flagKey = plant.Flag.RegionId;

            var board = new DefenseBoard { Places = { new Game.Battle.Model.Crowd.CrowdBoardPlace { GeneralId = dGen, Row = 0, Col = 1, Stance = Game.Battle.Model.Crowd.CrowdStances.Guard } } };
            var boardRes = await defender.PostAsync(OnlineRoutes.TerritoryBoard(game), Body(new FlagBoardRequest { FlagKey = flagKey, Board = board }));
            Assert.True(boardRes.StatusCode == HttpStatusCode.OK, await boardRes.Content.ReadAsStringAsync());
            var flag = (await Read<PlantResponse>(boardRes)).Flag;
            Assert.Equal(2, flag.Defense.Version);
            var notMine = await attacker.PostAsync(OnlineRoutes.TerritoryBoard(game), Body(new FlagBoardRequest { FlagKey = flagKey, Board = board }));
            Assert.Equal((HttpStatusCode)422, notMine.StatusCode);

            // 공격자: 겹친 내 깃발 (R-172) → 준비 → 기기에서 깃발전 (모두 위임) → 제출 (이기면 없애기)
            await OwnFlagNear(_factory.Services, attacker, "37.3162,127.3101");
            Assert.Equal(HttpStatusCode.OK, (await attacker.PostAsync(OnlineRoutes.TerritorySiege(game), Body(new SiegeRequest { FlagKey = flagKey, Location = here }))).StatusCode);
            var source = new FileDataSource(DataRoot);
            var defs = DefinitionSet.Load(source, "ancientwar");
            var flow = new StoryFlow(defs, source, new ManualTimeProvider(Clock));
            var aCloud = await Read<CloudSave>(await attacker.GetAsync(Save));
            var aState = SaveJson.Read(aCloud.Json);
            flow.Tick(aState);
            var plan = flow.Prepare(aState, new SortieRequest { StepId = TerritoryBattles.StepIdOf(flagKey), Seed = 9, Delegate = true, Location = here, Defense = flag.Defense });
            Assert.True(plan.Ok, string.Join("\n", plan.Errors));
            var battle = CrowdSorties.New(defs, source, CrowdSorties.Setup(defs, source, plan, "crowd_forest"));
            for (int t = 0; t < 3500 && !battle.IsOver; t++) battle.Step();
            var sub = CrowdSorties.SubmissionOf(plan, battle, aCloud.Revision, FlagActions.Remove);
            var res = await attacker.PostAsync(Battles, Body(sub));
            Assert.True(res.StatusCode == HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
            var v = await Read<BattleVerdict>(res);
            Assert.True(v.Valid, v.Reason);
            Assert.Equal(sub.ClaimedHash, v.Hash);
            var owners = await Read<TerritoryResponse>(await defender.GetAsync(OnlineRoutes.Territory(game)));
            bool won = v.Winner == StoryFlow.PlayerTeam;
            Assert.Equal(!won, owners.Owners.Exists(o => o.RegionId == flagKey));

            // 적 깃발 놓기: 마스터가 아니면 403
            var seed = await attacker.PostAsync(OnlineRoutes.TerritoryDevSeed(game), Body(new DevSeedRequest { Location = here }));
            Assert.Equal(HttpStatusCode.Forbidden, seed.StatusCode);
        }

        [Fact(DisplayName = "R-218 떠돌이 부대 (서버): 겹친 내 깃발이 없으면 거절, 있으면 명령 기록으로 확인해 반영 — 이긴 · 진 기록이 세이브에 남고 영토 장부에는 아무것도 안 생김")]
        public async Task BandBattle()
        {
            var me = await SignedIn();
            var source = new FileDataSource(DataRoot);
            var defs = DefinitionSet.Load(source, "ancientwar");
            var flow = new StoryFlow(defs, source, new ManualTimeProvider(Clock));
            Game.Foundation.Geo.GeoPoint.TryParse("36.5000,127.8000", out var center);
            var band = Bands.Around(defs, flow.Territory, null, center, 100_000, Clock.ToUnixTimeSeconds()).Find(b => b.Tier.Id == "beginner");
            var cloud = await Read<CloudSave>(await me.GetAsync(Save));
            var state = SaveJson.Read(cloud.Json);
            flow.Tick(state);
            var plan = flow.Prepare(state, new SortieRequest { StepId = TerritoryBattles.StepIdOf(band.Key), Seed = 9, Delegate = true });
            Assert.True(plan.Ok, string.Join("\n", plan.Errors));
            var battle = CrowdSorties.New(defs, source, CrowdSorties.Setup(defs, source, plan));
            for (int t = 0; t < 6000 && !battle.IsOver; t++) battle.Step();
            var sub = CrowdSorties.SubmissionOf(plan, battle, cloud.Revision);
            Assert.Equal(VerdictReasons.BadSortie, (await Read<BattleVerdict>(await me.PostAsync(Battles, Body(sub)))).Reason); // 겹친 내 깃발이 없음
            await OwnFlagNear(_factory.Services, me, band.Cell.ToString(), 1000);
            var v = await Read<BattleVerdict>(await me.PostAsync(Battles, Body(sub)));
            Assert.True(v.Valid, v.Reason);
            var after = SaveJson.Read(v.Save.Json);
            bool won = v.Winner == StoryFlow.PlayerTeam;
            Assert.Equal(won, Bands.Beaten(after, band));
            Assert.Equal(won, after.LearnedFormations.Contains(band.Formation));
            Assert.True(after.BandWaits.ContainsKey(band.Key));
            var owners = await Read<TerritoryResponse>(await me.GetAsync(OnlineRoutes.Territory(ServerSetup.DefaultGame)));
            Assert.DoesNotContain(owners.Owners, o => Bands.IsKey(o.RegionId));
        }

        [Fact(DisplayName = "R-195 파견 = 집을 떠남 (서버): 꽂으면 서버가 내 세이브에서 그 장수 병사를 빼고 저장 (판 + 1, Save로 돌려줌), 기기 판이 다르면 staleSave, 회수하면 남은 병사가 돌아온 세이브")]
        public async Task DispatchWritesSave()
        {
            var me = await SignedIn();
            const string here = "37.2012,127.2101";
            var game = ServerSetup.DefaultGame;
            var cloud = await Read<CloudSave>(await me.GetAsync(Save));
            var state = SaveJson.Read(cloud.Json);
            string gid = state.CompositionsFor(null)[0].GeneralId;
            var gu = Game.Campaign.Roster.GeneralUnits.Of(state, gid);
            long home0 = state.FindUnit(gu.UnitId).Troops;
            // 낡은 판 = staleSave (깃발 없음)
            var stale = await Read<PlantResponse>(await me.PostAsync(OnlineRoutes.TerritoryPlant(game), Body(new PlantRequest { Location = here, GeneralId = gid, BaseRevision = cloud.Revision + 5 })));
            Assert.Equal(PlantReasons.StaleSave, stale.Reason);
            Assert.Equal(cloud.Revision, stale.Save.Revision);
            // 꽂기: 판 + 1, 병사가 빠진 세이브
            var plant = await Read<PlantResponse>(await me.PostAsync(OnlineRoutes.TerritoryPlant(game), Body(new PlantRequest { Location = here, GeneralId = gid, BaseRevision = cloud.Revision })));
            Assert.True(plant.Ok, plant.Reason);
            Assert.Equal(cloud.Revision + 1, plant.Save.Revision);
            var after = SaveJson.Read(plant.Save.Json);
            Assert.Equal(home0 - gu.Troops, after.FindUnit(gu.UnitId).Troops);
            Assert.Equal(0, Game.Campaign.Roster.GeneralUnits.Of(after, gid).Troops);
            Assert.True(plant.Flag.Defense.Corps[0].FromHome);
            Assert.Equal(plant.Save.Revision, (await Read<CloudSave>(await me.GetAsync(Save))).Revision);
            // 깃발 기록 (R-217): 나가 있는 동안은 파견 시각, 회수하면 기록이 생긴다
            var records = await Read<FlagRecordResponse>(await me.GetAsync(OnlineRoutes.FlagRecords(game)));
            Assert.Equal(plant.Flag.SinceUnixSeconds, records.OnFlagSince[gid]);
            Assert.Empty(records.Generals);
            // 회수: 병사가 돌아옴
            var rec = await Read<RecallResponse>(await me.PostAsync(OnlineRoutes.TerritoryRecall(game), Body(new RecallRequest { FlagKey = plant.Flag.RegionId, BaseRevision = plant.Save.Revision })));
            Assert.True(rec.Ok, rec.Reason);
            var back = SaveJson.Read(rec.Save.Json);
            Assert.Equal(plant.Save.Revision + 1, rec.Save.Revision);
            Assert.Equal(home0, back.FindUnit(gu.UnitId).Troops);
            Assert.Equal(gu.Troops, Game.Campaign.Roster.GeneralUnits.Of(back, gid).Troops);
            records = await Read<FlagRecordResponse>(await me.GetAsync(OnlineRoutes.FlagRecords(game)));
            Assert.Empty(records.OnFlagSince);
            Assert.Equal(0, records.Generals[gid].Lost);
        }

        [Fact(DisplayName = "R-42 깃발 꽂기 · 회수도 서버 시각까지 부상 회복을 먼저: 부상 기간이 끝난 장수(세이브에는 아직 부상)를 보내면 되고 저장한 세이브에서는 회복돼 있다 · 낡은 판 회수는 지금 세이브를 돌려줌 · 아직 부상 중이면 generalBusy")]
        public async Task DispatchCatchesUpInjury()
        {
            const string here = "37.2512,127.2601";
            var game = ServerSetup.DefaultGame;
            // 첫 장수를 부상으로 바꾼 세이브를 가진 계정 (until = 부상이 끝나는 시각). 세이브 통째 올리기 경로가 없어 저장소에 바로 쓴다
            async Task<(HttpClient c, string gid, long revision)> Hurt(long until)
            {
                var c = _factory.CreateClient();
                var who = OnlineJson.Read<SignInResponse>(await (await c.PostAsync(OnlineRoutes.GuestSignIn, null)).Content.ReadAsStringAsync());
                c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", who.Token);
                var cloud = await Read<CloudSave>(await c.GetAsync(Save));
                var state = SaveJson.Read(cloud.Json);
                string gid = state.CompositionsFor(null)[0].GeneralId;
                state.FindGeneral(gid).Status = Game.Campaign.Roster.GeneralStatus.SeriousInjury;
                state.FindGeneral(gid).StatusUntilUnixSeconds = until;
                var (ok, up) = _factory.Services.GetRequiredService<IGameStore>().PutSave(game, who.AccountId, cloud.Revision, SaveJson.Write(state), Clock.ToUnixTimeSeconds());
                Assert.True(ok);
                Assert.Equal(Game.Campaign.Roster.GeneralStatus.SeriousInjury, SaveJson.Read(up.Json).FindGeneral(gid).Status);
                return (c, gid, up.Revision);
            }
            // 부상 기간이 이미 끝났지만 세이브에는 아직 부상 (기기는 화면에서 회복해 보인다): 꽂기가 되고, 저장한 세이브에서는 회복
            var (me, gid, rev) = await Hurt(Clock.ToUnixTimeSeconds() - 60);
            var plant = await Read<PlantResponse>(await me.PostAsync(OnlineRoutes.TerritoryPlant(game), Body(new PlantRequest { Location = here, GeneralId = gid, BaseRevision = rev })));
            Assert.True(plant.Ok, plant.Reason);
            Assert.Equal(Game.Campaign.Roster.GeneralStatus.Available, SaveJson.Read(plant.Save.Json).FindGeneral(gid).Status);
            // 회수가 낡은 판이면 지금 세이브를 돌려준다 (기기가 그것으로 바꾸고 다시 보냄)
            var stale = await Read<RecallResponse>(await me.PostAsync(OnlineRoutes.TerritoryRecall(game), Body(new RecallRequest { FlagKey = plant.Flag.RegionId, BaseRevision = plant.Save.Revision + 3 })));
            Assert.Equal(RecallReasons.StaleSave, stale.Reason);
            Assert.Equal(plant.Save.Revision, stale.Save.Revision);
            // 아직 부상 중인 장수는 그대로 거절
            var (other, gid2, rev2) = await Hurt(Clock.ToUnixTimeSeconds() + 86400);
            var no = await Read<PlantResponse>(await other.PostAsync(OnlineRoutes.TerritoryPlant(game), Body(new PlantRequest { Location = "37.2912,127.3001", GeneralId = gid2, BaseRevision = rev2 })));
            Assert.Equal(PlantReasons.GeneralBusy, no.Reason);
        }

        [Fact(DisplayName = "R-113 공성전 준비: 서버가 시작 시각 기록, 수비자 우편에 알림, 다른 공격자는 busy, 준비 중 취소하면 알림도 사라짐, 준비 없이 낸 공성전은 거절")]
        public async Task SiegePrepFlow()
        {
            var attacker = await SignedIn();
            var defender = await SignedIn();
            var third = await SignedIn();
            const string here = "37.4012,127.1101";
            var mailUrl = OnlineRoutes.Mail(ServerSetup.DefaultGame);
            var dSave = SaveJson.Read((await Read<CloudSave>(await defender.GetAsync(Save))).Json);
            var plant = await defender.PostAsync(OnlineRoutes.TerritoryPlant(ServerSetup.DefaultGame), Body(new PlantRequest { Location = here, GeneralId = dSave.CompositionsFor(null)[0].GeneralId }));
            Assert.True(plant.StatusCode == HttpStatusCode.OK, await plant.Content.ReadAsStringAsync());
            var flagKey = (await Read<PlantResponse>(plant)).Flag.RegionId;

            var siege = OnlineRoutes.TerritorySiege(ServerSetup.DefaultGame);
            await OwnFlagNear(_factory.Services, attacker, "37.4162,127.1101"); // 겹친 내 깃발 (R-172)
            await OwnFlagNear(_factory.Services, third, "37.3862,127.1101");
            var r = await attacker.PostAsync(siege, Body(new SiegeRequest { FlagKey = flagKey, Location = here }));
            Assert.True(r.StatusCode == HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
            var started = await Read<SiegeResponse>(r);
            long prep = Game.Territory.TerritoryDefs.Load(new FileDataSource(DataRoot)).Flags.SiegePrepSeconds; // 지금 데이터 0 (화면 전까지 준비 없음)
            Assert.Equal(Clock.ToUnixTimeSeconds() + prep, started.StartsAtUnixSeconds);
            var alert = Assert.Single((await Read<MailListResponse>(await defender.GetAsync(mailUrl))).Mail, m => m.Kind == MailKinds.SiegeAlert);
            Assert.Equal(flagKey, alert.RegionId);

            var busy = await third.PostAsync(siege, Body(new SiegeRequest { FlagKey = flagKey, Location = here }));
            Assert.Equal(SiegeReasons.Busy, (await Read<SiegeResponse>(busy)).Reason);

            // 준비 시간이 지나지 않은 공성전 제출은 거절 (서버 시각 고정 = 시작 시각). 준비 0이면 이 검사는 없다 (규칙 검사는 TerritoryFlagTests.SiegePrep)
            if (prep > 0)
            {
                var aSave = await Read<CloudSave>(await attacker.GetAsync(Save));
                var early = await attacker.PostAsync(Battles, Body(new BattleSubmission { BaseRevision = aSave.Revision, StepId = "territory." + flagKey, Location = here }));
                Assert.Equal(VerdictReasons.BadSortie, (await Read<BattleVerdict>(early)).Reason);
            }

            var cancel = await attacker.PostAsync(OnlineRoutes.TerritorySiegeCancel(ServerSetup.DefaultGame), Body(new SiegeRequest { FlagKey = flagKey }));
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
            Assert.DoesNotContain((await Read<MailListResponse>(await defender.GetAsync(mailUrl))).Mail, m => m.Kind == MailKinds.SiegeAlert);
            var again = await attacker.PostAsync(OnlineRoutes.TerritorySiegeCancel(ServerSetup.DefaultGame), Body(new SiegeRequest { FlagKey = flagKey }));
            Assert.Equal((HttpStatusCode)422, again.StatusCode);
        }

[Fact(DisplayName = "영토 범위 (Firestore 1단계): 내 깃발 원과 겹친 남의 원 안을 누르면 그 깃발과 공성전 (주변 범위로 찾음, R-172), 내 원이 없으면 그냥 꽂힘, 내 깃발에 나간 장수는 generalBusy")]
        public async Task PlantUsesNearScope()
        {
            var owner = await SignedIn();
            var other = await SignedIn();
            const string here = "37.2012,127.2101";
            var oSave = SaveJson.Read((await Read<CloudSave>(await owner.GetAsync(Save))).Json);
            var plantUrl = OnlineRoutes.TerritoryPlant(ServerSetup.DefaultGame);
            var first = await Read<PlantResponse>(await owner.PostAsync(plantUrl, Body(new PlantRequest { Location = here, GeneralId = oSave.CompositionsFor(null)[0].GeneralId })));
            Assert.True(first.Ok, first.Reason);

            var xSave = SaveJson.Read((await Read<CloudSave>(await other.GetAsync(Save))).Json);
            string gid = xSave.CompositionsFor(null)[0].GeneralId;
            await OwnFlagNear(_factory.Services, other, "37.2250,127.2101"); // 약 2.6km 북쪽, 원 3km → 남의 원과 겹침 (R-172)
            var inside = await Read<PlantResponse>(await other.PostAsync(plantUrl, Body(new PlantRequest { Location = "37.2050,127.2101", GeneralId = gid }))); // 약 420m
            Assert.Equal((PlantReasons.Siege, first.Flag.RegionId), (inside.Reason, inside.AttackKey));

            var far = await Read<PlantResponse>(await other.PostAsync(plantUrl, Body(new PlantRequest { Location = "37.1950,127.2101", GeneralId = gid }))); // 남의 원 안이지만 내 원 밖 → 그냥 꽂힘
            Assert.True(far.Ok, far.Reason);
            var again = await Read<PlantResponse>(await other.PostAsync(plantUrl, Body(new PlantRequest { Location = "37.2400,127.2101", GeneralId = gid })));
            Assert.Equal(PlantReasons.GeneralBusy, again.Reason); // 내 깃발 범위(주인)로 찾음
        }

        [Fact(DisplayName = "영토 지도 주변만 (db.md 8.1): ?at · r이면 반경 안 + 내 깃발 + 연합원 깃발만, 없거나 반경이 상한보다 크면 전체 (예전 앱)")]
        public async Task TerritoryMapAround()
        {
            var a = await SignedIn();
            var b = await SignedIn();
            var c = await SignedIn();
            var d = await SignedIn();
            var plantUrl = OnlineRoutes.TerritoryPlant(ServerSetup.DefaultGame);
            async Task<string> Plant(HttpClient who, string at)
            {
                var save = SaveJson.Read((await Read<CloudSave>(await who.GetAsync(Save))).Json);
                var r = await Read<PlantResponse>(await who.PostAsync(plantUrl, Body(new PlantRequest { Location = at, GeneralId = save.CompositionsFor(null)[0].GeneralId })));
                Assert.True(r.Ok, r.Reason);
                return r.Flag.RegionId;
            }
            string fa = await Plant(a, "35.1000,129.0000");
            string fb = await Plant(b, "35.1300,129.0000"); // 약 3km
            string fc = await Plant(c, "35.6000,129.0000"); // 약 55km
            string fd = await Plant(d, "35.9000,129.0000"); // 약 90km
            var route = OnlineRoutes.Alliances(ServerSetup.DefaultGame);
            var made = await Read<AllianceResponse>(await a.PostAsync(route, Body(new AllianceRequest { Name = "지도" + System.Guid.NewGuid().ToString("N").Substring(0, 4) })));
            Assert.True(made.Ok);
            Assert.True((await Read<AllianceResponse>(await d.PostAsync(OnlineRoutes.AllianceJoin(ServerSetup.DefaultGame, made.Alliance.Id), null))).Ok);

            async Task<System.Collections.Generic.HashSet<string>> View(HttpClient who, string url) =>
                new System.Collections.Generic.HashSet<string>((await Read<TerritoryResponse>(await who.GetAsync(url))).Owners.ConvertAll(o => o.RegionId));
            var near = await View(a, OnlineRoutes.TerritoryAround(ServerSetup.DefaultGame, "35.1000,129.0000", 10_000));
            Assert.Contains(fa, near);
            Assert.Contains(fb, near);
            Assert.DoesNotContain(fc, near); // 멀고 남의 깃발
            Assert.Contains(fd, near); // 멀어도 연합원 깃발
            var fromB = await View(b, OnlineRoutes.TerritoryAround(ServerSetup.DefaultGame, "35.6000,129.0000", 10_000)); // 다른 곳을 보면: 그곳 + 내 깃발
            Assert.Contains(fc, fromB);
            Assert.Contains(fb, fromB);
            Assert.DoesNotContain(fa, fromB);
            var all = await View(a, OnlineRoutes.Territory(ServerSetup.DefaultGame)); // 예전 앱: 전체
            Assert.True(new[] { fa, fb, fc, fd }.All(all.Contains));
            var wide = await View(a, OnlineRoutes.TerritoryAround(ServerSetup.DefaultGame, "35.1000,129.0000", StrategyGameModule.MapNearMaxM + 1));
            Assert.Contains(fc, wide); // 상한보다 넓게 보면 전체
        }

        [Fact(DisplayName = "R-112 출석: 서버 시각으로 하루 한 번, 보상은 우편 → mail.claim으로 받기, 같은 날 두 번은 already")]
        public async Task AttendanceFlow()
        {
            var c = await SignedIn();
            var url = OnlineRoutes.Attendance(ServerSetup.DefaultGame);
            var first = await Read<AttendanceResponse>(await c.PostAsync(url, null));
            Assert.Equal((AttendanceResults.Ok, 0), (first.Result, first.Index));
            Assert.Equal(AttendanceResults.Already, (await Read<AttendanceResponse>(await c.PostAsync(url, null))).Result);
            var box = await Read<MailListResponse>(await c.GetAsync(OnlineRoutes.Mail(ServerSetup.DefaultGame)));
            var mail = Assert.Single(box.Mail, m => m.Kind == MailKinds.Attendance);
            Assert.Equal((first.Mail.Resource, first.Mail.Amount), (mail.Resource, mail.Amount));
            var save = await Read<CloudSave>(await c.GetAsync(Save));
            var claim = await c.PostAsync(OnlineRoutes.Actions(ServerSetup.DefaultGame), Body(new ActionSubmission { BaseRevision = save.Revision, Actions = { PlayerActionRunner.ClaimMail(mail) } }));
            Assert.True(claim.StatusCode == HttpStatusCode.OK, await claim.Content.ReadAsStringAsync());
            var after = SaveJson.Read((await Read<ActionVerdict>(claim)).Save.Json);
            var before = SaveJson.Read(save.Json);
            Assert.Equal(before.Wallet[mail.Resource] + mail.Amount, after.Wallet[mail.Resource]);
        }

        [Fact(DisplayName = "R-49 연합: A가 만들고 B가 가입, 목록에 둘, 이름이 겹치면 422, 탈퇴하면 연합장이 넘어간다")]
        public async Task Alliances()
        {
            var a = await SignedIn();
            var b = await SignedIn();
            var route = OnlineRoutes.Alliances(ServerSetup.DefaultGame);
            var made = await Read<AllianceResponse>(await a.PostAsync(route, Body(new AllianceRequest { Name = "시험연합" + System.Guid.NewGuid().ToString("N").Substring(0, 4) })));
            Assert.True(made.Ok);
            Assert.Equal((HttpStatusCode)422, (await b.PostAsync(route, Body(new AllianceRequest { Name = made.Alliance.Name }))).StatusCode);
            var joined = await Read<AllianceResponse>(await b.PostAsync(OnlineRoutes.AllianceJoin(ServerSetup.DefaultGame, made.Alliance.Id), null));
            Assert.Equal(2, joined.Alliance.Members.Count);
            var list = await Read<AllianceListResponse>(await b.GetAsync(route));
            Assert.Equal(made.Alliance.Id, list.MineId);
            Assert.Equal(HttpStatusCode.OK, (await a.PostAsync(OnlineRoutes.AllianceLeave(ServerSetup.DefaultGame), null)).StatusCode);
            var after = await Read<AllianceListResponse>(await b.GetAsync(route));
            var mine = Assert.Single(after.Alliances, x => x.Id == made.Alliance.Id);
            Assert.Single(mine.Members);
            Assert.Equal(mine.Members[0], mine.LeaderAccountId);

            // R-50: 연합장(B)이 닫으면 A는 신청만, B가 수락하면 들어온다
            var manage = OnlineRoutes.AllianceManage(ServerSetup.DefaultGame);
            Assert.Equal(HttpStatusCode.OK, (await b.PostAsync(manage, Body(new AllianceManageRequest { Action = AllianceActions.Close }))).StatusCode);
            Assert.Equal(AllianceReasons.Requested, (await Read<AllianceResponse>(await a.PostAsync(OnlineRoutes.AllianceJoin(ServerSetup.DefaultGame, made.Alliance.Id), null))).Reason);
            Assert.Equal((HttpStatusCode)422, (await a.PostAsync(manage, Body(new AllianceManageRequest { Action = AllianceActions.Open }))).StatusCode); // A는 연합원 아님
            var aId = Assert.Single((await Read<AllianceListResponse>(await b.GetAsync(route))).Alliances, x => x.Id == made.Alliance.Id).Requests.Single();
            var accepted = await Read<AllianceResponse>(await b.PostAsync(manage, Body(new AllianceManageRequest { Action = AllianceActions.Accept, AccountId = aId })));
            Assert.Equal(2, accepted.Alliance.Members.Count);

            // R-214: 연합원 소식(레벨 · 깃발 · 접속), 공지, 연합장 넘기기 → 우편 → [확인]으로 지움
            await b.PostAsync(manage, Body(new AllianceManageRequest { Action = AllianceActions.Notice, Text = "오늘 밤 모여요" }));
            var info = await Read<AllianceListResponse>(await a.GetAsync(route));
            Assert.Equal(2, info.Members.Count);
            Assert.All(info.Members, m => Assert.True(m.Level >= 1));
            Assert.Equal("오늘 밤 모여요", info.Alliances.Single(x => x.Id == made.Alliance.Id).Notice);
            Assert.Equal(HttpStatusCode.OK, (await b.PostAsync(manage, Body(new AllianceManageRequest { Action = AllianceActions.Transfer, AccountId = aId }))).StatusCode);
            var note = Assert.Single((await Read<MailListResponse>(await a.GetAsync(OnlineRoutes.Mail(ServerSetup.DefaultGame)))).Mail, m => m.Kind == MailKinds.AllianceLeader);
            Assert.Equal(made.Alliance.Name, note.Note);
            var aSave = await Read<CloudSave>(await a.GetAsync(OnlineRoutes.Save(ServerSetup.DefaultGame)));
            var read = await Read<ActionVerdict>(await a.PostAsync(OnlineRoutes.Actions(ServerSetup.DefaultGame), Body(new ActionSubmission { BaseRevision = aSave.Revision, Actions = { PlayerActionRunner.ReadMail(note) } })));
            Assert.True(read.Valid, read.Reason);
            Assert.DoesNotContain((await Read<MailListResponse>(await a.GetAsync(OnlineRoutes.Mail(ServerSetup.DefaultGame)))).Mail, m => m.Id == note.Id);
        }

        [Fact(DisplayName = "닉네임: 정하면 내 계정·이름 찾기에 나오고, 남이 쓰는 이름(대소문자 무시)·규칙 밖은 422")]
        public async Task Nicknames()
        {
            var a = await SignedIn();
            var b = await SignedIn();
            string name = "N" + System.Guid.NewGuid().ToString("N").Substring(0, 6);
            var set = await a.PostAsync(OnlineRoutes.MyNickname, Body(new NicknameRequest { Nickname = name }));
            Assert.Equal(HttpStatusCode.OK, set.StatusCode);
            var me = await Read<ProfileResponse>(await a.GetAsync(OnlineRoutes.Me));
            Assert.Equal(name, me.Nickname);
            Assert.Equal((HttpStatusCode)422, (await b.PostAsync(OnlineRoutes.MyNickname, Body(new NicknameRequest { Nickname = name.ToLowerInvariant() }))).StatusCode);
            Assert.Equal((HttpStatusCode)422, (await b.PostAsync(OnlineRoutes.MyNickname, Body(new NicknameRequest { Nickname = "!" }))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await a.PostAsync(OnlineRoutes.MyNickname, Body(new NicknameRequest { Nickname = name }))).StatusCode); // 내 이름 다시
            var bMe = await Read<ProfileResponse>(await b.GetAsync(OnlineRoutes.Me));
            var names = await Read<NamesResponse>(await b.GetAsync(OnlineRoutes.Names(new[] { me.AccountId, bMe.AccountId })));
            Assert.Equal(name, names.Names[me.AccountId]);
            Assert.False(names.Names.ContainsKey(bMe.AccountId)); // b는 아직 없음
        }

        [Fact(DisplayName = "H7 닉네임 미리 확인: 인증 없이 규칙 · 사용 중(대소문자 무시)을 알려 주고, 토큰이 있으면 내 이름은 쓸 수 있음. 저장하지 않는다")]
        public async Task NicknameCheck()
        {
            var a = await SignedIn();
            var anon = _factory.CreateClient();
            string name = "C" + System.Guid.NewGuid().ToString("N").Substring(0, 6);
            string Q(string n) => OnlineRoutes.NicknameCheck + "?name=" + System.Uri.EscapeDataString(n);
            var free = await Read<NicknameResponse>(await anon.GetAsync(Q(name)));
            Assert.True(free.Ok);
            Assert.Null((await Read<ProfileResponse>(await a.GetAsync(OnlineRoutes.Me))).Nickname); // 확인은 저장하지 않음
            Assert.Equal(NicknameRules.BadName, (await Read<NicknameResponse>(await anon.GetAsync(Q("!")))).Reason);
            Assert.Equal(HttpStatusCode.OK, (await a.PostAsync(OnlineRoutes.MyNickname, Body(new NicknameRequest { Nickname = name }))).StatusCode);
            var taken = await Read<NicknameResponse>(await anon.GetAsync(Q(name.ToLowerInvariant())));
            Assert.False(taken.Ok);
            Assert.Equal(NicknameRules.Taken, taken.Reason);
            Assert.True((await Read<NicknameResponse>(await a.GetAsync(Q(name.ToLowerInvariant())))).Ok); // 내 이름
        }

        [Fact(DisplayName = "R-102 계정 삭제: 요청하면 7일 뒤 삭제 시각, 그 안에 다시 들어오면(/me) 취소")]
        public async Task DeleteAccountCancel()
        {
            var a = await SignedIn();
            var del = await Read<DeleteAccountResponse>(await a.PostAsync(OnlineRoutes.MyDelete, null));
            Assert.True(del.Ok);
            var now = await Read<ServerTimeResponse>(await a.GetAsync(OnlineRoutes.Time));
            Assert.InRange(del.PurgeAtUnixSeconds - now.UnixSeconds, AccountDeletion.GraceSeconds - 5, AccountDeletion.GraceSeconds);
            var me = await Read<ProfileResponse>(await a.GetAsync(OnlineRoutes.Me));
            Assert.True(me.DeletionCancelled);
            Assert.False((await Read<ProfileResponse>(await a.GetAsync(OnlineRoutes.Me))).DeletionCancelled);
        }

        [Fact(DisplayName = "R-102 계정 삭제: 유예가 지나면 토큰 · 닉네임 · 세이브 · 고용 등록이 모두 지워진다, 취소한 계정은 남는다")]
        public void DeleteAccountPurge()
        {
            var store = new InMemoryStore();
            var gone = store.CreateGuest();
            var kept = store.CreateGuest();
            Assert.True(store.SetNickname(gone.AccountId, "Gone" + System.Guid.NewGuid().ToString("N").Substring(0, 4)).Ok);
            store.PutSave("g", gone.AccountId, 0, "{}", 10);
            store.UpsertListing("g", new HireListing { OwnerAccountId = gone.AccountId, Kind = HireKinds.General, SourceId = "avatar" });
            store.WithAlliances("g", AllianceScope.Account(gone.AccountId), al => { al["al1"] = new Alliance { Id = "al1", Name = "삭제시험", LeaderAccountId = gone.AccountId, Members = { gone.AccountId, kept.AccountId } }; return 0; });
            long t = 1_000_000;
            Assert.Equal(t + AccountDeletion.GraceSeconds, store.RequestDeletion(gone.AccountId, t));
            Assert.Equal(t + AccountDeletion.GraceSeconds, store.RequestDeletion(gone.AccountId, t + 50)); // 다시 눌러도 처음 시각
            store.RequestDeletion(kept.AccountId, t);
            Assert.True(store.CancelDeletion(kept.AccountId));
            Assert.Equal(0, store.PurgeDeleted(t + AccountDeletion.GraceSeconds - 1));
            Assert.Equal(gone.AccountId, store.AccountOf(gone.Token));
            Assert.Equal(1, store.PurgeDeleted(t + AccountDeletion.GraceSeconds));
            Assert.Null(store.AccountOf(gone.Token));
            Assert.Null(store.NicknameOf(gone.AccountId));
            Assert.Empty(store.Listings("g", null).FindAll(l => l.OwnerAccountId == gone.AccountId));
            Assert.Equal(0, store.GetSave("g", gone.AccountId)?.Revision ?? 0);
            Assert.Equal(kept.AccountId, store.AccountOf(kept.Token));
            // 연합에서도 빠지고, 대표였으면 남은 사람이 대표 (검토 7-17)
            var al1 = store.ReadAlliances("g")["al1"];
            Assert.Equal(new System.Collections.Generic.List<string> { kept.AccountId }, al1.Members);
            Assert.Equal(kept.AccountId, al1.LeaderAccountId);
        }

        [Fact(DisplayName = "게임 목록·앱 id 찾기, 없는 게임은 404, 게임에 들어오면 가입 기록")]
        public async Task GamesAndMembership()
        {
            var c = await SignedIn();
            var games = await Read<GameListResponse>(await c.GetAsync(OnlineRoutes.Games));
            Assert.Contains(ServerSetup.DefaultGame, games.Games);
            var resolved = await Read<ResolveAppResponse>(await c.GetAsync(OnlineRoutes.ResolveApp("net.itgold.unitygame1")));
            Assert.Equal(ServerSetup.DefaultGame, resolved.Game);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(OnlineRoutes.ResolveApp("com.unknown"))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(OnlineRoutes.Save("nogame"))).StatusCode);

            Assert.Empty((await Read<GameListResponse>(await c.GetAsync(OnlineRoutes.MyGames))).Games);
            await c.GetAsync(Save);
            Assert.Equal(new[] { ServerSetup.DefaultGame }, (await Read<GameListResponse>(await c.GetAsync(OnlineRoutes.MyGames))).Games);
        }
    }

    /// <summary>여러 게임을 서버 한 곳에서: 같은 계정이라도 게임마다 세이브가 따로 (docs/impl/server.md 4.5).</summary>
    public class MultiGameTests : IClassFixture<MultiGameTests.TwoGames>
    {
        public sealed class TwoGames : WebApplicationFactory<Program>
        {
            protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
            {
                TestStore.Isolate(builder);
                builder.UseSetting("Game:Games:0:Code", "ancientwar");
                builder.UseSetting("Game:Games:0:Theme", "ancientwar");
                builder.UseSetting("Game:Games:0:PackageIds:0", "net.itgold.unitygame1");
                builder.UseSetting("Game:Games:1:Code", "secondgame");
                builder.UseSetting("Game:Games:1:Theme", "ancientwar");
                builder.UseSetting("Game:Games:1:PackageIds:0", "com.myproject.second");
                builder.ConfigureServices(s =>
                {
                    s.RemoveAll<ITimeProvider>();
                    s.AddSingleton<ITimeProvider>(new ManualTimeProvider(ServerTests.Clock));
                });
            }
        }

        private readonly TwoGames _f;
        public MultiGameTests(TwoGames f) { _f = f; }

        [Fact(DisplayName = "같은 계정, 게임마다 따로 세이브·Revision, 가입 기록은 두 게임 모두")]
        public async Task SeparateSaves()
        {
            var c = _f.CreateClient();
            var who = OnlineJson.Read<SignInResponse>(await (await c.PostAsync(OnlineRoutes.GuestSignIn, null)).Content.ReadAsStringAsync());
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", who.Token);

            var a = OnlineJson.Read<CloudSave>(await (await c.GetAsync(OnlineRoutes.Save("ancientwar"))).Content.ReadAsStringAsync());
            Assert.True(_f.Services.GetRequiredService<IGameStore>().PutSave("ancientwar", who.AccountId, a.Revision, a.Json, 1).ok); // 첫 게임 세이브만 한 판 올림

            var b = OnlineJson.Read<CloudSave>(await (await c.GetAsync(OnlineRoutes.Save("secondgame"))).Content.ReadAsStringAsync());
            Assert.Equal(1, b.Revision); // 첫 게임 저장과 무관
            var a2 = OnlineJson.Read<CloudSave>(await (await c.GetAsync(OnlineRoutes.Save("ancientwar"))).Content.ReadAsStringAsync());
            Assert.Equal(2, a2.Revision);

            var mine = OnlineJson.Read<GameListResponse>(await (await c.GetAsync(OnlineRoutes.MyGames)).Content.ReadAsStringAsync());
            Assert.Equal(new[] { "ancientwar", "secondgame" }, mine.Games);
            var resolved = OnlineJson.Read<ResolveAppResponse>(await (await c.GetAsync(OnlineRoutes.ResolveApp("com.myproject.second"))).Content.ReadAsStringAsync());
            Assert.Equal("secondgame", resolved.Game);
        }

        [Fact(DisplayName = "등록표: 같은 게임 코드·같은 앱 id를 두 번 등록하면 거절")]
        public void RegistryGuards()
        {
            var store = new InMemoryStore();
            var src = new FileDataSource(ServerPaths.DataRoot(null));
            var time = new ManualTimeProvider(ServerTests.Clock);
            var r = new GameRegistry().Register(new StrategyGameModule("g1", new[] { "app.one" }, src, "ancientwar", time, store));
            Assert.Throws<ArgumentException>(() => r.Register(new StrategyGameModule("g1", new string[0], src, "ancientwar", time, store)));
            Assert.Throws<ArgumentException>(() => r.Register(new StrategyGameModule("g2", new[] { "app.one" }, src, "ancientwar", time, store)));
        }
    }
}

namespace Game.Server.Tests
{
    /// <summary>기기용 HTTP 클라이언트(HttpOnlineService + CloudSync)를 실제 참고 서버에 붙여 끝까지 (테스트용 전송 = HttpClient).</summary>
    public class ClientEndToEndTests : IClassFixture<ServerTests.Factory>
    {
        private sealed class HttpClientTransport : IOnlineTransport
        {
            private readonly HttpClient _c;
            public HttpClientTransport(HttpClient c) { _c = c; }
            public void Send(string method, string path, string jsonBody, string bearerToken, Action<int, string> done)
            {
                var req = new HttpRequestMessage(new HttpMethod(method), path);
                if (jsonBody != null) req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                if (bearerToken != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
                var res = _c.SendAsync(req).GetAwaiter().GetResult();
                done((int)res.StatusCode, res.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            }
        }

        private readonly ServerTests.Factory _f;
        public ClientEndToEndTests(ServerTests.Factory f) { _f = f; }

        [Fact(DisplayName = "서버가 꺼져 있으면(네트워크 실패) 기기 세이브로 계속")]
        public void ServerDown()
        {
            var down = new HttpOnlineService(new DownTransport(), ServerSetup.DefaultGame);
            SyncResult r = null;
            new CloudSync(down, null).Start(null, 3, x => r = x);
            Assert.Equal((SyncOutcomes.Offline, 3L), (r.Outcome, r.Revision));
        }

        private sealed class DownTransport : IOnlineTransport
        {
            public void Send(string method, string path, string jsonBody, string bearerToken, Action<int, string> done) => done(0, null);
        }
    }
}
