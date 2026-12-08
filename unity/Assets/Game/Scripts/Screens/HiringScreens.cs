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
    /// 용병 고용 = 등록자(유저)마다 카드 하나 (닉네임 장수 + 그 부대), 세트 하나로만 빌림 (R-179, 2026-12-02 사용자: 부대만 · 장수만 없음) → [고용 ›]은 다음 출진에 넣을 고용으로 담는다 (출진 준비에서 군단 · 인원을 고칠 수 있다).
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
            if (!next.IsEmpty) Ui.Label(header, ctx.T("ui.merc.queued", next.Picks.Count), 22, TextAnchor.MiddleLeft, Palette.Good);
            var loading = Ui.Label(body, ctx.T("ui.hire.loading"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.TextDim);
            ctx.LoadListings(HireKinds.General, gres =>
            {
                if (body == null) return;
                if (gres == null) { Object.Destroy(loading.gameObject); Ui.Label(body, ctx.T("ui.hire.failed"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.Bad); return; }
                // 용병 = 닉네임 장수 + 그 부대 한 세트 (R-179, 2026-12-02 사용자) — 내 등록은 빼고
                var sets = gres.Listings.FindAll(l => l.IsSet && l.OwnerAccountId != ctx.AccountId);
                var owners = new List<string>();
                foreach (var l in sets) if (!owners.Contains(l.OwnerAccountId)) owners.Add(l.OwnerAccountId);
                // 등록자 닉네임까지 받은 뒤 한 번만 그린다 (id → 닉네임으로 바뀌며 깜빡이지 않게)
                ctx.LoadNames(owners, () =>
                {
                    if (body == null) return;
                    Object.Destroy(loading.gameObject);
                    Ui.Label(body, ctx.T("ui.hire.daily", gres.DailyUsed, gres.DailyMax), 22, TextAnchor.MiddleLeft, Palette.TextDim);
                    // 거르기 줄: [정렬: 승률 · 레벨 · 가격] [병종 ▾]
                    var troopTypes = new List<string>();
                    foreach (var l in sets) if (!troopTypes.Contains(l.TroopType)) troopTypes.Add(l.TroopType);
                    if (_troop != null && !troopTypes.Contains(_troop)) _troop = null;
                    var filters = Ui.Row(body, "Filters", 72, 12);
                    filters.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                    filters.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
                    var sortOpts = new List<(string, string)> { ("win", ctx.T("ui.merc.sort.win")), ("level", ctx.T("ui.merc.sort.level")), ("price", ctx.T("ui.merc.sort.price")) };
                    Ui.PickButton(filters, root, ctx.T("ui.merc.sort." + _sort), sortOpts, _sort, id => { _sort = id; app.ShowMain("hiring"); }, 260);
                    var troopOpts = new List<(string, string)> { ("", ctx.T("ui.merc.troopAll")) };
                    foreach (var tt in troopTypes) troopOpts.Add((tt, FormationTabView.TroopName(ctx, tt)));
                    var tb = Ui.PickButton(filters, root, _troop == null ? ctx.T("ui.merc.troopAll") : FormationTabView.TroopName(ctx, _troop), troopOpts, _troop ?? "",
                        id => { _troop = id == "" ? null : id; app.ShowMain("hiring"); });
                    Ui.SetEnabled(tb, troopTypes.Count > 0);
                    long Win(HireListing l) => l.Stats == null || l.Stats.Hires == 0 ? -1 : l.Stats.Wins * 1000 / l.Stats.Hires;
                    sets.Sort((a, b) => _sort == "level" ? b.Level.CompareTo(a.Level) : _sort == "price" ? a.Price.CompareTo(b.Price) : Win(b).CompareTo(Win(a)));
                    int shown = 0;
                    foreach (var l0 in sets)
                    {
                        var l = l0;
                        if (_troop != null && l.TroopType != _troop) continue;
                        shown++;
                        var card = Ui.Card(body, l.Id, 20, 6);
                        card.gameObject.AddComponent<UnityEngine.UI.Button>().onClick.AddListener(() => OpenDetail(app, root, l)); // 누르면 자세히 (아래 판)
                        var top = Ui.Row(card, "Top", 60, 10);
                        string owner = ctx.DisplayName(l.OwnerAccountId);
                        Ui.Size(Ui.Tag(top, owner.Substring(0, 1), new Color(0.59f, 0.43f, 0.24f), 30, 56), width: 70);
                        Ui.Size(Ui.Label(top, owner + "  " + ctx.T("ui.hire.generalLine", ctx.T("general.avatar_hired"), l.Level), Ui.FontSmall), flexibleWidth: 1);
                        HireText.SetCard(ctx, card, AvatarGeneral.HiredId, owner, l.Level, l.TroopType, l.Troops, HireText.TrainingPct(l.TrainingRaw), null);
                        Ui.Label(card, HireText.Stats(ctx, l), 22, TextAnchor.MiddleLeft, Palette.Good);
                        HistoryBar(ctx, card, l.Stats, 14);
                        HireText.PriceRow(ctx, card, l);
                        bool queued = next.Has(l.Id);
                        var b = Ui.Button(card, ctx.T(queued ? "ui.merc.queuedOne" : "ui.merc.hire"), () => { Queue(ctx, l); app.ShowMain("hiring"); }, 76, fontSize: 26);
                        Ui.SetEnabled(b, !queued);
                    }
                    if (shown == 0) Ui.EmptyNote(body, ctx.T("ui.hire.empty"));
                    if (!next.IsEmpty) Ui.Button(body, ctx.T("ui.merc.clearQueued"), () => { ctx.ClearNextHires(); app.ShowMain("hiring"); }, 72, fontSize: 24);
                });
            });
        }

        /// <summary>다음 출진에 넣을 고용으로 담기 (세트 하나 = 마지막 군단 자리, 출진 준비에서 고칠 수 있음).</summary>
        private static void Queue(GameContext ctx, HireListing l)
        {
            var next = ctx.NextHires;
            if (next.Has(l.Id)) return;
            int corps = Mathf.Max(0, ctx.State.CompositionsFor(null).Count - 1);
            next.Picks.Add(new HirePick { Listing = l, CorpsIndex = corps });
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
        private static void OpenDetail(GameApp app, RectTransform root, HireListing l)
        {
            var ctx = app.Context;
            var (content, close) = Ui.BottomSheet(root, ctx.DisplayName(l.OwnerAccountId), 640);
            Ui.Column(content, 8, 0);
            Ui.Label(content, ctx.T("ui.hire.generalLine", ctx.T("general.avatar_hired"), l.Level), Ui.FontBody);
            Ui.Label(content, HireText.UnitPart(ctx, l), 24, TextAnchor.MiddleLeft, Palette.Text);
            Ui.Label(content, HireText.Stats(ctx, l), 22, TextAnchor.MiddleLeft, Palette.Good);
            HistoryBar(ctx, content, l.Stats, 22, true);
            if (l.Recent != null && l.Recent.Count > 0) Ui.Label(content, HireText.Recent(ctx, l), 22, TextAnchor.MiddleLeft, Palette.TextDim);
            HireText.PriceRow(ctx, content, l);
            var next = ctx.NextHires;
            bool queued = next.Has(l.Id);
            var row = Ui.Row(content, "Buttons", 84, 12);
            Ui.SecondaryButton(row, ctx.T("ui.common.close"), close, 84, 26);
            var hire = Ui.Button(row, ctx.T(queued ? "ui.merc.queuedOne" : "ui.merc.hire"), () => { close(); Queue(ctx, l); app.ShowMain("hiring"); }, 84, Palette.ButtonActive, 26);
            Ui.SetEnabled(hire, !queued);
        }

        /// <summary>
        /// 내 용병 (2026-12-03 사용자 "부대 편성을 보여 줘야 하는 거 아닌가? 등록 버튼만"): [부대] 탭과 같은 세트 카드 (나 초상 · 이름 · Lv | 병종 그림 · 병종 · 인원 · 훈련도),
        /// 아래 [용병 등록] 하나. 부대가 없으면 병종 칸이 비어 있고(누르면 [부대]) 등록이 꺼진다. 깃발에 나가 있으면 까닭 한 줄.
        /// </summary>
        private static void BuildMine(GameApp app, RectTransform root, RectTransform body)
        {
            var ctx = app.Context;
            var me = ctx.State.FindGeneral(AvatarGeneral.GeneralId);
            var card = Ui.Card(body, "Me", 20, 10);
            if (me == null) { Ui.Label(card, ctx.T("ui.merc.noAvatar"), Ui.FontSmall, TextAnchor.MiddleLeft, Palette.TextDim); return; }
            var title = Ui.Label(card, ctx.T("ui.merc.mySetTitle"), 28, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            var gu = GeneralUnits.Of(ctx.State, me.GeneralId);
            var pool = gu?.UnitId != null ? ctx.State.FindUnit(gu.UnitId) : null;
            long setTroops = pool == null ? 0 : System.Math.Min(pool.Troops, gu.Troops);
            HireText.SetCard(ctx, card, me.GeneralId, ctx.GeneralName(me.GeneralId), me.Level, setTroops > 0 ? pool.TroopType : null, setTroops,
                pool == null ? 0 : HireText.TrainingPct(pool.Training.Raw), setTroops > 0 ? null : (System.Action)(() => app.ShowMain("unit")));
            bool onFlag = false;
            if (TerritoryTabView.Owners != null) foreach (var o in TerritoryTabView.Owners.Values) if (o.OwnerAccountId == ctx.AccountId && TerritoryFlags.GeneralsOf(o).Contains(me.GeneralId)) onFlag = true;
            if (onFlag) Ui.Label(card, Ui.Colored(ctx.T("ui.merc.blocked"), Palette.Bad), 22);
            var rg = Ui.PrimaryButton(card, ctx.T("ui.merc.registerSet"), () => app.Show(new HirePriceScreen(HireKinds.General, me.GeneralId)), 88, 28);
            Ui.SetPrimaryEnabled(rg, !onFlag && GeneralStatus.CanDeploy(me.Status) && setTroops > 0);

            Ui.SectionHeader(body, ctx.T("ui.merc.myListings"));
            var loading = Ui.Label(body, ctx.T("ui.hire.loading"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.TextDim);
            ctx.LoadListings(HireKinds.General, gres =>
            {
                if (body == null) return;
                Object.Destroy(loading.gameObject);
                if (gres == null) { Ui.Label(body, ctx.T("ui.hire.failed"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.Bad); return; }
                int n = 0;
                foreach (var l in gres.Listings)
                {
                    if (l.OwnerAccountId != ctx.AccountId) continue;
                    n++;
                    var c = Ui.Card(body, l.Id, 20, 8);
                    HireText.SetCard(ctx, c, me.GeneralId, ctx.GeneralName(me.GeneralId), l.Level, l.TroopType, l.Troops, HireText.TrainingPct(l.TrainingRaw), null);
                    HireText.PriceRow(ctx, c, l);
                    Ui.Label(c, HireText.Stats(ctx, l), 22, TextAnchor.MiddleLeft, Palette.TextDim);
                    string id = l.Id;
                    Ui.Button(c, ctx.T("ui.hire.unregister"), () => ctx.Unregister(id, Loading.Wrap<bool?>(_ => app.ShowMain("hiring"))), 64, Palette.Danger, 24);
                }
                if (n == 0) Ui.EmptyNote(body, ctx.T("ui.merc.noListings"));
            });
        }
    }

    /// <summary>고용 등록·목록 문구.</summary>
    public static class HireText
    {
        public static string Line(GameContext ctx, HireListing l) =>
            l.Kind == HireKinds.General
                ? ctx.T("ui.hire.generalLine", ctx.GeneralName(l.GeneralId), l.Level) + (l.IsSet ? "  +  " + UnitPart(ctx, l) : "")
                : ctx.T("ui.hire.unitLine", FormationTabView.TroopName(ctx, l.TroopType), l.Troops.ToString("N0"), Game.Foundation.Math.Fix.FromRaw(l.TrainingRaw).ToDisplayDouble().ToString("0.##"));

        /// <summary>훈련도 % (Fix 원시값 → 0~100).</summary>
        public static int TrainingPct(long trainingRaw) => (int)System.Math.Round(Game.Foundation.Math.Fix.FromRaw(trainingRaw).ToDisplayDouble() * 100);

        /// <summary>
        /// 세트 카드 (용병 = 장수 + 부대, [부대] 탭 카드와 같은 꼴): 왼쪽 장수 초상 · 이름 · Lv, 오른쪽 병종 그림 · 병종 · 인원 · 훈련도 막대.
        /// troopType이 없으면 병종 칸 = "+ 부대 없음" (onEmpty가 있으면 누를 수 있음). 자리는 앵커로 고정 (좌우 넘침 없게).
        /// </summary>
        public static void SetCard(GameContext ctx, RectTransform parent, string portraitId, string name, int level, string troopType, long troops, int trainingPct, System.Action onEmpty)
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
            if (string.IsNullOrEmpty(troopType))
            {
                var plus = Ui.Label(slot, ctx.T("ui.merc.slotEmpty"), 28, TextAnchor.MiddleCenter, Palette.TextDim);
                Ui.Fill(plus.rectTransform);
                plus.raycastTarget = false;
                if (onEmpty != null)
                {
                    var tap = slot.gameObject.AddComponent<UnityEngine.UI.Button>();
                    tap.targetGraphic = sb;
                    tap.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onEmpty(); });
                }
                return;
            }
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

        /// <summary>가격 줄: "세트 1회" + 재화 아이콘 + 값 (2026-12-02 · 재화는 늘 아이콘).</summary>
        public static void PriceRow(GameContext ctx, RectTransform parent, HireListing l)
        {
            var r = Ui.Row(parent, "Price", 40, 8);
            r.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
            r.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var t = Ui.Label(r, ctx.T("ui.hire.setPrice"), 22, TextAnchor.MiddleLeft, Palette.TextDim);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(t, 40, t.preferredWidth + 4).flexibleWidth = 0;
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

        public static string Price(GameContext ctx, HireListing l) =>
            ctx.T(l.Kind == HireKinds.General ? "ui.hire.price" : "ui.hire.pricePerSoldier", l.Price.ToString("N0"), ctx.T("resource." + l.PayWith));
    }

    /// <summary>등록: 내 장수(출전 가능) 또는 부대(병력 있음) 고르기 → 가격 정하기.</summary>
    public sealed class HireRegisterScreen : GameScreen
    {
        private readonly string _kind;
        public HireRegisterScreen(string kind) { _kind = kind; }

        public override void Build()
        {
            var (_, list, _, _) = Ui.TitledPage(Root, T("ui.hire.registerTitle"), () => App.ShowMain("hiring"));
            if (_kind == HireKinds.General)
                foreach (var g in Ctx.State.Generals)
                {
                    if (!GeneralStatus.CanDeploy(g.Status) || g.GeneralId != AvatarGeneral.GeneralId) continue; // 닉네임 장수만 (R-98)
                    string id = g.GeneralId;
                    Ui.Button(list, T("ui.hire.generalLine", Ctx.GeneralName(id), g.Level), () => App.Show(new HirePriceScreen(_kind, id)), 100, Palette.Card, 30);
                }
            else Ui.Label(list, T("ui.hire.result.setOnly"), Ui.FontSmall, TextAnchor.MiddleLeft, Palette.TextDim); // 부대만 등록은 없음 (R-179)
        }
    }

    /// <summary>등록 가격: 추천 가격에서 시작, 10%씩 올리고 내림 (0 ~ 추천 × 상한 배수, R-27). 받을 자원 돈 / 군량.</summary>
    public sealed class HirePriceScreen : GameScreen
    {
        private readonly string _kind;
        private readonly string _id;
        private string _payWith = ResourceIds.Gold;
        private long? _price;

        public HirePriceScreen(string kind, string id) { _kind = kind; _id = id; }

        public override void Build()
        {
            var rules = new HireRules(Ctx.Defs);
            // 서버 세이브로 되돌려져 대상이 없어졌으면 (예: 옛 서버가 닉네임 장수 만들기를 받지 않음) 오류 대신 돌아간다
            if (_kind != HireKinds.General || Ctx.State.FindGeneral(_id) == null)
            {
                App.ShowMain("hiring");
                return;
            }
            // 세트 가격 (R-179) = 장수 1회 + 부대 1명당 × 인원
            var gu = GeneralUnits.Of(Ctx.State, _id);
            var pool = gu?.UnitId != null ? Ctx.State.FindUnit(gu.UnitId) : null;
            long troops = pool == null ? 0 : System.Math.Min(pool.Troops, gu.Troops);
            long rec = troops > 0 ? rules.RecommendedSetPrice(Ctx.State.FindGeneral(_id), pool, troops, _payWith) : rules.RecommendedPrice(Ctx.State.FindGeneral(_id), _payWith);
            long max = (Ctx.Defs.Balance.HirePriceCapMultiplier * rec).FloorToLong();
            long price = System.Math.Min(_price ?? rec, max);
            long step = System.Math.Max(1, rec / 10);

            Ui.Column(Root, 16, 32);
            Ui.TitleBar(Root, T("ui.hire.priceTitle"), () => App.Show(new HireRegisterScreen(_kind)), infoGap: false);
            Ui.Label(Root, Ctx.GeneralName(_id) + (troops > 0 ? "  +  " + T("ui.hire.unitLine", FormationTabView.TroopName(Ctx, pool.TroopType), troops.ToString("N0"), pool.Training.ToDisplayDouble().ToString("0.##")) : ""), Ui.FontBody);
            Ui.Label(Root, T("ui.hire.recommended", rec.ToString("N0"), max.ToString("N0")), Ui.FontSmall, TextAnchor.MiddleLeft, Palette.TextDim);
            // 서버가 거절할 등록은 미리 알린다 (R-110): 부대 = 닉네임 장수 군단의 그 병종 칸 인원까지, 장수 = 깃발에 나가 있으면 불가
            string blocked = troops <= 0 ? T("ui.hire.result.noAvatarUnit") : null;
            if (TerritoryTabView.Owners != null)
                foreach (var o in TerritoryTabView.Owners.Values)
                    if (o.OwnerAccountId == Ctx.AccountId && TerritoryFlags.GeneralsOf(o).Contains(_id)) blocked = T("ui.hire.result.onFlag");
            if (blocked != null) Ui.Label(Root, Ui.Colored(blocked, Palette.Bad), Ui.FontSmall);
            Ui.Size(Ui.Label(Root, T(_kind == HireKinds.General ? "ui.hire.price" : "ui.hire.pricePerSoldier", price.ToString("N0"), T("resource." + _payWith)), Ui.FontTitle, TextAnchor.MiddleCenter), 120);
            var row = Ui.Row(Root, "Price", Ui.ButtonHeight);
            Ui.Button(row, "-" + step.ToString("N0"), () => { _price = System.Math.Max(0, price - step); Rebuild(); });
            Ui.Button(row, "+" + step.ToString("N0"), () => { _price = System.Math.Min(max, price + step); Rebuild(); });
            Ui.Button(Root, T("ui.hire.payWith", T("resource." + _payWith)), () => { _payWith = _payWith == ResourceIds.Gold ? ResourceIds.Supply : ResourceIds.Gold; _price = null; Rebuild(); });
            Ui.Size(Ui.Label(Root, "", Ui.FontSmall), flexibleHeight: 1);
            var buttons = Ui.Row(Root, "Buttons", Ui.ButtonHeight);
            var submit = Ui.Button(buttons, T("ui.hire.submit"), () =>
            {
                var req = new HireListingRequest { Kind = _kind, Price = price, PayWith = _payWith };
                if (_kind == HireKinds.General) req.GeneralId = _id; else req.UnitId = _id;
                Ctx.RegisterHire(req, Loading.Wrap<HireListingResponse>(r =>
                {
                    if (r != null && r.Ok) { App.ShowMain("hiring"); return; }
                    Toast.Error(Ctx, r == null ? T("ui.hire.failed") : T("ui.hire.result." + r.Reason)); // 안 됐으면 오류 창 (2026-12-07)
                }));
            });
            Ui.SetEnabled(submit, blocked == null);
        }

        private void Rebuild()
        {
            var next = new HirePriceScreen(_kind, _id) { _payWith = _payWith, _price = _price };
            App.Show(next);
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
        private void MailRow(RectTransform list, string name, string title, string iconId, SortedDictionary<string, long> gets, bool alert, System.Action claim)
        {
            var card = Ui.Strip(Ui.Card(list, name, 16, 4));
            var row = Ui.Row(card, "Row", 110, 16);
            Icons.Make(Ctx, row, iconId, 80);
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
            if (claim != null) Ui.Size(Ui.SecondaryButton(row, T("ui.hire.claim"), () => claim(), 80, 26), width: 170).flexibleWidth = 0;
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
                    string kind = m.Kind == MailKinds.Attendance ? "attendance" : m.Kind == MailKinds.Comeback ? "comeback" : m.Kind == MailKinds.AdminGift ? "adminGift" : m.Kind == MailKinds.TerritoryIncome ? "territoryIncome" : "hire";
                    string title = T("ui.mail.kind." + kind)
                        + (m.Kind == MailKinds.AdminGift && !string.IsNullOrEmpty(m.Note) ? " · " + m.Note : "")
                        + (m.Kind != MailKinds.AdminGift && m.RegionId != null ? " · " + T("region." + m.RegionId) : "");
                    MailRow(list, m.Id, title, m.Resource ?? ResourceIds.Supply, Sum(new[] { m }), false, m.Amount > 0 ? () => ClaimOne(item) : (System.Action)null);
                }
            });
        }
    }

    /// <summary>
    /// 출석 (R-112, 2026-12-03 사용자: 우편함에서 떼어 영토 지도의 달력 아이콘으로): 30일 칸 · [출석 받기] (보상은 우편으로 가고 곧바로 받음).
    /// </summary>
    public sealed class AttendanceScreen : GameScreen
    {
        private readonly bool _fetched;

        /// <param name="fetched">이미 서버에서 상태를 받아 왔다 (다시 묻지 않음).</param>
        public AttendanceScreen(string notice = null, bool bad = false, bool fetched = false)
        {
            _fetched = fetched;
            if (notice != null) Toast.Show(notice, bad);
        }

        public override void Build()
        {
            var (_, list, _, _) = Ui.TitledPage(Root, T("ui.attend.title"), () => App.ShowMain("territory"), 0, infoGap: false);
            // 열 때 서버에 상태를 묻는다 (R-185, 2026-12-03 사용자 "오늘 출석하는데 이전까지 완료가 되지? 버그 아닌가?":
            // 예전엔 [출석 받기]를 누르기 전까지 상태를 몰라 0 / 30으로 보이다가, 누르는 순간 예전 누적 출석 칸이 한꺼번에 찍혀 오늘 것이 앞날까지 채운 것처럼 보였음)
            // 답이 바로 오면(내장 서버) 그리기 전에 상태가 들어오고, 늦게 오면 판을 다시 그린다 (Build 안에서 화면 바꾸기는 먹지 않음 — 2026-12-03 캡처)
            bool drawn = false;
            void Draw()
            {
                Ui.Clear(list);
                AttendanceCard(list);
                if (!new DailyEconomy(Ctx.Defs).AttendanceOn || !Ctx.OnlineEnabled) Ui.EmptyNote(list, T("ui.attend.off"));
            }
            if (!_fetched && Ctx.OnlineEnabled && new DailyEconomy(Ctx.Defs).AttendanceOn)
                Ctx.AttendanceStatus(r => { if (r != null) _lastAttendance = r; if (drawn && list != null) Draw(); });
            drawn = true;
            Draw();
        }

        public override bool OnBack() { App.ShowMain("territory"); return true; }

        /// <summary>마지막 출석 결과 (차례 표시 · 이미 받음 안내).</summary>
        private static AttendanceResponse _lastAttendance;
        /// <summary>계정이 바뀜: 앞 계정의 출석 상태를 잊는다 (2026-12-06 검토 7-24).</summary>
        internal static void ForgetAccount() => _lastAttendance = null;
        private const int AttendCols = 6;

        /// <summary>
        /// 출석 판 (R-112, 2026-11-29 사용자: 30일 · 아이콘): 칸 = 날 · 재화 아이콘 · 양, 받은 날은 낙관 도장(完), 오늘 받은 칸은 초록.
        /// [출석 받기] → 오늘 보상이 우편으로 가고 곧바로 받는다 (이미 받았으면 다음까지 남은 시간).
        /// </summary>
        private void AttendanceCard(RectTransform parent)
        {
            var econ = new DailyEconomy(Ctx.Defs);
            if (!econ.AttendanceOn || !Ctx.OnlineEnabled) return;
            var card = Ui.Card(parent, "Attendance", 16, 8);
            var head = Ui.Row(card, "Head", 48, 8);
            Ui.Size(Ui.Label(head, T("ui.attend.title"), 28), flexibleWidth: 1).GetComponent<UnityEngine.UI.Text>().fontStyle = FontStyle.Bold;
            bool known = _lastAttendance != null && (_lastAttendance.Result == AttendanceResults.Ok || _lastAttendance.Result == AttendanceResults.Already);
            bool ready = _lastAttendance != null && _lastAttendance.Result == AttendanceResults.Ready;
            // 누적 출석 (missedResets false = 날짜가 아니라 출석한 횟수대로): 받은 칸 = 오늘 받은 차례까지, 아직이면 오늘 받을 차례 앞까지
            int doneUpTo = known ? _lastAttendance.Index : ready ? _lastAttendance.Index - 1 : -1;
            int todayAt = known || ready ? _lastAttendance.Index : -1;
            Ui.Size(Ui.Label(head, T("ui.attend.count", doneUpTo + 1, econ.Cycle.Count), 24, TextAnchor.MiddleRight, Palette.TextDim), width: 320);
            RectTransform row = null;
            for (int i = 0; i < econ.Cycle.Count; i++)
            {
                if (i % AttendCols == 0) row = Ui.Row(card, "Days", 150, 8);
                DayCell(row, i, econ.Cycle[i], i <= doneUpTo, known && i == todayAt, ready && i == todayAt);
            }
            for (int i = econ.Cycle.Count % AttendCols; i > 0 && i < AttendCols; i++) Ui.Size(Ui.Rect(row, "Empty"), 150, flexibleWidth: 1);
            string status = _lastAttendance == null || ready ? T("ui.attend.hint")
                : _lastAttendance.Result == AttendanceResults.Ok ? T("ui.attend.got", _lastAttendance.Index + 1)
                : _lastAttendance.Result == AttendanceResults.Already ? T("ui.attend.already", Left(_lastAttendance.NextDayAtUnixSeconds))
                : T("ui.attend.off");
            Ui.Hint(card, status, 44);
            // 오늘 이미 받았으면 [출석 받기]를 끈다. 받으면 보상 우편을 곧바로 받는다 (2026-11-16 사용자: 우편함에 따로 남지 않게)
            bool doneToday = known && Ctx.Clock.UtcNow.ToUnixTimeSeconds() < _lastAttendance.NextDayAtUnixSeconds;
            var check = Ui.PrimaryButton(card, doneToday ? T("ui.attend.done") : T("ui.attend.check"), () =>
            {
                var end = Loading.Begin(); // 공통 로딩 (H5): 출석 → 보상 받기까지
                Ctx.CheckIn(r =>
                {
                    _lastAttendance = r;
                    if (r == null) { end(); Toast.Error(Ctx, T("ui.hire.failed")); Replace(new AttendanceScreen(null, false, true)); return; }
                    Ctx.ClaimMailWhere(m => m.Kind == MailKinds.Attendance || m.Kind == MailKinds.Comeback, sum => // 복귀 선물(R-176)도 같이
                    {
                        end();
                        string got = sum == null ? null : MailScreen.Amounts(Ctx, sum);
                        Replace(new AttendanceScreen(got != null ? T(r.Comeback ? "ui.attend.claimedComeback" : "ui.attend.claimed", got) : null, false, true));
                    });
                });
            }, 110);
            Ui.SetPrimaryEnabled(check, !doneToday);
        }

        /// <summary>출석 칸 하나: 위 "n일" · 가운데 재화 아이콘 · 아래 양. 받은 날 = 흐린 바탕 + 도장, 오늘 받은 날 = 초록.</summary>
        /// <param name="next">오늘 받을 칸 (아직 안 받음): 초록 테두리 + "오늘".</param>
        private void DayCell(RectTransform row, int i, AttendanceReward r, bool done, bool today, bool next = false)
        {
            var cell = Ui.Rect(row, "Day" + (i + 1));
            Ui.Size(cell, 150, flexibleWidth: 1);
            var bg = Ui.Background(cell, today ? Palette.ButtonActive : done ? Palette.Track : Palette.PictureBack); // 고른 색(초록 기운)은 오늘만
            bg.sprite = UiShapes.Rounded(12);
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            if (next)
            {
                var ring = Ui.Fill(Ui.Rect(cell, "Next"));
                ring.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().ignoreLayout = true;
                var ri = ring.gameObject.AddComponent<UnityEngine.UI.Image>();
                ri.sprite = UiKit.Ring(12, 4); ri.type = UnityEngine.UI.Image.Type.Sliced; ri.fillCenter = false; ri.color = Palette.Good; ri.raycastTarget = false;
            }
            var col = Ui.Column(cell, 2, 6);
            col.childAlignment = TextAnchor.MiddleCenter;
            Color ink = today ? Ui.OnAccent : Palette.Text;
            var dl = Ui.Label(cell, next || today ? T("ui.attend.today") : T("ui.attend.day", i + 1), 18, TextAnchor.MiddleCenter, today ? Ui.OnAccent : next ? Palette.Good : Palette.TextDim);
            if (next || today) dl.fontStyle = FontStyle.Bold;
            Ui.Size(dl, 26);
            var iconRow = Ui.Row(cell, "Icon", 60, 0);
            iconRow.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            iconRow.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
            Icons.Make(Ctx, iconRow, r.Resource, 56);
            Ui.Size(Ui.Label(cell, Ui.Compact(r.Amount), 20, TextAnchor.MiddleCenter, ink), 30);
            if (!done) return;
            // 받은 날 도장: 오른쪽 위 작은 낙관 (完)
            var stamp = Ui.Rect(cell, "Stamp");
            stamp.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().ignoreLayout = true;
            stamp.anchorMin = stamp.anchorMax = new Vector2(1f, 1f);
            stamp.pivot = new Vector2(1f, 1f);
            stamp.sizeDelta = new Vector2(44, 44);
            stamp.anchoredPosition = new Vector2(-4, -4);
            var si = Ui.Background(stamp, Palette.Seal);
            si.sprite = UiArt.Seal;
            si.raycastTarget = false;
            var sg = Ui.Label(stamp, T("ui.attend.stamp"), 24, TextAnchor.MiddleCenter, Ui.OnAccent);
            sg.font = Ui.TitleFont; // 한자는 제목 글꼴(본명조)에 있다
            sg.raycastTarget = false;
            Ui.Fill(sg.rectTransform);
        }

        private string Left(long untilUnix)
        {
            long s = System.Math.Max(0, untilUnix - Ctx.Clock.UtcNow.ToUnixTimeSeconds());
            return T("ui.attend.left", s / 3600, s % 3600 / 60);
        }

    }

    /// <summary>
    /// 출진 화면의 고용 고르기: 등록 목록(내 것·이미 고른 것 빼고)에서 하나 → 넣을 군단. 부대는 기본 인원(등록 인원·장수 한도 남은 자리)으로.
    /// </summary>
    public sealed class HirePickScreen : GameScreen
    {
        private static readonly int[] Fractions = { 25, 50, 75, 100 };
        private readonly string _stepId;
        private readonly string _kind;
        /// <summary>부대 고용 인원 = 기본 인원(최대)의 몇 % (화면을 다시 열어도 유지).</summary>
        private static int _percent = 100;

        public HirePickScreen(string stepId, string kind) { _stepId = stepId; _kind = kind; }

        public override void Build()
        {
            var step = Ctx.Flow.LoadStep(_stepId);
            var draft = Ctx.HiresFor(_stepId);
            var comps = Ctx.State.CompositionsFor(Ctx.State.ArmyFor(step.BattleType));
            var (header, list, _, _) = Ui.TitledPage(Root, T("ui.hire.pickTitle"), () => App.ShowMain("territory"), infoGap: false);
            if (_kind == HireKinds.Unit)
            {
                var pct = Ui.Row(header, "Percent", 80, 8);
                foreach (var f in Fractions)
                {
                    int p = f;
                    Ui.Button(pct, T("ui.hire.percent", p), () => { _percent = p; App.Show(new HirePickScreen(_stepId, _kind)); }, 80, p == _percent ? Palette.ButtonActive : Palette.Button, 28);
                }
            }
            var loading = Ui.Label(list, T("ui.hire.loading"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.TextDim);
            Ctx.LoadListings(_kind, res =>
            {
                if (list == null) return;
                Object.Destroy(loading.gameObject);
                if (res == null) { Ui.Label(list, T("ui.hire.failed"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.Bad); return; }
                int picked = draft.Picks.Count;
                bool full = res.DailyUsed + picked >= res.DailyMax;
                Ui.Label(list, T("ui.hire.daily", res.DailyUsed + picked, res.DailyMax), 26, TextAnchor.MiddleLeft, full ? Palette.Bad : Palette.TextDim);
                long now = Ctx.Clock.UtcNow.ToUnixTimeSeconds();
                int shown = 0;
                foreach (var l in res.Listings)
                {
                    if (l.OwnerAccountId == Ctx.AccountId || draft.Has(l.Id) || !l.IsSet) continue; // 세트만 (R-179)
                    if (l.Kind == HireKinds.General && Ctx.State.FindGeneral(l.GeneralId) != null) continue; // 이미 가진 장수
                    shown++;
                    var listing = l;
                    var card = Ui.Strip(Ui.Card(list, l.Id, 20, 6));
                    Ui.Label(card, HireText.Line(Ctx, l), Ui.FontSmall);
                    Ui.Label(card, HireText.Price(Ctx, l), 26, TextAnchor.MiddleLeft, Palette.TextDim);
                    Ui.Label(card, HireText.Stats(Ctx, l), 26, TextAnchor.MiddleLeft, Palette.TextDim);
                    long until = 0;
                    bool waiting = res.CooldownUntil != null && res.CooldownUntil.TryGetValue(l.Id, out until) && until > now;
                    if (waiting) Ui.Label(card, T("ui.hire.cooldown", System.Math.Max(1, (until - now + 59) / 60)), 26, TextAnchor.MiddleLeft, Palette.Bad);
                    for (int i = 0; i < comps.Count; i++)
                    {
                        int corps = i;
                        long max = l.Kind == HireKinds.Unit ? draft.DefaultCount(Ctx.State, step.BattleType, l, corps) : 0;
                        long count = max <= 0 ? 0 : System.Math.Max(1, max * _percent / 100);
                        string label = T("ui.hire.toCorps", corps + 1, Ctx.GeneralName(comps[corps].GeneralId))
                                     + (l.Kind == HireKinds.Unit ? "  " + (count > 0 ? T("ui.hire.countShort", count.ToString("N0")) : T("ui.hire.noRoom")) : "");
                        var b = Ui.Button(card, label, () =>
                        {
                            draft.Picks.Add(new HirePick { Listing = listing, CorpsIndex = corps, Count = count });
                            App.ShowMain("territory");
                        }, 72, fontSize: 26);
                        Ui.SetEnabled(b, !waiting && !full && (l.Kind == HireKinds.General || count > 0));
                    }
                }
                if (shown == 0) Ui.EmptyNote(list, T("ui.hire.empty"));
            });
        }
    }
}
