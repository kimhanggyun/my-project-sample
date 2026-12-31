using Game.Battle.Model.Crowd;
using Game.Foundation.Math;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>
    /// 진형 아이콘 (R-141, 2026-11-22 사용자: 이름 대신 모양으로): 규칙이 만드는 실제 대열 자리를 점으로 찍는다 (앞 = 위).
    /// 그림 파일 없이 코드로 — 진형 모양을 바꾸면 아이콘도 따라 바뀐다.
    /// </summary>
    public static class FormationIcon
    {
        private const int Dots = 28;

        /// <summary>그림 한 변의 픽셀 (화면 크기의 두 배 — 폰에서 또렷하게).</summary>
        private const int Sharp = 2;
        private static readonly System.Collections.Generic.Dictionary<string, Sprite> Cache = new System.Collections.Generic.Dictionary<string, Sprite>();

        /// <param name="size">아이콘 한 변 (픽셀, 가운데에 놓임).</param>
        public static RectTransform Add(Transform parent, string formation, Color color, float size = 60f, float dot = 6f)
        {
            var root = Ui.Rect(parent, "FormationIcon");
            root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(size, size);
            var img = root.gameObject.AddComponent<Image>();
            img.sprite = Picture(formation, size, dot);
            img.color = color;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return root;
        }

        /// <summary>
        /// 점을 찍은 흰 그림 한 장 (진형 · 크기마다 한 번만 만들어 같이 씀, 색은 Image.color). 예전에는 점 28개가 저마다 화면 조각이라
        /// 부대 탭이 장수 35명에 9,800개를 만드느라 1초 넘게 멈췄다 (2026-12-31).
        /// </summary>
        private static Sprite Picture(string formation, float size, float dot)
        {
            string key = formation + "|" + size + "|" + dot;
            if (Cache.TryGetValue(key, out var made) && made != null) return made;
            var slots = CrowdFormations.Slots(formation, Dots, Fix.OneValue, 12, CrowdFormations.DefaultRows); // 아이콘은 작은 길이로 (모양이 보이게, R-157)
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach (var s in slots)
            {
                float x = (float)s.X.ToDisplayDouble(), y = (float)s.Y.ToDisplayDouble();
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
            float span = Mathf.Max(1f, Mathf.Max(maxX - minX, maxY - minY));
            float cx = (minX + maxX) / 2f, cy = (minY + maxY) / 2f;
            // 줄 사이가 너무 붙으면 1줄 · 2줄 · 두툼이 같아 보임 (캡처 39b) → 앞뒤(위아래)는 줄 사이 최소 dot × 1.6 픽셀
            float unitX = size * 0.9f / span;
            float unitY = Mathf.Min(Mathf.Max(unitX, dot * 1.6f), size * 0.9f / Mathf.Max(0.01f, maxY - minY));

            int n = Mathf.CeilToInt(size) * Sharp;
            float scale = n / size, half = dot * scale / 2f;
            var alpha = new float[n * n];
            foreach (var s in slots)
            {
                float px = n / 2f + ((float)s.X.ToDisplayDouble() - cx) * unitX * scale, py = n / 2f + ((float)s.Y.ToDisplayDouble() - cy) * unitY * scale;
                for (int y = Mathf.Max(0, Mathf.FloorToInt(py - half)); y < Mathf.Min(n, Mathf.CeilToInt(py + half)); y++)
                    for (int x = Mathf.Max(0, Mathf.FloorToInt(px - half)); x < Mathf.Min(n, Mathf.CeilToInt(px + half)); x++)
                    {
                        // 네모 점이 그 픽셀을 덮는 넓이
                        float w = Mathf.Min(x + 1, px + half) - Mathf.Max(x, px - half), h = Mathf.Min(y + 1, py + half) - Mathf.Max(y, py - half);
                        alpha[y * n + x] = Mathf.Max(alpha[y * n + x], Mathf.Clamp01(w * h));
                    }
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[n * n];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, (byte)(alpha[i] * 255f));
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Cache[key] = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
