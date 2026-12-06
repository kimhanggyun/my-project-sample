using System.Collections.Generic;
using Game.Unity.Battle3D;
using Game.Unity.Boot;
using UnityEngine;

namespace Game.Unity.UI
{
    /// <summary>
    /// 장수 초상을 3D 모형으로 바로 찍는다 (2026-12-03 사용자 "장수 1000명 얼굴 — 3D 모형으로 찍기").
    /// 그림 파일 1000장 대신 앱이 처음 보일 때 한 장씩 찍어 기억한다 — 저장소 · 앱 용량이 늘지 않고, 생김새를 고치면 초상도 따라 바뀐다.
    /// 모습 = <see cref="GeneralLooks"/> (장수 id로 정해짐: 등급 · 성향 차림 + 얼굴), 앞에서 조금 비스듬히 가슴 위까지, 배경 = 등급 색 한지.
    /// 그린 그림(Resources/Art/portraits/{id}.png)이 있으면 그것이 먼저 (<see cref="Portrait"/>).
    /// 찍은 그림은 압축해서 (한 장 약 18KB) 앱이 켜져 있는 동안 모두 기억한다 — 1000명을 다 봐도 약 18MB. 화면에 걸린 그림을 지우지 않으려고 버리지 않는다.
    /// </summary>
    public static class GeneralPortraits
    {
        /// <summary>그림 한 변 (화면 초상은 크게 써도 약 200).</summary>
        public const int Size = 192;
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        private static readonly HashSet<string> Failed = new HashSet<string>();

        /// <summary>이미 찍어 둔 초상 (없으면 null — 찍지 않는다).</summary>
        public static Sprite Kept(string generalId) => generalId != null && Cache.TryGetValue(generalId, out var s) ? s : null;

        /// <summary>찍을 줄: 장수 id → 찍히면 부를 것들 (같은 장수는 한 번만 찍는다).</summary>
        private static readonly List<string> Queue = new List<string>();
        private static readonly Dictionary<string, List<System.Action<Sprite>>> Waiting = new Dictionary<string, List<System.Action<Sprite>>>();
        private static GameContext _queueCtx;
        /// <summary>한 프레임에 찍는 데 쓰는 시간 한도 (ms). 적어도 한 장은 찍는다.</summary>
        private const double FrameBudgetMs = 8.0;
        private static readonly System.Diagnostics.Stopwatch Clock = new System.Diagnostics.Stopwatch();

        /// <summary>
        /// 줄에 세운다 (2026-12-06 사용자 "장수가 1천 명 가까이 되면?": 목록을 열 때 처음 보는 초상을 한꺼번에 찍어 멈추던 것 → 프레임마다 나눠).
        /// 이미 있으면 바로 부르고, 찍을 수 없는 장수면 null로 부른다. 줄은 <see cref="Pump"/>가 비운다.
        /// </summary>
        public static void Request(GameContext ctx, string generalId, System.Action<Sprite> done)
        {
            if (ctx == null || string.IsNullOrEmpty(generalId) || Failed.Contains(generalId)) { done?.Invoke(null); return; }
            var kept = Kept(generalId);
            if (kept != null) { done?.Invoke(kept); return; }
            _queueCtx = ctx;
            if (!Waiting.TryGetValue(generalId, out var list)) { Waiting[generalId] = list = new List<System.Action<Sprite>>(); Queue.Add(generalId); }
            if (done != null) list.Add(done);
        }

        /// <summary>매 프레임 (GameApp): 시간 한도 안에서 줄 앞부터 찍고 기다리던 곳에 알린다.</summary>
        public static void Pump()
        {
            if (Queue.Count == 0 || _queueCtx == null) return;
            Clock.Restart();
            int n = 0;
            while (Queue.Count > 0 && (n == 0 || Clock.Elapsed.TotalMilliseconds < FrameBudgetMs))
            {
                string id = Queue[0];
                Queue.RemoveAt(0);
                var s = For(_queueCtx, id);
                n++;
                if (!Waiting.TryGetValue(id, out var list)) continue;
                Waiting.Remove(id);
                foreach (var cb in list)
                {
                    try { cb(s); } catch (System.Exception e) { Debug.LogWarning("초상 바꾸기 실패: " + e.Message); }
                }
            }
        }

