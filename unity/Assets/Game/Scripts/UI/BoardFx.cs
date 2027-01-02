using Game.Unity.Boot;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>판 위 움직이는 꾸밈 (2027-01-02 사용자 시안): 총대장 칸의 금테 · 도는 빛, 지도 아래 안개 속 적군.</summary>
    public static class BoardFx
    {
        public static readonly Color Gold = new Color(0.86f, 0.66f, 0.18f);

        /// <summary>총대장 관 표 (둥근 금 바탕 + 짙은 관). 자리는 부르는 쪽이 정함.</summary>
        public static RectTransform Crown(Transform parent, float size, bool on = true)
        {
            var dot = Ui.Rect(parent, "Crown");
            dot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            dot.sizeDelta = new Vector2(size, size);
            var bg = Ui.Background(dot, on ? Gold : new Color(0.78f, 0.76f, 0.72f));
            bg.sprite = UiShapes.Circle; bg.raycastTarget = false;
            Icons.Centered(dot, "ico.crown", size * 0.66f, on ? new Color(0.24f, 0.15f, 0.04f) : new Color(0.50f, 0.48f, 0.45f));
            return dot;
        }

        /// <summary>굵은 금테.</summary>
        public static Image GoldRing(RectTransform at, int radius, int width)
        {
            var ring = Ui.Fill(Ui.Rect(at, "GoldRing"));
            ring.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var img = ring.gameObject.AddComponent<Image>();
            img.sprite = UiKit.Ring(radius, width); img.type = Image.Type.Sliced; img.fillCenter = false; img.raycastTarget = false;
            img.color = Gold;
            return img;
        }

        /// <summary>테두리를 따라 천천히 도는 부드러운 빛.</summary>
        public static void GlowRound(RectTransform at)
        {
            var g = Ui.Rect(at, "GlowRound");
            g.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            g.sizeDelta = new Vector2(84f, 42f);
            var img = Ui.Background(g, new Color(1f, 0.95f, 0.65f, 0.95f));
            img.sprite = SegmentArt.Glow; img.raycastTarget = false;
            g.gameObject.AddComponent<GlowRound>().Around = at;
        }

        /// <summary>지도 아래 안개 속 적군: 늘 같은 모양의 붉은 그림자 (적 정보가 아님) + 좌우로 흐르는 안개 + "?". 누름을 막지 않는다.</summary>
        public static void EnemyFog(GameContext ctx, RectTransform field, float width, float height)
        {
            var box = Ui.Rect(field, "EnemyFog");
            box.anchorMin = Vector2.zero; box.anchorMax = new Vector2(1f, 0f); box.pivot = new Vector2(0.5f, 0f);
            box.sizeDelta = new Vector2(0f, height); box.anchoredPosition = Vector2.zero;
            box.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            var soldier = TroopPictureRenderer.For(ctx, "infantry");
            if (soldier == null) soldier = Resources.Load<Sprite>("Ui/troops/infantry");
            const int N = 7;
            for (int line = 0; line < 2; line++)
                for (int i = 0; i < N - line; i++)
                {
                    var s = Ui.Rect(box, "Enemy");
                    s.anchorMin = s.anchorMax = Vector2.zero; s.pivot = new Vector2(0.5f, 0f);
                    float h = height * (line == 0 ? 0.62f : 0.70f);
                    s.sizeDelta = new Vector2(h * 0.8f, h);
                    s.anchoredPosition = new Vector2(width * (i + 0.5f + line * 0.5f) / N, line == 0 ? height * 0.30f : height * 0.04f);
                    var si = Ui.Background(s, line == 0 ? new Color(0.42f, 0.10f, 0.08f, 0.75f) : new Color(0.55f, 0.13f, 0.10f, 0.9f));
                    si.sprite = soldier; si.preserveAspect = true; si.raycastTarget = false;
                }
            for (int i = 0; i < 6; i++)
            {
                var f = Ui.Rect(box, "Fog");
                f.anchorMin = f.anchorMax = Vector2.zero;
                f.sizeDelta = new Vector2(width * 0.55f, height * (i % 2 == 0 ? 0.95f : 0.75f));
                var fi = Ui.Background(f, new Color(0.93f, 0.91f, 0.87f, 0.72f));
                fi.sprite = SegmentArt.Glow; fi.raycastTarget = false;
                var d = f.gameObject.AddComponent<DriftFx>();
                d.Center = new Vector2(width * (i + 0.5f) / 6f, height * (i % 2 == 0 ? 0.28f : 0.62f));
                d.Sway = width * 0.07f; d.Period = 9f + i * 1.3f; d.Phase = i * 0.37f;
            }
            var q = Ui.Label(box, "?", Mathf.RoundToInt(height * 0.5f), TextAnchor.MiddleCenter, new Color(0.45f, 0.10f, 0.08f, 0.9f));
            q.font = Ui.TitleFont; q.fontStyle = FontStyle.Bold; q.raycastTarget = false; Ui.Fill(q.rectTransform);
        }
    }

    /// <summary>좌우로 천천히 흐름 (안개).</summary>
    public sealed class DriftFx : MonoBehaviour
    {
        public Vector2 Center;
        public float Sway = 40f, Period = 10f, Phase;
        private void OnEnable() => Move();
        private void Update() => Move();
        private void Move() => ((RectTransform)transform).anchoredPosition = Center + new Vector2(Mathf.Sin((Time.unscaledTime / Period + Phase) * Mathf.PI * 2f) * Sway, 0f);
    }

    /// <summary>사각 테두리를 따라 한 바퀴 (Period초).</summary>
    public sealed class GlowRound : MonoBehaviour
    {
        public RectTransform Around;
        public float Period = 4.5f;

        private void Update()
        {
            if (Around == null) return;
            float w = Around.rect.width, h = Around.rect.height, all = 2f * (w + h);
            if (all <= 0f) return;
            float d = Time.unscaledTime / Period % 1f * all;
            Vector2 p = d < w ? new Vector2(d - w / 2f, h / 2f)
                : d < w + h ? new Vector2(w / 2f, h / 2f - (d - w))
                : d < 2f * w + h ? new Vector2(w / 2f - (d - w - h), -h / 2f)
                : new Vector2(-w / 2f, -h / 2f + (d - 2f * w - h));
            ((RectTransform)transform).anchoredPosition = p;
        }
    }
}
