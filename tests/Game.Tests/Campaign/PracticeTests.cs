using System.Collections.Generic;
using System.Linq;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Flow;
using Game.Online;
using Game.Progression;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>연습 대결 (general-growth.md 2.4, R-59).</summary>
    public class PracticeTests
    {
        private const long Now = 1_800_000_000;

        /// <summary>화면처럼 한 라운드씩: 고를 수 있는 첫 행동(공격 우선)으로 끝까지.</summary>
        private static PracticeMatch PlayOut(PracticeService svc, CampaignState s, string contest, string opp, ulong seed)
        {
            var m = svc.Start(s, "general_a", contest, opp, seed, Now);
            Assert.NotNull(m);
            while (!m.IsOver)
            {
                var avail = m.Session.Available(m.Session.A);
                Assert.True(m.Play(avail.Contains("attack") ? "attack" : avail[0]));
            }
            return m;
        }

        [Fact(DisplayName = "R-59 연습 대결: 같은 시드·선택으로 다시 돌리면 같은 결과, 전적·점수가 들고 (경험치는 없음) 오늘 횟수가 오른다")]
        public void SameResultAndRecords()
        {
            var svc = new PracticeService(Kit.D);
            var s = StartingKitService.CreateNewGame(Kit.D);
            var m = PlayOut(svc, s, "duel", "p_rookie", 7);
            var action = m.ToAction(Now);
            var copy = Game.Flow.SaveJson.Read(Game.Flow.SaveJson.Write(s));
            var o = svc.Apply(s, action);
            Assert.NotNull(o);
            Assert.Equal(m.Session.Result.Winner, o.Result.Winner);
            Assert.Equal(m.Session.Result.Rounds.Count, o.Result.Rounds.Count);
            var g = s.FindGeneral("general_a");
            var rec = PracticeService.RecordOf(g, "duel");
            Assert.Equal(1, rec.wins + rec.losses + rec.retreats + rec.draws);
            Assert.Equal((1, 0L), (g.Level, g.Exp)); // 경험치는 깃발 전투에서만 (2027-01-01 사용자)
            Assert.Equal(o.Outcome == "win" ? 1 : 0, o.Points); // 0점에서는 져도 0
            Assert.Equal(1, PracticeService.TodayCount(Kit.D, s, Now));
            // 서버도 같은 규칙: 행동으로 적용하면 같은 세이브
            Assert.True(new PlayerActionRunner(Kit.D).Apply(copy, ReplayJsonCopy(action)));
            Upkeep.Settle(Kit.D, s, action.DoneAtUnixSeconds, start: true); // 기기도 ctx.Do(행동)로 적용하므로 유지비 시작 시각이 같다 (R-176)
            Assert.Equal(Game.Flow.SaveJson.Write(s), Game.Flow.SaveJson.Write(copy));
        }

        [Fact(DisplayName = "R-59 대결 화면용 연습 (PracticeContestPlay): 몇 라운드 고르고 나머지를 한 라운드씩 자동으로 골라도 그 선택으로 행동이 반영된다")]
        public void ContestScreenAdapter()
        {
            var svc = new PracticeService(Kit.D);
            var s = StartingKitService.CreateNewGame(Kit.D);
            var m = svc.Start(s, "general_a", "duel", "p_veteran", 11, Now);
            var play = new PracticeContestPlay(Kit.D, m);
            Assert.Equal(("general_a", "p_veteran"), (play.GeneralA, play.GeneralB));
            Assert.True(play.Choose(play.Available()[0]));
            Assert.Single(play.Rounds());
            Assert.NotNull(play.ChooseRandom(3));
            while (!play.IsOver) Assert.NotNull(play.ChooseAuto());
            Assert.Null(play.ChooseAuto());
            Assert.True(play.IsOver);
            Assert.NotNull(play.Result);
            Assert.Equal(play.Rounds().Count, play.Choices.Count);
            var o = svc.Apply(s, m.ToAction(Now));
            Assert.NotNull(o);
            Assert.Equal(play.Result.Winner, o.Result.Winner);
        }

        private static PlayerAction ReplayJsonCopy(PlayerAction a) => OnlineJson.Read<PlayerAction>(OnlineJson.Write(a));

        [Fact(DisplayName = "R-59 조작된 선택(그 라운드에 못 고르는 행동·모자람·남음)이나 없는 상대·장수는 반영하지 않는다")]
        public void RejectsTampered()
        {
            var svc = new PracticeService(Kit.D);
            var s = StartingKitService.CreateNewGame(Kit.D);
            var a = PlayOut(svc, s, "duel", "p_veteran", 3).ToAction(Now);
            var before = Game.Flow.SaveJson.Write(s);
            var shortA = OnlineJson.Read<PlayerAction>(OnlineJson.Write(a)); shortA.Choices.RemoveAt(shortA.Choices.Count - 1);
            Assert.Null(svc.Apply(s, shortA));
            var longA = OnlineJson.Read<PlayerAction>(OnlineJson.Write(a)); longA.Choices.Add("attack");
            Assert.Null(svc.Apply(s, longA));
            var special = OnlineJson.Read<PlayerAction>(OnlineJson.Write(a)); special.Choices[0] = "special"; // 기운 0에서 필살은 못 고른다
            Assert.Null(svc.Apply(s, special));
            var noOpp = OnlineJson.Read<PlayerAction>(OnlineJson.Write(a)); noOpp.OpponentId = "nobody";
            Assert.Null(svc.Apply(s, noOpp));
            Assert.Equal(before, Game.Flow.SaveJson.Write(s));
            Assert.Equal(PracticeService.NoGeneral, svc.Check(s, "general_h", "duel", "p_rookie", Now));
        }

        [Fact(DisplayName = "R-59 성장 보상: 일기토 100점마다 무력 +1")]
        public void GrowthReward()
        {
            var svc = new PracticeService(Kit.D);
            var s = StartingKitService.CreateNewGame(Kit.D);
            var g = s.FindGeneral("general_a");
            g.Records[Counters.Points("duel")] = 99;
            g.GrantedRewards.Clear();
            // 이길 때까지 시드를 바꿔 가며 (약한 상대)
            for (ulong seed = 1; seed < 200; seed++)
            {
                var copy = Game.Flow.SaveJson.Read(Game.Flow.SaveJson.Write(s));
                var m = PlayOut(svc, copy, "duel", "p_rookie", seed);
                if (ContestRecords.OutcomeOf(m.Session.Result, "A") != "win") continue;
                var o = svc.Apply(s, m.ToAction(Now));
                Assert.Equal("win", o.Outcome);
                Assert.Contains(o.Rewards, r => r.Stat == "might");
                Assert.Equal(100, s.FindGeneral("general_a").Records[Counters.Points("duel")]);
                Assert.Equal((0L, 100L), svc.Progress(s.FindGeneral("general_a")).Where(p => p.track.Track == "duel").Select(p => (p.value, p.target)).Single()); // 맹장은 진행에 안 보임
                return;
            }
            Assert.Fail("약한 상대에게 이긴 판이 없습니다.");
        }

        [Fact(DisplayName = "R-59 자동 · 시간 초과 무작위는 물러나지 않고, 상대는 체력이 30 이하일 때만 물러난다")]
        public void RetreatOnlyWhenLow()
        {
            var svc = new PracticeService(Kit.D);
            var s = StartingKitService.CreateNewGame(Kit.D);
            int opponentLeft = 0;
            foreach (var contest in new[] { "duel", "debate" })
                foreach (var opp in Kit.D.Practice.Opponents)
                    for (ulong seed = 1; seed <= 120; seed++)
                    {
                        var m = svc.Start(s, "general_a", contest, opp.Id, seed, Now);
                        var play = new PracticeContestPlay(Kit.D, m);
                        while (!play.IsOver) Assert.NotNull(seed % 2 == 0 ? play.ChooseAuto() : play.ChooseRandom(seed));
                        Assert.All(play.Choices, c => Assert.NotEqual("retreat", play.Def.Action(c).Base));
                        var rounds = play.Rounds();
                        for (int i = 0; i < rounds.Count; i++)
                        {
                            if (play.Def.Action(rounds[i].ActionB).Base != "retreat") continue;
                            opponentLeft++;
                            Assert.True(i > 0 && rounds[i - 1].ResourceB <= Game.Foundation.Math.Fix.FromInt(30), $"{contest} {opp.Id} {seed}: {i + 1}라운드");
                        }
                    }
            Assert.True(opponentLeft > 0);
        }

        [Fact(DisplayName = "R-59 중간에 나가면 물러난 것으로 진다: 점수를 잃고, 끝난 판에 나감을 붙이거나 안 끝난 판을 그냥 보내면 반영하지 않는다")]
        public void QuitIsLoss()
        {
            var svc = new PracticeService(Kit.D);
            var s = StartingKitService.CreateNewGame(Kit.D);
            var g = s.FindGeneral("general_a");
            g.Records[Counters.Points("duel")] = 10;
            var m = svc.Start(s, "general_a", "duel", "p_veteran", 5, Now);
            var none = m.ToAction(Now); // 하나도 고르지 않고
            Assert.True(none.Quit);
            var o = svc.Apply(s, ReplayJsonCopy(none));
            Assert.Equal(("retreat", -2L, 8L), (o.Outcome, o.Points, g.Records[Counters.Points("duel")]));
            Assert.True(m.Play("evade"));
            if (!m.IsOver)
            {
                var quit = m.ToAction(Now);
                Assert.Equal(-2, svc.Apply(s, quit).Points);
                quit.Quit = false;
                Assert.Null(svc.Apply(s, quit));
            }
            var done = PlayOut(svc, s, "duel", "p_veteran", 3).ToAction(Now);
            Assert.False(done.Quit);
            done.Quit = true;
            Assert.Null(svc.Apply(s, done));
            Assert.Equal(1, PracticeService.RecordOf(g, "duel").retreats - 1);
        }

        [Fact(DisplayName = "R-59 잃는 점수의 바닥: 0점, 그리고 이미 보상을 받은 100점 (무력 +1은 그대로)")]
        public void PointsFloor()
        {
            var s = StartingKitService.CreateNewGame(Kit.D);
            var g = s.FindGeneral("general_a");
            long Play(string outcome, long points)
            {
                ContestRecords.Record(Kit.D, GrowthFlags(), s, g, "duel", outcome, points, Now, new List<FoundSecret>(), out var changed);
                return changed;
            }
            long P() => g.Records[Counters.Points("duel")];
            g.Records[Counters.Points("duel")] = 1;
            Assert.Equal((-1L, 0L), (Play("loss", 4), P())); // 0 아래로는 안 내려감
            Assert.Equal((0L, 0L), (Play("retreat", 4), P()));
            g.Records[Counters.Points("duel")] = 99;
            Assert.Equal((4L, 103L), (Play("win", 4), P())); // 99 + 4 = 103 → 무력 +1, 3점부터 다시
            var might = g.StatGrowth["might"];
            Assert.Equal((-2L, 101L), (Play("loss", 2), P()));
            Assert.Equal((-1L, 100L), (Play("loss", 2), P())); // 받은 보상 아래로는 안 내려감
            Assert.Equal((0L, 100L), (Play("loss", 2), P()));
            Assert.Equal((0L, 100L), (Play("draw", 2), P()));
            Assert.Equal(might, g.StatGrowth["might"]);
        }

        [Fact(DisplayName = "R-59 일기토 무기 = 장수 특성: 하나면 그것, 여럿이면 이끄는 부대와 같은 것 (없으면 첫째), 특성이 없으면 부대의 것")]
        public void WeaponByAptitude()
        {
            string W(string general, string led) => Game.Data.Defs.AptitudeRules.WeaponLine(Kit.D, general, led);
            Assert.Equal("cavalry", W("enemy_general_01", null));
            Assert.Equal("cavalry", W("enemy_general_01", "infantry"));
            Assert.Equal("infantry", W("enemy_general_03", "cavalry")); // 보병 · 궁병
            Assert.Equal("archer", W("enemy_general_03", "crossbowman")); // 승급 병종도 그 기본 병종으로
            Assert.Equal("spearman", W("nobody", "pikeman"));
            Assert.Equal("infantry", W(null, null));
        }

        [Fact(DisplayName = "R-59 이기면 상대마다 정한 점수 (1 · 2 · 4)를 얻고 지면 그만큼 잃는다, 비기면 그대로")]
        public void PointsByOpponent()
        {
            var svc = new PracticeService(Kit.D);
            Assert.Equal(new long[] { 1, 2, 4 }, Kit.D.Practice.Opponents.Select(x => x.Points));
            foreach (var opp in Kit.D.Practice.Opponents)
            {
                var s = StartingKitService.CreateNewGame(Kit.D);
                var g = s.FindGeneral("general_a");
                g.Records[Counters.Points("duel")] = 50;
                bool won = false, other = false;
                for (ulong seed = 1; seed < 300 && !(won && other); seed++)
                {
                    g.StatGrowth["might"] = Game.Foundation.Math.Fix.FromInt(seed % 2 == 0 ? 45 : -50); // 센 장수 · 약한 장수를 번갈아
                    long before = g.Records[Counters.Points("duel")] = 50;
                    var o = svc.Apply(s, PlayOut(svc, s, "duel", opp.Id, seed).ToAction(Now));
                    Assert.NotNull(o);
                    bool win = o.Outcome == "win";
                    Assert.Equal(win ? opp.Points : o.Outcome == "draw" ? 0 : -System.Math.Min(opp.Points, before), o.Points);
                    Assert.Equal(before + o.Points, g.Records[Counters.Points("duel")]);
                    if (win) won = true; else other = true;
                }
                Assert.True(won && other, opp.Id + ": 이긴 판과 못 이긴 판이 모두 있어야 한다");
            }
        }

        [Fact(DisplayName = "R-59 점수제 이전 세이브: 1승 = 1점, 이미 받은 100승 보상은 다시 주지 않고, 두 번째부터는 그대로")]
        public void OldWinsBecomePoints()
        {
            var s = StartingKitService.CreateNewGame(Kit.D);
            var g = s.FindGeneral("general_a");
            g.Records[Counters.Wins("duel")] = 250;
            g.Records[Counters.Wins("debate")] = 7;
            g.GrantedRewards["duel#0:duelWins"] = 2;
            g.GrantedRewards["duel#1:duelWinLossDiff"] = 1; // 전적으로 이미 맹장
            s.FoundSecrets.Add("secret_no_archers"); // 없앤 숨은 보상
            Assert.True(ContestPoints.Apply(s));
            Assert.Equal((250L, 7L), (g.Records[Counters.Points("duel")], g.Records[Counters.Points("debate")]));
            Assert.Equal(new[] { "secret_duel_victor" }, s.FoundSecrets);
            Assert.Empty(GrowthEngine.Evaluate(Kit.D.GrowthTracks, GrowthFlags(), g.Records, g.GrantedRewards));
            Assert.False(ContestPoints.Apply(s));
            g.Records[Counters.Points("duel")] = 300;
            Assert.Single(GrowthEngine.Evaluate(Kit.D.GrowthTracks, GrowthFlags(), g.Records, g.GrantedRewards), r => r.Stat == "might");
        }

        [Fact(DisplayName = "R-59 · R-53 맹장은 숨은 보상: 승패 차 50에서 그 장수가 배우고 도감이 열림, 이미 가졌으면 특성서, 장수마다 한 번 (도감은 한 번)")]
        public void FierceIsHidden()
        {
            var flags = GrowthFlags();
            var s = StartingKitService.CreateNewGame(Kit.D);
            Assert.Contains(SecretEngine.Codex(Kit.D, s), e => !e.Found && e.Category == "duel" && e.HintKey == "hint.secret_duel_victor");
            List<FoundSecret> Win(string id, long wins)
            {
                var found = new List<FoundSecret>();
                var g = s.FindGeneral(id);
                g.Records[Counters.Wins("duel")] = wins;
                g.Records[Counters.Points("duel")] = 0;
                var rewards = ContestRecords.Record(Kit.D, flags, s, g, "duel", "win", 1, Now, found);
                Assert.DoesNotContain(rewards, r => r.Trait != null);
                return found;
            }
            Assert.Empty(Win("general_a", 48)); // 49
            var f = Assert.Single(Win("general_a", 49)); // 50
            Assert.Equal(("secret_duel_victor", "general_a", "fierce", false), (f.SecretId, f.GeneralId, f.Trait, f.StoredAsBook));
            Assert.Contains("fierce", s.FindGeneral("general_a").LearnedTraits);
            Assert.Contains(SecretEngine.Codex(Kit.D, s), e => e.SecretId == "secret_duel_victor" && e.Find.GeneralId == "general_a" && e.Find.AtUnixSeconds == Now);
            Assert.Empty(Win("general_a", 60)); // 한 번만

            var other = s.Generals.First(x => x.GeneralId != "general_a");
            other.LearnedTraits.Add("fierce"); // 이미 가졌으면 특성서로
            Assert.True(Assert.Single(Win(other.GeneralId, 49)).StoredAsBook);
            Assert.Equal(1, s.TraitBooks["fierce"]);
            Assert.Single(s.FoundSecrets, x => x == "secret_duel_victor");
            Assert.Equal("general_a", s.SecretFinds["secret_duel_victor"].GeneralId); // 처음 찾은 장수
        }

        private static Game.Data.Rules.RuleFlags GrowthFlags() => TestData.Flags(Kit.D);

        [Fact(DisplayName = "R-59 하루 횟수 상한은 데이터 값 (0이면 없음): 상한이 있으면 그날은 막히고 다음 날 다시 된다")]
        public void DailyLimit()
        {
            var defs = Kit.D;
            Assert.Equal(0, defs.Practice.DailyLimit); // 지금은 제한 없음 (서버 연동 후 서버 값)
            var s = StartingKitService.CreateNewGame(defs);
            s.PracticeDay = PracticeService.DayOf(Kit.D, Now);
            s.PracticeCount = 1000;
            Assert.Equal(PracticeService.Ok, new PracticeService(defs).Check(s, "general_a", "debate", "p_master", Now));
            Assert.Equal(1000, PracticeService.TodayCount(Kit.D, s, Now));
            Assert.Equal(0, PracticeService.TodayCount(Kit.D, s, Now + PracticeService.SecondsPerDay));
            // 시각을 어제로 되돌려도 오늘 센 횟수는 그대로 (날이 앞으로 갈 때만 0부터)
            Assert.Equal(1000, PracticeService.TodayCount(Kit.D, s, Now - PracticeService.SecondsPerDay));
        }
    }
}
