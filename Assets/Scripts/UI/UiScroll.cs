using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// A clipped, scrolling list for the register screens, built the way <see cref="StyledEdictPanel"/> builds
    /// its rows' view: the view takes whatever height its parent stack leaves (flexible), clips to it, and the
    /// content hangs from its top at its own preferred size. Flat and angular: clamped, no elastic overshoot,
    /// a thin timber bar that hides when everything fits.
    /// </summary>
    public static class UiScroll
    {
        private const float WheelStep = 48f;
        private const float BarWidth = 6f;
        private const float BarGap = 4f;

        /// <summary>Adds the view under <paramref name="parent"/> and returns the content rect to put rows in.
        /// <paramref name="horizontal"/> also lets the content run wider than the view (the work grid).</summary>
        public static RectTransform Create(Transform parent, bool horizontal, float padding, float spacing)
        {
            RectTransform view = UiStyle.CreateRect("RowsView", parent);
            // Its own fill: a ScrollRect only hears the wheel and a drag over a raycast target.
            UiStyle.AddFill(view.gameObject, UiStyle.PanelFill);
            view.gameObject.AddComponent<RectMask2D>();
            UiStyle.Size(view.gameObject, -1f, -1f).flexibleHeight = 1f;

            RectTransform content = UiStyle.CreateRect("Rows", view);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = horizontal ? new Vector2(0f, 1f) : Vector2.one;
            content.pivot = new Vector2(0f, 1f);
            content.sizeDelta = Vector2.zero;
            content.offsetMax = new Vector2(horizontal ? 0f : -(BarWidth + BarGap), 0f);
            UiStyle.AddVerticalStack(content.gameObject, padding, spacing);
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            if (horizontal) fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.horizontal = horizontal;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = WheelStep;
            scroll.verticalScrollbar = CreateBar(view, vertical: true);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            if (horizontal)
            {
                scroll.horizontalScrollbar = CreateBar(view, vertical: false);
                scroll.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            }
            return content;
        }

        /// <summary>The thin bar at <paramref name="view"/>'s right (or bottom) edge, for a ScrollRect built elsewhere
        /// (<see cref="AffairsStack"/>).</summary>
        public static Scrollbar CreateBar(RectTransform view, bool vertical)
        {
            RectTransform track = UiStyle.CreateRect(vertical ? "Scrollbar" : "HScrollbar", view);
            track.anchorMin = vertical ? new Vector2(1f, 0f) : Vector2.zero;
            track.anchorMax = vertical ? Vector2.one : new Vector2(1f, 0f);
            track.pivot = vertical ? new Vector2(1f, 0.5f) : new Vector2(0.5f, 0f);
            track.sizeDelta = vertical ? new Vector2(BarWidth, 0f) : new Vector2(0f, BarWidth);
            track.anchoredPosition = Vector2.zero;
            UiStyle.AddFill(track.gameObject, UiStyle.Daub);

            RectTransform handle = UiStyle.CreateRect("Handle", track);
            handle.offsetMin = Vector2.zero;
            handle.offsetMax = Vector2.zero;
            Image fill = UiStyle.AddFill(handle.gameObject, UiStyle.Trim);

            Scrollbar bar = track.gameObject.AddComponent<Scrollbar>();
            bar.direction = vertical ? Scrollbar.Direction.BottomToTop : Scrollbar.Direction.LeftToRight;
            bar.handleRect = handle;
            bar.targetGraphic = fill;
            bar.transition = Selectable.Transition.None;
            return bar;
        }
    }
}
