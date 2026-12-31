using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Building blocks for a register page, so every page reads as one design: a section heading with its count and a
    /// rule under it, rows of one height with fixed columns that line up from row to row, an icon slot that keeps its
    /// place when there is no art (so the columns still line up), a fold heading with its chevron, and a bar. Sizes come
    /// from <see cref="UiStyle"/>; heights grow with the text size (<see cref="UiStyle.SizeWithText"/>).
    /// </summary>
    public static class UiPage
    {
        /// <summary>One list row at 100% text.</summary>
        public const float RowHeight = 28f;

        /// <summary>An icon at the head of a row.</summary>
        public const float IconSize = 20f;

        /// <summary>The space above a section heading, so groups read as groups.</summary>
        public const float SectionGap = 10f;

        /// <summary>
        /// A section heading: small bold capitals in the muted ink over a hairline rule, as a ledger's columns are
        /// headed. Returns the label; <paramref name="root"/> is the whole heading, to show, hide or reorder.
        /// </summary>
        public static TextMeshProUGUI Section(Transform parent, string name, out GameObject root)
        {
            RectTransform head = UiStyle.CreateRect(name, parent);
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(head.gameObject, 0f, 2f);
            stack.padding.top = Mathf.RoundToInt(SectionGap);
            TextMeshProUGUI label = Heading(UiStyle.CreateText("Label", head, UiStyle.SmallSize, UiStyle.MutedInk));
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            UiStyle.SizeWithText(label.gameObject, -1f, 20f);
            Rule(head);
            root = head.gameObject;
            return label;
        }

        /// <summary>Gives <paramref name="label"/> the look of every heading on a page: small bold capitals, spaced, in
        /// the muted ink. For a page that builds its own heading row (a heading with a button beside it).</summary>
        public static TextMeshProUGUI Heading(TextMeshProUGUI label)
        {
            label.fontSize = UiStyle.SmallSize;
            label.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
            label.color = UiStyle.MutedInk;
            label.characterSpacing = 2f;
            return label;
        }

        /// <summary>A hairline across the width, in the page's rule colour.</summary>
        public static Image Rule(Transform parent)
        {
            RectTransform rule = UiStyle.CreateRect("Rule", parent);
            Image line = UiStyle.AddFill(rule.gameObject, UiStyle.Daub);
            line.raycastTarget = false;
            UiStyle.Size(rule.gameObject, -1f, 1f);
            return line;
        }

        /// <summary>A row of fixed height whose children keep their own widths, left to right.</summary>
        public static RectTransform Row(Transform parent, string name, float height = RowHeight)
        {
            RectTransform row = UiStyle.CreateRect(name, parent);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Padding);
            run.childAlignment = TextAnchor.MiddleLeft;
            run.childForceExpandHeight = true;
            UiStyle.SizeWithText(row.gameObject, -1f, height);
            return row;
        }

        /// <summary>An icon slot of <paramref name="size"/>; it keeps its place with no art, so columns line up.</summary>
        public static Image Icon(Transform row, string name, float size = IconSize)
        {
            RectTransform slot = UiStyle.CreateRect(name, row);
            Image image = slot.gameObject.AddComponent<Image>();
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.color = Color.clear;
            UiStyle.Size(slot.gameObject, size, size);
            return image;
        }

        /// <summary>Shows <paramref name="sprite"/> in the slot tinted <paramref name="ink"/>, or an empty slot.</summary>
        public static void SetIcon(Image image, Sprite sprite, Color ink)
        {
            if (image.sprite != sprite) image.sprite = sprite;
            image.color = sprite != null ? ink : Color.clear;
        }

        /// <summary>
        /// A column of one line: <paramref name="width"/> wide (negative: it takes what is left), cut with an ellipsis
        /// rather than wrapped, so a long name never pushes its row taller than its neighbours. Put the whole text on
        /// its hover where it may be cut.
        /// </summary>
        public static TextMeshProUGUI Column(Transform row, string name, float width, int size, Color ink,
            FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
        {
            TextMeshProUGUI text = UiStyle.CreateText(name, row, size, ink, style);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.alignment = align;
            // A fixed column grows with the text size, so its words are not cut at 120%.
            LayoutElement element = UiStyle.SizeWithText(text.gameObject, width >= 0f ? width : -1f, -1f);
            if (width < 0f)
            {
                element.minWidth = 40f;
                element.flexibleWidth = 1f;
            }
            return text;
        }

        /// <summary>
        /// A heading that folds the group under it: a chevron glyph (<c>Expand</c> while folded, <c>Collapse</c> while
        /// open) and its words, tagged with <paramref name="lever"/>.
        /// </summary>
        public static Button Fold(Transform parent, string name, Lever lever, UnityAction act, out TextMeshProUGUI label, out Image chevron)
        {
            RectTransform head = UiStyle.CreateRect(name, parent);
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(head.gameObject, 0f, 2f);
            stack.padding.top = Mathf.RoundToInt(SectionGap);
            RectTransform row = Row(head, "Row", 22f);
            Button button = row.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            UiStyle.AddFill(row.gameObject, Color.clear);
            UiStyle.Voice(button);
            UiLever.Tag(button, lever);
            button.onClick.AddListener(act);
            chevron = Icon(row, "Chevron", 16f);
            label = Heading(UiStyle.CreateText("Label", row, UiStyle.SmallSize, UiStyle.MutedInk));
            label.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(label.gameObject, -1f, -1f).flexibleWidth = 1f;
            Rule(head);
            return button;
        }

        /// <summary>Points the fold's chevron down while open, right while folded.</summary>
        public static void SetFold(Image chevron, bool open) =>
            SetIcon(chevron, UiArt.Icon(UiArt.Actions, open ? "Collapse" : "Expand"), UiStyle.MutedInk);
    }
}
