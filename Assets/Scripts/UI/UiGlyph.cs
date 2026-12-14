using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// A white glyph on a button made by <see cref="UiStyle.CreateButton"/>, tinted to the button's ink, in place of
    /// its word (UI round 2 of the text cleanup). The word stays on the button, hidden, so a glyph that is missing
    /// leaves the button readable, and the button's tooltip says what it does.
    /// </summary>
    public static class UiGlyph
    {
        /// <summary>Puts <paramref name="sprite"/> on <paramref name="button"/>, <paramref name="inset"/> in from its
        /// face, and hides <paramref name="label"/> while there is one. Null clears it and shows the word again.
        /// Calling again swaps the picture (a pause button that turns into play).</summary>
        public static Image Set(Button button, TextMeshProUGUI label, Sprite sprite, Color ink, float inset = 5f)
        {
            if (button == null) return null;
            Transform face = label != null ? label.transform.parent : button.transform;
            Transform found = face.Find("Glyph");
            Image glyph = found != null ? found.GetComponent<Image>() : null;
            if (glyph == null && sprite != null)
            {
                RectTransform rect = UiStyle.CreateRect("Glyph", face);
                UiStyle.Stretch(rect, inset);
                glyph = rect.gameObject.AddComponent<Image>();
                glyph.raycastTarget = false;
                glyph.preserveAspect = true;
            }
            if (glyph != null)
            {
                glyph.sprite = sprite;
                glyph.color = ink;
                glyph.gameObject.SetActive(sprite != null);
            }
            if (label != null) label.enabled = sprite == null;
            return glyph;
        }

        /// <summary>The glyph drawn on <paramref name="button"/>, or null when it shows its word.</summary>
        public static Sprite Of(Button button)
        {
            if (button == null) return null;
            foreach (Image image in button.GetComponentsInChildren<Image>(false))
                if (image.name == "Glyph") return image.sprite;
            return null;
        }
    }
}
