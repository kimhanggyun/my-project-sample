using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>
    /// 모집 연출의 빛 가루 · 퍼지는 고리 · 빛살을 한 장에 그린다 (가루마다 오브젝트를 만들지 않게). 자리는 판 가운데가 (0,0)인 화면 단위.
    /// 화면 연출만 (규칙과 무관), 시간은 화면 시간(unscaled).
    /// </summary>
    public sealed class GachaFx : MaskableGraphic
    {
        private struct Dot { public Vector2 At, Speed; public float Age, Life, Size, Fall; public Color Color; }
        private struct Wave { public Vector2 At; public float Radius, Speed, Alpha; public Color Color; }

        private const int MaxDots = 700;
        private const float RayLength = 1260f;
        private static readonly Vector2 Mid = new Vector2(0.5f, 0.5f);

        private readonly List<Dot> _dots = new List<Dot>();
        private readonly List<Wave> _waves = new List<Wave>();
        private float _rayAlpha, _rayTo, _turn;
        private Vector2 _rayAt;
        private Color _rayColor;

        public override Texture mainTexture => UiShapes.Circle.texture;

        public void Spawn(Vector2 at, Vector2 speed, float life, float size, Color color, float fall = 0f)
        {
            if (_dots.Count < MaxDots) _dots.Add(new Dot { At = at, Speed = speed, Life = life, Size = size, Color = color, Fall = fall });
        }

        /// <summary>사방으로 터지는 가루 + 퍼지는 고리. power = 60분의 1초에 가는 거리.</summary>
        public void Burst(Vector2 at, Color color, int count, float power)
        {
            for (int i = 0; i < count; i++)
            {
                float a = Random.value * Mathf.PI * 2f, v = Random.Range(power * 0.25f, power);
                Spawn(at, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * v, Random.Range(28f, 65f), Random.Range(3f, 9.6f), color, 0.15f);
            }
            _waves.Add(new Wave { At = at, Radius = 30f, Speed = power * 1.5f, Alpha = 1f, Color = color });
        }

        /// <summary>빛살을 to(0 = 끔)까지 서서히.</summary>
        public void Rays(Vector2 at, Color color, float to) { _rayAt = at; _rayColor = color; _rayTo = to; }
        public void RaysOff() => _rayTo = 0f;

        private void Update()
        {
            bool busy = _dots.Count > 0 || _waves.Count > 0 || _rayAlpha > 0.01f || _rayTo > 0f;
            if (!busy) return;
            float f = Mathf.Min(3f, Time.unscaledDeltaTime * 60f); // 60분의 1초가 1
            _turn += Time.unscaledDeltaTime * 22f;
            _rayAlpha = Mathf.Lerp(_rayAlpha, _rayTo, 1f - Mathf.Pow(0.92f, f));
            for (int i = _dots.Count - 1; i >= 0; i--)
            {
                var d = _dots[i];
                d.Age += f;
                if (d.Age >= d.Life) { _dots[i] = _dots[_dots.Count - 1]; _dots.RemoveAt(_dots.Count - 1); continue; }
                d.At += d.Speed * f;
                d.Speed.y -= d.Fall * f;
                if (d.Fall > 0f) d.Speed.x *= Mathf.Pow(0.97f, f);
                _dots[i] = d;
            }
            for (int i = _waves.Count - 1; i >= 0; i--)
            {
                var w = _waves[i];
                w.Radius += w.Speed * f;
                w.Alpha *= Mathf.Pow(0.91f, f);
                if (w.Alpha < 0.02f) { _waves.RemoveAt(i); continue; }
                _waves[i] = w;
            }
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_rayAlpha > 0.01f)
                for (int i = 0; i < 16; i++)
                {
                    float a = (_turn + i * 22.5f) * Mathf.Deg2Rad;
                    Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), side = new Vector2(-dir.y, dir.x);
                    Color c = _rayColor; c.a = _rayAlpha * (i % 2 == 0 ? 0.25f : 0.5f);
                    Color end = c; end.a = 0f;
                    Quad(vh, _rayAt - side * 15f, _rayAt + side * 15f, _rayAt + dir * RayLength + side * 114f, _rayAt + dir * RayLength - side * 114f, c, end);
                }
            foreach (var w in _waves)
            {
                const int Parts = 40;
                float half = 10f * w.Alpha;
                Color c = w.Color; c.a = w.Alpha;
                for (int i = 0; i < Parts; i++)
                {
                    float a = i * Mathf.PI * 2f / Parts, b = (i + 1) * Mathf.PI * 2f / Parts;
                    Vector2 p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), q = new Vector2(Mathf.Cos(b), Mathf.Sin(b));
                    Quad(vh, w.At + p * (w.Radius - half), w.At + q * (w.Radius - half), w.At + q * (w.Radius + half), w.At + p * (w.Radius + half), c, c);
                }
            }
            foreach (var d in _dots)
            {
                Color c = d.Color; c.a = 1f - d.Age / d.Life;
                Color halo = c; halo.a *= 0.28f;
                Spot(vh, d.At, d.Size * 2.8f, halo);
                Spot(vh, d.At, d.Size, c);
            }
        }

        /// <summary>한 색으로 찬 네모 (그림의 가운데 흰 점만 쓴다). 앞 두 점 = from, 뒤 두 점 = to 색.</summary>
        private static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color from, Color to)
        {
            int n = vh.currentVertCount;
            vh.AddVert(a, from, Mid); vh.AddVert(b, from, Mid); vh.AddVert(c, to, Mid); vh.AddVert(d, to, Mid);
            vh.AddTriangle(n, n + 1, n + 2); vh.AddTriangle(n, n + 2, n + 3);
        }

        private static void Spot(VertexHelper vh, Vector2 at, float r, Color color)
        {
            int n = vh.currentVertCount;
            vh.AddVert(at + new Vector2(-r, -r), color, new Vector2(0f, 0f)); vh.AddVert(at + new Vector2(-r, r), color, new Vector2(0f, 1f));
            vh.AddVert(at + new Vector2(r, r), color, new Vector2(1f, 1f)); vh.AddVert(at + new Vector2(r, -r), color, new Vector2(1f, 0f));
            vh.AddTriangle(n, n + 1, n + 2); vh.AddTriangle(n, n + 2, n + 3);
        }
    }
}
