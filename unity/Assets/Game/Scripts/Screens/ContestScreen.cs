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
    /// 전투 직전 대결 (일기토·논쟁, battle.md 2.7, 2.7.8). 대전 게임처럼:
    /// 위: 좌우 장수 이름·체력 게이지·기운 게이지, 가운데 라운드·3·2·1 카운트.
    /// 무대: 두 장수가 좌우에 마주 서고, 공개되면 고른 행동을 한다 (공격 돌진·회피 뒷걸음·기운 모으기 기운·활쏘기 화살·퇴각 물러남·필살 붉은 돌진).
    /// 맞으면 흔들리고 피해 숫자(회심은 크게), 기운이 오르면 +%. 끝나면 쓰러지거나 물러나고, 결과와 전투 영향을 보여준다.
    /// 논쟁은 같은 무대에서 말(말풍선)로 겨룬다. 계산은 규칙 쪽(<see cref="ContestPlay"/>), 고른 기록이 전투에 그대로 들어간다.
    /// 장수 모습은 코드로 만든 임시 인형 (그림은 아트 단계에서 바꾼다).
    /// </summary>
    public sealed class ContestScreen : GameScreen
    {
        /// <summary>뒤로 키: 대결 중엔 아무것도 하지 않는다.</summary>
        public override bool OnBack() => true;

        private const float ChooseSeconds = 3f;   // 설계 2.7.1: 3·2·1
        private const float RevealSeconds = 2.4f; // 행동 + 맞음 연출
        private const float Dash = 150f;

        private enum Phase { Choosing, Reveal, Over }

        private IContestPlay _play;
        /// <summary>전투 중 일기토 (R-71): 끝나면 부를 것 (전투로 돌아감). 전투 직전 대결이면 null.</summary>
        private readonly Action _onDone;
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
        private readonly List<(RectTransform rt, float speed, float phase)> _embers = new List<(RectTransform, float, float)>();
        private Text _banner;
        private Text _detail, _effect;
        // 아래
        private RectTransform _actions;
        private readonly Dictionary<string, Button> _actionButtons = new Dictionary<string, Button>();
        private Button _autoButton, _nextButton;

        // 짧은 움직임 (Tick에서 돈다)
        private float _clock;
        private readonly List<Tween> _tweens = new List<Tween>();
        private sealed class Tween { public float Start, Duration; public Action<float> Step; public Action Done; }

        /// <summary>전투 중 일기토: 한 판을 마치면 onDone (선택 기록을 전투에 넣고 돌아간다).</summary>
        public ContestScreen(IContestPlay play, Action onDone) { _play = play; _onDone = onDone; }

        /// <summary>대결 연습 (R-59): 끝 버튼 문구를 바꾸고, 전투 영향 문구는 숨긴다.</summary>
        public ContestScreen(IContestPlay play, Action onDone, string doneLabelKey, bool showBattleEffect) : this(play, onDone)
        {
            _doneLabelKey = doneLabelKey;
            _showBattleEffect = showBattleEffect;
        }

        private readonly string _doneLabelKey;
        private readonly bool _showBattleEffect = true;

        public override void Build()
        {
            _debate = _play.Def.Id == "debate";
            Ui.Column(Root, 10, 20);
            Ui.Size(Ui.Label(Root, T("ui.contest." + _play.Def.Id), 52, TextAnchor.MiddleCenter), 70);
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

            var row = Ui.Row(Root, "Buttons", Ui.ButtonHeight);
            _autoButton = Ui.Button(row, T("ui.contest.auto"), () => { _play.AutoFinish(); ShowOver(); });
            _nextButton = Ui.Button(row, T(_doneLabelKey ?? (_onDone != null ? "ui.duel.backToBattle" : "ui.contest.next")), Next, color: Palette.ButtonActive);
            BeginChoosing();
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
            new Portrait(pic, 120, true).Show(generalId, Ctx.GeneralName(generalId), team);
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
            sky.sprite = _debate ? Gradient(new Color(0.12f, 0.11f, 0.10f), new Color(0.55f, 0.45f, 0.30f)) : Gradient(new Color(0.07f, 0.07f, 0.16f), new Color(0.78f, 0.36f, 0.18f));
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
                var ei = Ui.Background(e, _debate ? new Color(1f, 0.95f, 0.7f, 0.7f) : new Color(1f, 0.6f, 0.25f, 0.8f)); ei.sprite = Soft; ei.raycastTarget = false;
                _embers.Add((e, 40f + Random.value * 60f, Random.value * 10f));
            }
            _a = MakeFigure(0.27f, Palette.Ally, +1f, _play.GeneralA, true);
            _b = MakeFigure(0.73f, Palette.Enemy, -1f, _play.GeneralB, false);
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
            _banner = Ui.Label(_stage, "", 64, TextAnchor.MiddleCenter);
            _banner.fontStyle = FontStyle.Bold;
            var bno = _banner.gameObject.AddComponent<Outline>(); bno.effectColor = new Color(0f, 0f, 0f, 0.8f); bno.effectDistance = new Vector2(3f, -3f);
            var br = _banner.rectTransform;
            br.anchorMin = new Vector2(0f, 0.62f);
            br.anchorMax = new Vector2(1f, 0.95f);
            br.offsetMin = br.offsetMax = Vector2.zero;
            _effect = Ui.Label(_stage, "", 28, TextAnchor.LowerCenter, Palette.Text);
            var er = _effect.rectTransform;
            er.anchorMin = new Vector2(0.04f, 0.02f);
            er.anchorMax = new Vector2(0.96f, 0.2f);
            er.offsetMin = er.offsetMax = Vector2.zero;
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
        /// 대결 장수 (2026-12-03 사용자 "장난감 병정이냐 — 현실감 있게, 적성대로 무기"): 전투와 같은 3D 장수 모형을 옆에서 찍은 그림.
        /// 차림 = 장수 성향(무력 · 지력)의 장수 차림, 무기 = 그 장수 부대 병종(창병 창 · 보병 검과 방패 · 궁병 활 · 기병 창), 일기토는 말 위, 논쟁은 맨손으로 서서.
        /// 그림을 못 찍으면 예전 도형 인형.
        /// </summary>
        private Puppet MakeFigure(float anchorX, Color team, float dir, string generalId, bool ally)
        {
            var sprite = FigureSprite(generalId, ally);
            if (sprite == null) return MakePuppet(anchorX, team, dir, MountOf(generalId));
            var root = Ui.Rect(_stage, "Fighter");
            root.anchorMin = root.anchorMax = new Vector2(anchorX, 0.14f);
            root.pivot = new Vector2(0.5f, 0f);
            float size = _debate ? 560f : 680f; // 무대에 꽉 차게 (2026-12-03 캡처: 그림 여백 때문에 작게 보였음)
            root.sizeDelta = new Vector2(size, size);
            root.localScale = new Vector3(dir, 1f, 1f);
            var p = new Puppet { Root = root, Dir = dir, Team = Color.white, SwingScale = -0.12f };
            Part(root, "Shadow", new Vector2(0f, 10f), new Vector2(size * 0.62f, 40f), new Color(0f, 0f, 0f, 0.45f), UiShapes.Circle);
            Part(root, "TeamRing", new Vector2(0f, 12f), new Vector2(size * 0.74f, 54f), new Color(team.r, team.g, team.b, 0.5f), Soft);
            p.Aura = Part(root, "Aura", new Vector2(0f, size * 0.48f), new Vector2(size * 0.95f, size * 0.95f), new Color(1f, 1f, 1f, 0f), UiShapes.Circle);
            p.AuraImage = p.Aura.GetComponent<Image>();
            // 몸 전체가 발밑을 축으로 기울도록 (휘두름 = 앞으로 숙임)
            var pivot = Ui.Rect(root, "Lean");
            pivot.anchorMin = pivot.anchorMax = new Vector2(0.5f, 0f); pivot.pivot = new Vector2(0.5f, 0f);
            pivot.sizeDelta = new Vector2(size, size); pivot.anchoredPosition = Vector2.zero;
            p.Weapon = pivot;
            p.WeaponRest = 0f;
            var img = Ui.Background(Ui.Fill(Ui.Rect(pivot, "Figure")), Color.white);
            img.sprite = sprite; img.preserveAspect = true; img.raycastTarget = false;
            img.rectTransform.localScale = new Vector3(-1f, 1f, 1f); // 모형 앞(+z)이 그림 왼쪽 → 뒤집어 오른쪽을 봄 (상대 쪽은 root가 다시 뒤집음)
            p.Body = img;
            p.Bubble = Ui.Label(_stage, "", 32, TextAnchor.MiddleCenter);
            var bub = p.Bubble.rectTransform;
            bub.anchorMin = bub.anchorMax = new Vector2(anchorX, 0.14f);
            bub.pivot = new Vector2(0.5f, 0f);
            bub.sizeDelta = new Vector2(300f, 60f);
            bub.anchoredPosition = new Vector2(0f, size * 0.92f);
            var bo = p.Bubble.gameObject.AddComponent<Outline>(); bo.effectColor = new Color(0f, 0f, 0f, 0.85f); bo.effectDistance = new Vector2(2f, -2f);
            return p;
        }

        /// <summary>그 장수의 대결 그림: 차림 = 성향 장수 차림, 무기 = 부대 병종의 손 · 등 무기, 편 색.</summary>
        private Sprite FigureSprite(string generalId, bool ally)
        {
            try
            {
                var g = generalId != null ? Ctx.State.FindGeneral(generalId) : null;
                Fix Stat(string id) => g != null ? Game.Campaign.Roster.CorpsValidator.EffectiveStat(Ctx.Defs, g, id)
                    : generalId != null && Ctx.Defs.Generals.TryGetValue(generalId, out var d) ? d.Stats.Get(id) : Fix.FromInt(50);
                long might = Stat("might").FloorToLong(), intel = Stat("intellect").FloorToLong();
                string preset = might >= intel + 10 ? "warrior" : intel >= might + 10 ? "strategist" : "standard";
                var look = Game.Unity.Battle3D.SoldierLook.ForGeneral(Ctx, preset, false);
                // 무기 = 그 장수 부대 병종 (장수 = 부대 1:1, R-174). 부대가 없으면 보병 (검)
                var gu = generalId != null ? Game.Campaign.Roster.GeneralUnits.Of(Ctx.State, generalId) : null;
                var pool = gu?.UnitId != null ? Ctx.State.FindUnit(gu.UnitId) : null;
                string troop = pool?.TroopType ?? "infantry";
                var weapons = Game.Unity.Battle3D.SoldierLook.Resolve(Ctx, troop, null, null);
                foreach (var slot in new[] { Game.Unity.Battle3D.LookPartLibrary.SlotRight, Game.Unity.Battle3D.LookPartLibrary.SlotLeft, Game.Unity.Battle3D.LookPartLibrary.SlotBack })
                    look.Set(slot, _debate ? null : weapons.Of(slot));
                if (_debate) look.Mounted = false; // 논쟁은 서서
                look.WithTeamColors(ally ? "ally" : "enemy");
                return TroopPictureRenderer.ForLookLarge(look, 512);
            }
            catch (System.Exception e) { Debug.LogWarning("대결 장수 그림: " + e.Message); return null; }
        }

        private Puppet MakePuppet(float anchorX, Color team, float dir, string mount = null)
        {
            var root = Ui.Rect(_stage, "Fighter");
            root.anchorMin = root.anchorMax = new Vector2(anchorX, 0.14f);
            root.pivot = new Vector2(0.5f, 0f);
            root.sizeDelta = new Vector2(220f, 330f);
            root.localScale = new Vector3(dir, 1f, 1f); // 오른쪽 장수는 좌우를 뒤집어 마주 본다
            var circle = UiShapes.Circle;
            var p = new Puppet { Root = root, Dir = dir, Team = team };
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
            p.Weapon.localRotation = Quaternion.Euler(0f, 0f, p.WeaponRest);
            p.Body.color = p.Team;
            p.AuraImage.color = new Color(1f, 1f, 1f, 0f);
            p.Bubble.text = "";
        }

        // ---------------- 움직임 ----------------

        private void Animate(float delay, float duration, Action<float> step, Action done = null) =>
            _tweens.Add(new Tween { Start = _clock + delay, Duration = Mathf.Max(0.01f, duration), Step = step, Done = done });

        private void RunTweens(float dt)
        {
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

        /// <summary>고른 행동 (기본 행동 id: attack / evade / charge / bow / retreat / special).</summary>
        private void Act(Puppet p, Puppet other, string action)
        {
            switch (_play.Def.Action(action).Base)
            {
                case "attack":
                    Move(p, 0f, 0.25f, 0f, Dash);
                    Swing(p, 0.15f, 0.35f, _debate ? 40f : 95f);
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
                    Move(p, 0.1f, 0.5f, 0f, -140f);
                    break;
                case "special":
                    Glow(p, 0f, 0.5f, new Color(1f, 0.25f, 0.2f));
                    Flash(0.35f, 0.4f, 0.55f);
                    Animate(0.4f, 0.01f, _ => _shake = 0.5f);
                    Move(p, 0.35f, 0.2f, 0f, Dash * 1.6f);
                    Swing(p, 0.4f, 0.35f, _debate ? 60f : 120f);
                    Move(p, 0.9f, 0.3f, Dash * 1.6f, 0f);
                    break;
            }
        }

        /// <summary>화살(논쟁은 날카로운 말): 손에서 상대 쪽으로 날아간다.</summary>
        private void Arrow(Puppet from, Puppet to, float delay)
        {
            var rt = Ui.Rect(_stage, "Arrow");
            rt.anchorMin = rt.anchorMax = from.Root.anchorMin;
            rt.sizeDelta = _debate ? new Vector2(60f, 40f) : new Vector2(70f, 8f);
            var img = Ui.Background(rt, _debate ? new Color(1f, 1f, 1f, 0f) : new Color(0.9f, 0.9f, 0.85f));
            img.raycastTarget = false;
            if (_debate) { var tx = Ui.Label(rt, "!!", 40, TextAnchor.MiddleCenter, Palette.Bad); Ui.Fill(tx.rectTransform); }
            float sx = 0f, ex = (to.Root.anchorMin.x - from.Root.anchorMin.x) * _stage.rect.width;
            rt.anchoredPosition = new Vector2(sx, 200f);
            rt.gameObject.SetActive(false);
            Animate(delay, 0.4f, t => { rt.gameObject.SetActive(true); rt.anchoredPosition = new Vector2(Mathf.Lerp(sx, ex, t), 200f + 30f * Mathf.Sin(Mathf.PI * t)); },
                () => UnityEngine.Object.Destroy(rt.gameObject));
        }

        /// <summary>맞음: 흔들림 + 붉은 번쩍임 + 피해 숫자 (회심이면 크게).</summary>
        private void Hit(Puppet p, float delay, long damage, bool crit)
        {
            Animate(delay, 0.35f, t =>
            {
                p.Root.anchoredPosition = new Vector2(p.Dir * -12f * Mathf.Sin(t * 30f) * (1f - t), 0f);
                p.Body.color = Color.Lerp(new Color(1f, 0.45f, 0.4f), p.Team, t);
            });
            Slash(p, delay, crit);
            if (crit) { Flash(delay, 0.35f, 0.75f); Animate(delay, 0.01f, _ => _shake = 0.45f); }
            Popup(p, delay, (crit ? T("ui.contest.crit") + " " : "") + "−" + damage, crit ? new Color(1f, 0.85f, 0.2f) : Palette.Bad, crit ? 60 : 44);
        }

        /// <summary>베기 궤적 (흰 빛 띠가 비스듬히 지나감) + 불꽃 여섯 개가 튐.</summary>
        private void Slash(Puppet p, float delay, bool crit)
        {
            var rt = Ui.Rect(_stage, "Slash");
            rt.anchorMin = rt.anchorMax = p.Root.anchorMin;
            rt.sizeDelta = new Vector2(crit ? 420f : 300f, crit ? 34f : 22f);
            rt.anchoredPosition = new Vector2(0f, 200f);
            rt.localRotation = Quaternion.Euler(0f, 0f, p.Dir > 0 ? -35f : 35f);
            var img = Ui.Background(rt, crit ? new Color(1f, 0.85f, 0.4f, 0f) : new Color(1f, 1f, 1f, 0f));
            img.sprite = Soft; img.raycastTarget = false;
            Animate(delay, 0.28f, t =>
            {
                var c = img.color; c.a = Mathf.Sin(Mathf.PI * t); img.color = c;
                rt.localScale = new Vector3(0.3f + 0.9f * t, 1f, 1f);
            }, () => UnityEngine.Object.Destroy(rt.gameObject));
            for (int i = 0; i < 6; i++)
            {
                var sp = Ui.Rect(_stage, "Spark");
                sp.anchorMin = sp.anchorMax = p.Root.anchorMin;
                sp.sizeDelta = new Vector2(18f, 18f);
                var si = Ui.Background(sp, new Color(1f, 0.8f, 0.3f, 0f)); si.sprite = Soft; si.raycastTarget = false;
                float ang = (i * 60f + Random.value * 30f) * Mathf.Deg2Rad, dist = 110f + Random.value * 90f;
                Animate(delay + 0.05f, 0.45f, t =>
                {
                    sp.anchoredPosition = new Vector2(Mathf.Cos(ang) * dist * t, 200f + Mathf.Sin(ang) * dist * t - 80f * t * t);
                    var c = si.color; c.a = 1f - t; si.color = c;
                }, () => UnityEngine.Object.Destroy(sp.gameObject));
            }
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
            if (_play == null) return;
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
                if (p?.Cape == null) continue;
                p.Cape.localRotation = Quaternion.Euler(0f, 0f, -8f + 6f * Mathf.Sin(_clock * 2.4f + p.Dir));
                p.Torso.localScale = new Vector3(1f, 1f + 0.025f * Mathf.Sin(_clock * 3f + p.Dir), 1f);
            }
        }

        private void BeginChoosing()
        {
            _phase = Phase.Choosing;
            _left = ChooseSeconds;
            _pending = null;
            ResetPuppet(_a);
            ResetPuppet(_b);
            int number = _play.Rounds().Count + 1;
            _round.text = T("ui.contest.roundOf", number, _play.Def.MaxRounds);
            _shownCount = -1;
            _banner.text = "";
            _effect.text = "";
            _detail.text = T(number == 1 ? "ui.contest.start" : "ui.contest.pick");
            BuildActions();
            RefreshGauges();
            Ui.SetEnabled(_autoButton, true);
            Ui.SetEnabled(_nextButton, false);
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
            if (_phase != Phase.Choosing) return;
            _pending = action;
            foreach (var kv in _actionButtons)
                Ui.Recolor(kv.Value, kv.Key == action ? Palette.Good : _play.Def.Action(kv.Key).RequiresFullCharge ? Palette.ButtonActive : Palette.Button);
            _detail.text = T("ui.contest.chosen", ActionName(action));
        }

        /// <summary>동시 공개: 고른 것(없으면 무작위)으로 라운드를 돌리고 두 장수가 행동한다. 그다음 맞음·기운 변화.</summary>
        private void Reveal()
        {
            var before = _play.Rounds();
            bool timeout = _pending == null;
            if (timeout || !_play.Choose(_pending)) _play.ChooseRandom(_play.Seed);
            var rounds = _play.Rounds();
            _phase = Phase.Reveal;
            _left = RevealSeconds;
            _count.text = "";
            Punch(T("ui.contest.go"), new Color(1f, 0.85f, 0.35f), 0.75f); // 공개 = "대결!"
            Flash(0f, 0.25f, 0.35f);
            foreach (var b in _actionButtons.Values) Ui.SetEnabled(b, false);
            if (rounds.Count == before.Count) { _left = 0f; return; }
            var r = rounds[rounds.Count - 1];
            var prev = before.Count > 0 ? before[before.Count - 1] : null;

            _a.Bubble.text = Ui.Colored(ActionName(r.ActionA), Palette.Ally);
            _b.Bubble.text = Ui.Colored(ActionName(r.ActionB), Palette.Enemy);
            Animate(1.6f, 0.01f, _ => { _a.Bubble.text = ""; _b.Bubble.text = ""; });
            Act(_a, _b, r.ActionA);
            Act(_b, _a, r.ActionB);

            // 결과: 맞은 쪽 흔들림·숫자, 기운 변화
            var def = _play.Def;
            long dmgA = ((prev?.ResourceA ?? def.Start) - r.ResourceA).FloorToLong();
            long dmgB = ((prev?.ResourceB ?? def.Start) - r.ResourceB).FloorToLong();
            if (dmgA > 0) Hit(_a, 0.55f, dmgA, r.CritOnA);
            if (dmgB > 0) Hit(_b, 0.55f, dmgB, r.CritOnB);
            long gainA = (r.ChargeA - (prev?.ChargeA ?? Fix.Zero)).FloorToLong();
            long gainB = (r.ChargeB - (prev?.ChargeB ?? Fix.Zero)).FloorToLong();
            if (gainA > 0) Popup(_a, 0.9f, T(def.ChargeKey) + " +" + gainA + "%", new Color(1f, 0.85f, 0.3f), 34);
            if (gainB > 0) Popup(_b, 0.9f, T(def.ChargeKey) + " +" + gainB + "%", new Color(1f, 0.85f, 0.3f), 34);
            Animate(0.6f, 0.01f, _ => RefreshGauges());

            _detail.text = (timeout ? Ui.Colored(T("ui.contest.timeout"), Palette.TextDim) + "\n" : "") + (dmgA <= 0 && dmgB <= 0 && gainA <= 0 && gainB <= 0 ? T("ui.contest.nothing") : "");
        }

        private void ShowOver()
        {
            _phase = Phase.Over;
            Ui.Clear(_actions);
            _actionButtons.Clear();
            RefreshGauges();
            _round.text = "";
            _count.text = "";
            _bigCount.text = "";
            var r = _play.Result;
            _banner.text = ResultText(r);
            _effect.text = _showBattleEffect ? EffectText(r) : "";
            // 쓰러진 쪽은 넘어지고, 물러난 쪽은 무대 밖으로
            if (r.End == ContestEnds.Fall && r.Winner != null)
            {
                var loser = r.Winner == "A" ? _b : _a;
                Animate(0.1f, 0.6f, t => { loser.Root.localRotation = Quaternion.Euler(0f, 0f, 85f * t); loser.Body.color = Color.Lerp(loser.Team, Darker(loser.Team, 0.5f), t); });
            }
            if (r.End == ContestEnds.Retreat && r.Retreater != null)
            {
                var gone = r.Retreater == "A" ? _a : _b;
                Move(gone, 0.1f, 0.9f, 0f, -700f);
            }
            _detail.text = "";
            Ui.SetEnabled(_autoButton, false);
            Ui.SetEnabled(_nextButton, true);
        }

        private void Next()
        {
            if (!_play.IsOver) return;
            _onDone?.Invoke();
        }

        private string ResultText(ContestResult r)
        {
            if (r.End == ContestEnds.Retreat) return Ui.Colored(T(r.Retreater == "A" ? "ui.contest.iRetreated" : "ui.contest.theyRetreated"), Palette.TextDim);
            if (r.Winner == null) return T("ui.contest.draw");
            bool won = r.Winner == "A";
            string key = r.End == ContestEnds.Fall ? (won ? "ui.contest.wonFall" : "ui.contest.lostFall") : (won ? "ui.contest.won" : "ui.contest.lost");
            return Ui.Colored(T(key), won ? Palette.Good : Palette.Bad);
        }

        /// <summary>전투에 주는 영향 (battle.md 2.7.5 일기토, 2.7.6 논쟁).</summary>
        private string EffectText(ContestResult r)
        {
            string outcome;
            if (r.End == ContestEnds.Retreat) outcome = r.Retreater == "A" ? "iRetreated" : "theyRetreated";
            else if (r.Winner == null) outcome = "draw";
            else outcome = (r.Winner == "A" ? "won" : "lost") + (r.End == ContestEnds.Fall ? "Fall" : "");
            string key = "ui.contest.effect." + _play.Def.Id + "." + outcome;
            return Ctx.Defs.Strings.ContainsKey(key) ? T(key) : "";
        }

        private string ActionName(string id) => T(_play.Def.Action(id).NameKey);

    }
}
