using System.Collections.Generic;
using Game.Battle.Model.Crowd;
using Game.Battle.Model.Geometry;
using Game.Campaign.Roster;
using Game.Economy;
using Game.Flow;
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
    /// 깃발 전장 모양 (공용, 2026-12-06 사용자 묶음): 맵 · 전장 크기 · 3×3 칸의 실제 시작 자리 (전투 코드 <see cref="CrowdBattle.GridCellCenter"/>) · 숨는 땅.
    /// 깃발 카드 미니맵 · 수비진형 큰 맵 · 공격 출진판이 같이 쓴다. 같은 맵 · 같은 부대면 다시 만들지 않는다.
    /// </summary>
    internal sealed class FlagField
    {
        public string MapId;
        public Game.Data.Defs.MapDef Map;
        public Fix W = Fix.FromInt(60), D = Fix.FromInt(100);
        public Texture2D Tex;
        private CrowdTerrain _terrain;
        private CrowdBattle _b;
        private static CrowdRules _rules;
        private static readonly Dictionary<string, FlagField> Cache = new Dictionary<string, FlagField>();
        private static readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>();

        public static CrowdRules Rules(GameContext ctx) => _rules ?? (_rules = CrowdRules.Load(ctx.Data));

        /// <summary>그 맵 + 수비(위) · 공격(아래) 부대로 실제 칸 자리를 잰다. 부대가 없으면 데이터 칸 간격.</summary>
        public static FlagField Of(GameContext ctx, string mapId, IList<CrowdUnitSpec> defenders = null, IList<CrowdUnitSpec> attackers = null)
        {
            mapId = mapId ?? "crowd_plain";
            string key = mapId + "|" + Sig(defenders) + "|" + Sig(attackers);
            if (Cache.TryGetValue(key, out var f)) return f;
            f = new FlagField { MapId = mapId };
            try
            {
                var rules = Rules(ctx);
                f.Map = Game.Data.Defs.MapDef.Load(ctx.Data, mapId);
                f._terrain = CrowdSorties.Terrain(ctx.Defs, ctx.Data, rules, mapId);
                f.W = f._terrain.Width; f.D = f._terrain.Depth;
                if (!Textures.TryGetValue(mapId, out f.Tex)) Textures[mapId] = f.Tex = Game.Unity.Battle3D.FieldTexture.Preview(f.Map);
                var setup = new CrowdSetup
                {
                    Terrain = f._terrain, Seed = 1, FlagBattle = false,
                    AllyUnits = attackers != null ? new List<CrowdUnitSpec>(attackers) : new List<CrowdUnitSpec>(),
                    EnemyUnits = defenders != null ? new List<CrowdUnitSpec>(defenders) : new List<CrowdUnitSpec>(),
                };
                f._b = new CrowdBattle(rules, setup, ctx.Defs.TroopTypes);
            }
            catch (System.Exception e) { Debug.LogWarning("[FlagField] " + mapId + ": " + e.Message); }
            if (Cache.Count > 24) Cache.Clear();
            Cache[key] = f;
            return f;
        }

        private static string Sig(IList<CrowdUnitSpec> l)
        {
            if (l == null) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var u in l) sb.Append(u.Row).Append(u.Col).Append(u.Troop).Append(u.Formation).Append(u.Count).Append(';');
            return sb.ToString();
        }

        /// <summary>부대 하나 (칸 · 병종 · 진형 · 병사 수) — 칸 간격 계산용.</summary>
        public static CrowdUnitSpec SpecOf(GameContext ctx, CorpsComposition c, int row, int col)
        {
            long troops = 0; string tt = null;
            if (c != null)
                foreach (var p in c.Picks) { troops += p.Troops; if (tt == null) tt = ctx.State.FindUnit(p.UnitId)?.TroopType; }
            string form = "line";
            if (c?.Formation != null && ctx.Defs.Formations.TryGetValue(c.Formation, out var fd) && fd.Crowd != null) form = fd.Crowd;
            return new CrowdUnitSpec { Row = row, Col = col, Troop = tt ?? "infantry", Formation = form, Count = CrowdBridge.SoldiersFor(Rules(ctx), System.Math.Max(1, troops)) };
        }

        /// <summary>내 깃발 수비판의 부대들 (칸 간격 계산용).</summary>
        public static List<CrowdUnitSpec> DefenderSpecs(GameContext ctx, IEnumerable<CrowdBoardPlace> places)
        {
            var l = new List<CrowdUnitSpec>();
            if (places != null) foreach (var p in places) l.Add(SpecOf(ctx, TerritoryFlags.CorpsOf(ctx.State, p.GeneralId), p.Row, p.Col));
            return l;
        }

        /// <summary>칸 가운데 (전장 좌표). team = CrowdBattle.Ally (공격, 아래) · Enemy (수비, 위).</summary>
        public Vec Cell(int team, int row, int col)
        {
            if (_b != null) return _b.GridCellCenter(team, row, col);
            Fix back = Fix.FromInt(7 * row), x = W / 2 + Fix.FromInt(15 * (col - 1));
            return team == CrowdBattle.Enemy ? new Vec(x, D * Fix.FromRatio(7, 10) + back) : new Vec(x, D * Fix.FromRatio(3, 10) - back);
        }

        /// <summary>칸 크기 (가로 · 세로 간격).</summary>
        public (Fix w, Fix h) Pitch(int team)
        {
            var a = Cell(team, 0, 0); var b = Cell(team, 0, 1); var c = Cell(team, 1, 0);
            Fix dw = b.X - a.X, dh = c.Y - a.Y;
            return (dw < Fix.Zero ? -dw : dw, dh < Fix.Zero ? -dh : dh);
        }

        /// <summary>숨는 땅 (숲 · 풀, 매복 지점을 놓을 수 있는 곳, R-188).</summary>
        public bool Cover(GameContext ctx, Vec p)
        {
            if (_terrain == null) return false;
            try { return Rules(ctx).CoverTerrains.Contains(_terrain.TerrainAt(p)); } catch (System.Exception) { return false; }
        }

        /// <summary>수비 쪽 절반 (위).</summary>
        public bool DefenderHalf(Vec p) => p.Y >= D / 2;
    }

    /// <summary>
    /// 전장 그림 판 (공용): 맵 그림 위에 전장 좌표로 무엇이든 놓는다. vFrom · vTo = 보이는 세로 범위 (0 = 아래 공격 쪽, 1 = 위 수비 쪽).
    /// </summary>
    internal sealed class FieldBox
    {
        public RectTransform Box;
        public FlagField F;
        public float Width, Height;
        private float _v0, _v1;

        public static FieldBox Make(Transform parent, FlagField f, float width, float vFrom = 0f, float vTo = 1f, string name = "Field")
        {
            var fb = new FieldBox { F = f, _v0 = vFrom, _v1 = vTo, Width = width };
            float ratio = (float)(f.D / f.W).ToDisplayDouble();
            fb.Height = width * ratio * (vTo - vFrom);
            var box = Ui.Rect(parent, name);
            Ui.Size(box, fb.Height, width).flexibleWidth = 0;
            box.gameObject.AddComponent<RectMask2D>();
            var raw = Ui.Fill(Ui.Rect(box, "Map")).gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            if (f.Tex != null) { raw.texture = f.Tex; raw.uvRect = new UnityEngine.Rect(0f, vFrom, 1f, vTo - vFrom); }
            else raw.color = new Color(0.45f, 0.58f, 0.3f);
            fb.Box = box;
            return fb;
        }

        /// <summary>전장 좌표 → 판 안 자리 (왼쪽 아래 기준).</summary>
        public Vector2 Pos(Vec p)
        {
            float u = (float)(p.X / F.W).ToDisplayDouble(), v = (float)(p.Y / F.D).ToDisplayDouble();
            return new Vector2(u * Width, (v - _v0) / (_v1 - _v0) * Height);
        }

        /// <summary>판 안 자리 (왼쪽 아래 기준) → 전장 좌표 (소수 1자리).</summary>
        public Vec FromLocal(Vector2 local)
        {
            float u = Mathf.Clamp01(local.x / Width), v = Mathf.Lerp(_v0, _v1, Mathf.Clamp01(local.y / Height));
            return new Vec(Fix.FromDecimal((decimal)System.Math.Round(u * (float)F.W.ToDisplayDouble(), 1)), Fix.FromDecimal((decimal)System.Math.Round(v * (float)F.D.ToDisplayDouble(), 1)));
        }

        /// <summary>전장 좌표 p에 가운데를 둔 size 크기의 칸.</summary>
        public RectTransform At(Vector2 pos, Vector2 size, string name)
        {
            var rt = Ui.Rect(Box, name);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            return rt;
        }

        /// <summary>두 자리 사이 점선 (칸 → 매복 지점).</summary>
        public void Dots(Vector2 a, Vector2 b, Color c, float size = 7f, float gap = 16f)
        {
            float len = Vector2.Distance(a, b);
            int n = Mathf.Max(1, Mathf.FloorToInt(len / gap));
            for (int i = 1; i < n; i++)
            {
                var d = At(Vector2.Lerp(a, b, i / (float)n), new Vector2(size, size), "Dot");
                var img = Ui.Background(d, c); img.sprite = UiShapes.Circle; img.raycastTarget = false;
            }
        }

        /// <summary>그림을 누르면 (끌기 빼고) 판 안 자리로 알린다.</summary>
        public void OnTap(System.Action<Vector2> tap)
        {
            var img = Box.GetComponent<Image>();
            if (img == null) img = Ui.Background(Box, new Color(0f, 0f, 0f, 0f));
            img.raycastTarget = true;
            var catcher = Box.gameObject.AddComponent<TapCatcher>();
            catcher.OnTap = screen =>
            {
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Box, screen, null, out var local)) return;
                var r = Box.rect;
                tap(new Vector2(local.x - r.xMin, local.y - r.yMin));
            };
        }

        private sealed class TapCatcher : MonoBehaviour, IPointerClickHandler
        {
            public System.Action<Vector2> OnTap;
            public void OnPointerClick(PointerEventData e) { if (!e.dragging) OnTap?.Invoke(e.position); }
        }
    }

    /// <summary>깃발 공용 조각 (2026-12-06 사용자 묶음): 깃발 카드 · 승패 조건 줄 · 고르는 줄 · 함정 · 매복 지점 그림.</summary>
    internal static class FlagViews
    {
        public enum Kind { Mine, Enemy, Ally }

        public static readonly Color MineGreen = new Color(0.22f, 0.45f, 0.26f);
        public static readonly Color EnemyRed = new Color(0.62f, 0.18f, 0.15f);
        public static readonly Color AllyBlue = new Color(0.22f, 0.36f, 0.58f);
        public static readonly Color ChipGray = new Color(0.30f, 0.30f, 0.34f);

        /// <summary>지금 공격받는 중인가 (공성전 기록이 살아 있을 때만 — 시간이 지난 기록은 없는 것, R-113 · 2026-12-06 "공격받는 중"이 계속 뜸).</summary>
        public static bool UnderAttack(GameContext ctx, TerritoryOwner o) =>
            o != null && TerritoryFlags.SiegeActive(ctx.Territory?.Flags, o, ctx.Clock.UtcNow.ToUnixTimeSeconds());

        /// <summary>깃발 아이콘 (색칠).</summary>
        public static RectTransform FlagIcon(Transform parent, Color c, float size)
        {
            var fi = Ui.Rect(parent, "FlagIcon");
            Ui.Size(fi, size, size).flexibleWidth = 0;
            var img = Ui.Background(fi, c);
            img.sprite = SegmentArt.Icon("ico.flag"); img.preserveAspect = true; img.raycastTarget = false;
            return fi;
        }

        /// <summary>작은 칩 (둥근 판 + 흰 굵은 글).</summary>
        public static RectTransform Chip(Transform parent, string text, Color c, float h = 40f, int font = 20)
        {
            var chip = Ui.Rect(parent, "Chip");
            var l = Ui.Label(chip, text, font, TextAnchor.MiddleCenter, Color.white);
            l.fontStyle = FontStyle.Bold; l.raycastTarget = false; l.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(chip, h, l.preferredWidth + 28f).flexibleWidth = 0;
            var b = Ui.Background(chip, c); b.sprite = UiShapes.Rounded(Mathf.RoundToInt(h / 2f)); b.type = Image.Type.Sliced; b.raycastTarget = false;
            l.transform.SetAsLastSibling(); Ui.Fill(l.rectTransform);
            return chip;
        }

        /// <summary>함정 그림 (도구 · 전장 위 같은 꼴): 구덩이 = 흙빛 둥근 구멍, 마름쇠 = 쇳빛 별. 흰 테두리.</summary>
        public static void TrapIcon(RectTransform at, string kind, float size)
        {
            bool pit = kind == CrowdTrapKinds.Pit;
            var ring = Ui.Background(Ui.Fill(Ui.Rect(at, "Edge")), Color.white); ring.sprite = UiShapes.Circle; ring.raycastTarget = false;
            var body = Ui.Fill(Ui.Rect(at, "Body")); body.offsetMin = new Vector2(size * 0.07f, size * 0.07f); body.offsetMax = -body.offsetMin;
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

        /// <summary>매복 지점 그림: 번호 동그라미 (쓰는 지점 = 초록 · 안 쓰는 지점 = 회색).</summary>
        public static void PointIcon(RectTransform at, int number, bool used, float size)
        {
            var ring = Ui.Background(Ui.Fill(Ui.Rect(at, "Edge")), Color.white); ring.sprite = UiShapes.Circle; ring.raycastTarget = false;
            var body = Ui.Fill(Ui.Rect(at, "Body")); body.offsetMin = new Vector2(size * 0.08f, size * 0.08f); body.offsetMax = -body.offsetMin;
            var bi = Ui.Background(body, used ? MineGreen : new Color(0.45f, 0.45f, 0.48f)); bi.sprite = UiShapes.Circle; bi.raycastTarget = false;
            var t = Ui.Label(at, number.ToString(), Mathf.RoundToInt(size * 0.55f), TextAnchor.MiddleCenter, Color.white);
            t.fontStyle = FontStyle.Bold; t.raycastTarget = false; Ui.Fill(t.rectTransform);
        }

        /// <summary>자세 꼬리표 색 (위임 초록 · 수비 회색 · 요격 붉은 갈색).</summary>
        public static Color StanceColor(string stance) =>
            stance == CrowdStances.Hold ? new Color(0.38f, 0.38f, 0.42f) : stance == CrowdStances.Advance ? new Color(0.55f, 0.25f, 0.15f) : MineGreen;

        /// <summary>
        /// 골라 쓰는 줄 (공통 모양): 왼쪽 이름 + 같은 너비 단추들, 고른 것 = 초록 · 흰 글. enabled = false면 흐리게 (누르면 onDisabled).
        /// </summary>
        public static RectTransform Seg(Transform card, string label, IEnumerable<string> values, System.Func<string, string> name, System.Func<string, bool> on,
            System.Action<string> pick, System.Func<string, bool> enabled = null, System.Action<string> onDisabled = null)
        {
            var row = Ui.Row(card, "Seg", 66, 10);
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var l = Ui.Label(row, label, 24, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.Size(l, 66, 110).flexibleWidth = 0;
            foreach (var v0 in values)
            {
                string v = v0;
                bool sel = on(v), ok = enabled == null || enabled(v);
                var b = Ui.Button(row, name(v), () => { if (ok) pick(v); else onDisabled?.Invoke(v); }, 66, sel ? Palette.Good : Palette.Button, 24);
                Ui.Size(b, flexibleWidth: 1);
                var t = b.GetComponentInChildren<Text>();
                if (t != null) { t.color = sel ? Ui.OnAccent : Palette.Text; t.fontStyle = sel ? FontStyle.Bold : FontStyle.Normal; }
                if (!ok) b.gameObject.AddComponent<CanvasGroup>().alpha = 0.4f;
            }
            return row;
        }

        /// <summary>
        /// 승패 조건 줄 (공통): 승리 조건 깃발 점령 · 적 궤멸 / 패배 조건 시간 초과 · 아군 궤멸. attack = 공격 화면 (지면 n분 뒤 다시).
        /// </summary>
        public static void RulesRow(GameContext ctx, Transform parent, bool attack)
        {
            var card = Ui.Card(parent, "Rules", 18, 8);
            Line(card, ctx.T("ui.rules.win"), MineGreen, ctx.T("ui.rules.winWhat"));
            Line(card, ctx.T("ui.rules.lose"), EnemyRed, ctx.T("ui.rules.loseWhat"));
            if (attack && ctx.Territory?.Flags != null)
                Ui.Size(Ui.Label(card, ctx.T("ui.rules.retry", ctx.Territory.Flags.ProtectSeconds / 60), 20, TextAnchor.MiddleLeft, Palette.TextDim), 30);

            void Line(RectTransform c, string head, Color color, string what)
            {
                var r = Ui.Row(c, "Line", 48, 14);
                r.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                r.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                Chip(r, head, color, 42, 21);
                var w = Ui.Label(r, what, 26, TextAnchor.MiddleLeft);
                w.fontStyle = FontStyle.Bold;
                Ui.Size(w, 48, -1, -1, 1);
            }
        }

        // ---------------- 깃발 카드 ----------------

        /// <summary>
        /// 깃발 카드 (공용, 2026-12-06 시안): 제목 줄 = 깃발 아이콘(내 깃발 초록 · 적 붉은색 · 연합 파랑) + 이름 + 장수 n명 (적은 ?) + 밑줄,
        /// 카드 = 왼쪽 세로 미니맵 (깃발의 맵 + 수비 배치, 내 깃발이면 오른쪽 위 [수비진형]) · 오른쪽 위에서 아래로 매복 · 함정 칩 / 생산 /시간 (곡식 · 엽전 두 줄) / 창고 (두 줄) + [거두기].
        /// 적: 미니맵 수비 쪽 절반 회색 + "?" · 매복 · 함정 · 장수 "?" · 생산 · 창고는 보임. 연합: 다 보이고 [거두기] 없음.
        /// </summary>
        /// <param name="supplyNeed">공격 준비 (적 카드, 2026-12-06 사용자): 있으면 오른쪽 빈 곳에 셋째 열 (얇은 구분선) = 승리 조건 · 패배 조건 · 30분 뒤 · 필요 곡식 N / 가진 곡식 (모자라면 빨강) + ⓘ.</param>
        public static void FlagCard(GameApp app, RectTransform root, Transform parent, TerritoryOwner o, Kind kind, System.Action close, System.Action onCollect = null, System.Action onMap = null, string name = null, System.Action onRefill = null,
            long? supplyNeed = null)
        {
            var ctx = app.Context;
            var fd = ctx.Territory?.Flags;
            long now = ctx.Clock.UtcNow.ToUnixTimeSeconds();
            var ids = TerritoryFlags.GeneralsOf(o);
            bool hide = kind == Kind.Enemy;
            Color color = kind == Kind.Mine ? MineGreen : kind == Kind.Enemy ? EnemyRed : AllyBlue;

            // 제목 줄
            var top = Ui.Row(parent, "FlagTitle", 64, 12);
            top.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            top.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            FlagIcon(top, color, 50);
            string title = name ?? (kind == Kind.Mine ? ctx.T("ui.flagCard.mine") : ctx.DisplayName(o.OwnerAccountId) + (o.OwnerAllianceName != null ? "  [" + o.OwnerAllianceName + "]" : ""));
            var tl = Ui.Label(top, title, 32, TextAnchor.MiddleLeft);
            tl.fontStyle = FontStyle.Bold; tl.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(tl, 64, tl.preferredWidth + 6).flexibleWidth = 0;
            var gn = Ui.Label(top, ctx.T("ui.flagCard.generals", hide ? "?" : ids.Count.ToString()), 24, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.Size(gn, 64, -1, -1, 1);
            if (UnderAttack(ctx, o)) Chip(top, ctx.T("ui.siege.underAttack"), Palette.Danger, 40, 20);
            if (onMap != null)
            {
                var go = Ui.Button(top, "", onMap, 60, Palette.Button, 22);
                Ui.Size(go, 60, 72).flexibleWidth = 0;
                go.GetComponentInChildren<Text>().gameObject.SetActive(false);
                var gi = Ui.Rect(go.transform, "Icon");
                gi.anchorMin = gi.anchorMax = new Vector2(0.5f, 0.5f); gi.sizeDelta = new Vector2(42, 42);
                var gimg = Ui.Background(gi, Palette.Text); gimg.sprite = SegmentArt.Icon("ico.territory"); gimg.preserveAspect = true; gimg.raycastTarget = false;
            }
            var under = Ui.Rect(parent, "Underline");
            Ui.Size(under, 3);
            Ui.Background(under, new Color(color.r, color.g, color.b, 0.75f)).raycastTarget = false;

            // 카드: 미니맵 | 정보
            const float MiniW = 216f;
            string mapId = CrowdSorties.MapOf(fd, o);
            var board = o.Defense?.Board;
            var field = FlagField.Of(ctx, mapId, hide ? null : FlagField.DefenderSpecs(ctx, board?.Places));
            float miniH = MiniW * (float)(field.D / field.W).ToDisplayDouble();
            var card = Ui.Row(parent, "FlagCard", miniH + 28f, 22);
            var ch = card.GetComponent<HorizontalLayoutGroup>();
            ch.childForceExpandWidth = false; ch.childAlignment = TextAnchor.UpperLeft; ch.padding = new RectOffset(14, 18, 14, 14);
            var cbg = Ui.Background(card, Palette.Card); cbg.sprite = UiShapes.Rounded(18); cbg.type = Image.Type.Sliced;
            var mini = MiniMap(ctx, card, field, board, hide, MiniW);
            if (kind == Kind.Mine)
            {
                // 지도 가운데 · 왼쪽 ⇄ (2026-12-06 사용자: 수비진형 화면의 [⇄ 맵 바꾸기] 칩과 같은 모양)
                var bb = Ui.Button(mini.Box, "⇄ " + ctx.T("ui.flagCard.defense"), () => { close?.Invoke(); app.Show(new FlagBoardScreen(o)); }, 48, new Color(0.10f, 0.10f, 0.12f, 0.85f), 21);
                var bt = bb.GetComponentInChildren<Text>();
                bt.color = Color.white;
                var br = (RectTransform)bb.transform;
                var ble = bb.GetComponent<LayoutElement>(); if (ble != null) ble.ignoreLayout = true;
                br.anchorMin = br.anchorMax = br.pivot = new Vector2(0.5f, 0.5f); br.sizeDelta = new Vector2(bt.preferredWidth + 36f, 48f); br.anchoredPosition = Vector2.zero;
                if (UnderAttack(ctx, o)) Ui.SetEnabled(bb, false);
            }
            else
            {
                // 맵 이름 칩 (아래)
                var mc = Chip(mini.Box, FlagMaps.Name(ctx, mapId), new Color(0.08f, 0.08f, 0.10f, 0.85f), 36, 18);
                var le = mc.GetComponent<LayoutElement>(); if (le != null) le.ignoreLayout = true;
                mc.anchorMin = mc.anchorMax = mc.pivot = new Vector2(0.5f, 0f); mc.anchoredPosition = new Vector2(0f, 8f);
                mc.sizeDelta = new Vector2(Mathf.Min(MiniW - 12f, mc.GetComponentInChildren<Text>().preferredWidth + 24f), 36f);
            }

            bool rules = kind == Kind.Enemy && supplyNeed.HasValue;
            float rightW = rules ? 270f : -1f, rightFlex = rules ? 0f : 1f; // 셋째 열이 있으면 정보 열은 내용 너비만
            var right = Ui.Rect(card, "Info");
            Ui.Size(right, miniH, rightW, -1, rightFlex);
            Ui.Column(right, 8, 0).childAlignment = TextAnchor.UpperLeft;
            // 매복 · 함정 칩
            int traps = board?.Traps?.Count ?? 0, ambush = 0;
            if (board?.Places != null) foreach (var p in board.Places) if (p.Ambush || p.AmbushPoint > 0) ambush++;
            var chips = Ui.Row(right, "Chips", 44, 8);
            chips.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            chips.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            Chip(chips, ctx.T("ui.terr.chipAmbush", hide ? "?" : ambush.ToString()), ChipGray, 42, 20);
            Chip(chips, ctx.T("ui.terr.chipTrap", hide ? "?" : traps.ToString()), ChipGray, 42, 20);
            // 생산 /시간
            Head(right, ctx.T("ui.flagCard.produce"));
            if (fd != null) foreach (var kv in fd.IncomePerHour) Ui.Size(Icons.Value(ctx, right, kv.Key, Ui.Compact(kv.Value, 1000), 36f, 26), 40);
            float rh = 44f + 40f + (fd != null ? fd.IncomePerHour.Count * 48f : 0f) + 40f + 96f; // 칩 · 생산 · 창고 높이 (카드 높이 맞춤)
            // 병력 + [충원] (R-194 · R-195, 2026-12-06 사용자: 징수 위 · 내 병력 안에서): 깃발 병력 지금 / 통솔 한도. 채울 것(한도 · 집 예비)이 없으면 비활성
            if (kind == Kind.Mine && onRefill != null)
            {
                long tn = 0, tf = 0;
                foreach (var g in ids) { var (n1, f1) = TerritoryFlags.TroopsOf(ctx.Defs, o, g); tn += n1; tf += f1; }
                bool full = tn >= tf;
                bool canFill = TerritoryFlags.RefillPlan(ctx.Defs, ctx.State, o).Count > 0;
                Head(right, ctx.T("ui.flagCard.troops"));
                var trow = Ui.Row(right, "Troops", 76, 10);
                trow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                trow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                var tv = Ui.Label(trow, tn.ToString("N0") + " / " + tf.ToString("N0"), 26, TextAnchor.MiddleLeft, full ? Palette.Good : Palette.Text);
                tv.fontStyle = FontStyle.Bold; tv.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(tv, 76, -1, -1, 1);
                var refill = Ui.PrimaryButton(trow, ctx.T("ui.flagCard.refill"), onRefill, 76, 26);
                Ui.Size(refill, 76, 150).flexibleWidth = 0;
                Ui.SetPrimaryEnabled(refill, canFill && !UnderAttack(ctx, o));
                rh += 40f + 84f;
                if (TerritoryFlags.HasCopyCorps(o))
                {
                    // 예전 사본 깃발 (R-195 전 파견): 인원을 바꿀 수 없음 — 회수 뒤 다시 보내면 집 병력으로
                    var copyHint = Ui.Label(right, ctx.T("ui.flagCard.copyHint"), 19, TextAnchor.UpperLeft, Palette.TextDim);
                    copyHint.raycastTarget = false;
                    Ui.Size(copyHint, 52);
                    rh += 58f;
                }
            }
            if (rh > miniH) { Ui.Size(card, rh + 28f); Ui.Size(right, rh, rightW, -1, rightFlex); }
            // 창고 + [거두기]
            Head(right, ctx.T("ui.flagCard.store")); // 깃발을 뺏겨도 창고는 이전 주인에게 (TerritoryLedger.Capture) — "빼앗음"이라 쓰지 않음
            var store = o.Pending ?? (fd != null ? fd.Accrued(o.CollectedUnixSeconds > 0 ? o.CollectedUnixSeconds : o.SinceUnixSeconds, now) : null);
            var srow = Ui.Row(right, "Store", 88, 10);
            srow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            srow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var scol = Ui.Rect(srow, "Values");
            Ui.Size(scol, 88, -1, -1, 1);
            Ui.Column(scol, 4, 0).childAlignment = TextAnchor.MiddleLeft;
            bool any = false;
            if (fd != null)
                foreach (var kv in fd.IncomePerHour)
                {
                    long v = store != null && store.TryGetValue(kv.Key, out var sv) ? sv : 0;
                    any |= v > 0;
                    Ui.Size(Icons.Value(ctx, scol, kv.Key, Ui.Compact(v, 1000), 36f, 26, v > 0 ? Palette.Good : Palette.TextDim), 40);
                }
            if (kind == Kind.Mine && onCollect != null)
            {
                var collect = Ui.PrimaryButton(srow, ctx.T("ui.flagCard.collect"), onCollect, 76, 26);
                Ui.Size(collect, 76, 150).flexibleWidth = 0;
                Ui.SetPrimaryEnabled(collect, any);
            }
            if (rules) RulesColumn(ctx, card, Mathf.Max(miniH, rh), supplyNeed.Value);
        }

        /// <summary>
        /// 적 깃발 카드 셋째 열 (공격 준비, 2026-12-06 사용자 "미니맵은 미니맵이고, 우측 빈 곳에"): 얇은 구분선 | 승리 조건 · 패배 조건 · "지면 30분 뒤 다시 공격" ·
        /// 필요 곡식 N / 가진 곡식 (모자라면 빨강) + ⓘ (따로 있던 조건 카드 · 가져갈 곡식 카드 대신).
        /// </summary>
        private static void RulesColumn(GameContext ctx, RectTransform card, float h, long need)
        {
            var div = Ui.Rect(card, "Divider");
            Ui.Size(div, h, 2, -1, 0);
            Ui.Background(div, new Color(0.16f, 0.13f, 0.10f, 0.22f)).raycastTarget = false;
            var col = Ui.Rect(card, "Rules");
            Ui.Size(col, h, -1, -1, 1);
            Ui.Column(col, 6, 0).childAlignment = TextAnchor.UpperLeft;
            Line(ctx.T("ui.rules.win"), MineGreen, ctx.T("ui.rules.winWhat"));
            Line(ctx.T("ui.rules.lose"), EnemyRed, ctx.T("ui.rules.loseWhat"));
            if (ctx.Territory?.Flags != null)
            {
                var retry = Ui.Label(col, ctx.T("ui.rules.retry", ctx.Territory.Flags.ProtectSeconds / 60), 20, TextAnchor.UpperLeft, Palette.TextDim);
                retry.raycastTarget = false;
                Ui.Size(retry, 56);
            }
            // 필요 곡식 + ⓘ
            var head = Ui.Row(col, "SupplyHead", 40, 8);
            head.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            head.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var hl = Ui.Label(head, ctx.T("ui.sortie.supplyNeed"), 21, TextAnchor.MiddleLeft, Palette.TextDim);
            hl.fontStyle = FontStyle.Bold; hl.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(hl, 40, hl.preferredWidth + 4).flexibleWidth = 0;
            string tip = ctx.T("ui.sortie.info.supply");
            var info = Ui.SmallInfo(head, anchor => Ui.TextTip((RectTransform)anchor.GetComponentInParent<Canvas>().rootCanvas.transform, anchor, tip), 34);
            Ui.Size(info, 34, 34).flexibleWidth = 0;
            long owned = ctx.Resource(ResourceIds.Supply);
            bool shortOf = owned < need;
            Ui.Size(Icons.Value(ctx, col, ResourceIds.Supply, Ui.Compact(need, 1000) + Ui.Colored(" / " + Ui.Compact(owned, 1000), shortOf ? Palette.Bad : Palette.TextDim), 36f, 26, shortOf ? Palette.Bad : Palette.Text), 42);

            void Line(string chip, Color color, string what)
            {
                var r = Ui.Row(col, "Line", 44, 10);
                r.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                r.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                Chip(r, chip, color, 38, 19);
                var w = Ui.Label(r, what, 22, TextAnchor.MiddleLeft);
                w.fontStyle = FontStyle.Bold; w.raycastTarget = false;
                Ui.Size(w, 44, -1, -1, 1);
            }
        }

        private static void Head(Transform parent, string text)
        {
            var h = Ui.Label(parent, text, 21, TextAnchor.LowerLeft, Palette.TextDim);
            h.fontStyle = FontStyle.Bold;
            Ui.Size(h, 32);
        }

        /// <summary>
        /// 미니맵 (공용): 깃발의 맵 (위 = 수비 · 깃발 쪽) + 수비 배치 (장수 자리 점 · 함정 · 매복 지점). hide = 수비 쪽 절반을 회색으로 덮고 "?".
        /// </summary>
        public static FieldBox MiniMap(GameContext ctx, Transform parent, FlagField f, DefenseBoard board, bool hide, float width)
        {
            var fb = FieldBox.Make(parent, f, width, 0f, 1f, "Mini");
            var frame = Ui.Fill(Ui.Rect(fb.Box, "Frame"));
            var fi = frame.gameObject.AddComponent<Image>();
            fi.sprite = UiKit.Ring(10, 3); fi.type = Image.Type.Sliced; fi.fillCenter = false; fi.color = new Color(0.10f, 0.08f, 0.06f, 0.9f); fi.raycastTarget = false;
            if (hide)
            {
                var fog = Ui.Rect(fb.Box, "Fog");
                fog.anchorMin = new Vector2(0f, 0.5f); fog.anchorMax = Vector2.one; fog.offsetMin = fog.offsetMax = Vector2.zero;
                Ui.Background(fog, new Color(0.32f, 0.32f, 0.34f, 0.86f)).raycastTarget = false;
                var q = Ui.Label(fog, "?", Mathf.RoundToInt(width * 0.4f), TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.85f));
                q.font = Ui.TitleFont; q.fontStyle = FontStyle.Bold; q.raycastTarget = false; Ui.Fill(q.rectTransform);
                return fb;
            }
            float dot = Mathf.Max(10f, width * 0.07f);
            if (board?.Places != null)
                foreach (var p in board.Places)
                {
                    var at = fb.Pos(f.Cell(CrowdBattle.Enemy, p.Row, p.Col));
                    if (p.AmbushPoint > 0 && board.AmbushPoints != null && p.AmbushPoint <= board.AmbushPoints.Count)
                    {
                        var pt = board.AmbushPoints[p.AmbushPoint - 1];
                        at = fb.Pos(new Vec(pt.X, pt.Y));
                    }
                    var d = fb.At(at, new Vector2(dot * 1.6f, dot), "Unit");
                    var di = Ui.Background(d, StanceColor(p.Stance)); di.sprite = UiShapes.Rounded(Mathf.Max(2, Mathf.RoundToInt(dot * 0.4f))); di.type = Image.Type.Sliced; di.raycastTarget = false;
                }
            if (board?.Traps != null)
                foreach (var t in board.Traps) TrapIcon(fb.At(fb.Pos(new Vec(t.X, t.Y)), new Vector2(dot, dot), "Trap"), t.Kind, dot);
            if (board?.AmbushPoints != null)
                for (int i = 0; i < board.AmbushPoints.Count; i++)
                {
                    var pt = board.AmbushPoints[i];
                    bool used = board.Places != null && board.Places.Exists(x => x.AmbushPoint == i + 1);
                    if (used) continue; // 쓰는 지점은 부대 점이 그 자리에
                    PointIcon(fb.At(fb.Pos(new Vec(pt.X, pt.Y)), new Vector2(dot, dot), "Point"), i + 1, false, dot);
                }
            return fb;
        }
    }

    /// <summary>부대 판 (공용) 내용.</summary>
    internal sealed class CorpsSheetSpec
    {
        public string Title;
        public string GeneralId;
        /// <summary>못 나가는 까닭 (흐린 부대, 빨간 글). null = 나갈 수 있음.</summary>
        public string Tag;
        public bool Commander;
        /// <summary>★ 총대장 단추 (null = 단추 없음).</summary>
        public System.Action OnCommander;
        /// <summary>[장수 바꾸기 ▾] 고르기 목록 (null = 단추 없음).</summary>
        /// <summary>(장수 id, 꼬리표 · 못 넣는 까닭, 됨, 고름) — 공용 장수 고르기 판 <see cref="GeneralPicker"/>.</summary>
        public System.Func<List<(string gid, string note, bool enabled, System.Action pick)>> ChangeItems;
        public string NoChangeText;
        /// <summary>[빼기] (null = 단추 없음).</summary>
        public System.Action OnRemove;
        /// <summary>판 아래쪽에 더 붙일 칸 (수비진형 자세 · 매복 등): (판, 닫기).</summary>
        public System.Action<RectTransform, System.Action> Extra;
        /// <summary>[빼기] 옆 단추 (자리 옮기기 등): (글, 누름).</summary>
        public (string label, System.Action act)? Side;
        public float Height = 520f;
        /// <summary>카드에서 부대를 바꾸거나 바로 치료한 뒤 (R-189): 판을 닫고 부름 — 화면 다시 그리기 · 판 다시 열기. null이면 닫기만.</summary>
        public System.Action OnChanged;
    }

    /// <summary>
    /// 부대 판 (공용, 아래에서 올라옴, R-174 고른 군단 판에서 뽑음): 장수 [장수 바꾸기 ▾] · ★ 총대장 / 그 장수 부대 요약 (병종 그림 · 병종 · 인원 · 진형) /
    /// 더 붙일 칸 (수비진형: 자세 · 매복) / [빼기] [닫기]. 군단 편성 · 출진판 · 수비진형이 같이 쓴다.
    /// </summary>
    internal static class CorpsSheet
    {
        public static (RectTransform card, System.Action close) Open(GameContext ctx, RectTransform root, CorpsSheetSpec s, CorpsComposition comp)
        {
            var g = ctx.State.FindGeneral(s.GeneralId);
            // 카드 높이만큼 (장수 · 병종 칸 256 + 진형 줄 104 + 여백) — 예전 장수 줄 · 부대 요약 줄 자리 대신
            var (card, close) = Ui.BottomSheet(root, s.Title, s.Height + 230f);
            Ui.Column(card, 12, 0);
            // 단추 줄: 못 나가는 까닭 (빨간 글) · [장수 ▾] · ★ 총대장
            var gRow = Ui.Row(card, "General", 70, 12);
            gRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            // 까닭이 없으면 단추들이 줄을 나눠 채움 (2026-12-06 캡처: 왼쪽이 비어 보임)
            bool hasTag = s.Tag != null;
            if (hasTag)
            {
                var why = Ui.Label(gRow, Ui.Colored(s.Tag, Palette.Bad), 26);
                why.fontStyle = FontStyle.Bold;
                Ui.Size(why, 70, -1, -1, 1);
            }
            if (s.ChangeItems != null)
            {
                var change = Ui.SecondaryButton(gRow, ctx.T("ui.formation.changeGeneral") + " ▾", null, 70, 24);
                Ui.Size(change, 70, 190).flexibleWidth = hasTag ? 0 : 1;
                change.onClick.AddListener(() =>
                {
                    var items = s.ChangeItems();
                    if (items == null || !items.Exists(x => x.enabled)) { Toast.Show(s.NoChangeText ?? ctx.T("ui.formation.noFreeGeneral"), bad: true); return; }
                    GeneralPicker.Open(ctx, root, ctx.T("ui.army.changeTitle"), items); // 공용 장수 고르기 판 (같은 카드)
                });
            }
            if (s.OnCommander != null || s.Commander)
            {
                var star = s.Commander ? Ui.PrimaryButton(gRow, "★ " + ctx.T("ui.board.commander"), () => { }, 70, 24) : Ui.SecondaryButton(gRow, "☆ " + ctx.T("ui.board.commander"), () => s.OnCommander?.Invoke(), 70, 24);
                Ui.Size(star, 70, 170).flexibleWidth = hasTag ? 0 : 1;
            }

            // [부대] 탭과 같은 장수 부대 카드 (2026-12-06 사용자 "부대 세그먼트에 카드가 있는데 왜 재활용 안 하지?"): 병종 · 인원 · 진형 · 부상(누르면 치료)
            if (g != null) UnitsTabView.UnitCard(ctx, root, card, g, UnitsTabView.BusyOf(ctx, g), () => { close(); s.OnChanged?.Invoke(); });

            s.Extra?.Invoke(card, close);

            // 빼기 · (옆 단추) · 닫기
            var aRow = Ui.Row(card, "Actions", 72, 12);
            if (s.OnRemove != null) Ui.Size(Ui.SecondaryButton(aRow, "✕ " + ctx.T("ui.formation.removeCorps"), () => { close(); s.OnRemove(); }, 72, 26), 72, -1, -1, 1);
            if (s.Side.HasValue) { var sd = s.Side.Value; Ui.Size(Ui.SecondaryButton(aRow, sd.label, () => { close(); sd.act(); }, 72, 26), 72, -1, -1, 1); }
            Ui.Size(Ui.PrimaryButton(aRow, ctx.T("ui.common.close"), close, 72, 26), 72, -1, -1, 1);
            return (card, close);
        }
    }
}
