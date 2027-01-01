using System.Collections.Generic;
using Game.Economy;
using Game.Flow;
using Game.Services;
using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 상점(테스트) 탭 (R-64): 가격이 있는 상품을 보여주고, 스토어 서비스로 결제한 뒤 성공하면 행동 store.purchase를 보낸다 (서버가 영수증 검증).
    /// 가격·구성은 임시 테스트 값 (products.json). 개발 빌드는 가짜 스토어라 바로 성공한다. 채택 안 하면 이 파일과 등록 2줄만 지운다.
    /// </summary>
    public sealed class ShopTabView : ITabView
    {
        private const string TabId = "shop";

        public void Build(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            var (header, list, _, _) = Ui.TitledPage(root, ctx.T("ui.tab.shop"), null); // 공통 타이틀 (탭이라 뒤로 없음)
            // 위 탭 = 사는 수단 (economy.md 0장 세 단, 2026-11-16 사용자): 엽전구매 · 금괴 · 현금
            Ui.MajorTabs(header, new[] { (Gold, ctx.T("ui.shop.tab.gold"), "fig.coins"), (Gem, ctx.T("ui.shop.tab.gem"), "fig.gold"), (Cash, ctx.T("ui.shop.tab.cash"), "fig.cash") }, Tab,
                t => { Tab = t; app.ShowMain(TabId); }, band: false);
            long now = ctx.Time.UtcNow.ToUnixTimeSeconds();
            if (PurchaseService.AdFree(ctx.State, now))
                Ui.Label(list, ctx.State.AdFreeForever ? ctx.T("ui.shop.adFreeForever")
                    : ctx.T("ui.shop.adFreeUntil", System.DateTimeOffset.FromUnixTimeSeconds(ctx.State.AdFreeUntilUnixSeconds).ToLocalTime().ToString("yyyy-MM-dd")), Ui.FontSmall, TextAnchor.MiddleLeft, Palette.Good);
            if (!ctx.Store.IsAvailable) Ui.Label(list, Ui.Colored(ctx.T("ui.shop.unavailable"), Palette.Bad), Ui.FontSmall);

            if (Tab == Cash) CashSection(app, list);
            else
            {
                string pay = Tab == Gem ? ResourceIds.Gem : ResourceIds.Gold;
                int before = list.childCount;
                bool focus = FocusSkill != null && pay == ResourceIds.Gold;
                if (focus) SkillBookSection(app, list); // 장수 카드 스킬 칸 값에서 왔으면 맨 위
                CosmeticSection(app, list, pay);
                if (!focus && pay == ResourceIds.Gold) SkillBookSection(app, list);
                ExchangeSection(app, list, pay);
                if (list.childCount == before) Ui.EmptyNote(list, ctx.T("ui.shop.empty"));
            }
        }

        public const string Gold = "gold", Gem = "gem", Cash = "cash";
        /// <summary>스킬북 칸에서 먼저 보일 스킬 (장수 카드 스킬 칸의 값 꼬리표를 누르고 왔을 때, 2026-12-01 사용자). 한 번 그리면 지운다.</summary>
        public static string FocusSkill;

        /// <summary>
        /// [스킬북] 묶음 (엽전 탭, 2026-12-01 사용자: 장수 카드 스킬 칸의 [엽전] 값을 누르면 여기로): 두 칸씩 — 스킬 이름 · 가진 책 수 · [엽전 값] 사기.
        /// 찾아온 스킬은 맨 앞 · 초록 테두리.
        /// </summary>
        private static void SkillBookSection(GameApp app, RectTransform list)
        {
            var ctx = app.Context;
            var books = new SkillBookService(ctx.Defs);
            string focus = FocusSkill;
            FocusSkill = null;
            var items = new List<Game.Data.Defs.SkillDef>();
            foreach (var sk in ctx.Defs.Skills.Values) if (books.Price(sk.Id).HasValue) items.Add(sk);
            if (items.Count == 0) return;
            int at = items.FindIndex(x => x.Id == focus);
            if (at > 0) { var f = items[at]; items.RemoveAt(at); items.Insert(0, f); }
            Ui.SectionHeader(list, ctx.T("ui.shop.skillBooks"));
            var grid = Ui.Rect(list, "SkillBooks");
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(505, 110);
            gl.spacing = new Vector2(20, 12);
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gl.constraintCount = 2;
            Ui.Size(grid, ((items.Count + 1) / 2) * 122);
            long gold = ctx.Resource(ResourceIds.Gold);
            foreach (var sk in items)
            {
                string sid = sk.Id;
                long price = books.Price(sid).Value;
                var cell = Ui.Rect(grid, "Book_" + sid);
                var bg = Ui.Background(cell, Palette.Card); bg.sprite = UiShapes.Rounded(14); bg.type = Image.Type.Sliced;
                if (sid == focus)
                {
                    var ring = Ui.Fill(Ui.Rect(cell, "Ring"));
                    var ri = ring.gameObject.AddComponent<Image>();
                    ri.sprite = UiKit.Ring(14, 5); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
                    ri.color = new Color(0.20f, 0.42f, 0.25f);
                }
                var name = Ui.Label(Ui.Place(Ui.Rect(cell, "Name"), 20, 10, 280, 50), ctx.T(sk.NameKey), 28);
                name.fontStyle = FontStyle.Bold;
                Ui.Fill(name.rectTransform);
                var owned = Ui.Label(Ui.Place(Ui.Rect(cell, "Owned"), 20, 58, 280, 40), ctx.T("ui.shop.bookOwned", books.Owned(ctx.State, sid)), 22, TextAnchor.MiddleLeft, Palette.TextDim);
                Ui.Fill(owned.rectTransform);
                var buy = Ui.Button(cell, "", () =>
                {
                    bool ok = ctx.Do(PlayerActionRunner.BuySkillBook(sid));
                    Toast.Show(ok ? ctx.T("ui.general.bought") : ctx.T("ui.general.cannotBuy"), !ok);
                    if (ok) FocusSkill = sid;
                    app.ShowMain(TabId);
                }, 70, Palette.Button, 24);
                var brt = (RectTransform)buy.transform;
                brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1f, 0.5f);
                brt.anchoredPosition = new Vector2(-16f, 0f);
                brt.sizeDelta = new Vector2(180f, 70f);
                buy.GetComponentInChildren<Text>().text = "";
                var pv = Icons.Value(ctx, buy.transform, ResourceIds.Gold, price.ToString("N0"), 32, 26, gold >= price ? Palette.Text : Palette.Bad);
                pv.anchorMin = new Vector2(0f, 0f); pv.anchorMax = new Vector2(1f, 1f); pv.offsetMin = pv.offsetMax = Vector2.zero;
                Icons.FitCenter(pv);
            }
        }
        /// <summary>지금 고른 위 탭 (다시 그려도 유지).</summary>
        public static string Tab = Gold;

        /// <summary>[현금] 탭: 결제 상품 (economy.md 0장 결제 전용). 줄 = 그림(치장 모습 · 받는 재화 아이콘) · 이름 · 받는 것(아이콘 + 값) · [₩가격].</summary>
        private static void CashSection(GameApp app, RectTransform list)
        {
            var ctx = app.Context;
            foreach (var p in ctx.Shop.Listed())
            {
                string id = p.Id;
                var card = Ui.Strip(Ui.Card(list, id, 16, 6));
                var row = Ui.Row(card, "Row", 130, 14);
                // 왼쪽 그림: 치장이면 입은 모습, 아니면 받는 재화 아이콘 (광고 제거는 낙관 한 글자)
                var cos = p.CosmeticId != null ? ctx.Cosmetics.Find(p.CosmeticId) : null;
                if (cos != null)
                {
                    bool horse = cos.Kind == CosmeticKinds.Horse;
                    Ui.Size(LookCells.Picture(ctx, row, LineOf(cos), horse ? null : cos.Id, horse ? cos.Id : null), 130, 130).flexibleWidth = 0;
                }
                else
                {
                    string icon = p.AdFreeDays.HasValue ? "adFree" : null;
                    foreach (var kv in p.Grants) { icon = kv.Key; break; }
                    Icons.Make(ctx, row, icon ?? ResourceIds.Gold, 96);
                }
                var col = Ui.Rect(row, "Info");
                Ui.Size(col, flexibleWidth: 1);
                Ui.Column(col, 4, 0).childAlignment = TextAnchor.MiddleLeft;
                Ui.Label(col, ctx.T("product." + id), 28);
                foreach (var kv in p.Grants) Icons.Value(ctx, col, kv.Key, kv.Value.ToString("N0"), 36, 26);
                if (p.AdFreeDays.HasValue)
                    Ui.Label(col, p.AdFreeDays.Value <= 0 ? ctx.T("ui.shop.adFreeForeverItem") : ctx.T("ui.shop.adFreeDaysItem", p.AdFreeDays.Value), 22, TextAnchor.MiddleLeft, Palette.TextDim);
                if (cos != null && CosmeticService.Owns(ctx.State, cos.Id)) { Ui.Size(Ui.Tag(row, ctx.T("ui.shop.owned"), Palette.Good, 22, 48), width: 160); continue; }
                var buy = Ui.Button(row, ctx.T("ui.shop.buy", p.PriceKrw.Value.ToString("N0")), () => Buy(app, id), 84, Palette.ButtonActive, 26);
                buy.GetComponentInChildren<Text>().color = Ui.OnAccent;
                Ui.Size(buy, width: 240);
                if (!ctx.Store.IsAvailable) Ui.SetEnabled(buy, false); // 켤 때 SetEnabled는 보조색으로 칠하므로 끌 때만
            }
        }

        /// <summary>치장 그림에 쓸 계열: 데이터의 첫 계열, 없으면 그 종류의 대표 (갑옷 = 보병, 말 = 기병).</summary>
        private static string LineOf(CosmeticDef d) =>
            d.Lines != null && d.Lines.Count > 0 ? d.Lines[0] : d.Kind == CosmeticKinds.Horse ? "cavalry" : "infantry";

        /// <summary>
        /// [치장] 묶음 (R-111): 그 탭의 수단(엽전 · 금괴)으로 사는 갑옷 · 말 색 (결제 치장은 [현금] 탭). 산 것은 꾸미기에서 입힌다.
        /// 칸 = 꾸미기 화면과 같은 칸 (입은 모습 그림 · 이름, 그림 오른쪽 아래 가격 꼬리표, 가진 것은 오른쪽 위 초록 "가짐", 2027-01-02 사용자 시안), 셋씩 한 줄. 가격을 누르면 한 번 묻고 산다.
        /// </summary>
        private static void CosmeticSection(GameApp app, RectTransform list, string pay)
        {
            var ctx = app.Context;
            var svc = ctx.Cosmetics;
            var items = new List<CosmeticDef>();
            foreach (var d in svc.Items) if (svc.OnSale(d) && (pay == ResourceIds.Gold ? d.PriceGold != null : d.PriceGold == null && d.PriceGem != null)) items.Add(d); // 표출을 끈 것은 빼고 (R-123)
            if (items.Count == 0) return;
            Ui.SectionHeader(list, ctx.T("ui.shop.cosmetics"));
            RectTransform row = null;
            for (int i = 0; i < items.Count; i++)
            {
                if (i % 3 == 0) row = Ui.Row(list, "Cells", CellHeight, 12);
                LookCell(app, row, items[i]);
            }
            for (int i = items.Count % 3; i > 0 && i < 3; i++) EvenWidth(Ui.Rect(row, "Empty"));
        }

        private const float CellHeight = 290f; // 그림 220 + 이름 40 + 여백 (꾸미기와 같음)

        /// <summary>칸 너비 고르게: 기본 너비 0 + 남는 너비를 똑같이 (안 글자 길이에 따라 칸이 달라지던 것, 캡처 2026-11-29).</summary>
        private static void EvenWidth(RectTransform cell)
        {
            var le = Ui.Size(cell, CellHeight, flexibleWidth: 1);
            le.minWidth = 0;
            le.preferredWidth = 0;
        }

        private static void LookCell(GameApp app, RectTransform row, CosmeticDef d)
        {
            var ctx = app.Context;
            string id = d.Id;
            var cell = Ui.Rect(row, "Cell_" + id);
            EvenWidth(cell);
            var bg = Ui.Background(cell, Palette.Card);
            bg.sprite = UiShapes.Rounded(14);
            bg.type = Image.Type.Sliced;
            UiKit.DressCard(cell, bg, "card.item.standard", null); // 카드 체계: 아이템 · 보통 (ui-kit.md 4.4)
            Ui.Column(cell, 4, 8);
            bool horse = d.Kind == CosmeticKinds.Horse;
            var pic = LookCells.Picture(ctx, cell, LineOf(d), horse ? null : id, horse ? id : null).rectTransform;
            Ui.Size(pic, 220, flexibleWidth: 1);
            var nm = Ui.Label(cell, ctx.T(d.NameKey), 24, TextAnchor.MiddleCenter);
            nm.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(nm, 40);
            if (CosmeticService.Owns(ctx.State, id)) { LookCells.Tag(pic, ctx.T("ui.shop.owned"), Palette.Good, new Vector2(1f, 1f), null); return; }
            bool gold = d.PriceGold != null;
            LookCells.PriceTag(ctx, pic, gold ? ResourceIds.Gold : ResourceIds.Gem, gold ? d.PriceGold.Value : d.PriceGem.Value, () =>
                LookCells.AskBuy(ctx, app.CurrentRoot, d, ctx.T("ui.shop.cosmeticAsk"), ctx.T("ui.shop.buyGo"), () =>
                {
                    bool ok = ctx.Do(PlayerActionRunner.BuyCosmetic(id));
                    Toast.Show(ok ? ctx.T("ui.shop.cosmeticBought", ctx.T(d.NameKey)) : ctx.T("ui.cmd.rejected"), !ok);
                    app.ShowMain(TabId);
                }));
        }

        /// <summary>
        /// [바꾸기] 묶음 (R-112): 그 탭의 수단을 내는 비율만 (엽전구매 탭 = 엽전 ↔ 곡식, 금괴 탭 = 금괴 → 엽전 · 곡식). 비율마다 한 줄 = 낼 것 → 받을 것 · [바꾸기]
        /// → 얼마나 바꿀지 막대로 고르는 창 (2027-01-02 사용자 시안). 시각은 서버 시계로 맞춘 행동 시각.
        /// </summary>
        private static void ExchangeSection(GameApp app, RectTransform list, string pay)
        {
            var ctx = app.Context;
            var rates = new List<ExchangeRate>();
            foreach (var r in new DailyEconomy(ctx.Defs).Rates) if (pay == ResourceIds.Gem ? r.From == ResourceIds.Gem : r.From != ResourceIds.Gem) rates.Add(r);
            if (rates.Count == 0) return;
            Ui.SectionHeader(list, ctx.T("ui.shop.exchange"));
            foreach (var x in rates)
            {
                var rate = x;
                var card = Ui.Strip(Ui.Card(list, rate.Key, 16, 4));
                var row = Ui.Row(card, "Row", 80, 12);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                Icons.Value(ctx, row, rate.From, ctx.T("resource." + rate.From), 48, 30);
                Ui.Size(Ui.Label(row, "→", 30, TextAnchor.MiddleCenter, Palette.TextDim), 80, 50).flexibleWidth = 0;
                Icons.Value(ctx, row, rate.To, ctx.T("resource." + rate.To), 48, 30);
                Ui.Size(Ui.Rect(row, "Gap"), 10, flexibleWidth: 1);
                Ui.Size(Ui.PrimaryButton(row, ctx.T("ui.shop.exchange"), () => AskExchange(app, rate), 72, 26), 72, 200).flexibleWidth = 0;
            }
        }

        /// <summary>캡처 투어: 첫 비율의 바꾸기 창을 연다.</summary>
        internal static void ExchangeForTour(GameApp app) { foreach (var r in new DailyEconomy(app.Context.Defs).Rates) { AskExchange(app, r); return; } }

        /// <summary>바꾸기 창: 낼 것 → 받을 것 (막대를 끌면 바로 바뀜) · 막대 · 손실 · 오늘 남은 한도 · [취소] [바꾸기].</summary>
        private static void AskExchange(GameApp app, ExchangeRate rate)
        {
            var ctx = app.Context;
            long left = new DailyEconomy(ctx.Defs).LeftToday(ctx.State, rate, ctx.Clock.UtcNow.ToUnixTimeSeconds());
            long have = ctx.Resource(rate.From), give = System.Math.Max(1, rate.Give);
            long max = System.Math.Min(have, left) / give * give; // 비율의 배수까지
            long step = give > 1 ? give : max >= 1000 ? 100 : 1;
            string amount = ctx.T("resource." + rate.From);
            Ui.ActionPopup(ctx, app.CurrentRoot, new Ui.ActionSpec
            {
                Title = ctx.T("ui.shop.exchange"),
                Swap = pay => (rate.From, pay, rate.To, DailyEconomy.Output(rate, pay)),
                MaxOf = _ => max,
                Min = step, Step = step,
                StartOf = _ => System.Math.Max(step, max / 2 / step * step), // 가운데쯤에서 시작 (다 내는 것은 끝까지 끌어야)
                AmountLabel = amount,
                EmptyText = left < give ? ctx.T("ui.shop.exchangeDone") : ctx.T("ui.shop.exchangeShort", amount),
                FootLeft = rate.LossPct > 0 ? ctx.T("ui.shop.exchangeLoss", rate.LossPct) : null,
                FootRight = left == long.MaxValue ? null : ctx.T("ui.shop.exchangeLeft", left.ToString("N0")),
                Primary = ctx.T("ui.shop.exchange"),
                OnOk = (_, pay) =>
                {
                    bool ok = ctx.Do(PlayerActionRunner.Exchange(rate.From, rate.To, pay, ctx.Clock.UtcNow.ToUnixTimeSeconds()));
                    Toast.Show(ok ? ctx.T("ui.shop.exchanged") : ctx.T("ui.shop.exchangeFailed"), !ok);
                    app.ShowMain(TabId);
                },
            });
        }

        private static void Buy(GameApp app, string productId)
        {
            var ctx = app.Context;
            // 답이 올 때까지 공통 로딩 (그동안 다시 누르지 못한다), 결과는 알린다 (2026-12-06 검토 7-35 — 예전에는 실패 · 취소 때 말없이 다시 그렸다)
            ctx.Store.Purchase(productId, Loading.Wrap<PurchaseOutcome>(outcome =>
            {
                // 실제 스토어는 영수증을 돌려준다 (백엔드를 정한 뒤 IStoreService에 더함). 지금은 개발용 가짜 영수증.
                bool ok = outcome == PurchaseOutcome.Succeeded
                    && ctx.Do(PlayerActionRunner.Purchase(productId, ReceiptCheck.FakePrefix + productId + ":" + ctx.NewSeed()));
                app.ShowMain(TabId);
                if (ok) Toast.Show(ctx.T("ui.shop.bought"));
                else if (outcome == PurchaseOutcome.Cancelled) Toast.Show(ctx.T("ui.shop.cancelled"), true);
                else Toast.Error(ctx, ctx.T(outcome == PurchaseOutcome.Unavailable ? "ui.shop.unavailable" : "ui.shop.failed"));
            }));
        }
    }
}
