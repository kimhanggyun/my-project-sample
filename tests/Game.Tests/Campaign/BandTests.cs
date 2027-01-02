using System;
using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Crowd;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Flow;
using Game.Foundation;
using Game.Foundation.Geo;
using Game.Foundation.Math;
using Game.Foundation.Time;
using Game.Online;
using Game.Territory;
using Xunit;
using Xunit.Abstractions;

namespace Game.Tests.Campaign
{
    /// <summary>떠돌이 부대 (R-218): 자리 · 기간 · 적 진형 · 공격 규칙 · 진형 습득, 진형 닫기.</summary>
    public class BandTests
    {
        private readonly ITestOutputHelper _out;
        public BandTests(ITestOutputHelper output) { _out = output; }

        private static readonly TerritoryDefs Defs = TerritoryDefs.Load(Kit.Source);
        private static readonly GeoPoint Seoul = new GeoPoint(37_500_000, 127_200_000);
        private static long Now => Kit.Clock().UtcNow.ToUnixTimeSeconds();
        private const long Day = GameDay.SecondsPerDay;

        private static List<Band> Near(long now, long radiusM = 150_000, CampaignState state = null) => Bands.Around(Kit.D, Defs, state, Seoul, radiusM, now);

        private static Dictionary<string, TerritoryOwner> FlagAt(GeoPoint p, string account = "me", string general = "general_x", long radiusM = 1000) =>
            new Dictionary<string, TerritoryOwner> { [FlagDefs.KeyOf(p)] = new TerritoryOwner { RegionId = FlagDefs.KeyOf(p), OwnerAccountId = account, GeneralId = general, GeneralIds = new List<string> { general }, RadiusM = radiusM } };

        [Fact(DisplayName = "R-218 데이터: 진형은 기본(방진 · 장사) 빼고 모두 한 번씩, 그 진형에 어울리는 병종, 장수 · 병종 · 전장이 있고, 좋은 단계일수록 덜 나오고 강하다")]
        public void Data()
        {
            var all = Defs.Bands.Tiers.SelectMany(t => t.Formations).ToList();
            Assert.Equal(Kit.D.Formations.Keys.Except(new[] { "square", "column" }).OrderBy(x => x), all.Select(f => f.Id).OrderBy(x => x));
            Assert.All(all, f => Assert.True(Kit.D.TroopTypes.ContainsKey(f.TroopType) && GeneralUnits.Suits(Kit.D, f.TroopType, f.Id), f.Id));
            Assert.All(Defs.Bands.Tiers, t => Assert.All(t.Generals, g => Assert.True(Kit.D.Generals.ContainsKey(g), g)));
            foreach (var (a, b) in Defs.Bands.Tiers.Zip(Defs.Bands.Tiers.Skip(1))) Assert.True(a.Weight > b.Weight && a.Corps * a.Troops < b.Corps * b.Troops && a.Exp < b.Exp);
        }

        [Fact(DisplayName = "R-218 자리: 같은 시각이면 늘 같은 부대들, 키만으로 다시 만들어지고, 마른 땅 위 깃발 칸에 서며, 나오는 비율 = chance 근처")]
        public void Places()
        {
            var a = Near(Now);
            Assert.Equal(a.Select(b => b.Key), Near(Now).Select(b => b.Key));
            Assert.NotEmpty(a);
            int count = 0;
            for (int d = 0; d < 40; d += Defs.Bands.StayDays)
                foreach (var b in Near(Now + d * Day, 100_000))
                {
                    count++;
                    Assert.Equal(b.Cell, Defs.Flags.CellOf(b.Cell));
                    Assert.True(Defs.Flags.IsDryLand(b.Cell), b.Key);
                    Assert.False(Defs.Flags.IsWater(b.Cell), b.Key);
                    var again = Bands.Find(Kit.D, Defs, b.Key);
                    Assert.Equal((b.Cell, b.Formation, b.MapId, b.StartsAt, b.EndsAt), (again.Cell, again.Formation, again.MapId, again.StartsAt, again.EndsAt));
                    Assert.True(Defs.Flags.Within(Seoul, b.Cell, 100_000 + b.RadiusM));
                }
            // 반지름 100km = 구역 약 78개 × 20번 × 0.25 = 약 390, 바다가 있어 그보다 적다
            _out.WriteLine("bands " + count);
            Assert.InRange(count, 150, 430);
        }

