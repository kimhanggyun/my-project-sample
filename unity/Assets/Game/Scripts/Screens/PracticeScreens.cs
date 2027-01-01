using System.Collections.Generic;
using System.Text;
using Game.Battle.Model.Contests;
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
    /// 머리 = 제목 · [등급 ▾] [정렬 ▾] (장수 탭과 같은 단추), 그 아래 장수 가로 줄 (초상 · 이름 Lv · 깃발 · 칼 · 책 세로, 부상이면 초상 아래 띠),
    /// 일기토 · 논쟁 묶음 = 전적 · 고른 장수의 능력치 · 다음 보상까지 점수 막대 · 상대 셋 (얼굴 · 난이도 마름모 · 견줌 막대 · 승리 점수 · [대결]).
    /// 맹장은 숨은 보상이라 여기에 보이지 않는다.
    /// </summary>
    public sealed class PracticeTabView : ITabView
    {
        private const int PageSize = 40;
        private static string _selected;
        /// <summary>고른 등급 · 정렬 (앱을 켜 둔 동안 기억), 줄에 보이는 장수 수.</summary>
        private static string _grade;
        private static string _sort = GeneralSorts.Grade;
        private static int _shown = PageSize;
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
            var head = Ui.HeaderRow(list, ctx.T("ui.practice.title"), limit > 0 ? ctx.T("ui.practice.today", PracticeService.TodayCount(ctx.Defs, ctx.State, now), limit) : null);
            if (rules == null || !rules.Enabled) { Ui.Label(list, ctx.T("ui.tab.comingSoon"), Ui.FontSmall); return; }
            GeneralsTabView.GradeButton(ctx, head, root, _grade, ctx.State.Generals, id => { _grade = id; _shown = PageSize; Again(); });
            GeneralsTabView.SortButton(ctx, head, root, _sort, by => { _sort = by; _shown = PageSize; Again(); });

            var generals = GeneralRoster.Sorted(ctx.Defs, GeneralRoster.OfGrade(ctx.Defs, ctx.State.Generals, _grade), _sort);
            if (generals.Count == 0) { Ui.EmptyNote(list, ctx.T("ui.filter.none")); return; }
            if (generals.Find(x => x.GeneralId == _selected) == null) _selected = generals[0].GeneralId;
            Strip(ctx, list, generals, Again);

            var g = ctx.State.FindGeneral(_selected);
            var svc = new PracticeService(ctx.Defs);
            foreach (var cid in new[] { "duel", "debate" })
                if (ctx.Defs.Contests.TryGetValue(cid, out var def)) Section(app, list, svc, g, cid, def.Stat, now);
        }

        // ---------------- 장수 가로 줄 ----------------

        private static void Strip(GameContext ctx, RectTransform list, List<GeneralState> generals, System.Action again)
        {
            const float H = 292, W = 172, Pic = 112;
            var strip = Ui.HScrollRow(list, "Pick", H, 12, 4);
            ScrollMemory.Keep(strip, "practice.pick." + _grade + "." + _sort);
            for (int i = 0; i < generals.Count && i < _shown; i++)
            {
                var gs = generals[i];
                string id = gs.GeneralId;
                bool on = id == _selected;
                var cell = Ui.Rect(strip, "G_" + id);
                Ui.Size(cell, H - 8, W).flexibleWidth = 0;
                var bg = Ui.Background(cell, on ? Color.Lerp(Palette.Card, Palette.Good, 0.16f) : Palette.Card);
                bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
                if (on) { var o = cell.gameObject.AddComponent<Outline>(); o.effectColor = Palette.Good; o.effectDistance = new Vector2(3f, -3f); }
                var pic = Top(Ui.Rect(cell, "Pic"), 10, Pic, Pic);
                new Portrait(pic, Pic, true).Show(id, ctx.GeneralName(id), Palette.Ally);
                if (gs.Status != GeneralStatus.Available)
                {
                    // 상태 띠 (부상이어도 연습은 됨 — 알림일 뿐)
                    var band = Top(Ui.Rect(cell, "Status"), 10 + Pic - 26, W - 24, 28);
                    var bi = Ui.Background(band, Cards.StatusColor(gs.Status));
                    bi.sprite = UiShapes.Rounded(8); bi.type = Image.Type.Sliced; bi.raycastTarget = false;
                    var bt = Ui.Label(band, ctx.T("ui.generals." + gs.Status), 18, TextAnchor.MiddleCenter, Color.white);
                    bt.fontStyle = FontStyle.Bold; bt.raycastTarget = false;
                    Ui.Fill(bt.rectTransform);
                }
                var nm = Ui.Label(cell, ctx.GeneralName(id) + " " + Ui.Colored("Lv." + gs.Level, Palette.TextDim), 20, TextAnchor.MiddleCenter);
                nm.fontStyle = FontStyle.Bold; nm.raycastTarget = false; nm.horizontalOverflow = HorizontalWrapMode.Overflow;
                Top(nm.rectTransform, 14 + Pic, W - 8, 30);
                float y = 14 + Pic + 34;
                foreach (var sid in new[] { "leadership", "might", "intellect" })
                {
                    var v = Top(Icons.Value(ctx, cell, sid, Stat(ctx, gs, sid).ToString(), 32, 24), y, 92, 36);
                    foreach (var gr in v.GetComponentsInChildren<Graphic>()) gr.raycastTarget = false;
                    y += 38;
                }
                var b = cell.gameObject.AddComponent<Button>();
                b.targetGraphic = bg;
                b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); _selected = id; again(); });
            }
            if (generals.Count > _shown)
            {
                var more = Ui.SecondaryButton(strip, ctx.T("ui.codex.more", _shown.ToString("N0"), generals.Count.ToString("N0")), () => { _shown += PageSize; again(); }, H - 8, 22);
                Ui.Size(more, H - 8, W).flexibleWidth = 0;
            }
            Ui.MoreHint((RectTransform)strip.parent.parent, H, Palette.Background);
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
            foreach (var p in svc.Progress(g))
            {
                if (p.track.Track != cid || p.target <= 0) continue;
                string reward = p.rule.RewardStat != null
                    ? (ctx.Defs.Stats.TryGetValue(p.rule.RewardStat, out var sd) ? ctx.T(sd.NameKey) : p.rule.RewardStat) + " +" + p.rule.RewardAdd.FloorToLong()
                    : ctx.T("trait." + p.rule.RewardTrait);
                var pr = Line(sec, "Next", 30, 8);
                Free(Ui.Label(pr, reward, 22, TextAnchor.MiddleLeft), 30);
                Gap(pr);
                Free(Ui.Label(pr, ctx.T("ui.practice.points", p.value, p.target), 22, TextAnchor.MiddleRight, Palette.TextDim), 30);
                Ui.SetGauge(Ui.Gauge(sec, Palette.Good, 10), (float)p.value / p.target);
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

            Ui.Size(Ui.Label(col, ctx.T("ui.practice.winPoints", o.Points), 22, TextAnchor.MiddleCenter), 34);
            var go = Ui.PrimaryButton(col, ctx.T("ui.practice.go"), () => PracticeScreen.Start(app, generalId, cid, o.Id), 60, 26);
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
    /// 연습 대결 (R-59): 전투 대결과 같은 화면(ContestScreen)에서 장수가 마주 서서 싸운다.
    /// 끝나면 같은 시드·선택을 행동으로 반영하고 (서버도 같은 규칙) 결과·보상 화면을 보여 준다.
    /// </summary>
    public sealed class PracticeScreen : GameScreen
    {
        private readonly PracticeOutcome _outcome;
        private readonly bool _saved;
        private readonly string _generalId, _contestId;

        private PracticeScreen(string generalId, string contestId, PracticeOutcome outcome, bool saved)
        {
            _generalId = generalId;
            _contestId = contestId;
            _outcome = outcome;
            _saved = saved;
        }

        public static void Start(GameApp app, string generalId, string contestId, string opponentId)
        {
            var ctx = app.Context;
            var svc = new PracticeService(ctx.Defs);
            var match = svc.Start(ctx.State, generalId, contestId, opponentId, ctx.NewSeed(), ctx.Clock.UtcNow.ToUnixTimeSeconds());
            if (match == null) { app.Show(new PracticeScreen(generalId, contestId, null, false)); return; }
            var play = new PracticeContestPlay(ctx.Defs, match);
            app.Show(new ContestScreen(play, () =>
            {
                var action = match.ToAction(ctx.Clock.UtcNow.ToUnixTimeSeconds());
                var copy = SaveJson.Read(SaveJson.Write(ctx.State));
                ctx.Actions.CatchUp(copy, action.DoneAtUnixSeconds); // 실제 적용(Do)처럼 그 시각까지의 시간 경과를 먼저 — 그 사이 부상이 풀리면 결과가 달라졌다 (검토 5-12)
                var outcome = svc.Apply(copy, action); // 화면 표시용 미리보기
                bool saved = outcome != null && ctx.Do(action);
                app.Show(new PracticeScreen(generalId, contestId, outcome, saved));
            }, "ui.practice.finish", false));
        }

        public override void Build()
        {
            // 공통 타이틀 (← 제목) · 몸통 결과 카드 · 아래 [돌아가기]
            var (_, body, footer, _) = Ui.TitledPage(Root, T("ui.contest." + _contestId) + " · " + Ctx.GeneralName(_generalId), () => App.ShowMain("practice"), 120, infoGap: false);
            var card = Ui.Card(body, "Result");
            Ui.Label(card, _outcome == null ? T("ui.practice.cannot") : !_saved ? Ui.Colored(T("ui.practice.notSaved"), Palette.Bad) : ResultText(), Ui.FontBody, TextAnchor.MiddleCenter);
            Ui.Button(footer, T("ui.common.back"), () => App.ShowMain("practice"), 92, Palette.ButtonActive);
        }

        public override bool OnBack() { App.ShowMain("practice"); return true; }

        private string ResultText()
        {
            var sb = new StringBuilder(T("ui.practice.outcome." + _outcome.Outcome));
            if (_outcome.Points > 0) sb.Append("  ").Append(Ui.Colored(T("ui.practice.gotPoints", _outcome.Points), Palette.Good));
            foreach (var r in _outcome.Rewards)
                sb.Append("\n").Append(T("ui.practice.reward", r.Stat != null ? (Ctx.Defs.Stats.TryGetValue(r.Stat, out var sd) ? T(sd.NameKey) : r.Stat) + " +" + r.Add.FloorToLong() : T("trait." + r.Trait)));
            foreach (var f in _outcome.Secrets) sb.Append("\n\n").Append(Ui.Colored(T("ui.practice.secret"), Palette.Good)).Append("\n").Append(SecretText.Found(Ctx, f));
            return sb.ToString();
        }
    }
}
