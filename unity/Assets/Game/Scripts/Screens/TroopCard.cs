using Game.Campaign.Roster;
using Game.Flow;
using Game.Online;
using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>부대 카드에 그릴 것 (<see cref="TroopCard"/>).</summary>
    internal sealed class TroopCardSpec
    {
        public string FaceId, Name, Grade;
        public int Level;
        /// <summary>통솔 · 무력 · 지력 (null = 없음, 대신 <see cref="Line"/>).</summary>
        public long[] Stats;
        public string Line;
        /// <summary>적성 그림을 보일 장수 (null = 없음).</summary>
        public string AptitudeId;
        public string TroopType, Formation;
        /// <summary>지금 인원 · 한도 (막대). 한도 0이면 막대 없음.</summary>
        public long Now, Full;
        /// <summary>못 나가는 까닭: 있으면 초상 · 이름 · 까닭만.</summary>
        public string Out;
        public Color OutColor;
        public bool Commander, Warn, Selected;
        /// <summary>오른쪽 위 꼬리표 (자세 · 용병). − 단추와 함께면 이름 아래.</summary>
        public string Tag, Tag2;
        public Color TagColor;
        /// <summary>오른쪽 위 붉은 − (null = 없음).</summary>
        public System.Action OnRemove;
        /// <summary>카드 누름 (null = 없음).</summary>
        public System.Action OnTap;

        /// <summary>내 장수의 이름 · 등급 · 레벨 · 능력치를 채운다 (부대는 부르는 쪽).</summary>
        public static TroopCardSpec Of(GameContext ctx, string generalId)
        {
            var s = new TroopCardSpec { FaceId = generalId, Name = ctx.GeneralName(generalId), AptitudeId = generalId };
            var g = ctx.State.FindGeneral(generalId);
            if (g == null) return s;
            var d = Cards.InfoOf(ctx, g);
            s.Grade = d.Grade; s.Level = d.Level;
            s.Stats = new long[] { d.Leadership, d.Might, d.Intellect };
            return s;
        }

        /// <summary>깃발에 나간 장수: 인원 · 병종은 집 편성이 아니라 깃발의 것 (R-193 · R-195).</summary>
        public static TroopCardSpec OnFlag(GameContext ctx, TerritoryOwner flag, string generalId)
        {
            var s = Of(ctx, generalId);
            (s.Now, s.Full) = TerritoryFlags.TroopsOf(ctx.Defs, flag, generalId);
            s.TroopType = TerritoryFlags.UnitOn(flag, generalId).troopType;
            s.Formation = (TerritoryFlags.CorpsOf(ctx.State, generalId) ?? ctx.State.FindCorps(generalId))?.Formation;
            return s;
        }
    }

    /// <summary>
    /// 부대 카드 (2027-01-02 사용자 시안, 내 깃발 · 수비진형 · 군단 판 · 출진 편성이 같은 카드): 등급색 테두리 · 초상 · 이름 · 적성 그림 · 통솔 · 무력 · 지력,
    /// 구분선 아래 병사 그림 (ⓘ = 병종 · 진형 설명) | 인원 · 막대 · 진형 그림. 병종 · 진형 이름은 카드에 쓰지 않는다.
    /// </summary>
    internal static class TroopCard
    {
        public const float W = 400f, H = 312f;
        private static readonly Color OutEdge = new Color(0.70f, 0.69f, 0.67f), OutBack = new Color(0.86f, 0.85f, 0.83f);

        /// <summary>가로 줄의 카드.</summary>
        public static RectTransform Add(GameContext ctx, RectTransform root, Transform row, TroopCardSpec s)
        {
            var card = Ui.Rect(row, s.FaceId ?? "Troop");
            Ui.Size(card, H, W).flexibleWidth = 0;
            Draw(ctx, root, card, s, false);
            return card;
        }

        /// <param name="cell">판 칸 크기 (작게): Lv · 한도 숫자 없음, 총대장 관은 왼쪽 위.</param>
        public static void Draw(GameContext ctx, RectTransform root, RectTransform card, TroopCardSpec s, bool cell)
        {
            var gradeColor = s.Grade != null ? GradeLabel.ColorOf(s.Grade) : Palette.TextDim;
            bool full = s.Out == null;
            // 못 나가는 부대 = 회색 카드 (2027-01-02 사용자: 나갈 수 있는 부대처럼 보였음), 까닭 · − 는 또렷하게
            var frame = Ui.Background(card, s.Warn ? Palette.Bad : !full ? OutEdge : s.Commander ? BoardFx.Gold : gradeColor);
            frame.sprite = UiShapes.Rounded(16); frame.type = Image.Type.Sliced;
            float edge = s.Commander || s.Warn ? 6f : 4f;
            var inner = Ui.Fill(Ui.Rect(card, "Inner"));
            inner.offsetMin = new Vector2(edge, edge); inner.offsetMax = new Vector2(-edge, -edge);
            var ii = Ui.Background(inner, full ? Palette.Card : OutBack); ii.sprite = UiShapes.Rounded(12); ii.type = Image.Type.Sliced; ii.raycastTarget = false;
            if (s.OnTap != null)
            {
                var b = card.gameObject.AddComponent<Button>();
                b.targetGraphic = ii;
                b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); s.OnTap(); });
            }
            float infoTop = 0f; // 병사 그림 위쪽 (위에서부터)
            var body = Ui.Fill(Ui.Rect(card, "Body"));

            // 장수: 초상 · 이름 · (Lv) · 적성 그림
            float pad = cell ? 12f : 16f, face = cell ? 76f : 92f, tx = pad + face + 12f;
            var pic = Ui.Place(Ui.Rect(body, "Pic"), pad, pad, face, face);
            new Portrait(pic, face, true).Show(s.FaceId, s.Name, Palette.Ally);
            if (!full) pic.gameObject.AddComponent<CanvasGroup>().alpha = 0.4f;
            float nameRight = s.OnRemove != null ? 58f : 14f;
            RectTransform tag = null;
            if (!cell && s.Tag != null)
            {
                var tags = TagRow(card, s);
                tag = tags;
                nameRight = tags.sizeDelta.x + 20f;
            }
            var nm = Ui.Label(Line(body, "Name", tx, nameRight, pad, cell ? 34f : 38f), s.Name, cell ? 24 : 27, TextAnchor.MiddleLeft, full ? Palette.Text : Palette.TextDim);
            nm.fontStyle = FontStyle.Bold;
            nm.resizeTextForBestFit = true; nm.resizeTextMinSize = 15; nm.resizeTextMaxSize = cell ? 24 : 27;
            Ui.Fill(nm.rectTransform);
            float subY = pad + (cell ? 40f : 46f), chip = cell ? 34f : 42f;
            float x = tx;
            if (!full)
            {
                var why = FlagViews.Chip(body, s.Out, s.OutColor, 38f, 20);
                Ui.Place(why, tx, subY, why.GetComponentInChildren<Text>().preferredWidth + 28f, 38f);
            }
            else
            {
                if (!cell && s.Level > 0)
                {
                    var lv = Ui.Label(Ui.Place(Ui.Rect(body, "Lv"), x, subY, 70f, chip), "Lv." + s.Level, 21, TextAnchor.MiddleLeft, Palette.TextDim);
                    lv.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(lv.rectTransform);
                    x += lv.preferredWidth + 12f;
                }
                if (cell && s.Tag != null)
                {
                    var tc = FlagViews.Chip(body, s.Tag, s.TagColor, 32f, 18);
                    Ui.Place(tc, x, subY, tc.GetComponentInChildren<Text>().preferredWidth + 24f, 32f);
                    x += tc.sizeDelta.x + 8f;
                }
                Aptitudes(ctx, body, s, x, subY, chip);
            }

            if (full)
            {
                // 능력치 (아이콘 + 값)
                float sy = pad + face + (cell ? 6f : 10f), sh = cell ? 32f : 38f;
                var line = Line(body, "Stats", pad, pad, sy, sh);
                if (s.Stats != null)
                {
                    var h = line.gameObject.AddComponent<HorizontalLayoutGroup>();
                    h.spacing = cell ? 12 : 20; h.childAlignment = TextAnchor.MiddleLeft; h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
                    string[] ids = { "leadership", "might", "intellect" };
                    for (int i = 0; i < 3; i++) Icons.Value(ctx, line, ids[i], s.Stats[i].ToString(), sh - 2f, cell ? 21 : 25);
                }
                else if (s.Line != null) Ui.Fill(Ui.Label(line, s.Line, cell ? 21 : 24, TextAnchor.MiddleLeft, Palette.TextDim).rectTransform);
                float dy = sy + sh + 6f;
                Ui.Background(Line(body, "Divider", pad, pad, dy, 2f), new Color(Palette.Line.r, Palette.Line.g, Palette.Line.b, 0.25f));

                // 부대: 병사 그림 | 인원 · 막대 · 진형 그림
                float ty = dy + 10f, pw = cell ? 92f : 112f, ix = pad + pw + 14f;
                infoTop = ty;
                var well = Ui.Rect(body, "Troop");
                well.anchorMin = Vector2.zero; well.anchorMax = new Vector2(0f, 1f); well.pivot = new Vector2(0f, 0.5f);
                well.offsetMin = new Vector2(pad, pad); well.offsetMax = new Vector2(pad + pw, -ty);
                if (s.TroopType != null)
                {
                    var tp = Ui.TroopPicture(ctx, well, s.TroopType, pw);
                    Ui.Fill(tp);
                }
                if (s.TroopType == null)
                    Ui.Fill(Ui.Label(Line(body, "None", ix, pad, ty, 40f), ctx.T("ui.formation.noTroop"), 22, TextAnchor.MiddleLeft, Palette.Bad).rectTransform);
                else
                {
                    bool over = s.Full > 0 && s.Now > s.Full;
                    string n = s.Now.ToString("N0") + (!cell && s.Full > 0 ? "<size=21>" + Ui.Colored(" / " + s.Full.ToString("N0"), Palette.TextDim) + "</size>" : "");
                    var cnt = Ui.Label(Line(body, "Count", ix, 8f, ty - 2f, 40f), n, cell ? 29 : 30, TextAnchor.MiddleLeft, over ? Palette.Bad : Palette.Text);
                    cnt.fontStyle = FontStyle.Bold; cnt.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(cnt.rectTransform);
                    float fy = ty + 42f;
                    if (s.Full > 0)
                    {
                        var track = Line(body, "Bar", ix, pad, fy, 12f);
                        var ti = Ui.Background(track, Palette.Track); ti.sprite = UiShapes.Rounded(6); ti.type = Image.Type.Sliced;
                        var fill = Ui.Rect(track, "Fill");
                        fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(Mathf.Clamp01((float)s.Now / s.Full), 1f);
                        fill.offsetMin = fill.offsetMax = Vector2.zero;
                        var fi = Ui.Background(fill, over ? Palette.Bad : FlagViews.MineGreen); fi.sprite = UiShapes.Rounded(6); fi.type = Image.Type.Sliced;
                        fy += 20f;
                    }
                    var box = Ui.Rect(body, "Form");
                    float fs = cell ? 52f : 58f;
                    Ui.Place(box, ix, fy, fs, fs);
                    FormationIcon.Add(box, CrowdOf(ctx, s.Formation), Palette.Enemy, fs - 4f, 4f);
                }
            }
            foreach (var gr in card.GetComponentsInChildren<Graphic>()) if (gr != frame) gr.raycastTarget = false;
            if (s.Selected)
            {
                var ring = Ui.Fill(Ui.Rect(card, "SelRing")).gameObject.AddComponent<Image>();
                ring.sprite = UiKit.Ring(16, 6); ring.type = Image.Type.Sliced; ring.fillCenter = false; ring.raycastTarget = false; ring.color = Palette.Good;
            }
            // 누르는 것들 (카드 누름과 따로)
            if (full && s.TroopType != null)
            {
                var info = (RectTransform)Ui.SmallInfo(card, a => Ui.TextTip(root, a, About(ctx, s)), cell ? 36f : 40f).transform;
                info.GetComponent<LayoutElement>().ignoreLayout = true;
                info.anchorMin = info.anchorMax = new Vector2(0f, 1f); info.pivot = Vector2.one; // 병사 그림의 오른쪽 위 (2027-01-02 사용자)
                info.sizeDelta = Vector2.one * (cell ? 36f : 40f); // 레이아웃 밖이라 크기를 직접 (안 정하면 100 — 그림을 다 가렸음)
                info.anchoredPosition = new Vector2(pad + (cell ? 92f : 112f) + 4f, -infoTop + 4f);
            }
            if (s.Commander)
            {
                var crown = BoardFx.Crown(card, cell ? 42f : 46f);
                crown.anchorMin = crown.anchorMax = new Vector2(0f, 1f); crown.pivot = new Vector2(0f, 1f);
                crown.anchoredPosition = new Vector2(2f, -2f);
            }
            if (s.OnRemove != null) Minus(card, s.OnRemove);
            if (tag != null) tag.SetAsLastSibling();
        }

        /// <summary>병사 그림 ⓘ의 글: 병종 이름 · 설명 · 진형.</summary>
        private static string About(GameContext ctx, TroopCardSpec s)
        {
            string text = FormationTabView.TroopName(ctx, s.TroopType) + "\n" + ctx.T("troop.desc." + s.TroopType);
            return s.Formation == null ? text : text + "\n" + ctx.T("ui.troopCard.formation", FormationTabView.FormationName(ctx, s.Formation));
        }

        private static string CrowdOf(GameContext ctx, string formation) =>
            formation != null && ctx.Defs.Formations.TryGetValue(formation, out var fd) && fd.Crowd != null ? fd.Crowd : "line";

        private static void Aptitudes(GameContext ctx, RectTransform body, TroopCardSpec s, float x, float y, float size)
        {
            if (s.AptitudeId == null || !ctx.Defs.Generals.TryGetValue(s.AptitudeId, out var def)) return;
            string line = s.TroopType == null ? null : Game.Data.Defs.AptitudeRules.LineOf(ctx.Defs, s.TroopType);
            foreach (var l in ctx.Defs.Aptitudes.Lines)
            {
                bool has = false;
                foreach (var a in def.Aptitude) has |= a == l;
                if (!has) continue;
                Ui.Place(AptitudeChips.Chip(body, l, l == line, size), x, y, size, size);
                x += size + 6f;
            }
        }

        /// <summary>오른쪽 위 꼬리표 (자세 [+ 매복 n]).</summary>
        private static RectTransform TagRow(RectTransform card, TroopCardSpec s)
        {
            var row = Ui.Rect(card, "Tags");
            row.anchorMin = row.anchorMax = row.pivot = Vector2.one;
            row.anchoredPosition = new Vector2(-14f, -16f);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 6; h.childAlignment = TextAnchor.MiddleRight; h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            float w = 0f;
            foreach (var (text, color) in new[] { (s.Tag, s.TagColor), (s.Tag2, new Color(0.20f, 0.30f, 0.18f)) })
            {
                if (text == null) continue;
                var c = FlagViews.Chip(row, text, color, 36f, 20);
                w += c.GetComponentInChildren<Text>().preferredWidth + 28f + 6f;
            }
            row.sizeDelta = new Vector2(w, 38f);
            return row;
        }

        /// <summary>오른쪽 위 붉은 − (누르면 바로).</summary>
        private static void Minus(RectTransform card, System.Action act)
        {
            var hit = Ui.Rect(card, "Minus"); // 누르는 자리는 그림보다 넉넉하게
            hit.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            hit.anchorMin = hit.anchorMax = hit.pivot = Vector2.one;
            hit.sizeDelta = new Vector2(64f, 64f); hit.anchoredPosition = Vector2.zero;
            var hi = Ui.Background(hit, new Color(0f, 0f, 0f, 0f));
            var dot = Ui.Rect(hit, "Dot");
            dot.anchorMin = dot.anchorMax = new Vector2(0.5f, 0.5f); dot.sizeDelta = new Vector2(42f, 42f); dot.anchoredPosition = new Vector2(-1f, 1f);
            var di = Ui.Background(dot, Palette.Bad); di.sprite = UiShapes.Circle; di.raycastTarget = false;
            var bar = Ui.Rect(dot, "Bar");
            bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0.5f); bar.sizeDelta = new Vector2(20f, 5f);
            Ui.Background(bar, Color.white).raycastTarget = false;
            var b = hit.gameObject.AddComponent<Button>();
            b.targetGraphic = di;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); act(); });
        }

        private static RectTransform Line(RectTransform parent, string name, float left, float right, float top, float height)
        {
            var rt = Ui.Rect(parent, name);
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -top - height); rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }
    }
}
