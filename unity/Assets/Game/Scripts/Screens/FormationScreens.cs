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

        /// <summary>
        /// 군단 (2026-11-30 사용자 · R-175): 위 = 제목 [자동 편성] · 군단 탭 [1군단][2군단]…[+ 추가] · 전용 지형 (없음 · 야전 · 성새전 · 수상전),
        /// 판 위 = 부대 줄 (장수 부대 미니 카드: 판에 있으면 흐리게 · 깃발 파견 중 띠, 누르면 빈 칸에 놓음 · 판에 있으면 그 군단 판).
        /// (예전: 편성 2026-11-28 R-159 · 편성 새 방식 2단계): 위 = 제목 · 상황 · 계급 · 보유 병력 줄, 가운데 = 3 × 3 판 (앞 · 가운데 · 뒤 × 왼 · 가운데 · 오른),
        /// 칸마다 군단 카드 (장수 · 병종 그림 · 인원 · 진형 아이콘 · ★), 아래 = 고른 군단 (장수 · 병종 · 인원 · 진형 · ★ · 자동 · 빼기).
        /// 빈 칸을 누르면 그 자리에 군단 (계급 군단 수까지), 군단을 끌어 다른 칸으로 옮기고 판 밖으로 끌면 뺀다. 보유 병력 카드를 누르면 고른 군단의 병종으로.
        /// </summary>
        public void Build(GameApp app, RectTransform root)
        {
            UiStyle.Page = "formation";
            var ctx = app.Context;
            if (!ctx.State.HasArmy(ctx.FormationSituation)) ctx.SelectFormationSituation(null); // 지운 군단 · 예전 상황별 키
            var ed = ctx.Formation;
            ed.RefreshFromUnits(); // [부대]에서 바꾼 것 (R-174)
            var rank = Army.Rank(ctx.Defs, ctx.State);
            if (_sel >= ed.Draft.Count) _sel = -1;
            if (_sel < 0 && ed.Draft.Count > 0) { _sel = ed.Draft.FindIndex(c => c.Commander); if (_sel < 0) _sel = 0; }
            // 자리가 없는 군단(예전 편성 · 새 군단)은 기본 자리부터 채워 보인다 (앞 가운데 → 가운데 왼 · 오른 → …)
            var spots = new[] { (0, 1), (1, 0), (1, 2), (0, 0), (0, 2), (2, 1), (1, 1), (2, 0), (2, 2) };
            for (int i = 0; i < ed.Draft.Count; i++)
                if (!ed.Draft[i].BoardRow.HasValue || !ed.Draft[i].BoardCol.HasValue)
                    foreach (var sp in spots)
                        if (!ed.Draft.Exists(c => c.BoardRow == sp.Item1 && c.BoardCol == sp.Item2)) { ed.SetBoard(i, sp.Item1, sp.Item2); break; }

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
            Ui.Size(Ui.SecondaryButton(boardButtons, ctx.T("ui.formation.autoAll"), () => { ed.AutoFill(); _sel = -1; app.ShowMain("formation"); }, 46, 24), 46, 160).flexibleWidth = 0;
            // 군단 탭 = 가로로 늘어나며 스크롤되는 알약 줄 (2026-12-01 사용자: 세그먼트처럼 나눠 쓰면 20군단이면 글자가 안 보임) · 끝에 [+ 추가]
            var keys = ctx.State.ArmyKeys();
            var armyRow = Ui.HScrollRow(header, "Armies", 84, 10, 4);
            foreach (var k in keys)
            {
                string key = k;
                string kt = ctx.State.TerrainOf(k); // 전용 지형 표기: "2군단 · 성새전"
                string label = ctx.T("ui.army.no", Game.Campaign.CampaignState.ArmyNumber(k)) + (kt != null ? " · " + ctx.T("situation." + kt) : "");
                ArmyPill(armyRow, label, key == ed.Situation, () => Leave(app, () => { ctx.SelectFormationSituation(key); _sel = -1; app.ShowMain("formation"); }));
            }
            ArmyPill(armyRow, ctx.T("ui.army.add"), false, () => AddArmy(app, keys), dashed: true);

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
                    EmptyCell(app, cells[r, k], ctx.T("ui.board.spot." + r + k), ed.Draft.Count < rank.Corps, () => AddAt(app, row, col));
                }
            var errors = ed.Errors();
            for (int i = 0; i < ed.Draft.Count; i++)
            {
                var c = ed.Draft[i];
                var cell = cells[Mathf.Clamp(c.BoardRow ?? 0, 0, 2), Mathf.Clamp(c.BoardCol ?? 0, 0, 2)];
                bool warn = errors.Exists(e => e.Contains("'" + c.GeneralId + "'"));
                CorpsCell(app, root, cell, i, warn, targets, onFlags.Contains(c.GeneralId));
            }
            Ui.Hint(body, ctx.T("ui.army.boardHint"), 54);

            // ---- 고른 군단: 군단 칸을 누르면 아래에서 올라오는 판 (판을 가리지 않게, 2026-11-28 캡처) ----
            if (_openSheet && _sel >= 0 && _sel < ed.Draft.Count) SelectedSheet(app, root, _sel);
            _openSheet = false;
            if (ed.Draft.Count == 0) Ui.Hint(body, ctx.T("ui.army.newHint"), 50);
            if (ed.Draft.Exists(c => onFlags.Contains(c.GeneralId))) Ui.Hint(body, ctx.T("ui.army.onFlagHint"), 50);
            if (errors.Count > 0) Ui.ErrorLine(body, errors[0] + (errors.Count > 1 ? ctx.T("ui.formation.moreErrors", errors.Count - 1) : ""), 60);

            // ---- 고정 아래 ----
            var revert = Ui.SecondaryButton(footer, ctx.T("ui.formation.revert"), () => { ctx.DiscardFormationDraft(); _sel = -1; app.ShowMain("formation"); }, 92, 28);
            Ui.SetEnabled(revert, ed.Changed() && ed.HasPreset);
            var save = Ui.PrimaryButton(footer, ctx.T("ui.formation.save"), () => Save(app), 92, 32);
            Ui.SetPrimaryEnabled(save, errors.Count == 0 && ed.Changed());
            Ui.Size(save, 92, -1, -1, 2);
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
                _sel = -1;
                Toast.Show(ctx.T("ui.army.added", ctx.T("ui.army.no", next)));
                app.ShowMain("formation");
            });
        }

        /// <summary>군단 탭 알약 하나: 고른 것 = 짙은 초록 바탕 · 흰 글자, 나머지 = 카드 바탕, [+ 추가] = 테두리만. 글자 길이만큼 넓어진다.</summary>
        private static void ArmyPill(RectTransform row, string label, bool on, System.Action click, bool dashed = false)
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
            var t = Ui.Label(pill, label, 30, TextAnchor.MiddleCenter, on ? Ui.OnAccent : dashed ? Palette.Good : Palette.Text);
            t.fontStyle = FontStyle.Bold;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Fill(t.rectTransform);
            t.raycastTarget = false;
            Ui.Size(pill, 72, Mathf.Max(170f, t.preferredWidth + 60f)).flexibleWidth = 0;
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
            var ed = ctx.Formation;
            var row = Ui.HScrollRow(body, "Units", 176, 10, 6);
            foreach (var g in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals)) // 나 먼저 (R-182)
            {
                string gid = g.GeneralId;
                var unit = GeneralUnits.Of(ctx.State, gid);
                var u = unit?.UnitId != null ? ctx.State.FindUnit(unit.UnitId) : null;
                string value = u != null && unit.Troops > 0 ? TroopName(ctx, u.TroopType) + " " + unit.Troops.ToString("N0") : ctx.T("ui.formation.noTroop");
                int at = ed.Draft.FindIndex(c => c.GeneralId == gid);
                bool flag = onFlags.Contains(gid), deploy = GeneralStatus.CanDeploy(g.Status);
                string status = flag ? ctx.T("ui.army.onFlag") : !deploy ? Cards.InfoOf(ctx, g).StatusText ?? ctx.T("ui.unit.cannot") : at >= 0 ? ctx.T("ui.army.placed") : null;
                // 띠 색: 파견 중 = 붉은 인장, 배치 = 짙은 초록 (꼬리표는 값 줄을 가려서 띠로, 2026-11-30 캡처)
                var band = flag ? Palette.Seal : !deploy ? Palette.TextDim : Color.Lerp(Palette.Good, Color.black, 0.45f);
                Ui.MiniCard(ctx, row, null, gid, ctx.GeneralName(gid), value, at >= 0 || !deploy ? Ui.MiniState.Dim : Ui.MiniState.Normal, () =>
                {
                    if (at >= 0) { _sel = at; _openSheet = true; app.ShowMain("formation"); return; }
                    if (!deploy) { Toast.Show(ctx.T("ui.unit.busy", status), bad: true); return; }
                    if (!ed.HasUnit(gid)) { Toast.Show(ctx.T("ui.formation.needUnit", ctx.GeneralName(gid)), bad: true); return; }
                    PlaceGeneral(app, gid, flag);
                }, null, status, band, 156, 170);
            }
            Ui.MoreHint((RectTransform)row.parent.parent, 176, Palette.Background);
        }

        /// <summary>부대 카드 누름: 첫 빈 칸(기본 자리 차례)에 그 장수 군단을 놓는다. 판이 차면 알림.</summary>
        private static void PlaceGeneral(GameApp app, string gid, bool onFlag)
        {
            var ctx = app.Context;
            var ed = ctx.Formation;
            var spots = new[] { (0, 1), (1, 0), (1, 2), (0, 0), (0, 2), (2, 1), (1, 1), (2, 0), (2, 2) };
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
                app.ShowMain("formation");
                return;
            }
            Toast.Show(ctx.T("ui.board.fullMax", ed.Draft.Count, ed.MaxCorps), bad: true);
        }

        private static RankDef NextRankWith(GameContext ctx, System.Func<RankDef, bool> pred)
        {
            foreach (var r in ctx.Defs.Campaign.Ranks) if (r.MinLevel > ctx.State.LordLevel && pred(r)) return r;
            return null;
        }

        /// <summary>빈 칸: 아군 색 아주 옅게 + 얇은 테두리, 가운데 + (군단을 더 만들 수 없으면 흐리게), 위에 자리 이름.</summary>
        private static void EmptyCell(GameApp app, RectTransform cell, string spot, bool canAdd, System.Action add)
        {
            var team = Palette.Ally;
            var img = cell.GetComponent<Image>();
            if (img != null) img.color = new Color(team.r, team.g, team.b, canAdd ? 0.10f : 0.05f);
            var ring = Ui.Fill(Ui.Rect(cell, "Ring"));
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(12, 3); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
            ri.color = new Color(team.r, team.g, team.b, canAdd ? 0.35f : 0.15f);
            var sp = Ui.Label(Ui.Place(Ui.Rect(cell, "Spot"), 10, 6, 300, 28), spot, 18, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.Fill(sp.rectTransform);
            var plus = Ui.Label(cell, "+", 64, TextAnchor.MiddleCenter, new Color(team.r, team.g, team.b, canAdd ? 0.8f : 0.3f));
            Ui.Fill(plus.rectTransform);
            plus.raycastTarget = false;
            var b = cell.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); add(); });
        }

        /// <summary>빈 칸 누름: 그 자리에 첫 빈 장수로 군단을 만들고 (남은 병력이 가장 많은 병종 · 통솔 한도까지) 고른다. 계급 군단 수가 차면 알림.</summary>
        private static void AddAt(GameApp app, int row, int col)
        {
            var ctx = app.Context;
            var ed = ctx.Formation;
            var rank = Army.Rank(ctx.Defs, ctx.State);
            if (ed.Draft.Count >= rank.Corps) { Toast.Show(ctx.T("ui.board.fullMax", ed.Draft.Count, rank.Corps), bad: true); return; }
            // 부대(병력)가 있는 첫 빈 장수로 (장수 = 부대 1:1, 2026-12-01 사용자)
            string pickGid = null;
            foreach (var gs in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals))
                if (GeneralStatus.CanDeploy(gs.Status) && !ed.Draft.Exists(x => x.GeneralId == gs.GeneralId) && ed.HasUnit(gs.GeneralId)) { pickGid = gs.GeneralId; break; }
            if (pickGid == null) { Toast.Show(ctx.T("ui.formation.noUnitGeneral"), bad: true); return; }
            var made = ed.AddCorps(pickGid);
            if (made == null) { Toast.Show(ctx.T("ui.formation.noFreeGeneral"), bad: true); return; }
            int index = ed.Draft.Count - 1;
            ed.SetBoard(index, row, col);
            if (made.Picks.Count == 0) ed.AutoFillCorps(index); // 장수 부대(R-174)가 있으면 그 부대 그대로
            _sel = index;
            app.ShowMain("formation");
        }

        /// <summary>
        /// 판의 군단 칸 (2026-12-01 사용자 "카드가 왜이래" → 다시 짬): 위 = 초상 · ★이름 · 자리 역할, 아래 = [병종 그림] · 병종 이름 · 인원(굵게) · 오른쪽 아래 진형 아이콘.
        /// 고른 칸은 바탕을 바꾸지 않고 초록 테두리만. 통솔 한도("/ 14,030")는 [부대]에서만 보인다. 누르면 고름, 끌면 옮김 (판 밖 = 빼기).
        /// </summary>
        private static void CorpsCell(GameApp app, RectTransform root, RectTransform cell, int index, bool warn, DropTargets<(int row, int col)> targets, bool onFlag)
        {
            var ctx = app.Context;
            var ed = ctx.Formation;
            var c = ed.Draft[index];
            bool sel = index == _sel;
            bool commander = c.Commander || (index == 0 && !ed.Draft.Exists(x => x.Commander));
            var card = Ui.Rect(cell, "Corps");
            Ui.Fill(card);
            var bg = Ui.Background(card, Palette.Card);
            Ui.Round(bg);
            var btn = card.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(() => { Sfx.Play("click", 0.5f); _sel = index; _openSheet = true; app.ShowMain("formation"); });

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
            if (onFlag) // 깃발에 나가 있음 (R-175): 판에는 남고 출진에서 빠진다
            {
                card.gameObject.AddComponent<CanvasGroup>().alpha = 0.6f;
                var band = Stretch(card, "OnFlag", 0, -34, 0, 0, bottomRow: true);
                band.gameObject.AddComponent<Image>().color = Palette.Seal;
                var bt = Ui.Label(band, ctx.T("ui.army.onFlag"), 20, TextAnchor.MiddleCenter, Ui.OnAccent);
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
                else { ed.RemoveCorps(index); _sel = -1; } // 판 밖 = 빼기
                app.ShowMain("formation");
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
        /// 고른 군단 판 (아래에서 올라옴, R-174): 장수 [바꾸기 ▾] · ★ 총대장 / 그 장수 부대 요약 (병종 그림 · 병종 · 인원 · 진형) [부대에서 바꾸기 ›] / [빼기] [닫기].
        /// 병종 · 인원 · 진형은 [부대]에서만 바꾼다 (군단 판은 자리 · 총대장).
        /// </summary>
        private static void SelectedSheet(GameApp app, RectTransform root, int index)
        {
            var ctx = app.Context;
            var ed = ctx.Formation;
            var c = ed.Draft[index];
            bool commander = c.Commander || (index == 0 && !ed.Draft.Exists(x => x.Commander));
            var (card, close) = Ui.BottomSheet(root, ctx.T("ui.formation.selected", ctx.T("ui.board.spot." + c.BoardRow + c.BoardCol)), 520);
            Ui.Column(card, 12, 0);
            void Reopen() { _openSheet = true; Ui.KeepSheet(); app.ShowMain("formation"); } // 판은 그 자리에 (다시 튀어 오르지 않게)

            // 장수
            var gRow = Ui.Row(card, "General", 90, 12);
            gRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var pr = new Portrait(gRow, 80);
            pr.Show(c.GeneralId, ctx.GeneralName(c.GeneralId), Palette.Ally);
            var g = ctx.State.FindGeneral(c.GeneralId);
            var gn = Ui.Label(gRow, ctx.GeneralName(c.GeneralId) + "  " + Ui.Colored("Lv." + (g?.Level ?? 1), Palette.TextDim), 32);
            gn.fontStyle = FontStyle.Bold;
            Ui.Size(gn, 90, -1, -1, 1);
            var change = Ui.SecondaryButton(gRow, ctx.T("ui.formation.changeGeneral") + " ▾", null, 70, 24);
            Ui.Size(change, 70, 190).flexibleWidth = 0;
            var changeRt = (RectTransform)change.transform;
            change.onClick.AddListener(() =>
            {
                var items = new List<(string, string, bool, System.Action)>();
                foreach (var gs in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals))
                {
                    string gid = gs.GeneralId;
                    if (gid == c.GeneralId || !GeneralStatus.CanDeploy(gs.Status)) continue;
                    int there = ed.Draft.FindIndex(x => x.GeneralId == gid);
                    bool hasUnit = ed.HasUnit(gid);
                    var gu = GeneralUnits.Of(ctx.State, gid);
                    var guPool = gu?.UnitId != null ? ctx.State.FindUnit(gu.UnitId) : null;
                    string sub = !hasUnit ? ctx.T("ui.formation.noUnit") : (guPool != null ? TroopName(ctx, guPool.TroopType) + " " + gu.Troops.ToString("N0") : "")
                        + (there >= 0 ? "  " + ctx.T("ui.formation.swapWith", ctx.T("ui.formation.corpsNo", there + 1)) : "");
                    items.Add((ctx.GeneralName(gid), sub, true, () =>
                    {
                        // 장수 = 부대 1:1 (2026-12-01 사용자): 부대가 없는 장수는 군단에 못 넣음 → [부대]에서 먼저
                        if (!hasUnit) { Toast.Show(ctx.T("ui.formation.needUnit", ctx.GeneralName(gid)), bad: true); return; }
                        ed.SetGeneral(index, gid); // 병종 · 인원 · 진형도 그 장수 부대로
                        Reopen();
                    }));
                }
                if (items.Count == 0) { Toast.Show(ctx.T("ui.formation.noFreeGeneral"), bad: true); return; }
                Ui.PickMenu(root, changeRt, 420, items.ToArray());
            });
            var star = commander ? Ui.PrimaryButton(gRow, "★ " + ctx.T("ui.board.commander"), () => { }, 70, 24) : Ui.SecondaryButton(gRow, "☆ " + ctx.T("ui.board.commander"), () => { ed.SetCommander(index); Reopen(); }, 70, 24);
            Ui.Size(star, 70, 170).flexibleWidth = 0;

            // 그 장수 부대 요약: 병종 그림 · 병종 · 인원 · 진형 아이콘 · 이름 [부대에서 바꾸기 ›]
            var pick = c.Picks.Count > 0 ? c.Picks[0] : null;
            var u = pick != null ? ctx.State.FindUnit(pick.UnitId) : null;
            var tRow = Ui.Row(card, "Unit", 130, 12);
            tRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            tRow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            if (u != null) Ui.Size(Ui.TroopPicture(ctx, tRow, u.TroopType, 120), 120, 120).flexibleWidth = 0;
            var tcol = Ui.Rect(tRow, "Text");
            Ui.Size(tcol, 120, -1, -1, 1);
            Ui.Column(tcol, 4, 0).childAlignment = TextAnchor.MiddleLeft;
            var tn = Ui.Label(tcol, pick == null ? ctx.T("ui.formation.noTroop") : (u == null ? pick.UnitId : TroopName(ctx, u.TroopType)) + (pick.Hired ? " " + ctx.T("ui.formation.hired") : "") + "  " + Ui.Colored(ed.Troops(index).ToString("N0"), Palette.TextDim), 30);
            tn.fontStyle = FontStyle.Bold;
            var fLine = Ui.Row(tcol, "Form", 50, 8);
            fLine.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            fLine.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            ctx.Defs.Formations.TryGetValue(c.Formation ?? "", out var fdef);
            var iconBox = Ui.Rect(fLine, "FormIcon");
            Ui.Size(iconBox, 50, 50).flexibleWidth = 0;
            Ui.Fill(FormationIcon.Add(iconBox, fdef?.Crowd ?? "line", Palette.Enemy, 46f, 4f));
            Ui.Label(fLine, FormationName(ctx, c.Formation) + "  " + Ui.Colored(ctx.T("ui.formation.roleFromBoard", ctx.T("role." + Army.RoleOf(c))), Palette.TextDim), 24);
            var toUnit = Ui.SecondaryButton(tRow, ctx.T("ui.unit.goUnit"), () => { close(); app.ShowMain("unit"); }, 70, 24);
            Ui.Size(toUnit, 70, 240).flexibleWidth = 0;

            // 빼기 · 닫기
            var aRow = Ui.Row(card, "Actions", 72, 12);
            Ui.Size(Ui.SecondaryButton(aRow, "✕ " + ctx.T("ui.formation.removeCorps"), () => { close(); ed.RemoveCorps(index); _sel = -1; app.ShowMain("formation"); }, 72, 26), 72, -1, -1, 1);
            Ui.Size(Ui.PrimaryButton(aRow, ctx.T("ui.common.close"), close, 72, 26), 72, -1, -1, 1);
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
    /// [부대] 탭 (R-174, army-v2.md 14장, 2026-11-30 사용자 그림 · 시안 D): 장수 하나 = 부대 하나. 맨 위 보유 병력(남은 / 보유) 줄,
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

            // 보유 병력 (남은 / 보유): 장수 부대들이 쓰는 인원을 뺀 남은 수
            Ui.Size(Ui.Label(list, ctx.T("ui.unit.pool"), 22, TextAnchor.MiddleLeft, Palette.TextDim), 30);
            var pool = Ui.HScrollRow(list, "Troops", 170, 10, 6);
            foreach (var u in ctx.State.Units)
            {
                long used = GeneralUnits.UsedByOthers(ctx.State, null, u.UnitId);
                if (u.Troops <= 0 && used <= 0) continue;
                long left = u.Troops - used;
                Ui.MiniCard(ctx, pool, u.TroopType, null, FormationTabView.TroopName(ctx, u.TroopType), left.ToString("N0") + " / " + u.Troops.ToString("N0"),
                    left < 0 ? Ui.MiniState.Warn : left == 0 ? Ui.MiniState.Dim : Ui.MiniState.Normal, null);
            }
            Ui.MoreHint((RectTransform)pool.parent.parent, 170, Palette.Background);

            var onFlags = TerritoryTabView.Owners != null ? TerritoryFlags.GeneralsOnFlags(TerritoryTabView.Owners, ctx.AccountId) : new HashSet<string>();
            foreach (var g in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals)) Card(app, root, list, g, Busy(ctx, g, onFlags)); // 나 먼저 (R-182)
            if (TourSheet != null) { string gid = TourSheet; TourSheet = null; TroopSheet(app, root, gid); }
        }

        /// <summary>부대를 못 바꾸는 까닭 (깃발 파견 · 중상 · 포로), 바꿀 수 있으면 null.</summary>
        private static string Busy(GameContext ctx, GeneralState g, HashSet<string> onFlags)
        {
            if (onFlags.Contains(g.GeneralId)) return ctx.T("ui.unit.onFlag");
            if (!GeneralStatus.CanDeploy(g.Status)) return Cards.InfoOf(ctx, g).StatusText ?? ctx.T("ui.unit.cannot");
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
        private static void Card(GameApp app, RectTransform root, RectTransform list, GeneralState g, string busy)
        {
            var ctx = app.Context;
            string gid = g.GeneralId;
            var d = Cards.InfoOf(ctx, g);
            var unit = GeneralUnits.Of(ctx.State, gid);
            var troopUnit = unit?.UnitId != null ? ctx.State.FindUnit(unit.UnitId) : null;
            var card = Ui.Card(list, "Unit_" + gid, 14, 12);
            UiKit.DressCard(card, card.GetComponent<Image>(), "card.general.standard", GradeLabel.ColorOf(d.Grade));
            void Blocked() => Toast.Show(ctx.T("ui.unit.busy", busy), bad: true);

            // 1) 위 줄 (2026-11-30 사용자 그림): 장수 (작게) | 병종 칸 = [그림] [병종 · 인원 / 한도 · [충원] / 훈련도 · 결속 막대]
            // 자리는 앵커로 못 박음 (2026-12-02 사용자 "좌우가 범위 벗어난거 같아" — 가로 묶음이 최소 너비 합을 넘으면 칸 밖으로 밀림)
            var top = Ui.Rect(card, "Top");
            Ui.Size(top, 256);
            const float GW = 292f, Gap = 12f;
            var gBox = Ui.Rect(top, "General");
            gBox.anchorMin = new Vector2(0f, 0f); gBox.anchorMax = new Vector2(0f, 1f); gBox.pivot = new Vector2(0f, 0.5f);
            gBox.sizeDelta = new Vector2(GW, 0f); gBox.anchoredPosition = Vector2.zero;
            // 장수는 보기만 (2026-12-02 사용자: 눌러도 장수 화면으로 가지 않게) — 초상 + 등급(초상 아래, 가리지 않게) | 이름 · Lv · 능력치, 맨 아래 = 파견 띠
            float blockTop = busy != null ? 6f : 40f;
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
            if (busy != null)
            {
                // 파견 중 = 장수 칸 맨 아래 띠 (2026-12-02 사용자: 위치가 이상해 → 장수 카드 아래쪽)
                var band = Ui.Rect(gBox, "Busy");
                band.anchorMin = new Vector2(0f, 0f); band.anchorMax = new Vector2(1f, 0f); band.pivot = new Vector2(0.5f, 0f);
                band.sizeDelta = new Vector2(0f, 52f); band.anchoredPosition = Vector2.zero;
                var bb = Ui.Background(band, Palette.Bad);
                bb.sprite = UiShapes.Rounded(12); bb.type = Image.Type.Sliced; bb.raycastTarget = false;
                var bt = Ui.Label(band, busy, 22, TextAnchor.MiddleCenter, Ui.OnAccent);
                bt.fontStyle = FontStyle.Bold; bt.raycastTarget = false;
                Ui.Fill(bt.rectTransform);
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
            tapSlot.onClick.AddListener(() => { if (busy != null) { Blocked(); return; } Sfx.Play("click", 0.5f); TroopSheet(app, root, gid); });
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
                long reserve = System.Math.Max(0, left - unit.Troops);
                var cnt = Ui.Label(head, ctx.T("ui.unit.reserveCap", reserve.ToString("N0"), cap.ToString("N0")), 22, TextAnchor.MiddleRight, Palette.TextDim);
                cnt.raycastTarget = false;
                cnt.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(cnt, 54, -1, -1, 1);
                // 인원 = 슬라이더 (2026-12-01 사용자: [충원] 대신, 이름 바로 아래) — 끝까지 밀면 충원, 줄이면 예비로 돌려보냄, 손을 떼면 저장
                long most = System.Math.Max(1, System.Math.Min(cap, left));
                var (srow, sl) = Ui.AmountSlider(col, null, unit.Troops, 1, most, 100, null, v =>
                {
                    if (busy != null) { Blocked(); app.ShowMain("unit"); return; }
                    long before = unit.Troops; // 행동이 부대를 바로 고치므로 먼저 읽어 둠
                    if (v == before) return;
                    if (!ctx.Do(PlayerActionRunner.AssignUnit(gid, uid, v, unit.Formation))) { Toast.Show(ctx.T("ui.unit.failed"), bad: true); }
                    else if (v > before) Toast.Show(ctx.T("ui.unit.refilled", (v - before).ToString("N0")));
                    app.ShowMain("unit");
                }, 60);
                sl.interactable = busy == null;
                var t = Cards.InfoOf(ctx, troopUnit);
                Ui.GaugeRow(col, ctx.T("ui.card.training"), t.TrainingPct / 100f, Palette.Good, t.TrainingPct + "%", null, 0f, 200f);
                Ui.GaugeRow(col, ctx.T("ui.card.cohesion"), (float)t.Cohesion / t.CohesionMax, new Color(0.85f, 0.65f, 0.2f), t.Cohesion.ToString(), null, 0f, 200f);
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
                    if (busy != null) { Blocked(); return; }
                    if (!learned) { Toast.Show(ctx.T("ui.unit.formLocked", ctx.Defs.Formations.TryGetValue(id, out var fd) ? ctx.T(fd.NameKey) : id), bad: true); return; }
                    if (!ctx.Do(PlayerActionRunner.SetUnitFormation(gid, id))) { Toast.Show(ctx.T("ui.unit.failed"), bad: true); return; }
                    foreach (var (cid, cb) in chips) Ui.Recolor(cb, cid == id ? Palette.ButtonActive : Palette.Button);
                    Toast.Show(ctx.T("ui.unit.formSet", ctx.Defs.Formations.TryGetValue(id, out var fd2) ? ctx.T(fd2.NameKey) : id));
                });
            }
            Ui.MoreHint((RectTransform)strip.parent.parent, 104, Palette.Card);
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
        private static void TroopSheet(GameApp app, RectTransform root, string gid)
        {
            var ctx = app.Context;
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
                    app.ShowMain("unit");
                }, 100, 28);
                Ui.SecondaryButton(btns, ctx.T("ui.common.cancel"), close, 100, 28);
                Ui.PrimaryButton(btns, ctx.T("ui.unit.ok"), () =>
                {
                    bool ok = ctx.Do(PlayerActionRunner.AssignUnit(gid, pick, count, now?.Formation));
                    close();
                    if (!ok) Toast.Show(ctx.T("ui.unit.failed"), bad: true);
                    app.ShowMain("unit");
                }, 100, 30);
            }
            Fill();
        }
    }
}
