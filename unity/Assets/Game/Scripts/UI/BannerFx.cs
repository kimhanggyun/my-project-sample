using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>
    /// 모집 배너 움직임 (2026-12-01 사용자 "화려하게 · 애니메이션"): 뒤 빛살이 천천히 돌고, 가운데 장수가 살짝 떠오르며, 후광이 숨 쉬듯 밝아지고, 빛 가루가 위로 날린다.
    /// 화면 연출만 (규칙과 무관), 시간은 화면 시간(unscaled).
    /// </summary>
    public sealed class BannerFx : MonoBehaviour
    {
        public RectTransform Rays;
        public RectTransform Hero;
        public Image Glow;
        public readonly List<(RectTransform rt, Image img, float speed, float phase)> Sparks = new List<(RectTransform, Image, float, float)>();
        public float Height = 380f;

        private Vector2 _heroBase;
        private float _t;

        private void Start()
        {
            if (Hero != null) _heroBase = Hero.anchoredPosition;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _t += dt;
            if (Rays != null) Rays.localRotation = Quaternion.Euler(0f, 0f, -_t * 8f);
            if (Hero != null)
            {
                Hero.anchoredPosition = _heroBase + new Vector2(0f, Mathf.Sin(_t * 1.6f) * 7f);
                float s = 1f + Mathf.Sin(_t * 1.6f + 1f) * 0.02f;
                Hero.localScale = new Vector3(s, s, 1f);
            }
            if (Glow != null)
            {
                var c = Glow.color;
                c.a = 0.35f + 0.2f * (0.5f + 0.5f * Mathf.Sin(_t * 2.2f));
                Glow.color = c;
            }
            foreach (var (rt, img, speed, phase) in Sparks)
            {
                float p = Mathf.Repeat(_t * speed + phase, 1f);
                var pos = rt.anchoredPosition;
                pos.y = -Height + p * Height;
                rt.anchoredPosition = pos;
                var c = img.color;
                c.a = Mathf.Sin(p * Mathf.PI) * 0.9f;
                img.color = c;
            }
        }
    }
}