        /// <summary>그 장수의 초상 (바로 찍음). 장수 정의가 없거나 찍을 수 없으면 null (기본 그림).</summary>
        public static Sprite For(GameContext ctx, string generalId)
        {
            if (ctx == null || string.IsNullOrEmpty(generalId) || Failed.Contains(generalId)) return null;
            if (Cache.TryGetValue(generalId, out var kept) && kept != null) return kept;
            Sprite s = null;
            try { s = Render(ctx, generalId); }
            catch (System.Exception e) { Debug.LogWarning("장수 초상을 찍지 못했습니다 (" + generalId + "): " + e.Message); }
            if (s == null) { Failed.Add(generalId); return null; }
            Cache[generalId] = s;
            return s;
        }

        private static Sprite Render(GameContext ctx, string id)
        {
            var look = GeneralLooks.For(ctx, id);
            if (look == null) return null;
            var face = GeneralLooks.FaceOf(ctx, id);
            var mesh = LookMeshes.Bust(look, face.Brow, face.Beard);
            var slots = LookMeshes.ColorsOf(mesh);
            var mats = new Material[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                Color c = slots[i] == "skin" ? face.Skin : slots[i] == "mane" ? face.Hair : slots[i] == "dark" ? new Color(0.12f, 0.1f, 0.08f)
                    : look.ColorFor(slots[i], CrowdField3D.AllyColor, CrowdField3D.AllyDark);
                mats[i] = TroopPictureRenderer.NewMaterial(c);
            }
            // 가슴 위까지, 앞에서 조금 왼쪽 · 위 (얼굴이 살짝 돌아 보임). 두 배로 찍어 줄인다 (가장자리가 매끄럽게)
            int big = Size * 2;
            var shot = TroopPictureRenderer.Snap(mesh, mats, new Vector3(0f, 0.302f, 0f), 0.094f, new Vector3(-0.36f, 0.1f, 1f), big, big);
            LookMeshes.Release(mesh);
            var grade = ctx.Defs.Generals.TryGetValue(id, out var d) ? d.Grade : null;
            var tex = Compose(shot, Backdrop(grade));
            Object.Destroy(shot);
            tex.name = "portrait_" + id;
            return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>등급 색 한지 (일반 한지 · 고급 연두 · 희귀 하늘 · 영웅 연보라 · 전설 금빛 · 신화 붉은빛).</summary>
        public static Color Backdrop(string grade)
        {
            switch (Portrait.RankOf(grade))
            {
                case 1: return new Color(0.8f, 0.86f, 0.75f);
                case 2: return new Color(0.75f, 0.82f, 0.9f);
                case 3: return new Color(0.83f, 0.77f, 0.89f);
                case 4: return new Color(0.95f, 0.85f, 0.58f);
                case 5: return new Color(0.93f, 0.7f, 0.64f);
                default: return new Color(0.87f, 0.84f, 0.77f);
            }
        }

        /// <summary>두 배 그림을 반으로 줄이며 (알파 가중 평균) 둥근 빛 배경 위에 얹는다.</summary>
        private static Texture2D Compose(Texture2D shot, Color back)
        {
            var src = shot.GetPixels32();
            int w = shot.width;
            var px = new Color32[Size * Size];
            Color light = Color.Lerp(back, Color.white, 0.45f), edge = back * 0.82f;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float r = 0f, g = 0f, b = 0f, a = 0f;
                    for (int dy = 0; dy < 2; dy++)
                        for (int dx = 0; dx < 2; dx++)
                        {
                            var p = src[(y * 2 + dy) * w + x * 2 + dx];
                            float pa = p.a / 255f;
                            r += p.r * pa; g += p.g * pa; b += p.b * pa; a += pa;
                        }
                    // 배경: 얼굴 쪽(위 가운데)이 밝은 둥근 빛
                    float fx = (x + 0.5f) / Size - 0.5f, fy = (y + 0.5f) / Size - 0.62f;
                    float t = Mathf.Clamp01(Mathf.Sqrt(fx * fx + fy * fy) / 0.62f);
                    Color bg = Color.Lerp(light, edge, t * t);
                    float fa = a / 4f;
                    Color fg = a > 0f ? new Color(r / a / 255f, g / a / 255f, b / a / 255f) : bg;
                    var c = Color.Lerp(bg, fg, fa);
                    px[y * Size + x] = new Color(c.r, c.g, c.b, 1f);
                }
            var tex = new Texture2D(Size, Size, TextureFormat.RGB24, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.Compress(true); // 기기 압축 (한 장 약 18KB)
            tex.Apply(false, true); // 읽기 메모리는 버림
            return tex;
        }
    }
}
