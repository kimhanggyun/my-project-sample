using System.Collections.Generic;
using Game.Online;
using System.Linq;
using Game.Campaign;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Economy;
using Game.Flow;
using Game.Foundation.Math;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>장수 모집 (generals.md 5장, verification R-51).</summary>
    public class GachaTests
    {
        private static CampaignState Rich(long gem = 1_000_000)
        {
            var s = StartingKitService.CreateNewGame(Kit.D);
            s.Wallet[ResourceIds.Gem] = gem;
            return s;
        }

        [Fact(DisplayName = "R-51 공개 확률: 장수마다 = 등급 확률 ÷ 그 등급 장수 수, 합 = 1")]
        public void Rates()
        {
            var rates = new GachaService(Kit.D).Rates("standard");
            long sum = rates.Aggregate(Fix.Zero, (a, r) => a + r.Rate).Raw;
            Assert.InRange(sum, Fix.One - rates.Count, Fix.One); // 장수별로 나누면 끝자리가 버려진다 (표시용)
            int legends = rates.Count(r => r.Grade == "legend"); // 장수 1000명 (2026-12-03): 전설이 여럿 → 한 명 = 전설 0.5% ÷ 전설 수
            Assert.True(legends > 1);
            Assert.Equal(Kit.D.Gacha.Grade("legend").Rate / legends, rates.Single(r => r.GeneralId == "general_h").Rate);
            Assert.Equal(Kit.D.Gacha.Banners["standard"].Pool.Count, rates.Count);
        }

        [Fact(DisplayName = "R-51 모집: 재화를 내고, 같은 시드면 같은 결과, 새 장수는 레벨 1로 들어오고 이미 있으면 조각")]
        public void DrawBasics()
        {
            var svc = new GachaService(Kit.D);
            var a = Rich(); var b = Rich();
            var ra = svc.Draw(a, "standard", 10, 42);
            var rb = svc.Draw(b, "standard", 10, 42);
            Assert.True(ra.Ok);
            Assert.Equal(ra.Pulls.Select(p => p.GeneralId), rb.Pulls.Select(p => p.GeneralId));
            Assert.Equal(1_000_000 - 900, new Wallet(a.Wallet).Get(ResourceIds.Gem));
            foreach (var p in ra.Pulls.Where(p => !p.Duplicate)) Assert.Equal(1, a.FindGeneral(p.GeneralId).Level);
            long shards = a.GeneralShards.Values.Sum();
            Assert.Equal(ra.Pulls.Count(p => p.Duplicate), shards);
            Assert.All(ra.Pulls.Where(p => p.GeneralId.StartsWith("general_") && "abc".Contains(p.GeneralId[8])), p => Assert.True(p.Duplicate)); // 시작 장수는 이미 있음

            var poor = Rich(50);
            var no = svc.Draw(poor, "standard", 1, 1);
            Assert.Equal((false, GachaService.NotEnough), (no.Ok, no.Reason));
            Assert.Equal(50, new Wallet(poor.Wallet).Get(ResourceIds.Gem));
            Assert.Equal(GachaService.BadCount, svc.Draw(Rich(), "standard", 3, 1).Reason);
            Assert.Equal(GachaService.NoBanner, svc.Draw(Rich(), "nope", 1, 1).Reason);
        }

        [Fact(DisplayName = "R-51 10회 보장: 10회마다 희귀 이상 1명 이상 (시드 200개)")]
        public void TenGuarantee()
        {
            var svc = new GachaService(Kit.D);
            int rareRank = Kit.D.Gacha.Grade("rare").Rank;
            for (ulong seed = 1; seed <= 200; seed++)
            {
                var r = svc.Draw(Rich(), "standard", 10, seed);
                Assert.Contains(r.Pulls, p => Kit.D.Gacha.Grade(p.Grade).Rank >= rareRank);
            }
        }

        [Fact(DisplayName = "R-51 천장: 전설이 99번 안 나오면 100번째는 전설, 나오면 다시 0부터")]
        public void Pity()
        {
            var svc = new GachaService(Kit.D);
            var s = Rich();
            s.GachaPity["standard"] = 99;
            var r = svc.Draw(s, "standard", 1, 7);
            Assert.Equal("legend", r.Pulls.Single().Grade);
            Assert.Equal(0, s.GachaPity["standard"]);
            s.GachaPity["standard"] = 10;
            var r2 = svc.Draw(s, "standard", 1, 8);
            Assert.Equal(r2.Pulls[0].Grade == "legend" ? 0 : 11, s.GachaPity["standard"]);
        }

        [Fact(DisplayName = "R-51 확률 분포: 1회 모집 20,000번이면 등급 비율이 데이터 확률 근처 (±1.5%p)")]
        public void Distribution()
        {
            var svc = new GachaService(Kit.D);
            var counts = Kit.D.Gacha.Grades.ToDictionary(g => g.Id, g => 0);
            var s = Rich(long.MaxValue / 2);
            const int n = 20000;
            for (int i = 0; i < n; i++)
            {
                s.GachaPity["standard"] = 0; // 천장은 따로 본다
                counts[svc.Draw(s, "standard", 1, (ulong)(i + 1) * 2654435761UL).Pulls[0].Grade]++;
            }
            foreach (var g in Kit.D.Gacha.Grades)
                Assert.InRange(counts[g.Id] * 10000L / n, g.Rate.Raw - 150, g.Rate.Raw + 150);
        }

        [Fact(DisplayName = "R-213 계열 모집: 무장 = 무력 ≥ 지략 + 10, 책사 = 그 반대만 나옴, 값 · 확률 같음, 천장 · 무료는 종합과 함께 셈")]
        public void Lines()
        {
            var svc = new GachaService(Kit.D);
            var std = Kit.D.Gacha.Banners["standard"];
            Assert.Equal(new[] { "standard", "standard_warrior", "standard_strategist" }, svc.LinesOf(std).Select(b => b.Id));
            foreach (var (id, line, sign) in new[] { ("standard_warrior", GeneralLine.Warrior, 1), ("standard_strategist", GeneralLine.Strategist, -1) })
            {
                var b = Kit.D.Gacha.Banners[id];
                Assert.Equal((std.Currency, std.CostOne, std.CostTen, std.TenGuarantee, std.PityGrade, std.PityCount, std.FreeDaily), (b.Currency, b.CostOne, b.CostTen, b.TenGuarantee, b.PityGrade, b.PityCount, b.FreeDaily));
                Assert.All(b.Pool, g => Assert.True(sign * (Kit.D.Generals[g].Stats.Get("might") - Kit.D.Generals[g].Stats.Get("intellect")).FloorToLong() >= 10 || GeneralLine.Of(Kit.D.Generals[g]) == line, g));
                var s = Rich();
                s.GachaPity["standard"] = 99; // 종합에서 쌓은 천장
                var r = svc.Draw(s, id, 10, 7);
                Assert.True(r.Ok, r.Reason);
                Assert.Equal("legend", r.Pulls[0].Grade);
                Assert.All(r.Pulls, p => Assert.Equal(line, GeneralLine.Of(Kit.D.Generals[p.GeneralId])));
                Assert.False(s.GachaPity.ContainsKey(id));
                Assert.InRange(s.GachaPity["standard"], 0, 9);
                long now = 1_800_000_000;
                Assert.True(svc.DrawFree(s, id, 3, now).Ok);
                Assert.Equal(0, GachaService.FreeLeft(Kit.D, s, std, now));
                Assert.Equal(GachaService.NoFree, svc.DrawFree(s, "standard", 3, now).Reason);
            }
            // 어느 쪽도 아닌 장수는 종합에만
            Assert.Contains(std.Pool, g => GeneralLine.Of(Kit.D.Generals[g]) == null);
            Assert.DoesNotContain(svc.OpenBanners(1_800_000_000), b => b.Group != null);
            // 종합을 끄면 계열도 닫힘
            var off = new GachaService(Kit.D) { Toggles = new ContentToggles { Items = { new ContentToggle { Kind = ContentKinds.Banner, Id = "standard", Off = true } } } };
            Assert.Equal(GachaService.Closed, off.Draw(Rich(), "standard_warrior", 1, 1, 1_800_000_000).Reason);
        }

        [Fact(DisplayName = "R-213 엽전 모집: 제 확률표 (합 1, 전설 0.01%), 보장 · 천장 없음, 하루 10회까지 · 한국 자정에 다시")]
        public void Coin()
        {
            var svc = new GachaService(Kit.D);
            var b = Kit.D.Gacha.Banners["coin"];
            Assert.Equal(Fix.Parse("0.0001"), b.RateOf(Kit.D.Gacha.Grade("legend")));
            Assert.Equal(Fix.OneValue, Kit.D.Gacha.Grades.Aggregate(Fix.Zero, (a, g) => a + b.RateOf(g)));
            var legend = svc.Rates("coin").First(r => r.Grade == "legend");
            Assert.Equal((Fix.Parse("0.0001"), 15), (legend.GradeRate, legend.GradeCount)); // 1명당은 소수 넷째 자리 아래 → 등급 확률 ÷ 수로 보임
            const long now = 1_800_000_000;
            long midnight = GameDay.NextAt(Kit.D, now);
            var s = Rich();
            s.Wallet["gold"] = 100_000;
            Assert.True(svc.Draw(s, "coin", 1, 1, now).Ok);
            Assert.Equal(99_000, s.Wallet["gold"]);
            Assert.Equal(9, GachaService.DrawsLeft(Kit.D, s, b, now));
            Assert.Equal(GachaService.DailyLimit, svc.Draw(s, "coin", 10, 1, now).Reason);
            Assert.Equal(99_000, s.Wallet["gold"]);
            for (int i = 0; i < 9; i++) Assert.True(svc.Draw(s, "coin", 1, (ulong)i, midnight - 1).Ok);
            Assert.Equal(GachaService.DailyLimit, svc.Draw(s, "coin", 1, 1, midnight - 1).Reason);
            Assert.False(s.GachaPity.ContainsKey("coin"));
            s = SaveJson.Read(SaveJson.Write(s));
            Assert.Equal(0, GachaService.DrawsLeft(Kit.D, s, b, midnight - 1));
            Assert.True(svc.Draw(s, "coin", 10, 1, midnight).Ok);
            Assert.Equal(GachaService.DailyLimit, svc.Draw(s, "coin", 1, 1, now).Reason); // 지난 날로 되돌린 시각은 비우지 않음
            Assert.Equal(int.MaxValue, GachaService.DrawsLeft(Kit.D, s, Kit.D.Gacha.Banners["standard"], now));
            // 분포: 흔한 등급이 제 확률 근처
            var counts = new Dictionary<string, int>();
            for (int i = 0; i < 20000; i++)
            {
                s.GachaDrawUsed.Clear(); s.Wallet["gold"] = 1000;
                string g = svc.Draw(s, "coin", 1, (ulong)(i + 1) * 2654435761UL, midnight).Pulls[0].Grade;
                counts[g] = counts.TryGetValue(g, out var n) ? n + 1 : 1;
            }
            Assert.InRange(counts["common"], 14700, 15300);
            Assert.InRange(counts["rare"], 200, 400);
        }

        [Fact(DisplayName = "모집 데이터 검사: 확률 합 1, 확률 있는 등급마다 장수, 없는 장수·등급은 거절")]
        public void Validation()
        {
            var gens = Kit.D.Generals;
            JObject Doc(string grades, string pool) => JsonUtil.ParseObject("{\"grades\":[" + grades + "],\"banners\":[{\"id\":\"b\",\"nameKey\":\"k\",\"currency\":\"gem\",\"costOne\":1,\"costTen\":9,\"pool\":[" + pool + "]}]}");
            GachaRules.From(Doc("{\"id\":\"common\",\"rate\":1}", "\"enemy_general_01\""), gens);
            Assert.Throws<DataException>(() => GachaRules.From(Doc("{\"id\":\"common\",\"rate\":0.9}", "\"enemy_general_01\""), gens));
            Assert.Throws<DataException>(() => GachaRules.From(Doc("{\"id\":\"common\",\"rate\":0.5},{\"id\":\"legend\",\"rate\":0.5}", "\"enemy_general_01\""), gens));
            Assert.Throws<DataException>(() => GachaRules.From(Doc("{\"id\":\"common\",\"rate\":1}", "\"nobody\""), gens));
            Assert.Throws<DataException>(() => GachaRules.From(Doc("{\"id\":\"common\",\"rate\":1}", "\"general_h\""), gens)); // 등급 legend가 grades에 없음
        }

        [Fact(DisplayName = "모집은 행동(gacha.draw)으로: 기기와 서버가 같은 시드로 같은 결과, 세이브 v5에 천장·조각")]
        public void AsAction()
        {
            var a = Rich(); var b = SaveJson.Read(SaveJson.Write(a));
            var act = PlayerActionRunner.DrawGacha("standard", 10, 99);
            Assert.True(new PlayerActionRunner(Kit.D).Apply(a, act));
            Assert.True(new PlayerActionRunner(Kit.D).Apply(b, act));
            Assert.Equal(SaveJson.Write(a), SaveJson.Write(b));
            Assert.Equal(a.GachaPity["standard"], SaveJson.Read(SaveJson.Write(a)).GachaPity["standard"]);
        }
    
        [Fact(DisplayName = "하루는 한 곳에서 (검토 7-20): 무료 모집 · 연습 · 깃발 상한의 날 = 출석 · 교환과 같은 날 (dayStartUtcOffsetHours, 한국 자정) — 자정 전 10초에 쓴 무료는 자정 뒤 10초에 다시 열린다")]
        public void OneGameDay()
        {
            long offset = GameDay.OffsetSeconds(Kit.D);
            Assert.Equal(9 * 3600, offset); // economy.json dayStartUtcOffsetHours
            long midnight = 86400L * 20000 - offset;
            var eco = new DailyEconomy(Kit.D);
            foreach (long t in new[] { midnight - 10, midnight, midnight + 10, midnight + 86399 })
            {
                Assert.Equal(eco.DayOf(t), GameDay.Of(Kit.D, t));
                Assert.Equal(eco.DayOf(t), PracticeService.DayOf(Kit.D, t));
                Assert.Equal(eco.DayOf(t), TerritoryFlags.DayOf(Kit.D, t));
            }
            Assert.Equal(GameDay.Of(Kit.D, midnight - 10) + 1, GameDay.Of(Kit.D, midnight + 10));
            Assert.Equal(midnight + 86400, GameDay.NextAt(Kit.D, midnight + 10));
            var b = Kit.D.Gacha.Banners["standard"];
            var s = Rich(0);
            var runner = new PlayerActionRunner(Kit.D);
            Assert.True(runner.Apply(s, PlayerActionRunner.DrawGachaFree("standard", 1, midnight - 10)));
            Assert.Equal(0, GachaService.FreeLeft(Kit.D, s, b, midnight - 5));
            Assert.Equal(1, GachaService.FreeLeft(Kit.D, s, b, midnight + 10));
            // 예전 기준(UTC 자정 = 한국 09시)에서는 날이 바뀌지 않는다
            Assert.True(runner.Apply(s, PlayerActionRunner.DrawGachaFree("standard", 2, midnight + 10)));
            Assert.Equal(0, GachaService.FreeLeft(Kit.D, s, b, midnight + offset + 10));
        }

        [Fact(DisplayName = "모집 시드는 서버가 정한다 (검토 7-3): 서버 검증이 기기 시드를 서버 값과 섞어 쓰고 쓴 시드를 돌려준다 — 서버 값이 다르면 시드도 다름, 그 시드로 다시 하면 같은 세이브, 서버가 정하지 않는 행동은 0")]
        public void ServerMixesSeed()
        {
            long day = 86400L * 20000 - GameDay.OffsetSeconds(Kit.D); // 게임 날이 바뀌는 시각 (한국 자정)
            string start = SaveJson.Write(Rich());
            Game.Online.ActionVerdict Run(System.Func<ulong> server, out string json, out Game.Online.ActionSubmission sub)
            {
                sub = new Game.Online.ActionSubmission { BaseRevision = 1 };
                sub.Actions.Add(PlayerActionRunner.DrawGacha("standard", 10, 99));
                sub.Actions.Add(PlayerActionRunner.DrawGachaFree("standard", 99, day + 40));
                var save = new Game.Online.CloudSave { Revision = 1, Json = start, SavedAtUnixSeconds = day };
                return ActionVerifier.Apply(new PlayerActionRunner(Kit.D), save, sub, day + 50, out json, out _, null, server);
            }
            var a = Run(() => 1UL, out string jsonA, out var subA);
            var b = Run(() => 2UL, out string jsonB, out _);
            Assert.True(a.Valid && b.Valid);
            Assert.Equal(2, a.Seeds.Count);
            Assert.DoesNotContain(99UL, a.Seeds);                 // 기기 시드 그대로 쓰지 않는다
            Assert.NotEqual(a.Seeds[0], b.Seeds[0]);             // 서버 값이 다르면 시드도 다름 (기기가 미리 알 수 없다)
            Assert.Equal(a.Seeds[0], subA.Actions[0].Seed);      // 행동에도 쓴 시드가 적힌다
            // 돌려받은 시드로 기기가 다시 하면 서버와 같은 세이브 (화면이 결과를 보여 줄 때)
            var again = SaveJson.Read(start);
            var runner = new PlayerActionRunner(Kit.D);
            var d1 = PlayerActionRunner.DrawGacha("standard", 10, a.Seeds[0]); d1.DoneAtUnixSeconds = day + 50;
            Assert.True(runner.Apply(again, d1));
            Assert.True(runner.Apply(again, PlayerActionRunner.DrawGachaFree("standard", a.Seeds[1], day + 40)));
            Assert.Equal(jsonA, SaveJson.Write(again));
            // 서버 값을 주지 않으면 (서버 없는 시험) 보낸 시드 그대로, Seeds 없음
            var c = Run(null, out _, out var subC);
            Assert.True(c.Valid);
            Assert.Null(c.Seeds);
            Assert.Equal(99UL, subC.Actions[0].Seed);
            // 서버가 정하지 않는 행동은 0
            var other = new Game.Online.ActionSubmission { BaseRevision = 1, Actions = { PlayerActionRunner.CreateUnit("catapult") } };
            var o = ActionVerifier.Apply(runner, new Game.Online.CloudSave { Revision = 1, Json = start, SavedAtUnixSeconds = day }, other, day + 50, out _, out _, null, () => 5UL);
            Assert.True(o.Valid);
            Assert.Equal(new System.Collections.Generic.List<ulong> { 0UL }, o.Seeds);
        }

        [Fact(DisplayName = "R-57 한계 돌파: 조각 1·1·2·2·3개로 다섯 단계, 단계마다 레벨 상한 +5 (50 → 75). 모자라거나 끝 단계면 안 됨")]
        public void LimitBreak()
        {
            var svc = new LimitBreakService(Kit.D);
            var s = Rich();
            var g = s.FindGeneral("general_a");
            Assert.Equal(50, LimitBreakService.MaxLevelOf(Kit.D, g));
            Assert.Equal(LimitBreakService.NotEnoughShards, svc.Check(s, "general_a"));
            Assert.Equal(LimitBreakService.NoGeneral, svc.Check(s, "general_h"));
            s.GeneralShards["general_a"] = 10;
            long[] costs = { 1, 1, 2, 2, 3 };
            long left = 10;
            foreach (var c in costs)
            {
                Assert.Equal(c, svc.NextCost(g));
                Assert.True(svc.Apply(s, "general_a"));
                left -= c;
                Assert.Equal(left, LimitBreakService.Shards(s, "general_a"));
            }
            Assert.Equal(5, g.LimitBreak);
            Assert.Equal(75, LimitBreakService.MaxLevelOf(Kit.D, g));
            Assert.Equal(LimitBreakService.MaxStage, svc.Check(s, "general_a"));
            Assert.False(svc.Apply(s, "general_a"));
            Assert.Equal(1, LimitBreakService.Shards(s, "general_a"));
        }

        [Fact(DisplayName = "R-57 레벨 상한에 닿은 장수도 한계 돌파하면 다시 오른다 (전투 경험치도 같은 상한)")]
        public void LimitBreakRaisesCap()
        {
            var L = Kit.D.Levels;
            var rates = Kit.D.Generals["general_a"].GrowthRates;
            var atCap = Game.Progression.LevelEngine.AddExp(L, rates, L.MaxLevel, 0, 10_000);
            Assert.Equal((L.MaxLevel, 0), (atCap.Level, atCap.LevelsGained));
            var raised = Game.Progression.LevelEngine.AddExp(L, rates, L.MaxLevel, 0, L.ExpToNext(L.MaxLevel), L.MaxLevel + 5);
            Assert.Equal((L.MaxLevel + 1, 1), (raised.Level, raised.LevelsGained));
            var top = Game.Progression.LevelEngine.AddExp(L, rates, L.MaxLevel, 0, 10_000_000, L.MaxLevel + 5);
            Assert.Equal((L.MaxLevel + 5, 0L), (top.Level, top.Exp));
        }

        [Fact(DisplayName = "R-57 한계 돌파는 행동(general.limitBreak): 서버도 같은 규칙. 예전 세이브(단계 없음)는 0단계")]
        public void LimitBreakAction()
        {
            var runner = new PlayerActionRunner(Kit.D);
            var s = Rich();
            Assert.False(runner.Apply(s, PlayerActionRunner.LimitBreak("general_a")));
            s.GeneralShards["general_a"] = 1;
            Assert.True(runner.Apply(s, PlayerActionRunner.LimitBreak("general_a")));
            Assert.Equal(1, s.FindGeneral("general_a").LimitBreak);
            Assert.False(s.GeneralShards.ContainsKey("general_a"));

            var json = JObject.Parse(SaveJson.Write(s));
            foreach (JObject g in (JArray)json["campaign"]["Generals"]) g.Remove("LimitBreak");
            var old = SaveJson.Read(json.ToString());
            Assert.All(old.Generals, g => Assert.Equal(0, g.LimitBreak));
        }

        [Fact(DisplayName = "R-100 무료 모집: 하루 freeDaily번 재화 없이 1회, 다 쓰면 그날은 아무것도 안 바뀜, 다음 날 다시, 천장은 센다")]
        public void FreeDaily()
        {
            var svc = new GachaService(Kit.D);
            var b = Kit.D.Gacha.Banners["standard"];
            Assert.Equal(1, b.FreeDaily);
            var s = Rich(0);
            long day = 86400L * 20000 - GameDay.OffsetSeconds(Kit.D); // 게임 날이 바뀌는 시각 (한국 자정)
            Assert.Equal(1, GachaService.FreeLeft(Kit.D, s, b, day + 10));
            var r = svc.DrawFree(s, "standard", 7, day + 10);
            Assert.True(r.Ok);
            Assert.Single(r.Pulls);
            Assert.Equal(0, s.Wallet.TryGetValue(ResourceIds.Gem, out var g) ? g : 0);
            Assert.Equal(1, s.GachaPity["standard"]);
            Assert.Equal(0, GachaService.FreeLeft(Kit.D, s, b, day + 500));
            var json = SaveJson.Write(s);
            var again = svc.DrawFree(s, "standard", 8, day + 500);
            Assert.False(again.Ok);
            Assert.Equal(GachaService.NoFree, again.Reason);
            Assert.Equal(json, SaveJson.Write(s));
            Assert.Equal(1, GachaService.FreeLeft(Kit.D, s, b, day + 86400));
            Assert.True(svc.DrawFree(s, "standard", 9, day + 86400).Ok);
        }

        [Fact(DisplayName = "R-100 무료 모집 하루 한도는 시각을 되돌려도 다시 열리지 않음 (어제 · 시각 0을 번갈아 보내도 거절), 서버는 시각 없는 행동을 받은 시각으로 실행")]
        public void FreeLimitNoRewind()
        {
            var runner = new PlayerActionRunner(Kit.D);
            var b = Kit.D.Gacha.Banners["standard"];
            var s = Rich(0);
            long day = 86400L * 20000 - GameDay.OffsetSeconds(Kit.D); // 게임 날이 바뀌는 시각 (한국 자정)
            Assert.True(runner.Apply(s, PlayerActionRunner.DrawGachaFree("standard", 1, day + 30)));
            // 어제 · 시각 0 · 다시 오늘: 날이 "다르면" 비우던 때는 번갈아 보낼 때마다 한도가 비었다
            Assert.False(runner.Apply(s, PlayerActionRunner.DrawGachaFree("standard", 2, day - 30)));
            Assert.False(runner.Apply(s, PlayerActionRunner.DrawGachaFree("standard", 3, 0)));
            Assert.False(runner.Apply(s, PlayerActionRunner.DrawGachaFree("standard", 4, day + 60)));
            Assert.Equal(0, GachaService.FreeLeft(Kit.D, s, b, day - 30));
            // 다음 날은 다시
            Assert.Equal(1, GachaService.FreeLeft(Kit.D, s, b, day + 86400 + 5));
            Assert.True(runner.Apply(s, PlayerActionRunner.DrawGachaFree("standard", 5, day + 86400 + 5)));

            // 서버: 시각 없는 행동(0)은 받은 시각으로 실행 — 0과 지금을 섞은 묶음에서도 하루 한 번뿐
            var save = new Game.Online.CloudSave { Revision = 1, Json = SaveJson.Write(Rich(0)), SavedAtUnixSeconds = day };
            var sub = new Game.Online.ActionSubmission { BaseRevision = 1 };
            sub.Actions.Add(PlayerActionRunner.DrawGachaFree("standard", 1, 0));
            sub.Actions.Add(PlayerActionRunner.DrawGachaFree("standard", 2, day + 40));
            var v = ActionVerifier.Apply(new PlayerActionRunner(Kit.D), save, sub, day + 50, out _, out _);
            Assert.False(v.Valid);
            Assert.Equal(1, v.FailedIndex);
        }

        [Fact(DisplayName = "R-100 무료 모집 행동: 같은 시드·시각이면 같은 결과, 하루 두 번째는 거절")]
        public void FreeAction()
        {
            var runner = new PlayerActionRunner(Kit.D);
            var a = Rich(0); var c = Rich(0);
            long now = 86400L * 20000 + 30;
            Assert.True(runner.Apply(a, PlayerActionRunner.DrawGachaFree("standard", 5, now)));
            Assert.True(runner.Apply(c, PlayerActionRunner.DrawGachaFree("standard", 5, now)));
            Assert.Equal(SaveJson.Write(a), SaveJson.Write(c));
            Assert.False(runner.Apply(a, PlayerActionRunner.DrawGachaFree("standard", 6, now + 60)));
        }

        [Fact(DisplayName = "R-121 기간 배너: 기간 안에서만 모집 (시작 전 · 끝난 뒤 · 시각 없음은 closed, 상시 배너는 시각을 보지 않음), 열린 배너 목록 · 남은 날")]
        public void PeriodBanner()
        {
            var lim = Kit.D.Gacha.Banners["limited_winter"];
            var std = Kit.D.Gacha.Banners["standard"];
            Assert.True(lim.Limited);
            Assert.False(std.Limited);
            long start = lim.StartsAtUnixSeconds, end = lim.EndsAtUnixSeconds;
            var svc = new GachaService(Kit.D);
            var s = Game.Campaign.StartingKitService.CreateNewGame(Kit.D);
            s.Wallet["gem"] = 10_000;
            Assert.Equal(GachaService.Closed, svc.Draw(s, lim.Id, 1, 1, start - 1).Reason);
            Assert.Equal(GachaService.Closed, svc.Draw(s, lim.Id, 1, 1, end).Reason);
            Assert.Equal(GachaService.Closed, svc.Draw(s, lim.Id, 1, 1, 0).Reason);
            Assert.True(svc.Draw(s, lim.Id, 1, 1, start).Ok);
            Assert.True(svc.Draw(s, std.Id, 1, 1).Ok); // 상시 = 시각 없어도
            Assert.True(new PlayerActionRunner(Kit.D).Apply(s, new Game.Online.PlayerAction { Kind = Game.Online.ActionKinds.GachaDraw, BannerId = lim.Id, Count = 1, Seed = 2, DoneAtUnixSeconds = end - 1 }));
            Assert.False(new PlayerActionRunner(Kit.D).Apply(s, new Game.Online.PlayerAction { Kind = Game.Online.ActionKinds.GachaDraw, BannerId = lim.Id, Count = 1, Seed = 2, DoneAtUnixSeconds = end + 1 }));

            Assert.Equal(new[] { "standard", "coin", "limited_winter" }, svc.OpenBanners(start).ConvertAll(b => b.Id));
            Assert.Equal(new[] { "standard", "coin" }, svc.OpenBanners(end).ConvertAll(b => b.Id));
            Assert.Equal(1, GachaService.DaysLeft(lim, end - 10));
            Assert.Equal(2, GachaService.DaysLeft(lim, end - 86400 - 1));
            Assert.Equal(-1, GachaService.DaysLeft(std, start));
            Assert.True(Kit.D.Strings.ContainsKey(lim.NameKey));
        }

        [Fact(DisplayName = "R-122 운영 켜고 끄기: 끈 배너는 목록에서 빠지고 모집 closed (상시도), 기간 덮어쓰기는 데이터 기간 대신, 행동 처리기도 같은 값")]
        public void Toggles()
        {
            var std = Kit.D.Gacha.Banners["standard"];
            var lim = Kit.D.Gacha.Banners["limited_winter"];
            long now = lim.StartsAtUnixSeconds + 10;
            var s = Game.Campaign.StartingKitService.CreateNewGame(Kit.D);
            s.Wallet["gem"] = 10_000;
            var toggles = new Game.Online.ContentToggles();
            var svc = new GachaService(Kit.D) { Toggles = toggles };
            Assert.Equal(3, svc.OpenBanners(now).Count);

            toggles.Items.Add(new Game.Online.ContentToggle { Kind = Game.Online.ContentKinds.Banner, Id = "standard", Off = true });
            Assert.Equal(new[] { "coin", "limited_winter" }, svc.OpenBanners(now).ConvertAll(b => b.Id));
            Assert.Equal(GachaService.Closed, svc.Draw(s, std.Id, 1, 1, now).Reason);
            Assert.Equal(GachaService.Closed, svc.Draw(s, std.Id, 1, 1).Reason); // 시각 없어도 끈 것은 닫힘

            // 기간 덮어쓰기: 예시 배너를 3일 뒤에 끝나게
            toggles.Items.Add(new Game.Online.ContentToggle { Kind = Game.Online.ContentKinds.Banner, Id = lim.Id, EndsAtUnixSeconds = now + 3 * 86400 });
            Assert.Equal(3, svc.DaysLeftOf(lim, now));
            Assert.False(svc.IsOpen(lim, now + 3 * 86400));
            Assert.True(svc.Draw(s, lim.Id, 1, 1, now).Ok);
            Assert.Equal(GachaService.Closed, svc.Draw(s, lim.Id, 1, 1, now + 3 * 86400).Reason);
            // 상시 배너에 기간을 주면 기간 배너가 된다
            Assert.True(new GachaService(Kit.D) { Toggles = new Game.Online.ContentToggles { Items = { new Game.Online.ContentToggle { Kind = Game.Online.ContentKinds.Banner, Id = "standard", EndsAtUnixSeconds = now + 100 } } } }.IsLimited(std));

            var runner = new PlayerActionRunner(Kit.D) { Toggles = () => toggles };
            Assert.False(runner.Apply(s, new Game.Online.PlayerAction { Kind = Game.Online.ActionKinds.GachaDraw, BannerId = std.Id, Count = 1, Seed = 3, DoneAtUnixSeconds = now }));
            Assert.True(new PlayerActionRunner(Kit.D).Apply(s, new Game.Online.PlayerAction { Kind = Game.Online.ActionKinds.GachaDraw, BannerId = std.Id, Count = 1, Seed = 3, DoneAtUnixSeconds = now })); // 켜고 끄기 없으면 데이터 그대로
        }
    }
}
