using System.Collections.Generic;
using Game.Battle.Model.Crowd;
using Game.Flow;
using Game.Unity.Boot;
using Game.Unity.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 출진 전투 화면 (R-170 · R-171): 이야기 · 영지 깃발전 모두 병사 단위 전투 (SampleBattle2Screen).
    /// 이름표 = 캠페인 장수 이름, 이어하기 기록을 남기고, 끝나면 이어하기를 지우고 결과 반영 → 저장 → (온라인이면) 명령 기록을 올려 서버 확인 → 결과 화면.
    /// </summary>
    internal static class CrowdSortie
    {
        /// <summary>새 출진. flagMap = 깃발전 전장 맵 (이야기는 null).</summary>
        public static SampleBattle2Screen Start(GameApp app, SortiePlan plan, string flagMap = null) =>
            Screen(app, plan, flagMap, CrowdSorties.Setup(app.Context.Defs, app.Context.Data, plan, flagMap), null, false);

        /// <summary>이어하기 (R-55): 멈춘 틱까지 돌려 둔 전투. autoFinish = 모두 위임하고 끝까지.</summary>
        public static SampleBattle2Screen Resume(GameApp app, ResumedBattle r, bool autoFinish) =>
            Screen(app, r.Plan, r.MapId, r.CrowdSetup, r.Crowd, autoFinish);

        /// <summary>녹화 보기 (R-171).</summary>
        public static SampleBattle2Screen Replay(GameContext ctx, ReplayPlayback p)
        {
            var names = new Dictionary<string, string>();
            foreach (var kv in p.Generals) names[kv.Key] = ctx.GeneralName(kv.Value);
            return new SampleBattle2Screen(p.Crowd, startNow: true, returnTab: "story", speed: ctx.DefaultBattleSpeed)
            {
                Playback = p,
                NameOf = a => a.Key != null && names.TryGetValue(a.Key, out var n) ? n : null,
                GeneralIdOf = a => a.Key != null && p.Generals.TryGetValue(a.Key, out var g) ? g : null,
            };
        }

        private static SampleBattle2Screen Screen(GameApp app, SortiePlan plan, string flagMap, CrowdSetup setup, CrowdBattle existing, bool autoFinish)
        {
            var ctx = app.Context;
            bool flag = CrowdSorties.IsFlagStep(plan.Step.Id);
            var names = new Dictionary<string, string>();
            var gids = new Dictionary<string, string>();
            foreach (var c in plan.Setup.Corps) if (c.General != null) { names[c.Id] = ctx.GeneralName(c.General.Id); gids[c.Id] = c.General.Id; }
            var screen = new SampleBattle2Screen(setup, startNow: true, returnTab: flag ? "territory" : "story", speed: flag ? 1 : ctx.DefaultBattleSpeed)
            {
                NameOf = a => a.Key != null && names.TryGetValue(a.Key, out var n) ? n : null,
                GeneralIdOf = a => a.Key != null && gids.TryGetValue(a.Key, out var g) ? g : null, // 전투 장수도 초상과 같은 차림
                FlagChoice = CrowdSorties.TakesFlag(plan.Step.Id), // 떠돌이 부대는 뺏을 깃발이 없다 (R-218)
                Existing = existing,
                AutoFinish = autoFinish,
                Suspend = b => ctx.SuspendCrowdBattle(plan, b, flagMap),
            };
            screen.Finish = (battle, action) => Complete(app, plan, flagMap, battle, action);
            return screen;
        }

        /// <summary>끝난 전투: 이어하기를 지우고 결과 반영 → 저장 → (온라인이면) 서버 확인 → 결과 화면. 이어하기의 [자동으로 끝내기]도 전투 화면 없이 바로 이것.</summary>
        public static void Complete(GameApp app, SortiePlan plan, string flagMap, CrowdBattle battle, string action)
        {
            var ctx = app.Context;
            ctx.ClearSuspendedBattle(); // 결과를 반영하기 전에 지운다 (두 번 반영되지 않게)
            var result = CrowdSorties.Result(battle, plan);
            var report = ctx.Flow.ApplyResult(ctx.State, plan, result);
            ctx.Save();
            if (!ctx.OnlineEnabled) { app.Show(new ResultScreen(plan, result, report) { FlagMap = flagMap }); return; }
            ctx.SubmitCrowdBattle(plan, battle, action, Loading.Wrap<SyncResult>(r =>
            {
                if (r?.RejectReason != null) UnityEngine.Debug.LogWarning("전투 거절: " + r.RejectReason);
                app.Show(new ResultScreen(plan, result, report, r?.Outcome) { FlagMap = flagMap, RejectReason = r?.RejectReason });
            }));
        }
    }
}
