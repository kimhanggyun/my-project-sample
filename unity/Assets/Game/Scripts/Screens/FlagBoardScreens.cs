using System.Collections.Generic;
using Game.Battle.Model.Crowd;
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
    /// 수비판 (R-167, 2026-11-28 사용자): 내 깃발의 수비를 미리 짠다 — 주인은 오프라인이고 AI가 이대로 싸운다.
    /// 위 = 전장 미리보기 (위가 깃발 쪽) 위에 함정 (누르면 놓기 · 다시 누르면 빼기, 최대 boardTrapsMax), 아래 = 장수마다 칸 (3 × 3) · 자세 · 매복.
    /// [저장] = 서버에 (판 + 1).
    /// </summary>
    public sealed class FlagBoardScreen : GameScreen
    {
        private readonly TerritoryOwner _flag;
        private readonly DefenseBoard _board;
        private string _trapKind = CrowdTrapKinds.Pit;
        private RectTransform _mapBox;
        private Fix _fieldW, _fieldD;

        public FlagBoardScreen(TerritoryOwner flag, DefenseBoard draft = null)
        {
            _flag = flag;
            var src = draft ?? flag?.Defense?.Board;
            _board = new DefenseBoard();
            if (src != null)
            {
                foreach (var p in src.Places) _board.Places.Add(new CrowdBoardPlace { GeneralId = p.GeneralId, Row = p.Row, Col = p.Col, Stance = p.Stance, Ambush = p.Ambush });
                foreach (var t in src.Traps) _board.Traps.Add(new BoardTrap { Kind = t.Kind, X = t.X, Y = t.Y });
            }
        }

        private CrowdBoardPlace PlaceOf(string gid, int index)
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
            var (_, body, footer, _) = Ui.TitledPage(Root, T("ui.defBoard.title"), () => App.ShowMain("territory"), 120);
            var list = body; // 페이지 몸통이 이미 스크롤 목록 (2026-11-28 캡처: 안에 목록을 또 넣으면 빈 화면)

            // ===== 2026-12-03 사용자 "수비판도 너무 구려. 다시 손봐" → 새로 짬 =====
            // 1) 전장 · 함정: 왼쪽 큰 전장 그림 (위 = 깃발, 아래 = 적이 오는 쪽) · 오른쪽 함정 도구 (고르기 · 남은 개수 점 · 모두 빼기)
            int max = fd?.BoardTrapsMax ?? 4;
            var mapCard = Ui.Card(list, "Map", 18, 12);
            Head(mapCard, T("ui.defBoard.mapTitle"), FlagMaps.Name(ctx, map));
            const float MapH = 640f;
            var mid = Ui.Row(mapCard, "Mid", MapH, 22);
            var mh = mid.GetComponent<HorizontalLayoutGroup>();
            mh.childForceExpandWidth = false; mh.childAlignment = TextAnchor.UpperLeft;
            var holder = Ui.Rect(mid, "MapHolder");
            float mapW = 384f;
            Game.Data.Defs.MapDef md = null;
            try { md = Game.Data.Defs.MapDef.Load(ctx.Data, map); mapW = MapH * md.Width / md.Height; } catch (System.Exception) { }
            Ui.Size(holder, MapH, mapW + 12f).flexibleWidth = 0;
            var frame = Ui.Background(holder, new Color(0.16f, 0.13f, 0.10f)); frame.sprite = UiShapes.Rounded(14); frame.type = Image.Type.Sliced;
            _mapBox = Ui.Rect(holder, "MapBox");
            Ui.Fill(_mapBox); _mapBox.offsetMin = new Vector2(6f, 6f); _mapBox.offsetMax = new Vector2(-6f, -6f);
            var raw = _mapBox.gameObject.AddComponent<RawImage>();
            if (md != null)
            {
                try
                {
                    raw.texture = Game.Unity.Battle3D.FieldTexture.Preview(md);
                    var rules = CrowdRules.Load(ctx.Data);
                    var cs = CrowdTerrain.CellSizeFor(md, rules.MapFieldWidth);
                    _fieldW = cs * md.Width; _fieldD = cs * md.Height;
                }
                catch (System.Exception) { md = null; }
            }
            if (md == null) { raw.color = new Color(0.45f, 0.58f, 0.3f); _fieldW = Fix.FromInt(60); _fieldD = Fix.FromInt(100); }
            var tap = _mapBox.gameObject.AddComponent<TapCatcher>();
            tap.OnTap = OnMapTap;
            // 위 깃발 · 아래 적 알약
            MapPill(_mapBox, true, "⚑ " + T("ui.defBoard.flagSide"), new Color(0.22f, 0.45f, 0.26f));
            MapPill(_mapBox, false, T("ui.defBoard.enemySide"), new Color(0.55f, 0.18f, 0.15f));
            foreach (var t in _board.Traps) TrapDot(t);
            // 오른쪽 도구
            var tools = Ui.Rect(mid, "Tools");
            Ui.Size(tools, MapH, -1, -1, 1);
            Ui.Column(tools, 14, 0).childAlignment = TextAnchor.UpperLeft;
            var th = Ui.Label(tools, T("ui.defBoard.traps"), 26, TextAnchor.MiddleLeft);
            th.fontStyle = FontStyle.Bold; Ui.Size(th, 40);
            // 남은 개수: 점 max개 (놓은 만큼 채움) + "n / max"
            var pips = Ui.Row(tools, "Pips", 40, 10);
            pips.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            pips.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            for (int i = 0; i < max; i++)
            {
                var pip = Ui.Rect(pips, "Pip");
                Ui.Size(pip, 28, 28).flexibleWidth = 0;
                var pi = Ui.Background(pip, i < _board.Traps.Count ? new Color(0.86f, 0.66f, 0.18f) : Palette.Track); pi.sprite = UiShapes.Circle; pi.raycastTarget = false;
            }
            var pc = Ui.Label(pips, _board.Traps.Count + " / " + max, 24, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.Size(pc, 40, 100).flexibleWidth = 0;
            foreach (var k in new[] { CrowdTrapKinds.Pit, CrowdTrapKinds.Slow })
            {
                ToolPill(tools, k);
                var desc = Ui.Label(tools, T("ui.defBoard.trapDesc." + k), 20, TextAnchor.UpperLeft, Palette.TextDim);
                Ui.Size(desc, 56);
            }
            var hint = Ui.Label(tools, T("ui.defBoard.tapHint"), 22, TextAnchor.UpperLeft, Palette.TextDim);
            Ui.Size(hint, 96);
            Ui.Size(Ui.Rect(tools, "Gap"), 10, -1, 1, 1);
            var clear = Ui.SecondaryButton(tools, T("ui.defBoard.clearTraps"), () => { _board.Traps.Clear(); Rebuild(); }, 64, 24);
            Ui.SetEnabled(clear, _board.Traps.Count > 0);

            // 2) 장수 자리: 한 판 (3 × 3, 위 = 깃발 쪽 · 아래 = 앞 = 적이 오는 쪽), 칸 = 초상 · 이름 · 자세. 장수를 누르면 고르고, 빈 칸을 누르면 옮김
            var gen = Ui.Card(list, "Generals", 18, 12);
            Head(gen, T("ui.defBoard.generals"), T("ui.defBoard.moveHint"));
            var ids = Game.Flow.TerritoryFlags.GeneralsOf(_flag);
            _board.Places.RemoveAll(p => !ids.Contains(p.GeneralId));
            for (int i = 0; i < ids.Count; i++) PlaceOf(ids[i], i);
            if (_sel == null || !ids.Contains(_sel)) _sel = ids.Count > 0 ? ids[0] : null;
            SideTag(gen, "⚑ " + T("ui.defBoard.flagSide"), new Color(0.22f, 0.45f, 0.26f));
            var grid = Ui.Rect(gen, "Board");
            Ui.Size(grid, 3 * CellH + 2 * 12);
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(CellW, CellH); gl.spacing = new Vector2(12, 12); gl.childAlignment = TextAnchor.MiddleCenter;
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 3;
            for (int dr = 0; dr < 3; dr++)
                for (int c = 0; c < 3; c++) BoardCell(grid, 2 - dr, c); // 아래 줄이 앞 (줄 0)
            SideTag(gen, T("ui.defBoard.enemySide"), new Color(0.55f, 0.18f, 0.15f));

            // 3) 고른 장수: 초상 · 이름 · 자리 · 병력, 자세 · 매복 (고른 것 = 초록)
            var sel = _board.Places.Find(x => x.GeneralId == _sel);
            if (sel != null) Detail(list, sel);

            var save = Ui.PrimaryButton(footer, T("ui.defBoard.save"), Save, 96, 30);
            Ui.Size(save, flexibleWidth: 1);
            Ui.SetPrimaryEnabled(save, Ctx.OnlineEnabled);
        }

        /// <summary>고른 장수 (화면을 다시 그려도 남음).</summary>
        private static string _sel;
        private const float CellW = 230f, CellH = 200f;

        /// <summary>카드 머리 줄: 굵은 제목 + 오른쪽 흐린 글.</summary>
        private static void Head(RectTransform card, string title, string right)
        {
            var h = Ui.Row(card, "Head", 48, 10);
            h.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var t = Ui.Label(h, title, 28, TextAnchor.MiddleLeft);
            t.fontStyle = FontStyle.Bold;
            Ui.Size(t, 48, -1, -1, 1);
            var r = Ui.Label(h, right, 22, TextAnchor.MiddleRight, Palette.TextDim);
            r.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(r, 48, r.preferredWidth + 4).flexibleWidth = 0;
        }

        /// <summary>판 위 · 아래 가운데 알약 (깃발 쪽 · 적이 오는 쪽).</summary>
        private static void SideTag(RectTransform card, string text, Color color)
        {
            var row = Ui.Rect(card, "Side");
            Ui.Size(row, 40);
            var pill = Ui.Rect(row, "Pill");
            var l = Ui.Label(pill, text, 20, TextAnchor.MiddleCenter, Color.white);
            l.fontStyle = FontStyle.Bold; l.horizontalOverflow = HorizontalWrapMode.Overflow; l.raycastTarget = false;
            pill.anchorMin = pill.anchorMax = new Vector2(0.5f, 0.5f);
            pill.sizeDelta = new Vector2(l.preferredWidth + 36f, 38f);
            var b = Ui.Background(pill, color); b.sprite = UiShapes.Rounded(19); b.type = Image.Type.Sliced; b.raycastTarget = false;
            l.transform.SetAsLastSibling(); Ui.Fill(l.rectTransform);
        }

        /// <summary>전장 그림 위(깃발) · 아래(적) 알약.</summary>
        private static void MapPill(RectTransform box, bool top, string text, Color color)
        {
            var pill = Ui.Rect(box, top ? "FlagSide" : "EnemySide");
            var l = Ui.Label(pill, text, 18, TextAnchor.MiddleCenter, Color.white);
            l.fontStyle = FontStyle.Bold; l.horizontalOverflow = HorizontalWrapMode.Overflow; l.raycastTarget = false;
            pill.anchorMin = pill.anchorMax = pill.pivot = new Vector2(0.5f, top ? 1f : 0f);
            pill.sizeDelta = new Vector2(l.preferredWidth + 28f, 34f);
            pill.anchoredPosition = new Vector2(0f, top ? -8f : 8f);
            var b = Ui.Background(pill, new Color(color.r, color.g, color.b, 0.9f)); b.sprite = UiShapes.Rounded(17); b.type = Image.Type.Sliced; b.raycastTarget = false;
            l.transform.SetAsLastSibling(); Ui.Fill(l.rectTransform);
        }

        /// <summary>함정 도구 알약: 함정 그림 + 이름, 고른 것 = 초록.</summary>
        private void ToolPill(RectTransform parent, string kind)
        {
            bool on = _trapKind == kind;
            var pill = Ui.Rect(parent, "Tool_" + kind);
            Ui.Size(pill, 76);
            var bg = Ui.Background(pill, on ? Palette.Good : Palette.Button); bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
            var row = Ui.Rect(pill, "Row");
            Ui.Fill(row); row.offsetMin = new Vector2(16f, 0f); row.offsetMax = new Vector2(-12f, 0f);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 14; h.childAlignment = TextAnchor.MiddleLeft; h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            var ic = Ui.Rect(row, "Icon");
            Ui.Size(ic, 46, 46).flexibleWidth = 0;
            TrapIcon(ic, kind, 46f);
            var l = Ui.Label(row, T("ui.test.traps." + kind), 26, TextAnchor.MiddleLeft, on ? Ui.OnAccent : Palette.Text);
            l.fontStyle = on ? FontStyle.Bold : FontStyle.Normal; l.raycastTarget = false;
            Ui.Size(l, 76, -1, -1, 1);
            var b = pill.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); _trapKind = kind; Rebuild(); });
        }

        /// <summary>함정 그림 (도구 · 전장 위 같은 꼴): 구덩이 = 흙빛 둥근 구멍, 마름쇠 = 쇳빛 별. 흰 테두리.</summary>
        private static void TrapIcon(RectTransform at, string kind, float size)
        {
            bool pit = kind == CrowdTrapKinds.Pit;
            var ring = Ui.Background(Ui.Fill(Ui.Rect(at, "Edge")), Color.white); ring.sprite = UiShapes.Circle; ring.raycastTarget = false;
            var body = Ui.Fill(Ui.Rect(at, "Body")); body.offsetMin = new Vector2(3f, 3f); body.offsetMax = new Vector2(-3f, -3f);
            var bi = Ui.Background(body, pit ? new Color(0.42f, 0.28f, 0.14f) : new Color(0.42f, 0.45f, 0.50f)); bi.sprite = UiShapes.Circle; bi.raycastTarget = false;
            if (pit)
            {
                var hole = Ui.Rect(at, "Hole");
                hole.anchorMin = hole.anchorMax = new Vector2(0.5f, 0.5f); hole.sizeDelta = new Vector2(size * 0.5f, size * 0.36f);
                var hi = Ui.Background(hole, new Color(0.10f, 0.06f, 0.03f)); hi.sprite = UiShapes.Circle; hi.raycastTarget = false;
            }
            else
            {
                var s = Ui.Label(at, "✱", Mathf.RoundToInt(size * 0.62f), TextAnchor.MiddleCenter, new Color(0.92f, 0.93f, 0.95f));
                s.fontStyle = FontStyle.Bold; s.raycastTarget = false; Ui.Fill(s.rectTransform);
            }
        }

        /// <summary>판 칸: 장수가 있으면 초상 · 이름 · 자세(+ 매복), 고른 장수 = 초록 테두리. 빈 칸 = 옅은 판 + 자리 이름.</summary>
        private void BoardCell(RectTransform grid, int row, int col)
        {
            var p = _board.Places.Find(x => x.Row == row && x.Col == col);
            bool picked = p != null && p.GeneralId == _sel;
            var cell = Ui.Rect(grid, "Cell" + row + col);
            var bg = Ui.Background(cell, p != null ? Palette.PictureBack : new Color(Palette.Track.r, Palette.Track.g, Palette.Track.b, 0.55f));
            bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
            if (row == 0) // 앞 줄 = 적이 오는 쪽: 아래 가장자리 붉은 띠
            {
                var edge = Ui.Rect(cell, "Front");
                edge.anchorMin = new Vector2(0.1f, 0f); edge.anchorMax = new Vector2(0.9f, 0f); edge.pivot = new Vector2(0.5f, 0f);
                edge.sizeDelta = new Vector2(0f, 5f); edge.anchoredPosition = new Vector2(0f, 4f);
                var ei = Ui.Background(edge, new Color(0.75f, 0.25f, 0.2f, 0.6f)); ei.sprite = UiShapes.Rounded(3); ei.type = Image.Type.Sliced; ei.raycastTarget = false;
            }
            if (p == null)
            {
                var l = Ui.Label(cell, T("ui.board.spot." + row + col), 20, TextAnchor.MiddleCenter, Palette.TextDim);
                l.raycastTarget = false; Ui.Fill(l.rectTransform);
            }
            else
            {
                var pic = Ui.Rect(cell, "Pic");
                pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0.5f, 1f); pic.sizeDelta = new Vector2(104f, 104f); pic.anchoredPosition = new Vector2(0f, -12f);
                new Portrait(pic, 104, true).Show(p.GeneralId, Ctx.GeneralName(p.GeneralId), Palette.Ally);
                var n = Ui.Label(cell, Ctx.GeneralName(p.GeneralId), 22, TextAnchor.MiddleCenter, picked ? Palette.Good : Palette.Text);
                n.fontStyle = FontStyle.Bold; n.raycastTarget = false; n.horizontalOverflow = HorizontalWrapMode.Overflow;
                n.rectTransform.anchorMin = new Vector2(0f, 0f); n.rectTransform.anchorMax = new Vector2(1f, 0f); n.rectTransform.pivot = new Vector2(0.5f, 0f);
                n.rectTransform.sizeDelta = new Vector2(0f, 30f); n.rectTransform.anchoredPosition = new Vector2(0f, 46f);
                var s = Ui.Label(cell, T("ui.defBoard.stance." + p.Stance) + (p.Ambush ? " · " + T("ui.test.ambushShort") : ""), 18, TextAnchor.MiddleCenter, Palette.TextDim);
                s.raycastTarget = false; s.horizontalOverflow = HorizontalWrapMode.Overflow;
                s.rectTransform.anchorMin = new Vector2(0f, 0f); s.rectTransform.anchorMax = new Vector2(1f, 0f); s.rectTransform.pivot = new Vector2(0.5f, 0f);
                s.rectTransform.sizeDelta = new Vector2(0f, 26f); s.rectTransform.anchoredPosition = new Vector2(0f, 16f);
            }
            if (picked)
            {
                var ring = Ui.Fill(Ui.Rect(cell, "Picked"));
                var ri = ring.gameObject.AddComponent<Image>();
                ri.sprite = UiKit.Ring(16, 5); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.color = Palette.Good; ri.raycastTarget = false;
            }
            var b = cell.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() =>
            {
                Sfx.Play("click", 0.5f);
                if (p != null) { _sel = p.GeneralId; Rebuild(); return; }      // 장수를 누르면 고름
                var me = _board.Places.Find(x => x.GeneralId == _sel);         // 빈 칸 = 고른 장수를 옮김
                if (me == null) return;
                me.Row = row; me.Col = col;
                Rebuild();
            });
        }

        /// <summary>고른 장수 카드: 초상 · 이름 · 자리 · 데려간 병력, 자세 (셋) · 매복 (둘) — 고른 것 = 초록.</summary>
        private void Detail(RectTransform list, CrowdBoardPlace p)
        {
            var card = Ui.Card(list, "Picked", 18, 12);
            var top = Ui.Row(card, "Top", 120, 18);
            top.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            top.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var pic = Ui.Rect(top, "Pic");
            Ui.Size(pic, 116, 116).flexibleWidth = 0;
            new Portrait(pic, 116, true).Show(p.GeneralId, Ctx.GeneralName(p.GeneralId), Palette.Ally);
            var col = Ui.Rect(top, "Col");
            Ui.Size(col, 120, -1, -1, 1);
            Ui.Column(col, 4, 0).childAlignment = TextAnchor.MiddleLeft;
            var n = Ui.Label(col, Ctx.GeneralName(p.GeneralId), 32, TextAnchor.MiddleLeft);
            n.fontStyle = FontStyle.Bold; Ui.Size(n, 46);
            Ui.Size(Ui.Label(col, T("ui.board.spot." + p.Row + p.Col) + "  ·  " + T("ui.defBoard.troops", Ui.Compact(FlagArmyCards.TroopsOf(Ctx, p.GeneralId), 1000)), 22, TextAnchor.MiddleLeft, Palette.TextDim), 34);
            Seg(card, T("ui.defBoard.stance"), CrowdStances.All, v => T("ui.defBoard.stance." + v), v => p.Stance == v, v => { p.Stance = v; Rebuild(); });
            Seg(card, T("ui.test.ambush"), new[] { "off", "on" }, v => T("ui.test.ambush." + v), v => p.Ambush == (v == "on"), v => { p.Ambush = v == "on"; Rebuild(); });
        }

        /// <summary>골라 쓰는 줄 (공통 모양): 왼쪽 이름 + 같은 너비 단추들, 고른 것 = 초록 · 흰 글.</summary>
        private static void Seg(RectTransform card, string label, IEnumerable<string> values, System.Func<string, string> name, System.Func<string, bool> on, System.Action<string> pick)
        {
            var row = Ui.Row(card, "Seg", 66, 10);
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var l = Ui.Label(row, label, 24, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.Size(l, 66, 110).flexibleWidth = 0;
            foreach (var v0 in values)
            {
                string v = v0;
                bool sel = on(v);
                var b = Ui.Button(row, name(v), () => pick(v), 66, sel ? Palette.Good : Palette.Button, 24);
                Ui.Size(b, flexibleWidth: 1);
                var t = b.GetComponentInChildren<Text>();
                if (t != null) { t.color = sel ? Ui.OnAccent : Palette.Text; t.fontStyle = sel ? FontStyle.Bold : FontStyle.Normal; }
            }
        }

        private void Rebuild() => App.Show(new FlagBoardScreen(_flag, _board));

        private void TrapDot(BoardTrap t)
        {
            if (_fieldW <= Fix.Zero || _fieldD <= Fix.Zero) return;
            float u = (float)(t.X / _fieldW).ToDisplayDouble(), v = (float)(t.Y / _fieldD).ToDisplayDouble();
            var dot = Ui.Rect(_mapBox, "Trap");
            dot.anchorMin = dot.anchorMax = new Vector2(u, v);
            dot.sizeDelta = new Vector2(40f, 40f);
            TrapIcon(dot, t.Kind, 40f);
        }

        private void OnMapTap(Vector2 screen)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_mapBox, screen, null, out var local)) return;
            var r = _mapBox.rect;
            float u = Mathf.Clamp01((local.x - r.xMin) / r.width), v = Mathf.Clamp01((local.y - r.yMin) / r.height);
            var x = Fix.FromDecimal((decimal)System.Math.Round(u * (float)_fieldW.ToDisplayDouble(), 1));
            var y = Fix.FromDecimal((decimal)System.Math.Round(v * (float)_fieldD.ToDisplayDouble(), 1));
            // 가까운 함정을 누르면 빼기
            var near = _board.Traps.Find(t => (Abs(t.X - x) + Abs(t.Y - y)) < Fix.FromInt(3));
            if (near != null) { _board.Traps.Remove(near); Rebuild(); return; }
            int max = Ctx.Territory?.Flags?.BoardTrapsMax ?? 4;
            if (_board.Traps.Count >= max) { Toast.Show(T("ui.defBoard.trapsFull", max), bad: true); return; }
            _board.Traps.Add(new BoardTrap { Kind = _trapKind, X = x, Y = y });
            Rebuild();
        }

        private static Fix Abs(Fix f) => f < Fix.Zero ? -f : f;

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

        /// <summary>그림 위 누름 (함정 놓기).</summary>
        private sealed class TapCatcher : MonoBehaviour, IPointerClickHandler
        {
            public System.Action<Vector2> OnTap;
            public void OnPointerClick(PointerEventData e) { if (!e.dragging) OnTap?.Invoke(e.position); }
        }
    }
}
