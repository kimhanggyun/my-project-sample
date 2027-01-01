using System.Collections.Generic;
using Game.Battle.Model.Crowd;
using Game.Battle.Model.Geometry;
using Game.Foundation.Math;
using Game.Unity.Battle3D;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 샘플전투2 (R-125 · R-126, 시험 중): 병사 단위 전투.
    /// 시작 전: 우리 · 적 진형, 부대 수(하나 · 셋), 적 명령 (캡처 투어용, 테스트 탭에서 열면 바로 시작).
    /// 싸우는 중 (R-132, 아래 3단): ① 부대 줄 [전체][부대…] (좌우로 넘김) · ② 명령 줄 (전체 = 위임 · 진군 · 대기 · 후퇴,
    /// 부대 = 위임 · 진군 · 공격 · 이동 · 스킬 · 진형 · 대기 · 후퇴) · ③ 세부 줄 (누른 명령의 선택지, 없으면 고른 부대 정보).
    /// 전장 지름길: 우리 부대를 누르면 고르기, 적 부대 = 공격, 땅 = 이동. 경로는 손가락으로 길을 그린다. 위쪽 [일시정지].
    /// 기존 샘플전투와 따로 (규칙 CrowdBattle, 그리기 CrowdField3D). 보상 없음, 세이브에 남지 않음.
    /// </summary>
    /// <summary>고르는 중 안내 띠 깜빡임 (진하기 0.65 ↔ 1, 화면 시간).</summary>
    public sealed class PickBlink : MonoBehaviour
    {
        private CanvasGroup _g;
        private void Awake() { _g = GetComponent<CanvasGroup>(); }
        private void Update() { if (_g != null) _g.alpha = 0.825f + 0.175f * Mathf.Sin(Time.unscaledTime * 5f); }
    }

    public sealed class SampleBattle2Screen : GameScreen
    {
        private const float TopHeight = 104f;
        private const int AllCorps = -2;
        private static readonly int[] Speeds = { 1, 2, 4 };
        private const float RowHeight = 80f;

        private readonly CrowdSetup _setup;
        private readonly bool _startNow;
        private CrowdBattle _battle;
        private CrowdField3D _field;
        private RectTransform _fieldArea;
        private readonly Vector3[] _corners = new Vector3[4];
        private Text _status, _timer, _timerSub;
        private Text _pauseGlyph;
        private RectTransform _pauseBars;
        private RectTransform _panel;
        private float _accumulator, _tickSeconds;
        /// <summary>한 프레임에 전투 계산에 쓰는 시간 한도 (ms). 넘으면 그 프레임은 그만 (끊김 대신 조금 느리게).</summary>
        private const double StepBudgetMs = 14.0;
        private readonly System.Diagnostics.Stopwatch _stepClock = new System.Diagnostics.Stopwatch();
        private bool _running;
        private bool _paused;
        private int _speed;
        /// <summary>고른 우리 부대 (Armies 번호), 전체면 AllCorps.</summary>
        private int _selected = AllCorps;
        private readonly Dictionary<int, Button> _corpsButtons = new Dictionary<int, Button>();
        private readonly Dictionary<int, RectTransform> _moraleFills = new Dictionary<int, RectTransform>();
        private readonly Dictionary<string, Button> _formationButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _commandButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _skillButtons = new Dictionary<string, Button>();
        private Button _speedButton, _pauseButton, _viewButton;
        private Image[] _viewIcon;
        private CrowdHud _hud;
        /// <summary>② 명령 줄에서 펼친 명령 (③ 세부 줄): null · attack · move · skill · formation.</summary>
        private string _cmd;
        /// <summary>다음 누름 · 끌기가 할 일: null · attack (적 고르기) · move · queue (땅마다 예약) · path (길 그리기) · "skill:id" (범위 스킬 지점).</summary>
        private string _pickMode;
        private RectTransform _detailRow, _commandRow, _corpsRow;
        private Text _infoText;
        /// <summary>그리는 중인 길 (전장 좌표).</summary>
        private readonly List<Vec> _trail = new List<Vec>();
        private RectTransform _result;

        /// <summary>[닫기]로 돌아갈 메인 탭 (테스트 탭에서 열면 "test").</summary>
        private readonly string _returnTab;
        /// <summary>
        /// 영지 깃발전 (R-163 · R-166): 끝나면 (전투, take · remove) — 결과 창이 [깃발 뺏기][깃발 없애기] (지면 [결과 보내기]),
        /// [다시]가 없고, [닫기] = 물러나기 (모두 후퇴시키고 끝까지 돌림 — 서버가 같은 기록으로 확인).
        /// </summary>
        public System.Action<CrowdBattle, string> Finish;
        /// <summary>부대 이름 (영지: 캠페인 장수 이름). 없으면 성향 이름.</summary>
        public System.Func<CrowdArmy, string> NameOf;
        /// <summary>부대 장수 id (캠페인 장수). 있으면 전투 장수도 초상과 같은 차림 (2026-12-06 사용자). 없으면 성향 기본 차림.</summary>
        public System.Func<CrowdArmy, string> GeneralIdOf;

        /// <summary>장수 겉모습: 성향 기본(말 · 장수꾸미기) 위에 그 장수의 초상 차림. 우리 편 = 초상 색, 적 = 차림만 같고 적 색.</summary>
        private SoldierLook GeneralLook(CrowdArmy a)
        {
            bool ally = a.Team == CrowdBattle.Ally;
            var look = ally ? DevLooks.ResolveGeneral(Ctx, a.GeneralInfo.Preset, a.IsCommander) : SoldierLook.ForGeneral(Ctx, a.GeneralInfo.Preset, a.IsCommander);
            string gid = GeneralIdOf?.Invoke(a);
            if (gid != null) Game.Unity.Battle3D.GeneralLooks.DressBattle(Ctx, gid, look, ally);
            return ally ? look : look.WithTeamColors("enemy");
        }
        /// <summary>출진 전투 (이야기 · 깃발전): [다시] 없음, [닫기] = 물러나기, 끝나면 Finish.</summary>
        private bool Territory => Finish != null;
        private bool _finished;
        /// <summary>이긴 결과 창에서 [깃발 뺏기][깃발 없애기]를 고름 (깃발전). false면 [결과 보기] (이야기, R-170).</summary>
        public bool FlagChoice = true;
        /// <summary>이어하기 (R-55 · R-171): 멈춘 틱까지 돌려 둔 전투. 있으면 새로 만들지 않고 멈춘 채로 시작.</summary>
        public CrowdBattle Existing;
        /// <summary>[자동으로 끝내기] (이어하기): 우리 부대를 모두 위임하고 끝까지 돌려 바로 결과.</summary>
        public bool AutoFinish;
        /// <summary>전장 전체 보기로 시작 (관찰자 시점, 2026-12-03).</summary>
        public bool StartOverview;
        /// <summary>이어하기 기록을 남긴다 (시작 · 몇 초마다 · 앱이 뒤로 갈 때). null이면 남기지 않음.</summary>
        public System.Action<CrowdBattle> Suspend;
        private float _suspendTimer;
        private int _suspendedTick = -1;
        private const float SuspendEverySeconds = 5f;
        /// <summary>녹화 보기 (R-171): 명령은 기록대로, 화면 입력은 받지 않음. 끝나면 내 녹화 목록.</summary>
        public Game.Flow.ReplayPlayback Playback;
        private int _nextCommand;
        private bool IsReplay => Playback != null;

        /// <param name="speed">시작 배속 (1 · 2 · 4, 시험 탭에서 고름).</param>
        public SampleBattle2Screen(CrowdSetup setup = null, bool startNow = false, string returnTab = "test", int speed = 1)
        {
            _returnTab = returnTab;
            _speed = System.Math.Max(0, System.Array.IndexOf(Speeds, speed));
            _setup = setup ?? new CrowdSetup
            {
                AllyFormation = CrowdFormations.Wedge, EnemyFormation = CrowdFormations.Line, AllyCorps = 3, EnemyCorps = 3, AllyAdvance = false,
                AllyTroops = Preset("mixed"), EnemyTroops = Preset("mixed"),
            };
            _startNow = startNow;
        }

        public override void Build()
        {
            var rules = CrowdRules.Load(Ctx.Data);
            if (_setup.Terrain == null) _setup.Terrain = TestBattleTabView.TerrainOf(Ctx, "crowd_plain"); // 전투는 늘 맵 위 (맵 없는 녹색 평지는 지움, 2026-11-29)
            if (_setup.Seed <= 1 && Finish == null && !IsReplay && Existing == null) _setup.Seed = (ulong)Ctx.NewSeed(); // 출진 전투는 출진 준비의 시드 그대로 (서버 확인)
            _battle = Existing ?? NewBattle(rules);
            _tickSeconds = (float)rules.TickSeconds.ToDisplayDouble();
            _running = _startNow || Existing != null;
            if (Existing != null && !AutoFinish) _paused = true; // 이어 할 때는 멈춘 채로 시작
            if (Existing == null && Suspend != null) { Suspend(_battle); _suspendedTick = _battle.Tick; } // 가져간 군량을 쓴 뒤 바로 남김 (전투 중 꺼져도 이어서)

            Ui.Column(Root, 6, 8);
            // 위 줄 (2026-12-03 사용자 두 번째): 왼쪽 위 = ✕ (진홍 동그라미), 가운데 = 큰 남은 시간(세로 가운데) + 바로 옆 [일시정지], 오른쪽 = [전체 보기] [배속].
            // 우리 병사 · 아장 글은 뺌 (아래 군단 판에 있음), 적 정보도 없음 (몰라야 긴장감)
            var top = Ui.Rect(Root, "Top");
            Ui.Size(top, TopHeight);
            Ui.Background(top, Palette.Bar);
            _status = Ui.Label(top, "", 1);
            _status.gameObject.SetActive(false);
            var close = RoundButton(top, new Color(0.62f, 0.16f, 0.13f), CloseOrWithdraw);
            Pin((RectTransform)close.transform, new Vector2(0f, 0.5f), new Vector2(16f, 0f));
            var x2 = Ui.Label(close.transform, "✕", 34, TextAnchor.MiddleCenter, Color.white);
            x2.fontStyle = FontStyle.Bold; x2.raycastTarget = false; Ui.Fill(x2.rectTransform);
            _timer = Ui.Label(top, "", 54, TextAnchor.MiddleCenter);
            _timer.fontStyle = FontStyle.Bold; _timer.horizontalOverflow = HorizontalWrapMode.Overflow;
            _timer.rectTransform.anchorMin = _timer.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _timer.rectTransform.sizeDelta = new Vector2(200f, 66f); _timer.rectTransform.anchoredPosition = new Vector2(0f, 8f);
            _timerSub = Ui.Label(top, "", 20, TextAnchor.MiddleCenter, Palette.TextDim);
            _timerSub.horizontalOverflow = HorizontalWrapMode.Overflow;
            _timerSub.rectTransform.anchorMin = _timerSub.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _timerSub.rectTransform.sizeDelta = new Vector2(520f, 28f); _timerSub.rectTransform.anchoredPosition = new Vector2(0f, -34f);
            _pauseButton = RoundButton(top, Palette.Card, TogglePause);
            Pin((RectTransform)_pauseButton.transform, new Vector2(0.5f, 0.5f), new Vector2(150f, 4f));
            _pauseBars = Ui.Rect(_pauseButton.transform, "Bars");
            _pauseBars.anchorMin = _pauseBars.anchorMax = new Vector2(0.5f, 0.5f); _pauseBars.sizeDelta = new Vector2(26f, 28f);
            foreach (float x in new[] { -7f, 7f })
            {
                var bar = Ui.Rect(_pauseBars, "Bar");
                bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0.5f); bar.sizeDelta = new Vector2(7f, 28f); bar.anchoredPosition = new Vector2(x, 0f);
                Ui.Background(bar, Palette.Text).raycastTarget = false;
            }
            _pauseGlyph = Ui.Label(_pauseButton.transform, "▶", 30, TextAnchor.MiddleCenter, Ui.OnAccent);
            _pauseGlyph.raycastTarget = false; Ui.Fill(_pauseGlyph.rectTransform);
            _pauseGlyph.rectTransform.offsetMin = new Vector2(4f, 0f);
            var right = Ui.Rect(top, "Buttons");
            right.anchorMin = new Vector2(1f, 0f); right.anchorMax = new Vector2(1f, 1f); right.pivot = new Vector2(1f, 0.5f);
            right.sizeDelta = new Vector2(170f, 0f); right.anchoredPosition = new Vector2(-14f, 0f);
            var rh = right.gameObject.AddComponent<HorizontalLayoutGroup>();
            rh.spacing = 12; rh.childAlignment = TextAnchor.MiddleRight; rh.childControlWidth = rh.childControlHeight = true; rh.childForceExpandWidth = rh.childForceExpandHeight = false;
            // 전체 보기 (2026-12-03 사용자: 전장을 한 화면에) — 전장 네모 그림, 켜지면 초록
            _viewButton = RoundButton(right, Palette.Card, ToggleOverview);
            var fieldIcon = Ui.Rect(_viewButton.transform, "Field");
            fieldIcon.anchorMin = fieldIcon.anchorMax = new Vector2(0.5f, 0.5f); fieldIcon.sizeDelta = new Vector2(26f, 38f);
            var fi = fieldIcon.gameObject.AddComponent<Image>();
            fi.sprite = UiKit.Ring(6, 3); fi.type = Image.Type.Sliced; fi.fillCenter = false; fi.color = Palette.Text; fi.raycastTarget = false;
            var mid = Ui.Rect(fieldIcon, "Mid");
            mid.anchorMin = new Vector2(0f, 0.5f); mid.anchorMax = new Vector2(1f, 0.5f); mid.sizeDelta = new Vector2(-6f, 2f);
            var mi = Ui.Background(mid, Palette.Text); mi.raycastTarget = false;
            _viewIcon = new[] { fi, mi };
            _speedButton = RoundButton(right, Palette.Card, NextSpeed);
            var st = Ui.Label(_speedButton.transform, "", 24, TextAnchor.MiddleCenter);
            st.fontStyle = FontStyle.Bold; st.raycastTarget = false; Ui.Fill(st.rectTransform);

            App.SetBackdrop(false);
            _field = new CrowdField3D(_battle) {
                LookFor = a => a.Team == CrowdBattle.Ally ? DevLooks.Resolve(Ctx, a.Troop.Id) : SoldierLook.Resolve(Ctx, a.Troop.Id, null, null).WithTeamColors("enemy"), // 적 = 기본 차림 + 적 기본 색 (진홍 · 검은 테)
                GeneralLookFor = GeneralLook,
            };
            _fieldArea = Ui.Rect(Root, "Field");
            Ui.Size(_fieldArea, flexibleHeight: 1);
            Ui.Background(_fieldArea, new Color(0, 0, 0, 0));
            _fieldArea.gameObject.AddComponent<RectMask2D>(); // 이름표가 위 줄을 덮지 않게 (캡처 39j)
            var gestures = _fieldArea.gameObject.AddComponent<GestureArea>();
            gestures.Tapped += OnFieldTap;
            gestures.Dragged += OnFieldDrag;
            gestures.DragEnded += OnFieldDragEnd;
            gestures.Zoomed += f => { _aimDrag = AimDrag.None; _field.Rig.Zoom(f); };
            _hud = new CrowdHud(_battle, _field, _fieldArea, TagName);

            _panel = Ui.Rect(Root, "Panel");
            Ui.Background(_panel, Palette.Bar);
            UiKit.Chrome(_panel, 0f, MainScreen.ChromeBleed); // 판 · 버튼 사이 틈 = 위 · 아래 바와 같은 바탕 (2026-11-27 사용자: 틈이 어두워 칸 구분이 흐림)
            Ui.Column(_panel, 6, 8);
            BuildPanel();
            if (IsReplay) _panel.gameObject.AddComponent<CanvasGroup>().interactable = false; // 녹화 보기: 부대 줄 · 명령은 보이기만
            UpdateTexts();
        }

        private bool Started => _running || _battle.Tick > 0;

        /// <summary>병종 데이터 · 상성을 넣어 만든다 (R-127).</summary>
        private CrowdBattle NewBattle(CrowdRules rules)
        {
            var b = new CrowdBattle(rules, _setup, Ctx.Defs.TroopTypes, Ctx.Defs.TroopCounters);
            b.UseSkillData(Ctx.Defs.Skills); // 스킬 (R-130): skills.json 기본 스킬 다섯
            return b;
        }

        /// <summary>병종 고르기 (시작 전): 한 병종이면 모든 부대가 그 병종, 혼합 = 좌 기병 · 중 보병 · 우 궁병 (부대 하나면 보병).</summary>
        public static readonly string[] Presets = { "infantry", "spearman", "archer", "cavalry", "mixed" };

        public static string[] Preset(string id) => id == "mixed" ? new[] { "cavalry", "infantry", "archer" } : new[] { id };

        private static string PresetOf(string[] troops) => troops == null || troops.Length == 0 ? "infantry" : troops.Length > 1 ? "mixed" : troops[0];

        private void TroopRow(string label, string[] current, System.Action<string[]> pick)
        {
            var row = Ui.Row(_panel, "Troops " + label, 64, 4);
            Ui.Size(Ui.Label(row, label, 22), width: 150);
            string cur = PresetOf(current);
            foreach (var id in Presets)
            {
                string p = id;
                Choice(row, T(id == "mixed" ? "ui.sample2.mixed" : "troop." + id), id == cur, () => pick(Preset(p)));
            }
        }

        private void BuildPanel()
        {
            Ui.Clear(_panel);
            UiKit.Chrome(_panel, 0f, MainScreen.ChromeBleed); // 판을 비우면 바탕 층도 지워지므로 다시 (안 하면 틈이 검게)
            _formationButtons.Clear();
            _corpsButtons.Clear();
            _moraleFills.Clear();
            _commandButtons.Clear();
            _skillButtons.Clear();
            _infoText = null;
            if (!Started)
            {
                // 시작 전: 우리 진형 · 적 진형 · 부대 수 · 적 명령
                Ui.Size(_panel, 470);
                FormationRow(_panel, T("ui.sample2.ally"), _setup.AllyFormation, id => { _setup.AllyFormation = id; Restart(); });
                FormationRow(_panel, T("ui.sample2.enemy"), _setup.EnemyFormation, id => { _setup.EnemyFormation = id; Restart(); });
                TroopRow(T("ui.sample2.allyTroops"), _setup.AllyTroops, t => { _setup.AllyTroops = t; Restart(); });
                TroopRow(T("ui.sample2.enemyTroops"), _setup.EnemyTroops, t => { _setup.EnemyTroops = t; Restart(); });
                var corps = Ui.Row(_panel, "Corps", 68, 6);
                Ui.Size(Ui.Label(corps, T("ui.sample2.corps"), 24), width: 150);
                Choice(corps, T("ui.sample2.ally1"), _setup.AllyCorps == 1, () => { _setup.AllyCorps = 1; Restart(); });
                Choice(corps, T("ui.sample2.ally3"), _setup.AllyCorps == 3, () => { _setup.AllyCorps = 3; Restart(); });
                Choice(corps, T("ui.sample2.enemy1"), _setup.EnemyCorps == 1, () => { _setup.EnemyCorps = 1; Restart(); });
                Choice(corps, T("ui.sample2.enemy3"), _setup.EnemyCorps == 3, () => { _setup.EnemyCorps = 3; Restart(); });
                var row = Ui.Row(_panel, "EnemyOrder", 68, 8);
                Ui.Size(Ui.Label(row, T("ui.sample2.enemyOrder"), 24), width: 150);
                Choice(row, T("ui.sample2.hold"), !_setup.EnemyAdvance, () => { _setup.EnemyAdvance = false; Restart(); });
                Choice(row, T("ui.sample2.advance"), _setup.EnemyAdvance, () => { _setup.EnemyAdvance = true; Restart(); });
                Ui.Button(_panel, T("ui.sample2.start"), () => { _running = true; BuildPanel(); }, 76, Palette.ButtonActive, 30);
                return;
            }
            // 싸우는 중 (R-132): ③ 세부 줄 · ② 명령 줄 · ① 부대 줄 (아래에서 위로 읽으면 고르기 → 명령 → 선택지)
            Ui.Size(_panel, RowHeight * 2 + 112 + 6 * 2 + 16);
            _detailRow = Ui.Row(_panel, "Detail", RowHeight, 6);
            _commandRow = Ui.Row(_panel, "Commands", RowHeight, 6);
            _corpsRow = Ui.HScrollRow(_panel, "Corps", 112, 8, 4);
            var mine = new List<CrowdArmy>(_battle.TeamArmies(CrowdBattle.Ally));
            if (mine.Count > 1) CorpsButton(AllCorps, null); // 부대가 하나면 [전체]는 필요 없음 (R-139, 2026-11-22 사용자)
            else if (mine.Count == 1 && _selected == AllCorps) _selected = mine[0].Id;
            foreach (var a in mine) CorpsButton(a.Id, a);
            Select(_selected);
        }

        /// <summary>① 부대 줄의 버튼: 이름 (★ 총대장 · 장수 · 병종) · 사기 숫자 · 아래 사기 막대 (병종 색 띠) · 뒤 바탕에 병종 아이콘.</summary>
        private void CorpsButton(int id, CrowdArmy a)
        {
            var b = Ui.Button(_corpsRow, a == null ? T("ui.sample2.all") : CorpsName(a), () => Select(id), 104, Palette.Button, a == null ? 26 : 20);
            Ui.Size(b, 104, a == null ? 170 : 210);
            _corpsButtons[id] = b;
            if (a == null)
            {
                // [전체] = 부대 칸과 다른 모양: 무리 아이콘 + 글자 (2026-11-27 사용자 "전체 버튼도 쓸만한 걸로")
                var label = b.GetComponentInChildren<Text>();
                label.alignment = TextAnchor.MiddleRight;
                label.rectTransform.offsetMax = new Vector2(-18f, label.rectTransform.offsetMax.y);
                label.fontStyle = FontStyle.Bold;
                var ic = Ui.Rect(b.transform, "GroupIcon");
                ic.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                ic.anchorMin = ic.anchorMax = new Vector2(0f, 0.5f);
                ic.pivot = new Vector2(0f, 0.5f);
                ic.sizeDelta = new Vector2(58f, 58f);
                ic.anchoredPosition = new Vector2(14f, 0f);
                var ii = ic.gameObject.AddComponent<Image>();
                ii.sprite = SegmentArt.Icon("ico.group"); ii.preserveAspect = true; ii.raycastTarget = false;
                _allIcon = ii;
                return;
            }
            ArtBehind(b, TroopIcon(a.Troop.BaseId), 0.16f); // 병종 아이콘 (2026-11-27 사용자)
            var back = Ui.Rect(b.transform, "Morale");
            back.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            back.anchorMin = new Vector2(0f, 0f);
            back.anchorMax = new Vector2(1f, 0f);
            back.pivot = new Vector2(0.5f, 0f);
            back.offsetMin = new Vector2(10f, 6f);
            back.offsetMax = new Vector2(-10f, 14f);
            Ui.Background(back, new Color(0f, 0f, 0f, 0.45f)).raycastTarget = false;
            var fill = Ui.Rect(back, "Fill");
            fill.anchorMin = Vector2.zero; // 왼쪽부터 채움 (캡처: 가운데부터 차 보임)
            Ui.Background(fill, TroopColor(a.Troop.BaseId)).raycastTarget = false;
            Ui.SetGauge(fill, 1f);
            _moraleFills[id] = fill;
        }

        /// <summary>병종 색 (부대 줄 사기 막대): 보병 회갈 · 창병 초록 · 궁병 노랑 · 기병 하늘 · 정찰 보라.</summary>
        private static Color TroopColor(string baseId)
        {
            switch (baseId)
            {
                case "spearman": return new Color(0.45f, 0.78f, 0.45f);
                case "archer": return new Color(0.95f, 0.8f, 0.35f);
                case "cavalry": return new Color(0.45f, 0.75f, 0.95f);
                case "scout": return new Color(0.75f, 0.55f, 0.9f);
                default: return new Color(0.85f, 0.75f, 0.65f);
            }
        }

        private Image _allIcon;

        /// <summary>병종 → 아이콘 (보병 칼 · 창병 창 · 궁병 활 · 기병 말).</summary>
        private static string TroopIcon(string baseId) =>
            baseId == "spearman" ? "ico.spear" : baseId == "archer" ? "ico.bow" : baseId == "cavalry" ? "ico.horse" : baseId == "scout" ? "ico.flag" : "ico.sword";

        /// <summary>명령 → 아이콘 (명령 버튼 · 그 명령의 두 번째 선택지 뒤 바탕, 2026-11-27 사용자).</summary>
        private static string CommandIcon(string cmd) =>
            cmd == "advance" ? "ico.march" : cmd == "attack" ? "ico.battle" : cmd == "move" ? "ico.move" : cmd == "skill" ? "ico.skill"
            : cmd == "formation" ? "ico.formation" : cmd == "hold" ? "ico.hold" : cmd == "retreat" ? "ico.retreat" : cmd != null && cmd.StartsWith("siege_") ? "ico.sword" : null;

        /// <summary>버튼 뒤 바탕에 옅은 아이콘 (글자 뒤, 버튼 가운데, 높이의 80% 정사각 — 2026-11-27 사용자 "가운데 정렬").</summary>
        private static void ArtBehind(Button b, string icon, float alpha = 0.18f)
        {
            if (icon == null) return;
            var sprite = SegmentArt.Icon(icon);
            if (sprite == null) return;
            var rt = Ui.Rect(b.transform, "ArtBehind");
            rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            rt.anchorMin = new Vector2(0.5f, 0.1f); rt.anchorMax = new Vector2(0.5f, 0.9f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var fit = rt.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
            fit.aspectRatio = 1f;
            rt.SetSiblingIndex(0);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite; img.preserveAspect = true; img.raycastTarget = false;
            img.color = new Color(Palette.Text.r, Palette.Text.g, Palette.Text.b, alpha);
        }

        private void Choice(RectTransform row, string text, bool on, System.Action act) =>
            Ui.Size(Ui.Button(row, text, act, 68, on ? Palette.ButtonActive : Palette.Button, 22), flexibleWidth: 1);

        /// <summary>
        /// 장수가 없는 까닭 (2026-12-13 사용자 "우리편 장수 또 지하로 숨었네"): 전장 밖으로 빠져나감 (R-138, 부대가 무너지거나 크게 다쳐 달아남 — 화면에서 사라짐)
        /// = "장수 이탈", 싸우다 쓰러짐 = "장수 쓰러짐". 전에는 둘 다 "장수 잃음"이라 사라진 장수가 숨은 것처럼 보였다.
        /// </summary>
        private string NoGeneralText(CrowdArmy a) => T(a.General.FledTick >= 0 ? "ui.sample2.generalFled" : "ui.sample2.noGeneral");

        /// <summary>장수 이름표: 우리 = "★중군 보병", 적 = "적 중군 창병", 위임이면 "· 자동".</summary>
        private string TagName(CrowdArmy a)
        {
            // 좌군 · 우군 같은 자리 이름 대신 장수 이름 (2026-11-27 사용자 "좌군 · 우군은 의미 없어")
            string s = (a.Team == CrowdBattle.Enemy ? T("ui.sample2.enemyTag") + " " : "") + (a.IsCommander ? "★" : "") + GeneralLabel(a) + " " + T("troop." + a.Troop.Id);
            if (a.GeneralEscaping && a.General.Alive) s += " · " + T("ui.crowd.generalEscaping");
            else if (a.GeneralPulledBack && a.General.Alive && !a.Routed) s += " · " + T("ui.crowd.generalCommanding");
            if (!a.General.Alive) s += " · " + NoGeneralText(a); // 장수 없는 부대 이름표 (2026-12-02 사용자: 장수가 땅속에서 싸우는 줄)
            if (a.SiegeTask != null) s += " · " + SiegeLabel(a, a.SiegeTask); // 공성 명령 (R-145)
            if (a.Team == CrowdBattle.Ally && a.Delegated) s += " · " + T("ui.sample2.auto");
            if (a.Marching) s += " · " + T("ui.sample2.marching");
            // 켜져 있는 스킬 (R-130)
            int tick = _battle.Tick;
            if (a.AttackBuffUntil > tick) s += " · " + T("skill.warCry");
            if (a.FortifyUntil > tick) s += " · " + T("skill.holdTheLine");
            if (a.MarchUntil > tick) s += " · " + T("skill.forcedMarch");
            return s;
        }

        // ---- ② 명령 줄 · ③ 세부 줄 (R-132) ----

        private void BuildCommands()
        {
            if (_commandRow == null) return;
            Ui.Clear(_commandRow);
            _commandButtons.Clear();
            bool all = _selected == AllCorps;
            int font = all ? 26 : 22;
            DelegateButton(font);
            _siegeShown = _battle.SiegeActive;
            if (_siegeShown)
            {
                // 공성 명령 줄 (R-145): 성문이 부서지기 전까지 — 부대 병종 · 편에 따라 다름, [전체]는 병종대로 기본 명령
                if (all) CommandButton("siege_default", T("ui.sample2.siege.default"), () => Order(a => _battle.OrderSiege(a.Id, _battle.DefaultSiegeTask(a))), font);
                else
                {
                    var mine = Chosen();
                    if (mine.Count > 0)
                        foreach (var task in _battle.SiegeTasksFor(mine[0].Id))
                        {
                            string t = task;
                            CommandButton("siege_" + t, SiegeLabel(mine[0], t), () => Order(a => _battle.OrderSiege(a.Id, t)), font);
                        }
                    CommandButton("formation", T("ui.sample2.cmd.formation"), () => OpenCommand("formation"), font);
                }
                CommandButton("hold", T("ui.sample2.cmd.hold"), () => Order(a => _battle.OrderHold(a.Id)), font);
                CommandButton("retreat", T("ui.sample2.cmd.retreat"), () => Order(a => _battle.OrderRetreat(a.Id)), font);
                RecolorCommands();
                BuildDetail();
                return;
            }
            CommandButton("advance", T("ui.sample2.cmd.advance"), () => Order(a => _battle.OrderAdvance(a.Id)), font);
            if (!all)
            {
                CommandButton("attack", T("ui.sample2.cmd.attack"), () => OpenCommand("attack"), font);
                CommandButton("move", T("ui.sample2.cmd.move"), () => OpenCommand("move"), font);
                CommandButton("skill", T("ui.sample2.cmd.skill"), () => OpenCommand("skill"), font);
                CommandButton("formation", T("ui.sample2.cmd.formation"), () => OpenCommand("formation"), font);
            }
            CommandButton("hold", T("ui.sample2.cmd.hold"), () => Order(a => _battle.OrderHold(a.Id)), font);
            CommandButton("retreat", T("ui.sample2.cmd.retreat"), () => Order(a => _battle.OrderRetreat(a.Id)), font);
            RecolorCommands();
            BuildDetail();
        }

        /// <summary>공성 명령 이름 (성벽: 궁병은 "성벽 배치", 보병 · 창병은 "성벽 지키기").</summary>
        private string SiegeLabel(CrowdArmy a, string task) =>
            T(task == SiegeTasks.Wall && !a.Troop.Ranged ? "ui.sample2.siege.wallGuard" : "ui.sample2.siege." + task);

        private bool _siegeShown;

        private void CommandButton(string id, string text, System.Action act, int font)
        {
            var b = Ui.Button(_commandRow, text, act, RowHeight, Palette.Button, font);
            Ui.Size(b, flexibleWidth: 1);
            ArtBehind(b, CommandIcon(id));
            _commandButtons[id] = b;
        }

        private Image _delegateLamp;

        /// <summary>
        /// 위임 = 켜고 끄는 스위치 (명령 버튼과 다른 뜻, 2026-11-27 사용자): "위임" 글자 + 아래 작은 불 (켬 = 초록 불 · 밝은 판, 끔 = 회색 불 · 흐린 글자).
        /// </summary>
        private void DelegateButton(int font)
        {
            var b = Ui.Button(_commandRow, T("ui.sample2.cmd.delegate"), ToggleDelegate, RowHeight, Palette.Button, font);
            Ui.Size(b, flexibleWidth: 1);
            var label = b.GetComponentInChildren<Text>();
            label.rectTransform.anchorMin = new Vector2(0f, 0.3f);
            label.fontStyle = FontStyle.Bold;
            var lamp = Ui.Rect(b.transform, "Lamp");
            lamp.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            lamp.anchorMin = lamp.anchorMax = new Vector2(0.5f, 0f);
            lamp.pivot = new Vector2(0.5f, 0f);
            lamp.sizeDelta = new Vector2(40f, 12f);
            lamp.anchoredPosition = new Vector2(0f, 12f);
            _delegateLamp = lamp.gameObject.AddComponent<Image>();
            _delegateLamp.sprite = UiShapes.Rounded(6); _delegateLamp.type = Image.Type.Sliced; _delegateLamp.raycastTarget = false;
            _commandButtons["delegate"] = b;
        }

        private bool DelegateOn()
        {
            var c = Chosen();
            return c.Count > 0 && c.TrueForAll(a => a.Delegated);
        }

        /// <summary>명령 버튼 색: 펼친 명령 · 위임 켬 · 고른 부대가 모두 그 명령 중이면 밝게.</summary>
        private void RecolorCommands()
        {
            var c = Chosen();
            bool Every(string order) => c.Count > 0 && c.TrueForAll(a => a.Order == order && !a.Delegated);
            foreach (var kv in _commandButtons)
            {
                if (kv.Key == "delegate")
                {
                    // 스위치: 판 색은 그대로, 불과 글자 밝기로 (켬 = 초록 불 · 진한 글자, 끔 = 회색 불 · 흐린 글자)
                    bool lit = DelegateOn();
                    Ui.Recolor(kv.Value, lit ? Palette.CellOn : Palette.Button);
                    if (_delegateLamp != null) _delegateLamp.color = lit ? new Color(0.35f, 0.85f, 0.4f) : new Color(0.55f, 0.55f, 0.55f, 0.6f);
                    kv.Value.GetComponentInChildren<Text>().color = lit ? Palette.Text : Palette.TextDim;
                    continue;
                }
                bool on = kv.Key == _cmd
                    || (kv.Key == "advance" && Every(CrowdOrders.Advance))
                    || (kv.Key == "hold" && Every(CrowdOrders.Hold))
                    || (kv.Key == "retreat" && Every(CrowdOrders.Retreat))
                    || (kv.Key.StartsWith("siege_") && c.Count > 0 && c.TrueForAll(a => a.SiegeTask == kv.Key.Substring(6) && !a.Delegated));
                Ui.Recolor(kv.Value, on ? Palette.ButtonActive : Palette.Button);
            }
        }

        private void OpenCommand(string cmd)
        {
            EndPick(false);
            _cmd = _cmd == cmd ? null : cmd; // 다시 누르면 접기
            RecolorCommands();
            BuildDetail();
        }

        /// <summary>③ 세부 줄: 고르는 중이면 안내 + [취소], 펼친 명령이면 선택지, 아니면 고른 부대 정보.</summary>
        private void BuildDetail()
        {
            if (_detailRow == null) return;
            Ui.Clear(_detailRow);
            _formationButtons.Clear();
            _skillButtons.Clear();
            _infoText = null;
            var one = _selected >= 0 ? _battle.Armies[_selected] : null;
            if (_pickMode != null)
            {
                string hint = _pickMode == "attack" ? "ui.sample2.pickAttack" : _pickMode == "queue" ? "ui.sample2.queueHint"
                    : _pickMode == "path" ? "ui.sample2.pathHint" : _pickMode == "march" ? "ui.sample2.marchHint" : "ui.sample2.moveHint";
                if (Aiming) { BuildAimRow(); return; }
                // 안내 = 전장 맨 아래(아래 판 바로 위) 띠, 붉은 굵은 글 · 깜빡임 (2026-11-27 사용자). 아래 줄은 버튼만 크게:
                // [✕ 취소] = 보조 (빠져나가기), 예약 이동이면 오른쪽에 [예약 끝 (n곳)] = 검정 주 버튼 (확정)
                ShowPickBand(T(hint));
                var cancel = Ui.SecondaryButton(_detailRow, "✕ " + T("ui.sample2.cancel"), CancelPick, RowHeight, 26);
                Ui.Size(cancel, RowHeight, -1, -1, 1);
                if (_pickMode == "queue")
                {
                    var done = Ui.PrimaryButton(_detailRow, T("ui.sample2.queueDoneN", _queued), () => EndPick(), RowHeight, 28);
                    Ui.Size(done, RowHeight, -1, -1, 1);
                    Ui.SetPrimaryEnabled(done, _queued > 0);
                }
                return;
            }
            HidePickBand();
            // 두 번째 선택지도 그 명령과 같은 바탕 아이콘 (2026-11-27 사용자: 어느 명령의 선택지인지 바로 알게)
            string art = CommandIcon(_cmd);
            if (one != null && _cmd == "attack")
            {
                ArtBehind(Detail(T("ui.sample2.attack.pick"), () => BeginPick("attack")), art);
                ArtBehind(Detail(T("ui.sample2.attack.nearest"), () => Order(a => _battle.OrderAttackNearest(a.Id))), art);
                return;
            }
            if (one != null && _cmd == "move")
            {
                ArtBehind(Detail(T("ui.sample2.move.move"), () => BeginPick("move")), art);
                ArtBehind(Detail(T("ui.sample2.queue"), () => BeginPick("queue")), art);
                ArtBehind(Detail(T("ui.sample2.move.path"), () => BeginPick("path")), art);
                ArtBehind(Detail(T("ui.sample2.move.march"), () => BeginPick("march")), art); // 행군 이동 (R-137): 이번 이동만 줄지어 (좁은 길 · 숲)
                return;
            }
            if (one != null && _cmd == "skill")
            {
                bool any = false;
                foreach (var id in CrowdBattle.KnownSkills)
                {
                    if (!one.SkillUses.TryGetValue(id, out var left)) continue;
                    any = true;
                    string sk = id;
                    var b = Detail(T(_battle.SkillDef(id).NameKey) + "\n" + T("ui.sample2.uses", left), () => UseSkill(sk), 20);
                    var bt = b.GetComponentInChildren<Text>(); // 스킬이 많으면 (최대 9) 칸이 좁아져 글자를 줄인다
                    bt.resizeTextForBestFit = true; bt.resizeTextMinSize = 12; bt.resizeTextMaxSize = bt.fontSize;
                    ArtBehind(b, art);
                    _skillButtons[id] = b;
                }
                if (!any) Ui.Label(_detailRow, T("ui.sample2.noSkill"), 22, TextAnchor.MiddleCenter, Palette.TextDim);
                RefreshSkills();
                return;
            }
            if (one != null && _cmd == "formation")
            {
                _battle.Rules.RecommendedFormation.TryGetValue(one.Troop.BaseId, out var rec);
                // 진형 아이콘 11개 (R-141, 이름 없이 모양) — 병종 추천 진형엔 ★
                foreach (var id in CrowdFormations.All)
                {
                    string f = id;
                    var b = Detail("", () => { foreach (var a in Chosen()) _battle.SetFormation(a.Id, f); RecolorFormations(); }, 20);
                    FormationIcon.Add(b.transform, id, new Color(0.85f, 0.18f, 0.16f), 54f, 5f);
                    if (id == rec) Star(b.transform);
                    _formationButtons[id] = b;
                }
                RecolorFormations();
                return;
            }
            _infoText = Ui.Label(_detailRow, "", 22, TextAnchor.MiddleCenter, Palette.Text);
            Ui.Size(_infoText, flexibleWidth: 1);
            RefreshInfo();
        }

        /// <summary>추천 표시 ★ (버튼 오른쪽 위).</summary>
        private static void Star(Transform button)
        {
            var star = Ui.Label(button, "★", 18, TextAnchor.UpperRight, new Color(0.95f, 0.72f, 0.15f));
            star.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var r = star.rectTransform;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(2f, 2f); r.offsetMax = new Vector2(-4f, -2f);
            star.raycastTarget = false;
        }

        private Button Detail(string text, System.Action act, int font = 24)
        {
            var b = Ui.Button(_detailRow, text, act, RowHeight, Palette.Button, font);
            Ui.Size(b, flexibleWidth: 1);
            return b;
        }

        private void RecolorFormations()
        {
            string f = CurrentFormation();
            foreach (var kv in _formationButtons) Ui.Recolor(kv.Value, kv.Key == f ? Palette.ButtonActive : Palette.Button);
        }

        private void RefreshSkills()
        {
            if (_selected < 0) return;
            var a = _battle.Armies[_selected];
            foreach (var kv in _skillButtons)
            {
                Ui.SetEnabled(kv.Value, _battle.CanUseSkill(a.Id, kv.Key));
                a.SkillUses.TryGetValue(kv.Key, out var left);
                kv.Value.GetComponentInChildren<Text>().text = T(_battle.SkillDef(kv.Key).NameKey) + "\n" + T("ui.sample2.uses", left);
            }
        }

        /// <summary>③ 정보: 부대 하나 = 병종 · 병사 · 사기 · 명령 (위임이면 자동), 전체 = 부대 수 · 병사 · 위임 수.</summary>
        private void RefreshInfo()
        {
            if (_infoText == null) return;
            if (_selected >= 0)
            {
                var a = _battle.Armies[_selected];
                string order = a.Delegated ? T("ui.sample2.auto") : T("ui.sample2.order." + a.Order);
                _infoText.text = T("ui.sample2.info", T("troop." + a.Troop.Id), a.AliveCount, a.StartCount, MoraleText(a), order);
                return;
            }
            int n = 0, soldiers = 0, auto = 0;
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
            {
                if (!_battle.Standing(a)) continue;
                n++; soldiers += a.AliveCount;
                if (a.Delegated) auto++;
            }
            _infoText.text = T("ui.sample2.allInfo", n, soldiers, auto);
        }

        /// <summary>고른 부대들에게 명령 (위임은 꺼진다 — 직접 명령이 우선).</summary>
        private void Order(System.Action<CrowdArmy> act)
        {
            EndPick(false);
            foreach (var a in Chosen()) { _battle.SetDelegated(a.Id, false); act(a); }
            _cmd = null;
            RecolorCommands();
            BuildDetail();
        }

        /// <summary>위임 켜기 · 끄기: 하나라도 꺼져 있으면 모두 켬, 다 켜져 있으면 모두 끔.</summary>
        private void ToggleDelegate()
        {
            var c = Chosen();
            bool on = !c.TrueForAll(a => a.Delegated);
            foreach (var a in c) _battle.SetDelegated(a.Id, on);
            RecolorCommands();
            RefreshInfo();
        }

        private void UseSkill(string skill)
        {
            if (_selected < 0) return;
            if (CrowdBattle.IsAreaSkill(skill)) { BeginAim(skill); return; } // 화살비 · 화계 · 낙석: 과녁 맞추기
            string why = _battle.SkillRefusal(_selected, skill);
            if (!_battle.UseSkill(_selected, skill))
                Toast.Show(T(why == CrowdBattle.Fighting ? "ui.sample2.aidFighting" : why == CrowdBattle.NoFallen ? "ui.sample2.aidNoFallen" : "ui.sample2.cantSkill"), bad: true);
            else if (skill == CrowdBattle.Insight || skill == CrowdBattle.FirstAid)
            {
                int n = _battle.SkillEvents[_battle.SkillEvents.Count - 1].Count;
                Toast.Show(skill == CrowdBattle.FirstAid ? T("ui.sample2.aidDone", n) : n > 0 ? T("ui.sample2.insightFound", n) : T("ui.sample2.insightNone"));
            }
            RefreshSkills();
        }

        // ---- 범위 스킬 조준 (2026-12-30 시안 7): 과녁을 끌어 옮기고 [쓰기]로 쓴다 ----

        private const string AimPrefix = "skill:";
        /// <summary>손가락이 과녁을 끄는 중인지 지도를 끄는 중인지 (끌기 시작할 때 정함).</summary>
        private enum AimDrag { None, Target, Map }
        private AimDrag _aimDrag;
        /// <summary>과녁 자리 · 처음 자리 ([처음 자리]).</summary>
        private Vec _aimPoint, _aimStart;
        private Text _aimText;
        private Button _aimUse;

        private bool Aiming => _pickMode != null && _pickMode.StartsWith(AimPrefix);
        private string AimSkill => _pickMode.Substring(AimPrefix.Length);

        private void BeginAim(string skill)
        {
            _aimStart = _aimPoint = AimStart(_battle.Armies[_selected], skill);
            _aimDrag = AimDrag.None;
            BeginPick(AimPrefix + skill);
            // 과녁이 화면 밖이면 부대와 과녁 사이로 카메라를 옮긴다 (전체 보기는 이미 다 보임)
            if (_field.Rig.Overview) return;
            var target = _field.ToWorld(_aimPoint);
            var v = _field.Rig.Camera.WorldToViewportPoint(target);
            if (v.x < 0.1f || v.x > 0.9f || v.y < 0.2f || v.y > 0.9f)
                _field.Rig.LookAt(Vector3.Lerp(_field.ToWorld(_battle.Armies[_selected].Centroid()), target, 0.6f));
        }

        /// <summary>처음 과녁: 가장 가까운 보이는 적 부대. 멀면 그쪽 사거리 끝, 거기 못 쓰는 땅이면 (화계 · 낙석) 쓸 수 있는 가장 가까운 칸.</summary>
        private Vec AimStart(CrowdArmy a, string skill)
        {
            int foe = _battle.NearestEnemyArmy(a.Id);
            var me = a.Centroid();
            var want = foe >= 0 ? _battle.Armies[foe].Centroid() : me + a.Facing * Fix.FromInt(6);
            string why = _battle.SkillRefusal(a.Id, skill, want);
            if (why == CrowdBattle.TooFar)
            {
                want = me + (want - me).Normalized() * (_battle.AreaRange(skill) * Fix.FromRatio(98, 100));
                why = _battle.SkillRefusal(a.Id, skill, want);
            }
            if (why != CrowdBattle.NoFireHere && why != CrowdBattle.NoRockHere) return want;
            var t = _battle.Terrain;
            Fix reach = _battle.AreaRange(skill), reach2 = reach * reach, bestD = Fix.Zero;
            Vec? best = null;
            for (int r = 0; r < t.Map.Height; r++)
                for (int c = 0; c < t.Map.Width; c++)
                {
                    var p = t.CellCenter(c, r);
                    var d = Vec.DistanceSquared(p, want);
                    if (best.HasValue && d >= bestD || Vec.DistanceSquared(p, me) > reach2 || _battle.SkillRefusal(a.Id, skill, p) != null) continue;
                    best = p; bestD = d;
                }
            return best ?? want;
        }

        /// <summary>조준 중 아래 줄: [✕ 취소] [처음 자리] [쓰기], 전장 아래 띠에 안에 든 적 수.</summary>
        private void BuildAimRow()
        {
            ShowPickBand("");
            _pickBand.GetComponent<PickBlink>().enabled = false; // 숫자를 읽어야 하므로 깜빡이지 않음
            _pickBand.offsetMax = new Vector2(_pickBand.offsetMax.x, _pickBand.offsetMin.y + 108f);
            _aimText = _pickBand.GetComponentInChildren<Text>();
            _aimText.rectTransform.offsetMin = new Vector2(16f, 40f);
            var hint = Ui.Label(_pickBand, T("ui.sample2.skillHint"), 22, TextAnchor.MiddleCenter, Palette.TextDim);
            hint.raycastTarget = false;
            Ui.Fill(hint.rectTransform).offsetMin = new Vector2(16f, 8f);
            hint.rectTransform.offsetMax = new Vector2(-16f, -66f);
            Ui.Size(Ui.SecondaryButton(_detailRow, "✕ " + T("ui.sample2.cancel"), CancelPick, RowHeight, 26), RowHeight, -1, -1, 1);
            Ui.Size(Ui.SecondaryButton(_detailRow, T("ui.sample2.aim.reset"), () => _aimPoint = _aimStart, RowHeight, 26), RowHeight, -1, -1, 1);
            _aimUse = Ui.PrimaryButton(_detailRow, T("ui.sample2.aim.use"), FireAim, RowHeight, 28);
            Ui.Size(_aimUse, RowHeight, -1, -1, 1);
            RefreshAim();
        }

        /// <summary>매 프레임: 과녁 그림 · 안내 글 · [쓰기] 켜고 끄기 (병사가 움직이면 숫자도 바뀜).</summary>
        private void RefreshAim()
        {
            if (!Aiming || _selected < 0 || _battle.IsOver)
            {
                _field.Aim = null;
                if (Aiming) EndPick();
                return;
            }
            string skill = AimSkill, why = _battle.SkillRefusal(_selected, skill, _aimPoint);
            var aim = _field.Aim ?? new SkillAim();
            aim.Army = _selected; aim.Skill = skill; aim.Point = _aimPoint; aim.Ok = why == null;
            _field.Aim = aim;
            if (_aimText == null || _aimUse == null) return;
            string name = T(_battle.SkillDef(skill).NameKey), text;
            if (why == null)
            {
                _field.CountInAim(out int foes, out int mine);
                text = foes > 0 ? T("ui.sample2.aim.count", name, foes) : T("ui.sample2.aim.none", name);
                if (mine > 0) text += T("ui.sample2.aim.mine", mine); // 화살비 · 불 · 돌은 우리 편도 맞는다
            }
            else text = T(why == CrowdBattle.TooFar ? "ui.sample2.outOfRange" : why == CrowdBattle.NoFireHere ? "ui.sample2.cantFireHere"
                : why == CrowdBattle.NoRockHere ? "ui.sample2.cantRockHere" : "ui.sample2.cantSkill");
            if (_aimText.text != text) _aimText.text = text;
            _aimText.color = why == null ? Palette.Text : Palette.Seal;
            if (_aimUse.interactable != (why == null)) Ui.SetPrimaryEnabled(_aimUse, why == null);
        }

        private void FireAim()
        {
            if (!Aiming || _selected < 0) return;
            if (!_battle.UseSkill(_selected, AimSkill, _aimPoint)) { Toast.Show(T("ui.sample2.cantSkill"), bad: true); return; }
            EndPick();
        }

        /// <summary>과녁을 옮긴다 (전장 안으로).</summary>
        private void MoveAim(Vec p) =>
            _aimPoint = new Vec(Fix.Clamp(p.X, Fix.Zero, _battle.Rules.FieldWidth), Fix.Clamp(p.Y, Fix.Zero, _battle.Rules.FieldDepth));

        /// <summary>조준 중 끌기: 과녁 가까이에서 시작하면 과녁을 (손가락이 가리지 않게 움직인 만큼만), 다른 데서 시작하면 지도를.</summary>
        private void DragAim(Vector2 a, Vector2 b)
        {
            if (!_field.ScreenToGround(a, out var from) || !_field.ScreenToGround(b, out var to)) return;
            if (_aimDrag == AimDrag.None)
            {
                var center = _field.Rig.Camera.WorldToScreenPoint(_field.ToWorld(_aimPoint));
                float reach = (float)_battle.AreaRadius(AimSkill).ToDisplayDouble() + 1f;
                bool near = (from - _field.ToWorld(_aimPoint)).magnitude <= reach || ((Vector2)center - a).magnitude <= Screen.width * 0.09f; // 멀리서 보면 과녁이 손가락보다 작음
                _aimDrag = near ? AimDrag.Target : AimDrag.Map;
            }
            if (_aimDrag == AimDrag.Map) _field.Rig.Pan(a, b);
            else MoveAim(_aimPoint + (ToField(to) - ToField(from)));
        }

        /// <summary>예약 이동으로 이번에 찍은 곳 수 ([예약 끝 (n곳)]).</summary>
        private int _queued;
        private RectTransform _pickBand;

        /// <summary>고르는 중 안내 띠: 전장 맨 아래 가운데 (한지 바탕 · 붉은 굵은 글 · 깜빡임).</summary>
        private void ShowPickBand(string text)
        {
            HidePickBand();
            if (_fieldArea == null) return;
            var band = Ui.Rect(_fieldArea, "PickHint");
            band.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            band.anchorMin = new Vector2(0f, 0f); band.anchorMax = new Vector2(1f, 0f);
            band.pivot = new Vector2(0.5f, 0f);
            band.offsetMin = new Vector2(24f, 14f); band.offsetMax = new Vector2(-24f, 14f + 76f);
            var bg = Ui.Background(band, new Color(Palette.Card.r, Palette.Card.g, Palette.Card.b, 0.94f));
            bg.sprite = UiShapes.Rounded(18); bg.type = Image.Type.Sliced; bg.raycastTarget = false;
            var ring = Ui.Fill(Ui.Rect(band, "Ring"));
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(18, 3); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
            ri.color = new Color(Palette.Seal.r, Palette.Seal.g, Palette.Seal.b, 0.8f);
            var t = Ui.Label(band, text, 28, TextAnchor.MiddleCenter, Palette.Seal);
            t.fontStyle = FontStyle.Bold; t.raycastTarget = false;
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 18; t.resizeTextMaxSize = 28;
            Ui.Fill(t.rectTransform).offsetMin = new Vector2(16f, 0f);
            t.rectTransform.offsetMax = new Vector2(-16f, 0f);
            band.gameObject.AddComponent<CanvasGroup>();
            band.gameObject.AddComponent<PickBlink>();
            _pickBand = band;
        }

        private void HidePickBand()
        {
            if (_pickBand != null) Object.Destroy(_pickBand.gameObject);
            _pickBand = null;
        }

        /// <summary>[✕ 취소]: 고르기를 그만둔다. 예약 이동이면 이번에 찍은 예약도 지운다 (지금 가는 곳은 그대로).</summary>
        private void CancelPick()
        {
            if (_pickMode == "queue" && _queued > 0)
                foreach (var a in Chosen()) _battle.ClearWaypoints(a.Id); // 명령 기록에 남김 (R-166)
            EndPick();
        }

        private void BeginPick(string mode)
        {
            _pickMode = mode;
            _queued = 0;
            _trail.Clear();
            _field.Trail.Clear();
            BuildDetail();
        }

        private void EndPick(bool rebuild = true)
        {
            _pickMode = null;
            _queued = 0;
            HidePickBand();
            _trail.Clear();
            _field?.Trail.Clear();
            if (rebuild) BuildDetail();
        }

        private string CorpsName(CrowdArmy a) => (a.IsCommander ? "★" : "") + GeneralLabel(a) + " " + T("troop." + a.Troop.Id)
            + (a.Delegated ? " · " + T("ui.sample2.auto") : "") + (a.Marching ? " · " + T("ui.sample2.marching") : "") + "\n" + MoraleText(a);

        /// <summary>
        /// 장수 이름 (좌군 · 우군 대신, 2026-11-27 사용자). 시험 전투 장수는 성향 이름(맹장 · 지장 · 책사)뿐이라 같은 편에 같은 이름이 여럿이면 뒤에 번호.
        /// </summary>
        private string GeneralLabel(CrowdArmy a)
        {
            if (NameOf != null) { var n = NameOf(a); if (!string.IsNullOrEmpty(n)) return n; }
            string name = T("ui.crowd.general." + a.GeneralInfo.Preset);
            int same = 0, mine = 0;
            foreach (var o in _battle.Armies)
            {
                if (o.Team != a.Team || o.GeneralInfo.Preset != a.GeneralInfo.Preset) continue;
                same++;
                if (o.Id == a.Id) mine = same;
            }
            return same > 1 ? name + " " + mine : name;
        }

        /// <summary>부대 자리 이름: 좌군 · 중군 · 우군, 3×3 칸이면 "앞 좌" 등 (R-131).</summary>
        private string PlaceName(CrowdArmy a)
        {
            int k = a.Place.IndexOf('_');
            if (k < 0) return T("ui.sample2.place." + a.Place);
            return TestBattleTabView.CellName(Ctx, a.Place.Substring(0, k), a.Place.Substring(k + 1));
        }

        /// <summary>사기 (R-128): 숫자, 흔들림 · 포위 · 무너짐 표시.</summary>
        private string MoraleText(CrowdArmy a)
        {
            if (a.Routed) return Ui.Colored(T("ui.sample2.routed"), Palette.Bad);
            if (a.GeneralEscaping && a.General.Alive) return Ui.Colored(T("ui.crowd.generalEscaping"), Palette.Bad); // 장수 혼자 빠지는 중 (부대는 남음)
            if (!a.General.Alive) return Ui.Colored(NoGeneralText(a), Palette.Bad);
            string m = T("ui.sample2.morale", System.Math.Max(0, (int)a.Morale.FloorToLong()));
            if (a.GeneralPulledBack) m += " " + T("ui.crowd.generalCommanding");
            if (a.Encircled) m += " " + T("ui.sample2.encircled");
            else if (a.Wavering) m += " " + T("ui.sample2.wavering");
            return a.Wavering || a.Encircled ? Ui.Colored(m, Palette.Bad) : m;
        }

        private void FormationRow(RectTransform parent, string label, string current, System.Action<string> pick)
        {
            var row = Ui.Row(parent, "Formation " + label, 68, 6);
            Ui.Size(Ui.Label(row, label, 24), width: 150);
            foreach (var id in CrowdFormations.All)
            {
                string f = id;
                var b = Ui.Button(row, T("ui.sample2.f." + id), () => pick(f), 68, id == current ? Palette.ButtonActive : Palette.Button, 24);
                Ui.Size(b, flexibleWidth: 1);
                _formationButtons[id] = b;
            }
        }

        /// <summary>명령을 받을 우리 부대들 (고른 것, 전체면 장수가 살아 있는 모두).</summary>
        private List<CrowdArmy> Chosen()
        {
            var list = new List<CrowdArmy>();
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
                if (a.Leading && (_selected == AllCorps || _selected == a.Id)) list.Add(a);
            return list;
        }

        private string CurrentFormation()
        {
            var c = Chosen();
            return c.Count > 0 ? c[0].Formation : _setup.AllyFormation;
        }

        private void Select(int id)
        {
            bool changed = id != _selected;
            _selected = id;
            _field.SelectedArmy = id == AllCorps ? -1 : id;
            _field.SelectAll = id == AllCorps;
            // [전체]를 고르면 부대 칸도 모두 옅은 고름 색 (전체에 든 부대가 보이게)
            foreach (var kv in _corpsButtons)
                Ui.Recolor(kv.Value, kv.Key == id ? Palette.ButtonActive : id == AllCorps ? Palette.CellOn : Palette.Button);
            if (_corpsButtons.TryGetValue(AllCorps, out var allB))
            {
                bool on = id == AllCorps;
                allB.GetComponentInChildren<Text>().color = on ? Ui.OnAccent : Palette.Text;
                if (_allIcon != null) _allIcon.color = on ? Ui.OnAccent : Palette.Text;
            }
            if (changed || _commandRow == null || _commandRow.childCount == 0)
            {
                _pickMode = null;
                _trail.Clear();
                _field.Trail.Clear();
                if (id == AllCorps) _cmd = null; // 전체는 펼칠 명령이 없다
                BuildCommands();
            }
        }

        /// <summary>전장을 누름: 우리 부대 → 고르기, 적 부대 → 공격, 땅 → 이동 (전체면 부대 사이를 지키며 같이).</summary>
        private void OnFieldTap(Vector2 screen)
        {
            if (!Started || _battle.IsOver || IsReplay) return;
            if (!_field.ScreenToGround(screen, out var world)) return;
            CommandAt(ToField(world));
        }

        private static Vec ToField(Vector3 world) => new Vec(Fix.FromDecimal((decimal)world.x), Fix.FromDecimal((decimal)world.z));

        /// <summary>전장 한 곳을 누른 것과 같다 (화면 누름 · 캡처 투어).</summary>
        private void CommandAt(Vec point)
        {
            var hit = ArmyAt(point);
            if (hit != null && hit.Team == CrowdBattle.Ally && _pickMode == null)
            {
                if (hit.Leading) Select(hit.Id); // 우리 부대를 누르면 고르기
                return;
            }
            if (_pickMode == "path") return; // 길은 끌어서 그린다
            if (Aiming) { MoveAim(point); return; } // 누른 곳으로 과녁을 옮김 (쓰기는 [쓰기])
            var chosen = Chosen();
            if (chosen.Count == 0) return;
            if (_pickMode == "attack" && (hit == null || hit.Team == CrowdBattle.Ally)) { Toast.Show(T("ui.sample2.pickAttack")); return; }
            if (hit != null && hit.Team != CrowdBattle.Ally) { int t = hit.Id; Order(a => _battle.OrderAttack(a.Id, t)); return; }
            bool queue = _pickMode == "queue";
            bool march = _pickMode == "march";
            foreach (var a in chosen) _battle.SetDelegated(a.Id, false);
            if (chosen.Count == 1) _battle.OrderMove(chosen[0].Id, point, queue, march);
            else
            {
                // 전체 이동: 총대장 부대(없으면 첫 부대)를 그 자리로, 나머지는 지금 떨어진 만큼 그대로
                var lead = chosen[0];
                foreach (var a in chosen) if (a.IsCommander) lead = a;
                var from = lead.Center;
                foreach (var a in chosen) _battle.OrderMove(a.Id, point + (a.Center - from), queue, march);
            }
            if (!queue) { _pickMode = null; _cmd = null; }
            else _queued++;
            RecolorCommands();
            BuildDetail();
        }

        // ---- 경로 그리기 (R-132, 기존 전투 경로를 옮김) ----

        /// <summary>전장 끌기: 길 그리는 중이면 손가락 자취를 모으고 (지도는 그대로), 아니면 지도 이동.</summary>
        private void OnFieldDrag(Vector2 a, Vector2 b)
        {
            if (Aiming) { DragAim(a, b); return; }
            if (_pickMode != "path") { _field.Rig.Pan(a, b); return; }
            if (_trail.Count == 0 && _field.ScreenToGround(a, out var w0)) AddTrail(ToField(w0));
            if (_field.ScreenToGround(b, out var w)) AddTrail(ToField(w));
        }

        private void AddTrail(Vec p)
        {
            if (_trail.Count > 0 && (p - _trail[_trail.Count - 1]).LengthSquared < Fix.FromRatio(1, 4)) return; // 0.5칸보다 가까우면 건너뜀
            _trail.Add(p);
            _field.Trail.Add(_field.ToWorld(p));
        }

        /// <summary>
        /// 길 그리기를 마침: 자취를 길이대로 고르게 MaxPathPoints 점으로 나눠 그 길로 (손을 떼면 바로).
        /// 끝이 적 부대 위면 마지막 점 대신 도착 뒤 그 부대를 공격.
        /// </summary>
        private void OnFieldDragEnd()
        {
            _aimDrag = AimDrag.None;
            if (_pickMode != "path") return;
            if (_trail.Count < 2 || _selected < 0) { _trail.Clear(); _field.Trail.Clear(); return; }
            var end = ArmyAt(_trail[_trail.Count - 1]);
            int then = end != null && end.Team != CrowdBattle.Ally ? end.Id : -1;
            var points = Resample(_trail, CrowdBattle.MaxPathPoints);
            if (then >= 0 && points.Count > 1) points.RemoveAt(points.Count - 1);
            int sel = _selected;
            Order(a => _battle.OrderPath(sel, points, then));
        }

        /// <summary>자취를 길이대로 고르게 k점으로 (첫 점 = 처음에서 1/k만큼 간 곳, 끝 점 = 자취 끝).</summary>
        private static List<Vec> Resample(List<Vec> trail, int k)
        {
            var cum = new List<Fix> { Fix.Zero };
            for (int i = 1; i < trail.Count; i++) cum.Add(cum[i - 1] + (trail[i] - trail[i - 1]).Length);
            var total = cum[cum.Count - 1];
            var pts = new List<Vec>();
            if (total < Fix.OneValue) { pts.Add(trail[trail.Count - 1]); return pts; }
            int j = 0;
            for (int s = 1; s <= k; s++)
            {
                var want = total * Fix.FromInt(s) / Fix.FromInt(k);
                while (j < cum.Count - 1 && cum[j] < want) j++;
                if (pts.Count == 0 || !pts[pts.Count - 1].Equals(trail[j])) pts.Add(trail[j]);
            }
            return pts;
        }

        /// <summary>
        /// 그 자리를 덮는 부대: 부대 앞 방향 기준 직사각형 (대열 반 폭 · 반 깊이 + 여유) 안, 가장 가까운 것.
        /// (2026-11-21 캡처: 둥근 판정이면 넓은 일자 대열 바로 앞 땅을 눌러도 그 부대를 고름)
        /// </summary>
        private CrowdArmy ArmyAt(Vec p)
        {
            CrowdArmy best = null;
            Fix bestD = Fix.Zero;
            Fix pad = Fix.FromRatio(8, 10), padBack = Fix.FromInt(2); // 뒤쪽은 장수까지
            foreach (var a in _battle.Armies)
            {
                if (!_battle.Standing(a) || _battle.HiddenFrom(a, CrowdBattle.Ally)) continue; // 매복 중인 적은 못 누름 (R-165)
                var d = p - a.Centroid();
                Fix lx = d.Dot(a.Right), ly = d.Dot(a.Facing);
                if (lx < -(a.HalfWidth + pad) || lx > a.HalfWidth + pad || ly > a.HalfDepth + pad || ly < -(a.HalfDepth + padBack)) continue;
                Fix dist = d.LengthSquared;
                if (best == null || dist < bestD) { best = a; bestD = dist; }
            }
            return best;
        }

        /// <summary>시작 전 설정을 바꾸면 새 전투로 다시 (같은 화면 안).</summary>
        private void Restart()
        {
            _field?.Destroy();
            _setup.Seed = (ulong)Ctx.NewSeed();
            _battle = NewBattle(CrowdRules.Load(Ctx.Data));
            _field = new CrowdField3D(_battle) {
                LookFor = a => a.Team == CrowdBattle.Ally ? DevLooks.Resolve(Ctx, a.Troop.Id) : SoldierLook.Resolve(Ctx, a.Troop.Id, null, null).WithTeamColors("enemy"), // 적 = 기본 차림 + 적 기본 색 (진홍 · 검은 테)
                GeneralLookFor = GeneralLook,
            };
            _hud?.Destroy();
            _hud = new CrowdHud(_battle, _field, _fieldArea, TagName);
            _pickMode = null;
            _cmd = null;
            _accumulator = 0f;
            _running = false;
            _selected = AllCorps;
            BuildPanel();
            UpdateTexts();
        }

        private void NextSpeed() { _speed = (_speed + 1) % Speeds.Length; UpdateTexts(); }

        /// <summary>전체 보기 켜고 끄기 (카메라는 BattleCameraRig.SetOverview).</summary>
        private void ToggleOverview()
        {
            if (_field == null) return;
            _field.Rig.SetOverview(!_field.Rig.Overview);
            UpdateTexts();
        }

        /// <summary>레이아웃 없는 자리에 70 동그라미 단추를 앵커로 고정.</summary>
        private static void Pin(RectTransform rt, Vector2 anchor, Vector2 pos)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(anchor.x == 0f ? 0f : 0.5f, 0.5f);
            rt.sizeDelta = new Vector2(70f, 70f);
            rt.anchoredPosition = pos;
        }

        /// <summary>위 줄 동그란 아이콘 단추 (테 + 누름 효과).</summary>
        private static Button RoundButton(RectTransform parent, Color color, System.Action onClick)
        {
            var rt = Ui.Rect(parent, "Round");
            Ui.Size(rt, 70, 70).flexibleWidth = 0;
            var img = Ui.Background(rt, color);
            img.sprite = UiShapes.Circle;
            var ring = Ui.Rect(rt, "Ring");
            Ui.Fill(ring);
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(35, 3); ri.type = Image.Type.Sliced; ri.fillCenter = false;
            ri.color = Palette.Line; ri.raycastTarget = false;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onClick(); });
            UiKit.AddPress(rt.gameObject);
            return b;
        }

        /// <summary>일시정지: 멈춘 채로 명령을 줄 수 있다 (R-132).</summary>
        private void TogglePause() { _paused = !_paused; UpdateTexts(); }

        private void UpdateTexts()
        {
            if (_commandRow != null && _siegeShown != _battle.SiegeActive) BuildCommands(); // 성문이 부서지면 야전 명령 줄로 (R-145)
            // 왼쪽: 우리 것만 (적 정보는 모른다 — 2026-12-03 사용자 "몰라야 긴장감")
            var ag = _battle.Commander(CrowdBattle.Ally).General;
            _status.text = T("ui.sample2.allyCount", _battle.AliveCount(CrowdBattle.Ally)) + "\n" + Ui.Colored(T("ui.sample2.allyGeneral", ag.Hp, ag.MaxHp), Palette.TextDim);
            // 가운데: 남은 시간 (깃발전 = 깃발 시간, 그 밖 = 전투 시간), 아래 한 줄 = 결과 · 일시정지 · 깃발 점령 %
            double limit = (_battle.FlagPos.HasValue ? _battle.Rules.FlagMaxSeconds : _battle.Rules.MaxSeconds).ToDisplayDouble();
            int left = Mathf.Max(0, Mathf.CeilToInt((float)(limit - _battle.Tick * _battle.Rules.TickSeconds.ToDisplayDouble())));
            _timer.text = (left / 60) + ":" + (left % 60).ToString("00");
            _timer.color = left <= 30 && !_battle.IsOver ? Palette.Bad : Palette.Text;
            string sub = "";
            if (_battle.IsOver)
                sub = T(_battle.Winner == CrowdBattle.Ally ? "ui.sample2.win" : _battle.Winner == CrowdBattle.Enemy ? "ui.sample2.lose" : "ui.sample2.draw") + " · " + T("ui.sample2.end." + _battle.EndReason);
            else if (_paused) sub = Ui.Colored(T("ui.sample2.paused"), Palette.Bad);
            else if (_battle.FlagPos.HasValue)
            {
                string flag = T("ui.sample2.flagShort", Mathf.FloorToInt((float)_battle.FlagProgress.ToDisplayDouble()));
                sub = _battle.FlagDefender == CrowdBattle.Ally ? Ui.Colored(flag, Palette.Bad) : flag;
            }
            _timerSub.text = sub;
            foreach (var kv in _corpsButtons)
            {
                if (kv.Key < 0) continue;
                var a = _battle.Armies[kv.Key];
                kv.Value.GetComponentInChildren<Text>().text = CorpsName(a);
                if (!_battle.Standing(a) || a.Routed) Ui.Recolor(kv.Value, Palette.ButtonDisabled); // 무너지거나 쓰러진 부대는 회색
                if (_moraleFills.TryGetValue(kv.Key, out var fill)) Ui.SetGauge(fill, (float)(a.Morale / _battle.Rules.MoraleStart).ToDisplayDouble());
            }
            _speedButton.GetComponentInChildren<Text>().text = "×" + Speeds[_speed];
            // 일시정지 = ❚❚, 멈춘 동안 = 초록 ▶
            _pauseBars.gameObject.SetActive(!_paused);
            _pauseGlyph.gameObject.SetActive(_paused);
            ((Image)_pauseButton.targetGraphic).color = _paused ? Palette.ButtonActive : Palette.Card;
            bool view = _field != null && _field.Rig.Overview;
            if (_viewButton != null) ((Image)_viewButton.targetGraphic).color = view ? Palette.ButtonActive : Palette.Card;
            if (_viewIcon != null) foreach (var vi in _viewIcon) vi.color = view ? Ui.OnAccent : Palette.Text; // 켜진(진한) 바탕 위에서도 보이게
            RefreshInfo();
            if (_cmd == "skill") RefreshSkills();
            if (_commandButtons.Count > 0) RecolorCommands();
        }

        public override void Tick(float deltaTime)
        {
            if (_battle == null) return;
            if (StartOverview && _field != null) { StartOverview = false; _field.Rig.SetOverview(true); UpdateTexts(); } // 관찰자 시점
            if (AutoFinish && !_finished)
            {
                // [자동으로 끝내기]: 모두 위임하고 끝까지 → 바로 결과
                foreach (var a in _battle.TeamArmies(CrowdBattle.Ally)) if (_battle.Standing(a) && !a.Delegated) _battle.SetDelegated(a.Id, true);
                for (int i = 0; i < 40000 && !_battle.IsOver; i++) _battle.Step();
                Send(Game.Online.FlagActions.Take);
                return;
            }
            bool stepping = _running && !_paused && !_battle.IsOver;
            if (stepping && Suspend != null)
            {
                _suspendTimer += deltaTime;
                if (_suspendTimer >= SuspendEverySeconds) { _suspendTimer = 0f; SuspendNow(); }
            }
            if (stepping)
            {
                // 한 프레임에 계산은 시간 한도까지만 (2026-12-06 폰 영상: ×4에서 한 프레임에 8틱을 몰아 돌려 0.27초마다 한 번 그려짐 = 뚝뚝 끊김).
                // 한도를 넘으면 남은 시간은 버린다 — 느린 폰은 ×4가 조금 느리게 가지만 화면은 매 프레임 부드럽게
                _accumulator += Mathf.Min(deltaTime, 0.1f) * Speeds[_speed];
                int steps = 0;
                _stepClock.Restart();
                while (_accumulator >= _tickSeconds && !_battle.IsOver && (steps == 0 || _stepClock.Elapsed.TotalMilliseconds < StepBudgetMs))
                {
                    if (IsReplay) _nextCommand = Playback.IssueDue(_battle, _nextCommand);
                    _battle.Step();
                    _accumulator -= _tickSeconds;
                    steps++;
                }
                if (_accumulator >= _tickSeconds) _accumulator = _tickSeconds * 0.99f; // 못 따라간 몫은 버림 (다음 프레임에 몰리지 않게)
                if (steps > 0) UpdateTexts();
            }
            if (_battle.IsOver && Started && _result == null) ShowResult();
            _fieldArea.GetWorldCorners(_corners);
            _field.SetViewport(new Rect(_corners[0].x, _corners[0].y, _corners[2].x - _corners[0].x, _corners[2].y - _corners[0].y));
            RefreshAim();
            _field.Draw(stepping ? Mathf.Clamp01(_accumulator / _tickSeconds) : 1f, _paused ? 0f : deltaTime); // 멈추면 흙먼지 · 흔들림도 멈춤
            _hud.Tick(deltaTime);
        }

        /// <summary>끝 창 (R-132, [다시] 버튼 대신): 결과 · [같은 설정으로 다시] · [돌아가기].</summary>
        private void ShowResult()
        {
            UpdateTexts();
            _result = Ui.Rect(_fieldArea, "Result");
            _result.anchorMin = _result.anchorMax = new Vector2(0.5f, 0.5f);
            _result.pivot = new Vector2(0.5f, 0.5f);
            _result.sizeDelta = new Vector2(640f, 340f);
            Ui.Background(_result, Palette.PromptBack);
            Ui.Column(_result, 14, 24);
            string title = T(_battle.Winner == CrowdBattle.Ally ? "ui.sample2.win" : _battle.Winner == CrowdBattle.Enemy ? "ui.sample2.lose" : "ui.sample2.draw");
            Ui.Label(_result, title, 44, TextAnchor.MiddleCenter, _battle.Winner == CrowdBattle.Ally ? Palette.Good : Palette.Bad);
            Ui.Label(_result, T("ui.sample2.end." + _battle.EndReason) + " · " + T("ui.sample2.resultCount", _battle.AliveCount(CrowdBattle.Ally), _battle.AliveCount(CrowdBattle.Enemy)),
                24, TextAnchor.MiddleCenter, Palette.PromptText);
            if (IsReplay)
            {
                Ui.Button(_result, T("ui.sample2.result.back"), () => App.Show(new ReplayListScreen(T("ui.replay.ended"))), 84, Palette.ButtonActive, 28);
                return;
            }
            if (Territory && !FlagChoice)
            {
                // 이야기 전투 (R-170): 결과 반영 · 결과 화면으로
                Ui.Button(_result, T("ui.crowdSortie.toResult"), () => Send(null), 84, Palette.ButtonActive, 28);
                return;
            }
            if (Territory)
            {
                // 깃발전 (R-163): 이기면 뺏기 · 없애기를 고르고, 지면 그대로 보냄
                if (_battle.Winner == CrowdBattle.Ally)
                {
                    Ui.Label(_result, T("ui.flagBattle.choose"), 22, TextAnchor.MiddleCenter, Palette.PromptText);
                    var row = Ui.Row(_result, "FlagAction", 84, 12);
                    Ui.Size(Ui.PrimaryButton(row, T("ui.flagBattle.take"), () => Send(Game.Online.FlagActions.Take), 84, 28), 84, -1, -1, 1);
                    Ui.Size(Ui.SecondaryButton(row, T("ui.flagBattle.remove"), () => Send(Game.Online.FlagActions.Remove), 84, 28), 84, -1, -1, 1);
                }
                else Ui.Button(_result, T("ui.flagBattle.send"), () => Send(Game.Online.FlagActions.Take), 84, Palette.ButtonActive, 28);
                return;
            }
            Ui.Button(_result, T("ui.sample2.result.again"), Again, 84, Palette.ButtonActive, 28);
            Ui.Button(_result, T(_returnTab == "test" ? "ui.sample2.result.backTest" : "ui.sample2.result.back"), () => App.ShowMain(_returnTab), 76, Palette.Button, 26);
        }

        /// <summary>
        /// 안드로이드 뒤로 키 = [닫기]: 기본값 (바로 메인으로)이면 출진 전투가 물러나기 확인 없이 닫혀, 곡식은 이미 썼는데 결과는 반영되지 않고 이어하기 기록만 남았다 (2026-12-06 검토 7-21).
        /// </summary>
        public override bool OnBack()
        {
            if (_battle == null) return false;
            CloseOrWithdraw();
            return true;
        }

        /// <summary>[닫기]: 시험이면 돌아가기, 영지 깃발전이면 물러나기 (묻고, 모두 후퇴 → 끝까지).</summary>
        private void CloseOrWithdraw()
        {
            if (IsReplay) { App.Show(new ReplayListScreen(null)); return; }
            if (!Territory) { App.ShowMain(_returnTab); return; }
            if (_battle.IsOver) { ShowResult(); return; }
            Ui.ConfirmDanger(Root, T("ui.flagBattle.withdraw"), T("ui.flagBattle.withdrawAsk"), T("ui.flagBattle.withdraw"), () =>
            {
                foreach (var a in _battle.TeamArmies(CrowdBattle.Ally)) if (_battle.Standing(a)) { _battle.SetDelegated(a.Id, false); _battle.OrderRetreat(a.Id); }
                for (int i = 0; i < 20000 && !_battle.IsOver; i++) _battle.Step();
                UpdateTexts();
            }, (T("ui.common.cancel"), null));
        }

        /// <summary>이어하기 기록을 지금 남김 (같은 틱이면 건너뜀).</summary>
        private void SuspendNow()
        {
            if (Suspend == null || _battle.IsOver || _finished || _battle.Tick == _suspendedTick) return;
            _suspendedTick = _battle.Tick;
            Suspend(_battle);
        }

        /// <summary>앱이 뒤로 가면 멈추고 이어하기 기록을 남긴다.</summary>
        public override void OnAppPause(bool paused)
        {
            if (!paused || Suspend == null || _finished || _battle == null || _battle.IsOver) return;
            _paused = true;
            UpdateTexts();
            SuspendNow();
        }

        /// <summary>출진 전투 결과 보내기 (한 번만).</summary>
        private void Send(string flagAction)
        {
            if (_finished) return;
            _finished = true;
            Finish?.Invoke(_battle, flagAction);
        }

        /// <summary>같은 설정 · 새 시드로 다시 (바로 시작).</summary>
        private void Again()
        {
            _setup.Seed = 0;
            App.Show(new SampleBattle2Screen(_setup, true, _returnTab));
        }

        public override void Close()
        {
            _hud?.Destroy();
            _field?.Destroy();
            App.SetBackdrop(true);
        }

        // ---- 캡처 투어 ----

        /// <summary>캡처 투어: 틱을 직접 돌린다 (화면 시간과 무관하게 같은 장면).</summary>
        /// <summary>캡처 투어: 전체 보기 켜고 끄기.</summary>
        public void OverviewForTour(bool on) { if (_field == null) return; _field.Rig.SetOverview(on); UpdateTexts(); }

        public void StepForTour(int ticks)
        {
            bool first = _battle.Tick == 0;
            _running = false; // 화면 시간으로는 돌지 않게 (캡처가 정한 틱만)
            for (int i = 0; i < ticks && !_battle.IsOver; i++) _battle.Step();
            if (first) BuildPanel();
            UpdateTexts();
        }

        /// <summary>캡처 투어: 맞붙은 곳(가장 최근에 친 병사들 가운데)으로 카메라.</summary>
        public void FocusFightForTour(float distance)
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (var s in _battle.Soldiers)
                if (s.Alive && s.LastAttackTick >= _battle.Tick - 10) { sum += _field.ToWorld(s.Pos); n++; }
            _field.Rig.LookAt(n > 0 ? sum / n : new Vector3(30f, 0f, 30f));
            _field.Rig.SetDistance(distance);
        }

        /// <summary>캡처 투어: 그 편 병사들 가운데로 카메라.</summary>
        public void FocusArmyForTour(int team, float distance)
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (var s in _battle.Soldiers)
                if (s.Alive && s.Team == team && !s.IsGeneral) { sum += _field.ToWorld(s.Pos); n++; }
            if (n > 0) _field.Rig.LookAt(sum / n);
            _field.Rig.SetDistance(distance);
        }

        /// <summary>캡처 투어: 그 자리 우리 부대 장수 가까이로 카메라.</summary>
        public void FocusPlaceGeneralForTour(string place, float distance)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
                if (a.Place == place) { _field.Rig.LookAt(_field.ToWorld(a.General.Pos)); _field.Rig.SetDistance(distance); }
        }

        /// <summary>캡처 투어: 그 자리 우리 부대 장수 체력을 pct%로 (물러나 지휘 장면).</summary>
        public void WoundGeneralForTour(string place, int pct)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
                if (a.Place == place && a.General.Alive) a.General.Hp = System.Math.Max(1, a.General.MaxHp * pct / 100);
        }

        /// <summary>캡처 투어: 그 자리 우리 부대 진형 바꾸기 (진형 버튼과 같음).</summary>
        public void FormationForTour(string place, string formation)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
                if (a.Place == place) _battle.SetFormation(a.Id, formation);
            RecolorFormations();
        }

        /// <summary>캡처 투어: 우리 총대장(말 탄 장수) 가까이로 카메라.</summary>
        public void FocusGeneralForTour(float distance)
        {
            var g = _battle.Commander(CrowdBattle.Ally).General;
            _field.Rig.LookAt(_field.ToWorld(g.Pos));
            _field.Rig.SetDistance(distance);
        }

        /// <summary>캡처 투어: 누군가 친 적이 있음 (맞붙음).</summary>
        public bool FightingForTour
        {
            get { foreach (var s in _battle.Soldiers) if (s.LastAttackTick >= 0) return true; return false; }
        }

        /// <summary>캡처 투어: 우리 부대를 고르고 명령 줄의 명령을 펼친다 (attack · move · skill · formation, null = 정보).</summary>
        public void OpenCommandForTour(string place, string cmd)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally)) if (a.Place == place) Select(a.Id);
            if (cmd != null) OpenCommand(cmd);
        }

        /// <summary>캡처 투어: 명령 줄 버튼 누르기 (advance · hold · retreat · delegate), place null = 전체.</summary>
        public void PressForTour(string place, string cmd)
        {
            if (place == null) Select(AllCorps);
            else foreach (var a in _battle.TeamArmies(CrowdBattle.Ally)) if (a.Place == place) Select(a.Id);
            if (cmd == "delegate") ToggleDelegate();
            else if (cmd == "advance") Order(a => _battle.OrderAdvance(a.Id));
            else if (cmd == "hold") Order(a => _battle.OrderHold(a.Id));
            else if (cmd == "retreat") Order(a => _battle.OrderRetreat(a.Id));
            else if (cmd == "nearest") Order(a => _battle.OrderAttackNearest(a.Id));
        }

        /// <summary>캡처 투어: 길 그리기 (점들을 끌어 그린 것처럼, 놓기 전 = 그리는 중 모습).</summary>
        public void DrawPathForTour(string place, float[] xy, bool release)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally)) if (a.Place == place) Select(a.Id);
            OpenCommand("move");
            BeginPick("path");
            for (int i = 0; i + 1 < xy.Length; i += 2)
            {
                // 점 사이를 촘촘히 (손가락 자취처럼)
                var p = new Vec(Fix.FromDecimal((decimal)xy[i]), Fix.FromDecimal((decimal)xy[i + 1]));
                if (_trail.Count > 0)
                {
                    var from = _trail[_trail.Count - 1];
                    for (int k = 1; k <= 8; k++) AddTrail(from + (p - from) * Fix.FromRatio(k, 8));
                }
                else AddTrail(p);
            }
            if (release) OnFieldDragEnd();
        }

        public void ReleasePathForTour() => OnFieldDragEnd();

        public void PauseForTour(bool paused) { _paused = paused; UpdateTexts(); }

        /// <summary>캡처 투어: 그 자리 부대를 고르고 고르기(move · path · attack …)를 시작 — 안내 띠 · [✕ 취소] 확인.</summary>
        public void PickForTour(string place, string mode)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally)) if (a.Place == place) Select(a.Id);
            OpenCommand(mode == "attack" ? "attack" : "move");
            BeginPick(mode);
        }

        public void QueueForTour(string place, float[] xy)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally)) if (a.Place == place) Select(a.Id);
            BeginPick("queue");
            for (int i = 0; i + 1 < xy.Length; i += 2) CommandAt(new Vec(Fix.FromDecimal((decimal)xy[i]), Fix.FromDecimal((decimal)xy[i + 1])));
        }

        /// <summary>캡처 투어: 스킬 쓰기 (화면 조작과 같은 규칙 길).</summary>
        /// <summary>
        /// 캡처 투어 (R-152 머리 위 상태 표시): 부대마다 상태를 걸어 둠 — 우리 부대 차례로 사기 충만 · 공격 강화 · 방어 강화,
        /// 적 부대 차례로 혼란 · 사기 저하 + 이탈(패닉) · 강행군.
        /// </summary>
        public void MarksForTour()
        {
            int until = _battle.Tick + 2000;
            var allies = new System.Collections.Generic.List<CrowdArmy>(_battle.TeamArmies(CrowdBattle.Ally));
            var enemies = new System.Collections.Generic.List<CrowdArmy>(_battle.TeamArmies(CrowdBattle.Enemy));
            if (allies.Count > 0) allies[0].InspiredUntil = until;
            if (allies.Count > 1) allies[1].AttackBuffUntil = until;
            if (allies.Count > 2) allies[2].FortifyUntil = until;
            if (enemies.Count > 0) enemies[0].ConfusedUntil = until;
            if (enemies.Count > 1)
            {
                enemies[1].Morale = Fix.FromInt(45);
                int n = 0;
                foreach (var s in enemies[1].Soldiers) if (!s.IsGeneral && s.Alive && n++ < 6) s.Deserting = true;
            }
            if (enemies.Count > 2) enemies[2].MarchUntil = until;
        }

        /// <summary>캡처 투어: 그 편의 index번째 부대 가운데로 카메라 (패닉은 이탈자 쪽).</summary>
        public void FocusArmyIndexForTour(int team, int index, float distance, bool deserters = false)
        {
            var list = new System.Collections.Generic.List<CrowdArmy>(_battle.TeamArmies(team));
            if (index >= list.Count) return;
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (var s in list[index].Soldiers)
                if (s.Alive && !s.IsGeneral && (!deserters || s.Deserting)) { sum += _field.ToWorld(s.Pos); n++; }
            if (n > 0) _field.Rig.LookAt(sum / n);
            _field.Rig.SetDistance(distance);
        }

        public bool SkillForTour(string place, string skill, float x = -1f, float y = -1f)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
                if (a.Place == place)
                    return x < 0 ? _battle.UseSkill(a.Id, skill) : _battle.UseSkill(a.Id, skill, new Vec(Fix.FromDecimal((decimal)x), Fix.FromDecimal((decimal)y)));
            return false;
        }

        /// <summary>캡처 투어: 그 부대의 범위 스킬을 조준하는 중으로 (dx · dy = 처음 과녁에서 옮긴 칸 수).</summary>
        public void AimForTour(string place, string skill, float dx = 0f, float dy = 0f)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
            {
                if (place != null ? a.Place != place : !a.SkillUses.ContainsKey(skill)) continue;
                Select(a.Id);
                OpenCommand("skill");
                BeginAim(skill);
                MoveAim(_aimPoint + new Vec(Fix.FromDecimal((decimal)dx), Fix.FromDecimal((decimal)dy)));
                return;
            }
        }

        public void FireAimForTour() => FireAim();

        /// <summary>캡처 투어: 그 부대가 가장 가까운 적에게 화살비를 쓸 수 있나.</summary>
        public bool CanRainForTour(string place)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
            {
                int foe = a.Place == place ? _battle.NearestEnemyArmy(a.Id) : -1;
                if (foe >= 0 && _battle.CanUseSkill(a.Id, CrowdBattle.ArrowRain, _battle.Armies[foe].Centroid())) return true;
            }
            return false;
        }

        /// <summary>캡처 투어: 전장 한 곳으로 카메라.</summary>
        /// <summary>캡처 투어: 진지 깃발로 카메라 (깃발전).</summary>
        public void FocusFlagForTour(float distance)
        {
            if (!_battle.FlagPos.HasValue) return;
            var p = _battle.FlagPos.Value;
            FocusPointForTour((float)p.X.ToDisplayDouble(), (float)p.Y.ToDisplayDouble(), distance);
        }

        /// <summary>캡처 투어: 우리 부대 모두 위임 (깃발전 AI가 깃발로).</summary>
        public void DelegateAllForTour() { foreach (var a in _battle.TeamArmies(CrowdBattle.Ally)) _battle.SetDelegated(a.Id, true); RecolorCommands(); }

        /// <summary>캡처 투어: 우리 부대가 쓸 수 있는 곳 중 적에 가장 가까운 곳에 화계 · 낙석. 쓴 지점 (없으면 null).</summary>
        public Vector2? AreaSkillForTour(string skill)
        {
            var t = _battle.Terrain;
            if (t == null) return null;
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
            {
                if (!a.SkillUses.ContainsKey(skill)) continue;
                int foe = _battle.NearestEnemyArmy(a.Id);
                var c = foe >= 0 ? _battle.Armies[foe].Centroid() : a.Centroid();
                Vec best = c; Fix bd = Fix.FromInt(9999); bool found = false;
                for (int r = 0; r < t.Map.Height; r++)
                    for (int col = 0; col < t.Map.Width; col++)
                    {
                        var p = t.CellCenter(col, r);
                        var d = (p - c).Length;
                        if (d >= bd || !_battle.CanUseSkill(a.Id, skill, p)) continue;
                        bd = d; best = p; found = true;
                    }
                if (found && _battle.UseSkill(a.Id, skill, best)) { UpdateTexts(); return new Vector2((float)best.X.ToDisplayDouble(), (float)best.Y.ToDisplayDouble()); }
            }
            return null;
        }

        /// <summary>캡처 투어: 깃발에 가장 가까운 우리 부대 (앞선 부대) 로 카메라.</summary>
        public void FocusFrontForTour(float distance)
        {
            if (!_battle.FlagPos.HasValue) return;
            var flag = _battle.FlagPos.Value;
            CrowdArmy front = null; Fix fd = Fix.FromInt(99999);
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
            {
                if (!_battle.Standing(a)) continue;
                var d = (a.Centroid() - flag).Length;
                if (d < fd) { fd = d; front = a; }
            }
            if (front == null) { FocusFlagForTour(distance); return; }
            var p = front.Centroid();
            FocusPointForTour((float)p.X.ToDisplayDouble(), (float)p.Y.ToDisplayDouble(), distance);
        }

        /// <summary>캡처 투어: 끝까지 돌리고 결과 창.</summary>
        public void RunToEndForTour() { for (int i = 0; i < 20000 && !_battle.IsOver; i++) _battle.Step(); UpdateTexts(); }

        public void FocusPointForTour(float x, float y, float distance)
        {
            _field.Rig.LookAt(_field.ToWorld(new Vec(Fix.FromDecimal((decimal)x), Fix.FromDecimal((decimal)y))));
            _field.Rig.SetDistance(distance);
        }

        /// <summary>캡처 투어: 그 우리 부대의 가까운 적 부대 가운데 (화살비 지점).</summary>
        public Vector2 EnemyNearForTour(string place)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
                if (a.Place == place)
                {
                    int t = _battle.NearestEnemyArmy(a.Id);
                    if (t >= 0) { var c = _battle.Armies[t].Centroid(); return new Vector2((float)c.X.ToDisplayDouble(), (float)c.Y.ToDisplayDouble()); }
                }
            return Vector2.zero;
        }

        /// <summary>캡처 투어: 그 자리 우리 부대에 공성 명령 (R-145) — 고른 부대로 만들어 명령 줄도 그 부대 것으로.</summary>
        public void SiegeForTour(string place, string task)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
                if (a.Place == place) { _battle.OrderSiege(a.Id, task); SelectForTour(place); }
            BuildCommands();
        }

        /// <summary>캡처 투어: 첫 사다리 가운데 (발과 꼭대기 사이)로 카메라. 사다리가 없으면 그대로.</summary>
        public void FocusLadderForTour(float distance)
        {
            if (_battle.Ladders.Count == 0) return;
            var l = _battle.Ladders[0];
            _field.Rig.LookAt((_field.ToWorld(l.Foot) + _field.ToWorld(l.Top)) / 2f);
            _field.Rig.SetDistance(distance);
        }

        public bool BreachedForTour => _battle.BreachTick >= 0;

        /// <summary>캡처 투어: 성문을 누가 쳤음.</summary>
        public bool GateHitForTour { get { foreach (var g in _battle.Gates) if (g.LastHitTick >= 0) return true; return false; } }

        /// <summary>캡처 투어: 가장 최근에 맞은 성문(없으면 첫 성문)으로 카메라.</summary>
        public void FocusGateForTour(float distance)
        {
            Game.Battle.Model.Crowd.CrowdGate best = null;
            foreach (var g in _battle.Gates) if (best == null || g.LastHitTick > best.LastHitTick) best = g;
            if (best == null) return;
            _field.Rig.LookAt(_field.ToWorld(best.Center));
            _field.Rig.SetDistance(distance);
        }

        /// <summary>캡처 투어: 성문이 (하나라도) 열림.</summary>
        public bool GateOpenForTour { get { foreach (var g in _battle.Gates) if (g.Open) return true; return false; } }

        /// <summary>캡처 투어: 적 총대장 부대가 무너짐.</summary>
        public bool EnemyRoutedForTour => _battle.Commander(CrowdBattle.Enemy).Routed;

        /// <summary>캡처 투어: 이번 틱에 부딪침이 있음.</summary>
        public bool ImpactForTour => _battle.ImpactsThisTick > 0;

        /// <summary>캡처 투어: 끝났음.</summary>
        public bool OverForTour => _battle.IsOver;

        /// <summary>캡처 투어: 우리 부대 고르기 · 명령 (화면 조작과 같은 길).</summary>
        /// <summary>캡처 투어: [전체] 고르기.</summary>
        public void SelectAllForTour() => Select(AllCorps);

        public void SelectForTour(string place)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally)) if (a.Place == place) Select(a.Id);
        }

        public void AttackForTour(string place, string enemyPlace)
        {
            CrowdArmy me = null, foe = null;
            foreach (var a in _battle.Armies)
            {
                if (a.Team == CrowdBattle.Ally && a.Place == place) me = a;
                if (a.Team == CrowdBattle.Enemy && a.Place == enemyPlace) foe = a;
            }
            if (me != null && foe != null) _battle.OrderAttack(me.Id, foe.Id);
        }

        /// <summary>캡처 투어: [전체]를 고르고 그 땅을 누름.</summary>
        public void SelectAllAndTapForTour(float x, float y)
        {
            Select(AllCorps);
            CommandAt(new Vec(Fix.FromDecimal((decimal)x), Fix.FromDecimal((decimal)y)));
        }

        public void MoveForTour(string place, float x, float y, bool march = false)
        {
            foreach (var a in _battle.TeamArmies(CrowdBattle.Ally))
                if (a.Place == place) _battle.OrderMove(a.Id, new Vec(Fix.FromDecimal((decimal)x), Fix.FromDecimal((decimal)y)), march: march);
        }
    }
}
