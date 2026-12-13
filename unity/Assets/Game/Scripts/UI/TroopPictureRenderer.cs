using System.Collections.Generic;
using Game.Flow;
using Game.Unity.Battle3D;
using Game.Unity.Boot;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Unity.UI
{
    /// <summary>
    /// 병종 그림 런타임 렌더 (cosmetics.md 9장 4): 전투 병사와 같은 인형(SoldierMeshes, 입은 갑옷 · 말 색 그대로)을 작은 카메라로 찍어 그림으로 쓴다.
    /// 계열 · 갑옷 · 말 조합마다 한 번 찍어 보관하고, 치장을 바꾸면 새 조합으로 다시 찍는다. 찍을 수 없으면 null (화면은 미리 그린 PNG로).
    /// 미리보기라 치장 색은 원래 색 (팀 색 조정 없음), 몸통은 아군 색.
    /// </summary>
    public static class TroopPictureRenderer
    {
        private const int Size = 256;
        // 전투(샘플전투2)의 아군 색 그대로 (2026-11-25 사용자: 미리보기 = 전투)
        private static Color AllyColor => CrowdField3D.AllyColor;
        private static Color AllyDark => CrowdField3D.AllyDark;
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        private static Material _template;

        /// <summary>그 병종의 지금 모습 (입은 치장). 사람 병사 계열이 아니면 null.</summary>
        public static Sprite For(GameContext ctx, string troopType)
        {
            if (ctx?.Defs == null || ctx.State == null) return null;
            string line = CosmeticService.LineOf(ctx.Defs, troopType);
            if (line == null) return null;
            // 승급 병종은 그 병종 모양으로 (방패병 = 긴 방패 …, 2026-12-01 캡처: 계열(보병) 모양으로 찍히던 것 고침)
            return ForTroop(ctx, troopType, line, CosmeticService.Worn(ctx.Defs, ctx.State, troopType, CosmeticKinds.Armor), CosmeticService.Worn(ctx.Defs, ctx.State, troopType, CosmeticKinds.Horse));
        }

        /// <summary>계열 · 갑옷 · 말 조합의 그림 (꾸미기 미리보기는 안 가진 것도 입혀 본다).</summary>
        public static Sprite For(GameContext ctx, string line, string armor, string horse) => ForTroop(ctx, line, line, armor, horse);

        /// <summary>
        /// 병종 · 갑옷 · 말 조합의 그림 (R-149): 모양은 병종 기본 모양(승급 병종 = 방패병의 긴 방패 …) + 세트, 몸은 계열(line) 인형.
        /// </summary>
        public static Sprite ForTroop(GameContext ctx, string troopId, string line, string armor, string horse)
        {
            if (ctx?.Defs == null || line == null) return null;
            string key = troopId + "|" + line + "|" + armor + "|" + horse;
            if (Cache.TryGetValue(key, out var s) && s != null) return s;
            try
            {
                var look = Game.Unity.Battle3D.SoldierLook.Resolve(ctx, troopId ?? line, armor, horse);
                s = look.UsesParts && look.Person ? Render(look, LookMeshes.Body(look, true), line == "cavalry") : RenderOld(line, armor != null);
            }
            catch (System.Exception e) { Debug.LogWarning("병종 그림을 찍지 못했습니다: " + e.Message); s = null; }
            if (s != null) Cache[key] = s;
            return s;
        }

        /// <summary>
        /// 겉모습 한 벌의 그림 (R-150 꾸미기 탭): 부품으로 조립한 몸 (다리 · 말 다리 포함). 같은 모양 · 색이면 보관한 것.
        /// side = 옆에서 (말 탄 모습).
        /// </summary>
        public static Sprite ForLook(Game.Unity.Battle3D.SoldierLook look, bool side)
        {
            if (look == null || !look.UsesParts) return null;
            string key = "look|" + look.Key + (side ? "|side" : "");
            if (Cache.TryGetValue(key, out var s) && s != null) return s;
            try { s = Render(look, LookMeshes.Body(look, true), side); }
            catch (System.Exception e) { Debug.LogWarning("겉모습 그림을 찍지 못했습니다: " + e.Message); s = null; }
            if (s != null) Cache[key] = s;
            return s;
        }

        /// <summary>겉모습 한 벌을 큰 그림으로 (대결 무대 장수, 2026-12-03 — 전투와 같은 3D 모형). 옆모습.</summary>
        public static Sprite ForLookLarge(Game.Unity.Battle3D.SoldierLook look, int size)
        {
            if (look == null || !look.UsesParts) return null;
            string key = "look|" + look.Key + "|side|" + size;
            if (Cache.TryGetValue(key, out var s) && s != null) return s;
            try
            {
                var mesh = LookMeshes.Body(look, true);
                var slots = LookMeshes.ColorsOf(mesh);
                var mats = new Material[slots.Length];
                for (int i = 0; i < slots.Length; i++) mats[i] = NewMaterial(look.ColorFor(slots[i], AllyColor, AllyDark));
                s = Shoot(mesh, mats, true, look.Mounted, size);
            }
            catch (System.Exception e) { Debug.LogWarning("장수 그림을 찍지 못했습니다: " + e.Message); s = null; }
            if (s != null) Cache[key] = s;
            return s;
        }

        /// <summary>
        /// <see cref="ForLookLarge"/> 그림에서 모형 좌표 한 점이 찍히는 자리 (0~1, 왼쪽 아래 = 0, 뒤집기 전). 일기토 무기를 손 · 등에 붙일 때 (2026-12-03).
        /// 찍을 때와 같은 사진기 (옆 정사영, <see cref="Shoot"/>)로 계산만 한다.
        /// </summary>
        public static Vector2 LookPoint(SoldierLook look, Vector3 model)
        {
            var b = LookMeshes.Body(look, true).bounds;
            float half = Mathf.Max(b.extents.y, b.extents.x * 1.1f, b.extents.z * 0.9f) * 1.18f;
            var fwd = -new Vector3(-1f, 0.25f, 0.35f).normalized;
            var right = Vector3.Cross(Vector3.up, fwd).normalized;
            var up = Vector3.Cross(fwd, right);
            var d = model - b.center;
            return new Vector2(0.5f + Vector3.Dot(d, right) / (2f * half), 0.5f + Vector3.Dot(d, up) / (2f * half));
        }

        /// <summary>색 하나의 재질 (찍을 때만 쓰고 <see cref="Snap"/>이 지움).</summary>
        public static Material NewMaterial(Color c)
        {
            if (_template == null) _template = Resources.Load<Material>("Materials/GameLit");
            if (_template == null && GraphicsSettings.defaultRenderPipeline != null) _template = GraphicsSettings.defaultRenderPipeline.defaultMaterial;
            var m = _template != null ? new Material(_template) : new Material(Ui.LitShader());
            m.color = c;
            m.mainTexture = null;
            return m;
        }

        /// <summary>부품 목록이 없거나 사람이 아닌 병종: 예전 모양 (몸 = 아군 색).</summary>
        private static Sprite RenderOld(string line, bool armored)
        {
            var mesh = SoldierMeshes.For(line, armored, true);
            var parts = SoldierMeshes.PartsOf(mesh);
            var mats = new Material[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                mats[i] = NewMaterial(parts[i] == SoldierMeshes.Skin ? SoldierMeshes.SkinColor : parts[i] == SoldierMeshes.Metal ? SoldierMeshes.MetalColor
                    : parts[i] == SoldierMeshes.Team ? AllyColor : SoldierMeshes.DarkColor);
            return Shoot(mesh, mats, line == "cavalry");
        }

        private static Sprite Render(Game.Unity.Battle3D.SoldierLook look, Mesh mesh, bool side)
        {
            // 겨눈 자세 (2026-12-13 사용자 "창끝이 안 보임 → 1안"): 긴 창을 든 병종은 그림에서만 창을 앞으로 깊이 숙여 든 모형으로 찍고,
            // 틀은 화면에 보이는 크기에 딱 맞춘다 — 사람을 크게 찍으면서 창끝까지 들어온다 (전투 모형은 그대로)
            bool posed = !look.General && look.PictureTilt > 0f && look.Of(LookPartLibrary.SlotRight) != null;
            if (posed)
            {
                var pose = look.Clone();
                pose.RightTilt = look.PictureTilt;
                mesh = LookMeshes.Body(pose, true);
            }
            // 겉모습 (R-150): 전투(샘플전투2)와 같은 모양 · 색. 색 없는 자리는 아군 색 · 어두운 아군 색 (미리보기)
            var slots = LookMeshes.ColorsOf(mesh);
            var mats = new Material[slots.Length];
            for (int i = 0; i < slots.Length; i++) mats[i] = NewMaterial(look.ColorFor(slots[i], AllyColor, AllyDark));
            return Shoot(mesh, mats, side, look.Mounted, Size, look.General || posed ? null : BodyFrame(look, mesh), posed);
        }

        /// <summary>긴 무기로 친다: 무기까지 넣은 틀이 몸만의 틀보다 이만큼 넘게 클 때.</summary>
        private const float LongWeapon = 1.15f;

        /// <summary>모형을 다 넣는 틀의 반 높이 (가로 · 깊이는 비스듬히 보이는 만큼 어림, 둘레 여백 18%).</summary>
        private static float Half(Bounds b) => Mathf.Max(b.extents.y, b.extents.x * 1.1f, b.extents.z * 0.9f) * 1.18f;

        /// <summary>
        /// 병사 그림의 틀 (2026-12-13 사용자 "장창병은 창 때문에 사람이 작아 보임 · 창병도"): 긴 무기(창 · 장창)를 든 병사는
        /// 오른손 무기를 뺀 몸 크기에 맞춘다 — 어떤 무기를 들어도 사람 크기가 같고, 창끝은 그림 밖으로 잘린다.
        /// 몸이 다 들어가는 안에서 틀을 무기 쪽으로 옮겨 무기를 되도록 많이 보인다. 긴 무기가 아니면 null (예전처럼 전체에 맞춤).
        /// </summary>
        private static Bounds? BodyFrame(Game.Unity.Battle3D.SoldierLook look, Mesh mesh)
        {
            if (look.Of(LookPartLibrary.SlotRight) == null) return null;
            var bare = look.Clone();
            bare.Wear.Remove(LookPartLibrary.SlotRight);
            var body = LookMeshes.Body(bare, true).bounds;
            var full = mesh.bounds;
            float half = Half(body);
            if (Half(full) <= half * LongWeapon) return null;
            float room = half / 1.18f;
            var reach = new Vector3(room / 1.1f, room, room / 0.9f); // 틀 가운데에서 몸 끝까지 둘 수 있는 거리 (축마다)
            var c = full.center;
            c.x = Mathf.Clamp(c.x, body.max.x - reach.x, Mathf.Max(body.max.x - reach.x, body.min.x + reach.x));
            c.y = Mathf.Clamp(c.y, body.max.y - reach.y, Mathf.Max(body.max.y - reach.y, body.min.y + reach.y));
            c.z = Mathf.Clamp(c.z, body.max.z - reach.z, Mathf.Max(body.max.z - reach.z, body.min.z + reach.z));
            return new Bounds(c, Vector3.one * (half * 2f));
        }

        /// <summary>
        /// 사진기(<see cref="Snap"/>: 가운데에서 dir 쪽, 위 = 세계의 위)에서 보이는 모형의 틀: 꼭짓점을 화면 가로 · 세로로 내려 잰 가운데와
        /// 반 높이 (둘레 여백 18%). 깊이 방향 길이는 치지 않아, 앞으로 숙인 창이 틀을 키우지 않는다.
        /// </summary>
        private static Bounds ViewFrame(Mesh mesh, Vector3 dir)
        {
            var fwd = -dir.normalized;
            var right = Vector3.Cross(Vector3.up, fwd).normalized;
            var up = Vector3.Cross(fwd, right);
            var c = mesh.bounds.center;
            float u0 = float.MaxValue, u1 = float.MinValue, w0 = float.MaxValue, w1 = float.MinValue;
            foreach (var v in mesh.vertices)
            {
                var d = v - c;
                float u = Vector3.Dot(d, right), w = Vector3.Dot(d, up);
                if (u < u0) u0 = u;
                if (u > u1) u1 = u;
                if (w < w0) w0 = w;
                if (w > w1) w1 = w;
            }
            if (u0 > u1) return mesh.bounds;
            float half = Mathf.Max(u1 - u0, w1 - w0) * 0.5f * 1.18f;
            return new Bounds(c + right * ((u0 + u1) * 0.5f) + up * ((w0 + w1) * 0.5f), Vector3.one * (half * 2f));
        }

        /// <param name="mounted">말 탄 모습의 앞 그림은 비스듬히 (정면이면 말이 가늘게 보여 장수 카드가 좁음 — 2026-11-24 캡처 51).</param>
        /// <param name="frame">찍을 틀 (가운데 · 반 높이 = extents.y). null = 모형 전체에 맞춤.</param>
        /// <param name="fit">사진기에서 보이는 크기에 딱 맞춤 (<see cref="ViewFrame"/>) — 사진기 쪽으로 뻗은 것(숙인 창)의 깊이는 치지 않는다.</param>
        private static Sprite Shoot(Mesh mesh, Material[] mats, bool side, bool mounted = false, int size = Size, Bounds? frame = null, bool fit = false)
        {
            // 사람 = 거의 앞모습 (병종 그림 PNG처럼), 말 = 옆모습
            var dir = side ? new Vector3(-1f, 0.25f, 0.35f) : mounted ? new Vector3(-0.75f, 0.3f, 0.8f) : new Vector3(-0.22f, 0.12f, 1f);
            if (fit) frame = ViewFrame(mesh, dir);
            var b = frame ?? mesh.bounds;
            float half = frame.HasValue ? frame.Value.extents.y : Half(b);
            var tex = Snap(mesh, mats, b.center, half, dir, size, size);
            tex.name = "troop_" + mesh.name;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// 모형을 정사영 사진기로 한 장 (배경 투명). center = 모형 좌표의 가운데, half = 화면 반 높이, dir = 가운데에서 사진기 쪽.
        /// 재질은 찍은 뒤 지운다. 장수 초상(<see cref="GeneralPortraits"/>)도 쓴다.
        /// </summary>
        public static Texture2D Snap(Mesh mesh, Material[] mats, Vector3 center0, float half, Vector3 dir, int width, int height)
        {
            var made = new List<Object>(mats);
            // 다른 화면과 겹치지 않게 아주 먼 곳에 인형 · 빛 · 카메라를 잠깐 둔다
            var origin = new Vector3(0f, -5000f, 0f);
            var root = new GameObject("TroopPictureStage");
            made.Add(root);
            root.transform.position = origin;
            var doll = new GameObject("Doll", typeof(MeshFilter), typeof(MeshRenderer));
            doll.transform.SetParent(root.transform, false);
            doll.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = doll.GetComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            var lightGo = new GameObject("Light", typeof(Light));
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.rotation = Quaternion.LookRotation(new Vector3(-0.4f, -0.6f, -0.8f)); // 앞 오른쪽 위에서 비춤 (카메라 쪽 얼굴이 밝게)
            var light = lightGo.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            var camGo = new GameObject("Camera", typeof(Camera));
            camGo.transform.SetParent(root.transform, false);
            var cam = camGo.GetComponent<Camera>();
            Vector3 center = origin + center0;
            cam.orthographic = true;
            cam.orthographicSize = half;
            cam.aspect = (float)width / height;
            cam.transform.position = center + dir.normalized * 3f;
            cam.transform.LookAt(center);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 10f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.enabled = false;
            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;
            cam.targetTexture = rt;
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply(false);
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            // 바로 지운다: 한 프레임에 여러 장을 찍으면 Destroy(프레임 끝)로는 앞 인형이 남아 겹쳐 찍힌다
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            return tex;
        }
    }
}
