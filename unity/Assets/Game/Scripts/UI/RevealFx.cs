using System.Collections.Generic;
using UnityEngine;

namespace Game.Unity.UI
{
    /// <summary>
    /// 줄이 위에서부터 차례로 미끄러져 들어오고(투명 → 보임), 반짝임 띠가 정한 줄 위를 되풀이해 지나간다 (모집 확률 팝업, 2026-12-01 사용자 "화려하게").
    /// 화면 연출만, 시간은 화면 시간(unscaled).
    /// </summary>
    public sealed class RevealFx : MonoBehaviour
    {
        public readonly List<CanvasGroup> Rows = new List<CanvasGroup>();
        /// <summary>반짝임 띠 (그 줄 안에서 왼쪽 → 오른쪽), 띠가 지나는 줄 너비.</summary>
        public readonly List<(RectTransform band, float width)> Shines = new List<(RectTransform, float)>();
        public float Stagger = 0.06f, Duration = 0.28f, Slide = 70f;

        private float _t;
        private readonly List<float> _baseX = new List<float>();
        private bool _ready;
        private int _frames;

        private void LateUpdate()
        {
            if (!_ready)
            {
                // 첫 프레임은 줄 배치(레이아웃)가 아직이라 자리를 읽지 않고 숨기기만
                if (_frames++ == 0) { foreach (var g in Rows) if (g != null) g.alpha = 0f; return; }
                foreach (var g in Rows) _baseX.Add(g != null ? ((RectTransform)g.transform).anchoredPosition.x : 0f);
                _ready = true;
            }
            _t += Time.unscaledDeltaTime;
            for (int i = 0; i < Rows.Count; i++)
            {
                var g = Rows[i];
                if (g == null) continue;
                float k = Mathf.Clamp01((_t - i * Stagger) / Duration);
                float e = 1f - (1f - k) * (1f - k);
                g.alpha = e;
                var rt = (RectTransform)g.transform;
                var pos = rt.anchoredPosition;
                pos.x = _baseX[i] + (1f - e) * Slide;
                rt.anchoredPosition = pos;
            }
            foreach (var (band, width) in Shines)
            {
                if (band == null) continue;
                float p = Mathf.Repeat(_t * 0.45f, 1.6f) / 1.6f;
                var pos = band.anchoredPosition;
                pos.x = -160f + p * (width + 320f);
                band.anchoredPosition = pos;
            }
        }
    }
}
