using System.Collections.Generic;
using Game.Campaign.Roster;
using Game.Economy;
using Game.Flow;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 장수 상세 (11 시안, 2026-12-01 사용자 다시 짬): 고정 머리(‹ · ◀ ▶ · 목록(05)과 같은 장수 카드(성향 · 특성 꼬리표 포함) + 오른쪽 레벨 · 다음 레벨까지 · 레벨마다 성장) + 탭 성장(한계 돌파) · 스킬(격자) · 기록(대결 타일 · 전투 기록).
    /// 배울 수 있는지(책 · 요구 능력치 · 습득 최소 조건)는 규칙 객체 <see cref="SkillBookService"/>가 판단한다. 스킬북은 여기서도 산다.
    /// </summary>
    public sealed class GeneralScreen : GameScreen
    {
        private static readonly string[] MainStats = { "leadership", "might", "intellect" };
        private static string _tab = "grow";
        /// <summary>캡처 투어: 열 탭 (grow · skill · record).</summary>
        internal static string Tab { set => _tab = value; }

        private readonly string _generalId;

        /// <summary>돌아갈 곳 (null = 장수 탭). 모집 결과 팝업에서 열었으면 그 팝업으로 (2027-01-01).</summary>
        private readonly System.Action _back;

        public GeneralScreen(string generalId, System.Action back = null) { _generalId = generalId; _back = back; }

        private void Leave() { if (_back != null) _back(); else App.ShowMain("general"); }
        public override bool OnBack() { if (_back == null) return base.OnBack(); _back(); return true; }

        /// <summary>이만큼(화면 너비 비율) 옆으로 밀면 이전 · 다음 장수.</summary>
        private const float SwipeWidthRatio = 0.12f;

        /// <summary>
        /// 장수 머리(초상 줄)를 왼쪽으로 밀면 다음 장수, 오른쪽으로 밀면 이전 장수 (◀ ▶와 같은 순서, 지금 탭 그대로).
        /// 옆으로 민 거리가 위아래보다 1.5배 이상 클 때만 (세로 끌기와 헷갈리지 않게).
        /// </summary>
        private void AddSwipe(RectTransform area, List<GeneralState> gs, int at)
        {
            if (gs.Count < 2 || at < 0) return;
            Ui.Background(area, new Color(0f, 0f, 0f, 0f)); // 빈 곳도 손가락을 받게 (보이지 않음)
            var gesture = area.gameObject.AddComponent<GestureArea>();
            float dx = 0f, dy = 0f;
            gesture.Dragged += (from, to) => { dx += to.x - from.x; dy += to.y - from.y; };
            gesture.DragEnded += () =>
            {
                float min = Screen.width * SwipeWidthRatio;
                if (Mathf.Abs(dx) >= min && Mathf.Abs(dx) > Mathf.Abs(dy) * 1.5f)
                {
                    int step = dx < 0f ? 1 : -1;
                    App.Show(new GeneralScreen(gs[(at + step + gs.Count) % gs.Count].GeneralId, _back));
                }
                dx = dy = 0f;
            };
        }

        public override void Build()
        {
            var books = new SkillBookService(Ctx.Defs);
            var g = Ctx.State.FindGeneral(_generalId);
            Ctx.Defs.Generals.TryGetValue(_generalId, out var gdef);
            var (header, body, _) = Ui.PageLayout(Root, 0);

            // ---- 머리: 공통 타이틀 "장수 카드", 장수 영역 좌우에 ◀ ▶ ----
            // 목록에서 고른 정렬 순서 그대로 (2026-11-20 사용자: 좌우로 갈 때 정렬이 안 맞던 것)
            var gs = GeneralsTabView.Listed(Ctx); // 고른 등급 안에서 (2026-12-31)
            int at = gs.FindIndex(x => x.GeneralId == _generalId);
            if (at < 0) // 다른 화면에서 열어 고른 등급에 없는 장수
            {
                gs = Game.Flow.GeneralRoster.Sorted(Ctx.Defs, Ctx.State.Generals, GeneralsTabView.Sort);
                at = gs.FindIndex(x => x.GeneralId == _generalId);
            }
            if (_back != null) { gs = gs.FindAll(x => x.GeneralId == _generalId); at = gs.Count - 1; } // 결과 팝업에서 연 장수만 (◀ ▶ 없음)
            Ui.TitleBar(header, T("ui.general.cardTitle"), Leave);

            // 장수 카드 = 목록(05)과 같은 카드 그대로 (2026-12-01 사용자) + 오른쪽에 레벨 · 다음 레벨까지 · 레벨마다 성장
            var who = Ui.Rect(header, "Who");
            Ui.Size(who, 480);
            var cardHolder = Ui.Place(Ui.Rect(who, "CardHolder"), (1080f - 505f) / 2f, 5, 505, 470); // ◀ ▶ 사이 가운데 (레벨은 성장 탭 카드로, 2026-12-01 사용자)
            var d = Cards.InfoOf(Ctx, g);
            string healId = _generalId;
            d.OnHeal = () => Cards.Heal(Ctx, Root, healId, () => App.Show(new GeneralScreen(healId, _back))); // 바로 치료 (R-189)
            Ui.GeneralCard(Ctx, cardHolder, d, null, anchor =>
                Ui.StatTip(Ctx, Root, anchor,
                    ("leadership", T("stat.leadership"), d.Leadership.ToString()),
                    ("might", T("stat.might"), d.Might.ToString()),
                    ("intellect", T("stat.intellect"), d.Intellect.ToString())));
            Ui.Fill((RectTransform)cardHolder.GetChild(0));
            if (gs.Count > 1)
            {
                // 1.5배 (2026-12-02 사용자 "< > 크기가 너무 작어")
                Ui.PagerArrow(who, -1, () => App.Show(new GeneralScreen(gs[(at - 1 + gs.Count) % gs.Count].GeneralId, _back)), 102f);
                Ui.PagerArrow(who, 1, () => App.Show(new GeneralScreen(gs[(at + 1) % gs.Count].GeneralId, _back)), 102f);
                ((RectTransform)who.Find("Prev")).anchoredPosition = new Vector2(34, 0);
                ((RectTransform)who.Find("Next")).anchoredPosition = new Vector2(-34, 0);
            }
            AddSwipe(cardHolder, gs, at);
            Ui.PageDots(header, at, gs.Count);
            Ui.MidTabs(header, new[] { ("grow", T("ui.general.tab.grow")), ("skill", T("ui.general.tab.skill")), ("record", T("ui.general.tab.record")) }, _tab, t => { _tab = t; App.Show(new GeneralScreen(_generalId, _back)); });

            if (_tab == "grow") { LevelCard(body, g, gdef); LimitBreakCard(body, g); }
            else if (_tab == "skill") SkillGrid(body, books, g);
            else RecordTab(body, g);
        }

        private static HorizontalLayoutGroup Loose(RectTransform row, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            h.childAlignment = align;
            return h;
        }

        /// <summary>글자 길이만큼만 차지하는 한 줄 글자 (가로 묶음 안).</summary>
        private static Text Fit(RectTransform row, string text, int size, Color color, float height, bool bold = false)
        {
            var t = Ui.Label(row, text, size, TextAnchor.MiddleLeft, color);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (bold) t.fontStyle = FontStyle.Bold;
            Ui.Size(t, height, t.preferredWidth + 4f).flexibleWidth = 0;
            return t;
        }

        // ---------------- 성장 ----------------

        private const float LevelColumn = 290f, LevelHead = 56f, StatLine = 58f;
        private static readonly Color ExpColor = new Color(0.247f, 0.435f, 0.69f);

        /// <summary>
        /// 레벨 (2027-01-02 사용자): "Lv.2 ▬게이지▬ Lv.3" 한 줄, 그 아래 레벨마다 그 레벨의 능력치 상자 (아이콘 + 값만), 가운데 = 경험치 · 화살표.
        /// 최대 레벨이면 지금 상자만, 게이지는 가득.
        /// </summary>
        private void LevelCard(RectTransform body, GeneralState g, Game.Data.Defs.GeneralDef gdef)
        {
            var card = Ui.Card(body, "Level", 24, 0);
            long need = Ctx.Defs.Levels.ExpToNext(g.Level);
            bool max = need <= 0 || g.Level >= LimitBreakService.MaxLevelOf(Ctx.Defs, g);
            float boxH = StatLine * MainStats.Length + 24f, h = LevelHead + 10f + boxH;
            var row = Ui.Row(card, "Levels", h, 20);
            Loose(row, TextAnchor.UpperLeft);
            LevelColumnOf(row, g, gdef, 0, h, boxH);

            var mid = Ui.Rect(row, "Middle");
            Ui.Size(mid, h, -1, -1, 1);
            Ui.Column(mid, 0, 0).childAlignment = TextAnchor.UpperCenter;
            var bar = Ui.Row(mid, "Exp", LevelHead, 0);
            Loose(bar);
            Ui.RoundBar(bar, max ? 1f : Mathf.Clamp01((float)g.Exp / need), ExpColor, 20f);
            Ui.Size(Ui.Label(mid, max ? T("ui.general.maxLevel") : g.Exp.ToString("N0") + " / " + need.ToString("N0"), 26, TextAnchor.MiddleCenter, Palette.TextDim), 40);
            if (max) return;
            Ui.Size(Ui.Label(mid, "→", 56, TextAnchor.MiddleCenter, Palette.TextDim), boxH - 60f);
            LevelColumnOf(row, g, gdef, 1, h, boxH);
        }

        /// <summary>레벨 하나: "Lv.N" + 그 레벨의 능력치 상자. add = 1이면 다음 레벨 (초록).</summary>
        private void LevelColumnOf(RectTransform row, GeneralState g, Game.Data.Defs.GeneralDef gdef, int add, float h, float boxH)
        {
            bool next = add > 0;
            var col = Ui.Rect(row, next ? "Next" : "Now");
            Ui.Size(col, h, LevelColumn).flexibleWidth = 0;
            Ui.Column(col, 10, 0);
            var lv = Ui.Label(col, "Lv." + (g.Level + add), 38, TextAnchor.MiddleCenter, next ? Palette.Good : Palette.Text);
            lv.font = Ui.TitleFont; lv.fontStyle = FontStyle.Bold;
            Ui.Size(lv, LevelHead);
            var box = Ui.Rect(col, "Stats");
            Ui.Size(box, boxH);
            var bg = Ui.Background(box, Ui.GroupBack); bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
            Ui.Column(box, 0, 12);
            Ui.SetRing(box, 16, next ? 4 : 2, next ? Palette.Good : Palette.Track);
            foreach (var id in MainStats)
            {
                double v = gdef != null ? gdef.Stats.Get(id).ToDisplayDouble() : 0;
                if (g.StatGrowth.TryGetValue(id, out var grown)) v += grown.ToDisplayDouble();
                if (next && gdef != null && gdef.GrowthRates.TryGetValue(id, out var rate)) v += rate.ToDisplayDouble();
                var line = Ui.Row(box, "Stat_" + id, StatLine, 14);
                Loose(line, TextAnchor.MiddleCenter);
                Icons.Make(Ctx, line, id, 44);
                Fit(line, v.ToString("0.0"), 34, next ? Palette.Good : Palette.Text, StatLine, true);
            }
        }

        /// <summary>한계 돌파 (2027-01-02 사용자 "심플하게"): 제목 ⓘ + 오른쪽 작은 별 · "최대 레벨 50 → 55" · 조각 막대 + 오른쪽 [돌파].</summary>
        private void LimitBreakCard(RectTransform body, GeneralState g)
        {
            if (Ctx.Defs.Gacha.MaxLimitBreak <= 0) return;
            var lb = new LimitBreakService(Ctx.Defs);
            int stage = g.LimitBreak, maxStage = Ctx.Defs.Gacha.MaxLimitBreak;
            var gold = new Color(0.86f, 0.66f, 0.18f);
            var card = Ui.Card(body, "LimitBreak", 24, 8);
            var head = Ui.InfoTitle(card, Root, T("ui.limitBreak.title"), T("ui.limitBreak.howShards"), 38, 56, Ui.TitleFont);
            for (int i = 0; i < maxStage; i++) Ui.Size(Ui.Label(head, i < stage ? "★" : "☆", 36, TextAnchor.MiddleCenter, i < stage ? gold : Palette.TextDim), 56, 38).flexibleWidth = 0;
            int capNow = LimitBreakService.MaxLevelOf(Ctx.Defs, g);
            var cost = lb.NextCost(g);
            Ui.Size(Ui.Label(card, cost.HasValue ? T("ui.limitBreak.capLine", capNow, capNow + Ctx.Defs.Gacha.LevelCapPerStage) : T("ui.limitBreak.capMax", capNow), 30), 44);
            if (!cost.HasValue) return;
            long have = LimitBreakService.Shards(Ctx.State, _generalId);
            var row = Ui.Row(card, "Shards", 80, 16);
            Loose(row);
            Fit(row, T("ui.limitBreak.shards") + "  " + have.ToString("N0") + " / " + cost.Value.ToString("N0"), 28, Palette.Text, 76);
            Ui.RoundBar(row, Mathf.Clamp01((float)have / System.Math.Max(1, cost.Value)), gold, 20f);
            var b = Ui.Button(row, T("ui.limitBreak.go"), LimitBreak, 76, Palette.Seal, 30);
            b.GetComponentInChildren<Text>().color = Ui.OnAccent;
            Ui.Size(b, 76, 200).flexibleWidth = 0;
            Ui.SetEnabled(b, lb.Check(Ctx.State, _generalId) == LimitBreakService.Ok);
        }

        // ---------------- 스킬 ----------------

        private static readonly Color InnateColor = new Color(0.72f, 0.55f, 0.18f);
        private static readonly Color KnownColor = new Color(0.20f, 0.42f, 0.25f);
        private const int SkillColumns = 5;
        private const float SkillCellW = 188f, SkillCellH = 172f, SkillGap = 10f, SkillCircle = 116f;

        /// <summary>
        /// 스킬 (2027-01-02 사용자): 모든 스킬을 한 판에, 칸 = 둥근 아이콘 + 이름만. 금빛 = 고유 · 초록 = 익힘 · 초록 테두리 + 붉은 점 = 지금 배울 수 있음 ·
        /// 흰색 = 책 필요 · 회색 = 능력치나 조건 부족. 값 · 조건은 누르면 판에서. 스킬이 늘면 줄이 늘고 화면이 스크롤된다.
        /// </summary>
        private void SkillGrid(RectTransform body, SkillBookService books, GeneralState g)
        {
            var list = books.Listed(Ctx.State, g);
            int known = list.FindAll(x => x.state <= SkillState.Known).Count;
            var card = Ui.Card(body, "Skills", 24, 14);
            Ui.InfoTitle(card, Root, T("ui.general.skillCount", known, list.Count), T("ui.general.skill.legend"), 34, 56, Ui.TitleFont);
            var grid = Ui.Rect(card, "SkillGrid");
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(SkillCellW, SkillCellH);
            gl.spacing = new Vector2(SkillGap, SkillGap);
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gl.constraintCount = SkillColumns;
            gl.childAlignment = TextAnchor.UpperCenter;
            int rows = (list.Count + SkillColumns - 1) / SkillColumns;
            Ui.Size(grid, rows * (SkillCellH + SkillGap));
            foreach (var (s, state) in list)
            {
                var skill = s;
                var cell = Ui.Rect(grid, "Skill_" + s.Id);
                var hit = Ui.Background(cell, new Color(0f, 0f, 0f, 0f)); // 칸 전체가 눌리게 (보이지 않음)
                var circle = Medallion(cell, s.Id, state, SkillCircle);
                circle.anchorMin = circle.anchorMax = circle.pivot = new Vector2(0.5f, 1f);
                circle.anchoredPosition = new Vector2(0f, -4f);
                var name = Ui.Label(cell, T(s.NameKey), 26, TextAnchor.MiddleCenter, state == SkillState.Lacking ? Palette.TextDim : Palette.Text);
                name.fontStyle = FontStyle.Bold;
                name.resizeTextForBestFit = true; name.resizeTextMinSize = 16; name.resizeTextMaxSize = Mathf.RoundToInt(26 * UiStyle.FontScale);
                Ui.Fill(name.rectTransform);
                name.rectTransform.offsetMin = Vector2.zero; name.rectTransform.offsetMax = new Vector2(0f, -(SkillCircle + 8f));
                var btn = cell.gameObject.AddComponent<Button>();
                btn.targetGraphic = hit;
                btn.onClick.AddListener(() => { Sfx.Play("click", 0.5f); SkillSheet(books, g, skill); });
            }
        }

        /// <summary>둥근 스킬 아이콘 (상태 색).</summary>
        private static RectTransform Medallion(Transform parent, string skillId, SkillState state, float size)
        {
            bool filled = state <= SkillState.Known, can = state == SkillState.CanLearn, lacking = state == SkillState.Lacking;
            var edge = can ? Palette.Good : state == SkillState.Innate ? InnateColor : state == SkillState.Known ? KnownColor : Palette.Track;
            var rt = Ui.Rect(parent, "Medallion");
            rt.sizeDelta = new Vector2(size, size);
            var ring = Ui.Background(rt, edge);
            ring.sprite = UiShapes.Circle; ring.raycastTarget = false;
            var face = Ui.Fill(Ui.Rect(rt, "Face"));
            float line = can ? 7f : 3f;
            face.offsetMin = new Vector2(line, line); face.offsetMax = new Vector2(-line, -line);
            var fi = Ui.Background(face, filled ? edge : lacking ? Ui.GroupDim : Palette.Background);
            fi.sprite = UiShapes.Circle; fi.raycastTarget = false;
            var pic = Ui.Rect(rt, "Pic");
            pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0.5f, 0.5f);
            pic.sizeDelta = new Vector2(size * 0.58f, size * 0.58f);
            pic.anchoredPosition = Vector2.zero;
            var img = Ui.Background(pic, filled ? Ui.OnAccent : lacking ? Color.Lerp(Ui.GroupDim, Palette.TextDim, 0.6f) : Palette.Text);
            img.sprite = SegmentArt.SkillIcon(skillId); img.preserveAspect = true; img.raycastTarget = false;
            if (can)
            {
                var dot = Ui.Rect(rt, "Dot");
                dot.anchorMin = dot.anchorMax = dot.pivot = Vector2.one;
                dot.sizeDelta = new Vector2(28f, 28f);
                dot.anchoredPosition = new Vector2(-2f, -2f);
                var di = Ui.Background(dot, Palette.Seal);
                di.sprite = UiShapes.Circle; di.raycastTarget = false;
            }
            return rt;
        }

        /// <summary>스킬을 누르면: 아이콘 · 이름 · 상태 / 요구 능력치와 습득 조건을 막대로 (지금 / 필요) / 가진 책 · [값 구매] [배우기] [금괴 해금].</summary>
        private void SkillSheet(SkillBookService books, GeneralState g, Game.Data.Defs.SkillDef s)
        {
            var state = books.StateOf(Ctx.State, g, s);
            string sid = s.Id;
            var (sheet, close) = Ui.BottomSheet(Root, null, 560);
            Ui.Column(sheet, 14, 0);
            var head = Ui.Row(sheet, "Head", 104, 20);
            Loose(head);
            Ui.Size(Medallion(head, sid, state, 100f), 100, 100).flexibleWidth = 0;
            var name = Ui.Label(head, T(s.NameKey), 40);
            name.font = Ui.TitleFont; name.fontStyle = FontStyle.Bold;
            Ui.Size(name, 100, -1, -1, 1);
            if (state <= SkillState.Known)
            {
                Fit(head, T(state == SkillState.Innate ? "ui.general.skill.innate" : "ui.general.skill.known"), 30, state == SkillState.Innate ? InnateColor : Palette.Good, 100, true);
                Ui.PrimaryButton(sheet, T("ui.common.close"), close, 80, 28);
                Ui.FitSheet(sheet);
                return;
            }
            for (int i = 0; i < s.Requires.Count; i++)
            {
                var r = s.Requires[i];
                var have = CorpsValidator.EffectiveStat(Ctx.Defs, g, r.Stat);
                Need(sheet, r.Stat, T("stat." + r.Stat), have.FloorToLong(), r.Min.FloorToLong(), have >= r.Min, i > 0 && s.RequiresAny);
            }
            bool open = Ctx.State.SkillLearnUnlocks.Contains(sid);
            var progress = books.Progress(g, s);
            if (!open)
                for (int i = 0; i < progress.Count; i++) Need(sheet, null, T("counter." + progress[i].Counter), progress[i].Have, progress[i].Need, progress[i].Met, i > 0 && s.LearnAny);
            Ui.Size(Ui.Label(sheet, T("ui.general.skill.ownedBooks", books.Owned(Ctx.State, sid)), 26, TextAnchor.MiddleLeft, Palette.TextDim), 44);
            var row = Ui.Row(sheet, "Buttons", 84, 10);
            var price = books.Price(sid);
            var buy = price.HasValue ? Ui.CostButton(Ctx, row, T("ui.general.buyBook"), ResourceIds.Gold, price.Value, () => { close(); Buy(books, sid); }, 84, null, 26)
                : Ui.Button(row, T("ui.general.notSold"), () => { }, 84, fontSize: 26);
            Ui.SetEnabled(buy, price.HasValue && Ctx.Resource(ResourceIds.Gold) >= price.Value);
            var unlock = open || books.ConditionsMet(g, s) ? null : new DailyEconomy(Ctx.Defs).UnlockPrice(sid);
            if (unlock != null)
            {
                long gem = unlock.Value;
                var ub = Ui.CostButton(Ctx, row, T("ui.general.unlockShort"), ResourceIds.Gem, gem, () => { close(); bool ok = Ctx.Do(PlayerActionRunner.UnlockSkillLearn(sid)); Reopen(ok ? T("ui.general.unlocked") : T("ui.general.cannotBuy"), !ok); }, 84, null, 26);
                Ui.SetEnabled(ub, Ctx.Resource(ResourceIds.Gem) >= gem);
            }
            var learn = Ui.Button(row, T("ui.general.learn"), () => { close(); Learn(books, sid); }, 84, state == SkillState.CanLearn ? Palette.Seal : (Color?)null, 26);
            Ui.SetEnabled(learn, state == SkillState.CanLearn);
            Ui.FitSheet(sheet);
        }

        /// <summary>필요한 것 한 줄: 아이콘 · 이름 · 막대 · "50 / 70" (채웠으면 초록, 모자라면 붉게). or = 앞줄과 둘 중 하나만 되면 됨.</summary>
        private void Need(RectTransform parent, string icon, string label, long have, long need, bool met, bool or)
        {
            var row = Ui.Row(parent, "Need", 52, 14);
            Loose(row);
            if (or) Fit(row, T("ui.general.skill.or"), 24, Palette.TextDim, 52);
            if (icon != null) Icons.Make(Ctx, row, icon, 40);
            Fit(row, label, 26, Palette.TextDim, 52);
            var color = met ? Palette.Good : Palette.Bad;
            Ui.RoundBar(row, need <= 0 ? 1f : (float)have / need, color);
            Fit(row, have.ToString("N0") + " / " + need.ToString("N0"), 28, color, 52, true);
        }

        // ---------------- 기록 ----------------

        /// <summary>
        /// 기록 (2027-01-02 사용자): 일기토 · 논쟁 → 공격 · 수비 → 깃발 → 전투 중. 수비 · 깃발은 서버가 쌓으므로 (R-217) 받은 뒤 다시 그리고,
        /// 아직 모르거나 서버에 닿지 않으면 그 숫자만 "-".
        /// </summary>
        private void RecordTab(RectTransform body, GeneralState g)
        {
            RectTransform page = null;
            void Draw(Game.Online.FlagRecordResponse flags)
            {
                if (page != null) { page.gameObject.SetActive(false); Object.Destroy(page.gameObject); }
                page = Ui.Rect(body, "Records");
                Ui.Column(page, 14, 0);
                Records(page, g, flags);
            }
            string account = Ctx.AccountId;
            Draw(_flagsOf == account ? _flags : null);
            Ctx.LoadFlagRecords(r =>
            {
                if (r == null || account != Ctx.AccountId) return;
                _flags = r; _flagsOf = account;
                if (page != null) Draw(r);
            });
        }

        /// <summary>마지막으로 받은 깃발 기록 (장수를 넘길 때 숫자가 깜박이지 않게, 탭을 열 때마다 새로 받는다).</summary>
        private static Game.Online.FlagRecordResponse _flags;
        private static string _flagsOf;

        private void Records(RectTransform page, GeneralState g, Game.Online.FlagRecordResponse flags)
        {
            var contests = Ui.Row(page, "Contests", VersusHeight, 14);
            foreach (var (id, icon) in new[] { ("duel", SegmentArt.SkillPrefix + "challenge"), ("debate", SegmentArt.SkillPrefix + "rumor") })
            {
                var (w, l, r, dr, streak) = PracticeService.RecordOf(g, id);
                Versus(contests, icon, T("ui.contest." + id), w, l, w + l + r + dr, T("ui.general.record.more", r, dr, streak));
            }

            Game.Online.FlagRecord mine = null;
            if (flags != null && !flags.Generals.TryGetValue(_generalId, out mine)) mine = new Game.Online.FlagRecord();
            var (aw, al) = FlagRecords.AttackOf(g);
            var battles = Ui.Row(page, "Battles", VersusHeight, 14);
            Versus(battles, "ico.sword", T("ui.general.record.attack"), aw, al, aw + al, null);
            Versus(battles, "ico.hold", T("ui.general.record.defense"), mine?.DefenseWins, mine?.DefenseLosses, (mine?.DefenseWins + mine?.DefenseLosses) ?? 0, null);

            // 깃발: 지금 나가 있으면 그 시간도 지킨 시간에 넣어 보인다
            long now = 0;
            bool away = flags != null && flags.OnFlagSince.TryGetValue(_generalId, out var since) && (now = System.Math.Max(0, flags.NowUnixSeconds - since)) >= 0;
            var flag = Ui.Card(page, "Flag", 22, 12);
            var head = BoxTitle(flag, "ico.flag", T("ui.general.record.flag"));
            if (away)
            {
                var tag = Ui.Tag(head, T("ui.general.record.away", Span(now)), Palette.Good, 24, 44);
                Ui.Size(tag, 44).flexibleWidth = 0;
            }
            var fr = Ui.Row(flag, "Numbers", 92, 8);
            Number(fr, null, mine?.Taken.ToString("N0"), T("ui.general.record.taken"));
            Number(fr, null, mine?.Lost.ToString("N0"), T("ui.general.record.lost"));
            Number(fr, null, mine == null ? null : Span(mine.HeldSeconds + now), T("ui.general.record.held"));
            Number(fr, null, mine == null ? null : Span(System.Math.Max(mine.LongestSeconds, now)), T("ui.general.record.longest"));

            var fight = Ui.Card(page, "Fight", 22, 12);
            BoxTitle(fight, "ico.battle", T("ui.general.record.fight"));
            var gr = Ui.Row(fight, "Numbers", 148, 8);
            foreach (var (kind, icon) in new[] { ("skillUsed", "ico.skill"), ("hiddenFound", SegmentArt.SkillPrefix + "reveal"), ("ambushed", SegmentArt.SkillPrefix + "ambush"), ("fireHit", SegmentArt.SkillPrefix + "fireAttack") })
            {
                g.Records.TryGetValue(BattleRecords.Counter(kind), out var n);
                Number(gr, icon, n.ToString("N0"), T("ui.general.record." + kind));
            }
        }

        private const float VersusHeight = 214f;

        /// <summary>한 줄의 칸들을 글자 길이와 상관없이 같은 너비로.</summary>
        private static void Equal(RectTransform cell)
        {
            var le = Ui.Size(cell);
            le.minWidth = 0f; le.preferredWidth = 0f; le.flexibleWidth = 1f;
        }

        /// <summary>상자 머리: 그림 + 제목 + 오른쪽 끝까지 빈 자리.</summary>
        private static RectTransform BoxTitle(RectTransform card, string icon, string title)
        {
            var head = Ui.Row(card, "Title", 48, 12);
            Loose(head);
            var pic = Ui.Rect(head, "Icon");
            Ui.Size(pic, 40, 40).flexibleWidth = 0;
            var img = Ui.Background(pic, Palette.Text);
            img.sprite = SegmentArt.Icon(icon); img.preserveAspect = true; img.raycastTarget = false;
            var t = Fit(head, title, 30, Palette.Text, 48, true);
            Ui.Size(Ui.Rect(head, "Gap"), 48, 0).flexibleWidth = 1;
            return head;
        }

        /// <summary>전적 상자: 제목 (오른쪽 = ⓘ 또는 "12전") · "9승 3패" · 승률 막대. 모르면 (null) "-".</summary>
        private void Versus(RectTransform row, string icon, string title, long? wins, long? losses, long total, string tip)
        {
            var box = Ui.Card(row, "Versus", 22, 10);
            Equal(box);
            var head = BoxTitle(box, icon, title);
            if (tip != null) Ui.SmallInfo(head, a => Ui.TextTip(Root, a, tip), 42);
            else if (wins.HasValue) Fit(head, T("ui.general.record.total", total.ToString("N0")), 26, Palette.TextDim, 48);
            var big = Ui.Label(box, wins.HasValue ? Ui.Colored(T("ui.general.record.wins", wins), Palette.Good) + "  " + Ui.Colored(T("ui.general.record.losses", losses), Palette.Bad) : "-", 40);
            big.fontStyle = FontStyle.Bold;
            Ui.Size(big, 56);
            var line = Ui.Row(box, "Rate", 36, 12);
            Loose(line);
            Ui.RoundBar(line, total > 0 ? (float)(wins ?? 0) / total : 0f, Palette.Good);
            Fit(line, total > 0 ? (wins ?? 0) * 100 / total + "%" : "-", 26, Palette.Text, 36, true);
        }

        /// <summary>숫자 한 칸: (그림) · 큰 숫자 · 짧은 이름.</summary>
        private static void Number(RectTransform row, string icon, string value, string label)
        {
            var cell = Ui.Rect(row, "Number");
            Equal(cell);
            Ui.Column(cell, 4, 0);
            if (icon != null)
            {
                var holder = Ui.Rect(cell, "Icon");
                Ui.Size(holder, 52);
                Icons.Centered(holder, icon, 48, Palette.Text);
            }
            var n = Ui.Label(cell, value ?? "-", 36, TextAnchor.MiddleCenter);
            n.fontStyle = FontStyle.Bold; n.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(n, 50);
            Ui.Size(Ui.Label(cell, label, 24, TextAnchor.MiddleCenter, Palette.TextDim), 34);
        }

        /// <summary>시간 길이: 1시간 안 = 분, 사흘 안 = 시간, 그 뒤 = 일.</summary>
        private string Span(long seconds) =>
            seconds < 3600 ? T("ui.general.record.minutes", seconds / 60) : seconds < 3 * 86400 ? T("ui.general.record.hours", seconds / 3600) : T("ui.general.record.days", seconds / 86400);

        private void Buy(SkillBookService books, string skillId)
        {
            bool ok = Ctx.Do(PlayerActionRunner.BuySkillBook(skillId));
            Reopen(ok ? T("ui.general.bought") : T("ui.general.cannotBuy"), !ok);
        }

        private void Learn(SkillBookService books, string skillId)
        {
            // 안 되는 까닭을 먼저 보고, 되면 행동으로 (서버도 같은 규칙으로 적용, R-41)
            var r = books.Check(Ctx.State, _generalId, skillId);
            if (r == LearnCheck.Ok && !Ctx.Do(PlayerActionRunner.LearnSkill(_generalId, skillId))) r = books.Check(Ctx.State, _generalId, skillId);
            Reopen(r == LearnCheck.Ok ? T("ui.general.learned") : T("ui.learn." + r), r != LearnCheck.Ok);
        }

        private void LimitBreak()
        {
            bool ok = Ctx.Do(PlayerActionRunner.LimitBreak(_generalId));
            Reopen(ok ? T("ui.limitBreak.done", LimitBreakService.MaxLevelOf(Ctx.Defs, Ctx.State.FindGeneral(_generalId))) : T("ui.limitBreak." + new LimitBreakService(Ctx.Defs).Check(Ctx.State, _generalId)), !ok);
        }

        /// <summary>결과를 공통 토스트로 알리고 다시 그린다 (2026-11-20: 글줄 대신). bad = 실패(붉은 띠).</summary>
        private void Reopen(string notice, bool bad = false)
        {
            App.Show(new GeneralScreen(_generalId, _back));
            Toast.Show(notice, bad);
        }
    }
}
