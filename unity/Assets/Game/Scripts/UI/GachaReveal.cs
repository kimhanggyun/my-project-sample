using System;
using System.Collections;
using System.Collections.Generic;
using Game.Flow;
using Game.Unity.Boot;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>
    /// 모집 결과 팝업 (2027-01-01 사용자 승인 연출, generals.md 5장): 화면 전체를 어둡게 덮고
    /// 도장에 빛이 모이며 가장 높은 등급 색까지 오름 → 터짐 → 카드 나눠 줌 → 눌러서 뒤집기 (영웅은 떨고 더 돌고, 전설은 가운데로 날아와 크게).
    /// 닫힌 카드의 빛으로 희귀 · 영웅 · 전설을 미리 알린다 (일반 · 고급은 없음, 뒷면은 모두 같음).
    /// 결과는 이미 정해져 있고 화면은 연출만. 바깥을 눌러도 닫히지 않고, 뒤로 키는 먼저 모두 열고 그다음 닫는다.
    /// </summary>
    public sealed class GachaReveal : MonoBehaviour
    {
        /// <summary>뒤로 키가 찾는 이름 (GameApp).</summary>
        public const string LayerName = "GachaReveal";

        public sealed class Spec
        {
            public IReadOnlyList<GachaPull> Pulls;
            /// <summary>이미 연 카드 (장수 상세에서 돌아왔을 때). null = 처음부터 연출.</summary>
            public bool[] Open;
            public string AgainText, Currency;
            public long AgainCost;
            public bool AgainOn;
            public Action Again, Close;
            /// <summary>연 카드를 누름: 장수 id · 지금 열린 카드들.</summary>
            public Action<string, bool[]> Detail;
        }

        private sealed class Card
        {
            public GachaPull Pull;
            public int Rank;
            public Color Color;
            public Vector2 Home;
            public RectTransform Rt, Spin;
            public GameObject Back, Front;
            public Image Glow;
            public bool Open, Dealt, Hinting;
        }

        private enum Phase { Intro, Play, Busy }

        private const float BigW = 400f, BigH = 740f; // 카드는 크게 그려 줄여 보인다 (전설이 커질 때 글자가 흐려지지 않게)
        private static readonly Color[] Tone =
        {
            new Color(0.64f, 0.61f, 0.56f), new Color(0.39f, 0.72f, 0.41f), new Color(0.37f, 0.61f, 0.96f),
            new Color(0.71f, 0.48f, 0.95f), new Color(1f, 0.78f, 0.25f),
        };
        private static readonly string[] Grades = { "common", "advanced", "rare", "hero", "legend" };
        private static readonly Color Wood = new Color(0.17f, 0.114f, 0.08f), Brass = new Color(0.66f, 0.52f, 0.235f), Gilt = new Color(0.85f, 0.66f, 0.23f);
        private static readonly Color Ivory = new Color(0.957f, 0.918f, 0.824f), DarkInk = new Color(0.165f, 0.11f, 0.03f);

        private GameContext _ctx;
        private Spec _spec;
        private readonly List<Card> _cards = new List<Card>();
        private RectTransform _stage, _cardLayer, _showLayer, _buttons;
        private Image _showDim, _flash;
        private GachaFx _rays, _fx;
        private Text _top;
        private CanvasGroup _banner;
        private Phase _phase = Phase.Intro;
        private bool _skip, _gather;
        private int _opening;
        private float _shakePower, _shakeLeft, _shakeFor = 1f, _gatherDue;
        private Color _tone = Color.white;

        private static int RankOf(string grade) => Mathf.Max(0, Array.IndexOf(Grades, grade));

        public static GachaReveal Show(GameApp app, Spec spec)
        {
            var layer = Ui.Rect(app.CurrentRoot, LayerName);
            Ui.Fill(layer);
            layer.SetAsLastSibling();
            var r = layer.gameObject.AddComponent<GachaReveal>();
            r.Make(app.Context, spec, layer);
            return r;
        }

        private string T(string key, params object[] args) => args.Length == 0 ? _ctx.T(key) : _ctx.T(key, args);

        // ---------------- 판 만들기 ----------------

        private void Make(GameContext ctx, Spec spec, RectTransform layer)
        {
            _ctx = ctx;
            _spec = spec;
            // 상태바 · 홈 표시줄까지 덮는 어두운 바탕: 눌러도 닫히지 않는다 (연출 건너뛰기만)
            var back = Ui.Background(Bleed(Ui.Rect(layer, "Back")), new Color(0.082f, 0.067f, 0.05f, 0.94f));
            var bb = back.gameObject.AddComponent<Button>();
            bb.targetGraphic = back; bb.transition = Selectable.Transition.None;
            bb.onClick.AddListener(() => _skip = true);

            _stage = Centre(Ui.Rect(layer, "Stage"), Vector2.zero, new Vector2(1080f, 1860f));
            _cardLayer = Ui.Fill(Ui.Rect(_stage, "Cards"));
            _showDim = Ui.Background(Bleed(Ui.Rect(_stage, "ShowDim")), new Color(0.02f, 0.012f, 0.008f, 0f));
            _showDim.raycastTarget = false;
            _rays = Fx("Rays");
            _showLayer = Ui.Fill(Ui.Rect(_stage, "Show"));
            _fx = Fx("Sparks");

            var ban = Centre(Ui.Rect(_stage, "Banner"), new Vector2(0f, -560f), new Vector2(1000f, 190f));
            _banner = ban.gameObject.AddComponent<CanvasGroup>();
            _banner.alpha = 0f; _banner.blocksRaycasts = false;
            var b1 = Ui.Label(Centre(Ui.Rect(ban, "Grade"), new Vector2(0f, 40f), new Vector2(1000f, 110f)), T("grade.legend"), 92, TextAnchor.MiddleCenter, Tone[4]);
            b1.font = Ui.TitleFont; Ui.Fill(b1.rectTransform);
            var b2 = Ui.Label(Centre(Ui.Rect(ban, "Name"), new Vector2(0f, -50f), new Vector2(1000f, 70f)), "", 44, TextAnchor.MiddleCenter, Ivory);
            Ui.Fill(b2.rectTransform);

            _top = Ui.Label(Centre(Ui.Rect(_stage, "Top"), new Vector2(0f, 800f), new Vector2(1000f, 90f)), "", 44, TextAnchor.MiddleCenter, Ivory);
            _top.font = Ui.TitleFont; Ui.Fill(_top.rectTransform);
            _buttons = Centre(Ui.Rect(_stage, "Buttons"), new Vector2(0f, -850f), new Vector2(984f, 140f));
            var h = _buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 24; h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = true;

            _flash = Ui.Background(Bleed(Ui.Rect(_stage, "Flash")), new Color(1f, 1f, 1f, 0f));
            _flash.raycastTarget = false;

            int n = spec.Pulls.Count;
            for (int i = 0; i < n; i++) _cards.Add(MakeCard(spec.Pulls[i], i, n));
            if (spec.Open != null)
            {
                for (int i = 0; i < n; i++)
                {
                    var c = _cards[i];
                    c.Dealt = true;
                    if (i < spec.Open.Length && spec.Open[i]) { c.Open = true; Angle(c, 180f); Glow(c, After(c.Rank)); }
                    else Hint(c);
                }
                _phase = Phase.Play;
                Refresh();
            }
            else StartCoroutine(Intro());
        }

        private GachaFx Fx(string name)
        {
            var rt = Ui.Fill(Ui.Rect(_stage, name));
            rt.gameObject.AddComponent<CanvasRenderer>();
            var fx = rt.gameObject.AddComponent<GachaFx>();
            fx.raycastTarget = false;
            return fx;
        }

        private static RectTransform Centre(RectTransform rt, Vector2 at, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>안전 영역 밖(상태바 · 홈 표시줄)까지.</summary>
        internal static RectTransform Bleed(RectTransform rt)
        {
            Ui.Fill(rt);
            rt.offsetMin = new Vector2(-400f, -600f);
            rt.offsetMax = new Vector2(400f, 600f);
            return rt;
        }

        private Card MakeCard(GachaPull p, int i, int n)
        {
            bool one = n == 1;
            int rank = RankOf(p.Grade);
            float w = one ? 450f : 190f, scale = w / BigW;
            var c = new Card
            {
                Pull = p, Rank = rank, Color = Tone[rank],
                Home = one ? new Vector2(0f, 40f) : new Vector2((i % 5 - 2) * 207f, 280f - i / 5 * 400f),
            };
            c.Rt = Centre(Ui.Rect(_cardLayer, "Card" + i), c.Home, new Vector2(w, BigH * scale));
            var glow = Ui.Fill(Ui.Rect(c.Rt, "Glow"));
            float pad = one ? 90f : 52f;
            glow.offsetMin = new Vector2(-pad, -pad); glow.offsetMax = new Vector2(pad, pad);
            c.Glow = glow.gameObject.AddComponent<Image>();
            c.Glow.sprite = SoftGlow; c.Glow.type = Image.Type.Sliced; c.Glow.raycastTarget = false;
            c.Glow.pixelsPerUnitMultiplier = 48f / pad;
            Glow(c, 0f);
            c.Spin = Centre(Ui.Rect(c.Rt, "Spin"), Vector2.zero, new Vector2(BigW, BigH));
            c.Spin.localScale = new Vector3(scale, scale, 1f);
            c.Back = BackFace(c.Spin);
            c.Front = FrontFace(c.Spin, p, c.Color);
            Angle(c, 0f);
            foreach (var g in c.Rt.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            var hit = Ui.Background(Ui.Fill(Ui.Rect(c.Rt, "Hit")), new Color(0, 0, 0, 0));
            var b = hit.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => Tap(c));
            return c;
        }

        /// <summary>뒷면: 모든 카드가 같다 (등급을 뒷면 그림으로 알 수 없게).</summary>
        private static GameObject BackFace(RectTransform spin)
        {
            var f = Ui.Fill(Ui.Rect(spin, "Back"));
            Rounded(f, Wood, 48);
            Edge(f, Brass, 48, 12, 0f);
            Edge(f, new Color(0.43f, 0.33f, 0.15f), 34, 5, 24f);
            Icons.Centered(f, "ico.sword", 190f, Gilt);
            return f.gameObject;
        }

        private GameObject FrontFace(RectTransform spin, GachaPull p, Color color)
        {
            var f = Ui.Fill(Ui.Rect(spin, "Front"));
            f.localRotation = Quaternion.Euler(0f, 180f, 0f); // 뒤집힌 뒤 바로 보이게
            Rounded(f, new Color(0.965f, 0.94f, 0.878f), 48);
            var shade = Ui.Place(Ui.Rect(f, "Shade"), 14, 14, BigW - 28, 360);
            Rounded(shade, new Color(color.r, color.g, color.b, 0.28f), 36);
            var pic = Ui.Place(Ui.Rect(f, "Pic"), 50, 44, 300, 300);
            new Portrait(pic, 300, true).Show(p.GeneralId, _ctx.GeneralName(p.GeneralId), color);
            Line(f, "Name", 386, 100, _ctx.GeneralName(p.GeneralId), 66, DarkInk);
            var tag = Ui.Place(Ui.Rect(f, "Tag"), 60, 500, BigW - 120, 90);
            Rounded(tag, Color.Lerp(color, Color.black, 0.28f), 24);
            var tt = Ui.Label(tag, T("grade." + p.Grade), 54, TextAnchor.MiddleCenter, Ui.OnAccent);
            tt.fontStyle = FontStyle.Bold; Ui.Fill(tt.rectTransform);
            Line(f, "New", 612, 90, p.Duplicate ? T("ui.gacha.shard") : T("ui.gacha.newTag"), 54, p.Duplicate ? new Color(0.42f, 0.39f, 0.33f) : new Color(0.69f, 0.196f, 0.12f));
            Edge(f, color, 48, 14, 0f);
            return f.gameObject;
        }

        private static void Line(RectTransform f, string name, float y, float h, string text, int size, Color color)
        {
            var t = Ui.Label(Ui.Place(Ui.Rect(f, name), 16, y, BigW - 32, h), text, size, TextAnchor.MiddleCenter, color);
            t.fontStyle = FontStyle.Bold;
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 20; t.resizeTextMaxSize = t.fontSize; // 긴 이름도 한 줄에
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            Ui.Fill(t.rectTransform);
        }

        private static void Rounded(RectTransform rt, Color color, int radius)
        {
            var img = Ui.Background(rt, color);
            img.sprite = UiShapes.Rounded(radius); img.type = Image.Type.Sliced;
        }

        private static void Edge(RectTransform face, Color color, int radius, int width, float inset)
        {
            var e = Ui.Fill(Ui.Rect(face, "Edge"));
            e.offsetMin = new Vector2(inset, inset); e.offsetMax = new Vector2(-inset, -inset);
            var i = e.gameObject.AddComponent<Image>();
            i.sprite = UiKit.Ring(radius, width); i.type = Image.Type.Sliced; i.fillCenter = false; i.color = color;
        }

        private static Sprite _soft;
        /// <summary>둥근 네모 밖으로 번지는 빛 (9-slice): 바깥 48칸이 서서히 사라진다.</summary>
        private static Sprite SoftGlow
        {
            get
            {
                if (_soft != null) return _soft;
                const int fade = 48, core = 24, size = (fade + core) * 2;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float dx = Mathf.Max(0f, fade + core - Mathf.Min(x + 0.5f, size - x - 0.5f)), dy = Mathf.Max(0f, fade + core - Mathf.Min(y + 0.5f, size - y - 0.5f));
                        float a = Mathf.Clamp01(1f - Mathf.Max(0f, Mathf.Sqrt(dx * dx + dy * dy) - core) / fade);
                        px[y * size + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
                    }
                tex.SetPixels32(px);
                tex.Apply();
                const float b = fade + core - 2;
                return _soft = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            }
        }

        // ---------------- 움직임 ----------------

        private static void Angle(Card c, float deg)
        {
            c.Spin.localRotation = Quaternion.Euler(0f, deg, 0f);
            bool back = Mathf.Cos(deg * Mathf.Deg2Rad) > 0f;
            if (c.Back.activeSelf != back) c.Back.SetActive(back);
            if (c.Front.activeSelf == back) c.Front.SetActive(!back);
        }

        private static void Glow(Card c, float a) => c.Glow.color = new Color(c.Color.r, c.Color.g, c.Color.b, a);
        private static float After(int rank) => rank >= 4 ? 1f : rank == 3 ? 0.8f : rank == 2 ? 0.35f : 0f;

        /// <summary>닫힌 카드의 귀띔: 희귀 = 옅은 빛, 영웅 · 전설 = 숨 쉬는 빛 (Update), 일반 · 고급 = 없음.</summary>
        private static void Hint(Card c)
        {
            c.Hinting = c.Rank >= 3;
            Glow(c, c.Rank == 2 ? 0.45f : 0f);
        }

        private void Shake(float power, float seconds) { _shakePower = power * 3f; _shakeLeft = _shakeFor = seconds; }

        private void Flash(Color c, float alpha, float seconds) => StartCoroutine(FlashRun(c, alpha, seconds));

        private IEnumerator FlashRun(Color c, float alpha, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = 1f - t / seconds;
                _flash.color = new Color(c.r, c.g, c.b, alpha * k * k);
                yield return null;
            }
            _flash.color = new Color(1f, 1f, 1f, 0f);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime, now = Time.unscaledTime;
            if (_shakeLeft > 0f)
            {
                _shakeLeft -= dt;
                _stage.anchoredPosition = _shakeLeft <= 0f ? Vector2.zero : UnityEngine.Random.insideUnitCircle * _shakePower * (_shakeLeft / _shakeFor);
            }
            if (_gather)
            {
                _gatherDue += dt * 180f;
                for (; _gatherDue >= 1f; _gatherDue -= 1f)
                {
                    float a = UnityEngine.Random.value * Mathf.PI * 2f, d = UnityEngine.Random.Range(330f, 630f);
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    _fx.Spawn(SealAt + dir * d, -dir * d / 32f, 30f, UnityEngine.Random.Range(3f, 7.8f), _tone);
                }
            }
            foreach (var c in _cards)
            {
                if (!c.Hinting || c.Open || !c.Dealt) continue;
                bool legend = c.Rank >= 4;
                float beat = legend ? 0.8f : 1.3f;
                Glow(c, 0.45f + 0.55f * (0.5f - 0.5f * Mathf.Cos(now * Mathf.PI * 2f / beat)));
                if (legend)
                {
                    float p = Mathf.Repeat(now, 1.5f) / 1.5f; // 가끔 들썩
                    c.Spin.localRotation = Quaternion.Euler(0f, 0f, p > 0.88f ? Mathf.Sin((p - 0.88f) / 0.12f * Mathf.PI * 3f) * 3f : 0f);
                }
                if (UnityEngine.Random.value < (legend ? 33f : 17f) * dt)
                {
                    var s = c.Rt.sizeDelta;
                    _fx.Spawn(c.Home + new Vector2(UnityEngine.Random.Range(-s.x, s.x) / 2f, -s.y / 2f + UnityEngine.Random.Range(0f, 24f)),
                        new Vector2(UnityEngine.Random.Range(-0.6f, 0.6f), UnityEngine.Random.Range(2.1f, 5.7f)), UnityEngine.Random.Range(35f, 70f), UnityEngine.Random.Range(2.4f, 6.9f), c.Color);
                }
            }
        }

        private static readonly Vector2 SealAt = new Vector2(0f, 120f);

        private IEnumerator Wait(float seconds, bool canSkip = false)
        {
            if (canSkip) _skip = false;
            for (float t = 0f; t < seconds && !(canSkip && _skip); t += Time.unscaledDeltaTime) yield return null;
        }

        /// <summary>도장에 빛이 모이고 등급 색이 하나씩 올라 가장 높은 등급에서 멈춤 → 터짐 → 카드 나눠 줌. 누르면 건너뜀.</summary>
        private IEnumerator Intro()
        {
            foreach (var c in _cards) c.Rt.gameObject.SetActive(false);
            int top = 0;
            foreach (var c in _cards) top = Mathf.Max(top, c.Rank);
            var seal = Centre(Ui.Rect(_stage, "Seal"), SealAt, new Vector2(330f, 330f));
            var aura = Ui.Fill(Ui.Rect(seal, "Aura"));
            var ai = aura.gameObject.AddComponent<Image>(); ai.sprite = SegmentArt.Glow; ai.raycastTarget = false;
            var body = Ui.Fill(Ui.Rect(seal, "Body"));
            var bi = Ui.Background(body, Wood); bi.sprite = UiShapes.Circle; bi.raycastTarget = false;
            var edge = Ui.Fill(Ui.Rect(seal, "Edge")).gameObject.AddComponent<Image>();
            edge.sprite = UiKit.Ring(165, 10); edge.raycastTarget = false; edge.color = Brass;
            Icons.Centered(seal, "ico.sword", 160f, Gilt);

            _gather = true;
            _skip = false;
            float all = 0f;
            for (int i = 0; i <= Mathf.Max(1, top) && !_skip; i++)
            {
                _tone = i == 0 ? Color.white : Tone[i];
                edge.color = _tone;
                ai.color = new Color(_tone.r, _tone.g, _tone.b, 0.9f);
                float grow = 120f + i * 60f;
                aura.offsetMin = new Vector2(-grow, -grow); aura.offsetMax = new Vector2(grow, grow);
                Sfx.Play("drum", 0.35f + i * 0.12f);
                for (float t = 0f; t < 0.39f && !_skip; t += Time.unscaledDeltaTime)
                {
                    all += Time.unscaledDeltaTime;
                    float s = Mathf.Lerp(1f, 0.82f, all / 1.5f);
                    seal.localScale = new Vector3(s, s, 1f);
                    seal.anchoredPosition = SealAt + UnityEngine.Random.insideUnitCircle * (3f + i * 4.8f);
                    yield return null;
                }
            }
            _gather = false;
            _tone = top == 0 ? Tone[1] : Tone[top]; // 건너뛰어도 가장 높은 등급 색으로 터진다
            Sfx.Play("clash", 0.8f);
            Flash(_tone, 0.95f, 0.48f);
            _fx.Burst(SealAt, _tone, top > 2 ? 130 : 70, 24f);
            Shake(top > 2 ? 6f : 2f, 0.3f);
            Destroy(seal.gameObject);

            foreach (var c in _cards) { StartCoroutine(Deal(c)); yield return Wait(0.07f); }
            yield return Wait(0.43f);
            _phase = Phase.Play;
            Refresh();
        }

        private IEnumerator Deal(Card c)
        {
            c.Rt.gameObject.SetActive(true);
            float turn = UnityEngine.Random.Range(-200f, 200f);
            const float Dur = 0.43f;
            for (float t = 0f; t < Dur; t += Time.unscaledDeltaTime)
            {
                float k = 1f - Mathf.Pow(1f - t / Dur, 3f);
                c.Rt.anchoredPosition = Vector2.Lerp(SealAt, c.Home, k);
                c.Rt.localRotation = Quaternion.Euler(0f, 0f, turn * (1f - k));
                float s = Mathf.Lerp(0.2f, 1f, k);
                c.Rt.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            Rest(c);
            c.Dealt = true;
            Hint(c);
        }

        private static void Rest(Card c)
        {
            c.Rt.anchoredPosition = c.Home;
            c.Rt.localRotation = Quaternion.identity;
            c.Rt.localScale = Vector3.one;
        }

        private void Tap(Card c)
        {
            _skip = true; // 연출 중이면 건너뛰기
            if (_phase != Phase.Play) return;
            if (c.Open) { if (_opening == 0) _spec.Detail?.Invoke(c.Pull.GeneralId, Opened()); return; }
            StartCoroutine(OpenCard(c));
        }

        private bool[] Opened()
        {
            var o = new bool[_cards.Count];
            for (int i = 0; i < o.Length; i++) o[i] = _cards[i].Open;
            return o;
        }

        private IEnumerator OpenCard(Card c)
        {
            if (c.Open) yield break;
            c.Open = true;
            c.Hinting = false;
            _opening++;
            c.Spin.localRotation = Quaternion.identity;
            if (c.Rank >= 4) yield return OpenLegend(c);
            else yield return OpenPlain(c);
            _opening--;
            if (_phase == Phase.Play && _opening == 0) Refresh();
        }

        /// <summary>일반 ~ 영웅: 떠오르며 한 바퀴 반 (영웅은 먼저 떨고 두 바퀴 반 + 번쩍 + 화면 흔들림).</summary>
        private IEnumerator OpenPlain(Card c)
        {
            bool hero = c.Rank == 3;
            if (hero)
            {
                _fx.Burst(c.Home, c.Color, 18, 9f);
                for (float t = 0f; t < 0.3f; t += Time.unscaledDeltaTime) { c.Rt.anchoredPosition = c.Home + UnityEngine.Random.insideUnitCircle * 9f; yield return null; }
            }
            c.Rt.SetAsLastSibling();
            Sfx.Play("arrow", 0.5f);
            float dur = 0.52f + c.Rank * 0.11f, hit = 0.18f + c.Rank * 0.06f, turn = hero ? 900f : 540f, big = hero ? 0.3f : 0.14f;
            bool fired = false;
            for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
            {
                float k = t / dur, up = Mathf.Sin(k * Mathf.PI);
                Angle(c, turn * Ease(k));
                c.Rt.anchoredPosition = c.Home + new Vector2(0f, 36f * up);
                c.Rt.localScale = new Vector3(1f + big * up, 1f + big * up, 1f);
                if (!fired && t >= hit)
                {
                    fired = true;
                    _fx.Burst(c.Home, c.Color, new[] { 8, 18, 38, 90 }[c.Rank], new[] { 6f, 9f, 13.5f, 21f }[c.Rank]);
                    if (hero) { Flash(c.Color, 0.5f, 0.38f); Shake(3f, 0.22f); Sfx.Play("horn", 0.6f); }
                }
                yield return null;
            }
            Angle(c, 180f);
            Rest(c);
            Glow(c, After(c.Rank));
        }

        /// <summary>전설: 화면이 어두워지고 카드가 가운데로 날아와 커짐 → 떨림 → 세 바퀴 반 + 흰 금빛 → "전설 / ○○ 합류" → 누르거나 2.6초 뒤 제자리.</summary>
        private IEnumerator OpenLegend(Card c)
        {
            var was = _phase;
            _phase = Phase.Busy;
            Ui.Clear(_buttons);
            _top.text = "";
            bool one = _cards.Count == 1;
            Vector2 mid = new Vector2(0f, 40f);
            float size = one ? 1.15f : 2.4f;
            c.Rt.SetParent(_showLayer, false);
            Glow(c, 1f);
            Sfx.Play("gong", 0.9f);
            for (float t = 0f; t < 0.48f; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.48f);
                _showDim.color = new Color(0.02f, 0.012f, 0.008f, 0.86f * Mathf.Min(1f, t / 0.35f));
                c.Rt.anchoredPosition = Vector2.Lerp(c.Home, mid, k);
                float s = Mathf.Lerp(1f, size, k);
                c.Rt.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            c.Rt.localScale = new Vector3(size, size, 1f);
            _rays.Rays(mid, c.Color, 0.55f);
            for (float t = 0f; t < 0.65f; t += Time.unscaledDeltaTime) { c.Rt.anchoredPosition = mid + UnityEngine.Random.insideUnitCircle * 14f; yield return null; }
            c.Rt.anchoredPosition = mid;
            _rays.Rays(mid, c.Color, 1f);
            bool fired = false;
            for (float t = 0f; t < 1.05f; t += Time.unscaledDeltaTime)
            {
                Angle(c, 1260f * Ease(t / 1.05f));
                if (!fired && t >= 0.52f)
                {
                    fired = true;
                    Flash(new Color(1f, 0.953f, 0.81f), 1f, 0.7f);
                    _fx.Burst(mid, c.Color, 170, 30f);
                    _fx.Burst(mid, Color.white, 50, 18f);
                    Shake(7f, 0.38f);
                    Sfx.Play("cheer", 0.8f);
                }
                yield return null;
            }
            Angle(c, 180f);
            _banner.transform.Find("Name").GetComponentInChildren<Text>().text = T("ui.gacha.joined", _ctx.GeneralName(c.Pull.GeneralId));
            for (float t = 0f; t < 0.26f; t += Time.unscaledDeltaTime)
            {
                float k = t / 0.26f, s = Mathf.Lerp(2.2f, 1f, 1f - (1f - k) * (1f - k));
                _banner.alpha = k;
                _banner.transform.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            _banner.alpha = 1f;
            _banner.transform.localScale = Vector3.one;
            yield return Wait(2.6f, canSkip: true);
            _banner.alpha = 0f;
            _rays.RaysOff();
            for (float t = 0f; t < 0.36f; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.36f);
                _showDim.color = new Color(0.02f, 0.012f, 0.008f, 0.86f * (1f - k));
                c.Rt.anchoredPosition = Vector2.Lerp(mid, c.Home, k);
                float s = Mathf.Lerp(size, 1f, k);
                c.Rt.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            _showDim.color = new Color(0f, 0f, 0f, 0f);
            c.Rt.SetParent(_cardLayer, false);
            Rest(c);
            _phase = was;
        }

        private static float Ease(float k) => 1f - Mathf.Pow(1f - Mathf.Clamp01(k), 2.4f);

        /// <summary>[모두 열기]: 낮은 등급부터 잇달아, 영웅 · 전설은 맨 뒤에 하나씩.</summary>
        private IEnumerator OpenAll()
        {
            _phase = Phase.Busy;
            Ui.Clear(_buttons);
            _top.text = "";
            var left = _cards.FindAll(c => !c.Open);
            var rest = left.FindAll(c => c.Rank >= 3);
            foreach (var c in left) if (c.Rank < 3) { StartCoroutine(OpenCard(c)); yield return Wait(0.11f); }
            while (_opening > 0) yield return null;
            rest.Sort((x, y) => x.Rank.CompareTo(y.Rank));
            foreach (var c in rest) yield return OpenCard(c);
            _phase = Phase.Play;
            Refresh();
        }

        // ---------------- 글 · 버튼 ----------------

        private bool AllOpen => _cards.TrueForAll(c => c.Open);

        private void Refresh()
        {
            Ui.Clear(_buttons);
            if (!AllOpen)
            {
                _top.text = T("ui.gacha.tapToOpen");
                if (_cards.Count > 1) Paint(Ui.Button(_buttons, T("ui.gacha.openAll"), () => { if (_phase == Phase.Play) StartCoroutine(OpenAll()); }, 140, Gilt, 38), DarkInk, false);
                return;
            }
            int shards = 0;
            foreach (var c in _cards) if (c.Pull.Duplicate) shards++;
            _top.text = T("ui.gacha.summary", _cards.Count - shards, shards);
            Paint(Ui.Button(_buttons, T("ui.common.ok"), () => _spec.Close(), 140, Wood, 38), Ivory, true);
            var again = Ui.Button(_buttons, _spec.AgainText, () => _spec.Again(), 140, Gilt, 36);
            Paint(again, DarkInk, false);
            var t = again.GetComponentInChildren<Text>();
            t.alignment = TextAnchor.UpperCenter;
            t.rectTransform.offsetMax = new Vector2(t.rectTransform.offsetMax.x, -14f);
            var cost = Icons.Value(_ctx, again.transform, _spec.Currency, _spec.AgainCost.ToString("N0"), 42, 34, DarkInk);
            cost.anchorMin = new Vector2(0f, 0f); cost.anchorMax = new Vector2(1f, 0f); cost.pivot = new Vector2(0.5f, 0f);
            cost.anchoredPosition = new Vector2(0f, 16f);
            cost.sizeDelta = new Vector2(0f, 48f);
            Icons.FitCenter(cost);
            foreach (var g in cost.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            again.interactable = _spec.AgainOn;
            Ui.Fade(again, _spec.AgainOn);
        }

        private static void Paint(Button b, Color text, bool edge)
        {
            var i = (Image)b.targetGraphic;
            i.sprite = UiShapes.Rounded(70); i.type = Image.Type.Sliced;
            var t = b.GetComponentInChildren<Text>();
            t.color = text; t.fontStyle = FontStyle.Bold;
            if (edge) { Edge((RectTransform)b.transform, Brass, 70, 4, 0f); foreach (var g in b.GetComponentsInChildren<Graphic>()) if (g != i) g.raycastTarget = false; }
        }

        /// <summary>안드로이드 뒤로 키: 연출 중이면 건너뛰고, 안 연 카드가 있으면 모두 열고, 다 열렸으면 닫는다.</summary>
        public void Back()
        {
            _skip = true;
            if (_phase != Phase.Play || _opening > 0) return;
            if (AllOpen) _spec.Close();
            else StartCoroutine(OpenAll());
        }
    }
}
