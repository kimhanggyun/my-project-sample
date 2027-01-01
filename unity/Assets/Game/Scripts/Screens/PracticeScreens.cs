using System.Collections.Generic;
using Game.Campaign.Roster;
using Game.Flow;
using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 대결 연습 탭 (general-growth.md 2.4, R-59, 2027-01-01 사용자 시안):
    /// 고른 장수 카드 하나 (얼굴 · 이름 Lv · 능력치) + [장수 바꾸기] → 아래 판에서 고르기 ([등급 ▾] [정렬 ▾] · 넷씩, 2027-01-02 사용자 시안),
    /// 일기토 · 논쟁 묶음 = 전적 · 고른 장수의 능력치 · 다음 보상까지 점수 막대 · 상대 셋 (얼굴 · 난이도 마름모 · 견줌 막대 · 승리 · 패배 점수 · [대결]).
    /// 맹장은 숨은 보상이라 여기에 보이지 않는다.
    /// </summary>
    public sealed class PracticeTabView : ITabView
    {
        private static string _selected;
        /// <summary>고르기 판의 등급 · 정렬 (앱을 켜 둔 동안 기억).</summary>
        private static string _grade;
        private static string _sort = GeneralSorts.Grade;
        private static readonly Color[] TierColors = { new Color(0.24f, 0.48f, 0.25f), new Color(0.75f, 0.55f, 0.18f), new Color(0.62f, 0.20f, 0.17f) };
        private static readonly Color EvenColor = new Color(0.66f, 0.47f, 0.13f);

        public void Build(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            void Again() { Ui.Clear(root); Build(app, root); }
            var list = Ui.ScrollList(root, "Practice", 16, 16);
            ScrollMemory.Keep(list, "practice");
            Ui.Fill((RectTransform)list.parent.parent);
            var rules = ctx.Defs.Practice; // 연습 규칙 파일이 없으면 null → 준비 중 안내 (검토 7-43)
            int limit = rules == null ? 0 : rules.DailyLimit;
            long now = ctx.Clock.UtcNow.ToUnixTimeSeconds();
            Ui.HeaderRow(list, ctx.T("ui.practice.title"), limit > 0 ? ctx.T("ui.practice.today", PracticeService.TodayCount(ctx.Defs, ctx.State, now), limit) : null);
            if (rules == null || !rules.Enabled) { Ui.Label(list, ctx.T("ui.tab.comingSoon"), Ui.FontSmall); return; }

            if (ctx.State.FindGeneral(_selected) == null)
            {
                var first = GeneralRoster.Sorted(ctx.Defs, ctx.State.Generals, _sort);
                if (first.Count == 0) { Ui.EmptyNote(list, ctx.T("ui.filter.none")); return; }
                _selected = first[0].GeneralId;
            }
            var g = ctx.State.FindGeneral(_selected);
            Chosen(ctx, list, g, () => PickSheet(ctx, app.CurrentRoot, Again));
            var svc = new PracticeService(ctx.Defs);
            foreach (var cid in new[] { "duel", "debate" })
                if (ctx.Defs.Contests.TryGetValue(cid, out var def)) Section(app, list, svc, g, cid, def.Stat, now);
        }

        // ---------------- 고른 장수 · 장수 고르기 ----------------

        /// <summary>고른 장수 카드: 얼굴 · 이름 Lv (부상이면 상태) · 능력치 · [장수 바꾸기].</summary>
        private static void Chosen(GameContext ctx, RectTransform list, GeneralState g, System.Action change)
        {
            const float Pic = 150f;
            var card = Ui.Card(list, "Chosen", 20, 0);
            var row = Line(card, "Row", Pic, 20);
            var pic = Ui.Rect(row, "Pic");
            Ui.Size(pic, Pic, Pic).flexibleWidth = 0;
            new Portrait(Top(Ui.Rect(pic, "Face"), 0, Pic, Pic), Pic, true).Show(g.GeneralId, ctx.GeneralName(g.GeneralId), Palette.Ally);
            var col = Ui.Rect(row, "Info");
            Ui.Size(col, Pic, 0, -1, 1);
            Ui.Column(col, 12, 0).childAlignment = TextAnchor.MiddleLeft;
            var nr = Line(col, "Name", 50, 14);
            Free(Ui.Label(nr, ctx.GeneralName(g.GeneralId) + "  <size=26>" + Ui.Colored("Lv." + g.Level, Palette.TextDim) + "</size>", 36, TextAnchor.MiddleLeft), 50).fontStyle = FontStyle.Bold;
            if (g.Status != GeneralStatus.Available) Ui.Tag(nr, ctx.T("ui.generals." + g.Status), Cards.StatusColor(g.Status), 20, 40); // 부상이어도 연습은 됨 — 알림일 뿐
            Icons.Stats(ctx, col, Stat(ctx, g, "leadership"), Stat(ctx, g, "might"), Stat(ctx, g, "intellect"), 42, 30);
            Ui.Size(Ui.SecondaryButton(row, ctx.T("ui.practice.change"), change, 84, 26), 84, 220).flexibleWidth = 0;
        }

        /// <summary>장수 고르기 판: 인원 · [등급 ▾] [정렬 ▾] · 작은 장수 칸 넷씩 (얼굴 · 이름 · 무력 · 지력, 고른 장수 = 초록 테두리). 보이는 줄부터 만든다.</summary>
        private static void PickSheet(GameContext ctx, RectTransform root, System.Action again)
        {
            const int Cols = 4;
            const float CellH = 284f;
            var (content, close) = Ui.BottomSheet(root, null, 1500f);
            Ui.Column(content, 14, 0);
            void Fill()
            {
                Ui.Clear(content);
                var generals = GeneralRoster.Sorted(ctx.Defs, GeneralRoster.OfGrade(ctx.Defs, ctx.State.Generals, _grade), _sort);
                var head = Ui.HeaderRow(content, ctx.T("ui.practice.pick"), ctx.T("ui.generals.count", generals.Count.ToString("N0")));
                GeneralsTabView.GradeButton(ctx, head, root, _grade, ctx.State.Generals, id => { _grade = id; Fill(); });
                GeneralsTabView.SortButton(ctx, head, root, _sort, by => { _sort = by; Fill(); });
                var list = Ui.ScrollList(content, "Generals", 12, 4);
                Ui.Size((RectTransform)list.parent.parent, flexibleHeight: 1);
                if (generals.Count == 0) { Ui.EmptyNote(list, ctx.T("ui.filter.none")); return; }
                LazyCards.Add(list, (generals.Count + Cols - 1) / Cols, 14f, _ => CellH, (r, host) =>
                {
                    for (int i = r * Cols; i < System.Math.Min(generals.Count, (r + 1) * Cols); i++) PickCell(ctx, Cards.GridCell(host, i % Cols, Cols), generals[i], id => { _selected = id; close(); again(); });
                });
            }
            Fill();
        }

        /// <summary>캡처 투어: 장수 고르기 판을 연다.</summary>
        internal static void PickForTour(GameApp app) => PickSheet(app.Context, app.CurrentRoot, () => { });

        private static void PickCell(GameContext ctx, RectTransform cell, GeneralState g, System.Action<string> pick)
        {
            string id = g.GeneralId;
            ctx.Defs.Generals.TryGetValue(id, out var def);
            Cards.SmallGeneral(ctx, cell, id, def?.Grade, () => { Sfx.Play("click", 0.5f); pick(id); }, 44f);
            if (g.Status != GeneralStatus.Available)
            {
                var band = Top(Ui.Rect(cell, "Status"), 142, 150, 28);
                var bi = Ui.Background(band, Cards.StatusColor(g.Status));
                bi.sprite = UiShapes.Rounded(8); bi.type = Image.Type.Sliced; bi.raycastTarget = false;
                var bt = Ui.Label(band, ctx.T("ui.generals." + g.Status), 18, TextAnchor.MiddleCenter, Color.white);
                bt.fontStyle = FontStyle.Bold; bt.raycastTarget = false;
                Ui.Fill(bt.rectTransform);
            }
            var stats = Ui.Rect(cell, "Stats");
            stats.anchorMin = Vector2.zero; stats.anchorMax = new Vector2(1f, 0f); stats.pivot = new Vector2(0.5f, 0f);
            stats.sizeDelta = new Vector2(0f, 38f); stats.anchoredPosition = new Vector2(0f, 14f);
            var h = stats.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 16; h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            foreach (var sid in new[] { "might", "intellect" }) Icons.Value(ctx, stats, sid, Stat(ctx, g, sid).ToString(), 32, 24);
            foreach (var gr in stats.GetComponentsInChildren<Graphic>()) gr.raycastTarget = false;
            if (id != _selected) return;
            var ring = Ui.Fill(Ui.Rect(cell, "Ring"));
            ring.offsetMin = new Vector2(-4f, -4f); ring.offsetMax = new Vector2(4f, 4f);
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(18, 8); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
            ri.color = Palette.Good;
        }

        /// <summary>칸 위 가운데에서 y만큼 아래에 놓는다.</summary>
        private static RectTransform Top(RectTransform rt, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(0f, -y);
            return rt;
        }

        private static long Stat(GameContext ctx, GeneralState g, string id) => CorpsValidator.EffectiveStat(ctx.Defs, g, id).FloorToLong();

        // ---------------- 일기토 · 논쟁 묶음 ----------------

        private static void Section(GameApp app, RectTransform list, PracticeService svc, GeneralState g, string cid, string stat, long now)
        {
            var ctx = app.Context;
            long me = Stat(ctx, g, stat);
            var sec = Ui.Card(list, "Fight_" + cid, 20, 12);

            // 머리: 일기토  5승 1패 ……… 아이유 (칼) 50
            var hr = Line(sec, "Head", 52, 14);
            var title = Free(Ui.Label(hr, ctx.T("ui.contest." + cid), 32, TextAnchor.MiddleLeft), 52);
            title.font = Ui.TitleFont; title.fontStyle = FontStyle.Bold;
            var rec = PracticeService.RecordOf(g, cid);
            Free(Ui.Label(hr, Ui.Colored(ctx.T("ui.general.record.wins", rec.wins), Palette.Good), 32, TextAnchor.MiddleLeft), 52).fontStyle = FontStyle.Bold;
            Free(Ui.Label(hr, ctx.T("ui.general.record.losses", rec.losses), 24, TextAnchor.MiddleLeft, Palette.TextDim), 52);
            Gap(hr);
            Free(Ui.Label(hr, ctx.GeneralName(g.GeneralId), 24, TextAnchor.MiddleRight), 52).fontStyle = FontStyle.Bold;
            var mine = Icons.Value(ctx, hr, stat, me.ToString(), 36, 28);
            mine.GetComponentInChildren<Text>().fontStyle = FontStyle.Bold;

            // 다음 보상까지: 무력 +1 ……… 5 / 100점
            var (reward, value, target) = PracticeDuel.Next(ctx, svc, g, cid);
            if (target > 0)
            {
                var pr = Line(sec, "Next", 30, 8);
                Free(Ui.Label(pr, reward, 22, TextAnchor.MiddleLeft), 30);
                Gap(pr);
                Free(Ui.Label(pr, ctx.T("ui.practice.points", value, target), 22, TextAnchor.MiddleRight, Palette.TextDim), 30);
                Ui.SetGauge(Ui.Gauge(sec, Palette.Good, 10), (float)value / target);
            }

            var row = Ui.Row(sec, "Opponents", 372, 12);
            int tier = 0;
            foreach (var o in ctx.Defs.Practice.Opponents)
                Opponent(app, row, svc.Check(ctx.State, g.GeneralId, cid, o.Id, now) == PracticeService.Ok, g.GeneralId, cid, o, me, tier++);
        }

        private static void Opponent(GameApp app, RectTransform row, bool can, string generalId, string cid, Game.Data.Defs.PracticeOpponentDef o, long me, int tier)
        {
            var ctx = app.Context;
            Color tc = TierColors[System.Math.Min(tier, TierColors.Length - 1)];
            long them = o.Stat.FloorToLong();
            var card = Ui.Rect(row, "O_" + o.Id);
            Ui.Size(card, 372, -1, -1, 1);
            var bg = Ui.Background(card, Color.Lerp(Palette.Card, tc, 0.08f));
            bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
            var col = Ui.Rect(card, "Col");
            Ui.Fill(col);
            col.offsetMin = new Vector2(14f, 14f); col.offsetMax = new Vector2(-14f, -14f);
            Ui.Column(col, 6, 0).childAlignment = TextAnchor.UpperCenter;

            var face = Ui.Rect(col, "Face");
            Ui.Size(face, 112);
            new Portrait(Top(Ui.Rect(face, "Pic"), 0, 112, 112), 112, true).Show(o.Face, ctx.T(o.NameKey), Palette.Enemy, tc);
            var name = Ui.Label(col, ctx.T(o.NameKey), 24, TextAnchor.MiddleCenter);
            name.fontStyle = FontStyle.Bold;
            Ui.Size(name, 32);

            // 난이도: 마름모 하나 ~ 셋
            var marks = Ui.Rect(col, "Tier");
            Ui.Size(marks, 20);
            for (int i = 0; i <= tier; i++)
            {
                var d = Ui.Rect(marks, "D" + i);
                d.anchorMin = d.anchorMax = d.pivot = new Vector2(0.5f, 0.5f);
                d.sizeDelta = new Vector2(13, 13);
                d.anchoredPosition = new Vector2((i - tier * 0.5f) * 26f, 0f);
                d.localRotation = Quaternion.Euler(0f, 0f, 45f);
                Ui.Background(d, tc).raycastTarget = false;
            }

            // 견줌: 내 값 | 이길 만함 | 상대 값, 그 아래 둘로 나뉜 막대
            string verdict = me >= them + 5 ? "easy" : me >= them - 5 ? "even" : "hard";
            Color vc = verdict == "easy" ? Palette.Good : verdict == "even" ? EvenColor : Palette.Bad;
            var cmp = Line(col, "Compare", 34, 4);
            Free(Ui.Label(cmp, me.ToString(), 26, TextAnchor.MiddleLeft), 34).fontStyle = FontStyle.Bold;
            var vt = Ui.Label(cmp, ctx.T("ui.practice.verdict." + verdict), 20, TextAnchor.MiddleCenter, vc);
            vt.fontStyle = FontStyle.Bold; vt.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(vt, 34, 0, -1, 1);
            Free(Ui.Label(cmp, them.ToString(), 26, TextAnchor.MiddleRight, Palette.TextDim), 34).fontStyle = FontStyle.Bold;
            Ui.SetGauge(Ui.Gauge(col, vc, 8), me + them > 0 ? (float)me / (me + them) : 0.5f);

            var pts = Ui.Label(col, Ui.Colored(ctx.T("ui.practice.winPoints", o.Points), Palette.Good) + Ui.Colored(" · ", Palette.TextDim) + Ui.Colored(ctx.T("ui.practice.losePoints", o.Points), Palette.Bad), 22, TextAnchor.MiddleCenter);
            pts.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(pts, 34);
            var go = Ui.PrimaryButton(col, ctx.T("ui.practice.go"), () => PracticeDuel.Start(app, generalId, cid, o.Id), 60, 26);
            Ui.SetPrimaryEnabled(go, can);
        }

        /// <summary>왼쪽부터 글자 폭만큼씩 놓는 줄.</summary>
        private static RectTransform Line(Transform parent, string name, float height, int spacing)
        {
            var r = Ui.Row(parent, name, height, spacing);
            var h = r.GetComponent<HorizontalLayoutGroup>();
            h.childForceExpandWidth = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            return r;
        }

        /// <summary>남는 폭을 차지하는 빈 칸.</summary>
        private static void Gap(RectTransform line) => Ui.Size(Ui.Rect(line, "Gap"), 1, 0, -1, 1);

        private static Text Free(Text t, float height)
        {
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(t, height).flexibleWidth = 0;
            return t;
        }
    }

    /// <summary>
    /// 연습 대결 한 판 (R-59): 대결 화면(ContestScreen)을 열고, 끝나는 순간 (중간에 나가면 물러난 것으로) 같은 시드·선택을 행동으로 반영한다 (서버도 같은 규칙).
    /// 결과는 대결 화면이 그 자리에서 보여 준다.
    /// </summary>
    public static class PracticeDuel
    {
        public static void Start(GameApp app, string generalId, string contestId, string opponentId, bool auto = false)
        {
            var ctx = app.Context;
            var svc = new PracticeService(ctx.Defs);
            var match = svc.Start(ctx.State, generalId, contestId, opponentId, ctx.NewSeed(), ctx.Clock.UtcNow.ToUnixTimeSeconds());
            if (match == null)
            {
                app.ShowMain("practice");
                Toast.Error(ctx, ctx.T("ui.practice.cannot"));
                return;
            }
            app.Show(new ContestScreen(new PracticeContestPlay(ctx.Defs, match), _ => Settle(ctx, svc, match),
                () => app.ShowMain("practice"), on => Start(app, generalId, contestId, opponentId, on), auto));
        }

        private static ContestScreen.Outcome Settle(GameContext ctx, PracticeService svc, PracticeMatch match)
        {
            var action = match.ToAction(ctx.Clock.UtcNow.ToUnixTimeSeconds());
            var copy = SaveJson.Read(SaveJson.Write(ctx.State));
            ctx.Actions.CatchUp(copy, action.DoneAtUnixSeconds); // 실제 적용(Do)처럼 그 시각까지의 시간 경과를 먼저 — 그 사이 부상이 풀리면 결과가 달라졌다 (검토 5-12)
            var show = new ContestScreen.Outcome();
            var (_, before, _) = Next(ctx, svc, copy.FindGeneral(match.GeneralId), match.ContestId);
            var o = svc.Apply(copy, action); // 화면 표시용 미리보기
            if (o == null || !ctx.Do(action)) { show.Error = ctx.T("ui.practice.notSaved"); return show; }
            (show.Next, show.After, show.Target) = Next(ctx, svc, copy.FindGeneral(match.GeneralId), match.ContestId);
            show.Before = before;
            show.Points = o.Points;
            foreach (var r in o.Rewards) show.Lines.Add(ctx.T("ui.practice.reward", r.Stat != null ? StatName(ctx, r.Stat) + " +" + r.Add.FloorToLong() : ctx.T("trait." + r.Trait)));
            foreach (var f in o.Secrets) show.Lines.Add(ctx.T("ui.practice.secret") + "  " + SecretText.Found(ctx, f));
            return show;
        }

        private static string StatName(GameContext ctx, string id) => ctx.Defs.Stats.TryGetValue(id, out var d) ? ctx.T(d.NameKey) : id;

        /// <summary>이 대결의 다음 보상: 이름 · 지금 값 · 목표 (없으면 목표 0).</summary>
        public static (string name, long value, long target) Next(GameContext ctx, PracticeService svc, GeneralState g, string contestId)
        {
            foreach (var p in svc.Progress(g))
                if (p.track.Track == contestId && p.target > 0)
                    return (p.rule.RewardStat != null ? StatName(ctx, p.rule.RewardStat) + " +" + p.rule.RewardAdd.FloorToLong() : ctx.T("trait." + p.rule.RewardTrait), p.value, p.target);
            return (null, 0, 0);
        }
    }
}
