using System.Collections.Generic;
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
    /// 마스터 탭 (R-86, 개발 줄 · 내 정보의 [마스터 도구 열기]): 위 검정 상태 카드 → 스위치 (위치 무시, R-180) → 자원 더하기 · 빼기 → 계급 → 장수 (번호로 · 골라서 · 모두) → 가짜 계정 (R-181).
    /// 행동은 보통 행동처럼 기기에 적용하고 서버로 보낸다. 서버는 마스터 계정(Game:Masters · 관리자 등급)의 것만 받는다 (아니면 서버 세이브로 되돌아감).
    /// 2026-12-13 사용자 "이 페이지도 너무 구려, 꾸며주고": 카드로 묶고 자원 빼기 · 가짜 계정 지우기 · 장수 골라 받기를 넣음.
    /// </summary>
    public sealed class MasterTabView : ITabView
    {
        private static readonly (string id, long step)[] Grants = { (ResourceIds.Supply, 100_000L), (ResourceIds.Gold, 100_000L), (ResourceIds.Gem, 10_000L) };

        public void Build(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            var list = Ui.ScrollList(root, "List", 18, 24);
            Ui.Fill((RectTransform)list.parent.parent);
            ScrollMemory.Keep(list, "master");

            void Run(PlayerAction action)
            {
                if (ctx.Do(action)) app.ShowMain("master"); // 위 자원 막대도 새로
                else Toast.Show(ctx.T("ui.master.nothing"), bad: true);
            }

            StatusCard(app, list);

            // 스위치: 위치 무시 (R-180) — 기본 켬, 끄면 일반 계정처럼 내 위치 범위 안에만
            var sw = Section(list, "Switch", ctx.T("ui.master.sec.switch"));
            var row = Ui.Row(sw, "IgnoreRange", 92, 16);
            var rh = row.GetComponent<HorizontalLayoutGroup>();
            rh.childForceExpandWidth = false; rh.childForceExpandHeight = false; rh.childAlignment = TextAnchor.MiddleLeft;
            var col = Ui.Rect(row, "Name");
            Ui.Size(col, flexibleWidth: 1);
            Ui.Column(col, 2, 0).childAlignment = TextAnchor.MiddleLeft;
            Ui.Label(col, ctx.T("ui.master.ignoreRange"), 28).fontStyle = FontStyle.Bold;
            Ui.Label(col, ctx.T(ctx.MasterIgnoreRange ? "ui.master.ignoreRange.on" : "ui.master.ignoreRange.off"), 21, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.Switch(row, ctx.MasterIgnoreRange, () => { ctx.SetMasterIgnoreRange(!ctx.MasterIgnoreRange); app.ShowMain("master"); });

            // 자원: 칸마다 아이콘 · 가진 양 · 이름 · [−] 한 번 양 [+] (빼기는 0에서 멈춤)
            var res = Section(list, "Resources", ctx.T("ui.master.sec.resource"));
            var tiles = Ui.Row(res, "Tiles", 268, 12);
            foreach (var (id, step) in Grants)
            {
                string rid = id; long n = step;
                long have = ctx.State.Wallet.TryGetValue(rid, out var w) ? w : 0;
                var tile = Well(tiles, "Res_" + rid, 14, 6);
                Ui.Size(tile, 268, flexibleWidth: 1);
                var ic = Ui.Row(tile, "Icon", 60, 0);
                ic.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                ic.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
                Icons.Make(ctx, ic, rid, 56);
                var amount = Ui.Label(tile, Ui.Compact(have), 32, TextAnchor.MiddleCenter);
                amount.fontStyle = FontStyle.Bold;
                Ui.Size(amount, 44);
                Ui.Size(Ui.Label(tile, ctx.T("resource." + rid), 20, TextAnchor.MiddleCenter, Palette.TextDim), 28);
                var pm = Ui.Row(tile, "PlusMinus", 72, 6);
                pm.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                var minus = Ui.SecondaryButton(pm, "−", () => Run(PlayerActionRunner.DevGrant(rid, -n)), 72, 34);
                Ui.Size(minus, 72, 84).flexibleWidth = 0;
                Ui.SetEnabled(minus, have > 0);
                Ui.Size(Ui.Label(pm, Ui.Compact(n, 1000), 22, TextAnchor.MiddleCenter, Palette.TextDim), 72, -1, -1, 1);
                var plus = Ui.PrimaryButton(pm, "+", () => Run(PlayerActionRunner.DevGrant(rid, n)), 72, 34);
                Ui.Size(plus, 72, 84).flexibleWidth = 0;
            }

            // 계급 (army-v2.md 2장): 경험치 전까지 여기서 올리고 내려 편성을 시험한다
            var rank = ctx.Defs.Campaign.RankFor(ctx.State.LordLevel);
            var rk = Section(list, "Rank", ctx.T("ui.master.sec.rank"));
            Ui.Size(Ui.Label(rk, ctx.T("ui.master.lordLevel", ctx.T("rank." + rank.Id), ctx.State.LordLevel, rank.Armies, rank.Corps), 24), 40);
            var lv = Ui.Row(rk, "LordLevel", 84, 8);
            Ui.SecondaryButton(lv, ctx.T("ui.master.lordDown"), () => Run(PlayerActionRunner.DevLordLevel(-1)), 84, 24);
            Ui.SecondaryButton(lv, ctx.T("ui.master.lordUp"), () => Run(PlayerActionRunner.DevLordLevel(1)), 84, 24);
            Ui.PrimaryButton(lv, ctx.T("ui.master.lordNext"), () =>
            {
                var next = ctx.Defs.Campaign.NextRank(ctx.State.LordLevel);
                Run(PlayerActionRunner.DevLordLevel(next == null ? 0 : next.MinLevel - ctx.State.LordLevel));
            }, 84, 24);

            GeneralCard(app, list);
            AltCard(app, root, list);
        }

        /// <summary>제목이 있는 카드 (굵은 제목 + 내용).</summary>
        private static RectTransform Section(RectTransform list, string name, string title, string right = null)
        {
            var card = Ui.Card(list, name, 22, 10);
            var head = Ui.Row(card, "Head", 40, 8);
            var t = Ui.Label(head, title, 28, TextAnchor.MiddleLeft);
            t.fontStyle = FontStyle.Bold;
            Ui.Size(t, flexibleWidth: 1);
            if (right != null) Ui.Size(Ui.Label(head, right, 22, TextAnchor.MiddleRight, Palette.TextDim), width: 260).flexibleWidth = 0;
            return card;
        }

        /// <summary>카드 안의 옅은 칸 (둥근 한지 바탕 + 세로 묶음).</summary>
        internal static RectTransform Well(Transform parent, string name, int padding, int spacing)
        {
            var rt = Ui.Rect(parent, name);
            var bg = Ui.Background(rt, Palette.PictureBack);
            bg.sprite = UiShapes.Rounded(14);
            bg.type = Image.Type.Sliced;
            Ui.Column(rt, spacing, padding).childAlignment = TextAnchor.MiddleCenter;
            return rt;
        }

        /// <summary>버튼 가운데에 그림 아이콘 (글자 대신).</summary>
        internal static void IconOn(Button b, string icon, Color color, float size)
        {
            var pic = Ui.Rect(b.transform, "Icon");
            pic.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0.5f, 0.5f);
            pic.sizeDelta = new Vector2(size, size);
            pic.anchoredPosition = Vector2.zero;
            var img = Ui.Background(pic, color);
            img.sprite = SegmentArt.Icon(icon);
            img.preserveAspect = true;
            img.raycastTarget = false;
        }

        /// <summary>
        /// 위 상태 카드 (검정): "마스터" + 꼬리표 (서버 마스터 = 초록 · 아님 = 빨강 · 서버 없음 = 회색) · 한 줄 안내 · 계정 번호 [복사].
        /// </summary>
        private static void StatusCard(GameApp app, RectTransform list)
        {
            var ctx = app.Context;
            var card = Ui.Card(list, "Status", 26, 10);
            card.GetComponent<Image>().color = Palette.ButtonActive;
            var dim = new Color(Ui.OnAccent.r, Ui.OnAccent.g, Ui.OnAccent.b, 0.62f);
            var gray = new Color(0.42f, 0.4f, 0.38f);
            var head = Ui.Row(card, "Head", 64, 14);
            var hh = head.GetComponent<HorizontalLayoutGroup>();
            hh.childForceExpandWidth = false; hh.childForceExpandHeight = false; hh.childAlignment = TextAnchor.MiddleLeft;
            var crown = Ui.Rect(head, "Crown");
            Ui.Size(crown, 52, 52).flexibleWidth = 0;
            var ci = Ui.Background(crown, Ui.OnAccent);
            ci.sprite = SegmentArt.Icon("ico.crown");
            ci.preserveAspect = true;
            ci.raycastTarget = false;
            var title = Ui.Label(head, ctx.T("ui.master.title"), 40, TextAnchor.MiddleLeft, Ui.OnAccent);
            title.fontStyle = FontStyle.Bold;
            Ui.Size(title, 64, -1, -1, 1);
            var badge = Ui.Rect(head, "Badge");
            Ui.Size(badge, 48, 250).flexibleWidth = 0;
            var bh = badge.gameObject.AddComponent<HorizontalLayoutGroup>();
            bh.childControlWidth = bh.childControlHeight = true;
            bh.childAlignment = TextAnchor.MiddleRight; bh.childForceExpandWidth = false; bh.childForceExpandHeight = false;
            var note = Ui.Label(card, ctx.OnlineEnabled ? ctx.T("ui.master.checking") : ctx.T("ui.master.offline"), 22, TextAnchor.MiddleLeft, dim);

            void Badge(string key, Color color)
            {
                Ui.Clear(badge);
                Ui.Tag(badge, ctx.T(key), color, 22, 46);
            }
            if (!ctx.OnlineEnabled) Badge("ui.master.badge.offline", gray);
            else
            {
                Badge("ui.master.badge.checking", gray);
                ctx.LoadProfile(p =>
                {
                    if (note == null || badge == null) return; // 탭이 이미 닫혔으면
                    bool master = p != null && p.IsMaster;
                    Badge(master ? "ui.master.badge.master" : "ui.master.badge.notMaster", master ? Palette.Good : Palette.Seal);
                    note.text = ctx.T(p == null ? "ui.hire.failed" : master ? "ui.master.isMaster" : "ui.master.notMaster");
                });
            }
            if (ctx.AccountId == null) return;
            var id = Ui.Row(card, "Id", 60, 10);
            var ih = id.GetComponent<HorizontalLayoutGroup>();
            ih.childForceExpandWidth = false; ih.childForceExpandHeight = false; ih.childAlignment = TextAnchor.MiddleLeft;
            Ui.Size(Ui.Label(id, ctx.AccountId, 22, TextAnchor.MiddleLeft, dim), 60, -1, -1, 1);
            Ui.Size(Ui.SecondaryButton(id, ctx.T("ui.settings.copy"), () => { GUIUtility.systemCopyBuffer = ctx.AccountId; Toast.Show(ctx.T("ui.settings.copied")); }, 56, 22), 56, 140).flexibleWidth = 0;
        }

        /// <summary>
        /// 장수 받기 (R-86 dev.giveGeneral): 번호로 (12 · 12, 40, 300 · 100-120) · 골라서 (<see cref="GeneralPickScreen"/>) · 모두.
        /// </summary>
        private static void GeneralCard(GameApp app, RectTransform list)
        {
            var ctx = app.Context;
            var numbers = GeneralNumbers.Of(ctx);
            int owned = 0;
            foreach (var kv in numbers) if (ctx.State.FindGeneral(kv.Value) != null) owned++;
            var card = Section(list, "Generals", ctx.T("ui.master.sec.general"), ctx.T("ui.master.gen.owned", owned.ToString("N0"), numbers.Count.ToString("N0")));
            var row = Ui.Row(card, "ByNumber", 84, 10);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var input = Ui.TextInput(row, ctx.T("ui.master.gen.placeholder"), 60, 84, 26);
            input.GetComponent<Image>().color = Palette.PictureBack;
            Ui.Size(input, 84, -1, -1, 1);
            var take = Ui.PrimaryButton(row, ctx.T("ui.master.gen.take"), () =>
            {
                var ids = new List<string>();
                foreach (int n in GeneralNumbers.Parse(input.text)) if (numbers.TryGetValue(n, out var gid) && !ids.Contains(gid)) ids.Add(gid);
                if (ids.Count == 0) { Toast.Show(ctx.T("ui.master.gen.badInput"), bad: true); return; }
                Give(app, ids, () => app.ShowMain("master"));
            }, 84, 26);
            Ui.Size(take, 84, 180).flexibleWidth = 0;
            Ui.Label(card, ctx.T("ui.master.gen.hint"), 20, TextAnchor.MiddleLeft, Palette.TextDim);
            var more = Ui.Row(card, "More", 88, 10);
            Ui.PrimaryButton(more, ctx.T("ui.master.gen.pick"), () => app.Show(new GeneralPickScreen()), 88, 26);
            Ui.SecondaryButton(more, ctx.T("ui.master.allGenerals"), () =>
            {
                int before = ctx.State.Generals.Count;
                if (!ctx.Do(PlayerActionRunner.DevGiveGeneral("*"))) { Toast.Show(ctx.T("ui.master.nothing"), bad: true); return; }
                Toast.Show(ctx.T("ui.master.gen.got", ctx.State.Generals.Count - before));
                app.ShowMain("master");
            }, 88, 26);
        }

        /// <summary>고른 장수들을 받는다: 새로 합류한 수를 알리고 after. 모두 이미 있으면 안내만.</summary>
        internal static void Give(GameApp app, List<string> ids, System.Action after)
        {
            var ctx = app.Context;
            int before = ctx.State.Generals.Count;
            if (!ctx.Do(PlayerActionRunner.DevGiveGenerals(ids))) { Toast.Show(ctx.T("ui.master.gen.none"), bad: true); return; }
            Toast.Show(ctx.T("ui.master.gen.got", ctx.State.Generals.Count - before));
            after?.Invoke();
        }

        /// <summary>
        /// 가짜 계정 (R-181, 2026-12-03 사용자 "마스터 계정 하나로 공격하면 티 나니 다른 계정인 척"): 마스터가 만든 계정 목록 · [플레이] · 지우기 · 닉네임 + [만들기].
        /// 가짜 계정으로 플레이 중이면 [마스터로 돌아가기]만. 실제 유저 계정으로는 바꾸거나 지울 수 없다 (서버가 막음).
        /// </summary>
        private static void AltCard(GameApp app, RectTransform root, RectTransform list)
        {
            var ctx = app.Context;
            var card = Ui.Card(list, "Alts", 22, 10);
            var head = Ui.Row(card, "Head", 40, 8);
            var title = Ui.Label(head, ctx.T("ui.alt.title"), 28, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            Ui.Size(title, flexibleWidth: 1);
            var count = Ui.Label(head, "", 22, TextAnchor.MiddleRight, Palette.TextDim);
            Ui.Size(count, width: 200).flexibleWidth = 0;
            if (ctx.PlayingAlt)
            {
                Ui.Label(card, ctx.T("ui.alt.playing", ctx.Nickname ?? ctx.AccountId ?? "-"), Ui.FontSmall, TextAnchor.MiddleLeft, Palette.Bad);
                Ui.PrimaryButton(card, ctx.T("ui.alt.return"), () => MainScreen.ReturnToMaster(app, root), 84, 28);
                return;
            }
            if (!ctx.CanUseAlts) { Ui.Label(card, ctx.T("ui.alt.needMaster"), Ui.FontSmall, TextAnchor.MiddleLeft, Palette.TextDim); return; }
            Ui.Label(card, ctx.T("ui.alt.note"), 21, TextAnchor.MiddleLeft, Palette.TextDim);
            var rows = Ui.Rect(card, "Rows");
            Ui.Column(rows, 8, 0);
            var loading = Ui.Label(rows, ctx.T("ui.hire.loading"), 22, TextAnchor.MiddleLeft, Palette.TextDim);
            ctx.LoadAlts(res =>
            {
                if (rows == null) return;
                Object.Destroy(loading.gameObject);
                if (res == null) { Ui.Label(rows, ctx.T("ui.hire.failed"), 22, TextAnchor.MiddleLeft, Palette.Bad); return; }
                if (count != null) count.text = res.Alts.Count + " / " + AltAccounts.MaxPerMaster;
                if (res.Alts.Count == 0) Ui.Label(rows, ctx.T("ui.alt.none"), 22, TextAnchor.MiddleLeft, Palette.TextDim);
                foreach (var a in res.Alts) AltRow(app, root, rows, a.AccountId, a.Nickname ?? a.AccountId);
            });
            var make = Ui.Row(card, "Make", 80, 10);
            make.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var input = Ui.TextInput(make, ctx.T("ui.alt.namePlaceholder"), 10, 80, 26);
            input.GetComponent<Image>().color = Palette.PictureBack;
            Ui.Size(input, 80, -1, -1, 1);
            var mk = Ui.SecondaryButton(make, ctx.T("ui.alt.create"), () =>
            {
                string n = input.text?.Trim();
                if (string.IsNullOrEmpty(n)) return;
                var end = Loading.Begin();
                ctx.CreateAlt(n, r =>
                {
                    end();
                    if (r == null || !r.Ok) { Toast.Error(ctx, ctx.T("ui.alt.err." + (r?.Reason ?? "failed"))); return; }
                    Toast.Show(ctx.T("ui.alt.created", r.Alt.Nickname));
                    app.ShowMain("master");
                });
            }, 80, 24);
            Ui.Size(mk, 80, 180).flexibleWidth = 0;
        }

        /// <summary>가짜 계정 한 줄: 이름 · 계정 번호 · [플레이] · 지우기 (붉은 휴지통, 확인 뒤 바로 — 2026-12-13 사용자 "지우는 건 왜 없나").</summary>
        private static void AltRow(GameApp app, RectTransform root, RectTransform rows, string id, string name)
        {
            var ctx = app.Context;
            var line = Ui.Rect(rows, "Alt");
            var lb = Ui.Background(line, Palette.PictureBack);
            lb.sprite = UiShapes.Rounded(12);
            lb.type = Image.Type.Sliced;
            Ui.Size(line, 88);
            var lh = line.gameObject.AddComponent<HorizontalLayoutGroup>();
            lh.padding = new RectOffset(18, 12, 10, 10);
            lh.spacing = 10;
            lh.childControlWidth = lh.childControlHeight = true;
            lh.childForceExpandWidth = false; lh.childForceExpandHeight = false;
            lh.childAlignment = TextAnchor.MiddleLeft;
            var nl = Ui.Label(line, "<b>" + name + "</b>\n<size=19>" + Ui.Colored(id, Palette.TextDim) + "</size>", 25, TextAnchor.MiddleLeft);
            Ui.Size(nl, 68, -1, -1, 1);
            var go = Ui.PrimaryButton(line, ctx.T("ui.alt.play"), () =>
                Ui.Confirm(root, ctx.T("ui.alt.switchTitle", name), ctx.T("ui.alt.switchBody", name), ctx.T("ui.alt.play"), () =>
                {
                    var end = Loading.Begin();
                    ctx.SwitchToAlt(id, err =>
                    {
                        end();
                        if (err != null) { Toast.Show(ctx.T("ui.alt.err." + err), bad: true); return; }
                        app.Reboot();
                    });
                }, (ctx.T("ui.common.cancel"), () => { })), 64, 24);
            Ui.Size(go, 64, 170).flexibleWidth = 0;
            var del = Ui.Button(line, "", () =>
                Ui.ConfirmDanger(root, ctx.T("ui.alt.deleteTitle", name), ctx.T("ui.alt.deleteBody", name), ctx.T("ui.alt.delete"), () =>
                {
                    var end = Loading.Begin();
                    ctx.DeleteAlt(id, ok =>
                    {
                        end();
                        if (ok != true) { Toast.Error(ctx, ctx.T(ok == null ? "ui.hire.failed" : "ui.alt.err.deleteFailed")); return; }
                        Toast.Show(ctx.T("ui.alt.deleted", name));
                        app.ShowMain("master");
                    });
                }, (ctx.T("ui.common.cancel"), () => { })), 64, Palette.Seal);
            Ui.Size(del, 64, 68).flexibleWidth = 0;
            IconOn(del, "ico.trash", Ui.OnAccent, 34);
        }
    }

    /// <summary>
    /// 장수 번호 (R-183: 이름이 "No.n"): 번호 ↔ 장수 id, 번호 글 읽기 (12 · 12, 40, 300 · 100-120). 마스터 도구에서만 쓴다.
    /// </summary>
    internal static class GeneralNumbers
    {
        /// <summary>번호 → 장수 id (이름 끝의 숫자, 닉네임 장수 · 고용 틀은 뺀다).</summary>
        public static SortedDictionary<int, string> Of(GameContext ctx)
        {
            var map = new SortedDictionary<int, string>();
            foreach (var kv in ctx.Defs.Generals)
            {
                if (AvatarGeneral.IsAvatar(kv.Key)) continue;
                int n = NumberIn(ctx.T(kv.Value.NameKey));
                if (n > 0 && !map.ContainsKey(n)) map[n] = kv.Key;
            }
            return map;
        }

        /// <summary>글 끝에 붙은 숫자 (없으면 0).</summary>
        public static int NumberIn(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            int end = name.Length, start = end;
            while (start > 0 && char.IsDigit(name[start - 1])) start--;
            return start < end && end - start <= 6 && int.TryParse(name.Substring(start, end - start), out int n) ? n : 0;
        }

        /// <summary>번호 글 읽기: 쉼표 · 빈칸으로 나누고, a-b · a~b는 범위 (최대 2000명). 숫자가 아닌 조각은 건너뛴다.</summary>
        public static List<int> Parse(string text)
        {
            var list = new List<int>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (string raw in text.Split(',', ' ', '\n', '\t', ';'))
            {
                string part = raw.Trim().Replace("No.", "").Replace("no.", "");
                if (part.Length == 0) continue;
                int dash = part.IndexOfAny(new[] { '-', '~' });
                if (dash > 0 && int.TryParse(part.Substring(0, dash), out int a) && int.TryParse(part.Substring(dash + 1), out int b))
                {
                    if (a > b) { int t = a; a = b; b = t; }
                    for (int n = a; n <= b && list.Count < 2000; n++) list.Add(n);
                }
                else if (int.TryParse(part, out int one)) list.Add(one);
            }
            return list;
        }
    }

    /// <summary>
    /// 장수 고르기 (마스터, 2026-12-13 사용자 "선택된 장수도 받을 수 있어야 — 1000명"): 등급 · 보유 걸러 보기 · 번호 찾기 → 초상 칸을 눌러 여러 명 고르고 아래 [받기].
    /// 한 번에 30명씩 ([더 보기]), 가진 장수는 흐리게 (고를 수 없음), 고른 칸은 초록 테두리. 받기 = dev.giveGeneral (서버는 마스터 것만 받는다).
    /// </summary>
    public sealed class GeneralPickScreen : GameScreen
    {
        private const int PageSize = 30, Cols = 5;
        private static string _grade = "all", _own = "missing", _query = "";
        private static int _shown = PageSize;
        private static readonly HashSet<string> Picked = new HashSet<string>();

        public override void Build()
        {
            var (header, body, footer, _) = Ui.TitledPage(Root, T("ui.master.pick.title"), Back, 150, infoGap: false);
            var numbers = GeneralNumbers.Of(Ctx);
            Picked.RemoveWhere(id => Ctx.State.FindGeneral(id) != null);

            // 등급 (명수) · 보유 걸러 보기
            var perGrade = new Dictionary<string, int>();
            foreach (var kv in numbers)
            {
                string g = Ctx.Defs.Generals[kv.Value].Grade ?? "";
                perGrade[g] = (perGrade.TryGetValue(g, out int c) ? c : 0) + 1;
            }
            var grades = new List<(string, string)> { ("all", T("ui.codex.cat.all")) };
            var byRank = new List<(int rank, string id)>();
            foreach (var gr in Ctx.Defs.Gacha.Grades) byRank.Add((gr.Rank, gr.Id));
            byRank.Sort((a, b) => b.rank.CompareTo(a.rank));
            foreach (var gr in byRank) if (perGrade.TryGetValue(gr.id, out int n)) grades.Add((gr.id, T("grade." + gr.id) + " " + n));
            Ui.MinorTabs(header, grades, _grade, id => { _grade = id; _shown = PageSize; Replace(new GeneralPickScreen()); });
            Ui.MinorTabs(header, new List<(string, string)> { ("missing", T("ui.master.pick.missing")), ("owned", T("ui.master.pick.owned")), ("all", T("ui.codex.cat.all")) },
                _own, id => { _own = id; _shown = PageSize; Replace(new GeneralPickScreen()); });
            var find = Ui.Row(header, "Find", 76, 10);
            find.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var input = Ui.TextInput(find, T("ui.master.pick.search"), 40, 76, 24);
            input.text = _query;
            Ui.Size(input, 76, -1, -1, 1);
            void Search() { _query = input.text?.Trim() ?? ""; _shown = PageSize; Replace(new GeneralPickScreen()); }
            Ui.Size(Ui.SecondaryButton(find, T("ui.master.pick.find"), Search, 76, 24), 76, 150).flexibleWidth = 0;
            if (_query.Length > 0) Ui.Size(Ui.SecondaryButton(find, T("ui.master.pick.clear"), () => { input.text = ""; Search(); }, 76, 24), 76, 150).flexibleWidth = 0;

            // 조건에 맞는 장수 (번호 순)
            HashSet<int> wanted = null;
            if (_query.Length > 0) wanted = new HashSet<int>(GeneralNumbers.Parse(_query));
            var match = new List<(int no, string id, bool owned)>();
            foreach (var kv in numbers)
            {
                var def = Ctx.Defs.Generals[kv.Value];
                bool owned = Ctx.State.FindGeneral(kv.Value) != null;
                if (_grade != "all" && def.Grade != _grade) continue;
                if (_own == "missing" && owned) continue;
                if (_own == "owned" && !owned) continue;
                if (wanted != null && !wanted.Contains(kv.Key)) continue;
                match.Add((kv.Key, kv.Value, owned));
            }
            var pickable = new List<string>();
            foreach (var m in match) if (!m.owned) pickable.Add(m.id);

            // 아래 줄: 고른 수 · [이 조건 모두 고르기 / 풀기] · [받기]
            var fh = footer.GetComponent<HorizontalLayoutGroup>();
            fh.childForceExpandWidth = false; fh.childAlignment = TextAnchor.MiddleLeft;
            var picked = Ui.Label(footer, "", 28, TextAnchor.MiddleLeft);
            picked.fontStyle = FontStyle.Bold;
            Ui.Size(picked, 100, -1, -1, 1);
            bool allPicked = pickable.Count > 0 && pickable.TrueForAll(Picked.Contains);
            var all = Ui.SecondaryButton(footer, T(allPicked ? "ui.master.pick.none" : "ui.master.pick.all", pickable.Count.ToString("N0")), () =>
            {
                if (allPicked) foreach (var id in pickable) Picked.Remove(id);
                else foreach (var id in pickable) Picked.Add(id);
                Replace(new GeneralPickScreen());
            }, 110, 24);
            Ui.Size(all, 110, 330).flexibleWidth = 0;
            Ui.SetEnabled(all, pickable.Count > 0);
            Button take = null;
            take = Ui.PrimaryButton(footer, T("ui.master.gen.take"), () =>
            {
                var ids = new List<string>(Picked);
                ids.Sort(System.StringComparer.Ordinal);
                MasterTabView.Give(App, ids, () => { Picked.Clear(); Replace(new GeneralPickScreen()); });
            }, 110, 30);
            Ui.Size(take, 110, 230).flexibleWidth = 0;
            void Count()
            {
                picked.text = T("ui.master.pick.count", Picked.Count.ToString("N0"));
                Ui.SetPrimaryEnabled(take, Picked.Count > 0);
            }
            Count();

            if (match.Count == 0) { Ui.EmptyNote(body, T("ui.master.pick.empty")); return; }
            RectTransform row = null;
            int col = 0;
            foreach (var m in match)
            {
                if (col >= _shown) break;
                if (col % Cols == 0) row = Ui.Row(body, "Row" + col, 236, 10);
                col++;
                Tile(row, m.id, m.owned, Count);
            }
            if (row != null) for (int k = col; k % Cols != 0; k++) Ui.Size(Ui.Rect(row, "Pad"), 236, flexibleWidth: 1);
            if (col < match.Count)
                Ui.SecondaryButton(body, T("ui.codex.more", col.ToString("N0"), match.Count.ToString("N0")), () => { _shown += PageSize; Replace(new GeneralPickScreen()); }, 80, 26);
        }

        /// <summary>장수 칸: 초상 (등급 색 고리) · 번호 이름 · 등급. 누르면 고름 (초록 테두리 + 확인 표시), 가진 장수는 흐리게 + "보유".</summary>
        private void Tile(RectTransform row, string id, bool owned, System.Action changed)
        {
            var def = Ctx.Defs.Generals[id];
            var color = GradeLabel.ColorOf(def.Grade);
            var tile = Ui.Rect(row, id);
            Ui.Size(tile, 236, flexibleWidth: 1);
            var bg = Ui.Background(tile, Palette.Card);
            bg.sprite = UiShapes.Rounded(14);
            bg.type = Image.Type.Sliced;
            var ring = Ui.Fill(Ui.Rect(tile, "Ring"));
            ring.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(14, 6); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
            ri.color = Palette.Good;
            var vl = Ui.Column(tile, 4, 10);
            vl.childAlignment = TextAnchor.UpperCenter;
            var picRow = Ui.Row(tile, "PicRow", 132, 0);
            picRow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            picRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            var pic = Ui.Rect(picRow, "Pic");
            Ui.Size(pic, 132, 132).flexibleWidth = 0;
            new Portrait(pic, 132, true).Show(id, Ctx.GeneralName(id), color);
            var name = Ui.Label(tile, Ctx.GeneralName(id), 23, TextAnchor.MiddleCenter);
            name.fontStyle = FontStyle.Bold;
            Ui.Size(name, 32);
            Ui.Size(Ui.Label(tile, owned ? T("ui.master.pick.have") : T("grade." + def.Grade), 19, TextAnchor.MiddleCenter, owned ? Palette.TextDim : color), 26);
            // 고른 표시: 오른쪽 위 초록 동그라미 + 확인 표시
            var mark = Ui.Rect(tile, "Mark");
            mark.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            mark.anchorMin = mark.anchorMax = mark.pivot = new Vector2(1f, 1f);
            mark.sizeDelta = new Vector2(44, 44);
            mark.anchoredPosition = new Vector2(-8, -8);
            var mi = Ui.Background(mark, Palette.Good);
            mi.sprite = UiShapes.Circle;
            mi.raycastTarget = false;
            var chk = Ui.Rect(mark, "Check");
            chk.anchorMin = chk.anchorMax = chk.pivot = new Vector2(0.5f, 0.5f);
            chk.sizeDelta = new Vector2(26, 26);
            var chi = Ui.Background(chk, Ui.OnAccent);
            chi.sprite = SegmentArt.Icon("ico.check");
            chi.preserveAspect = true;
            chi.raycastTarget = false;

            void Paint()
            {
                bool on = Picked.Contains(id);
                ring.gameObject.SetActive(on);
                mark.gameObject.SetActive(on);
            }
            Paint();
            if (owned) { tile.gameObject.AddComponent<CanvasGroup>().alpha = 0.45f; return; }
            var b = tile.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() =>
            {
                if (!Picked.Remove(id)) Picked.Add(id);
                Sfx.Play("click", 0.5f);
                Paint();
                changed();
            });
        }

        private void Back() => App.ShowMain("master");
        public override bool OnBack() { Back(); return true; }
    }

    /// <summary>
    /// 부품 목록 (부품 꾸미기 화면의 [부품 목록] 칸, 공통부품.md 0장 4): 공통 부품을 상태별로 늘어놓는다. 스타일 데이터(styles.json parts·pages)를 바꾸면 여기서 한 번에 확인.
    /// 화면 문구 없이 부품 이름만 (개발용).
    /// </summary>
    public static class PartsListView
    {
        public static void Fill(GameApp app, RectTransform root, RectTransform list)
        {
            var ctx = app.Context;
            void H(string t) => Ui.SectionHeader(list, t);

            H("1. 버튼 — button.primary / secondary / small / twoLine / icon");
            var r1 = Ui.Row(list, "Buttons1", 100, 10);
            Ui.PrimaryButton(r1, "주요", null, 100, 30);
            var off = Ui.PrimaryButton(r1, "주요 꺼짐", null, 100, 30);
            Ui.SetPrimaryEnabled(off, false);
            Ui.SecondaryButton(r1, "보조", null, 100, 30);
            var r2 = Ui.Row(list, "Buttons2", 100, 10);
            r2.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            Ui.Size(Ui.Styled(Ui.SecondaryButton(r2, "−", null, 56, 30), "button.small"), 56, 56);
            Ui.Size(Ui.Styled(Ui.SecondaryButton(r2, "최대", null, 56, 22), "button.small"), 56, 90);
            Ui.TwoLineButton(r2, "훈련 +10%", "돈 60", null, true);
            Ui.TwoLineButton(r2, "훈련 +10%", "돈 60", null, false, true);
            Ui.IconButton(r2, "shop", "상점", null);
            Ui.IconButton(r2, "settings", "설정", null);

            H("tabs.segment · tabs.minor · text.link · check.row");
            Ui.MidTabs(list, new List<(string, string)> { ("a", "기본"), ("b", "야전"), ("c", "성새전") }, "a", null);
            Ui.MinorTabs(list, new List<(string, string)> { ("a", "승률순"), ("b", "레벨순"), ("c", "싼 순") }, "a", null);
            var lr = Ui.Row(list, "Link", 50, 10);
            Ui.Link(lr, "보기", null);
            Ui.CheckRow(list, "체크 꺼짐", false, null);
            Ui.CheckRow(list, "체크 켜짐", true, null, link: "보기");

            H("2. 글자 — text.header / section / hint / error");
            Ui.HeaderRow(list, "머리 줄", "부제");
            Ui.Hint(list, "안내 문구", 50);
            Ui.ErrorLine(list, "실패 문구", 50);

            H("3. 카드 — card.mini (보통·흐림·경고·꼬리표·상태 띠) · card.feature · card.collapsible");
            var minis = Ui.HScrollRow(list, "Minis", 200, 10, 6);
            Ui.MiniCard(ctx, minis, "infantry", null, "보병", "2,000 / 3,000", Ui.MiniState.Normal, null);
            Ui.MiniCard(ctx, minis, "cavalry", null, "기병", "0 / 1,000", Ui.MiniState.Dim, null);
            Ui.MiniCard(ctx, minis, "archer", null, "궁병", "-500 / 2,000", Ui.MiniState.Warn, null);
            Ui.MiniCard(ctx, minis, null, "general_a", "장수 A", "Lv.2", Ui.MiniState.Dim, null, "제1군", null, default, 150, 178);
            Ui.MiniCard(ctx, minis, null, "general_b", "장수 B", "Lv.2", Ui.MiniState.Normal, null, null, "경상", new Color(0.851f, 0.651f, 0.18f), 150, 178);
            var fc = Ui.FeatureCard(list, "꼬리표", Palette.ButtonActive);
            Ui.Label(fc, "강조 카드 내용", 30);
            var (ch, cb) = Ui.CollapsibleCard(list, "Collapsible", true, null);
            Ui.Label(ch, "접는 카드 머리 (펼침)", 28);
            Ui.Label(cb, "몸통", 24);
            var (ch2, _) = Ui.CollapsibleCard(list, "Collapsed", false, null, warn: true);
            Ui.Label(ch2, "접힌 카드 + 경고 테두리", 28);

            H("4. 줄·막대 — row.list / gauge / slider.amount · band.rank");
            Ui.ListRow(list, "✓", Palette.Good, "목록 줄", "오른쪽 ›", null);
            Ui.ListRow(list, "@lock", Palette.TextDim, "잠긴 줄", "조건", null, dim: true, height: 84);
            Ui.GaugeRow(list, "병력", 0.6f, new Color(0.247f, 0.435f, 0.69f), "3,000", "+부상 200 / 5,000", 0.04f);
            Ui.AmountSlider(list, "인원", 800, 1, 2096, 100, null);
            Ui.RankBar(ctx, list, root, 1, 1);

            H("5. 겹침 — info.small · pop.tip · pop.menu · pop.sheet · pop.confirm · diagram.formation · board.drop");
            var r5 = Ui.Row(list, "Pops", 90, 10);
            r5.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            Ui.SmallInfo(r5, a => Ui.StatTip(ctx, root, a, ("leadership", "통솔", "60"), ("might", "무력", "45")));
            Ui.Size(Ui.SecondaryButton(r5, "메뉴", null, 80, 26), 80, 160);
            var menuBtn = r5.GetChild(r5.childCount - 1).GetComponent<Button>();
            menuBtn.onClick.AddListener(() => Ui.PickMenu(root, (RectTransform)menuBtn.transform, 300, ("하나", "1", true, null), ("둘(흐림)", "2", false, null)));
            Ui.Size(Ui.SecondaryButton(r5, "아래 판", () => { var (c, close) = Ui.BottomSheet(root, "아래에서 올라오는 판", 420); Ui.Column(c, 10, 0); Ui.SecondaryButton(c, "닫기", close, 80, 26); }, 80, 26), 80, 180);
            Ui.Size(Ui.SecondaryButton(r5, "확인 창", () => Ui.Confirm(root, "확인 창", "설명 한 줄", "주요", null, ("보조", null), ("취소", null)), 80, 26), 80, 180);
            var slots = Game.Campaign.Roster.Army.Layout(ctx.Defs, new List<(string, string, long)> { ("infantry", "infantry", 3000), ("archer", "archer", 1500) });
            Ui.FormationPreview(ctx, list, ctx.State.LearnedFormations.Count > 0 ? ctx.State.LearnedFormations[0] : "square", slots, 400, 300, null);
            Ui.DropGrid(list, 3, 3, 200, 120, "▲ 앞");
            Ui.Hint(list, "styles.json parts / pages 를 바꾸고 이 탭을 다시 열면 바뀐 모양을 본다.", 60);
        }
    }
}
