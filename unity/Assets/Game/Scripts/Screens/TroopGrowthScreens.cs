using System.Collections.Generic;
using Game.Campaign.Roster;
using Game.Data.Defs;
using Game.Economy;
using Game.Flow;
using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;
using Text = UnityEngine.UI.Text;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 부대 관리 탭 (시안 06, troop-growth.md, R-52): 부대마다 병종 그림, 병력(+반투명 부상)·훈련도·사기 게이지, [훈련]·[충원] 버튼,
    /// 병종 ⓘ 설명.
    /// 2026-12-31 사용자 확정 시안 (R-204 · R-207, troops.md 0장): 위에서 계열(보병 · 창병 · 궁병 · 기병 · 특수병)을 고르면 그 계열의 **가진 병종만** 같은 모양의 카드로 —
    /// 기본병은 0명이어도 늘, 승급병은 그 아래 들여 선으로 잇는다. 수치와 버튼은 모든 카드에 바로 보인다.
    /// 이름 옆 [승급 ›]을 누르면 승급 화면에서 갈래와 인원을 정한다 (갈래 · 단계 수는 troopGrowth.json promotions 그대로, 몇 개든). 3단계는 2단계 병종의 승급 화면에서 처음 보인다.
    /// 바꾸는 것은 모두 행동(unit.train·conscript·recruit·heal·promote)이라 온라인이면 서버도 같은 규칙.
    /// </summary>
    public sealed class TroopGrowthTabView : ITabView
    {
        /// <summary>[충원] 한 번에 늘리는 병력 (시안 06: +500).</summary>
        private const long RefillStep = 500;
        /// <summary>승급할 인원 조절 단위 (사용자 결정 2026-11-14: 100명).</summary>
        internal const long PromoteStep = 100;
        private const float CardHeight = 252f, Indent = 48f, Spacing = 14f, ListWidth = 1030f;
        /// <summary>계열 고르기의 특수병 칸.</summary>
        private const string SpecialLine = "special";
        /// <summary>카드 테두리 (2026-12-31 사용자 "테두리 있는 게 가독성이 좋다, 병종을 카드 느낌으로"): 2단계 = 구리색, 3단계부터 = 먹색, 기본 · 특수병 = 뿌리 선과 같은 회갈색.</summary>
        private static readonly Color Tier2Color = new Color(0.52f, 0.35f, 0.11f);
        private const float Edge = 4f;
        private static readonly Color LineColor = new Color(0.47f, 0.43f, 0.37f);

        /// <summary>다음에 그릴 때 목록 대신 열 승급 화면 (그 부대 id). 한 번 그리면 지운다.</summary>
        private static string _promoteUnit;
        /// <summary>승급 화면에서 고른 인원 ("부대|병종" → 인원). 목록에서 새로 열면 지운다.</summary>
        private static readonly Dictionary<string, long> Amounts = new Dictionary<string, long>();

        /// <summary>지금 보는 계열 (기본 병종 id 또는 special). null이면 첫 계열.</summary>
        private static string _line;

        /// <summary>다음 탭 그리기에서 보일 계열 (캡처 도구용).</summary>
        internal static void Prepare(string line) => _line = line;

        /// <summary>메인 화면 부대 관리 탭에서 그 부대의 승급 화면을 연다 (fresh면 고른 인원을 처음으로).</summary>
        public static void OpenPromote(GameApp app, string unitId, bool fresh = true)
        {
            PreparePromote(unitId, fresh);
            app.ShowMain("troop");
        }

        /// <summary>다음 탭 그리기에서 승급 화면이 열리게만 한다 (캡처 도구용).</summary>
        public static void PreparePromote(string unitId, bool fresh = true)
        {
            if (fresh) Amounts.Clear();
            _promoteUnit = unitId;
        }

        public void Build(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            string promote = _promoteUnit;
            _promoteUnit = null;
            if (promote != null && ctx.State.FindUnit(promote) != null) { TroopPromoteView.Build(app, root, promote, Amounts); return; }

            var list = Ui.ScrollList(root, "Units", (int)Spacing, 25);
            Ui.Fill((RectTransform)list.parent.parent);
            var flags = TerritoryTabView.TroopsOnFlags(ctx);
            Ui.HeaderRow(list, ctx.T("ui.tab.troop"), null);
            if (Game.Flow.Upkeep.On(ctx.Defs)) UpkeepLines(ctx, list);
            var growth = ctx.Defs.TroopGrowth;
            if (_line != SpecialLine && !Known(growth, _line)) _line = growth.Basics.Count > 0 ? growth.Basics[0].Troop : SpecialLine;
            ScrollMemory.Keep(list, "troops." + _line);
            LineTabs(app, list, flags);
            if (_line == SpecialLine) SpecialCards(app, root, list, flags);
            else LineCards(app, root, list, _line, flags);
            if (TourDismiss != null) { string tid = TourDismiss; TourDismiss = null; DismissSheet(app, root, tid); }
        }

        /// <summary>
        /// 유지비 줄 (R-176): "하루 곡식 −N · N일 버팀" (3일 미만이면 빨강), 굶는 중이면 "곡식이 바닥났습니다 — N시간 뒤 병사가 떠납니다",
        /// 최근 3일 안에 병사가 떠났으면 그 알림.
        /// </summary>
        private static void UpkeepLines(GameContext ctx, RectTransform list)
        {
            var s = ctx.State;
            long now = ctx.Clock.UtcNow.ToUnixTimeSeconds();
            long daily = Game.Flow.Upkeep.DailyOf(ctx.Defs, s), days = Game.Flow.Upkeep.DaysLeft(ctx.Defs, s);
            // 두 줄 (2026-12-01 사용자): "병력 일일 소비량 : [곡식] 41.5K" / "곡식 바닥까지 : 26일" (3일 미만 빨강, 굶는 중이면 이탈까지 남은 시간)
            var first = Ui.Row(list, "UpkeepDaily", 40, 10);
            first.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
            first.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var fl = Ui.Label(first, ctx.T("ui.upkeep.dailyLabel"), 24, TextAnchor.MiddleLeft, Palette.TextDim);
            fl.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(fl, 40, fl.preferredWidth).flexibleWidth = 0;
            Icons.Value(ctx, first, ResourceIds.Supply, Ui.Compact(daily, 1000), 30, 24, Palette.Text);
            string text;
            Color color;
            if (s.StarveSinceUnixSeconds > 0)
            {
                long start = s.StarveSinceUnixSeconds + ctx.Defs.Campaign.UpkeepGraceHours * Game.Flow.Upkeep.Hour;
                long k = now < start ? 1 : (now - start) / Game.Flow.Upkeep.Day + 1;
                long next = start + k * Game.Flow.Upkeep.Day;
                text = ctx.T("ui.upkeep.starving", System.Math.Max(1, (next - now + Game.Flow.Upkeep.Hour - 1) / Game.Flow.Upkeep.Hour));
                color = Palette.Bad;
            }
            else
            {
                text = days < 0 ? ctx.T("ui.upkeep.none") : ctx.T("ui.upkeep.daysLeft", days.ToString("N0"));
                color = days >= 0 && days < 3 ? Palette.Bad : Palette.TextDim;
            }
            Ui.Size(Ui.Label(list, text, 24, TextAnchor.MiddleLeft, color), 36);
            if (s.DesertedAtUnixSeconds > 0 && now - s.DesertedAtUnixSeconds < 3 * Game.Flow.Upkeep.Day)
                Ui.Size(Ui.Label(list, ctx.T("ui.upkeep.deserted", s.DesertedTroops.ToString("N0")), 22, TextAnchor.MiddleLeft, Palette.Bad), 36);
        }

        /// <summary>그 병종 묶음. 아직 없으면 0명짜리 빈 것 (세이브에는 넣지 않음 — 보충할 때 만든다).</summary>
        private static UnitState PoolOrEmpty(GameContext ctx, string troopType) =>
            Army.Pool(ctx.State, troopType) ?? new UnitState { UnitId = troopType, TroopType = troopType, Morale = ctx.Defs.Campaign.MoraleBase };

        private static bool Known(TroopGrowthRules growth, string basic)
        {
            foreach (var b in growth.Basics) if (b.Troop == basic) return true;
            return false;
        }

        /// <summary>화면 계열에 없는 병종인데 병사가 있는 것 (투석기 · 배): 특수병 계열 끝에.</summary>
        private static List<TroopSlotDef> Others(GameContext ctx)
        {
            var growth = ctx.Defs.TroopGrowth;
            var known = new HashSet<string>();
            foreach (var b in growth.Basics) foreach (var t in Line(ctx, b.Troop)) known.Add(t);
            foreach (var s in growth.Specials) if (s.Troop != null) known.Add(s.Troop);
            var list = new List<TroopSlotDef>();
            foreach (var u in ctx.State.Units)
                if (!known.Contains(u.TroopType) && u.Troops + u.Wounded > 0) list.Add(TroopSlotDef.Of(ctx.Defs, u.TroopType));
            return list;
        }

        /// <summary>그 병종과 거기서 승급으로 닿는 병종 모두 (몇 갈래 · 몇 단계든, 한 번씩만).</summary>
        private static List<string> Line(GameContext ctx, string troopType)
        {
            var line = new List<string> { troopType };
            for (int i = 0; i < line.Count; i++)
                foreach (var p in ctx.Defs.TroopGrowth.Promotions) if (p.From == line[i] && !line.Contains(p.To)) line.Add(p.To);
            return line;
        }

        /// <summary>가진 병종 = 묶음이 있거나 (전투로 0명이 되어도 다시 보충할 수 있게) 깃발에 나가 있음.</summary>
        private static bool Owned(GameContext ctx, string troopType, Dictionary<string, long> flags) => Army.Pool(ctx.State, troopType) != null || flags.ContainsKey(troopType);

        /// <summary>계열 고르기: 이름 · 전체 병력 (깃발에 나간 병사까지), 부상병이 있으면 빨간 점. 고른 칸은 먹색.</summary>
        private static void LineTabs(GameApp app, RectTransform list, Dictionary<string, long> flags)
        {
            var ctx = app.Context;
            var growth = ctx.Defs.TroopGrowth;
            var row = Ui.Row(list, "Lines", 96, 10);
            void Tab(string id, string name, IEnumerable<string> troops)
            {
                long total = 0, wounded = 0;
                foreach (var t in troops)
                {
                    var u = Army.Pool(ctx.State, t);
                    if (u != null) { total += u.Troops; wounded += u.Wounded; }
                    if (flags.TryGetValue(t, out long f)) total += f;
                }
                bool on = id == _line;
                var box = Ui.Rect(row, "Line_" + id);
                Ui.Size(box, 96, -1, -1, 1);
                var bg = Ui.Round(Ui.Background(box, on ? Palette.Text : Palette.Card));
                var ink = on ? Palette.TextOn(Palette.Text) : Palette.Text;
                var n = Ui.Label(Ui.Place(Ui.Rect(box, "Name"), 0, 12, LineTabWidth(growth), 40), name, 28, TextAnchor.MiddleCenter, ink);
                n.fontStyle = FontStyle.Bold;
                var c = Ui.Label(Ui.Place(Ui.Rect(box, "Count"), 0, 52, LineTabWidth(growth), 32), Ui.Compact(total, 1000), 22, TextAnchor.MiddleCenter, on ? ink : Palette.TextDim);
                foreach (var t in new[] { n, c }) { Ui.Fill(t.rectTransform); t.raycastTarget = false; }
                if (wounded > 0) RedDot(box, -10f, -10f);
                var b = box.gameObject.AddComponent<UnityEngine.UI.Button>();
                b.targetGraphic = bg;
                b.onClick.AddListener(() =>
                {
                    if (id == _line) return;
                    Sfx.Play("click", 0.5f);
                    _line = id;
                    app.ShowMain("troop");
                });
            }
            foreach (var b in growth.Basics) Tab(b.Troop, FormationTabView.TroopName(ctx, b.Troop), Line(ctx, b.Troop));
            var special = new List<string>();
            foreach (var s in growth.Specials) if (s.Troop != null) special.Add(s.Troop);
            foreach (var s in Others(ctx)) special.Add(s.Troop);
            Tab(SpecialLine, ctx.T("ui.troops.special"), special);
        }

        private static float LineTabWidth(TroopGrowthRules growth) => (ListWidth - 10f * growth.Basics.Count) / (growth.Basics.Count + 1);

        /// <summary>오른쪽 위 빨간 점 (탭 버튼의 알림 점과 같은 색).</summary>
        private static void RedDot(RectTransform box, float x, float y)
        {
            var dot = Ui.Rect(box, "Dot");
            dot.anchorMin = dot.anchorMax = dot.pivot = new Vector2(1f, 1f);
            dot.sizeDelta = new Vector2(16f, 16f);
            dot.anchoredPosition = new Vector2(x, y);
            var img = Ui.Background(dot, Palette.Seal);
            img.sprite = UiShapes.Circle;
            img.raycastTarget = false;
        }

        /// <summary>
        /// 한 계열의 카드: 기본병 (늘) 아래에 가진 승급병을 들여 선으로 잇는다. 여러 갈래에서 갈 수 있는 병종(3단계)은 하나뿐이라
        /// 처음 승급해 온 갈래 → 데이터의 부모 → 가진 다른 갈래 → 기본병 차례로 붙일 곳을 고른다.
        /// </summary>
        private static void LineCards(GameApp app, RectTransform root, RectTransform list, string basic, Dictionary<string, long> flags)
        {
            var ctx = app.Context;
            var promotions = ctx.Defs.TroopGrowth.Promotions;
            var owned = new List<string>();
            foreach (var t in Line(ctx, basic)) if (t != basic && Owned(ctx, t, flags)) owned.Add(t);
            string Host(string troop)
            {
                bool From(string f)
                {
                    if (f == null || (f != basic && !owned.Contains(f))) return false;
                    foreach (var p in promotions) if (p.To == troop && p.From == f) return true;
                    return false;
                }
                string first = Army.Pool(ctx.State, troop)?.ParentUnitId, parent = ctx.Defs.TroopTypes[troop].Parent;
                if (From(first)) return first;
                if (From(parent)) return parent;
                foreach (var p in promotions) if (p.To == troop && From(p.From)) return p.From;
                return basic;
            }
            float y = 0f;
            void Add(string troop, int depth, float parentBottom)
            {
                float top = y, h = Card(app, root, list, PoolOrEmpty(ctx, troop), depth, top - parentBottom);
                float bottom = top + h;
                y = bottom + Spacing;
                foreach (var c in owned) if (Host(c) == troop) Add(c, depth + 1, bottom);
            }
            Add(basic, 0, 0f);
        }

        /// <summary>특수병 계열: 네 병종 모두 늘 같은 카드 (기본병처럼 0명이어도, 승급 없음 — R-208). 표에 없는 병종(투석기 · 배)은 가진 것만.</summary>
        private static void SpecialCards(GameApp app, RectTransform root, RectTransform list, Dictionary<string, long> flags)
        {
            var ctx = app.Context;
            foreach (var s in ctx.Defs.TroopGrowth.Specials) if (s.Troop != null) Card(app, root, list, PoolOrEmpty(ctx, s.Troop), 0, 0f);
            foreach (var s in Others(ctx)) if (Owned(ctx, s.Troop, flags)) Card(app, root, list, PoolOrEmpty(ctx, s.Troop), 0, 0f);
        }

        private static Text Put(RectTransform box, string text, float x, float y, float w, float h, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            var t = Ui.Label(Ui.Place(Ui.Rect(box, "Text"), x, y, w, h), text, size, anchor, color);
            Ui.Fill(t.rectTransform);
            t.raycastTarget = false;
            return t;
        }

        /// <summary>행동 뒤 다시 그리기 (보던 계열 · 스크롤 자리는 그대로).</summary>
        private static void Redraw(GameApp app, string unitId) => app.ShowMain("troop");

        /// <summary>
        /// 병종 카드 하나. depth만큼 들여쓰고 왼쪽 선으로 부모 카드(gap = 부모 아래 끝에서 이 카드 위까지)와 잇고, 테두리로 카드 하나하나를 또렷하게 한다.
        /// 단계 글씨는 두지 않는다 (2026-12-31 사용자 "뿌리 표시가 있는데 단계 표시가 왜 필요하냐"). 돌려주는 값 = 카드 높이 (테두리까지).
        /// </summary>
        private static float Card(GameApp app, RectTransform root, RectTransform list, UnitState u, int depth, float gap)
        {
            var ctx = app.Context;
            var growth = new TroopGrowthService(ctx.Defs);
            var troops = new TroopService(ctx.Defs);
            string id = u.UnitId;
            float dx = Indent * depth, height = CardHeight + Edge * 2f;
            var holder = Ui.Rect(list, id);
            Ui.Size(holder, height);
            if (depth > 0)
            {
                float lx = dx - Indent + 18f, mid = height / 2f;
                Ui.Background(Ui.Place(Ui.Rect(holder, "TreeV"), lx, -gap, 5, gap + mid), LineColor).raycastTarget = false;
                Ui.Background(Ui.Place(Ui.Rect(holder, "TreeH"), lx, mid - 2.5f, dx - lx, 5), LineColor).raycastTarget = false;
            }
            ctx.Defs.TroopTypes.TryGetValue(u.TroopType, out var def);
            int tier = def == null || def.Kind == TroopTypeDef.KindSpecial ? 1 : def.Tier;
            var frame = Ui.Rect(holder, "Frame");
            Ui.Fill(frame);
            frame.offsetMin = new Vector2(dx, 0);
            Ui.Round(Ui.Background(frame, tier >= 3 ? Palette.Text : tier == 2 ? Tier2Color : LineColor)).raycastTarget = false;
            var card = Ui.Rect(frame, "Card");
            Ui.Fill(card);
            card.offsetMin = new Vector2(Edge, Edge);
            card.offsetMax = new Vector2(-Edge, -Edge);
            var cardBg = Ui.Round(Ui.Background(card, Palette.Card));
            UiKit.DressCard(card, cardBg, "card.troop.standard", null); // 카드 체계: 병종 · 보통 (ui-kit.md 4.4)

            const float pic = 196f;
            Ui.Place(Ui.TroopPicture(ctx, card, u.TroopType, pic), 15, (CardHeight - pic) / 2f, pic, pic);
            // 치장 1단계: 그림 아래 [꾸미기] (사람 병사 계열만, cosmetics.md 6장)
            string cosLine = Game.Flow.CosmeticService.LineOf(ctx.Defs, u.TroopType);
            string cosTroop = u.TroopType; // 꾸미기는 병종마다 따로 (R-198)
            if (cosLine != null)
            {
                var dress = Ui.Button(card, ctx.T("ui.cos.open"), () => app.Show(new CosmeticScreen(cosTroop)), 40, new Color(0.16f, 0.13f, 0.1f, 0.78f), 20);
                dress.GetComponentInChildren<UnityEngine.UI.Text>().color = Color.white;
                Ui.Place((RectTransform)dress.transform, 15 + pic / 2f - 60f, (CardHeight + pic) / 2f - 46f, 120, 40);
            }
            float tx = 15f + pic + 19f, width = ListWidth - dx - Edge * 2f;

            string troopName = FormationTabView.TroopName(ctx, u.TroopType);
            string title = troopName; // 병종마다 묶음 하나 (army-v2.md 3장)
            var name = Ui.Label(Ui.Place(Ui.Rect(card, "Name"), tx, 10, 300, 56), title, 34);
            name.fontStyle = FontStyle.Bold;
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Fill(name.rectTransform);
            // ⓘ = 병사 그림 칸 오른쪽 위 모서리 (2026-11-27 사용자, 이름 줄 끝 → 그림 칸)
            var infoBox = Ui.Place(Ui.Rect(card, "InfoBox"), 15 + pic - 46 - 8, (CardHeight - pic) / 2f + 8, 46, 46);
            string troopType = u.TroopType;
            Ui.Fill((RectTransform)Ui.SmallInfo(infoBox, anchor => TroopTip(ctx, root, anchor, troopType)).transform);

            // 이름 옆 = [승급 ›] (2026-12-06 사용자: 병종 이름과 같은 크기 · 인장 색, "보병에서 승급" · "모두 승급함" 같은 설명은 뺌).
            // 승급 갈래가 있는 병종이면 늘 보이고, 지금 못 하면 누를 때 까닭 알림 (갈래가 없는 병종은 없음)
            var promos = growth.PromotionsFor(u);
            float nx = tx + name.preferredWidth + 24f;
            if (promos.Count > 0)
            {
                var pl = Ui.Label(Ui.Place(Ui.Rect(card, "Promote"), nx, 10, 200, 56), ctx.T("ui.troops.promote"), 34, TextAnchor.MiddleLeft, Palette.Seal);
                pl.fontStyle = FontStyle.Bold;
                pl.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Fill(pl.rectTransform);
                pl.raycastTarget = true;
                var pb = pl.gameObject.AddComponent<UnityEngine.UI.Button>();
                pb.targetGraphic = pl;
                pb.onClick.AddListener(() =>
                {
                    Sfx.Play("click", 0.5f);
                    string why = null;
                    foreach (var p in promos)
                    {
                        string c = u.Troops <= 0 ? TroopGrowthService.BadCount : growth.CheckPromote(ctx.State, id, p.To, 1);
                        if (c == TroopGrowthService.Ok) { why = null; break; }
                        if (why == null) why = c;
                    }
                    if (why != null) { Toast.Show(ctx.T("ui.troops.promoteLocked." + why), bad: true); return; }
                    OpenPromote(app, id);
                });
            }

            // 막대 네 줄 (오른쪽 버튼 셋이 병력 · 부상 · 훈련도 줄 옆에 오게)
            var rows = Ui.Place(Ui.Rect(card, "Gauges"), tx, 56, width - tx - 225, 196);
            Ui.Column(rows, 10, 0);
            float bar = 240f - dx; // 들여쓴 만큼 막대만 짧게 (숫자 자리는 그대로)
            // 병력 = 구성 막대 (R-176, 2026-11-30 사용자 B안: 한도가 없으니 "얼마나 찼나" 대신 진한 = 장수 부대에 든 병력, 옅은 = 예비 병력)
            long inUnits = System.Math.Min(u.Troops, GeneralUnits.UsedByOthers(ctx.State, null, u.UnitId)), reserve = u.Troops - inUnits;
            float unitRatio = u.Troops > 0 ? (float)inUnits / u.Troops : 0f, reserveRatio = u.Troops > 0 ? (float)reserve / u.Troops : 0f;
            // 값 = "9,030 (부대 3,285)" 한 줄 (2026-12-01 사용자), 예비는 막대 하늘색으로
            // 깃발에 나간 병사도 같이 "0 (부대 0 · 파견 3,200)" — 파견하면 집을 떠나 (R-195) 여기서는 0명으로만 보였다 (2026-12-09 사용자 "원래 더 많았는데 0명")
            long onFlags = TerritoryTabView.TroopsOnFlags(ctx).TryGetValue(u.UnitId, out long flagTroops) ? flagTroops : 0;
            string Placed(System.Func<long, string> f) => "<size=" + Mathf.RoundToInt(20 * UiStyle.FontScale) + ">("
                + (onFlags > 0 ? ctx.T("ui.troops.placedFlag", f(inUnits), f(onFlags)) : ctx.T("ui.troops.placed", f(inUnits))) + ")</size>";
            var troopsRow = Ui.GaugeRow(rows, ctx.T("ui.troops.row.troops"), unitRatio, new Color(0.247f, 0.435f, 0.69f), u.Troops.ToString("N0") + " " + Ui.Colored(Placed(v => v.ToString("N0")), Palette.TextDim),
                null, reserveRatio, bar, new Color(0.62f, 0.75f, 0.90f)); // 예비 = 하늘색 (회색이면 빈 막대처럼 보임, 캡처)
            // 길어져 오른쪽 버튼에 닿으면 괄호 안만 줄여 쓴다 (11.9K)
            var valueText = troopsRow.Find("Value")?.GetComponentInChildren<Text>();
            float valueRoom = (width - tx - 225) - 80 - 24 - bar;
            if (valueText != null && valueText.preferredWidth > valueRoom)
                valueText.text = u.Troops.ToString("N0") + " " + Ui.Colored(Placed(v => Ui.Compact(v, 1000)), Palette.TextDim);
            // 부상 = 병력 + 부상병 중 부상병 몫 (옆에 [치료])
            long withWounded = u.Troops + u.Wounded;
            Ui.GaugeRow(rows, ctx.T("ui.troops.row.wounded"), withWounded > 0 ? (float)u.Wounded / withWounded : 0f, Palette.Bad, u.Wounded.ToString("N0"), barWidth: bar);
            long trainingPct = u.Training.Raw / 100;
            Ui.GaugeRow(rows, ctx.T("ui.troops.row.training"), trainingPct / 100f, Palette.Good, trainingPct + "%", barWidth: bar);
            long morale = u.Morale.FloorToLong(), moraleMax = System.Math.Max(1, ctx.Defs.Campaign.MoraleMax.FloorToLong());
            Ui.GaugeRow(rows, ctx.T("ui.troops.row.morale"), (float)morale / moraleMax, new Color(0.788f, 0.588f, 0.169f), morale.ToString(), barWidth: bar);

            // 오른쪽 = [해산] [보충] / [치료] / [훈련] (2026-12-06 사용자): 누르면 공용 작업 창 (장수 바로 치료와 같은 창). 할 일이 없으면 흐리게 (누르면 까닭 알림).
            // 단추에는 글만 (부상병 수 · "최대"는 왼쪽 줄에 이미 보여서 뺌)
            long room = troops.Room(ctx.State, u);
            var refill = ActButton(card, ctx.T("ui.troops.refillButton"), room > 0, () => RefillPopup(app, root, id));
            PlaceRight((RectTransform)refill.transform, 20, 53, 98, 44);
            // [해산] = 병력 줄에서 [보충] 왼쪽에 나란히 (2027-01-01 사용자: 늘리는 보충 창 안에 있던 것). 덜 쓰는 것이라 테두리만, 병력이 없으면 흐리게
            void Dismiss()
            {
                if (u.Troops <= 0) { Toast.Show(ctx.T("ui.troops.why.noTroops"), bad: true); return; }
                DismissSheet(app, root, id);
            }
            var dismiss = u.Troops > 0 ? Ui.SecondaryButton(card, ctx.T("ui.troops.dismissButton"), Dismiss, 44, 26) : ActButton(card, ctx.T("ui.troops.dismissButton"), false, Dismiss);
            dismiss.GetComponentInChildren<Text>().color = Palette.TextDim;
            PlaceRight((RectTransform)dismiss.transform, 20 + 98 + 9, 53, 98, 44);
            var heal = ActButton(card, ctx.T("ui.troops.heal"), u.Wounded > 0, () =>
            {
                if (u.Wounded <= 0) { Toast.Show(ctx.T("ui.troops.why.noWounded"), bad: true); return; }
                HealPopup(app, root, id);
            });
            PlaceRight((RectTransform)heal.transform, 20, 101, 205, 44);
            string trainCheck = growth.CheckTrain(ctx.State, id);
            bool canTrain = trainCheck == TroopGrowthService.Ok || trainCheck == TroopGrowthService.NotEnough;
            var train = ActButton(card, ctx.T("ui.troops.trainButton"), canTrain, () =>
            {
                string c = growth.CheckTrain(ctx.State, id);
                if (c != TroopGrowthService.Ok && c != TroopGrowthService.NotEnough) { Toast.Show(ctx.T("ui.troops.result." + c), bad: true); return; }
                TrainPopup(app, root, id);
            });
            PlaceRight((RectTransform)train.transform, 20, 149, 205, 44);
            return height;
        }

        /// <summary>오른쪽 글 단추 (보충 · 치료 · 훈련): 할 일이 없으면 흐린 바탕 · 흐린 글이지만 눌림 (까닭 알림).</summary>
        private static UnityEngine.UI.Button ActButton(RectTransform card, string label, bool on, System.Action onClick)
        {
            var b = Ui.Button(card, label, () => { Sfx.Play("click", 0.5f); onClick(); }, 44, on ? Palette.Button : Palette.ButtonDisabled, 26);
            var t = b.GetComponentInChildren<Text>();
            t.fontStyle = FontStyle.Bold;
            t.color = on ? Palette.Text : Palette.TextDim;
            return b;
        }

        /// <summary>
        /// [보충] 창 (공용 작업 창, 2026-12-06 사용자 "세그먼트 말고 2줄, +,- 버튼, 최종 확정"): 징병(곡식) · 모병(엽전) 두 줄 [−] +N [+] (500명 단위,
        /// 끝 = 그 재화로 살 수 있는 만큼 — 병력 한도는 없음 R-176) · 병력 지금 → 뒤 · 비용 두 재화 · [보충 확정] = 징병 · 모병을 함께.
        /// </summary>
        private static void RefillPopup(GameApp app, RectTransform root, string id)
        {
            var ctx = app.Context;
            var u = ctx.State.FindUnit(id) ?? PoolOrEmpty(ctx, id);
            var troops = new TroopService(ctx.Defs);
            long room = troops.Room(ctx.State, u);
            string name = FormationTabView.TroopName(ctx, u.TroopType);
            long Afford(System.Func<long, long> cost, string res)
            {
                long have = ctx.Resource(res), per = cost(RefillStep);
                long n = per > 0 ? have / per * RefillStep : 100_000L * RefillStep;
                n = System.Math.Min(n, room / RefillStep * RefillStep);
                while (n > 0 && cost(n) > have) n -= RefillStep; // 올림 등으로 넘치면 한 칸씩 내림
                return System.Math.Max(0, n);
            }
            Ui.ActionPopup(ctx, root, new Ui.ActionSpec
            {
                Title = ctx.T("ui.troops.refillTitle", name),
                Sub = ctx.T("ui.troops.refillSub"),
                Steps = new[]
                {
                    new Ui.StepRow { Label = ctx.T("ui.troops.conscriptRow"), PerText = ctx.T("ui.troops.perStep", RefillStep.ToString("N0")), Resource = ResourceIds.Supply,
                        PerCost = troops.ConscriptCost(RefillStep), Step = RefillStep, Max = Afford(troops.ConscriptCost, ResourceIds.Supply) },
                    new Ui.StepRow { Label = ctx.T("ui.troops.recruitRow"), PerText = ctx.T("ui.troops.perStep", RefillStep.ToString("N0")), Resource = ResourceIds.Gold,
                        PerCost = troops.RecruitCost(RefillStep), Step = RefillStep, Max = Afford(troops.RecruitCost, ResourceIds.Gold) },
                },
                StepLines = v => new List<(string, string)> { (ctx.T("ui.troops.row.troops"), u.Troops.ToString("N0") + " → " + (u.Troops + v[0] + v[1]).ToString("N0")) },
                StepCosts = v => new List<(string, long)> { (ResourceIds.Supply, troops.ConscriptCost(v[0])), (ResourceIds.Gold, troops.RecruitCost(v[1])) },
                NothingText = ctx.T("ui.troops.why.nothing"),
                Primary = ctx.T("ui.troops.refillGo"),
                OnStepOk = v =>
                {
                    bool ok = ctx.State.FindUnit(id) != null || ctx.Do(PlayerActionRunner.CreateUnit(id)); // 없던 기본 병종은 묶음부터 (R-39)
                    if (v[0] > 0) ok &= ctx.Do(PlayerActionRunner.Conscript(id, v[0]));
                    if (v[1] > 0) ok &= ctx.Do(PlayerActionRunner.Recruit(id, v[1]));
                    Toast.Show(ctx.T("ui.troops.result." + (ok ? TroopGrowthService.Ok : "failed")), !ok);
                    Redraw(app, id);
                },
            });
        }

        /// <summary>[치료] 창 (공용 작업 창): 치료할 부상병 수 슬라이더 (처음 = 모두) · 부상 / 병력 지금 → 뒤 · 곡식 비용.</summary>
        private static void HealPopup(GameApp app, RectTransform root, string id)
        {
            var ctx = app.Context;
            var u = ctx.State.FindUnit(id);
            if (u == null || u.Wounded <= 0) return;
            long w = u.Wounded;
            Ui.ActionPopup(ctx, root, new Ui.ActionSpec
            {
                Title = ctx.T("ui.troops.healTitle", FormationTabView.TroopName(ctx, u.TroopType)),
                Sub = ctx.T("ui.troops.healSub"),
                MaxOf = m => w,
                Min = 1, Step = System.Math.Max(1, w / 100),
                Lines = (m, a) => new List<(string, string)>
                {
                    (ctx.T("ui.troops.row.wounded"), w.ToString("N0") + " → " + (w - a).ToString("N0")),
                    (ctx.T("ui.troops.row.troops"), u.Troops.ToString("N0") + " → " + (u.Troops + a).ToString("N0")),
                },
                Cost = (m, a) => (ResourceIds.Supply, HealCostCalculator.HealCostInSupply(ctx.Defs.Balance, a)),
                Primary = ctx.T("ui.troops.heal"),
                OnOk = (m, a) => Do(app, PlayerActionRunner.Heal(id, a, ResourceIds.Supply), null, id),
            });
        }

        /// <summary>[훈련] 창 (공용 작업 창): +n% 몇 번 (끝 = 최대까지) · 훈련도 지금 → 뒤 · 엽전 비용 (한 번 값 × 횟수).</summary>
        private static void TrainPopup(GameApp app, RectTransform root, string id)
        {
            var ctx = app.Context;
            var u = ctx.State.FindUnit(id);
            if (u == null) return;
            var growth = new TroopGrowthService(ctx.Defs);
            var rules = ctx.Defs.TroopGrowth;
            long pct = u.Training.Raw / 100, stepPct = System.Math.Max(1, rules.TrainingStep.Raw / 100), maxPct = rules.TrainingMax.Raw / 100;
            long times = System.Math.Max(0, (maxPct - pct + stepPct - 1) / stepPct);
            long once = growth.TrainCost(u);
            Ui.ActionPopup(ctx, root, new Ui.ActionSpec
            {
                Title = ctx.T("ui.troops.trainTitle", FormationTabView.TroopName(ctx, u.TroopType)),
                Sub = ctx.T("ui.troops.trainSub", stepPct),
                MaxOf = m => times,
                Min = 1, Step = 1, StartOf = m => 1,
                AmountLabel = ctx.T("ui.troops.trainTimes"),
                EmptyText = ctx.T("ui.troops.result.maxTraining"),
                Lines = (m, a) => new List<(string, string)> { (ctx.T("ui.troops.row.training"), pct + "% → " + System.Math.Min(maxPct, pct + a * stepPct) + "%") },
                Cost = (m, a) => (ResourceIds.Gold, once * a),
                Primary = ctx.T("ui.troops.trainButton"),
                OnOk = (m, a) =>
                {
                    int done = 0;
                    for (long i = 0; i < a; i++) { if (!ctx.Do(PlayerActionRunner.TrainUnit(id))) break; done++; }
                    Toast.Show(ctx.T(done > 0 ? "ui.troops.result.ok" : "ui.troops.result.failed"), done == 0);
                    Redraw(app, id);
                },
            });
        }

        /// <summary>오른쪽 위 기준으로 자리·크기 (들여쓴 카드에서도 오른쪽 버튼이 같은 자리에).</summary>
        private static RectTransform PlaceRight(RectTransform rt, float fromRight, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-fromRight, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// <summary>병종 설명 말풍선 (병종 이름 + troop.desc).</summary>
        /// <summary>캡처 투어: 다음 그리기에 이 묶음의 해산 판을 연다.</summary>
        internal static string TourDismiss;

        /// <summary>
        /// 병사 해산 판 (R-177, 2026-12-01 사용자 "인원 골라 해산"): 아래에서 올라옴 — 병종 그림 · 병력 (배치 · 예비) / 해산할 인원 [−][+][모두] /
        /// "하루 곡식 N 줄어듭니다" · (예비보다 많으면) "장수 부대 인원도 N명 줄어듭니다" / [취소] [해산].
        /// </summary>
        private static void DismissSheet(GameApp app, RectTransform root, string unitId)
        {
            var ctx = app.Context;
            var u = ctx.State.FindUnit(unitId);
            if (u == null || u.Troops <= 0) return;
            long inUnits = System.Math.Min(u.Troops, GeneralUnits.UsedByOthers(ctx.State, null, unitId)), reserve = u.Troops - inUnits;
            long n = reserve > 0 ? reserve : System.Math.Min(RefillStep, u.Troops);
            string troopName = FormationTabView.TroopName(ctx, u.TroopType);
            long per = ctx.Defs.TroopTypes.TryGetValue(u.TroopType ?? "", out var td) ? td.SupplyPerDay : 1;
            // 2026-12-01 사용자: 병사 숫자 바로 아래 "병력 일일 소비량 : [곡식] 7.1K → 0" (정해 둔 표기), 슬라이더와 같은 줄 오른쪽 [N명 해산], [취소] 없음 (바깥 누르면 닫힘)
            var (card, close) = Ui.BottomSheet(root, ctx.T("ui.troops.dismissTitle", troopName), 460);
            Ui.Column(card, 10, 0);
            var top = Ui.Row(card, "Top", 120, 16);
            top.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
            top.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            Ui.Size(Ui.TroopPicture(ctx, top, u.TroopType, 110), 110, 110).flexibleWidth = 0;
            var col = Ui.Rect(top, "Text");
            Ui.Size(col, 120, -1, -1, 1);
            Ui.Column(col, 4, 0).childAlignment = TextAnchor.MiddleLeft;
            var countLine = Ui.Label(col, "", 30);
            countLine.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(countLine, 46);
            var upkeep = Ui.Row(col, "Upkeep", 40, 8);
            upkeep.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
            upkeep.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var ul = Ui.Label(upkeep, ctx.T("ui.upkeep.dailyLabel"), 24, TextAnchor.MiddleLeft, Palette.TextDim);
            ul.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(ul, 40, ul.preferredWidth + 4).flexibleWidth = 0;
            var uv = Icons.Value(ctx, upkeep, ResourceIds.Supply, "", 30, 24, Palette.Text).GetComponentInChildren<UnityEngine.UI.Text>();
            var warn = Ui.Label(col, "", 22, TextAnchor.MiddleLeft, Palette.Bad);
            Ui.Size(warn, 30);

            var row = Ui.Row(card, "Pick", 112, 14);
            row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
            row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var sliderBox = Ui.Rect(row, "Slider");
            Ui.Size(sliderBox, 112, -1, -1, 1);
            Ui.Column(sliderBox, 0, 0);
            UnityEngine.UI.Button go = null;
            void Show(long x)
            {
                n = x;
                countLine.text = u.Troops.ToString("N0") + " → <b>" + (u.Troops - x).ToString("N0") + "</b>  " + Ui.Colored(ctx.T("ui.troops.reserveLine", inUnits.ToString("N0"), reserve.ToString("N0")), Palette.TextDim);
                long now = (u.Troops + u.Wounded) * per;
                uv.text = Ui.Compact(now, 1000) + " → <b>" + Ui.Compact(now - x * per, 1000) + "</b>";
                warn.text = x > reserve ? ctx.T("ui.troops.dismissUnits", (x - reserve).ToString("N0")) : "";
                if (go != null) go.GetComponentInChildren<UnityEngine.UI.Text>().text = ctx.T("ui.troops.dismissGo", x.ToString("N0"));
            }
            Ui.AmountSlider(sliderBox, null, n, 1, u.Troops, 100, Show, null, 76, below: true);
            go = Ui.Button(row, "", () =>
            {
                close();
                if (ctx.Do(PlayerActionRunner.DismissTroops(unitId, n))) Toast.Show(ctx.T("ui.troops.dismissed", troopName, n.ToString("N0")));
                Redraw(app, unitId);
            }, 76, Palette.Danger, 26);
            Ui.Size(go, 76, 250).flexibleWidth = 0;
            go.GetComponentInChildren<UnityEngine.UI.Text>().color = Ui.OnAccent;
            Show(n);
        }

        internal static void TroopTip(GameContext ctx, RectTransform root, RectTransform anchor, string troopType)
        {
            string desc = ctx.T("troop.desc." + troopType);
            var panel = Ui.Popover(root, anchor, 640, 190, new Color(0.23f, 0.2f, 0.16f, 0.96f));
            var v = panel.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            v.padding = new RectOffset(30, 30, 22, 22);
            v.spacing = 6;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandHeight = false;
            var n = Ui.Label(panel, FormationTabView.TroopName(ctx, troopType), 32, TextAnchor.MiddleLeft, Palette.PromptText);
            n.fontStyle = FontStyle.Bold;
            Ui.Label(panel, desc, 26, TextAnchor.UpperLeft, Palette.PromptText);
        }

        /// <summary>행동을 보내고 결과를 토스트로 알린 뒤 목록을 다시 그린다 (2026-11-20: 위 글줄 대신). check가 null이면 행동 결과만 본다.</summary>
        internal static void Do(GameApp app, Game.Online.PlayerAction action, string check, string unitId = null)
        {
            var ctx = app.Context;
            bool ok = (check == null || check == TroopGrowthService.Ok) && ctx.Do(action);
            Toast.Show(ctx.T("ui.troops.result." + (ok ? TroopGrowthService.Ok : check ?? "failed")), !ok);
            if (unitId != null) Redraw(app, unitId); else app.ShowMain("troop");
        }
    }

    /// <summary>
    /// 승급 화면 (시안 06 승급 상세, 부대 관리 탭 안): 부대 하나의 갈 수 있는 승급마다 카드 — "→ 병종", 설명, 조건 체크 줄(✓ 초록 / ✗ 빨강),
    /// 승급할 인원 [−] n [+] / 병력 · [모두] (100명 단위), [승급]. 고른 인원만 아래 승급 부대로 갈라 나간다 (R-52).
    /// </summary>
    internal static class TroopPromoteView
    {
        public static void Build(GameApp app, RectTransform root, string unitId, Dictionary<string, long> amounts)
        {
            var ctx = app.Context;
            var u = ctx.State.FindUnit(unitId);
            var growth = new TroopGrowthService(ctx.Defs);
            var list = Ui.ScrollList(root, "Promotions", 20, 25);
            Ui.Fill((RectTransform)list.parent.parent);

            ScrollMemory.Keep(list, "promote." + unitId);
            var head = Ui.Row(list, "Head", 100, 14);
            var hh = head.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hh.childForceExpandWidth = false;
            hh.childAlignment = TextAnchor.MiddleLeft;
            Ui.Size(Ui.BackButton(head, () => app.ShowMain("troop"), 80), 80, 80).flexibleWidth = 0;
            var title = Ui.Label(head, ctx.T("ui.troops.promoteTitle", FormationTabView.TroopName(ctx, u.TroopType)), 48);
            title.font = Ui.TitleFont;
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(title, 100, -1, -1, 1);

            long gold = ctx.Resource(ResourceIds.Gold);
            long trainingPct = u.Training.Raw / 100;
            foreach (var p in growth.PromotionsFor(u))
            {
                string to = p.To, key = unitId + "|" + to;
                long n = amounts.TryGetValue(key, out var a) ? a : u.Troops;
                n = System.Math.Max(System.Math.Min(n, u.Troops), System.Math.Min(TroopGrowthTabView.PromoteStep, u.Troops));
                long cost = growth.PromoteCost(p, n);

                var card = Ui.Card(list, to, 28, 10);
                // 위 (2026-12-01 사용자): [지금 병종 그림] → [승급 병종 그림 ⓘ], 그림 아래 이름 · 인원 "7,149 → 6,149" / "0 → 1,000" (고른 인원만큼 줄고 늘어 보임)
                var child = ctx.State.Units.Find(x => x.TroopType == to);
                long have = child != null ? child.Troops : 0;
                var (fromCount, toCount) = Pair(ctx, root, card, u.TroopType, to);
                long needPct = p.Training.Raw / 100;
                Condition(card, trainingPct >= needPct, ctx.T("ui.troops.cond.training", needPct, trainingPct));
                var (costMark, costText) = CostLine(ctx, card);

                // 승급할 인원 = 슬라이더 (2026-12-01 사용자): 끄는 동안 위 인원 · 비용 · 버튼이 바로 바뀐다
                UnityEngine.UI.Button b = null;
                long count = n;
                void Show(long x)
                {
                    count = x;
                    amounts[key] = x;
                    fromCount.text = Line(u.Troops, u.Troops - x, Palette.Bad);
                    toCount.text = Line(have, have + x, Palette.Good);
                    long c = growth.PromoteCost(p, x);
                    bool met = gold >= c;
                    costMark.text = met ? "✓" : "✗"; costMark.color = met ? Palette.Good : Palette.Bad;
                    costText.text = c.ToString("N0") + "  " + Ui.Colored(ctx.T("ui.troops.have", gold.ToString("N0")), Palette.TextDim);
                    costText.color = met ? Palette.Text : Palette.Bad;
                    string check = growth.CheckPromote(ctx.State, unitId, to, x);
                    bool ok = check == TroopGrowthService.Ok;
                    // 조건 줄(✓/✗)로 보이는 까닭(훈련도 · 엽전)은 버튼에 다시 쓰지 않는다 (2026-12-01 사용자)
                    bool shown = check == TroopGrowthService.LowTraining || check == TroopGrowthService.NotEnough;
                    if (b != null)
                    {
                        b.GetComponentInChildren<UnityEngine.UI.Text>().text = ok ? ctx.T("ui.troops.promoteGo", x.ToString("N0")) : shown ? ctx.T("ui.troops.promoteButton") : ctx.T("ui.troops.promoteLocked." + check);
                        Ui.SetPrimaryEnabled(b, ok);
                    }
                }
                // 슬라이더 (값은 아래 가운데) · 옆에 [승급] (2026-12-01 사용자)
                var pickRow = Ui.Row(card, "Pick", 112, 16);
                pickRow.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
                pickRow.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                var sliderBox = Ui.Rect(pickRow, "Slider");
                Ui.Size(sliderBox, 112, -1, -1, 1);
                Ui.Column(sliderBox, 0, 0);
                Ui.AmountSlider(sliderBox, ctx.T("ui.troops.promoteAmount"), n, System.Math.Min(TroopGrowthTabView.PromoteStep, u.Troops), u.Troops, TroopGrowthTabView.PromoteStep, Show, null, 76, below: true);
                b = Ui.PrimaryButton(pickRow, "", () =>
                    TroopGrowthTabView.Do(app, PlayerActionRunner.PromoteUnit(unitId, to, count), growth.CheckPromote(ctx.State, unitId, to, count)), 84, 30);
                Ui.Size(b, 84, 260).flexibleWidth = 0;
                Show(n);
            }
        }

        /// <summary>그림 둘: 왼쪽 지금 병종 · 가운데 화살표 · 오른쪽 승급 병종 (둘 다 오른쪽 위 ⓘ = 병종 설명, [병력] 카드와 같은 자리).</summary>
        private static (Text from, Text to) Pair(GameContext ctx, RectTransform root, RectTransform card, string from, string to)
        {
            const float W = 974f, Pic = 220f;
            var pair = Ui.Rect(card, "Pair");
            Ui.Size(pair, 330);
            var (left, fromCount) = Side(ctx, pair, 20, Pic, from);
            var (right, toCount) = Side(ctx, pair, W - 20 - Pic, Pic, to);
            foreach (var (side, troop) in new[] { (left, from), (right, to) })
            {
                var infoBox = Ui.Place(Ui.Rect(side, "InfoBox"), Pic - 46 - 8, 8, 46, 46);
                Ui.Fill((RectTransform)Ui.SmallInfo(infoBox, anchor => TroopGrowthTabView.TroopTip(ctx, root, anchor, troop)).transform);
            }
            var arrow = Ui.Label(Ui.Place(Ui.Rect(pair, "Arrow"), W / 2 - 120, 60, 240, 100), "→", 96, TextAnchor.MiddleCenter, Palette.TextDim);
            Ui.Fill(arrow.rectTransform);
            arrow.raycastTarget = false;
            return (fromCount, toCount);
        }

        /// <summary>"지금 → 뒤" 한 줄 (뒤 숫자는 굵게, 바뀌면 change 색).</summary>
        private static string Line(long now, long after, Color change) =>
            Ui.Colored(now.ToString("N0"), Palette.TextDim) + " → " + Ui.Colored("<b>" + after.ToString("N0") + "</b>", after == now ? Palette.Text : change);

        /// <summary>그림 칸 하나: 그림 우물 · 이름 · "지금 → 뒤" (뒤 숫자는 굵게, 줄면 빨강 · 늘면 초록).</summary>
        private static (RectTransform side, Text count) Side(GameContext ctx, RectTransform pair, float x, float pic, string troopType)
        {
            var side = Ui.Place(Ui.Rect(pair, "Side_" + troopType), x, 0, pic, 330);
            var well = Ui.Place(Ui.Rect(side, "Well"), 0, 0, pic, pic);
            var wb = Ui.Background(well, Palette.PictureBack);
            wb.sprite = UiShapes.Rounded(12);
            wb.type = UnityEngine.UI.Image.Type.Sliced;
            wb.raycastTarget = false;
            UiKit.PictureWell(wb);
            var tp = Ui.TroopPicture(ctx, well, troopType, pic - 20);
            tp.anchorMin = tp.anchorMax = new Vector2(0.5f, 0.5f);
            tp.sizeDelta = new Vector2(pic - 20, pic - 20);
            tp.anchoredPosition = Vector2.zero;
            var name = Ui.Label(Ui.Place(Ui.Rect(side, "Name"), -40, pic + 6, pic + 80, 44), FormationTabView.TroopName(ctx, troopType), 30, TextAnchor.MiddleCenter);
            name.fontStyle = FontStyle.Bold;
            Ui.Fill(name.rectTransform);
            var cnt = Ui.Label(Ui.Place(Ui.Rect(side, "Count"), -60, pic + 52, pic + 120, 44), "", 28, TextAnchor.MiddleCenter);
            cnt.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Fill(cnt.rectTransform);
            return (side, cnt);
        }

        /// <summary>비용 줄: ✓ / ✗ + 엽전 아이콘 · 비용 (보유 N). 표시는 돌려준 글자로 (슬라이더가 바꿈).</summary>
        private static (Text mark, Text value) CostLine(GameContext ctx, RectTransform card)
        {
            const bool met = true;
            var row = Ui.Row(card, "Cost", 52, 12);
            var h = row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            h.childForceExpandWidth = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            var mark = Ui.Label(row, met ? "✓" : "✗", 34, TextAnchor.MiddleCenter, met ? Palette.Good : Palette.Bad);
            mark.fontStyle = FontStyle.Bold;
            Ui.Size(mark, 52, 44).flexibleWidth = 0;
            var value = Icons.Value(ctx, row, ResourceIds.Gold, "", 36, 30, Palette.Text).GetComponentInChildren<Text>();
            return (mark, value);
        }

        private static void Condition(RectTransform card, bool met, string text)
        {
            var row = Ui.Row(card, "Condition", 52, 12);
            var h = row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            h.childForceExpandWidth = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            var mark = Ui.Label(row, met ? "✓" : "✗", 34, TextAnchor.MiddleCenter, met ? Palette.Good : Palette.Bad);
            mark.fontStyle = FontStyle.Bold;
            Ui.Size(mark, 52, 44).flexibleWidth = 0;
            Ui.Size(Ui.Label(row, text, 30), 52, -1, -1, 1);
        }
    }
}
