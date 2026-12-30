using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The text-size setting (<see cref="DisplayOptions.TextScale"/>) over every label under this canvas. Panels set
    /// their sizes from <see cref="UiStyle"/>'s fixed sizes, some on every redraw, so this keeps each label's own size as
    /// its base and draws it at base times the scale: a size a panel sets later becomes the new base. It runs in
    /// <c>LateUpdate</c>, after every panel has drawn and before the canvas renders, so a label a panel has just reset
    /// never shows at its unscaled size; and only while the scale is not 100%, so the default costs nothing. Labels that
    /// size themselves (auto-size) are left alone.
    ///
    /// <para/><b>Boxes grow with the text.</b> The scale is published as <see cref="UiStyle.TextScale"/>, and the chrome
    /// sized for text at 100% lays itself out again by it (<see cref="UiStyle.TextScaleChanged"/>,
    /// <see cref="TextBox"/>). Before that (the DougPC check of PR 87, 2026-12-27) only the text grew: at 110% the
    /// town's name and era went blank, because a label that cuts what does not fit (ellipsis or truncate) draws
    /// nothing at all once its one line is taller than its box.
    ///
    /// <para/><b>And never draws blank.</b> A cutting label whose box does not grow with its text (a pinned height, a
    /// row's height, a fixed rect) grows only as far as one line still fits that box, and never below its own size
    /// (<see cref="FitSize"/>): smaller than asked where a box was missed, but always there.
    /// </summary>
    public sealed class TextScaler : MonoBehaviour
    {
        private struct Drawn
        {
            public float Base;
            public float Applied;
        }

        private readonly Dictionary<TMP_Text, Drawn> _drawn = new Dictionary<TMP_Text, Drawn>();
        private readonly List<TMP_Text> _found = new List<TMP_Text>(1024);
        private readonly List<TMP_Text> _gone = new List<TMP_Text>();
        private float _scale = 1f;

        public float Scale => _scale;

        /// <summary>The size a label of <paramref name="baseSize"/> is drawn at under <paramref name="scale"/>, to a tenth.</summary>
        public static float Scaled(float baseSize, float scale) => (float)System.Math.Round(baseSize * scale * 10f) / 10f;

        /// <summary>
        /// The base size of a label now <paramref name="current"/> that this last drew at <paramref name="applied"/>
        /// from <paramref name="lastBase"/>: unchanged when it still shows what this set, else what a panel set since.
        /// </summary>
        public static float BaseOf(float current, float lastBase, float applied) =>
            System.Math.Abs(current - applied) < 0.05f ? lastBase : current;

        /// <summary>
        /// The size a cutting label of <paramref name="baseSize"/>, asked to draw at <paramref name="scaled"/>, may take
        /// in a box <paramref name="room"/> tall when one line is <paramref name="lineRatio"/> times its size: the
        /// largest whose line fits, between its base and the scaled size, to a tenth and rounded down so it fits.
        /// No room known (zero, negative or infinite) asks nothing of it.
        /// </summary>
        public static float FitSize(float baseSize, float scaled, float room, float lineRatio)
        {
            if (room <= 0f || float.IsInfinity(room) || float.IsNaN(room) || lineRatio <= 0f) return scaled;
            float fits = (float)System.Math.Floor(room / lineRatio * 10f + 1e-3f) / 10f;
            if (fits >= scaled) return scaled;
            return fits > baseSize ? fits : baseSize;
        }

        public void SetScale(float scale)
        {
            scale = Mathf.Clamp(scale, 0.5f, 2f);
            if (Mathf.Approximately(scale, _scale) && _drawn.Count > 0) return;
            _scale = scale;
            // The chrome lays itself out for the new size first, so the boxes are there for the text.
            UiStyle.SetTextScale(scale);
            Walk();
            if (Mathf.Approximately(scale, 1f)) _drawn.Clear(); // back at 100%: every label is at its base again
        }

        private void LateUpdate()
        {
            if (Mathf.Approximately(_scale, 1f)) return; // at 100% every label is at its own size already
            Walk();
        }

        /// <summary>Brings every label under the canvas to its base size times the scale. Public for a test.</summary>
        public void Walk()
        {
            GetComponentsInChildren(true, _found);
            foreach (TMP_Text text in _found)
            {
                if (text == null || text.enableAutoSizing) continue;
                float baseSize = _drawn.TryGetValue(text, out Drawn last)
                    ? BaseOf(text.fontSize, last.Base, last.Applied)
                    : text.fontSize;
                float size = Scaled(baseSize, _scale);
                if (_scale > 1f && Cuts(text) && text.isActiveAndEnabled)
                    size = FitSize(baseSize, size, RoomFor(text), UiStyle.LineRatio(text.font));
                _drawn[text] = new Drawn { Base = baseSize, Applied = size };
                if (!Mathf.Approximately(text.fontSize, size)) text.fontSize = size;
            }
            // Labels destroyed since (a page rebuilt its rows) leave the table.
            _gone.Clear();
            foreach (TMP_Text text in _drawn.Keys) if (text == null) _gone.Add(text);
            foreach (TMP_Text text in _gone) _drawn.Remove(text);
        }

        /// <summary>Whether <paramref name="text"/> cuts what does not fit its box, and so draws nothing when its first
        /// line does not fit.</summary>
        public static bool Cuts(TMP_Text text) =>
            text.overflowMode == TextOverflowModes.Ellipsis || text.overflowMode == TextOverflowModes.Truncate;

        /// <summary>
        /// The height <paramref name="text"/>'s box gives its lines, when that box does not follow the text: its pinned
        /// height, the height of the row it sits in, or its own fixed rect. Infinity when the box grows with the text
        /// (a stack that sizes it by its own height), so nothing holds it back.
        /// </summary>
        public static float RoomFor(TMP_Text text)
        {
            var rect = (RectTransform)text.transform;
            float margins = text.margin.y + text.margin.w;
            var parent = rect.parent as RectTransform;
            LayoutGroup group = parent != null ? parent.GetComponent<LayoutGroup>() : null;
            LayoutElement own = text.GetComponent<LayoutElement>();
            bool ignored = own != null && own.ignoreLayout;
            if (group == null || !group.enabled || ignored)
                return rect.rect.height - margins; // a fixed rect, laid out by hand
            bool pinned = own != null && own.enabled && own.preferredHeight >= 0f;
            if (pinned) return LayoutUtility.GetPreferredHeight(rect) - margins;
            if (group is HorizontalLayoutGroup row && row.childControlHeight)
            {
                // As tall as its row, when the row's own height is set apart from what it holds.
                if (FollowsContent(parent)) return float.PositiveInfinity;
                return parent.rect.height - row.padding.vertical - margins;
            }
            if (group is VerticalLayoutGroup stack && stack.childControlHeight)
                return float.PositiveInfinity; // the stack sizes it by its own height
            return rect.rect.height - margins;
        }

        /// <summary>Whether <paramref name="box"/>'s height comes from what it holds: fitted to its content, or sized by
        /// a stack above it with nothing pinning it.</summary>
        public static bool FollowsContent(RectTransform box)
        {
            ContentSizeFitter fitter = box.GetComponent<ContentSizeFitter>();
            if (fitter != null && fitter.enabled && fitter.verticalFit != ContentSizeFitter.FitMode.Unconstrained) return true;
            LayoutElement own = box.GetComponent<LayoutElement>();
            if (own != null && own.enabled && !own.ignoreLayout && own.preferredHeight >= 0f) return false;
            var up = box.parent as RectTransform;
            HorizontalOrVerticalLayoutGroup group = up != null ? up.GetComponent<HorizontalOrVerticalLayoutGroup>() : null;
            return group != null && group.enabled && group.childControlHeight && (own == null || !own.ignoreLayout);
        }
    }
}
