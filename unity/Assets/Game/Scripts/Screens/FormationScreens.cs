using System.Collections.Generic;
using Game.Campaign.Roster;
using Game.Data.Defs;
using Game.Economy;
using Game.Flow;
using Game.Online;
using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 부대 편성 탭 (시안 07, army-v2.md 4장): 고정 머리(상황 탭 · [복사 ▾] · [군단 편성 ›] · 계급 띠 · 보유 병력 미니 카드 줄) · 접는 군단 카드(장수·진형·진형 미리보기·병종 칸) ·
    /// 고정 아래([자동 편성] [되돌리기] [저장]). 편집은 사본(<see cref="FormationEditor"/>)에 하고, 검사(R-5)를 통과해야 저장된다. [군단 편성]은 같은 탭 안의 포진판 페이지.
    /// </summary>
    public sealed class FormationTabView : ITabView, ILeaveGuard
    {
        internal const long Step = 100;
        /// <summary>접은 군단 번호 (기본은 모두 펼침).</summary>
        private static readonly HashSet<int> Collapsed = new HashSet<int>();
        /// <summary>군단 편성(포진판) 페이지를 보고 있나.</summary>
        internal static bool BoardOpen;

        /// <summary>고른 군단 (판에서 누른 칸, 앱이 켜져 있는 동안). 없으면 총대장 · 첫 군단.</summary>
        private static int _sel = -1;
        /// <summary>다시 그린 뒤 고른 군단 판을 다시 연다 (판 안에서 값을 바꿀 때).</summary>
        private static bool _openSheet;
        /// <summary>캡처 투어: 다음 그리기에 고른 군단 판을 연다.</summary>
        internal static bool OpenSheet { set => _openSheet = value; }
        /// <summary>캡처 투어: 고른 군단 (-1 = 총대장 · 첫 군단).</summary>
        internal static int Selected { set => _sel = value; }
        /// <summary>고른 빈 칸 (2026-12-06 사용자 "빈 칸을 누르면 선택 표시, 누굴 넣을지 내가 고름"): 위 부대 줄에서 장수를 누르면 이 칸에 놓음. null = 없음.</summary>
        private static (int row, int col)? _spot;
        /// <summary>다음 그리기에 고른 빈 칸의 장수 고르기 판을 연다.</summary>
        private static bool _openPicker;

        /// <summary>출진 편성 모드 (2026-12-06 사용자): 공격 준비 화면이 이 군단 판을 빌려 쓸 때의 편집 사본 · 다시 그리기. null = 군단 탭.</summary>
        private sealed class Host { public FormationEditor Editor; public System.Action Redraw; public HireDraft Hires; }
        /// <summary>이번 공격에 데려갈 용병 (R-211, 출진 편성에서만). 없으면 null.</summary>
        private static HireDraft Hires => _host?.Hires != null && !_host.Hires.IsEmpty ? _host.Hires : null;
        /// <summary>용병 표시 색 (금빛).</summary>
        internal static readonly Color MercGold = new Color(0.72f, 0.53f, 0.16f);
        private static Host _host;
        /// <summary>계정이 바뀜: 앞 계정의 고른 군단 · 빌려 쓰던 편집 사본을 잊는다 (2026-12-06 검토 7-24).</summary>
        internal static void ForgetAccount() { _host = null; _sel = -1; _spot = null; _openSheet = false; _openPicker = false; Collapsed.Clear(); }
        /// <summary>지금 판의 편집 사본 (출진 편성이면 그 사본, 아니면 군단 탭 편집).</summary>
        private static FormationEditor Ed(GameContext ctx) => _host?.Editor ?? ctx.Formation;
        /// <summary>판 다시 그리기 (출진 편성이면 그 화면, 아니면 군단 탭).</summary>
        private static void Show(GameApp app) { if (_host != null) _host.Redraw(); else app.ShowMain("formation"); }

        /// <summary>
        /// 군단 (2026-11-30 사용자 · R-175): 위 = 제목 [자동 편성] · 군단 탭 [1군단][2군단]…[+ 추가] · 전용 지형 (없음 · 야전 · 성새전 · 수상전),
        /// 판 위 = 부대 줄 (장수 부대 미니 카드: 판에 있으면 흐리게 · 깃발 파견 중 띠, 누르면 빈 칸에 놓음 · 판에 있으면 그 군단 판).
        /// (예전: 편성 2026-11-28 R-159 · 편성 새 방식 2단계): 위 = 제목 · 상황 · 계급 · 보유 병력 줄, 가운데 = 3 × 3 판 (앞 · 가운데 · 뒤 × 왼 · 가운데 · 오른),
        /// 칸마다 군단 카드 (장수 · 병종 그림 · 인원 · 진형 아이콘 · ★), 아래 = 고른 군단 (장수 · 병종 · 인원 · 진형 · ★ · 자동 · 빼기).
        /// 빈 칸을 누르면 그 칸 고른 표시 + 장수 고르기 판 (계급 군단 수까지), 군단을 끌어 다른 칸으로 옮기고 판 밖으로 끌면 뺀다. 보유 병력 카드를 누르면 고른 군단의 병종으로.
        /// </summary>
        public void Build(GameApp app, RectTransform root)
        {
            UiStyle.Page = "formation";
            _host = null;
            var ctx = app.Context;
            if (!ctx.State.HasArmy(ctx.FormationSituation)) ctx.SelectFormationSituation(null); // 지운 군단 · 예전 상황별 키
            var ed = ctx.Formation;
            ed.RefreshFromUnits(); // [부대]에서 바꾼 것 (R-174)
            var rank = Army.Rank(ctx.Defs, ctx.State);
            var (header, body, footer) = Ui.PageLayout(root);
            ScrollMemory.Keep(body, "formation." + (ed.Situation ?? ""));
            var onFlags = TerritoryTabView.OnFlags(ctx);

            // ---- 고정 머리: 제목 [자동 편성] · 군단 탭 [1군단][2군단]…[+ 추가] · 전용 지형 (R-175) ----
            var top = Ui.HeaderRow(header, ctx.T("ui.seg.formation"), ctx.T("ui.army.unitsOf", ed.Draft.Count, rank.Corps));
            Ui.SmallInfo(top, a => Ui.TextTip(root, a, ctx.T("ui.army.help")), 44).transform.SetSiblingIndex(1); // 안내 글은 제목 옆 ⓘ (2027-01-02 사용자)
            // 전용 지형 = 드롭다운 (2026-12-01 사용자: 탭 줄 대신 군단 쪽에 표기 · 고르기) — [전용: 성새전 ▾]
            string terrain = ctx.State.TerrainOf(ed.Situation);
            // [전용 ▾] [자동 편성]은 그 군단 것이라 판 머리줄 오른쪽에 (2026-12-01 사용자) — 판을 만든 뒤 옮긴다
            var boardButtons = Ui.Rect(header, "BoardButtons");
            boardButtons.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var bbh = boardButtons.gameObject.AddComponent<HorizontalLayoutGroup>();
            bbh.spacing = 10; bbh.childAlignment = TextAnchor.MiddleRight; bbh.childControlWidth = bbh.childControlHeight = true; bbh.childForceExpandWidth = bbh.childForceExpandHeight = false;
            var tb = Ui.SecondaryButton(boardButtons, ctx.T("ui.army.terrainPick", terrain == null ? ctx.T("ui.army.terrainNoneShort") : ctx.T("situation." + terrain)) + " ▾", null, 70, 26);
            Ui.Size(tb, 46, 230).flexibleWidth = 0;
            var tbRt = (RectTransform)tb.transform;
            tb.onClick.AddListener(() =>
            {
                if (!ed.HasPreset) { Toast.Show(ctx.T("ui.army.saveFirst"), bad: true); return; }
                string armyName = ctx.T("ui.army.no", Game.Campaign.CampaignState.ArmyNumber(ed.Situation));
                var items = new List<(string, string, bool, System.Action)>();
                var choices = new List<string> { null };
                choices.AddRange(ctx.Defs.Campaign.FormationSituations);
                foreach (var t in choices)
                {
                    string id = t;
                    items.Add((id == null ? ctx.T("ui.army.terrainNone") : ctx.T("ui.army.only", ctx.T("situation." + id)), id == terrain ? "✓" : null, true, () =>
                    {
                        if (ctx.Do(PlayerActionRunner.SetArmyTerrain(ed.Situation, id)))
                            Toast.Show(id == null ? ctx.T("ui.army.terrainCleared", armyName) : ctx.T("ui.army.terrainSet", armyName, ctx.T("situation." + id)));
                        app.ShowMain("formation");
                    }));
                }
                if (ed.Situation != null) // 2군단부터 지울 수 있음
                    items.Add((ctx.T("ui.army.remove", armyName), null, true, () =>
                        Ui.ConfirmDanger(root, ctx.T("ui.army.removeTitle", armyName), ctx.T("ui.army.removeBody"), ctx.T("ui.army.removeGo"), () =>
                        {
                            if (ctx.Do(PlayerActionRunner.RemovePreset(ed.Situation))) { ctx.SelectFormationSituation(null); Toast.Show(ctx.T("ui.army.removed", armyName)); }
                            app.ShowMain("formation");
                        }, (ctx.T("ui.common.cancel"), () => { }))));
                Ui.PickMenu(root, tbRt, 360, items.ToArray());
            });
            Ui.Size(Ui.SecondaryButton(boardButtons, ctx.T("ui.formation.autoAll"), () => { ed.AutoFill(); _sel = -1; _spot = null; app.ShowMain("formation"); }, 46, 24), 46, 160).flexibleWidth = 0;
            // 군단 탭 = 가로로 늘어나며 스크롤되는 알약 줄 (2026-12-01 사용자: 세그먼트처럼 나눠 쓰면 20군단이면 글자가 안 보임) · 끝에 [+ 추가]
            var keys = ctx.State.ArmyKeys();
            var armyRow = Ui.HScrollRow(header, "Armies", 84, 10, 4);
            foreach (var k in keys)
            {
                string key = k;
                string kt = ctx.State.TerrainOf(k); // 전용 지형 표기: "2군단 · 성새전"
                string label = ctx.T("ui.army.no", Game.Campaign.CampaignState.ArmyNumber(k)) + (kt != null ? " · " + ctx.T("situation." + kt) : "");
                ArmyPill(armyRow, label, key == ed.Situation, () => Leave(app, () => { ctx.SelectFormationSituation(key); _sel = -1; _spot = null; app.ShowMain("formation"); }));
            }
            ArmyPill(armyRow, ctx.T("ui.army.add"), false, () => AddArmy(app, keys), dashed: true);

            var errors = Board(app, root, body, boardButtons);

            // ---- 고정 아래 ----
            var revert = Ui.SecondaryButton(footer, ctx.T("ui.formation.revert"), () => { ctx.DiscardFormationDraft(); _sel = -1; _spot = null; app.ShowMain("formation"); }, 92, 28);
            Ui.SetEnabled(revert, ed.Changed() && ed.HasPreset);
            var save = Ui.PrimaryButton(footer, ctx.T("ui.formation.save"), () => Save(app), 92, 32);
            Ui.SetPrimaryEnabled(save, errors.Count == 0 && ed.Changed());
            Ui.Size(save, 92, -1, -1, 2);
        }

        /// <summary>
        /// 군단 판 몸통 (부대 줄 · 3×3 판 · 고른 군단 판): 군단 탭과 출진 편성(<see cref="SortieBoard"/>)이 같이 쓴다. boardButtons는 판 머리줄 오른쪽으로 옮긴다. 문제 목록을 돌려줌.
        /// </summary>
        private static List<string> Board(GameApp app, RectTransform root, RectTransform body, RectTransform boardButtons, float cellW = 336f, RectTransform units = null)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            var rank = Army.Rank(ctx.Defs, ctx.State);
            var onFlags = GeneralFilter.OnFlags(ctx);
            if (_sel >= ed.Draft.Count) _sel = -1;
            SeatAll(ed);
            // 용병 (R-211): 사용자가 세운 칸에. 군단 수 한도에 용병도 한 자리
            var merc = MercSeat(ed);
            bool full = Seats(ed) >= rank.Corps;
            if (_spot.HasValue && (full || _spot == merc || ed.Draft.Exists(c => c.BoardRow == _spot.Value.row && c.BoardCol == _spot.Value.col))) _spot = null;
            if (_sel < 0 && ed.Draft.Count > 0) { _sel = ed.Draft.FindIndex(c => c.Commander); if (_sel < 0) _sel = 0; }
            // ---- 부대 줄 (R-175, 2026-11-30 사용자: [부대]의 병력 줄처럼 판 위에 장수 부대들) ----
            UnitRow(app, root, units != null ? units : body, onFlags);

            // ---- 3 × 3 판 ----
            var targets = new DropTargets<(int row, int col)>();
            var cells = Ui.DropGrid(body, 3, 3, cellW, 284, ctx.T("ui.board.front"));
            if (_host != null) cells[0, 0].parent.GetComponent<Image>().color = Color.clear; // 출진 편성: 묶음 상자가 바탕
            if (boardButtons != null)
            {
                // 판 머리줄: 가운데 ▲ (진군 방향, 2027-01-02 사용자 "글자 없이 화살표만"), 오른쪽 [전용 ▾] [자동 편성]
                var board = (RectTransform)cells[0, 0].parent;
                boardButtons.SetParent(board, false);
                boardButtons.anchorMin = boardButtons.anchorMax = boardButtons.pivot = new Vector2(1f, 1f);
                boardButtons.anchoredPosition = new Vector2(-16f, -2f);
                boardButtons.sizeDelta = new Vector2(420f, 46f);
            }
            for (int r = 0; r < 3; r++)
                for (int k = 0; k < 3; k++)
                {
                    int row = r, col = k;
                    targets.Add(cells[r, k], (r, k));
                    if (merc == (r, k)) { MercCell(app, root, cells[r, k], (r, k), targets); continue; }
                    if (ed.Draft.Exists(c => c.BoardRow == r && c.BoardCol == k)) continue;
                    EmptyCell(app, cells[r, k], !full, _spot == (row, col), () =>
                    {
                        if (full) { Toast.Show(ctx.T("ui.board.fullMax", Seats(ed), rank.Corps), bad: true); return; }
                        bool again = _spot == (row, col);
                        _spot = again ? null : (row, col); // 다시 누르면 취소
                        _openPicker = !again; // 고른 칸 표시 + 장수 고르기 판 (2026-12-06 사용자 "장수 고르기도 지금 카드 그대로")
                        Show(app);
                    });
                }
            var errors = ed.Errors();
            int chief = ActingChief(ctx, ed, onFlags);
            System.Action redrawSel = null;
            for (int i = 0; i < ed.Draft.Count; i++)
            {
                var c = ed.Draft[i];
                int cr = Mathf.Clamp(c.BoardRow ?? 0, 0, 2), cc = Mathf.Clamp(c.BoardCol ?? 0, 0, 2);
                var cell = cells[cr, cc];
                bool warn = errors.Exists(e => Game.Foundation.Why.Mentions(e, c.GeneralId));
                int at = i;
                void Draw() { Ui.Clear(cell); CorpsCell(app, root, cell, at, warn, at == chief, targets, onFlags); }
                Draw();
                if (i == _sel) redrawSel = Draw;
            }

            // ---- 고른 군단: 군단 칸을 누르면 아래에서 올라오는 판 (판을 가리지 않게, 2026-11-28 캡처) ----
            if (_openSheet && _sel >= 0 && _sel < ed.Draft.Count) SelectedSheet(app, root, _sel, _sel == chief, onFlags, redrawSel);
            else if (_openPicker && _spot.HasValue) SpotPicker(app, root);
            _openPicker = false;
            _openSheet = false;
            if (errors.Count > 0) Ui.ErrorLine(body, WhyText.Of(ctx, errors[0]) + (errors.Count > 1 ? ctx.T("ui.formation.moreErrors", errors.Count - 1) : ""), 60);
            return errors;
        }

        /// <summary>그 군단이 못 나가는 까닭 (파견 중 R-175 · 부상 · 포로 · 병력 없음 R-190), 나갈 수 있으면 null.</summary>
        private static string OutOf(GameContext ctx, FormationEditor ed, int index, HashSet<string> onFlags, out Color color)
        {
            string gid = ed.Draft[index].GeneralId;
            var g = ctx.State.FindGeneral(gid);
            bool onFlag = onFlags.Contains(gid), hurt = g != null && !GeneralStatus.CanDeploy(g.Status);
            color = onFlag ? Palette.Seal : hurt ? Cards.StatusColor(g.Status) : FlagViews.ChipGray;
            return onFlag ? ctx.T("ui.army.onFlag") : hurt ? ctx.T("ui.generals." + g.Status) : ed.Troops(index) <= 0 ? ctx.T("ui.sortie.noTroops") : null;
        }

        /// <summary>
        /// 실제로 총대장이 될 군단 (2027-01-02 사용자 "못 나가는 부대가 총대장이면 안 된다"): 고른 총대장이 나갈 수 있으면 그 군단, 아니면 나갈 수 있는 첫 군단 (앞줄 왼쪽부터 —
        /// 출진할 때와 같은 차례). 고른 것은 그대로 두므로 돌아오면 다시 그 장수. 아무도 못 나가면 -1.
        /// </summary>
        private static int ActingChief(GameContext ctx, FormationEditor ed, HashSet<string> onFlags)
        {
            int best = -1, bestAt = int.MaxValue;
            for (int i = 0; i < ed.Draft.Count; i++)
            {
                var c = ed.Draft[i];
                int row = c.BoardRow ?? 0, col = c.BoardCol ?? 1;
                if (OutOf(ctx, ed, i, onFlags, out _) != null) continue;
                if (c.Commander) return i;
                if (row * 3 + col < bestAt) { bestAt = row * 3 + col; best = i; }
            }
            return best;
        }

        /// <summary>자리가 없는 군단(예전 편성 · 새 군단)은 기본 자리부터 (앞 가운데 → 가운데 왼 · 오른 → …).</summary>
        internal static void SeatAll(FormationEditor ed)
        {
            var spots = new[] { (0, 1), (1, 0), (1, 2), (0, 0), (0, 2), (2, 1), (1, 1), (2, 0), (2, 2) };
            for (int i = 0; i < ed.Draft.Count; i++)
                if (!ed.Draft[i].BoardRow.HasValue || !ed.Draft[i].BoardCol.HasValue)
                    foreach (var sp in spots)
                        if (!ed.Draft.Exists(c => c.BoardRow == sp.Item1 && c.BoardCol == sp.Item2)) { ed.SetBoard(i, sp.Item1, sp.Item2); break; }
        }

        /// <summary>출진판의 용병 칸 (R-211): 내 군단 칸과 같은 카드 + "용병" 꼬리표. 누르면 진형 고르는 판, 꾹 눌러 끌면 그 칸으로 (내 부대가 있으면 서로 자리 바꿈), − = 판에서만 뺌 (해고는 용병 상자에서).</summary>
        private static void MercCell(GameApp app, RectTransform root, RectTransform cell, (int row, int col) seat, DropTargets<(int row, int col)> targets)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            var hires = Hires;
            var l = hires.Pick.Listing;
            var d = Cards.InfoOf(ctx, HireText.General(ctx, l));
            var card = Ui.Fill(Ui.Rect(cell, "Card"));
            TroopCard.Draw(ctx, root, card, new TroopCardSpec
            {
                FaceId = HireText.Face(l), Name = HireText.Name(ctx, l), Tag = ctx.T("ui.merc.tag"), TagColor = MercGold,
                Edge = MercGold, Stats = new long[] { d.Leadership, d.Might, d.Intellect }, AptitudeId = d.Id,
                TroopType = RetiredTroops.Of(l.TroopType), Now = l.Troops, Full = l.Troops, Formation = hires.FormationOf(ctx.State),
                OnTap = () => MercSheet(app, root, () => { Ui.Clear(cell); MercCell(app, root, cell, seat, targets); }),
                OnRemove = () => { hires.Lift(); _spot = null; Show(app); },
            }, true);
            Drag(app, root, card, "merc", targets, to =>
            {
                int other = ed.Draft.FindIndex(c => c.BoardRow == to.row && c.BoardCol == to.col);
                if (other >= 0) ed.SetBoard(other, seat.row, seat.col);
                hires.MoveTo(to.row, to.col);
            });
        }

        /// <summary>용병 칸을 누르면 뜨는 출진 편성 판 (2027-01-02 사용자): 내 부대와 같은 판에서 진형만 고른다 — 인원은 등록한 그대로, ⇄ · 총대장 관 없음.</summary>
        private static void MercSheet(GameApp app, RectTransform root, System.Action redrawCell)
        {
            var ctx = app.Context;
            var hires = Hires;
            var l = hires.Pick.Listing;
            var merc = HireText.CardOf(ctx, l);
            merc.Formation = hires.FormationOf(ctx.State);
            merc.OnFormation = id =>
            {
                if (!hires.SetFormation(ctx.State, id)) return false;
                redrawCell(); // 판은 연 채로 칸의 진형 그림만
                return true;
            };
            CorpsSheet.Open(ctx, root, new CorpsSheetSpec { Title = ctx.T("ui.sortie.board"), General = HireText.General(ctx, l), Merc = merc });
        }

        /// <summary>판 칸 카드를 꾹 눌러 끌기: 놓인 칸으로 (있던 것과는 자리를 바꿈), 판 밖이면 그대로 돌아옴 (2027-01-02 사용자 — 빼기는 −).</summary>
        private static void Drag(GameApp app, RectTransform root, RectTransform card, string payload, DropTargets<(int row, int col)> targets, System.Action<(int row, int col)> drop)
        {
            var d = card.gameObject.AddComponent<DragItem>();
            d.Payload = payload;
            d.GhostParent = root;
            d.TargetAt = targets.RectAt;
            d.Dropped += (_, screen) =>
            {
                if (!targets.Find(screen, out var to)) return;
                drop(to);
                _spot = null;
                Show(app);
            };
        }

        /// <summary>[자동] (출진 편성의 빠른 편성 줄).</summary>
        internal static void AutoSortie(FormationEditor ed) { ed.AutoFill(); _sel = -1; _spot = null; }

        /// <summary>
        /// 출진 편성 (2026-12-06 사용자 "군단 편성 이부분 활용, 출진 편성으로 이름만"): 공격 준비 화면이 군단 판(라디오 전체 · 출진 가능 · 출진 불가 · 장수 줄 · 3×3 판 · 고른 군단 판)을 그대로 쓴다.
        /// 편집은 출진판 사본(ed)에만 — 저장 · 되돌리기 · 전용 지형 없음, [자동 편성]만 (R-186). 바꾸면 redraw (그 화면 다시 그리기).
        /// </summary>
        /// <param name="units">장수 줄(라디오 · 등급 · 정렬)을 넣을 상자, body = 3×3 판을 넣을 상자.</param>
        internal static void SortieBoard(GameApp app, RectTransform root, RectTransform units, RectTransform body, FormationEditor ed, System.Action redraw, HireDraft hires = null)
        {
            if (_host?.Editor != ed) { _sel = -1; _spot = null; _openSheet = false; _openPicker = false; }
            _host = new Host { Editor = ed, Redraw = redraw, Hires = hires };
            ed.RefreshFromUnits(); // [부대]에서 바꾼 것 (R-174)
            Board(app, root, body, null, 328.6f, units); // [자동]은 그 화면의 빠른 편성 줄에 · 판 폭 = 묶음 안쪽 폭 (1006)
        }

        /// <summary>
        /// [+ 추가] (R-175): 계급의 군단 개수가 남으면 빈 새 군단 (저장해야 생김), 다 찼으면 다음 계급 알림 ("3군단은 교위(Lv.10)가 되면 열립니다").
        /// </summary>
        private void AddArmy(GameApp app, List<string> keys)
        {
            var ctx = app.Context;
            var rank = Army.Rank(ctx.Defs, ctx.State);
            string nextKey = ctx.State.NextArmyKey();
            int next = Game.Campaign.CampaignState.ArmyNumber(nextKey);
            if (keys.Count >= rank.Armies)
            {
                var more = NextRankWith(ctx, r => r.Armies > keys.Count);
                Toast.Show(more == null ? ctx.T("ui.army.max", rank.Armies) : ctx.T("ui.army.locked", ctx.T("ui.army.no", next), ctx.T("rank." + more.Id), more.MinLevel), bad: true);
                return;
            }
            // 만들면 바로 저장 (빈 군단) — 다른 군단에 갔다 와도 남는다 (2026-12-01 사용자: 2군단이 사라지던 것)
            Leave(app, () =>
            {
                if (!ctx.Do(PlayerActionRunner.AddArmy())) { Toast.Show(ctx.T("ui.army.max", rank.Armies), bad: true); return; }
                ctx.SelectFormationSituation(nextKey);
                _sel = -1; _spot = null;
                Toast.Show(ctx.T("ui.army.added", ctx.T("ui.army.no", next)));
                app.ShowMain("formation");
            });
        }

        /// <summary>군단 탭 알약 하나: 고른 것 = 짙은 초록 바탕 · 흰 글자, 나머지 = 카드 바탕, [+ 추가] = 테두리만. 글자 길이만큼 넓어진다.</summary>
        internal static void ArmyPill(RectTransform row, string label, bool on, System.Action click, bool dashed = false, float h = 72f, int font = 30)
        {
            var pill = Ui.Rect(row, "Army");
            var bg = Ui.Background(pill, on ? new Color(0.20f, 0.42f, 0.25f) : dashed ? new Color(0, 0, 0, 0) : Palette.Card);
            bg.sprite = UiShapes.Rounded(30); bg.type = Image.Type.Sliced;
            if (dashed || !on)
            {
                var ring = Ui.Fill(Ui.Rect(pill, "Ring"));
                var ri = ring.gameObject.AddComponent<Image>();
                ri.sprite = UiKit.Ring(30, 3); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
                ri.color = dashed ? Palette.Good : Palette.Track;
            }
            var t = Ui.Label(pill, label, font, TextAnchor.MiddleCenter, on ? Ui.OnAccent : dashed ? Palette.Good : Palette.Text);
            t.fontStyle = FontStyle.Bold;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Fill(t.rectTransform);
            t.raycastTarget = false;
            Ui.Size(pill, h, Mathf.Max(h * 2.2f, t.preferredWidth + 60f)).flexibleWidth = 0;
            var b = pill.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); click(); });
        }

        /// <summary>세운 용병의 칸 (없으면 null).</summary>
        private static (int row, int col)? MercSeat(FormationEditor ed) => Hires?.SeatOn(ed.Draft, ed.MaxCorps);

        /// <summary>판에 선 군단 수 (세운 용병까지).</summary>
        private static int Seats(FormationEditor ed) => ed.Draft.Count + (MercSeat(ed) != null ? 1 : 0);

        /// <summary>
        /// 부대 줄 (R-175): 장수마다 미니 카드 (초상 · 이름 · 병종 인원). 판에 있으면 흐리게 + "배치", 깃발에 나가 있으면 "파견 중" 띠, 다침 · 포로면 그 상태 띠.
        /// 누르면: 판에 있으면 그 군단 판을 열고, 없으면 첫 빈 칸에 놓는다 (자리 차례는 기본 자리 차례).
        /// </summary>
        private static void UnitRow(GameApp app, RectTransform root, RectTransform body, HashSet<string> onFlags)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            bool sortie = _host != null;
            GeneralFilter.Radios(ctx, root, body, () => Show(app), sortie); // ○ 전체 ● 편성 가능 ○ 편성 불가 (2026-12-06 사용자, 이 줄에만) · 출진 편성이면 출진 가능 · 출진 불가
            var row = Ui.HScrollRow(body, "Units", 176, 10, 6);
            int shown = 0;
            foreach (var g in GeneralFilter.Listed(ctx, GeneralFilter.Grade, GeneralFilter.Sort)) // 나 먼저 (R-182) · 등급 · 정렬
            {
                string gid = g.GeneralId;
                string why = GeneralFilter.Why(ctx, g, onFlags);
                bool placedHere = ed.Draft.Exists(c => c.GeneralId == gid);
                bool hurtOut = sortie && !GeneralStatus.CanDeploy(g.Status); // 출진 편성: 다친 장수도 출진 불가 쪽
                if (!GeneralFilter.Pass(why == null && !placedHere && !hurtOut)) continue; // 판에 이미 있는 장수 = 편성 불가 쪽 (2026-12-06 사용자)
                shown++;
                var unit = GeneralUnits.Of(ctx.State, gid);
                var u = unit?.UnitId != null ? ctx.State.FindUnit(unit.UnitId) : null;
                string value = u != null && unit.Troops > 0 ? TroopName(ctx, u.TroopType) + " " + unit.Troops.ToString("N0") : ctx.T("ui.formation.noTroop");
                int at = ed.Draft.FindIndex(c => c.GeneralId == gid);
                bool flag = onFlags.Contains(gid), deploy = GeneralStatus.CanDeploy(g.Status);
                string status = flag ? ctx.T("ui.army.onFlag") : !deploy ? Cards.InfoOf(ctx, g).StatusText ?? ctx.T("ui.unit.cannot") : at >= 0 ? ctx.T("ui.army.placed") : null;
                // 띠 색: 파견 중 = 붉은 인장, 배치 = 짙은 초록 (꼬리표는 값 줄을 가려서 띠로, 2026-11-30 캡처)
                var band = flag ? Palette.Seal : !deploy ? Palette.TextDim : Color.Lerp(Palette.Good, Color.black, 0.45f);
                bool noTroop = u == null || unit.Troops <= 0; // 병종 없음 = 어차피 못 나감 → 흐리게 (2026-12-06 사용자)
                bool dim = at >= 0 || !deploy || noTroop;
                var mini = Ui.MiniCard(ctx, row, null, gid, ctx.GeneralName(gid), value, dim ? Ui.MiniState.Dim : Ui.MiniState.Normal, () =>
                {
                    if (at >= 0 && _spot.HasValue) { ed.SetBoard(at, _spot.Value.row, _spot.Value.col); _sel = at; _spot = null; Show(app); return; } // 판에 있는 장수 = 고른 빈 칸으로 옮김
                    if (at >= 0) { _sel = at; _openSheet = true; Show(app); return; }
                    // 편성 불가 = 깃발 파견 중 · 포로 · 병종 없음 (2026-12-06 사용자 "파견 나간 부대는 편성 불가"). 다친 장수는 판에 둠 (R-190, 출진할 때 빠짐)
                    if (flag || g.Status == GeneralStatus.Captured) { Toast.Show(ctx.T("ui.unit.busy", status), bad: true); return; }
                    if (!ed.HasUnit(gid)) { Toast.Show(ctx.T("ui.formation.needUnit", ctx.GeneralName(gid)), bad: true); return; }
                    PlaceGeneral(app, gid);
                }, null, status, band, 156, 170);
                if (sortie && dim) mini.targetGraphic.color = Ui.GroupDim;
            }
            if (shown == 0) Ui.Size(Ui.Label(row, ctx.T("ui.filter.none"), 24, TextAnchor.MiddleLeft, Palette.TextDim), 170, 600);
            Ui.MoreHint((RectTransform)row.parent.parent, 176, sortie ? Ui.GroupBack : Palette.Background);
        }

        /// <summary>고른 빈 칸의 장수 고르기 판 (공용 <see cref="GeneralPicker"/>): 편성 가능한 장수만 (판에 있는 장수 · 파견 · 포로 · 병종 없음 빼고, 2026-12-06 사용자). 고르면 그 칸에 놓음.</summary>
        private static void SpotPicker(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            var spot = _spot.Value;
            var onFlags = GeneralFilter.OnFlags(ctx);
            var items = new List<(string, string, bool, System.Action)>();
            foreach (var g in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals))
            {
                string gid = g.GeneralId;
                if (ed.Draft.Exists(c => c.GeneralId == gid) || GeneralFilter.Why(ctx, g, onFlags) != null) continue;
                items.Add((gid, null, true, () =>
                {
                    _spot = spot;
                    PlaceGeneral(app, gid);
                }));
            }
            // 고용한 용병을 아직 세우지 않았으면 맨 위에 (2027-01-02 사용자)
            var hires = Hires;
            GeneralPicker.Open(ctx, root, ctx.T("ui.army.pickTitle"), items, hires == null || MercSeat(ed) != null ? null : (list, close) =>
            {
                var l = hires.Pick.Listing;
                HireText.Card(ctx, root, list, l, () => { close(); hires.MoveTo(spot.row, spot.col); _spot = null; Show(app); });
            });
        }

        /// <summary>부대 카드 누름: 고른 빈 칸이 있으면 그 칸, 없으면 첫 빈 칸(기본 자리 차례)에 그 장수 군단을 놓는다. 판이 차면 알림.</summary>
        private static void PlaceGeneral(GameApp app, string gid)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            var spots = _spot.HasValue ? new[] { _spot.Value } : new[] { (0, 1), (1, 0), (1, 2), (0, 0), (0, 2), (2, 1), (1, 1), (2, 0), (2, 2) };
            _spot = null;
            var merc = MercSeat(ed);
            if (Seats(ed) < ed.MaxCorps) foreach (var sp in spots)
            {
                if (merc == sp || ed.Draft.Exists(c => c.BoardRow == sp.Item1 && c.BoardCol == sp.Item2)) continue;
                var made = ed.AddCorps(gid);
                if (made == null) break;
                int index = ed.Draft.Count - 1;
                ed.SetBoard(index, sp.Item1, sp.Item2);
                if (made.Picks.Count == 0) ed.AutoFillCorps(index);
                _sel = index;
                Show(app);
                return;
            }
            Toast.Show(ctx.T("ui.board.fullMax", Seats(ed), ed.MaxCorps), bad: true);
        }

        private static RankDef NextRankWith(GameContext ctx, System.Func<RankDef, bool> pred)
        {
            foreach (var r in ctx.Defs.Campaign.Ranks) if (r.MinLevel > ctx.State.LordLevel && pred(r)) return r;
            return null;
        }

        /// <summary>빈 칸: 아군 색 아주 옅게 + 얇은 테두리, 가운데 + (군단을 더 만들 수 없으면 흐리게). 고른 칸 = 초록 바탕 · 굵은 초록 테두리 · "장수 고르기".</summary>
        private static void EmptyCell(GameApp app, RectTransform cell, bool canAdd, bool picked, System.Action tap)
        {
            var team = picked ? Palette.Good : Palette.Ally;
            var img = cell.GetComponent<Image>();
            if (img != null) img.color = new Color(team.r, team.g, team.b, picked ? 0.18f : canAdd ? 0.10f : 0.05f);
            var ring = Ui.Fill(Ui.Rect(cell, "Ring"));
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(12, picked ? 6 : 3); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
            ri.color = new Color(team.r, team.g, team.b, picked ? 1f : canAdd ? 0.35f : 0.15f);
            var plus = Ui.Label(cell, picked ? app.Context.T("ui.army.pickGeneral") : "+", picked ? 26 : 64, TextAnchor.MiddleCenter, new Color(team.r, team.g, team.b, canAdd ? 0.8f : 0.3f));
            if (picked) plus.fontStyle = FontStyle.Bold;
            Ui.Fill(plus.rectTransform);
            plus.raycastTarget = false;
            var b = cell.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); tap(); });
        }

        /// <summary>
        /// 판의 군단 칸 = 공용 부대 카드 (<see cref="TroopCard"/>, 2027-01-02 사용자: 수비진형의 새 카드를 그대로): 총대장 = 금테 + 관, 오른쪽 위 − = 바로 빼기,
        /// 누르면 부대 판, 꾹 눌러 끌면 자리 옮기기. 못 나가는 군단(파견 중 R-175 · 부상 · 포로 · 병력 없음 R-190)은 초상 · 이름 · 까닭만.
        /// </summary>
        private static void CorpsCell(GameApp app, RectTransform root, RectTransform cell, int index, bool warn, bool chief, DropTargets<(int row, int col)> targets, HashSet<string> onFlags)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            var c = ed.Draft[index];
            var s = TroopCardSpec.Of(ctx, c.GeneralId);
            s.Commander = chief;
            s.Warn = warn;
            var pick = c.Picks.Count > 0 ? c.Picks[0] : null;
            s.TroopType = pick == null ? null : ctx.State.FindUnit(pick.UnitId)?.TroopType ?? pick.UnitId;
            s.Formation = c.Formation;
            s.Now = ed.Troops(index); s.Full = ed.Cap(index);
            s.Out = OutOf(ctx, ed, index, onFlags, out s.OutColor);
            s.OnTap = () => { _sel = index; _spot = null; _openSheet = true; Show(app); };
            s.OnRemove = () =>
            {
                ed.RemoveCorps(index);
                if (ed.Draft.Count > 0 && !ed.Draft.Exists(x => x.Commander)) ed.SetCommander(0); // 총대장을 뺐으면 남은 첫 부대가 총대장
                _sel = -1; _spot = null;
                Show(app);
            };
            var card = Ui.Fill(Ui.Rect(cell, "Corps"));
            TroopCard.Draw(ctx, root, card, s, true);
            Drag(app, root, card, "c|" + index, targets, to =>
            {
                if (MercSeat(ed) == to) Hires.MoveTo(c.BoardRow.Value, c.BoardCol.Value); // 용병과 자리 바꿈
                ed.SetBoard(index, to.row, to.col);
            });
        }

        /// <summary>
        /// 고른 군단 판 (아래에서 올라옴, R-174 — 2026-12-06 공용 부대 판 <see cref="CorpsSheet"/>): [부대] 탭과 같은 장수 부대 카드 (병종 · 인원 · 진형을 그 자리에서) + 이름 옆 ⇄ 장수 바꾸기 · 오른쪽 위 총대장 관. 빼기는 판 칸의 −.
        /// </summary>
        private static void SelectedSheet(GameApp app, RectTransform root, int index, bool commander, HashSet<string> onFlags, System.Action redrawCell)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            var c = ed.Draft[index];
            void Reopen() { _openSheet = true; Ui.KeepSheet(); Show(app); } // 판은 그 자리에 (다시 튀어 오르지 않게)
            CorpsSheet.Open(ctx, root, new CorpsSheetSpec
            {
                Title = ctx.T(_host != null ? "ui.sortie.board" : "ui.army.sheetTitle"),
                OnFormation = () => { ed.RefreshFromUnits(); redrawCell?.Invoke(); }, // 판은 연 채로: 사본에도 바로 넣어야 판을 닫고 공격해도 새 진형으로 나간다 (2027-01-02 고침)
                OnChanged = Reopen, // 카드에서 부대 · 진형 바꿈 · 바로 치료 (R-189) → 판 다시 열기
                GeneralId = c.GeneralId,
                Commander = commander,
                OnCommander = () =>
                {
                    string outWhy = OutOf(ctx, ed, index, onFlags, out _);
                    if (outWhy != null) { Toast.Show(ctx.T("ui.army.cantCommand", outWhy), bad: true); return; } // 못 나가는 부대는 총대장이 될 수 없다
                    ed.SetCommander(index); Reopen();
                },
                ChangeItems = () =>
                {
                    var items = new List<(string, string, bool, System.Action)>();
                    var onFlags = GeneralFilter.OnFlags(ctx);
                    foreach (var gs in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals))
                    {
                        string gid = gs.GeneralId;
                        if (gid == c.GeneralId) continue;
                        // 편성 가능만 (판에 있는 장수 · 파견 중 · 포로 · 병종 없음 빼고, 2026-12-06 사용자 — 판 장수와 맞바꾸기는 없앰)
                        if (ed.Draft.Exists(x => x.GeneralId == gid) || GeneralFilter.Why(ctx, gs, onFlags) != null) continue;
                        items.Add((gid, null, true, () =>
                        {
                            ed.SetGeneral(index, gid); // 병종 · 인원 · 진형도 그 장수 부대로
                            Reopen();
                        }));
                    }
                    return items;
                },
                NoChangeText = ctx.T("ui.formation.noFreeGeneral"),
            });
        }

        private static void Save(GameApp app)
        {
            var ctx = app.Context;
            var ed = ctx.Formation;
            // 저장하지 못하면 까닭을 알린다: 예전에는 말없이 다시 그리기만 했다 (2026-12-06 검토 7-32)
            string fail = SaveDraft(ctx);
            if (fail == null) Toast.Show(ctx.T("ui.formation.saved"));
            else Toast.Show(fail, bad: true);
            app.ShowMain("formation");
        }

        // ---- 나갈 때 확인 (ILeaveGuard) ----
        public bool HasUnsaved(GameApp app) => app.Context.Formation.Changed() && app.Context.Formation.HasPreset;
        /// <summary>[저장하고 나가기]: 저장하지 못하면 까닭을 알리고 나가지 않는다 (고친 것을 그대로 둔다) — 예전에는 저장 없이 버리고 나갔다 (2026-12-06 검토 7-32).</summary>
        public bool SaveForLeave(GameApp app)
        {
            string fail = SaveDraft(app.Context);
            if (fail != null) { Toast.Show(fail, bad: true); return false; }
            BoardOpen = false;
            return true;
        }

        /// <summary>고친 편성을 저장한다. 됐으면 null (고친 것을 비움), 아니면 까닭 (첫 편성 오류 · 규칙상 거절).</summary>
        private static string SaveDraft(GameContext ctx)
        {
            var ed = ctx.Formation;
            var errors = ed.Errors();
            if (errors.Count > 0) return WhyText.Of(ctx, errors[0]);
            if (!ctx.Do(PlayerActionRunner.SaveFormation(ed.Situation, ed.Draft))) return ctx.T("ui.cmd.rejected");
            ctx.DiscardFormationDraft();
            return null;
        }
        public void Discard(GameApp app) { app.Context.DiscardFormationDraft(); BoardOpen = false; }

        /// <summary>같은 탭 안에서 상황을 바꾸는 것처럼 고친 것을 버리는 일이 생기면 먼저 묻는다.</summary>
        private void Leave(GameApp app, System.Action go)
        {
            if (!HasUnsaved(app)) { go(); return; }
            MainScreen.AskLeave(app, this, go);
        }

        internal static string FormationName(GameContext ctx, string id) => id != null && ctx.Defs.Formations.TryGetValue(id, out FormationDef f) ? ctx.T(f.NameKey) : id;
        internal static string TroopName(GameContext ctx, string id) => ctx.Defs.TroopTypes.TryGetValue(id ?? "", out var t) ? ctx.T(t.NameKey) : id;
    }

    /// <summary>
    /// 장수 거르기 (2026-12-06 사용자): ○ 전체 ○ 편성 가능 ○ 편성 불가 라디오 — 군단 판 장수 줄에만 (부대 탭 · 고르기 판은 거르기 없음, 사용자). 고른 것은 앱이 켜져 있는 동안 남음.
    /// 편성 불가 = 판에 이미 있음 · 깃발에 파견 중 (사용자 "파견 나간 부대는 편성 불가") · 포로 · 병종 없음. 다친 장수는 편성 가능 (R-190, 출진할 때만 빠짐).
    /// </summary>
    internal static class GeneralFilter
    {
        /// <summary>0 = 전체, 1 = 편성 가능 (처음), 2 = 편성 불가.</summary>
        internal static int Mode = 1;
        /// <summary>등급 (null = 전체) · 정렬 (2027-01-02 사용자: 장수 탭의 단추를 라디오 줄 오른쪽 끝에).</summary>
        internal static string Grade, Sort = Game.Flow.GeneralSorts.Grade;

        /// <summary>등급으로 거르고 정렬한 장수들 (나 먼저).</summary>
        internal static List<GeneralState> Listed(GameContext ctx, string grade, string sort) =>
            Game.Flow.GeneralRoster.OfGrade(ctx.Defs, Game.Flow.GeneralRoster.Sorted(ctx.Defs, ctx.State.Generals, sort), grade);

        /// <summary>라디오 줄 오른쪽 끝의 [등급 ▾] [정렬 ▾] (짧은 글).</summary>
        internal static void GradeSort(GameContext ctx, RectTransform root, RectTransform row, string grade, string sort, System.Action<string> pickGrade, System.Action<string> pickSort)
        {
            Ui.Size(Ui.Rect(row, "Gap"), 56, 0).flexibleWidth = 1;
            GeneralsTabView.GradeButton(ctx, row, root, grade, ctx.State.Generals, pickGrade, 136, true);
            GeneralsTabView.SortButton(ctx, row, root, sort, pickSort, 136, true);
        }

        internal static HashSet<string> OnFlags(GameContext ctx) =>
            TerritoryTabView.OnFlags(ctx);

        internal static bool HasTroop(GameContext ctx, string gid)
        {
            var u = GeneralUnits.Of(ctx.State, gid);
            return u?.UnitId != null && u.Troops > 0 && ctx.State.FindUnit(u.UnitId) != null;
        }

        /// <summary>편성 못 하는 까닭, 되면 null.</summary>
        internal static string Why(GameContext ctx, GeneralState g, HashSet<string> onFlags)
        {
            if (onFlags.Contains(g.GeneralId)) return ctx.T("ui.army.onFlag");
            if (g.Status == GeneralStatus.Captured) return Cards.InfoOf(ctx, g).StatusText ?? ctx.T("ui.unit.cannot");
            if (!HasTroop(ctx, g.GeneralId)) return ctx.T("ui.formation.noTroop");
            return null;
        }

        internal static bool Pass(bool ok) => Mode == 0 || (Mode == 1) == ok;

        /// <summary>라디오 단추 줄 ○ 전체 ● 편성 가능 ○ 편성 불가 (2026-12-06 사용자 "라디오 버튼으로"): 고른 것 = 초록 고리 + 점.</summary>
        internal static void Radios(GameContext ctx, RectTransform root, RectTransform parent, System.Action changed, bool sortie = false) =>
            GradeSort(ctx, root, Radios(ctx, parent, sortie ? new[] { "ui.filter.all", "ui.filter.sortieOk", "ui.filter.sortieNo" } : new[] { "ui.filter.all", "ui.filter.ok", "ui.filter.no" },
                Mode, k => { Mode = k; changed(); }), Grade, Sort, g => { Grade = g; changed(); }, s => { Sort = s; changed(); });

        /// <summary>같은 라디오 줄, 고른 값은 부르는 쪽이 따로 가짐 (깃발 꽂기 · 추가 파견 판의 [전체 · 파견 가능 · 파견 불가] — 2026-12-07 사용자 "이거 사용 가능할 것 같지 않나").</summary>
        internal static RectTransform Radios(GameContext ctx, RectTransform parent, string[] keys, int mode, System.Action<int> pick)
        {
            var row = Ui.Row(parent, "Filter", 56, 20);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.childForceExpandWidth = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            var green = new Color(0.20f, 0.42f, 0.25f);
            for (int i = 0; i < keys.Length; i++)
            {
                int k = i;
                bool on = mode == k;
                var opt = Ui.Rect(row, "Radio");
                var oh = opt.gameObject.AddComponent<HorizontalLayoutGroup>();
                oh.spacing = 10; oh.childAlignment = TextAnchor.MiddleLeft;
                oh.childControlWidth = oh.childControlHeight = true; oh.childForceExpandWidth = oh.childForceExpandHeight = false;
                var hit = Ui.Background(opt, new Color(0, 0, 0, 0));
                var ring = Ui.Rect(opt, "Ring");
                Ui.Size(ring, 34, 34).flexibleWidth = 0;
                var ri = Ui.Background(ring, on ? green : Palette.TextDim); ri.sprite = UiShapes.Circle; ri.raycastTarget = false;
                var face = Ui.Rect(ring, "Face"); Ui.Fill(face);
                face.offsetMin = new Vector2(3f, 3f); face.offsetMax = new Vector2(-3f, -3f);
                var fi = Ui.Background(face, Palette.Background); fi.sprite = UiShapes.Circle; fi.raycastTarget = false;
                if (on)
                {
                    var dot = Ui.Rect(ring, "Dot"); Ui.Fill(dot);
                    dot.offsetMin = new Vector2(9f, 9f); dot.offsetMax = new Vector2(-9f, -9f);
                    var di = Ui.Background(dot, green); di.sprite = UiShapes.Circle; di.raycastTarget = false;
                }
                var t = Ui.Label(opt, ctx.T(keys[i]), 26, TextAnchor.MiddleLeft, on ? Palette.Text : Palette.TextDim);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                if (on) t.fontStyle = FontStyle.Bold;
                Ui.Size(t, 56, t.preferredWidth + 6).flexibleWidth = 0;
                var b = opt.gameObject.AddComponent<Button>();
                b.targetGraphic = hit; b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => { if (mode == k) return; Sfx.Play("click", 0.5f); pick(k); });
            }
            return row;
        }
    }

    /// <summary>
    /// 장수 고르기 판 (공용, 2026-12-06 사용자 "장수 고르기도 지금이랑 같은 카드"): 아래에서 올라옴 — 편성 가능한 장수만 (거르기 없음), [부대] 탭과 같은 장수 부대 카드
    /// (진형 줄 뺀 윗부분) 목록. 카드를 누르면 pick, 못 넣는 장수는 흐리게 + 까닭 띠 (누르면 알림). 군단 판 빈 칸 · [장수 ▾] · 출진판 빈 칸이 같이 쓴다.
    /// </summary>
    internal static class GeneralPicker
    {
        internal static void Open(GameContext ctx, RectTransform root, string title, List<(string gid, string note, bool enabled, System.Action pick)> items, System.Action<RectTransform, System.Action> top = null)
        {
            var (content, close) = Ui.BottomSheet(root, title, 1500f);
            Ui.Column(content, 10, 0);
            void Fill()
            {
                for (int i = content.childCount - 1; i >= 0; i--) { var old = content.GetChild(i).gameObject; old.SetActive(false); UnityEngine.Object.Destroy(old); }
                var list = Ui.ScrollList(content, "Pick", 12, 4);
                Ui.Size((RectTransform)list.parent.parent, flexibleHeight: 1);
                top?.Invoke(list, close);
                // 편성 가능한 장수만 (2026-12-06 사용자: 거르기 없이), 보이는 카드부터 만든다 (LazyCards)
                var able = items.FindAll(it => it.enabled && ctx.State.FindGeneral(it.gid) != null);
                var onFlags = GeneralFilter.OnFlags(ctx);
                LazyCards.Add(list, able.Count, 12f, i => UnitsTabView.HeightOf(ctx, ctx.State.FindGeneral(able[i].gid), onFlags, true), (i, host) =>
                {
                    var x = able[i];
                    Ui.Fill(UnitsTabView.UnitCard(ctx, root, host, ctx.State.FindGeneral(x.gid), null, null, () => { close(); x.pick(); }, x.note));
                });
                int shown = able.Count;
                if (shown == 0 && top == null) Ui.Hint(list, ctx.T("ui.formation.noFreeGeneral"), 60);
            }
            Fill();
        }
    }

    /// <summary>
    /// [부대] 탭 (R-174, army-v2.md 14장, 2026-11-30 사용자 그림 · 시안 D): 장수 하나 = 부대 하나 (맨 위 보유 병력 줄은 2026-12-06 사용자 "필요 없어"로 뺌),
    /// 장수마다 카드 하나 (<see cref="UnitCard"/>). 깃발에 나갔거나 중상 · 포로인 장수는 꼬리표를 붙이고 바꾸지 못한다. 바꾸면 행동(unit.*)으로 바로 저장.
    /// </summary>
    public sealed class UnitsTabView : ITabView
    {
        /// <summary>캡처 투어: 그 장수의 병종 판을 엶.</summary>
        internal static string TourSheet;

        /// <summary>고른 편성 여부 (0 전체 · 1 편성 · 2 미편성) · 등급 (null = 전체) · 정렬. 앱을 켜 둔 동안 기억, 장수 탭과 따로 (2026-12-31 사용자).</summary>
        private static int _unit;
        private static string _grade;
        private static string _sort = GeneralSorts.Grade;
        private static readonly string[] UnitKeys = { "ui.filter.all", "ui.filter.hasUnit", "ui.filter.noUnit" };

        public void Build(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            var list = Ui.ScrollList(root, "Units", 18, 25);
            Ui.Fill((RectTransform)list.parent.parent);
            ScrollMemory.Keep(list, "units." + _unit + "." + _grade);
            var onFlags = TerritoryTabView.OnFlags(ctx);
            var ofUnit = _unit == 0 ? ctx.State.Generals : GeneralRoster.WithUnit(ctx.State, ctx.State.Generals, onFlags, _unit == 1);
            var shown = GeneralRoster.Sorted(ctx.Defs, GeneralRoster.OfGrade(ctx.Defs, ofUnit, _grade), _sort); // 나는 늘 맨 앞 (R-182)

            // 제목 · 거른 인원 · [편성 ▾] [등급 ▾] [정렬 ▾] (장수 탭과 같은 모양, 2026-12-31 사용자)
            var head = Ui.HeaderRow(list, ctx.T("ui.seg.unit"), ctx.T("ui.generals.count", shown.Count.ToString("N0")));
            void Again() { Ui.Clear(root); Build(app, root); }
            string Line(string name, int n) => name + "  " + Ui.Colored(ctx.T("ui.generals.count", n.ToString("N0")), Palette.TextDim);
            var units = new List<(string, string)>();
            for (int i = 0; i < UnitKeys.Length; i++)
                units.Add((i.ToString(), Line(ctx.T(UnitKeys[i]), i == 0 ? ctx.State.Generals.Count : GeneralRoster.WithUnit(ctx.State, ctx.State.Generals, onFlags, i == 1).Count)));
            Ui.PickButton(head, root, ctx.T("ui.filter.unit", ctx.T(UnitKeys[_unit])), units, _unit.ToString(), id => { _unit = int.Parse(id); Again(); }, 226);
            GeneralsTabView.GradeButton(ctx, head, root, _grade, ofUnit, id => { _grade = id; Again(); }, 210);
            GeneralsTabView.SortButton(ctx, head, root, _sort, by => { _sort = by; Again(); });

            // 전체 부대 자동 편성 · 자동 보충 (2026-12-06 사용자) — 공용 작업 창으로 확인. 거르기와 상관없이 모든 장수
            var bulk = Ui.Row(list, "Bulk", 72, 12);
            Ui.SecondaryButton(bulk, ctx.T("ui.unit.autoAll"), () => AutoAll(app, root), 72, 26);
            Ui.SecondaryButton(bulk, ctx.T("ui.unit.refillAll"), () => RefillAll(app, root), 72, 26);

            // 보이는 카드부터 만든다 (2026-12-31: 장수 35명에 1.4초 멈추던 것)
            LazyCards.Add(list, shown.Count, 18f, i => HeightOf(ctx, shown[i], onFlags, false), (i, host) =>
                Ui.Fill(UnitCard(ctx, root, host, shown[i], Busy(ctx, shown[i], onFlags), () => app.ShowMain("unit"))));
            if (shown.Count == 0) Ui.EmptyNote(list, ctx.T("ui.filter.none"));
            if (TourSheet != null) { string gid = TourSheet; TourSheet = null; TroopSheet(ctx, root, gid, () => app.ShowMain("unit")); }
        }

        /// <summary>전체 부대 자동 편성: 병종 없는 장수(파견 · 포로 빼고)마다 unit.auto (남은 병력 최다 병종 + 어울리는 진형, R-174), 장수 목록 차례.</summary>
        private static void AutoAll(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            var onFlags = GeneralFilter.OnFlags(ctx);
            var targets = new List<string>();
            foreach (var g in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals))
                if (Busy(ctx, g, onFlags) == null && !GeneralFilter.HasTroop(ctx, g.GeneralId)) targets.Add(g.GeneralId);
            if (targets.Count == 0) { Toast.Show(ctx.T("ui.unit.autoNone"), bad: true); return; }
            Ui.ActionPopup(ctx, root, new Ui.ActionSpec
            {
                Title = ctx.T("ui.unit.autoAll"),
                Sub = ctx.T("ui.unit.autoAllSub"),
                Lines = (m, a) => new List<(string, string)> { (ctx.T("ui.unit.targets"), ctx.T("ui.unit.people", targets.Count)) },
                Primary = ctx.T("ui.unit.autoGo"),
                OnOk = (m, a) =>
                {
                    int n = 0;
                    foreach (var gid in targets) if (ctx.Do(PlayerActionRunner.AutoUnit(gid))) n++;
                    Toast.Show(n > 0 ? ctx.T("ui.unit.autoDone", n) : ctx.T("ui.unit.noTroops"), n == 0);
                    app.ShowMain("unit");
                },
            });
        }

        /// <summary>전체 부대 자동 보충: 병종이 있는 장수(파견 · 포로 빼고)마다 같은 병종 예비 병력에서 통솔 한도까지 (unit.assign), 장수 목록 차례 — 예비가 모자라면 앞 장수부터.</summary>
        private static void RefillAll(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            var onFlags = GeneralFilter.OnFlags(ctx);
            var targets = new List<string>();
            var added = new Dictionary<string, long>();
            long total = 0;
            foreach (var g in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals))
            {
                string gid = g.GeneralId;
                if (Busy(ctx, g, onFlags) != null || !GeneralFilter.HasTroop(ctx, gid)) continue;
                var u = GeneralUnits.Of(ctx.State, gid);
                added.TryGetValue(u.UnitId, out var used);
                long to = System.Math.Min(GeneralUnits.Cap(ctx.Defs, ctx.State, gid), GeneralUnits.Left(ctx.State, gid, u.UnitId) - used);
                if (to <= u.Troops) continue;
                targets.Add(gid);
                added[u.UnitId] = used + (to - u.Troops);
                total += to - u.Troops;
            }
            if (targets.Count == 0) { Toast.Show(ctx.T("ui.unit.refillNone"), bad: true); return; }
            Ui.ActionPopup(ctx, root, new Ui.ActionSpec
            {
                Title = ctx.T("ui.unit.refillAll"),
                Sub = ctx.T("ui.unit.refillAllSub"),
                Lines = (m, a) => new List<(string, string)>
                {
                    (ctx.T("ui.unit.targets"), ctx.T("ui.unit.people", targets.Count)),
                    (ctx.T("ui.unit.addTroops"), "+" + total.ToString("N0")),
                },
                Primary = ctx.T("ui.unit.refillGo"),
                OnOk = (m, a) =>
                {
                    int n = 0; long sum = 0;
                    foreach (var gid in targets)
                    {
                        var u = GeneralUnits.Of(ctx.State, gid);
                        if (u?.UnitId == null) continue;
                        long before = u.Troops;
                        long to = System.Math.Min(GeneralUnits.Cap(ctx.Defs, ctx.State, gid), GeneralUnits.Left(ctx.State, gid, u.UnitId));
                        if (to <= before) continue;
                        if (ctx.Do(PlayerActionRunner.AssignUnit(gid, u.UnitId, to, u.Formation))) { n++; sum += to - before; }
                    }
                    Toast.Show(n > 0 ? ctx.T("ui.unit.refillDone", n, sum.ToString("N0")) : ctx.T("ui.unit.refillNone"), n == 0);
                    app.ShowMain("unit");
                },
            });
        }

        /// <summary>부대를 못 바꾸는 까닭 (깃발 파견 · 포로), 바꿀 수 있으면 null. 공용 부대 판도 같이 씀.</summary>
        internal static string BusyOf(GameContext ctx, GeneralState g) =>
            g == null ? null : Busy(ctx, g, TerritoryTabView.OnFlags(ctx));

        /// <summary>부대를 못 바꾸는 까닭 (깃발 파견 · 포로), 바꿀 수 있으면 null.</summary>
        private static string Busy(GameContext ctx, GeneralState g, HashSet<string> onFlags)
        {
            if (onFlags.Contains(g.GeneralId)) return ctx.T("ui.unit.onFlag");
            if (g.Status == GeneralStatus.Captured) return Cards.InfoOf(ctx, g).StatusText ?? ctx.T("ui.unit.cannot"); // 다친 장수도 부대는 바꿈 (R-190)
            return null;
        }

        private static string Crowd(GameContext ctx, string formation) => formation != null && ctx.Defs.Formations.TryGetValue(formation, out var f) ? f.Crowd : "line";

        /// <summary>진형 칸 차례: 새 전투 진형 순서 (테스트 탭과 같은 차례, 2026-11-30 사용자).</summary>
        private static List<string> FormOrder(GameContext ctx)
        {
            var ids = new List<string>(ctx.Defs.Formations.Keys);
            int Rank(string id) { int i = System.Array.IndexOf(Game.Battle.Model.Crowd.CrowdFormations.All, Crowd(ctx, id)); return i < 0 ? 999 : i; }
            ids.Sort((a, b) => Rank(a) != Rank(b) ? Rank(a).CompareTo(Rank(b)) : string.CompareOrdinal(a, b));
            return ids;
        }

        /// <summary>카드에 그릴 병종 묶음: 깃발에 나가 있으면 깃발 부대 (집 부대는 비어 있음), 아니면 그 장수 부대. 없으면 null.</summary>
        private static UnitState TroopOf(GameContext ctx, GeneralState g, HashSet<string> onFlags, out TerritoryOwner flag, out long flagCount)
        {
            flag = g.Status != GeneralStatus.Captured && onFlags.Contains(g.GeneralId) ? FlagOf(ctx, g.GeneralId) : null;
            var (uid, _, now) = TerritoryFlags.UnitOn(flag, g.GeneralId);
            flagCount = uid != null ? now : 0;
            var unit = GeneralUnits.Of(ctx.State, g.GeneralId);
            return (uid != null ? ctx.State.FindUnit(uid) : null) ?? (unit?.UnitId != null ? ctx.State.FindUnit(unit.UnitId) : null);
        }

        // 부대 카드 자리 (픽셀): 테두리 · 장수 줄 · 병종 줄 · 진형 줄
        private const float Edge = 4f, HeadTop = 18f, HeadH = 116f, Gutter = 152f, TroopTop = 150f, TroopH = 148f, FormH = 100f, EmptyH = 84f, FormTop = TroopTop + TroopH + 14f;
        private static readonly Color TreeColor = new Color(0.47f, 0.43f, 0.37f); // 병력 탭 뿌리 선과 같은 색

        /// <summary>용병 등록 카드로 그리기: Listed = 등록해 둔 것 (없으면 등록 전).</summary>
        internal sealed class MercCard
        {
            public HireListing Listed;
            /// <summary>고용하는(남의) 용병: 등록 사본으로 그리고 인원은 고정. 등급 자리 = 꼬리표 (용병 · 떠돌이).</summary>
            public bool Hired;
            public string Tag;
            public Color TagColor;
            /// <summary>진형 줄 (출진 편성 판): 지금 진형 · 고름 (되면 true).</summary>
            public string Formation;
            public System.Func<string, bool> OnFormation;
            /// <summary>맨 아래 줄 (용병 고용 탭: 값 · 이력 · [고용]).</summary>
            public System.Action<RectTransform> Foot;
        }
        /// <summary>부대 판(CorpsSheet)에서 카드 위에 더하는 것: 오른쪽 위 총대장 관 (회색 → 누르면 금색) · 이름 옆 ⇄ 장수 바꾸기.</summary>
        internal sealed class CardHead { public bool Commander; public System.Action OnCommander, OnSwap, OnFormation; }
        internal const float PriceH = 68f;

        /// <summary>그 장수 카드의 높이 (목록이 카드를 만들기 전에 자리를 잡는다). pick = 고르기 모드 (진형 줄 없음).</summary>
        internal static float HeightOf(GameContext ctx, GeneralState g, HashSet<string> onFlags, bool pick, MercCard merc = null) =>
            merc != null && merc.Hired && merc.Foot == null ? merc.OnFormation != null ? FormTop + FormH + 18f : TroopTop + TroopH + 18f
            : merc?.Listed != null ? FormTop + PriceH + 18f : TroopOf(ctx, g, onFlags, out _, out _) == null ? TroopTop + EmptyH + 20f : pick || merc != null ? TroopTop + TroopH + 18f : FormTop + FormH + 18f;

        /// <summary>
        /// 장수 부대 카드 (공용, 2026-12-31 사용자가 고른 시안 A): 등급 색 테두리 하나 안에 장수 줄(초상 · 등급 · 이름 · Lv · 능력치 | 병종 적성),
        /// 그 아래 초상 폭만큼 들여 선으로 이은 병종 줄(그림 · 이름 · 예비 · 인원 막대 · 훈련도 · 사기)과 진형 줄 — 장수 밑에 편성된 느낌.
        /// 부대가 없으면 점선 칸 [+ 부대 편성하기]. [부대] 탭 · 부대 판(군단 · 출진판 · 수비진형) · 장수 고르기 판이 같이 쓴다.
        /// 바꾸면 행동(unit.*)으로 저장하고 redraw (부대 탭 = 다시 그리기, 부대 판 = 판 다시 열기).
        /// </summary>
        /// <param name="pick">고르기 모드 (공용 장수 고르기 판): 진형 줄을 빼고 카드 전체가 한 단추.</param>
        /// <param name="tag">꼬리표 (배치 · 맞바꿈 · 등록 중 등, 초록 띠).</param>
        /// <param name="merc">용병 등록 카드 (2027-01-01 사용자 "부대 탭 카드처럼, 진형만 빼면"): 진형 줄 없음, 등록한 뒤에는 등록한 값으로 고정 + 값 · 이력 줄. 고용하는 용병(Hired)도 같은 카드 (2027-01-02 사용자).</param>
        internal static RectTransform UnitCard(GameContext ctx, RectTransform root, RectTransform list, GeneralState g, string busy, System.Action redraw, System.Action pick = null, string tag = null, MercCard merc = null, CardHead head = null)
        {
            var listed = merc?.Listed;
            var hired = merc != null && merc.Hired ? listed : null;
            string gid = g.GeneralId;
            var d = Cards.InfoOf(ctx, g);
            if (hired != null) { d.Name = HireText.Name(ctx, hired); d.GradeName = merc.Tag; }
            var unit = GeneralUnits.Of(ctx.State, gid);
            // 깃발 파견 중이면 진형 (R-191) · 인원 (R-195: 병사가 집을 떠난 깃발이면 슬라이더 = 깃발 인원, 늘리면 집 예비에서 · 줄이면 집으로) 만 바꿀 수 있음. 병종은 그대로
            var onFlags = GeneralFilter.OnFlags(ctx);
            bool onFlag = busy != null && g.Status != GeneralStatus.Captured && onFlags.Contains(gid);
            var troopUnit = TroopOf(ctx, g, onFlags, out var myFlag, out long fNow);
            bool flagMove = onFlag && TerritoryFlags.CorpsOn(myFlag, gid)?.FromHome == true;
            if (onFlag && fNow > 0) busy = ctx.T("ui.unit.onFlagCount", fNow.ToString("N0")); // "깃발에 n명"
            void Blocked() => Toast.Show(ctx.T(onFlag ? "ui.unit.busyTroops" : "ui.unit.busy", busy), bad: true);

            var gradeColor = hired != null ? FormationTabView.MercGold : GradeLabel.ColorOf(d.Grade);
            var card = Ui.Rect(list, "Unit_" + gid);
            Ui.Size(card, HeightOf(ctx, g, onFlags, pick != null, merc));
            var frame = Ui.Background(card, gradeColor);
            frame.sprite = UiShapes.Rounded(18); frame.type = Image.Type.Sliced; frame.raycastTarget = false;
            var inner = Ui.Rect(card, "Inner");
            Ui.Fill(inner);
            inner.offsetMin = new Vector2(Edge, Edge); inner.offsetMax = new Vector2(-Edge, -Edge);
            var innerImg = Ui.Background(inner, Palette.Card);
            innerImg.sprite = UiShapes.Rounded(14); innerImg.type = Image.Type.Sliced; innerImg.raycastTarget = false;

            // 왼쪽 · 오른쪽 여백을 정해 가로로 늘어나는 자리
            RectTransform Span(RectTransform parent, string name, float left, float right, float top, float height)
            {
                var rt = Ui.Rect(parent, name);
                rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0.5f, 1f);
                rt.offsetMin = new Vector2(left, -top - height); rt.offsetMax = new Vector2(-right, -top);
                return rt;
            }
            RectTransform Pill(RectTransform parent, string text, Color color, float height, int size)
            {
                var chip = Ui.Rect(parent, "Pill");
                var cl = Ui.Label(chip, text, size, TextAnchor.MiddleCenter, Ui.OnAccent);
                cl.fontStyle = FontStyle.Bold; cl.raycastTarget = false; cl.horizontalOverflow = HorizontalWrapMode.Overflow;
                float w = cl.preferredWidth + 28f;
                chip.sizeDelta = new Vector2(w, height);
                Ui.Size(chip, height, w).flexibleWidth = 0;
                var cb = Ui.Background(chip, color);
                cb.sprite = UiShapes.Rounded(10); cb.type = Image.Type.Sliced; cb.raycastTarget = false;
                cl.transform.SetAsLastSibling();
                Ui.Fill(cl.rectTransform);
                return chip;
            }

            // 1) 장수 줄: 보기만 (2026-12-02 사용자: 눌러도 장수 화면으로 가지 않게)
            const float Face = 112f;
            float lineX = 24f + Face / 2f - 2.5f;
            void Branch(float mid)
            {
                Ui.Background(Ui.Place(Ui.Rect(card, "TreeV"), lineX, HeadTop + Face, 5f, mid - HeadTop - Face), TreeColor).raycastTarget = false;
                Ui.Background(Ui.Place(Ui.Rect(card, "TreeH"), lineX, mid - 2.5f, Gutter - 10f - lineX, 5f), TreeColor).raycastTarget = false;
            }
            var pic = Ui.Place(Ui.Rect(card, "PortraitBox"), 24f, HeadTop, Face, Face);
            new Portrait(pic, Face, true).Show(hired != null ? HireText.Face(hired) : gid, d.Name, Palette.Ally);

            // 오른쪽: 위 = 못 바꾸는 까닭(파견 · 포로) · 꼬리표 · 부상(누르면 바로 치료 창, R-189), 아래 = 병종 적성 (R-209)
            var (healCost, healLeft) = Cards.HealInfo(ctx, g);
            string bandText = (head != null && onFlag ? null : busy) ?? tag ?? (healCost > 0 ? ctx.T("ui.generals." + g.Status) + " · " + ctx.T("ui.heal.left", Cards.LeftText(ctx, healLeft)) : null);
            float rightW = AptitudeChips.Right(ctx, card, gid, listed?.TroopType ?? troopUnit?.TroopType, 24f, bandText != null || head != null ? HeadTop + 60f : HeadTop + 32f);
            float crownW = 0f;
            if (head != null)
            {
                // 총대장 관: 회색을 누르면 금색 (늘 한 명)
                crownW = 62f;
                var crown = BoardFx.Crown(card, 52f, head.Commander);
                crown.anchorMin = crown.anchorMax = crown.pivot = new Vector2(1f, 1f);
                crown.anchoredPosition = new Vector2(-24f, -HeadTop + 4f);
                var ci = crown.GetComponent<Image>(); ci.raycastTarget = true;
                var cb = crown.gameObject.AddComponent<Button>(); cb.targetGraphic = ci;
                cb.onClick.AddListener(() => { if (head.Commander) return; Sfx.Play("click", 0.5f); head.OnCommander?.Invoke(); });
                rightW = Mathf.Max(rightW, crownW);
            }
            if (bandText != null)
            {
                bool heal = busy == null && tag == null && pick == null;
                var band = Pill(card, bandText, busy != null ? Palette.Bad : tag != null ? Color.Lerp(Palette.Good, Color.black, 0.45f) : Cards.StatusColor(g.Status), 50f, 20);
                band.anchorMin = band.anchorMax = band.pivot = new Vector2(1f, 1f);
                band.anchoredPosition = new Vector2(-24f - crownW, -HeadTop);
                rightW = Mathf.Max(rightW, band.sizeDelta.x + crownW);
                if (heal)
                {
                    var bb = band.GetComponent<Image>();
                    bb.raycastTarget = true;
                    var hb = band.gameObject.AddComponent<Button>();
                    hb.targetGraphic = bb;
                    hb.onClick.AddListener(() => Cards.Heal(ctx, root, gid, redraw));
                }
            }
            var nameRow = Span(card, "NameRow", Gutter, 24f + rightW + 14f, HeadTop + 4f, 52f);
            var nh = nameRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            nh.spacing = 10; nh.childAlignment = TextAnchor.MiddleLeft;
            nh.childControlWidth = nh.childControlHeight = true; nh.childForceExpandWidth = nh.childForceExpandHeight = false;
            if (d.GradeName != null) Pill(nameRow, d.GradeName, hired != null ? merc.TagColor : gradeColor, 36f, 20);
            var nm = Ui.Label(nameRow, d.Name, 30, TextAnchor.MiddleLeft);
            nm.fontStyle = FontStyle.Bold;
            nm.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(nm, 52f, nm.preferredWidth + 2f).flexibleWidth = 0;
            var lv = Ui.Label(nameRow, "Lv." + (listed?.Level ?? d.Level), 24, TextAnchor.MiddleLeft, Palette.TextDim);
            lv.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(lv, 52f, lv.preferredWidth + 2f).flexibleWidth = 0;
            if (head?.OnSwap != null)
            {
                RectTransform sw = null; // 장수 바꾸기
                sw = (RectTransform)Ui.SecondaryButton(nameRow, "⇄", () => head.OnSwap(), 52, 28).transform;
                Ui.Size(sw, 52f, 64f).flexibleWidth = 0;
            }
            var stats = Icons.Stats(ctx, card, d.Leadership, d.Might, d.Intellect, 38f, 27);
            var statRt = Span(card, "StatRow", Gutter, 24f + AptitudeChips.WidthOf(4, 52f, 8f) + 8f, HeadTop + 64f, 44f);
            stats.SetParent(statRt, false);
            Ui.Fill(stats);

            // 2) 병종 줄 (초상 폭만큼 들여 선으로 이음)
            if (troopUnit == null && listed == null)
            {
                Branch(TroopTop + EmptyH / 2f);
                var add = Span(card, "AddUnit", Gutter, 24f, TroopTop, EmptyH);
                var ab = Ui.Background(add, new Color(Palette.TextDim.r, Palette.TextDim.g, Palette.TextDim.b, 0.75f));
                ab.sprite = UiShapes.Dashed; ab.type = Image.Type.Tiled; ab.fillCenter = false;
                var at = Ui.Label(add, ctx.T("ui.unit.addUnit"), 28, TextAnchor.MiddleCenter, Palette.TextDim);
                at.fontStyle = FontStyle.Bold; at.raycastTarget = false;
                Ui.Fill(at.rectTransform);
                var hit = add.gameObject.AddComponent<Button>();
                hit.targetGraphic = ab;
                hit.onClick.AddListener(() => { if (busy != null) { Blocked(); return; } Sfx.Play("click", 0.5f); TroopSheet(ctx, root, gid, redraw); });
            }
            else
            {
                if (pick == null && (merc == null || merc.OnFormation != null)) Branch(FormTop + FormH / 2f);
                Branch(TroopTop + TroopH / 2f);
                var row = Span(card, "TroopRow", Gutter, 24f, TroopTop, TroopH);
                var rowHit = Ui.Background(row, new Color(0f, 0f, 0f, 0f)); // 줄 어디를 눌러도 병종 판 (슬라이더는 따로)
                var tapRow = row.gameObject.AddComponent<Button>();
                var tpBox = Ui.Place(Ui.Rect(row, "Picture"), 0f, 0f, 120f, TroopH);
                var tpb = Ui.Background(tpBox, Palette.PictureBack);
                tpb.sprite = UiShapes.Rounded(12); tpb.type = Image.Type.Sliced; tpb.raycastTarget = false;
                tapRow.targetGraphic = tpb;
                if (listed == null) tapRow.onClick.AddListener(() => { if (busy != null) { Blocked(); return; } Sfx.Play("click", 0.5f); TroopSheet(ctx, root, gid, redraw); });
                string troopType = listed?.TroopType ?? troopUnit.TroopType;
                var tp = Ui.TroopPicture(ctx, tpBox, troopType, 120);
                tp.anchorMin = tp.anchorMax = tp.pivot = new Vector2(0.5f, 0.5f);
                tp.sizeDelta = new Vector2(120f, 138f);
                foreach (var gr in tpBox.GetComponentsInChildren<Graphic>()) gr.raycastTarget = false;

                const float InfoX = 138f;
                long cap = GeneralUnits.Cap(ctx.Defs, ctx.State, gid);
                string uid = troopUnit?.UnitId;
                long left = uid == null ? 0 : GeneralUnits.Left(ctx.State, gid, uid);
                long own = onFlag ? 0 : unit?.Troops ?? 0; // 깃발에 나간 장수는 집 부대가 비어 있어 남은 인원 = 예비
                long reserve = System.Math.Max(0, left - own); // 이 부대가 더 받을 수 있는 같은 병종 — 충원은 곡식이 들지 않고 예비 병력에서 옮긴다
                long cur = listed != null ? listed.Troops : onFlag ? fNow : unit?.Troops ?? 0;
                if (listed != null) cap = System.Math.Max(cap, cur);
                var title = Ui.Label(Span(row, "Title", InfoX, 260f, 0f, 46f), "<b>" + FormationTabView.TroopName(ctx, troopType) + "</b>" + (listed != null ? "" : "  <size=22>" + Ui.Colored(ctx.T("ui.unit.reserve", reserve.ToString("N0")), Palette.TextDim) + "</size>"), 28, TextAnchor.MiddleLeft);
                title.horizontalOverflow = HorizontalWrapMode.Overflow; title.raycastTarget = false;
                Ui.Fill(title.rectTransform);
                var count = Ui.Label(Span(row, "Count", InfoX + 200f, 0f, 0f, 46f), "", 28, TextAnchor.MiddleRight);
                count.horizontalOverflow = HorizontalWrapMode.Overflow; count.raycastTarget = false;
                Ui.Fill(count.rectTransform);
                void Count(long v) => count.text = "<b>" + v.ToString("N0") + "</b>" + (hired != null ? "" : Ui.Colored(" / " + cap.ToString("N0"), Palette.TextDim));
                Count(cur);
                if (hired != null)
                {
                    // 인원이 정해진 용병: 손잡이 없는 꽉 찬 막대
                    var fixedBar = Ui.Background(Span(row, "Bar", InfoX, 0f, 66f, 18f), FlagViews.MineGreen);
                    fixedBar.sprite = UiShapes.Rounded(9); fixedBar.type = Image.Type.Sliced; fixedBar.raycastTarget = false;
                }
                else
                {
                    // 인원 = 슬라이더 (2026-12-01 사용자) — 끝까지 밀면 충원, 줄이면 예비로 돌려보냄, 손을 떼면 저장
                    long most = listed != null ? cap : System.Math.Max(1, System.Math.Min(cap, onFlag ? fNow + reserve : left));
                    if (onFlag) most = System.Math.Max(most, fNow);
                    var barBox = Span(row, "SliderBox", InfoX - 10f, -10f, 44f, 62f);
                    var (srow, sl) = Ui.AmountSlider(barBox, null, cur, 1, most, 100, Count, v =>
                    {
                        if (onFlag && flagMove) { MoveFlagTroops(ctx, myFlag, gid, uid, fNow, v, redraw); return; }
                        if (busy != null) { Blocked(); redraw(); return; }
                        long before = unit.Troops; // 행동이 부대를 바로 고치므로 먼저 읽어 둠
                        if (v == before) return;
                        if (!ctx.Do(PlayerActionRunner.AssignUnit(gid, uid, v, unit.Formation))) { Toast.Show(ctx.T("ui.unit.failed"), bad: true); }
                        else if (v > before) Toast.Show(ctx.T("ui.unit.refilled", (v - before).ToString("N0")));
                        redraw();
                    }, 62, showValue: false);
                    Ui.Fill(srow);
                    bool movable = listed == null && (busy == null || (onFlag && flagMove));
                    sl.interactable = movable;
                    if (!movable) srow.gameObject.AddComponent<CanvasGroup>().alpha = 0.45f; // 못 끄는 슬라이더는 흐리게 (예전 사본 깃발 포함)
                }
                var body = listed != null ? HireRules.UnitOf(listed) : troopUnit; // 등록 사본의 훈련 · 사기
                string qualityText = body == null ? ctx.T("ui.merc.training", HireText.TrainingPct(listed.TrainingRaw)) : null;
                if (qualityText == null) { var t = Cards.InfoOf(ctx, body); qualityText = ctx.T("ui.unit.quality", t.TrainingPct, t.Morale); }
                var quality = Ui.Label(Span(row, "Quality", InfoX, 0f, 108f, 36f), qualityText, 23, TextAnchor.MiddleLeft, Palette.TextDim);
                quality.raycastTarget = false;
                Ui.Fill(quality.rectTransform);
            }

            if (pick != null)
            {
                // 고르기 모드: 카드 전체를 덮는 투명 단추 (안의 병종 줄 · 띠는 안 눌림)
                var ov = Ui.Fill(Ui.Rect(card, "Pick"));
                var oi = ov.gameObject.AddComponent<Image>();
                oi.color = new Color(0f, 0f, 0f, 0f);
                var ob = ov.gameObject.AddComponent<Button>();
                ob.targetGraphic = oi;
                ob.onClick.AddListener(() => { Sfx.Play("click", 0.5f); pick(); });
                merc?.Foot?.Invoke(Span(card, "Foot", Gutter, 24f, FormTop, PriceH)); // 덮개 위에: 아래 줄의 단추는 따로 눌림
                return card;
            }
            if (listed != null && hired == null)
            {
                // 진형 자리에 값 · 이력
                var foot = Span(card, "Price", Gutter, 24f, FormTop, PriceH);
                var back = Ui.Background(foot, Palette.PictureBack);
                back.sprite = UiShapes.Rounded(12); back.type = Image.Type.Sliced; back.raycastTarget = false;
                var price = Icons.Value(ctx, foot, listed.PayWith, listed.Price.ToString("N0"), 42, 29);
                price.anchorMin = Vector2.zero; price.anchorMax = Vector2.one; price.offsetMin = new Vector2(18f, 0f); price.offsetMax = Vector2.zero;
                var past = Ui.Label(foot, HireText.Short(ctx, listed), 24, TextAnchor.MiddleRight, Palette.TextDim);
                past.raycastTarget = false;
                Ui.Fill(past.rectTransform); past.rectTransform.offsetMax = new Vector2(-20f, 0f);
                return card;
            }
            if (hired != null ? merc.OnFormation == null : troopUnit == null || merc != null) return card; // 진형은 부대를 편성한 다음에 · 용병 등록에는 진형 없음

            // 3) 진형 줄: 아이콘 버튼 (테스트 탭과 같은 꼴), 늘 가로 스크롤 · 고른 것 초록 · 어울림 ★ · 안 배운 것 흐리게, 고르면 그 자리에서 색만 (스크롤 그대로)
            string now = hired != null ? merc.Formation : unit?.Formation;
            string suitFor = hired != null ? RetiredTroops.Of(hired.TroopType) : troopUnit.TroopType;
            var strip = Ui.HScrollRow(Span(card, "FormBox", Gutter, 16f, FormTop, FormH), "Forms", FormH, 8, 2);
            Ui.Fill((RectTransform)strip.parent.parent);
            var chips = new List<(string id, Button b)>();
            foreach (var fid in FormOrder(ctx))
            {
                string id = fid;
                bool learned = FormationAccess.Knows(ctx.Defs, ctx.State, id);
                var fb = Ui.Button(strip, "", null, 96, id == now ? Palette.ButtonActive : Palette.Button, 24);
                Ui.Size(fb, 96, 116).flexibleWidth = 0;
                FormationIcon.Add(fb.transform, Crowd(ctx, id), new Color(0.85f, 0.18f, 0.16f), 56f, 5f);
                if (learned && GeneralUnits.Suits(ctx.Defs, suitFor, id))
                {
                    var star = Ui.Label(fb.transform, "★", 22, TextAnchor.MiddleCenter, new Color(0.8f, 0.6f, 0.15f));
                    star.raycastTarget = false;
                    star.rectTransform.anchorMin = star.rectTransform.anchorMax = star.rectTransform.pivot = new Vector2(1f, 1f);
                    star.rectTransform.sizeDelta = new Vector2(30, 30);
                    star.rectTransform.anchoredPosition = new Vector2(-2f, -2f);
                }
                if (!learned)
                {
                    var g2 = fb.gameObject.AddComponent<CanvasGroup>();
                    g2.alpha = 0.35f;
                }
                chips.Add((id, fb));
                fb.onClick.AddListener(() =>
                {
                    if (busy != null && !onFlag) { Blocked(); return; }
                    if (!learned) { Toast.Show(ctx.T("ui.unit.formLocked", ctx.Defs.Formations.TryGetValue(id, out var fd) ? ctx.T(fd.NameKey) : id), bad: true); return; }
                    string fname = ctx.Defs.Formations.TryGetValue(id, out var fd2) ? ctx.T(fd2.NameKey) : id;
                    void Done()
                    {
                        foreach (var (cid, cb) in chips) Ui.Recolor(cb, cid == id ? Palette.ButtonActive : Palette.Button);
                        Toast.Show(ctx.T(onFlag ? "ui.unit.formSetFlag" : "ui.unit.formSet", fname));
                    }
                    if (hired != null) { if (merc.OnFormation(id)) Done(); return; }
                    if (onFlag)
                    {
                        // 깃발 수비 사본 먼저 (서버), 되면 집 부대 기록도 같은 진형으로
                        FlagFormation(ctx, gid, id, ok => { if (!ok) return; ctx.Do(PlayerActionRunner.SetUnitFormation(gid, id)); Done(); redraw?.Invoke(); });
                        return;
                    }
                    if (!ctx.Do(PlayerActionRunner.SetUnitFormation(gid, id))) { Toast.Show(ctx.T("ui.unit.failed"), bad: true); return; }
                    Done();
                    head?.OnFormation?.Invoke();
                });
            }
            Ui.MoreHint((RectTransform)strip.parent.parent, FormH, Palette.Card);
            return card;
        }

        /// <summary>그 장수가 나가 있는 내 깃발 (영토 목록에서, 없으면 null).</summary>
        internal static TerritoryOwner FlagOf(GameContext ctx, string gid)
        {
            var known = TerritoryTabView.Known;
            if (known == null) return null;
            foreach (var o in known.Values)
                if (o != null && o.OwnerAccountId == ctx.AccountId && TerritoryFlags.GeneralsOf(o).Contains(gid)) return o;
            return null;
        }

        /// <summary>
        /// 깃발 인원 옮기기 (R-194 · R-195, 2026-12-06 사용자 "드래그로 줄이면 집 예비로, 늘리면 충원처럼"): 행동 flag.troops(새 값 − 지금)를 올리고,
        /// 받아들여지면 기기의 깃발 목록도 서버와 같은 계산(SetTroops)으로 바꿔 다시 그림. 거절되면 서버 세이브로 돌아감.
        /// </summary>
        internal static void MoveFlagTroops(GameContext ctx, TerritoryOwner flag, string gid, string uid, long before, long after, System.Action redraw)
        {
            if (flag == null || after == before) return;
            if (!ctx.Do(PlayerActionRunner.FlagTroops(flag.RegionId, gid, uid, after - before))) { Toast.Show(ctx.T("ui.unit.failed"), bad: true); redraw?.Invoke(); return; }
            var end = Loading.Begin();
            ctx.Flush(r =>
            {
                end();
                if (r != null && r.Outcome == SyncOutcomes.Rejected) { Toast.Show(ctx.T("ui.unit.failed"), bad: true); redraw?.Invoke(); return; }
                TerritoryFlags.SetTroops(ctx.Defs, flag, gid, after);
                Toast.Show(after > before ? ctx.T("ui.unit.refilled", (after - before).ToString("N0")) : ctx.T("ui.unit.returned", (before - after).ToString("N0")));
                redraw?.Invoke();
            });
        }

        /// <summary>
        /// 깃발에 나간 장수의 진형 바꾸기 (R-191): 그 장수가 있는 내 깃발의 수비 사본 진형을 서버에 저장 (수비진형 저장과 같은 입구, 판은 지금 서버 판 그대로 실어 보냄).
        /// 되면 깃발 목록을 새 깃발로 바꾸고 done(true).
        /// </summary>
        internal static void FlagFormation(GameContext ctx, string gid, string formation, System.Action<bool> done)
        {
            var flag = FlagOf(ctx, gid);
            if (flag == null) { Toast.Show(ctx.T("ui.unit.failed"), bad: true); done(false); return; }
            var end = Loading.Begin();
            var req = new FlagBoardRequest { FlagKey = flag.RegionId, Board = flag.Defense?.Board ?? new DefenseBoard(), Formations = new Dictionary<string, string> { [gid] = formation } };
            ctx.SetFlagBoard(req, r =>
            {
                end();
                if (r == null) { Toast.Error(ctx, ctx.T("ui.hire.failed")); done(false); return; }
                if (!r.Ok) { Toast.Error(ctx, ctx.T("ui.terr.plant." + r.Reason)); done(false); return; }
                if (r.Flag != null && TerritoryTabView.Owners != null) TerritoryTabView.Owners[r.Flag.RegionId] = r.Flag;
                done(true);
            });
        }

        /// <summary>
        /// 병종 · 인원 판 (아래에서 올라옴): 병종 미니 카드(그 장수가 쓸 수 있는 남은 인원)에서 고르고, − 인원 + [최대](통솔 한도 · 남은 인원까지), [정하기].
        /// 판은 두고 안만 다시 그린다.
        /// </summary>
        private static void TroopSheet(GameContext ctx, RectTransform root, string gid, System.Action redraw)
        {
            var now = GeneralUnits.Of(ctx.State, gid);
            long cap = GeneralUnits.Cap(ctx.Defs, ctx.State, gid);
            string pick = now?.UnitId;
            if (pick == null || ctx.State.FindUnit(pick) == null)
            {
                long best = 0;
                foreach (var u in ctx.State.Units) { long l = GeneralUnits.Left(ctx.State, gid, u.UnitId); if (l > best) { best = l; pick = u.UnitId; } }
            }
            long Most(string unitId) => System.Math.Min(cap, GeneralUnits.Left(ctx.State, gid, unitId));
            long count = pick != null ? (now?.UnitId == pick ? now.Troops : Most(pick)) : 0;
            var overlay = root.parent as RectTransform ?? root;
            var (content, close) = Ui.BottomSheet(overlay, ctx.T("ui.unit.sheetTitle", ctx.GeneralName(gid)), 520);
            Ui.Column(content, 14, 0);
            void Fill()
            {
                for (int i = content.childCount - 1; i >= 0; i--) { var old = content.GetChild(i).gameObject; old.SetActive(false); UnityEngine.Object.Destroy(old); }
                var row = Ui.HScrollRow(content, "Pick", 190, 10, 4);
                foreach (var u in ctx.State.Units)
                {
                    if (u.Troops <= 0) continue;
                    string uid = u.UnitId;
                    long m = Most(uid);
                    var b = Ui.MiniCard(ctx, row, u.TroopType, null, FormationTabView.TroopName(ctx, u.TroopType), m.ToString("N0"),
                        m > 0 || uid == pick ? Ui.MiniState.Normal : Ui.MiniState.Dim,
                        () => { if (Most(uid) <= 0) return; pick = uid; count = now?.UnitId == uid ? System.Math.Min(now.Troops, Most(uid)) : Most(uid); Fill(); });
                    if (uid == pick) { var o = b.gameObject.AddComponent<Outline>(); o.effectColor = Palette.ButtonActive; o.effectDistance = new Vector2(5, -5); } // 고른 병종
                }
                if (pick == null) { Ui.Hint(content, ctx.T("ui.unit.noTroops"), 60); Ui.SecondaryButton(content, ctx.T("ui.common.close"), close, 100, 28); return; }
                long most = Most(pick);
                Ui.AmountSlider(content, ctx.T("ui.unit.count"), count, 1, most, FormationTabView.Step, v => count = v); // 슬라이더 (2026-12-01 사용자: 인원 고르기 모두 같이)
                var btns = Ui.Row(content, "Buttons", 100, 16);
                Ui.SecondaryButton(btns, ctx.T("ui.formation.autoAll"), () =>
                {
                    bool done = ctx.Do(PlayerActionRunner.AutoUnit(gid)); // 남은 병력 최다 + 어울리는 진형 (R-174)
                    close();
                    if (!done) Toast.Show(ctx.T("ui.unit.noTroops"), bad: true);
                    redraw();
                }, 100, 28);
                Ui.SecondaryButton(btns, ctx.T("ui.common.cancel"), close, 100, 28);
                Ui.PrimaryButton(btns, ctx.T("ui.unit.ok"), () =>
                {
                    bool ok = ctx.Do(PlayerActionRunner.AssignUnit(gid, pick, count, now?.Formation));
                    close();
                    if (!ok) Toast.Show(ctx.T("ui.unit.failed"), bad: true);
                    redraw();
                }, 100, 30);
            }
            Fill();
        }
    }
}
