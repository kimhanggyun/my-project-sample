using System.Collections.Generic;
using Game.Flow;
using Game.Services;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 장수 모집 (12 시안, generals.md 5장, R-51 · R-100).
    /// 열린 배너마다 카드 (2026-12-01 사용자): 움직이는 배너 그림(빛살 · 떠오르는 대표 장수 · 빛 가루) · 이름 · [확률] · 보장 · 천장 막대 · [광고 무료] [1회 · 금괴] [10회 · 금괴].
    /// 결과는 카드 10장을 한 장씩 뒤집는다 (+ [모두 보기]). 확률은 팝업 (등급 사다리). 결과는 규칙(서버와 같은 시드)이 정하고 화면은 연출만.
    /// </summary>
    public sealed class GachaScreen : GameScreen
    {
        private enum Mode { Main, Result }

        private readonly string _bannerId;
        private readonly GachaResult _last;
        private readonly Mode _mode;
        private readonly bool[] _open;

        public GachaScreen(string bannerId = "standard", GachaResult last = null, bool showRates = false, bool[] open = null, string notice = null)
        {
            _bannerId = bannerId;
            _last = last;
            _mode = last != null && last.Ok ? Mode.Result : Mode.Main;
            _openRates = showRates; // 확률은 팝업 (2026-12-01 사용자)
            _open = open ?? (last != null ? new bool[last.Pulls.Count] : null);
            // 실패 · 안내는 공통 토스트 (2026-11-20: 위 글줄 대신). 까닭 문구는 화면이 붙은 뒤(Build)에 T로
            _pendingNotice = notice;
            _pendingReason = last != null && !last.Ok ? last.Reason : null;
        }

        private string _pendingNotice, _pendingReason;

        private string Reason(string r) => r == GachaService.NoFree ? T("ui.gacha.noFree") : r == GachaService.Closed ? T("ui.gacha.closed") : T("ui.gacha.notEnough");

        public override void Build()
        {
            var g = Ctx.Defs.Gacha;
            if (!g.Banners.TryGetValue(_bannerId, out var b)) { NoneOpen(); return; }
            // 기간 배너가 끝났거나 아직이면 열린 첫 배너로 (R-121)
            long now = Ctx.Clock.UtcNow.ToUnixTimeSeconds();
            if (!Ctx.Gacha.IsOpen(b, now)) // 기간이 끝났거나 관리자가 껐으면 (R-121 · R-122)
            {
                var open = Ctx.Gacha.OpenBanners(now);
                if (open.Count == 0) { NoneOpen(); return; } // 열린 배너가 없으면 탭 안에 안내 (예전엔 말없이 장수 탭으로 가 군대 탭과 같아 보였음, 2026-11-29 사용자)
                Replace(new GachaScreen(open[0].Id, null, false, null, T("ui.gacha.closed")));
                return;
            }
            var (header, body, footer) = Ui.PageLayout(Root, _mode == Mode.Main ? 0 : 170); // 본 화면은 버튼이 카드 안 (아래 고정 줄 없음)

            // 공통 타이틀: 모집 본 화면은 [모집] 탭 안이라 타이틀 없음(틀만), 확률 판 · 결과는 [‹] 제목 (보석은 위 막대 · 결과 버튼에 있어 뺌)
            if (_mode == Mode.Main) Ui.NoTitle(header);
            else Ui.TitleBar(header, T("ui.gacha.result"), Back);
            if (_pendingNotice != null || _pendingReason != null) { Toast.Show(_pendingNotice ?? Reason(_pendingReason), bad: true); _pendingNotice = _pendingReason = null; }

            if (_mode == Mode.Result) BuildResult(body, footer, b);
            else BuildMain(header, body, footer, b);
        }

        /// <summary>열린 모집이 하나도 없을 때: 모집 탭 안에 안내만 (다른 탭으로 보내지 않는다).</summary>
        private void NoneOpen()
        {
            var (header, body, _) = Ui.PageLayout(Root, 0);
            Ui.NoTitle(header);
            Ui.EmptyNote(body, T("ui.gacha.noneOpen"));
        }

        private void Back()
        {
            if (_mode == Mode.Main) App.ShowMain("gacha");
            else App.ShowMain("gacha");
        }

        // ---- 모집: 열린 배너마다 카드 (2026-12-01 사용자: 위 탭 대신 아래로 카드, 카드마다 확률 · 천장 · [광고 무료] [1회] [10회]) ----
        private void BuildMain(RectTransform header, RectTransform body, RectTransform footer, Game.Data.Defs.GachaBannerDef selected)
        {
            long now = Ctx.Clock.UtcNow.ToUnixTimeSeconds();
            footer.gameObject.SetActive(false); // 버튼은 카드 안에
            foreach (var b in Ctx.Gacha.OpenBanners(now)) BannerCard(body, b, now);
            if (_openRates) { _openRates = false; RatesPopup(selected); }
        }

        private static readonly Color Gold = new Color(0.86f, 0.66f, 0.18f);

        private void BannerCard(RectTransform body, Game.Data.Defs.GachaBannerDef b, long now)
        {
            bool limited = b.Limited;
            var card = Ui.Card(body, "Banner_" + b.Id, 14, 12);
            // 배너 그림 (움직임): 기본 = 먹 · 금빛, 기간 한정 = 남색 · 눈빛
            Color back = limited ? new Color(0.09f, 0.13f, 0.24f) : new Color(0.13f, 0.11f, 0.09f);
            Color ray = limited ? new Color(0.70f, 0.85f, 1f, 0.10f) : new Color(1f, 0.82f, 0.40f, 0.10f);
            Color spark = limited ? new Color(0.92f, 0.96f, 1f, 0f) : new Color(1f, 0.86f, 0.45f, 0f);
            const float H = 400f;
            var art = Ui.Rect(card, "Art");
            Ui.Size(art, H);
            var ab = Ui.Background(art, back); ab.sprite = UiShapes.Rounded(16); ab.type = Image.Type.Sliced;
            art.gameObject.AddComponent<RectMask2D>();
            var fx = art.gameObject.AddComponent<BannerFx>();
            fx.Height = H;
            // 빛살 (가운데에서 퍼짐, 천천히 돈다)
            var rays = Ui.Rect(art, "Rays");
            rays.anchorMin = rays.anchorMax = new Vector2(0.5f, 0.5f);
            rays.sizeDelta = new Vector2(10, 10);
            rays.anchoredPosition = new Vector2(0, -10);
            for (int i = 0; i < 14; i++)
            {
                var r = Ui.Rect(rays, "Ray");
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
                r.pivot = new Vector2(0.5f, 0f);
                r.sizeDelta = new Vector2(i % 2 == 0 ? 90 : 46, 900);
                r.localRotation = Quaternion.Euler(0, 0, i * (360f / 14));
                Ui.Background(r, ray).raycastTarget = false;
            }
            fx.Rays = rays;
            // 대표 장수: 가운데 가장 높은 등급 (후광 · 떠오름), 양옆 다음 등급
            var pool = new List<string>(b.Pool);
            pool.Sort((x, y) => Rank(y).CompareTo(Rank(x)));
            for (int k = 0; k < System.Math.Min(3, pool.Count); k++)
            {
                int slot = k == 0 ? 0 : k == 1 ? -1 : 1;
                string id = pool[k];
                float size = k == 0 ? 250 : 170;
                string grade = Ctx.Defs.Generals[id].Grade;
                var holder = Ui.Rect(art, "Face" + k);
                holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 0.5f);
                holder.sizeDelta = new Vector2(size, size);
                holder.anchoredPosition = new Vector2(slot * 300f, k == 0 ? 10f : -20f);
                if (k == 0)
                {
                    var glow = Ui.Rect(holder, "Glow");
                    glow.anchorMin = glow.anchorMax = new Vector2(0.5f, 0.5f);
                    glow.sizeDelta = new Vector2(size + 120, size + 120);
                    var gi = Ui.Background(glow, new Color(GradeLabel.ColorOf(grade).r, GradeLabel.ColorOf(grade).g, GradeLabel.ColorOf(grade).b, 0.4f));
                    gi.sprite = UiShapes.Circle; gi.raycastTarget = false;
                    fx.Glow = gi;
                    fx.Hero = holder;
                }
                var pic = Ui.Fill(Ui.Rect(holder, "Pic"));
                new Portrait(pic, size, true).Show(id, Ctx.GeneralName(id), GradeLabel.ColorOf(grade));
                var tag = Ui.Rect(holder, "Grade");
                tag.anchorMin = tag.anchorMax = new Vector2(0.5f, 0f);
                tag.pivot = new Vector2(0.5f, 1f);
                tag.anchoredPosition = new Vector2(0, 4);
                tag.sizeDelta = new Vector2(96, 38);
                var ti = Ui.Background(tag, GradeLabel.ColorOf(grade)); ti.sprite = UiShapes.Rounded(10); ti.type = Image.Type.Sliced;
                var tt = Ui.Label(tag, T("grade." + grade), 22, TextAnchor.MiddleCenter, Ui.OnAccent);
                tt.fontStyle = FontStyle.Bold;
                Ui.Fill(tt.rectTransform);
            }
            // 빛 가루
            var rnd = new System.Random((int)Game.Unity.Battle3D.GeneralLooks.Hash(b.Id, "bannerDust")); // string.GetHashCode는 실행 환경마다 다르다 — 같은 배너는 어디서나 같은 모양 (검토 4-10)
            for (int i = 0; i < 18; i++)
            {
                var sp = Ui.Rect(art, "Spark");
                sp.anchorMin = sp.anchorMax = new Vector2((float)rnd.NextDouble(), 1f);
                sp.pivot = new Vector2(0.5f, 0.5f);
                float sz = 6 + (float)rnd.NextDouble() * 8;
                sp.sizeDelta = new Vector2(sz, sz);
                var si = Ui.Background(sp, spark); si.sprite = UiShapes.Circle; si.raycastTarget = false;
                fx.Sparks.Add((sp, si, 0.08f + (float)rnd.NextDouble() * 0.12f, (float)rnd.NextDouble()));
            }
            // 위 왼쪽: 배너 이름 (+ 남은 날), 위 오른쪽: [확률 ⓘ]
            var name = Ui.Label(Ui.Place(Ui.Rect(art, "Name"), 24, 16, 640, 60), T(b.NameKey), 40, TextAnchor.MiddleLeft, Ui.OnAccent);
            name.font = Ui.TitleFont;
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Fill(name.rectTransform);
            int days = Ctx.Gacha.DaysLeftOf(b, now);
            if (days >= 0)
            {
                var dt = Ui.Place(Ui.Rect(art, "Days"), 26, 80, 170, 40);
                var di = Ui.Background(dt, Palette.Seal); di.sprite = UiShapes.Rounded(10); di.type = Image.Type.Sliced;
                var dl = Ui.Label(dt, T("ui.gacha.daysLeft", days), 22, TextAnchor.MiddleCenter, Ui.OnAccent);
                dl.fontStyle = FontStyle.Bold;
                Ui.Fill(dl.rectTransform);
            }
            var rates = Ui.Button(art, T("ui.gacha.ratesShort"), () => RatesPopup(b), 52, new Color(0, 0, 0, 0.45f), 24);
            var rrt = (RectTransform)rates.transform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1f, 1f);
            rrt.anchoredPosition = new Vector2(-18, -18);
            rrt.sizeDelta = new Vector2(150, 56);
            rates.GetComponentInChildren<Text>().color = Ui.OnAccent;
            var list = Ui.Button(art, T("ui.gacha.poolCount", b.Pool.Count), () => RatesPopup(b), 50, new Color(0, 0, 0, 0.45f), 22);
            var lrt = (RectTransform)list.transform;
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(1f, 0f); // 오른쪽 아래 (가운데 등급 꼬리표와 겹치던 것)
            lrt.anchoredPosition = new Vector2(-18, 14);
            lrt.sizeDelta = new Vector2(280, 50);
            list.GetComponentInChildren<Text>().color = Ui.OnAccent;

            // 보장 · 천장
            var pity = Ui.Row(card, "Pity", 64, 12);
            pity.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            pity.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            if (b.TenGuarantee != null) Ui.Size(Ui.Tag(pity, T("ui.gacha.guarantee", T("grade." + b.TenGuarantee)), GradeLabel.ColorOf(b.TenGuarantee), 22, 48), 48, 220).flexibleWidth = 0;
            if (b.PityGrade != null)
            {
                Ctx.State.GachaPity.TryGetValue(b.Id, out int since);
                var star = Ui.Label(pity, "★", 40, TextAnchor.MiddleCenter, GradeLabel.ColorOf(b.PityGrade));
                Ui.Size(star, 64, 50).flexibleWidth = 0;
                var gauge = Ui.Gauge(pity, GradeLabel.ColorOf(b.PityGrade), 22);
                Ui.Size(gauge.parent, 22, -1, -1, 1);
                Ui.SetGauge(gauge, b.PityCount <= 0 ? 0f : Mathf.Clamp01((float)since / b.PityCount));
                var pc = Ui.Label(pity, since + " / " + b.PityCount, 24, TextAnchor.MiddleRight);
                Ui.Size(pc, 64, 130).flexibleWidth = 0;
            }

            // 버튼 줄: [광고 무료] [1회 · 금괴 100] [10회 · 금괴 900]
            var btns = Ui.Row(card, "Draw", 112, 12);
            long have = Ctx.Resource(b.Currency);
            if (b.FreeDaily > 0)
            {
                int left = GachaService.FreeLeft(Ctx.Defs, Ctx.State, b, now);
                string bid = b.Id;
                var free = Ui.Button(btns, "", () => Free(bid, now), 112, left > 0 ? new Color(0.20f, 0.42f, 0.25f) : Palette.ButtonDisabled, 26);
                Ui.Size(free, 112, -1, -1, 0.8f);
                TwoLines(free, "▶ " + T("ui.gacha.freeShort"), left > 0 ? T(AdFree(now) ? "ui.gacha.freeNoteNoAd" : "ui.gacha.freeAd") : T("ui.gacha.freeNext", Until(now)), left > 0);
                free.interactable = left > 0; // 색은 만들 때 (SetEnabled는 보조색으로 칠해 초록이 없어짐)
            }
            var one = CostButton(btns, T("ui.gacha.oneShort"), b.Currency, b.CostOne, false, have >= b.CostOne, () => Draw(b.Id, 1));
            Ui.Size(one, 112, -1, -1, 1);
            var ten = CostButton(btns, T("ui.gacha.tenShort"), b.Currency, b.CostTen, true, have >= b.CostTen, () => Draw(b.Id, 10));
            Ui.Size(ten, 112, -1, -1, 1.2f);
        }

        /// <summary>두 줄 글자 버튼 (위 굵게 · 아래 작게).</summary>
        private static void TwoLines(Button b, string top, string sub, bool on)
        {
            var t = b.GetComponentInChildren<Text>();
            t.text = top + "\n" + Ui.Colored("<size=" + Mathf.RoundToInt(20 * UiStyle.FontScale) + ">" + sub + "</size>", on ? new Color(0.85f, 0.95f, 0.85f) : Palette.TextDim);
            t.color = on ? Ui.OnAccent : Palette.TextDim;
            t.fontStyle = FontStyle.Bold;
        }

        /// <summary>모집 버튼: 위 "1회" · 아래 [재화 아이콘] 값 (재화는 늘 아이콘, 2026-12-01 사용자).</summary>
        private Button CostButton(RectTransform row, string label, string currency, long cost, bool primary, bool enough, System.Action go)
        {
            var b = primary ? Ui.PrimaryButton(row, "", go, 112, 30) : Ui.Button(row, "", go, 112, Palette.Button, 28);
            var t = b.GetComponentInChildren<Text>();
            t.text = label;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.UpperCenter;
            t.rectTransform.offsetMax = new Vector2(t.rectTransform.offsetMax.x, -14);
            var cost2 = Icons.Value(Ctx, b.transform, currency, cost.ToString("N0"), 34, 28, enough ? (primary ? Ui.OnAccent : Palette.Text) : Palette.Bad);
            cost2.anchorMin = new Vector2(0f, 0f); cost2.anchorMax = new Vector2(1f, 0f); cost2.pivot = new Vector2(0.5f, 0f);
            cost2.anchoredPosition = new Vector2(0f, 12f);
            cost2.sizeDelta = new Vector2(0f, 40f);
            Icons.FitCenter(cost2);
            foreach (var g in cost2.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            if (primary) Ui.SetPrimaryEnabled(b, enough); else Ui.SetEnabled(b, enough);
            return b;
        }

        private void DrawButtons(RectTransform footer, Game.Data.Defs.GachaBannerDef b, bool againOnly)
        {
            long have = Ctx.Resource(b.Currency);
            var again = CostButton(footer, T("ui.gacha.againShort"), b.Currency, b.CostTen, true, have >= b.CostTen, () => Draw(b.Id, 10));
            Ui.Size(again, flexibleWidth: 1);
        }

        private void Draw(string bannerId, int count) => Ctx.DrawGacha(bannerId, count, Loading.Wrap<GachaResult>(r => Drawn(bannerId, r)));

        /// <summary>
        /// 모집 결과가 온 뒤 (온라인이면 서버가 정한 결과를 기다림, 2026-12-06 검토 7-3). 서버에 닿지 않으면 확인 창 (모집은 되지 않았다),
        /// 서버가 받지 않았으면 되돌림 알림이 이미 떠 있으니 화면만 다시.
        /// </summary>
        private void Drawn(string bannerId, GachaResult r)
        {
            if (r.Ok || (r.Reason != GachaResult.Offline && r.Reason != GachaResult.Rejected)) { Replace(new GachaScreen(bannerId, r)); return; }
            if (r.Reason == GachaResult.Offline) Toast.Error(Ctx, T("ui.gacha.offline"));
            Replace(new GachaScreen(bannerId));
        }

        private bool _openRates;

        /// <summary>
        /// 확률 팝업 (2026-12-01 사용자: 새 페이지 말고 팝업, "도넛보다 니 생각대로 화려하게" → 등급 사다리):
        /// 전설부터 위로 — 등급 띠 · 큰 % · "약 N회에 1번" · 그 등급 장수 초상과 개별 %. 전설 줄은 금빛 + 반짝임, 영웅은 보랏빛. 줄은 차례로 미끄러져 들어온다.
        /// 아래 규칙: 10회 보장 · 천장 막대 · 조각.
        /// </summary>
        private void RatesPopup(Game.Data.Defs.GachaBannerDef b)
        {
            var svc = new GachaService(Ctx.Defs);
            var all = svc.Rates(b.Id);
            var dim = Ui.Rect(Root, "RatesDim");
            dim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Fill(dim);
            var di = Ui.Background(dim, new Color(0.06f, 0.05f, 0.04f, 0.6f));
            var db = dim.gameObject.AddComponent<Button>();
            db.targetGraphic = di; db.transition = Selectable.Transition.None;
            db.onClick.AddListener(() => Object.Destroy(dim.gameObject));
            dim.SetAsLastSibling();
            var box = Ui.Rect(dim, "Box");
            box.anchorMin = new Vector2(0f, 0.5f); box.anchorMax = new Vector2(1f, 0.5f);
            box.sizeDelta = new Vector2(-60f, 1560f);
            var bi = Ui.Background(box, Palette.Background); bi.sprite = UiArt.Frame(22f); bi.type = Image.Type.Sliced;
            box.gameObject.AddComponent<Button>().transition = Selectable.Transition.None;
            // 제목 · ✕
            var title = Ui.Label(Ui.Place(Ui.Rect(box, "Title"), 34, 22, 760, 64), T("ui.gacha.ratesPopup", T(b.NameKey)), 40, TextAnchor.MiddleLeft);
            title.font = Ui.TitleFont;
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Fill(title.rectTransform);
            var x = Ui.Button(box, "✕", () => Object.Destroy(dim.gameObject), 64, new Color(0, 0, 0, 0), 40);
            x.GetComponentInChildren<Text>().color = Palette.Text;
            var xr = (RectTransform)x.transform;
            xr.anchorMin = xr.anchorMax = xr.pivot = new Vector2(1f, 1f);
            xr.anchoredPosition = new Vector2(-22f, -22f); xr.sizeDelta = new Vector2(72f, 72f);
            var area = Ui.Rect(box, "Area");
            area.anchorMin = Vector2.zero; area.anchorMax = Vector2.one;
            area.offsetMin = new Vector2(10f, 20f); area.offsetMax = new Vector2(-10f, -100f);
            var list = Ui.ScrollList(area, "Ladder", 14, 20);
            Ui.Fill((RectTransform)list.parent.parent);
            var fx = list.gameObject.AddComponent<RevealFx>();

            var grades = new List<Game.Data.Defs.GachaGradeDef>(Ctx.Defs.Gacha.Grades);
            grades.Sort((p, q) => q.Rank.CompareTo(p.Rank));
            foreach (var gr in grades)
            {
                var members = all.FindAll(r => r.Grade == gr.Id);
                if (members.Count == 0) continue;
                long raw = 0;
                foreach (var m in members) raw += m.Rate.Raw;
                if (gr.Rate.Raw > 0) raw = gr.Rate.Raw; // 등급 확률은 데이터 값 그대로 (장수별 반올림 합이 49.98%로 보이던 것)
                Color gc = GradeLabel.ColorOf(gr.Id);
                bool legend = gr.Id == "legend", hero = gr.Id == "hero";
                var row = Ui.Rect(list, "Grade_" + gr.Id);
                // 장수가 1000명이라 등급마다 앞 몇 명만 얼굴로 + "외 N명" (2026-12-03 사용자: 모집 디자인도 바뀌어야) — 줄 높이 고정
                const float RowH = 250f;
                Ui.Size(row, RowH);
                // 등급색을 옅게 깐 바탕 (전설 금빛 · 영웅 보랏빛 · 희귀 푸른빛 · 고급 초록빛, 일반은 카드색) — 2026-12-01 사용자
                Color bg = legend ? new Color(0.99f, 0.93f, 0.74f) : hero ? new Color(0.94f, 0.90f, 0.98f) : gr.Id == "common" ? Palette.Card : Color.Lerp(Palette.Card, gc, 0.12f);
                var ri = Ui.Background(row, bg); ri.sprite = UiShapes.Rounded(16); ri.type = Image.Type.Sliced;
                row.gameObject.AddComponent<RectMask2D>();
                fx.Rows.Add(row.gameObject.AddComponent<CanvasGroup>());
                var band = Ui.Place(Ui.Rect(row, "Band"), 0, 0, 14, RowH);
                Ui.Background(band, gc).raycastTarget = false;
                if (legend)
                {
                    var shine = Ui.Rect(row, "Shine");
                    shine.anchorMin = new Vector2(0f, 0f); shine.anchorMax = new Vector2(0f, 1f); shine.pivot = new Vector2(0.5f, 0.5f);
                    shine.sizeDelta = new Vector2(120f, 0f);
                    shine.localRotation = Quaternion.Euler(0, 0, -18f);
                    Ui.Background(shine, new Color(1f, 1f, 1f, 0.35f)).raycastTarget = false;
                    fx.Shines.Add((shine, 960f));
                }
                // 머리: [등급] 큰 % · 약 N회에 1번
                var tag = Ui.Place(Ui.Rect(row, "Tag"), 34, 22, 110, 46);
                var ti = Ui.Background(tag, gc); ti.sprite = UiShapes.Rounded(10); ti.type = Image.Type.Sliced;
                var tt = Ui.Label(tag, T("grade." + gr.Id), 24, TextAnchor.MiddleCenter, Ui.OnAccent);
                tt.fontStyle = FontStyle.Bold; Ui.Fill(tt.rectTransform);
                var pct = Ui.Label(Ui.Place(Ui.Rect(row, "Pct"), 160, 6, 300, 80), Percent(raw) + "%", legend ? 60 : 52, TextAnchor.MiddleLeft, legend ? new Color(0.62f, 0.44f, 0.08f) : gc);
                pct.fontStyle = FontStyle.Bold; pct.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(pct.rectTransform);
                long every = raw > 0 ? (long)System.Math.Round(10000.0 / raw) : 0;
                var one = Ui.Label(Ui.Place(Ui.Rect(row, "Every"), 160 + pct.preferredWidth + 20, 20, 420, 56), every > 0 ? T("ui.gacha.oneIn", every.ToString("N0")) : "", 26, TextAnchor.MiddleLeft, Palette.TextDim);
                one.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(one.rectTransform);
                // 장수 수 · 1명당 확률 (같은 등급 안에서는 모두 같음)
                var cnt = Ui.Label(Ui.Place(Ui.Rect(row, "Count"), 34, 76, 900, 34), T("ui.gacha.gradeCount", members.Count.ToString("N0"), Percent(members[0].Rate.Raw)), 22, TextAnchor.MiddleLeft, Palette.TextDim);
                cnt.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(cnt.rectTransform);
                // 얼굴: 앞 6명 + 외 N명
                const int Show = 6;
                for (int i = 0; i < System.Math.Min(Show, members.Count); i++)
                {
                    var m = members[i];
                    var cell = Ui.Place(Ui.Rect(row, "G_" + m.GeneralId), 34 + i * 126, 116, 116, 124);
                    var pic = Ui.Place(Ui.Rect(cell, "Pic"), 10, 0, 96, 96);
                    new Portrait(pic, 96, true).Show(m.GeneralId, Ctx.GeneralName(m.GeneralId), gc);
                    var nm = Ui.Label(Ui.Place(Ui.Rect(cell, "Name"), 0, 96, 116, 28), Ctx.GeneralName(m.GeneralId), 18, TextAnchor.MiddleCenter, Palette.TextDim);
                    nm.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(nm.rectTransform);
                }
                if (members.Count > Show)
                {
                    var more = Ui.Place(Ui.Rect(row, "More"), 34 + Show * 126, 140, 150, 56);
                    var mb = Ui.Background(more, new Color(gc.r, gc.g, gc.b, 0.18f)); mb.sprite = UiShapes.Rounded(28); mb.type = Image.Type.Sliced;
                    var ml = Ui.Label(more, T("ui.gacha.more", (members.Count - Show).ToString("N0")), 22, TextAnchor.MiddleCenter, gc);
                    ml.fontStyle = FontStyle.Bold; Ui.Fill(ml.rectTransform);
                }
            }
            // 규칙
            var rules = Ui.Card(list, "Rules", 22, 10);
            fx.Rows.Add(rules.gameObject.AddComponent<CanvasGroup>());
            if (b.TenGuarantee != null)
            {
                var gl = Ui.Row(rules, "Ten", 52, 12);
                gl.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                gl.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                Ui.Size(Ui.Tag(gl, T("ui.gacha.guarantee", T("grade." + b.TenGuarantee)), GradeLabel.ColorOf(b.TenGuarantee), 22, 46), 52, 220).flexibleWidth = 0;
                var gt = Ui.Label(gl, T("ui.gacha.tenRule", T("grade." + b.TenGuarantee)), 24, TextAnchor.MiddleLeft, Palette.TextDim);
                gt.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Size(gt, 52, -1, -1, 1);
            }
            if (b.PityGrade != null)
            {
                Ctx.State.GachaPity.TryGetValue(b.Id, out int since);
                Ui.GaugeRow(rules, "★ " + T("grade." + b.PityGrade), b.PityCount <= 0 ? 0f : Mathf.Clamp01((float)since / b.PityCount), Gold, since + " / " + b.PityCount, T("ui.gacha.pityRule", T("grade." + b.PityGrade), b.PityCount), barWidth: 480);
            }
            Ui.Size(Ui.Label(rules, T("ui.gacha.shardRule"), 22, TextAnchor.MiddleLeft, Palette.TextDim), 40);
        }

        private bool AdFree(long now) => Ctx.RewardedAd is OffRewardedAdService || Ctx.State.AdFreeForever || Ctx.State.AdFreeUntilUnixSeconds > now;

        /// <summary>무료 1회: 광고를 끝까지 보면 (광고가 꺼져 있거나 광고 제거면 바로) 모집 (R-100).</summary>
        private void Free(string bannerId, long now)
        {
            void Go() => Ctx.DrawGachaFree(bannerId, Loading.Wrap<GachaResult>(r => Drawn(bannerId, r)));
            if (AdFree(now)) { Go(); return; }
            if (!Ctx.RewardedAd.IsReady) { Replace(new GachaScreen(bannerId, notice: T("ui.gacha.adNotReady"))); return; }
            Ctx.RewardedAd.Show("gacha.free", o =>
            {
                if (o == AdOutcome.Completed) Go();
                else Replace(new GachaScreen(bannerId, notice: T("ui.gacha.adSkipped")));
            });
        }

        private static string Until(long now)
        {
            long s = PracticeService.SecondsPerDay - now % PracticeService.SecondsPerDay;
            return (s / 3600).ToString("00") + ":" + (s % 3600 / 60).ToString("00");
        }

        // ---- 결과: 한 장씩 뒤집기 ----
        private void BuildResult(RectTransform body, RectTransform footer, Game.Data.Defs.GachaBannerDef b)
        {
            var pulls = _last.Pulls;
            bool all = true;
            foreach (var o in _open) all &= o;
            for (int row = 0; row * 5 < pulls.Count; row++)
            {
                var line = Ui.Row(body, "Cards" + row, 400, 10);
                for (int i = row * 5; i < System.Math.Min(pulls.Count, row * 5 + 5); i++)
                {
                    var p = pulls[i];
                    int at = i;
                    var color = GradeLabel.ColorOf(p.Grade);
                    if (!_open[at])
                    {
                        var back = Ui.Button(line, "?", () => Flip(at), 400, new Color(0.18f, 0.17f, 0.16f), 72);
                        Ui.Size(back, 400, 180, -1, 1);
                        var outline = back.gameObject.AddComponent<Outline>();
                        outline.effectColor = color;
                        outline.effectDistance = new Vector2(6, -6);
                        continue;
                    }
                    var card = Ui.Card(line, "Card" + i, 8, 4);
                    Ui.Size(card, 400, 180, -1, 1);
                    card.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.UpperCenter;
                    var outl = card.gameObject.AddComponent<Outline>();
                    outl.effectColor = color;
                    outl.effectDistance = new Vector2(5, -5);
                    var pic = Ui.Rect(card, "Pic");
                    Ui.Size(pic, 170, 170);
                    new Portrait(pic, 170, true).Show(p.GeneralId, Ctx.GeneralName(p.GeneralId), color);
                    Ui.Label(card, Ctx.GeneralName(p.GeneralId), 24, TextAnchor.MiddleCenter);
                    Ui.Tag(card, T("grade." + p.Grade), color, 20, 36);
                    Ui.Label(card, p.Duplicate ? Ui.Colored(T("ui.gacha.shard"), Palette.TextDim) : Ui.Colored(T("ui.gacha.newTag"), Palette.Seal), 22, TextAnchor.MiddleCenter);
                    string gid = p.GeneralId;
                    var tap = card.gameObject.AddComponent<Button>();
                    tap.onClick.AddListener(() => App.Show(new GeneralScreen(gid)));
                }
            }
            if (!all)
            {
                Ui.Button(body, T("ui.gacha.revealAll"), () =>
                {
                    var open = new bool[_open.Length];
                    for (int i = 0; i < open.Length; i++) open[i] = true;
                    Replace(new GachaScreen(_bannerId, _last, false, open));
                }, 76, fontSize: 26);
            }
            else
            {
                int shards = 0, fresh = 0;
                var byGrade = new Dictionary<string, int>();
                foreach (var p in pulls)
                {
                    byGrade.TryGetValue(p.Grade, out var n);
                    byGrade[p.Grade] = n + 1;
                    if (p.Duplicate) shards++; else fresh++;
                }
                var parts = new List<string>();
                foreach (var gr in Ctx.Defs.Gacha.Grades)
                    if (byGrade.TryGetValue(gr.Id, out var n)) parts.Add(Ui.Colored(T("grade." + gr.Id), GradeLabel.ColorOf(gr.Id)) + " " + n);
                var sum = Ui.Card(body, "Summary", 16, 4);
                Ui.Label(sum, string.Join("  ", parts), 24);
                Ui.Label(sum, T("ui.gacha.summary", fresh, shards), 22, TextAnchor.MiddleLeft, Palette.TextDim);
            }
            Ui.Size(Ui.Button(footer, T("ui.common.ok"), () => App.ShowMain("gacha"), 150, fontSize: 30), width: 420);
            DrawButtons(footer, b, true);
        }

        private void Flip(int at)
        {
            var open = (bool[])_open.Clone();
            open[at] = true;
            Replace(new GachaScreen(_bannerId, _last, false, open));
        }

        private int Rank(string generalId)
        {
            var gr = Ctx.Defs.Gacha.Grade(Ctx.Defs.Generals[generalId].Grade);
            return gr == null ? -1 : gr.Rank;
        }

        /// <summary>원본 정수(1 = 0.0001) → "0.5" 같은 % 글자.</summary>
        private static string Percent(long raw) => (raw / 100m).ToString("0.##");
    }
}
