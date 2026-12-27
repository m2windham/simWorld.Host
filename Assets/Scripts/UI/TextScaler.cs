using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The text-size setting (<see cref="DisplayOptions.TextScale"/>) over every label under this canvas. Panels set
    /// their sizes from <see cref="UiStyle"/>'s fixed sizes, some on every redraw, so this keeps each label's own size as
    /// its base and draws it at base times the scale: a size a panel sets later becomes the new base. It runs in
    /// <c>LateUpdate</c>, after every panel has drawn and before the canvas renders, so a label a panel has just reset
    /// never shows at its unscaled size; and only while the scale is not 100%, so the default costs nothing. Labels that
    /// size themselves (auto-size) are left alone.
    /// </summary>
    public sealed class TextScaler : MonoBehaviour
    {
        private readonly Dictionary<TMP_Text, float> _base = new Dictionary<TMP_Text, float>();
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

        public void SetScale(float scale)
        {
            scale = Mathf.Clamp(scale, 0.5f, 2f);
            if (Mathf.Approximately(scale, _scale) && _base.Count > 0) return;
            _scale = scale;
            Walk();
            if (Mathf.Approximately(scale, 1f)) _base.Clear(); // back at 100%: every label is at its base again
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
                float applied;
                float baseSize;
                if (_base.TryGetValue(text, out float lastBase))
                {
                    applied = Scaled(lastBase, _lastScale);
                    baseSize = BaseOf(text.fontSize, lastBase, applied);
                }
                else
                {
                    baseSize = text.fontSize;
                }
                _base[text] = baseSize;
                float size = Scaled(baseSize, _scale);
                if (!Mathf.Approximately(text.fontSize, size)) text.fontSize = size;
            }
            _lastScale = _scale;
            // Labels destroyed since (a page rebuilt its rows) leave the table.
            _gone.Clear();
            foreach (TMP_Text text in _base.Keys) if (text == null) _gone.Add(text);
            foreach (TMP_Text text in _gone) _base.Remove(text);
        }

        private float _lastScale = 1f;
    }
}
