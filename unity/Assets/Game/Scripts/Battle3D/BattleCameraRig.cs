using UnityEngine;

namespace Game.Unity.Battle3D
{
    /// <summary>
    /// 고정 쿼터뷰 카메라 (battle.md 4장, 확정): 각도 고정·회전 없음, 끌기로 이동, 확대·축소, 군단으로 이동.
    /// 보는 중심(Focus)은 전장 안으로 제한한다. 화면 표시 전용이며 규칙과 무관하다.
    /// </summary>
    public sealed class BattleCameraRig
    {
        public const float Pitch = 52f;
        public const float MinDistance = 8f;
        public const float MaxDistance = 70f;

        private readonly float _width;
        private readonly float _depth;

        public Camera Camera { get; }
        public Vector3 Focus { get; private set; }
        public float Distance { get; private set; } = 26f;
        /// <summary>가장 멀리 (기본 MaxDistance, 맵 보기는 맵 전체가 보이게 더 멀리).</summary>
        public float MaxZoomOut { get; set; } = MaxDistance;

        /// <summary>맵 밖을 보여 줄 수 있는 너비 (칸, B8).</summary>
        public const float EdgeMargin = 4f;

        public BattleCameraRig(Camera camera, float fieldWidth, float fieldDepth)
        {
            Camera = camera;
            _width = fieldWidth;
            _depth = fieldDepth;
            Camera.transform.rotation = Quaternion.Euler(Pitch, 0f, 0f);
            Focus = new Vector3(fieldWidth / 2f, 0f, fieldDepth / 2f);
            Apply();
        }

        /// <summary>전체 보기 중 (2026-12-03 사용자: 당구대처럼 전장 전체를 한 화면에) — 위에서 수직으로, 전장 + 여유가 화면에 꼭 맞는 거리.</summary>
        public bool Overview { get; private set; }
        private Vector3 _savedFocus;
        private float _savedDistance;
        /// <summary>전체 보기에서 전장 둘레 여유 (칸).</summary>
        public const float OverviewMargin = 3f;

        /// <summary>전체 보기 켜고 끄기. 끄면 켜기 전 자리 · 거리로 돌아간다.</summary>
        public void SetOverview(bool on)
        {
            if (on == Overview) return;
            if (on)
            {
                _savedFocus = Focus; _savedDistance = Distance;
                Overview = true;
                Camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // 위가 적 쪽(+z) 그대로
                Focus = new Vector3(_width / 2f, 0f, _depth / 2f);
                var r = Camera.pixelRect;
                float aspect = r.height > 1f ? r.width / r.height : Camera.aspect;
                float tan = Mathf.Tan(Camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                Distance = Mathf.Max((_depth / 2f + OverviewMargin) / tan, (_width / 2f + OverviewMargin) / (tan * Mathf.Max(0.1f, aspect)));
                Camera.farClipPlane = Mathf.Max(Camera.farClipPlane, Distance + 60f);
                Place();
                return;
            }
            Overview = false;
            Camera.transform.rotation = Quaternion.Euler(Pitch, 0f, 0f);
            Focus = _savedFocus; Distance = _savedDistance;
            Apply();
        }

        /// <summary>다른 카메라 조작(장수로 이동 · 확대 등)이 오면 전체 보기를 먼저 끈다.</summary>
        private void LeaveOverview() { if (Overview) SetOverview(false); }

        public void LookAt(Vector3 point)
        {
            LeaveOverview();
            Focus = point;
            Apply();
        }

        /// <summary>손가락 아래 땅이 손가락을 따라오도록 옮긴다.</summary>
        public void Pan(Vector2 fromScreen, Vector2 toScreen)
        {
            if (Overview) return; // 전체 보기는 그 자리 그대로
            if (!Ground(fromScreen, 0f, out var a) || !Ground(toScreen, 0f, out var b)) return;
            Focus += a - b;
            Apply();
        }

        /// <summary>거리를 정해서 (최소~최대 안으로).</summary>
        public void SetDistance(float distance)
        {
            LeaveOverview();
            Distance = Mathf.Clamp(distance, MinDistance, MaxZoomOut);
            Apply();
        }

        /// <param name="factor">1보다 크면 가까이.</param>
        public void Zoom(float factor)
        {
            if (factor <= 0f) return;
            if (Overview) { if (factor > 1f) SetOverview(false); return; } // 전체 보기에서 확대하면 원래 시점으로
            Distance = Mathf.Clamp(Distance / factor, MinDistance, MaxZoomOut);
            Apply();
        }

        /// <summary>화면 위치 → 높이 height인 수평면 위의 점.</summary>
        public bool Ground(Vector2 screen, float height, out Vector3 point)
        {
            var ray = Camera.ScreenPointToRay(new Vector3(screen.x, screen.y, 0f));
            point = default;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float t = (height - ray.origin.y) / ray.direction.y;
            if (t < 0f) return false;
            point = ray.origin + ray.direction * t;
            return true;
        }

        /// <summary>화면 영역·확대가 바뀐 뒤 다시 맞춘다.</summary>
        public void Refresh() { if (Overview) { Overview = false; SetOverview(true); return; } Apply(); }

        private void Apply()
        {
            Focus = new Vector3(Mathf.Clamp(Focus.x, 0f, _width), 0f, Mathf.Clamp(Focus.z, 0f, _depth));
            Place();
            // 전장 끝이 화면 안쪽으로 들어오면(맵 밖 빈 공간이 보이면) 그만큼 안으로 민다.
            // 화면이 전장보다 넓으면 가운데에 둔다. 화면 위·아래 가운데 지점이 바닥에 닿는 곳으로 잰다.
            var r = Camera.pixelRect;
            if (r.height < 2f || r.width < 2f) return;
            if (!Ground(new Vector2(r.center.x, r.yMin + 1f), 0f, out var bottom) || !Ground(new Vector2(r.center.x, r.yMax - 1f), 0f, out var top)) return;
            // 가장자리 여유 (B8): 맵 끝에 선 군단(대개 총대장)을 가까이 볼 때 화면 가장자리 UI 밑으로 밀려나지 않게, 맵 밖을 조금은 보여 준다
            float m = EdgeMargin;
            float dz = 0f;
            if (top.z - bottom.z >= _depth + 2f * m) dz = _depth / 2f - (top.z + bottom.z) / 2f;
            else if (bottom.z < -m) dz = -m - bottom.z;
            else if (top.z > _depth + m) dz = _depth + m - top.z;
            float dx = 0f;
            if (Ground(new Vector2(r.xMin + 1f, r.center.y), 0f, out var left) && Ground(new Vector2(r.xMax - 1f, r.center.y), 0f, out var right))
            {
                if (right.x - left.x >= _width + 2f * m) dx = _width / 2f - (left.x + right.x) / 2f;
                else if (left.x < -m) dx = -m - left.x;
                else if (right.x > _width + m) dx = _width + m - right.x;
            }
            if (dx == 0f && dz == 0f) return;
            Focus += new Vector3(dx, 0f, dz);
            Place();
        }

        private void Place() => Camera.transform.position = Focus - Camera.transform.forward * Distance;
    }
}
