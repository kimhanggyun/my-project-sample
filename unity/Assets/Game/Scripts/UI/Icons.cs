using System.Collections.Generic;
using Game.Unity.Boot;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>
    /// 자원·능력치 아이콘 (main-screen.md 1장, 2026-11-13): 그림이 있으면 `Resources/Ui/icons/&lt;id&gt;` (Sprite),
    /// 없으면 낙관 판에 한 글자 (문구 `ui.icon.&lt;id&gt;`: 한글 한 글자). id: supply, gold, gem, leadership, might, intellect.
    /// </summary>
    public static class Icons
    {
        private static readonly Dictionary<string, Sprite> Loaded = new Dictionary<string, Sprite>();

        /// <summary>낙관 바탕색 (그림이 없을 때). 자원은 인주색, 능력치는 저마다.</summary>
        private static Color SealColor(string id)
        {
            switch (id)
            {
                case "leadership": return new Color(0.2f, 0.36f, 0.6f);
                case "might": return new Color(0.72f, 0.2f, 0.16f);
                case "intellect": return new Color(0.22f, 0.5f, 0.36f);
                default: return Palette.Seal;
            }
        }

        private static Sprite Picture(string id)
        {
            if (Loaded.TryGetValue(id, out var s)) return s;
            return Loaded[id] = Resources.Load<Sprite>("Ui/icons/" + id);
        }

        /// <summary>코드 그림 아이콘 ("ico.*") 한 장을 부모 가운데에 (레이아웃에 끼지 않음). 글자 도장 대신 쓴다 — 화면에 한자를 쓰지 않음 (2026-12-13).</summary>
        public static Image Centered(Transform parent, string icoId, float size, Color color)
        {
            var pic = Ui.Rect(parent, "Pic_" + icoId);
            pic.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0.5f, 0.5f);
            pic.sizeDelta = new Vector2(size, size);
            pic.anchoredPosition = Vector2.zero;
            var img = Ui.Background(pic, color);
            img.sprite = SegmentArt.Icon(icoId);
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>아이콘 하나 (정사각형 size).</summary>
        public static RectTransform Make(GameContext ctx, Transform parent, string id, float size)
        {
            var rt = Ui.Rect(parent, "Icon_" + id);
            var le = Ui.Size(rt, size, size);
            le.flexibleWidth = 0;
            le.minWidth = size;
            var pic = Picture(id);
            var img = Ui.Background(rt, pic != null ? Color.white : SealColor(id));
            img.raycastTarget = false;
            if (pic != null) { img.sprite = pic; img.preserveAspect = true; return rt; }
            img.sprite = UiArt.Seal;
            var glyph = Ui.Label(rt, ctx != null ? ctx.T("ui.icon." + id) : id, Mathf.RoundToInt(size * 0.58f), TextAnchor.MiddleCenter, new Color(0.98f, 0.94f, 0.86f));
            glyph.font = Ui.TitleFont; // 한자는 제목 글꼴(본명조)에 있다
            glyph.raycastTarget = false;
            Ui.Fill(glyph.rectTransform);
            return rt;
        }

        /// <summary>
        /// 아이콘 + 값 줄을 부모 가운데에 글자 길이만큼만 (버튼 안 값이 왼쪽으로 붙던 것, 2026-12-01 캡처). 세로 자리는 그대로.
        /// </summary>
        public static RectTransform FitCenter(RectTransform v)
        {
            v.anchorMin = new Vector2(0.5f, v.anchorMin.y);
            v.anchorMax = new Vector2(0.5f, v.anchorMax.y);
            v.pivot = new Vector2(0.5f, v.pivot.y);
            v.anchoredPosition = new Vector2(0f, v.anchoredPosition.y);
            var fit = v.GetComponent<UnityEngine.UI.ContentSizeFitter>(); if (fit == null) fit = v.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>();
            fit.horizontalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            return v;
        }

        /// <summary>아이콘 + 값 한 쌍 (가로).</summary>
        public static RectTransform Value(GameContext ctx, Transform parent, string id, string value, float size = 40f, int fontSize = 28, Color? color = null)
        {
            var row = Ui.Row(parent, "Value_" + id, size, 6);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            Make(ctx, row, id, size);
            var t = Ui.Label(row, value, fontSize, TextAnchor.MiddleLeft, color);
            Ui.Size(t, size, -1);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return row;
        }

        /// <summary>통솔·무력·지력 아이콘 줄.</summary>
        public static RectTransform Stats(GameContext ctx, Transform parent, long leadership, long might, long intellect, float size = 40f, int fontSize = 28)
        {
            var row = Ui.Row(parent, "Stats", size, 22);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.childForceExpandWidth = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            Value(ctx, row, "leadership", leadership.ToString(), size, fontSize);
            Value(ctx, row, "might", might.ToString(), size, fontSize);
            Value(ctx, row, "intellect", intellect.ToString(), size, fontSize);
            return row;
        }
    }

    /// <summary>
    /// 스크롤 자리 기억 (2026-11-28 사용자: 누르면 목록이 맨 앞 · 맨 위로 돌아감). 화면을 통째로 다시 그리는 목록(버튼마다 ShowMain)에 붙이면
    /// 같은 key의 목록이 다시 생길 때 마지막 자리로 (앱이 켜져 있는 동안). 레이아웃이 끝난 뒤 한 번 맞춤.
    /// </summary>
    /// <summary>번쩍이는 고리 (2026-12-13 출석 아이콘): 커지며 사라지기를 되풀이한다. Phase로 여러 겹을 엇갈리게.</summary>
    public sealed class PulseFx : MonoBehaviour
    {
        public Graphic Target;
        public float Period = 1.5f, Grow = 0.45f, Phase;
        private float _t;

        private void OnEnable() { _t = Phase; }

        private void Update()
        {
            _t = (_t + Time.unscaledDeltaTime / Period) % 1f;
            transform.localScale = Vector3.one * (1f + Grow * _t);
            if (Target == null) return;
            var c = Target.color;
            c.a = (1f - _t) * 0.9f;
            Target.color = c;
        }
    }

    public sealed class ScrollMemory : MonoBehaviour
    {
        private static readonly Dictionary<string, Vector2> Saved = new Dictionary<string, Vector2>();
        public string Key;
        private ScrollRect _scroll;
        private int _frames;

        /// <summary>목록(ScrollList · HScrollRow가 돌려준 content)에 붙인다.</summary>
        public static void Keep(RectTransform content, string key)
        {
            var sr = content != null ? content.GetComponentInParent<ScrollRect>() : null;
            if (sr == null) return;
            var m = sr.gameObject.GetComponent<ScrollMemory>(); if (m == null) m = sr.gameObject.AddComponent<ScrollMemory>();
            m.Key = key;
        }

        private void Awake() { _scroll = GetComponent<ScrollRect>(); }

        private void LateUpdate()
        {
            if (_scroll == null || Key == null) return;
            if (_frames < 2)
            {
                // 두 프레임(레이아웃) 뒤 자리 맞춤, 그 뒤로는 기록만
                if (++_frames == 2)
                {
                    if (Saved.TryGetValue(Key, out var p)) _scroll.normalizedPosition = p;
                    _scroll.onValueChanged.AddListener(v => Saved[Key] = v);
                }
                return;
            }
        }
    }
}
