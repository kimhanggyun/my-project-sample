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
            else if (_tab == "skill") SkillGrid(body, books, g, gdef);
            else RecordTab(body, g);
        }

        /// <summary>오른쪽 칸: "Lv.2" (/ 최대 Lv.50) · 경험 막대 · "다음 레벨까지 95" · 레벨마다 성장 세 줄 (연습 대결 버튼은 뺌, 2026-12-01 사용자).</summary>
        /// <summary>
        /// 레벨 카드 (2026-12-01 사용자: 한계 돌파처럼 카드로, "Lv.2 통솔 60.0 → Lv.3 통솔 60.6"): 제목 "레벨" · 경험 막대 (다음 레벨까지),
        /// 표 = 능력치마다 [아이콘 · 이름] 지금 → 다음 레벨 (+성장). 최대 레벨이면 다음 칸 대신 안내.
        /// </summary>
        private void LevelCard(RectTransform body, GeneralState g, Game.Data.Defs.GeneralDef gdef)
        {
            var card = Ui.Card(body, "Level", 24, 10);
            var head = Ui.Row(card, "Head", 56, 12);
            head.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            head.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var title = Ui.Label(head, T("ui.general.levelTitle"), 40);
            title.font = Ui.TitleFont;
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(title, 56, -1, -1, 1);
            var cap = Ui.Label(head, T("ui.general.cap", LimitBreakService.MaxLevelOf(Ctx.Defs, g)), 24, TextAnchor.MiddleRight, Palette.TextDim);
            cap.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(cap, 56, cap.preferredWidth + 4).flexibleWidth = 0;
            long need = Ctx.Defs.Levels.ExpToNext(g.Level);
            bool max = need <= 0 || g.Level >= LimitBreakService.MaxLevelOf(Ctx.Defs, g);
            Ui.GaugeRow(card, T("ui.general.exp"), max ? 1f : Mathf.Clamp01((float)g.Exp / need), new Color(0.247f, 0.435f, 0.69f),
                max ? T("ui.general.maxLevel") : g.Exp.ToString("N0") + " / " + need.ToString("N0") + "  " + Ui.Colored(T("ui.general.toNext", (need - g.Exp).ToString("N0")), Palette.TextDim), barWidth: 420);
            // 표 머리: Lv.2 → Lv.3
            var th = TableRow(card, 50);
            Cell(th, "", 230, TextAnchor.MiddleLeft, Palette.TextDim, 24);
            Cell(th, "Lv." + g.Level, 170, TextAnchor.MiddleRight, Palette.TextDim, 26).fontStyle = FontStyle.Bold;
            Cell(th, "", 80, TextAnchor.MiddleCenter, Palette.TextDim, 24);
            Cell(th, max ? "" : "Lv." + (g.Level + 1), 170, TextAnchor.MiddleRight, Palette.Good, 26).fontStyle = FontStyle.Bold;
            Ctx.Defs.Generals.TryGetValue(_generalId, out var def);
            foreach (var id in MainStats)
            {
                double now = def != null ? def.Stats.Get(id).ToDisplayDouble() : 0;
                if (g.StatGrowth.TryGetValue(id, out var add)) now += add.ToDisplayDouble();
                double rate = gdef != null && gdef.GrowthRates.TryGetValue(id, out var gr) ? gr.ToDisplayDouble() : 0;
                var row = TableRow(card, 56);
                var nameBox = Ui.Rect(row, "Name");
                Ui.Size(nameBox, 56, 230).flexibleWidth = 0;
                var nb = nameBox.gameObject.AddComponent<HorizontalLayoutGroup>();
                nb.spacing = 10; nb.childAlignment = TextAnchor.MiddleLeft; nb.childControlWidth = nb.childControlHeight = true; nb.childForceExpandWidth = nb.childForceExpandHeight = false;
                Icons.Make(Ctx, nameBox, id, 40);
                var sn = Ui.Label(nameBox, T("stat." + id), 26, TextAnchor.MiddleLeft, Palette.TextDim);
                sn.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(sn, 56, sn.preferredWidth + 4).flexibleWidth = 0;
                Cell(row, now.ToString("0.0"), 170, TextAnchor.MiddleRight, Palette.Text, 30);
                Cell(row, max ? "" : "→", 80, TextAnchor.MiddleCenter, Palette.TextDim, 30);
                if (max) Cell(row, "", 170, TextAnchor.MiddleRight, Palette.Text, 30);
                else Cell(row, (now + rate).ToString("0.0"), 170, TextAnchor.MiddleRight, Palette.Good, 30).fontStyle = FontStyle.Bold;
                Cell(row, max ? "" : "(+" + rate.ToString("0.0") + ")", 150, TextAnchor.MiddleLeft, Palette.Good, 24);
            }
            if (max) Ui.Size(Ui.Label(card, T("ui.general.maxLevelNote"), 22, TextAnchor.MiddleLeft, Palette.TextDim), 36);
        }

        private static RectTransform TableRow(RectTransform card, float h)
        {
            var row = Ui.Row(card, "Row", h, 0);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            return row;
        }

        private static Text Cell(RectTransform row, string text, float w, TextAnchor align, Color color, int size)
        {
            var t = Ui.Label(row, text, size, align, color);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(t, 50, w).flexibleWidth = 0;
            return t;
        }

        /// <summary>
        /// 한계 돌파 (2026-12-01 사용자 "한계돌파스러움"): 큰 별 (돌파한 만큼 금빛) · "최대 Lv.50 → Lv.60" · 조각 막대 (가진 / 필요) · 붉은 인장 [돌파] 버튼.
        /// </summary>
        private void LimitBreakCard(RectTransform body, GeneralState g)
        {
            if (Ctx.Defs.Gacha.MaxLimitBreak <= 0) return;
            var lb = new LimitBreakService(Ctx.Defs);
            int stage = g.LimitBreak, maxStage = Ctx.Defs.Gacha.MaxLimitBreak;
            var card = Ui.Card(body, "LimitBreak", 24, 12);
            var title = Ui.Label(card, T("ui.limitBreak.title"), 40);
            title.font = Ui.TitleFont;
            Ui.Size(title, 56);
            var stars = Ui.Row(card, "Stars", 96, 6);
            stars.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            stars.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var gold = new Color(0.86f, 0.66f, 0.18f);
            for (int i = 0; i < maxStage; i++)
            {
                var st = Ui.Label(stars, i < stage ? "★" : "☆", 80, TextAnchor.MiddleCenter, i < stage ? gold : Palette.Track);
                Ui.Size(st, 96, 96).flexibleWidth = 0;
            }
            int capNow = LimitBreakService.MaxLevelOf(Ctx.Defs, g);
            var cost = lb.NextCost(g);
            long have = LimitBreakService.Shards(Ctx.State, _generalId);
            var capLine = Ui.Label(card, cost.HasValue ? T("ui.limitBreak.capLine", capNow, capNow + Ctx.Defs.Gacha.LevelCapPerStage) : T("ui.limitBreak.capMax", capNow), 30, TextAnchor.MiddleCenter);
            Ui.Size(capLine, 48);
            if (cost.HasValue)
            {
                // 조각 막대와 같은 줄 오른쪽에 [돌파] (2026-12-01 사용자)
                var shardRow = Ui.Row(card, "Shards", 80, 16);
                shardRow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                shardRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                var gaugeBox = Ui.Rect(shardRow, "Gauge");
                Ui.Size(gaugeBox, 80, -1, -1, 1);
                Ui.Column(gaugeBox, 0, 0).childAlignment = TextAnchor.MiddleLeft;
                Ui.GaugeRow(gaugeBox, T("ui.limitBreak.shards"), Mathf.Clamp01((float)have / System.Math.Max(1, cost.Value)), gold,
                    have.ToString("N0") + " / " + cost.Value.ToString("N0"), barWidth: 420);
                var b = Ui.Button(shardRow, T("ui.limitBreak.go"), LimitBreak, 76, Palette.Seal, 30);
                b.GetComponentInChildren<Text>().color = Ui.OnAccent;
                Ui.Size(b, 76, 200).flexibleWidth = 0;
                Ui.SetEnabled(b, lb.Check(Ctx.State, _generalId) == LimitBreakService.Ok);
                if (have < cost.Value) Ui.Size(Ui.Label(card, T("ui.limitBreak.howShards"), 22, TextAnchor.MiddleCenter, Palette.TextDim), 36);
            }
        }

        /// <summary>
        /// 스킬 = 격자 (2026-12-01 사용자 "빙고처럼"): 모든 스킬을 5칸씩, 칸 = 이름 + 한 줄 상태.
        /// 고유 = 금빛 · 익힘 = 짙은 초록 · 배울 수 있음 = 초록 테두리 · 그 밖 = 흐리게(책 × N / 조건). 누르면 아래에서 판 (요구 · 진행 · [구매] [배우기] [해금]).
        /// </summary>
        private void SkillGrid(RectTransform body, SkillBookService books, GeneralState g, Game.Data.Defs.GeneralDef gdef)
        {
            int known = 0;
            foreach (var s in Ctx.Defs.Skills.Values) if (books.Knows(g, s.Id)) known++;
            var head = Ui.Row(body, "SkillHead", 50, 12);
            head.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            head.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var hl = Ui.Label(head, T("ui.general.skillCount", known, Ctx.Defs.Skills.Count), 28);
            hl.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(hl, 50, -1, -1, 1);
            // 범례
            var legend = Ui.Row(body, "Legend", 40, 16);
            legend.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            legend.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            foreach (var (key, color) in new[] { ("innate", InnateColor), ("known", KnownColor), ("canLearn", Palette.Good), ("locked", Palette.Track) })
            {
                var chip = Ui.Rect(legend, "Chip");
                Ui.Size(chip, 28, 28).flexibleWidth = 0;
                var ci = Ui.Background(chip, color); ci.sprite = UiShapes.Rounded(6); ci.type = Image.Type.Sliced;
                var cl = Ui.Label(legend, T("ui.general.skill." + key), 22, TextAnchor.MiddleLeft, Palette.TextDim);
                cl.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(cl, 40, cl.preferredWidth + 6).flexibleWidth = 0;
            }

            var grid = Ui.Rect(body, "SkillGrid");
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(196, 104);
            gl.spacing = new Vector2(12, 12);
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gl.constraintCount = 5;
            gl.childAlignment = TextAnchor.UpperCenter;
            int rows = (Ctx.Defs.Skills.Count + 4) / 5;
            Ui.Size(grid, rows * 116);
            foreach (var s in Ctx.Defs.Skills.Values)
            {
                string sid = s.Id;
                bool innate = gdef?.InnateSkills != null && System.Linq.Enumerable.Contains(gdef.InnateSkills, sid);
                bool knows = books.Knows(g, sid);
                var check = knows ? LearnCheck.Ok : books.Check(Ctx.State, _generalId, sid);
                bool can = !knows && check == LearnCheck.Ok;
                var cell = Ui.Rect(grid, "Skill_" + sid);
                Color back = innate ? InnateColor : knows ? KnownColor : Palette.Card;
                var bi = Ui.Background(cell, back); bi.sprite = UiShapes.Rounded(12); bi.type = Image.Type.Sliced;
                if (can || (!knows && !innate))
                {
                    var ring = Ui.Fill(Ui.Rect(cell, "Ring"));
                    var ri = ring.gameObject.AddComponent<Image>();
                    ri.sprite = UiKit.Ring(12, can ? 4 : 2); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
                    ri.color = can ? Palette.Good : Palette.Track;
                }
                bool onColor = innate || knows;
                var name = Ui.Label(cell, T(s.NameKey), 26, TextAnchor.MiddleCenter, onColor ? Ui.OnAccent : can ? Palette.Text : Palette.TextDim);
                name.fontStyle = FontStyle.Bold;
                name.resizeTextForBestFit = true; name.resizeTextMinSize = 16; name.resizeTextMaxSize = Mathf.RoundToInt(26 * UiStyle.FontScale);
                Ui.Fill(name.rectTransform);
                name.rectTransform.offsetMin = new Vector2(8, 34); name.rectTransform.offsetMax = new Vector2(-8, -8);
                var btn = cell.gameObject.AddComponent<Button>();
                btn.targetGraphic = bi;
                btn.onClick.AddListener(() => { Sfx.Play("click", 0.5f); SkillSheet(books, g, sid, innate); });
                // 아랫줄 (2026-12-01 사용자 "아직" 대신 필요한 것): 책 없음 = [엽전] 책 값, 책은 있는데 조건 미달 = [금괴] 해금 값, 둘 다면 "습득 가능".
                // 값 꼬리표만 누르면 상점으로 (칸의 나머지는 판)
                string sub = innate ? T("ui.general.skill.innate") : knows ? T("ui.general.skill.known") : can ? T("ui.general.skill.canLearn") : null;
                if (sub != null)
                {
                    var sl = Ui.Label(cell, sub, 19, TextAnchor.MiddleCenter, onColor ? Ui.OnAccent : Palette.Good);
                    Ui.Fill(sl.rectTransform);
                    sl.rectTransform.offsetMin = new Vector2(6, 6); sl.rectTransform.offsetMax = new Vector2(-6, -66);
                    continue;
                }
                var price = books.Price(sid);
                var unlock = check == LearnCheck.ConditionNotMet ? new DailyEconomy(Ctx.Defs).UnlockPrice(sid) : null;
                if (books.Owned(Ctx.State, sid) <= 0 && price.HasValue)
                    PriceChip(cell, ResourceIds.Gold, price.Value, () => { ShopTabView.Tab = ShopTabView.Gold; ShopTabView.FocusSkill = sid; App.ShowMain("shop"); });
                else if (unlock != null)
                    PriceChip(cell, ResourceIds.Gem, unlock.Value, () => { ShopTabView.Tab = ShopTabView.Cash; App.ShowMain("shop"); });
                else
                {
                    var sl = Ui.Label(cell, books.Owned(Ctx.State, sid) > 0 ? T("ui.general.skill.notMet") : T("ui.general.notSold"), 19, TextAnchor.MiddleCenter, Palette.TextDim);
                    Ui.Fill(sl.rectTransform);
                    sl.rectTransform.offsetMin = new Vector2(6, 6); sl.rectTransform.offsetMax = new Vector2(-6, -66);
                }
            }
        }

        /// <summary>스킬 칸 아래 값 꼬리표 (재화 아이콘 + 값): 이것만 누르면 상점으로.</summary>
        private void PriceChip(RectTransform cell, string resource, long amount, System.Action go)
        {
            var chip = Ui.Rect(cell, "Price");
            chip.anchorMin = new Vector2(0.5f, 0f); chip.anchorMax = new Vector2(0.5f, 0f); chip.pivot = new Vector2(0.5f, 0f);
            chip.anchoredPosition = new Vector2(0f, 6f);
            var bg = Ui.Background(chip, new Color(0.16f, 0.13f, 0.10f, 0.08f));
            bg.sprite = UiShapes.Rounded(10); bg.type = Image.Type.Sliced;
            var h = chip.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(10, 12, 2, 2); h.spacing = 4; h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            var fit = chip.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize; fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Icons.Make(Ctx, chip, resource, 26);
            var t = Ui.Label(chip, amount.ToString("N0"), 20, TextAnchor.MiddleLeft, Ctx.Resource(resource) >= amount ? Palette.Text : Palette.Bad);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(t, 30, t.preferredWidth + 2);
            var b = chip.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); go(); });
        }

        private static readonly Color InnateColor = new Color(0.72f, 0.55f, 0.18f);
        private static readonly Color KnownColor = new Color(0.20f, 0.42f, 0.25f);

        /// <summary>스킬 칸을 누르면: 이름 · 상태 · 요구 능력치 · 얻기 조건 진행 · 가진 책 / [구매] [배우기] [금괴 해금].</summary>
        private void SkillSheet(SkillBookService books, GeneralState g, string sid, bool innate)
        {
            var s = Ctx.Defs.Skills[sid];
            bool knows = books.Knows(g, sid);
            var check = knows ? LearnCheck.Ok : books.Check(Ctx.State, _generalId, sid);
            var (card, close) = Ui.BottomSheet(Root, T(s.NameKey), 560);
            Ui.Column(card, 12, 0);
            string state = innate ? T("ui.general.skill.innate") : knows ? T("ui.general.skill.known") : check == LearnCheck.Ok ? T("ui.general.skill.canLearn") : T("ui.learn." + check);
            Ui.Size(Ui.Label(card, state, 28, TextAnchor.MiddleLeft, knows || check == LearnCheck.Ok ? Palette.Good : Palette.Bad), 44);
            if (s.Requires != null && s.Requires.Count > 0)
            {
                // 요구 = 능력치 아이콘 + 값 (2026-12-02 사용자 "아이콘 사용하라니깐") — 이 장수가 채웠으면 초록, 모자라면 빨강
                var reqRow = Ui.Row(card, "Requires", 44, 10);
                var rh = reqRow.GetComponent<HorizontalLayoutGroup>();
                rh.childForceExpandWidth = false; rh.childAlignment = TextAnchor.MiddleLeft;
                var rl = Ui.Label(reqRow, T("ui.general.skill.requiresLabel"), 24, TextAnchor.MiddleLeft, Palette.TextDim);
                rl.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(rl, 44, rl.preferredWidth + 4).flexibleWidth = 0;
                for (int i = 0; i < s.Requires.Count; i++)
                {
                    var r = s.Requires[i];
                    if (i > 0)
                    {
                        var sep = Ui.Label(reqRow, s.RequiresAny ? "/" : "·", 24, TextAnchor.MiddleCenter, Palette.TextDim);
                        Ui.Size(sep, 44, 16).flexibleWidth = 0;
                    }
                    bool met = CorpsValidator.EffectiveStat(Ctx.Defs, g, r.Stat) >= r.Min;
                    Icons.Value(Ctx, reqRow, r.Stat, r.Min.FloorToLong().ToString(), 36, 26, met ? Palette.Good : Palette.Bad);
                }
            }
            var prog = new List<string>();
            foreach (var p in books.Progress(g, s))
                prog.Add(Ui.Colored(T("ui.general.progress", T("counter." + p.Counter), p.Have, p.Need), p.Met ? Palette.Good : Palette.TextDim));
            if (prog.Count > 0) Ui.Size(Ui.Label(card, string.Join("\n", prog), 24, TextAnchor.UpperLeft), 36 * prog.Count + 4);
            if (knows) { Ui.PrimaryButton(card, T("ui.common.close"), close, 80, 28); return; }
            Ui.Size(Ui.Label(card, T("ui.general.skill.ownedBooks", books.Owned(Ctx.State, sid)), 24, TextAnchor.MiddleLeft, Palette.TextDim), 40);
            var row = Ui.Row(card, "Buttons", 80, 10);
            var price = books.Price(sid);
            var buy = price.HasValue ? Ui.CostButton(Ctx, row, T("ui.general.buyBook"), ResourceIds.Gold, price.Value, () => { close(); Buy(books, sid); }, 80, null, 24)
                : Ui.Button(row, T("ui.general.notSold"), () => { }, 80, fontSize: 24);
            Ui.SetEnabled(buy, price.HasValue && Ctx.Resource(ResourceIds.Gold) >= price.Value);
            var learn = Ui.Button(row, T("ui.general.learn"), () => { close(); Learn(books, sid); }, 80, check == LearnCheck.Ok ? Palette.Seal : (Color?)null, 24);
            Ui.SetEnabled(learn, check == LearnCheck.Ok);
            var unlock = check == LearnCheck.ConditionNotMet ? new DailyEconomy(Ctx.Defs).UnlockPrice(sid) : null;
            if (unlock != null)
            {
                long gem = unlock.Value;
                var ub = Ui.CostButton(Ctx, row, T("ui.general.unlockShort"), ResourceIds.Gem, gem, () => { close(); bool ok = Ctx.Do(PlayerActionRunner.UnlockSkillLearn(sid)); Reopen(ok ? T("ui.general.unlocked") : T("ui.cos.notEnough.gem"), !ok); }, 80, null, 22);
                Ui.SetEnabled(ub, Ctx.Resource(ResourceIds.Gem) >= gem);
            }
        }

        /// <summary>
        /// 기록 (2026-12-01 사용자 "알아보기 쉽지 않고 답답"): 대결마다 타일 = 큰 "4승 1패" · 승률 막대 · 퇴각 · 무 · 연승,
        /// 그 아래 전투 기록 (장수 기록 카운터: 숨은 적을 찾아냄 3 …) 두 칸 격자. 내 장수면 용병 안내.
        /// </summary>
        private void RecordTab(RectTransform body, GeneralState g)
        {
            Ui.Size(Ui.Label(body, T("ui.general.record.contests"), 28, TextAnchor.MiddleLeft, Palette.TextDim), 44);
            var tiles = Ui.Row(body, "Contests", 230, 16);
            foreach (var c in new[] { "duel", "debate" })
            {
                var (w, l, r, dr, streak) = PracticeService.RecordOf(g, c);
                long total = w + l + r + dr;
                var tile = Ui.Card(tiles, "Contest_" + c, 20, 6);
                Ui.Size(Ui.Label(tile, T("ui.contest." + c), 28, TextAnchor.MiddleLeft, Palette.TextDim), 40);
                var big = Ui.Label(tile, Ui.Colored(T("ui.general.record.wins", w), Palette.Good) + "  " + Ui.Colored(T("ui.general.record.losses", l), Palette.Bad), 44);
                big.fontStyle = FontStyle.Bold;
                Ui.Size(big, 60);
                Ui.GaugeRow(tile, T("ui.general.record.rate"), total > 0 ? (float)w / total : 0f, Palette.Good, total > 0 ? (w * 100 / total) + "%" : "—", barWidth: 220);
                Ui.Size(Ui.Label(tile, T("ui.general.record.more", r, dr, streak), 22, TextAnchor.MiddleLeft, Palette.TextDim), 36);
            }
            Ui.Size(Ui.Label(body, T("ui.general.record.battle"), 28, TextAnchor.MiddleLeft, Palette.TextDim), 44);
            var keys = new List<string>();
            foreach (var kv in g.Records) if (kv.Key.StartsWith("battle.", System.StringComparison.Ordinal) && kv.Value > 0 && Ctx.Defs.Strings.ContainsKey("counter." + kv.Key)) keys.Add(kv.Key); // 이름이 있는 기록만 (안쪽 알림 · 대기 등은 뺌)
            keys.Sort(System.StringComparer.Ordinal);
            if (keys.Count == 0) Ui.Size(Ui.Label(body, T("ui.general.record.none"), 24, TextAnchor.MiddleLeft, Palette.TextDim), 40);
            else
            {
                var grid = Ui.Rect(body, "BattleRecords");
                var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
                gl.cellSize = new Vector2(505, 64);
                gl.spacing = new Vector2(20, 10);
                gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                gl.constraintCount = 2;
                Ui.Size(grid, ((keys.Count + 1) / 2) * 74);
                foreach (var k in keys)
                {
                    var cell = Ui.Rect(grid, k);
                    var cb = Ui.Background(cell, Palette.Card); cb.sprite = UiShapes.Rounded(10); cb.type = Image.Type.Sliced;
                    var kl = Ui.Label(cell, T("counter." + k), 24, TextAnchor.MiddleLeft);
                    Ui.Fill(kl.rectTransform); kl.rectTransform.offsetMin = new Vector2(18, 0); kl.rectTransform.offsetMax = new Vector2(-110, 0);
                    var kv = Ui.Label(cell, g.Records[k].ToString("N0"), 30, TextAnchor.MiddleRight);
                    kv.fontStyle = FontStyle.Bold;
                    Ui.Fill(kv.rectTransform); kv.rectTransform.offsetMax = new Vector2(-18, 0);
                }
            }
            if (_generalId == AvatarGeneral.GeneralId)
            {
                var merc = Ui.Card(body, "Merc", 18, 6);
                Ui.Label(merc, T("ui.general.mercNote"), 22, TextAnchor.MiddleLeft, Palette.TextDim);
                Ui.Button(merc, T("ui.general.toMerc"), () => App.ShowMain("hiring"), 72, fontSize: 24);
            }
        }

        private static Color GradeColor(string grade) => grade switch
        {
            "legend" => new Color(0.78f, 0.59f, 0.18f),
            "myth" => new Color(0.72f, 0.18f, 0.16f),
            "hero" => new Color(0.47f, 0.31f, 0.63f),
            "rare" => new Color(0.25f, 0.44f, 0.69f),
            "advanced" => new Color(0.24f, 0.48f, 0.25f),
            _ => new Color(0.55f, 0.52f, 0.47f),
        };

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
