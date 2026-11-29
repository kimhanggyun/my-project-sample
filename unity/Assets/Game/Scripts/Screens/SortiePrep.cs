using System.Collections.Generic;
using Game.Data.Defs;
using Game.Economy;
using Game.Flow;
using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// 출진 준비 공통 조각 (10 시안): 전장 타일 · 적(대략, 내 닉네임 장수가 척후 파견을 알면 정확) · 전력 막대 + 판단 · 내 군단 카드 줄.
    /// 스토리 스텝(StepScreen)과 영토 공성전(TerritorySortieScreen)이 같이 쓴다. 글자는 줄이고 설명은 ⓘ.
    /// </summary>
    internal static class SortiePrep
    {
        /// <summary>내 닉네임 장수가 척후 파견을 안다 → 적 병력 정확히 (10 시안).</summary>
        public static bool Scout(GameContext ctx)
        {
            var me = ctx.State.FindGeneral(AvatarGeneral.GeneralId);
            return me != null && me.LearnedSkills.Contains("scoutDispatch");
        }

        public static void Enemies(GameContext ctx, Transform card, SortiePlan plan)
        {
            bool exact = Scout(ctx);
            if (exact) Ui.Label(card, Ui.Colored(ctx.T("ui.sortie.scout"), Palette.Ally), 22);
            foreach (var c in plan.Setup.Corps)
            {
                if (c.Team != StoryFlow.EnemyTeam) continue;
                long troops = 0;
                foreach (var u in c.Units) troops += u.Troops;
                string n = exact ? troops.ToString("N0") : "~" + SortieAdvice.Rough(troops).ToString("N0");
                string f = ctx.Defs.Formations.TryGetValue(c.Formation ?? "", out var fd) ? ctx.T(fd.NameKey) : c.Formation;
                Ui.Label(card, Ui.Colored(ctx.GeneralName(c.General?.Id), Palette.Enemy) + "  " + n + "  · " + f + (c.Reserve ? "  (" + ctx.T("ui.corps.reserve") + ")" : ""), Ui.FontSmall);
            }
        }

        public static long PlayerTroops(SortiePlan plan)
        {
            long t = 0;
            foreach (var c in plan.Setup.Corps) if (c.Team == StoryFlow.PlayerTeam) foreach (var u in c.Units) t += u.Troops;
            return t;
        }

        public static long EnemyTroops(SortiePlan plan)
        {
            long t = 0;
            foreach (var c in plan.Setup.Corps) if (c.Team == StoryFlow.EnemyTeam) foreach (var u in c.Units) t += u.Troops;
            return t;
        }

        /// <summary>구역 카드 오른쪽 위 작은 ⓘ (하얀 바탕, 카드 ⓘ와 같은 꼴): 누르면 그 구역 설명 말풍선 (10 시안 "글자는 줄이고 설명은 ⓘ", 2026-11-29 사용자: 초록 ⓘ 없앰).</summary>
        public static void Info(GameContext ctx, RectTransform card, string key)
        {
            string text = ctx.T(key);
            var b = Ui.SmallInfo(card, anchor => Ui.TextTip((RectTransform)anchor.GetComponentInParent<Canvas>().rootCanvas.transform, anchor, text), 40);
            var rt = (RectTransform)b.transform;
            rt.GetComponent<UnityEngine.UI.LayoutElement>().ignoreLayout = true;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.sizeDelta = new Vector2(40f, 40f); // 레이아웃 밖이라 크기를 직접 (안 정하면 100 × 100으로 커져 숫자를 덮음, 캡처 2026-11-29)
            rt.anchoredPosition = new Vector2(-10f, -10f);
        }

        /// <summary>전력: 파랑 내 병력 ─ 막대 ─ 빨강 상대 병력, 판단 알약 (우세 · 비슷 · 위험). ⓘ = 전력 · 내 편성 설명.</summary>
        public static void Power(GameContext ctx, Transform parent, long mine, long enemy)
        {
            var card = Ui.Card(parent, "Power", 18, 6);
            Info(ctx, card, "ui.sortie.info.power");
            string judge = SortieAdvice.Judge(mine, enemy);
            var color = judge == SortieAdvice.Favorable ? Palette.Good : judge == SortieAdvice.Even ? Palette.Text : Palette.Bad;
            Ui.Tag(card, ctx.T("ui.sortie.judge." + judge), color, 24, 44);
            var row = Ui.Row(card, "Bar", 52, 10);
            Ui.Size(Ui.Label(row, Ui.Colored(mine.ToString("N0"), Palette.Ally), 28), width: 170);
            var g = Ui.Gauge(row, Palette.Ally, 26);
            Ui.Size(g.parent, flexibleWidth: 1);
            Ui.SetGauge(g, mine + enemy <= 0 ? 0.5f : (float)mine / (mine + enemy));
            Ui.Size(Ui.Label(row, Ui.Colored("~" + SortieAdvice.Rough(enemy).ToString("N0"), Palette.Enemy), 28, TextAnchor.MiddleRight), width: 170);
        }

        /// <summary>내 군단 카드 줄: 장수 · 병력 · 진형, 고용 표시, 영토 깃발에 나간 장수는 출진 불가 표시.</summary>
        public static void Army(GameContext ctx, Transform parent, SortiePlan plan)
        {
            if (plan.Compositions == null || plan.Compositions.Count == 0) return;
            var row = Ui.HScrollRow(parent, "Army", 170, 10, 4);
            foreach (var comp in plan.Compositions)
            {
                long troops = 0;
                foreach (var p in comp.Picks) troops += p.Troops;
                bool onFlag = false;
                if (TerritoryTabView.Owners != null) foreach (var o in TerritoryTabView.Owners.Values) if (o.OwnerAccountId == ctx.AccountId && o.GeneralId == comp.GeneralId) onFlag = true;
                bool hired = comp.GeneralId == AvatarGeneral.HiredId || ctx.State.FindGeneral(comp.GeneralId) == null;
                var card = Ui.Card(row, comp.GeneralId, 14, 4);
                Ui.Size(card, width: 300);
                Ui.Label(card, (comp.Commander ? "★ " : "") + ctx.GeneralName(comp.GeneralId) + (hired ? "  " + Ui.Colored(ctx.T("ui.formation.hired"), Palette.Ally) : ""), 24);
                Ui.Label(card, troops.ToString("N0") + "  · " + (ctx.Defs.Formations.TryGetValue(comp.Formation ?? "", out var fd) ? ctx.T(fd.NameKey) : comp.Formation), 22, TextAnchor.MiddleLeft, Palette.TextDim);
                if (onFlag) Ui.Label(card, Ui.Colored(ctx.T("ui.terr.onFlag"), Palette.Bad), 20);
            }
        }
    }

}
