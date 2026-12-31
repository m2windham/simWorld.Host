using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The small cards of the town's standing choices (<see cref="EndingOffer"/>, <see cref="GreatWorkCard"/>,
    /// <see cref="OutlawCard"/>): a stack beside the alerts, each card shown only while it has something to offer.
    /// Shared building blocks, so the three read alike.
    /// </summary>
    public static class AffairsUi
    {
        public const float Width = 250f;
        public const float IconSize = 24f;
        public const float ButtonHeight = 26f;

        /// <summary>The close cross on a card: small, but a fair target for a mouse.</summary>
        public const float CloseSize = 22f;

        /// <summary>The close cross's hover on every card that comes back when something changes.</summary>
        public static string CloseTip => Strings.Get("card.closeTip");

        /// <summary>A framed card under <paramref name="stack"/>, hidden; returns its inner vertical stack.</summary>
        public static RectTransform Card(Transform stack, string name, out GameObject root)
        {
            RectTransform card = UiStyle.CreateRect(name, stack);
            card.sizeDelta = new Vector2(Width, 0f);
            RectTransform inner = UiStyle.DecoratePanel(card.gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding, UiStyle.Spacing);
            root = card.gameObject;
            root.SetActive(false);
            return inner;
        }

        /// <summary>A row: an icon and a bold title that takes the rest of the width.</summary>
        public static TextMeshProUGUI Header(Transform inner, string icon, out Image mark)
        {
            RectTransform row = Run(inner, "Header", 0f);
            RectTransform slot = UiStyle.CreateRect("Icon", row);
            mark = slot.gameObject.AddComponent<Image>();
            mark.preserveAspect = true;
            mark.raycastTarget = false;
            SetIcon(mark, icon, UiStyle.Ink);
            UiStyle.Size(slot.gameObject, IconSize, IconSize);
            TextMeshProUGUI title = UiStyle.CreateText("Title", row, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            title.textWrappingMode = TextWrappingModes.Normal;
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            return title;
        }

        /// <summary>
        /// A close cross at the end of a card's header row (the row <paramref name="title"/> sits in), tagged with
        /// <paramref name="lever"/>, with <see cref="CloseTip"/> on hover. Every card of the town's choices closes the
        /// same way, so the player learns it once.
        /// </summary>
        public static Button CloseButton(TextMeshProUGUI title, Lever lever, UnityAction act, Color ink) =>
            Cross(title.transform.parent, lever, act, ink);

        /// <summary>
        /// The same cross in the top right corner of <paramref name="card"/>, outside its layout, for a card with no
        /// header row (the decision card, the research notice, the objective).
        /// </summary>
        public static Button CornerClose(Transform card, Lever lever, UnityAction act, Color ink, float inset = 4f)
        {
            Button close = Cross(card, lever, act, ink);
            var rect = (RectTransform)close.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-inset, -inset);
            rect.sizeDelta = new Vector2(CloseSize, CloseSize);
            close.GetComponent<LayoutElement>().ignoreLayout = true;
            return close;
        }

        private static Button Cross(Transform parent, Lever lever, UnityAction act, Color ink)
        {
            Button close = UiStyle.CreateButton("Close", parent, new Color(1f, 1f, 1f, 0.10f), ink, out TextMeshProUGUI label);
            label.text = "x";
            label.fontSize = UiStyle.SmallSize;
            UiGlyph.Set(close, label, UiArt.Icon(UiArt.Actions, "Close"), ink, 5f);
            UiStyle.Size(close.gameObject, CloseSize, CloseSize);
            UiLever.Tag(close, lever);
            UiTip.Set(close, CloseTip);
            close.onClick.AddListener(act);
            return close;
        }

        /// <summary>A small wrapped line.</summary>
        public static TextMeshProUGUI Line(Transform inner, string name, Color ink)
        {
            TextMeshProUGUI line = UiStyle.CreateText(name, inner, UiStyle.SmallSize, ink);
            line.textWrappingMode = TextWrappingModes.Normal;
            return line;
        }

        /// <summary>A horizontal run of buttons or parts.</summary>
        public static RectTransform Run(Transform inner, string name, float height)
        {
            RectTransform row = UiStyle.CreateRect(name, inner);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing);
            run.childAlignment = TextAnchor.MiddleLeft;
            run.childForceExpandWidth = false;
            run.childForceExpandHeight = height > 0f;
            if (height > 0f) UiStyle.Size(row.gameObject, -1f, height);
            return row;
        }

        /// <summary>A text button tagged with its lever; the label is returned for the caller to set each render.</summary>
        public static Button Button(Transform row, string name, bool primary, Lever lever, out TextMeshProUGUI label)
        {
            Button button = UiStyle.CreateButton(name, row, primary ? UiStyle.Plank : UiStyle.Thatch,
                primary ? UiStyle.Plaster : UiStyle.TimberDark, out label);
            label.fontSize = UiStyle.SmallSize;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(button.gameObject, -1f, -1f).flexibleWidth = 1f;
            UiLever.Tag(button, lever);
            return button;
        }

        /// <summary>
        /// Makes <paramref name="button"/> (one of <see cref="Button(Transform, string, bool, Lever, out TextMeshProUGUI)"/>'s)
        /// as tall as <paramref name="label"/> needs at the width the button is given, never under
        /// <see cref="ButtonHeight"/>: the label wraps inside the button's face rather than running past its ends, at
        /// any text size.
        /// </summary>
        public static void FitToLabel(Button button, TextMeshProUGUI label)
        {
            label.textWrappingMode = TextWrappingModes.Normal;
            Stack(button.gameObject, 0, 0);
            Stack(label.transform.parent.gameObject, 6, 3);
            button.GetComponent<LayoutElement>().minHeight = ButtonHeight;
        }

        // A one-child vertical layout that sizes its parent to the child plus padding.
        private static void Stack(GameObject go, int across, int down)
        {
            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(across, across, down, down);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
        }

        /// <summary>
        /// Sets a choice's face: enabled or not, and on hover the core's words for it: what it does when it may be
        /// taken, or why not when it may not (shown verbatim, as every refusal is).
        /// </summary>
        public static void Offer(Button button, bool can, string doesLine, string whyNot)
        {
            button.interactable = can;
            UiTip.Set(button, can ? doesLine : whyNot);
        }

        /// <summary>A bar of <paramref name="fraction"/> (0 to 1) with its fill; returns the fill to resize.</summary>
        public static RectTransform Bar(Transform inner, string name)
        {
            RectTransform bar = UiStyle.CreateRect(name, inner);
            UiStyle.AddFill(bar.gameObject, UiStyle.Daub).raycastTarget = false;
            UiStyle.Size(bar.gameObject, -1f, 8f);
            RectTransform fill = UiStyle.CreateRect("Fill", bar);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            UiStyle.AddFill(fill.gameObject, UiStyle.Thatch).raycastTarget = false;
            return fill;
        }

        public static void SetBar(RectTransform fill, float fraction) =>
            fill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);

        /// <summary>A whole percent of a 0-1 fraction, rounded down so 99.6% never reads 100% before it is done.</summary>
        public static int Percent(float fraction) => System.Math.Min(System.Math.Max((int)System.Math.Floor(fraction * 100f), 0), 100);

        public static void SetIcon(Image image, string handle, Color ink)
        {
            Sprite sprite = UiArt.Icon(UiArt.Recap, handle);
            image.sprite = sprite;
            image.color = sprite != null ? ink : new Color(0f, 0f, 0f, 0f);
        }

        /// <summary>Shows or hides a card, only when it changes (a SetActive every poll rebuilds layout for nothing).</summary>
        public static void Show(GameObject card, bool show)
        {
            if (card.activeSelf != show) card.SetActive(show);
        }
    }
}
