using System.Collections.Generic;
using System.Globalization;
using SimWorld.Alerts;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The alerts readout (RimWorld: the alerts at the right of the screen): since the dusk round (2026-12-06,
    /// B3 "Nightwatch") a stack of small dark chips down the right edge, one per alert up on the focused settlement
    /// (<see cref="GodViewSnapshot.Alerts"/>), in the core's order, which is highest priority first. Each leads with
    /// a coloured dot: red for critical, the accent for high, muted for the rest. The label is the core's; a click
    /// opens its explanation, verbatim, beside the stack to its left, and a second click closes it. Chips that do
    /// not fit the stack's height are counted in a last "+N more" chip. With no alert up
    /// the strip is not on screen at all. Each chip leads with its alert's icon
    /// (<c>Icons/Alerts/&lt;AlertView.DefName&gt;</c>) where there is one; the label alone where not.
    ///
    /// <para/><b>Nothing moves under the pointer.</b> While the pointer is over the strip or its open
    /// explanation, a refresh is held back (<see cref="Holding"/>) and drawn once the pointer leaves, so a chip
    /// cannot vanish or swap places as it is clicked. When the strip does go, a click in the place it was in
    /// the next <see cref="ClickGraceSeconds"/> is swallowed (<see cref="SwallowsClick"/>), not passed to the map.
    /// The explanation closes on Escape and on a click on the map (<see cref="Collapse"/>).
    ///
    /// <para/><b>Conditions follow the urgent alerts.</b> A drought or a heat wave in force
    /// (<see cref="GodViewSnapshot.Conditions"/>) is a chip of its own, in plank brown, with how long it has left
    /// (<see cref="ConditionLine.TimeLeftLabel"/>); a click opens the core's description. They lived on the status
    /// bar until playtest 3, where a long one cut the date and the speed off it. They drew first of all until the UX
    /// review of 2026-12-22, which found a season-long drought sitting above "Citizen needs rescue": the order is
    /// now critical alerts, high ones, conditions, then the rest (<see cref="ChipOrder"/>).
    ///
    /// <para/><b>Critical stands out.</b> A critical chip carries a red bar down its left edge and a red-tinted fill
    /// (<see cref="CriticalFill"/>), so it reads as danger before its words are read, as a real warning light does.
    ///
    /// <para/><b>Labels stay readable.</b> A label that does not fit at <see cref="UiStyle.SmallSize"/> drops to
    /// <see cref="MinLabelSize"/> and, if still too long, wraps to two lines on a taller chip
    /// (<see cref="LabelFit"/>); it never shrinks below <see cref="MinLabelSize"/> (it went to 11 px before).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AlertsStrip : MonoBehaviour
    {
        /// <summary>One chip's height.</summary>
        public const float Height = 30f;

        /// <summary>A chip whose label wraps to two lines.</summary>
        public const float TallHeight = 42f;

        /// <summary>The width of the bar down a critical chip's left edge.</summary>
        public const float EdgeWidth = 4f;

        /// <summary>The stack's width: every chip, a condition's included.</summary>
        public const float ChipWidth = 210f;

        /// <summary>The explanation's width, hung left of the stack.</summary>
        public const float ExplanationWidth = 320f;
        private const float DotSize = 10f;

        private const float ChipIcon = 24f;

        /// <summary>The smallest a chip's label goes; past that it wraps to two lines instead.</summary>
        public const int MinLabelSize = 14;

        /// <summary>The room a chip's label has: the chip less its icon well and the right margin.</summary>
        public const float LabelRoom = ChipWidth - ChipIcon - 10f;

        /// <summary>Where conditions fall among the alerts' ranks (<see cref="Rank"/>): after critical and high.</summary>
        private const int ConditionRank = 2;
        private const int Ranks = 4;

        private readonly List<Chip> _chips = new List<Chip>();
        private readonly List<string> _shown = new List<string>();
        private readonly List<string> _shownIcons = new List<string>();

        /// <summary>For each chip on screen, its icon's sprite name or null for a text-only chip.</summary>
        public IReadOnlyList<string> ShownIcons => _shownIcons;
        private readonly List<AlertView> _current = new List<AlertView>();
        private readonly List<ConditionLine> _conditions = new List<ConditionLine>();
        private readonly List<AlertPriority> _priorities = new List<AlertPriority>();
        private readonly List<(bool condition, int index)> _order = new List<(bool condition, int index)>();
        private readonly List<float> _heights = new List<float>();
        private IReadOnlyList<ConditionLine> _heldConditions;

        /// <summary>A condition chip's handle, kept apart from alert defNames.</summary>
        public const string ConditionPrefix = "Condition:";
        private RectTransform _run;
        private GameObject _morePanel;
        private TextMeshProUGUI _more;
        private GameObject _detail;
        private TextMeshProUGUI _detailText;
        private string _expanded;
        private int? _tile;
        private RectTransform _culpritRun;
        private readonly List<Button> _culprits = new List<Button>();
        private readonly List<string> _shownCulprits = new List<string>();
        private readonly List<int> _culpritIds = new List<int>();
        private System.Action<int> _open;
        private System.Func<JumpSpot, bool> _look;
        private readonly List<Button> _looks = new List<Button>();
        private readonly List<JumpSpot> _lookSpots = new List<JumpSpot>();
        private readonly List<string> _shownLooks = new List<string>();
        private int _sizeTile = int.MinValue;
        private int _sizeX, _sizeZ;
        private IReadOnlyList<AlertView> _heldAlerts;
        private int? _heldTile;
        private bool _hasHeld;
        private Rect _lastScreenRect;
        private float _hiddenAt = float.NegativeInfinity;

        /// <summary>How long after the strip goes a click where it was is still the strip's.</summary>
        public const float ClickGraceSeconds = 0.4f;

        /// <summary>Whether the pointer is on the strip, so <see cref="Render"/> holds the chips where they are.
        /// Set each frame by the shell from the pointer; a test sets it directly.</summary>
        public bool Holding { get; set; }

        /// <summary>Names on the culprit buttons under the open explanation.</summary>
        public IReadOnlyList<string> ShownCulprits => _shownCulprits;

        /// <summary>What a culprit button does: the shell opens that citizen's <see cref="CitizenPanel"/>.</summary>
        public void Bind(System.Action<int> open) => _open = open;

        /// <summary>What a "Look west" button does: the shell pans the camera to the place, as a letter's "Jump to".</summary>
        public void BindLook(System.Func<JumpSpot, bool> look) => _look = look;

        /// <summary>Words on the look buttons under the open explanation ("Look west").</summary>
        public IReadOnlyList<string> ShownLooks => _shownLooks;

        /// <summary>The chips as drawn, by label.</summary>
        public IReadOnlyList<string> ShownChips => _shown;

        public string ShownMore => _morePanel != null && _morePanel.activeSelf ? _more.text : null;

        public string ShownExplanation => _detail != null && _detail.activeSelf ? _detailText.text : null;

        // ---- the view model ----

        /// <summary>The alerts up on <paramref name="tile"/>'s map, in the core's order. None with no tile.</summary>
        public static List<AlertView> ForSettlement(IReadOnlyList<AlertView> alerts, int? tile)
        {
            var mine = new List<AlertView>();
            if (!tile.HasValue) return mine;
            foreach (AlertView a in alerts) if (a.SettlementTile == tile.Value) mine.Add(a);
            return mine;
        }

        /// <summary>A condition's chip: its label and how long it has left, "Drought · 4.9 days".</summary>
        public static string ConditionChipText(ConditionLine c) => c.Label + "  ·  " + c.TimeLeftLabel;

        /// <summary>A condition's explanation: the core's description and how long it has left.</summary>
        public static string ConditionExplanation(ConditionLine c)
        {
            string left = c.Permanent ? Strings.Get("alerts.permanent") : Strings.Format("alerts.timeLeft", c.TimeLeftLabel);
            return string.IsNullOrEmpty(c.Description) ? c.Label + ". " + left : c.Label + ": " + c.Description + "\n" + left;
        }

        /// <summary>Fill and ink for a chip of <paramref name="priority"/>.</summary>
        public static (Color fill, Color ink) Colours(AlertPriority priority)
        {
            switch (priority)
            {
                case AlertPriority.Critical: return (UiStyle.CardBad, UiStyle.CardInk);
                case AlertPriority.High: return (UiStyle.Accent, UiStyle.CardInk);
                default: return (UiStyle.CardMuted, UiStyle.CardInk);
            }
        }

        /// <summary>The fill of a critical chip: the card's own fill, tinted toward the danger colour.</summary>
        public static Color CriticalFill => Color.Lerp(UiStyle.CardFill, UiStyle.CardBad, 0.28f);

        /// <summary>Where an alert of <paramref name="priority"/> stands in the strip: critical 0, high 1, the rest
        /// after the conditions (<see cref="ConditionRank"/>).</summary>
        public static int Rank(AlertPriority priority) =>
            priority == AlertPriority.Critical ? 0 : priority == AlertPriority.High ? 1 : ConditionRank + 1;

        /// <summary>
        /// The order chips are drawn in: critical alerts, then high ones, then the conditions in force, then the rest.
        /// Within a rank the core's own order stands. Each entry is a condition's index or an alert's, into the lists
        /// given (<paramref name="alerts"/> as their priorities).
        /// </summary>
        public static List<(bool condition, int index)> ChipOrder(IReadOnlyList<AlertPriority> alerts, int conditions)
        {
            var order = new List<(bool condition, int index)>();
            ChipOrder(alerts, conditions, order);
            return order;
        }

        private static void ChipOrder(IReadOnlyList<AlertPriority> alerts, int conditions, List<(bool condition, int index)> into)
        {
            into.Clear();
            for (int rank = 0; rank < Ranks; rank++)
            {
                if (rank == ConditionRank)
                {
                    for (int j = 0; j < conditions; j++) into.Add((true, j));
                    continue;
                }
                for (int i = 0; i < alerts.Count; i++) if (Rank(alerts[i]) == rank) into.Add((false, i));
            }
        }

        /// <summary>How a label of <paramref name="widthAtSmall"/> (its one-line width at <see cref="UiStyle.SmallSize"/>)
        /// fits <paramref name="room"/>: at full size if it can, else at <see cref="MinLabelSize"/> on one line, else at
        /// <see cref="MinLabelSize"/> on two lines. Never smaller.</summary>
        public static (int size, bool twoLines) LabelFit(float widthAtSmall, float room)
        {
            if (widthAtSmall <= room) return (UiStyle.SmallSize, false);
            if (widthAtSmall * MinLabelSize / UiStyle.SmallSize <= room) return (MinLabelSize, false);
            return (MinLabelSize, true);
        }

        /// <summary>How many of the first chips, of <paramref name="heights"/> each in drawing order, fit in
        /// <paramref name="height"/> out of <paramref name="total"/> to show, keeping room for a <see cref="Height"/>-tall
        /// "+N more" chip whenever not all <paramref name="total"/> are drawn. At least one.</summary>
        public static int FittingHeights(float height, IReadOnlyList<float> heights, int total)
        {
            if (heights.Count >= total)
            {
                float all = 0f;
                for (int i = 0; i < heights.Count; i++) all += heights[i] + (i > 0 ? UiStyle.Spacing : 0f);
                if (all <= height) return heights.Count;
            }
            int fit = 0;
            float used = Height; // the "+N more" chip
            for (int i = 0; i < heights.Count; i++)
            {
                used += UiStyle.Spacing + heights[i];
                if (used > height) break;
                fit++;
            }
            return Mathf.Max(1, fit);
        }

        /// <summary>How many chips of <see cref="ChipWidth"/> fit in <paramref name="width"/>, keeping room for
        /// the "+N more" chip when <paramref name="count"/> do not all fit.</summary>
        public static int Fitting(float height, int count)
        {
            int fit = Mathf.Max(1, Mathf.FloorToInt((height + UiStyle.Spacing) / (Height + UiStyle.Spacing)));
            return count <= fit ? count : Mathf.Max(0, fit - 1);
        }

        // ---- the strip ----

        public void Build()
        {
            if (_run != null) return;

            _run = UiStyle.CreateRect("Chips", transform);
            UiStyle.Stretch(_run, 0f);
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(_run.gameObject, 0f, UiStyle.Spacing);
            stack.childAlignment = TextAnchor.UpperRight;
            stack.childForceExpandHeight = false;

            RectTransform moreOuter = UiStyle.CreateRect("More", _run);
            UiStyle.DecorateCard(moreOuter.gameObject, fitContent: false);
            UiStyle.Size(moreOuter.gameObject, ChipWidth, Height);
            _more = UiStyle.CreateText("Text", moreOuter, UiStyle.SmallSize, UiStyle.CardMuted, FontStyles.Bold);
            _more.alignment = TextAlignmentOptions.Center;
            UiStyle.Stretch((RectTransform)_more.transform, 0f);
            _morePanel = moreOuter.gameObject;
            _morePanel.SetActive(false);

            // The explanation hangs left of the stack, level with its top, as tall as its text.
            RectTransform detail = UiStyle.CreateRect("Explanation", transform);
            detail.anchorMin = detail.anchorMax = new Vector2(0f, 1f);
            detail.pivot = new Vector2(1f, 1f);
            detail.anchoredPosition = new Vector2(-UiStyle.Spacing, 0f);
            detail.sizeDelta = new Vector2(ExplanationWidth, 0f);
            UiStyle.DecorateCard(detail.gameObject, fitContent: true);
            RectTransform inner = detail;
            _detailText = UiStyle.CreateText("Text", inner, UiStyle.SmallSize, UiStyle.CardInk);
            // Who the alert is about, each a button to their detail: "find out what is weighing on them".
            _culpritRun = UiStyle.CreateRect("Culprits", inner);
            UiStyle.AddHorizontalRun(_culpritRun.gameObject, 0f, UiStyle.Spacing);
            _detail = detail.gameObject;
            _detail.SetActive(false);
        }

        public void Render(IReadOnlyList<AlertView> alerts, int? tile, IReadOnlyList<ConditionLine> conditions = null)
        {
            Build();
            if (Holding && gameObject.activeSelf)
            {
                _heldAlerts = alerts;
                _heldTile = tile;
                _heldConditions = conditions;
                _hasHeld = true;
                return;
            }
            _hasHeld = false;
            bool wasUp = gameObject.activeSelf;
            _tile = tile;
            _current.Clear();
            _current.AddRange(ForSettlement(alerts, tile));
            _conditions.Clear();
            if (conditions != null) _conditions.AddRange(conditions);
            _shown.Clear();
            _shownIcons.Clear();

            _priorities.Clear();
            foreach (AlertView a in _current) _priorities.Add(a.Priority);
            ChipOrder(_priorities, _conditions.Count, _order);

            int total = _order.Count;
            gameObject.SetActive(total > 0);
            float height = ((RectTransform)transform).rect.height;
            float room = height > 0f ? height : (Height + UiStyle.Spacing) * 6f;
            // At most as many as would fit were every chip one line tall; two-line chips may take that down below.
            int shown = Fitting(room, total);

            while (_chips.Count < shown) _chips.Add(CreateChip());
            _heights.Clear();
            int expandedAt = -1;
            for (int i = 0; i < _chips.Count; i++)
            {
                Chip chip = _chips[i];
                chip.Root.SetActive(i < shown);
                if (i >= shown) continue;

                (bool isCondition, int index) = _order[i];
                if (isCondition)
                {
                    ConditionLine c = _conditions[index];
                    chip.DefName = ConditionPrefix + c.DefName;
                    chip.Label.text = ConditionChipText(c);
                    if (chip.Tip != null) chip.Tip.Text = HoverText(ConditionExplanation(c));
                    chip.Dot.color = UiStyle.AccentInk;
                    chip.Dot.gameObject.SetActive(true);
                    chip.Label.color = UiStyle.CardInk;
                    chip.Icon.gameObject.SetActive(false);
                    Mark(chip, false);
                    _shown.Add(chip.Label.text);
                    _shownIcons.Add(null);
                    if (chip.DefName == _expanded)
                    {
                        expandedAt = i;
                        _detailText.text = ConditionExplanation(c);
                        ShowCulprits(null);
                    }
                }
                else
                {
                    AlertView alert = _current[index];
                    chip.DefName = alert.DefName;
                    chip.Label.text = alert.Label;
                    if (chip.Tip != null) chip.Tip.Text = HoverText(alert.Explanation);
                    (Color dot, Color ink) = Colours(alert.Priority);
                    chip.Dot.color = dot;
                    chip.Label.color = ink;
                    // The alert's icon, where there is one, stands in the dot's place in the dot's colour.
                    Sprite icon = UiArt.Icon(UiArt.Alerts, alert.DefName, true);
                    chip.Icon.sprite = icon;
                    chip.Icon.color = dot;
                    chip.Icon.gameObject.SetActive(icon != null);
                    chip.Dot.gameObject.SetActive(icon == null);
                    Mark(chip, alert.Priority == AlertPriority.Critical);
                    _shown.Add(alert.Label);
                    _shownIcons.Add(icon != null ? icon.name : null);
                    if (alert.DefName == _expanded)
                    {
                        expandedAt = i;
                        _detailText.text = alert.Explanation;
                        ShowCulprits(alert);
                    }
                }
                _heights.Add(FitLabel(chip));
            }

            // Two-line chips are taller: drop from the end what no longer fits, into the "+N more" count.
            int fits = FittingHeights(room, _heights, total);
            if (fits < shown)
            {
                for (int i = fits; i < shown; i++) _chips[i].Root.SetActive(false);
                _shown.RemoveRange(fits, shown - fits);
                _shownIcons.RemoveRange(fits, shown - fits);
                if (expandedAt >= fits) expandedAt = -1;
                shown = fits;
            }
            bool expandedStillUp = expandedAt >= 0;

            int rest = total - shown;
            _morePanel.SetActive(rest > 0);
            _morePanel.transform.SetAsLastSibling();
            if (rest > 0) _more.text = Strings.Format("alerts.more", rest.ToString(CultureInfo.InvariantCulture));

            // An alert that has cleared takes its explanation with it.
            if (!expandedStillUp) _expanded = null;
            _detail.SetActive(_expanded != null);
            if (wasUp && total == 0) _hiddenAt = Time.unscaledTime;
        }

        /// <summary>
        /// Where the pointer is, in screen pixels: holds the strip while it is on
        /// it, and draws a held refresh once it leaves. Called by the shell every frame.
        /// </summary>
        public void TrackPointer(Vector2 screen)
        {
            if (!gameObject.activeInHierarchy)
            {
                Holding = false;
                return;
            }
            _lastScreenRect = ScreenRect((RectTransform)transform);
            bool over = _lastScreenRect.Contains(screen)
                || (_detail.activeSelf && ScreenRect((RectTransform)_detail.transform).Contains(screen));
            if (Holding && !over)
            {
                Holding = false;
                if (_hasHeld) Render(_heldAlerts, _heldTile, _heldConditions);
            }
            Holding = over;
        }

        /// <summary>Whether a click at <paramref name="screen"/> at <paramref name="now"/> was aimed at a strip
        /// that has just gone, and so belongs to nobody rather than the map.</summary>
        public bool SwallowsClick(Vector2 screen, float now)
        {
            return !gameObject.activeSelf && now - _hiddenAt <= ClickGraceSeconds && _lastScreenRect.Contains(screen);
        }

        /// <summary>For a test: the strip's last place on screen and when it went.</summary>
        public void SetLastPlace(Rect screenRect, float hiddenAt)
        {
            _lastScreenRect = screenRect;
            _hiddenAt = hiddenAt;
        }

        /// <summary>Closes an open explanation. False when none was open.</summary>
        public bool Collapse()
        {
            if (_expanded == null) return false;
            _expanded = null;
            _detail.SetActive(false);
            return true;
        }

        private static readonly Vector3[] Corners = new Vector3[4];   // per-frame, so no allocation

        private static Rect ScreenRect(RectTransform rect)
        {
            Vector3[] corners = Corners;
            rect.GetWorldCorners(corners);
            // A screen-space overlay canvas: world corners are screen pixels.
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        // A critical chip's look: the danger bar down its edge and the tinted fill; every other chip the plain card.
        private static void Mark(Chip chip, bool critical)
        {
            chip.Edge.gameObject.SetActive(critical);
            chip.Fill.color = critical ? CriticalFill : UiStyle.CardFill;
        }

        // Sizes the label to the chip (LabelFit) and returns the chip's height: one line or two, never below MinLabelSize.
        private static float FitLabel(Chip chip)
        {
            TextMeshProUGUI label = chip.Label;
            label.fontSize = UiStyle.SmallSize;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            (int size, bool twoLines) = LabelFit(label.GetPreferredValues(label.text).x, LabelRoom);
            label.fontSize = size;
            label.textWrappingMode = twoLines ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            float height = twoLines ? TallHeight : Height;
            chip.Layout.minHeight = chip.Layout.preferredHeight = height;
            return height;
        }

        /// <summary>A chip's hover: the explanation the click shows, and that a click shows more.</summary>
        public static string HoverText(string explanation) =>
            string.IsNullOrEmpty(explanation) ? HoverClick : explanation + "\n" + HoverClick;

        /// <summary>What a click on a chip does, the last line of its hover.</summary>
        public static string HoverClick => Strings.Get("alerts.hoverClick");

        private Chip CreateChip()
        {
            var chip = new Chip();
            Button button = UiStyle.CreateButton("Alert", _run, UiStyle.CardFill, UiStyle.CardInk, out chip.Label);
            chip.Root = button.gameObject;
            // Every number and warning explains itself on hover, as in the games players know; a click still opens
            // the panel with who and where.
            chip.Tip = UiTip.Set(button, null);
            chip.Fill = (Image)button.targetGraphic;
            chip.Fill.sprite = UiSprites.Fill(Mathf.Min(UiStyle.Theme.CardRadius, 8), UiStyle.Theme.Border);
            chip.Label.fontSize = UiStyle.SmallSize;
            chip.Label.alignment = TextAlignmentOptions.Left;
            chip.Label.overflowMode = TextOverflowModes.Ellipsis;
            // A label too long for the chip steps down to MinLabelSize and then wraps to two lines on a taller chip
            // (FitLabel) rather than losing its last word: "Citizen needs rescue" and "Citizen needs treatment" both
            // read "Citizen needs" when cut. TextMeshPro's own auto-size is off: it shrank them to 11 px.
            chip.Label.enableAutoSizing = false;
            chip.Label.fontSize = UiStyle.SmallSize;
            var labelRect = (RectTransform)chip.Label.transform;
            labelRect.offsetMin = new Vector2(ChipIcon + 4f, labelRect.offsetMin.y);
            labelRect.offsetMax = new Vector2(-6f, labelRect.offsetMax.y);
            chip.Layout = UiStyle.Size(button.gameObject, ChipWidth, Height);

            // The danger bar down a critical chip's left edge, inside its rounded fill.
            RectTransform edge = UiStyle.CreateRect("Edge", chip.Label.transform.parent);
            edge.anchorMin = new Vector2(0f, 0f);
            edge.anchorMax = new Vector2(0f, 1f);
            edge.pivot = new Vector2(0f, 0.5f);
            edge.offsetMin = new Vector2(0f, 3f);
            edge.offsetMax = new Vector2(EdgeWidth, -3f);
            chip.Edge = edge.gameObject.AddComponent<Image>();
            chip.Edge.color = UiStyle.CardBad;
            chip.Edge.raycastTarget = false;
            edge.gameObject.SetActive(false);

            RectTransform dot = UiStyle.CreateRect("Dot", chip.Label.transform.parent);
            dot.anchorMin = dot.anchorMax = new Vector2(0f, 0.5f);
            dot.pivot = new Vector2(0.5f, 0.5f);
            dot.anchoredPosition = new Vector2(4f + ChipIcon * 0.5f, 0f);
            dot.sizeDelta = new Vector2(DotSize, DotSize);
            chip.Dot = dot.gameObject.AddComponent<Image>();
            chip.Dot.sprite = UiSprites.Disc(16);
            chip.Dot.raycastTarget = false;

            RectTransform icon = UiStyle.CreateRect("Icon", chip.Label.transform.parent);
            icon.anchorMin = icon.anchorMax = new Vector2(0f, 0.5f);
            icon.pivot = new Vector2(0f, 0.5f);
            icon.anchoredPosition = new Vector2(4f, 0f);
            icon.sizeDelta = new Vector2(ChipIcon, ChipIcon);
            chip.Icon = icon.gameObject.AddComponent<Image>();
            chip.Icon.raycastTarget = false;
            chip.Icon.preserveAspect = true;
            icon.gameObject.SetActive(false);
            UiLever.Tag(button, Lever.ViewAlerts);
            button.onClick.AddListener(() => Toggle(chip.DefName));
            return chip;
        }

        /// <summary>Opens the explanation of the alert <paramref name="defName"/>, or closes it if open. False
        /// when no chip on screen is that alert.</summary>
        public bool Toggle(string defName)
        {
            if (defName.StartsWith(ConditionPrefix, System.StringComparison.Ordinal))
            {
                ConditionLine c = _conditions.Find(x => ConditionPrefix + x.DefName == defName);
                if (c == null) return false;
                _expanded = _expanded == defName ? null : defName;
                _detail.SetActive(_expanded != null);
                if (_expanded != null)
                {
                    _detailText.text = ConditionExplanation(c);
                    ShowCulprits(null);
                }
                return true;
            }
            AlertView alert = _current.Find(a => a.DefName == defName);
            if (alert == null) return false;
            _expanded = _expanded == defName ? null : defName;
            _detail.SetActive(_expanded != null);
            if (_expanded != null)
            {
                _detailText.text = alert.Explanation;
                ShowCulprits(alert);
            }
            return true;
        }

        private const int MaxCulprits = 4;

        private void ShowCulprits(AlertView alert)
        {
            _shownCulprits.Clear();
            SettlementRoster roster = alert != null && _tile.HasValue && alert.CulpritThingIds.Count > 0 ? GodViewSnapshot.CitizensOf(_tile.Value) : null;
            int shown = 0;
            if (roster != null)
            {
                foreach (int id in alert.CulpritThingIds)
                {
                    if (shown >= MaxCulprits) break;
                    CitizenLine who = null;
                    foreach (CitizenLine c in roster.Citizens) if (c.ThingId == id) { who = c; break; }
                    if (who == null) continue;
                    if (_culprits.Count <= shown) _culprits.Add(CreateCulprit());
                    Button button = _culprits[shown];
                    button.GetComponentInChildren<TextMeshProUGUI>().text = who.Name;
                    while (_culpritIds.Count <= shown) _culpritIds.Add(0);
                    _culpritIds[shown] = id;
                    _shownCulprits.Add(who.Name);
                    shown++;
                }
            }
            for (int i = 0; i < _culprits.Count; i++) _culprits[i].gameObject.SetActive(i < shown);

            // Where an alert points with nobody there yet (a war party's edge): a button that looks there.
            _shownLooks.Clear();
            _lookSpots.Clear();
            int looks = 0;
            if (alert != null && _tile.HasValue && alert.Cells.Count > 0)
            {
                MapSize(_tile.Value);
                foreach (SimWorld.Map.IntVec3 cell in alert.Cells)
                {
                    if (shown + looks >= MaxCulprits) break;
                    string edge = AlertPlaces.EdgeName(cell.x, cell.z, _sizeX, _sizeZ);
                    if (_looks.Count <= looks) _looks.Add(CreateLook());
                    Button button = _looks[looks];
                    button.GetComponentInChildren<TextMeshProUGUI>().text = AlertPlaces.LookLabel(edge);
                    UiTip.Set(button, AlertPlaces.LookTip(edge));
                    _lookSpots.Add(new JumpSpot(_tile.Value, cell.x, cell.z, true));
                    _shownLooks.Add(AlertPlaces.LookLabel(edge));
                    looks++;
                }
            }
            for (int i = 0; i < _looks.Count; i++) _looks[i].gameObject.SetActive(i < looks);
            _culpritRun.gameObject.SetActive(shown + looks > 0);
        }

        /// <summary>The open map's size, read once per settlement, for naming the edge a look button points at.</summary>
        private void MapSize(int tile)
        {
            if (_sizeTile == tile) return;
            SimWorld.Map.View.MapViewSnapshot map = SimWorld.Map.View.MapViewSnapshot.Capture();
            if (!map.HasMap) { _sizeX = _sizeZ = 0; return; }
            _sizeTile = tile;
            _sizeX = map.SizeX;
            _sizeZ = map.SizeZ;
        }

        private Button CreateLook()
        {
            Button button = UiStyle.CreateButton("Look", _culpritRun, UiStyle.Accent, UiStyle.TimberDark, out TextMeshProUGUI label);
            label.fontSize = UiStyle.SmallSize;
            UiStyle.Size(button.gameObject, 110f, 24f);
            UiLever.Tag(button, Lever.JumpToEvent);
            int slot = _looks.Count; // this button's index once added
            button.onClick.AddListener(() =>
            {
                if (slot < _lookSpots.Count) _look?.Invoke(_lookSpots[slot]);
            });
            return button;
        }

        /// <summary>Clicks the look button reading <paramref name="label"/>, as a player would. False when none shows it.</summary>
        public bool ClickLook(string label)
        {
            int i = _shownLooks.IndexOf(label);
            if (i < 0) return false;
            _looks[i].onClick.Invoke();
            return true;
        }

        private Button CreateCulprit()
        {
            Button button = UiStyle.CreateButton("Culprit", _culpritRun, UiStyle.Accent, UiStyle.TimberDark, out TextMeshProUGUI label);
            label.fontSize = UiStyle.SmallSize;
            UiStyle.Size(button.gameObject, 110f, 24f);
            UiLever.Tag(button, Lever.ViewCitizen);
            int slot = _culprits.Count; // this button's index once added
            button.onClick.AddListener(() => _open?.Invoke(_culpritIds[slot]));
            return button;
        }

        /// <summary>Clicks the culprit button for <paramref name="name"/>, as a player would. False when none shows it.</summary>
        public bool ClickCulprit(string name)
        {
            int i = _shownCulprits.IndexOf(name);
            if (i < 0) return false;
            _culprits[i].onClick.Invoke();
            return true;
        }

        private sealed class Chip
        {
            public GameObject Root;
            public LayoutElement Layout;
            public Image Fill;
            public Image Edge;
            public Image Icon;
            public Image Dot;
            public TextMeshProUGUI Label;
            public string DefName;
            public UiTip Tip;
        }
    }
}
