using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// A card in the middle of the screen over a dimmed veil that takes every click behind it: the quit prompt, the
    /// town-lost card, the settings and credits pages, the loading card. Each sits on its own canvas sorted over the
    /// shell (and over the title, whose canvas group hides the rest of the shell), so it shows whatever is open.
    /// </summary>
    public static class UiModal
    {
        /// <summary>Above the title (20), the game menu (25) and its boxes (30).</summary>
        public const int SortingOrder = 40;

        /// <summary>
        /// Builds the veil and an empty framed card <paramref name="width"/> wide under <paramref name="parent"/>, hidden.
        /// Returns the root (show and hide it) and the card's inner rect, a vertical stack, where content goes.
        /// </summary>
        public static GameObject Create(string name, Transform parent, float width, out RectTransform inner,
            int sortingOrder = SortingOrder, float veilAlpha = 0.45f)
        {
            RectTransform root = UiStyle.CreateRect(name, parent);
            UiStyle.Stretch(root, 0f);
            Canvas over = root.gameObject.AddComponent<Canvas>();
            over.overrideSorting = true;
            over.sortingOrder = sortingOrder;
            root.gameObject.AddComponent<GraphicRaycaster>();
            root.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;

            RectTransform veil = UiStyle.CreateRect("Veil", root);
            UiStyle.Stretch(veil, 0f);
            UiStyle.AddFill(veil.gameObject, new Color(0f, 0f, 0f, veilAlpha)).raycastTarget = true;

            RectTransform card = UiStyle.CreateRect("Card", root);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.pivot = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(width, 0f);
            inner = UiStyle.DecoratePanel(card.gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding * 1.5f, UiStyle.Spacing * 2f);
            root.gameObject.SetActive(false);
            return root.gameObject;
        }

        /// <summary>A title line in the card.</summary>
        public static TextMeshProUGUI Title(Transform inner, string text)
        {
            TextMeshProUGUI title = UiStyle.CreateText("Title", inner, UiStyle.TitleSize, UiStyle.Ink, FontStyles.Bold);
            title.text = text;
            return title;
        }

        /// <summary>A body line in the card.</summary>
        public static TextMeshProUGUI Line(Transform inner, string name, Color ink, int size = UiStyle.BodySize)
        {
            TextMeshProUGUI line = UiStyle.CreateText(name, inner, size, ink);
            line.textWrappingMode = TextWrappingModes.Normal;
            return line;
        }

        /// <summary>A row for the card's buttons, right-aligned as a dialog's are.</summary>
        public static RectTransform Actions(Transform inner, float height = 30f)
        {
            RectTransform row = UiStyle.CreateRect("Actions", inner);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing * 2f);
            run.childAlignment = TextAnchor.MiddleRight;
            run.childForceExpandHeight = true;
            UiStyle.Size(row.gameObject, -1f, height);
            return row;
        }

        /// <summary>A text button tagged with its lever; <paramref name="primary"/> takes the accent fill.</summary>
        public static Button TextButton(Transform parent, string text, float width, bool primary, Lever lever, UnityAction act, string tip = null)
        {
            Button button = UiStyle.CreateButton(text, parent, primary ? UiStyle.Plank : UiStyle.Thatch,
                primary ? UiStyle.Plaster : UiStyle.TimberDark, out TextMeshProUGUI label);
            label.text = text;
            label.fontSize = UiStyle.SmallSize;
            UiStyle.Size(button.gameObject, width, -1f);
            UiLever.Tag(button, lever);
            button.onClick.AddListener(act);
            if (!string.IsNullOrEmpty(tip)) UiTip.Set(button, tip);
            return button;
        }

        /// <summary>A small square button showing <paramref name="glyph"/> (its word where the art is missing), tagged,
        /// with <paramref name="tip"/> on hover.</summary>
        public static Button GlyphButton(Transform parent, string glyph, string word, float size, Lever lever, UnityAction act, string tip)
        {
            Button button = UiStyle.CreateButton(word, parent, UiStyle.Daub, UiStyle.TimberDark, out TextMeshProUGUI label);
            label.text = word;
            label.fontSize = UiStyle.SmallSize;
            Sprite sprite = UiArt.Icon(UiArt.Actions, glyph);
            UiGlyph.Set(button, label, sprite, UiStyle.TimberDark, 5f);
            UiStyle.Size(button.gameObject, sprite != null ? size : Mathf.Max(size, 60f), size);
            UiLever.Tag(button, lever);
            button.onClick.AddListener(act);
            UiTip.Set(button, tip);
            return button;
        }
    }
}