        [Fact(DisplayName = "R-218 기간: stayDays일 머물고 (하루 시작 = 게임 날짜) 떠나며, 날마다 일부 구역만 바뀐다")]
        public void Stay()
        {
            var today = Near(Now);
            Assert.All(today, b =>
            {
                Assert.Equal(Defs.Bands.StayDays * Day, b.EndsAt - b.StartsAt);
                Assert.True(b.StartsAt <= Now && Now < b.EndsAt);
                Assert.Equal(0, (b.StartsAt + GameDay.OffsetSeconds(Kit.D)) % Day);
                Assert.Null(Bands.Check(Kit.D, Defs, Kit.Veteran(), b.Key, b.EndsAt - 1));
                Assert.True(Why.Is(Bands.Check(Kit.D, Defs, Kit.Veteran(), b.Key, b.EndsAt), "band.gone"));
                Assert.True(Why.Is(Bands.Check(Kit.D, Defs, Kit.Veteran(), b.Key, b.StartsAt - 1), "band.gone"));
            });
            var keys = today.Select(b => b.Key).ToHashSet();
            int stay = Near(Now + Day).Count(b => keys.Contains(b.Key));
            Assert.InRange(stay, 1, keys.Count - 1);
            Assert.DoesNotContain(Near(Now + Defs.Bands.StayDays * Day), b => keys.Contains(b.Key));
        }

        [Fact(DisplayName = "R-218 적: 모든 부대가 배울 진형으로 서고, 부대 수 · 병력 · 경험치 = 단계 데이터, 전장은 키에서. 없는 키 · 다른 표기는 받지 않음")]
        public void Enemy()
        {
            foreach (var b in Near(Now))
            {
                var step = TerritoryBattles.StepFor(Defs, b.Key);
                Assert.Equal((b.Tier.Corps, b.Tier.Exp, "ui.band.name"), (step.Enemy.Count, step.RewardExp, step.NameKey));
                Assert.All(step.Enemy, e => Assert.Equal((b.Formation, b.Tier.Troops, b.TroopType), (e.Formation, e.Units.Single().Troops, e.Units.Single().TroopType)));
                Assert.Equal(b.MapId, Bands.MapOf(Defs, b.Key));
                Assert.True(CrowdSorties.IsFlagStep(step.Id) && !CrowdSorties.TakesFlag(step.Id));
            }
            string key = Near(Now)[0].Key;
            foreach (var bad in new[] { "band:", "band:1,2", "band:x,1,1", key.Replace("band:", "band:0"), key + " ", key.Replace("band:", "band:+") })
                Assert.Null(Bands.Find(Kit.D, Defs, bad));
        }

        [Fact(DisplayName = "R-218 공격 규칙: 깃발처럼 내 깃발 원과 겹쳐야 하고 (남의 깃발은 안 됨), 깃발에 나간 장수는 못 나간다. 떠돌이 부대가 아니면 이 검사는 없음")]
        public void Reach()
        {
            var b = Near(Now)[0];
            var on = b.Cell;
            var far = new GeoPoint(on.LatE6 + 27_000, on.LonE6); // 약 3km
            Assert.Null(Bands.CheckReach(Defs, "me", FlagAt(on), b.Key));
            Assert.True(Why.Is(Bands.CheckReach(Defs, "me", FlagAt(far), b.Key), "band.noOverlap"));
            Assert.Null(Bands.CheckReach(Defs, "me", FlagAt(far, radiusM: 3000), b.Key));
            Assert.NotNull(Bands.CheckReach(Defs, "me", FlagAt(on, "other"), b.Key));
            var s = new BattleSubmission { StepId = TerritoryBattles.StepIdOf(b.Key), Compositions = PlayerActionRunner.ToActionCorps(Kit.Veteran().Compositions) };
            Assert.Null(ServerSteps.BandRefusal(Defs, "me", FlagAt(on), s));
            Assert.True(Why.Is(ServerSteps.BandRefusal(Defs, "me", FlagAt(on, general: "general_a"), s), "sortie.onFlag"));
            Assert.NotNull(ServerSteps.BandRefusal(Defs, "me", new Dictionary<string, TerritoryOwner>(), s));
            s.StepId = TerritoryBattles.StepIdOf(FlagDefs.KeyOf(on));
            Assert.Null(ServerSteps.BandRefusal(Defs, "me", new Dictionary<string, TerritoryOwner>(), s));
        }

