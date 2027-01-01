using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>
    /// 장수 초상 (battle.md 4장 ③, 2026-12-03 사용자): Resources/Art/portraits/{장수 id} 그림(정사각, 256 — 동그랗게 잘라 보임),
    /// 없으면 3D 모형으로 찍은 초상 (<see cref="GeneralPortraits"/>, 2026-12-03 사용자 "3D 모형으로 찍기"), 그것도 없으면 기본 그림(_default).
    /// 둘레 = 등급 테두리 (일반 얇은 회색 · 고급 초록 · 희귀 파랑 + 빛 · 영웅 보라 이중 + 빛 · 전설 금 굵게 + 빛살 · 신화 진홍 이중 + 빛살 + 반짝임).
    /// 움직이는 효과(빛 숨쉬기 · 빛살 회전 · 반짝임)는 영웅 이상, 그리고 큰 초상(<see cref="FxMinSize"/> 이상)에서만 — 목록에 많이 있을 때 어지럽고 무겁지 않게.
    /// 그림은 파일만 넣으면 된다 (코드 수정 없음, 가져오기 설정은 PortraitImport가 256 · ASTC로 맞춤).
    /// </summary>
    public sealed class Portrait
    {
        public const string Folder = "Art/portraits/";
        public const string DefaultId = "_default";
        /// <summary>이 크기 이상인 초상만 움직이는 효과.</summary>
        public const float FxMinSize = 120f;

        /// <summary>장수 id → 등급 id (GameContext가 정함). 없으면 테두리 없음.</summary>
        public static System.Func<string, string> GradeOf;
        /// <summary>장수 id → 이미 찍어 둔 3D 초상 (없으면 null, GameContext가 정함). 그린 그림이 없을 때.</summary>
        public static System.Func<string, Sprite> Rendered;
        /// <summary>3D 초상 찍기를 줄에 세운다 (프레임마다 몇 장씩, 찍히면 콜백 — 장수가 많은 목록을 열 때 한꺼번에 찍어 멈추지 않게, 2026-12-06).</summary>
        public static System.Action<string, System.Action<Sprite>> RenderLater;

        private readonly float _size;
        private readonly Image _back;
        private readonly Image _picture;
        private readonly Text _letter;
        private readonly Image _ring;
        private readonly RectTransform _deco;
        private string _shownId;

        public RectTransform Rect { get; }

        /// <param name="fillParent">레이아웃 없는 자리(그 자리를 직접 정한 경우)면 그 자리를 채운다.</param>
        public Portrait(Transform parent, float size, bool fillParent = false)
        {
            _size = size;
            Rect = Ui.Rect(parent, "Portrait");
            Ui.Size(Rect, size, size);
            if (fillParent) Ui.Fill(Rect); // 레이아웃 없는 자리: 그 자리를 채운다 (크기가 기본 100으로 남던 것)
            // 등급 장식 (빛 · 빛살)은 초상 뒤에 — 둘레 밖으로 번진다
            _deco = Ui.Rect(Rect, "Deco");
            _deco.anchorMin = _deco.anchorMax = new Vector2(0.5f, 0.5f);
            _deco.sizeDelta = Vector2.zero;
            _back = Ui.Background(Rect, Palette.Card);
            _back.sprite = UiShapes.Circle;
            // 그림은 동그랗게 잘라 보인다 (정사각 그림도)
            var mask = Ui.Rect(Rect, "Mask");
            Ui.Fill(mask);
            var mi = Ui.Background(mask, Color.white);
            mi.sprite = UiShapes.Circle;
            mi.raycastTarget = false;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            _picture = Ui.Background(Ui.Rect(mask, "Picture"), Color.white);
            Ui.Fill(_picture.rectTransform);
            _picture.preserveAspect = true;
            _picture.raycastTarget = false;
            // 수묵: 먹 원상(enso) 테두리 (등급 테두리가 없을 때만)
            _ring = Ui.Background(Ui.Rect(Rect, "Ring"), new Color(0.17f, 0.15f, 0.12f, 0.9f));
            Ui.Fill(_ring.rectTransform);
            _ring.sprite = UiArt.Enso;
            _ring.raycastTarget = false;
            _ring.gameObject.SetActive(UiStyle.Paper);
            _letter = Ui.Label(Rect, "", Mathf.RoundToInt(size * 0.5f), TextAnchor.MiddleCenter);
            _letter.font = Ui.TitleFont;
            Ui.Fill(_letter.rectTransform);
        }

        /// <summary>장수 id·이름·진영 색. 같은 장수면 그림을 다시 찾지 않는다. frame = 등급 테두리 대신 이 색 테 (연습 상대의 난이도 색).</summary>
        public void Show(string generalId, string name, Color team, Color? frame = null)
        {
            if (UiStyle.Paper)
            {
                _back.color = Palette.Card;
                _letter.color = new Color(team.r * 0.75f, team.g * 0.75f, team.b * 0.75f, 1f); // 진영 색 먹
            }
            else _back.color = new Color(team.r * 0.55f, team.g * 0.55f, team.b * 0.55f, 1f);
            if (_shownId == generalId) return;
            _shownId = generalId;
            var sprite = string.IsNullOrEmpty(generalId) ? null : Resources.Load<Sprite>(Folder + generalId);
            if (sprite == null && !string.IsNullOrEmpty(generalId) && Rendered != null) sprite = Rendered(generalId); // 찍어 둔 3D 초상
            bool later = sprite == null && !string.IsNullOrEmpty(generalId) && RenderLater != null;
            if (sprite == null) sprite = Resources.Load<Sprite>(Folder + DefaultId); // 그림이 없는 장수 = 기본 그림 (2026-12-03 사용자: 글자 대신)
            SetPicture(sprite, name);
            Dress(frame != null || string.IsNullOrEmpty(generalId) ? null : GradeOf?.Invoke(generalId));
            if (frame != null) { _ring.gameObject.SetActive(false); Ring("Frame", 0f, Mathf.Max(3f, _size * 0.05f), frame.Value); }
            // 아직 안 찍은 3D 초상: 기본 그림을 먼저 두고, 찍히면 바꾼다 (그사이 다른 장수로 바뀌었거나 화면이 닫혔으면 그대로)
            if (later)
            {
                string want = generalId;
                RenderLater(want, s => { if (s != null && _picture != null && _shownId == want) SetPicture(s, name); });
            }
        }

        private void SetPicture(Sprite sprite, string name)
        {
            _picture.sprite = sprite;
            _picture.gameObject.SetActive(sprite != null);
            _letter.text = sprite == null && !string.IsNullOrEmpty(name) ? name.Substring(0, 1) : "";
        }

        // ---------------- 등급 테두리 · 효과 ----------------

        private void Dress(string grade)
        {
            for (int i = Rect.childCount - 1; i >= 0; i--)
            {
                var c = Rect.GetChild(i);
                if (c.name == "Frame" || c.name == "Frame2") Object.Destroy(c.gameObject);
            }
            for (int i = _deco.childCount - 1; i >= 0; i--) Object.Destroy(_deco.GetChild(i).gameObject);
            var oldFx = Rect.GetComponent<PortraitFx>();
            if (oldFx != null) Object.Destroy(oldFx);
            if (string.IsNullOrEmpty(grade)) { _ring.gameObject.SetActive(UiStyle.Paper); return; }
            _ring.gameObject.SetActive(false);

            Color gc = GradeLabel.ColorOf(grade);
            int rank = RankOf(grade);
            float w = Mathf.Max(2f, _size * (rank >= 4 ? 0.06f : rank >= 2 ? 0.045f : 0.03f));
            Ring("Frame", 0f, w, rank == 0 ? new Color(0.55f, 0.52f, 0.47f) : gc);
            if (rank >= 3) Ring("Frame2", w + Mathf.Max(2f, _size * 0.025f), Mathf.Max(1.5f, _size * 0.018f), Color.Lerp(gc, Color.white, 0.45f)); // 영웅 이상: 안쪽 가는 테 하나 더
            if (rank < 2) return;

            // 희귀 이상: 뒤에 번지는 빛
            var glow = Ui.Background(Ui.Rect(_deco, "Glow"), new Color(gc.r, gc.g, gc.b, 0.4f));
            glow.sprite = SoftDot;
            glow.raycastTarget = false;
            glow.rectTransform.sizeDelta = Vector2.one * _size * (rank >= 4 ? 1.55f : 1.35f);
            bool fx = _size >= FxMinSize && rank >= 3;
            RectTransform rays = null;
            if (rank >= 4)
            {
                // 전설 · 신화: 빛살 (큰 초상만 돈다)
                rays = Ui.Rect(_deco, "Rays");
                rays.sizeDelta = Vector2.zero;
                int n = 12;
                for (int i = 0; i < n; i++)
                {
                    var r = Ui.Rect(rays, "Ray");
                    r.pivot = new Vector2(0.5f, 0f);
                    r.sizeDelta = new Vector2(_size * 0.09f, _size * 0.78f);
                    r.localRotation = Quaternion.Euler(0f, 0f, i * 360f / n);
                    var ri = Ui.Background(r, new Color(gc.r, gc.g, gc.b, i % 2 == 0 ? 0.32f : 0.18f));
                    ri.sprite = SoftDot;
                    ri.raycastTarget = false;
                }
            }
            if (!fx) return;
            var pfx = Rect.gameObject.AddComponent<PortraitFx>();
            pfx.Glow = glow;
            pfx.Rays = rays;
            if (rank >= 5)
            {
                // 신화: 둘레를 도는 반짝임
                for (int i = 0; i < 5; i++)
                {
                    var s = Ui.Rect(_deco, "Spark");
                    s.sizeDelta = Vector2.one * _size * 0.07f;
                    var si = Ui.Background(s, new Color(1f, 0.92f, 0.7f, 0.9f));
                    si.sprite = SoftDot;
                    si.raycastTarget = false;
                    pfx.Sparks.Add((s, si, i * 1.257f));
                }
                pfx.Radius = _size * 0.56f;
            }
        }

        private void Ring(string name, float inset, float width, Color color)
        {
            var rt = Ui.Rect(Rect, name);
            Ui.Fill(rt);
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
            var img = rt.gameObject.AddComponent<Image>();
            int radius = Mathf.Max(8, Mathf.RoundToInt((_size - inset * 2f) / 2f));
            img.sprite = UiKit.Ring(radius, Mathf.Max(1, Mathf.RoundToInt(width)));
            img.type = Image.Type.Sliced;
            img.fillCenter = false;
            img.color = color;
            img.raycastTarget = false;
        }

        /// <summary>등급 순서: 일반 0 · 고급 1 · 희귀 2 · 영웅 3 · 전설 4 · 신화 5 (모르는 등급 0).</summary>
        public static int RankOf(string grade)
        {
            switch (grade)
            {
                case "advanced": return 1;
                case "rare": return 2;
                case "hero": return 3;
                case "legend": return 4;
                case "myth": return 5;
                default: return 0;
            }
        }

        private static Sprite _softDot;
        /// <summary>가운데가 진하고 가장자리로 사라지는 흰 점 (빛 · 빛살 · 반짝임).</summary>
        private static Sprite SoftDot
        {
            get
            {
                if (_softDot != null) return _softDot;
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float d = Mathf.Sqrt((x - n / 2f + 0.5f) * (x - n / 2f + 0.5f) + (y - n / 2f + 0.5f) * (y - n / 2f + 0.5f)) / (n / 2f);
                        float a = Mathf.Clamp01(1f - d);
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
                    }
                tex.SetPixels32(px);
                tex.Apply();
                return _softDot = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            }
        }
    }

    /// <summary>등급 초상 움직임 (화면 시간): 빛 숨쉬기 · 빛살 천천히 회전 · 반짝임이 둘레를 돎.</summary>
    public sealed class PortraitFx : MonoBehaviour
    {
        public Image Glow;
        public RectTransform Rays;
        public float Radius;
        public readonly System.Collections.Generic.List<(RectTransform rt, Image img, float phase)> Sparks = new System.Collections.Generic.List<(RectTransform, Image, float)>();
        private float _t;

        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (Glow != null)
            {
                var c = Glow.color;
                c.a = 0.28f + 0.18f * (0.5f + 0.5f * Mathf.Sin(_t * 2f));
                Glow.color = c;
            }
            if (Rays != null) Rays.localRotation = Quaternion.Euler(0f, 0f, -_t * 10f);
            foreach (var (rt, img, phase) in Sparks)
            {
                if (rt == null) continue;
                float a = _t * 0.9f + phase;
                rt.anchoredPosition = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Radius;
                var c = img.color;
                c.a = 0.35f + 0.6f * (0.5f + 0.5f * Mathf.Sin(_t * 4f + phase * 3f));
                img.color = c;
            }
        }
    }

    /// <summary>
    /// 내 프로필 사진 (좌상단 · 내 정보): 구글 사진 주소가 있으면 그 사진을 동그랗게, 없으면(게스트 등) 닉네임 장수 "나" 초상.
    /// 사진은 한 번 받아 앱이 켜져 있는 동안 기억한다 (기기에만, 다른 사람에게 보이지 않음).
    /// </summary>
    public static class ProfilePhoto
    {
        private static string _url;
        private static Texture2D _tex;
        private static bool _loading;
        private static readonly System.Collections.Generic.List<System.Action> Waiting = new System.Collections.Generic.List<System.Action>();

        public static RectTransform Make(Game.Unity.Boot.GameContext ctx, Transform parent, float size)
        {
            var holder = Ui.Rect(parent, "ProfilePhoto");
            Ui.Size(holder, size, size).flexibleWidth = 0;
            new Portrait(holder, size, true).Show(Game.Flow.AvatarGeneral.GeneralId, ctx.GeneralName(Game.Flow.AvatarGeneral.GeneralId), Palette.Seal);
            string url = ctx.PhotoUrl;
            if (url == null) return holder;
            // 동그란 가림 + 사진
            var mask = Ui.Rect(holder, "Mask");
            mask.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Fill(mask);
            var mi = Ui.Background(mask, Color.white);
            mi.sprite = UiShapes.Circle;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var pic = new GameObject("Photo", typeof(RectTransform)).AddComponent<RawImage>();
            pic.transform.SetParent(mask, false);
            Ui.Fill(pic.rectTransform);
            pic.raycastTarget = false;
            mask.gameObject.SetActive(false);
            Load(url, () =>
            {
                if (pic == null || _tex == null) return;
                pic.texture = _tex;
                mask.gameObject.SetActive(true);
            });
            return holder;
        }

        private static void Load(string url, System.Action done)
        {
            if (_url == url && _tex != null) { done(); return; }
            Waiting.Add(done);
            if (_loading && _url == url) return;
            if (_url != url) _tex = null; // 주소가 바뀌면 옛 사진을 버린다 — 새 사진을 못 받았을 때 앞 계정 사진이 그려지지 않게 (검토 7-41)
            _url = url;
            _loading = true;
            var req = UnityEngine.Networking.UnityWebRequestTexture.GetTexture(url);
            req.timeout = 10;
            req.SendWebRequest().completed += _ =>
            {
                try
                {
                    if (req.result == UnityEngine.Networking.UnityWebRequest.Result.Success)
                        _tex = UnityEngine.Networking.DownloadHandlerTexture.GetContent(req);
                }
                finally
                {
                    req.Dispose();
                    _loading = false;
                    var list = new System.Collections.Generic.List<System.Action>(Waiting);
                    Waiting.Clear();
                    foreach (var a in list) a();
                }
            };
        }
    }
}
