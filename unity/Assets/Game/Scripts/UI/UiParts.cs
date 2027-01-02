using System;
using System.Collections.Generic;
using Game.Unity.Boot;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>
    /// 디자인 시안의 공통 부품 (docs/design/mockups/공통부품.md). 화면은 이것을 놓기만 하고, 모양을 바꿀 때는 여기만 고친다.
    /// </summary>
    public static partial class Ui
    {
        /// <summary>주홍·짙은 판 위의 밝은 글자.</summary>
        public static readonly Color OnAccent = new Color(0.98f, 0.95f, 0.90f);

        // ---------------- 버튼 ----------------

        /// <summary>주요 버튼: 주홍 바탕 + 밝은 굵은 글자 (시작·동의하고 시작·출진).</summary>
        public static Button PrimaryButton(Transform parent, string text, Action onClick, float height = 150, int fontSize = FontBody + 4)
        {
            var b = Button(parent, text, onClick, height, Palette.ButtonActive, fontSize);
            var t = b.GetComponentInChildren<Text>();
            t.color = OnAccent;
            t.fontStyle = FontStyle.Bold;
            return UiKit.DressButton(b, "button.primary");
        }

        /// <summary>되돌리기 어려운 일의 버튼 (탈퇴 · 내보내기 · 삭제): 붉은 바탕 + 밝은 굵은 글자.</summary>
        public static Button DangerButton(Transform parent, string text, Action onClick, float height = ButtonHeight, int fontSize = FontBody)
        {
            var b = UiKit.DressButton(Button(parent, text, onClick, height, Palette.Button, fontSize), "button.secondary");
            if (b.targetGraphic != null) b.targetGraphic.color = Palette.Danger;
            var t = b.GetComponentInChildren<Text>();
            t.color = OnAccent;
            t.fontStyle = FontStyle.Bold;
            return b;
        }

        /// <summary>주요 버튼 켜기·끄기 (꺼짐 = 회색 바탕 + 흐린 글자).</summary>
        public static void SetPrimaryEnabled(Button b, bool on)
        {
            b.interactable = on;
            if (b.targetGraphic != null) b.targetGraphic.color = on ? UiKit.Spec(b.GetComponent<KitAnim>() != null ? "button.sortie" : "button.primary").Col("color", Palette.ButtonActive) : Palette.ButtonDisabled; // 출진 버튼은 자기 색
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.color = on ? OnAccent : Palette.TextDim;
            Fade(b, on);
        }

        /// <summary>보조 버튼: 한지색 바탕 + 먹 글자 (게스트로 시작·닫기·모집).</summary>
        public static Button SecondaryButton(Transform parent, string text, Action onClick, float height = ButtonHeight, int fontSize = FontBody) =>
            UiKit.DressButton(Button(parent, text, onClick, height, Palette.Button, fontSize), "button.secondary");

        /// <summary>되돌리기 어려운 쪽을 낮춰 보이는 버튼: 보조 버튼 바탕 + 버튼 모양 그대로의 붉은 테두리 · 붉은 굵은 글자 (전군 철수 · 저장 안 함).</summary>
        public static Button DangerOutlineButton(Transform parent, string text, Action onClick, float height = ButtonHeight, int fontSize = FontBody)
        {
            var b = SecondaryButton(parent, text, onClick, height, fontSize);
            UiKit.Outline(b, "button.secondary", 4, Palette.Danger);
            var t = b.GetComponentInChildren<Text>();
            t.color = Palette.Danger;
            t.fontStyle = FontStyle.Bold;
            return b;
        }

        /// <summary>출진 버튼 (역할 button.sortie: 말 달림 · 검 부딪침, ui-kit.md 4.2). 병력을 내보내는 버튼 — 공격 개시 · 깃발 꽂기 · 파견 (2027-01-02 사용자).</summary>
        public static Button SortieButton(Transform parent, string text, Action onClick, float height = 130, int fontSize = FontBody + 4) => UiKit.SortieButton(parent, text, onClick, height, fontSize);

        /// <summary>뒤로가기 버튼 (역할 button.back: ‹ · 활 · 둥근).</summary>
        public static Button BackButton(Transform parent, Action onBack, float size = TitleBackSize) => UiKit.BackButton(parent, onBack, size);

        /// <summary>아이콘 버튼 (상점 가방·설정 톱니). 그림 `Resources/Ui/icons/&lt;iconId&gt;`이 없으면 글자.</summary>
        public static Button IconButton(Transform parent, string iconId, string fallback, Action onClick, float width = 80, float height = 74)
        {
            var b = Button(parent, "", onClick, height, Palette.Button, 24);
            Size(b, height, width).flexibleWidth = 0;
            var pic = Resources.Load<Sprite>("Ui/icons/" + iconId);
            var label = b.GetComponentInChildren<Text>();
            UiKit.DressButton(b, "button.icon");
            var kitIcon = UiKit.TopIcon(iconId, out var tint); // 머리 kit: 어두운 바탕에서도 보이는 코드 아이콘
            if (kitIcon != null) pic = kitIcon;
            if (pic == null) { label.text = fallback; return b; }
            label.gameObject.SetActive(false);
            var icon = Rect(b.transform, "Icon");
            icon.anchorMin = new Vector2(0.5f, 0.5f);
            icon.anchorMax = new Vector2(0.5f, 0.5f);
            icon.sizeDelta = new Vector2(height - 18, height - 18);
            var img = Background(icon, kitIcon != null ? tint : Color.white);
            img.sprite = pic;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return b;
        }

        // ---------------- 글자 ----------------

        /// <summary>안내 문구: 작은 회색 가운데 (관련 버튼 바로 위·아래).</summary>
        public static Text Hint(Transform parent, string text, float height = 70) =>
            SizedLabel(parent, text, FontSmall, TextAnchor.MiddleCenter, Palette.TextDim, height);

        /// <summary>실패 문구: 작은 빨강 가운데 한 줄 (평소에는 빈 글자로 자리만).</summary>
        public static Text ErrorLine(Transform parent, string text, float height = 70) =>
            SizedLabel(parent, text ?? "", FontSmall, TextAnchor.MiddleCenter, Palette.Bad, height);

        /// <summary>구역 머리말: 굵은 회색 ("깬 스텝", "다음 스텝").</summary>
        public static Text SectionHeader(Transform parent, string text)
        {
            var t = SizedLabel(parent, text, 28, TextAnchor.LowerLeft, Palette.TextDim, 56);
            t.fontStyle = FontStyle.Bold;
            return t;
        }

        /// <summary>링크 글자 "보기 ›": 작은 회색, 오른쪽 정렬, 누를 수 있다.</summary>
        public static Text Link(Transform parent, string text, Action onClick, float width = 170, int fontSize = 28)
        {
            var t = Label(parent, text + " ›", fontSize, TextAnchor.MiddleRight, Palette.TextDim);
            Size(t, -1, width).flexibleWidth = 0;
            if (onClick != null)
            {
                t.raycastTarget = true;
                var b = t.gameObject.AddComponent<Button>();
                b.targetGraphic = t;
                b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onClick(); });
            }
            return t;
        }

        private static Text SizedLabel(Transform parent, string text, int size, TextAnchor align, Color color, float height)
        {
            var t = Label(parent, text, size, align, color);
            Size(t, height);
            return t;
        }

        /// <summary>남는 세로 공간을 차지하는 빈 칸 (세로 묶음 안에서).</summary>
        public static RectTransform Spacer(Transform parent, float height = 0, float flexible = 1)
        {
            var rt = Rect(parent, "Spacer");
            var le = Size(rt, height);
            if (flexible > 0) le.flexibleHeight = flexible;
            return rt;
        }

        /// <summary>좌우 여백을 둔 세로 묶음 (버튼을 화면 가장자리에서 띄울 때).</summary>
        public static RectTransform Inset(Transform parent, string name, int side, int spacing = 24)
        {
            var rt = Rect(parent, name);
            var g = Column(rt, spacing, 0);
            g.padding = new RectOffset(side, side, 0, 0);
            return rt;
        }

        // ---------------- 체크 상자 ----------------

        /// <summary>
        /// 체크 상자 줄: 상자 + 글자 (+ 오른쪽 링크). 줄 전체가 누르는 칸. 켜짐 = 주홍 바탕·흰 체크, 꺼짐 = 한지 바탕·먹 테두리.
        /// </summary>
        /// <summary>
        /// 켜기 · 끄기 스위치 (2026-11-29 사용자: 설정을 글 대신 아이콘 위주로): 둥근 막대 + 동그라미. 켜짐 = 초록 바탕 · 동그라미 오른쪽, 꺼짐 = 회색 · 왼쪽.
        /// </summary>
        public static Button Switch(Transform parent, bool on, Action onToggle, float width = 104, float height = 56)
        {
            var track = Rect(parent, "Switch");
            Size(track, height, width).flexibleWidth = 0;
            var bg = Background(track, on ? Palette.ButtonActive : Palette.Track);
            bg.sprite = UiShapes.Rounded(Mathf.RoundToInt(height / 2));
            bg.type = Image.Type.Sliced;
            var knob = Rect(track, "Knob");
            float k = height - 12;
            knob.anchorMin = knob.anchorMax = knob.pivot = new Vector2(on ? 1f : 0f, 0.5f);
            knob.sizeDelta = new Vector2(k, k);
            knob.anchoredPosition = new Vector2(on ? -6f : 6f, 0f);
            var ki = Background(knob, OnAccent);
            ki.sprite = UiShapes.Circle;
            ki.raycastTarget = false;
            var b = track.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.transition = Selectable.Transition.None;
            if (onToggle != null) b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onToggle(); });
            return b;
        }

        public static Button CheckRow(Transform parent, string text, bool on, Action onToggle, bool big = false, string link = null, Action onLink = null)
        {
            var row = Rect(parent, "CheckRow");
            Size(row, big ? 110 : 100);
            var hit = Background(row, new Color(0, 0, 0, 0));
            var btn = row.gameObject.AddComponent<Button>();
            btn.targetGraphic = hit;
            btn.transition = Selectable.Transition.None;
            if (onToggle != null) btn.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onToggle(); });
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 22;
            h.padding = new RectOffset(8, 8, 0, 0);
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;

            float box = big ? 60 : 48;
            var boxRt = Rect(row, "Box");
            Size(boxRt, box, box).flexibleWidth = 0;
            var boxImg = Background(boxRt, on ? Palette.ButtonActive : Palette.Card);
            boxImg.sprite = UiArt.Frame(8f);
            boxImg.type = Image.Type.Sliced;
            boxImg.raycastTarget = false;
            if (on)
            {
                var check = Label(boxRt, "✓", Mathf.RoundToInt(box * 0.8f), TextAnchor.MiddleCenter, OnAccent);
                check.fontStyle = FontStyle.Bold;
                Fill(check.rectTransform);
            }

            var label = Label(row, text, big ? 44 : 34, TextAnchor.MiddleLeft);
            if (big) label.fontStyle = FontStyle.Bold;
            Size(label, box, -1, -1, 1);
            if (link != null) Link(row, link, onLink);
            return btn;
        }

        /// <summary>옅은 가로 구분선.</summary>
        public static RectTransform Divider(Transform parent, float thickness = 2)
        {
            var rt = Rect(parent, "Divider");
            Size(rt, thickness);
            Background(rt, new Color(Palette.TextDim.r, Palette.TextDim.g, Palette.TextDim.b, 0.3f)).raycastTarget = false;
            return rt;
        }

        // ---------------- 첫 화면 머리 ----------------

        /// <summary>
        /// 첫 화면 머리 (타이틀·로그인): 위 대표 그림 자리(`Resources/Ui/title_art`, 없으면 비움) + 붓 획 위 제목.
        /// </summary>
        public static RectTransform TitleHeader(Transform parent, GameContext ctx, float artHeight = 700)
        {
            var head = Rect(parent, "TitleHeader");
            Column(head, 20, 0);
            var art = Rect(head, "Art");
            Size(art, Mathf.Max(0f, artHeight));
            var pic = Resources.Load<Sprite>("Ui/title_art");
            if (pic != null)
            {
                var img = Background(art, Color.white);
                img.sprite = pic;
                img.preserveAspect = true;
                img.raycastTarget = false;
            }
            var titleBox = Rect(head, "TitleBox");
            Size(titleBox, 230);
            var stroke = Rect(titleBox, "Brush");
            stroke.anchorMin = new Vector2(0.06f, 0.08f);
            stroke.anchorMax = new Vector2(0.94f, 0.92f);
            stroke.offsetMin = stroke.offsetMax = Vector2.zero;
            var strokeImg = Background(stroke, Palette.IsLight ? new Color(0.17f, 0.15f, 0.12f, 0.92f) : new Color(0.9f, 0.86f, 0.78f, 0.12f));
            strokeImg.sprite = UiArt.Brush;
            strokeImg.raycastTarget = false;
            var title = Label(titleBox, ctx.T("ui.title.name"), FontTitle + 8, TextAnchor.MiddleCenter, Palette.IsLight ? new Color(0.97f, 0.94f, 0.87f) : Palette.Text);
            Fill(title.rectTransform);
            return head;
        }

        // ---------------- 메인 틀 ----------------

        /// <summary>자원 칩: 둥근 칩 안에 아이콘 + 숫자 + 작은 주홍 원 [+].</summary>
        /// <summary>큰 수 줄여 쓰기: 9,999까지 그대로, 그 위 12.3K · 482K · 1.1M · 25M · 3.4B (내림, 소수 한 자리는 100 아래에서만).</summary>
        /// <param name="from">이 값부터 K · M (기본 1만: 위 재화 줄. 작은 버튼 비용은 1천부터 — 2026-12-01 사용자 "5,000 → 5K").</param>
        public static string Compact(long v, long from = 10_000)
        {
            if (v < 0) return "-" + Compact(-v, from);
            if (v < System.Math.Max(1000, from)) return v.ToString("N0");
            string[] units = { "K", "M", "B", "T" };
            double x = v;
            int u = -1;
            while (x >= 1000 && u < units.Length - 1) { x /= 1000; u++; }
            double shown = x < 100 ? System.Math.Floor(x * 10) / 10 : System.Math.Floor(x);
            return shown.ToString(x < 100 ? "0.#" : "0") + units[u];
        }

        public static RectTransform ResourceChip(GameContext ctx, Transform parent, string id, long value, Action onPlus, float height = 66, float width = 190)
        {
            // 크기 고정 (2026-11-27 사용자: 숫자 길이로 늘었다 줄었다 하지 않게) · [+] 없이 칩 전체를 누르면 상점
            var chip = Rect(parent, "Chip_" + id);
            var le = Size(chip, height, width);
            le.minWidth = width;
            le.flexibleWidth = 0;
            var bg = Background(chip, UiKit.Spec("head.top").Col("chipColor", Palette.Card));
            bg.sprite = UiShapes.Rounded(Mathf.RoundToInt(height / 2));
            bg.type = Image.Type.Sliced;
            var tapChip = chip.gameObject.AddComponent<Button>();
            tapChip.targetGraphic = bg;
            if (onPlus != null) tapChip.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onPlus(); });
            var h = chip.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 8;
            h.padding = new RectOffset(8, 10, 7, 7);
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            Icons.Make(ctx, chip, id, height - 14);
            var num = Label(chip, Compact(value), 28, TextAnchor.MiddleLeft); // 482K · 1.1M (누르면 정확한 수)
            num.horizontalOverflow = HorizontalWrapMode.Wrap;
            num.resizeTextForBestFit = true; // 칸이 고정이라 아주 긴 수는 글자를 줄임
            num.resizeTextMinSize = 18;
            num.resizeTextMaxSize = 28;
            num.raycastTarget = false;
            Size(num, height - 14, -1, -1, 1);
            return chip;
        }

        /// <summary>띠 배너 광고 자리 (자원 바 아래). 광고가 꺼졌거나 광고 제거 상품이면 높이 0.</summary>
        public static RectTransform BannerSlot(Transform parent, GameContext ctx)
        {
            var rt = Rect(parent, "BannerSlot");
            float h = ctx.BannerAd != null ? ctx.BannerAd.HeightPixels : 0f;
            if (Game.Flow.PurchaseService.AdFree(ctx.State, ctx.Clock.UtcNow.ToUnixTimeSeconds())) h = 0f;
            var le = Size(rt);
            le.minHeight = le.preferredHeight = h;
            le.flexibleHeight = 0;
            if (h <= 0f) rt.gameObject.SetActive(false);
            return rt;
        }

        // ---------------- 카드·줄 ----------------

        /// <summary>
        /// 강조 카드: 색 테두리(5px) + 왼쪽 위 색 꼬리표 + 내용 세로 묶음 (돌려주는 것에 내용을 넣는다). 다음 도전 = 주홍, 구출 = 빨강.
        /// </summary>
        public static RectTransform FeatureCard(Transform parent, string tag, Color accent, int padding = 34, int spacing = 14)
        {
            var card = Rect(parent, "FeatureCard");
            var border = Background(card, accent);
            border.sprite = UiShapes.Rounded(18);
            border.type = Image.Type.Sliced;
            var inner = Rect(card, "Inner");
            inner.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Fill(inner);
            inner.offsetMin = new Vector2(5, 5);
            inner.offsetMax = new Vector2(-5, -5);
            var innerImg = Background(inner, Palette.Card);
            innerImg.sprite = UiShapes.Rounded(14);
            innerImg.type = Image.Type.Sliced;
            innerImg.raycastTarget = false;
            Column(card, spacing, padding);
            if (!string.IsNullOrEmpty(tag)) Tag(card, tag, accent);
            return card;
        }

        /// <summary>색 바탕 + 흰 글자 꼬리표 (글 길이만큼). 세로 묶음 안이면 왼쪽에 붙는다.</summary>
        public static RectTransform Tag(Transform parent, string text, Color color, int fontSize = 26, float height = 48)
        {
            var line = Rect(parent, "TagLine");
            Size(line, height).flexibleHeight = 0; // 안의 레이아웃이 세로로 늘어나겠다고 알려 묶음에서 키가 커지던 것 (캡처 2026-11-15)
            var lh = line.gameObject.AddComponent<HorizontalLayoutGroup>();
            lh.childControlWidth = lh.childControlHeight = true;
            lh.childForceExpandWidth = false;
            lh.childForceExpandHeight = false; // 줄이 늘어나도 꼬리표는 제 높이로 가운데에 (캡처 2026-11-15)
            lh.childAlignment = TextAnchor.MiddleLeft;
            var tag = Rect(line, "Tag");
            Size(tag, height).flexibleHeight = 0; // 안쪽 레이아웃이 늘어나겠다고 알려도 제 높이
            var img = Background(tag, color);
            img.sprite = UiShapes.Rounded(10);
            img.type = Image.Type.Sliced;
            img.raycastTarget = false;
            var th = tag.gameObject.AddComponent<HorizontalLayoutGroup>();
            th.padding = new RectOffset(18, 18, 4, 4);
            th.childControlWidth = th.childControlHeight = true;
            th.childForceExpandWidth = false; // 펼치면 꼬리표가 줄 전체로 늘어난다
            var t = Label(tag, text, fontSize, TextAnchor.MiddleCenter, OnAccent);
            t.fontStyle = FontStyle.Bold;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return line;
        }

        /// <summary>
        /// 목록 줄: 왼쪽 상태 기호("@아이콘id"이면 그림, 기호 색으로 물듦) + 이름 + 오른쪽 링크·안내. dim이면 흐린 바탕·흐린 글자 (잠김).
        /// </summary>
        public static Button ListRow(Transform parent, string mark, Color markColor, string name, string right, Action onClick, bool dim = false, float height = 90)
        {
            var row = Rect(parent, "ListRow");
            Size(row, height);
            var bg = Background(row, dim ? new Color(Palette.Card.r, Palette.Card.g, Palette.Card.b, 0.45f) : Palette.Card);
            Round(bg);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 16;
            h.padding = new RectOffset(26, 26, 0, 0);
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            var pic = mark != null && mark.StartsWith("@") ? Resources.Load<Sprite>("Ui/icons/" + mark.Substring(1)) : null;
            if (pic != null)
            {
                var holder = Rect(row, "Mark");
                Size(holder, height, 44).flexibleWidth = 0;
                var icon = Rect(holder, "Icon");
                icon.anchorMin = icon.anchorMax = new Vector2(0.5f, 0.5f);
                icon.sizeDelta = new Vector2(38, 38);
                var img = Background(icon, markColor);
                img.sprite = pic;
                img.preserveAspect = true;
                img.raycastTarget = false;
            }
            else
            {
                var m = Label(row, mark != null && mark.StartsWith("@") ? "-" : mark, 34, TextAnchor.MiddleCenter, markColor);
                m.fontStyle = FontStyle.Bold;
                Size(m, height, 44).flexibleWidth = 0;
            }
            var n = Label(row, name, 34, TextAnchor.MiddleLeft, dim ? Palette.TextDim : Palette.Text);
            Size(n, height, -1, -1, 1);
            if (!string.IsNullOrEmpty(right))
            {
                var r = Label(row, right, dim ? 24 : 28, TextAnchor.MiddleRight, Palette.TextDim);
                r.horizontalOverflow = HorizontalWrapMode.Overflow;
                Size(r, height, 300).flexibleWidth = 0;
            }
            var b = row.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            if (onClick != null) b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onClick(); });
            else b.interactable = false;
            return b;
        }

        /// <summary>머리 줄: 큰 제목 + 회색 부제 (왼쪽) + 오른쪽 작은 버튼 자리 (돌려주는 것에 버튼을 넣는다).</summary>
        public static RectTransform HeaderRow(Transform parent, string title, string sub, float height = 100)
        {
            var row = Rect(parent, "HeaderRow");
            Size(row, height);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 14;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            var t = Label(row, title, FontTitle, TextAnchor.MiddleLeft);
            t.font = TitleFont;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Size(t, height).flexibleWidth = 0;
            UiKit.DressTitle(t); // 머리 꾸밈 (ui-kit.md 4.8)
            if (!string.IsNullOrEmpty(sub))
            {
                var s = Label(row, sub, FontSmall, TextAnchor.MiddleLeft, Palette.TextDim);
                s.horizontalOverflow = HorizontalWrapMode.Overflow;
                Size(s, height).flexibleWidth = 0;
            }
            var gap = Rect(row, "Gap");
            Size(gap, height, -1, -1, 1);
            return row;
        }

        // ---------------- 작은 ⓘ · 말풍선 · 고르는 메뉴 ----------------

        /// <summary>왼쪽 위 기준으로 자리·크기를 정한다 (레이아웃 밖에서 그리는 카드 안).</summary>
        public static RectTransform Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// <summary>작은 ⓘ (지름 46, 한지 바탕·회색 테두리·회색 "i"). 페이지 도움말 ⓘ(주홍 원 66)와 구별. 카드 누름과 따로 눌린다.</summary>
        public static Button SmallInfo(Transform parent, Action<RectTransform> onClick, float size = 46)
        {
            var rt = Rect(parent, "SmallInfo");
            Size(rt, size, size).flexibleWidth = 0;
            var ring = Background(rt, Palette.TextDim);
            ring.sprite = UiShapes.Circle;
            var face = Rect(rt, "Face");
            Fill(face);
            face.offsetMin = new Vector2(2.5f, 2.5f);
            face.offsetMax = new Vector2(-2.5f, -2.5f);
            var faceImg = Background(face, Palette.Card);
            faceImg.sprite = UiShapes.Circle;
            faceImg.raycastTarget = false;
            var t = Label(rt, "i", Mathf.RoundToInt(size * 0.62f), TextAnchor.MiddleCenter, Palette.TextDim);
            t.font = TitleFont;
            t.fontStyle = FontStyle.Bold;
            Fill(t.rectTransform);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = ring;
            if (onClick != null) b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onClick(rt); });
            return b;
        }

        /// <summary>
        /// 화면 위에 뜨는 판 하나를 연다: 화면 전체를 덮는 투명 막(누르면 닫힘) 위, 기준 칸 바로 아래(공간 없으면 위)에 판.
        /// 돌려주는 판에 내용을 넣는다. overlayRoot = 화면(탭) 전체 영역.
        /// </summary>
        public static RectTransform Popover(RectTransform overlayRoot, RectTransform anchor, float width, float height, Color back, bool tail = true)
        {
            var blocker = Rect(overlayRoot, "Popover");
            blocker.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Fill(blocker);
            var hit = Background(blocker, new Color(0, 0, 0, 0));
            var close = blocker.gameObject.AddComponent<Button>();
            close.targetGraphic = hit;
            close.transition = Selectable.Transition.None;
            close.onClick.AddListener(() => UnityEngine.Object.Destroy(blocker.gameObject));
            blocker.SetAsLastSibling();

            var r = blocker.rect;
            Vector2 below = blocker.InverseTransformPoint(anchor.TransformPoint(new Vector3(anchor.rect.center.x, anchor.rect.yMin)));
            Vector2 above = blocker.InverseTransformPoint(anchor.TransformPoint(new Vector3(anchor.rect.center.x, anchor.rect.yMax)));
            const float gap = 18f, margin = 16f;
            bool down = below.y - gap - height >= r.yMin + margin;
            float x = Mathf.Clamp(below.x, r.xMin + margin + width / 2, r.xMax - margin - width / 2);

            var panel = Rect(blocker, "Panel");
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, down ? 1f : 0f);
            panel.sizeDelta = new Vector2(width, height);
            // blocker 기준점은 가운데: 로컬 좌표 = anchoredPosition (기준점이 rect 가운데일 때)
            Vector2 centerOffset = r.center;
            // 위 · 아래 어느 쪽도 다 안 들어가면 화면 안으로 밀어 넣음 (2026-12-06 맵 바꾸기 목록이 화면 위로 잘렸음)
            float y = down ? Mathf.Max(below.y - gap, r.yMin + margin + height) : Mathf.Min(above.y + gap, r.yMax - margin - height);
            if (down) y = Mathf.Min(y, r.yMax - margin);
            panel.anchoredPosition = new Vector2(x, y) - centerOffset;
            var img = Background(panel, back);
            img.sprite = UiShapes.Rounded(16);
            img.type = Image.Type.Sliced;
            if (tail)
            {
                var t = Rect(blocker, "Tail");
                t.anchorMin = t.anchorMax = new Vector2(0.5f, 0.5f);
                t.sizeDelta = new Vector2(26, 26);
                t.localRotation = Quaternion.Euler(0, 0, 45);
                t.anchoredPosition = new Vector2(below.x, down ? below.y - gap : above.y + gap) - centerOffset;
                Background(t, back).raycastTarget = false;
                t.SetSiblingIndex(panel.GetSiblingIndex());
            }
            return panel;
        }

        /// <summary>설명 말풍선: 짙은 판에 글 몇 줄 (작은 ⓘ를 누르면). 바깥 누름 · 다시 누름이면 닫힘.</summary>
        public static RectTransform TextTip(RectTransform overlayRoot, RectTransform anchor, string text, float width = 680)
        {
            const float pad = 24f, lineH = 40f;
            int perLine = Mathf.Max(8, Mathf.FloorToInt((width - pad * 2) / 27f)); // 한 줄에 들어가는 글자 어림 (글자 크기 26)
            int lines = 0;
            foreach (var part in (text ?? "").Split('\n')) lines += Mathf.Max(1, Mathf.CeilToInt(part.Length / (float)perLine));
            var panel = Popover(overlayRoot, anchor, width, lines * lineH + pad * 2, new Color(0.23f, 0.2f, 0.16f, 0.96f));
            var t = Label(panel, text, 26, TextAnchor.UpperLeft, Palette.PromptText);
            t.raycastTarget = false;
            Fill(t.rectTransform);
            t.rectTransform.offsetMin = new Vector2(pad, pad);
            t.rectTransform.offsetMax = new Vector2(-pad, -pad);
            return panel;
        }

        /// <summary>능력치 말풍선: 짙은 판에 줄마다 아이콘 + 이름 + 숫자(굵게). 바깥 누름·다시 누름이면 닫힘.</summary>
        public static RectTransform StatTip(GameContext ctx, RectTransform overlayRoot, RectTransform anchor, params (string iconId, string name, string value)[] lines)
        {
            const float lineH = 64f, pad = 22f;
            var panel = Popover(overlayRoot, anchor, 620, lines.Length * lineH + pad * 2, new Color(0.23f, 0.2f, 0.16f, 0.96f));
            var v = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(30, 30, (int)pad, (int)pad);
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandHeight = false;
            foreach (var (iconId, name, value) in lines)
            {
                var row = Row(panel, "Line", lineH, 18);
                var h = row.GetComponent<HorizontalLayoutGroup>();
                h.childForceExpandWidth = false;
                h.childAlignment = TextAnchor.MiddleLeft;
                if (!string.IsNullOrEmpty(iconId)) Icons.Make(ctx, row, iconId, 46);
                var n = Label(row, name, 32, TextAnchor.MiddleLeft, Palette.PromptText);
                Size(n, lineH, -1, -1, 1);
                var val = Label(row, value, 34, TextAnchor.MiddleRight, Palette.PromptText);
                val.fontStyle = FontStyle.Bold;
                Size(val, lineH, 120).flexibleWidth = 0;
            }
            return panel;
        }

        /// <summary>
        /// 비용 버튼 (역할 button.cost): [이름 · 재화 아이콘 값] 한 줄 (재화는 늘 아이콘, 2026-12-01 사용자). 모자라면 값이 빨강.
        /// </summary>
        public static Button CostButton(GameContext ctx, Transform parent, string label, string resourceId, long amount, Action onClick, float height = 80, Color? color = null, int fontSize = 26)
        {
            var b = Button(parent, "", onClick, height, color ?? Palette.Button, fontSize);
            b.GetComponentInChildren<Text>().text = "";
            var row = Rect(b.transform, "Cost");
            Fill(row);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 8; h.childAlignment = TextAnchor.MiddleCenter;
            Icons.FitCenter(row);
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            bool light = color.HasValue && UiArt.Luma(color.Value) < 0.45f;
            if (!string.IsNullOrEmpty(label))
            {
                var l = Label(row, label, fontSize, TextAnchor.MiddleCenter, light ? OnAccent : Palette.Text);
                l.fontStyle = FontStyle.Bold;
                l.horizontalOverflow = HorizontalWrapMode.Overflow;
                Size(l, height, l.preferredWidth + 2).flexibleWidth = 0;
            }
            bool enough = ctx == null || ctx.Resource(resourceId) >= amount;
            Icons.Value(ctx, row, resourceId, amount.ToString("N0"), fontSize + 8, fontSize, enough ? (light ? OnAccent : Palette.Text) : Palette.Bad);
            foreach (var g in row.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            return b;
        }

        public static RectTransform PickMenu(RectTransform overlayRoot, RectTransform anchor, float width, params (string label, string right, bool enabled, Action pick)[] items)
        {
            const float lineH = 90f;
            var panel = Popover(overlayRoot, anchor, width, items.Length * lineH + 16, Palette.Card, tail: false);
            var frame = panel.GetComponent<Image>();
            frame.sprite = UiArt.Frame(14f);
            var v = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(8, 8, 8, 8);
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandHeight = false;
            var blocker = (RectTransform)panel.parent;
            foreach (var it in items)
            {
                var item = it;
                var b = Button(panel, "", () => { UnityEngine.Object.Destroy(blocker.gameObject); item.pick?.Invoke(); }, lineH, Palette.Card, 32);
                var label = b.GetComponentInChildren<Text>();
                label.alignment = TextAnchor.MiddleLeft;
                label.text = item.label;
                label.rectTransform.offsetMin = new Vector2(24, 4);
                if (!string.IsNullOrEmpty(item.right) && item.right.StartsWith("@") && item.right.IndexOf(':') > 1)
                {
                    // 재화 아이콘 + 값 (ResTag)
                    int c = item.right.IndexOf(':');
                    var iv = Icons.Value(null, b.transform, item.right.Substring(1, c - 1), item.right.Substring(c + 1), 34, 26, item.enabled ? Palette.Text : Palette.TextDim);
                    iv.anchorMin = iv.anchorMax = iv.pivot = new Vector2(1f, 0.5f);
                    iv.anchoredPosition = new Vector2(-24f, 0f);
                    var fit = iv.gameObject.AddComponent<ContentSizeFitter>();
                    fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                    foreach (var g in iv.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
                }
                else if (!string.IsNullOrEmpty(item.right))
                {
                    var r = Label(b.transform, item.right, 26, TextAnchor.MiddleRight, Palette.TextDim);
                    Fill(r.rectTransform);
                    r.rectTransform.offsetMax = new Vector2(-24, 0);
                }
                b.interactable = item.enabled;
                if (!item.enabled) label.color = Palette.TextDim;
            }
            return panel;
        }

        // ---------------- 장수 카드 ----------------

        /// <summary>장수 카드에 그릴 값 (화면이 규칙에서 받아 채운다).</summary>
        public struct GeneralCardData
        {
            public string Id, Name, Grade, GradeName;
            public int Level;
            /// <summary>상태 띠 글자 (출전 가능이면 null), 띠 색.</summary>
            public string StatusText;
            public Color StatusColor;
            public long Leadership, Might, Intellect;
            public bool Attention;
            /// <summary>꼬리표 (나 · 성향 · 특성 — 2026-12-01 사용자: 목록 카드와 장수 카드에 같이), 초상 칸 왼쪽 아래에 알약으로. 없으면 null.</summary>
            public List<(string text, Color color)> Tags;
            /// <summary>바로 치료 (R-189): 비용 (0 = 없음) · 남은 시간 글 · 누름 (null = 단추 없음). 상태 띠 오른쪽에 [치료 ⊙비용].</summary>
            public long HealCost;
            public string StatusLeft;
            public Action OnHeal;
        }

        /// <summary>
        /// 장수 카드 (시안 05): 테두리 = 등급 색 6px, 위 초상 자리(그림 없으면 원+글자) + 왼쪽 위 등급 꼬리표 + 아래 상태 띠 + 오른쪽 위 할 일 점,
        /// 이름·Lv, 능력치 아이콘 줄 + 작은 ⓘ. 크기는 부모(격자 칸)를 따른다 — 기준 505×470.
        /// </summary>
        public static RectTransform GeneralCard(GameContext ctx, Transform parent, GeneralCardData d, Action onOpen, Action<RectTransform> onInfo)
        {
            const float W = 505f, B = 4f;
            var card = Rect(parent, "General_" + d.Id);
            var gradeColor = GradeLabel.ColorOf(d.Grade);
            var border = Background(card, gradeColor);
            border.sprite = UiShapes.Rounded(18);
            border.type = Image.Type.Sliced;
            var open = card.gameObject.AddComponent<Button>();
            open.targetGraphic = border;
            if (onOpen != null) open.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onOpen(); });
            var inner = Rect(card, "Inner");
            Fill(inner);
            inner.offsetMin = new Vector2(B, B);
            inner.offsetMax = new Vector2(-B, -B);
            var innerImg = Background(inner, Palette.Card);
            innerImg.sprite = UiShapes.Rounded(13);
            innerImg.type = Image.Type.Sliced;
            innerImg.raycastTarget = false;
            bool dim = d.StatusText != null;

            // 초상 자리
            var pic = Place(Rect(card, "PortraitBox"), 14, 14, W - 28, 250);
            var picBg = Background(pic, Palette.PictureBack);
            picBg.sprite = UiShapes.Rounded(12);
            picBg.type = Image.Type.Sliced;
            picBg.raycastTarget = false;
            UiKit.PictureWell(picBg);
            var portrait = new Portrait(pic, 180);
            portrait.Rect.anchorMin = portrait.Rect.anchorMax = new Vector2(0.5f, 0.5f);
            portrait.Rect.sizeDelta = new Vector2(180, 180);
            portrait.Show(d.Id, d.Name, Palette.Ally);
            foreach (var g in portrait.Rect.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            if (dim) pic.gameObject.AddComponent<CanvasGroup>().alpha = 0.5f;

            if (!string.IsNullOrEmpty(d.GradeName))
            {
                var tag = Place(Rect(card, "Grade"), 14, 14, 96, 44);
                var tagImg = Background(tag, gradeColor);
                tagImg.sprite = UiShapes.Rounded(10);
                tagImg.type = Image.Type.Sliced;
                tagImg.raycastTarget = false;
                var tt = Label(tag, d.GradeName, 24, TextAnchor.MiddleCenter, OnAccent);
                tt.fontStyle = FontStyle.Bold;
                Fill(tt.rectTransform);
            }
            if (dim)
            {
                var strip = Place(Rect(card, "Status"), 14, 214, W - 28, 50);
                bool heal = d.OnHeal != null && d.HealCost > 0;
                var sbg = Background(strip, d.StatusColor);
                sbg.raycastTarget = heal;
                var st = Label(strip, d.StatusText + (d.StatusLeft != null ? " · " + d.StatusLeft : ""), d.StatusLeft != null ? 24 : 28, TextAnchor.MiddleCenter, OnAccent);
                st.fontStyle = FontStyle.Bold;
                st.raycastTarget = false;
                Fill(st.rectTransform);
                if (heal)
                {
                    // 바로 치료 (R-189, 2026-12-06 사용자 "별도 버튼 말고 상태를 누르면 팝업"): 띠를 누르면 치료 확인 창
                    var sb = strip.gameObject.AddComponent<Button>();
                    sb.targetGraphic = sbg;
                    sb.onClick.AddListener(() => d.OnHeal());
                }
            }
            if (d.Attention)
            {
                var dot = Place(Rect(card, "AlertDot"), W - 70 - 38, 25, 30, 30); // 적성 그림 왼쪽
                var dotImg = Background(dot, Palette.Seal);
                dotImg.sprite = UiShapes.Circle;
                dotImg.raycastTarget = false;
            }

            AptitudeChips.Column(ctx, card, d.Id, W - 70, 22, dim ? 186 : 234); // 병종 적성 (R-209): 네 개까지 초상 칸 안에 들어감

            if (d.Tags != null && d.Tags.Count > 0)
            {
                // 꼬리표 (침착 · 군기 …): 초상 칸 왼쪽 아래 (상태 띠가 있으면 그 위)
                float tx = 24, ty = dim ? 166 : 214;
                foreach (var (text, color) in d.Tags)
                {
                    var pill = Place(Rect(card, "Tag"), tx, ty, 10, 40);
                    var pi = Background(pill, color);
                    pi.sprite = UiShapes.Rounded(10);
                    pi.type = Image.Type.Sliced;
                    pi.raycastTarget = false;
                    var pt = Label(pill, text, 22, TextAnchor.MiddleCenter, OnAccent);
                    pt.fontStyle = FontStyle.Bold;
                    Fill(pt.rectTransform);
                    float w = pt.preferredWidth + 26;
                    pill.sizeDelta = new Vector2(w, 40);
                    tx += w + 8;
                    if (tx > W - 60) break;
                }
            }

            var textColor = dim ? Palette.TextDim : Palette.Text;
            var name = Label(Place(Rect(card, "NameBox"), 26, 282, 330, 56), d.Name, 34, TextAnchor.MiddleLeft, textColor);
            name.fontStyle = FontStyle.Bold;
            Fill(name.rectTransform);
            var lv = Label(Place(Rect(card, "LvBox"), W - 26 - 140, 282, 140, 56), "Lv." + d.Level, 30, TextAnchor.MiddleRight, Palette.TextDim);
            Fill(lv.rectTransform);

            var stats = Place(Rect(card, "Stats"), 26, 362, W - 52, 56);
            var sh = stats.gameObject.AddComponent<HorizontalLayoutGroup>();
            sh.spacing = 14;
            sh.childAlignment = TextAnchor.MiddleLeft;
            sh.childControlWidth = sh.childControlHeight = true;
            sh.childForceExpandWidth = sh.childForceExpandHeight = false;
            foreach (var (id, v) in new[] { ("leadership", d.Leadership), ("might", d.Might), ("intellect", d.Intellect) })
            {
                Icons.Make(ctx, stats, id, 44);
                var t = Label(stats, v.ToString(), 32, TextAnchor.MiddleLeft, textColor);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                Size(t, 44, 52).flexibleWidth = 0;
            }
            var gap = Rect(stats, "Gap");
            Size(gap, 44, -1, -1, 1);
            SmallInfo(stats, onInfo);
            UiKit.DressCard(card, innerImg, "card.general.standard", gradeColor); // 카드 체계 (ui-kit.md 4.4)
            return card;
        }

        /// <summary>좌우 넘기기 둥근 버튼 (먹색 원 + 가는 화살, 2026-11-27 사용자 "◀ ▶ 촌스러워"). dir = -1 이전 · +1 다음.</summary>
        public static Button PagerArrow(Transform parent, int dir, Action onClick, float size = 68f)
        {
            var rt = Rect(parent, dir < 0 ? "Prev" : "Next");
            rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            rt.anchorMin = rt.anchorMax = new Vector2(dir < 0 ? 0f : 1f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = Vector2.zero;
            var img = Background(rt, new Color(Palette.Text.r, Palette.Text.g, Palette.Text.b, 0.88f));
            img.sprite = UiShapes.Circle;
            var ring = Rect(rt, "Ring");
            Fill(ring);
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(Mathf.RoundToInt(size / 2f), 2); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
            ri.color = new Color(Palette.Card.r, Palette.Card.g, Palette.Card.b, 0.6f);
            // 가는 화살 (‹ ›를 두 획으로)
            for (int k = 0; k < 2; k++)
            {
                var stroke = Rect(rt, "Stroke");
                stroke.anchorMin = stroke.anchorMax = new Vector2(0.5f, 0.5f);
                stroke.sizeDelta = new Vector2(size * 0.32f, 4f);
                stroke.anchoredPosition = new Vector2(-dir * size * 0.02f, (k == 0 ? 1 : -1) * size * 0.11f);
                stroke.localRotation = Quaternion.Euler(0, 0, (k == 0 ? 1 : -1) * (dir < 0 ? 45f : -45f));
                var si = stroke.gameObject.AddComponent<Image>();
                si.color = Palette.Card; si.raycastTarget = false;
            }
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onClick?.Invoke(); });
            UiKit.AddPress(rt.gameObject);
            return b;
        }

        /// <summary>쪽 점 (지금 쪽 = 초록 긴 점). 15쪽이 넘으면 "3 / 20" 글자.</summary>
        public static RectTransform PageDots(Transform parent, int at, int count)
        {
            var row = Row(parent, "PageDots", 28, 10);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childForceExpandWidth = false;
            if (count > 15) { Label(row, (at + 1) + " / " + count, 22, TextAnchor.MiddleCenter, Palette.TextDim); return row; }
            for (int i = 0; i < count; i++)
            {
                var dot = Rect(row, "Dot");
                Size(dot, 14, i == at ? 34 : 14).flexibleWidth = 0;
                var di = Background(dot, i == at ? Palette.Good : new Color(Palette.TextDim.r, Palette.TextDim.g, Palette.TextDim.b, 0.4f));
                di.sprite = UiShapes.Rounded(7); di.type = Image.Type.Sliced; di.raycastTarget = false;
            }
            return row;
        }

        // ---------------- 부대 관리 (시안 06) ----------------

        /// <summary>
        /// 병종 그림 칸: 둥근 칸(바탕 #E4DBC6) 안에 전투 병사 모델 그림 `Resources/Ui/troops/&lt;병종&gt;`.
        /// 승급 병종 그림이 없으면 승급 전 병종 그림, 그것도 없으면 병종 이름 글자.
        /// </summary>
        public static RectTransform TroopPicture(GameContext ctx, Transform parent, string troopType, float size)
        {
            var box = Rect(parent, "TroopPicture");
            Size(box, size, size).flexibleWidth = 0;
            var bg = Background(box, Palette.PictureBack);
            bg.sprite = UiShapes.Rounded(14);
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;
            UiKit.PictureWell(bg); // 움푹 들어간 그림 칸 (card.picture)
            // 치장 1단계 (cosmetics.md 9장 4): 전투 병사 인형을 찍은 그림 (입은 갑옷 · 말 그대로), 못 찍으면 미리 그린 PNG
            Sprite pic = TroopPictureRenderer.For(ctx, troopType);
            string id = troopType;
            for (int guard = 0; guard < 4 && id != null && pic == null; guard++)
            {
                pic = Resources.Load<Sprite>("Ui/troops/" + id);
                if (pic != null) break;
                string from = null;
                foreach (var p in ctx.Defs.TroopGrowth.Promotions) if (p.To == id) { from = p.From; break; }
                id = from;
            }
            if (pic != null)
            {
                var img = Background(Rect(box, "Picture"), Color.white);
                Fill(img.rectTransform);
                img.rectTransform.offsetMin = new Vector2(4, 4);
                img.rectTransform.offsetMax = new Vector2(-4, -4);
                img.sprite = pic;
                img.preserveAspect = true;
                img.raycastTarget = false;
            }
            else
            {
                string name = ctx.Defs.TroopTypes.TryGetValue(troopType ?? "", out var t) ? ctx.T(t.NameKey) : troopType;
                var l = Label(box, name, Mathf.RoundToInt(size * 0.2f), TextAnchor.MiddleCenter, Palette.TextDim);
                Fill(l.rectTransform);
            }
            return box;
        }

        /// <summary>
        /// 게이지 줄: 이름(회색) → 게이지 → 값 (+ 값 아래 작은 글자). extra = 채움 뒤에 이어 붙이는 반투명 칸 (예: 부상병).
        /// 비율은 화면 표시용 (규칙 계산 아님).
        /// </summary>
        /// <param name="extraColor">extra 칸 색 (없으면 color를 옅게 — 반투명).</param>
        public static RectTransform GaugeRow(Transform parent, string name, float ratio, Color color, string value, string sub = null, float extra = 0f, float barWidth = 270f, Color? extraColor = null)
        {
            var row = Rect(parent, "GaugeRow_" + name);
            float rowH = sub == null ? 38f : 54f; // 값 아래 작은 글자가 있으면 줄을 높여 다음 줄과 겹치지 않게
            Size(row, rowH);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 12;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            var n = Label(row, name, 24, TextAnchor.MiddleLeft, Palette.TextDim);
            Size(n, rowH, 80).flexibleWidth = 0;

            var bar = Rect(row, "Bar");
            Size(bar, 18, barWidth).flexibleWidth = 0;
            var back = Background(bar, Palette.Track);
            back.sprite = UiShapes.Rounded(9);
            back.type = Image.Type.Sliced;
            back.raycastTarget = false;
            ratio = Mathf.Clamp01(ratio);
            if (extra > 0f) Fillbar(bar, Mathf.Clamp01(ratio + extra), extraColor ?? new Color(color.r, color.g, color.b, 0.37f));
            Fillbar(bar, ratio, color);

            var vbox = Rect(row, "Value");
            Size(vbox, rowH, -1, -1, 1);
            var v = Label(vbox, value, 24, sub == null ? TextAnchor.MiddleLeft : TextAnchor.UpperLeft);
            v.horizontalOverflow = HorizontalWrapMode.Overflow;
            Fill(v.rectTransform);
            if (sub != null)
            {
                v.rectTransform.offsetMin = new Vector2(0, 24);
                var s = Label(vbox, sub, 19, TextAnchor.LowerLeft, Palette.TextDim);
                s.horizontalOverflow = HorizontalWrapMode.Overflow;
                Fill(s.rectTransform);
                s.rectTransform.offsetMax = new Vector2(0, -30);
            }
            return row;
        }

        /// <summary>둥근 막대 하나 (이름 · 값 없이, 가로는 남는 만큼).</summary>
        public static RectTransform RoundBar(Transform parent, float ratio, Color color, float height = 18f)
        {
            var bar = Rect(parent, "Bar");
            Size(bar, height, -1, -1, 1);
            var back = Background(bar, Palette.Track);
            back.sprite = UiShapes.Rounded(9);
            back.type = Image.Type.Sliced;
            back.raycastTarget = false;
            Fillbar(bar, Mathf.Clamp01(ratio), color);
            return bar;
        }

        private static void Fillbar(RectTransform bar, float ratio, Color color)
        {
            if (ratio <= 0f) return;
            var f = Rect(bar, "Fill");
            f.anchorMin = Vector2.zero;
            f.anchorMax = new Vector2(ratio, 1f);
            f.offsetMin = f.offsetMax = Vector2.zero;
            var img = Background(f, color);
            img.sprite = UiShapes.Rounded(9);
            img.type = Image.Type.Sliced;
            img.raycastTarget = false;
        }

        /// <summary>
        /// 2단 작은 버튼 (190×100): 위 = 무엇(+양), 아래 = 비용(굵게). 못 하면(비용 모자람) 흐린 바탕 + 빨간 비용, 꺼진 일(가득 등)이면 흐린 바탕 + 회색.
        /// </summary>
        public static Button TwoLineButton(Transform parent, string top, string bottom, Action onClick, bool enabled, bool costShort = false, float width = 190, float height = 100)
        {
            var b = Button(parent, "", onClick, height, enabled ? Palette.Button : Palette.ButtonDisabled, 24);
            Size(b, height, width).flexibleWidth = 0;
            b.interactable = enabled;
            var cb = b.colors; cb.disabledColor = Color.white; b.colors = cb; // 꺼져도 반투명하게 만들지 않는다 (색으로 구별)
            var label = b.GetComponentInChildren<Text>();
            label.text = top;
            label.fontSize = Mathf.RoundToInt(25 * UiStyle.FontScale);
            label.alignment = TextAnchor.UpperCenter;
            label.color = enabled ? Palette.Text : Palette.TextDim;
            label.rectTransform.offsetMax = new Vector2(-6, -10);
            var cost = Label(b.transform, bottom, 26, TextAnchor.LowerCenter, costShort ? Palette.Bad : enabled ? Palette.Text : Palette.TextDim);
            cost.fontStyle = FontStyle.Bold;
            Fill(cost.rectTransform);
            cost.rectTransform.offsetMin = new Vector2(6, 10);
            return b;
        }

        /// <summary>
        /// 인원 슬라이더 (역할 slider.amount, 2026-12-01 사용자: [−] 값 [+] / 최대 [모두] 대신 손으로 끄는 막대 — 모든 인원 고르기에 같이):
        /// [이름] [━━━●━━━] 값 / 최대. step 단위로 맞추고 끝은 늘 최대. 끄는 동안 onLive(값)로 바뀐 수치를 바로 보여 주고, 손을 떼면 onCommit(값).
        /// 돌려주는 값 글자는 화면이 따로 바꿀 일이 없으면 쓰지 않아도 된다.
        /// </summary>
        /// <param name="below">값 글자를 막대 아래 가운데에 (2026-12-01 사용자: 승급 · 해산은 막대 오른쪽에 버튼을 두고 값은 아래로).</param>
        public static (RectTransform row, Slider slider) AmountSlider(Transform parent, string label, long value, long min, long max, long step,
            Action<long> onLive, Action<long> onCommit = null, float height = 76, bool below = false, bool showValue = true)
        {
            var row = Row(parent, "AmountSlider", height, 14);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.childForceExpandWidth = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            if (!string.IsNullOrEmpty(label))
            {
                var name = Label(row, label, 26, TextAnchor.MiddleLeft, Palette.TextDim);
                name.horizontalOverflow = HorizontalWrapMode.Overflow;
                Size(name, height, name.preferredWidth + 4).flexibleWidth = 0;
            }
            RectTransform holder = row;
            if (below)
            {
                // 막대 + 그 아래 가운데 값 (세로 둘)
                holder = Rect(row, "TrackAndValue");
                Size(holder, height + 36, -1, -1, 1);
                Column(holder, 0, 0);
                Size(row, height + 36);
            }
            var area = Rect(holder, "Track");
            if (below) Size(area, height); else Size(area, height, -1, -1, 1);
            min = Math.Max(0, min);
            max = Math.Max(min, max);
            step = Math.Max(1, step);
            const long MaxSteps = 100_000; // 아주 큰 최대(한도 없는 병력 등)에서 칸 수가 int를 넘지 않게 단위를 키움
            if ((max - min) / step > MaxSteps) step = (max - min + MaxSteps - 1) / MaxSteps;
            value = Math.Max(min, Math.Min(max, value));
            // 칸은 지금 값에 맞춘다 (2026-12-06: 19명인데 100 단위로 반올림돼 "1"로 보였음): 0번 = min, 1번 = 지금 값의 끝수 o, 그 뒤 step씩, 끝 = max
            long o = (value - min) % step;
            int steps = (int)Math.Max(1, o > 0 ? 1 + (max - min - o + step - 1) / step : (max - min + step - 1) / step);
            long ToValue(float f)
            {
                long i = (long)Math.Round(f);
                if (i >= steps) return max;
                if (i <= 0) return min;
                return Math.Min(max, o > 0 ? min + o + (i - 1) * step : min + i * step);
            }
            int start = value >= max ? steps : (int)(o > 0 ? 1 + (value - min - o) / step : (value - min) / step);

            var track = Rect(area, "Background");
            track.anchorMin = new Vector2(0f, 0.5f); track.anchorMax = new Vector2(1f, 0.5f);
            track.offsetMin = new Vector2(10f, -9f); track.offsetMax = new Vector2(-10f, 9f);
            var ti = Background(track, Palette.Track); ti.sprite = UiShapes.Rounded(9); ti.type = Image.Type.Sliced; ti.raycastTarget = false;
            var fillArea = Rect(area, "FillArea");
            fillArea.anchorMin = new Vector2(0f, 0.5f); fillArea.anchorMax = new Vector2(1f, 0.5f);
            fillArea.offsetMin = new Vector2(10f, -9f); fillArea.offsetMax = new Vector2(-10f, 9f);
            var fill = Rect(fillArea, "Fill");
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            var fi = Background(fill, new Color(0.20f, 0.42f, 0.25f)); fi.sprite = UiShapes.Rounded(9); fi.type = Image.Type.Sliced; fi.raycastTarget = false;
            var handleArea = Rect(area, "HandleArea");
            Fill(handleArea);
            handleArea.offsetMin = new Vector2(24f, 0f); handleArea.offsetMax = new Vector2(-24f, 0f);
            var handle = Rect(handleArea, "Handle");
            handle.sizeDelta = new Vector2(48f, -(height - 48f));
            var hi = Background(handle, Palette.Card); hi.sprite = UiShapes.Circle;
            var ring = Fill(Rect(handle, "Ring"));
            var ri = ring.gameObject.AddComponent<Image>(); ri.sprite = UiKit.Ring(24, 5); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
            ri.color = new Color(0.20f, 0.42f, 0.25f);
            var hit = Background(area, new Color(0, 0, 0, 0)); // 막대 아무 곳이나 눌러도
            var slider = area.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = hi;
            slider.direction = Slider.Direction.LeftToRight;
            slider.wholeNumbers = true;
            slider.minValue = 0;
            slider.maxValue = steps;
            slider.SetValueWithoutNotify(Mathf.Clamp(start, 0, steps));
            slider.transition = Selectable.Transition.None;

            if (!showValue)
            {
                // 값 글자는 부르는 쪽 (부대 카드: 병종 이름 줄 오른쪽)
                slider.onValueChanged.AddListener(f => onLive?.Invoke(ToValue(f)));
                if (onCommit != null) area.gameObject.AddComponent<PointerUp>().Released += () => onCommit(ToValue(slider.value));
                return (row, slider);
            }
            var v = Label(below ? (Transform)holder : row, "", 30, below ? TextAnchor.UpperCenter : TextAnchor.MiddleRight);
            v.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (below) Size(v, 36); else Size(v, height, 230).flexibleWidth = 0;
            void Show(long x) => v.text = "<b>" + x.ToString("N0") + "</b>" + Colored(" / " + max.ToString("N0"), Palette.TextDim);
            Show(ToValue(slider.value));
            slider.onValueChanged.AddListener(f => { long x = ToValue(f); Show(x); onLive?.Invoke(x); });
            if (onCommit != null) area.gameObject.AddComponent<PointerUp>().Released += () => onCommit(ToValue(slider.value));
            return (row, slider);
        }

        // ================= 07 부대 편성에서 나온 부품 (공통부품.md 0장: 역할로 부르고 모양은 스타일 데이터) =================

        /// <summary>스타일 데이터의 역할 모양을 버튼에 입힌다 (색·글자색·높이·글자 크기, 정한 것만). 페이지 덮어쓰기는 <see cref="UiStyle.Page"/>.</summary>
        public static Button Styled(Button b, string role) => UiKit.DressButton(b, role);

        /// <summary>가로 스크롤 줄 오른쪽 끝의 "›" 표시 (끝까지 밀면 숨김). 메인 탭 바·편성 보유 병력 줄.</summary>
        public static void MoreHint(RectTransform bar, float h, Color back)
        {
            var hint = Rect(bar, "MoreHint");
            hint.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            hint.anchorMin = new Vector2(1f, 0f);
            hint.anchorMax = new Vector2(1f, 1f);
            hint.pivot = new Vector2(1f, 0.5f);
            hint.sizeDelta = new Vector2(40f, 0f);
            Background(hint, new Color(back.r, back.g, back.b, 0.9f)).raycastTarget = false;
            var t = Label(hint, "›", Mathf.RoundToInt(Mathf.Min(48, h * 0.6f)), TextAnchor.MiddleCenter, Palette.TextDim);
            Fill(t.rectTransform);
            var scroll = bar.GetComponentInChildren<ScrollRect>();
            if (scroll == null) return;
            var watch = bar.gameObject.AddComponent<MoreHintWatch>();
            watch.Scroll = scroll; watch.Hint = hint.gameObject;
        }

        /// <summary>오른쪽에 더 볼 것이 있을 때만 › 를 보인다 (다 들어오면 없음, 2027-01-02).</summary>
        private sealed class MoreHintWatch : MonoBehaviour
        {
            public ScrollRect Scroll;
            public GameObject Hint;

            private void LateUpdate()
            {
                if (Scroll == null || Hint == null || Scroll.content == null) return;
                var view = Scroll.viewport != null ? Scroll.viewport : (RectTransform)Scroll.transform;
                bool more = Scroll.content.rect.width > view.rect.width + 4f && Scroll.horizontalNormalizedPosition < 0.98f;
                if (Hint.activeSelf != more) Hint.SetActive(more);
            }
        }

        // ================= 세그먼트 세 단계 (2026-11-27 사용자 "전체적으로 틀은 맞춰야 해, 전수 검사") =================
        // 화면마다 높이 · 폭 숫자를 넣어 부르던 것을 없애고 단계로만 부른다 (ui-kit.md 4.3):
        //   대분류 MajorTabs = 그림 세그먼트 (tabs.art), 위 바와 같은 바탕 띠, 꽉 참
        //   중분류 MidTabs   = 묶음 알약 (tabs.segment), 위아래 여백, 꽉 참
        //   소분류 MinorTabs = 작은 묶음 (tabs.minor), 그림 없음, 글자에 맞는 폭

        /// <summary>
        /// 대분류 세그먼트: 위 바와 같은 바탕 띠 위 그림 세그먼트. items = (id, 글자, 그림 id — 없으면 null). infoGap = 오른쪽 끝 ⓘ 자리.
        /// band = 띠 바탕 (탭 맨 위, 화면 폭 전체일 때). 제목 줄 아래(여백 있는 머리 안)면 false — 그림 세그먼트만.
        /// </summary>
        public static RectTransform MajorTabs(Transform parent, IList<(string id, string label, string art)> items, string selected, Action<string> onSelect, bool infoGap = false, bool band = true)
        {
            float h = UiKit.Spec("tabs.art").Num("height", 96);
            var strip = Rect(parent, "MajorTabs");
            Size(strip, h + 20);
            if (band)
            {
                Background(strip, Palette.Bar);
                UiKit.Chrome(strip, 0f, 0f);
            }
            var row = strip.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = band ? new RectOffset(20, 20, 10, 10) : new RectOffset(0, 0, 10, 10);
            row.spacing = 12;
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            var arts = new Dictionary<string, string>();
            var list = new List<(string, string)>();
            foreach (var it in items) { list.Add((it.id, it.label)); if (it.art != null) arts[it.id] = it.art; }
            UiKit.TabStrip(strip, list, selected, onSelect, "tabs.art", "art", h, 0f, 18, null, id => arts.TryGetValue(id, out var a) ? a : null, true);
            if (infoGap) Size(Rect(strip, "InfoGap"), h, TitleInfoGap).flexibleWidth = 0;
            return strip;
        }

        /// <summary>중분류 세그먼트: 묶음 알약, 화면 폭 꽉, 위아래 여백 (바탕과 구분). infoGap = 오른쪽 끝 ⓘ 자리.</summary>
        public static RectTransform MidTabs(Transform parent, IList<(string id, string label)> items, string selected, Action<string> onSelect, bool infoGap = false)
        {
            var spec = UiKit.Spec("tabs.segment");
            float h = spec.Num("height", 72);
            var band = Rect(parent, "MidTabs");
            Size(band, h + 24);
            var row = band.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(0, 0, 12, 12);
            row.spacing = 12;
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            string v = spec.Variant;
            UiKit.TabStrip(band, items, selected, onSelect, "tabs.segment", v == null || v == "button" ? "group" : v, h, 0f, 8, null, null, true);
            if (infoGap) Size(Rect(band, "InfoGap"), h, TitleInfoGap).flexibleWidth = 0;
            return band;
        }

        /// <summary>
        /// 소분류 세그먼트: 작은 묶음 (그림 없음). 정렬 · 걸러보기 · 등급 같은 것.
        /// fill = 줄 폭 꽉 · 칸 폭 같게 (기본, 혼자 한 줄을 쓸 때 — 2026-11-27 사용자: 도감 등급 줄이 분류 줄과 모양이 달랐음).
        /// false = 칸 폭을 글자에 맞춤 (설정 줄처럼 이름 옆에 붙을 때).
        /// </summary>
        public static RectTransform MinorTabs(Transform parent, IList<(string id, string label)> items, string selected, Action<string> onSelect, bool fill = true)
        {
            var spec = UiKit.Spec("tabs.minor");
            float h = spec.Num("height", 60);
            int font = Mathf.RoundToInt(spec.Num("fontSize", 26));
            float w = 0;
            foreach (var it in items) w = Mathf.Max(w, (it.label?.Length ?? 0) * font * 0.95f * UiStyle.FontScale + 44f);
            if (fill || w * items.Count + 10f > GameApp.ReferenceWidth - 60f) w = 0f; // 꽉 채움 (한 줄에 안 들어가도 꽉 — 글자는 칸에 맞게 줄어듦)
            var band = Rect(parent, "MinorTabs");
            Size(band, h + 12);
            var row = band.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(0, 0, 6, 6);
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            UiKit.TabStrip(band, items, selected, onSelect, "tabs.minor", "group", h, w, 8, null, null, true);
            return band;
        }

        /// <summary>
        /// 정렬 · 걸러보기 단추 (2026-11-27 사용자: 군대 · 장수의 "정렬: 등급 ▾"과 같은 모양으로 통일). 누르면 고르기 목록, ✓ = 지금 것.
        /// </summary>
        public static Button PickButton(Transform parent, RectTransform overlayRoot, string label, IList<(string id, string label)> options, string current, Action<string> onPick, float width = 230)
        {
            var b = SecondaryButton(parent, label + " ▾", null, 70, 26);
            Size(b, 70, width).flexibleWidth = 0;
            var rt = (RectTransform)b.transform;
            b.onClick.AddListener(() =>
            {
                var menu = new List<(string, string, bool, Action)>();
                foreach (var o in options) { var id = o.id; menu.Add((o.label, id == current ? "✓" : null, true, () => onPick?.Invoke(id))); }
                PickMenu(overlayRoot, rt, Mathf.Max(300, width), menu.ToArray());
            });
            return b;
        }

        /// <summary>빈 목록 표시 (목록 영역 가운데, 다른 줄과 겹치지 않게 자기 높이를 가짐).</summary>
        public static Text EmptyNote(Transform parent, string text, float height = 320)
        {
            var t = Label(parent, text, FontBody, TextAnchor.MiddleCenter, Palette.TextDim);
            Size(t, height);
            return t;
        }

        /// <summary>세그먼트 탭 (예전 이름, 2026-11-27부터 = 중분류 <see cref="MidTabs"/>). height · width는 쓰지 않음 (단계 값으로).</summary>
        public static RectTransform SegmentTabs(Transform parent, IList<(string id, string label)> items, string selected, Action<string> onSelect, float height = 58, float width = 150)
            => MidTabs(parent, items, selected, onSelect);

        /// <summary>미니 카드 상태: 보통 / 흐림(다 씀·놓임) / 경고(넘침).</summary>
        public enum MiniState { Normal, Dim, Warn }

        /// <summary>
        /// 미니 카드 (역할 card.mini): 정사각 그림(병종 그림 또는 장수 원) · 이름 · 한 줄 값. 꼬리표("제1군")·상태 띠(경상 등) 선택.
        /// troopType이 있으면 병종 그림, 없으면 장수(generalId·이름 첫 글자).
        /// </summary>
        public static Button MiniCard(GameContext ctx, Transform parent, string troopType, string generalId, string name, string value, MiniState state,
            Action onClick, string tag = null, string status = null, Color statusColor = default, float width = 138, float height = 158)
        {
            var card = Rect(parent, "MiniCard");
            Size(card, height, width).flexibleWidth = 0;
            var bg = Background(card, state == MiniState.Dim ? new Color(Palette.Card.r * 0.93f, Palette.Card.g * 0.93f, Palette.Card.b * 0.93f) : Palette.Card);
            Round(bg);
            var b = card.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            if (onClick != null) b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onClick(); });
            if (state == MiniState.Warn)
            {
                var o = card.gameObject.AddComponent<Outline>();
                o.effectColor = Palette.Bad;
                o.effectDistance = new Vector2(3, -3);
            }
            float pic = Mathf.Min(width - 50, height - 76);
            var picHolder = Place(Rect(card, "Pic"), (width - pic) / 2, 8, pic, pic);
            if (troopType != null) Fill(TroopPicture(ctx, picHolder, troopType, pic));
            else
            {
                var p = new Portrait(picHolder, pic);
                p.Rect.anchorMin = p.Rect.anchorMax = new Vector2(0.5f, 0.5f);
                p.Show(generalId, name, Palette.Ally);
            }
            foreach (var g in card.GetComponentsInChildren<Graphic>()) if (g != bg) g.raycastTarget = false;
            if (state == MiniState.Dim) picHolder.gameObject.AddComponent<CanvasGroup>().alpha = 0.5f;
            var dimText = state == MiniState.Dim ? Palette.TextDim : Palette.Text;
            var n = Label(Place(Rect(card, "Name"), 0, pic + 10, width, 30), name, 22, TextAnchor.MiddleCenter, dimText);
            n.fontStyle = FontStyle.Bold;
            Fill(n.rectTransform);
            var v = Label(Place(Rect(card, "Value"), 0, pic + 38, width, 26), value, 19, TextAnchor.MiddleCenter, state == MiniState.Warn ? Palette.Bad : dimText);
            Fill(v.rectTransform);
            if (status != null)
            {
                var band = Place(Rect(card, "Status"), 0, pic + 8 - 30, width, 30);
                Background(band, statusColor).raycastTarget = false;
                var st = Label(band, status, 19, TextAnchor.MiddleCenter, OnAccent);
                st.fontStyle = FontStyle.Bold;
                Fill(st.rectTransform);
            }
            if (tag != null)
            {
                var tg = Place(Rect(card, "Tag"), width / 2 - 45, height - 28, 90, 24);
                var ti = Background(tg, Palette.TextDim);
                ti.sprite = UiShapes.Rounded(8);
                ti.type = Image.Type.Sliced;
                ti.raycastTarget = false;
                var tt = Label(tg, tag, 17, TextAnchor.MiddleCenter, OnAccent);
                Fill(tt.rectTransform);
            }
            UiKit.DressCard(card, bg, troopType != null ? "card.troop.mini" : "card.general.mini", null); // 카드 체계 (ui-kit.md 4.4)
            return b;
        }

        /// <summary>
        /// 접는 카드 (역할 card.collapsible): 머리 줄(▾/▸ + 내용, 누르면 접기·펴기) + 몸통(펼쳤을 때만). warn이면 빨간 테두리.
        /// 돌려주는 머리·몸통에 내용을 넣는다.
        /// </summary>
        public static (RectTransform header, RectTransform body) CollapsibleCard(Transform parent, string name, bool expanded, Action onToggle, bool warn = false)
        {
            var card = Rect(parent, name);
            Round(Background(card, Palette.Card));
            if (warn)
            {
                var o = card.gameObject.AddComponent<Outline>();
                o.effectColor = Palette.Bad;
                o.effectDistance = new Vector2(4, -4);
            }
            var col = Column(card, 10, 18);
            var header = Rect(card, "Header");
            var hh = header.gameObject.AddComponent<HorizontalLayoutGroup>();
            hh.spacing = 12;
            hh.childAlignment = TextAnchor.MiddleLeft;
            hh.childControlWidth = hh.childControlHeight = true;
            hh.childForceExpandWidth = hh.childForceExpandHeight = false;
            var hit = Background(header, new Color(0, 0, 0, 0));
            var tb = header.gameObject.AddComponent<Button>();
            tb.targetGraphic = hit;
            tb.transition = Selectable.Transition.None;
            if (onToggle != null) tb.onClick.AddListener(() => { Sfx.Play("click", 0.4f); onToggle(); });
            var arrow = Label(header, expanded ? "▾" : "▸", 30, TextAnchor.MiddleCenter, Palette.TextDim);
            Size(arrow, 50, 34).flexibleWidth = 0;
            var body = Rect(card, "Body");
            Column(body, 10, 0);
            body.gameObject.SetActive(expanded);
            return (header, body);
        }

        /// <summary>
        /// 계급 띠 (역할 band.rank): 계급 표식 · 계급 이름 · Lv · 작은 ⓘ(말풍선: 지금 계급·다음 계급) · 군단·칸·병종 최대 · 다음 계급.
        /// </summary>
        public static RectTransform RankBar(GameContext ctx, Transform parent, RectTransform overlayRoot, int usedCorps, int usedPicks)
        {
            var c = ctx.Defs.Campaign;
            int lv = ctx.State.LordLevel;
            var rank = c.RankFor(lv);
            var next = c.NextRank(lv);
            var bar = Rect(parent, "RankBar");
            Size(bar, 84);
            Round(Background(bar, Palette.Card));
            var emblem = Place(Rect(bar, "Emblem"), 14, 10, 64, 64);
            var ei = Background(emblem, new Color(0.788f, 0.588f, 0.169f));
            ei.sprite = UiShapes.Circle;
            string rankName = ctx.T("rank." + rank.Id);
            var et = Label(emblem, rankName.Substring(0, 1), 34, TextAnchor.MiddleCenter, OnAccent);
            et.font = TitleFont;
            Fill(et.rectTransform);
            var title = Label(Place(Rect(bar, "Name"), 92, 2, 220, 50), rankName, 40, TextAnchor.MiddleLeft);
            title.font = TitleFont;
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            Fill(title.rectTransform);
            float nameW = title.preferredWidth;
            var lvT = Label(Place(Rect(bar, "Lv"), 100 + nameW, 10, 90, 40), "Lv." + lv, 26, TextAnchor.MiddleLeft, Palette.TextDim);
            Fill(lvT.rectTransform);
            var info = Place(Rect(bar, "Info"), 100 + nameW + 80, 12, 40, 40);
            Fill((RectTransform)SmallInfo(info, anchor =>
            {
                var lines = new List<(string iconId, string name, string value)>
                {
                    (null, ctx.T("ui.rank.now", rankName, rank.MinLevel), ""),
                    (null, ctx.T("ui.rank.limits", rank.Corps, rank.Slots), ""),
                    (null, ctx.T("ui.rank.troopMax", rank.TroopMax.ToString("N0"), c.RecruitQuality(lv)), ""),
                };
                if (next != null)
                {
                    lines.Add((null, ctx.T("ui.rank.next", ctx.T("rank." + next.Id), next.MinLevel), ""));
                    lines.Add((null, ctx.T("ui.rank.nextLimits", next.Corps, next.Slots, next.TroopMax.ToString("N0"), c.RecruitQuality(next.MinLevel)), ""));
                }
                StatTip(ctx, overlayRoot, anchor, lines.ToArray());
            }, 40).transform);
            var sum = Label(Place(Rect(bar, "Summary"), 92, 46, 640, 34), ctx.T("ui.rank.summary", usedCorps, rank.Corps, usedPicks, rank.Slots, rank.TroopMax.ToString("N0")), 22, TextAnchor.MiddleLeft);
            Fill(sum.rectTransform);
            if (next != null)
            {
                var nt = Label(Place(Rect(bar, "Next"), 640, 10, 370, 40), ctx.T("ui.rank.nextShort", ctx.T("rank." + next.Id), next.MinLevel, next.Corps), 22, TextAnchor.MiddleRight, Palette.TextDim);
                Fill(nt.rectTransform);
            }
            return bar;
        }

        /// <summary>
        /// 아래에서 올라오는 판 (역할 pop.sheet): 뒤를 어둡게(누르면 닫힘) + 아래 둥근 판 + 제목. 돌려주는 내용 묶음에 넣고, close로 닫는다.
        /// </summary>
        /// <summary>마지막으로 판을 닫은(또는 다시 그리려고 내린) 때 — 화면 시간.</summary>
        private static float _sheetGoneAt = -10f;

        /// <summary>
        /// 판 내용을 바꾸려고 판을 다시 그릴 때 부름 (화면을 통째로 다시 그려 판이 같이 지워지는 경우): 곧 열리는 판은 올라오는 움직임 없이 그 자리에.
        /// close()로 닫고 바로 다시 여는 경우는 따로 부르지 않아도 된다 (2026-12-02 사용자 "해당 내용 바꾸면 왜 자꾸 다시 뜨냐").
        /// </summary>
        public static void KeepSheet() => _sheetGoneAt = Time.unscaledTime;

        /// <summary>
        /// 아래에서 올라오는 판. 판이 닫힌 바로 뒤(0.4초 안)에 여는 판 = 내용만 바뀐 같은 판 · 이어지는 판이라 올라오는 움직임 없이 바로 그 자리에
        /// (맵 고르기 · 군단 바꾸기 · [더 꽂기] · 장수 바꾸기마다 판이 다시 튀어 오르던 것 — 모든 판 공통).
        /// </summary>
        public static (RectTransform content, Action close) BottomSheet(RectTransform overlayRoot, string title, float height)
        {
            bool quiet = Time.unscaledTime - _sheetGoneAt < 0.4f;
            var dim = Rect(overlayRoot, "SheetDim");
            dim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Fill(dim);
            var di = Background(dim, new Color(0.08f, 0.06f, 0.05f, 0.5f));
            var db = dim.gameObject.AddComponent<Button>();
            db.targetGraphic = di;
            db.transition = Selectable.Transition.None;
            Action close = () => { if (dim != null) { _sheetGoneAt = Time.unscaledTime; UnityEngine.Object.Destroy(dim.gameObject); } };
            db.onClick.AddListener(() => close());
            dim.SetAsLastSibling();
            var panel = Rect(dim, "Sheet");
            panel.anchorMin = new Vector2(0, 0);
            panel.anchorMax = new Vector2(1, 0);
            panel.pivot = new Vector2(0.5f, 0);
            panel.sizeDelta = new Vector2(0, height);
            var pi = Background(panel, Palette.Background);
            pi.sprite = UiArt.Frame(22f);
            pi.type = Image.Type.Sliced;
            panel.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // 판 누름이 뒤로 새지 않게
            UiKit.DressPanel(panel, pi, di, "pop.sheet"); // 창 꾸밈 (ui-kit.md 4.7)
            if (quiet) { var ap = panel.GetComponent<KitAppear>(); if (ap != null) UnityEngine.Object.DestroyImmediate(ap); }
            Column(panel, 12, 28);
            if (title != null) // null = 제목 줄 없음 (내용이 자기 제목을 그림 — 깃발 카드)
            {
                var t = Label(panel, title, 30, TextAnchor.MiddleLeft);
                t.fontStyle = FontStyle.Bold;
                Size(t, 56);
            }
            var content = Rect(panel, "Content");
            Size(content, flexibleHeight: 1);
            return (content, close);
        }

        /// <summary>아래 판 높이를 내용에 맞춘다 (내용을 다 넣은 뒤 부름, 제목 줄 없는 판).</summary>
        public static void FitSheet(RectTransform content)
        {
            var panel = (RectTransform)content.parent;
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
            panel.sizeDelta = new Vector2(0, LayoutUtility.GetPreferredHeight(content) + 56f + 12f);
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
        }

        /// <summary>판 제목 줄: 굵은 제목 + 바로 옆 ⓘ (설명은 누를 때만). 오른쪽에 더 붙일 수 있게 줄을 돌려준다.</summary>
        /// <param name="font">제목 글꼴 (null = 본문 글꼴). 글자 길이를 이 글꼴로 재므로 만든 뒤에 바꾸지 않는다 (ⓘ가 제목에 붙었던 것, 2027-01-02).</param>
        public static RectTransform InfoTitle(Transform parent, RectTransform overlayRoot, string title, string tip, int fontSize = 30, float height = 56, Font font = null)
        {
            var row = Row(parent, "InfoTitle", height, 12);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.childForceExpandWidth = false; h.childForceExpandHeight = false; h.childAlignment = TextAnchor.MiddleLeft;
            var t = Label(row, title, fontSize, TextAnchor.MiddleLeft);
            t.fontStyle = FontStyle.Bold; t.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (font != null) t.font = font;
            Size(t, height, t.preferredWidth + 4f).flexibleWidth = 0;
            if (tip != null) SmallInfo(row, a => TextTip(overlayRoot, a, tip), 42);
            Size(Rect(row, "Gap"), height, 0).flexibleWidth = 1;
            return row;
        }

        /// <summary>확인 창 버튼 모양: 보조 · 주요 · 되돌리기 어려운 일 (붉은색).</summary>
        public enum ConfirmTone { Plain, Primary, Danger }

        /// <summary>확인 창: 가운데 창 — 제목 · 설명 · 주요 버튼 1 + 보조 버튼들. 아무 버튼이나 누르면 닫는다.</summary>
        public static RectTransform Confirm(RectTransform overlayRoot, string title, string body, string primary, Action onPrimary, params (string label, Action act)[] others) =>
            ConfirmWith(overlayRoot, title, body, (primary, onPrimary, ConfirmTone.Primary), Plain(others));

        /// <summary>되돌리기 어려운 일을 묻는 확인 창 (탈퇴 · 내보내기 · 삭제 …): 주요 버튼이 붉은색 (2027-01-02 사용자 시안).</summary>
        public static RectTransform ConfirmDanger(RectTransform overlayRoot, string title, string body, string primary, Action onPrimary, params (string label, Action act)[] others) =>
            ConfirmWith(overlayRoot, title, body, (primary, onPrimary, ConfirmTone.Danger), Plain(others));

        private static (string, Action, ConfirmTone)[] Plain((string label, Action act)[] others)
        {
            var list = new (string, Action, ConfirmTone)[others.Length];
            for (int i = 0; i < others.Length; i++) list[i] = (others[i].label, others[i].act, ConfirmTone.Plain);
            return list;
        }

        /// <summary>
        /// 확인 창 (역할 pop.confirm), 버튼마다 모양을 정함. 둘까지는 한 줄 좌우 (왼쪽 보조 · 오른쪽 주요, 2026-11-27 사용자).
        /// 셋이고 그중 하나가 하는 일 없는 취소면 취소는 오른쪽 위 ✕로, 남은 둘을 나란히 — 붉은 쪽은 테두리만 (2027-01-02 사용자 시안). 그래도 셋이면 세로로 쌓음.
        /// 버튼이 둘 이상이면 바깥을 눌러도 닫힌다 (아무 일도 하지 않음). 하나뿐인 알림 창은 [확인]을 눌러야 닫힌다.
        /// </summary>
        public static RectTransform ConfirmWith(RectTransform overlayRoot, string title, string body, (string label, Action act, ConfirmTone tone) main, params (string label, Action act, ConfirmTone tone)[] others)
        {
            const float ButtonH = 92f, Gap = 16f;
            bool cross = false;
            if (others.Length > 1)
            {
                int cancel = Array.FindIndex(others, o => o.act == null && o.tone == ConfirmTone.Plain);
                if (cancel >= 0)
                {
                    cross = true;
                    var rest = new List<(string label, Action act, ConfirmTone tone)>(others);
                    rest.RemoveAt(cancel);
                    others = rest.ToArray();
                }
            }
            bool stacked = others.Length > 1;
            var dim = Rect(overlayRoot, "ConfirmDim");
            dim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Fill(dim);
            var cdim = Background(dim, new Color(0.08f, 0.06f, 0.05f, 0.55f));
            dim.SetAsLastSibling();
            void Close() { if (dim != null) UnityEngine.Object.Destroy(dim.gameObject); }
            if (others.Length > 0)
            {
                var outside = dim.gameObject.AddComponent<Button>();
                outside.targetGraphic = cdim; outside.transition = Selectable.Transition.None;
                outside.onClick.AddListener(Close);
            }
            var box = Rect(dim, "Confirm");
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            box.sizeDelta = new Vector2(900, 400 + (stacked ? others.Length * (ButtonH + Gap) : 0f));
            var bi = Background(box, Palette.Background);
            bi.sprite = UiArt.Frame(20f);
            bi.type = Image.Type.Sliced;
            box.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // 창 누름이 바깥(닫기)으로 새지 않게
            UiKit.DressPanel(box, bi, cdim, "pop.confirm"); // 창 꾸밈 (ui-kit.md 4.7)
            Column(box, 16, 34);
            var t = Label(box, title, 44, TextAnchor.MiddleCenter);
            t.font = TitleFont;
            Size(t, 80);
            var bodyText = Label(box, body, 26, TextAnchor.MiddleCenter, Palette.TextDim);
            Size(bodyText, -1, -1, 1);
            Transform row = box;
            if (!stacked)
            {
                row = Row(box, "Buttons", ButtonH, (int)Gap);
                var rh = row.GetComponent<HorizontalLayoutGroup>();
                rh.childControlWidth = true;
                rh.childForceExpandWidth = true;
            }
            void Add((string label, Action act, ConfirmTone tone) x)
            {
                void Tap() { Close(); x.act?.Invoke(); }
                var b = x.tone == ConfirmTone.Primary ? PrimaryButton(row, x.label, Tap, ButtonH, 32)
                    : x.tone == ConfirmTone.Danger ? cross ? DangerOutlineButton(row, x.label, Tap, ButtonH, 30) : DangerButton(row, x.label, Tap, ButtonH, 30)
                    : SecondaryButton(row, x.label, Tap, ButtonH, 28);
                Size(b, ButtonH, 0).flexibleWidth = 1;
            }
            if (stacked) { Add(main); foreach (var o in others) Add(o); }
            else { foreach (var o in others) Add(o); Add(main); }
            if (cross)
            {
                var xb = Button(box, "✕", Close, 72, new Color(0, 0, 0, 0), 40);
                xb.GetComponentInChildren<Text>().color = Palette.TextDim;
                var xl = xb.GetComponent<LayoutElement>(); if (xl == null) xl = xb.gameObject.AddComponent<LayoutElement>();
                xl.ignoreLayout = true;
                var xr = (RectTransform)xb.transform;
                xr.anchorMin = xr.anchorMax = xr.pivot = Vector2.one;
                xr.sizeDelta = new Vector2(72f, 72f); xr.anchoredPosition = new Vector2(-10f, -10f);
            }
            return box;
        }

        /// <summary>공용 작업 창 내용 (<see cref="ActionPopup"/>). 고르기(Modes) · 인원(MaxOf)은 없어도 된다.</summary>
        public sealed class ActionSpec
        {
            public string Title;
            /// <summary>제목 아래 한 줄 (흐린 글). null = 없음.</summary>
            public string Sub;
            /// <summary>고르기 알약 (징병 · 모병 등). null = 없음.</summary>
            public string[] Modes;
            public int Mode;
            /// <summary>인원 · 횟수 최대 (고르기마다). null = 슬라이더 없음. 0이면 EmptyText를 보이고 [확인]은 알림만.</summary>
            public Func<int, long> MaxOf;
            public long Min = 1, Step = 1;
            /// <summary>처음 값 (null = 최대).</summary>
            public Func<int, long> StartOf;
            public string AmountLabel;
            public string EmptyText;
            /// <summary>"지금 → 뒤" 줄들 (고르기, 값).</summary>
            public Func<int, long, List<(string label, string value)>> Lines;
            /// <summary>비용 (재화 id, 값). null = 비용 줄 없음.</summary>
            public Func<int, long, (string resource, long cost)> Cost;
            /// <summary>"낼 것 → 받을 것" 줄 (재화 아이콘 + 값, 막대를 끌면 바로 바뀜). null = 없음.</summary>
            public Func<long, (string from, long pay, string to, long get)> Swap;
            /// <summary>막대 아래 작은 글: 왼쪽 (손실) · 오른쪽 (한도). null = 없음.</summary>
            public string FootLeft, FootRight;
            public string Primary;
            public Action<int, long> OnOk;

            // ---- 여러 줄 [−] +N [+] (보충: 징병 · 모병 두 줄, 2026-12-06 사용자 "2줄로 하고 +,- 버튼") ----
            /// <summary>있으면 슬라이더 · 고르기 대신 줄마다 [−] +N [+]. 값은 줄 차례대로 long[].</summary>
            public StepRow[] Steps;
            public Func<long[], List<(string label, string value)>> StepLines;
            /// <summary>비용 여러 개 (재화마다). 모두 보임, 하나라도 모자라면 빨강.</summary>
            public Func<long[], List<(string resource, long cost)>> StepCosts;
            public Action<long[]> OnStepOk;
            /// <summary>모두 0일 때 [확인]을 누르면 알림.</summary>
            public string NothingText;
        }

        /// <summary>[−] +N [+] 한 줄: 이름 · "N명당 (아이콘) 값" · 단위 · 끝 (그 재화로 살 수 있는 만큼).</summary>
        public sealed class StepRow
        {
            public string Label;
            public string PerText;
            public string Resource;
            public long PerCost;
            public long Step = 1;
            public long Max;
            public long Start;
        }

        /// <summary>
        /// 공용 작업 창 (2026-12-06 사용자 "장수 치료랑 공통 컴포넌트"): 가운데 창 — 제목 / 설명 / [고르기 알약] / "지금 → 뒤" 줄 / 인원 슬라이더 /
        /// 비용 (아이콘 + 값, 모자라면 빨강) / [취소] [확인] / (작은 글 단추). 부대 보충 · 치료 · 훈련, 장수 바로 치료, 전체 자동 편성 · 보충이 같이 쓴다.
        /// 비용이 모자라면 [확인]은 알림만 (창은 그대로). 바깥을 누르면 닫힘.
        /// </summary>
        public static RectTransform ActionPopup(GameContext ctx, RectTransform overlayRoot, ActionSpec s)
        {
            var dim = Rect(overlayRoot, "ActionDim");
            dim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Fill(dim);
            var cdim = Background(dim, new Color(0.08f, 0.06f, 0.05f, 0.55f));
            var db = dim.gameObject.AddComponent<Button>();
            db.targetGraphic = cdim; db.transition = Selectable.Transition.None;
            void Close() { if (dim != null) UnityEngine.Object.Destroy(dim.gameObject); }
            db.onClick.AddListener(Close);
            dim.SetAsLastSibling();
            var box = Rect(dim, "Action");
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            var bi = Background(box, Palette.Background);
            bi.sprite = UiArt.Frame(20f);
            bi.type = Image.Type.Sliced;
            box.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // 창 누름이 바깥(닫기)으로 새지 않게
            UiKit.DressPanel(box, bi, cdim, "pop.confirm");
            Column(box, 12, 34);
            int mode = s.Mode;
            long amount = -1;
            var values = new List<Text>();
            RectTransform costRow = null, swapRow = null;

            long[] amts = null;
            if (s.Steps != null)
            {
                amts = new long[s.Steps.Length];
                for (int i = 0; i < amts.Length; i++) amts[i] = Math.Max(0, Math.Min(s.Steps[i].Max, s.Steps[i].Start));
            }
            var stepTexts = new List<Text>();
            var stepButtons = new List<(Button minus, Button plus)>();

            List<(string resource, long cost)> CostsNow()
            {
                if (s.Steps != null) return s.StepCosts != null ? s.StepCosts(amts) : new List<(string, long)>();
                return s.Cost != null ? new List<(string, long)> { s.Cost(mode, Math.Max(0, amount)) } : new List<(string, long)>();
            }
            (string resource, long cost) ShortOne()
            {
                foreach (var c in CostsNow()) if (c.resource != null && ctx.Resource(c.resource) < c.cost) return c;
                return (null, 0);
            }
            bool Short() => ShortOne().resource != null;
            List<(string label, string value)> LinesNow() =>
                s.Steps != null ? s.StepLines?.Invoke(amts) : s.Lines?.Invoke(mode, Math.Max(0, amount));
            void Refresh()
            {
                var ls = LinesNow();
                if (ls != null) for (int i = 0; i < ls.Count && i < values.Count; i++) values[i].text = ls[i].value;
                for (int i = 0; amts != null && i < amts.Length && i < stepTexts.Count; i++)
                {
                    stepTexts[i].text = "+" + amts[i].ToString("N0");
                    Ui.SetEnabled(stepButtons[i].minus, amts[i] > 0);
                    Ui.SetEnabled(stepButtons[i].plus, amts[i] + s.Steps[i].Step <= s.Steps[i].Max);
                }
                if (swapRow != null)
                {
                    for (int i = swapRow.childCount - 1; i >= 0; i--) { var old = swapRow.GetChild(i).gameObject; old.SetActive(false); UnityEngine.Object.Destroy(old); }
                    var (from, pay, to, get) = s.Swap(Math.Max(0, amount));
                    Size(Icons.Value(ctx, swapRow, from, pay.ToString("N0"), 48, 36), 72, -1).flexibleWidth = 0;
                    Size(Label(swapRow, "→", 34, TextAnchor.MiddleCenter, Palette.TextDim), 72, 56).flexibleWidth = 0;
                    Size(Icons.Value(ctx, swapRow, to, get.ToString("N0"), 48, 36, Palette.Good), 72, -1).flexibleWidth = 0;
                }
                if (costRow != null)
                {
                    for (int i = costRow.childCount - 1; i >= 1; i--) { var old = costRow.GetChild(i).gameObject; old.SetActive(false); UnityEngine.Object.Destroy(old); }
                    foreach (var c in CostsNow())
                    {
                        bool bad = c.resource != null && ctx.Resource(c.resource) < c.cost;
                        var iv = Icons.Value(ctx, costRow, c.resource, c.cost.ToString("N0"), 40, 28, bad ? Palette.Bad : Palette.Text);
                        Size(iv, 56, -1).flexibleWidth = 0;
                    }
                }
            }
            void Bump(int i, int dir)
            {
                var r = s.Steps[i];
                long next = amts[i] + dir * r.Step;
                if (next < 0 || next > r.Max) return;
                amts[i] = next;
                Refresh();
            }
            void StepRowUi(int i)
            {
                var r = s.Steps[i];
                var sr = Row(box, "Step", 96, 10);
                var sh = sr.GetComponent<HorizontalLayoutGroup>();
                sh.childForceExpandWidth = false; sh.childAlignment = TextAnchor.MiddleLeft;
                var lc = Rect(sr, "Name");
                Column(lc, 0, 0).childAlignment = TextAnchor.MiddleLeft;
                Size(lc, 96, -1, -1, 1);
                var nm = Label(lc, r.Label, 30, TextAnchor.MiddleLeft);
                nm.fontStyle = FontStyle.Bold;
                Size(nm, 46);
                var per = Row(lc, "Per", 40, 6);
                var ph = per.GetComponent<HorizontalLayoutGroup>();
                ph.childForceExpandWidth = false; ph.childAlignment = TextAnchor.MiddleLeft;
                var pt = Label(per, r.PerText ?? "", 22, TextAnchor.MiddleLeft, Palette.TextDim);
                pt.horizontalOverflow = HorizontalWrapMode.Overflow;
                Size(pt, 40, -1).flexibleWidth = 0;
                if (r.Resource != null) Size(Icons.Value(ctx, per, r.Resource, Compact(r.PerCost, 1000), 30, 22, Palette.TextDim), 40, -1).flexibleWidth = 0;
                int k = i;
                var minus = Button(sr, "−", () => { Sfx.Play("click", 0.4f); Bump(k, -1); }, 84, Palette.Button, 40);
                Size(minus, 84, 96).flexibleWidth = 0;
                RepeatButton.Add(minus, () => Bump(k, -1));
                var v = Label(sr, "", 32, TextAnchor.MiddleCenter);
                v.fontStyle = FontStyle.Bold; v.horizontalOverflow = HorizontalWrapMode.Overflow;
                Size(v, 84, 190).flexibleWidth = 0;
                var plus = Button(sr, "+", () => { Sfx.Play("click", 0.4f); Bump(k, 1); }, 84, Palette.Button, 40);
                Size(plus, 84, 96).flexibleWidth = 0;
                RepeatButton.Add(plus, () => Bump(k, 1));
                stepTexts.Add(v);
                stepButtons.Add((minus, plus));
            }
            void Build()
            {
                for (int i = box.childCount - 1; i >= 0; i--) { var old = box.GetChild(i).gameObject; old.SetActive(false); UnityEngine.Object.Destroy(old); }
                values.Clear(); costRow = swapRow = null; stepTexts.Clear(); stepButtons.Clear();
                float h = 68f + 12f;
                long max = s.MaxOf != null ? Math.Max(0, s.MaxOf(mode)) : 0;
                if (s.MaxOf != null && max > 0)
                {
                    long lo = Math.Min(Math.Max(1, s.Min), max);
                    if (amount < 0) amount = s.StartOf != null ? s.StartOf(mode) : max;
                    amount = Math.Max(lo, Math.Min(max, amount));
                }
                var t = Label(box, s.Title, 40, TextAnchor.MiddleCenter);
                t.font = TitleFont;
                Size(t, 68);
                if (s.Sub != null) { Size(Label(box, s.Sub, 24, TextAnchor.MiddleCenter, Palette.TextDim), 36); h += 48f; }
                if (s.Swap != null)
                {
                    swapRow = Row(box, "Swap", 72, 14);
                    var wh = swapRow.GetComponent<HorizontalLayoutGroup>();
                    wh.childForceExpandWidth = false; wh.childAlignment = TextAnchor.MiddleCenter;
                    h += 84f;
                }
                if (s.Modes != null)
                {
                    var mr = Row(box, "Modes", 64, 12);
                    for (int i = 0; i < s.Modes.Length; i++)
                    {
                        int k = i;
                        var mb = Button(mr, s.Modes[i], () => { if (mode == k) return; Sfx.Play("click", 0.5f); mode = k; amount = -1; Build(); }, 64, k == mode ? Palette.ButtonActive : Palette.Button, 24);
                        if (k == mode) mb.GetComponentInChildren<Text>().color = OnAccent;
                    }
                    h += 76f;
                }
                if (s.Steps != null)
                    for (int i = 0; i < s.Steps.Length; i++) { StepRowUi(i); h += 106f; }
                var lines0 = LinesNow();
                if (lines0 != null)
                    foreach (var (label, value) in lines0)
                    {
                        var lr = Row(box, "Line", 44, 12);
                        Size(Label(lr, label, 26, TextAnchor.MiddleLeft, Palette.TextDim), 44, -1, -1, 1);
                        var v = Label(lr, value, 28, TextAnchor.MiddleRight);
                        v.fontStyle = FontStyle.Bold; v.horizontalOverflow = HorizontalWrapMode.Overflow;
                        Size(v, 44, -1, -1, 1);
                        values.Add(v);
                        h += 56f;
                    }
                if (s.MaxOf != null)
                {
                    if (max > 0) { AmountSlider(box, s.AmountLabel, amount, Math.Min(Math.Max(1, s.Min), max), max, Math.Max(1, s.Step), x => { amount = x; Refresh(); }, null, 64, true); h += 112f; }
                    else { Size(Label(box, s.EmptyText ?? "", 26, TextAnchor.MiddleCenter, Palette.Bad), 56); h += 68f; }
                }
                if (s.FootLeft != null || s.FootRight != null)
                {
                    var fr = Row(box, "Foot", 40, 12);
                    Size(Label(fr, s.FootLeft ?? "", 24, TextAnchor.MiddleLeft, Palette.TextDim), 40, -1, -1, 1);
                    Size(Label(fr, s.FootRight ?? "", 24, TextAnchor.MiddleRight, Palette.TextDim), 40, -1, -1, 1);
                    h += 52f;
                }
                if (s.Cost != null || s.StepCosts != null)
                {
                    costRow = Row(box, "Cost", 56, 12);
                    var ch = costRow.GetComponent<HorizontalLayoutGroup>();
                    ch.childForceExpandWidth = false; ch.childAlignment = TextAnchor.MiddleRight;
                    Size(Label(costRow, "", 26, TextAnchor.MiddleLeft, Palette.TextDim), 56, -1, -1, 1);
                    h += 68f;
                }
                var row = Row(box, "Buttons", 92, 16);
                var rh = row.GetComponent<HorizontalLayoutGroup>();
                rh.childControlWidth = true; rh.childForceExpandWidth = true;
                Size(SecondaryButton(row, ctx.T("ui.common.cancel"), Close, 92, 28), 92, 0).flexibleWidth = 1;
                Size(PrimaryButton(row, s.Primary, () =>
                {
                    if (s.MaxOf != null && max <= 0) { Toast.Show(s.EmptyText ?? "", bad: true); return; }
                    if (amts != null) { bool any = false; foreach (var a in amts) any |= a > 0; if (!any) { Toast.Show(s.NothingText ?? "", bad: true); return; } }
                    if (Short()) { var c = ShortOne(); Toast.Show(ctx.T("ui.action.noRes", ctx.T("resource." + c.resource), c.cost.ToString("N0")), bad: true); return; }
                    Close();
                    if (amts != null) s.OnStepOk?.Invoke((long[])amts.Clone());
                    else s.OnOk?.Invoke(mode, Math.Max(0, amount));
                }, 92, 32), 92, 0).flexibleWidth = 1;
                h += 104f;
                box.sizeDelta = new Vector2(900, h + 68f);
                Refresh();
            }
            Build();
            return box;
        }

        /// <summary>병종 태그로 고른 미리보기 색 (보병 파랑 · 창병 초록 · 궁병 금색 · 기병 빨강 · 그 밖 회색).</summary>
        public static Color TroopColor(GameContext ctx, string troopType)
        {
            if (!ctx.Defs.TroopTypes.TryGetValue(troopType ?? "", out var t)) return Palette.TextDim;
            if (t.HasTag("ranged")) return new Color(0.788f, 0.588f, 0.169f);
            if (t.HasTag("mounted")) return new Color(0.69f, 0.227f, 0.18f);
            if (t.HasTag("polearm")) return new Color(0.243f, 0.478f, 0.251f);
            if (t.HasTag("infantry")) return new Color(0.247f, 0.435f, 0.69f);
            return new Color(0.44f, 0.41f, 0.36f);
        }

        /// <summary>
        /// 진형 미리보기 (역할 diagram.formation): 진형 칸 6개를 진형 좌표대로, 칸마다 병종 색 + 인원, 위에 "▲ 앞". 누르면 onClick (진형 고르기).
        /// </summary>
        public static Button FormationPreview(GameContext ctx, Transform parent, string formationId, IReadOnlyList<Game.Campaign.Roster.SlotTroops> slots, float w, float h, Action onClick)
        {
            var box = Rect(parent, "FormationPreview");
            Size(box, h, w).flexibleWidth = 0;
            var bg = Background(box, Palette.PictureBack);
            bg.sprite = UiShapes.Rounded(12);
            bg.type = Image.Type.Sliced;
            var b = box.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            if (onClick != null) b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onClick(); });
            var front = Label(Place(Rect(box, "Front"), 8, 2, 100, 26), ctx.T("ui.formation.front"), 18, TextAnchor.MiddleLeft, Palette.TextDim);
            Fill(front.rectTransform);
            if (!ctx.Defs.Formations.TryGetValue(formationId ?? "", out var f)) return b;
            float minX = 0, maxX = 0, minY = 0, maxY = 0;
            foreach (var kv in f.Slots)
            {
                float x = kv.Value.X.Raw / (float)Game.Foundation.Math.Fix.OneValue.Raw, y = kv.Value.Y.Raw / (float)Game.Foundation.Math.Fix.OneValue.Raw;
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
            float bw = Mathf.Min(92, w / 4.2f), bh = 40;
            float sx = (w - bw - 20) / Mathf.Max(1f, maxX - minX), sy = (h - bh - 44) / Mathf.Max(1f, maxY - minY);
            foreach (var st in slots)
            {
                if (!f.Slots.TryGetValue(st.Slot, out var off)) continue;
                float x = off.X.Raw / (float)Game.Foundation.Math.Fix.OneValue.Raw, y = off.Y.Raw / (float)Game.Foundation.Math.Fix.OneValue.Raw;
                float cx = 10 + (x - minX) * sx, cy = 30 + (maxY - y) * sy;
                var u = ctx.State.FindUnit(st.UnitId);
                var cell = Place(Rect(box, "Slot_" + st.Slot), cx, cy, bw, bh);
                var ci = Background(cell, TroopColor(ctx, u?.TroopType));
                ci.sprite = UiShapes.Rounded(8);
                ci.type = Image.Type.Sliced;
                ci.raycastTarget = false;
                var n = Label(cell, st.Troops.ToString("N0"), 19, TextAnchor.MiddleCenter, OnAccent);
                n.fontStyle = FontStyle.Bold;
                Fill(n.rectTransform);
            }
            return b;
        }

        // ---------------- 화면 타이틀 (공통 규격, 2026-11-15 사용자 요청) ----------------

        /// <summary>타이틀 줄 높이 · 뒤로 버튼 크기 · 제목 글자 · 오른쪽 ⓘ 자리 너비. 바꾸면 모든 화면이 같이 바뀐다.</summary>
        public const float TitleHeight = 90f, TitleBackSize = 84f, TitleInfoGap = 70f;
        public const int TitleFontSize = FontTitle - 6;

        /// <summary>
        /// 화면 타이틀 줄: [‹ 뒤로](onBack이 있을 때) · 제목 · 오른쪽 칸 · ⓘ 자리 (infoGap). 모든 화면 · 탭은 이것(또는 NoTitle)으로 맨 위를 만든다.
        /// 돌려주는 것은 오른쪽 칸 (화면마다 버튼 · 칩 · 쪽 번호를 넣는다, 오른쪽 정렬).
        /// </summary>
        public static RectTransform TitleBar(RectTransform header, string title, Action onBack = null, bool infoGap = false)
        {
            var row = Row(header, "TitleBar", TitleHeight, 12);
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            if (onBack != null) BackButton(row, onBack, TitleBackSize);
            var t = Label(row, title ?? "", TitleFontSize, TextAnchor.MiddleLeft);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Size(t, TitleHeight, -1, -1, 1);
            UiKit.DressTitle(t); // 머리 꾸밈 (ui-kit.md 4.8)
            var right = Rect(row, "Right");
            var rh = right.gameObject.AddComponent<HorizontalLayoutGroup>();
            rh.spacing = 10;
            rh.childAlignment = TextAnchor.MiddleRight;
            rh.childControlWidth = rh.childControlHeight = true;
            rh.childForceExpandWidth = false;
            rh.childForceExpandHeight = false;
            var rl = right.GetComponent<LayoutElement>(); if (rl == null) rl = right.gameObject.AddComponent<LayoutElement>();
            rl.flexibleWidth = 0;
            if (infoGap) Size(Rect(row, "InfoGap"), TitleHeight, TitleInfoGap);
            rl.flexibleWidth = 0; // 줄의 FixedSizeLayout이 늘려 놓았어도 내용 너비만
            return right;
        }

        /// <summary>타이틀이 없는 화면 · 탭: 같은 자리에 높이 0 틀만 (나중에 타이틀을 넣거나 바꿀 때 같은 자리).</summary>
        public static RectTransform NoTitle(RectTransform header)
        {
            var row = Rect(header, "TitleBar");
            var le = row.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = 0;
            return row;
        }

        /// <summary>페이지 틀 + 타이틀 줄을 한 번에 (가장 흔한 꼴). right = 타이틀 오른쪽 칸.</summary>
        public static (RectTransform header, RectTransform body, RectTransform footer, RectTransform right) TitledPage(RectTransform root, string title, Action onBack, float footerHeight = 0, bool infoGap = true)
        {
            var (header, body, footer) = PageLayout(root, footerHeight);
            var right = TitleBar(header, title, onBack, infoGap);
            if (footerHeight <= 0) footer.gameObject.SetActive(false);
            return (header, body, footer, right);
        }

        /// <summary>
        /// 페이지 틀 (역할 page.default): 고정 머리(아래 그림자) · 스크롤 몸통 · 고정 아래 버튼 줄. root는 탭·화면 전체.
        /// </summary>
        public static (RectTransform header, RectTransform body, RectTransform footer) PageLayout(RectTransform root, float footerHeight = 120)
        {
            Column(root, 0, 0);
            var header = Rect(root, "PageHeader");
            var hc = Column(header, 10, 0);
            hc.padding = new RectOffset(25, 25, 12, 12);
            // 머리 · 아래 줄 바탕은 비움 → 화면 바탕(한지 무늬)이 그대로 보임. 예전엔 무늬 없는 단색이라 여백 · 위 띠 색이 달라 보였음 (2026-11-27 사용자)
            Background(header, new Color(0, 0, 0, 0)).raycastTarget = false;
            var shadow = Rect(root, "HeaderShadow");
            Size(shadow, 8);
            Background(shadow, new Color(0.16f, 0.13f, 0.1f, 0.12f)).raycastTarget = false;
            var body = ScrollList(root, "PageBody", 14, 25);
            Size(body.parent.parent, flexibleHeight: 1);
            var footer = Row(root, "PageFooter", footerHeight, 12);
            footer.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(25, 25, 14, 14);
            Background(footer, new Color(0, 0, 0, 0)).raycastTarget = false;
            return (header, body, footer);
        }

        /// <summary>놓기 판 (역할 board.drop): rows × cols 점선 칸. 칸 RectTransform 배열을 돌려준다 (놓을 곳 등록·카드 넣기는 화면이).</summary>
        public static RectTransform[,] DropGrid(Transform parent, int rows, int cols, float cellW, float cellH, string header = null)
        {
            var board = Rect(parent, "DropGrid");
            float hh = header == null ? 0 : 50;
            Size(board, rows * cellH + hh + 20, cols * cellW + 20).flexibleWidth = 0;
            var bg = Background(board, Palette.Board);
            Round(bg);
            if (header != null)
            {
                var t = Label(Place(Rect(board, "Header"), 0, 4, cols * cellW + 20, 44), header, 26, TextAnchor.MiddleCenter);
                t.fontStyle = FontStyle.Bold;
                Fill(t.rectTransform);
            }
            var cells = new RectTransform[rows, cols];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    var cell = Place(Rect(board, "Cell_" + r + "_" + c), 10 + c * cellW + 6, hh + 10 + r * cellH + 6, cellW - 12, cellH - 12);
                    var ci = Background(cell, new Color(1, 1, 1, 0.18f));
                    ci.sprite = UiShapes.Rounded(12);
                    ci.type = Image.Type.Sliced;
                    cells[r, c] = cell;
                }
            return cells;
        }
    }
}
