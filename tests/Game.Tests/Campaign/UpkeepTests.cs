using System.Collections.Generic;
using System.Linq;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Economy;
using Game.Flow;
using Game.Online;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>모집 무제한 · 유지비 · 이탈 · 최저 병력 · 복귀 선물 (army-v2.md 16장, verification R-176).</summary>
    public class UpkeepTests
    {
        private const long T0 = 1_800_000_000L / 3600 * 3600; // 정시
        private const long H = Upkeep.Hour, D = Upkeep.Day;

        private static long Supply(CampaignState s) => new Wallet(s.Wallet).Get(ResourceIds.Supply);
        private static void SetSupply(CampaignState s, long v) { s.Wallet[ResourceIds.Supply] = v; }
        private static long Troops(CampaignState s) => s.Units.Sum(u => u.Troops);

        [Fact(DisplayName = "R-176 계급 병종 최대 인원 없음: 십부장도 3,000을 넘게 징병된다")]
        public void NoTroopMax()
        {
            var s = StartingKitService.CreateNewGame(Kit.D);
            SetSupply(s, 10_000_000);
            var inf = Army.Pool(s, "infantry");
            long before = inf.Troops;
            Assert.Equal(5_000, new TroopService(Kit.D).Conscript(s, inf.UnitId, 5_000));
            Assert.Equal(before + 5_000, inf.Troops);
        }

        [Fact(DisplayName = "R-176 유지비: 하루 소비 = (병력 + 부상병) × 병종 하루 군량, 정시마다 24분의 1씩, 하루 합은 정확히 하루 소비")]
        public void HourlyCost()
        {
            var s = Kit.Veteran();
            SetSupply(s, 10_000_000);
            long daily = Upkeep.DailyOf(Kit.D, s);
            long expect = s.Units.Sum(u => (u.Troops + u.Wounded) * Kit.D.TroopTypes[u.TroopType].SupplyPerDay);
            Assert.Equal(expect, daily);
            Upkeep.Settle(Kit.D, s, T0 + 600, start: true); // 시작: 정시로 맞춤, 아직 안 뺌
            Assert.Equal(T0, s.UpkeepAtUnixSeconds);
            Assert.Equal(10_000_000, Supply(s));
            Upkeep.Settle(Kit.D, s, T0 + D + 59, start: false);
            Assert.Equal(10_000_000 - daily, Supply(s));
            Assert.Equal(T0 + D, s.UpkeepAtUnixSeconds);
        }

        [Fact(DisplayName = "R-176 시작 전이면 화면 열기(Tick)로는 시작하지 않는다 — 기기 · 서버는 행동 시각에 같이 시작")]
        public void StartsOnlyOnAction()
        {
            var s = Kit.Veteran();
            Upkeep.Settle(Kit.D, s, T0, start: false);
            Assert.Equal(0, s.UpkeepAtUnixSeconds);
            var a = PlayerActionRunner.DismissTroops(s.Units.First(u => u.Troops > 1).UnitId, 1);
            a.DoneAtUnixSeconds = T0 + 10;
            Assert.True(new PlayerActionRunner(Kit.D).Apply(s, a));
            Assert.Equal(T0, s.UpkeepAtUnixSeconds);
        }

        [Fact(DisplayName = "R-176 굶으면: 유예 24시간 + 하루 뒤부터 하루마다 병력 10% 이탈, 예비 병력부터, 전체 3,000 아래로는 안 감")]
        public void Desertion()
        {
            var s = Kit.Veteran();
            SetSupply(s, 0);
            var assigned = s.Generals.Select(g => (g.GeneralId, GeneralUnits.Of(s, g.GeneralId)?.Troops ?? 0)).ToList();
            long total = Troops(s);
            Upkeep.Settle(Kit.D, s, T0, start: true);
            Upkeep.Settle(Kit.D, s, T0 + 47 * H, start: false);
            Assert.Equal(T0, s.StarveSinceUnixSeconds);
            Assert.Equal(total, Troops(s)); // 아직 안 떠남
            Upkeep.Settle(Kit.D, s, T0 + 48 * H, start: false);
            Assert.Equal(total - total / 10, Troops(s));
            Assert.Equal(total / 10, s.DesertedTroops);
            // 예비 병력이 넉넉하면 장수 부대는 그대로
            foreach (var (gid, n) in assigned)
            {
                var u = GeneralUnits.Of(s, gid);
                var pool = u?.UnitId != null ? s.FindUnit(u.UnitId) : null;
                if (pool != null && pool.Troops >= assigned.Where(x => GeneralUnits.Of(s, x.GeneralId)?.UnitId == u.UnitId).Sum(x => x.Item2))
                    Assert.Equal(n, u.Troops);
            }
            // 오래 굶어도 3,000 아래로는 안 감
            Upkeep.Settle(Kit.D, s, T0 + 200 * D, start: false);
            Assert.Equal(Kit.D.Campaign.UpkeepFloorTroops, Troops(s));
        }

        [Fact(DisplayName = "R-176 곡식이 다시 생기면 굶기가 끝나고 이탈도 멈춘다")]
        public void StarveEnds()
        {
            var s = Kit.Veteran();
            SetSupply(s, 0);
            Upkeep.Settle(Kit.D, s, T0, start: true);
            Upkeep.Settle(Kit.D, s, T0 + 10 * H, start: false);
            Assert.True(s.StarveSinceUnixSeconds > 0);
            SetSupply(s, 10_000_000);
            Upkeep.Settle(Kit.D, s, T0 + 11 * H, start: false);
            Assert.Equal(0, s.StarveSinceUnixSeconds);
        }

        [Fact(DisplayName = "R-176 정산은 정시 단위라 몇 번 나눠 해도 같은 답 (기기 화면 열기 · 서버 행동 적용)")]
        public void PathIndependent()
        {
            var a = Kit.Veteran();
            var b = Kit.Veteran();
            foreach (var s in new[] { a, b }) { SetSupply(s, Upkeep.DailyOf(Kit.D, s) * 2); Upkeep.Settle(Kit.D, s, T0, start: true); }
            Upkeep.Settle(Kit.D, a, T0 + 9 * D + 5, start: false);
            for (long t = T0; t <= T0 + 9 * D + 5; t += 7 * H + 13) Upkeep.Settle(Kit.D, b, t, start: false);
            Upkeep.Settle(Kit.D, b, T0 + 9 * D + 5, start: false);
            Assert.Equal(SaveJson.Write(a), SaveJson.Write(b));
            Assert.True(a.DesertedTroops > 0);
        }

        [Fact(DisplayName = "R-176 이탈은 그 시각까지 회복된 부상병을 넣어 센다 (검토 5-4): 화면을 열 때마다 나눠 정산 · 회복한 기기 = 한꺼번에 정산한 서버")]
        public void DesertionCountsRecovered()
        {
            CampaignState Make()
            {
                var s = Kit.Veteran();
                SetSupply(s, 0);
                var u = s.Units[0];
                u.Wounded = 5_000;
                u.WoundedRecoverAtUnixSeconds = T0 + 10 * H + 5; // 이탈(T0 + 48시간) 전에 회복
                var late = s.Units[1];
                late.Wounded = 3_000;
                late.WoundedRecoverAtUnixSeconds = T0 + 48 * H + 5; // 이탈 뒤에 회복 → 그 이탈에는 안 들어감
                Upkeep.Settle(Kit.D, s, T0, start: true);
                return s;
            }
            // 서버: 행동 시각에 한꺼번에 (정산 → 회복, PlayerActionRunner.CatchUp의 차례)
            var server = Make();
            long healthy = Troops(server);
            new PlayerActionRunner(Kit.D).CatchUp(server, T0 + 50 * H);
            // 기기: 화면을 열 때마다 (정산 → 회복, StoryFlow.Tick의 차례)
            var device = Make();
            foreach (long at in new[] { T0 + 3 * H, T0 + 11 * H, T0 + 30 * H, T0 + 48 * H + 1, T0 + 50 * H })
            {
                Upkeep.Settle(Kit.D, device, at, start: false);
                StoryFlow.CatchUp(Kit.D, Kit.D.ResolveFlags(), device, at);
            }
            long expectLoss = (healthy + 5_000) / 10;
            Assert.Equal(expectLoss, server.DesertedTroops);
            Assert.Equal(expectLoss, device.DesertedTroops);
            Assert.Equal(SaveJson.Write(server), SaveJson.Write(device));
        }

        [Fact(DisplayName = "R-176 실패한 행동은 유지비 정산을 시작시키지 않는다 (검토 5-8) — 서버는 실패한 행동을 받지 않으므로")]
        public void FailedActionDoesNotStart()
        {
            var s = Kit.Veteran();
            var r = new PlayerActionRunner(Kit.D);
            var bad = PlayerActionRunner.DismissTroops("no_such_unit", 1);
            bad.DoneAtUnixSeconds = T0 + 10;
            Assert.False(r.Apply(s, bad));
            Assert.Equal(0, s.UpkeepAtUnixSeconds);
            // 이미 시작한 뒤의 실패는 정산을 되돌리지 않는다 (시간 경과는 그대로)
            var ok = PlayerActionRunner.DismissTroops(s.Units.First(u => u.Troops > 1).UnitId, 1);
            ok.DoneAtUnixSeconds = T0 + 10;
            Assert.True(r.Apply(s, ok));
            Assert.Equal(T0, s.UpkeepAtUnixSeconds);
            SetSupply(s, 10_000_000);
            bad.DoneAtUnixSeconds = T0 + 2 * H + 10;
            Assert.False(r.Apply(s, bad));
            Assert.Equal(T0 + 2 * H, s.UpkeepAtUnixSeconds);
        }

        [Fact(DisplayName = "R-177 병사 해산: 1 ≤ 인원 ≤ 병력, 부상병은 그대로, 장수 부대는 예비가 모자랄 때만 줄어든다")]
        public void Dismiss()
        {
            var s = Kit.Veteran();
            var r = new PlayerActionRunner(Kit.D);
            var pool = s.Units.First(u => s.Generals.Any(g => GeneralUnits.Of(s, g.GeneralId)?.UnitId == u.UnitId));
            pool.Wounded = 50;
            var gid = s.Generals.First(g => GeneralUnits.Of(s, g.GeneralId)?.UnitId == pool.UnitId).GeneralId;
            long assigned = s.Generals.Where(g => GeneralUnits.Of(s, g.GeneralId)?.UnitId == pool.UnitId).Sum(g => GeneralUnits.Of(s, g.GeneralId).Troops);
            long reserve = pool.Troops - assigned;
            Assert.True(reserve > 0);
            long unitBefore = GeneralUnits.Of(s, gid).Troops;
            Assert.False(r.Apply(s, PlayerActionRunner.DismissTroops(pool.UnitId, 0)));
            Assert.False(r.Apply(s, PlayerActionRunner.DismissTroops(pool.UnitId, pool.Troops + 1)));
            Assert.True(r.Apply(s, PlayerActionRunner.DismissTroops(pool.UnitId, reserve)));
            Assert.Equal(assigned, pool.Troops);
            Assert.Equal(50, pool.Wounded);
            Assert.Equal(unitBefore, GeneralUnits.Of(s, gid).Troops); // 예비만 나감
            Assert.True(r.Apply(s, PlayerActionRunner.DismissTroops(pool.UnitId, pool.Troops)));
            Assert.Equal(0, pool.Troops);
            Assert.True(GeneralUnits.Of(s, gid).Troops == 0 || GeneralUnits.Of(s, gid).UnitId != pool.UnitId);
        }

        [Fact(DisplayName = "R-176 복귀 선물: 출석을 7일 이상 비우면 우편(곡식 · 엽전), 30일 안에는 다시 안 줌, 양은 고정")]
        public void Comeback()
        {
            var econ = new DailyEconomy(Kit.D);
            Assert.True(econ.ComebackRewards.Count > 0);
            long now = 1_800_000_000L, day = econ.DayOf(now);
            var rec = new AttendanceRecord { LastDay = day - 3 };
            var mails = new List<Mail>();
            var r = econ.CheckIn(rec, now, mails.Add);
            Assert.False(r.Comeback);
            Assert.DoesNotContain(mails, m => m.Kind == MailKinds.Comeback);

            rec = new AttendanceRecord { LastDay = day - econ.ComebackMinDays };
            mails.Clear();
            r = econ.CheckIn(rec, now, mails.Add);
            Assert.True(r.Comeback);
            Assert.Equal(econ.ComebackRewards.Select(x => (x.Resource, x.Amount)), mails.Where(m => m.Kind == MailKinds.Comeback).Select(m => (m.Resource, m.Amount)));
            Assert.Equal(day, rec.ComebackDay);

            // 다시 7일 비워도 30일 안이면 없음
            long later = now + (econ.ComebackMinDays + 1) * D;
            rec.LastDay = econ.DayOf(later) - econ.ComebackMinDays;
            mails.Clear();
            Assert.False(econ.CheckIn(rec, later, mails.Add).Comeback);
            // 첫 출석(기록 없음)은 복귀가 아님
            mails.Clear();
            Assert.False(econ.CheckIn(new AttendanceRecord(), now, mails.Add).Comeback);
        }
    }
}