        private static (SortiePlan plan, CrowdBattle battle) Play(CampaignState state, Band b)
        {
            var plan = new StoryFlow(Kit.D, Kit.Source, Kit.Clock()).TickAndPrepare(state, new SortieRequest { StepId = TerritoryBattles.StepIdOf(b.Key), Seed = 5, Delegate = true });
            Assert.True(plan.Ok, string.Join("\n", plan.Errors));
            var battle = CrowdSorties.New(Kit.D, Kit.Source, CrowdSorties.Setup(Kit.D, Kit.Source, plan, null));
            for (int t = 0; t < 6000 && !battle.IsOver; t++) battle.Step();
            Assert.True(battle.IsOver);
            return (plan, battle);
        }

        private static BattleVerdict Verify(CampaignState save, BattleSubmission s, long now, out CampaignState after)
        {
            var cloud = new CloudSave { Revision = 1, Json = SaveJson.Write(save), SavedAtUnixSeconds = Now - 100 };
            var v = BattleVerifier.VerifySave(Kit.D, Kit.Source, cloud, OnlineJson.Read<BattleSubmission>(OnlineJson.Write(s)), now, out var json, out _, out _, null, "me", null,
                _ => throw new Exception("장부를 볼 일이 없음"), _ => throw new Exception("장부를 볼 일이 없음"));
            after = json == null ? null : SaveJson.Read(json);
            return v;
        }

        [Fact(DisplayName = "R-218 이기면: 서버가 같은 전투로 확인 → 그 진형 습득 + 경험치, 내 지도에서 사라지고 다시 못 침 (다른 유저에게는 남음), 포로 · 곡식 · 땅은 없음. 이미 아는 진형이면 경험치만")]
        public void Win()
        {
            var me = Kit.Veteran();
            var b = Near(Now).First(x => x.Tier.Id == "beginner" && x.Formation == "line");
            Assert.DoesNotContain("line", me.LearnedFormations);
            var (plan, battle) = Play(me, b);
            _out.WriteLine($"{b.Key} {b.MapId} tick {battle.Tick} {battle.EndReason} left {battle.AliveCount(CrowdBattle.Ally)}");
            Assert.Equal(CrowdBattle.Ally, battle.Winner);
            var s = CrowdSorties.SubmissionOf(plan, battle, 1);
            Assert.Null(s.FlagAction);
            var v = Verify(Kit.Veteran(), s, Now + 400, out var after);
            Assert.True(v.Valid, v.Reason);
            Assert.False(TerritoryBattles.Captures(s, v));
            Assert.Contains("line", after.LearnedFormations);
            Assert.Empty(after.Prisoners);
            Assert.Equal(me.Wallet["supply"], after.Wallet["supply"]);
            Assert.DoesNotContain(Near(Now, state: after), x => x.Key == b.Key);
            Assert.Contains(Near(Now, state: Kit.Veteran()), x => x.Key == b.Key);
            Assert.True(Why.Is(Bands.Check(Kit.D, Defs, after, b.Key, Now + 500), "band.beaten"));
            Assert.Equal(VerdictReasons.BadSortie, Verify(after, s, Now + 500, out _).Reason);

            // 기기 쪽 결과 보고
            var flow = new StoryFlow(Kit.D, Kit.Source, Kit.Clock());
            var report = flow.ApplyResult(me, plan, CrowdSorties.Result(battle, plan));
            Assert.Equal(("line", 0L), (report.FormationLearned, report.SupplyCaptured));
            Assert.All(report.ExpGains.Values, x => Assert.Equal(Game.Progression.LevelEngine.BattleExp(Kit.D.Levels, b.Tier.Exp), x.gained));
            Assert.NotEmpty(report.ExpGains);
            Assert.Equal(SaveJson.Write(after), SaveJson.Write(me)); // 기기 = 서버

            var knows = Kit.Veteran();
            knows.LearnedFormations.Add("line");
            Assert.Null(Bands.Settle(Kit.D, Defs, knows, b.Key, true, Now));
            Assert.Single(knows.LearnedFormations, f => f == "line");
            Assert.True(Bands.Beaten(knows, b));
        }

