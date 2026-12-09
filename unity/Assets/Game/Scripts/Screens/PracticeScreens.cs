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
    /// 장수 키우기(대결) 탭 (general-growth.md 2.4, R-59, 2026-12-03 사용자 "디자인 엉망" → 새로 꾸밈):
    /// 위 = 장수 고르기 가로 줄 (초상 · 이름 · Lv, 나 먼저, 고른 장수 초록 테),
    /// 가운데 = 고른 장수 카드 (큰 초상 · 무력 · 지력 아이콘 · 일기토 / 논쟁 전적 칩 · 다음 성장 보상 막대),
    /// 아래 = 대결마다 상대 카드 셋 (이름 · 난이도 띠 · 능력치 아이콘 + 값 · 내 값과 견준 색 — 이길 만함 초록 · 비슷 금 · 버거움 빨강), 누르면 대결.
    /// </summary>
    public sealed class PracticeTabView : ITabView
    {
        private static string _selected;
        private static readonly Color[] TierColors = { new Color(0.24f, 0.48f, 0.25f), new Color(0.75f, 0.55f, 0.18f), new Color(0.62f, 0.20f, 0.17f) };

        public void Build(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            var svc = new PracticeService(ctx.Defs);
            var list = Ui.ScrollList(root, "Practice", 14, 16);
            Ui.Fill((RectTransform)list.parent.parent);
            var rules = ctx.Defs.Practice; // 연습 규칙 파일이 없으면 null → 준비 중 안내 (검토 7-43)
            int limit = rules == null ? 0 : rules.DailyLimit;
            long now = ctx.Clock.UtcNow.ToUnixTimeSeconds();
            var head = Ui.HeaderRow(list, ctx.T("ui.practice.title"), limit > 0 ? ctx.T("ui.practice.today", PracticeService.TodayCount(ctx.Defs, ctx.State, now), limit) : ctx.T("ui.practice.noLimit"));
            if (rules == null || !rules.Enabled) { Ui.Label(list, ctx.T("ui.tab.comingSoon"), Ui.FontSmall); return; }

            // 1) 장수 고르기 (가로 줄)
            var mine = GeneralRoster.MineFirst(ctx.State.Generals);
            if (_selected == null || ctx.State.FindGeneral(_selected) == null) _selected = mine.Count > 0 ? mine[0].GeneralId : null;
            var strip = Ui.HScrollRow(list, "Pick", 200, 12, 4);
            foreach (var gs in mine)
            {
                string id = gs.GeneralId;
                bool on = id == _selected;
                var cell = Ui.Rect(strip, "G_" + id);
                Ui.Size(cell, 196, 150).flexibleWidth = 0;
                var bg = Ui.Background(cell, on ? Palette.CellOn : Palette.Card);
                bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
                if (on) { var o = cell.gameObject.AddComponent<Outline>(); o.effectColor = Palette.Good; o.effectDistance = new Vector2(3f, -3f); }
                var pic = Ui.Rect(cell, "Pic");
                pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0.5f, 1f);
                pic.sizeDelta = new Vector2(104, 104); pic.anchoredPosition = new Vector2(0f, -10f);
                new Portrait(pic, 104, true).Show(id, ctx.GeneralName(id), Palette.Ally);
                var nm = Ui.Label(cell, ctx.GeneralName(id) + "  " + Ui.Colored("Lv." + gs.Level, Palette.TextDim), 20, TextAnchor.MiddleCenter);
                nm.fontStyle = FontStyle.Bold; nm.raycastTarget = false; nm.horizontalOverflow = HorizontalWrapMode.Overflow;
                nm.rectTransform.anchorMin = new Vector2(0f, 0f); nm.rectTransform.anchorMax = new Vector2(1f, 0f); nm.rectTransform.pivot = new Vector2(0.5f, 0f);
                nm.rectTransform.sizeDelta = new Vector2(0f, 30f); nm.rectTransform.anchoredPosition = new Vector2(0f, 46f);
                bool ready = GeneralStatus.CanDeploy(gs.Status);
                var st = Ui.Label(cell, ctx.T("ui.generals." + gs.Status), 18, TextAnchor.MiddleCenter, ready ? Palette.Good : Palette.Bad);
                st.raycastTarget = false;
                st.rectTransform.anchorMin = new Vector2(0f, 0f); st.rectTransform.anchorMax = new Vector2(1f, 0f); st.rectTransform.pivot = new Vector2(0.5f, 0f);
                st.rectTransform.sizeDelta = new Vector2(0f, 26f); st.rectTransform.anchoredPosition = new Vector2(0f, 14f);
                var b = cell.gameObject.AddComponent<Button>();
                b.targetGraphic = bg;
                b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); _selected = id; app.ShowMain("practice"); });
            }
            Ui.MoreHint((RectTransform)strip.parent.parent, 200, Palette.Background);
            var g = _selected == null ? null : ctx.State.FindGeneral(_selected);
            if (g == null) return;

            // 2) 고른 장수: 큰 초상 · 능력치 · 전적 칩 · 다음 보상 막대
            var card = Ui.Card(list, "Records", 18, 10);
            var top = Ui.Rect(card, "Top");
            Ui.Size(top, 150);
            var big = Ui.Rect(top, "Pic");
            big.anchorMin = big.anchorMax = big.pivot = new Vector2(0f, 0.5f);
            big.sizeDelta = new Vector2(140, 140); big.anchoredPosition = new Vector2(4f, 0f);
            new Portrait(big, 140, true).Show(g.GeneralId, ctx.GeneralName(g.GeneralId), Palette.Ally);
            var info = Ui.Rect(top, "Info");
            info.anchorMin = Vector2.zero; info.anchorMax = Vector2.one;
            info.offsetMin = new Vector2(164f, 0f); info.offsetMax = Vector2.zero;
            Ui.Column(info, 6, 0).childAlignment = TextAnchor.MiddleLeft;
            var title = Ui.Label(info, ctx.GeneralName(g.GeneralId) + "  " + Ui.Colored("Lv." + g.Level, Palette.TextDim), 32, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            Ui.Size(title, 44);
            var statRow = Ui.Row(info, "Stats", 40, 24);
            statRow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            statRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            foreach (var sid in new[] { "might", "intellect" })
                Icons.Value(ctx, statRow, sid, CorpsValidator.EffectiveStat(ctx.Defs, g, sid).FloorToLong().ToString(), 36, 26);
            var chips = Ui.Row(info, "Records", 44, 10);
            chips.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            chips.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            foreach (var cid in new[] { "duel", "debate" })
            {
                if (!ctx.Defs.Contests.ContainsKey(cid)) continue;
                var r = PracticeService.RecordOf(g, cid);
                var chip = Ui.Tag(chips, ctx.T("ui.practice.recordChip", ctx.T("ui.contest." + cid), r.wins, r.losses, r.streak), cid == "duel" ? new Color(0.55f, 0.20f, 0.16f) : new Color(0.20f, 0.32f, 0.52f), 20, 40);
                Ui.Size(chip, 40, -1).flexibleWidth = 0;
            }
            foreach (var p in svc.Progress(g))
            {
                string reward = p.rule.RewardStat != null
                    ? (ctx.Defs.Stats.TryGetValue(p.rule.RewardStat, out var sd) ? ctx.T(sd.NameKey) : p.rule.RewardStat) + " +" + p.rule.RewardAdd.FloorToLong()
                    : ctx.T("trait." + p.rule.RewardTrait);
                Ui.GaugeRow(card, ctx.T("ui.practice.counter." + p.rule.Counter), p.target <= 0 ? 0f : Mathf.Clamp01((float)p.value / p.target), Palette.Good,
                    p.value + " / " + p.target, ctx.T("ui.practice.rewardNext", reward), 0f, 360f);
            }

            // 3) 대결마다 상대 카드 셋
            foreach (var cid in new[] { "duel", "debate" })
            {
                if (!ctx.Defs.Contests.TryGetValue(cid, out var def)) continue;
                long me = CorpsValidator.EffectiveStat(ctx.Defs, g, def.Stat).FloorToLong();
                var sec = Ui.Card(list, "Fight" + cid, 18, 10);
                var hr = Ui.Row(sec, "Head", 52, 12);
                hr.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                hr.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                var ht = Ui.Label(hr, ctx.T("ui.practice.fightTitle", ctx.T("ui.contest." + cid)), 30, TextAnchor.MiddleLeft);
                ht.fontStyle = FontStyle.Bold; ht.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(ht, 52, -1, -1, 1);
                var myLabel = Ui.Label(hr, ctx.T("ui.practice.mine"), 22, TextAnchor.MiddleRight, Palette.TextDim);
                myLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(myLabel, 52, myLabel.preferredWidth + 4).flexibleWidth = 0;
                Icons.Value(ctx, hr, def.Stat, me.ToString(), 36, 26);
                var row = Ui.Row(sec, "Opponents", 230, 12);
                int tier = 0;
                foreach (var o in ctx.Defs.Practice.Opponents)
                {
                    string oid = o.Id, c = cid;
                    string check = svc.Check(ctx.State, g.GeneralId, cid, oid, now);
                    long them = o.Stat.FloorToLong();
                    Color tc = TierColors[System.Math.Min(tier++, TierColors.Length - 1)];
                    var oc = Ui.Rect(row, "O_" + oid);
                    Ui.Size(oc, 230, -1, -1, 1);
                    var ob = Ui.Background(oc, Color.Lerp(Palette.Card, tc, 0.10f));
                    ob.sprite = UiShapes.Rounded(16); ob.type = Image.Type.Sliced;
                    var band = Ui.Rect(oc, "Band");
                    band.anchorMin = new Vector2(0f, 1f); band.anchorMax = Vector2.one; band.pivot = new Vector2(0.5f, 1f);
                    band.sizeDelta = new Vector2(0f, 10f);
                    Ui.Background(band, tc).raycastTarget = false;
                    var col = Ui.Rect(oc, "Col");
                    Ui.Fill(col);
                    col.offsetMin = new Vector2(10f, 12f); col.offsetMax = new Vector2(-10f, -20f);
                    Ui.Column(col, 6, 0).childAlignment = TextAnchor.MiddleCenter;
                    var on = Ui.Label(col, ctx.T(o.NameKey), 24, TextAnchor.MiddleCenter);
                    on.fontStyle = FontStyle.Bold;
                    Ui.Size(on, 66);
                    var vr = Ui.Row(col, "Stat", 44, 6);
                    vr.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                    vr.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
                    Icons.Value(ctx, vr, def.Stat, them.ToString(), 36, 28);
                    // 내 값과 견줌: 이길 만함 · 비슷 · 버거움
                    string verdict = me >= them + 5 ? "easy" : me >= them - 5 ? "even" : "hard";
                    Color vc = verdict == "easy" ? Palette.Good : verdict == "even" ? new Color(0.75f, 0.55f, 0.18f) : Palette.Bad;
                    Ui.Size(Ui.Label(col, ctx.T("ui.practice.verdict." + verdict), 20, TextAnchor.MiddleCenter, vc), 30);
                    var go = Ui.PrimaryButton(col, ctx.T("ui.practice.go"), () => PracticeScreen.Start(app, g.GeneralId, c, oid), 56, 24);
                    Ui.SetPrimaryEnabled(go, check == PracticeService.Ok);
                }
            }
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
            sb.Append("  ").Append(T("ui.practice.exp", _outcome.Exp));
            if (_outcome.Level != null && _outcome.Level.LevelsGained > 0) sb.Append("\n").Append(T("ui.practice.levelUp", _outcome.Level.Level));
            foreach (var r in _outcome.Rewards)
                sb.Append("\n").Append(T("ui.practice.reward", r.Stat != null ? (Ctx.Defs.Stats.TryGetValue(r.Stat, out var sd) ? T(sd.NameKey) : r.Stat) + " +" + r.Add.FloorToLong() : T("trait." + r.Trait)));
            return sb.ToString();
        }
    }
}
