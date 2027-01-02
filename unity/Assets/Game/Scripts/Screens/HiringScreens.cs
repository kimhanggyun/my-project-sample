using System.Linq;
using System.Collections.Generic;
using Game.Campaign.Roster;
using Game.Economy;
using Game.Flow;
using Game.Online;
using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 용병 탭 (09 시안, hiring-v2.md, R-98 · R-99): 위 탭 용병 고용 · 내 용병 등록.
    /// 용병 고용 = 등록자(유저)마다 카드 하나 (닉네임 장수 + 그 부대), 세트 하나로만 빌림 (R-179, 2026-12-02 사용자: 부대만 · 장수만 없음) → [고용]은 다음 공격에 데려갈 용병으로 담는다 (한 공격에 하나 R-211, 자리는 출진판에서). 유저 용병 아래에 떠돌이 용병 (R-212).
    /// 내 용병 등록 = 닉네임 장수 카드 · 내 등록 해제 · 등록(장수 · 내가 이끄는 부대). 영토 깃발에 나가 있으면 등록 불가.
    /// 배신 · 반간은 전투 규칙(R-99)과 출진 준비가 다룬다 — 이 화면은 배신을 알려 주지 않는다.
    /// </summary>
    public sealed class HiringTabView : ITabView
    {
        private static string _tab = "hire";
        /// <summary>위 탭 (hire · mine), 캡처 투어용.</summary>
        internal static string Tab { get => _tab; set => _tab = value; }
        /// <summary>정렬 (09 시안 2): 승률 · 레벨 · 가격(싼 것).</summary>
        private static string _sort = "win";
        /// <summary>병종 거르기 (null = 모두): 그 병종 부대를 등록한 사람만.</summary>
        private static string _troop;

        public void Build(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            if (!ctx.HiringAvailable)
            {
                Ui.Column(root, 12, 16);
                Ui.Label(root, ctx.T("ui.hire.offline"), Ui.FontBody, TextAnchor.MiddleCenter, Palette.TextDim);
                return;
            }
            var (header, body, _) = Ui.PageLayout(root, 0);
            ScrollMemory.Keep(body, "hiring." + _tab);
            Ui.MidTabs(header, new[] { ("hire", ctx.T("ui.merc.tab.hire")), ("mine", ctx.T("ui.merc.tab.mine")) }, _tab, id => { _tab = id; app.ShowMain("hiring"); });
            if (_tab == "hire") BuildHire(app, root, header, body);
            else BuildMine(app, root, body);
        }

        private static void BuildHire(GameApp app, RectTransform root, RectTransform header, RectTransform body)
        {
            var ctx = app.Context;
            var next = ctx.NextHires;
            if (!next.IsEmpty)
            {
                // 다음 공격에 데려갈 용병 + [빼기]
                var q = Ui.Row(header, "Queued", 64, 12);
                var qh = q.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
                qh.childForceExpandWidth = false; qh.childAlignment = TextAnchor.MiddleLeft;
                var ql = Ui.Label(q, ctx.T("ui.merc.queued", HireText.Name(ctx, next.Pick.Listing)), 25, TextAnchor.MiddleLeft, Palette.Good);
                ql.fontStyle = FontStyle.Bold;
                Ui.Size(ql, 64, -1, -1, 1);
                Ui.Size(Ui.SecondaryButton(q, ctx.T("ui.merc.drop"), () => { ctx.ClearNextHires(); app.ShowMain("hiring"); }, 56, 24), 56, 130).flexibleWidth = 0;
            }
            var loading = Ui.Label(body, ctx.T("ui.hire.loading"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.TextDim);
            Fetch(ctx, () => body != null, (gres, sets) =>
            {
                Object.Destroy(loading.gameObject);
                if (gres == null) { Ui.Label(body, ctx.T("ui.hire.failed"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.Bad); return; }
                Filters(ctx, root, body, gres, sets, () => app.ShowMain("hiring"));
                long now = ctx.Clock.UtcNow.ToUnixTimeSeconds();
                var shown = Visible(sets);
                foreach (var l in shown) ListingCard(app, root, body, l, State(ctx, gres, l, now));
                if (shown.Count == 0) Ui.EmptyNote(body, ctx.T("ui.hire.empty"));
            });
        }

        /// <summary>고용할 수 있는 용병 목록을 받는다 (내 등록 빼고, 등록자 닉네임까지). 못 받으면 gres = null. alive가 false면 (화면이 닫힘) 아무것도 안 함.</summary>
        private static void Fetch(GameContext ctx, System.Func<bool> alive, System.Action<HireListResponse, List<HireListing>> done)
        {
            ctx.LoadListings(HireKinds.General, gres =>
            {
                if (!alive()) return;
                if (gres == null) { done(null, null); return; }
                // 용병 = 닉네임 장수 + 그 부대 한 세트 (R-179, 2026-12-02 사용자) — 내 등록은 빼고
                var sets = gres.Listings.FindAll(l => l.IsSet && l.OwnerAccountId != ctx.AccountId);
                foreach (var l in sets) l.TroopType = Game.Campaign.Roster.RetiredTroops.Of(l.TroopType); // 예전 첨병 등록 = 보병 (R-204)
                var owners = new List<string>();
                foreach (var l in sets) if (!Wanderers.IsWanderer(l.Id) && !owners.Contains(l.OwnerAccountId)) owners.Add(l.OwnerAccountId);
                // 등록자 닉네임까지 받은 뒤 한 번만 그린다 (id → 닉네임으로 바뀌며 깜빡이지 않게)
                ctx.LoadNames(owners, () => { if (alive()) done(gres, sets); });
            });
        }

        /// <summary>한 줄: [정렬 ▾] [병종 ▾] … 고용 0 / 10 (등록이 없으면 거르기는 숨김, 2027-01-01 시안).</summary>
        private static void Filters(GameContext ctx, RectTransform root, RectTransform parent, HireListResponse gres, List<HireListing> sets, System.Action redraw)
        {
            var troopTypes = new List<string>();
            foreach (var l in sets) if (!troopTypes.Contains(l.TroopType)) troopTypes.Add(l.TroopType);
            if (_troop != null && !troopTypes.Contains(_troop)) _troop = null;
            var filters = Ui.Row(parent, "Filters", 72, 12);
            filters.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            filters.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
            if (sets.Count > 0)
            {
                var sortOpts = new List<(string, string)> { ("win", ctx.T("ui.merc.sort.win")), ("level", ctx.T("ui.merc.sort.level")), ("price", ctx.T("ui.merc.sort.price")) };
                Ui.PickButton(filters, root, ctx.T("ui.merc.sort." + _sort), sortOpts, _sort, id => { _sort = id; redraw(); }, 220);
                var troopOpts = new List<(string, string)> { ("", ctx.T("ui.merc.troopAll")) };
                foreach (var tt in troopTypes) troopOpts.Add((tt, FormationTabView.TroopName(ctx, tt)));
                Ui.PickButton(filters, root, _troop == null ? ctx.T("ui.merc.troopAll") : FormationTabView.TroopName(ctx, _troop), troopOpts, _troop ?? "",
                    id => { _troop = id == "" ? null : id; redraw(); }, 240);
            }
            bool full = gres.DailyUsed >= gres.DailyMax;
            Ui.Size(Ui.Label(filters, ctx.T("ui.hire.daily", gres.DailyUsed, gres.DailyMax), 25, TextAnchor.MiddleRight, full ? Palette.Bad : Palette.TextDim), 72, -1, -1, 1);
        }

        /// <summary>고른 병종 · 정렬대로. 유저 용병 먼저, 떠돌이 용병은 늘 그 아래 (R-212).</summary>
        private static List<HireListing> Visible(List<HireListing> sets)
        {
            long Win(HireListing l) => l.Stats == null || l.Stats.Hires == 0 ? -1 : l.Stats.Wins * 1000 / l.Stats.Hires;
            var list = sets.FindAll(l => _troop == null || l.TroopType == _troop);
            list.Sort((a, b) =>
            {
                int w = Wanderers.IsWanderer(a.Id).CompareTo(Wanderers.IsWanderer(b.Id));
                if (w != 0) return w;
                int by = _sort == "level" ? b.Level.CompareTo(a.Level) : _sort == "price" ? a.Price.CompareTo(b.Price) : Win(b).CompareTo(Win(a));
                return by != 0 ? by : string.CompareOrdinal(a.Id, b.Id);
            });
            return list;
        }

        /// <summary>
        /// 공격 준비 위에 올라오는 용병 고르기 판 (2027-01-02 사용자 시안: 용병 탭으로 넘어가면 이 화면으로 돌아오기 번거로움): 제목 ⓘ ✕ · 거르기 줄 · 작은 용병 카드.
        /// [고용] = 담고 onHired (판은 그 화면을 다시 그리며 닫힘). 이미 칸을 골라 둔 용병을 바꾸면 새 용병이 그 칸에.
        /// </summary>
        internal static void OpenSheet(GameApp app, RectTransform root, System.Action onHired)
        {
            var ctx = app.Context;
            var (sheet, close) = Ui.BottomSheet(root, null, Mathf.Round(root.rect.height * 0.76f));
            Ui.Column(sheet, 12, 0);
            var top = Ui.InfoTitle(sheet, root, ctx.T("ui.merc.sheetTitle"), ctx.T("ui.merc.sheetTip"), 32, 64);
            Ui.Size(Ui.SecondaryButton(top, "✕", close, 64, 30), 64, 72).flexibleWidth = 0;
            var head = Ui.Rect(sheet, "Head");
            Ui.Column(head, 0, 0);
            var list = Ui.ScrollList(sheet, "Mercenaries", 12, 0);
            Ui.Size(list.parent.parent, 200, flexibleHeight: 1);
            Ui.Label(list, ctx.T("ui.hire.loading"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.TextDim);
            void Hire(HireListing l)
            {
                var next = ctx.NextHires;
                var old = next.IsEmpty ? null : next.Pick;
                next.Take(l);
                if (old != null && old.Chosen) next.MoveTo(old.Row.Value, old.Col.Value);
                onHired();
            }
            Fetch(ctx, () => list != null, (gres, sets) =>
            {
                void Draw()
                {
                    if (list == null) return;
                    Clear(head); Clear(list);
                    if (gres == null) { Ui.Label(list, ctx.T("ui.hire.failed"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.Bad); return; }
                    Filters(ctx, root, head, gres, sets, Draw);
                    long now = ctx.Clock.UtcNow.ToUnixTimeSeconds();
                    var shown = Visible(sets);
                    foreach (var l in shown) SheetCard(app, root, list, l, State(ctx, gres, l, now), () => Hire(l));
                    if (shown.Count == 0) Ui.EmptyNote(list, ctx.T("ui.hire.empty"));
                }
                Draw();
            });
        }

        private static void Clear(RectTransform rt)
        {
            for (int i = rt.childCount - 1; i >= 0; i--)
            {
                var c = rt.GetChild(i).gameObject;
                c.SetActive(false); // Destroy는 프레임 끝이라 그동안 자리를 차지하지 않게
                Object.Destroy(c);
            }
        }

        /// <summary>판의 작은 용병 카드: 초상 | 이름 Lv (떠돌이) · 병종 인원 훈련 · 이력 / 값 · [고용]. 누르면 자세히.</summary>
        private static void SheetCard(GameApp app, RectTransform root, RectTransform list, HireListing l, (string text, bool on) state, System.Action hire)
        {
            var ctx = app.Context;
            bool wanderer = Wanderers.IsWanderer(l.Id);
            var card = Ui.Card(list, l.Id, 18, 8);
            card.gameObject.AddComponent<UnityEngine.UI.Button>().onClick.AddListener(() => OpenDetail(app, root, l, state, hire));
            var row = Ui.Row(card, "Who", 112, 16);
            var h = row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            h.childForceExpandWidth = false; h.childForceExpandHeight = false; h.childAlignment = TextAnchor.MiddleLeft;
            new Portrait(row, 104).Show(HireText.Face(l), HireText.Name(ctx, l), Palette.Ally);
            var col = Ui.Rect(row, "Info");
            Ui.Size(col, 112, -1, -1, 1);
            Ui.Column(col, 0, 0).childAlignment = TextAnchor.MiddleLeft;
            var line = Ui.Row(col, "Name", 42, 10);
            var lh = line.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            lh.childForceExpandWidth = false; lh.childForceExpandHeight = false; lh.childAlignment = TextAnchor.MiddleLeft;
            var n = Ui.Label(line, HireText.Name(ctx, l) + Ui.Colored("  Lv." + l.Level, Palette.TextDim), 29, TextAnchor.MiddleLeft);
            n.fontStyle = FontStyle.Bold; n.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(n, 42, n.preferredWidth + 4f).flexibleWidth = 0;
            if (wanderer) FlagViews.Chip(line, ctx.T("ui.merc.wanderer"), new Color(0.45f, 0.36f, 0.24f), 34, 20);
            Ui.Size(Ui.Label(col, FormationTabView.TroopName(ctx, l.TroopType) + " " + ctx.T("ui.merc.troops", l.Troops.ToString("N0")) + " · " + ctx.T("ui.merc.training", HireText.TrainingPct(l.TrainingRaw)), 25, TextAnchor.MiddleLeft), 36);
            if (!wanderer) Ui.Size(Ui.Label(col, HireText.Short(ctx, l), 22, TextAnchor.MiddleLeft, Palette.TextDim), 32);
            var deal = Ui.Row(card, "Deal", 72, 16);
            var dh = deal.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            dh.childForceExpandWidth = false; dh.childAlignment = TextAnchor.MiddleLeft;
            Ui.Size(Icons.Value(ctx, deal, l.PayWith, l.Price.ToString("N0"), 44, 32, ctx.Resource(l.PayWith) < l.Price ? Palette.Bad : Palette.Text), 72, -1).flexibleWidth = 0;
            Ui.Size(Ui.Rect(deal, "Gap"), 72, -1, -1, 1);
            var b = Ui.PrimaryButton(deal, state.text, () => hire(), 72, 27);
            Ui.Size(b, 72, 240).flexibleWidth = 0;
            Ui.SetPrimaryEnabled(b, state.on);
        }

        /// <summary>[고용] 단추: 글 · 누를 수 있는지. 담음 · 쉬는 중(N분 뒤) · 오늘 다 씀 · 다른 용병이 담겨 있으면 [바꾸기].</summary>
        private static (string text, bool on) State(GameContext ctx, HireListResponse r, HireListing l, long now)
        {
            if (ctx.NextHires.Has(l.Id)) return (ctx.T("ui.merc.queuedOne"), false);
            if (r.CooldownUntil != null && r.CooldownUntil.TryGetValue(l.Id, out var until) && until > now) return (ctx.T("ui.merc.cooldown", (until - now + 59) / 60), false);
            if (r.DailyUsed >= r.DailyMax) return (ctx.T("ui.merc.dailyOver"), false);
            return (ctx.T(ctx.NextHires.IsEmpty ? "ui.merc.hire" : "ui.merc.swap"), true);
        }

        /// <summary>용병 카드: 초상 · 이름 · Lv | 병종 · 인원 · 훈련, 아래 줄 = 값 · 이력 · [고용]. 누르면 자세히.</summary>
        private static void ListingCard(GameApp app, RectTransform root, RectTransform body, HireListing l, (string text, bool on) state)
        {
            var ctx = app.Context;
            bool wanderer = Wanderers.IsWanderer(l.Id);
            var card = Ui.Card(body, l.Id, 20, 10);
            card.gameObject.AddComponent<UnityEngine.UI.Button>().onClick.AddListener(() => OpenDetail(app, root, l, state, () => { ctx.NextHires.Take(l); app.ShowMain("hiring"); }));
            HireText.SetCard(ctx, card, HireText.Face(l), HireText.Name(ctx, l), l.Level, l.TroopType, l.Troops, HireText.TrainingPct(l.TrainingRaw), wanderer ? ctx.T("ui.merc.wanderer") : null);
            var row = Ui.Row(card, "Deal", 76, 16);
            var h = row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            h.childForceExpandWidth = false; h.childAlignment = TextAnchor.MiddleLeft;
            Ui.Size(Icons.Value(ctx, row, l.PayWith, l.Price.ToString("N0"), 44, 32), 76, -1).flexibleWidth = 0;
            Ui.Size(Ui.Label(row, wanderer ? "" : HireText.Short(ctx, l), 23, TextAnchor.MiddleLeft, Palette.TextDim), 76, -1, -1, 1);
            var b = Ui.PrimaryButton(row, state.text, () => { ctx.NextHires.Take(l); app.ShowMain("hiring"); }, 72, 26);
            Ui.Size(b, 72, 240).flexibleWidth = 0;
            Ui.SetPrimaryEnabled(b, state.on);
        }

        /// <summary>
        /// 이력 막대 (09 시안 4, 공통 부품): 고용 전투를 승 · 패 · 퇴각 · 포로 · 궤멸로 나눈 가로 막대. 기록이 없으면 그리지 않는다.
        /// </summary>
        internal static void HistoryBar(GameContext ctx, RectTransform parent, HireStats s, float height, bool legend = false)
        {
            if (s == null || s.Hires <= 0) return;
            long lose = s.Losses; // 고용 한 번 = 결과 하나 (HireBook: 승 · 패 · 퇴각 · 포로 · 궤멸)
            var parts = new (string key, long n, Color c)[]
            {
                ("win", s.Wins, Palette.Good), ("lose", lose, new Color(0.55f, 0.5f, 0.45f)), ("retreat", s.Retreats, new Color(0.85f, 0.62f, 0.2f)),
                ("captured", s.Captured, new Color(0.45f, 0.35f, 0.6f)), ("destroyed", s.Destroyed, Palette.Bad),
            };
            var bar = Ui.Row(parent, "HistoryBar", height, 0);
            long total = 0;
            foreach (var p in parts) total += p.n;
            foreach (var p in parts)
            {
                if (p.n <= 0) continue;
                var seg = Ui.Rect(bar, p.key);
                Ui.Background(seg, p.c).raycastTarget = false;
                Ui.Size(seg, height, -1, -1, p.n * 1000f / total);
            }
            if (!legend) return;
            var words = new List<string>();
            foreach (var p in parts) if (p.n > 0) words.Add(Ui.Colored("■", p.c) + " " + ctx.T("ui.merc.hist." + p.key) + " " + p.n);
            Ui.Label(parent, string.Join("   ", words), 20, TextAnchor.MiddleLeft, Palette.TextDim);
        }

        /// <summary>
        /// 자세히 아래 판 (09 시안 4): 닉네임 장수(레벨) + 그 부대(세트, R-179) · 이력 막대(범례) · 최근 전투 3 · 가격(재화 아이콘) · [닫기] [고용 ›].
        /// </summary>
        private static void OpenDetail(GameApp app, RectTransform root, HireListing l, (string text, bool on) state, System.Action hireIt)
        {
            var ctx = app.Context;
            bool wanderer = Wanderers.IsWanderer(l.Id);
            var (content, close) = Ui.BottomSheet(root, HireText.Name(ctx, l) + "  Lv." + l.Level, wanderer ? 420 : 580);
            Ui.Column(content, 8, 0);
            Ui.Label(content, HireText.UnitPart(ctx, l), 26, TextAnchor.MiddleLeft, Palette.Text);
            if (!wanderer)
            {
                Ui.Label(content, HireText.Stats(ctx, l), 22, TextAnchor.MiddleLeft, Palette.Good);
                HistoryBar(ctx, content, l.Stats, 22, true);
                if (l.Recent != null && l.Recent.Count > 0) Ui.Label(content, HireText.Recent(ctx, l), 22, TextAnchor.MiddleLeft, Palette.TextDim);
            }
            HireText.PriceRow(ctx, content, l);
            var row = Ui.Row(content, "Buttons", 84, 12);
            Ui.SecondaryButton(row, ctx.T("ui.common.close"), close, 84, 26);
            var hire = Ui.PrimaryButton(row, state.text, () => { close(); hireIt(); }, 84, 26);
            Ui.SetPrimaryEnabled(hire, state.on);
        }

        /// <summary>
        /// 내 용병 (2027-01-01 사용자 "부대 탭 카드처럼, 진형만 빼면"): 내 부대 카드 하나 + [용병 등록]. 등록했으면 같은 카드가 등록한 인원 · 값 · 이력을 보이고
        /// [등록 내리기] [다시 등록]. 부대가 없으면 카드의 [+ 부대 편성하기], 깃발에 나가 있으면 까닭 한 줄.
        /// </summary>
        private static void BuildMine(GameApp app, RectTransform root, RectTransform body)
        {
            var ctx = app.Context;
            var me = ctx.State.FindGeneral(AvatarGeneral.GeneralId);
            if (me == null) { Ui.EmptyNote(body, ctx.T("ui.merc.noAvatar")); return; }
            var loading = Ui.Label(body, ctx.T("ui.hire.loading"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.TextDim);
            ctx.LoadListings(HireKinds.General, gres =>
            {
                if (body == null) return;
                Object.Destroy(loading.gameObject);
                if (gres == null) Ui.Label(body, ctx.T("ui.hire.failed"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.Bad);
                var mine = gres?.Listings.Find(l => l.OwnerAccountId == ctx.AccountId);
                if (mine != null) mine.TroopType = Game.Campaign.Roster.RetiredTroops.Of(mine.TroopType); // 예전 첨병 등록 = 보병 (R-204)

                // 부대 탭과 같은 카드에서 진형만 뺌 (2027-01-01 사용자). 등록했으면 그 카드 하나가 등록한 값을 보인다
                string busy = UnitsTabView.BusyOf(ctx, me);
                UnitsTabView.UnitCard(ctx, root, body, me, mine == null ? busy : null, () => app.ShowMain("hiring"), null, mine == null ? null : ctx.T("ui.merc.listed"), new UnitsTabView.MercCard { Listed = mine });
                var gu = GeneralUnits.Of(ctx.State, me.GeneralId);
                bool ready = busy == null && gu?.UnitId != null && gu.Troops > 0 && GeneralStatus.CanDeploy(me.Status);
                if (busy != null) Ui.Label(body, Ui.Colored(ctx.T("ui.merc.blocked"), Palette.Bad), 23);
                var row = Ui.Row(body, "Buttons", 92, 16);
                if (mine != null)
                {
                    string id = mine.Id;
                    Ui.Size(Ui.SecondaryButton(row, ctx.T("ui.hire.unregister"), () => ctx.Unregister(id, Loading.Wrap<bool?>(ok =>
                    {
                        app.ShowMain("hiring");
                        if (ok == null) Toast.Error(ctx, ctx.T("ui.hire.failed"));
                        else if (ok == false) Toast.Error(ctx, ctx.T("ui.hire.unregisterFailed"));
                    })), 92, 28), 92, 0).flexibleWidth = 1;
                }
                var rg = Ui.PrimaryButton(row, ctx.T(mine == null ? "ui.merc.registerSet" : "ui.merc.again"), () => HirePricePopup.Open(app), 92, 30);
                Ui.Size(rg, 92, 0).flexibleWidth = 1;
                Ui.SetPrimaryEnabled(rg, ready);
            });
        }
    }

    /// <summary>고용 등록·목록 문구.</summary>
    public static class HireText
    {
        /// <summary>용병 이름: 떠돌이 용병은 자기 이름, 유저 용병은 등록자 닉네임.</summary>
        public static string Name(GameContext ctx, HireListing l) => l.NameKey != null ? ctx.T(l.NameKey) : ctx.DisplayName(l.OwnerAccountId);
        /// <summary>초상 장수 id.</summary>
        public static string Face(HireListing l) => l.Face ?? AvatarGeneral.HiredId;

        /// <summary>카드의 이력 한 마디: "고용 24회 · 승률 62%".</summary>
        public static string Short(GameContext ctx, HireListing l) =>
            l.Stats == null || l.Stats.Hires == 0 ? ctx.T("ui.hire.noHistory") : ctx.T("ui.merc.historyShort", l.Stats.Hires.ToString("N0"), l.Stats.Wins * 100 / l.Stats.Hires);

        public static string Line(GameContext ctx, HireListing l) =>
            l.Kind == HireKinds.General
                ? ctx.T("ui.hire.generalLine", ctx.GeneralName(l.GeneralId), l.Level) + (l.IsSet ? "  +  " + UnitPart(ctx, l) : "")
                : ctx.T("ui.hire.unitLine", FormationTabView.TroopName(ctx, l.TroopType), l.Troops.ToString("N0"), Game.Foundation.Math.Fix.FromRaw(l.TrainingRaw).ToDisplayDouble().ToString("0.##"));

        /// <summary>훈련도 % (Fix 원시값 → 0~100).</summary>
        public static int TrainingPct(long trainingRaw) => (int)System.Math.Round(Game.Foundation.Math.Fix.FromRaw(trainingRaw).ToDisplayDouble() * 100);

        /// <summary>
        /// 세트 카드 (용병 = 장수 + 부대, [부대] 탭 카드와 같은 꼴): 왼쪽 장수 초상 · 이름 · Lv, 오른쪽 병종 그림 · 병종 · 인원 · 훈련도 막대.
        /// 자리는 앵커로 고정 (좌우 넘침 없게).
        /// </summary>
        public static void SetCard(GameContext ctx, RectTransform parent, string portraitId, string name, int level, string troopType, long troops, int trainingPct, string tag = null)
        {
            var top = Ui.Rect(parent, "Set");
            Ui.Size(top, 210);
            const float GW = 230f;
            var g = Ui.Rect(top, "General");
            g.anchorMin = new Vector2(0f, 0f); g.anchorMax = new Vector2(0f, 1f); g.pivot = new Vector2(0f, 0.5f);
            g.sizeDelta = new Vector2(GW, 0f); g.anchoredPosition = Vector2.zero;
            var pic = Ui.Rect(g, "Portrait");
            pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0.5f, 1f);
            pic.sizeDelta = new Vector2(130, 130); pic.anchoredPosition = new Vector2(0f, -4f);
            new Portrait(pic, 130, true).Show(portraitId, name, Palette.Ally);
            if (tag != null)
            {
                // 초상 위 왼쪽 꼬리표 (떠돌이)
                var tg = Ui.Place(Ui.Rect(g, "Tag"), 0, 0, 96, 36);
                var ti = Ui.Background(tg, new Color(0.45f, 0.36f, 0.24f));
                ti.sprite = UiShapes.Rounded(10); ti.type = UnityEngine.UI.Image.Type.Sliced; ti.raycastTarget = false;
                var tl = Ui.Label(tg, tag, 21, TextAnchor.MiddleCenter, Ui.OnAccent);
                tl.fontStyle = FontStyle.Bold; tl.raycastTarget = false;
                Ui.Fill(tl.rectTransform);
            }
            var nm = Ui.Label(g, name, 26, TextAnchor.MiddleCenter);
            nm.fontStyle = FontStyle.Bold; nm.horizontalOverflow = HorizontalWrapMode.Overflow; nm.raycastTarget = false;
            nm.rectTransform.anchorMin = new Vector2(0f, 0f); nm.rectTransform.anchorMax = new Vector2(1f, 0f); nm.rectTransform.pivot = new Vector2(0.5f, 0f);
            nm.rectTransform.sizeDelta = new Vector2(0f, 36f); nm.rectTransform.anchoredPosition = new Vector2(0f, 30f);
            var lv = Ui.Label(g, "Lv." + level, 20, TextAnchor.MiddleCenter, Palette.TextDim);
            lv.raycastTarget = false;
            lv.rectTransform.anchorMin = new Vector2(0f, 0f); lv.rectTransform.anchorMax = new Vector2(1f, 0f); lv.rectTransform.pivot = new Vector2(0.5f, 0f);
            lv.rectTransform.sizeDelta = new Vector2(0f, 28f); lv.rectTransform.anchoredPosition = Vector2.zero;

            var slot = Ui.Rect(top, "Slot");
            slot.anchorMin = Vector2.zero; slot.anchorMax = Vector2.one;
            slot.offsetMin = new Vector2(GW + 12f, 0f); slot.offsetMax = Vector2.zero;
            var sb = Ui.Background(slot, Palette.PictureBack);
            sb.sprite = UiShapes.Rounded(14); sb.type = UnityEngine.UI.Image.Type.Sliced;
            UiKit.PictureWell(sb);
            var tp = Ui.TroopPicture(ctx, slot, troopType, 130);
            tp.anchorMin = tp.anchorMax = new Vector2(0f, 0.5f); tp.pivot = new Vector2(0f, 0.5f);
            tp.sizeDelta = new Vector2(130, 150); tp.anchoredPosition = new Vector2(10f, 0f);
            var col = Ui.Rect(slot, "Info");
            col.anchorMin = Vector2.zero; col.anchorMax = Vector2.one;
            col.offsetMin = new Vector2(152f, 12f); col.offsetMax = new Vector2(-14f, -12f);
            var cv = Ui.Column(col, 6, 0);
            cv.childAlignment = TextAnchor.MiddleLeft;
            var tn = Ui.Label(col, FormationTabView.TroopName(ctx, troopType), 28, TextAnchor.MiddleLeft);
            tn.fontStyle = FontStyle.Bold;
            Ui.Size(tn, 40);
            Ui.Size(Ui.Label(col, ctx.T("ui.merc.troops", troops.ToString("N0")), 30, TextAnchor.MiddleLeft), 44);
            Ui.GaugeRow(col, ctx.T("ui.card.training"), trainingPct / 100f, Palette.Good, trainingPct + "%", null, 0f, 160f);
        }

        /// <summary>세트의 부대 (R-179): 병종 인원 · 훈련도.</summary>
        public static string UnitPart(GameContext ctx, HireListing l) =>
            ctx.T("ui.hire.unitLine", FormationTabView.TroopName(ctx, l.TroopType), l.Troops.ToString("N0"), Game.Foundation.Math.Fix.FromRaw(l.TrainingRaw).ToDisplayDouble().ToString("0.##"));

        /// <summary>가격 줄: 재화 아이콘 + 값 (2026-12-02 · 재화는 늘 아이콘).</summary>
        public static void PriceRow(GameContext ctx, RectTransform parent, HireListing l)
        {
            var r = Ui.Row(parent, "Price", 40, 8);
            r.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
            r.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            Icons.Value(ctx, r, l.PayWith, l.Price.ToString("N0"), 34, 24);
        }

        /// <summary>이력 한 줄: 고용 수, 승률, 퇴각·포로·궤멸, 평균 생존율 (hiring.md 4장).</summary>
        public static string Stats(GameContext ctx, HireListing l)
        {
            var s = l.Stats ?? new HireStats();
            if (s.Hires == 0) return ctx.T("ui.hire.noHistory");
            long winRate = s.Wins * 100 / s.Hires;
            long survive = s.TroopsHired <= 0 ? 0 : (s.TroopsHired - s.TroopsLost) * 100 / s.TroopsHired;
            return ctx.T("ui.hire.stats", s.Hires, winRate, s.Retreats, s.Captured, s.Destroyed, survive);
        }

        /// <summary>최근 전투 (최대 3개): 결과 / 잃은 병력.</summary>
        public static string Recent(GameContext ctx, HireListing l)
        {
            var parts = new List<string>();
            for (int i = 0; i < l.Recent.Count && i < 3; i++)
                parts.Add(ctx.T("ui.hire.result." + l.Recent[i].Result) + " -" + l.Recent[i].TroopsLost.ToString("N0"));
            return ctx.T("ui.hire.recent", string.Join(" · ", parts));
        }
    }

    /// <summary>
    /// 가격 정하기 팝업 (2027-01-01 사용자 승인 시안, 예전엔 새 페이지 · [−10%] [+10%]): 받을 재화 [엽전] [곡식] · 큰 값 · 막대 (0 ~ 추천 × 상한 배수, 가운데 = 추천, R-27) ·
    /// 고용되면 내가 받는 양 · [취소] [등록]. 서버가 거절할 등록은 까닭을 보이고 끈다 (R-110).
    /// </summary>
    internal static class HirePricePopup
    {
        private static string _payWith = ResourceIds.Gold;

        public static void Open(GameApp app)
        {
            var ctx = app.Context;
            var rules = new HireRules(ctx.Defs);
            var me = ctx.State.FindGeneral(AvatarGeneral.GeneralId);
            var gu = GeneralUnits.Of(ctx.State, AvatarGeneral.GeneralId);
            var pool = gu?.UnitId != null ? ctx.State.FindUnit(gu.UnitId) : null;
            long troops = pool == null ? 0 : System.Math.Min(pool.Troops, gu.Troops);
            if (me == null) return;
            string blocked = TerritoryTabView.OnFlags(ctx).Contains(me.GeneralId) ? ctx.T("ui.hire.result.onFlag") : troops <= 0 ? ctx.T("ui.hire.result.noAvatarUnit") : null;

            var (inside, Close) = PopupBox.Open(app, 940, blocked == null ? 800 : 870);

            void Draw()
            {
                Ui.Clear(inside);
                var page = Ui.Fill(Ui.Rect(inside, "Page"));
                Ui.Column(page, 14, 36);
                long rec = troops > 0 ? rules.RecommendedSetPrice(me, pool, troops, _payWith) : rules.RecommendedPrice(me, _payWith);
                long max = (ctx.Defs.Balance.HirePriceCapMultiplier * rec).FloorToLong();
                long price = System.Math.Min(rec, max);
                var title = Ui.Label(page, ctx.T("ui.hire.priceTitle"), 42, TextAnchor.MiddleCenter);
                title.font = Ui.TitleFont;
                Ui.Size(title, 70);

                var pays = Ui.Row(page, "PayWith", 88, 16);
                foreach (var id in new[] { ResourceIds.Gold, ResourceIds.Supply })
                {
                    string pay = id;
                    bool on = _payWith == pay;
                    var b = Ui.Button(pays, "", () => { if (_payWith == pay) return; _payWith = pay; Draw(); }, 88, on ? Palette.ButtonActive : Palette.Card, 28);
                    Ui.Size(b, 88, 0).flexibleWidth = 1;
                    var v = Icons.Value(ctx, b.transform, pay, ctx.T("resource." + pay), 46, 30, on ? Ui.OnAccent : Palette.Text);
                    v.anchorMin = new Vector2(0f, 0f); v.anchorMax = new Vector2(1f, 1f); v.offsetMin = v.offsetMax = Vector2.zero;
                    Icons.FitCenter(v);
                    foreach (var g in v.GetComponentsInChildren<UnityEngine.UI.Graphic>()) g.raycastTarget = false;
                }

                var holder = Ui.Rect(page, "Price");
                Ui.Size(holder, 120);
                var bigRow = Icons.Value(ctx, holder, _payWith, "", 78, 68);
                bigRow.anchorMin = new Vector2(0f, 0f); bigRow.anchorMax = new Vector2(1f, 1f); bigRow.offsetMin = bigRow.offsetMax = Vector2.zero;
                Icons.FitCenter(bigRow);
                UnityEngine.UI.Text big = ValueText(bigRow), mineText = null;
                void Refresh() { big.text = price.ToString("N0"); if (mineText != null) mineText.text = rules.OwnerReward(price).ToString("N0"); }
                Ui.AmountSlider(page, null, price, 0, max, System.Math.Max(1, rec / 20), x => { price = x; Refresh(); }, null, 84, showValue: false);
                var marks = Ui.Row(page, "Marks", 36, 0);
                Ui.Label(marks, "0", 23, TextAnchor.MiddleLeft, Palette.TextDim);
                Ui.Label(marks, ctx.T("ui.hire.recommended", rec.ToString("N0")), 23, TextAnchor.MiddleCenter, Palette.TextDim);
                Ui.Label(marks, max.ToString("N0"), 23, TextAnchor.MiddleRight, Palette.TextDim);

                var get = Ui.Row(page, "Get", 64, 12);
                var gh = get.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
                gh.childForceExpandWidth = false; gh.childAlignment = TextAnchor.MiddleLeft;
                int pct = (int)(ctx.Defs.Balance.HireOwnerRewardRatio * 100).FloorToLong();
                Ui.Size(Ui.Label(get, ctx.T("ui.hire.ownerGets", pct), 26, TextAnchor.MiddleLeft), 64, -1, -1, 1);
                var mine = Icons.Value(ctx, get, _payWith, "0", 44, 30);
                Ui.Size(mine, 64, -1).flexibleWidth = 0;
                mineText = ValueText(mine);
                if (blocked != null) Ui.Size(Ui.Label(page, Ui.Colored(blocked, Palette.Bad), 23, TextAnchor.MiddleCenter), 64);
                Ui.Size(Ui.Rect(page, "Gap"), flexibleHeight: 1);

                Refresh();

                var buttons = Ui.Row(page, "Buttons", 96, 16);
                Ui.Size(Ui.SecondaryButton(buttons, ctx.T("ui.common.cancel"), Close, 96, 28), 96, 0).flexibleWidth = 1;
                var submit = Ui.PrimaryButton(buttons, ctx.T("ui.hire.submit"), () =>
                    ctx.RegisterHire(new HireListingRequest { Kind = HireKinds.General, Price = price, PayWith = _payWith, GeneralId = me.GeneralId }, Loading.Wrap<HireListingResponse>(r =>
                    {
                        if (r != null && r.Ok) { Close(); app.ShowMain("hiring"); Toast.Show(ctx.T("ui.hire.registered")); return; }
                        Toast.Error(ctx, r == null ? ctx.T("ui.hire.failed") : ctx.T("ui.hire.result." + r.Reason)); // 안 됐으면 오류 창 (2026-12-07), 팝업은 그대로
                    })), 96, 30);
                Ui.Size(submit, 96, 0).flexibleWidth = 1;
                Ui.SetPrimaryEnabled(submit, blocked == null);
            }
            Draw();
        }

        /// <summary>아이콘 + 값 줄의 값 글자 (끄는 동안 숫자만 바꾼다).</summary>
        private static UnityEngine.UI.Text ValueText(RectTransform row)
        {
            var all = row.GetComponentsInChildren<UnityEngine.UI.Text>();
            return all[all.Length - 1]; // 아이콘이 글자 도장일 때도 값은 맨 뒤
        }
    }

    /// <summary>우편함: 고용 보상 받기 (행동 mail.claim — 서버가 우편을 확인하고 같은 규칙으로 더한다).</summary>
    public sealed class MailScreen : GameScreen
    {
        private readonly string _backTab;
        /// <param name="notice">결과 알림 → 공통 토스트로 (2026-11-20: 위 글줄 대신).</param>
        /// <param name="backTab">[뒤로]로 돌아갈 메인 탭 (고용 / 영토).</param>
        public MailScreen(string notice = null, string backTab = "hiring", bool bad = false)
        {
            _backTab = backTab;
            if (notice != null) Toast.Show(notice, bad);
        }

        private void ClaimOne(Mail item)
        {
            bool ok = Ctx.ClaimMail(item);
            Replace(new MailScreen(ok ? T("ui.hire.claimed") : T("ui.hire.failed"), _backTab, bad: !ok));
        }

        /// <summary>거점 이름: 깃발이면 "내 깃발 (37.571, 126.973)", 지역이면 지역 이름.</summary>
        private string PlaceName(string key)
        {
            if (Game.Territory.FlagDefs.TryParseKey(key, out var c))
                return T("ui.mail.flagAt", (c.LatE6 / 1e6).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture), (c.LonE6 / 1e6).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
            return T("region." + key);
        }

        /// <summary>여러 우편 받기 → 알림 문구.</summary>
        private string ClaimSome(List<Mail> mail)
        {
            var sum = new SortedDictionary<string, long>(System.StringComparer.Ordinal);
            foreach (var m in mail)
                if (m.Resource != null && Ctx.ClaimMail(m)) sum[m.Resource] = (sum.TryGetValue(m.Resource, out var v) ? v : 0) + m.Amount;
            string got = Amounts(Ctx, sum);
            return got == null ? T("ui.hire.failed") : T("ui.territory.got", got);
        }

        /// <summary>자원별 합 → "곡식 1,234 · 엽전 5" (비었으면 null).</summary>
        internal static string Amounts(GameContext ctx, SortedDictionary<string, long> sum)
        {
            var parts = new List<string>();
            foreach (var kv in sum) if (kv.Value > 0) parts.Add(ctx.T("resource." + kv.Key) + " " + kv.Value.ToString("N0"));
            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }

        /// <summary>
        /// 우편 한 줄 (공통 카드): 왼쪽 큰 아이콘(받는 재화 · 공성 알림은 종) · 종류 이름 + 받는 것(아이콘 + 값) · 오른쪽 [받기].
        /// </summary>
        private void MailRow(RectTransform list, string name, string title, string iconId, SortedDictionary<string, long> gets, bool alert, System.Action claim, string claimText = null)
        {
            var card = Ui.Strip(Ui.Card(list, name, 16, 4));
            var row = Ui.Row(card, "Row", 110, 16);
            if (iconId.StartsWith("ico."))
            {
                var ico = Ui.Rect(row, "Ico");
                Ui.Size(ico, 80, 80).flexibleWidth = 0;
                Icons.Centered(ico, iconId, 64, Palette.Seal);
            }
            else Icons.Make(Ctx, row, iconId, 80);
            var col = Ui.Rect(row, "Info");
            Ui.Size(col, flexibleWidth: 1);
            Ui.Column(col, 4, 0).childAlignment = TextAnchor.MiddleLeft;
            Ui.Label(col, title, 26, TextAnchor.MiddleLeft, alert ? Palette.Bad : Palette.Text);
            if (gets != null && gets.Count > 0)
            {
                var amounts = Ui.Row(col, "Gets", 40, 18);
                amounts.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
                foreach (var kv in gets) Icons.Value(Ctx, amounts, kv.Key, kv.Value.ToString("N0"), 36, 26);
            }
            if (claim != null) Ui.Size(Ui.SecondaryButton(row, claimText ?? T("ui.hire.claim"), () => claim(), 80, 26), width: 170).flexibleWidth = 0;
        }

        private static SortedDictionary<string, long> Sum(IEnumerable<Mail> mail)
        {
            var sum = new SortedDictionary<string, long>(System.StringComparer.Ordinal);
            foreach (var x in mail) if (x.Resource != null && x.Amount > 0) sum[x.Resource] = (sum.TryGetValue(x.Resource, out var v) ? v : 0) + x.Amount;
            return sum;
        }

        public override void Build()
        {
            var (header, list, footer, _) = Ui.TitledPage(Root, T("ui.hire.mailTitle"), () => App.ShowMain(_backTab), 150, infoGap: false);
            footer.gameObject.SetActive(false); // [모두 받기]는 받을 우편이 둘 이상일 때만
            var loading = Ui.Hint(list, T("ui.hire.loading"));
            Ctx.LoadMail(mail =>
            {
                if (list == null) return;
                Object.Destroy(loading.gameObject);
                if (mail == null) { Ui.ErrorLine(list, T("ui.hire.failed")); return; }
                mail.RemoveAll(m => Ctx.ClaimedMail.Contains(m.Id));
                if (mail.Count == 0) Ui.EmptyNote(list, T("ui.hire.mailEmpty"), 200);
                // [모두 받기]: 받을 것이 있는 우편 전부 (아래 고정 주요 버튼)
                var claimable = mail.FindAll(m => m.Kind != MailKinds.SiegeAlert && m.Amount > 0);
                if (claimable.Count > 1)
                {
                    footer.gameObject.SetActive(true);
                    Ui.PrimaryButton(footer, T("ui.mail.claimAll", claimable.Count), () => Replace(new MailScreen(ClaimSome(claimable), _backTab)), 110);
                }
                // 영토 수입은 거점(깃발 · 지역)마다 한 통으로 묶어 보인다 (2026-11-16 사용자)
                var incomeCards = new Dictionary<string, List<Mail>>();
                foreach (var m in mail)
                    if (m.Kind == MailKinds.TerritoryIncome && m.RegionId != null)
                    {
                        if (!incomeCards.TryGetValue(m.RegionId, out var g)) incomeCards[m.RegionId] = g = new List<Mail>();
                        g.Add(m);
                    }
                foreach (var m in mail)
                {
                    if (m.Kind == MailKinds.TerritoryIncome && m.RegionId != null)
                    {
                        var group = incomeCards[m.RegionId];
                        if (group[0] != m) continue; // 거점마다 첫 우편 자리에 한 장
                        var sum = Sum(group);
                        string first = null;
                        foreach (var kv in sum) { first = kv.Key; break; }
                        MailRow(list, "Income " + m.RegionId, T("ui.mail.kind.territoryIncome") + " · " + PlaceName(m.RegionId), first ?? ResourceIds.Supply, sum, false, () => Replace(new MailScreen(ClaimSome(group), _backTab)));
                        continue;
                    }
                    var item = m;
                    // 종류별 (R-112 출석 · R-113 공성전 알림, 영토 수입, 운영 선물, 그 밖 = 고용 보상)
                    if (m.Kind == MailKinds.SiegeAlert) { MailRow(list, m.Id, T("ui.mail.siegeAlert", T("ui.mail.myFlag")), "bell", null, true, null); continue; }
                    if (MailKinds.ReadOnly(m.Kind))
                    {
                        // 연합장이 됨 (R-214) · 깃발을 빼앗김 (R-216, 잃은 창고): 받을 것 없이 [확인] = 지움
                        bool lost = m.Kind == MailKinds.FlagLost;
                        var gone = lost ? MailKinds.ReadAmounts(m.Note) : null;
                        MailRow(list, m.Id, lost ? T(gone.Count > 0 ? "ui.mail.flagLostStore" : "ui.mail.flagLost") : T("ui.mail.allianceLeader", m.Note), lost ? "ico.flag" : "ico.crown", lost && gone.Count > 0 ? gone : null, lost, () => { Ctx.ReadMail(item); Replace(new MailScreen(null, _backTab)); }, T("ui.common.ok"));
                        continue;
                    }
                    string kind = m.Kind == MailKinds.Attendance ? "attendance" : m.Kind == MailKinds.Comeback ? "comeback" : m.Kind == MailKinds.AdminGift ? "adminGift" : m.Kind == MailKinds.Coupon ? "coupon" : m.Kind == MailKinds.TerritoryIncome ? "territoryIncome" : m.Kind == MailKinds.TerritoryLoot ? "territoryLoot" : "hire";
                    string title = T("ui.mail.kind." + kind)
                        + (m.Kind == MailKinds.AdminGift && !string.IsNullOrEmpty(m.Note) ? " · " + m.Note : "")
                        + (m.Kind != MailKinds.AdminGift && m.Kind != MailKinds.TerritoryLoot && m.RegionId != null ? " · " + T("region." + m.RegionId) : "");
                    MailRow(list, m.Id, title, m.Resource ?? ResourceIds.Supply, Sum(new[] { m }), false, m.Amount > 0 ? () => ClaimOne(item) : (System.Action)null);
                }
            });
        }
    }

    /// <summary>
    /// 출석 창 (R-112 · R-196, 영토 지도의 달력 아이콘, 2027-01-02 사용자 시안: 한 화면 → 지도 위 창): 제목 (n월 출석 · 처음부터까지 · ✕) ·
    /// 검정 카드 (횟수 · 보상 · [출석 받기]) · 28칸 (한 줄 = 한 주) · 아래 한 줄. 받은 보상 우편은 곧바로 받고, 지도를 다시 그려 위 재화 · 달력 아이콘도 바뀐다.
    /// </summary>
    internal sealed class AttendancePopup
    {
        private const float Width = 1030f, Height = 1276f;
        private readonly GameApp _app;
        private readonly RectTransform _page;
        private readonly System.Action _close;
        private GameContext Ctx => _app.Context;
        private string T(string key, params object[] args) => Ctx.T(key, args);

        private AttendancePopup(GameApp app, bool quiet)
        {
            _app = app;
            (_page, _close) = PopupBox.Open(app, Width, Height, quiet);
            Ui.Column(_page, 16, 30);
        }

        /// <param name="fetched">이미 서버에서 상태를 받아 왔다 (방금 받은 뒤 다시 그림: 다시 묻지 않고, 나타나는 움직임도 없이).</param>
        public static void Open(GameApp app, bool fetched = false)
        {
            var p = new AttendancePopup(app, fetched);
            p.Draw();
            // 열 때 서버에 상태를 묻는다 (R-185): 예전엔 [출석 받기]를 누르기 전까지 상태를 몰라 0으로 보였다
            if (!fetched && p.Ctx.OnlineEnabled && new DailyEconomy(p.Ctx.Defs).AttendanceOn)
                p.Ctx.AttendanceStatus(r => { if (r != null) _lastAttendance = r; if (p._page != null) p.Draw(); });
        }

        private void Draw()
        {
            Ui.Clear(_page);
            if (!new DailyEconomy(Ctx.Defs).AttendanceOn || !Ctx.OnlineEnabled) { Head(T("ui.attend.title"), null); Ui.EmptyNote(_page, T("ui.attend.off")); return; }
            AttendanceCard(_page);
        }

        /// <summary>제목 줄: 제목 · 작은 글 · ✕.</summary>
        private void Head(string title, string note)
        {
            var head = Ui.Row(_page, "Head", 66, 16);
            var h = head.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            h.childForceExpandWidth = false; h.childAlignment = TextAnchor.MiddleLeft;
            var t = Ui.Label(head, title, 40, TextAnchor.MiddleLeft);
            t.font = Ui.TitleFont;
            Ui.Size(t, 66, 0, -1, 1);
            if (note != null)
            {
                var n = Ui.Label(head, note, 24, TextAnchor.MiddleRight, Palette.TextDim);
                n.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(n, 66, n.preferredWidth + 4).flexibleWidth = 0;
            }
            var x = Ui.Button(head, "✕", _close, 66, new Color(0, 0, 0, 0), 40);
            x.GetComponentInChildren<UnityEngine.UI.Text>().color = Palette.Text;
            Ui.Size(x, 66, 66).flexibleWidth = 0;
        }

        /// <summary>마지막 출석 결과 (차례 표시 · 이미 받음 안내).</summary>
        private static AttendanceResponse _lastAttendance;
        /// <summary>계정이 바뀜: 앞 계정의 출석 상태를 잊는다 (2026-12-06 검토 7-24).</summary>
        internal static void ForgetAccount() => _lastAttendance = null;
        /// <summary>한 줄 = 한 주 (7칸, 모두 같은 크기): 줄 끝 칸이 그 주의 큰 보상 (금괴).</summary>
        private const int AttendCols = 7;
        private const float CellHeight = 180f, BandHeight = 40f;
        private static readonly Color Gilt = new Color(0.78f, 0.6f, 0.2f);

        /// <summary>
        /// 출석 판 (R-112 · R-196, 2026-12-13 사용자 "공간도 많은데 디자인이 구려, 글씨도 너무 작고" → 시안 "1안 도장판"):
        /// 위 = 검정 카드 (n월 출석 · 큰 횟수 · 오늘 / 다음 보상 크게 · 초록 [출석 받기] · 다음 금괴까지), 아래 = 28칸 (7칸 × 4줄, 같은 크기).
        /// 칸 = 위 날짜 띠 (오늘 초록 · 금괴 칸 금빛) + 재화 아이콘 + 양, 받은 칸은 내용을 가라앉히고 붉은 붓 고리 도장 (기울임) + 확인 표시.
        /// 받으면 보상 우편을 곧바로 받는다 (이미 받았으면 다음까지 남은 시간).
        /// </summary>
        private void AttendanceCard(RectTransform parent)
        {
            var econ = new DailyEconomy(Ctx.Defs);
            if (!econ.AttendanceOn || !Ctx.OnlineEnabled) return;
            int cells = econ.Cycle.Count;
            bool known = _lastAttendance != null && (_lastAttendance.Result == AttendanceResults.Ok || _lastAttendance.Result == AttendanceResults.Already);
            bool ready = _lastAttendance != null && _lastAttendance.Result == AttendanceResults.Ready;
            // 차례 = 이번 달 출석 횟수 (달마다 0부터 — R-196). 칸 수 이상 = 다 채운 뒤의 날
            int index = known || ready ? _lastAttendance.Index : -1;
            int count = known ? index + 1 : ready ? index : 0;
            int doneUpTo = System.Math.Min(count, cells) - 1;
            int todayAt = index >= 0 && index < cells ? index : -1;
            long now = Ctx.Clock.UtcNow.ToUnixTimeSeconds();
            long today = econ.DayOf(_lastAttendance != null && _lastAttendance.NextDayAtUnixSeconds > 0 ? _lastAttendance.NextDayAtUnixSeconds - 1 : now);
            int daysLeft = DailyEconomy.DaysLeftInMonth(today);
            bool doneToday = known && now < _lastAttendance.NextDayAtUnixSeconds;
            int month = System.DateTimeOffset.FromUnixTimeSeconds(today * 86400).Month;
            var onDark = Ui.OnAccent;
            var onDarkDim = new Color(onDark.r, onDark.g, onDark.b, 0.6f);

            Head(T("ui.attend.monthOf", month), daysLeft == 0 ? T("ui.attend.resetTomorrow") : T("ui.attend.resetIn", daysLeft + 1));

            // ---- 위 검정 카드: 횟수 · 보상 한 줄, 그 아래 [출석 받기] ----
            var hero = Ui.Card(parent, "AttendHero", 22, 14);
            hero.GetComponent<UnityEngine.UI.Image>().color = Palette.ButtonActive;
            var top = Ui.Row(hero, "Top", 120, 16);
            var toph = top.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            toph.childForceExpandWidth = false; toph.childAlignment = TextAnchor.MiddleLeft;
            var big = Ui.Label(top, "<b><size=88>" + System.Math.Min(count, cells) + "</size></b>  <size=32>" + T("ui.attend.of", cells) + "</size>", 32, TextAnchor.MiddleLeft, onDark);
            big.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(big, 120, 0, -1, 1);

            // 오늘 (받을 차례) · 다음 (받은 뒤) 보상을 크게
            AttendanceReward reward = null;
            string rewardTitle = null;
            if (ready) { reward = index < cells ? econ.Cycle[index] : econ.After; rewardTitle = T("ui.attend.rewardToday"); }
            else if (doneToday)
            {
                int next = daysLeft == 0 ? 0 : index + 1; // 내일이 다음 달이면 첫 칸
                reward = next < cells ? econ.Cycle[next] : econ.After;
                rewardTitle = T("ui.attend.rewardNext") + "  ·  " + T("ui.attend.inTime", Left(_lastAttendance.NextDayAtUnixSeconds));
            }
            if (reward != null)
            {
                Icons.Make(Ctx, top, reward.Resource, 80);
                var text = Ui.Label(top, "<size=24>" + Ui.Colored(rewardTitle, onDarkDim) + "</size>\n<b>" + T("resource." + reward.Resource) + "  " + Ui.Compact(reward.Amount) + "</b>", 38, TextAnchor.MiddleLeft, onDark);
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(text, 120, text.preferredWidth + 4).flexibleWidth = 0;
            }

            // 초록 [출석 받기]: 오늘 이미 받았으면 끈다. 받으면 보상 우편을 곧바로 받는다 (2026-11-16 사용자: 우편함에 따로 남지 않게)
            var check = Ui.Button(hero, doneToday ? T("ui.attend.done") : T("ui.attend.check"), () =>
            {
                var end = Loading.Begin(); // 공통 로딩 (H5): 출석 → 보상 받기까지
                Ctx.CheckIn(r =>
                {
                    _lastAttendance = r;
                    if (r == null) { end(); Toast.Error(Ctx, T("ui.hire.failed")); return; }
                    Ctx.ClaimMailWhere(m => m.Kind == MailKinds.Attendance || m.Kind == MailKinds.Comeback, sum2 => // 복귀 선물(R-176)도 같이
                    {
                        end();
                        string got = sum2 == null ? null : MailScreen.Amounts(Ctx, sum2);
                        if (_page != null) { _app.ShowMain("territory"); Open(_app, fetched: true); }
                        if (got != null) Toast.Show(T(r.Comeback ? "ui.attend.claimedComeback" : "ui.attend.claimed", got));
                    });
                });
            }, 104, doneToday ? new Color(1f, 1f, 1f, 0.1f) : Palette.Good, 36);
            var ct = check.GetComponentInChildren<UnityEngine.UI.Text>();
            ct.color = doneToday ? onDarkDim : onDark;
            ct.fontStyle = FontStyle.Bold;
            check.interactable = !doneToday;

            // 다음 금괴까지 (매일 출석한다고 치고 며칠 뒤) — 이번 달 안에 닿을 때만
            int upcoming = ready ? index : index + 1;
            int gemIn = -1;
            if (index >= 0)
                for (int j = System.Math.Max(0, upcoming); j < cells; j++)
                    if (econ.Cycle[j].Resource == ResourceIds.Gem) { gemIn = j - upcoming + (ready ? 0 : 1); break; }
            string foot = count >= cells ? T("ui.attend.full") : T("ui.attend.hint");
            if (gemIn > 0 && gemIn <= daysLeft) foot = T("ui.attend.nextGem", gemIn) + "  ·  " + foot;

            // ---- 칸 (7 × 4, 같은 크기) ----
            var card = Ui.Card(parent, "Attendance", 10, 6);
            RectTransform row = null;
            for (int i = 0; i < cells; i++)
            {
                if (i % AttendCols == 0) row = Ui.Row(card, "Days", CellHeight, 6);
                DayCell(row, i, econ.Cycle[i], i <= doneUpTo, known && i == todayAt, ready && i == todayAt);
            }
            for (int i = cells % AttendCols; i > 0 && i < AttendCols; i++) Ui.Size(Ui.Rect(row, "Empty"), CellHeight, flexibleWidth: 1);
            Ui.Size(Ui.Label(parent, foot, 22, TextAnchor.MiddleCenter, Palette.TextDim), 34);
        }

        /// <summary>
        /// 출석 칸 하나 (도장판): 위 날짜 띠 ("n일차", 오늘 = 초록 "오늘", 금괴 칸 = 금빛) · 가운데 재화 아이콘 · 아래 양.
        /// 받은 칸 = 내용을 가라앉히고 붉은 붓 고리 도장 (−12° 기울임) + 확인 표시. 글자 도장은 쓰지 않는다 (화면에 한자를 쓰지 않음).
        /// </summary>
        /// <param name="today">오늘 받은 칸.</param>
        /// <param name="next">오늘 받을 칸 (아직 안 받음): 초록 테두리.</param>
        private void DayCell(RectTransform row, int i, AttendanceReward r, bool done, bool today, bool next = false)
        {
            var cell = Ui.Rect(row, "Day" + (i + 1));
            Ui.Size(cell, CellHeight, flexibleWidth: 1);
            bool prize = r.Resource == ResourceIds.Gem;
            bool now = today || next;
            var bg = Ui.Background(cell, prize ? Color.Lerp(Palette.PictureBack, Gilt, 0.16f) : Palette.PictureBack);
            bg.sprite = UiShapes.Rounded(14);
            bg.type = UnityEngine.UI.Image.Type.Sliced;

            // 날짜 띠: 위쪽만 둥글게 (둥근 판 + 아래 절반을 덮는 네모)
            Color bandColor = now ? Palette.Good : prize ? Gilt : Palette.Track;
            var band = Ui.Rect(cell, "Band");
            band.anchorMin = new Vector2(0f, 1f); band.anchorMax = new Vector2(1f, 1f); band.pivot = new Vector2(0.5f, 1f);
            band.sizeDelta = new Vector2(0f, BandHeight);
            band.anchoredPosition = Vector2.zero;
            var bi = Ui.Background(band, bandColor);
            bi.sprite = UiShapes.Rounded(14);
            bi.type = UnityEngine.UI.Image.Type.Sliced;
            bi.raycastTarget = false;
            var flat = Ui.Rect(band, "Flat");
            flat.anchorMin = Vector2.zero; flat.anchorMax = new Vector2(1f, 0.5f);
            flat.offsetMin = flat.offsetMax = Vector2.zero;
            Ui.Background(flat, bandColor).raycastTarget = false;
            var dl = Ui.Label(band, now ? T("ui.attend.today") : T("ui.attend.day", i + 1), 22, TextAnchor.MiddleCenter, now || prize ? Ui.OnAccent : Palette.TextDim);
            dl.fontStyle = FontStyle.Bold;
            dl.raycastTarget = false;
            Ui.Fill(dl.rectTransform);

            // 내용: 아이콘 + 양 (띠 아래 칸 가운데)
            var content = Ui.Rect(cell, "Content");
            content.anchorMin = Vector2.zero; content.anchorMax = Vector2.one;
            content.offsetMin = new Vector2(0f, 8f);
            content.offsetMax = new Vector2(0f, -BandHeight - 6f);
            var col = Ui.Column(content, 4, 0);
            col.childAlignment = TextAnchor.MiddleCenter;
            var iconRow = Ui.Row(content, "Icon", 78, 0);
            iconRow.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            iconRow.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
            Icons.Make(Ctx, iconRow, r.Resource, 74);
            var amount = Ui.Label(content, Ui.Compact(r.Amount), 28, TextAnchor.MiddleCenter);
            amount.fontStyle = FontStyle.Bold;
            Ui.Size(amount, 40);

            if (next)
            {
                var ring = Ui.Fill(Ui.Rect(cell, "Ring"));
                var ri = ring.gameObject.AddComponent<UnityEngine.UI.Image>();
                ri.sprite = UiKit.Ring(14, 5); ri.type = UnityEngine.UI.Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
                ri.color = Palette.Good;
            }
            if (!done) return;
            // 받은 칸: 내용을 가라앉히고 붉은 붓 고리 도장 (기울임) + 확인 표시
            content.gameObject.AddComponent<CanvasGroup>().alpha = 0.3f;
            var stamp = Ui.Rect(cell, "Stamp");
            stamp.anchorMin = stamp.anchorMax = stamp.pivot = new Vector2(0.5f, 0.5f);
            stamp.sizeDelta = new Vector2(124, 124);
            stamp.anchoredPosition = new Vector2(0f, -BandHeight / 2f + 2f);
            stamp.localRotation = Quaternion.Euler(0f, 0f, 12f - (i * 7 % 5) * 2f); // 칸마다 기울기를 조금씩 달리 (손으로 찍은 듯)
            var si = Ui.Background(stamp, Palette.Seal);
            si.sprite = UiArt.Enso;
            si.raycastTarget = false;
            var chk = Ui.Rect(stamp, "Check");
            chk.anchorMin = chk.anchorMax = chk.pivot = new Vector2(0.5f, 0.5f);
            chk.sizeDelta = new Vector2(58, 58);
            var ci = Ui.Background(chk, Palette.Seal);
            ci.sprite = SegmentArt.Icon("ico.check");
            ci.preserveAspect = true;
            ci.raycastTarget = false;
        }

        private string Left(long untilUnix)
        {
            long s = System.Math.Max(0, untilUnix - Ctx.Clock.UtcNow.ToUnixTimeSeconds());
            return T("ui.attend.left", s / 3600, s % 3600 / 60);
        }

    }
}
