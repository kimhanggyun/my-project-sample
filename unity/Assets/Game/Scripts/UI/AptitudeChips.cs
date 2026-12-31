using Game.Data.Defs;
using Game.Unity.Boot;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>
    /// 장수 병종 적성 그림 (R-209, 2026-12-31 사용자 "글자 말고 검 · 창 · 활 · 말"): 네모 칸 안 그림, 가진 것만 보병 · 창병 · 궁병 · 기병 차례.
    /// 지금 부대 병종과 맞아 가산점을 받는 칸만 초록으로 켜진다.
    /// </summary>
    public static class AptitudeChips
    {
        private static readonly Color On = new Color(0.20f, 0.42f, 0.25f); // 슬라이더 · 라디오와 같은 초록

        /// <summary>적성 종류 → 그림. 보병은 무력 아이콘(곧은 검)과 헷갈리지 않게 휜 칼.</summary>
        public static string IconOf(string line) =>
            line == "spearman" ? "ico.spear" : line == "archer" ? "ico.bow" : line == "cavalry" ? "ico.horse" : "ico.saber";

        /// <summary>칸 줄의 폭.</summary>
        public static float WidthOf(int count, float size, float gap) => count <= 0 ? 0f : count * size + (count - 1) * gap;

        /// <summary>오른쪽 끝 · 위에서 y 자리에 가로로 놓는다. troopType = 지금 부대 병종 (없으면 모두 꺼짐). 돌려주는 값 = 차지한 폭.</summary>
        public static float Right(GameContext ctx, RectTransform parent, string generalId, string troopType, float right, float y, float size = 52f, float gap = 8f)
        {
            if (!ctx.Defs.Generals.TryGetValue(generalId ?? "", out var def)) return 0f;
            string line = troopType == null ? null : AptitudeRules.LineOf(ctx.Defs, troopType);
            float w = WidthOf(def.Aptitude.Count, size, gap), x = -right - w;
            foreach (var l in ctx.Defs.Aptitudes.Lines)
            {
                bool has = false;
                foreach (var a in def.Aptitude) has |= a == l;
                if (!has) continue;
                var chip = Chip(parent, l, l == line, size);
                chip.anchorMin = chip.anchorMax = new Vector2(1f, 1f); chip.pivot = new Vector2(0f, 1f);
                chip.anchoredPosition = new Vector2(x, -y);
                x += size + gap;
            }
            return w;
        }

        /// <summary>장수 카드 초상 칸 오른쪽에 위에서부터 세로로 쌓는다 (height 안에) (2026-12-31 사용자가 고른 시안). 장수를 보는 화면이라 모두 꺼진 색.</summary>
        public static void Column(GameContext ctx, RectTransform parent, string generalId, float x, float y, float height)
        {
            if (!ctx.Defs.Generals.TryGetValue(generalId ?? "", out var def) || def.Aptitude.Count == 0) return;
            // 48 · 틈 8, 높이가 모자라면 (부상 띠가 있는데 네 개) 그만큼 작게
            float shrink = Mathf.Min(1f, height / WidthOf(def.Aptitude.Count, 48f, 8f)), size = 48f * shrink, gap = 8f * shrink;
            foreach (var l in ctx.Defs.Aptitudes.Lines)
            {
                bool has = false;
                foreach (var a in def.Aptitude) has |= a == l;
                if (!has) continue;
                Ui.Place(Chip(parent, l, false, size), x, y, size, size);
                y += size + gap;
            }
        }

        /// <summary>칸 하나 (자리는 부르는 쪽이 정함).</summary>
        public static RectTransform Chip(Transform parent, string line, bool on, float size)
        {
            var chip = Ui.Rect(parent, "Aptitude_" + line);
            chip.sizeDelta = new Vector2(size, size);
            var bg = Ui.Background(chip, on ? On : Palette.PictureBack);
            bg.sprite = UiShapes.Rounded(10); bg.type = Image.Type.Sliced; bg.raycastTarget = false;
            if (!on)
            {
                var ring = Ui.Fill(Ui.Rect(chip, "Ring"));
                var ri = Ui.Background(ring, new Color(Palette.TextDim.r, Palette.TextDim.g, Palette.TextDim.b, 0.45f));
                ri.sprite = UiKit.Ring(10, 2); ri.type = Image.Type.Sliced; ri.fillCenter = false; ri.raycastTarget = false;
            }
            Icons.Centered(chip, IconOf(line), size * 0.68f, on ? Ui.OnAccent : Palette.Text);
            return chip;
        }
    }
}
