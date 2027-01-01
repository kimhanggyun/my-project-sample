using System.Collections.Generic;
using Game.Economy;
using Game.Flow;
using Game.Services;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 장수 모집 (12 시안, generals.md 5장, R-51 · R-100 · R-213).
    /// 열린 모집마다 카드 (2026-12-01 사용자): 움직이는 배너 그림 · 이름 · [확률 보기] · 계열 고르기 (종합 · 무장 · 책사) · 천장 막대 · [무료 1회] [1회] [10회]. 엽전 모집 = 하루 횟수, 천장 없음.
    /// 결과는 전체 팝업 (<see cref="GachaReveal"/>, 2027-01-01 사용자: 새 페이지 말고 팝업 · 화려하게), 확률도 전체 팝업. 결과는 규칙(서버와 같은 시드)이 정하고 화면은 연출만.
    /// </summary>
    public sealed class GachaScreen : GameScreen
    {
        /// <summary>모집마다 고른 계열 (으뜸 모집 id → 모집 id). 앱을 켜 둔 동안 기억.</summary>
        private static readonly Dictionary<string, string> Line = new Dictionary<string, string>();

        private readonly string _ratesOf;

        /// <param name="ratesOf">캡처 투어: 그 모집의 확률 팝업을 연 채로.</param>
        public GachaScreen(string ratesOf = null) { _ratesOf = ratesOf; }

        private string Reason(string r) => r == GachaService.NoFree ? T("ui.gacha.noFree") : r == GachaService.Closed ? T("ui.gacha.closed")
            : r == GachaService.DailyLimit ? T("ui.gacha.dailyOver") : T("ui.gacha.notEnough");

        /// <summary>그 모집에서 지금 고른 계열의 모집.</summary>
        private Game.Data.Defs.GachaBannerDef Chosen(Game.Data.Defs.GachaBannerDef main) =>
            Line.TryGetValue(main.Id, out var id) && Ctx.Defs.Gacha.Banners.TryGetValue(id, out var b) ? b : main;

        private string LineName(Game.Data.Defs.GachaBannerDef b) => b.Group == null ? T("ui.gacha.lineAll") : T(b.NameKey);

        /// <summary>"장수 모집 (무장)" · "엽전 모집".</summary>
        private string FullName(Game.Data.Defs.GachaBannerDef b)
        {
            var main = b.Group == null ? b : Ctx.Defs.Gacha.Banners[b.Group];
            return Ctx.Gacha.LinesOf(main).Count > 1 ? T(main.NameKey) + " (" + LineName(b) + ")" : T(main.NameKey);
        }

        public override void Build()
        {
            long now = Ctx.Clock.UtcNow.ToUnixTimeSeconds();
            var open = Ctx.Gacha.OpenBanners(now); // 기간이 끝났거나 관리자가 끈 모집은 빠진다 (R-121 · R-122)
            var (header, body, footer) = Ui.PageLayout(Root, 0);
            Ui.NoTitle(header); // [모집] 탭 안이라 타이틀 없음
            footer.gameObject.SetActive(false); // 버튼은 카드 안에
            if (open.Count == 0) Ui.EmptyNote(body, T("ui.gacha.noneOpen")); // 탭 안에 안내 (다른 탭으로 보내지 않는다, 2026-11-29 사용자)
            foreach (var b in open) BannerCard(body, b, now);
            if (_ratesOf != null && Ctx.Defs.Gacha.Banners.TryGetValue(_ratesOf, out var rb)) RatesPopup(rb);
        }

        private static readonly Color Gold = new Color(0.86f, 0.66f, 0.18f);

        private void BannerCard(RectTransform body, Game.Data.Defs.GachaBannerDef main, long now)
        {
            var b = Chosen(main);
            bool limited = main.Limited, coin = b.Currency == ResourceIds.Gold;
            var card = Ui.Card(body, "Banner_" + b.Id, 14, 12);
            // 배너 그림 (움직임): 기본 = 먹 · 금빛, 기간 한정 = 남색 · 눈빛, 엽전 = 짙은 녹색
            Color back = coin ? new Color(0.07f, 0.16f, 0.12f) : limited ? new Color(0.09f, 0.13f, 0.24f) : new Color(0.13f, 0.11f, 0.09f);
            Color ray = coin ? new Color(0.62f, 0.90f, 0.66f, 0.09f) : limited ? new Color(0.70f, 0.85f, 1f, 0.10f) : new Color(1f, 0.82f, 0.40f, 0.10f);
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
            var name = Ui.Label(Ui.Place(Ui.Rect(art, "Name"), 24, 16, 640, 60), T(main.NameKey), 40, TextAnchor.MiddleLeft, Ui.OnAccent);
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
            var rates = Ui.Button(art, T("ui.gacha.ratesShort"), () => RatesPopup(b), 56, new Color(0, 0, 0, 0.45f), 24);
            var rrt = (RectTransform)rates.transform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1f, 1f);
            rrt.anchoredPosition = new Vector2(-18, -18);
            rrt.sizeDelta = new Vector2(180, 60);
            rates.GetComponentInChildren<Text>().color = Ui.OnAccent;

            // 계열 고르기 (R-213): 종합 · 무장 · 책사 — 값 · 확률 · 천장 · 무료는 같이 쓴다
            var lines = Ctx.Gacha.LinesOf(main);
            if (lines.Count > 1)
            {
                var items = new List<(string, string)>();
                foreach (var l in lines) items.Add((l.Id, LineName(l)));
                Ui.MinorTabs(card, items, b.Id, id => { Line[main.Id] = id; Ui.Clear(Root); Build(); });
            }

            // 천장 · 보장 (엽전 모집 = 오늘 남은 횟수)
            int left10 = GachaService.DrawsLeft(Ctx.Defs, Ctx.State, b, now);
            if (b.PityGrade != null)
            {
                Ctx.State.GachaPity.TryGetValue(b.CountKey, out int since);
                InfoRow(card, "★ " + T("ui.gacha.pityLeft", T("grade." + b.PityGrade), System.Math.Max(1, b.PityCount - since)), GradeLabel.ColorOf(b.PityGrade),
                    b.TenGuarantee == null ? "" : T("ui.gacha.tenEvery", T("grade." + b.TenGuarantee)));
                var gauge = Ui.Gauge(card, GradeLabel.ColorOf(b.PityGrade), 20);
                Ui.SetGauge(gauge, b.PityCount <= 0 ? 0f : Mathf.Clamp01((float)since / b.PityCount));
            }
            if (b.DailyLimit > 0) InfoRow(card, T("ui.gacha.dailyLeft"), Palette.Text, left10 + " / " + b.DailyLimit);

            // 버튼 줄: [무료 1회] [1회 · 값] [10회 · 값]
            var btns = Ui.Row(card, "Draw", 112, 12);
            long have = Ctx.Resource(b.Currency);
            if (b.FreeDaily > 0)
            {
                int left = GachaService.FreeLeft(Ctx.Defs, Ctx.State, b, now);
                var free = Ui.Button(btns, "", () => Free(b, now), 112, left > 0 ? new Color(0.20f, 0.42f, 0.25f) : Palette.ButtonDisabled, 26);
                Ui.Size(free, 112, -1, -1, 0.8f);
                TwoLines(free, T("ui.gacha.freeShort"), left > 0 ? T(AdFree(now) ? "ui.gacha.freeNoteNoAd" : "ui.gacha.freeAd") : T("ui.gacha.freeNext", Until(now)), left > 0);
                free.interactable = left > 0; // 색은 만들 때 (SetEnabled는 보조색으로 칠해 초록이 없어짐)
            }
            var one = CostButton(btns, T("ui.gacha.oneShort"), b.Currency, b.CostOne, false, have >= b.CostOne && left10 >= 1, have >= b.CostOne, () => Draw(b, 1));
            Ui.Size(one, 112, -1, -1, 1);
            var ten = CostButton(btns, T("ui.gacha.tenShort"), b.Currency, b.CostTen, true, have >= b.CostTen && left10 >= 10, have >= b.CostTen, () => Draw(b, 10));
            Ui.Size(ten, 112, -1, -1, 1.2f);
        }

        /// <summary>왼쪽 굵은 글 · 오른쪽 흐린 글 한 줄.</summary>
        private static RectTransform InfoRow(RectTransform card, string left, Color color, string right)
        {
            var row = Ui.Row(card, "Info", 44, 12);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.childForceExpandWidth = false; h.childAlignment = TextAnchor.MiddleLeft;
            var l = Ui.Label(row, left, 27, TextAnchor.MiddleLeft, color);
            l.fontStyle = FontStyle.Bold; l.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(l, 44, -1, -1, 1);
            var r = Ui.Label(row, right, 24, TextAnchor.MiddleRight, Palette.TextDim);
            r.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(r, 44);
            return row;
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
        private Button CostButton(RectTransform row, string label, string currency, long cost, bool primary, bool on, bool enough, System.Action go)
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
            if (primary) Ui.SetPrimaryEnabled(b, on); else Ui.SetEnabled(b, on);
            return b;
        }

        private void Draw(Game.Data.Defs.GachaBannerDef b, int count) => Ctx.DrawGacha(b.Id, count, Loading.Wrap<GachaResult>(r => Drawn(b, count, r)));

        /// <summary>
        /// 모집 결과가 온 뒤 (온라인이면 서버가 정한 결과를 기다림, 2026-12-06 검토 7-3). 서버에 닿지 않으면 확인 창 (모집은 되지 않았다),
        /// 서버가 받지 않았으면 되돌림 알림이 이미 떠 있다.
        /// </summary>
        private void Drawn(Game.Data.Defs.GachaBannerDef b, int count, GachaResult r)
        {
            if (r.Ok) { Home(); Reveal(b, count, r.Pulls, null); return; }
            if (r.Reason == GachaResult.Offline) Toast.Error(Ctx, T("ui.gacha.offline"));
            else if (r.Reason != GachaResult.Rejected) { Home(); Toast.Show(Reason(r.Reason), bad: true); }
        }

        /// <summary>모집 탭을 새로 그린다 (재화 · 천장이 바뀐 뒤). 떠 있던 팝업은 닫힌다.</summary>
        private void Home()
        {
            if (HostTab != null) App.ShowMain(HostTab); else App.Show(new GachaScreen());
        }

        /// <summary>결과 팝업. open = 이미 연 카드 (장수 상세에서 돌아왔을 때), null = 처음부터 연출.</summary>
        private void Reveal(Game.Data.Defs.GachaBannerDef b, int count, IReadOnlyList<GachaPull> pulls, bool[] open)
        {
            long cost = count == 10 ? b.CostTen : b.CostOne;
            GachaReveal.Show(App, new GachaReveal.Spec
            {
                Pulls = pulls, Open = open,
                AgainText = T("ui.gacha.again", count), Currency = b.Currency, AgainCost = cost,
                AgainOn = Ctx.Resource(b.Currency) >= cost && GachaService.DrawsLeft(Ctx.Defs, Ctx.State, b, Ctx.Clock.UtcNow.ToUnixTimeSeconds()) >= count,
                Again = () => Draw(b, count),
                Close = Home,
                Detail = (gid, now) => App.Show(new GeneralScreen(gid, () => { Home(); Reveal(b, count, pulls, now); })),
            });
        }

        /// <summary>
        /// 확률 팝업 (2026-12-01 사용자: 새 페이지 말고 팝업, "도넛보다 니 생각대로 화려하게" → 등급 사다리):
        /// 전설부터 아래로 — 등급 띠 · 큰 % · "약 N회에 1번" · 그 등급 장수 초상. 줄을 누르면 그 등급의 모든 장수 (<see cref="GradeList"/>). 줄은 차례로 미끄러져 들어온다.
        /// 화면 전체(위 자원 바 · 아래 탭까지)를 어둡게 덮는다 (2027-01-01 사용자). 아래 규칙: 10회 보장 · 천장 · 조각.
        /// </summary>
        private void RatesPopup(Game.Data.Defs.GachaBannerDef b)
        {
            var all = Ctx.Gacha.Rates(b.Id);
            var dim = Ui.Rect(App.CurrentRoot, "RatesDim");
            Ui.Fill(dim);
            var shade = GachaReveal.Bleed(Ui.Rect(dim, "Shade"));
            var di = Ui.Background(shade, new Color(0.06f, 0.05f, 0.04f, 0.68f));
            var db = shade.gameObject.AddComponent<Button>();
            db.targetGraphic = di; db.transition = Selectable.Transition.None;
            db.onClick.AddListener(() => Object.Destroy(dim.gameObject));
            dim.SetAsLastSibling();
            var box = Ui.Rect(dim, "Box");
            box.anchorMin = new Vector2(0f, 0.5f); box.anchorMax = new Vector2(1f, 0.5f);
            box.sizeDelta = new Vector2(-60f, 1560f);
            var bi = Ui.Background(box, Palette.Background); bi.sprite = UiArt.Frame(22f); bi.type = Image.Type.Sliced;
            box.gameObject.AddComponent<Button>().transition = Selectable.Transition.None;
            // 제목 · ✕
            var title = Ui.Label(Ui.Place(Ui.Rect(box, "Title"), 34, 22, 760, 64), T("ui.gacha.ratesPopup", FullName(b)), 40, TextAnchor.MiddleLeft);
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
                long raw = members[0].GradeRate.Raw; // 등급 확률은 데이터 값 그대로 (장수별 반올림 합이 49.98%로 보이던 것)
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
                var open = row.gameObject.AddComponent<Button>();
                open.targetGraphic = ri;
                open.onClick.AddListener(() => { Sfx.Play("click", 0.5f); GradeList(box, gr.Id, members); }); // 그 등급의 모든 장수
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
                var cnt = Ui.Label(Ui.Place(Ui.Rect(row, "Count"), 34, 76, 900, 34), T("ui.gacha.gradeCount", members.Count.ToString("N0"), Percent(raw, members.Count)), 22, TextAnchor.MiddleLeft, Palette.TextDim);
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
                foreach (var gph in row.GetComponentsInChildren<Graphic>()) if (gph != ri) gph.raycastTarget = false;
            }
            // 규칙
            var rules = Ui.Card(list, "Rules", 22, 10);
            fx.Rows.Add(rules.gameObject.AddComponent<CanvasGroup>());
            var said = new List<string>();
            if (b.TenGuarantee != null) said.Add(T("ui.gacha.tenEvery", T("grade." + b.TenGuarantee)));
            if (b.PityGrade != null) said.Add(T("ui.gacha.pityWithin", b.PityCount, T("grade." + b.PityGrade)));
            if (said.Count == 0) said.Add(T("ui.gacha.noGuarantee"));
            if (b.DailyLimit > 0) said.Add(T("ui.gacha.dailyMax", b.DailyLimit));
            Ui.Size(Ui.Label(rules, string.Join(" · ", said), 25, TextAnchor.MiddleLeft), 42);
            Ui.Size(Ui.Label(rules, T("ui.gacha.shardRule"), 23, TextAnchor.MiddleLeft, Palette.TextDim), 38);
        }

        /// <summary>한 등급의 모든 장수 (2027-01-01 사용자: "외 N명"은 누구인지 볼 수 없었음): 확률 창 위에 덮는 목록, ‹ · 뒤로 키로 등급 사다리로.</summary>
        private void GradeList(RectTransform box, string grade, List<GachaRate> members)
        {
            var color = GradeLabel.ColorOf(grade);
            var page = Ui.Fill(Ui.Rect(box, "RatesList"));
            var bi = Ui.Background(page, Palette.Background); bi.sprite = UiArt.Frame(22f); bi.type = Image.Type.Sliced;
            var head = Ui.Place(Ui.Rect(page, "Head"), 30, 24, 900, 72);
            var back = UiKit.BackButton(head, () => Object.Destroy(page.gameObject), 72);
            Ui.Place((RectTransform)back.transform, 0, 0, 72, 72);
            var t = Ui.Label(Ui.Place(Ui.Rect(head, "Title"), 92, 0, 800, 72), Ui.Colored(T("grade." + grade), color) + "  " + T("ui.generals.count", members.Count.ToString("N0")), 38);
            t.font = Ui.TitleFont; Ui.Fill(t.rectTransform);
            var area = Ui.Fill(Ui.Rect(page, "Area"));
            area.offsetMin = new Vector2(10f, 20f); area.offsetMax = new Vector2(-10f, -110f);
            var list = Ui.ScrollList(area, "Members", 0, 16);
            Ui.Fill((RectTransform)list.parent.parent);
            const int Cols = 6;
            LazyCards.Add(list, (members.Count + Cols - 1) / Cols, 10f, _ => 168f, (r, host) =>
            {
                for (int i = r * Cols; i < System.Math.Min(members.Count, (r + 1) * Cols); i++)
                {
                    string id = members[i].GeneralId;
                    var cell = Ui.Place(Ui.Rect(host, "G_" + id), (i % Cols) * 160, 0, 152, 168);
                    new Portrait(Ui.Place(Ui.Rect(cell, "Pic"), 16, 4, 120, 120), 120, true).Show(id, Ctx.GeneralName(id), color);
                    var nm = Ui.Label(Ui.Place(Ui.Rect(cell, "Name"), 0, 128, 152, 34), Ctx.GeneralName(id), 20, TextAnchor.MiddleCenter);
                    nm.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(nm.rectTransform);
                }
            });
        }

        private bool AdFree(long now) => Ctx.RewardedAd is OffRewardedAdService || Ctx.State.AdFreeForever || Ctx.State.AdFreeUntilUnixSeconds > now;

        /// <summary>무료 1회: 광고를 끝까지 보면 (광고가 꺼져 있거나 광고 제거면 바로) 모집 (R-100).</summary>
        private void Free(Game.Data.Defs.GachaBannerDef b, long now)
        {
            void Go() => Ctx.DrawGachaFree(b.Id, Loading.Wrap<GachaResult>(r => Drawn(b, 1, r)));
            if (AdFree(now)) { Go(); return; }
            if (!Ctx.RewardedAd.IsReady) { Toast.Show(T("ui.gacha.adNotReady"), bad: true); return; }
            Ctx.RewardedAd.Show("gacha.free", o =>
            {
                if (o == AdOutcome.Completed) Go();
                else Toast.Show(T("ui.gacha.adSkipped"), bad: true);
            });
        }

        /// <summary>다음 무료까지 (게임 날 = 한국 자정에 바뀜, economy.json dayStartUtcOffsetHours).</summary>
        private string Until(long now)
        {
            long s = GameDay.NextAt(Ctx.Defs, now) - now;
            return (s / 3600).ToString("00") + ":" + (s % 3600 / 60).ToString("00");
        }

        private int Rank(string generalId)
        {
            var gr = Ctx.Defs.Gacha.Grade(Ctx.Defs.Generals[generalId].Grade);
            return gr == null ? -1 : gr.Rank;
        }

        /// <summary>등급 확률(원본 정수, 1 = 0.0001)을 사람 수로 나눈 % 글자. 아주 작으면 넷째 자리까지 (0.01% ÷ 15명 = 0.0007).</summary>
        private static string Percent(long raw, int people = 1)
        {
            decimal p = raw / 100m / System.Math.Max(1, people);
            return p.ToString(p >= 0.01m ? "0.##" : "0.####");
        }
    }
}
