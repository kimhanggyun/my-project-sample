using System.Collections.Generic;
using Game.Flow;
using Game.Economy;
using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 꾸미기 (cosmetics.md 6장, 치장 1단계): 병종 하나의 갑옷 한 벌 · 말 색을 고르고 산다 (R-198: 병종마다 따로 — 보병을 바꿔도 방패병은 그대로).
    /// 위 = 큰 미리보기 (누른 칸을 입혀 본 모습, 전투 병사 인형을 찍은 그림), 아래 = 갑옷 칸 줄 · 말 칸 줄(기병).
    /// 칸 = 기본 · 가진 것([입기]) · 안 가진 것([엽전 n] 사면 바로 입음). 겉모습만 (전투 능력 같음).
    /// </summary>
    public sealed class CosmeticScreen : GameScreen
    {
        /// <summary>꾸미는 병종. _line = 그 병종의 계열 (입을 수 있는 치장 · 말 탄 계열인지).</summary>
        private readonly string _troop;
        private string _line;
        private readonly string _previewArmor, _previewHorse;
        private readonly bool _hasPreview;
        /// <summary>목록 스크롤 위치 (입기 · 사기 뒤 다시 그려도 그 자리, 2026-11-27 사용자 "누르면 첫 번째로 올라감"). 새로 열면 맨 위.</summary>
        private static float _scrollY = 1f;
        private static bool _keepScroll;
        // 입어 보기는 화면을 다시 만들지 않고 그 자리에서 바꾼다 (미리보기 그림 · 글 · 고른 칸 표시)
        private string _tryArmor, _tryHorse, _wornArmor, _wornHorse;
        private Image _bigPicture;
        private Text _lookingText;
        private readonly List<(string kind, string id, Image bg)> _cells = new List<(string, string, Image)>();

        /// <param name="notice">결과 알림 → 공통 토스트 (2026-11-20: 위 글줄 대신).</param>
        public CosmeticScreen(string troop, string notice = null, bool bad = false) { _troop = troop; _line = troop; if (notice != null) Toast.Show(notice, bad); }

        private CosmeticScreen(string troop, string notice, string previewArmor, string previewHorse)
        {
            _troop = troop; _line = troop; if (notice != null) Toast.Show(notice); _previewArmor = previewArmor; _previewHorse = previewHorse; _hasPreview = true;
        }

        public override void Build()
        {
            var svc = Ctx.Cosmetics;
            _line = CosmeticService.LineOf(Ctx.Defs, _troop) ?? _troop;
            string wornArmor = CosmeticService.Worn(Ctx.Defs, Ctx.State, _troop, CosmeticKinds.Armor);
            string wornHorse = CosmeticService.Worn(Ctx.Defs, Ctx.State, _troop, CosmeticKinds.Horse);
            string showArmor = _hasPreview ? _previewArmor : wornArmor, showHorse = _hasPreview ? _previewHorse : wornHorse;
            bool mounted = ContainsLine(CosmeticService.MountedLines, _line);

            _wornArmor = wornArmor; _wornHorse = wornHorse; _tryArmor = showArmor; _tryHorse = showHorse;
            _cells.Clear();
            // 위 = 공통 자원 바 (엽전 글자 대신, 2026-11-27 사용자), 아래 = 제목 · 고정 미리보기 · 스크롤 목록
            Ui.Column(Root, 0, 0);
            MainScreen.TopBar(App, Root);
            var page = Ui.Rect(Root, "Page");
            Ui.Size(page, flexibleHeight: 1);
            var (header, body, _, right) = Ui.TitledPage(page, T("ui.cos.title", FormationTabView.TroopName(Ctx, _troop)), () => App.ShowMain("troop"));

            // 큰 미리보기: 머리(고정)에 — 아래 목록을 내려도 올라가지 않음 (2026-11-27 사용자)
            var stage = Ui.Card(header, "Preview", 10, 4);
            var picRow = Ui.Row(stage, "Pic", 340, 0);
            picRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            var big = LookCells.Picture(Ctx, picRow, _line, showArmor, showHorse, _troop);
            Ui.Size(big, 340, 340).flexibleWidth = 0;
            var bigImage = big.transform.Find("Image"); // Unity 객체는 == null
            _bigPicture = bigImage == null ? null : bigImage.GetComponent<Image>();
            _lookingText = Ui.Label(stage, "", 22, TextAnchor.MiddleCenter, Palette.TextDim);
            UpdateLooking();

            // 가진 세트 목록 · 더 얻기 (2026-11-25 사용자 "산 세트는 갖고 있어 언제든 입고, 여러 개면 목록")
            Grid(body, svc, CosmeticKinds.Armor, T("ui.cos.ownedArmor", svc.OwnedFor(Ctx.State, _line, CosmeticKinds.Armor).Count + 1), true, wornArmor, showArmor, showHorse);
            if (mounted) Grid(body, svc, CosmeticKinds.Horse, T("ui.cos.ownedHorse", svc.OwnedFor(Ctx.State, _line, CosmeticKinds.Horse).Count + 1), true, wornHorse, showArmor, showHorse);
            Grid(body, svc, CosmeticKinds.Armor, T("ui.cos.moreArmor"), false, wornArmor, showArmor, showHorse);
            if (mounted) Grid(body, svc, CosmeticKinds.Horse, T("ui.cos.moreHorse"), false, wornHorse, showArmor, showHorse);

            // 스크롤 위치: 입기 · 사기 뒤에는 그 자리, 새로 열면 맨 위
            var scroll = body.GetComponentInParent<ScrollRect>();
            if (scroll != null)
            {
                if (!_keepScroll) _scrollY = 1f;
                _keepScroll = false;
                LayoutRebuilder.ForceRebuildLayoutImmediate(body);
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition = _scrollY;
                scroll.onValueChanged.AddListener(v => _scrollY = v.y);
            }
        }

        /// <summary>미리보기 아래 글: 지금 모습 · 입어 보는 중 + 입은 세트 이름.</summary>
        private void UpdateLooking()
        {
            if (_lookingText == null) return;
            var svc = Ctx.Cosmetics;
            string looking = (_tryArmor == _wornArmor && _tryHorse == _wornHorse) ? T("ui.cos.now") : T("ui.cos.trying");
            _lookingText.text = looking + "\n" + T("ui.cos.wearing", _wornArmor == null ? T("ui.cos.default") : T(svc.Find(_wornArmor)?.NameKey ?? "ui.cos.default"));
            Ui.Size(_lookingText, 64);
        }

        /// <summary>캡처 투어: 목록을 내린 뒤 n번째 갑옷 칸 입어 보기 (스크롤 · 미리보기 고정 확인).</summary>
        internal void ScrollAndTryForTour(float scrollY, int index)
        {
            var sr = Root.GetComponentsInChildren<ScrollRect>();
            foreach (var s in sr) if (s.vertical) s.verticalNormalizedPosition = scrollY;
            int n = 0;
            foreach (var (k, id, _) in _cells) if (k == CosmeticKinds.Armor && n++ == index) { Try(k, id); return; }
        }

        /// <summary>입어 보기: 화면을 다시 만들지 않고 미리보기 · 고른 칸 표시만 바꾼다 (스크롤 그대로).</summary>
        private void Try(string kind, string id)
        {
            if (kind == CosmeticKinds.Armor) _tryArmor = id; else _tryHorse = id;
            if (_bigPicture != null)
                _bigPicture.sprite = TroopPictureRenderer.ForTroop(Ctx, _troop, _line, _tryArmor, _tryHorse) ?? Resources.Load<Sprite>("Ui/troops/" + _line);
            foreach (var (k, cid, bg) in _cells)
                if (bg != null && k == kind) bg.color = cid == id ? Palette.CellOn : Palette.Card;
            UpdateLooking();
        }

        /// <summary>입어 보기 상태로 열기 (캡처 · 상점에서 "입어 보기").</summary>
        public static CosmeticScreen Trying(string line, string armor, string horse) => new CosmeticScreen(line, null, armor, horse);

        public override bool OnBack()
        {
            App.ShowMain("troop");
            return true;
        }

        private static bool ContainsLine(System.Collections.Generic.IReadOnlyList<string> list, string x)
        {
            foreach (var v in list) if (v == x) return true;
            return false;
        }

        /// <summary>
        /// 세트 칸 격자 (셋씩 한 줄, 2026-12-01 사용자): owned = 보유 세트 (기본 + 가진 것) — 누르면 입음, 입은 칸은 초록 테두리 + 그림 위 "입음".
        /// 아니면 구매 가능 세트 — 누르면 입어 보기, 그림 오른쪽 아래 가격 꼬리표(재화 아이콘)를 누르면 사고 입기. 칸 아래 버튼 줄은 없음.
        /// </summary>
        private void Grid(RectTransform body, CosmeticService svc, string kind, string title, bool owned, string worn, string showArmor, string showHorse)
        {
            var list = owned ? svc.OwnedFor(Ctx.State, _line, kind) : svc.NotOwnedFor(Ctx.State, _line, kind);
            if (!owned && list.Count == 0) return;
            var card = Ui.Card(body, "Section_" + kind + (owned ? "_owned" : "_more"), 16, 8);
            Ui.Label(card, title, 30).fontStyle = FontStyle.Bold;
            RectTransform row = null;
            int n = 0;
            void Next() { if (n++ % 3 == 0) row = Ui.Row(card, "Cells", CellHeight, 12); }
            if (owned) { Next(); Cell(row, svc, kind, null, worn, showArmor, showHorse); }
            foreach (var d in list) { Next(); Cell(row, svc, kind, d, worn, showArmor, showHorse); }
            for (int i = n % 3; i > 0 && i < 3; i++) Ui.Size(Ui.Rect(row, "Empty"), CellHeight, flexibleWidth: 1);
        }

        private const float CellHeight = 290f;

        private void Cell(RectTransform row, CosmeticService svc, string kind, CosmeticDef d, string worn, string showArmor, string showHorse)
        {
            string id = d?.Id;
            bool isWorn = worn == id;
            bool owned = id == null || CosmeticService.Owns(Ctx.State, id);
            bool shown = (kind == CosmeticKinds.Armor ? showArmor : showHorse) == id;
            var cell = Ui.Rect(row, "Cell_" + (id ?? "default"));
            Ui.Size(cell, CellHeight, flexibleWidth: 1);
            var bg = Ui.Background(cell, shown ? Palette.CellOn : Palette.Card);
            bg.sprite = UiShapes.Rounded(14);
            bg.type = Image.Type.Sliced;
            UiKit.DressCard(cell, bg, "card.item.standard", null); // 카드 체계: 아이템 · 보통 (ui-kit.md 4.4)
            Ui.Column(cell, 4, 8);
            // 칸 그림: 그 갑옷(또는 말)을 입힌 모습
            string a = kind == CosmeticKinds.Armor ? id : showArmor, h = kind == CosmeticKinds.Horse ? id : showHorse;
            var pic = LookCells.Picture(Ctx, cell, _line, a, h, _troop).rectTransform;
            Ui.Size(pic, 220, flexibleWidth: 1); // 칸 너비를 채움 (그림은 비율 유지 · 가운데)
            var nm = Ui.Label(cell, d == null ? T("ui.cos.default") : T(d.NameKey), 24, TextAnchor.MiddleCenter);
            nm.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(nm, 40);
            _cells.Add((kind, id, bg));
            var tap = cell.gameObject.AddComponent<Button>();
            tap.targetGraphic = bg;
            string tryKind = kind, tryId = id;
            // 보유 = 누르면 입음, 아니면 입어 보기
            tap.onClick.AddListener(() => { Sfx.Play("click", 0.5f); if (owned && !isWorn) Wear(tryKind, tryId); else Try(tryKind, tryId); });

            if (isWorn)
            {
                // 입은 세트: 초록 테두리 + 그림 오른쪽 위 "입음"
                var ring = Ui.Fill(Ui.Rect(cell, "WornRing"));
                var ri = ring.gameObject.AddComponent<Image>();
                ri.sprite = UiKit.Ring(14, 5); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
                ri.color = new Color(0.20f, 0.42f, 0.25f);
                IgnoreLayout(ring);
                // 입음 = 초록 동그라미 ✓ (2026-12-01 사용자: 글자 대신)
                var check = Ui.Rect(pic, "Worn");
                IgnoreLayout(check);
                check.anchorMin = check.anchorMax = check.pivot = new Vector2(1f, 1f);
                check.anchoredPosition = new Vector2(-8f, -8f);
                check.sizeDelta = new Vector2(52f, 52f);
                var ci = Ui.Background(check, new Color(0.20f, 0.42f, 0.25f)); ci.sprite = UiShapes.Circle; ci.raycastTarget = false;
                var ct = Ui.Label(check, "✓", 34, TextAnchor.MiddleCenter, Ui.OnAccent);
                ct.fontStyle = FontStyle.Bold;
                Ui.Fill(ct.rectTransform);
            }
            else if (!owned)
            {
                // 가격 꼬리표 (재화 아이콘 · 값) — 꼬리표만 누르면 사고 입기
                if ((d.PriceGold != null || d.PriceGem != null) && !svc.OnSale(d)) Tag(pic, T("ui.cos.notForSale"), Palette.TextDim, new Vector2(1f, 0f), null); // 표출을 끈 판매 치장 (R-123)
                else if (d.PriceGold != null) PriceTag(pic, ResourceIds.Gold, d.PriceGold.Value, () => BuyAndWear(svc, kind, d));
                else if (d.PriceGem != null) PriceTag(pic, ResourceIds.Gem, d.PriceGem.Value, () => BuyAndWear(svc, kind, d));
                else Tag(pic, Tier(d), Palette.TextDim, new Vector2(1f, 0f), null); // 결제 · 플레이 보상
            }
        }

        private static void IgnoreLayout(RectTransform rt)
        {
            var le = rt.GetComponent<LayoutElement>(); if (le == null) le = rt.gameObject.AddComponent<LayoutElement>();
            le.ignoreLayout = true;
        }

        /// <summary>그림 모서리 꼬리표 (corner: (1,1) 오른쪽 위 · (1,0) 오른쪽 아래).</summary>
        private static RectTransform Tag(RectTransform pic, string text, Color color, Vector2 corner, System.Action onClick)
        {
            var tag = Ui.Rect(pic, "Tag");
            IgnoreLayout(tag);
            tag.anchorMin = tag.anchorMax = tag.pivot = corner;
            tag.anchoredPosition = new Vector2(-8f, corner.y > 0.5f ? -8f : 8f);
            var bg = Ui.Background(tag, color);
            bg.sprite = UiShapes.Rounded(10); bg.type = Image.Type.Sliced;
            var t = Ui.Label(tag, text, 22, TextAnchor.MiddleCenter, Ui.OnAccent);
            t.fontStyle = FontStyle.Bold;
            Ui.Fill(t.rectTransform);
            tag.sizeDelta = new Vector2(t.preferredWidth + 26f, 40f);
            if (onClick != null) { var b = tag.gameObject.AddComponent<Button>(); b.targetGraphic = bg; b.onClick.AddListener(() => onClick()); }
            else bg.raycastTarget = false;
            return tag;
        }

        /// <summary>가격 꼬리표: 그림 오른쪽 아래, 어두운 바탕 + 재화 아이콘 + 값. 누르면 사기.</summary>
        private void PriceTag(RectTransform pic, string resource, long price, System.Action buy)
        {
            var tag = Ui.Rect(pic, "Price");
            IgnoreLayout(tag);
            tag.anchorMin = tag.anchorMax = tag.pivot = new Vector2(1f, 0f);
            tag.anchoredPosition = new Vector2(-8f, 8f);
            var bg = Ui.Background(tag, new Color(0.16f, 0.13f, 0.10f, 0.88f));
            bg.sprite = UiShapes.Rounded(10); bg.type = Image.Type.Sliced;
            var h = tag.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(10, 14, 4, 4); h.spacing = 6; h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            var fit = tag.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize; fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Icons.Make(Ctx, tag, resource, 32);
            var t = Ui.Label(tag, price.ToString("N0"), 24, TextAnchor.MiddleLeft, Ui.OnAccent);
            t.fontStyle = FontStyle.Bold;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(t, 36, t.preferredWidth + 2);
            var b = tag.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); buy(); });
        }

        /// <summary>얻는 길 (기본 · 엽전 · 금괴 · 결제 · 플레이 보상).</summary>
        private string Tier(CosmeticDef d)
        {
            if (d == null) return T("ui.looks.tier.default");
            if (d.PriceKRW != null) return T("ui.looks.tier.cash");
            if (d.PriceGem != null) return T("ui.looks.tier.gem");
            if (d.PriceGold != null) return T("ui.looks.tier.gold");
            return T("ui.looks.tier.play");
        }

        private void Wear(string kind, string id)
        {
            bool ok = Ctx.Do(PlayerActionRunner.EquipCosmetic(_troop, kind, id));
            _keepScroll = true;
            App.Show(new CosmeticScreen(_troop, ok ? T("ui.cos.wore") : T("ui.cmd.rejected"), !ok));
        }

        private void BuyAndWear(CosmeticService svc, string kind, CosmeticDef d)
        {
            var w = new Wallet(Ctx.State.Wallet);
            // 모자라면 알림만 (화면을 다시 그리지 않음 — 스크롤 · 입어 보기 그대로)
            if (d.PriceGold != null && w.Get(ResourceIds.Gold) < d.PriceGold.Value) { Toast.Show(T("ui.cos.notEnough.gold"), true); return; }
            if (d.PriceGem != null && w.Get(ResourceIds.Gem) < d.PriceGem.Value) { Toast.Show(T("ui.cos.notEnough.gem"), true); return; }
            var box = Ui.Confirm(Root, T(d.NameKey), T("ui.cos.buyConfirm2"), T("ui.cos.buy"), () =>
            {
                bool ok = Ctx.Do(PlayerActionRunner.BuyCosmetic(d.Id)) && Ctx.Do(PlayerActionRunner.EquipCosmetic(_troop, kind, d.Id));
                _keepScroll = true;
                App.Show(new CosmeticScreen(_troop, ok ? T("ui.cos.boughtWore") : T("ui.cmd.rejected"), !ok));
            }, (T("ui.common.cancel"), () => { }));
            // 값은 재화 아이콘 줄로 (2026-12-01 사용자) — 본문 바로 아래
            var price = Ui.Row(box, "Price", 60, 8);
            price.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            price.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            Icons.Value(Ctx, price, d.PriceGold != null ? ResourceIds.Gold : ResourceIds.Gem, (d.PriceGold ?? d.PriceGem.Value).ToString("N0"), 44, 34);
            price.SetSiblingIndex(System.Math.Max(0, box.childCount - 2));
        }
    }

    /// <summary>치장 칸 공용 그림 · 가격 버튼 (꾸미기 화면 · 상점이 같이 씀, 2026-11-29 사용자: 상점에서도 갑옷 모양이 보이게 · 재화는 아이콘).</summary>
    public static class LookCells
    {
        /// <summary>그 모습의 병종 그림 (못 찍으면 미리 그린 PNG).</summary>
        /// <param name="troop">그 병종 모양으로 (방패병 = 긴 방패 …). null = 계열의 첫 병종 모양.</param>
        public static Image Picture(GameContext ctx, Transform parent, string line, string armor, string horse, string troop = null)
        {
            var box = Ui.Rect(parent, "Picture");
            var bg = Ui.Background(box, Palette.PictureBack);
            UiKit.PictureWell(bg); // 움푹 들어간 그림 칸 (card.picture)
            bg.sprite = UiShapes.Rounded(14);
            bg.type = Image.Type.Sliced;
            var img = Ui.Background(Ui.Rect(box, "Image"), Color.white);
            Ui.Fill(img.rectTransform);
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.sprite = TroopPictureRenderer.ForTroop(ctx, troop ?? line, line, armor, horse) ?? Resources.Load<Sprite>("Ui/troops/" + line);
            return bg;
        }

        /// <summary>사기 버튼: 재화 아이콘 + 값 (엽전 · 금괴 글자 대신, 2026-11-27 사용자).</summary>
        public static Button PriceButton(GameContext ctx, Transform cell, string resource, long price, System.Action buy, float height = 56)
        {
            var b = Ui.Button(cell, price.ToString("N0"), buy, height, Palette.ButtonActive, 24);
            var label = b.GetComponentInChildren<Text>();
            label.color = Ui.OnAccent;
            label.rectTransform.offsetMin = new Vector2(44f, label.rectTransform.offsetMin.y);
            var ic = Icons.Make(ctx, b.transform, resource, 36);
            ic.gameObject.GetComponent<LayoutElement>().ignoreLayout = true;
            ic.anchorMin = ic.anchorMax = new Vector2(0.5f, 0.5f);
            ic.pivot = new Vector2(0.5f, 0.5f);
            ic.sizeDelta = new Vector2(36, 36);
            ic.anchoredPosition = new Vector2(-12f - price.ToString("N0").Length * 7f, 0f);
            return b;
        }
    }
}
