using System.Collections.Generic;
using Game.Battle.Model.Simulation;
using Game.Foundation.Math;
using Game.Flow;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 전투 결과 (story.md 5장, 20 시안 v2 → 2026-12-04 사용자 "디자인 너무 구려" 다시 짬). 보여줄 내용은 규칙 쪽 <see cref="BattleReport"/>가 이미 계산했다.
    /// 출진 화면과 같은 틀: 맨 위 전장 띠 (맵 · 전투 이름 · 큰 승리/패배 · 칩, 오른쪽 큰 도장이 찍힘, 아래 줄 = 깃발 결과 · 서버 확인) →
    /// 숫자 셋 (전사 · 부상 · 적 격파) → 패배 팁 (R-104) → 우리 군단 (출진 화면 부대 카드 + 손실 · 경험치 · Lv UP · 사기) → 얻은 것 (아이콘 칸) → 포로 (초상 칸).
    /// 접는 줄 없음 — 다 펼쳐 보인다. 아래 고정 [▶ 녹화 ⋯] + 주요 [계속 › 다음: …].
    /// </summary>
    public sealed class ResultScreen : GameScreen
    {
        private readonly SortiePlan _plan;
        /// <summary>깃발전 전장 맵 (녹화에 남김, R-171). 이야기면 null.</summary>
        public string FlagMap { get; set; }
        private readonly BattleResult _result;
        private readonly BattleReport _report;
        private readonly string _onlineOutcome;
        private RectTransform _stamp;
        private float _stampTime;
        private readonly bool _animate;

        /// <param name="onlineOutcome">서버 확인 결과 (SyncOutcomes, 오프라인 모드면 null).</param>
        public ResultScreen(SortiePlan plan, BattleResult result, BattleReport report, string onlineOutcome = null) : this(plan, result, report, onlineOutcome, true) { }

        private ResultScreen(SortiePlan plan, BattleResult result, BattleReport report, string onlineOutcome, bool animate)
        {
            _plan = plan;
            _result = result;
            _report = report;
            _onlineOutcome = onlineOutcome;
            _animate = animate;
        }

        private void Reopen() => App.Show(new ResultScreen(_plan, _result, _report, _onlineOutcome, false) { FlagMap = FlagMap, RejectReason = RejectReason, _loot = _loot });

        /// <summary>서버가 받지 않은 까닭 (진단용, 거절일 때 띠에 작게).</summary>
        public string RejectReason { get; set; }

        public override void Build()
        {
            if (_animate) { Sfx.Play(_report.Won ? "cheer" : "gong"); }
            var (header, body, footer) = Ui.PageLayout(Root, 150);
            // 머리 줄은 쓰지 않는다 (전장 띠가 머리)
            header.gameObject.SetActive(false);
            var hs = Root.Find("HeaderShadow");
            if (hs != null) hs.gameObject.SetActive(false);
            bool won = _report.Won;

            Hero(body, won);
            Loot(body, won);
            Score(body);
            if (!won) Tip(body);
            if (_report.Betrayed.Count > 0)
            {
                var refund = new List<string>();
                foreach (var kv in _report.Refunded) refund.Add(kv.Value.ToString("N0") + " " + T("resource." + kv.Key));
                Note(body, T("ui.result.refund", string.Join(", ", refund)), new Color(0.42f, 0.25f, 0.6f));
            }
            Ours(body);
            Gains(body);
            Prisoners(body);

            // ---- 아래: 녹화 ⋯ · 계속 ----
            var recent = Ctx.RecordRecent(_plan, _result, FlagMap); // R-101: 최근에 저절로
            Button rec = null;
            rec = Ui.SecondaryButton(footer, "▶ " + T("ui.result.replay"), () => Ui.PickMenu(Root, (RectTransform)rec.transform, 420,
                (T("ui.replay.save"), "", Ctx.Replays.Find(recent.Id) != null && !Ctx.Replays.Items.Contains(recent), () => { Ctx.KeepReplay(recent.Id); Reopen(); }),
                (T("ui.result.replayList"), "", true, () => App.Show(new ReplayListScreen()))), 120, 26);
            Ui.Size(rec, width: 240);
            if (won)
            {
                bool prisoners = _report.NewPrisoners.Count > 0;
                string next = prisoners ? T("ui.result.next.prisoner") : T("ui.result.next.territory");
                var go = Ui.PrimaryButton(footer, T("ui.result.continue") + "  " + Ui.Colored(next, new Color(1f, 1f, 1f, 0.7f)), () =>
                {
                    if (prisoners) App.ShowMain("prisoner");
                    else App.ShowMain("territory");
                }, 120, 30);
                Ui.Size(go, flexibleWidth: 1);
            }
            else
            {
                var back = Ui.PrimaryButton(footer, T("ui.result.toTerritory"), () => App.ShowMain("territory"), 120, 32);
                Ui.Size(back, flexibleWidth: 1);
            }
        }

        /// <summary>빼앗은 창고 (R-216, 다시 그려도 남게).</summary>
        private System.Collections.Generic.SortedDictionary<string, long> _loot;

        /// <summary>깃발을 빼앗았으면 그 창고 (서버가 보낸 우편)를 곧바로 받아 보인다. 서버 확인이 아직이면 (대기) 우편함에서 받는다.</summary>
        private void Loot(RectTransform body, bool won)
        {
            string key = Game.Flow.TerritoryBattles.RegionOf(_plan.Step.Id);
            if (!won || !Game.Territory.FlagDefs.IsFlagKey(key) || _onlineOutcome != Game.Flow.SyncOutcomes.Accepted) return;
            var slot = Ui.Rect(body, "Loot");
            Ui.Column(slot, 0, 0);
            slot.gameObject.SetActive(false);
            void Show()
            {
                if (slot == null || _loot == null || _loot.Count == 0) return;
                slot.gameObject.SetActive(true);
                var card = Ui.Row(slot, "Card", 84, 24);
                var h = card.GetComponent<HorizontalLayoutGroup>();
                h.childForceExpandWidth = false; h.childAlignment = TextAnchor.MiddleLeft; h.padding = new RectOffset(22, 22, 0, 0);
                var bg = Ui.Background(card, Palette.Card); bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
                var t = Ui.Label(card, T("ui.result.loot"), 27, TextAnchor.MiddleLeft);
                t.fontStyle = FontStyle.Bold;
                Ui.Size(t, 84, -1, -1, 1);
                foreach (var kv in _loot) Ui.Size(Icons.Value(Ctx, card, kv.Key, "+" + kv.Value.ToString("N0"), 44f, 29, Palette.Good), 84).flexibleWidth = 0;
            }
            if (_loot != null) { Show(); return; }
            Ctx.ClaimMailWhere(m => m.Kind == Game.Online.MailKinds.TerritoryLoot && m.RegionId == key, sum => { _loot = sum; Show(); });
        }

        /// <summary>도장 찍기: 크게 → 원래 크기로 (0.35초).</summary>
        public override void Tick(float deltaTime)
        {
            if (_stamp == null || _stampTime >= 1f) return;
            _stampTime = Mathf.Min(1f, _stampTime + deltaTime / 0.35f);
            float s = Mathf.Lerp(2.2f, 1f, 1f - (1f - _stampTime) * (1f - _stampTime));
            _stamp.localScale = Vector3.one * s;
        }

        private void Go(string id) => App.ShowMain(id);

        // ---------------- 전장 띠 (출진 화면과 같은 띠) ----------------

        /// <summary>
        /// 맨 위 전장 띠: 전장 맵 위에 꼬리표(전투 이름) · 큰 "승리 / 패배" · 칩(시간 · 끝난 까닭), 오른쪽에 큰 도장(勝 주홍 · 敗 먹, 찍히는 움직임),
        /// 아래 어두운 줄 = 깃발 결과 (뽑고 꽂음 / 빼앗지 못함) · 서버 확인.
        /// </summary>
        private void Hero(RectTransform body, bool won)
        {
            long sec = _result.ElapsedSeconds.FloorToLong();
            var chips = new List<(string, Color)>
            {
                ("⏱ " + sec / 60 + ":" + (sec % 60).ToString("00"), new Color(0.3f, 0.29f, 0.27f)),
                (WhyEnded(), won ? new Color(0.22f, 0.45f, 0.26f) : new Color(0.55f, 0.18f, 0.15f)),
            };
            bool band = _plan.Step.IsTerritory || _onlineOutcome != null;
            var hero = SortiePrep.FlagBanner(Ctx, body, FlagMap, band ? 340 : 250, T(_plan.Step.NameKey), won ? SortiePrep.Gold : new Color(0.62f, 0.6f, 0.56f),
                T(won ? "ui.result.win" : "ui.result.lose"), chips);
            // 큰 도장
            _stamp = Ui.Rect(hero, "Stamp");
            _stamp.anchorMin = _stamp.anchorMax = new Vector2(1f, 1f);
            _stamp.pivot = new Vector2(0.5f, 0.5f);
            _stamp.sizeDelta = new Vector2(190f, 190f);
            _stamp.anchoredPosition = new Vector2(-130f, -125f);
            var seal = Ui.Background(_stamp, won ? Palette.Seal : new Color(0.17f, 0.15f, 0.14f));
            seal.sprite = UiShapes.Circle;
            seal.raycastTarget = false;
            var ring = Ui.Rect(_stamp, "Ring");
            Ui.Fill(ring);
            ring.offsetMin = new Vector2(10f, 10f); ring.offsetMax = new Vector2(-10f, -10f);
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(85, 4); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.color = new Color(1f, 1f, 1f, 0.55f); ri.raycastTarget = false;
            var glyph = Ui.Label(_stamp, Ctx.T(won ? "ui.result.stampWin" : "ui.result.stampLose"), 104, TextAnchor.MiddleCenter, Color.white); // 한글 한 글자 (화면에 한자를 쓰지 않음)
            glyph.font = Ui.TitleFont;
            glyph.raycastTarget = false;
            Ui.Fill(glyph.rectTransform);
            _stamp.localRotation = Quaternion.Euler(0, 0, -10f);
            if (_animate) { _stamp.localScale = Vector3.one * 2.2f; _stampTime = 0f; } else _stampTime = 1f;
            if (!band) return;
            var col = SortiePrep.Band(hero, 96f);
            if (_plan.Step.IsTerritory)
            {
                bool wander = Bands.IsStep(_plan.Step.Id); // 떠돌이 부대 (R-218)
                bool refused = _onlineOutcome == SyncOutcomes.Rejected; // 서버가 받지 않았으면 깃발은 그대로 (2026-12-06: 거절인데 "꽂았다"로 나왔음)
                var a = Ui.Label(col, (won && !refused && !wander ? "⚑ " : "") + (wander ? BandLine(won, refused) : T(refused ? "ui.result.flagRefused" : won ? "ui.result.flagSwap" : "ui.result.flagHold")), 26, TextAnchor.MiddleLeft, won && !refused ? new Color(0.72f, 0.92f, 0.7f) : Color.white);
                a.fontStyle = FontStyle.Bold; a.horizontalOverflow = HorizontalWrapMode.Overflow; a.raycastTarget = false;
                Ui.Size(a, 36);
            }
            if (_onlineOutcome != null)
            {
                var o = Ui.Label(col, T("ui.online." + _onlineOutcome) + (_onlineOutcome == SyncOutcomes.Rejected && !string.IsNullOrEmpty(RejectReason) ? " (" + RejectReason + ")" : ""), 20, TextAnchor.MiddleLeft, _onlineOutcome == SyncOutcomes.Rejected ? new Color(1f, 0.55f, 0.5f) : new Color(1f, 1f, 1f, 0.6f));
                o.horizontalOverflow = HorizontalWrapMode.Overflow; o.raycastTarget = false;
                Ui.Size(o, 28);
            }
        }

        /// <summary>떠돌이 부대 결과 한 줄: 배운 진형 · 물리침 · 짐 (다시 공격할 수 있는 때).</summary>
        private string BandLine(bool won, bool refused)
        {
            if (refused) return T("ui.result.bandRefused");
            if (!won) return T("ui.result.bandLost", (Ctx.Territory?.Flags?.ProtectSeconds ?? 0) / 60);
            return _report.FormationLearned != null ? T("ui.result.bandLearned", FormationName(_report.FormationLearned)) : T("ui.result.bandWon");
        }

        private string FormationName(string id) => Ctx.Defs.Formations.TryGetValue(id, out var f) ? T(f.NameKey) : id;

        // ---------------- 숫자 셋 ----------------

        /// <summary>한눈에 숫자 셋: 전사(빨강) · 부상(주황, 돌아옴) · 적 격파 n / 전체.</summary>
        private void Score(RectTransform body)
        {
            long dead = 0, wounded = 0;
            foreach (var u in _report.Units) { dead += u.Dead; wounded += u.Wounded; }
            int beaten = 0, enemies = 0;
            foreach (var c in _result.Corps)
            {
                if (c.Team == StoryFlow.PlayerTeam) continue;
                enemies++;
                if (c.Status != CorpsStatus.Active) beaten++;
            }
            var row = Ui.Row(body, "Score", 150, 14);
            Tile(row, T("ui.result.dead"), dead.ToString("N0"), dead > 0 ? Palette.Bad : Palette.TextDim, null);
            Tile(row, T("ui.result.wounded"), wounded.ToString("N0"), wounded > 0 ? new Color(0.85f, 0.5f, 0.12f) : Palette.TextDim, wounded <= 0 ? null : _report.Saved > 0 ? T("ui.result.savedSub", _report.Saved.ToString("N0")) : T("ui.result.woundedSub"));
            Tile(row, T("ui.result.beaten"), beaten + Ui.Colored(" / " + enemies, Palette.TextDim), beaten > 0 ? Palette.Good : Palette.TextDim, null);
        }

        private static void Tile(RectTransform row, string label, string value, Color color, string sub)
        {
            var t = Ui.Rect(row, "Tile");
            Ui.Size(t, 150, -1, -1, 1);
            var bg = Ui.Background(t, Palette.Card); bg.sprite = UiShapes.Rounded(18); bg.type = Image.Type.Sliced;
            Ui.Column(t, 0, 0).childAlignment = TextAnchor.MiddleCenter;
            var l = Ui.Label(t, label, 22, TextAnchor.MiddleCenter, Palette.TextDim);
            Ui.Size(l, 34);
            var v = Ui.Label(t, value, 46, TextAnchor.MiddleCenter, color);
            v.fontStyle = FontStyle.Bold; v.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(v, 62);
            if (sub != null) Ui.Size(Ui.Label(t, sub, 18, TextAnchor.MiddleCenter, Palette.TextDim), 26);
        }

        // ---------------- 패배 팁 · 알림 ----------------

        /// <summary>패배 팁 (R-104): 왼쪽 주홍 "!" 원 · 한 줄 · 바로가기 알약.</summary>
        private void Tip(RectTransform body)
        {
            var tip = DefeatAdvice.Load(Ctx.Data).Pick(_plan, _result, false);
            if (tip == null) return;
            var card = Ui.Card(body, "Tip", 18, 10);
            card.GetComponent<Image>().color = new Color(0.99f, 0.94f, 0.8f);
            var head = Ui.Row(card, "Head", 56, 14);
            head.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            head.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var dot = Ui.Rect(head, "Bang");
            Ui.Size(dot, 48, 48).flexibleWidth = 0;
            Ui.Background(dot, Palette.Seal).sprite = UiShapes.Circle;
            var bang = Ui.Label(dot, "!", 30, TextAnchor.MiddleCenter, Color.white);
            bang.fontStyle = FontStyle.Bold; Ui.Fill(bang.rectTransform);
            Ui.Size(Ui.Label(head, T("ui.result.tip." + tip.Id), 26), flexibleWidth: 1);
            if (tip.Shortcuts.Count == 0) return;
            var row = Ui.Row(card, "Go", 64, 10);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            row.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(62, 0, 0, 0);
            foreach (var s in tip.Shortcuts)
            {
                string go = s;
                Ui.Size(Ui.SecondaryButton(row, T("ui.result.go." + go), () => Go(go), 60, 24), width: 190).flexibleWidth = 0;
            }
        }

        private static void Note(RectTransform body, string text, Color color)
        {
            var card = Ui.Card(body, "Note", 18, 4);
            card.GetComponent<Image>().color = new Color(color.r, color.g, color.b, 0.12f);
            Ui.Label(card, text, 24, TextAnchor.MiddleLeft, color);
        }

        private static void Title(RectTransform body, string text, string hint = null)
        {
            var r = Ui.Row(body, "Title", 50, 10);
            var t = Ui.Label(r, text, 30, TextAnchor.MiddleLeft);
            t.fontStyle = FontStyle.Bold;
            Ui.Size(t, flexibleWidth: 1);
            if (hint != null) Ui.Size(Ui.Label(r, hint, 20, TextAnchor.MiddleRight, Palette.TextDim), width: 520);
        }

        // ---------------- 우리 군단 (출진 화면과 같은 카드 + 이번 전투) ----------------

        private const float StatsH = 118f;

        /// <summary>
        /// 우리 군단: 군단마다 출진 화면과 같은 부대 카드 (<see cref="SortiePrep.CorpsCard"/>) 아래에 이번 전투 줄 —
        /// 손실 막대 (살아남음 초록 · 부상 주황 · 전사 빨강) + −n, 경험치 막대 (원래 진하게 + 이번 밝게) + +n · Lv UP 금 알약, 사기 ↑↓. 다친 · 잡힌 장수는 꼬리표.
        /// </summary>
        private void Ours(RectTransform body)
        {
            var comps = _plan.Compositions;
            if (comps == null || comps.Count == 0) { OursPlain(body); return; }
            Title(body, T("ui.result.ours"), T("ui.result.hurtNote"));
            var row = Ui.HScrollRow(body, "Ours", SortiePrep.CardH + StatsH + 4, 12, 4);
            foreach (var comp in comps)
            {
                string gid = comp.GeneralId;
                string tag = null; Color tagColor = Palette.Bad;
                if (_report.CapturedOwn.Contains(gid)) tag = T("ui.result.capturedOwn");
                else if (_report.Injuries.TryGetValue(gid, out var inj)) { tag = T("ui.generals." + inj); tagColor = new Color(0.85f, 0.5f, 0.12f); }
                var holder = Ui.Rect(row, gid);
                Ui.Size(holder, SortiePrep.CardH + StatsH, SortiePrep.CardW).flexibleWidth = 0;
                var hb = Ui.Background(holder, Palette.Card); hb.sprite = UiShapes.Rounded(16); hb.type = Image.Type.Sliced;
                var top = Ui.Rect(holder, "Top");
                top.anchorMin = new Vector2(0f, 1f); top.anchorMax = Vector2.one; top.pivot = new Vector2(0.5f, 1f);
                top.sizeDelta = new Vector2(0f, SortiePrep.CardH); top.anchoredPosition = Vector2.zero;
                var v = top.gameObject.AddComponent<VerticalLayoutGroup>(); v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true;
                var card = SortiePrep.CorpsCard(Ctx, top, comp, uid => _plan.Hired?.Units.Find(u => u.UnitId == uid)?.TroopType, tag, tagColor);
                card.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // 바탕은 holder 하나 (카드 + 이번 전투 줄이 한 장)
                var stats = Ui.Rect(holder, "Stats");
                stats.anchorMin = Vector2.zero; stats.anchorMax = new Vector2(1f, 0f); stats.pivot = new Vector2(0.5f, 0f);
                stats.sizeDelta = new Vector2(-28f, StatsH - 8f); stats.anchoredPosition = new Vector2(0f, 10f);
                Ui.Column(stats, 6, 0).childAlignment = TextAnchor.UpperLeft;
                // 손실
                long start = 0, wounded = 0, dead = 0;
                Fix moraleBefore = Fix.Zero, moraleAfter = Fix.Zero; bool moraleMoved = false;
                foreach (var p in comp.Picks)
                {
                    start += p.Troops;
                    var ur = _report.Units.Find(u => u.UnitId == p.UnitId);
                    if (ur == null) continue;
                    wounded += ur.Wounded; dead += ur.Dead;
                    if (ur.MoraleAfter != ur.MoraleBefore) { moraleMoved = true; moraleBefore = ur.MoraleBefore; moraleAfter = ur.MoraleAfter; }
                }
                var lr = Ui.Row(stats, "Loss", 30, 10);
                LossBar(lr, start, wounded, dead);
                long lost = wounded + dead;
                var ln = Ui.Label(lr, lost > 0 ? "−" + lost.ToString("N0") : T("ui.result.noLoss"), 22, TextAnchor.MiddleRight, lost > 0 ? Palette.Bad : Palette.Good);
                ln.fontStyle = FontStyle.Bold; Ui.Size(ln, 30, 110).flexibleWidth = 0;
                // 경험치 · Lv UP
                if (_report.ExpGains.TryGetValue(gid, out var x))
                {
                    long need = System.Math.Max(1, Ctx.Defs.Levels.ExpToNext(x.levelAfter));
                    float baseRatio = x.levelAfter == x.levelBefore ? Mathf.Clamp01((float)x.expBefore / need) : 0f;
                    float newRatio = Mathf.Clamp01((float)x.expAfter / need);
                    var er = Ui.Row(stats, "Exp", 30, 10);
                    Bar(er, baseRatio, newRatio, new Color(0.25f, 0.5f, 0.3f), new Color(0.55f, 0.85f, 0.5f));
                    if (x.levelAfter > x.levelBefore) Pill(er, "Lv " + x.levelBefore + "→" + x.levelAfter, SortiePrep.Gold, 110);
                    else { var en = Ui.Label(er, "+" + x.gained.ToString("N0"), 20, TextAnchor.MiddleRight, Palette.Good); Ui.Size(en, 30, 110).flexibleWidth = 0; }
                }
                // 사기
                if (moraleMoved)
                {
                    bool up = moraleAfter > moraleBefore;
                    var d = up ? moraleAfter - moraleBefore : moraleBefore - moraleAfter;
                    var cl = Ui.Label(stats, T("ui.result.morale") + (up ? " ↑ +" : " ↓ −") + d.ToDisplayDouble().ToString("0.#"), 20, TextAnchor.MiddleLeft, up ? Palette.Good : Palette.Bad);
                    Ui.Size(cl, 28);
                }
            }
        }

        /// <summary>군단 정보가 없을 때 (예전 이야기 전투): 부대마다 한 줄.</summary>
        private void OursPlain(RectTransform body)
        {
            if (_report.Units.Count == 0) return;
            Title(body, T("ui.result.ours"), T("ui.result.hurtNote"));
            var card = Ui.Card(body, "Units", 18, 8);
            foreach (var u in _report.Units)
            {
                var unit = Ctx.State.FindUnit(u.UnitId);
                string troop = unit != null && Ctx.Defs.TroopTypes.TryGetValue(unit.TroopType, out var tt) ? T(tt.NameKey) : "";
                long start = 0;
                foreach (var c in _result.Corps) if (c.Units != null) foreach (var ur in c.Units) if (ur.UnitId == u.UnitId) start += ur.StartTroops;
                if (start <= 0) start = u.Losses;
                var row = Ui.Row(card, u.UnitId, 44, 10);
                Ui.Size(Ui.Label(row, Ctx.UnitLabel(u.UnitId) + " " + troop, 22), width: 300);
                LossBar(row, start, u.Wounded, u.Dead);
                Ui.Size(Ui.Label(row, "−" + u.Losses.ToString("N0"), 22, TextAnchor.MiddleRight, u.Losses > 0 ? Palette.Bad : Palette.TextDim), width: 120);
            }
        }

        /// <summary>손실 막대 (둥근): 살아남음 초록 · 부상 주황 · 전사 빨강 (전체 = 처음 병력).</summary>
        private static void LossBar(RectTransform row, long start, long wounded, long dead)
        {
            float w = start <= 0 ? 0f : Mathf.Clamp01((float)wounded / start);
            float d = start <= 0 ? 0f : Mathf.Clamp01((float)dead / start);
            var bar = BarBase(row, Palette.Good);
            Seg(bar, 1f - d - w, 1f - d, new Color(0.95f, 0.6f, 0.2f));
            Seg(bar, 1f - d, 1f, Palette.Bad);
        }

        /// <summary>게이지 막대 (둥근): 원래 양 진하게 + 이번 양 밝게.</summary>
        private static void Bar(RectTransform row, float baseRatio, float newRatio, Color baseColor, Color newColor)
        {
            var bar = BarBase(row, new Color(0f, 0f, 0f, 0.1f));
            Seg(bar, 0f, baseRatio, baseColor);
            Seg(bar, baseRatio, newRatio, newColor);
        }

        private static RectTransform BarBase(RectTransform row, Color back)
        {
            var holder = Ui.Rect(row, "BarHolder");
            Ui.Size(holder, 30, -1, -1, 1);
            var bar = Ui.Rect(holder, "Bar");
            bar.anchorMin = new Vector2(0f, 0.5f); bar.anchorMax = new Vector2(1f, 0.5f); bar.sizeDelta = new Vector2(0f, 14f);
            var bg = Ui.Background(bar, back); bg.sprite = UiShapes.Rounded(7); bg.type = Image.Type.Sliced;
            bar.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            return bar;
        }

        private static void Seg(RectTransform bar, float from, float to, Color c)
        {
            if (to <= from) return;
            var s = Ui.Rect(bar, "Seg");
            s.anchorMin = new Vector2(from, 0f);
            s.anchorMax = new Vector2(to, 1f);
            s.offsetMin = s.offsetMax = Vector2.zero;
            Ui.Background(s, c).raycastTarget = false;
        }

        private static void Pill(RectTransform row, string text, Color color, float width)
        {
            var p = Ui.Rect(row, "Pill");
            Ui.Size(p, 30, width).flexibleWidth = 0;
            var b = Ui.Background(p, color); b.sprite = UiShapes.Rounded(15); b.type = Image.Type.Sliced;
            var t = Ui.Label(p, text, 18, TextAnchor.MiddleCenter, new Color(0.18f, 0.12f, 0.04f));
            t.fontStyle = FontStyle.Bold; t.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(t.rectTransform);
        }

        // ---------------- 얻은 것 (아이콘 칸) ----------------

        /// <summary>얻은 것: 칸마다 아이콘 + 값 + 흐린 설명 (곡식 포획 · 엽전 · 치장), 숨은 보상은 주홍 테 칸 + [도감 ›].</summary>
        private void Gains(RectTransform body)
        {
            var tiles = new List<System.Action<RectTransform>>();
            if (_report.FormationLearned != null && _onlineOutcome != SyncOutcomes.Rejected) tiles.Add(r => TextTile(r, FormationName(_report.FormationLearned), T("ui.result.formationNote")));
            if (_report.SupplyCaptured > 0) tiles.Add(r => GainTile(r, Game.Economy.ResourceIds.Supply, "+" + _report.SupplyCaptured.ToString("N0"), T("ui.result.caughtNote")));
            if (_report.CosmeticRefundGold > 0) tiles.Add(r => GainTile(r, Game.Economy.ResourceIds.Gold, "+" + _report.CosmeticRefundGold.ToString("N0"), T("ui.result.cosmeticRefundNote")));
            foreach (var c in _report.Cosmetics) { string id = c; tiles.Add(r => TextTile(r, T("cos." + id), T("ui.result.cosmeticNote"))); }
            if (tiles.Count == 0 && _report.Secrets.Count == 0) return;
            Title(body, T("ui.result.sec.gained"));
            if (tiles.Count > 0)
            {
                var row = Ui.HScrollRow(body, "Gains", 150, 12, 4);
                foreach (var t in tiles) t(row);
            }
            foreach (var s in _report.Secrets)
            {
                var sc = Ui.Card(body, s.SecretId, 16, 4);
                var o = sc.gameObject.AddComponent<Outline>();
                o.effectColor = Palette.Seal;
                o.effectDistance = new Vector2(3, -3);
                var row = Ui.Row(sc, "Row", 64, 12);
                Pill(row, T("ui.gacha.newTag"), Palette.Seal, 90);
                Ui.Size(Ui.Label(row, T("ui.result.secretFound") + "  " + SecretText.Found(Ctx, s), 22), flexibleWidth: 1);
                if (s.CosmeticRefundGold > 0) Icons.Value(Ctx, row, Game.Economy.ResourceIds.Gold, "+" + s.CosmeticRefundGold.ToString("N0"), 32, 22);
                Ui.Size(Ui.SecondaryButton(row, T("ui.result.toCodex"), () => App.ShowMain("codex"), 56, 22), width: 150).flexibleWidth = 0;
            }
        }

        private RectTransform TileBase(RectTransform row)
        {
            var t = Ui.Rect(row, "Gain");
            Ui.Size(t, 150, 230).flexibleWidth = 0;
            var bg = Ui.Background(t, Palette.Card); bg.sprite = UiShapes.Rounded(18); bg.type = Image.Type.Sliced;
            Ui.Column(t, 4, 0).childAlignment = TextAnchor.MiddleCenter;
            return t;
        }

        private void GainTile(RectTransform row, string resource, string value, string note)
        {
            var t = TileBase(row);
            var holder = Ui.Rect(t, "Icon");
            Ui.Size(holder, 64);
            var vh = holder.gameObject.AddComponent<HorizontalLayoutGroup>();
            vh.childAlignment = TextAnchor.MiddleCenter; vh.childControlWidth = vh.childControlHeight = true; vh.childForceExpandWidth = false;
            Icons.Value(Ctx, holder, resource, value, 48, 32, Palette.Good);
            var n = Ui.Label(t, note, 19, TextAnchor.MiddleCenter, Palette.TextDim);
            Ui.Size(n, 30);
        }

        private void TextTile(RectTransform row, string value, string note)
        {
            var t = TileBase(row);
            var v = Ui.Label(t, value, 24, TextAnchor.MiddleCenter, Palette.Text);
            v.fontStyle = FontStyle.Bold;
            Ui.Size(v, 64);
            Ui.Size(Ui.Label(t, note, 19, TextAnchor.MiddleCenter, Palette.TextDim), 30);
        }

        // ---------------- 포로 · 다친 장수 (초상 칸) ----------------

        /// <summary>잡은 적 장수 (초록 "잡음") · 잡힌 우리 장수 (빨강) — 초상 칸. 다친 장수는 군단 카드 꼬리표.</summary>
        private void Prisoners(RectTransform body)
        {
            if (_report.NewPrisoners.Count == 0 && _report.CapturedOwn.Count == 0) return;
            Title(body, T("ui.result.sec.prisoners"), _report.NewPrisoners.Count > 0 ? T("ui.result.prisonerHint") : null);
            var row = Ui.HScrollRow(body, "Prisoners", 210, 12, 4);
            foreach (var id in _report.NewPrisoners) Face(row, id, T("ui.result.captured"), Palette.Good, Palette.Enemy);
            foreach (var id in _report.CapturedOwn) Face(row, id, T("ui.result.capturedOwn"), Palette.Bad, Palette.Ally);
        }

        private void Face(RectTransform row, string id, string tag, Color tagColor, Color team)
        {
            var t = Ui.Rect(row, id);
            Ui.Size(t, 210, 190).flexibleWidth = 0;
            var bg = Ui.Background(t, Palette.Card); bg.sprite = UiShapes.Rounded(18); bg.type = Image.Type.Sliced;
            var col = Ui.Column(t, 6, 0);
            col.childAlignment = TextAnchor.MiddleCenter; col.childForceExpandWidth = false;
            col.padding = new RectOffset(0, 0, 14, 10);
            var pic = Ui.Rect(t, "Pic");
            Ui.Size(pic, 100, 100).flexibleWidth = 0;
            new Portrait(pic, 100, true).Show(id, Ctx.GeneralName(id), team);
            var n = Ui.Label(t, Ctx.GeneralName(id), 22, TextAnchor.MiddleCenter);
            n.fontStyle = FontStyle.Bold; n.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(n, 30, 170);
            Pill(t, tag, tagColor, 110);
        }

        /// <summary>끝난 까닭을 구체적으로: 승패 조건이면 누가 무엇으로 졌는지 (총대장 퇴각 / 모두 물러남 / 그 밖의 조건).</summary>
        private string WhyEnded()
        {
            // 병사 단위 전투의 끝 (R-170): 무너짐 · 전멸 = 모두 물러남, 총대장 = 총대장, 시간 · 깃발
            switch (_result.EndReason)
            {
                case "wiped": case "routed": return T(_report.Won ? "ui.result.why.allEnemy" : "ui.result.why.allOwn");
                case "general": case "generalFled": return T(_report.Won ? "ui.result.why.commanderEnemy" : "ui.result.why.commanderOwn");
                case "time": return T("ui.result.endReason.timeLimit");
                case "flag": return T("ui.result.endReason.flag");
            }
            if (_result.EndReason != "defeat" || _plan?.Setup == null) return T("ui.result.endReason." + _result.EndReason);
            string loser = _report.Won ? StoryFlow.EnemyTeam : StoryFlow.PlayerTeam;
            bool anyIn = false;
            CorpsSetup commander = null;
            foreach (var c in _plan.Setup.Corps)
            {
                if (c.Team != loser) continue;
                if (c.Role == "commander") commander = c;
                var r = _result.Find(c.Id);
                if (r != null && r.Status == CorpsStatus.Active) anyIn = true;
            }
            if (!anyIn) return T(_report.Won ? "ui.result.why.allEnemy" : "ui.result.why.allOwn");
            var cr = commander == null ? null : _result.Find(commander.Id);
            if (cr != null && cr.Status != CorpsStatus.Active) return T(_report.Won ? "ui.result.why.commanderEnemy" : "ui.result.why.commanderOwn");
            return T("ui.result.why.other");
        }
    }
}
