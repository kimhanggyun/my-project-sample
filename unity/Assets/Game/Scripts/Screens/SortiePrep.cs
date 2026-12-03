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

        /// <summary>
        /// 전력 판 (2026-12-03 사용자 "출진 화면 엉망" → 새로 꾸밈, 공통): 왼쪽 우리(파랑 큰 숫자) · 가운데 판단 알약(우세 · 비슷 · 위험) · 오른쪽 적 어림(빨강),
        /// 아래 두 색 막대 (우리 몫만큼 파랑). ⓘ = 전력 · 내 편성 설명.
        /// </summary>
        public static void Power(GameContext ctx, Transform parent, long mine, long enemy)
        {
            var card = Ui.Card(parent, "Power", 18, 10);
            Info(ctx, card, "ui.sortie.info.power");
            string judge = SortieAdvice.Judge(mine, enemy);
            var jc = judge == SortieAdvice.Favorable ? Palette.Good : judge == SortieAdvice.Even ? new Color(0.75f, 0.55f, 0.18f) : Palette.Bad;
            var vs = Ui.Rect(card, "Vs");
            Ui.Size(vs, 96);
            Side(vs, ctx.T("ui.sortie.us"), mine.ToString("N0"), Palette.Ally, false);
            Side(vs, ctx.T("ui.sortie.them"), "~" + SortieAdvice.Rough(enemy).ToString("N0"), Palette.Enemy, true);
            var pill = Ui.Rect(vs, "Judge");
            pill.anchorMin = pill.anchorMax = new Vector2(0.5f, 0.5f); pill.sizeDelta = new Vector2(150f, 52f);
            var pb = Ui.Background(pill, jc); pb.sprite = UiShapes.Rounded(26); pb.type = UnityEngine.UI.Image.Type.Sliced;
            var pt = Ui.Label(pill, ctx.T("ui.sortie.judge." + judge), 26, TextAnchor.MiddleCenter, Ui.OnAccent);
            pt.fontStyle = FontStyle.Bold; Ui.Fill(pt.rectTransform);
            // 두 색 막대
            var bar = Ui.Rect(card, "Bar");
            Ui.Size(bar, 18);
            var bb = Ui.Background(bar, Palette.Enemy); bb.sprite = UiShapes.Rounded(9); bb.type = UnityEngine.UI.Image.Type.Sliced;
            var fill = Ui.Rect(bar, "Mine");
            float k = mine + enemy <= 0 ? 0.5f : Mathf.Clamp01((float)mine / (mine + enemy));
            fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(k, 1f); fill.offsetMin = fill.offsetMax = Vector2.zero;
            var fb = Ui.Background(fill, Palette.Ally); fb.sprite = UiShapes.Rounded(9); fb.type = UnityEngine.UI.Image.Type.Sliced;
        }

        private static void Side(RectTransform vs, string who, string value, Color color, bool right)
        {
            var box = Ui.Rect(vs, right ? "Them" : "Us");
            box.anchorMin = new Vector2(right ? 0.62f : 0f, 0f); box.anchorMax = new Vector2(right ? 1f : 0.38f, 1f);
            box.offsetMin = Vector2.zero; box.offsetMax = new Vector2(right ? -54f : 0f, 0f); // 오른쪽 위 ⓘ 자리를 비움 (2026-12-03 캡처: 겹침)
            var a = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            var w = Ui.Label(box, who, 22, a, Palette.TextDim);
            w.rectTransform.anchorMin = new Vector2(0f, 0.62f); w.rectTransform.anchorMax = Vector2.one; w.rectTransform.offsetMin = w.rectTransform.offsetMax = Vector2.zero;
            var v = Ui.Label(box, value, 44, a, color);
            v.fontStyle = FontStyle.Bold; v.horizontalOverflow = HorizontalWrapMode.Overflow;
            v.rectTransform.anchorMin = Vector2.zero; v.rectTransform.anchorMax = new Vector2(1f, 0.66f); v.rectTransform.offsetMin = v.rectTransform.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// 내 군단 카드 줄 (공통, 2026-12-03 새로 꾸밈): 카드마다 장수 초상 · 이름(★ 총대장) · 병종 그림 · 인원 · 진형 아이콘 + 이름, 용병 · 깃발 파견 꼬리표.
        /// </summary>
        public static void Army(GameContext ctx, Transform parent, SortiePlan plan)
        {
            if (plan.Compositions == null || plan.Compositions.Count == 0) return;
            var row = Ui.HScrollRow(parent, "Army", 262, 12, 4);
            foreach (var comp in plan.Compositions)
            {
                long troops = 0;
                string troopType = null;
                foreach (var p in comp.Picks)
                {
                    troops += p.Troops;
                    if (troopType == null) troopType = ctx.State.FindUnit(p.UnitId)?.TroopType ?? plan.Hired?.Units.Find(u => u.UnitId == p.UnitId)?.TroopType;
                }
                bool onFlag = false;
                if (TerritoryTabView.Owners != null) foreach (var o in TerritoryTabView.Owners.Values) if (o.OwnerAccountId == ctx.AccountId && TerritoryFlags.GeneralsOf(o).Contains(comp.GeneralId)) onFlag = true;
                bool hired = comp.GeneralId == AvatarGeneral.HiredId || ctx.State.FindGeneral(comp.GeneralId) == null;
                var card = Ui.Rect(row, comp.GeneralId);
                Ui.Size(card, 262, 300).flexibleWidth = 0;
                var bg = Ui.Background(card, Palette.Card); bg.sprite = UiShapes.Rounded(16); bg.type = UnityEngine.UI.Image.Type.Sliced;
                if (comp.Commander) { var ol = card.gameObject.AddComponent<UnityEngine.UI.Outline>(); ol.effectColor = new Color(0.85f, 0.66f, 0.2f); ol.effectDistance = new Vector2(3f, -3f); }
                // 위: 초상 · 이름
                var pic = Ui.Rect(card, "Pic");
                pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0f, 1f); pic.sizeDelta = new Vector2(92f, 92f); pic.anchoredPosition = new Vector2(12f, -12f);
                new Portrait(pic, 92, true).Show(comp.GeneralId, ctx.GeneralName(comp.GeneralId), Palette.Ally);
                var nm = Ui.Label(card, (comp.Commander ? "★ " : "") + ctx.GeneralName(comp.GeneralId), 24, TextAnchor.UpperLeft);
                nm.fontStyle = FontStyle.Bold; nm.horizontalOverflow = HorizontalWrapMode.Overflow;
                nm.rectTransform.anchorMin = new Vector2(0f, 1f); nm.rectTransform.anchorMax = Vector2.one; nm.rectTransform.pivot = new Vector2(0f, 1f);
                nm.rectTransform.offsetMin = new Vector2(112f, -50f); nm.rectTransform.offsetMax = new Vector2(-8f, -16f);
                if (hired || onFlag)
                {
                    var tag = Ui.Label(card, hired ? ctx.T("ui.formation.hired") : ctx.T("ui.terr.busyShort"), 20, TextAnchor.UpperLeft, hired ? Palette.Ally : Palette.Bad);
                    tag.fontStyle = FontStyle.Bold;
                    tag.rectTransform.anchorMin = new Vector2(0f, 1f); tag.rectTransform.anchorMax = Vector2.one; tag.rectTransform.pivot = new Vector2(0f, 1f);
                    tag.rectTransform.offsetMin = new Vector2(112f, -84f); tag.rectTransform.offsetMax = new Vector2(-8f, -54f);
                }
                // 아래: 병종 그림 | 인원 · 진형
                if (troopType != null)
                {
                    var tp = Ui.TroopPicture(ctx, card, troopType, 120);
                    tp.anchorMin = tp.anchorMax = tp.pivot = new Vector2(0f, 0f); tp.sizeDelta = new Vector2(110f, 130f); tp.anchoredPosition = new Vector2(12f, 14f);
                }
                var info = Ui.Rect(card, "Info");
                info.anchorMin = new Vector2(0f, 0f); info.anchorMax = new Vector2(1f, 0f); info.pivot = new Vector2(0f, 0f);
                info.offsetMin = new Vector2(132f, 14f); info.offsetMax = new Vector2(-10f, 150f);
                Ui.Column(info, 4, 0).childAlignment = TextAnchor.MiddleLeft;
                var tr = Ui.Label(info, troops.ToString("N0"), 30, TextAnchor.MiddleLeft);
                tr.fontStyle = FontStyle.Bold; tr.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(tr, 40);
                if (troopType != null) Ui.Size(Ui.Label(info, FormationTabView.TroopName(ctx, troopType), 20, TextAnchor.MiddleLeft, Palette.TextDim), 28);
                var fr = Ui.Row(info, "Form", 44, 6);
                fr.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
                fr.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                ctx.Defs.Formations.TryGetValue(comp.Formation ?? "", out var fd);
                var ib = Ui.Rect(fr, "Icon"); Ui.Size(ib, 40, 40).flexibleWidth = 0;
                Ui.Fill(FormationIcon.Add(ib, fd?.Crowd ?? "line", Palette.Enemy, 38f, 3.5f));
                var fl = Ui.Label(fr, fd != null ? ctx.T(fd.NameKey) : comp.Formation ?? "", 20, TextAnchor.MiddleLeft, Palette.TextDim);
                fl.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
        }
    }

}
