using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>
    /// 긴 카드 목록 (2026-12-31 사용자 "부대 탭 들어올 때 딜레이"): 높이를 미리 아는 카드를 자리만 잡아 두고, 화면에 보이는 것부터 만든다.
    /// 위아래로 조금 더는 프레임마다 하나씩 미리 만들고, 멀리 지나간 카드는 지운다 — 장수가 1,000명이어도 만들어 두는 카드는 스무 장 남짓.
    /// </summary>
    public sealed class LazyCards : MonoBehaviour
    {
        /// <summary>미리 만들어 두는 거리 · 지우는 거리 (화면 밖으로, 픽셀).</summary>
        private const float Ahead = 1000f, Keep = 3000f;

        private float[] _top;
        private float[] _height;
        private RectTransform[] _made;
        private Action<int, RectTransform> _build;
        private RectTransform _rt, _viewport;
        private readonly List<int> _alive = new List<int>();
        private static readonly Vector3[] Corners = new Vector3[4];

        /// <summary>세로 목록(ScrollList content)에 카드 자리 count개를 넣는다. build(i, 자리) = 자리에 카드 하나를 그린다 (높이 = height(i)).</summary>
        public static LazyCards Add(RectTransform list, int count, float gap, Func<int, float> height, Action<int, RectTransform> build)
        {
            var rt = Ui.Rect(list, "LazyCards");
            var lazy = rt.gameObject.AddComponent<LazyCards>();
            lazy._rt = rt;
            lazy._viewport = list.GetComponentInParent<ScrollRect>().viewport;
            lazy._build = build;
            lazy._top = new float[count];
            lazy._height = new float[count];
            lazy._made = new RectTransform[count];
            float y = 0f;
            for (int i = 0; i < count; i++) { lazy._top[i] = y; lazy._height[i] = height(i); y += lazy._height[i] + gap; }
            Ui.Size(rt, Mathf.Max(0f, y - gap));
            return lazy;
        }

        private void LateUpdate()
        {
            if (_viewport == null || _top.Length == 0) return;
            _viewport.GetWorldCorners(Corners);
            float edge = _rt.rect.yMax;
            float from = edge - _rt.InverseTransformPoint(Corners[1]).y, to = edge - _rt.InverseTransformPoint(Corners[0]).y;

            for (int k = _alive.Count - 1; k >= 0; k--)
            {
                int i = _alive[k];
                if (_top[i] + _height[i] >= from - Keep && _top[i] <= to + Keep) continue;
                Destroy(_made[i].gameObject);
                _made[i] = null;
                _alive.RemoveAt(k);
            }

            // 보이는 것은 바로 모두, 화면 밖 가까운 것은 한 프레임에 하나 (아래 먼저)
            int first = FirstBelow(from), spare = -1;
            for (int i = first; i < _top.Length && _top[i] <= to + Ahead; i++)
            {
                if (_made[i] != null) continue;
                if (_top[i] < to) Make(i);
                else { spare = i; break; }
            }
            if (spare < 0)
                for (int i = first - 1; i >= 0 && _top[i] + _height[i] >= from - Ahead; i--)
                    if (_made[i] == null) { spare = i; break; }
            if (spare >= 0) Make(spare);
        }

        /// <summary>아래 끝이 y보다 아래인 첫 카드.</summary>
        private int FirstBelow(float y)
        {
            int lo = 0, hi = _top.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (_top[mid] + _height[mid] > y) hi = mid; else lo = mid + 1;
            }
            return lo;
        }

        private void Make(int i)
        {
            var host = Ui.Rect(_rt, "Card" + i);
            host.anchorMin = new Vector2(0f, 1f); host.anchorMax = new Vector2(1f, 1f); host.pivot = new Vector2(0.5f, 1f);
            host.sizeDelta = new Vector2(0f, _height[i]);
            host.anchoredPosition = new Vector2(0f, -_top[i]);
            _made[i] = host;
            _alive.Add(i);
            _build(i, host);
        }
    }
}