        [Fact(DisplayName = "R-218 지면: 진형은 못 배우고, 깃발 보호 시간 뒤에 다시 칠 수 있다 (지도에는 그대로). 지난 기록은 지워진다")]
        public void Lose()
        {
            var b = Near(Now).First(x => x.EndsAt - Now > Day / 2);
            var s = Kit.Veteran();
            s.BandWaits["band:1,1,1"] = Now - 1;
            Assert.Null(Bands.Settle(Kit.D, Defs, s, b.Key, false, Now));
            Assert.Equal(b.Key, Assert.Single(s.BandWaits).Key);
            Assert.DoesNotContain(b.Formation, s.LearnedFormations.Except(Kit.Veteran().LearnedFormations));
            Assert.Contains(Near(Now, state: s), x => x.Key == b.Key);
            long until = Now + Defs.Flags.ProtectSeconds;
            Assert.Equal(until, Bands.WaitUntil(s, b.Key, Now));
            Assert.True(Why.Is(Bands.Check(Kit.D, Defs, s, b.Key, until - 1), "band.wait"));
            Assert.Null(Bands.Check(Kit.D, Defs, s, b.Key, until));
            // 떠나기 직전에 져도 이긴 것으로 보이지 않는다
            Bands.Settle(Kit.D, Defs, s, b.Key, false, b.EndsAt - 60);
            Assert.False(Bands.Beaten(s, b));
        }

        [Fact(DisplayName = "R-218 녹화 · 이어하기: 떠난 뒤에도 키로 같은 전장 · 적 (시각을 보지 않음)")]
        public void ReplayAfterGone()
        {
            var b = Near(Now).First(x => x.Tier.Id == "beginner");
            var plan = new StoryFlow(Kit.D, Kit.Source, Kit.Clock()).TickAndPrepare(Kit.Veteran(), new SortieRequest { StepId = TerritoryBattles.StepIdOf(b.Key), Seed = 5, Delegate = true });
            var clock = new ManualTimeProvider(DateTimeOffset.FromUnixTimeSeconds(b.EndsAt + 30 * Day));
            var flow = new StoryFlow(Kit.D, Kit.Source, clock);
            var half = CrowdSorties.New(Kit.D, Kit.Source, CrowdSorties.Setup(Kit.D, Kit.Source, plan, null));
            for (int t = 0; t < 50; t++) half.Step();
            var back = BattleResume.Restore(flow, BattleResume.Capture(plan, half, Now, b.MapId));
            Assert.NotNull(back);
            for (int t = 0; t < 50; t++) { half.Step(); back.Crowd.Step(); }
            Assert.Equal(CrowdBridge.StateHash(half), CrowdBridge.StateHash(back.Crowd));
            Assert.Equal(b.MapId, back.MapId);
        }

        [Fact(DisplayName = "R-218 진형 닫기: 새 게임은 방진 · 장사만, 예전 세이브는 쓰던 진형(장수 부대 · 모든 군단)이 남고 안 쓰던 것은 닫힌다. 한 번만 옮긴다")]
        public void Closed()
        {
            Assert.False(Kit.D.Campaign.FormationsAllOpen);
            var fresh = StartingKitService.CreateNewGame(Kit.D);
            Assert.Equal(new[] { "square", "column" }, FormationAccess.Known(Kit.D, fresh));
            Assert.Empty(CorpsValidator.Validate(Kit.D, fresh, fresh.Compositions));

            var old = StartingKitService.CreateNewGame(Kit.D);
            old.FormationsKept = false;
            old.GeneralUnits["general_b"] = new GeneralUnit { UnitId = "archer", Troops = 500, Formation = "crescent" };
            old.CompositionPresets["army2"] = new List<CorpsComposition> { new CorpsComposition { GeneralId = "general_c", Formation = "echelon" } };
            var now = SaveJson.Read(SaveJson.Write(old));
            Assert.Equal(new[] { "column", "crescent", "echelon", "square" }, now.LearnedFormations.OrderBy(x => x));
            Assert.False(FormationAccess.Knows(Kit.D, now, "circle"));
            now.GeneralUnits["general_b"].Formation = "circle"; // 그 뒤에는 쓰고 있어도 저절로 배우지 않는다
            Assert.False(FormationAccess.Knows(Kit.D, SaveJson.Read(SaveJson.Write(now)), "circle"));
        }
    }
}
