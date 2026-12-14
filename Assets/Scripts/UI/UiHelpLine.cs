using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// A panel's standing explanation, cut to one short line with the usual "i in a circle" before it; the whole
    /// explanation is on the line's hover (UI round 2, batch 4). The player reads the short line every time and the long
    /// one once, which is how a form's help icon works: it is there when wanted and out of the way after.
    /// </summary>
    public static class UiHelpLine
    {
        public const float MarkSize = 14f;

        /// <summary>A run under <paramref name="parent"/> named <paramref name="name"/>: the info mark, then
        /// <paramref name="shortText"/>; <paramref name="fullText"/> on its hover. Returns the short line's label.</summary>
        public static TextMeshProUGUI Create(string name, Transform parent, string shortText, string fullText, Color ink,
            FontStyles style = FontStyles.Normal)
        {
            RectTransform run = UiStyle.CreateRect(name, parent);
            UiStyle.AddHorizontalRun(run.gameObject, 0f, 4f);
            Sprite info = UiArt.Icon(UiArt.Actions, "Info");
            if (info != null)
            {
                RectTransform mark = UiStyle.CreateRect("Info", run);
                Image image = mark.gameObject.AddComponent<Image>();
                image.sprite = info;
                image.color = ink;
                image.raycastTarget = false;
                image.preserveAspect = true;
                UiStyle.Size(mark.gameObject, MarkSize, MarkSize);
            }
            TextMeshProUGUI text = UiStyle.CreateText("Text", run, UiStyle.SmallSize, ink, style);
            text.text = shortText;
            LayoutElement fill = text.gameObject.AddComponent<LayoutElement>();
            fill.flexibleWidth = 1f;
            UiTip.Set(run, fullText);
            return text;
        }

        /// <summary>The whole explanation on the line that <paramref name="text"/> is the short form of.</summary>
        public static string TipOf(TextMeshProUGUI text) => text != null ? UiTip.Of(text.transform.parent) : null;

        /// <summary>Whether the line shows its info mark.</summary>
        public static bool HasMark(TextMeshProUGUI text)
        {
            if (text == null) return false;
            Transform mark = text.transform.parent.Find("Info");
            return mark != null && mark.gameObject.activeSelf && mark.GetComponent<Image>().sprite != null;
        }
    }
}
