using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>화면 가운데 창 틀: 상단 바 · 아래 탭까지 덮는 어두운 막 (누르면 닫힘, 뒤로 키도) + 한지 창. 내용은 부르는 쪽이 page에 그린다.</summary>
    internal static class PopupBox
    {
        public static (RectTransform page, System.Action close) Open(GameApp app, float width, float height)
        {
            var dim = Ui.Rect(app.CurrentRoot, "ActionDim"); // 뒤로 키로 닫힘
            Ui.Fill(dim);
            dim.SetAsLastSibling();
            void Close() { if (dim != null) Object.Destroy(dim.gameObject); }
            var shade = Ui.Background(GachaReveal.Bleed(Ui.Rect(dim, "Shade")), new Color(0.08f, 0.06f, 0.05f, 0.6f));
            var sb = shade.gameObject.AddComponent<Button>();
            sb.targetGraphic = shade; sb.transition = Selectable.Transition.None;
            sb.onClick.AddListener(Close);
            var box = Ui.Rect(dim, "Box");
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            box.sizeDelta = new Vector2(width, height);
            var bi = Ui.Background(box, Palette.Background);
            bi.sprite = UiArt.Frame(20f); bi.type = Image.Type.Sliced;
            box.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // 창 누름이 바깥(닫기)으로 새지 않게
            UiKit.DressPanel(box, bi, shade, "pop.confirm");
            return (Ui.Fill(Ui.Rect(box, "Page")), Close);
        }
    }
}
