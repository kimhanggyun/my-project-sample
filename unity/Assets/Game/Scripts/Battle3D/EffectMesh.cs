using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Unity.Battle3D
{
    /// <summary>
    /// 전투 효과 그림판: 불꽃 · 먼지 · 꼬리 · 조준선처럼 반투명한 조각을 매 프레임 한 메시에 모아 한 번에 그린다 (그리기 호출 1번).
    /// 조각은 모두 네모 하나이고, 모양은 코드로 만든 작은 그림 (칸 8개)에서 고른다. 색은 꼭짓점 색 (Tint로 미리 바꾼 값).
    /// </summary>
    public sealed class EffectMesh
    {
        /// <summary>그림 칸: 뿌연 덩이 · 꽉 찬 원 · 고리 · 불꽃 · 베기 자국 · 빈틈없는 면 (선 · 띠).</summary>
        public enum Shape { Soft, Disc, Ring, Flame, Slash, Solid }

        /// <summary>한 프레임 조각 한도 (꼭짓점 번호가 16비트라 16,000까지). 넘으면 그 프레임은 더 그리지 않는다.</summary>
        private const int MaxQuads = 4000;
        private const int CellSize = 64, Columns = 4, Rows = 2;

        private readonly List<Vector3> _verts = new List<Vector3>(4096);
        private readonly List<Vector2> _uvs = new List<Vector2>(4096);
        private readonly List<Color> _colors = new List<Color>(4096);
        private readonly ushort[] _indices = new ushort[MaxQuads * 6];
        private readonly Mesh _mesh;
        private readonly Material _material;
        private readonly Texture2D _atlas;
        private readonly Bounds _bounds;
        private Vector3 _right = Vector3.right, _up = Vector3.up, _forward = Vector3.forward;

        public int Quads => _verts.Count / 4;

        public EffectMesh(Bounds bounds)
        {
            _bounds = bounds;
            _mesh = new Mesh { name = "BattleEffects" };
            _mesh.MarkDynamic();
            for (int q = 0; q < MaxQuads; q++)
            {
                int v = q * 4, i = q * 6;
                _indices[i] = (ushort)v; _indices[i + 1] = (ushort)(v + 1); _indices[i + 2] = (ushort)(v + 2);
                _indices[i + 3] = (ushort)v; _indices[i + 4] = (ushort)(v + 2); _indices[i + 5] = (ushort)(v + 3);
            }
            _atlas = BuildAtlas();
            var template = Resources.Load<Material>("Materials/GameEffect");
            if (template == null) { Debug.LogWarning("GameEffect 재질이 없어 전투 효과를 그리지 않습니다."); return; }
            _material = new Material(template);
            _material.SetTexture("_BaseMap", _atlas);
        }

        public void Destroy()
        {
            Object.Destroy(_mesh);
            Object.Destroy(_atlas);
            if (_material != null) Object.Destroy(_material);
        }

        /// <summary>꼭짓점 색으로 쓸 값: 프로젝트가 선형 색 공간이라 미리 바꿔 둔다.</summary>
        public static Color Tint(float r, float g, float b) => new Color(r, g, b, 1f).linear;

        public static Color Fade(Color c, float alpha) => new Color(c.r, c.g, c.b, c.a * alpha);

        public void Begin(Camera camera)
        {
            _verts.Clear(); _uvs.Clear(); _colors.Clear();
            var t = camera.transform;
            _right = t.right; _up = t.up; _forward = t.forward;
        }

        public void Draw(Camera camera)
        {
            if (_material == null || _verts.Count == 0) return;
            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetColors(_colors);
            _mesh.SetIndices(_indices, 0, Quads * 6, MeshTopology.Triangles, 0, false);
            _mesh.bounds = _bounds;
            Graphics.RenderMesh(new RenderParams(_material) { camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = _bounds }, _mesh, 0, Matrix4x4.identity);
        }

        // ---- 조각 ----

        /// <summary>네모 하나 (a 왼아래 · b 왼위 · c 오른위 · d 오른아래).</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Shape shape, Color colorAb, Color colorCd)
        {
            if (Quads >= MaxQuads) return;
            _verts.Add(a); _verts.Add(b); _verts.Add(c); _verts.Add(d);
            _colors.Add(colorAb); _colors.Add(colorAb); _colors.Add(colorCd); _colors.Add(colorCd);
            int k = (int)shape;
            float u0 = k % Columns / (float)Columns, v0 = k / Columns / (float)Rows;
            float u1 = u0 + 1f / Columns, v1 = v0 + 1f / Rows;
            const float insetU = 0.5f / (CellSize * Columns), insetV = 0.5f / (CellSize * Rows); // 옆 칸이 가장자리에 번지지 않게 반 픽셀 안쪽
            u0 += insetU; u1 -= insetU; v0 += insetV; v1 -= insetV;
            if (shape == Shape.Solid) { u0 = u1 = (u0 + u1) * 0.5f; v0 = v1 = (v0 + v1) * 0.5f; }
            _uvs.Add(new Vector2(u0, v0)); _uvs.Add(new Vector2(u0, v1)); _uvs.Add(new Vector2(u1, v1)); _uvs.Add(new Vector2(u1, v0));
        }

        /// <summary>
        /// 카메라를 보는 덩이. 아래 절반이 땅에 잘리지 않게 반지름만큼 카메라 쪽으로 당겨 그린다 (화면 자리는 그대로).
        /// </summary>
        public void Blob(Vector3 center, float size, Color color, Shape shape = Shape.Soft, float degrees = 0f, float stretch = 1f)
        {
            float a = degrees * Mathf.Deg2Rad, half = size * 0.5f;
            var x = (_right * Mathf.Cos(a) + _up * Mathf.Sin(a)) * (half * stretch);
            var y = (_up * Mathf.Cos(a) - _right * Mathf.Sin(a)) * half;
            center -= _forward * (half * 0.85f);
            Quad(center - x - y, center - x + y, center + x + y, center + x - y, shape, color, color);
        }

        /// <summary>땅 위 한 점에서 위로 서는 조각 (불꽃): 밑은 그 자리, 끝은 lean만큼 옆으로.</summary>
        public void Standing(Vector3 foot, float width, float height, float lean, Shape shape, Color color)
        {
            var x = _right * (width * 0.5f);
            var top = foot + _up * height + _right * lean;
            Quad(foot - x, top - x, top + x, foot + x, shape, color, color);
        }

        /// <summary>땅에 눕힌 조각 (고리 · 그을음).</summary>
        public void Flat(Vector3 center, float size, Shape shape, Color color)
        {
            float h = size * 0.5f;
            Quad(center + new Vector3(-h, 0f, -h), center + new Vector3(-h, 0f, h), center + new Vector3(h, 0f, h), center + new Vector3(h, 0f, -h), shape, color, color);
        }

        /// <summary>두 점을 잇는 띠 (카메라를 봄): 끝마다 너비 · 색이 다를 수 있다 (꼬리).</summary>
        public void Ribbon(Vector3 a, Vector3 b, float widthA, float widthB, Color colorA, Color colorB)
        {
            var side = Vector3.Cross(b - a, _forward);
            float len = side.magnitude;
            if (len < 1e-6f) return;
            side /= len;
            Quad(a - side * (widthA * 0.5f), a + side * (widthA * 0.5f), b + side * (widthB * 0.5f), b - side * (widthB * 0.5f), Shape.Solid, colorA, colorB);
        }

        /// <summary>from에서 to를 가리키는 세모 (화살촉).</summary>
        public void Arrowhead(Vector3 tip, Vector3 direction, float length, float width, Color color)
        {
            var side = Vector3.Cross(direction, _forward);
            float len = side.magnitude;
            if (len < 1e-6f) return;
            side *= width * 0.5f / len;
            var back = tip - direction.normalized * length;
            Quad(back - side, back + side, tip, tip, Shape.Solid, color, color);
        }

        // ---- 그림 (코드로 만듦) ----

        private static Texture2D BuildAtlas()
        {
            int w = CellSize * Columns, h = CellSize * Rows;
            var px = new Color32[w * h];
            for (int cell = 0; cell < Columns * Rows; cell++)
                for (int y = 0; y < CellSize; y++)
                    for (int x = 0; x < CellSize; x++)
                    {
                        float u = (x + 0.5f) / CellSize * 2f - 1f, v = (y + 0.5f) / CellSize * 2f - 1f;
                        byte alpha = (byte)(Mathf.Clamp01(AlphaAt((Shape)cell, u, v)) * 255f);
                        px[(cell / Columns * CellSize + y) * w + cell % Columns * CellSize + x] = new Color32(255, 255, 255, alpha);
                    }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "BattleEffectAtlas", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>칸 안 자리 (-1~1)의 진하기. 이웃 칸이 번지지 않게 가장자리는 늘 0 (Solid 빼고).</summary>
        private static float AlphaAt(Shape shape, float u, float v)
        {
            float r = Mathf.Sqrt(u * u + v * v);
            const float edge = 0.07f; // 가장자리 부드럽게 (약 2픽셀)
            switch (shape)
            {
                case Shape.Soft: { float t = Mathf.Clamp01(1f - r / 0.95f); return t * t * (3f - 2f * t); }
                case Shape.Disc: return (0.92f - r) / edge;
                case Shape.Ring: return Mathf.Min((0.92f - r) / edge, (r - 0.7f) / edge);
                case Shape.Flame:
                {
                    // 물방울: 아래는 둥글고 위로 갈수록 뾰족
                    float t = (v + 0.92f) / 1.84f;
                    if (t <= 0f || t >= 1f) return 0f;
                    float half = 0.8f * Mathf.Sqrt(Mathf.Clamp01(t / 0.32f) * (2f - Mathf.Clamp01(t / 0.32f))) * Mathf.Pow(Mathf.Clamp01((1f - t) / 0.68f), 0.85f);
                    return (half - Mathf.Abs(u)) / (edge * 1.4f);
                }
                case Shape.Slash:
                {
                    // 초승달: 큰 원에서 조금 옮긴 원을 뺀 모양
                    float inner = Mathf.Sqrt((u + 0.22f) * (u + 0.22f) + (v + 0.12f) * (v + 0.12f));
                    return Mathf.Min((0.92f - r) / edge, (inner - 0.8f) / edge);
                }
                default: return 1f;
            }
        }
    }
}
