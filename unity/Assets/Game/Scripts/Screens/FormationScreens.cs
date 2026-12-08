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
        private sealed class Host { public FormationEditor Editor; public System.Action Redraw; }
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
            var onFlags = TerritoryTabView.Owners != null ? TerritoryFlags.GeneralsOnFlags(TerritoryTabView.Owners, ctx.AccountId) : new HashSet<string>();

            // ---- 고정 머리: 제목 [자동 편성] · 군단 탭 [1군단][2군단]…[+ 추가] · 전용 지형 (R-175) ----
            var top = Ui.HeaderRow(header, ctx.T("ui.seg.formation"), ctx.T("ui.army.unitsOf", ed.Draft.Count, rank.Corps));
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
                        Ui.Confirm(root, ctx.T("ui.army.removeTitle", armyName), ctx.T("ui.army.removeBody"), ctx.T("ui.army.removeGo"), () =>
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
        private static List<string> Board(GameApp app, RectTransform root, RectTransform body, RectTransform boardButtons)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            var rank = Army.Rank(ctx.Defs, ctx.State);
            var onFlags = GeneralFilter.OnFlags(ctx);
            if (_sel >= ed.Draft.Count) _sel = -1;
            if (_spot.HasValue && (ed.Draft.Exists(c => c.BoardRow == _spot.Value.row && c.BoardCol == _spot.Value.col) || ed.Draft.Count >= rank.Corps)) _spot = null;
            if (_sel < 0 && ed.Draft.Count > 0) { _sel = ed.Draft.FindIndex(c => c.Commander); if (_sel < 0) _sel = 0; }
            // 자리가 없는 군단(예전 편성 · 새 군단)은 기본 자리부터 채워 보인다 (앞 가운데 → 가운데 왼 · 오른 → …)
            var spots = new[] { (0, 1), (1, 0), (1, 2), (0, 0), (0, 2), (2, 1), (1, 1), (2, 0), (2, 2) };
            for (int i = 0; i < ed.Draft.Count; i++)
                if (!ed.Draft[i].BoardRow.HasValue || !ed.Draft[i].BoardCol.HasValue)
                    foreach (var sp in spots)
                        if (!ed.Draft.Exists(c => c.BoardRow == sp.Item1 && c.BoardCol == sp.Item2)) { ed.SetBoard(i, sp.Item1, sp.Item2); break; }

            // ---- 부대 줄 (R-175, 2026-11-30 사용자: [부대]의 병력 줄처럼 판 위에 장수 부대들) ----
            UnitRow(app, body, onFlags);

            // ---- 3 × 3 판 ----
            var targets = new DropTargets<(int row, int col)>();
            var cells = Ui.DropGrid(body, 3, 3, 336, 236, ctx.T("ui.board.front"));
            {
                // 판 머리줄: 왼쪽 "▲ 방향", 오른쪽 [전용 ▾] [자동 편성]
                var board = (RectTransform)cells[0, 0].parent;
                var hl = board.Find("Header")?.GetComponentInChildren<Text>();
                if (hl != null) { hl.alignment = TextAnchor.MiddleLeft; hl.rectTransform.offsetMin = new Vector2(22f, hl.rectTransform.offsetMin.y); }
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
                    if (ed.Draft.Exists(c => c.BoardRow == r && c.BoardCol == k)) continue;
                    EmptyCell(app, cells[r, k], ctx.T("ui.board.spot." + r + k), ed.Draft.Count < rank.Corps, _spot == (row, col), () =>
                    {
                        if (ed.Draft.Count >= rank.Corps) { Toast.Show(ctx.T("ui.board.fullMax", ed.Draft.Count, rank.Corps), bad: true); return; }
                        bool again = _spot == (row, col);
                        _spot = again ? null : (row, col); // 다시 누르면 취소
                        _openPicker = !again; // 고른 칸 표시 + 장수 고르기 판 (2026-12-06 사용자 "장수 고르기도 지금 카드 그대로")
                        Show(app);
                    });
                }
            var errors = ed.Errors();
            for (int i = 0; i < ed.Draft.Count; i++)
            {
                var c = ed.Draft[i];
                var cell = cells[Mathf.Clamp(c.BoardRow ?? 0, 0, 2), Mathf.Clamp(c.BoardCol ?? 0, 0, 2)];
                bool warn = errors.Exists(e => e.Contains("'" + c.GeneralId + "'"));
                CorpsCell(app, root, cell, i, warn, targets, onFlags.Contains(c.GeneralId));
            }
            if (_spot.HasValue) Ui.Hint(body, Ui.Colored(ctx.T("ui.army.pickHint", ctx.T("ui.board.spot." + _spot.Value.row + _spot.Value.col)), Palette.Good), 54);
            else Ui.Hint(body, ctx.T("ui.army.boardHint"), 54);

            // ---- 고른 군단: 군단 칸을 누르면 아래에서 올라오는 판 (판을 가리지 않게, 2026-11-28 캡처) ----
            if (_openSheet && _sel >= 0 && _sel < ed.Draft.Count) SelectedSheet(app, root, _sel);
            else if (_openPicker && _spot.HasValue) SpotPicker(app, root);
            _openPicker = false;
            _openSheet = false;
            if (ed.Draft.Count == 0) Ui.Hint(body, ctx.T("ui.army.newHint"), 50);
            if (ed.Draft.Exists(c => onFlags.Contains(c.GeneralId) || Out(ctx, c))) Ui.Hint(body, ctx.T("ui.army.onFlagHint"), 50);
            if (errors.Count > 0) Ui.ErrorLine(body, errors[0] + (errors.Count > 1 ? ctx.T("ui.formation.moreErrors", errors.Count - 1) : ""), 60);
            return errors;
        }

        /// <summary>
        /// 출진 편성 (2026-12-06 사용자 "군단 편성 이부분 활용, 출진 편성으로 이름만"): 공격 준비 화면이 군단 판(라디오 전체 · 출진 가능 · 출진 불가 · 장수 줄 · 3×3 판 · 고른 군단 판)을 그대로 쓴다.
        /// 편집은 출진판 사본(ed)에만 — 저장 · 되돌리기 · 전용 지형 없음, [자동 편성]만 (R-186). 바꾸면 redraw (그 화면 다시 그리기).
        /// </summary>
        internal static void SortieBoard(GameApp app, RectTransform root, RectTransform body, FormationEditor ed, System.Action redraw)
        {
            if (_host?.Editor != ed) { _sel = -1; _spot = null; _openSheet = false; _openPicker = false; }
            _host = new Host { Editor = ed, Redraw = redraw };
            ed.RefreshFromUnits(); // [부대]에서 바꾼 것 (R-174)
            var boardButtons = Ui.Rect(body, "BoardButtons");
            boardButtons.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var bbh = boardButtons.gameObject.AddComponent<HorizontalLayoutGroup>();
            bbh.spacing = 10; bbh.childAlignment = TextAnchor.MiddleRight; bbh.childControlWidth = bbh.childControlHeight = true; bbh.childForceExpandWidth = bbh.childForceExpandHeight = false;
            Ui.Size(Ui.SecondaryButton(boardButtons, app.Context.T("ui.formation.autoAll"), () => { ed.AutoFill(); _sel = -1; _spot = null; Show(app); }, 46, 24), 46, 160).flexibleWidth = 0;
            Board(app, root, body, boardButtons);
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

        /// <summary>
        /// 부대 줄 (R-175): 장수마다 미니 카드 (초상 · 이름 · 병종 인원). 판에 있으면 흐리게 + "배치", 깃발에 나가 있으면 "파견 중" 띠, 다침 · 포로면 그 상태 띠.
        /// 누르면: 판에 있으면 그 군단 판을 열고, 없으면 첫 빈 칸에 놓는다 (자리 차례는 기본 자리 차례).
        /// </summary>
        private static void UnitRow(GameApp app, RectTransform body, HashSet<string> onFlags)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            bool sortie = _host != null;
            GeneralFilter.Radios(ctx, body, () => Show(app), sortie); // ○ 전체 ● 편성 가능 ○ 편성 불가 (2026-12-06 사용자, 이 줄에만) · 출진 편성이면 출진 가능 · 출진 불가
            var row = Ui.HScrollRow(body, "Units", 176, 10, 6);
            int shown = 0;
            foreach (var g in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals)) // 나 먼저 (R-182)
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
                Ui.MiniCard(ctx, row, null, gid, ctx.GeneralName(gid), value, at >= 0 || !deploy || noTroop ? Ui.MiniState.Dim : Ui.MiniState.Normal, () =>
                {
                    if (at >= 0 && _spot.HasValue) { ed.SetBoard(at, _spot.Value.row, _spot.Value.col); _sel = at; _spot = null; Show(app); return; } // 판에 있는 장수 = 고른 빈 칸으로 옮김
                    if (at >= 0) { _sel = at; _openSheet = true; Show(app); return; }
                    // 편성 불가 = 깃발 파견 중 · 포로 · 병종 없음 (2026-12-06 사용자 "파견 나간 부대는 편성 불가"). 다친 장수는 판에 둠 (R-190, 출진할 때 빠짐)
                    if (flag || g.Status == GeneralStatus.Captured) { Toast.Show(ctx.T("ui.unit.busy", status), bad: true); return; }
                    if (!ed.HasUnit(gid)) { Toast.Show(ctx.T("ui.formation.needUnit", ctx.GeneralName(gid)), bad: true); return; }
                    PlaceGeneral(app, gid, false);
                }, null, status, band, 156, 170);
            }
            if (shown == 0) Ui.Size(Ui.Label(row, ctx.T("ui.filter.none"), 24, TextAnchor.MiddleLeft, Palette.TextDim), 170, 600);
            Ui.MoreHint((RectTransform)row.parent.parent, 176, Palette.Background);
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
                    PlaceGeneral(app, gid, false);
                }));
            }
            GeneralPicker.Open(ctx, root, ctx.T("ui.army.pickTitle", ctx.T("ui.board.spot." + spot.row + spot.col)), items);
        }

        /// <summary>부대 카드 누름: 고른 빈 칸이 있으면 그 칸, 없으면 첫 빈 칸(기본 자리 차례)에 그 장수 군단을 놓는다. 판이 차면 알림.</summary>
        private static void PlaceGeneral(GameApp app, string gid, bool onFlag)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            var spots = _spot.HasValue ? new[] { _spot.Value } : new[] { (0, 1), (1, 0), (1, 2), (0, 0), (0, 2), (2, 1), (1, 1), (2, 0), (2, 2) };
            _spot = null;
            foreach (var sp in spots)
            {
                if (ed.Draft.Exists(c => c.BoardRow == sp.Item1 && c.BoardCol == sp.Item2)) continue;
                var made = ed.AddCorps(gid);
                if (made == null) break;
                int index = ed.Draft.Count - 1;
                ed.SetBoard(index, sp.Item1, sp.Item2);
                if (made.Picks.Count == 0) ed.AutoFillCorps(index);
                _sel = index;
                if (onFlag) Toast.Show(ctx.T("ui.army.onFlagHint"));
                Show(app);
                return;
            }
            Toast.Show(ctx.T("ui.board.fullMax", ed.Draft.Count, ed.MaxCorps), bad: true);
        }

        private static RankDef NextRankWith(GameContext ctx, System.Func<RankDef, bool> pred)
        {
            foreach (var r in ctx.Defs.Campaign.Ranks) if (r.MinLevel > ctx.State.LordLevel && pred(r)) return r;
            return null;
        }

        /// <summary>빈 칸: 아군 색 아주 옅게 + 얇은 테두리, 가운데 + (군단을 더 만들 수 없으면 흐리게), 위에 자리 이름. 고른 칸 = 초록 바탕 · 굵은 초록 테두리 · "장수 고르기".</summary>
        private static void EmptyCell(GameApp app, RectTransform cell, string spot, bool canAdd, bool picked, System.Action tap)
        {
            var team = picked ? Palette.Good : Palette.Ally;
            var img = cell.GetComponent<Image>();
            if (img != null) img.color = new Color(team.r, team.g, team.b, picked ? 0.18f : canAdd ? 0.10f : 0.05f);
            var ring = Ui.Fill(Ui.Rect(cell, "Ring"));
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(12, picked ? 6 : 3); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
            ri.color = new Color(team.r, team.g, team.b, picked ? 1f : canAdd ? 0.35f : 0.15f);
            var sp = Ui.Label(Ui.Place(Ui.Rect(cell, "Spot"), 10, 6, 300, 28), spot, 18, TextAnchor.MiddleLeft, picked ? Palette.Good : Palette.TextDim);
            Ui.Fill(sp.rectTransform);
            var plus = Ui.Label(cell, picked ? app.Context.T("ui.army.pickGeneral") : "+", picked ? 26 : 64, TextAnchor.MiddleCenter, new Color(team.r, team.g, team.b, canAdd ? 0.8f : 0.3f));
            if (picked) plus.fontStyle = FontStyle.Bold;
            Ui.Fill(plus.rectTransform);
            plus.raycastTarget = false;
            var b = cell.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); tap(); });
        }

        /// <summary>
        /// 판의 군단 칸 (2026-12-01 사용자 "카드가 왜이래" → 다시 짬): 위 = 초상 · ★이름 · 자리 역할, 아래 = [병종 그림] · 병종 이름 · 인원(굵게) · 오른쪽 아래 진형 아이콘.
        /// 고른 칸은 바탕을 바꾸지 않고 초록 테두리만. 통솔 한도("/ 14,030")는 [부대]에서만 보인다. 누르면 고름, 끌면 옮김 (판 밖 = 빼기).
        /// </summary>
        /// <summary>출전 불가 장수 · 병력 0 군단 (판에는 남고 출진에서 빠짐, R-190).</summary>
        private static bool Out(GameContext ctx, CorpsComposition c)
        {
            var g = ctx.State.FindGeneral(c.GeneralId);
            if (g != null && !GeneralStatus.CanDeploy(g.Status)) return true;
            long t = 0; foreach (var p in c.Picks) t += p.Troops;
            return t <= 0;
        }

        private static void CorpsCell(GameApp app, RectTransform root, RectTransform cell, int index, bool warn, DropTargets<(int row, int col)> targets, bool onFlag)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            var c = ed.Draft[index];
            bool sel = index == _sel && !_spot.HasValue;
            bool commander = c.Commander || (index == 0 && !ed.Draft.Exists(x => x.Commander));
            var card = Ui.Rect(cell, "Corps");
            Ui.Fill(card);
            var bg = Ui.Background(card, Palette.Card);
            Ui.Round(bg);
            var btn = card.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(() => { Sfx.Play("click", 0.5f); _sel = index; _spot = null; _openSheet = true; Show(app); });

            // 위 줄: 초상 · ★ 이름 · 역할
            var prBox = Ui.Place(Ui.Rect(card, "PortraitBox"), 8, 6, 48, 48);
            var pr = new Portrait(prBox, 46);
            pr.Rect.anchorMin = pr.Rect.anchorMax = new Vector2(0.5f, 0.5f);
            pr.Rect.sizeDelta = new Vector2(46f, 46f);
            pr.Show(c.GeneralId, ctx.GeneralName(c.GeneralId), Palette.Ally);
            var n = Ui.Label(Stretch(card, "Name", 62, 6, 90, -54), (commander ? "★ " : "") + ctx.GeneralName(c.GeneralId), 24);
            n.fontStyle = FontStyle.Bold;
            Ui.Fill(n.rectTransform);
            var role = Ui.Label(Stretch(card, "Role", -100, 6, 10, -54, rightBox: true), ctx.T("role." + Army.RoleOf(c)), 19, TextAnchor.MiddleRight, Palette.TextDim);
            Ui.Fill(role.rectTransform);

            // 아래 (2026-12-01 캡처: 그림 우물 안에 그림 상자가 또 보여 고침): 왼쪽 = 병종 그림 (그림 자체가 움푹한 칸),
            // 오른쪽 = 병종 이름 · 인원(굵게), 오른쪽 아래 = 진형 아이콘
            var pick = c.Picks.Count > 0 ? c.Picks[0] : null;
            var u = pick != null ? ctx.State.FindUnit(pick.UnitId) : null;
            string troopType = u?.TroopType ?? pick?.UnitId;
            RectTransform picBox = null;
            if (troopType != null)
            {
                picBox = Ui.TroopPicture(ctx, card, troopType, 132);
                Ui.Place(picBox, 8, 60, 132, 132);
            }
            var tn = Ui.Label(Ui.Place(Ui.Rect(card, "Troop"), 150, 66, 176, 32), troopType == null ? ctx.T("ui.formation.noTroop") : TroopName(ctx, troopType) + (pick != null && pick.Hired ? " " + ctx.T("ui.formation.hired") : ""), 22, TextAnchor.MiddleLeft, troopType == null ? Palette.Bad : Palette.TextDim);
            Ui.Fill(tn.rectTransform);
            long troops = ed.Troops(index), cap = ed.Cap(index);
            var cnt = Ui.Label(Ui.Place(Ui.Rect(card, "Count"), 150, 98, 176, 48), troops.ToString("N0"), 34, TextAnchor.MiddleLeft, troops > cap ? Palette.Bad : Palette.Text);
            cnt.fontStyle = FontStyle.Bold;
            Ui.Fill(cnt.rectTransform);
            ctx.Defs.Formations.TryGetValue(c.Formation ?? "", out var fdef);
            var ic = FormationIcon.Add(card, fdef?.Crowd ?? "line", Palette.Enemy, 44f, 3f);
            ic.anchorMin = ic.anchorMax = new Vector2(1f, 1f); // 인원 숫자와 같은 줄 오른쪽 (2026-12-01 사용자)
            ic.pivot = new Vector2(1f, 0.5f);
            ic.anchoredPosition = new Vector2(-10f, -122f);

            if (sel || warn)
            {
                var ring = Ui.Fill(Ui.Rect(card, "SelRing"));
                var ri = ring.gameObject.AddComponent<Image>();
                ri.sprite = UiKit.Ring(Mathf.Max(4, Mathf.RoundToInt(UiStyle.CornerRadius)), 5); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
                ri.color = warn ? Palette.Bad : Palette.Good;
            }
            // 못 나가는 군단 (판에는 남고 출진에서 빠짐): 파견 중 (R-175) · 부상 · 포로 · 병력 없음 (R-190, 2026-12-06 사용자 "병사가 0이면 회색 처리")
            var gst = ctx.State.FindGeneral(c.GeneralId);
            long tsum = 0; foreach (var p in c.Picks) tsum += p.Troops;
            bool hurt = gst != null && !GeneralStatus.CanDeploy(gst.Status);
            string outText = onFlag ? ctx.T("ui.army.onFlag") : hurt ? ctx.T("ui.generals." + gst.Status) : tsum <= 0 ? ctx.T("ui.sortie.noTroops") : null;
            if (outText != null)
            {
                card.gameObject.AddComponent<CanvasGroup>().alpha = 0.6f;
                var band = Stretch(card, "OnFlag", 0, -34, 0, 0, bottomRow: true);
                band.gameObject.AddComponent<Image>().color = onFlag ? Palette.Seal : hurt ? Cards.StatusColor(gst.Status) : Palette.TextDim;
                var bt = Ui.Label(band, outText, 20, TextAnchor.MiddleCenter, Ui.OnAccent);
                bt.fontStyle = FontStyle.Bold;
                Ui.Fill(bt.rectTransform);
            }
            foreach (var gph in card.GetComponentsInChildren<Graphic>()) if (gph != bg) gph.raycastTarget = false;
            var d = card.gameObject.AddComponent<DragItem>();
            d.Payload = "c|" + index;
            d.GhostParent = root;
            d.Dropped += (pl, screen) =>
            {
                if (targets.Find(screen, out var to)) ed.SetBoard(index, to.row, to.col);
                else { ed.RemoveCorps(index); _sel = -1; _spot = null; } // 판 밖 = 빼기
                Show(app);
            };
        }

        /// <summary>
        /// 칸 안 자리 (칸 크기를 따라감): 기본은 위쪽 줄 — 왼쪽 left · 위 top에서 높이 -bottom(음수면 높이)만큼, 오른쪽 right 여백.
        /// bottom=true면 아래쪽 줄 (top = -높이, bottom = 아래 여백). right=true면 오른쪽에 붙은 칸 (left = -너비).
        /// 둘 다 아니고 bottom ≥ 0이면 위 top · 아래 bottom 여백으로 늘어난다.
        /// </summary>
        private static RectTransform Stretch(RectTransform parent, string name, float left, float top, float right, float bottom, bool bottomRow = false, bool rightBox = false)
        {
            var rt = Ui.Rect(parent, name);
            if (bottomRow)
            {
                rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(1f, 0f); rt.pivot = new Vector2(0.5f, 0f);
                rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, bottom - top);
            }
            else if (rightBox)
            {
                rt.anchorMin = new Vector2(1f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(1f, 1f);
                rt.sizeDelta = new Vector2(-left, -bottom); rt.anchoredPosition = new Vector2(-right, -top);
            }
            else if (bottom < 0)
            {
                rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0.5f, 1f);
                rt.offsetMin = new Vector2(left, -top + bottom); rt.offsetMax = new Vector2(-right, -top);
            }
            else
            {
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
            }
            return rt;
        }

        /// <summary>
        /// 고른 군단 판 (아래에서 올라옴, R-174 — 2026-12-06 공용 부대 판 <see cref="CorpsSheet"/>): [장수 ▾] · ★ 총대장 / [부대] 탭과 같은 장수 부대 카드 (병종 · 인원 · 진형을 그 자리에서) / [빼기] [닫기].
        /// </summary>
        private static void SelectedSheet(GameApp app, RectTransform root, int index)
        {
            var ctx = app.Context;
            var ed = Ed(ctx);
            var c = ed.Draft[index];
            bool commander = c.Commander || (index == 0 && !ed.Draft.Exists(x => x.Commander));
            void Reopen() { _openSheet = true; Ui.KeepSheet(); Show(app); } // 판은 그 자리에 (다시 튀어 오르지 않게)
            CorpsSheet.Open(ctx, root, new CorpsSheetSpec
            {
                Title = ctx.T("ui.formation.selected", ctx.T("ui.board.spot." + c.BoardRow + c.BoardCol)),
                OnChanged = Reopen, // 카드에서 부대 · 진형 바꿈 · 바로 치료 (R-189) → 판 다시 열기
                GeneralId = c.GeneralId,
                Commander = commander,
                OnCommander = () => { ed.SetCommander(index); Reopen(); },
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
                OnRemove = () => { ed.RemoveCorps(index); _sel = -1; _spot = null; Show(app); },
            }, c);
        }

        private static void Save(GameApp app)
        {
            var ctx = app.Context;
            var ed = ctx.Formation;
            if (ed.Errors().Count == 0 && ctx.Do(PlayerActionRunner.SaveFormation(ed.Situation, ed.Draft))) { ctx.DiscardFormationDraft(); Toast.Show(ctx.T("ui.formation.saved")); }
            app.ShowMain("formation");
        }

        // ---- 나갈 때 확인 (ILeaveGuard) ----
        public bool HasUnsaved(GameApp app) => app.Context.Formation.Changed() && app.Context.Formation.HasPreset;
        public void SaveForLeave(GameApp app) { var ed = app.Context.Formation; if (ed.Errors().Count == 0) app.Context.Do(PlayerActionRunner.SaveFormation(ed.Situation, ed.Draft)); app.Context.DiscardFormationDraft(); BoardOpen = false; }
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

    /// <summary>군단 하나 편집: 장수·진형·역할, 소부대 칸 6개.</summary>
    public sealed class CorpsEditScreen : GameScreen
    {
        private readonly int _index;
        public CorpsEditScreen(int index) { _index = index; }

        public override void Build()
        {
            var ed = Ctx.Formation;
            if (_index >= ed.Draft.Count) { App.ShowMain("formation"); return; }
            var c = ed.Draft[_index];
            var (header, body, footer, _) = Ui.TitledPage(Root, T("ui.formation.corpsTitle", _index + 1), () => App.ShowMain("formation"), Ui.ButtonHeight + 28, infoGap: false);
            long troops = ed.Troops(_index), cap = ed.Cap(_index);
            Ui.Label(header, T("ui.formation.troopsLine", Ui.Colored(troops.ToString("N0"), troops > cap ? Palette.Bad : Palette.Good), cap.ToString("N0")), Ui.FontSmall);

            // 장수: 출전 가능한 장수를 차례로 (다른 군단 장수면 맞바꿈)
            var generals = new List<string>();
            foreach (var g in Ctx.State.Generals) if (GeneralStatus.CanDeploy(g.Status)) generals.Add(g.GeneralId);
            Cycle(body, T("ui.formation.general", Ctx.GeneralName(c.GeneralId)), generals, c.GeneralId, v => ed.SetGeneral(_index, v));
            Cycle(body, T("ui.formation.formation", FormationTabView.FormationName(Ctx, c.Formation)), FormationAccess.Known(Ctx.Defs, Ctx.State), c.Formation, v => ed.SetFormation(_index, v));
            Cycle(body, T("ui.formation.role", T("role." + c.Role)), new List<string>(FormationEditor.Roles), c.Role, v => ed.SetRole(_index, v));

            // 병종 칸 (army-v2.md 4장, 07 시안 전 임시 화면): 칸마다 병종·인원, [−500][+500], 바꾸기. 계급의 칸 수까지 [+ 병종 칸]
            Ui.Label(body, T("ui.formation.picks", c.Picks.Count, ed.MaxPicks), Ui.FontBody);
            foreach (var pick in c.Picks.ToArray())
            {
                string unitId = pick.UnitId;
                var u = Ctx.State.FindUnit(unitId);
                long free = u == null ? 0 : u.Troops - ed.UsedElsewhere(_index, unitId);
                var pickRow = Ui.Row(body, "Pick", 96, 8);
                var name = Ui.Button(pickRow, (u == null ? unitId : FormationTabView.TroopName(Ctx, u.TroopType)) + "  " + pick.Troops.ToString("N0") + " / " + free.ToString("N0"),
                    () => App.Show(new UnitPickerScreen(_index, unitId)), 96, Palette.Card, 30);
                Ui.Size(name, flexibleWidth: 3);
                long cur = pick.Troops;
                Ui.Size(Ui.Button(pickRow, "−500", () => { ed.SetPick(_index, unitId, System.Math.Max(0, cur - 500)); App.Show(new CorpsEditScreen(_index)); }, 96, fontSize: 26), width: 150);
                Ui.Size(Ui.Button(pickRow, "+500", () => { ed.SetPick(_index, unitId, System.Math.Min(free, cur + 500)); App.Show(new CorpsEditScreen(_index)); }, 96, fontSize: 26), width: 150);
            }
            if (c.Picks.Count < ed.MaxPicks) Ui.Button(body, T("ui.formation.addPick"), () => App.Show(new UnitPickerScreen(_index, null)), 90, Palette.Card, 30);
            foreach (var e in ed.Errors()) Ui.Label(body, Ui.Colored(e, Palette.Bad), 24);

            Ui.Button(footer, T("ui.formation.removeCorps"), () => { ed.RemoveCorps(_index); App.ShowMain("formation"); }, color: Palette.Danger);
        }

        /// <summary>누를 때마다 다음 값으로.</summary>
        private void Cycle(Transform parent, string label, IReadOnlyList<string> values, string current, System.Action<string> set)
        {
            var b = Ui.Button(parent, label, () =>
            {
                if (values.Count == 0) return;
                int i = 0;
                for (int k = 0; k < values.Count; k++) if (values[k] == current) i = k;
                set(values[(i + 1) % values.Count]);
                App.Show(new CorpsEditScreen(_index));
            }, 96, fontSize: 30);
            Ui.SetEnabled(b, values.Count > 1);
        }
    }

    /// <summary>병종 칸에 넣을 병종 고르기 (army-v2.md 4장): 비우기 + 병종 묶음. 인원은 그 병종의 남은 인원과 장수 한도 남은 자리 중 작은 쪽.</summary>
    public sealed class UnitPickerScreen : GameScreen
    {
        private readonly int _index;
        /// <summary>바꿀 병종 칸의 병종 묶음 id (null = 새 칸).</summary>
        private readonly string _slot;
        public UnitPickerScreen(int index, string replaceUnitId) { _index = index; _slot = replaceUnitId; }

        public override void Build()
        {
            var ed = Ctx.Formation;
            var (_, list, _, _) = Ui.TitledPage(Root, T("ui.formation.pickTitle", _index + 1, _slot == null ? T("ui.formation.addPick") : FormationTabView.TroopName(Ctx, Ctx.State.FindUnit(_slot)?.TroopType)), () => App.ShowMain("formation"), infoGap: false);
            Ui.Button(list, T("ui.formation.clearSlot"), () => Pick(null), 90, Palette.Card, 30);
            foreach (var u in Ctx.State.Units)
            {
                string id = u.UnitId;
                int at = ed.CorpsOf(id);
                string where = at < 0 ? T("ui.formation.reserveUnit") : T("ui.formation.inCorps", at + 1, Ctx.GeneralName(ed.Draft[at].GeneralId));
                var b = Ui.Button(list, id + "  " + FormationTabView.TroopName(Ctx, u.TroopType) + "  " + u.Troops.ToString("N0") + "   " + Ui.Colored(where, Palette.TextDim),
                    () => Pick(id), 90, Palette.Card, 28);
                b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
            }
        }

        private void Pick(string unitId)
        {
            var ed = Ctx.Formation;
            if (_slot != null) ed.SetPick(_index, _slot, 0);
            if (unitId != null)
            {
                var u = Ctx.State.FindUnit(unitId);
                long free = u == null ? 0 : u.Troops - ed.UsedElsewhere(_index, unitId);
                long room = ed.Cap(_index) - ed.Troops(_index);
                ed.SetPick(_index, unitId, System.Math.Max(1, System.Math.Min(free, room)));
            }
            App.ShowMain("formation");
        }
    }

    /// <summary>새 부대 창설: 기본 병종 고르기 (formation.md 4.1). 병력 0으로 생기고 징병·모병으로 채운다.</summary>
    public sealed class CreateUnitScreen : GameScreen
    {
        public override void Build()
        {
            var troops = new TroopService(Ctx.Defs);
            var (header, list, _, _) = Ui.TitledPage(Root, T("ui.formation.createTitle"), () => App.ShowMain("formation"), infoGap: false);
            Ui.Label(header, T("ui.formation.createNote"), 28, TextAnchor.MiddleLeft, Palette.TextDim);
            foreach (var id in troops.CreatableTroopTypes())
            {
                string t = id;
                Ui.Button(list, FormationTabView.TroopName(Ctx, t), () =>
                {
                    Ctx.Do(PlayerActionRunner.CreateUnit(t));
                    App.ShowMain("formation");
                }, 110, Palette.Card, 34);
            }
        }
    }

    /// <summary>
    /// 장수 거르기 (2026-12-06 사용자): ○ 전체 ○ 편성 가능 ○ 편성 불가 라디오 — 군단 판 장수 줄에만 (부대 탭 · 고르기 판은 거르기 없음, 사용자). 고른 것은 앱이 켜져 있는 동안 남음.
    /// 편성 불가 = 판에 이미 있음 · 깃발에 파견 중 (사용자 "파견 나간 부대는 편성 불가") · 포로 · 병종 없음. 다친 장수는 편성 가능 (R-190, 출진할 때만 빠짐).
    /// </summary>
    internal static class GeneralFilter
    {
        /// <summary>0 = 전체, 1 = 편성 가능, 2 = 편성 불가.</summary>
        internal static int Mode;

        internal static HashSet<string> OnFlags(GameContext ctx) =>
            TerritoryTabView.Owners != null ? TerritoryFlags.GeneralsOnFlags(TerritoryTabView.Owners, ctx.AccountId) : new HashSet<string>();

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
        internal static void Radios(GameContext ctx, RectTransform parent, System.Action changed, bool sortie = false) =>
            Radios(ctx, parent, sortie ? new[] { "ui.filter.all", "ui.filter.sortieOk", "ui.filter.sortieNo" } : new[] { "ui.filter.all", "ui.filter.ok", "ui.filter.no" },
                Mode, k => { Mode = k; changed(); });

        /// <summary>같은 라디오 줄, 고른 값은 부르는 쪽이 따로 가짐 (깃발 꽂기 · 추가 파견 판의 [전체 · 파견 가능 · 파견 불가] — 2026-12-07 사용자 "이거 사용 가능할 것 같지 않나").</summary>
        internal static void Radios(GameContext ctx, RectTransform parent, string[] keys, int mode, System.Action<int> pick)
        {
            var row = Ui.Row(parent, "Filter", 56, 28);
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
        }
    }

    /// <summary>
    /// 장수 고르기 판 (공용, 2026-12-06 사용자 "장수 고르기도 지금이랑 같은 카드"): 아래에서 올라옴 — 편성 가능한 장수만 (거르기 없음), [부대] 탭과 같은 장수 부대 카드
    /// (진형 줄 뺀 윗부분) 목록. 카드를 누르면 pick, 못 넣는 장수는 흐리게 + 까닭 띠 (누르면 알림). 군단 판 빈 칸 · [장수 ▾] · 출진판 빈 칸이 같이 쓴다.
    /// </summary>
    internal static class GeneralPicker
    {
        internal static void Open(GameContext ctx, RectTransform root, string title, List<(string gid, string note, bool enabled, System.Action pick)> items)
        {
            var (content, close) = Ui.BottomSheet(root, title, 1500f);
            Ui.Column(content, 10, 0);
            void Fill()
            {
                for (int i = content.childCount - 1; i >= 0; i--) { var old = content.GetChild(i).gameObject; old.SetActive(false); UnityEngine.Object.Destroy(old); }
                var list = Ui.ScrollList(content, "Pick", 12, 4);
                Ui.Size((RectTransform)list.parent.parent, flexibleHeight: 1);
                int shown = 0;
                foreach (var it in items)
                {
                    var g = ctx.State.FindGeneral(it.gid);
                    if (g == null || !it.enabled) continue; // 편성 가능한 장수만 (2026-12-06 사용자: 거르기 없이)
                    shown++;
                    var x = it;
                    var card = UnitsTabView.UnitCard(ctx, root, list, g, x.enabled ? null : x.note, null, () =>
                    {
                        if (!x.enabled) { Toast.Show(x.note ?? ctx.T("ui.formation.noFreeGeneral"), bad: true); return; }
                        close();
                        x.pick();
                    }, x.enabled ? x.note : null);
                    if (!x.enabled) card.gameObject.AddComponent<CanvasGroup>().alpha = 0.55f;
                }
                if (shown == 0) Ui.Hint(list, ctx.T("ui.formation.noFreeGeneral"), 60);
            }
            Fill();
        }
    }

    /// <summary>
    /// [부대] 탭 (R-174, army-v2.md 14장, 2026-11-30 사용자 그림 · 시안 D): 장수 하나 = 부대 하나 (맨 위 보유 병력 줄은 2026-12-06 사용자 "필요 없어"로 뺌),
    /// 장수마다 카드 = [장수 (초상 · 이름 · Lv · 능력치) | 병종 칸 (누르면 병종 · 인원 · [자동 편성] 판)] / 진형 줄 (테스트 탭 아이콘, 늘 스크롤, 고른 것 초록 · 어울림 ★, 2026-11-30 사용자). 깃발에 나갔거나 중상 · 포로인 장수는 꼬리표를 붙이고 바꾸지 못한다. 바꾸면 행동(unit.*)으로 바로 저장.
    /// </summary>
    public sealed class UnitsTabView : ITabView
    {
        /// <summary>캡처 투어: 그 장수의 병종 판을 엶.</summary>
        internal static string TourSheet;

        public void Build(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            var list = Ui.ScrollList(root, "Units", 18, 25);
            Ui.Fill((RectTransform)list.parent.parent);
            ScrollMemory.Keep(list, "units");
            Ui.HeaderRow(list, ctx.T("ui.seg.unit"), ctx.T("ui.generals.count", ctx.State.Generals.Count));
            // 전체 부대 자동 편성 · 자동 보충 (2026-12-06 사용자) — 공용 작업 창으로 확인
            var bulk = Ui.Row(list, "Bulk", 72, 12);
            Ui.SecondaryButton(bulk, ctx.T("ui.unit.autoAll"), () => AutoAll(app, root), 72, 26);
            Ui.SecondaryButton(bulk, ctx.T("ui.unit.refillAll"), () => RefillAll(app, root), 72, 26);

            var onFlags = TerritoryTabView.Owners != null ? TerritoryFlags.GeneralsOnFlags(TerritoryTabView.Owners, ctx.AccountId) : new HashSet<string>();
            int shown = 0;
            foreach (var g in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals)) // 나 먼저 (R-182)
            {
                shown++;
                Card(app, root, list, g, Busy(ctx, g, onFlags));
            }
            if (shown == 0) Ui.Hint(list, ctx.T("ui.filter.none"), 60);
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
            g == null ? null : Busy(ctx, g, TerritoryTabView.Owners != null ? TerritoryFlags.GeneralsOnFlags(TerritoryTabView.Owners, ctx.AccountId) : new HashSet<string>());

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

        /// <summary>
        /// 장수 카드 (2026-11-30 사용자): 위 = [장수 (작게): 초상 · 이름 · Lv · 능력치] [병종 칸 (그림 · 이름 · 인원 / 한도, 없으면 +)],
        /// 아래 = 진형 줄 (테스트 탭과 같은 아이콘 버튼, 이름 없음, 늘 가로 스크롤 · 고른 것 초록 · 어울림 ★ · 안 배운 것 자물쇠). 고르면 그 자리에서 색만 바뀜 (스크롤 그대로).
        /// </summary>
        private static void Card(GameApp app, RectTransform root, RectTransform list, GeneralState g, string busy) =>
            UnitCard(app.Context, root, list, g, busy, () => app.ShowMain("unit"));

        /// <summary>
        /// 장수 부대 카드 (공용, 2026-12-06 사용자 "부대 세그먼트 카드를 왜 재활용 안 하지?"): [부대] 탭 · 부대 판(군단 · 출진판 · 수비진형)이 같이 쓴다.
        /// 바꾸면 행동(unit.*)으로 저장하고 redraw (부대 탭 = 다시 그리기, 부대 판 = 판 다시 열기).
        /// </summary>
        /// <param name="pick">고르기 모드 (공용 장수 고르기 판): 진형 줄을 빼고 카드 전체가 한 단추.</param>
        /// <param name="tag">고르기 모드 꼬리표 (배치 · 맞바꿈 등, 초록 띠).</param>
        internal static RectTransform UnitCard(GameContext ctx, RectTransform root, RectTransform list, GeneralState g, string busy, System.Action redraw, System.Action pick = null, string tag = null)
        {
            string gid = g.GeneralId;
            var d = Cards.InfoOf(ctx, g);
            var unit = GeneralUnits.Of(ctx.State, gid);
            var troopUnit = unit?.UnitId != null ? ctx.State.FindUnit(unit.UnitId) : null;
            var card = Ui.Card(list, "Unit_" + gid, 14, 12);
            UiKit.DressCard(card, card.GetComponent<Image>(), "card.general.standard", GradeLabel.ColorOf(d.Grade));
            // 깃발 파견 중이면 진형 (R-191) · 인원 (R-195: 병사가 집을 떠난 깃발이면 슬라이더 = 깃발 인원, 늘리면 집 예비에서 · 줄이면 집으로) 만 바꿀 수 있음. 병종은 그대로
            bool onFlag = busy != null && g.Status != GeneralStatus.Captured && GeneralFilter.OnFlags(ctx).Contains(gid);
            var myFlag = onFlag ? FlagOf(ctx, gid) : null;
            bool flagMove = TerritoryFlags.CorpsOn(myFlag, gid)?.FromHome == true;
            var (fUid, _, fNow) = TerritoryFlags.UnitOn(myFlag, gid);
            if (onFlag && fUid != null) troopUnit = ctx.State.FindUnit(fUid) ?? troopUnit; // 깃발에 나간 부대 = 깃발 묶음으로 그림 (집 장수 부대는 비어 있음)
            if (onFlag && fUid != null) busy = ctx.T("ui.unit.onFlagCount", fNow.ToString("N0")); // 부대 탭 "깃발에 n명"
            void Blocked() => Toast.Show(ctx.T(onFlag ? "ui.unit.busyTroops" : "ui.unit.busy", busy), bad: true);

            // 1) 위 줄 (2026-11-30 사용자 그림): 장수 (작게) | 병종 칸 = [그림] [병종 · 인원 / 한도 · [충원] / 훈련도 · 결속 막대]
            // 자리는 앵커로 못 박음 (2026-12-02 사용자 "좌우가 범위 벗어난거 같아" — 가로 묶음이 최소 너비 합을 넘으면 칸 밖으로 밀림)
            var top = Ui.Rect(card, "Top");
            Ui.Size(top, 256);
            const float GW = 292f, Gap = 12f;
            var gBox = Ui.Rect(top, "General");
            gBox.anchorMin = new Vector2(0f, 0f); gBox.anchorMax = new Vector2(0f, 1f); gBox.pivot = new Vector2(0f, 0.5f);
            gBox.sizeDelta = new Vector2(GW, 0f); gBox.anchoredPosition = Vector2.zero;
            // 장수는 보기만 (2026-12-02 사용자: 눌러도 장수 화면으로 가지 않게) — 초상 + 등급(초상 아래, 가리지 않게) | 이름 · Lv · 능력치, 맨 아래 = 파견 띠
            // 아래 띠: 못 바꾸는 까닭(파견 · 포로) 또는 부상 (경상 · 중상 · 남은 시간 — 누르면 바로 치료 창, R-189 2026-12-06 사용자 "상태를 누르면 팝업")
            var (healCost, healLeft) = Cards.HealInfo(ctx, g);
            string bandText = busy ?? tag ?? (healCost > 0 ? ctx.T("ui.generals." + g.Status) + " · " + ctx.T("ui.heal.left", Cards.LeftText(ctx, healLeft)) : null);
            float blockTop = bandText != null ? 6f : 40f;
            var well = Ui.Rect(gBox, "Well");
            well.anchorMin = well.anchorMax = well.pivot = new Vector2(0f, 1f);
            well.sizeDelta = new Vector2(120f, 168f); well.anchoredPosition = new Vector2(0f, -blockTop);
            var wb = Ui.Background(well, Palette.PictureBack);
            wb.sprite = UiShapes.Rounded(14);
            wb.type = Image.Type.Sliced;
            wb.raycastTarget = false;
            UiKit.PictureWell(wb);
            var pic = Ui.Rect(well, "Portrait");
            pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0.5f, 1f);
            pic.sizeDelta = new Vector2(96, 96); pic.anchoredPosition = new Vector2(0f, -10f);
            new Portrait(pic, 96, true).Show(gid, d.Name, Palette.Ally);
            if (d.GradeName != null)
            {
                // 등급 = 초상 아래 작은 알약 (초상과 겹치지 않게 — 2026-12-02 캡처: 공통 꼬리표는 줄 높이보다 커서 위로 삐져 초상을 가림)
                var chip = Ui.Rect(well, "Grade");
                chip.anchorMin = chip.anchorMax = chip.pivot = new Vector2(0.5f, 0f);
                var cl = Ui.Label(chip, d.GradeName, 17, TextAnchor.MiddleCenter, Ui.OnAccent);
                cl.fontStyle = FontStyle.Bold; cl.raycastTarget = false; cl.horizontalOverflow = HorizontalWrapMode.Overflow;
                chip.sizeDelta = new Vector2(Mathf.Max(64f, cl.preferredWidth + 26f), 30f);
                chip.anchoredPosition = new Vector2(0f, 12f);
                var cb = Ui.Background(chip, GradeLabel.ColorOf(d.Grade));
                cb.sprite = UiShapes.Rounded(15); cb.type = Image.Type.Sliced; cb.raycastTarget = false;
                cl.transform.SetAsLastSibling();
                Ui.Fill(cl.rectTransform);
            }
            var info = Ui.Rect(gBox, "Info");
            info.anchorMin = new Vector2(0f, 1f); info.anchorMax = new Vector2(1f, 1f); info.pivot = new Vector2(0f, 1f);
            info.offsetMin = new Vector2(132f, -blockTop - 168f); info.offsetMax = new Vector2(0f, -blockTop);
            Ui.Column(info, 0, 0).childAlignment = TextAnchor.MiddleLeft;
            // 이름 · 그 아래 Lv (2026-12-03 사용자: 이름 옆 레벨을 아래로 — 이름 자리 확보)
            var nm = Ui.Label(info, d.Name, 24, TextAnchor.MiddleLeft);
            nm.fontStyle = FontStyle.Bold;
            nm.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(nm, 36);
            Ui.Size(Ui.Label(info, "Lv." + d.Level, 20, TextAnchor.MiddleLeft, Palette.TextDim), 28);
            Icons.Value(ctx, info, "leadership", d.Leadership.ToString(), 32, 24);
            Icons.Value(ctx, info, "might", d.Might.ToString(), 32, 24);
            Icons.Value(ctx, info, "intellect", d.Intellect.ToString(), 32, 24);
            if (bandText != null)
            {
                // 파견 중 = 장수 칸 맨 아래 띠 (2026-12-02 사용자: 위치가 이상해 → 장수 카드 아래쪽)
                var band = Ui.Rect(gBox, "Busy");
                band.anchorMin = new Vector2(0f, 0f); band.anchorMax = new Vector2(1f, 0f); band.pivot = new Vector2(0.5f, 0f);
                band.sizeDelta = new Vector2(0f, 52f); band.anchoredPosition = Vector2.zero;
                bool heal = busy == null && tag == null && pick == null;
                var bb = Ui.Background(band, busy != null ? Palette.Bad : tag != null ? Color.Lerp(Palette.Good, Color.black, 0.45f) : Cards.StatusColor(g.Status));
                bb.sprite = UiShapes.Rounded(12); bb.type = Image.Type.Sliced; bb.raycastTarget = heal;
                var bt = Ui.Label(band, bandText, busy == null && tag == null ? 20 : 22, TextAnchor.MiddleCenter, Ui.OnAccent);
                bt.fontStyle = FontStyle.Bold; bt.raycastTarget = false;
                Ui.Fill(bt.rectTransform);
                if (heal)
                {
                    var hb = band.gameObject.AddComponent<Button>();
                    hb.targetGraphic = bb;
                    hb.onClick.AddListener(() => Cards.Heal(ctx, root, gid, redraw));
                }
            }

            var slot = Ui.Rect(top, "Slot");
            slot.anchorMin = new Vector2(0f, 0f); slot.anchorMax = new Vector2(1f, 1f);
            slot.offsetMin = new Vector2(GW + Gap, 0f); slot.offsetMax = Vector2.zero;
            var sb = Ui.Background(slot, Palette.PictureBack);
            sb.sprite = UiShapes.Rounded(14);
            sb.type = Image.Type.Sliced;
            UiKit.PictureWell(sb);
            var tapSlot = slot.gameObject.AddComponent<Button>();
            tapSlot.targetGraphic = sb;
            tapSlot.onClick.AddListener(() => { if (busy != null) { Blocked(); return; } Sfx.Play("click", 0.5f); TroopSheet(ctx, root, gid, redraw); });
            if (troopUnit == null)
            {
                var plus = Ui.Label(slot, "+", 80, TextAnchor.MiddleCenter, Palette.TextDim);
                Ui.Fill(plus.rectTransform);
                plus.raycastTarget = false;
            }
            else
            {
                var tpBox = Ui.Rect(slot, "Picture");
                tpBox.anchorMin = new Vector2(0f, 0.5f); tpBox.anchorMax = new Vector2(0f, 0.5f); tpBox.pivot = new Vector2(0f, 0.5f);
                tpBox.sizeDelta = new Vector2(130f, 170f); tpBox.anchoredPosition = new Vector2(10f, 0f);
                var tpb = Ui.Background(tpBox, Palette.Card);
                tpb.sprite = UiShapes.Rounded(12);
                tpb.type = Image.Type.Sliced;
                tpb.raycastTarget = false;
                var tp = Ui.TroopPicture(ctx, tpBox, troopUnit.TroopType, 130);
                tp.anchorMin = tp.anchorMax = tp.pivot = new Vector2(0.5f, 0.5f);
                tp.sizeDelta = new Vector2(130, 150);
                var col = Ui.Rect(slot, "Info");
                col.anchorMin = Vector2.zero; col.anchorMax = Vector2.one;
                col.offsetMin = new Vector2(152f, 8f); col.offsetMax = new Vector2(-14f, -8f);
                var cv = Ui.Column(col, 6, 0);
                cv.childAlignment = TextAnchor.MiddleLeft;
                long cap = GeneralUnits.Cap(ctx.Defs, ctx.State, gid);
                var head = Ui.Row(col, "Head", 54, 10);
                head.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                head.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                var tname = Ui.Label(head, FormationTabView.TroopName(ctx, troopUnit.TroopType), 28, TextAnchor.MiddleLeft);
                tname.fontStyle = FontStyle.Bold;
                Ui.Size(tname, 54, 90).flexibleWidth = 0;
                // 이름 옆: 예비(이 부대가 더 받을 수 있는 같은 병종) · 통솔 한도 — 충원은 곡식이 들지 않고 예비 병력에서 옮긴다 (곡식은 [병력] 징병)
                string uid = troopUnit.UnitId;
                long left = GeneralUnits.Left(ctx.State, gid, uid);
                long own = onFlag ? 0 : unit?.Troops ?? 0; // 깃발에 나간 장수는 집 부대가 비어 있어 남은 인원 = 예비
                long reserve = System.Math.Max(0, left - own);
                var cnt = Ui.Label(head, ctx.T("ui.unit.reserveCap", reserve.ToString("N0"), cap.ToString("N0")), 22, TextAnchor.MiddleRight, Palette.TextDim);
                cnt.raycastTarget = false;
                cnt.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(cnt, 54, -1, -1, 1);
                // 인원 = 슬라이더 (2026-12-01 사용자: [충원] 대신, 이름 바로 아래) — 끝까지 밀면 충원, 줄이면 예비로 돌려보냄, 손을 떼면 저장
                long cur = onFlag ? fNow : unit.Troops;
                long most = System.Math.Max(1, System.Math.Min(cap, onFlag ? fNow + reserve : left));
                if (onFlag) most = System.Math.Max(most, fNow);
                var (srow, sl) = Ui.AmountSlider(col, null, cur, 1, most, 100, null, v =>
                {
                    if (onFlag && flagMove) { MoveFlagTroops(ctx, myFlag, gid, uid, fNow, v, redraw); return; }
                    if (busy != null) { Blocked(); redraw(); return; }
                    long before = unit.Troops; // 행동이 부대를 바로 고치므로 먼저 읽어 둠
                    if (v == before) return;
                    if (!ctx.Do(PlayerActionRunner.AssignUnit(gid, uid, v, unit.Formation))) { Toast.Show(ctx.T("ui.unit.failed"), bad: true); }
                    else if (v > before) Toast.Show(ctx.T("ui.unit.refilled", (v - before).ToString("N0")));
                    redraw();
                }, 60);
                bool movable = busy == null || (onFlag && flagMove);
                sl.interactable = movable;
                if (!movable) srow.gameObject.AddComponent<CanvasGroup>().alpha = 0.45f; // 못 끄는 슬라이더는 흐리게 (예전 사본 깃발 포함)
                var t = Cards.InfoOf(ctx, troopUnit);
                Ui.GaugeRow(col, ctx.T("ui.card.training"), t.TrainingPct / 100f, Palette.Good, t.TrainingPct + "%", null, 0f, 200f);
                Ui.GaugeRow(col, ctx.T("ui.card.cohesion"), (float)t.Cohesion / t.CohesionMax, new Color(0.85f, 0.65f, 0.2f), t.Cohesion.ToString(), null, 0f, 200f);
            }

            if (pick != null)
            {
                // 고르기 모드: 카드 전체를 덮는 투명 단추 (안의 병종 칸 · 띠는 안 눌림)
                var ov = Ui.Rect(card, "Pick");
                var ole = ov.GetComponent<LayoutElement>();
                if (ole == null) ole = ov.gameObject.AddComponent<LayoutElement>();
                ole.ignoreLayout = true;
                Ui.Fill(ov);
                var oi = ov.gameObject.AddComponent<Image>();
                oi.color = new Color(0f, 0f, 0f, 0f);
                var ob = ov.gameObject.AddComponent<Button>();
                ob.targetGraphic = oi;
                ob.onClick.AddListener(() => { Sfx.Play("click", 0.5f); pick(); });
                return card;
            }

            // 2) 진형 줄: 아이콘 버튼 (테스트 탭과 같은 꼴), 늘 가로 스크롤, 고르면 그 자리에서 색만 (스크롤 그대로)
            string now = unit?.Formation;
            var strip = Ui.HScrollRow(card, "Forms", 104, 8, 2);
            var chips = new List<(string id, Button b)>();
            foreach (var fid in FormOrder(ctx))
            {
                string id = fid;
                bool learned = FormationAccess.Knows(ctx.Defs, ctx.State, id);
                var fb = Ui.Button(strip, "", null, 100, id == now ? Palette.ButtonActive : Palette.Button, 24);
                Ui.Size(fb, 100, 120).flexibleWidth = 0;
                FormationIcon.Add(fb.transform, Crowd(ctx, id), new Color(0.85f, 0.18f, 0.16f), 56f, 5f);
                if (learned && GeneralUnits.Suits(ctx.Defs, troopUnit?.TroopType, id))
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
                    if (onFlag)
                    {
                        // 깃발 수비 사본 먼저 (서버), 되면 집 부대 기록도 같은 진형으로
                        FlagFormation(ctx, gid, id, ok => { if (!ok) return; ctx.Do(PlayerActionRunner.SetUnitFormation(gid, id)); Done(); redraw?.Invoke(); });
                        return;
                    }
                    if (!ctx.Do(PlayerActionRunner.SetUnitFormation(gid, id))) { Toast.Show(ctx.T("ui.unit.failed"), bad: true); return; }
                    Done();
                });
            }
            Ui.MoreHint((RectTransform)strip.parent.parent, 104, Palette.Card);
            return card;
        }

        /// <summary>그 장수가 나가 있는 내 깃발 (영토 목록에서, 없으면 null).</summary>
        internal static TerritoryOwner FlagOf(GameContext ctx, string gid)
        {
            if (TerritoryTabView.Owners == null) return null;
            foreach (var o in TerritoryTabView.Owners.Values)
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

        /// <summary>꼬리표를 레이아웃 밖 모서리에 붙임.</summary>
        private static void Corner(RectTransform parent, RectTransform tag, Vector2 corner, Vector2 offset)
        {
            var le = tag.GetComponent<LayoutElement>();
            le.ignoreLayout = true;
            tag.anchorMin = tag.anchorMax = tag.pivot = corner;
            tag.anchoredPosition = offset;
            tag.sizeDelta = new Vector2(Mathf.Max(96, tag.GetComponentInChildren<Text>().preferredWidth + 36), tag.sizeDelta.y > 0 ? tag.sizeDelta.y : 38);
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
