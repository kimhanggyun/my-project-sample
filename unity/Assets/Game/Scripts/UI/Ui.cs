using System;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>임시 화면용 색 (화면 디자인 전까지). 시작할 때 스타일 데이터로 덮어쓴다 (<see cref="UiStyle"/>).</summary>
    public static class Palette
    {
        public static Color Background = new Color(0.10f, 0.11f, 0.13f);
        public static Color Bar = new Color(0.16f, 0.17f, 0.20f);
        public static Color Card = new Color(0.20f, 0.21f, 0.25f);
        public static Color Button = new Color(0.28f, 0.33f, 0.45f);
        public static Color ButtonActive = new Color(0.55f, 0.42f, 0.20f);
        public static Color ButtonDisabled = new Color(0.22f, 0.22f, 0.24f);
        public static Color Text = new Color(0.93f, 0.93f, 0.90f);
        public static Color TextDim = new Color(0.62f, 0.63f, 0.66f);
        public static Color Ally = new Color(0.55f, 0.75f, 1.00f);
        public static Color Enemy = new Color(1.00f, 0.55f, 0.50f);
        public static Color Good = new Color(0.55f, 0.90f, 0.55f);
        public static Color Bad = new Color(1.00f, 0.45f, 0.40f);
        public static Color Overlay = new Color(0f, 0f, 0f, 0.6f);
        /// <summary>전장 위에 뜨는 알림·물음 판과 그 글자 (밝은 스타일에서도 전장 위에서 읽히게).</summary>
        public static Color PromptBack = new Color(0.1f, 0.1f, 0.12f, 0.9f);
        public static Color PromptText = new Color(0.93f, 0.93f, 0.90f);
        /// <summary>지우기·해산·나가기 같은 되돌리기 어려운 버튼.</summary>
        public static Color Danger = new Color(0.45f, 0.22f, 0.20f);
        /// <summary>낙관(도장) 붉은색: 자원 표식·제목 도장.</summary>
        public static Color Seal = new Color(0.72f, 0.2f, 0.16f);
        /// <summary>밝은 강조색 (자주 테마의 연보라): 고른 칸 테두리 · 밑줄 · 그림의 깃 · 창날.</summary>
        public static Color AccentLight = new Color(0.79f, 0.65f, 0.94f);
        /// <summary>판 가장자리 선 (안 고른 칸 테두리).</summary>
        public static Color Line = new Color(0.23f, 0.20f, 0.26f);
        /// <summary>병종 · 장수 그림 뒤 판.</summary>
        public static Color PictureBack = new Color(0.894f, 0.859f, 0.776f);
        /// <summary>막대(능력치 · 진행) 빈 바탕.</summary>
        public static Color Track = new Color(0.839f, 0.808f, 0.745f);
        /// <summary>놓기 판 (진형 칸 판).</summary>
        public static Color Board = new Color(0.84f, 0.8f, 0.7f);
        /// <summary>고른 칸 (꾸미기 격자 등).</summary>
        public static Color CellOn = new Color(0.98f, 0.93f, 0.82f);
        /// <summary>바탕이 밝은 스타일인가 (글자·작은 색을 짙게 골라야 한다).</summary>
        public static bool IsLight => UiArt.Luma(Background) > 0.5f;
        /// <summary>그 바탕 위에서 읽히는 글자 색 (밝은 판이면 먹색, 어두운 판이면 종이색).</summary>
        public static Color TextOn(Color back) => UiArt.Luma(back) > 0.55f ? (IsLight ? Text : new Color(0.12f, 0.11f, 0.1f)) : (IsLight ? PromptText : Text);
    }

    /// <summary>
    /// 코드로 uGUI를 만드는 도우미 (뼈대 단계: 프리팹·아트 없이 화면 흐름만 확인). 기준 해상도 1080×1920 세로.
    /// </summary>
    public static partial class Ui
    {
        public const int FontBody = 40;
        public const int FontSmall = 32;
        public const int FontTitle = 64;
        public const int ButtonHeight = 120;

        private static Font _font;
        /// <summary>내장 폰트. 한글은 OS 글꼴로 대체되어 보인다 (정식 글꼴은 화면 디자인 단계에서).</summary>
        public static Font Font
        {
            get
            {
                // Unity 객체는 == null 로 본다 (?? 는 없는 에셋의 "가짜 null"을 못 거른다, dev-rules)
                if (_font != null) return _font;
                _font = Resources.Load<Font>("Fonts/body");
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return _font;
            }
        }

        /// <summary>기본 3D 셰이더: URP Lit, 없으면 Standard.</summary>
        public static Shader LitShader()
        {
            var s = Shader.Find("Universal Render Pipeline/Lit");
            return s != null ? s : Shader.Find("Standard");
        }
        private static Font _titleFont;
        private static bool _titleLooked;
        /// <summary>제목 글꼴 (Resources/Fonts/title, 예: 본명조). 없으면 본문 글꼴.</summary>
        public static Font TitleFont
        {
            get
            {
                if (!_titleLooked) { _titleLooked = true; _titleFont = Resources.Load<Font>("Fonts/title"); }
                return _titleFont != null ? _titleFont : Font;
            }
        }

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>부모를 꽉 채운다.</summary>
        public static RectTransform Fill(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        /// <summary>전장(3D) 위 글자: 어두운 테두리를 둘러 어느 바탕에서도 읽히게.</summary>
        public static Text Outlined(Text t)
        {
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0.05f, 0.04f, 0.03f, 0.85f);
            o.effectDistance = new Vector2(2f, -2f);
            return t;
        }

        /// <summary>판 색을 바꾸고 그 위 글자 색도 맞춘다 (선택 표시처럼 색이 바뀌는 버튼).</summary>
        public static void Recolor(UnityEngine.UI.Button b, Color color)
        {
            if (b.targetGraphic != null) b.targetGraphic.color = color;
            var t = b.GetComponentInChildren<Text>();
            if (t != null && !t.text.Contains("<color")) t.color = Palette.TextOn(color);
        }

        public static Image Background(RectTransform rt, Color color)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        /// <summary>부모를 채우는 판 (색이 있으면 배경).</summary>
        public static RectTransform Panel(Transform parent, string name, Color? color = null)
        {
            var rt = Fill(Rect(parent, name));
            if (color.HasValue) Background(rt, color.Value);
            return rt;
        }

        /// <summary>레이아웃 안에서의 크기. 0 이하 값은 지정하지 않음.</summary>
        public static LayoutElement Size(Component c, float height = -1, float width = -1, float flexibleHeight = -1, float flexibleWidth = -1)
        {
            var le = c.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            if (height > 0) { le.minHeight = height; le.preferredHeight = height; }
            if (width > 0)
            {
                le.minWidth = width;
                le.preferredWidth = width;
                // 정한 너비 그대로 (줄의 남는 너비를 나눠 받지 않게): 그 줄은 FixedSizeLayout으로
                if (flexibleWidth <= 0) le.flexibleWidth = 0;
                FixedSizeLayout.Attach(c.transform.parent);
            }
            if (flexibleHeight > 0) le.flexibleHeight = flexibleHeight;
            if (flexibleWidth > 0) le.flexibleWidth = flexibleWidth;
            return le;
        }

        /// <summary>세로로 쌓는 묶음. 자식 높이는 각자의 LayoutElement·글 길이로.</summary>
        public static VerticalLayoutGroup Column(RectTransform rt, int spacing = 16, int padding = 0)
        {
            // 이미 세로 줄이면 그것을 다시 씀 (스크롤 몸통 등 — 두 번 붙이면 null이라 화면이 깨졌음: 2026-12-04 폰 공성 준비 화면)
            var g = rt.GetComponent<VerticalLayoutGroup>(); if (g == null) g = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            g.spacing = spacing;
            g.padding = new RectOffset(padding, padding, padding, padding);
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = true;
            g.childForceExpandHeight = false;
            return g;
        }

        /// <summary>가로로 나란히 (자식 너비를 똑같이).</summary>
        public static RectTransform Row(Transform parent, string name, float height, int spacing = 12)
        {
            var rt = Rect(parent, name);
            var g = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.spacing = spacing;
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = true;
            g.childForceExpandHeight = true;
            // 줄 높이는 고정: 자식을 세로로 채우게 하면(force expand) 줄 자체가 남는 세로 공간을 나눠 가져
            // 버튼 줄·상단 막대가 커지고 전장 같은 flexible 영역이 작아진다
            Size(rt, height).flexibleHeight = 0;
            return rt;
        }

        public static Text Label(Transform parent, string text, int size = FontBody, TextAnchor align = TextAnchor.MiddleLeft, Color? color = null)
        {
            var rt = Rect(parent, "Label");
            var t = rt.gameObject.AddComponent<Text>();
            t.font = size >= FontTitle - 8 ? TitleFont : Font; // 큰 제목은 제목 글꼴 (본명조 등, 넣으면)
            t.fontSize = Mathf.RoundToInt(size * UiStyle.FontScale);
            t.alignment = align;
            t.color = color ?? Palette.Text;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.text = text;
            return t;
        }

        public static Button Button(Transform parent, string text, Action onClick, float height = ButtonHeight, Color? color = null, int fontSize = FontBody)
        {
            var rt = Rect(parent, "Button");
            var img = Background(rt, color ?? Palette.Button);
            Round(img);
            var b = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
            b.targetGraphic = img;
            if (onClick != null) b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onClick(); });
            UiKit.AddPress(rt.gameObject); // 누름 효과 (anim.press)
            var label = Label(rt, text, fontSize, TextAnchor.MiddleCenter, Palette.TextOn(img.color));
            Fill(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(8, 4);
            label.rectTransform.offsetMax = new Vector2(-8, -4);
            Size(rt, height);
            return b;
        }

        /// <summary>한 줄 글자 입력 (안내 문구, 최대 글자 수). 폰에서는 누르면 키보드가 뜬다.</summary>
        public static InputField TextInput(Transform parent, string placeholder, int maxLength, float height = ButtonHeight, int fontSize = FontBody)
        {
            var rt = Rect(parent, "Input");
            var img = Background(rt, Palette.Card);
            var input = rt.gameObject.AddComponent<InputField>();
            input.targetGraphic = img;
            var text = Label(rt, "", fontSize, TextAnchor.MiddleLeft);
            text.supportRichText = false;
            Fill(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(24, 0);
            text.rectTransform.offsetMax = new Vector2(-24, 0);
            var hint = Label(rt, placeholder, fontSize, TextAnchor.MiddleLeft, Palette.TextDim);
            Fill(hint.rectTransform);
            hint.rectTransform.offsetMin = new Vector2(24, 0);
            hint.rectTransform.offsetMax = new Vector2(-24, 0);
            input.textComponent = text;
            input.placeholder = hint;
            input.characterLimit = maxLength;
            Size(rt, height);
            return input;
        }

        /// <summary>가로 게이지: 어두운 바탕 + 채움 (돌려주는 것은 채움, <see cref="SetGauge"/>로 비율).</summary>
        public static RectTransform Gauge(Transform parent, Color color, float height)
        {
            var back = Rect(parent, "Gauge");
            var row = parent.GetComponent<HorizontalLayoutGroup>();
            if (row != null) { row.childForceExpandHeight = false; row.childAlignment = TextAnchor.MiddleLeft; } // 줄 높이로 늘지 않게
            Background(back, Palette.IsLight ? new Color(0.17f, 0.15f, 0.12f, 0.25f) : new Color(0f, 0f, 0f, 0.5f)).raycastTarget = false;
            Size(back, height);
            var fill = Rect(back, "Fill");
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            Background(fill, color).raycastTarget = false;
            return fill;
        }

        public static void SetGauge(RectTransform fill, float ratio)
        {
            fill.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
        }

        public static void SetEnabled(Button b, bool enabled)
        {
            b.interactable = enabled;
            Recolor(b, enabled ? Palette.Button : Palette.ButtonDisabled);
            Fade(b, enabled);
        }

        /// <summary>못 누르는 단추는 통째로 흐리게 (2026-12-06 사용자 "안 되면 비활성 표시를 눈에 띄게" — 색만 바꾸면 켜진 것과 구별이 안 됐음).</summary>
        public static void Fade(Button b, bool enabled)
        {
            var cg = b.GetComponent<CanvasGroup>(); if (cg == null) cg = b.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = enabled ? 1f : 0.38f;
        }

        /// <summary>세로 스크롤 목록. 돌려주는 content 아래에 줄을 넣는다.</summary>
        public static RectTransform ScrollList(Transform parent, string name, int spacing = 16, int padding = 24)
        {
            var root = Rect(parent, name);
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            var viewport = Panel(root, "Viewport");
            viewport.gameObject.AddComponent<RectMask2D>();
            // 빈 곳을 끌어도 스크롤되도록 투명한 배경을 둔다.
            Background(viewport, new Color(0, 0, 0, 0));

            var content = Rect(viewport, "Content");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            Column(content, spacing, padding);
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport;
            scroll.content = content;
            return content;
        }

        /// <summary>가로 스크롤 줄 (탭 바 등). 돌려주는 content 아래에 너비를 정한 항목을 넣는다.</summary>
        public static RectTransform HScrollRow(Transform parent, string name, float height, int spacing = 8, int padding = 8)
        {
            var root = Rect(parent, name);
            Size(root, height);
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            var viewport = Panel(root, "Viewport");
            viewport.gameObject.AddComponent<RectMask2D>();
            Background(viewport, new Color(0, 0, 0, 0));

            var content = Rect(viewport, "Content");
            content.anchorMin = new Vector2(0, 0);
            content.anchorMax = new Vector2(0, 1);
            content.pivot = new Vector2(0, 0.5f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            var g = content.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.spacing = spacing;
            g.padding = new RectOffset(padding, padding, padding, padding);
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = false;
            g.childForceExpandHeight = true;
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport;
            scroll.content = content;
            return content;
        }

        /// <summary>카드 (배경 + 세로 묶음).</summary>
        public static RectTransform Card(Transform parent, string name, int padding = 24, int spacing = 8)
        {
            var rt = Rect(parent, name);
            Round(Background(rt, Palette.Card));
            Column(rt, spacing, padding);
            return rt;
        }

        /// <summary>판 안의 묶음 상자 바탕: 판 바탕보다 한 톤 어둡게 (안의 카드가 떠 보이게).</summary>
        public static Color GroupBack => Color.Lerp(Palette.Background, Palette.Text, 0.07f);

        /// <summary>묶음 상자 안에서 고를 수 없는 카드 바탕 (상자 바탕보다 어둡게).</summary>
        public static Color GroupDim => Color.Lerp(GroupBack, Palette.Text, 0.08f);

        /// <summary>묶음 상자 (2027-01-02 사용자 "영역화 · 묶음 느낌"): 한 톤 어두운 바탕 + 가는 테두리. Card는 판과 색이 같아 묶음이 보이지 않는 곳에.</summary>
        public static RectTransform GroupBox(Transform parent, string name, int padding = 16, int spacing = 12)
        {
            var rt = Rect(parent, name);
            var bg = Background(rt, GroupBack);
            bg.sprite = UiShapes.Rounded(20); bg.type = Image.Type.Sliced;
            Column(rt, spacing, padding);
            SetRing(rt, 20, 2, Palette.Track);
            return rt;
        }

        /// <summary>둥근 테두리 한 겹 (레이아웃에 끼지 않음).</summary>
        public static Image SetRing(RectTransform rt, int radius, int width, Color color)
        {
            var ring = Fill(Rect(rt, "Ring"));
            ring.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var img = ring.gameObject.AddComponent<Image>();
            img.sprite = UiKit.Ring(radius, width); img.type = Image.Type.Sliced; img.fillCenter = false;
            img.color = color; img.raycastTarget = false;
            return img;
        }

        /// <summary>목록 카드 왼쪽 강조 띠 (스타일 cardStrip일 때만, 자주 테마). 레이아웃에 끼지 않음.</summary>
        public static RectTransform Strip(RectTransform card)
        {
            if (!UiStyle.CardStrip) return card;
            var s = Rect(card, "Strip");
            s.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            s.anchorMin = new Vector2(0f, 0f);
            s.anchorMax = new Vector2(0f, 1f);
            s.pivot = new Vector2(0f, 0.5f);
            s.offsetMin = new Vector2(0f, 18f);
            s.offsetMax = new Vector2(7f, -18f);
            Background(s, Palette.ButtonActive).raycastTarget = false;
            return card;
        }

        /// <summary>스타일에 둥글기가 있으면 둥근 모서리 판으로 (UiStyle).</summary>
        public static Image Round(Image img)
        {
            var sprite = UiStyle.Rounded();
            if (sprite == null) return img;
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            return img;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(t.GetChild(i).gameObject);
        }

        public static string Colored(string text, Color c) => "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + text + "</color>";
    }
}
