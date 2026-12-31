using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Where the town's choice cards stand (<see cref="EndingOffer"/>, <see cref="GreatWorkCard"/>, <see cref="OutlawCard"/>):
    /// a column on the right of the map, left of the alert chips and the stock card, that fits in the space its
    /// neighbours leave it. It starts under the top cards, or under the decision card, the research notice and the
    /// first steps where they reach over it; it ends over the stock card and the dock; and when its cards are taller
    /// than that space, it scrolls, a thin bar at its edge saying so. A city builder's side column of notices does the
    /// same: it never covers the buttons beside it.
    ///
    /// <para/>The owner's DougPC check of PR 88 (2026-12-30): at 1280x720 with text 120% and interface 125%, four cards
    /// covered "Pick research" and the stock card and ran off the bottom over the dock; at 1920x1080 they overlapped the
    /// stock card's left edge.
    /// </summary>
    public sealed class AffairsStack
    {
        /// <summary>The scroll bar's width and its gap from the cards.</summary>
        public const float BarWidth = 6f;
        public const float BarGap = 4f;

        /// <summary>The gap kept from every neighbour and from the screen's edges.</summary>
        public const float Margin = 8f;

        /// <summary>The column's width: a card and the bar beside it.</summary>
        public const float ViewWidth = AffairsUi.Width + BarGap + BarWidth;

        private const float WheelStep = 48f;

        private readonly RectTransform _view;
        private readonly RectTransform _cards;
        private readonly Vector3[] _corners = new Vector3[4];
        private readonly List<Rect> _rects = new List<Rect>();

        /// <summary>The column on the map: clipped, positioned, as tall as its cards or the room, whichever is less.</summary>
        public RectTransform View => _view;

        /// <summary>Where the cards go: a stack hung from the column's top at its own height.</summary>
        public RectTransform Cards => _cards;

        /// <summary>The column's scrolling, for a test to read.</summary>
        public ScrollRect Scroll { get; }

        /// <summary>The room the column was last given, in canvas units (0 when none).</summary>
        public float Room { get; private set; }

        private AffairsStack(RectTransform view, RectTransform cards, ScrollRect scroll)
        {
            _view = view;
            _cards = cards;
            Scroll = scroll;
        }

        /// <summary>Builds the column under <paramref name="canvas"/>, at its top right.</summary>
        public static AffairsStack Create(Transform canvas)
        {
            RectTransform view = UiStyle.CreateRect("TownAffairs", canvas);
            view.anchorMin = view.anchorMax = new Vector2(1f, 1f);
            view.pivot = new Vector2(1f, 1f);
            view.sizeDelta = new Vector2(ViewWidth, 0f);
            // Clipped, and no fill of its own: the gaps between cards let clicks through to the map, and the wheel
            // over a card reaches the scroll from the card's own frame.
            view.gameObject.AddComponent<RectMask2D>();

            RectTransform cards = UiStyle.CreateRect("Cards", view);
            cards.anchorMin = new Vector2(0f, 1f);
            cards.anchorMax = Vector2.one;
            cards.pivot = new Vector2(0f, 1f);
            cards.sizeDelta = Vector2.zero;
            cards.offsetMax = new Vector2(-(BarWidth + BarGap), 0f);
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(cards.gameObject, 0f, UiStyle.Spacing * 2f);
            stack.childControlHeight = true;
            stack.childForceExpandHeight = false;
            cards.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = cards;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = WheelStep;
            scroll.verticalScrollbar = UiScroll.CreateBar(view, vertical: true);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return new AffairsStack(view, cards, scroll);
        }

        /// <summary>
        /// The free span for a column from <paramref name="left"/> to <paramref name="right"/> on a canvas
        /// <paramref name="canvas"/> (all in the same space, y up), starting no higher than <paramref name="minTop"/> under
        /// the canvas's top: every neighbour it would overlap side to side pushes its top down (one in the canvas's upper
        /// half) or its bottom up (one in the lower half), with <see cref="Margin"/> kept from each. Returns the free
        /// span's top and bottom edges. Pure.
        /// </summary>
        public static Vector2 FreeSpan(Rect canvas, float left, float right, float minTop, IReadOnlyList<Rect> neighbours)
        {
            float top = canvas.yMax - minTop;
            float bottom = canvas.yMin + Margin;
            float middle = canvas.center.y;
            for (int i = 0; i < neighbours.Count; i++)
            {
                Rect n = neighbours[i];
                if (n.width <= 0f || n.height <= 0f) continue;
                if (n.xMax <= left + 0.5f || n.xMin >= right - 0.5f) continue;
                if (n.center.y >= middle) top = Mathf.Min(top, n.yMin - Margin);
                else bottom = Mathf.Max(bottom, n.yMax + Margin);
            }
            return new Vector2(top, bottom);
        }

        /// <summary>
        /// Puts the column <paramref name="right"/> in from the canvas's right edge, in the room its
        /// <paramref name="neighbours"/> leave it under <paramref name="minTop"/>, and makes it as tall as its cards or
        /// the room, whichever is less (the rest scrolls). Hidden neighbours are skipped. Cheap: corners and sizes, no
        /// layout pass; run it every frame.
        /// </summary>
        public void Place(RectTransform canvas, float right, float minTop, IReadOnlyList<RectTransform> neighbours)
        {
            Rect space = canvas.rect;
            List<Rect> rects = _rects;
            rects.Clear();
            for (int i = 0; i < neighbours.Count; i++)
            {
                RectTransform n = neighbours[i];
                if (n == null || !n.gameObject.activeInHierarchy) continue;
                rects.Add(RectIn(canvas, n));
            }
            float xMax = space.xMax - right;
            Vector2 span = FreeSpan(space, xMax - ViewWidth, xMax, minTop, rects);
            Room = Mathf.Max(0f, span.x - span.y);
            float height = Mathf.Min(_cards.rect.height, Room);
            var position = new Vector2(-right, span.x - space.yMax);
            if (_view.anchoredPosition != position) _view.anchoredPosition = position;
            var size = new Vector2(ViewWidth, height);
            if (_view.sizeDelta != size) _view.sizeDelta = size;
            // Clamped scrolling only settles on a drag or the wheel: a column that just grew keeps its cards in view.
            if (_cards.rect.height <= height + 0.5f && _cards.anchoredPosition.y != 0f) _cards.anchoredPosition = Vector2.zero;
        }

        /// <summary>The cards' stack laid out now (after a card shows or hides), so its height is current.</summary>
        public void Rebuild() => LayoutRebuilder.ForceRebuildLayoutImmediate(_cards);

        private Rect RectIn(RectTransform space, RectTransform panel)
        {
            panel.GetWorldCorners(_corners);
            Vector3 min = space.InverseTransformPoint(_corners[0]);
            Vector3 max = space.InverseTransformPoint(_corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
