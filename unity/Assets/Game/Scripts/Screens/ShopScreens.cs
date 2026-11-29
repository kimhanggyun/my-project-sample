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
            InfoButton.Add(root, ctx.T("ui.shop.note"));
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
                CosmeticSection(app, list, pay);
                ExchangeSection(app, list, pay);
                if (list.childCount == before) Ui.EmptyNote(list, ctx.T("ui.shop.empty"));
            }
        }

        public const string Gold = "gold", Gem = "gem", Cash = "cash";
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
        /// 칸 = 입은 모습 그림 · 이름 · [재화 아이콘 값] (꾸미기 화면과 같은 칸, 2026-11-29 사용자: 사는 갑옷 모양이 보여야), 셋씩 한 줄.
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

        private const float CellHeight = 340f; // 그림 220 + 이름 34 + 버튼 56 + 여백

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
            Ui.Size(LookCells.Picture(ctx, cell, LineOf(d), horse ? null : id, horse ? id : null), 220, flexibleWidth: 1);
            Ui.Size(Ui.Label(cell, ctx.T(d.NameKey), 22, TextAnchor.MiddleCenter), 34);
            if (CosmeticService.Owns(ctx.State, id))
            {
                var owned = Ui.SecondaryButton(cell, ctx.T("ui.shop.owned"), () => { }, 56, 22);
                Ui.SetEnabled(owned, false);
                return;
            }
            bool gold = d.PriceGold != null;
            string res = gold ? ResourceIds.Gold : ResourceIds.Gem;
            long price = gold ? d.PriceGold.Value : d.PriceGem.Value;
            LookCells.PriceButton(ctx, cell, res, price, () =>
            {
                if (ctx.Resource(res) < price) { Toast.Show(ctx.T(gold ? "ui.cos.notEnough.gold" : "ui.cos.notEnough.gem"), true); return; }
                bool ok = ctx.Do(PlayerActionRunner.BuyCosmetic(id));
                Toast.Show(ok ? ctx.T("ui.shop.cosmeticBought", ctx.T(d.NameKey)) : ctx.T("ui.cmd.rejected"), !ok);
                app.ShowMain(TabId);
            });
        }

        /// <summary>
        /// [바꾸기] 묶음 (R-112): 그 탭의 수단을 내는 비율만 (엽전구매 탭 = 엽전 ↔ 곡식, 금괴 탭 = 금괴 → 엽전 · 곡식). 비율마다 한 줄 = 열 묶음
        /// (2026-11-16 사용자: "금괴 10 → 엽전 1,000" 하나만): [낼 아이콘 값] → [받을 아이콘 값](손실 뒤) · [바꾸기], 아래 작은 글 = 손실 · 오늘 남은 한도. 시각은 서버 시각.
        /// </summary>
        private static void ExchangeSection(GameApp app, RectTransform list, string pay)
        {
            var ctx = app.Context;
            var econ = new DailyEconomy(ctx.Defs);
            var rates = new List<ExchangeRate>();
            foreach (var r in econ.Rates) if (pay == ResourceIds.Gem ? r.From == ResourceIds.Gem : r.From != ResourceIds.Gem) rates.Add(r);
            if (rates.Count == 0) return;
            Ui.SectionHeader(list, ctx.T("ui.shop.exchange"));
            long now = ctx.Clock.UtcNow.ToUnixTimeSeconds();
            foreach (var rate in rates)
            {
                var card = Ui.Strip(Ui.Card(list, rate.Key, 16, 4));
                long left = econ.LeftToday(ctx.State, rate, now);
                long amount = rate.Give * 10, get = DailyEconomy.Output(rate, amount);
                string from = rate.From, to = rate.To;
                var row = Ui.Row(card, "Row", 80, 12);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                Icons.Value(ctx, row, from, Ui.Compact(amount), 44, 30);
                Ui.Size(Ui.Label(row, "→", 30, TextAnchor.MiddleCenter, Palette.TextDim), 80, 50).flexibleWidth = 0;
                Icons.Value(ctx, row, to, Ui.Compact(get), 44, 30);
                Ui.Size(Ui.Rect(row, "Gap"), 10, flexibleWidth: 1);
                var b = Ui.Button(row, ctx.T("ui.shop.exchange"), () =>
                {
                    bool ok = ctx.Do(PlayerActionRunner.Exchange(from, to, amount, ctx.Clock.UtcNow.ToUnixTimeSeconds()));
                    Toast.Show(ok ? ctx.T("ui.shop.exchanged") : ctx.T("ui.shop.exchangeFailed"), !ok);
                    app.ShowMain(TabId);
                }, 72, Palette.ButtonActive, 24);
                b.GetComponentInChildren<Text>().color = Ui.OnAccent;
                Ui.Size(b, width: 200).flexibleWidth = 0;
                if (!(get > 0 && amount <= left && ctx.Resource(from) >= amount)) Ui.SetEnabled(b, false); // 끌 때만 (켤 때는 주요 색 그대로)
                string info = ((rate.LossPct > 0 ? ctx.T("ui.shop.exchangeLoss", rate.LossPct) : "")
                    + (left == long.MaxValue ? "" : "  " + ctx.T("ui.shop.exchangeLeft", Ui.Compact(left)))).Trim();
                if (info.Length > 0) Ui.Label(card, info, 20, TextAnchor.MiddleLeft, Palette.TextDim);
            }
        }

        private static void Buy(GameApp app, string productId)
        {
            var ctx = app.Context;
            ctx.Store.Purchase(productId, outcome =>
            {
                // 실제 스토어는 영수증을 돌려준다 (백엔드를 정한 뒤 IStoreService에 더함). 지금은 개발용 가짜 영수증.
                if (outcome == PurchaseOutcome.Succeeded)
                    ctx.Do(PlayerActionRunner.Purchase(productId, ReceiptCheck.FakePrefix + productId + ":" + ctx.NewSeed()));
                app.ShowMain(TabId);
            });
        }
    }
}
