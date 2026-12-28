using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// What the far map's pawn markers mean (<see cref="PawnMarks"/>): a swatch and a word for each, in a strip
    /// over the recenter button, shown only while the markers are (zoomed out past
    /// <see cref="PawnMarks.MarkViewSize"/>). Playtest 4 met the yellow markers with no idea they were the
    /// settlement's own people.
    /// </summary>
    public sealed class MarkLegend : MonoBehaviour
    {
        public const float Height = 28f;

        /// <summary>The marks explained, in the order shown, each with its word.</summary>
        public static readonly (PawnMark mark, string word)[] Entries =
        {
            (PawnMark.Citizen, "Our people"), // not player text: the handle; shown as legend.<mark>
            (PawnMark.Hostile, "Hostile"),
            (PawnMark.Downed, "Downed"),
            (PawnMark.Dead, "Dead"),
        };

        private readonly List<string> _words = new List<string>();

        /// <summary>The words on the strip, left to right.</summary>
        public IReadOnlyList<string> ShownWords => _words;

        /// <summary>Whether the legend belongs on screen at <paramref name="viewSize"/>: where the markers show.</summary>
        public static bool ShowsAt(float viewSize) => viewSize > PawnMarks.MarkViewSize;

        /// <summary>Builds the strip inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_words.Count > 0) return;
            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: false);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(inner.gameObject, UiStyle.Padding, UiStyle.Padding);
            run.childAlignment = TextAnchor.MiddleCenter;
            run.childForceExpandWidth = false;
            foreach ((PawnMark mark, string word) in Entries)
            {
                RectTransform swatch = UiStyle.CreateRect("Swatch_" + mark, inner);
                Image fill = swatch.gameObject.AddComponent<Image>();
                fill.color = PawnMarks.MarkColour(mark);
                fill.raycastTarget = false;
                // The map's markers have a dark trim (PawnMarks.TrimColour); the key shows it too.
                Outline trim = swatch.gameObject.AddComponent<Outline>();
                trim.effectColor = PawnMarks.TrimColour;
                trim.effectDistance = new Vector2(2f, -2f);
                UiStyle.Size(swatch.gameObject, 12f, 12f);
                TextMeshProUGUI text = UiStyle.CreateText("Word_" + mark, inner, UiStyle.SmallSize, UiStyle.Ink);
                text.text = Strings.Get("legend." + mark);
                _words.Add(text.text);
            }
        }
    }
}
