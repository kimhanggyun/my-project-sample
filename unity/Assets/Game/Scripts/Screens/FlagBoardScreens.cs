using System.Collections.Generic;
using Game.Battle.Model.Crowd;
using Game.Battle.Model.Geometry;
using Game.Foundation.Math;
using Game.Online;
using Game.Territory;
using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 깃발전 전장 맵 (R-168): 분류 [야전 · 성새전 · 수상전] (시험 탭과 같은 나눔) + 미리보기 카드 가로 줄. 꽂기 판 · 깃발 카드가 같이 쓴다.
    /// </summary>
    internal static class FlagMaps
    {
        private static string _cat;

        public static string Name(GameContext ctx, string mapId) => TestBattleTabView.MapName(ctx, mapId);

        /// <summary>미리보기 그림 (위 = 수비 · 깃발 쪽).</summary>
        public static RawImage Thumb(GameContext ctx, Transform parent, string mapId, float w, float h)
        {
            var pic = Ui.Rect(parent, "Preview");
            Ui.Size(pic, h, w).flexibleWidth = 0;
            var raw = pic.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            try { raw.texture = Game.Unity.Battle3D.FieldTexture.Preview(Game.Data.Defs.MapDef.Load(ctx.Data, mapId)); }
            catch (System.Exception) { raw.color = new Color(0.45f, 0.58f, 0.3f); }
            return raw;
        }

        /// <summary>맵 고르기: 분류 소분류 + 고른 분류의 맵 카드. 누르면 onPick (판을 다시 그리는 건 부르는 쪽).</summary>
        public static void Picker(GameContext ctx, Transform parent, string selected, System.Action<string> onPick)
        {
            var fd = ctx.Territory?.Flags;
            var maps = fd?.Maps ?? new List<string> { "crowd_plain" };
            string cat = _cat ?? TestBattleTabView.CategoryOf(selected);
            var cats = new List<(string, string)>();
            foreach (var c in TestBattleTabView.MapCategories) cats.Add((c, ctx.T("situation." + c)));
            Ui.MinorTabs(parent, cats, cat, id => { _cat = id; onPick(selected); });
            var shown = new List<string>();
            foreach (var m in maps) if (TestBattleTabView.CategoryOf(m) == cat) shown.Add(m);
            if (shown.Count == 0) { Ui.EmptyNote(parent, ctx.T("ui.test.noMaps", ctx.T("situation." + cat)), 150); return; }
            var row = Ui.HScrollRow(parent, "Maps", 168, 10, 4);
            foreach (var m in shown)
            {
                string id = m;
                var b = Ui.Button(row, Name(ctx, id), () => { Sfx.Play("click", 0.5f); onPick(id); }, 160, selected == id ? Palette.ButtonActive : Palette.Button, 20);
                Ui.Size(b, 160, 140);
                var label = b.GetComponentInChildren<Text>();
                label.alignment = TextAnchor.LowerCenter;
                var lr = label.rectTransform;
                lr.anchorMin = Vector2.zero; lr.anchorMax = new Vector2(1f, 0f); lr.pivot = new Vector2(0.5f, 0f);
                lr.offsetMin = new Vector2(4f, 4f); lr.offsetMax = new Vector2(-4f, 34f);
                var pic = Thumb(ctx, b.transform, id, 66, 110);
                var pr = pic.rectTransform;
                pic.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                pr.anchorMin = pr.anchorMax = new Vector2(0.5f, 1f);
                pr.pivot = new Vector2(0.5f, 1f);
                pr.anchoredPosition = new Vector2(0f, -6f);
                pr.sizeDelta = new Vector2(66f, 110f);
            }
        }
    }


    /// <summary>
    /// 수비진형 (R-167 · R-187 · R-188, 2026-12-06 사용자 묶음 — 예전 "수비판"): 내 깃발의 수비를 미리 짠다 (주인은 오프라인 — AI가 이대로 싸움).
    /// 큰 전장 맵 한 장 (위 = 깃발 쪽) 위에 수비 3×3 칸 (실제 시작 자리, 칸은 그대로) · 함정 · 매복 지점. 칩 = 장수 n/9 · 함정 n/max · 매복 지점 n/max.
    /// [장수 자리]: 칸을 누르면 부대 판 (공용) — 자세 위임 · 수비 · 요격, 매복 끔 · 1 · 2 · 3, [자리 옮기기].
    /// [함정]: 구덩이 · 마름쇠 · 매복 지점 (우리 쪽 절반의 숲 · 풀, 놓은 차례로 번호) — 맵을 누르면 놓고 다시 누르면 뺌.
    /// [맵 바꾸기] (R-187): mapChangeHours마다 한 번, 공짜, 함정 · 매복 지점이 지워짐. [저장] = 서버에 (판 + 1).
    /// </summary>
    public sealed class FlagBoardScreen : GameScreen
    {
        public const string Point = "point";
        private readonly TerritoryOwner _flag;
        private readonly DefenseBoard _board;
        private FieldBox _field;
        /// <summary>고른 도구 (구덩이 · 마름쇠 · 매복 지점), null = 없음 (칸 누르기). 2026-12-06 사용자 "함정 세그먼트 필요 없을 듯": [장수 자리]/[함정] 탭 대신 도구를 늘 보이고, 고른 도구를 다시 누르면 풀림.</summary>
        private static string _tool;
        /// <summary>옮기는 중인 장수 (다음에 누른 칸으로), 다시 그린 뒤 열어 둘 부대 판.</summary>
        private static string _moving, _sheetFor;

        public FlagBoardScreen(TerritoryOwner flag, DefenseBoard draft = null)
        {
            _flag = flag;
            var src = draft ?? flag?.Defense?.Board;
            _board = new DefenseBoard();
            if (src != null)
            {
                foreach (var p in src.Places)
                {
                    // 매복은 매복 지점으로만 (R-188): 지점이 없는 예전 매복은 끔
                    bool amb = p.Ambush && p.AmbushPoint > 0;
                    _board.Places.Add(new CrowdBoardPlace { GeneralId = p.GeneralId, Row = p.Row, Col = p.Col, Stance = p.Stance, Ambush = amb, AmbushPoint = amb ? p.AmbushPoint : 0 });
                }
                foreach (var t in src.Traps) _board.Traps.Add(new BoardTrap { Kind = t.Kind, X = t.X, Y = t.Y });
                if (src.AmbushPoints != null) foreach (var t in src.AmbushPoints) _board.AmbushPoints.Add(new BoardPoint { X = t.X, Y = t.Y });
                _board.Commander = src.Commander;
            }
            if (draft == null) { _moving = null; _sheetFor = null; }
        }

        private CrowdBoardPlace PlaceOf(string gid)
        {
            var p = _board.Places.Find(x => x.GeneralId == gid);
            if (p != null) return p;
            // 처음: 앞줄 가운데부터 빈 칸
            var used = new HashSet<int>();
            foreach (var q in _board.Places) used.Add(q.Row * 3 + q.Col);
            int[] order = { 1, 0, 2, 4, 3, 5, 7, 6, 8 };
            int cell = 1;
            foreach (int c in order) if (!used.Contains(c)) { cell = c; break; }
            p = new CrowdBoardPlace { GeneralId = gid, Row = cell / 3, Col = cell % 3, Stance = CrowdStances.Guard };
            _board.Places.Add(p);
            return p;
        }

        public override void Build()
        {
            var ctx = Ctx;
            var fd = ctx.Territory?.Flags;
            string map = Game.Flow.CrowdSorties.MapOf(fd, _flag);
            var (_, body, footer, titleRight) = Ui.TitledPage(Root, T("ui.defBoard.title"), () => App.ShowMain("territory"), 120);
            var ids = Game.Flow.TerritoryFlags.GeneralsOf(_flag);
            _board.Places.RemoveAll(p => !ids.Contains(p.GeneralId));
            foreach (var id in ids) PlaceOf(id);
            int maxTraps = fd?.BoardTrapsMax ?? 4, maxPoints = fd?.BoardAmbushMax ?? 3;
            // 지점이 없어진 매복 정리
            foreach (var p in _board.Places) if (p.AmbushPoint > _board.AmbushPoints.Count) { p.AmbushPoint = 0; p.Ambush = false; }

            // 칩 줄: 장수 n/9 · 함정 n/max · 매복 지점 n/max
            var chips = Ui.Row(body, "Chips", 48, 10);
            chips.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            chips.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            FlagViews.Chip(chips, T("ui.defBoard.chipGenerals", ids.Count), FlagViews.MineGreen, 44, 21);
            FlagViews.Chip(chips, T("ui.defBoard.chipTraps", _board.Traps.Count, maxTraps), FlagViews.ChipGray, 44, 21);
            FlagViews.Chip(chips, T("ui.defBoard.chipPoints", _board.AmbushPoints.Count, maxPoints), FlagViews.ChipGray, 44, 21);

            // 도구 줄 (늘 보임): 구덩이 · 마름쇠 · 매복 지점 — 고르면 지도를 눌러 놓기, 다시 누르면 풀림
            {
                var tools = Ui.Row(body, "Tools", 76, 10);
                foreach (var k in new[] { CrowdTrapKinds.Pit, CrowdTrapKinds.Slow, Point }) ToolPill(tools, k);
                string text = _moving != null ? Ui.Colored(T("ui.defBoard.moveNow", Ctx.GeneralName(_moving)), Palette.Good)
                    : _tool != null ? T("ui.defBoard.toolDesc." + _tool) : T("ui.defBoard.cellHint");
                var hint = Ui.Label(body, text, 22, TextAnchor.MiddleLeft, Palette.TextDim);
                Ui.Size(hint, 36);
            }

            // 큰 전장 맵 (위 = 깃발 쪽)
            var field = FlagField.Of(ctx, map, FlagField.DefenderSpecs(ctx, _board.Places));
            float w = Mathf.Min(GameApp.ReferenceWidth - 72f, 760f); // 2026-12-06 사용자 "맵이 너무 커": 폭 760 (높이 약 1,270), 가운데
            var holder = Ui.Rect(body, "MapHolder");
            _field = FieldBox.Make(holder, field, w);
            Ui.Size(holder, _field.Height, -1, -1, 1); // 줄 폭 가득 → 지도는 가운데 (2026-12-06 사용자 "지도는 수평 가운데")
            var lerp = _field.Box.GetComponent<LayoutElement>(); if (lerp != null) lerp.ignoreLayout = true;
            var br = _field.Box; br.anchorMin = br.anchorMax = br.pivot = new Vector2(0.5f, 1f); br.sizeDelta = new Vector2(w, _field.Height); br.anchoredPosition = Vector2.zero;
            DrawBoard(ids, field);
            _field.OnTap(OnMapTap);
            // 위 깃발 · 아래 적 알약, [⇄ 맵 바꾸기]는 타이틀 줄 오른쪽 위 (2026-12-06 사용자)
            MapPill(_field.Box, true, "▲ " + T("ui.defBoard.flagSide"), FlagViews.MineGreen);
            MapPill(_field.Box, false, T("ui.defBoard.enemySide"), FlagViews.EnemyRed);
            MapButton(fd, titleRight);

            // 파견 부대 (누르면 부대 판)
            var gh = Ui.Row(body, "UnitsHead", 44, 10);
            gh.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var ght = Ui.Label(gh, T("ui.terr.unitsOut", ids.Count), 26, TextAnchor.MiddleLeft);
            ght.fontStyle = FontStyle.Bold;
            var row = Ui.HScrollRow(body, "Generals", SortiePrep.CardH + 14f, 14, 4);
            foreach (var gid in ids)
            {
                string id = gid;
                var comp = Game.Flow.TerritoryFlags.CorpsOf(ctx.State, id) ?? new Game.Campaign.Roster.CorpsComposition { GeneralId = id };
                var p = _board.Places.Find(x => x.GeneralId == id);
                var card = SortiePrep.CorpsCard(ctx, row, comp, tag: p == null ? null : StanceTag(p), tagColor: p == null ? default : FlagViews.StanceColor(p.Stance));
                var b = card.gameObject.AddComponent<Button>();
                b.targetGraphic = card.GetComponent<Image>();
                b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); OpenSheet(id); });
            }

            var save = Ui.PrimaryButton(footer, T("ui.defBoard.save"), Save, 96, 30);
            Ui.Size(save, flexibleWidth: 1);
            Ui.SetPrimaryEnabled(save, Ctx.OnlineEnabled);

            if (_sheetFor != null) { string s = _sheetFor; _sheetFor = null; Ui.KeepSheet(); OpenSheet(s); }
        }

        private string StanceTag(CrowdBoardPlace p) => T("ui.defBoard.stance." + p.Stance) + (p.AmbushPoint > 0 ? " · " + T("ui.defBoard.ambushTag", p.AmbushPoint) : "");

        private float _cw, _chh, _cx, _cp;

        /// <summary>
        /// 칸 크기 · 자리: 세로는 실제 시작 자리, 가로는 실제 칸 간격이 지도 밖으로 나가면 지도 안에 들게 줄임 (2026-12-06 사용자 "부대 2개 이상되니 3x3 위치가 이상":
        /// 큰 부대가 들면 칸 간격이 넓어져 왼쪽 · 오른쪽 칸이 지도 밖으로 잘렸음).
        /// </summary>
        private void Layout(FlagField f)
        {
            var (pw, ph) = f.Pitch(CrowdBattle.Enemy);
            float sx = _field.Width / (float)f.W.ToDisplayDouble();
            _chh = Mathf.Clamp((float)ph.ToDisplayDouble() * sx * 0.94f, 76f, 130f);
            _cp = Mathf.Min((float)pw.ToDisplayDouble() * sx, (_field.Width - 12f) / 3f);
            _cw = Mathf.Min(Mathf.Clamp(_cp * 0.94f, 120f, 260f), _cp - 6f);
            float half = _cp + _cw / 2f + 6f;
            _cx = Mathf.Clamp(_field.Pos(f.Cell(CrowdBattle.Enemy, 0, 1)).x, half, _field.Width - half);
        }

        /// <summary>칸 가운데 (판 위 좌표).</summary>
        private Vector2 CellPos(FlagField f, int row, int col) => new Vector2(_cx + _cp * (col - 1), _field.Pos(f.Cell(CrowdBattle.Enemy, row, col)).y);

        /// <summary>수비 총대장 (R-192): 판에서 고른 장수가 이 깃발에 있으면 그 장수, 아니면 첫 장수.</summary>
        private string Chief(List<string> ids) => _board.Commander != null && ids.Contains(_board.Commander) ? _board.Commander : ids.Count > 0 ? ids[0] : null;

        /// <summary>3×3 칸 (실제 시작 자리) · 함정 · 매복 지점 · 칸 → 지점 점선.</summary>
        private void DrawBoard(List<string> ids, FlagField f)
        {
            Layout(f);
            float cw = _cw, chh = _chh;
            string commander = Chief(ids); // 수비 총대장 (R-192: 고른 장수, 없으면 첫 장수)
            // 점선 먼저 (칸 · 지점 아래로)
            foreach (var p in _board.Places)
                if (p.AmbushPoint > 0 && p.AmbushPoint <= _board.AmbushPoints.Count)
                {
                    var pt = _board.AmbushPoints[p.AmbushPoint - 1];
                    _field.Dots(CellPos(f, p.Row, p.Col), _field.Pos(new Vec(pt.X, pt.Y)), new Color(1f, 1f, 1f, 0.9f));
                }
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                {
                    int row = r, col = c;
                    var p = _board.Places.Find(x => x.Row == row && x.Col == col);
                    var cell = _field.At(CellPos(f, row, col), new Vector2(cw, chh), "Cell" + row + col);
                    bool moving = p != null && p.GeneralId == _moving;
                    var bg = Ui.Background(cell, p != null ? new Color(Palette.PictureBack.r, Palette.PictureBack.g, Palette.PictureBack.b, 0.94f) : new Color(1f, 1f, 1f, _tool != null ? 0.10f : 0.22f));
                    bg.sprite = UiShapes.Rounded(14); bg.type = Image.Type.Sliced; bg.raycastTarget = false;
                    var ring = Ui.Fill(Ui.Rect(cell, "Ring")).gameObject.AddComponent<Image>();
                    ring.sprite = UiKit.Ring(14, moving ? 5 : 2); ring.type = Image.Type.Sliced; ring.fillCenter = false; ring.raycastTarget = false;
                    ring.color = moving ? Palette.Good : p != null ? new Color(0.16f, 0.13f, 0.10f, 0.9f) : new Color(1f, 1f, 1f, 0.6f);
                    if (p == null)
                    {
                        if (_moving != null) { var l = Ui.Label(cell, "+", 40, TextAnchor.MiddleCenter, Color.white); l.raycastTarget = false; Ui.Fill(l.rectTransform); }
                        continue;
                    }
                    float pic = Mathf.Min(chh - 16f, cw * 0.42f);
                    var pr = Ui.Rect(cell, "Pic");
                    pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0f, 0.5f); pr.sizeDelta = new Vector2(pic, pic); pr.anchoredPosition = new Vector2(8f, 0f);
                    new Portrait(pr, pic, true).Show(p.GeneralId, Ctx.GeneralName(p.GeneralId), Palette.Ally);
                    var nm = Ui.Label(cell, (p.GeneralId == commander ? "★ " : "") + Ctx.GeneralName(p.GeneralId), 20, TextAnchor.UpperLeft, new Color(0.16f, 0.12f, 0.08f));
                    nm.fontStyle = FontStyle.Bold; nm.raycastTarget = false; nm.horizontalOverflow = HorizontalWrapMode.Overflow;
                    nm.rectTransform.anchorMin = new Vector2(0f, 0.5f); nm.rectTransform.anchorMax = Vector2.one;
                    nm.rectTransform.offsetMin = new Vector2(pic + 14f, 0f); nm.rectTransform.offsetMax = new Vector2(-4f, -6f);
                    // 꼬리표: 자세 (위임 초록 · 수비 회색 · 요격 붉은 갈색) + 매복 n
                    var tags = Ui.Rect(cell, "Tags");
                    tags.anchorMin = new Vector2(0f, 0f); tags.anchorMax = new Vector2(1f, 0.5f);
                    tags.offsetMin = new Vector2(pic + 14f, 6f); tags.offsetMax = new Vector2(-4f, -2f);
                    var th = tags.gameObject.AddComponent<HorizontalLayoutGroup>();
                    th.spacing = 4; th.childAlignment = TextAnchor.MiddleLeft; th.childControlWidth = th.childControlHeight = true; th.childForceExpandWidth = th.childForceExpandHeight = false;
                    FlagViews.Chip(tags, T("ui.defBoard.stance." + p.Stance), FlagViews.StanceColor(p.Stance), 30, 17);
                    if (p.AmbushPoint > 0) FlagViews.Chip(tags, T("ui.defBoard.ambushTag", p.AmbushPoint), new Color(0.20f, 0.30f, 0.18f), 30, 17);
                }
            float ts = 44f;
            foreach (var t in _board.Traps) FlagViews.TrapIcon(_field.At(_field.Pos(new Vec(t.X, t.Y)), new Vector2(ts, ts), "Trap"), t.Kind, ts);
            for (int i = 0; i < _board.AmbushPoints.Count; i++)
            {
                var pt = _board.AmbushPoints[i];
                bool used = _board.Places.Exists(x => x.AmbushPoint == i + 1);
                FlagViews.PointIcon(_field.At(_field.Pos(new Vec(pt.X, pt.Y)), new Vector2(ts + 6f, ts + 6f), "Point"), i + 1, used, ts + 6f);
            }
        }

        /// <summary>맵 한가운데 [맵 바꾸기] (2026-12-06 사용자 "맵 가운데로", 칸 · 함정이 적은 곳) (R-187): 바꾼 지 mapChangeHours 안이면 남은 시간 (누르면 알림).</summary>
        private RectTransform _mapBtn;

        /// <summary>[⇄ 맵 바꾸기]: 타이틀 줄 오른쪽 (타이틀과 같은 줄), 인장 빨강 바탕 · 흰 굵은 글 (2026-12-06 사용자 "색상은 좀 특별하게"). 기다리는 동안은 흐리게.</summary>
        private void MapButton(FlagDefs fd, RectTransform parent)
        {
            long now = Ctx.Clock.UtcNow.ToUnixTimeSeconds();
            long ready = _flag.MapChangedAtUnixSeconds > 0 ? _flag.MapChangedAtUnixSeconds + (fd?.MapChangeSeconds ?? 86400) : 0;
            long left = ready - now;
            string label = left > 0 ? T("ui.defBoard.mapWait", Wait(left)) : "⇄ " + T("ui.defBoard.changeMap");
            var b = Ui.Button(parent, label, () => { if (left > 0) Toast.Show(T("ui.defBoard.mapWaitToast", Wait(left)), bad: true); else PickMap(fd); }, 64, left > 0 ? Palette.ButtonDisabled : Palette.Seal, 24);
            var bt = b.GetComponentInChildren<Text>();
            bt.color = left > 0 ? Palette.TextDim : Color.white;
            bt.fontStyle = FontStyle.Bold;
            var rt = (RectTransform)b.transform;
            _mapBtn = rt;
            Ui.Size(b, 64, bt.preferredWidth + 44f).flexibleWidth = 0;
        }

        private string Wait(long secs) => secs >= 3600 ? T("ui.defBoard.hours", (secs + 3599) / 3600) : T("ui.defBoard.minutes", System.Math.Max(1, (secs + 59) / 60));

        private void PickMap(FlagDefs fd)
        {
            string cur = Game.Flow.CrowdSorties.MapOf(fd, _flag);
            var items = new List<(string, string, bool, System.Action)>();
            foreach (var m in fd?.Maps ?? new List<string>())
            {
                string id = m;
                items.Add((FlagMaps.Name(Ctx, id), id == cur ? "✓" : T("situation." + TestBattleTabView.CategoryOf(id)), id != cur, () =>
                {
                    Ui.Confirm(Root, T("ui.defBoard.changeMap"), T("ui.defBoard.mapAsk", FlagMaps.Name(Ctx, id), (fd?.MapChangeSeconds ?? 86400) / 3600), T("ui.defBoard.changeMap"), () => ChangeMap(id), (T("ui.common.cancel"), () => { }));
                }));
            }
            Ui.PickMenu(Root, _mapBtn != null ? _mapBtn : (RectTransform)_field.Box, 460, items.ToArray()); // [맵 바꾸기] 단추 아래로 (지도 전체 기준이면 위로 열려 화면 밖으로 잘렸음)
        }

        /// <summary>맵 바꾸기 (R-187): 지금 판(장수 자리 · 자세)과 함께 보냄 — 서버가 함정 · 매복 지점 · 매복을 지움.</summary>
        private void ChangeMap(string mapId)
        {
            var end = Loading.Begin();
            Ctx.SetFlagBoard(new FlagBoardRequest { FlagKey = _flag.RegionId, Board = _board, MapId = mapId }, r =>
            {
                end();
                if (r == null) { Toast.Show(T("ui.hire.failed"), bad: true); return; }
                if (!r.Ok) { Toast.Show(T("ui.terr.plant." + r.Reason), bad: true); return; }
                if (r.Flag != null && TerritoryTabView.Owners != null) TerritoryTabView.Owners[r.Flag.RegionId] = r.Flag;
                Toast.Show(T("ui.defBoard.mapChanged", FlagMaps.Name(Ctx, mapId)));
                App.Show(new FlagBoardScreen(r.Flag ?? _flag));
            });
        }

        /// <summary>판 알약: 위 = 오른쪽 위 구석 (깃발 쪽, 맨 뒷줄 칸을 가리지 않게 · 왼쪽 위는 [맵 바꾸기]), 아래 = 가운데 (적이 오는 쪽).</summary>
        private static void MapPill(RectTransform box, bool top, string text, Color color)
        {
            var pill = Ui.Rect(box, top ? "FlagSide" : "EnemySide");
            var l = Ui.Label(pill, text, 18, TextAnchor.MiddleCenter, Color.white);
            l.fontStyle = FontStyle.Bold; l.horizontalOverflow = HorizontalWrapMode.Overflow; l.raycastTarget = false;
            pill.anchorMin = pill.anchorMax = pill.pivot = new Vector2(top ? 1f : 0.5f, top ? 1f : 0f);
            pill.sizeDelta = new Vector2(l.preferredWidth + 28f, 34f);
            pill.anchoredPosition = new Vector2(top ? -10f : 0f, top ? -8f : 8f);
            var b = Ui.Background(pill, new Color(color.r, color.g, color.b, 0.9f)); b.sprite = UiShapes.Rounded(17); b.type = Image.Type.Sliced; b.raycastTarget = false;
            l.transform.SetAsLastSibling(); Ui.Fill(l.rectTransform);
        }

        /// <summary>함정 도구 알약: 그림 + 이름 + 남은 수, 고른 것 = 초록.</summary>
        private void ToolPill(RectTransform parent, string kind)
        {
            bool on = _tool == kind;
            var pill = Ui.Rect(parent, "Tool_" + kind);
            Ui.Size(pill, 76, -1, -1, 1);
            var bg = Ui.Background(pill, on ? Palette.Good : Palette.Button); bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
            var row = Ui.Rect(pill, "Row");
            Ui.Fill(row); row.offsetMin = new Vector2(12f, 0f); row.offsetMax = new Vector2(-10f, 0f);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 10; h.childAlignment = TextAnchor.MiddleCenter; h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            var ic = Ui.Rect(row, "Icon");
            Ui.Size(ic, 44, 44).flexibleWidth = 0;
            if (kind == Point) FlagViews.PointIcon(ic, 1, true, 44f); else FlagViews.TrapIcon(ic, kind, 44f);
            var l = Ui.Label(row, T(kind == Point ? "ui.defBoard.tool.point" : "ui.test.traps." + kind), 24, TextAnchor.MiddleLeft, on ? Ui.OnAccent : Palette.Text);
            l.fontStyle = on ? FontStyle.Bold : FontStyle.Normal; l.raycastTarget = false; l.horizontalOverflow = HorizontalWrapMode.Overflow;
            var b = pill.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); _tool = _tool == kind ? null : kind; _moving = null; Rebuild(); });
        }

        private void Rebuild() => App.Show(new FlagBoardScreen(_flag, _board));

        private void OnMapTap(Vector2 local)
        {
            var f = _field.F;
            var at = _field.FromLocal(local);
            if (_tool == null || _moving != null)
            {
                // 장수 자리: 누른 자리에서 가장 가까운 칸
                int best = -1; float bd = float.MaxValue;
                for (int i = 0; i < 9; i++)
                {
                    float d = Vector2.Distance(CellPos(f, i / 3, i % 3), local);
                    if (d < bd) { bd = d; best = i; }
                }
                if (best < 0 || bd > Mathf.Max(90f, _cp * 0.6f))
                {
                    if (_moving != null) { _moving = null; Rebuild(); return; } // 칸 밖 = 옮기기 그만
                }
                else
                {
                int row = best / 3, col = best % 3;
                var p = _board.Places.Find(x => x.Row == row && x.Col == col);
                if (_moving != null)
                {
                    var me = _board.Places.Find(x => x.GeneralId == _moving);
                    _moving = null;
                    if (me != null && me != p)
                    {
                        if (p != null) { p.Row = me.Row; p.Col = me.Col; } // 장수가 있으면 맞바꿈
                        me.Row = row; me.Col = col;
                    }
                    Sfx.Play("click", 0.5f);
                    Rebuild();
                    return;
                }
                if (p != null) { Sfx.Play("click", 0.5f); OpenSheet(p.GeneralId); return; }
                }
            }
            Fix near = Fix.FromInt(3);
            // 함정 · 매복 지점: 가까운 것을 누르면 빼기
            int pi = _board.AmbushPoints.FindIndex(t => Abs(t.X - at.X) + Abs(t.Y - at.Y) < near);
            if (pi >= 0) { RemovePoint(pi); Rebuild(); return; }
            var tn = _board.Traps.Find(t => Abs(t.X - at.X) + Abs(t.Y - at.Y) < near);
            if (tn != null) { _board.Traps.Remove(tn); Rebuild(); return; }
            if (_tool == null) return;
            var fd = Ctx.Territory?.Flags;
            if (_tool == Point)
            {
                int max = fd?.BoardAmbushMax ?? 3;
                if (_board.AmbushPoints.Count >= max) { Toast.Show(T("ui.defBoard.pointsFull", max), bad: true); return; }
                if (!f.DefenderHalf(at) || !f.Cover(Ctx, at)) { Toast.Show(T("ui.defBoard.pointBad"), bad: true); return; }
                _board.AmbushPoints.Add(new BoardPoint { X = at.X, Y = at.Y });
            }
            else
            {
                int max = fd?.BoardTrapsMax ?? 4;
                if (_board.Traps.Count >= max) { Toast.Show(T("ui.defBoard.trapsFull", max), bad: true); return; }
                _board.Traps.Add(new BoardTrap { Kind = _tool, X = at.X, Y = at.Y });
            }
            Sfx.Play("click", 0.5f);
            Rebuild();
        }

        /// <summary>매복 지점 빼기 (R-188): 그 지점 부대는 끔, 뒤 번호는 하나씩 당김 (1부터 다시).</summary>
        private void RemovePoint(int index)
        {
            _board.AmbushPoints.RemoveAt(index);
            foreach (var p in _board.Places)
            {
                if (p.AmbushPoint == index + 1) { p.AmbushPoint = 0; p.Ambush = false; }
                else if (p.AmbushPoint > index + 1) p.AmbushPoint--;
            }
        }

        private static Fix Abs(Fix f) => f < Fix.Zero ? -f : f;

        /// <summary>부대 판 (공용) + 수비 칸: 자세 (위임 · 수비 · 요격 + 한 줄 설명) · 매복 (끔 · 1 · 2 · 3) · [자리 옮기기].</summary>
        private void OpenSheet(string gid)
        {
            var p = _board.Places.Find(x => x.GeneralId == gid);
            if (p == null) return;
            var ids = Game.Flow.TerritoryFlags.GeneralsOf(_flag);
            var comp = Game.Flow.TerritoryFlags.CorpsOf(Ctx.State, gid) ?? new Game.Campaign.Roster.CorpsComposition { GeneralId = gid };
            void Again() { _sheetFor = gid; Rebuild(); }
            CorpsSheet.Open(Ctx, Root, new CorpsSheetSpec
            {
                Title = T("ui.defBoard.sheetTitle", T("ui.board.spot." + p.Row + p.Col)),
                OnChanged = Again, // 카드에서 부대 바꿈 · 바로 치료 (R-189) → 판 다시 열기
                GeneralId = gid,
                Commander = Chief(ids) == gid,
                OnCommander = () => { _board.Commander = gid; Again(); }, // 수비진형 저장 때 함께 (R-192)
                Height = 760f,
                Side = (T("ui.defBoard.move"), () => { _moving = gid; _tool = null; Rebuild(); }),
                Extra = (card, close) =>
                {
                    FlagViews.Seg(card, T("ui.defBoard.stance"), CrowdStances.All, v => T("ui.defBoard.stance." + v), v => p.Stance == v, v => { p.Stance = v; close(); Again(); });
                    var d = Ui.Label(card, T("ui.defBoard.stanceDesc." + p.Stance), 21, TextAnchor.MiddleLeft, Palette.TextDim);
                    Ui.Size(d, 34);
                    int n = _board.AmbushPoints.Count;
                    FlagViews.Seg(card, T("ui.test.ambush"), new[] { "0", "1", "2", "3" }, v => v == "0" ? T("ui.defBoard.ambushOff") : v, v => p.AmbushPoint.ToString() == v,
                        v =>
                        {
                            int k = int.Parse(v);
                            if (k > 0)
                            {
                                // 지점 하나에 한 부대: 쓰던 부대와 맞바꿈
                                var other = _board.Places.Find(x => x != p && x.AmbushPoint == k);
                                if (other != null) { other.AmbushPoint = p.AmbushPoint; other.Ambush = other.AmbushPoint > 0; }
                            }
                            p.AmbushPoint = k; p.Ambush = k > 0;
                            close(); Again();
                        },
                        v => v == "0" || int.Parse(v) <= n, v => Toast.Show(T("ui.defBoard.ambushNoPoint", v), bad: true));
                },
            }, comp);
        }

        private void Save()
        {
            var end = Loading.Begin();
            Ctx.SetFlagBoard(new FlagBoardRequest { FlagKey = _flag.RegionId, Board = _board }, r =>
            {
                end();
                if (r == null) { Toast.Show(T("ui.hire.failed"), bad: true); return; }
                if (!r.Ok) { Toast.Show(T("ui.terr.plant." + r.Reason), bad: true); return; }
                if (r.Flag != null && TerritoryTabView.Owners != null) TerritoryTabView.Owners[r.Flag.RegionId] = r.Flag;
                TerritoryTabView.Notice = T("ui.defBoard.saved");
                App.ShowMain("territory");
            });
        }
    }
}
