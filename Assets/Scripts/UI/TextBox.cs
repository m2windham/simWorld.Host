using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Grows a box pinned for text at 100% (a label, a button, a row of them) by the text-size setting
    /// (<see cref="UiStyle.TextScale"/>), so text drawn 20% bigger has a box 20% bigger and is never cut, wrapped into
    /// its neighbour or drawn blank. It reads the <see cref="LayoutElement"/> beside it, at the same priority, and
    /// offers that size times the scale; the layout takes the larger of the two. At 100% it offers nothing, so the
    /// layout is exactly the <see cref="LayoutElement"/>'s. Added by <see cref="UiStyle.SizeWithText"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TextBox : MonoBehaviour, ILayoutElement
    {
        private LayoutElement _element;

        private LayoutElement Element
        {
            get
            {
                if (_element == null) _element = GetComponent<LayoutElement>();
                return _element;
            }
        }

        /// <summary><paramref name="pinned"/> grown by <paramref name="scale"/>: -1 (nothing offered) when nothing is
        /// pinned or the text is not bigger than at 100%.</summary>
        public static float Grown(float pinned, float scale) => pinned < 0f || scale <= 1.0001f ? -1f : pinned * scale;

        private float Of(float pinned)
        {
            LayoutElement e = Element;
            if (e == null || !e.enabled || e.ignoreLayout) return -1f;
            return Grown(pinned, UiStyle.TextScale);
        }

        public float minWidth => Element == null ? -1f : Of(Element.minWidth);
        public float preferredWidth => Element == null ? -1f : Of(Element.preferredWidth);
        public float minHeight => Element == null ? -1f : Of(Element.minHeight);
        public float preferredHeight => Element == null ? -1f : Of(Element.preferredHeight);
        public float flexibleWidth => -1f;
        public float flexibleHeight => -1f;
        public int layoutPriority => Element == null ? 1 : Element.layoutPriority;

        public void CalculateLayoutInputHorizontal() { }
        public void CalculateLayoutInputVertical() { }

        private void OnEnable()
        {
            UiStyle.TextScaleChanged += Relayout;
            Relayout();
        }

        private void OnDisable()
        {
            UiStyle.TextScaleChanged -= Relayout;
            Relayout();
        }

        /// <summary>Asks the layout this box sits in to run again (the scale changed).</summary>
        public void Relayout()
        {
            if (transform is RectTransform rect) LayoutRebuilder.MarkLayoutForRebuild(rect);
        }
    }
}
