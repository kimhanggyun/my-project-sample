using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Crowd;
using Game.Flow;
using Game.Foundation.Geo;
using Game.Foundation.Save;
using Game.Online;
using Game.Territory;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>녹화 · 이어하기 = 병사 단위 명령 기록 (R-171), 깃발전으로.</summary>
    public class CrowdReplayResumeTests
    {
        private const string Here = "37.5665,126.978";

        private static SortiePlan Plan(StoryFlow flow)
        {
            var flags = TerritoryDefs.Load(Kit.Source).Flags;
            GeoPoint.TryParse("37.568,126.978", out var p);
            var rival = new TerritoryOwner { RegionId = FlagDefs.KeyOf(flags.CellOf(p)), OwnerAccountId = "rival", GeneralId = "general_b", GeneralIds = new List<string> { "general_b" }, RadiusM = 3000 };
            rival.Defense = TerritoryDefenses.SnapshotGeneral(Kit.D, Kit.Veteran(), "general_b", out _);
            rival.Defense.Version = 1;
            var plan = flow.Prepare(Kit.Veteran(), new SortieRequest { StepId = TerritoryBattles.StepIdOf(rival.RegionId), Seed = 5, Location = Here, Defense = rival.Defense, Delegate = true });
            Assert.True(plan.Ok, string.Join("\n", plan.Errors));
            return plan;
        }

        /// <summary>기기에서 한 판: 우리 첫 부대에 명령 몇 개 (위임 끔 → 진군 → 위임) 뒤 끝까지 (또는 untilTick).</summary>
        private static CrowdBattle Play(SortiePlan plan, int untilTick = int.MaxValue)
        {
            var b = CrowdSorties.New(Kit.D, Kit.Source, CrowdSorties.Setup(Kit.D, Kit.Source, plan, "crowd_plain"));
            var mine = b.TeamArmies(CrowdBattle.Ally).First();
            while (!b.IsOver && b.Tick < untilTick)
            {
                if (b.Tick == 5) b.SetDelegated(mine.Id, false);
                if (b.Tick == 6) b.OrderAdvance(mine.Id);
                if (b.Tick == 80) b.SetDelegated(mine.Id, true);
                b.Step();
            }
            return b;
        }

        [Fact(DisplayName = "R-171 녹화 (형식 2): 명령 기록 → 다시 보기 = 같은 지문 (깃발 맵 · 수비판 포함), 기록을 바꾸면 versionChanged, 형식 1은 versionChanged")]
        public void Replay()
        {
            var flow = new StoryFlow(Kit.D, Kit.Source, Kit.Clock());
            var plan = Plan(flow);
            var b = Play(plan);
            var result = CrowdSorties.Result(b, plan);
            var rec = ReplayService.Read(ReplayService.Write(ReplayService.Capture(plan, result, 1, "crowd_plain")));
            Assert.Equal(ReplayRecord.CurrentFormat, rec.Format);
            Assert.Equal("crowd_plain", rec.MapId);
            Assert.Equal(b.Commands.Count, rec.CrowdCommands.Count);
            var service = new ReplayService(flow);
            var p = service.Check(rec);
            Assert.True(p.Ok, p.Status);
            // 보기 화면처럼 한 틱씩, 틱이 된 명령을 넣으며 끝까지 → 같은 지문
            var view = CrowdSorties.New(Kit.D, Kit.Source, p.Crowd);
            int next = 0;
            while (!view.IsOver) { next = p.IssueDue(view, next); view.Step(); }
            Assert.Equal(rec.Hash, CrowdBridge.StateHash(view).ToString("x16"));

            var bad = ReplayService.Copy(rec);
            bad.CrowdCommands.RemoveAt(0);
            Assert.Equal(ReplayStatus.VersionChanged, service.Check(bad).Status);
            var old = ReplayService.Copy(rec);
            old.Format = ReplayRecord.OldFormat;
            Assert.Equal(ReplayStatus.VersionChanged, service.Check(old).Status);
        }

        [Fact(DisplayName = "R-42 전투 결과 반영 시각 = 출진 시각: 기기 시계가 전투 길이만큼 흐른 뒤 반영해도 출진 시각에 반영한 것 (서버)과 같은 세이브 — 부상병 회복 예약 · 장수 부상 기한")]
        public void ApplyResultAtSortieTime()
        {
            var clock = Kit.Clock();
            var flow = new StoryFlow(Kit.D, Kit.Source, clock);
            var plan = Plan(flow);
            var result = CrowdSorties.Result(Play(plan), plan);
            // 서버: 출진 시각으로 고정한 시계
            var server = Kit.Veteran();
            flow.ApplyResult(server, plan, result);
            Assert.Contains(server.Units, u => u.WoundedRecoverAtUnixSeconds > 0); // 시각이 걸린 것이 있어야 뜻있는 비교
            // 기기: 전투가 끝난 시각 (300초 뒤)에 반영 — 전에는 회복 예약 · 부상 기한이 300초 뒤로 잡혀 서버 세이브와 달랐다
            clock.Advance(System.TimeSpan.FromSeconds(300));
            var device = Kit.Veteran();
            flow.ApplyResult(device, plan, result);
            Assert.Equal(SaveJson.Write(server), SaveJson.Write(device));
        }

        [Fact(DisplayName = "R-206 응급 치료로 살린 병사가 전투 결과 · 부상병 · 결과 화면 합계까지 이어짐")]
        public void SavedReachTheReport()
        {
            var flow = new StoryFlow(Kit.D, Kit.Source, Kit.Clock());
            var plan = Plan(flow);
            var b = Play(plan);
            foreach (var a in b.TeamArmies(CrowdBattle.Ally)) a.Saved = 0; // 위임 AI가 쓴 몫은 빼고 비교
            var plain = flow.ApplyResult(Kit.Veteran(), plan, CrowdSorties.Result(b, plan));
            var mine = b.TeamArmies(CrowdBattle.Ally).First(a => a.FallenCount >= 4);
            mine.Saved = mine.FallenCount / 2;
            var result = CrowdSorties.Result(b, plan);
            long saved = result.Corps.Where(c => c.Team == StoryFlow.PlayerTeam && c.Units != null).Sum(c => c.Units.Sum(u => u.SavedTroops));
            Assert.True(saved > 0);
            var aided = flow.ApplyResult(Kit.Veteran(), plan, result);
            Assert.Equal((0L, saved), (plain.Saved, aided.Saved));
            Assert.Equal(plain.Units.Sum(u => u.Losses), aided.Units.Sum(u => u.Losses));
            Assert.True(aided.Units.Sum(u => u.Dead) < plain.Units.Sum(u => u.Dead));
        }

        [Fact(DisplayName = "R-171 이어하기 (형식 2): 중간 기록 → 같은 틱까지 다시 돌려 이어 하면 안 꺼진 전투와 같은 결과 · 같은 명령 기록")]
        public void Resume()
        {
            var flow = new StoryFlow(Kit.D, Kit.Source, Kit.Clock());
            var plan = Plan(flow);
            var whole = Play(plan);
            var half = Play(plan, 120);
            var store = new InMemorySaveStore();
            BattleResume.Write(store, BattleResume.Capture(plan, half, 1, "crowd_plain"));
            var saved = BattleResume.Read(store);
            Assert.Equal(SuspendedBattle.CurrentFormat, saved.Format);
            var r = BattleResume.Restore(flow, saved);
            Assert.NotNull(r);
            Assert.Equal(120, r.Crowd.Tick);
            while (!r.Crowd.IsOver) r.Crowd.Step();
            Assert.Equal(CrowdBridge.StateHash(whole), CrowdBridge.StateHash(r.Crowd));
            Assert.Equal(whole.Commands.Count, r.Crowd.Commands.Count);

            var old = BattleResume.Copy(saved);
            old.Format = 1;
            Assert.Null(BattleResume.Restore(flow, old));
            var bad = BattleResume.Copy(saved);
            bad.CrowdCommands.Add(new CrowdCommand { Tick = 500, Kind = "hold", Army = 0 });
            Assert.Null(BattleResume.Restore(flow, bad));
        }
    }
}
