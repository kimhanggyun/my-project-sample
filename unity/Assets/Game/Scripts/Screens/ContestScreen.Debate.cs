using System;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 논쟁 장면 (2027-01-01 사용자 "논쟁인데 장수가 앞으로 나가는 게 이상해"): 실내에서 탁자를 사이에 두고 제자리에 선 채 말풍선으로 겨룬다.
    /// 강한 설득 = 손을 내밀고 큰 말풍선이 날아감 · 조롱 = 짧은 말풍선이 톡톡 · 흘려듣기 = 고개를 돌려 말이 비켜 감 · 심사숙고 = "…" 과 금빛 ·
    /// 세뇌 = 어두워지고 말풍선이 에워쌈 · 철수 = 고개 숙이고 걸어 나감. 맞으면 밀려나지 않고 움찔 + 땀방울. 승패 규칙은 일기토와 같다.
    /// </summary>
    public sealed partial class ContestScreen
    {
        /// <summary>말풍선이 상대에게 닿는 때 · 세뇌가 닿는 때.</summary>
        private const float SayHit = 1.25f, EchoHit = 1.55f;
        private static readonly Color Paper = new Color(0.985f, 0.965f, 0.915f);
        private static readonly Color Ink = new Color(0.13f, 0.11f, 0.10f);

        private enum Fate { Hit, Passed, Burst }

        /// <summary>대사 차례 (돌아가며 나오게, 시작은 판마다 다르게).</summary>
        private int _line = -1;

        // ---------------- 방 ----------------

        /// <summary>논쟁 배경: 벽 · 들보 · 붉은 기둥 · 산수 족자 · 등불 · 탁자.</summary>
        private void Hall()
        {
            RectTransform At(string name, float ax, float ay, Vector2 pos, Vector2 size, Color c, Sprite sprite = null)
            {
                var rt = Ui.Rect(_stage, name);
                rt.anchorMin = rt.anchorMax = new Vector2(ax, ay);
                rt.sizeDelta = size; rt.anchoredPosition = pos;
                var img = Ui.Background(rt, c); img.raycastTarget = false;
                if (sprite != null) img.sprite = sprite;
                return rt;
            }
            RectTransform Span(string name, float x0, float x1, float y0, float y1, Color top, Color bottom)
            {
                var rt = Ui.Rect(_stage, name);
                rt.anchorMin = new Vector2(x0, y0); rt.anchorMax = new Vector2(x1, y1);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                var img = Ui.Background(rt, Color.white); img.sprite = Gradient(top, bottom); img.raycastTarget = false;
                return rt;
            }
            Span("Floor", 0f, 1f, 0f, 0.2f, new Color(0.45f, 0.33f, 0.21f), new Color(0.27f, 0.19f, 0.12f));
            Span("Skirting", 0f, 1f, 0.2f, 0.212f, new Color(0.18f, 0.12f, 0.08f), new Color(0.12f, 0.08f, 0.05f));
            // 족자: 막대 · 종이(산수) · 막대, 뒤에 은은한 빛
            At("ScrollGlow", 0.5f, 0.56f, Vector2.zero, new Vector2(900f, 900f), new Color(1f, 0.85f, 0.55f, 0.22f), Soft);
            At("Scroll", 0.5f, 0.56f, Vector2.zero, new Vector2(330f, 500f), Color.white, ScrollArt);
            foreach (float y in new[] { 256f, -256f }) At("Rod", 0.5f, 0.56f, new Vector2(0f, y), new Vector2(376f, 20f), new Color(0.30f, 0.17f, 0.10f), UiShapes.Rounded(8)).GetComponent<Image>().type = Image.Type.Sliced;
            Span("PillarL", 0.02f, 0.085f, 0.19f, 1f, new Color(0.34f, 0.12f, 0.09f), new Color(0.50f, 0.20f, 0.15f));
            Span("PillarR", 0.915f, 0.98f, 0.19f, 1f, new Color(0.34f, 0.12f, 0.09f), new Color(0.50f, 0.20f, 0.15f));
            Span("Beam", 0f, 1f, 0.915f, 0.955f, new Color(0.45f, 0.17f, 0.12f), new Color(0.28f, 0.10f, 0.07f));
            // 등불
            foreach (float x in new[] { 0.2f, 0.8f })
            {
                At("Cord", x, 0.915f, new Vector2(0f, -40f), new Vector2(4f, 80f), new Color(0.15f, 0.10f, 0.07f));
                At("LampGlow", x, 0.915f, new Vector2(0f, -120f), new Vector2(420f, 420f), new Color(1f, 0.72f, 0.35f, 0.35f), Soft);
                var lamp = At("Lamp", x, 0.915f, new Vector2(0f, -120f), new Vector2(84f, 96f), new Color(1f, 0.80f, 0.48f), UiShapes.Rounded(26));
                lamp.GetComponent<Image>().type = Image.Type.Sliced;
                foreach (float y in new[] { -72f, -168f }) At("LampRim", x, 0.915f, new Vector2(0f, y), new Vector2(56f, 12f), new Color(0.35f, 0.13f, 0.09f));
            }
            // 탁자: 상판 · 다리 · 펼친 종이 · 찻잔
            var wood = new Color(0.46f, 0.29f, 0.17f);
            At("TableShadow", 0.5f, 0.14f, new Vector2(0f, 8f), new Vector2(330f, 34f), new Color(0f, 0f, 0f, 0.4f), UiShapes.Circle);
            foreach (float x in new[] { -116f, 116f }) At("TableLeg", 0.5f, 0.14f, new Vector2(x, 78f), new Vector2(18f, 140f), Darker(wood, 0.7f));
            At("TableApron", 0.5f, 0.14f, new Vector2(0f, 132f), new Vector2(250f, 26f), Darker(wood, 0.8f));
            At("TableTop", 0.5f, 0.14f, new Vector2(0f, 154f), new Vector2(290f, 20f), wood);
            At("Sheet", 0.5f, 0.14f, new Vector2(-36f, 168f), new Vector2(120f, 8f), Paper);
            At("Cup", 0.5f, 0.14f, new Vector2(74f, 178f), new Vector2(30f, 28f), new Color(0.72f, 0.80f, 0.80f), UiShapes.Rounded(6)).GetComponent<Image>().type = Image.Type.Sliced;
        }

        /// <summary>산수 족자: 누런 종이 · 옅은 해 · 먹 산 세 겹 (멀수록 옅게, 아래는 안개).</summary>
        private static Sprite ScrollArt => Paint("scroll", 198, 300, new Vector2(0.5f, 0.5f), (x, y) =>
        {
            var c = new Color(0.90f, 0.85f, 0.73f) * (0.98f + 0.02f * Mathf.Sin(x * 0.9f + y * 1.7f));
            c.a = 1f;
            if (x < 12f || x > 186f || y < 14f || y > 286f) return new Color(0.42f, 0.33f, 0.24f); // 비단 테
            c = Over(c, new Color(0.78f, 0.36f, 0.26f, 0.75f), Cov(new Vector2(x - 138f, y - 232f).magnitude - 15f));
            void Ridge(float baseY, float amp, float seed, float ink)
            {
                float h = baseY + amp * (0.55f * Mathf.Sin(x * 0.030f + seed) + 0.3f * Mathf.Sin(x * 0.071f + seed * 2.1f) + 0.15f * Mathf.Sin(x * 0.17f + seed * 3.7f));
                float a = ink * Mathf.Clamp01(1f - (h - y) / 95f); // 아래로 갈수록 안개
                c = Over(c, new Color(0.20f, 0.21f, 0.22f, a), Cov(y - h));
            }
            Ridge(188f, 46f, 0.6f, 0.38f);
            Ridge(136f, 38f, 2.4f, 0.58f);
            Ridge(84f, 30f, 4.9f, 0.85f);
            return c;
        });

        // ---------------- 말풍선 ----------------

        /// <summary>대사 하나 (ui.contest.say.{종류}.1 ~, 돌아가며).</summary>
        private string Line(string kind)
        {
            int n = 0;
            while (Ctx.Defs.Strings.ContainsKey("ui.contest.say." + kind + "." + (n + 1))) n++;
            if (n == 0) return "…";
            if (_line < 0) _line = Random.Range(0, 100);
            return T("ui.contest.say." + kind + "." + (_line++ % n + 1));
        }

        /// <summary>말풍선: 편 색 테두리 · 흰 종이 · 꼬리, 위에 작은 행동 이름(없으면 대사만). 자리 = 장수 머리 위, 처음엔 안 보임.</summary>
        private (RectTransform rt, CanvasGroup cg) MakeBubble(Puppet p, string head, string text, int size)
        {
            var rt = Ui.Rect(_stage, "Speech");
            rt.anchorMin = rt.anchorMax = p.Root.anchorMin;
            rt.pivot = new Vector2(0.5f, 0f);
            var cg = rt.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f; cg.blocksRaycasts = false;
            var edge = Color.Lerp(p.TeamTint, Ink, 0.35f); edge.a = 1f;

            var body = Ui.Label(rt, text, size, TextAnchor.MiddleCenter, Ink);
            body.fontStyle = FontStyle.Bold; body.raycastTarget = false;
            float w = Mathf.Min(430f, body.preferredWidth + 4f);
            body.rectTransform.sizeDelta = new Vector2(w, 10f);
            float h = body.preferredHeight, top = head != null ? 34f : 0f;
            rt.sizeDelta = new Vector2(Mathf.Max(w, 90f) + 52f, h + top + 40f);

            Image Box(string name, float inset, Color c, bool tail)
            {
                var b = Ui.Rect(rt, name);
                if (tail)
                {
                    b.anchorMin = b.anchorMax = new Vector2(0.5f, 0f);
                    b.sizeDelta = Vector2.one * (44f - inset * 2f);
                    b.anchoredPosition = new Vector2(-p.Dir * 20f, 2f);
                    b.localRotation = Quaternion.Euler(0f, 0f, 45f);
                }
                else { Ui.Fill(b); b.offsetMin = Vector2.one * inset; b.offsetMax = -Vector2.one * inset; }
                var img = Ui.Background(b, c); img.raycastTarget = false;
                if (!tail) { img.sprite = UiShapes.Rounded(24); img.type = Image.Type.Sliced; }
                return img;
            }
            Box("TailEdge", 0f, edge, true); Box("Edge", 0f, edge, false);
            Box("Tail", 5f, Paper, true); Box("Paper", 5f, Paper, false);
            var br = body.rectTransform;
            br.anchorMin = br.anchorMax = br.pivot = new Vector2(0.5f, 0f);
            br.sizeDelta = new Vector2(w, h + 4f); br.anchoredPosition = new Vector2(0f, 18f);
            br.SetAsLastSibling();
            if (head != null)
            {
                var hl = Ui.Label(rt, head, 24, TextAnchor.MiddleCenter, edge);
                hl.fontStyle = FontStyle.Bold; hl.raycastTarget = false; hl.horizontalOverflow = HorizontalWrapMode.Overflow;
                var hr = hl.rectTransform;
                hr.anchorMin = hr.anchorMax = hr.pivot = new Vector2(0.5f, 1f);
                hr.sizeDelta = new Vector2(w, 30f); hr.anchoredPosition = new Vector2(0f, -14f);
            }
            rt.anchoredPosition = HeadOf(p);
            return (rt, cg);
        }

        /// <summary>머리 위 (장수 자리에서).</summary>
        private static Vector2 HeadOf(Puppet p) => new Vector2(0f, p.Lean != null ? p.Size * 0.94f : 350f);

        /// <summary>from이 본 to의 얼굴 자리 (from의 무대 기준점에서).</summary>
        private Vector2 FaceOf(Puppet from, Puppet to) =>
            new Vector2((to.Root.anchorMin.x - from.Root.anchorMin.x) * _stage.rect.width, (to.Lean != null ? to.Size * 0.68f : 250f));

        /// <summary>말하기: 머리 위에 튀어나와 읽을 동안 있다가 flyAt에 상대에게 (맞음 = 작아지며 부딪혀 터짐, 비켜 감 = 머리 위로 지나 사라짐, 깨짐 = 가운데서 흩어짐).</summary>
        private void Say(Puppet p, Puppet other, float delay, string head, string text, int size, float flyAt, float hitAt, Fate fate)
        {
            var (rt, cg) = MakeBubble(p, head, text, size);
            Vector2 a = HeadOf(p), b = FaceOf(p, other);
            PopIn(rt, cg, delay);
            Animate(flyAt, 0.01f, _ => Sfx.Play("arrow", 0.35f));
            if (fate == Fate.Passed)
            {
                Vector2 far = new Vector2(b.x * 1.75f, a.y + 110f);
                Animate(flyAt, (hitAt - flyAt) * 1.9f, t =>
                {
                    rt.anchoredPosition = Vector2.Lerp(a, far, t) + new Vector2(0f, 70f * Mathf.Sin(Mathf.PI * t));
                    rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.7f, t);
                    cg.alpha = 1f - t * t;
                }, () => UnityEngine.Object.Destroy(rt.gameObject));
                return;
            }
            float end = fate == Fate.Hit ? 1f : 0.5f;
            Animate(flyAt, hitAt - flyAt, t =>
            {
                float e = t * t;
                rt.anchoredPosition = Vector2.Lerp(a, b, e * end) + new Vector2(0f, 50f * Mathf.Sin(Mathf.PI * t));
                rt.localScale = Vector3.one * Mathf.Lerp(1f, fate == Fate.Hit ? 0.6f : 0.8f, e);
            });
            Animate(hitAt, fate == Fate.Hit ? 0.14f : 0.3f, t => { rt.localScale = Vector3.one * (fate == Fate.Hit ? 0.6f + 0.5f * t : 0.8f - 0.5f * t); cg.alpha = 1f - t; },
                () => UnityEngine.Object.Destroy(rt.gameObject));
        }

        private void PopIn(RectTransform rt, CanvasGroup cg, float delay)
        {
            rt.localScale = Vector3.one * 0.2f;
            Animate(delay, 0.2f, t =>
            {
                cg.alpha = Mathf.Clamp01(t * 3f);
                rt.localScale = Vector3.one * (t < 0.7f ? Mathf.Lerp(0.2f, 1.1f, t / 0.7f) : Mathf.Lerp(1.1f, 1f, (t - 0.7f) / 0.3f));
            });
        }

        /// <summary>제자리에서 말하고 사라지는 말풍선 (흘려듣기 · 심사숙고 · 철수 · 말문 막힘).</summary>
        private void Mutter(Puppet p, float delay, float hold, string head, string text, int size)
        {
            var (rt, cg) = MakeBubble(p, head, text, size);
            PopIn(rt, cg, delay);
            Animate(delay + hold, 0.25f, t => cg.alpha = 1f - t, () => UnityEngine.Object.Destroy(rt.gameObject));
        }

        // ---------------- 몸짓 ----------------

        /// <summary>내미는 소매 + 손 (몸 앞, 평소엔 안 보임).</summary>
        private void BuildGesture(Puppet p)
        {
            if (p.Lean == null) return;
            var g = Ui.Rect(p.Lean, "Gesture");
            g.anchorMin = g.anchorMax = new Vector2(0.5f, 0f); g.pivot = new Vector2(0.06f, 0.5f);
            float len = p.Size * 0.27f;
            g.sizeDelta = new Vector2(len, len * SleeveArt.rect.height / SleeveArt.rect.width);
            g.anchoredPosition = p.HandPos + new Vector2(-p.Size * 0.05f, p.Size * 0.09f);
            var sleeve = Ui.Background(Ui.Fill(Ui.Rect(g, "Sleeve")), Darker(p.TeamTint, 0.78f));
            sleeve.sprite = SleeveArt; sleeve.raycastTarget = false;
            var hand = Ui.Background(Ui.Fill(Ui.Rect(g, "Hand")), Color.white);
            hand.sprite = HandArt; hand.raycastTarget = false;
            p.Gesture = g.gameObject.AddComponent<CanvasGroup>();
            p.Gesture.alpha = 0f; p.Gesture.blocksRaycasts = false;
        }

        /// <summary>넓은 소매 (왼쪽 = 어깨, 오른쪽 = 소맷부리, 아래로 늘어짐). 흰색이라 편 색으로 물들인다.</summary>
        private static Sprite SleeveArt => Paint("sleeve", 240, 130, new Vector2(0.06f, 0.5f), (x, y) =>
        {
            float t = Mathf.Clamp01((x - 8f) / 172f);
            float top = 84f + 6f * t, bottom = 48f - 36f * Mathf.Pow(t, 1.4f);
            float d = Mathf.Max(Mathf.Max(y - top, bottom - y), Mathf.Max(8f - x, x - 180f));
            float k = 0.78f + 0.22f * Mathf.Clamp01((y - bottom) / (top - bottom)) + 0.05f * Mathf.Sin(x * 0.12f + y * 0.05f);
            if (x > 168f) k *= 1.25f; // 소맷부리 밝은 단
            var c = new Color(k, k, k, Cov(d));
            return c;
        });

        private static Sprite HandArt => Paint("hand", 240, 130, new Vector2(0.06f, 0.5f), (x, y) =>
        {
            var skin = new Color(0.93f, 0.78f, 0.62f);
            var c = Over(new Color(0, 0, 0, 0), skin, Cov(new Vector2((x - 192f) * 0.85f, y - 66f).magnitude - 15f));
            c = Over(c, skin, Cov(Mathf.Max(Mathf.Abs(y - 72f) - 4.6f, Mathf.Max(196f - x, x - 232f)))); // 가리키는 손가락
            return c;
        });

        private void Point(Puppet p, float delay, float hold)
        {
            if (p.Gesture == null) return;
            var rt = (RectTransform)p.Gesture.transform;
            Animate(delay, 0.2f, t => { p.Gesture.alpha = Mathf.Clamp01(t * 2f); rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-55f, 8f, 1f - (1f - t) * (1f - t))); });
            Animate(delay + 0.2f, hold, t => rt.localRotation = Quaternion.Euler(0f, 0f, 8f + 5f * Mathf.Sin(t * 16f)));
            Animate(delay + 0.2f + hold, 0.2f, t => { p.Gesture.alpha = 1f - t; rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(8f, -55f, t)); });
        }

        /// <summary>몸 기울이기 (+ = 뒤로), 갔다가 돌아옴.</summary>
        private void Lean(Puppet p, float delay, float dur, float angle)
        {
            if (p.Lean == null) return;
            Animate(delay, dur, t => p.Lean.localRotation = Quaternion.Euler(0f, 0f, angle * Mathf.Min(1f, 3f * Mathf.Min(t, 1f - t))));
        }

        /// <summary>조용히 돌아선다 (1 = 상대 쪽, -1 = 반대쪽).</summary>
        private void Look(Puppet p, float delay, float dur, float face)
        {
            float f0 = 1f; bool started = false;
            Animate(delay, dur, t =>
            {
                if (!started) { started = true; f0 = p.Facing; }
                p.Facing = Mathf.Lerp(f0, face, Mathf.SmoothStep(0f, 1f, t));
                p.Root.localScale = new Vector3(p.Dir * p.Facing, 1f, 1f);
            });
        }

        /// <summary>논쟁 행동 하나. theirs = 상대가 고른 것, hurts = 내 말이 먹혔나, leaves = 물러나는 데 성공해 그대로 나감.</summary>
        private void Talk(Puppet p, Puppet other, string action, string theirs, bool hurts, bool leaves)
        {
            string name = ActionName(action), them = _play.Def.Action(theirs).Base;
            var fate = hurts ? Fate.Hit : them == "evade" ? Fate.Passed : Fate.Burst;
            switch (_play.Def.Action(action).Base)
            {
                case "attack":
                    Point(p, 0.05f, 0.95f);
                    Lean(p, 0.05f, 1.2f, -3f);
                    Say(p, other, 0f, name, Line("attack"), 36, SayHit - 0.3f, SayHit, fate);
                    break;
                case "bow":
                    // 조롱: 어깨를 들썩이고, 짧은 비웃음이 톡톡
                    Mutter(p, 0f, 1.25f, name, Line("bow"), 30);
                    if (p.Lean != null) Animate(0.1f, 1.2f, t => p.Lean.localRotation = Quaternion.Euler(0f, 0f, 2.5f * Mathf.Sin(t * 30f) * (1f - t)));
                    for (int i = 0; i < 3; i++)
                    {
                        float at = SayHit - 0.52f + i * 0.13f;
                        Say(p, other, at - 0.2f, null, Line("jeer"), 28, at, at + 0.26f, fate);
                    }
                    break;
                case "evade":
                    // 흘려듣기: 고개를 돌리고 딴청
                    Look(p, 0.55f, 0.2f, -1f);
                    Lean(p, 0.6f, 1.2f, 4f);
                    Mutter(p, 0.25f, 1.5f, name, Line("evade"), 30);
                    Look(p, 1.75f, 0.2f, 1f);
                    break;
                case "charge":
                    // 심사숙고: 고개를 숙이고 "…", 금빛이 모임
                    Glow(p, 0.1f, 1.5f, new Color(1f, 0.85f, 0.25f));
                    Lean(p, 0.1f, 1.6f, -4f);
                    Gather(p, 0.2f, new Color(1f, 0.82f, 0.3f));
                    Mutter(p, 0f, 1.6f, name, Line("charge"), 34);
                    break;
                case "special":
                    // 세뇌: 어두워지며 이름 띠, 말풍선이 상대를 에워싸고 조여 듦
                    CutIn(p, 0f, action);
                    Glow(p, 0f, 1.2f, new Color(0.62f, 0.35f, 0.95f));
                    Sound(0.02f, "gong", 0.9f);
                    Point(p, 0.2f, 1.1f);
                    Mutter(p, 0.25f, 1.3f, null, Line("special"), 34);
                    for (int i = 0; i < 6; i++) Echo(p, other, 0.7f + i * 0.08f, i * 60f + 30f, hurts);
                    break;
                case "retreat":
                    // 철수: 고개를 숙이고 한마디 → 뒤돌아 걸어 나감 (붙들리면 몇 걸음 뒤 돌아옴)
                    Mutter(p, 0f, 1.3f, name, Line("retreat"), 30);
                    Lean(p, 0f, 0.75f, -7f);
                    Look(p, 0.8f, 0.25f, -1f);
                    if (leaves) { Ride(p, 1.05f, 1.8f, 0f, -900f, false); break; }
                    Ride(p, 1.05f, 0.5f, 0f, -110f, false);
                    Look(p, 1.75f, 0.2f, 1f);
                    Ride(p, 1.95f, 0.5f, -110f, 0f, false);
                    break;
            }
        }

        /// <summary>세뇌 말풍선 하나: 상대 둘레에 나타나 돌며 조여 들어 부딪힌다.</summary>
        private void Echo(Puppet p, Puppet other, float delay, float angle, bool hurts)
        {
            var (rt, cg) = MakeBubble(p, null, Line("echo"), 28);
            Vector2 c = FaceOf(p, other);
            float dur = EchoHit - delay;
            Animate(delay, dur, t =>
            {
                float a = (angle + 70f * t) * Mathf.Deg2Rad, r = Mathf.Lerp(290f, 60f, t * t);
                rt.anchoredPosition = c + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 0.8f - rt.sizeDelta.y * 0.5f);
                rt.localScale = Vector3.one * Mathf.Lerp(0.4f, hurts ? 0.9f : 0.7f, Mathf.Clamp01(t * 4f));
                cg.alpha = Mathf.Clamp01(t * 5f);
            });
            Animate(EchoHit, 0.25f, t => { cg.alpha = 1f - t; rt.localScale = Vector3.one * (0.9f + 0.5f * t); }, () => UnityEngine.Object.Destroy(rt.gameObject));
        }

        /// <summary>말에 맞음: 제자리에서 움찔 · 붉어짐 · 땀방울 · 평정심 숫자. 회심이면 번쩍이고 크게.</summary>
        private void Flinch(Puppet p, float delay, long damage, bool crit)
        {
            Animate(delay, 0.5f, t =>
            {
                float k = (1f - t) * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 3f + 0.2f));
                if (p.Lean != null) p.Lean.localRotation = Quaternion.Euler(0f, 0f, (crit ? 9f : 6f) * k + 1.5f * Mathf.Sin(t * 50f) * (1f - t));
                p.Body.color = Color.Lerp(new Color(1f, 0.55f, 0.5f), p.Team, t);
            });
            Sound(delay, "drum", crit ? 0.9f : 0.55f);
            for (int i = 0; i < (crit ? 3 : 2); i++) Sweat(p, delay + 0.06f + i * 0.14f, i);
            if (crit)
            {
                Flash(delay, 0.35f, 0.6f);
                Animate(delay, 0.01f, _ => { _shake = 0.35f; _hitStop = 0.12f; });
            }
            Popup(p, delay, (crit ? T("ui.contest.crit") + " " : "") + "−" + damage, crit ? new Color(1f, 0.85f, 0.2f) : new Color(1f, 0.45f, 0.38f), crit ? 64 : 50);
        }

        private static Sprite SweatArt => Paint("sweat", 40, 60, new Vector2(0.5f, 0.5f), (x, y) =>
        {
            float r = y < 22f ? 16f : 16f * Mathf.Pow(Mathf.Clamp01((58f - y) / 36f), 0.9f);
            float d = y < 22f ? new Vector2(x - 20f, y - 22f).magnitude - 16f : Mathf.Abs(x - 20f) - r;
            var c = new Color(0.62f, 0.82f, 0.96f, 0.95f * Cov(d));
            return Over(c, new Color(1f, 1f, 1f, 0.8f), Cov(new Vector2(x - 14f, y - 22f).magnitude - 4f) * Cov(d));
        });

        /// <summary>땀방울 하나: 머리 뒤쪽에서 튀어 떨어짐.</summary>
        private void Sweat(Puppet p, float delay, int i)
        {
            Animate(delay, 0.01f, _ =>
            {
                var rt = Ui.Rect(p.Lean != null ? p.Lean : p.Root, "Sweat");
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
                rt.sizeDelta = new Vector2(24f, 36f);
                var img = Ui.Background(rt, Color.white); img.sprite = SweatArt; img.raycastTarget = false;
                float size = p.Lean != null ? p.Size : 360f;
                var from = new Vector2(-size * (0.09f + 0.03f * i), size * (0.86f - 0.05f * i));
                Animate(0f, 0.7f, t =>
                {
                    rt.anchoredPosition = from + new Vector2(-46f * t, 30f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.4f)) - 90f * t * t);
                    img.color = new Color(1f, 1f, 1f, 1f - t * t);
                }, () => UnityEngine.Object.Destroy(rt.gameObject));
            });
        }

        /// <summary>말문이 막힘 (평정심 0): 고개를 떨구고 어두워짐, 넘어지지는 않는다.</summary>
        private void GiveUp(Puppet p)
        {
            Mutter(p, 0.2f, 60f, null, Line("speechless"), 30);
            Animate(0.1f, 0.7f, t =>
            {
                if (p.Lean != null) p.Lean.localRotation = Quaternion.Euler(0f, 0f, -11f * Mathf.SmoothStep(0f, 1f, t));
                p.Body.color = Color.Lerp(p.Team, Darker(p.Team, 0.55f), t);
            });
        }
    }
}
