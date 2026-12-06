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
        /// 전력 판 (공통): 왼쪽 우리(파랑 큰 숫자) · 오른쪽 적. 적은 보이지 않는다 (2026-12-03 사용자 "상대방 정보 알 필요 없어 — 모르고 공격했다가 실패하는 게 이 게임의 핵심")
        /// → 적 자리는 큰 "?" · 가운데 회색 알약 "알 수 없음" · 비교 막대 없음. ⓘ = 전력 설명.
        /// </summary>
        public static void Power(GameContext ctx, Transform parent, long mine)
        {
            var card = Ui.Card(parent, "Power", 18, 10);
            Info(ctx, card, "ui.sortie.info.power");
            var vs = Ui.Rect(card, "Vs");
            Ui.Size(vs, 96);
            Side(vs, ctx.T("ui.sortie.us"), mine.ToString("N0"), Palette.Ally, false);
            Side(vs, ctx.T("ui.sortie.them"), "?", Palette.Enemy, true);
            var pill = Ui.Rect(vs, "Judge");
            pill.anchorMin = pill.anchorMax = new Vector2(0.5f, 0.5f); pill.sizeDelta = new Vector2(170f, 52f);
            var pb = Ui.Background(pill, new Color(0.36f, 0.33f, 0.30f)); pb.sprite = UiShapes.Rounded(26); pb.type = UnityEngine.UI.Image.Type.Sliced;
            var pt = Ui.Label(pill, ctx.T("ui.sortie.judge.unknown"), 24, TextAnchor.MiddleCenter, Ui.OnAccent);
            pt.fontStyle = FontStyle.Bold; Ui.Fill(pt.rectTransform);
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

        /// <summary>내 군단 카드 줄 (공통): 군단마다 <see cref="CorpsCard"/>. 용병 · 깃발 파견 꼬리표.</summary>
        public static void Army(GameContext ctx, Transform parent, SortiePlan plan)
        {
            if (plan.Compositions == null || plan.Compositions.Count == 0) return;
            var row = Ui.HScrollRow(parent, "Army", CardH, 12, 4);
            foreach (var comp in plan.Compositions)
            {
                bool onFlag = false;
                if (TerritoryTabView.Owners != null) foreach (var o in TerritoryTabView.Owners.Values) if (o.OwnerAccountId == ctx.AccountId && TerritoryFlags.GeneralsOf(o).Contains(comp.GeneralId)) onFlag = true;
                bool hired = comp.GeneralId == AvatarGeneral.HiredId || ctx.State.FindGeneral(comp.GeneralId) == null;
                CorpsCard(ctx, row, comp, uid => plan.Hired?.Units.Find(u => u.UnitId == uid)?.TroopType,
                    hired ? ctx.T("ui.formation.hired") : onFlag ? ctx.T("ui.terr.busyShort") : null, hired ? Palette.Ally : Palette.Bad);
            }
        }

        /// <summary>우리 부대 카드 높이 · 너비 (공통).</summary>
        public const float CardH = 262f, CardW = 300f;

        /// <summary>
        /// 우리 부대 카드 (공통, 2026-12-03 "우리 부대 카드가 있는데 이게 최선이냐" → 출진 · 내 깃발 판이 같은 카드): 장수 초상 · 이름(★ 총대장) · 꼬리표,
        /// 아래 병종 그림 | 인원 · 병종 · 진형 아이콘 + 이름. rightPad = 오른쪽 위 둥근 표(− 복귀) 자리.
        /// </summary>
        public static RectTransform CorpsCard(GameContext ctx, Transform row, Game.Campaign.Roster.CorpsComposition comp, System.Func<string, string> hiredTroopType = null, string tag = null, Color tagColor = default, float rightPad = 8f, string troopsText = null)
        {
            long troops = 0;
            string troopType = null;
            foreach (var p in comp.Picks)
            {
                troops += p.Troops;
                if (troopType == null) troopType = ctx.State.FindUnit(p.UnitId)?.TroopType ?? hiredTroopType?.Invoke(p.UnitId);
            }
            var card = Ui.Rect(row, comp.GeneralId);
            Ui.Size(card, CardH, CardW).flexibleWidth = 0;
            var bg = Ui.Background(card, Palette.Card); bg.sprite = UiShapes.Rounded(16); bg.type = UnityEngine.UI.Image.Type.Sliced;
            // 장수 + 부대 = 한 묶음 테두리 (2026-12-06 사용자: 같은 색 판 위에서는 장수와 부대가 위아래로 따로 있는 것처럼 보임)
            var edge = Ui.Fill(Ui.Rect(card, "Edge"));
            var ei = edge.gameObject.AddComponent<UnityEngine.UI.Image>();
            ei.sprite = UiKit.Ring(16, 3); ei.type = UnityEngine.UI.Image.Type.Sliced; ei.fillCenter = false; ei.raycastTarget = false;
            ei.color = new Color(Palette.Line.r, Palette.Line.g, Palette.Line.b, 0.28f);
            if (comp.Commander) { var ol = card.gameObject.AddComponent<UnityEngine.UI.Outline>(); ol.effectColor = new Color(0.85f, 0.66f, 0.2f); ol.effectDistance = new Vector2(3f, -3f); }
            // 위: 초상 · 이름 · 꼬리표
            var pic = Ui.Rect(card, "Pic");
            pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0f, 1f); pic.sizeDelta = new Vector2(92f, 92f); pic.anchoredPosition = new Vector2(12f, -12f);
            new Portrait(pic, 92, true).Show(comp.GeneralId, ctx.GeneralName(comp.GeneralId), Palette.Ally);
            var nm = Ui.Label(card, (comp.Commander ? "★ " : "") + ctx.GeneralName(comp.GeneralId), 24, TextAnchor.UpperLeft);
            nm.fontStyle = FontStyle.Bold; nm.horizontalOverflow = HorizontalWrapMode.Overflow; nm.raycastTarget = false;
            nm.rectTransform.anchorMin = new Vector2(0f, 1f); nm.rectTransform.anchorMax = Vector2.one; nm.rectTransform.pivot = new Vector2(0f, 1f);
            nm.rectTransform.offsetMin = new Vector2(112f, -50f); nm.rectTransform.offsetMax = new Vector2(-rightPad, -16f);
            var g = ctx.State.FindGeneral(comp.GeneralId);
            if (tag != null || g != null)
            {
                var sub = Ui.Label(card, tag != null ? Ui.Colored(tag, tagColor) : "Lv." + g.Level, 20, TextAnchor.UpperLeft, Palette.TextDim);
                sub.fontStyle = tag != null ? FontStyle.Bold : FontStyle.Normal; sub.raycastTarget = false;
                sub.rectTransform.anchorMin = new Vector2(0f, 1f); sub.rectTransform.anchorMax = Vector2.one; sub.rectTransform.pivot = new Vector2(0f, 1f);
                sub.rectTransform.offsetMin = new Vector2(112f, -84f); sub.rectTransform.offsetMax = new Vector2(-8f, -54f);
            }
            // 아래: 병종 그림 | 인원 · 병종 · 진형
            if (troopType != null)
            {
                var tp = Ui.TroopPicture(ctx, card, troopType, 120);
                tp.anchorMin = tp.anchorMax = tp.pivot = new Vector2(0f, 0f); tp.sizeDelta = new Vector2(110f, 130f); tp.anchoredPosition = new Vector2(12f, 14f);
            }
            var info = Ui.Rect(card, "Info");
            info.anchorMin = new Vector2(0f, 0f); info.anchorMax = new Vector2(1f, 0f); info.pivot = new Vector2(0f, 0f);
            info.offsetMin = new Vector2(132f, 14f); info.offsetMax = new Vector2(-10f, 150f);
            Ui.Column(info, 4, 0).childAlignment = TextAnchor.MiddleLeft;
            var tr = Ui.Label(info, troopsText ?? troops.ToString("N0"), 30, TextAnchor.MiddleLeft); // troopsText = 깃발 병력 (R-193)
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
            return card;
        }

        /// <summary>
        /// 깃발 전장 띠 (공통, 2026-12-03: 출진 화면 · 남의 깃발 판 · 내 깃발 판이 같은 띠): 어두운 둥근 판에 전장 맵을 깔고,
        /// 왼쪽 위 꼬리표 · 큰 제목 · 칩 줄. 돌려준 판에 <see cref="Band"/>(아래 어두운 띠)나 단추를 더 붙인다.
        /// </summary>
        public static RectTransform FlagBanner(GameContext ctx, Transform parent, string mapId, float height, string tag, Color tagColor, string title, IList<(string text, Color color)> chips)
        {
            var hero = Ui.Rect(parent, "Banner");
            Ui.Size(hero, height);
            var hbg = Ui.Background(hero, new Color(0.10f, 0.10f, 0.12f));
            hbg.sprite = UiShapes.Rounded(22); hbg.type = Image.Type.Sliced;
            hero.gameObject.AddComponent<RectMask2D>();
            if (mapId != null)
            {
                var art = FlagMaps.Thumb(ctx, hero, mapId, 100, 100);
                art.gameObject.GetComponent<LayoutElement>().ignoreLayout = true;
                Ui.Fill(art.rectTransform);
                art.color = new Color(0.6f, 0.6f, 0.6f, 1f);
                art.gameObject.AddComponent<CoverUv>(); // 늘리지 않고 가운데를 잘라 채움
            }
            var shade = Ui.Background(Ui.Fill(Ui.Rect(hero, "Shade")), new Color(0.05f, 0.05f, 0.08f, 0.55f));
            shade.raycastTarget = false;
            float y = -22f;
            if (tag != null)
            {
                var tg = Ui.Rect(hero, "Tag");
                var tt = Ui.Label(tg, tag, 22, TextAnchor.MiddleCenter, Luma(tagColor) > 0.55f ? new Color(0.18f, 0.12f, 0.04f) : Color.white);
                tt.fontStyle = FontStyle.Bold; tt.horizontalOverflow = HorizontalWrapMode.Overflow; tt.raycastTarget = false;
                tg.anchorMin = tg.anchorMax = tg.pivot = new Vector2(0f, 1f);
                tg.sizeDelta = new Vector2(tt.preferredWidth + 40f, 44f); tg.anchoredPosition = new Vector2(24f, y);
                var ti = Ui.Background(tg, tagColor); ti.sprite = UiShapes.Rounded(22); ti.type = Image.Type.Sliced; ti.raycastTarget = false;
                tt.transform.SetAsLastSibling(); Ui.Fill(tt.rectTransform);
                y -= 56f;
            }
            var t = Ui.Label(hero, title, 44, TextAnchor.UpperLeft, Color.white);
            t.font = Ui.TitleFont; t.fontStyle = FontStyle.Bold; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.raycastTarget = false;
            t.rectTransform.anchorMin = new Vector2(0f, 1f); t.rectTransform.anchorMax = Vector2.one; t.rectTransform.pivot = new Vector2(0f, 1f);
            t.rectTransform.offsetMin = new Vector2(26f, y - 60f); t.rectTransform.offsetMax = new Vector2(-26f, y);
            var sh = t.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0f, 0f, 0f, 0.7f); sh.effectDistance = new Vector2(3f, -3f);
            y -= 68f;
            if (chips != null && chips.Count > 0)
            {
                var row = Ui.Rect(hero, "Chips");
                row.anchorMin = new Vector2(0f, 1f); row.anchorMax = Vector2.one; row.pivot = new Vector2(0f, 1f);
                row.offsetMin = new Vector2(26f, y - 44f); row.offsetMax = new Vector2(-26f, y);
                var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                h.spacing = 10; h.childAlignment = TextAnchor.MiddleLeft; h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
                foreach (var (text, color) in chips)
                {
                    var c = Ui.Rect(row, "Chip");
                    var cl = Ui.Label(c, text, 20, TextAnchor.MiddleCenter, Color.white);
                    cl.fontStyle = FontStyle.Bold; cl.raycastTarget = false; cl.horizontalOverflow = HorizontalWrapMode.Overflow;
                    Ui.Size(c, 44, cl.preferredWidth + 30).flexibleWidth = 0;
                    var cb = Ui.Background(c, new Color(color.r, color.g, color.b, 0.92f)); cb.sprite = UiShapes.Rounded(22); cb.type = Image.Type.Sliced; cb.raycastTarget = false;
                    cl.transform.SetAsLastSibling(); Ui.Fill(cl.rectTransform);
                }
            }
            return hero;
        }

        /// <summary>띠 아래 어두운 줄 (높이 h): 안쪽 세로 칸을 돌려준다 (왼쪽 여백 26, 오른쪽 rightPad).</summary>
        public static RectTransform Band(RectTransform hero, float h, float rightPad = 26f)
        {
            var band = Ui.Rect(hero, "Band");
            band.anchorMin = new Vector2(0f, 0f); band.anchorMax = new Vector2(1f, 0f); band.pivot = new Vector2(0.5f, 0f);
            band.sizeDelta = new Vector2(0f, h); band.anchoredPosition = Vector2.zero;
            Ui.Background(band, new Color(0f, 0f, 0f, 0.5f)).raycastTarget = false;
            var col = Ui.Rect(band, "Col");
            Ui.Fill(col); col.offsetMin = new Vector2(26f, 10f); col.offsetMax = new Vector2(-rightPad, -10f);
            Ui.Column(col, 2, 0).childAlignment = TextAnchor.MiddleLeft;
            return col;
        }

        /// <summary>안개 띠 (공통): 큰 "?" + "수비 병력 · 배치는 알 수 없음" + "부딪혀 봐야 안다". 남의 깃발 판 · 출진 화면.</summary>
        public static void Fog(GameContext ctx, RectTransform hero, float h)
        {
            var col = Band(hero, h, 70f);
            var r = Ui.Row(col, "Fog", h - 20f, 16);
            r.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            r.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var q = Ui.Label(r, "?", 64, TextAnchor.MiddleCenter, new Color(1f, 0.45f, 0.38f));
            q.font = Ui.TitleFont; q.fontStyle = FontStyle.Bold; q.raycastTarget = false;
            Ui.Size(q, h - 20f, 54).flexibleWidth = 0;
            var tc = Ui.Rect(r, "Text");
            Ui.Size(tc, h - 20f, -1, -1, 1);
            Ui.Column(tc, 2, 0).childAlignment = TextAnchor.MiddleLeft;
            var a = Ui.Label(tc, ctx.T("ui.sortie.fog"), 28, TextAnchor.MiddleLeft, Color.white);
            a.fontStyle = FontStyle.Bold; a.horizontalOverflow = HorizontalWrapMode.Overflow; a.raycastTarget = false;
            Ui.Size(a, 38);
            var b = Ui.Label(tc, ctx.T("ui.sortie.fogSub"), 20, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.62f));
            b.horizontalOverflow = HorizontalWrapMode.Overflow; b.raycastTarget = false;
            Ui.Size(b, 28);
        }

        /// <summary>깃발전 이기는 법 칩 셋 (공통).</summary>
        public static List<(string, Color)> RuleChips(GameContext ctx) => new List<(string, Color)>
        {
            (ctx.T("ui.sortie.rule.capture"), new Color(0.22f, 0.45f, 0.26f)),
            (ctx.T("ui.sortie.rule.rout"), new Color(0.22f, 0.45f, 0.26f)),
            (ctx.T("ui.sortie.rule.hold"), new Color(0.55f, 0.18f, 0.15f)),
        };

        /// <summary>RawImage 그림을 판에 꽉 차게 (비율 유지, 넘치는 쪽을 가운데 기준으로 자름).</summary>
        private sealed class CoverUv : MonoBehaviour
        {
            private void Start() => Fit();
            private void OnRectTransformDimensionsChange() => Fit();
            private void Fit()
            {
                var raw = GetComponent<RawImage>();
                var rt = transform as RectTransform;
                if (raw == null || raw.texture == null || rt == null || rt.rect.width <= 0f || rt.rect.height <= 0f) return;
                float tex = (float)raw.texture.width / raw.texture.height, box = rt.rect.width / rt.rect.height;
                raw.uvRect = box > tex ? new Rect(0f, 0.5f - tex / box * 0.5f, 1f, tex / box) : new Rect(0.5f - box / tex * 0.5f, 0f, box / tex, 1f);
            }
        }

        private static float Luma(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;

        /// <summary>꼬리표 금색 (공통).</summary>
        public static readonly Color Gold = new Color(0.86f, 0.66f, 0.18f);
    }

}
