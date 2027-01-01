using System.Collections.Generic;
using Game.Data.Defs;
using Game.Flow;
using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>숨은 보상 문구 (secrets.md 3장): 이름 "secret.{id}", 특성 이름 "trait.{id}".</summary>
    public static class SecretText
    {
        public static string Name(GameContext ctx, string secretId) => ctx.T("secret." + secretId);

        public static string Reward(GameContext ctx, SecretDef s)
        {
            var parts = new List<string>();
            if (s.RewardSkill != null) parts.Add(ctx.T("ui.result.secretSkill", ctx.Defs.Skills.TryGetValue(s.RewardSkill, out var sd) ? ctx.T(sd.NameKey) : s.RewardSkill));
            if (s.RewardTrait != null) parts.Add(ctx.T("ui.result.secretTrait", ctx.T("trait." + s.RewardTrait)));
            return string.Join(", ", parts);
        }

        /// <summary>결과 화면 한 줄: 「이름」 장수 → 보상 (보관함이면 표시).</summary>
        public static string Found(GameContext ctx, FoundSecret f)
        {
            SecretDef def = null;
            foreach (var s in ctx.Defs.Secrets) if (s.Id == f.SecretId) { def = s; break; }
            string reward = def != null ? Reward(ctx, def) : f.SecretId;
            if (f.StoredAsBook) reward = ctx.T("ui.result.secretStored", reward);
            if (f.Cosmetic != null) reward += (reward.Length > 0 ? ", " : "") + ctx.T("ui.result.cosmetic", ctx.T("cos." + f.Cosmetic)); // 치장 (R-111)
            return ctx.T("ui.result.secretLine", Name(ctx, f.SecretId), ctx.GeneralName(f.GeneralId), reward);
        }
    }

    /// <summary>
    /// 도감 (13 시안, 2027-01-01 사용자가 고른 시안으로 다시 짬): [장수] [수집 보상] [숨은 보상].
    /// 장수: 부대 탭과 같은 머리 줄([등급 ▾] [계열 ▾] [보유 ▾]) + 4열 카드 (못 가진 장수 = 그림자 · "???"), 내리면 이어서 나옴.
    /// 수집 보상 (R-215): 등급마다 다음 단계 하나 · 막대 · [받기]. 숨은 보상 (R-53): 3열 카드, 누르면 그 카드 안에서 힌트 또는 조건 · 받은 장수.
    /// </summary>
    public sealed class CodexScreen : GameScreen
    {
        private static string _tab = "generals";
        /// <summary>캡처 도구: 처음 열 탭 (generals / rewards / secrets).</summary>
        public static string Tab { set => _tab = value; }
        // 고른 거르기 (null = 전체, 앱을 켜 둔 동안 기억)
        private static string _grade, _line, _own;

        private static readonly Color Seal = new Color(0.75f, 0.22f, 0.15f);
        private static readonly Color Dark = new Color(0.2f, 0.19f, 0.18f);
        private static readonly Color Shade = new Color(0.45f, 0.42f, 0.4f);

        public override void Build()
        {
            var (header, body, _) = Ui.PageLayout(Root, 0);
            Ui.NoTitle(header); // 아래 탭 [도감] 안이라 타이틀 없음
            var tabs = Ui.MajorTabs(header, new[] { ("generals", T("ui.codex.tab.generals"), "fig.general"), ("rewards", T("ui.codex.tab.rewards"), "fig.coins"), ("secrets", T("ui.codex.tab.secrets"), "fig.scroll") },
                _tab, id => { _tab = id; Replace(new CodexScreen()); }, band: false);
            if (_tab != "rewards" && CollectionRewards.AnyReady(Ctx.Defs, Ctx.State)) Mark(tabs, 2f / 3f); // 받을 수집 보상
            if (_tab != "secrets" && Ctx.CodexHasNew) Mark(tabs, 1f);
            if (_tab == "rewards") BuildRewards(body);
            else if (_tab == "secrets") BuildSecrets(body);
            else BuildGenerals(body);
        }

        /// <summary>탭 오른쪽 위 빨간 점 (right = 그 탭 오른쪽 끝의 가로 자리 0~1).</summary>
        private static void Mark(RectTransform tabs, float right)
        {
            var dot = Ui.Rect(tabs, "Alert");
            dot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            dot.anchorMin = dot.anchorMax = new Vector2(right, 1f);
            dot.sizeDelta = new Vector2(22, 22);
            dot.anchoredPosition = new Vector2(-24, -24);
            var img = Ui.Background(dot, Palette.Seal);
            img.sprite = UiShapes.Circle; img.raycastTarget = false;
        }

        // ---------------- 장수 ----------------

        private void BuildGenerals(RectTransform body)
        {
            ScrollMemory.Keep(body, "codex." + _grade + "." + _line + "." + _own);
            var all = SecretEngine.GeneralCodex(Ctx.Defs, Ctx.State);
            int owned = 0;
            foreach (var g in all) if (g.Owned) owned++;
            List<GeneralCodexEntry> Pick(string grade, string line, string own) =>
                all.FindAll(g => (grade == null || g.Grade == grade) && (line == null || g.Line == line) && (own == null || g.Owned == (own == "yes")));

            var head = Ui.HeaderRow(body, T("ui.codex.tab.generals"), owned.ToString("N0") + " / " + all.Count.ToString("N0"));
            void Filter(string key, string current, IEnumerable<(string id, string name)> options, System.Func<string, int> count, System.Action<string> pick)
            {
                var items = new List<(string, string)> { ("", T("ui.filter.all") + "  " + Ui.Colored(T("ui.generals.count", count(null).ToString("N0")), Palette.TextDim)) };
                string now = T("ui.filter.all");
                foreach (var (id, name) in options)
                {
                    items.Add((id, name + "  " + Ui.Colored(T("ui.generals.count", count(id).ToString("N0")), Palette.TextDim)));
                    if (id == current) now = name;
                }
                Ui.PickButton(head, Root, T(key, now), items, current ?? "", id => { pick(id == "" ? null : id); Replace(new CodexScreen()); }, 222);
            }
            var grades = new List<(string, string)>();
            var byRank = new List<GachaGradeDef>(Ctx.Defs.Gacha.Grades);
            byRank.Sort((a, b) => b.Rank.CompareTo(a.Rank));
            foreach (var gr in byRank) if (all.Exists(g => g.Grade == gr.Id)) grades.Add((gr.Id, T("grade." + gr.Id))); // 신화(나만)는 도감에 없음
            Filter("ui.generals.grade", _grade, grades, id => Pick(id, _line, _own).Count, id => _grade = id);
            Filter("ui.codex.line", _line, new[] { (GeneralLine.Warrior, T("ui.codex.line.warrior")), (GeneralLine.Strategist, T("ui.codex.line.strategist")) }, id => Pick(_grade, id, _own).Count, id => _line = id);
            Filter("ui.codex.own", _own, new[] { ("yes", T("ui.codex.own.yes")), ("no", T("ui.codex.own.no")) }, id => Pick(_grade, _line, id).Count, id => _own = id);

            var shown = Pick(_grade, _line, _own);
            shown.Sort((a, b) =>
            {
                int ra = Ctx.Defs.Gacha.Grade(a.Grade)?.Rank ?? -1, rb = Ctx.Defs.Gacha.Grade(b.Grade)?.Rank ?? -1;
                if (ra != rb) return rb.CompareTo(ra);
                if (a.Owned != b.Owned) return a.Owned ? -1 : 1;
                return string.CompareOrdinal(a.GeneralId, b.GeneralId);
            });
            if (shown.Count == 0) { Ui.EmptyNote(body, T("ui.filter.none")); return; }
            const int Cols = 4;
            LazyCards.Add(body, (shown.Count + Cols - 1) / Cols, 12f, _ => 236f, (r, host) =>
            {
                for (int i = r * Cols; i < System.Math.Min(shown.Count, (r + 1) * Cols); i++) GeneralCell(Cell(host, i % Cols, Cols), shown[i]);
            });
        }

        /// <summary>줄 안의 칸 하나 (col번째, 가로를 cols로 똑같이 나눔).</summary>
        private static RectTransform Cell(RectTransform row, int col, int cols)
        {
            var c = Ui.Rect(row, "C" + col);
            c.anchorMin = new Vector2((float)col / cols, 0f); c.anchorMax = new Vector2((col + 1f) / cols, 1f);
            c.offsetMin = new Vector2(6f, 0f); c.offsetMax = new Vector2(-6f, 0f);
            return c;
        }

        private void GeneralCell(RectTransform cell, GeneralCodexEntry g)
        {
            var color = GradeLabel.ColorOf(g.Grade);
            var frame = Ui.Background(cell, color); frame.sprite = UiShapes.Rounded(16); frame.type = Image.Type.Sliced;
            var inner = Ui.Fill(Ui.Rect(cell, "Inner"));
            inner.offsetMin = new Vector2(4, 4); inner.offsetMax = new Vector2(-4, -4);
            var ii = Ui.Background(inner, g.Owned ? Palette.Card : Color.Lerp(Palette.Card, Shade, 0.28f)); ii.sprite = UiShapes.Rounded(13); ii.type = Image.Type.Sliced; ii.raycastTarget = false;
            var pic = Ui.Rect(cell, "Pic");
            pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0.5f, 1f);
            pic.sizeDelta = new Vector2(150, 150); pic.anchoredPosition = new Vector2(0, -20);
            string name = g.Owned ? Ctx.GeneralName(g.GeneralId) : "???";
            if (g.Owned) new Portrait(pic, 150, true).Show(g.GeneralId, name, color);
            else
            {
                var pb = Ui.Background(pic, Shade); pb.sprite = UiShapes.Circle; pb.raycastTarget = false;
                Icons.Centered(pic, "ico.user", 96, Dark);
            }
            var nm = Ui.Label(cell, name, 24, TextAnchor.MiddleCenter, g.Owned ? Palette.Text : Palette.TextDim);
            nm.raycastTarget = false; nm.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (g.Owned) nm.fontStyle = FontStyle.Bold;
            nm.rectTransform.anchorMin = Vector2.zero; nm.rectTransform.anchorMax = new Vector2(1f, 0f); nm.rectTransform.pivot = new Vector2(0.5f, 0f);
            nm.rectTransform.sizeDelta = new Vector2(0f, 44f); nm.rectTransform.anchoredPosition = new Vector2(0f, 12f);
            if (!g.Owned) return;
            string gid = g.GeneralId;
            var b = cell.gameObject.AddComponent<Button>();
            b.targetGraphic = frame;
            b.onClick.AddListener(() => App.Show(new GeneralScreen(gid)));
        }

        // ---------------- 수집 보상 (R-215) ----------------

        private void BuildRewards(RectTransform body)
        {
            foreach (var row in CollectionRewards.Progress(Ctx.Defs, Ctx.State))
            {
                var p = row;
                var card = Ui.Card(body, p.Grade, 24, 14);
                var top = Ui.Row(card, "Top", 60, 16);
                var th = top.GetComponent<HorizontalLayoutGroup>();
                th.childForceExpandWidth = th.childForceExpandHeight = false; th.childAlignment = TextAnchor.MiddleLeft;
                var tag = Ui.Rect(top, "Grade");
                Ui.Size(tag, 44, 100).flexibleWidth = 0;
                var tb = Ui.Background(tag, GradeLabel.ColorOf(p.Grade)); tb.sprite = UiShapes.Rounded(11); tb.type = Image.Type.Sliced;
                var tt = Ui.Label(tag, T("grade." + p.Grade), 24, TextAnchor.MiddleCenter, Ui.OnAccent);
                tt.fontStyle = FontStyle.Bold; Ui.Fill(tt.rectTransform);
                var goal = Ui.Label(top, p.Next == null ? T("ui.codex.rewardDone") : T("ui.codex.rewardGoal", p.Next.Count.ToString("N0")), 30, TextAnchor.MiddleLeft);
                goal.fontStyle = FontStyle.Bold;
                Ui.Size(goal, 60, -1, -1, 1);
                if (p.Next != null) Ui.Size(Icons.Value(Ctx, top, p.Next.Resource, p.Next.Amount.ToString("N0"), 44, 30), 60).flexibleWidth = 0;

                int target = p.Next?.Count ?? p.Owned;
                var low = Ui.Row(card, "Low", 76, 20);
                var lh = low.GetComponent<HorizontalLayoutGroup>();
                lh.childForceExpandWidth = false; lh.childAlignment = TextAnchor.MiddleLeft;
                var hold = Ui.Rect(low, "Bar");
                Ui.Size(hold, 76, -1, -1, 1);
                var track = Ui.Rect(hold, "Track");
                track.anchorMin = new Vector2(0f, 0.5f); track.anchorMax = new Vector2(1f, 0.5f); track.sizeDelta = new Vector2(0f, 18f);
                var ti = Ui.Background(track, Palette.Track); ti.sprite = UiShapes.Rounded(9); ti.type = Image.Type.Sliced;
                var fill = Ui.Rect(track, "Fill");
                fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(target <= 0 ? 0f : Mathf.Clamp01((float)p.Owned / target), 1f); fill.offsetMin = fill.offsetMax = Vector2.zero;
                var fi = Ui.Background(fill, Palette.Good); fi.sprite = UiShapes.Rounded(9); fi.type = Image.Type.Sliced;
                var n = Ui.Label(low, p.Next == null ? p.Owned.ToString("N0") : System.Math.Min(p.Owned, target).ToString("N0") + " / " + target.ToString("N0"), 26, TextAnchor.MiddleRight, Palette.TextDim);
                Ui.Size(n, 76, 130).flexibleWidth = 0;
                if (p.Next == null) continue;
                var get = p.CanClaim ? Ui.PrimaryButton(low, T("ui.hire.claim"), () => Claim(p), 76, 28) : Ui.SecondaryButton(low, T("ui.codex.collecting"), () => { }, 76, 25);
                Ui.Size(get, 76, 190).flexibleWidth = 0;
                if (!p.CanClaim) Ui.SetEnabled(get, false);
            }
        }

        private void Claim(CollectionProgress p)
        {
            if (!Ctx.Do(PlayerActionRunner.ClaimCollection(p.Grade))) { Toast.Show(T("ui.hire.failed"), bad: true); return; }
            Toast.Show(T("ui.territory.got", MailScreen.Amounts(Ctx, new SortedDictionary<string, long> { [p.Next.Resource] = p.Next.Amount })));
            Replace(new CodexScreen());
        }

        // ---------------- 숨은 보상 (R-53) ----------------

        private void BuildSecrets(RectTransform body)
        {
            var codex = SecretEngine.Codex(Ctx.Defs, Ctx.State);
            int found = 0;
            foreach (var e in codex) if (e.Found) found++;
            Ui.HeaderRow(body, T("ui.codex.tab.secrets"), found + " / " + codex.Count);
            const int Cols = 3;
            RectTransform row = null;
            for (int i = 0; i < codex.Count; i++)
            {
                if (i % Cols == 0) { row = Ui.Rect(body, "Row" + i); Ui.Size(row, 320); }
                SecretCell(Cell(row, i % Cols, Cols), codex[i], Ctx.Defs.Secrets[i]);
            }
        }

        /// <summary>숨은 보상 카드: 앞 = 도장 · 이름 · 꼬리표 (못 찾음 = "?"), 누르면 그 자리에서 뒤집혀 조건 · 받은 장수 (못 찾음 = 힌트), 다시 누르면 앞.</summary>
        private void SecretCell(RectTransform cell, CodexEntry e, SecretDef def)
        {
            var bg = Ui.Background(cell, e.Found ? Palette.Card : Dark); bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
            bool back = false;
            RectTransform face = null;
            string name = def.RewardTrait != null ? T("trait." + def.RewardTrait)
                : def.RewardSkill != null ? (Ctx.Defs.Skills.TryGetValue(def.RewardSkill, out var sd) ? T(sd.NameKey) : def.RewardSkill)
                : def.RewardCosmetic != null ? T("cos." + def.RewardCosmetic) : SecretText.Name(Ctx, def.Id);
            string kind = T(def.RewardTrait != null ? "ui.codex.trait" : def.RewardSkill != null ? "ui.codex.skill" : "ui.codex.cosmetic");
            var light = new Color(0.9f, 0.86f, 0.78f);
            Text Line(string text, int size, Color color, bool bold = false)
            {
                var t = Ui.Label(face, text, size, TextAnchor.MiddleCenter, color);
                t.raycastTarget = false;
                if (bold) t.fontStyle = FontStyle.Bold;
                return t;
            }
            void Draw()
            {
                if (face != null) { face.gameObject.SetActive(false); Object.Destroy(face.gameObject); }
                face = Ui.Fill(Ui.Rect(cell, "Face"));
                Ui.Column(face, 12, 20).childAlignment = TextAnchor.MiddleCenter;
                if (back)
                {
                    Line(e.Found ? name : T("ui.codex.hint"), 27, e.Found ? Palette.Text : new Color(0.95f, 0.8f, 0.45f), true);
                    Line(e.Found ? T("secret.condition." + def.Id) : e.HintKey != null ? T(e.HintKey) : "?", 23, e.Found ? Palette.TextDim : light);
                    if (e.Found && e.Find?.GeneralId != null) Line(T("ui.codex.receiver") + "\n" + Ui.Colored(Ctx.GeneralName(e.Find.GeneralId), Palette.Text), 23, Palette.TextDim);
                    return;
                }
                var hold = Ui.Rect(face, "Hold");
                Ui.Size(hold, 130);
                var stamp = Ui.Rect(hold, "Stamp");
                stamp.anchorMin = stamp.anchorMax = new Vector2(0.5f, 0.5f); stamp.sizeDelta = new Vector2(130, 130);
                var si = Ui.Background(stamp, e.Found ? Seal : Shade); si.sprite = UiShapes.Circle; si.raycastTarget = false;
                if (e.Found) Icons.Centered(stamp, def.RewardSkill != null ? "ico.skill" : "ico.user", 72, Color.white); // 스킬 = 별, 특성 = 사람
                else
                {
                    var q = Ui.Label(stamp, "?", 68, TextAnchor.MiddleCenter, light);
                    q.raycastTarget = false; Ui.Fill(q.rectTransform);
                }
                Line(e.Found ? name : T("ui.codex.notFound"), e.Found ? 29 : 24, e.Found ? Palette.Text : light, e.Found);
                if (e.Found) Line(kind, 22, Palette.Ally, true);
                if (e.Found && Ctx.CodexIsNew(def.Id)) NewMark(face); // 새로 찾은 것: 눌러 볼 때까지
            }
            Draw();
            var b = cell.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); if (e.Found) Ctx.SeeCodex(def.Id); back = !back; Draw(); });
        }

        /// <summary>카드 오른쪽 위 [NEW] (레이아웃 밖).</summary>
        private void NewMark(RectTransform tile)
        {
            var tag = Ui.Rect(tile, "New");
            tag.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            tag.anchorMin = tag.anchorMax = tag.pivot = new Vector2(1f, 1f);
            tag.anchoredPosition = new Vector2(-8f, -8f);
            tag.sizeDelta = new Vector2(80f, 36f);
            Ui.Round(Ui.Background(tag, Palette.Seal));
            var t = Ui.Label(tag, T("ui.codex.new"), 20, TextAnchor.MiddleCenter, Color.white);
            t.fontStyle = FontStyle.Bold;
            Ui.Fill(t.rectTransform);
        }
    }
}
