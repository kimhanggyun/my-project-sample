using System;
using System.Collections.Generic;
using System.Text;
using Game.Battle.Model.Contests;
using Game.Flow;
using Game.Foundation.Math;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 대결 (일기토·논쟁, general-growth.md 2.4). 대전 게임처럼:
    /// 위: 좌우 장수 이름·체력 게이지·기운 게이지, 가운데 라운드·3·2·1 카운트.
    /// 무대: 두 장수가 말을 달려 들어와 마주 서고, 공개되면 고른 행동을 한다 (2026-12-03 새로 짬: 창 = 휙휙 돌려 두 번 찌르기 · 검 = 크게 들어 슥 긋기 ·
    /// 활 = 등에서 꺼내 시위를 당겨 쏨 · 회피 = 잔상 남기며 뒤로 · 기운 = 무기를 세우고 금빛이 모여듦 · 퇴각 = 말이 휙 뒤돌아 달아남 · 필살 = 어두운 무대에 이름 띠, 잔상 돌진 연타).
    /// 둘 다 치면 가운데서 무기가 부딪혀 불꽃, 회심은 히트 스톱 · 확대.
    /// 맞으면 흔들리고 피해 숫자(회심은 크게), 기운이 오르면 +%. 끝나면 쓰러지거나 물러나고, 그 자리에서 승패 · 점수 · 보상을 보여 준다 (결과 화면 없음, 2027-01-01 사용자).
    /// 논쟁은 실내에서 제자리에 선 채 말풍선으로 겨룬다 (ContestScreen.Debate.cs). 계산은 규칙 쪽(<see cref="IContestPlay"/>).
    /// 왼쪽 위 뒤로 = 싸우는 중이면 "진 것으로 처리" 알림. 자동 = 켜고 끄기 (라운드마다 대신 고르고 장면은 그대로).
    /// 장수 모습은 코드로 만든 임시 인형 (그림은 아트 단계에서 바꾼다).
    /// </summary>
    public sealed partial class ContestScreen : GameScreen
    {
        /// <summary>끝난 뒤 그 자리에서 보여 줄 것.</summary>
        public sealed class Outcome
        {
            /// <summary>바뀐 점수 (지면 −), 다음 보상까지 앞 · 뒤 값과 목표 (목표 0 = 점수 줄 없음).</summary>
            public long Points, Before, After, Target;
            /// <summary>다음 보상 이름 ("무력 +1").</summary>
            public string Next;
            /// <summary>이번에 받은 보상 줄.</summary>
            public readonly List<string> Lines = new List<string>();
            /// <summary>반영하지 못했으면 그 글 (팝업).</summary>
            public string Error;
        }

        public override bool OnBack()
        {
            if (_ask != null) { UnityEngine.Object.Destroy(_ask.gameObject); _ask = null; }
            else Back();
            return true;
        }

        private const float ChooseSeconds = 3f;   // 설계 2.7.1: 3·2·1
        private const float AutoSeconds = 0.9f;   // 자동이면 짧게 보고 바로
        private const float RevealSeconds = 2.4f, DebateRevealSeconds = 3f; // 행동 + 맞음 연출 (논쟁은 읽을 시간)
        private const float Dash = 150f;

        private enum Phase { Choosing, Reveal, Over }

        private readonly IContestPlay _play;
        /// <summary>끝나자마자 (true = 중간에 나감) 반영하고 보여 줄 것을 돌려준다.</summary>
        private readonly Func<bool, Outcome> _settle;
        private readonly Action _leave;
        /// <summary>한 번 더 (자동을 켜 두었으면 그대로).</summary>
        private readonly Action<bool> _again;
        private bool _auto;
        private Outcome _outcome;
        /// <summary>나가기 알림 (떠 있는 동안 멈춤).</summary>
        private RectTransform _ask;
        private Phase _phase;
        private float _left;
        private string _pending;
        private bool _debate;

        // 위 표시
        private Text _nameA, _nameB, _valuesA, _valuesB, _round, _count;
        private RectTransform _hpA, _hpB, _chA, _chB;
        // 무대
        private RectTransform _stage;
        private Puppet _a, _b;
        // 가운데 큰 카운트 (2026-12-03 사용자: 박진감 있게) · 번쩍임 · 흔들림 · 불티
        private Text _bigCount;
        private int _shownCount = -1;
        private Image _flash;
        private float _shake;
        /// <summary>맞는 순간 잠깐 느리게 (회심 히트 스톱) · 필살 때 무대 어둡게.</summary>
        private float _hitStop;
        private Image _dim;
        private readonly List<(RectTransform rt, float speed, float phase)> _embers = new List<(RectTransform, float, float)>();
        private Text _banner;
        private Text _detail, _sub;
        // 아래
        private RectTransform _actions;
        private readonly Dictionary<string, Button> _actionButtons = new Dictionary<string, Button>();
        private RectTransform _row;

        // 짧은 움직임 (Tick에서 돈다)
        private float _clock;
        private readonly List<Tween> _tweens = new List<Tween>();
        private sealed class Tween { public float Start, Duration; public Action<float> Step; public Action Done; }

        public ContestScreen(IContestPlay play, Func<bool, Outcome> settle, Action leave, Action<bool> again, bool auto = false)
        {
            _play = play;
            _settle = settle;
            _leave = leave;
            _again = again;
            _auto = auto;
        }

        public override void Build()
        {
            _debate = _play.Def.Id == "debate";
            Ui.Column(Root, 10, 20);
            Ui.TitleBar(Root, T("ui.contest." + _play.Def.Id), Back);
            BuildHud();
            BuildStage();
            _detail = Ui.Label(Root, "", 28, TextAnchor.MiddleCenter);
            Ui.Size(_detail, 80);

            _actions = Ui.Rect(Root, "Actions");
            var grid = _actions.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(320, 100);
            grid.spacing = new Vector2(12, 12);
            grid.childAlignment = TextAnchor.MiddleCenter;
            Ui.Size(_actions, 220);

            _row = Ui.Row(Root, "Buttons", Ui.ButtonHeight, 16);
            AutoSwitch();
            BeginChoosing();
        }

        /// <summary>아래: 자동 켜고 끄기. 켜면 이번 라운드부터 대신 고르고, 끄면 다음 고르기부터 직접 (고르는 중에 끄면 3초를 다시).</summary>
        private void AutoSwitch()
        {
            Ui.Clear(_row);
            var h = _row.GetComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            var t = Ui.Label(_row, T("ui.contest.auto"), 36, TextAnchor.MiddleRight);
            t.fontStyle = FontStyle.Bold; t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(t, 72).flexibleWidth = 0;
            Ui.Switch(_row, _auto, () =>
            {
                _auto = !_auto;
                AutoSwitch();
                if (_phase != Phase.Choosing) return;
                _left = _auto ? Mathf.Min(_left, AutoSeconds) : ChooseSeconds;
                _shownCount = -1;
                EnableActions();
            }, 136, 72);
        }

        /// <summary>뒤로: 끝났으면 목록으로, 싸우는 중이면 진 것으로 처리된다고 알린다.</summary>
        private void Back()
        {
            if (_phase == Phase.Over) { _leave?.Invoke(); return; }
            if (_play.IsOver) { ShowOver(); return; } // 마지막 장면만 남았으면 바로 결과
            if (_ask != null) return;
            _ask = (RectTransform)Ui.ConfirmWith(Root, T("ui.contest.quit.title"), T("ui.contest.quit.body"), (T("ui.contest.quit.stay"), null, Ui.ConfirmTone.Primary), (T("ui.contest.quit.leave"), () =>
            {
                var o = _settle?.Invoke(true);
                _leave?.Invoke();
                if (o?.Error != null) Toast.Error(Ctx, o.Error);
                else if (o != null) Toast.Show(o.Points < 0 ? T("ui.contest.quit.lost", -o.Points) : T("ui.contest.quit.lostZero"), bad: true);
            }, Ui.ConfirmTone.Danger)).parent;
        }

        // ---------------- 위: 게이지 ----------------

        private static readonly Color HudInk = new Color(0.11f, 0.10f, 0.12f, 0.94f);
        private static readonly Color HudText = new Color(0.96f, 0.92f, 0.84f);
        private static readonly Color Gold = new Color(0.95f, 0.76f, 0.28f);

        /// <summary>위 정보판 (2026-12-03 새로 꾸밈): 어두운 판 좌우 = 초상 · 이름 · 체력 · 기운, 가운데 = 라운드 · VS.</summary>
        private void BuildHud()
        {
            var hud = Ui.Row(Root, "Hud", 176, 8);
            hud.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            (_nameA, _hpA, _chA, _valuesA) = HudSide(hud, "A", _play.GeneralA, Palette.Ally, false);
            var mid = Ui.Rect(hud, "Mid");
            Ui.Size(mid, 176, 150).flexibleWidth = 0;
            _round = Ui.Label(mid, "", 22, TextAnchor.UpperCenter, Palette.TextDim);
            _round.rectTransform.anchorMin = new Vector2(0f, 1f); _round.rectTransform.anchorMax = Vector2.one; _round.rectTransform.pivot = new Vector2(0.5f, 1f);
            _round.rectTransform.sizeDelta = new Vector2(0f, 40f); _round.rectTransform.anchoredPosition = new Vector2(0f, -4f);
            var vs = Ui.Label(mid, "VS", 64, TextAnchor.MiddleCenter, Gold);
            vs.font = Ui.TitleFont; vs.fontStyle = FontStyle.Bold;
            Ui.Fill(vs.rectTransform);
            vs.rectTransform.offsetMin = new Vector2(0f, 0f); vs.rectTransform.offsetMax = new Vector2(0f, -30f);
            var vo = vs.gameObject.AddComponent<Outline>(); vo.effectColor = new Color(0.25f, 0.12f, 0.05f); vo.effectDistance = new Vector2(3f, -3f);
            _count = Ui.Label(mid, "", 1, TextAnchor.MiddleCenter); // 큰 카운트는 무대 가운데로 (예전 자리는 비움)
            _count.gameObject.SetActive(false);
            (_nameB, _hpB, _chB, _valuesB) = HudSide(hud, "B", _play.GeneralB, Palette.Enemy, true);
        }

        private (Text name, RectTransform hp, RectTransform charge, Text values) HudSide(RectTransform hud, string id, string generalId, Color team, bool right)
        {
            var panel = Ui.Rect(hud, id);
            Ui.Size(panel, 176, -1, -1, 1);
            var bg = Ui.Background(panel, HudInk);
            bg.sprite = UiShapes.Rounded(18); bg.type = Image.Type.Sliced;
            var edge = Ui.Rect(panel, "Edge"); // 진영 색 띠
            edge.anchorMin = new Vector2(right ? 1f : 0f, 0f); edge.anchorMax = new Vector2(right ? 1f : 0f, 1f); edge.pivot = new Vector2(right ? 1f : 0f, 0.5f);
            edge.sizeDelta = new Vector2(8f, -20f);
            Ui.Background(edge, team).raycastTarget = false;
            var pic = Ui.Rect(panel, "Portrait");
            pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(right ? 1f : 0f, 0.5f);
            pic.sizeDelta = new Vector2(120f, 120f); pic.anchoredPosition = new Vector2(right ? -18f : 18f, 0f);
            new Portrait(pic, 120, true).Show(Ctx.FaceId(generalId), Ctx.GeneralName(generalId), team);
            var col = Ui.Rect(panel, "Info");
            col.anchorMin = Vector2.zero; col.anchorMax = Vector2.one;
            col.offsetMin = new Vector2(right ? 16f : 150f, 14f); col.offsetMax = new Vector2(right ? -150f : -16f, -14f);
            Ui.Column(col, 6, 0);
            var anchor = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            var name = Ui.Label(col, Ui.Colored(Ctx.GeneralName(generalId), Color.Lerp(team, Color.white, 0.45f)), 30, anchor);
            name.fontStyle = FontStyle.Bold;
            Ui.Size(name, 40);
            var hp = Gauge(col, Palette.Good, 28, right);
            var ch = Gauge(col, Gold, 14, right);
            var values = Ui.Label(col, "", 20, anchor, new Color(HudText.r, HudText.g, HudText.b, 0.75f));
            Ui.Size(values, 30);
            return (name, hp, ch, values);
        }

        /// <summary>게이지 (오른쪽 장수는 오른쪽에서 채운다).</summary>
        private static RectTransform Gauge(Transform parent, Color color, float height, bool fromRight)
        {
            var back = Ui.Rect(parent, "Gauge");
            var bi = Ui.Background(back, new Color(0f, 0f, 0f, 0.55f));
            bi.sprite = UiShapes.Rounded(6); bi.type = Image.Type.Sliced;
            Ui.Size(back, height);
            var fill = Ui.Rect(back, "Fill");
            fill.anchorMin = new Vector2(fromRight ? 0f : 0f, 0f);
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            fill.pivot = new Vector2(fromRight ? 1f : 0f, 0.5f);
            Ui.Background(fill, color);
            return fill;
        }

        private static void SetGauge(RectTransform fill, float ratio, bool fromRight)
        {
            ratio = Mathf.Clamp01(ratio);
            if (fromRight) { fill.anchorMin = new Vector2(1f - ratio, 0f); fill.anchorMax = Vector2.one; }
            else { fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(ratio, 1f); }
            fill.offsetMin = fill.offsetMax = Vector2.zero;
        }

        private void RefreshGauges()
        {
            var def = _play.Def;
            var rounds = _play.Rounds();
            var last = rounds.Count > 0 ? rounds[rounds.Count - 1] : null;
            Fix ra = last?.ResourceA ?? def.Start, rb = last?.ResourceB ?? def.Start;
            Fix ca = last?.ChargeA ?? Fix.Zero, cb = last?.ChargeB ?? Fix.Zero;
            float start = Mathf.Max(1f, (float)def.Start.ToDisplayDouble()), full = Mathf.Max(1f, (float)def.SpecialCharge.ToDisplayDouble());
            SetGauge(_hpA, (float)ra.ToDisplayDouble() / start, false);
            SetGauge(_hpB, (float)rb.ToDisplayDouble() / start, true);
            SetGauge(_chA, (float)ca.ToDisplayDouble() / full, false);
            SetGauge(_chB, (float)cb.ToDisplayDouble() / full, true);
            _hpA.GetComponent<Image>().color = (float)ra.ToDisplayDouble() / start <= 0.3f ? Palette.Bad : Palette.Good;
            _hpB.GetComponent<Image>().color = (float)rb.ToDisplayDouble() / start <= 0.3f ? Palette.Bad : Palette.Good;
            _valuesA.text = T(def.ResourceKey) + " " + ra.FloorToLong() + "   " + T(def.ChargeKey) + " " + ca.FloorToLong() + "%" + (ca >= def.SpecialCharge ? "  " + T("ui.contest.full") : "");
            _valuesB.text = (cb >= def.SpecialCharge ? T("ui.contest.full") + "  " : "") + T(def.ResourceKey) + " " + rb.FloorToLong() + "   " + T(def.ChargeKey) + " " + cb.FloorToLong() + "%";
        }

        // ---------------- 무대: 장수 인형 ----------------

        private sealed class Puppet
        {
            /// <summary>휘두름 배율 (그림 장수 = 몸 전체를 조금 기울임, 음수 = 앞으로).</summary>
            public float SwingScale = 1f;
            public RectTransform Cape, Torso;
            public RectTransform Root, Weapon, Aura;
            public Image Body, AuraImage;
            public Text Bubble;
            public float Dir; // 앞으로 = +1 (왼쪽 장수) / -1 (오른쪽 장수)
            public Color Team;
            public float WeaponRest;
            // 대결 무기 (2026-12-03 사용자 "말만 간다고 공격이냐 — 창은 휙휙 휘두르며 찌르고, 검은 슥 긋고, 활은 등에서 꺼내 쏘고, 후퇴는 말이 휙 뒤돈다")
            public RectTransform Lean, Arm, Bow, StringA, StringB, NockArrow;
            public CanvasGroup ArmGroup;
            public string Kind;            // spear · sword · null (논쟁 · 도형 인형)
            public float ArmRest, ArmAngle, ArmPush, WeaponLen, BowScale;
            public Vector2 HandPos, BackPos;
            public float Size;
            public Color TeamTint;
            /// <summary>보는 쪽 (1 = 상대 쪽, -1 = 뒤돌아섬).</summary>
            public float Facing = 1f;
            /// <summary>논쟁: 내미는 소매와 손.</summary>
            public CanvasGroup Gesture;
        }

        private void BuildStage()
        {
            // 바깥 틀(Frame) = 세로 묶음이 자리를 정하고 가림, 안쪽(_stage) = 흔들리는 무대 (바깥을 흔들면 묶음 자리가 깨져 무대가 왼쪽 위로 튀었음 — 2026-12-03 캡처)
            var frame = Ui.Rect(Root, "Stage");
            Ui.Size(frame, flexibleHeight: 1);
            frame.gameObject.AddComponent<RectMask2D>();
            _stage = Ui.Fill(Ui.Rect(frame, "Inner"));
            _stage.offsetMin = new Vector2(-40f, -40f); _stage.offsetMax = new Vector2(40f, 40f); // 흔들려도 가장자리가 비지 않게
            // 하늘: 위 먹빛 남색 → 아래 노을 (일기토) / 위 먹 → 아래 옅은 금빛 (논쟁)
            var sky = Ui.Background(_stage, Color.white);
            sky.sprite = _debate ? Gradient(new Color(0.20f, 0.16f, 0.12f), new Color(0.36f, 0.29f, 0.21f)) : Gradient(new Color(0.07f, 0.07f, 0.16f), new Color(0.78f, 0.36f, 0.18f));
            if (_debate) Hall(); else Field();
            // 필살 때 배경만 어둡게 (장수는 밝게 남음)
            _dim = Ui.Background(Ui.Fill(Ui.Rect(_stage, "Dim")), new Color(0f, 0f, 0f, 0f));
            _dim.raycastTarget = false;
            _a = MakeFigure(0.27f, Palette.Ally, +1f, _play.GeneralA, true);
            _b = MakeFigure(0.73f, Palette.Enemy, -1f, _play.GeneralB, false);
            // 들어오기: 두 장수가 양옆에서 말을 달려 (논쟁은 걸어서) 마주 선다
            Ride(_a, 0.05f, 0.9f, -560f, 0f);
            Ride(_b, 0.05f, 0.9f, -560f, 0f);
            Sound(0.05f, "drum", 0.7f);
            Overlay();
        }

        /// <summary>일기토 배경: 달 · 먼 산 · 들판 · 불티.</summary>
        private void Field()
        {
            var moon = Ui.Rect(_stage, "Moon");
            moon.anchorMin = moon.anchorMax = new Vector2(0.5f, 0.66f);
            moon.sizeDelta = new Vector2(520f, 520f);
            var mi = Ui.Background(moon, new Color(1f, 0.82f, 0.5f, 0.45f)); mi.sprite = Soft; mi.raycastTarget = false;
            var disc = Ui.Rect(_stage, "Disc");
            disc.anchorMin = disc.anchorMax = new Vector2(0.5f, 0.66f);
            disc.sizeDelta = new Vector2(190f, 190f);
            var di = Ui.Background(disc, new Color(1f, 0.92f, 0.72f, 0.9f)); di.sprite = UiShapes.Circle; di.raycastTarget = false;
            // 먼 산 그림자
            foreach (var (x, w, h, k) in new[] { (0.12f, 520f, 210f, 0.55f), (0.55f, 640f, 260f, 0.45f), (0.92f, 480f, 190f, 0.6f) })
            {
                var hill = Ui.Rect(_stage, "Hill");
                hill.anchorMin = hill.anchorMax = new Vector2(x, 0.2f); hill.pivot = new Vector2(0.5f, 0.5f);
                hill.sizeDelta = new Vector2(w, h * 2f);
                var hi = Ui.Background(hill, new Color(0.10f * k, 0.08f * k, 0.12f * k, 0.95f)); hi.sprite = UiShapes.Circle; hi.raycastTarget = false;
            }
            var ground = Ui.Rect(_stage, "Ground");
            ground.anchorMin = new Vector2(0f, 0f);
            ground.anchorMax = new Vector2(1f, 0.2f);
            ground.offsetMin = ground.offsetMax = Vector2.zero;
            var gi = Ui.Background(ground, Color.white);
            gi.sprite = Gradient(new Color(0.20f, 0.15f, 0.10f), new Color(0.36f, 0.27f, 0.17f));
            gi.raycastTarget = false;
            var horizon = Ui.Rect(_stage, "Horizon");
            horizon.anchorMin = new Vector2(0f, 0.2f); horizon.anchorMax = new Vector2(1f, 0.2f);
            horizon.sizeDelta = new Vector2(0f, 4f);
            Ui.Background(horizon, new Color(1f, 0.75f, 0.4f, 0.55f)).raycastTarget = false;
            // 불티 (천천히 떠오름)
            for (int i = 0; i < 14; i++)
            {
                var e = Ui.Rect(_stage, "Ember");
                e.anchorMin = e.anchorMax = new Vector2(Random.value, 0f);
                float sz = 8f + Random.value * 14f;
                e.sizeDelta = new Vector2(sz, sz);
                var ei = Ui.Background(e, new Color(1f, 0.6f, 0.25f, 0.8f)); ei.sprite = Soft; ei.raycastTarget = false;
                _embers.Add((e, 40f + Random.value * 60f, Random.value * 10f));
            }
        }

        /// <summary>장수 위에 겹치는 것: 큰 카운트 · 번쩍임 · 끝난 글.</summary>
        private void Overlay()
        {
            // 가운데 큰 카운트 (3 · 2 · 1 → 대결!)
            _bigCount = Ui.Label(_stage, "", 220, TextAnchor.MiddleCenter, Color.white);
            _bigCount.font = Ui.TitleFont; _bigCount.fontStyle = FontStyle.Bold; _bigCount.raycastTarget = false;
            _bigCount.horizontalOverflow = HorizontalWrapMode.Overflow; _bigCount.verticalOverflow = VerticalWrapMode.Overflow;
            var bcr = _bigCount.rectTransform;
            bcr.anchorMin = bcr.anchorMax = new Vector2(0.5f, 0.6f); bcr.sizeDelta = new Vector2(900f, 300f);
            var bo = _bigCount.gameObject.AddComponent<Outline>(); bo.effectColor = new Color(0.15f, 0.05f, 0.02f, 0.9f); bo.effectDistance = new Vector2(5f, -5f);
            var bs = _bigCount.gameObject.AddComponent<Shadow>(); bs.effectColor = new Color(0f, 0f, 0f, 0.6f); bs.effectDistance = new Vector2(8f, -10f);
            _flash = Ui.Background(Ui.Fill(Ui.Rect(_stage, "Flash")), new Color(1f, 1f, 1f, 0f));
            _flash.raycastTarget = false;
            // 끝난 글: 큰 승리 · 패배, 그 아래 까닭 한 줄
            _banner = StageText(160, 0.80f, 220f, 5f);
            _banner.font = Ui.TitleFont;
            _sub = StageText(40, 0.80f, 60f, 2f);
            _sub.rectTransform.anchoredPosition = new Vector2(0f, -130f);
        }

        private Text StageText(int size, float y, float height, float outline)
        {
            var t = Ui.Label(_stage, "", size, TextAnchor.MiddleCenter, Color.white);
            t.fontStyle = FontStyle.Bold; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            var o = t.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.08f, 0.04f, 0.02f, 0.9f); o.effectDistance = new Vector2(outline, -outline);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, y);
            rt.sizeDelta = new Vector2(900f, height);
            return t;
        }

        private static RectTransform Part(Transform parent, string name, Vector2 pos, Vector2 size, Color color, Sprite sprite = null, Vector2? pivot = null)
        {
            var rt = Ui.Rect(parent, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            var img = Ui.Background(rt, color);
            img.raycastTarget = false;
            if (sprite != null) img.sprite = sprite;
            return rt;
        }

        /// <summary>일기토면 장수가 타는 것 (R-90: 지금 능력치 기준, 정의의 mount 우선). 논쟁은 걸어서 (null).</summary>
        private string MountOf(string generalId)
        {
            if (_debate || generalId == null) return null;
            var g = Ctx.State.FindGeneral(generalId);
            Game.Foundation.Math.Fix Stat(string id) => g != null ? Game.Campaign.Roster.CorpsValidator.EffectiveStat(Ctx.Defs, g, id)
                : Ctx.Defs.Generals.TryGetValue(generalId, out var d) ? d.Stats.Get(id) : Game.Foundation.Math.Fix.Zero;
            return Ctx.Defs.Mounts.Resolve(Ctx.Defs, generalId, Stat("might"), Stat("intellect"));
        }

        /// <summary>탈것 그림 (R-90, 임시 도형): 말 = 흰 말, 가마 = 나무 가마 + 지붕 + 메는 사람 둘. 탄 사람이 앉는 높이를 돌려준다.</summary>
        private static float MountParts(RectTransform root, string mount, Color team)
        {
            if (mount == null) return 0f;
            var circle = UiShapes.Circle;
            if (mount == Game.Data.Defs.MountRules.Palanquin)
            {
                var wood = new Color(0.45f, 0.28f, 0.16f);
                foreach (float x in new[] { -125f, 125f }) // 메는 사람
                {
                    Part(root, "BearerLeg", new Vector2(x, 30f), new Vector2(22f, 60f), new Color(0.22f, 0.2f, 0.18f));
                    Part(root, "Bearer", new Vector2(x, 82f), new Vector2(40f, 56f), Darker(team, 0.8f));
                    Part(root, "BearerHead", new Vector2(x, 128f), new Vector2(34f, 34f), new Color(0.93f, 0.8f, 0.66f), circle);
                }
                Part(root, "Pole", new Vector2(0f, 104f), new Vector2(300f, 10f), wood);
                Part(root, "Box", new Vector2(0f, 120f), new Vector2(150f, 70f), wood);
                return 90f;
            }
            var horse = new Color(0.9f, 0.88f, 0.84f);
            var hoof = new Color(0.55f, 0.5f, 0.45f);
            foreach (float x in new[] { -70f, -48f, 48f, 70f })
                Part(root, "HorseLeg", new Vector2(x, 34f), new Vector2(18f, 68f), x < 0 ? Darker(horse, 0.9f) : horse);
            foreach (float x in new[] { -70f, -48f, 48f, 70f })
                Part(root, "Hoof", new Vector2(x, 4f), new Vector2(20f, 10f), hoof);
            Part(root, "Tail", new Vector2(-104f, 92f), new Vector2(18f, 60f), Darker(horse, 0.8f)).localRotation = Quaternion.Euler(0f, 0f, -25f);
            Part(root, "HorseBody", new Vector2(0f, 92f), new Vector2(190f, 64f), horse);
            Part(root, "Neck", new Vector2(86f, 128f), new Vector2(38f, 76f), horse).localRotation = Quaternion.Euler(0f, 0f, -28f);
            Part(root, "HorseHead", new Vector2(116f, 156f), new Vector2(62f, 36f), horse).localRotation = Quaternion.Euler(0f, 0f, -20f);
            Part(root, "Saddle", new Vector2(0f, 122f), new Vector2(90f, 16f), team);
            return 72f;
        }

        /// <summary>
        /// 대결 장수 (2026-12-03 사용자 "장난감 병정이냐 — 현실감 있게, 적성대로 무기" · "말만 간다고 공격이냐 — 창은 휙휙 휘두르며 찌르고, 검은 슥 긋고, 활은 등에서 꺼내 쏘고, 후퇴는 말이 휙 뒤돈다"):
        /// 전투와 같은 3D 장수 모형을 옆에서 찍은 그림 + 손 무기는 따로 그려 손 자리(모형 손을 그림에 비춘 자리)에 붙여 휘두른다.
        /// 무기 = 장수 특성(적성)의 손 무기 (AptitudeRules.WeaponLine: 보병 검 + 방패 · 창병 창 · 기병 기병창 · 궁병 검 + 화살통), 활은 모두 등에 멘다. 논쟁은 맨손으로 서서 윤건 · 도포.
        /// 그림을 못 찍으면 예전 도형 인형.
        /// </summary>
        private Puppet MakeFigure(float anchorX, Color team, float dir, string generalId, bool ally)
        {
            var art = FigureLook(generalId, ally);
            if (art == null) return MakePuppet(anchorX, team, dir, MountOf(generalId));
            var root = Ui.Rect(_stage, "Fighter");
            root.anchorMin = root.anchorMax = new Vector2(anchorX, 0.14f);
            root.pivot = new Vector2(0.5f, 0f);
            float size = _debate ? 560f : 680f; // 무대에 꽉 차게 (2026-12-03 캡처: 그림 여백 때문에 작게 보였음)
            root.sizeDelta = new Vector2(size, size);
            root.localScale = new Vector3(dir, 1f, 1f);
            var p = new Puppet { Root = root, Dir = dir, Team = Color.white, TeamTint = team, SwingScale = -0.12f, Size = size };
            Part(root, "Shadow", new Vector2(0f, 10f), new Vector2(size * 0.62f, 40f), new Color(0f, 0f, 0f, 0.45f), UiShapes.Circle);
            Part(root, "TeamRing", new Vector2(0f, 12f), new Vector2(size * 0.74f, 54f), new Color(team.r, team.g, team.b, 0.5f), Soft);
            p.Aura = Part(root, "Aura", new Vector2(0f, size * 0.48f), new Vector2(size * 0.95f, size * 0.95f), new Color(1f, 1f, 1f, 0f), UiShapes.Circle);
            p.AuraImage = p.Aura.GetComponent<Image>();
            // 몸 전체가 발밑을 축으로 기울도록 (맞으면 뒤로 젖힘 · 달리면 흔들림)
            var lean = Ui.Rect(root, "Lean");
            lean.anchorMin = lean.anchorMax = new Vector2(0.5f, 0f); lean.pivot = new Vector2(0.5f, 0f);
            lean.sizeDelta = new Vector2(size, size); lean.anchoredPosition = Vector2.zero;
            p.Weapon = lean; p.Lean = lean;
            p.WeaponRest = 0f;
            Vector2 L(Vector2 uv) => new Vector2((1f - uv.x - 0.5f) * size, uv.y * size); // 그림(뒤집힘) 자리 → Lean 자리
            p.HandPos = L(art.Hand); p.BackPos = L(art.Back);
            // 등의 활 (몸 뒤 = 그림보다 먼저)
            if (art.Kind != null) BuildBow(p);
            var img = Ui.Background(Ui.Fill(Ui.Rect(lean, "Figure")), Color.white);
            img.sprite = art.Sprite; img.preserveAspect = true; img.raycastTarget = false;
            img.rectTransform.localScale = new Vector3(-1f, 1f, 1f); // 모형 앞(+z)이 그림 왼쪽 → 뒤집어 오른쪽을 봄 (상대 쪽은 root가 다시 뒤집음)
            p.Body = img;
            if (art.Kind != null) BuildArm(p, art.Kind);
            if (_debate) BuildGesture(p);
            p.Bubble = Ui.Label(_stage, "", 32, TextAnchor.MiddleCenter);
            var bub = p.Bubble.rectTransform;
            bub.anchorMin = bub.anchorMax = new Vector2(anchorX, 0.14f);
            bub.pivot = new Vector2(0.5f, 0f);
            bub.sizeDelta = new Vector2(300f, 60f);
            bub.anchoredPosition = new Vector2(0f, size * 0.92f);
            var bo = p.Bubble.gameObject.AddComponent<Outline>(); bo.effectColor = new Color(0f, 0f, 0f, 0.85f); bo.effectDistance = new Vector2(2f, -2f);
            return p;
        }

        private sealed class FigureArt { public Sprite Sprite; public string Kind; public Vector2 Hand, Back; }

        /// <summary>그 장수의 대결 그림 (손 무기 없이) + 무기 종류 + 손 · 등 자리 (그림 안 0~1).</summary>
        private FigureArt FigureLook(string generalId, bool ally)
        {
            try
            {
                var g = generalId != null ? Ctx.State.FindGeneral(generalId) : null;
                Fix Stat(string id) => g != null ? Game.Campaign.Roster.CorpsValidator.EffectiveStat(Ctx.Defs, g, id)
                    : generalId != null && Ctx.Defs.Generals.TryGetValue(generalId, out var d) ? d.Stats.Get(id) : Fix.FromInt(50);
                long might = Stat("might").FloorToLong(), intel = Stat("intellect").FloorToLong();
                string preset = might >= intel + 10 ? "warrior" : intel >= might + 10 ? "strategist" : "standard";
                var look = Game.Unity.Battle3D.SoldierLook.ForGeneral(Ctx, preset, false);
                // 무기 = 장수 특성, 여럿이면 이끄는 부대와 같은 것 (연습 상대는 얼굴 장수의 특성)
                var gu = generalId != null ? Game.Campaign.Roster.GeneralUnits.Of(Ctx.State, generalId) : null;
                var pool = gu?.UnitId != null ? Ctx.State.FindUnit(gu.UnitId) : null;
                string line = Game.Data.Defs.AptitudeRules.WeaponLine(Ctx.Defs, Ctx.FaceId(generalId), pool?.TroopType);
                var weapons = Game.Unity.Battle3D.SoldierLook.Resolve(Ctx, line, null, null);
                string right = weapons.Of(Game.Unity.Battle3D.LookPartLibrary.SlotRight), left = weapons.Of(Game.Unity.Battle3D.LookPartLibrary.SlotLeft);
                string kind = _debate ? null : line == "cavalry" ? "lance" : right != null && right.StartsWith("P") ? "spear" : "sword";
                look.Set(Game.Unity.Battle3D.LookPartLibrary.SlotRight, null); // 손 무기는 따로 그려 휘두른다
                look.Set(Game.Unity.Battle3D.LookPartLibrary.SlotLeft, _debate || left == null || left.StartsWith("B") ? null : left); // 방패만 남김 (활은 등에서 꺼냄)
                look.Set(Game.Unity.Battle3D.LookPartLibrary.SlotBack, _debate ? null : weapons.Of(Game.Unity.Battle3D.LookPartLibrary.SlotBack));
                // 투구 · 갑옷 (· 등이 비면 망토) = 그 장수의 초상과 같은 것 (색은 편 색)
                Game.Unity.Battle3D.GeneralLooks.DressShape(Ctx, Ctx.FaceId(generalId), look, !_debate);
                if (_debate)
                {
                    // 논쟁은 서서, 투구 · 갑옷 대신 윤건 · 긴 도포
                    look.Mounted = false;
                    look.Set(Game.Unity.Battle3D.LookPartLibrary.SlotHat, "H08");
                    look.Set(Game.Unity.Battle3D.LookPartLibrary.SlotArmor, "A07");
                }
                look.WithTeamColors(ally ? "ally" : "enemy");
                var sprite = TroopPictureRenderer.ForLookLarge(look, 512);
                if (sprite == null) return null;
                float lift = look.Mounted ? Game.Unity.Battle3D.LookMeshes.RiderLift : 0f;
                float k = look.General ? Game.Unity.Battle3D.SoldierMeshes.GeneralScale : 1f;
                var hand = Game.Unity.Battle3D.LookMeshes.Anchors["rightHand"]; hand.y += lift;
                var back = Game.Unity.Battle3D.LookMeshes.Anchors["back"]; back.y += lift;
                return new FigureArt
                {
                    Sprite = sprite, Kind = kind,
                    Hand = TroopPictureRenderer.LookPoint(look, hand * k),
                    Back = TroopPictureRenderer.LookPoint(look, back * k),
                };
            }
            catch (System.Exception e) { Debug.LogWarning("대결 장수 그림: " + e.Message); return null; }
        }

        // ---------------- 대결 무기 (코드로 그린 그림, 2026-12-03) ----------------

        private const float SpearLen = 0.66f, LanceLen = 0.80f, SwordLen = 0.30f, BowLen = 0.40f; // 그림 크기에 대한 길이
        private const float BowBackScale = 0.6f; // 등에 멘 활 (2026-12-03 캡처: 너무 커서 장수를 가렸음)
        private const float SpearGrip = 0.30f, LanceGrip = 0.27f, SwordGrip = 0.085f; // 쥐는 자리 (아래에서)
        private const float LanceAxis = 52f / 170f;                                // 기병창 그림에서 자루의 자리 (오른쪽은 작은 깃발)

        /// <summary>손 무기: 손 자리를 축으로 도는 팔(Arm) 아래 무기 그림 (세로 그림, 위 = 날 끝).</summary>
        private void BuildArm(Puppet p, string kind)
        {
            p.Kind = kind;
            var arm = Ui.Rect(p.Lean, "Arm");
            arm.anchorMin = arm.anchorMax = new Vector2(0.5f, 0f); arm.pivot = new Vector2(0.5f, 0.5f);
            arm.sizeDelta = Vector2.zero;
            p.Arm = arm;
            p.ArmGroup = arm.gameObject.AddComponent<CanvasGroup>();
            p.ArmGroup.blocksRaycasts = false;
            bool spear = kind == "spear", lance = kind == "lance";
            var sprite = lance ? LanceArt(p.TeamTint) : spear ? SpearArt : SwordArt;
            float grip = lance ? LanceGrip : spear ? SpearGrip : SwordGrip;
            float len = p.Size * (lance ? LanceLen : spear ? SpearLen : SwordLen);
            float w = len * sprite.rect.width / sprite.rect.height;
            var wpn = Ui.Rect(arm, "Weapon");
            wpn.anchorMin = wpn.anchorMax = new Vector2(0.5f, 0.5f);
            wpn.pivot = new Vector2(lance ? LanceAxis : 0.5f, grip);
            wpn.sizeDelta = new Vector2(w, len); wpn.anchoredPosition = Vector2.zero;
            var wi = Ui.Background(wpn, Color.white); wi.sprite = sprite; wi.raycastTarget = false;
            p.WeaponLen = len * (1f - grip);
            p.ArmRest = lance ? 62f : spear ? 72f : 78f;
            p.ArmAngle = p.ArmRest; p.ArmPush = 0f;
            ApplyArm(p);
        }

        /// <summary>등에 멘 활 (몸 뒤): 시위 두 줄 · 메긴 화살 (당길 때만).</summary>
        private void BuildBow(Puppet p)
        {
            var bow = Ui.Rect(p.Lean, "Bow");
            bow.anchorMin = bow.anchorMax = new Vector2(0.5f, 0f);
            float h = p.Size * BowLen, sc = h / BowArt.rect.height;
            bow.pivot = new Vector2(BowGripX / BowArt.rect.width, 0.5f);
            bow.sizeDelta = new Vector2(BowArt.rect.width * sc, h);
            var bi = Ui.Background(bow, Color.white); bi.sprite = BowArt; bi.raycastTarget = false;
            p.Bow = bow; p.BowScale = sc;
            p.StringA = Line(bow, new Color(0.95f, 0.92f, 0.85f));
            p.StringB = Line(bow, new Color(0.95f, 0.92f, 0.85f));
            var arrow = Ui.Rect(bow, "Nocked");
            arrow.anchorMin = arrow.anchorMax = bow.pivot; arrow.pivot = new Vector2(0f, 0.5f);
            float al = p.Size * 0.26f;
            arrow.sizeDelta = new Vector2(al, al * ArrowArt.rect.height / ArrowArt.rect.width);
            var ai = Ui.Background(arrow, Color.white); ai.sprite = ArrowArt; ai.raycastTarget = false;
            arrow.gameObject.SetActive(false);
            p.NockArrow = arrow;
            BowRest(p);
        }

        private static RectTransform Line(RectTransform parent, Color c)
        {
            var l = Ui.Rect(parent, "String");
            l.anchorMin = l.anchorMax = new Vector2(BowGripX / BowArt.rect.width, 0.5f); l.pivot = new Vector2(0.5f, 0.5f);
            var li = Ui.Background(l, c); li.raycastTarget = false;
            return l;
        }

        /// <summary>시위: 위 끝 → 오늬(nock, 쥔 자리에서 뒤로 n) → 아래 끝.</summary>
        private static void SetString(Puppet p, float pull)
        {
            float sc = p.BowScale;
            var top = new Vector2(BowTipX * sc, BowTipY * sc);
            var bot = new Vector2(BowTipX * sc, -BowTipY * sc);
            var nock = new Vector2(BowTipX * sc - pull, 0f);
            Seg(p.StringA, top, nock); Seg(p.StringB, nock, bot);
            if (p.NockArrow != null) p.NockArrow.anchoredPosition = nock;
        }

        private static void Seg(RectTransform l, Vector2 a, Vector2 b)
        {
            var d = b - a;
            l.anchoredPosition = (a + b) * 0.5f;
            l.sizeDelta = new Vector2(d.magnitude, 3f);
            l.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        /// <summary>활을 등에 (몸 뒤, 비스듬히).</summary>
        private static void BowRest(Puppet p)
        {
            if (p.Bow == null) return;
            p.Bow.SetAsFirstSibling();
            p.Bow.anchoredPosition = p.BackPos + new Vector2(-p.Size * 0.05f, p.Size * 0.03f);
            p.Bow.localRotation = Quaternion.Euler(0f, 0f, 32f);
            p.Bow.localScale = Vector3.one * BowBackScale;
            p.NockArrow.gameObject.SetActive(false);
            SetString(p, 0f);
        }

        /// <summary>팔(무기) 자세: 각도(오른쪽 = 0, 반시계) · 밀기(무기 방향으로).</summary>
        private static void ApplyArm(Puppet p)
        {
            if (p.Arm == null) return;
            p.Arm.localRotation = Quaternion.Euler(0f, 0f, p.ArmAngle - 90f);
            float r = p.ArmAngle * Mathf.Deg2Rad;
            p.Arm.anchoredPosition = p.HandPos + new Vector2(Mathf.Cos(r), Mathf.Sin(r)) * p.ArmPush;
        }

        private static readonly Dictionary<string, Sprite> ArtCache = new Dictionary<string, Sprite>();

        /// <summary>코드로 그린 그림 (한 번 그려 둠): f(x, y) = 그 화소 색.</summary>
        private static Sprite Paint(string key, int w, int h, Vector2 pivot, Func<float, float, Color> f)
        {
            if (ArtCache.TryGetValue(key, out var s) && s != null) return s;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "duel_" + key, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = f(x + 0.5f, y + 0.5f);
            tex.SetPixels(px); tex.Apply(false);
            s = Sprite.Create(tex, new Rect(0, 0, w, h), pivot, 100f);
            ArtCache[key] = s;
            return s;
        }

        /// <summary>거리(안 = 음수, 화소) → 덮임 (가장자리 부드럽게).</summary>
        private static float Cov(float d) => Mathf.Clamp01(0.5f - d);

        /// <summary>위에 덧칠 (덮임 a).</summary>
        private static Color Over(Color dst, Color src, float a)
        {
            a *= src.a;
            if (a <= 0f) return dst;
            float oa = a + dst.a * (1f - a);
            var c = (src * a + dst * dst.a * (1f - a)) / Mathf.Max(0.0001f, oa);
            c.a = oa;
            return c;
        }

        private static Color Steel(float k) => Color.Lerp(new Color(0.55f, 0.59f, 0.66f), new Color(0.97f, 0.98f, 1f), k);
        private static readonly Color GoldMetal = new Color(0.88f, 0.68f, 0.22f);

        /// <summary>창: 나무 자루 · 쇠 물미 · 붉은 술 · 금 목 · 잎 모양 날 (가운데 날등 밝게).</summary>
        private static Sprite SpearArt => Paint("spear", 48, 560, new Vector2(0.5f, SpearGrip), (x, y) =>
        {
            const float cx = 24f;
            float ax = Mathf.Abs(x - cx);
            var c = new Color(0, 0, 0, 0);
            var wood = Color.Lerp(new Color(0.28f, 0.16f, 0.08f), new Color(0.56f, 0.37f, 0.19f), Mathf.Clamp01((x - cx + 3.8f) / 7.6f)) * (0.92f + 0.08f * Mathf.Sin(y * 0.15f));
            wood.a = 1f;
            c = Over(c, wood, Cov(Mathf.Max(ax - 3.8f, Mathf.Max(-y, y - 476f))));
            c = Over(c, Steel(0.3f + 0.4f * Mathf.Clamp01((x - cx + 5f) / 10f)), Cov(Mathf.Max(ax - 5f, y - 16f)));
            if (y > 426f && y < 478f)
            {
                float hw = 4f + 13f * (478f - y) / 52f;
                var red = new Color(0.78f, 0.10f, 0.08f, 0.75f + 0.25f * Mathf.Sin(x * 1.9f + y * 0.05f));
                c = Over(c, red, Cov(ax - hw) * Mathf.Clamp01((y - 426f) / 10f));
            }
            c = Over(c, GoldMetal * (0.85f + 0.15f * Mathf.Clamp01((x - cx + 6f) / 12f)), Cov(Mathf.Max(ax - 6f, Mathf.Max(472f - y, y - 486f))));
            if (y >= 484f)
            {
                float t = (y - 484f) / 76f;
                float hw = Mathf.Max(4.5f * (1f - t), 12.5f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(Mathf.Clamp01(t), 0.75f)), 0.9f));
                var st = Steel(0.35f + 0.55f * Mathf.Clamp01((x - cx + hw) / (2f * hw + 0.01f)));
                if (ax < 1.2f) st = Steel(1f);
                c = Over(c, st, Cov(ax - hw));
            }
            return c;
        });

        /// <summary>기병창: 굵고 긴 자루 (금 띠) · 금 손막이 · 긴 날 · 날 아래 편 색 작은 깃발 (금 테, 끝이 갈라짐).</summary>
        private static Sprite LanceArt(Color team) => Paint("lance_" + ColorUtility.ToHtmlStringRGB(team), 170, 680, new Vector2(LanceAxis, LanceGrip), (x, y) =>
        {
            const float cx = 52f;
            float ax = Mathf.Abs(x - cx);
            var c = new Color(0, 0, 0, 0);
            // 깃발: 자루에서 오른쪽으로, 끝으로 갈수록 아래로 처지고 좁아짐
            float u = (x - cx - 4f) / 108f;
            if (u >= 0f && u <= 1f)
            {
                float top = 486f - 46f * u + 5f * Mathf.Sin(u * 7f), bottom = 400f - 18f * u + 5f * Mathf.Sin(u * 7f + 0.6f);
                float mid = (top + bottom) * 0.5f, notch = 1f - 0.24f * (1f - Mathf.Min(1f, Mathf.Abs(y - mid) / ((top - bottom) * 0.5f)));
                float d = Mathf.Max(Mathf.Max(y - top, bottom - y), (u - notch) * 108f);
                var cloth = new Color(team.r * 0.62f, team.g * 0.62f, team.b * 0.62f, 1f) * (0.88f + 0.16f * Mathf.Sin(u * 9f));
                cloth.a = 1f;
                c = Over(c, GoldMetal, Cov(d));
                c = Over(c, cloth, Cov(d + 5f));
            }
            var wood = Color.Lerp(new Color(0.20f, 0.07f, 0.06f), new Color(0.52f, 0.20f, 0.14f), Mathf.Clamp01((x - cx + 5.6f) / 11.2f));
            c = Over(c, wood, Cov(Mathf.Max(ax - 5.6f, Mathf.Max(6f - y, y - 502f))));
            c = Over(c, Steel(0.3f + 0.4f * Mathf.Clamp01((x - cx + 7f) / 14f)), Cov(Mathf.Max(ax - 7f, y - 20f)));
            foreach (float band in new[] { 96f, 300f, 392f, 492f })
                c = Over(c, GoldMetal, Cov(Mathf.Max(ax - 7.2f, Mathf.Abs(y - band) - 5f)));
            // 손막이: 손 바로 위, 아래가 넓은 나팔
            if (y > 204f && y < 262f)
            {
                float hw = 7f + 24f * Mathf.Pow((262f - y) / 58f, 1.6f);
                c = Over(c, GoldMetal * (0.72f + 0.34f * Mathf.Clamp01((x - cx + hw) / (2f * hw))), Cov(ax - hw));
            }
            if (y >= 498f)
            {
                float t = (y - 498f) / 180f;
                float hw = t < 0.16f ? Mathf.Lerp(6f, 14f, t / 0.16f) : 14f * Mathf.Pow(Mathf.Clamp01((1f - t) / 0.84f), 0.8f);
                var st = Steel(0.35f + 0.6f * Mathf.Clamp01((x - cx + hw) / (2f * hw + 0.01f)));
                if (ax < 1.4f) st = Steel(1f);
                c = Over(c, st, Cov(ax - hw));
            }
            return c;
        });

        /// <summary>검: 금 머리 · 붉은 감은 손잡이 · 금 코등이 · 곧은 날 (홈 · 끝은 뾰족).</summary>
        private static Sprite SwordArt => Paint("sword", 64, 300, new Vector2(0.5f, SwordGrip), (x, y) =>
        {
            const float cx = 32f;
            float ax = Mathf.Abs(x - cx);
            var c = new Color(0, 0, 0, 0);
            var wrap = Color.Lerp(new Color(0.30f, 0.07f, 0.05f), new Color(0.62f, 0.16f, 0.10f), 0.5f + 0.5f * Mathf.Sin((x + y) * 0.9f));
            c = Over(c, wrap, Cov(Mathf.Max(ax - 5.2f, Mathf.Max(6f - y, y - 46f))));
            c = Over(c, GoldMetal, Cov(new Vector2(x - cx, (y - 6f) * 1.2f).magnitude - 7.5f));
            c = Over(c, GoldMetal * (0.8f + 0.2f * Mathf.Clamp01((y - 44f) / 10f)), Cov(Mathf.Max(ax - 25f + (ax > 20f ? (ax - 20f) * 0.4f : 0f), Mathf.Max(44f - y, y - 55f))));
            if (y >= 54f)
            {
                float t = (y - 54f) / 246f;
                float hw = t < 0.86f ? 7.6f : 7.6f * (1f - t) / 0.14f;
                var st = Steel(0.4f + 0.6f * Mathf.Clamp01((x - cx + hw) / (2f * hw + 0.01f)));
                if (ax < 1.3f && t < 0.8f) st = Steel(0.25f);
                c = Over(c, st, Cov(ax - hw));
            }
            return c;
        });

        private const float BowGripX = 80f, BowTipX = 18f - 80f, BowTipY = 186f; // 활 그림 안 자리 (쥔 자리 기준)

        /// <summary>활 (세로, 쥔 자리가 앞으로 가장 나옴): 짙은 나무 · 밝은 안쪽 · 가죽 손잡이 · 뿔 끝.</summary>
        private static Sprite BowArt => Paint("bow", 110, 380, new Vector2(BowGripX / 110f, 0.5f), (x, y) =>
        {
            float v = (y - 190f) / 190f;
            float xc = BowGripX - 62f * v * v;
            float th = 3f + 4.6f * (1f - Mathf.Abs(v));
            float d = Mathf.Abs(x - xc) - th;
            var c = new Color(0, 0, 0, 0);
            var wood = Color.Lerp(new Color(0.30f, 0.16f, 0.07f), new Color(0.62f, 0.40f, 0.18f), Mathf.Clamp01((x - xc + th) / (2f * th + 0.01f)));
            c = Over(c, wood, Cov(d) * Cov(Mathf.Abs(v) * 190f - 188f));
            if (Mathf.Abs(y - 190f) < 20f) c = Over(c, new Color(0.18f, 0.10f, 0.06f), Cov(Mathf.Abs(x - xc) - th - 1.6f));
            if (Mathf.Abs(v) > 0.93f) c = Over(c, new Color(0.92f, 0.86f, 0.70f), Cov(d - 0.5f) * Cov(Mathf.Abs(v) * 190f - 188f));
            return c;
        });

        /// <summary>화살 (오른쪽 = 촉): 나무 대 · 쇠 촉 · 붉고 흰 깃.</summary>
        private static Sprite ArrowArt => Paint("arrow", 220, 20, new Vector2(0f, 0.5f), (x, y) =>
        {
            float ay = Mathf.Abs(y - 10f);
            var c = new Color(0, 0, 0, 0);
            c = Over(c, new Color(0.78f, 0.62f, 0.38f), Cov(Mathf.Max(ay - 1.6f, Mathf.Max(14f - x, x - 200f))));
            if (x > 4f && x < 40f) c = Over(c, ((int)(x / 9f) % 2 == 0) ? new Color(0.85f, 0.15f, 0.12f) : new Color(0.96f, 0.94f, 0.9f), Cov(ay - (7.5f - (x - 4f) * 0.08f)));
            if (x >= 194f) c = Over(c, Steel(0.7f), Cov(ay - 7.5f * (220f - x) / 26f));
            return c;
        });

        /// <summary>베기 궤적 초승달 (가운데 = 쥔 자리): 0° → 150°로 갈수록 굵고 밝게.</summary>
        private static Sprite CrescentArt => Paint("crescent", 256, 256, new Vector2(0.5f, 0.5f), (x, y) =>
        {
            float dx = x - 128f, dy = y - 128f;
            float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            if (ang < -5f) return new Color(0, 0, 0, 0);
            float t = Mathf.Clamp01(ang / 150f);
            if (ang > 150f) return new Color(0, 0, 0, 0);
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float hw = 2f + 14f * t;
            float a = Cov(Mathf.Abs(r - 112f) - hw) * Mathf.Pow(t, 1.4f);
            var col = Color.Lerp(new Color(1f, 0.85f, 0.45f), Color.white, Mathf.Clamp01(1f - Mathf.Abs(r - 112f) / (hw + 0.01f)));
            col.a = a;
            return col;
        });

        private Puppet MakePuppet(float anchorX, Color team, float dir, string mount = null)
        {
            var root = Ui.Rect(_stage, "Fighter");
            root.anchorMin = root.anchorMax = new Vector2(anchorX, 0.14f);
            root.pivot = new Vector2(0.5f, 0f);
            root.sizeDelta = new Vector2(220f, 330f);
            root.localScale = new Vector3(dir, 1f, 1f); // 오른쪽 장수는 좌우를 뒤집어 마주 본다
            var circle = UiShapes.Circle;
            var p = new Puppet { Root = root, Dir = dir, Team = team, TeamTint = team, Size = 420f };
            Part(root, "Shadow", new Vector2(0f, 6f), new Vector2(170f, 34f), new Color(0f, 0f, 0f, 0.35f), circle);
            Part(root, "TeamRing", new Vector2(0f, 8f), new Vector2(230f, 46f), new Color(team.r, team.g, team.b, 0.45f), Soft);
            p.Aura = Part(root, "Aura", new Vector2(0f, 160f + (mount == null ? 0f : 60f)), new Vector2(300f, 300f), new Color(1f, 1f, 1f, 0f), circle);
            p.AuraImage = p.Aura.GetComponent<Image>();
            var leg = new Color(0.22f, 0.2f, 0.18f);
            float up = MountParts(root, mount, team); // 탄 사람은 그만큼 위로 (다리는 짧게 걸침)
            if (mount != null) root.sizeDelta = new Vector2(320f, 330f + up);
            if (mount == null)
            {
                Part(root, "LegL", new Vector2(-24f, 48f), new Vector2(26f, 92f), leg);
                Part(root, "LegR", new Vector2(24f, 48f), new Vector2(26f, 92f), leg);
            }
            else Part(root, "LegSide", new Vector2(10f, up + 60f), new Vector2(26f, 56f), leg);
            // 망토 (몸 뒤, 흔들림)
            p.Cape = Part(root, "Cape", new Vector2(-30f, up + 208f), new Vector2(118f, 170f), Darker(team, 0.55f), null, new Vector2(0.5f, 1f));
            p.Body = Part(root, "Body", new Vector2(0f, up + 150f), new Vector2(100f, 120f), team).GetComponent<Image>();
            p.Torso = p.Body.rectTransform;
            p.Body.sprite = UiShapes.Rounded(18); p.Body.type = Image.Type.Sliced;
            Part(root, "Plate", new Vector2(0f, up + 160f), new Vector2(76f, 66f), new Color(0.78f, 0.62f, 0.26f)).GetComponent<Image>().sprite = UiShapes.Rounded(14);
            Part(root, "PlateInner", new Vector2(0f, up + 160f), new Vector2(58f, 48f), Darker(team, 0.85f)).GetComponent<Image>().sprite = UiShapes.Rounded(10);
            foreach (float sx in new[] { -54f, 54f })
                Part(root, "Shoulder", new Vector2(sx, up + 196f), new Vector2(46f, 34f), Gold, circle);
            Part(root, "Belt", new Vector2(0f, up + 102f), new Vector2(104f, 14f), new Color(0.3f, 0.22f, 0.12f));
            Part(root, "Buckle", new Vector2(0f, up + 102f), new Vector2(20f, 18f), Gold);
            // 무기: 일기토는 칼(긴 막대), 논쟁은 부채(짧은 판). 손 위치에서 돈다.
            p.WeaponRest = _debate ? -20f : -35f;
            p.Weapon = Part(root, "Weapon", new Vector2(56f, up + 150f), _debate ? new Vector2(46f, 70f) : new Vector2(14f, 170f),
                _debate ? new Color(0.92f, 0.86f, 0.7f) : new Color(0.75f, 0.77f, 0.8f), null, new Vector2(0.5f, 0f));
            p.Weapon.localRotation = Quaternion.Euler(0f, 0f, p.WeaponRest);
            if (!_debate)
            {
                // 칼: 날 빛 · 금 코등이
                var edgeGlow = Part(p.Weapon, "Edge", new Vector2(0f, 0f), new Vector2(30f, 170f), new Color(0.85f, 0.95f, 1f, 0.35f), Soft, new Vector2(0.5f, 0f));
                edgeGlow.anchorMin = edgeGlow.anchorMax = new Vector2(0.5f, 0f);
                var guard = Part(p.Weapon, "Guard", new Vector2(0f, 6f), new Vector2(44f, 10f), Gold);
                guard.anchorMin = guard.anchorMax = new Vector2(0.5f, 0f);
            }
            Part(root, "Head", new Vector2(0f, up + 250f), new Vector2(76f, 76f), new Color(0.93f, 0.8f, 0.66f), circle);
            Part(root, "Helmet", new Vector2(0f, up + 284f), new Vector2(88f, 34f), Darker(team, 0.75f)).GetComponent<Image>().sprite = UiShapes.Rounded(14);
            Part(root, "HelmetBand", new Vector2(0f, up + 272f), new Vector2(90f, 8f), Gold);
            Part(root, "Plume", new Vector2(0f, up + 300f), new Vector2(16f, 58f), new Color(0.85f, 0.16f, 0.12f), null, new Vector2(0.5f, 0f)).localRotation = Quaternion.Euler(0f, 0f, 12f);
            if (mount == Game.Data.Defs.MountRules.Palanquin) // 가마 지붕은 탄 사람 위
                Part(root, "Roof", new Vector2(0f, up + 330f), new Vector2(200f, 26f), Darker(team, 0.7f));
            // 말풍선 (뒤집히지 않게 무대에 따로)
            p.Bubble = Ui.Label(_stage, "", 32, TextAnchor.MiddleCenter);
            var bub = p.Bubble.rectTransform;
            bub.anchorMin = bub.anchorMax = new Vector2(anchorX, 0.14f);
            bub.pivot = new Vector2(0.5f, 0f);
            bub.sizeDelta = new Vector2(300f, 60f);
            bub.anchoredPosition = new Vector2(0f, 340f + up + (mount == Game.Data.Defs.MountRules.Palanquin ? 30f : 0f));
            return p;
        }

        private static Color Darker(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);

        private static readonly Dictionary<string, Sprite> GradientCache = new Dictionary<string, Sprite>();
        /// <summary>위 → 아래 세로 그라데이션 (2 × 64).</summary>
        private static Sprite Gradient(Color top, Color bottom)
        {
            string key = ColorUtility.ToHtmlStringRGBA(top) + ColorUtility.ToHtmlStringRGBA(bottom);
            if (GradientCache.TryGetValue(key, out var sp) && sp != null) return sp;
            var tex = new Texture2D(2, 64, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++) { var c = Color.Lerp(bottom, top, y / 63f); tex.SetPixel(0, y, c); tex.SetPixel(1, y, c); }
            tex.Apply();
            return GradientCache[key] = Sprite.Create(tex, new Rect(0, 0, 2, 64), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite _soft;
        /// <summary>가운데가 진하고 가장자리로 사라지는 흰 점 (빛 · 불티 · 베기 · 불꽃).</summary>
        private static Sprite Soft
        {
            get
            {
                if (_soft != null) return _soft;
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
                return _soft = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            }
        }

        private void ResetPuppet(Puppet p)
        {
            p.Root.anchoredPosition = Vector2.zero;
            p.Root.localRotation = Quaternion.identity;
            p.Facing = 1f;
            p.Root.localScale = new Vector3(p.Dir, 1f, 1f);
            p.Weapon.localRotation = Quaternion.Euler(0f, 0f, p.WeaponRest);
            if (p.Lean != null) { p.Lean.anchoredPosition = Vector2.zero; p.Lean.localRotation = Quaternion.identity; }
            if (p.Gesture != null) p.Gesture.alpha = 0f;
            if (p.Arm != null) { p.ArmAngle = p.ArmRest; p.ArmPush = 0f; ApplyArm(p); p.ArmGroup.alpha = 1f; }
            if (p.Bow != null) BowRest(p);
            p.Body.color = p.Team;
            p.AuraImage.color = new Color(1f, 1f, 1f, 0f);
            p.Bubble.text = "";
        }

        // ---------------- 움직임 ----------------

        private void Animate(float delay, float duration, Action<float> step, Action done = null) =>
            _tweens.Add(new Tween { Start = _clock + delay, Duration = Mathf.Max(0.01f, duration), Step = step, Done = done });

        private void RunTweens(float dt)
        {
            if (_hitStop > 0f) { _hitStop -= dt; dt *= 0.12f; } // 회심 히트 스톱
            _clock += dt;
            for (int i = 0; i < _tweens.Count; i++)
            {
                var tw = _tweens[i];
                float t = (_clock - tw.Start) / tw.Duration;
                if (t < 0f) continue;
                tw.Step(Mathf.Clamp01(t));
                if (t >= 1f) { tw.Done?.Invoke(); _tweens.RemoveAt(i); i--; }
            }
        }

        private void Move(Puppet p, float delay, float duration, float fromX, float toX, float hop = 0f) =>
            Animate(delay, duration, t => p.Root.anchoredPosition = new Vector2(p.Dir * Mathf.Lerp(fromX, toX, t), hop * Mathf.Sin(Mathf.PI * t)));

        private void Swing(Puppet p, float delay, float duration, float to) =>
            Animate(delay, duration, t => p.Weapon.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(p.WeaponRest, to, Mathf.Sin(Mathf.PI * t)) * p.SwingScale));

        private void Glow(Puppet p, float delay, float duration, Color color) =>
            Animate(delay, duration, t =>
            {
                var c = color;
                c.a = 0.65f * Mathf.Sin(Mathf.PI * t);
                p.AuraImage.color = c;
                p.Aura.localScale = Vector3.one * (0.7f + 0.5f * t);
            });

        /// <summary>팔 자세 바꾸기 (시작 값은 움직임이 시작될 때의 값). ease 0 = 고르게 · 1 = 빨리 시작해 멈춤 · 2 = 천천히 시작해 휙.</summary>
        private void Pose(Puppet p, float delay, float dur, float toAngle, float toPush, int ease = 1)
        {
            if (p.Arm == null) return;
            float a0 = 0f, d0 = 0f; bool started = false;
            Animate(delay, dur, t =>
            {
                if (!started) { started = true; a0 = p.ArmAngle; d0 = p.ArmPush; }
                float e = ease == 0 ? t : ease == 1 ? 1f - (1f - t) * (1f - t) : t * t * t;
                p.ArmAngle = Mathf.Lerp(a0, toAngle, e); p.ArmPush = Mathf.Lerp(d0, toPush, e);
                ApplyArm(p);
            });
        }

        /// <summary>돌린 뒤 각도를 0~360으로 (다음 자세가 거꾸로 감기지 않게).</summary>
        private void Unwind(Puppet p, float delay) => Animate(delay, 0.01f, _ => { p.ArmAngle = Mathf.Repeat(p.ArmAngle, 360f); if (p.ArmAngle > 270f) p.ArmAngle -= 360f; ApplyArm(p); });

        /// <summary>말 달리기: 앞뒤로 옮기며 말발굽 리듬으로 들썩 · 몸 흔들림 · 흙먼지.</summary>
        private void Ride(Puppet p, float delay, float dur, float fromX, float toX, bool dust = true)
        {
            float nextDust = 0f;
            Animate(delay, dur, t =>
            {
                float x = Mathf.Lerp(fromX, toX, Mathf.SmoothStep(0f, 1f, t));
                float beat = t * dur * 22f;
                p.Root.anchoredPosition = new Vector2(p.Dir * x, (_debate ? 8f : 18f) * Mathf.Abs(Mathf.Sin(beat)));
                if (p.Lean != null) p.Lean.localRotation = Quaternion.Euler(0f, 0f, 3.5f * Mathf.Sin(beat));
                if (dust && t >= nextDust && t < 1f) { nextDust = t + 0.06f / dur; Dust(p, 1f); }
            }, () => { if (p.Lean != null) p.Lean.localRotation = Quaternion.identity; });
        }

        /// <summary>흙먼지 한 덩이 (발밑, 뒤로 흩어짐).</summary>
        private void Dust(Puppet p, float k)
        {
            if (_debate) return;
            var d = Ui.Rect(_stage, "Dust");
            d.anchorMin = d.anchorMax = p.Root.anchorMin;
            d.SetSiblingIndex(p.Root.GetSiblingIndex());
            var start = p.Root.anchoredPosition + new Vector2(-p.Dir * p.Facing * p.Size * (0.12f + Random.value * 0.15f), 14f);
            float drift = -p.Dir * p.Facing * (60f + Random.value * 60f);
            var di = Ui.Background(d, new Color(0.62f, 0.50f, 0.36f, 0f)); di.sprite = Soft; di.raycastTarget = false;
            float s0 = (50f + Random.value * 30f) * k;
            Animate(0f, 0.55f, t =>
            {
                d.anchoredPosition = start + new Vector2(drift * t, 50f * t);
                d.sizeDelta = Vector2.one * (s0 * (1f + 1.6f * t));
                var c = di.color; c.a = 0.55f * (1f - t); di.color = c;
            }, () => UnityEngine.Object.Destroy(d.gameObject));
        }

        /// <summary>잔상: 지금 모습을 편 색으로 남기고 사라짐.</summary>
        private void Ghost(Puppet p, float delay)
        {
            Animate(delay, 0.01f, _ =>
            {
                if (p.Body == null) return;
                var g = Ui.Rect(_stage, "Ghost");
                g.anchorMin = g.anchorMax = p.Root.anchorMin; g.pivot = p.Root.pivot; g.sizeDelta = p.Root.sizeDelta;
                g.anchoredPosition = p.Root.anchoredPosition; g.localScale = p.Root.localScale;
                g.SetSiblingIndex(p.Root.GetSiblingIndex());
                var img = Ui.Background(Ui.Fill(Ui.Rect(g, "Img")), p.TeamTint);
                img.sprite = p.Body.sprite; img.preserveAspect = true; img.raycastTarget = false;
                img.rectTransform.localScale = p.Body.rectTransform.localScale;
                if (p.Lean != null) img.rectTransform.localRotation = p.Lean.localRotation;
                Animate(0f, 0.32f, t => { var c = p.TeamTint; c.a = 0.5f * (1f - t); img.color = c; }, () => UnityEngine.Object.Destroy(g.gameObject));
            });
        }

        /// <summary>말이 휙 뒤돈다 (좌우 뒤집기 + 살짝 들림 + 흙먼지 · 잔상).</summary>
        private void Turn(Puppet p, float delay, float dur, float face)
        {
            float f0 = 0f; bool started = false;
            Animate(delay, dur, t =>
            {
                if (!started) { started = true; f0 = p.Facing; Ghost(p, 0f); Dust(p, 1.4f); Dust(p, 1.2f); }
                float f = Mathf.Lerp(f0, face, Mathf.SmoothStep(0f, 1f, t));
                p.Root.localScale = new Vector3(p.Dir * f, 1f + 0.08f * Mathf.Sin(Mathf.PI * t), 1f);
                if (t >= 1f) p.Facing = face;
            });
        }

        /// <summary>창 끝 바람 줄 (찌르기): 팔 아래, 날 끝 앞으로 길게 번쩍.</summary>
        private void Streak(Puppet p, float delay, bool big)
        {
            if (p.Arm == null) return;
            Animate(delay, 0.01f, _ =>
            {
                var s = Ui.Rect(p.Arm, "Streak");
                s.anchorMin = s.anchorMax = new Vector2(0.5f, 0.5f); s.pivot = new Vector2(0.5f, 0f);
                s.anchoredPosition = new Vector2(0f, p.WeaponLen * 0.75f);
                var si = Ui.Background(s, new Color(1f, 1f, 1f, 0f)); si.sprite = Soft; si.raycastTarget = false;
                float w = big ? 46f : 30f, l = big ? 300f : 220f;
                Animate(0f, 0.16f, t =>
                {
                    s.sizeDelta = new Vector2(w * (1f - 0.5f * t), l * (0.4f + 0.6f * t));
                    si.color = new Color(1f, 0.97f, 0.85f, 0.9f * (1f - t));
                }, () => UnityEngine.Object.Destroy(s.gameObject));
            });
        }

        /// <summary>
        /// 무기 궤적 초승달: 손 자리를 가운데로, 각도 from → to (도) 를 잇는 빛 띠. 끝 쪽이 밝다.
        /// 큰 = 필살 · 회심.
        /// </summary>
        private void Arc(Puppet p, float delay, float from, float to, float radius, bool big)
        {
            if (p.Lean == null) return;
            Animate(delay, 0.01f, _ =>
            {
                var a = Ui.Rect(p.Lean, "Arc");
                a.anchorMin = a.anchorMax = new Vector2(0.5f, 0f); a.pivot = new Vector2(0.5f, 0.5f);
                a.anchoredPosition = p.HandPos;
                float sz = radius * 256f / 112f;
                a.sizeDelta = new Vector2(sz, sz);
                // 그림은 0° → 150° (끝 = 150°). 내려 베기(from > to)면 위아래를 뒤집어 끝이 to에 오게
                bool down = to < from;
                a.localScale = new Vector3(1f, down ? -1f : 1f, 1f) * (big ? 1.08f : 1f);
                a.localRotation = Quaternion.Euler(0f, 0f, down ? to + 150f : to - 150f); // 끝(밝은 쪽) = to
                var img = Ui.Background(a, big ? new Color(1f, 0.55f, 0.35f) : Color.white); img.sprite = CrescentArt; img.raycastTarget = false;
                Animate(0f, big ? 0.32f : 0.24f, t =>
                {
                    var c = img.color; c.a = 1f - t * t; img.color = c;
                    a.localScale = new Vector3(1f, down ? -1f : 1f, 1f) * ((big ? 1.08f : 1f) * (0.92f + 0.14f * t));
                }, () => UnityEngine.Object.Destroy(a.gameObject));
            });
        }

        /// <summary>소리 (때 맞춰).</summary>
        private void Sound(float delay, string id, float vol = 0.8f) => Animate(delay, 0.01f, _ => Sfx.Play(id, vol));

        /// <summary>맞는 때 (상대 행동에 따라): 찌르기 · 베기 0.55, 활 0.85, 필살 0.95.</summary>
        private float ImpactOf(string action)
        {
            switch (_play.Def.Action(action).Base)
            {
                case "bow": return _debate ? SayHit : 0.85f;
                case "special": return _debate ? EchoHit : 0.95f;
                default: return _debate ? SayHit : 0.55f;
            }
        }

        /// <summary>고른 행동 (기본 행동 id: attack / evade / charge / bow / retreat / special). 무기 인형이면 무기 종류대로, 아니면(도형) 예전 몸짓. leaves = 물러나는 데 성공해 그대로 나감.</summary>
        private void Act(Puppet p, Puppet other, string action, bool leaves)
        {
            string kind = _play.Def.Action(action).Base;
            if (p.Arm == null) { ActPlain(p, other, kind, leaves); return; }
            bool spear = p.Kind == "spear", lance = p.Kind == "lance";
            switch (kind)
            {
                case "attack" when lance:
                    // 기병창: 뒤로 물러나며 창을 겨드랑이에 눕혀 → 멀리서 달려와 크게 한 번
                    Sound(0f, "drum", 0.6f);
                    Ride(p, 0f, 0.18f, 0f, -170f, false);
                    Pose(p, 0f, 0.18f, 3f, -p.Size * 0.05f);
                    Ride(p, 0.18f, 0.4f, -170f, Dash * 1.1f);
                    Ghost(p, 0.34f); Ghost(p, 0.42f); Ghost(p, 0.5f);
                    Pose(p, 0.47f, 0.08f, 1f, p.Size * 0.13f, 2); Streak(p, 0.46f, true); Streak(p, 0.53f, true);
                    Animate(0.55f, 0.01f, _ => _shake = Mathf.Max(_shake, 0.25f));
                    Pose(p, 0.95f, 0.3f, p.ArmRest, 0f);
                    Ride(p, 0.95f, 0.45f, Dash * 1.1f, 0f);
                    break;
                case "attack":
                    Sound(0f, "drum", 0.5f);
                    Ride(p, 0f, 0.36f, 0f, Dash);
                    if (spear)
                    {
                        // 창: 머리 위에서 휙휙 두 바퀴 돌리고 → 수평으로 겨눠 → 두 번 찌르기
                        Pose(p, 0f, 0.3f, p.ArmRest - 720f, 0f, 0);
                        Arc(p, 0.08f, 200f, 60f, p.WeaponLen, false);
                        Arc(p, 0.22f, 200f, 60f, p.WeaponLen, false);
                        Unwind(p, 0.3f);
                        Pose(p, 0.31f, 0.08f, 6f, -20f);
                        Pose(p, 0.40f, 0.06f, 6f, p.Size * 0.14f, 2); Streak(p, 0.43f, false);
                        Pose(p, 0.46f, 0.05f, 8f, 0f);
                        Pose(p, 0.51f, 0.05f, 4f, p.Size * 0.20f, 2); Streak(p, 0.54f, true);
                        Pose(p, 0.66f, 0.12f, 8f, 0f);
                    }
                    else
                    {
                        // 검: 등 뒤로 크게 들어 올렸다가 → 슥 내려 긋기 (빛 궤적)
                        Pose(p, 0.08f, 0.3f, 158f, 0f);
                        Pose(p, 0.45f, 0.09f, -52f, p.Size * 0.03f, 2);
                        Arc(p, 0.47f, 158f, -52f, p.WeaponLen * 1.05f, false);
                    }
                    Pose(p, 0.85f, 0.25f, p.ArmRest, 0f);
                    Ride(p, 0.85f, 0.4f, Dash, 0f);
                    break;
                case "evade":
                    // 뒤로 훌쩍 (잔상 셋), 몸을 젖힘
                    Animate(0.1f, 0.35f, t => { p.Root.anchoredPosition = new Vector2(p.Dir * Mathf.Lerp(0f, -120f, t), 60f * Mathf.Sin(Mathf.PI * t)); if (p.Lean != null) p.Lean.localRotation = Quaternion.Euler(0f, 0f, 10f * Mathf.Sin(Mathf.PI * t)); });
                    Ghost(p, 0.12f); Ghost(p, 0.22f); Ghost(p, 0.32f);
                    Pose(p, 0.1f, 0.2f, 120f, -20f);
                    Pose(p, 0.7f, 0.25f, p.ArmRest, 0f);
                    Ride(p, 0.9f, 0.3f, -120f, 0f, false);
                    break;
                case "charge" when lance:
                    // 기운 모으기: 창을 앞으로 겨누고 말이 앞발을 든다
                    Glow(p, 0f, 1.2f, new Color(1f, 0.85f, 0.25f));
                    Pose(p, 0f, 0.25f, 14f, 0f);
                    Animate(0.1f, 1.0f, t =>
                    {
                        float k = t < 0.25f ? Mathf.SmoothStep(0f, 1f, t / 0.25f) : t > 0.8f ? Mathf.SmoothStep(1f, 0f, (t - 0.8f) / 0.2f) : 1f;
                        p.Lean.localRotation = Quaternion.Euler(0f, 0f, 15f * k + 1.2f * k * Mathf.Sin(t * 26f));
                        p.Root.anchoredPosition = new Vector2(0f, 26f * k);
                    });
                    Animate(1.08f, 0.01f, _ => { Dust(p, 1.5f); Dust(p, 1.2f); });
                    Gather(p, 0.05f, new Color(1f, 0.82f, 0.3f));
                    GroundRing(p, 0.1f, new Color(1f, 0.8f, 0.3f));
                    GroundRing(p, 0.5f, new Color(1f, 0.8f, 0.3f));
                    Pose(p, 1.15f, 0.25f, p.ArmRest, 0f);
                    break;
                case "charge":
                    // 기운 모으기: 무기를 하늘로 세워(창은 천천히 돌림) · 금빛이 모여듦 · 발밑 고리
                    Glow(p, 0f, 1.2f, new Color(1f, 0.85f, 0.25f));
                    Pose(p, 0f, 0.25f, 90f, 0f);
                    if (spear) { Pose(p, 0.25f, 0.7f, 90f - 360f, 0f, 0); Unwind(p, 0.95f); }
                    Gather(p, 0.05f, new Color(1f, 0.82f, 0.3f));
                    GroundRing(p, 0.1f, new Color(1f, 0.8f, 0.3f));
                    GroundRing(p, 0.5f, new Color(1f, 0.8f, 0.3f));
                    Pose(p, 1.0f, 0.25f, p.ArmRest, 0f);
                    break;
                case "bow":
                    // 활: 손 무기를 내리고 → 등의 활을 휙 꺼내 → 시위를 당겨 → 쏨 → 다시 등에
                    Fade(p, 0f, 0.12f, 0f);
                    BowDraw(p, other, 0.06f);
                    Fade(p, 1.1f, 0.15f, 1f);
                    break;
                case "retreat":
                    // 말이 휙 뒤돌아 달아났다가 다시 돌아섬
                    Turn(p, 0.05f, 0.2f, -1f);
                    if (leaves) { Ride(p, 0.25f, 1.1f, 0f, -900f); break; }
                    Ride(p, 0.22f, 0.5f, 0f, -170f);
                    Turn(p, 0.95f, 0.2f, 1f);
                    Ride(p, 1.15f, 0.4f, -170f, 0f);
                    break;
                case "special" when lance:
                    // 필살: 이름 띠 → 뒤로 물러나 창을 눕히고 → 무대 끝까지 꿰뚫고 지나갔다가 돌아옴
                    CutIn(p, 0f, action);
                    Glow(p, 0f, 0.7f, new Color(1f, 0.25f, 0.2f));
                    Sound(0.02f, "gong", 0.9f);
                    Pose(p, 0.3f, 0.25f, 2f, -p.Size * 0.04f);
                    Ride(p, 0.35f, 0.25f, 0f, -150f, false);
                    Flash(0.62f, 0.3f, 0.5f);
                    Animate(0.64f, 0.01f, _ => _shake = 0.45f);
                    Ride(p, 0.62f, 0.62f, -150f, 820f);
                    for (int i = 0; i < 7; i++) Ghost(p, 0.68f + i * 0.07f);
                    Pose(p, 0.8f, 0.1f, 1f, p.Size * 0.12f, 2);
                    Streak(p, 0.8f, true); Streak(p, 0.88f, true); Streak(p, 0.96f, true);
                    Pose(p, 1.3f, 0.2f, p.ArmRest, 0f);
                    Turn(p, 1.3f, 0.16f, -1f);
                    Ride(p, 1.46f, 0.55f, 820f, 0f);
                    Turn(p, 2.03f, 0.16f, 1f);
                    break;
                case "special":
                    // 필살: 화면이 어두워지며 이름 띠 → 붉은 기운 → 잔상 돌진 → 세 번 찌르기 / 엇갈려 두 번 베기
                    CutIn(p, 0f, action);
                    Glow(p, 0f, 0.7f, new Color(1f, 0.25f, 0.2f));
                    Sound(0.02f, "gong", 0.9f);
                    Flash(0.6f, 0.3f, 0.5f);
                    Animate(0.62f, 0.01f, _ => _shake = 0.4f);
                    Ride(p, 0.6f, 0.22f, 0f, Dash * 1.5f);
                    Ghost(p, 0.64f); Ghost(p, 0.7f); Ghost(p, 0.76f);
                    if (spear)
                    {
                        Pose(p, 0.5f, 0.22f, p.ArmRest - 360f, 0f, 0); Arc(p, 0.55f, 200f, 60f, p.WeaponLen, true);
                        Unwind(p, 0.72f);
                        for (int i = 0; i < 3; i++)
                        {
                            float at = 0.78f + i * 0.08f;
                            Pose(p, at, 0.04f, 4f + i * 3f, p.Size * (0.16f + 0.03f * i), 2); Streak(p, at + 0.02f, true);
                            Pose(p, at + 0.04f, 0.04f, 8f, 0f);
                        }
                    }
                    else
                    {
                        Pose(p, 0.55f, 0.18f, 165f, 0f);
                        Pose(p, 0.78f, 0.08f, -55f, p.Size * 0.03f, 2); Arc(p, 0.79f, 165f, -55f, p.WeaponLen * 1.1f, true);
                        Pose(p, 0.88f, 0.08f, 120f, 0f, 2); Arc(p, 0.89f, -40f, 120f, p.WeaponLen * 1.1f, true);
                    }
                    Pose(p, 1.15f, 0.25f, p.ArmRest, 0f);
                    Ride(p, 1.2f, 0.4f, Dash * 1.5f, 0f);
                    break;
            }
        }

        /// <summary>무기 없는 몸짓 (도형 인형 — 그림을 못 찍었을 때).</summary>
        private void ActPlain(Puppet p, Puppet other, string kind, bool leaves)
        {
            switch (kind)
            {
                case "attack":
                    Move(p, 0f, 0.25f, 0f, Dash);
                    Swing(p, 0.15f, 0.35f, 95f);
                    Move(p, 0.6f, 0.3f, Dash, 0f);
                    break;
                case "evade":
                    Move(p, 0.1f, 0.35f, 0f, -90f, 50f);
                    Move(p, 0.9f, 0.3f, -90f, 0f);
                    break;
                case "charge":
                    Glow(p, 0f, 1.1f, new Color(1f, 0.85f, 0.25f));
                    break;
                case "bow":
                    Swing(p, 0f, 0.6f, 90f);
                    Arrow(p, other, 0.25f);
                    break;
                case "retreat":
                    Move(p, 0.1f, leaves ? 0.9f : 0.5f, 0f, leaves ? -700f : -140f);
                    break;
                case "special":
                    Glow(p, 0f, 0.5f, new Color(1f, 0.25f, 0.2f));
                    Flash(0.35f, 0.4f, 0.55f);
                    Animate(0.4f, 0.01f, _ => _shake = 0.5f);
                    Move(p, 0.35f, 0.2f, 0f, Dash * 1.6f);
                    Swing(p, 0.4f, 0.35f, 120f);
                    Move(p, 0.9f, 0.3f, Dash * 1.6f, 0f);
                    break;
            }
        }

        /// <summary>손 무기 보이기 · 감추기 (활 쏠 때).</summary>
        private void Fade(Puppet p, float delay, float dur, float to)
        {
            if (p.ArmGroup == null) return;
            float a0 = 1f; bool started = false;
            Animate(delay, dur, t => { if (!started) { started = true; a0 = p.ArmGroup.alpha; } p.ArmGroup.alpha = Mathf.Lerp(a0, to, t); });
        }

        /// <summary>활 꺼내 쏘기: 등 → 앞 (휙 돌며 몸 앞으로) · 시위 당김 · 놓음(시위 떨림) · 화살 날아감 · 다시 등으로.</summary>
        private void BowDraw(Puppet p, Puppet other, float delay)
        {
            if (p.Bow == null) { Arrow(p, other, delay + 0.3f); return; }
            var bow = p.Bow;
            Vector2 back = bow.anchoredPosition;
            Vector2 hold = p.HandPos + new Vector2(p.Size * 0.12f, p.Size * 0.06f);
            float pull = p.Size * 0.13f;
            Animate(delay, 0.24f, t =>
            {
                float e = 1f - (1f - t) * (1f - t);
                bow.anchoredPosition = Vector2.Lerp(back, hold, e) + new Vector2(0f, 60f * Mathf.Sin(Mathf.PI * t));
                bow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(32f, 0f, e) - 25f * Mathf.Sin(Mathf.PI * t));
                bow.localScale = Vector3.one * Mathf.Lerp(BowBackScale, 1f, e);
                if (t > 0.45f && bow.GetSiblingIndex() != bow.parent.childCount - 1) bow.SetAsLastSibling();
            });
            Ghost(p, delay + 0.05f);
            Animate(delay + 0.26f, 0.01f, _ => p.NockArrow.gameObject.SetActive(true));
            Animate(delay + 0.26f, 0.26f, t => SetString(p, pull * (1f - (1f - t) * (1f - t))));
            Animate(delay + 0.52f, 0.01f, _ => { p.NockArrow.gameObject.SetActive(false); Sfx.Play("click", 0.7f); });
            Animate(delay + 0.52f, 0.2f, t => SetString(p, pull * (1f - t) * Mathf.Cos(t * 28f) * 0.35f)); // 시위 떨림
            Animate(delay + 0.52f, 0.06f, t => { if (p.Lean != null) p.Lean.localRotation = Quaternion.Euler(0f, 0f, 4f * Mathf.Sin(Mathf.PI * t)); });
            FlyArrow(p, other, delay + 0.52f, 0.26f);
            Animate(delay + 0.95f, 0.22f, t =>
            {
                bow.anchoredPosition = Vector2.Lerp(hold, back, t);
                bow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(0f, 32f, t));
                bow.localScale = Vector3.one * Mathf.Lerp(1f, BowBackScale, t);
                if (t > 0.5f && bow.GetSiblingIndex() != 0) bow.SetAsFirstSibling();
            }, () => BowRest(p));
        }

        /// <summary>화살이 활에서 상대 가슴으로 (살짝 포물선 · 꼬리 빛).</summary>
        private void FlyArrow(Puppet from, Puppet to, float delay, float dur)
        {
            Animate(delay, 0.01f, _ =>
            {
                var rt = Ui.Rect(_stage, "Arrow");
                float al = from.Size * 0.26f;
                rt.sizeDelta = new Vector2(al, al * ArrowArt.rect.height / ArrowArt.rect.width);
                rt.pivot = new Vector2(1f, 0.5f);
                var img = Ui.Background(rt, Color.white); img.sprite = ArrowArt; img.raycastTarget = false;
                var trail = Ui.Rect(_stage, "Trail");
                trail.pivot = new Vector2(1f, 0.5f);
                var ti = Ui.Background(trail, new Color(1f, 0.95f, 0.8f, 0f)); ti.sprite = Soft; ti.raycastTarget = false;
                Vector3 a = from.Bow != null ? from.Bow.position : from.Root.position;
                Vector3 b = to.Lean != null ? to.Lean.TransformPoint(new Vector3(0f, to.Size * 0.45f, 0f)) : to.Root.TransformPoint(new Vector3(0f, 200f, 0f));
                float lift = Vector3.Distance(a, b) * 0.12f;
                Vector3 prev = a;
                Animate(0f, dur, t =>
                {
                    var pos = Vector3.Lerp(a, b, t) + rt.parent.up * (lift * Mathf.Sin(Mathf.PI * t));
                    var d = pos - prev; prev = pos;
                    rt.position = pos;
                    if (d.sqrMagnitude > 0.0001f) rt.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                    trail.position = pos; trail.rotation = rt.rotation;
                    trail.sizeDelta = new Vector2(al * 1.6f, 10f);
                    ti.color = new Color(1f, 0.95f, 0.8f, 0.6f * (1f - t * 0.5f));
                }, () => { UnityEngine.Object.Destroy(rt.gameObject); UnityEngine.Object.Destroy(trail.gameObject); });
            });
        }

        /// <summary>필살 이름 띠: 무대를 어둡게 하고, 편 색 띠가 옆에서 휙 들어와 "장수 · 필살 이름"을 보이고 나감.</summary>
        private void CutIn(Puppet p, float delay, string action)
        {
            Animate(delay, 1.25f, t => { var c = _dim.color; c.a = 0.6f * (t < 0.15f ? t / 0.15f : t > 0.8f ? (1f - t) / 0.2f : 1f); _dim.color = c; });
            Animate(delay, 0.01f, _ =>
            {
                var band = Ui.Rect(_stage, "CutIn");
                band.anchorMin = new Vector2(0f, 0.70f); band.anchorMax = new Vector2(1f, 0.86f); band.offsetMin = band.offsetMax = Vector2.zero;
                var bi = Ui.Background(band, Color.white);
                var tc = p.TeamTint;
                bi.sprite = Gradient(new Color(tc.r * 0.35f, tc.g * 0.35f, tc.b * 0.35f, 0.95f), new Color(tc.r * 0.7f, tc.g * 0.7f, tc.b * 0.7f, 0.95f));
                bi.raycastTarget = false;
                var edge = Ui.Rect(band, "Edge");
                edge.anchorMin = new Vector2(0f, 0f); edge.anchorMax = new Vector2(1f, 0f); edge.sizeDelta = new Vector2(0f, 6f); edge.pivot = new Vector2(0.5f, 0f);
                Ui.Background(edge, Gold).raycastTarget = false;
                var label = Ui.Label(band, Ctx.GeneralName(p == _a ? _play.GeneralA : _play.GeneralB) + "  ·  " + ActionName(action), 64, TextAnchor.MiddleCenter, Color.white);
                label.font = Ui.TitleFont; label.fontStyle = FontStyle.Bold; label.horizontalOverflow = HorizontalWrapMode.Overflow; label.raycastTarget = false;
                Ui.Fill(label.rectTransform);
                var lo = label.gameObject.AddComponent<Outline>(); lo.effectColor = new Color(0f, 0f, 0f, 0.85f); lo.effectDistance = new Vector2(4f, -4f);
                float w = _stage.rect.width, from = p.Dir > 0 ? -w : w;
                Animate(0f, 1.05f, t =>
                {
                    float x = t < 0.15f ? Mathf.Lerp(from, 0f, 1f - Mathf.Pow(1f - t / 0.15f, 3f)) : t > 0.85f ? Mathf.Lerp(0f, -from, (t - 0.85f) / 0.15f) : -from * 0.03f * (t - 0.15f);
                    band.anchoredPosition = new Vector2(x, 0f);
                }, () => UnityEngine.Object.Destroy(band.gameObject));
            });
        }

        /// <summary>금빛 알갱이가 둘레에서 몸으로 모여듦 (기운 모으기).</summary>
        private void Gather(Puppet p, float delay, Color color)
        {
            for (int i = 0; i < 12; i++)
            {
                float ang = i * 30f * Mathf.Deg2Rad + Random.value * 0.4f, r0 = p.Size * (0.42f + Random.value * 0.12f);
                float start = delay + i * 0.05f;
                Animate(start, 0.01f, _ =>
                {
                    var g = Ui.Rect(_stage, "Gather");
                    g.anchorMin = g.anchorMax = p.Root.anchorMin;
                    var gi = Ui.Background(g, new Color(color.r, color.g, color.b, 0f)); gi.sprite = Soft; gi.raycastTarget = false;
                    var c0 = p.Root.anchoredPosition + new Vector2(0f, p.Size * 0.45f);
                    Animate(0f, 0.55f, t =>
                    {
                        float r = r0 * (1f - t);
                        g.anchoredPosition = c0 + new Vector2(Mathf.Cos(ang + t * 2f), Mathf.Sin(ang + t * 2f)) * r;
                        g.sizeDelta = Vector2.one * (34f * (1f - 0.5f * t));
                        var c = gi.color; c.a = Mathf.Sin(Mathf.PI * t); gi.color = c;
                    }, () => UnityEngine.Object.Destroy(g.gameObject));
                });
            }
        }

        /// <summary>발밑에서 퍼지는 고리.</summary>
        private void GroundRing(Puppet p, float delay, Color color)
        {
            Animate(delay, 0.01f, _ =>
            {
                var r = Ui.Rect(_stage, "Ring");
                r.anchorMin = r.anchorMax = p.Root.anchorMin;
                r.anchoredPosition = p.Root.anchoredPosition + new Vector2(0f, 14f);
                r.SetSiblingIndex(p.Root.GetSiblingIndex());
                var ri = r.gameObject.AddComponent<Image>(); ri.sprite = UiKit.Ring(64, 10); ri.type = Image.Type.Simple; ri.raycastTarget = false;
                Animate(0f, 0.6f, t =>
                {
                    float s = p.Size * (0.3f + 0.6f * t);
                    r.sizeDelta = new Vector2(s, s * 0.28f);
                    ri.color = new Color(color.r, color.g, color.b, 0.9f * (1f - t));
                }, () => UnityEngine.Object.Destroy(r.gameObject));
            });
        }

        /// <summary>두 장수 무기가 가운데서 부딪힘: 큰 불꽃 · 번쩍 · 쨍.</summary>
        private void Clash(float delay)
        {
            Animate(delay, 0.01f, _ =>
            {
                Sfx.Play("clash", 1f);
                _shake = Mathf.Max(_shake, 0.35f);
                Vector3 mid = (_a.Root.TransformPoint(new Vector3(0f, _a.Size * 0.5f, 0f)) + _b.Root.TransformPoint(new Vector3(0f, _b.Size * 0.5f, 0f))) * 0.5f;
                var star = Ui.Rect(_stage, "ClashStar");
                star.position = mid;
                var si = Ui.Background(star, new Color(1f, 0.95f, 0.7f, 1f)); si.sprite = Soft; si.raycastTarget = false;
                Animate(0f, 0.3f, t => { star.sizeDelta = Vector2.one * (80f + 420f * t); var c = si.color; c.a = 1f - t; si.color = c; }, () => UnityEngine.Object.Destroy(star.gameObject));
                for (int i = 0; i < 14; i++)
                {
                    var sp = Ui.Rect(_stage, "Spark");
                    sp.position = mid;
                    var spi = Ui.Background(sp, new Color(1f, 0.8f, 0.3f, 1f)); spi.sprite = Soft; spi.raycastTarget = false;
                    float ang = Random.value * Mathf.PI * 2f, dist = 160f + Random.value * 200f;
                    Vector2 o = sp.anchoredPosition;
                    Animate(0f, 0.5f, t =>
                    {
                        sp.anchoredPosition = o + new Vector2(Mathf.Cos(ang) * dist * t, Mathf.Sin(ang) * dist * t - 160f * t * t);
                        sp.sizeDelta = new Vector2(26f * (1f - t) + 6f, 8f);
                        sp.localRotation = Quaternion.Euler(0f, 0f, ang * Mathf.Rad2Deg);
                        var c = spi.color; c.a = 1f - t; spi.color = c;
                    }, () => UnityEngine.Object.Destroy(sp.gameObject));
                }
            });
            Flash(delay, 0.25f, 0.6f);
        }

        /// <summary>화살: 손에서 상대 쪽으로 날아간다 (무기 없는 몸짓).</summary>
        private void Arrow(Puppet from, Puppet to, float delay)
        {
            var rt = Ui.Rect(_stage, "Arrow");
            rt.anchorMin = rt.anchorMax = from.Root.anchorMin;
            rt.sizeDelta = new Vector2(70f, 8f);
            var img = Ui.Background(rt, new Color(0.9f, 0.9f, 0.85f));
            img.raycastTarget = false;
            float sx = 0f, ex = (to.Root.anchorMin.x - from.Root.anchorMin.x) * _stage.rect.width;
            rt.anchoredPosition = new Vector2(sx, 200f);
            rt.gameObject.SetActive(false);
            Animate(delay, 0.4f, t => { rt.gameObject.SetActive(true); rt.anchoredPosition = new Vector2(Mathf.Lerp(sx, ex, t), 200f + 30f * Mathf.Sin(Mathf.PI * t)); },
                () => UnityEngine.Object.Destroy(rt.gameObject));
        }

        /// <summary>맞음: 뒤로 젖힘 · 밀려남 · 붉은 번쩍임 · 베인 궤적 · 불꽃 · 피해 숫자. 회심이면 잠깐 멈칫(히트 스톱) · 무대 확대 · 크게.</summary>
        private void Hit(Puppet p, float delay, long damage, bool crit)
        {
            Animate(delay, 0.45f, t =>
            {
                float k = Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.4f)) * (1f - t * 0.3f);
                if (p.Lean != null)
                {
                    p.Lean.localRotation = Quaternion.Euler(0f, 0f, (crit ? 16f : 10f) * k);
                    p.Lean.anchoredPosition = new Vector2(-(crit ? 60f : 34f) * k + 6f * Mathf.Sin(t * 40f) * (1f - t), p.Lean.anchoredPosition.y);
                }
                else p.Root.anchoredPosition = new Vector2(p.Dir * -12f * Mathf.Sin(t * 30f) * (1f - t), 0f);
                p.Body.color = Color.Lerp(new Color(1f, 0.4f, 0.35f), p.Team, t);
            }, () => { if (p.Lean != null) { p.Lean.localRotation = Quaternion.identity; p.Lean.anchoredPosition = new Vector2(0f, p.Lean.anchoredPosition.y); } });
            Sound(delay, "clash", crit ? 1f : 0.75f);
            Slash(p, delay, crit);
            if (crit)
            {
                Flash(delay, 0.35f, 0.75f);
                Animate(delay, 0.01f, _ => { _shake = 0.5f; _hitStop = 0.14f; });
                Animate(delay, 0.4f, t => _stage.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(Mathf.PI * t)));
            }
            Popup(p, delay, (crit ? T("ui.contest.crit") + " " : "") + "−" + damage, crit ? new Color(1f, 0.85f, 0.2f) : Palette.Bad, crit ? 64 : 46);
        }

        /// <summary>베인 자리: 초승달 빛 띠가 몸을 가로지름 + 불꽃 여덟 개.</summary>
        private void Slash(Puppet p, float delay, bool crit)
        {
            Animate(delay, 0.01f, _ =>
            {
                var rt = Ui.Rect(_stage, "Slash");
                rt.anchorMin = rt.anchorMax = p.Root.anchorMin;
                float sz = crit ? 520f : 400f;
                rt.sizeDelta = new Vector2(sz, sz);
                rt.anchoredPosition = p.Root.anchoredPosition + new Vector2(0f, p.Size * 0.42f);
                rt.localRotation = Quaternion.Euler(0f, 0f, (p.Dir > 0 ? 10f : 170f) + Random.Range(-25f, 25f));
                var img = Ui.Background(rt, crit ? new Color(1f, 0.7f, 0.35f) : Color.white); img.sprite = CrescentArt; img.raycastTarget = false;
                Animate(0f, 0.28f, t =>
                {
                    var c = img.color; c.a = 1f - t; img.color = c;
                    rt.localScale = Vector3.one * (0.7f + 0.45f * t);
                }, () => UnityEngine.Object.Destroy(rt.gameObject));
                var at = p.Root.anchoredPosition + new Vector2(0f, p.Size * 0.42f);
                for (int i = 0; i < 8; i++)
                {
                    var sp = Ui.Rect(_stage, "Spark");
                    sp.anchorMin = sp.anchorMax = p.Root.anchorMin;
                    var si = Ui.Background(sp, new Color(1f, 0.8f, 0.3f, 1f)); si.sprite = Soft; si.raycastTarget = false;
                    float ang = (i * 45f + Random.value * 30f) * Mathf.Deg2Rad, dist = 110f + Random.value * 110f;
                    Animate(0.03f, 0.45f, t =>
                    {
                        sp.anchoredPosition = at + new Vector2(Mathf.Cos(ang) * dist * t, Mathf.Sin(ang) * dist * t - 90f * t * t);
                        sp.sizeDelta = new Vector2(22f * (1f - t) + 6f, 8f);
                        sp.localRotation = Quaternion.Euler(0f, 0f, ang * Mathf.Rad2Deg);
                        var c = si.color; c.a = 1f - t; si.color = c;
                    }, () => UnityEngine.Object.Destroy(sp.gameObject));
                }
            });
        }

        /// <summary>무대 전체 번쩍임.</summary>
        private void Flash(float delay, float duration, float strength) =>
            Animate(delay, duration, t => { var c = _flash.color; c.a = strength * (1f - t); _flash.color = c; });

        private void Popup(Puppet p, float delay, string text, Color color, int size)
        {
            var label = Ui.Label(_stage, text, size, TextAnchor.MiddleCenter, color);
            var rt = label.rectTransform;
            rt.anchorMin = rt.anchorMax = p.Root.anchorMin;
            rt.sizeDelta = new Vector2(320f, 80f);
            rt.anchoredPosition = new Vector2(0f, 300f);
            label.gameObject.SetActive(false);
            Animate(delay, 1.0f, t =>
            {
                label.gameObject.SetActive(true);
                rt.anchoredPosition = new Vector2(0f, 300f + 90f * t);
                var c = color;
                c.a = 1f - t * t;
                label.color = c;
            }, () => UnityEngine.Object.Destroy(label.gameObject));
        }

        // ---------------- 진행 ----------------

        public override void Tick(float deltaTime)
        {
            if (_play == null || _ask != null) return; // 나가기 알림이 떠 있으면 멈춤
            RunTweens(deltaTime);
            Ambient(deltaTime);
            if (_phase == Phase.Over) return;
            _left -= deltaTime;
            if (_phase == Phase.Choosing)
            {
                if (_left <= 0f) { Reveal(); return; }
                ShowCount(Mathf.CeilToInt(_left));
            }
            else if (_left <= 0f)
            {
                if (_play.IsOver) ShowOver(); else BeginChoosing();
            }
        }

        /// <summary>가운데 큰 숫자: 바뀔 때마다 크게 튀어나와 줄어들며 색이 바뀐다 (3 흰 · 2 금 · 1 붉음).</summary>
        private void ShowCount(int n)
        {
            if (n == _shownCount) return;
            _shownCount = n;
            Punch(n.ToString(), n >= 3 ? Color.white : n == 2 ? Gold : new Color(1f, 0.32f, 0.22f), 0.9f);
            Sfx.Play("click", 0.6f);
        }

        private void Punch(string text, Color color, float hold)
        {
            _bigCount.text = text;
            var rt = _bigCount.rectTransform;
            Animate(0f, hold, t =>
            {
                float k = t < 0.18f ? Mathf.Lerp(2.2f, 0.92f, t / 0.18f) : t < 0.3f ? Mathf.Lerp(0.92f, 1f, (t - 0.18f) / 0.12f) : 1f;
                rt.localScale = Vector3.one * k;
                var c = color; c.a = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f; _bigCount.color = c;
            });
        }

        /// <summary>늘 도는 것: 화면 흔들림이 잦아듦 · 불티가 떠오름 · 망토 펄럭 · 숨쉬기.</summary>
        private void Ambient(float dt)
        {
            if (_stage == null) return;
            if (_shake > 0f)
            {
                _shake = Mathf.Max(0f, _shake - dt);
                float m = 26f * _shake;
                _stage.anchoredPosition = new Vector2(Random.Range(-m, m), Random.Range(-m, m));
            }
            else _stage.anchoredPosition = Vector2.zero;
            float h = _stage.rect.height;
            foreach (var (rt, speed, phase) in _embers)
            {
                if (rt == null) continue;
                float y = Mathf.Repeat(_clock * speed + phase * 100f, h + 40f) - 20f;
                rt.anchoredPosition = new Vector2(Mathf.Sin(_clock * 0.8f + phase) * 30f, y);
            }
            foreach (var p in new[] { _a, _b })
            {
                if (p?.Lean != null) p.Lean.anchoredPosition = new Vector2(p.Lean.anchoredPosition.x, 3f * Mathf.Sin(_clock * 2.2f + p.Dir)); // 말 숨쉬기
                if (p?.Cape == null) continue;
                p.Cape.localRotation = Quaternion.Euler(0f, 0f, -8f + 6f * Mathf.Sin(_clock * 2.4f + p.Dir));
                p.Torso.localScale = new Vector3(1f, 1f + 0.025f * Mathf.Sin(_clock * 3f + p.Dir), 1f);
            }
        }

        private void BeginChoosing()
        {
            _phase = Phase.Choosing;
            _left = _auto ? AutoSeconds : ChooseSeconds;
            _pending = null;
            ResetPuppet(_a);
            ResetPuppet(_b);
            int number = _play.Rounds().Count + 1;
            _round.text = T("ui.contest.roundOf", number, _play.Def.MaxRounds);
            _shownCount = -1;
            _banner.text = "";
            _sub.text = "";
            BuildActions();
            EnableActions();
            RefreshGauges();
        }

        /// <summary>자동이면 행동 버튼을 막고 안내 글도 자동으로.</summary>
        private void EnableActions()
        {
            _pending = null;
            foreach (var kv in _actionButtons)
            {
                Ui.SetEnabled(kv.Value, !_auto);
                if (!_auto && _play.Def.Action(kv.Key).RequiresFullCharge) Ui.Recolor(kv.Value, Palette.ButtonActive);
            }
            _detail.text = T(_auto ? "ui.contest.autoOn" : _play.Rounds().Count == 0 ? "ui.contest.start" : "ui.contest.pick");
        }

        private void BuildActions()
        {
            Ui.Clear(_actions);
            _actionButtons.Clear();
            foreach (var id in _play.Available())
            {
                string a = id;
                bool special = _play.Def.Action(a).RequiresFullCharge;
                _actionButtons[a] = Ui.Button(_actions, ActionName(a), () => Pick(a), 100, special ? Palette.ButtonActive : (Color?)null, 34);
            }
        }

        private void Pick(string action)
        {
            if (_phase != Phase.Choosing || _auto) return;
            _pending = action;
            foreach (var kv in _actionButtons)
                Ui.Recolor(kv.Value, kv.Key == action ? Palette.Good : _play.Def.Action(kv.Key).RequiresFullCharge ? Palette.ButtonActive : Palette.Button);
            _detail.text = T("ui.contest.chosen", ActionName(action));
        }

        /// <summary>동시 공개: 고른 것(자동이면 대신 고른 것, 없으면 무작위)으로 라운드를 돌리고 두 장수가 행동한다. 그다음 맞음·기운 변화.</summary>
        private void Reveal()
        {
            var before = _play.Rounds();
            bool timeout = !_auto && _pending == null;
            if (_auto) _play.ChooseAuto();
            else if (timeout || !_play.Choose(_pending)) _play.ChooseRandom(_play.Seed);
            var rounds = _play.Rounds();
            _phase = Phase.Reveal;
            _left = _debate ? DebateRevealSeconds : RevealSeconds;
            _count.text = "";
            Punch(T("ui.contest.go"), new Color(1f, 0.85f, 0.35f), 0.75f); // 공개 = "대결!"
            Flash(0f, 0.25f, 0.35f);
            foreach (var b in _actionButtons.Values) Ui.SetEnabled(b, false);
            if (rounds.Count == before.Count) { _left = 0f; return; }
            if (_play.IsOver && _outcome == null) _outcome = _settle?.Invoke(false); // 정해진 순간 반영 (마지막 장면을 보기 전에 앱을 꺼도 남게)
            var r = rounds[rounds.Count - 1];
            if (_auto && _actionButtons.TryGetValue(r.ActionA, out var picked)) Ui.Recolor(picked, Palette.Good);
            var prev = before.Count > 0 ? before[before.Count - 1] : null;

            // 결과: 맞은 쪽 흔들림·숫자, 기운 변화
            var def = _play.Def;
            long dmgA = ((prev?.ResourceA ?? def.Start) - r.ResourceA).FloorToLong();
            long dmgB = ((prev?.ResourceB ?? def.Start) - r.ResourceB).FloorToLong();
            string gone = _play.IsOver && _play.Result.End == ContestEnds.Retreat ? _play.Result.Retreater : null;
            if (_debate)
            {
                Talk(_a, _b, r.ActionA, r.ActionB, dmgB > 0, gone == "A");
                Talk(_b, _a, r.ActionB, r.ActionA, dmgA > 0, gone == "B");
            }
            else
            {
                _a.Bubble.text = Ui.Colored(ActionName(r.ActionA), Palette.Ally);
                _b.Bubble.text = Ui.Colored(ActionName(r.ActionB), Palette.Enemy);
                Animate(1.6f, 0.01f, _ => { _a.Bubble.text = ""; _b.Bubble.text = ""; });
                Act(_a, _b, r.ActionA, gone == "A");
                Act(_b, _a, r.ActionB, gone == "B");
            }
            // 맞는 때 = 상대 행동대로 (찌르기 · 베기 0.55, 활 0.85, 필살 0.95, 논쟁은 말풍선이 닿을 때), 둘 다 치면 가운데서 무기가 부딪힘
            float hitA = ImpactOf(r.ActionB), hitB = ImpactOf(r.ActionA);
            if (dmgA > 0) { if (_debate) Flinch(_a, hitA, dmgA, r.CritOnA); else Hit(_a, hitA, dmgA, r.CritOnA); }
            if (dmgB > 0) { if (_debate) Flinch(_b, hitB, dmgB, r.CritOnB); else Hit(_b, hitB, dmgB, r.CritOnB); }
            string ba = def.Action(r.ActionA).Base, bb = def.Action(r.ActionB).Base;
            if (!_debate && _a.Arm != null && _b.Arm != null && (ba == "attack" || ba == "special") && (bb == "attack" || bb == "special")) Clash(Mathf.Min(hitA, hitB) - 0.06f);
            long gainA = (r.ChargeA - (prev?.ChargeA ?? Fix.Zero)).FloorToLong();
            long gainB = (r.ChargeB - (prev?.ChargeB ?? Fix.Zero)).FloorToLong();
            if (gainA > 0) Popup(_a, 0.9f, T(def.ChargeKey) + " +" + gainA + "%", new Color(1f, 0.85f, 0.3f), 34);
            if (gainB > 0) Popup(_b, 0.9f, T(def.ChargeKey) + " +" + gainB + "%", new Color(1f, 0.85f, 0.3f), 34);
            Animate(Mathf.Max(hitA, hitB) + 0.05f, 0.01f, _ => RefreshGauges());

            _detail.text = (timeout ? Ui.Colored(T("ui.contest.timeout"), Palette.TextDim) + "\n" : "") + (dmgA <= 0 && dmgB <= 0 && gainA <= 0 && gainB <= 0 ? T("ui.contest.nothing") : "");
        }

        /// <summary>끝: 무대 위 큰 승패, 아래 행동 자리에 점수 · 보상 카드와 [대결 목록] [한 번 더].</summary>
        private void ShowOver()
        {
            if (_phase == Phase.Over) return;
            _phase = Phase.Over;
            if (_outcome == null) _outcome = _settle?.Invoke(false);
            RefreshGauges();
            _round.text = "";
            _count.text = "";
            _bigCount.text = "";
            var r = _play.Result;
            string winner = r.End == ContestEnds.Retreat ? (r.Retreater == "A" ? "B" : "A") : r.Winner;
            string side = winner == "A" ? "won" : winner == "B" ? "lost" : "draw";
            _banner.text = T("ui.contest.over." + side);
            _banner.color = side == "won" ? new Color(1f, 0.84f, 0.34f) : side == "lost" ? new Color(1f, 0.46f, 0.38f) : Color.white;
            string why = side == "draw" ? "draw" : side + (r.End == ContestEnds.Retreat ? "Retreat" : r.End == ContestEnds.Fall ? "Fall" : "Left");
            _sub.text = T("ui.contest.why." + _play.Def.Id + "." + why);
            Animate(0f, 0.35f, t => _banner.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.9f, 1f, 1f - Mathf.Pow(1f - t, 3f)));
            Sfx.Play(side == "won" ? "cheer" : "gong", 0.7f);
            var win = winner == "A" ? _a : winner == "B" ? _b : null;
            var lose = winner == "A" ? _b : winner == "B" ? _a : null;
            if (r.End == ContestEnds.Fall && lose != null)
            {
                if (_debate) GiveUp(lose);
                else
                {
                    // 진 쪽은 뒤로 넘어가며 흙먼지
                    Animate(0.1f, 0.6f, t => { lose.Root.localRotation = Quaternion.Euler(0f, 0f, 85f * lose.Dir * t * t); lose.Body.color = Color.Lerp(lose.Team, Darker(lose.Team, 0.5f), t); });
                    Animate(0.62f, 0.01f, _ => { Dust(lose, 2f); Dust(lose, 1.6f); Dust(lose, 1.8f); _shake = 0.3f; Sfx.Play("drum", 0.8f); });
                }
            }
            // 이긴 쪽은 무기를 하늘로 세우고 금빛 (물러난 쪽은 이미 나가고 없다)
            if (win != null) { Pose(win, 0.4f, 0.3f, 92f, 0f); Glow(win, 0.4f, 1.2f, Gold); }
            OverPanel();
        }

        private void OverPanel()
        {
            Ui.Clear(_actions);
            _actionButtons.Clear();
            _detail.gameObject.SetActive(false);
            _actions.gameObject.SetActive(false);
            var card = Ui.Card(Root, "Over", 24, 10);
            Ui.Size(card, 310); // 행동 자리와 같은 높이 (무대가 밀리지 않게)
            card.SetSiblingIndex(_row.GetSiblingIndex());
            card.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            var o = _outcome;
            if (o != null && o.Error == null)
            {
                foreach (var line in o.Lines)
                {
                    var t = Ui.Label(card, line, 30, TextAnchor.MiddleCenter, Palette.Good);
                    t.fontStyle = FontStyle.Bold;
                }
                if (o.Target > 0)
                {
                    var row = Ui.Row(card, "Points", 52, 12);
                    row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                    Text L(string s, int size, Color c, TextAnchor a) { var x = Ui.Label(row, s, size, a, c); x.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Size(x, 52).flexibleWidth = 0; return x; }
                    L(T("ui.practice.until", o.Next), 28, Palette.Text, TextAnchor.MiddleLeft);
                    Ui.Size(Ui.Rect(row, "Gap"), 1, 0, -1, 1);
                    if (o.Points != 0) L((o.Points > 0 ? "+" : "−") + T("ui.practice.pointsOnly", System.Math.Abs(o.Points)), 34, o.Points > 0 ? Palette.Good : Palette.Bad, TextAnchor.MiddleRight).fontStyle = FontStyle.Bold;
                    L(T("ui.practice.points", o.After, o.Target), 28, Palette.TextDim, TextAnchor.MiddleRight);
                    // 막대: 진한 것 = 그대로인 점수, 옅은 것 = 이번에 얻은 (붉으면 잃은) 점수. 보상을 받고 다시 0부터면 모두 이번 점수
                    bool wrapped = o.Points > 0 && o.After < o.Before;
                    long keep = wrapped ? 0 : System.Math.Min(o.Before, o.After), reach = wrapped ? o.After : System.Math.Max(o.Before, o.After);
                    var solid = Ui.Gauge(card, Palette.Good, 16);
                    var extra = Ui.Rect(solid.parent, "Change");
                    extra.SetSiblingIndex(solid.GetSiblingIndex());
                    extra.anchorMin = new Vector2((float)keep / o.Target, 0f);
                    extra.anchorMax = new Vector2((float)reach / o.Target, 1f);
                    extra.offsetMin = extra.offsetMax = Vector2.zero;
                    Ui.Background(extra, o.Points < 0 ? Color.Lerp(Palette.Bad, Palette.Track, 0.35f) : Color.Lerp(Palette.Good, Palette.Track, 0.45f)).raycastTarget = false;
                    Ui.SetGauge(solid, (float)keep / o.Target);
                }
            }
            Ui.Clear(_row);
            var h = _row.GetComponent<HorizontalLayoutGroup>();
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = true;
            Ui.Size(Ui.SecondaryButton(_row, T("ui.practice.list"), () => _leave?.Invoke()), Ui.ButtonHeight, 0).flexibleWidth = 1;
            Ui.Size(Ui.PrimaryButton(_row, T("ui.practice.again"), () => _again?.Invoke(_auto), Ui.ButtonHeight), Ui.ButtonHeight, 0).flexibleWidth = 1;
            if (o?.Error != null) Toast.Error(Ctx, o.Error);
        }

        private string ActionName(string id) => T(_play.Def.Action(id).NameKey);

    }
}
