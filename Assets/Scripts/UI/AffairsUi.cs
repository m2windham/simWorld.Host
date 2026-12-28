using TMPro;
using UnityEngine;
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
