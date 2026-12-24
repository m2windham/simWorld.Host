using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// What the focused settlement has in store, in the settlement register, down the left under the time
    /// and menu buttons. The question it answers is the one behind every build order and behind the choice
    /// between hunting and farming: is there wood, is there stone, is there food.
    ///
    /// <para/><b>Printed, not derived.</b> The lines are <see cref="SettlementSummary.Stock"/> in the core's
    /// own order (most important first), each its <see cref="StockLine.Label"/> and
    /// <see cref="StockLine.Count"/>, and the food line, labelled <see cref="FoodLabel"/> (playtest 4: "Nutrition"
    /// read as jargon), is how long it lasts: <see cref="SettlementSummary.FoodDays"/>, the stored food against what
    /// the town eats a day (<see cref="DaysText"/>, "34 days"). With nobody to feed the core gives no days, and the
    /// line falls back to <see cref="SettlementSummary.StoredNutrition"/> as a number. The host adds nothing up
    /// and ranks nothing. Only the first <see cref="MaxLines"/> kinds are listed, so a rich
    /// settlement does not grow the panel down over the map; how many kinds are left out is said, as
    /// "+N more" (<see cref="RestText"/>; the units-in-all total read as noise in playtest 4).
    ///
    /// <para/>With no settlement in focus, or one that holds nothing, the panel is not on screen at all: an
    /// empty box would say "there is a store and it is empty" about a place that may have no store.
    ///
    /// <para/><b>Icons.</b> Each line leads with its item's icon (<c>Icons/Things/&lt;StockLine.DefName&gt;</c>,
    /// <c>Nutrition</c> for food), so wood and stone are found at a glance; an item with no icon keeps its
    /// place blank and its label says what it is.
    ///
    /// <para/><b>An icon stands for its word</b> (text cleanup, 2026-12-12). Where a line has its icon, the label
    /// is not printed beside it: the row is the icon and the count, and the label is the row's tooltip
    /// ("Granite blocks: 40"). A line with no icon keeps its label, so nothing goes unnamed.
    /// <see cref="ShownLines"/> still reads "label count" either way.
    ///
    /// <para/><b>Opened out, it scrolls.</b> The lines sit in a clipped view no taller than
    /// <see cref="VisibleLines"/> rows (<see cref="ViewHeight"/>); a longer store scrolls inside it. Opened out to
    /// 25 lines with no scroll, the card grew up the right edge into the alert chips and off the top of the 720-high
    /// screen (UX review, 2026-12-22).
    /// </summary>
    public sealed class StockReadout : MonoBehaviour
    {
        /// <summary>Kinds listed on the map card (B3 "Nightwatch", bottom right) before the rest are summarised.</summary>
        public const int MaxLines = 4;

        /// <summary>Kinds listed once the card is opened out (a click on it): the whole store, within reason.</summary>
        public const int FullLines = 24;

        public const float Width = 250f;

        public const float IconSize = 24f;

        /// <summary>The most rows the card shows at once; more scroll inside it.</summary>
        public const int VisibleLines = 10;

        private const float RowGap = 1f;

        /// <summary>The food line's label: the stored nutrition, said plainly.</summary>
        public const string FoodLabel = "Food in store";

        private readonly List<string> _shown = new List<string>();
        private readonly List<string> _shownIcons = new List<string>();
        private readonly List<Line> _rows = new List<Line>();

        private RectTransform _linesRoot;
        private LayoutElement _viewSize;
        private ScrollRect _scroll;
        private TextMeshProUGUI _rest;
        private TextMeshProUGUI _toggleLabel;
        private bool _full;
        private SettlementSummary _last;

        /// <summary>True while the card lists the whole store rather than its first few kinds.</summary>
        public bool Full => _full;

        /// <summary>The lines on screen, top to bottom, each "label count"; empty when the panel is hidden.</summary>
        public IReadOnlyList<string> ShownLines => _shown;

        /// <summary>For each line on screen, whether its label is printed (false where the icon stands for it).</summary>
        public IReadOnlyList<bool> ShownLabelPrinted => _labelPrinted;

        private readonly List<bool> _labelPrinted = new List<bool>();

        /// <summary>For each line on screen, the icon's sprite name, or null where the text stands alone.</summary>
        public IReadOnlyList<string> ShownIcons => _shownIcons;

        /// <summary>The height the list's view takes now, in canvas units.</summary>
        public float ShownViewHeight => _viewSize != null ? _viewSize.preferredHeight : 0f;

        /// <summary>The view's height for <paramref name="rows"/> lines: all of them up to <see cref="VisibleLines"/>,
        /// then no taller, the rest reached by scrolling.</summary>
        public static float ViewHeight(int rows)
        {
            int seen = Mathf.Clamp(rows, 0, VisibleLines);
            return seen == 0 ? 0f : seen * IconSize + (seen - 1) * RowGap;
        }

        /// <summary>The line under the list that accounts for the kinds not listed, or null when all are.</summary>
        public string ShownRest => _rest != null && _rest.gameObject.activeSelf ? _rest.text : null;

        /// <summary>Builds the panel inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_linesRoot != null) return;

            // A dark map card: its header is the button that opens the whole store out and folds it back.
            UiStyle.DecorateCard(gameObject, fitContent: true);
            RectTransform inner = (RectTransform)transform;
            GetComponent<VerticalLayoutGroup>().spacing = 2f;

            Button toggle = UiStyle.CreateButton("Header", inner, new Color(1f, 1f, 1f, 0f), UiStyle.CardInk, out TextMeshProUGUI title);
            UiStyle.Size(toggle.gameObject, -1f, 22f);
            title.text = "Stock";
            UiTip.Set(toggle, "The settlement's stores. Click for every kind, or the first few.");
            title.alignment = TextAlignmentOptions.Left;
            title.fontStyle = FontStyles.Bold;
            title.fontSize = UiStyle.SmallSize;
            _toggleLabel = UiStyle.CreateText("Fold", toggle.transform, UiStyle.SmallSize, UiStyle.AccentInk);
            _toggleLabel.alignment = TextAlignmentOptions.Right;
            UiStyle.Stretch((RectTransform)_toggleLabel.transform, 2f);
            _toggleLabel.raycastTarget = false;
            UiLever.Tag(toggle, Lever.ShowFullStock);
            toggle.onClick.AddListener(ToggleFull);

            RectTransform body = UiStyle.CreateRect("Body", inner);
            UiStyle.AddVerticalStack(body.gameObject, 0f, 2f);

            // One row per line: the icon, the name, the count against the right edge, in a view that scrolls once
            // there are more than VisibleLines of them.
            _linesRoot = UiScroll.Create(body, false, 0f, RowGap);
            _linesRoot.name = "Lines";
            GameObject view = _linesRoot.parent.gameObject;
            // UiScroll's view is filled for a light page; on this dark card it must not show, only take the wheel.
            if (view.TryGetComponent(out Image viewFill)) viewFill.color = new Color(0f, 0f, 0f, 0f);
            _viewSize = view.GetComponent<LayoutElement>();
            _viewSize.flexibleHeight = 0f;
            _scroll = view.GetComponent<ScrollRect>();

            _rest = UiStyle.CreateText("Rest", body, UiStyle.SmallSize, UiStyle.CardMuted, FontStyles.Italic);
        }

        /// <summary>Opens the card out to the whole store, or folds it back to its first few kinds.</summary>
        public void ToggleFull()
        {
            _full = !_full;
            Render(_last);
            // Opened or folded, the list starts from its top: the food line and the commonest kinds.
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;
        }

        /// <summary>Shows <paramref name="settlement"/>'s stock, or hides the panel when there is none to show.</summary>
        public void Render(SettlementSummary settlement)
        {
            Build();
            _last = settlement;
            _shown.Clear();

            if (settlement == null || settlement.Stock.Count == 0)
            {
                gameObject.SetActive(false);
                return;
            }
            gameObject.SetActive(true);

            _shownIcons.Clear();
            _labelPrinted.Clear();
            // How long the food lasts is the question; with nobody eating, whole units (a tenth of a meal is noise at a
            // glance, "2302.8", playtest 3).
            Add("Nutrition", FoodLabel, FoodText(settlement.FoodDays, settlement.StoredNutrition));

            IReadOnlyList<StockLine> stock = settlement.Stock;
            int listed = Mathf.Min(_full ? FullLines : MaxLines, stock.Count);
            for (int i = 0; i < listed; i++) Add(stock[i].DefName, stock[i].Label, stock[i].Count.ToString(CultureInfo.InvariantCulture));
            for (int i = _shown.Count; i < _rows.Count; i++) _rows[i].Root.SetActive(false);
            _viewSize.minHeight = _viewSize.preferredHeight = ViewHeight(_shown.Count);

            int unlisted = stock.Count - listed;
            _rest.gameObject.SetActive(unlisted > 0);
            if (unlisted > 0) _rest.text = RestText(unlisted);
            // The "+N more" line already gives the count, so the fold says only what a click does.
            _toggleLabel.text = _full ? FewerText : stock.Count > MaxLines ? AllText : "";
        }

        /// <summary>The fold's words while folded, where the store has more kinds than the card lists.</summary>
        public const string AllText = "show all";

        /// <summary>The fold's words while opened out.</summary>
        public const string FewerText = "show fewer";

        /// <summary>The line for the <paramref name="unlisted"/> kinds not listed: "+2 more".</summary>
        public static string RestText(int unlisted) => "+" + unlisted.ToString(CultureInfo.InvariantCulture) + " more";

        /// <summary>The food line's figure: <see cref="DaysText"/> of <paramref name="days"/>, or the stored nutrition in
        /// whole units when the core gives no days (nobody to feed).</summary>
        public static string FoodText(float? days, float nutrition) =>
            days.HasValue ? DaysText(days.Value) : NutritionText(nutrition);

        /// <summary>Days of food in whole days, rounded down since the last part-day runs out: "34 days", "1 day",
        /// "under a day".</summary>
        public static string DaysText(float days)
        {
            int whole = Mathf.FloorToInt(Mathf.Max(0f, days));
            if (whole == 0) return "under a day";
            return whole == 1 ? "1 day" : whole.ToString(CultureInfo.InvariantCulture) + " days";
        }

        /// <summary>Stored nutrition as the readout shows it: whole units, rounded.</summary>
        public static string NutritionText(float nutrition) =>
            Mathf.RoundToInt(nutrition).ToString(CultureInfo.InvariantCulture);

        private void Add(string defName, string label, string count)
        {
            int i = _shown.Count;
            if (i >= _rows.Count) _rows.Add(CreateRow());
            Line row = _rows[i];
            row.Root.SetActive(true);
            Sprite icon = UiArt.Icon(UiArt.Things, defName, true);
            row.Icon.sprite = icon;
            // A clear well where there is no icon, so the names still line up.
            row.Icon.color = icon != null ? Color.white : Color.clear;
            // The icon says what it is; the word moves to the row's tooltip. No icon, the word stays.
            row.Label.text = icon != null ? string.Empty : label;
            row.Count.text = count;
            row.Tip.Text = LineTip(label, count);
            _labelPrinted.Add(icon == null);
            _shown.Add(label + " " + count);
            _shownIcons.Add(icon != null ? icon.name : null);
        }

        /// <summary>A line's tooltip: "Granite blocks: 40", "Food in store: 34 days".</summary>
        public static string LineTip(string label, string count) => label + ": " + count;

        private Line CreateRow()
        {
            RectTransform root = UiStyle.CreateRect("Line", _linesRoot);
            UiStyle.AddHorizontalRun(root.gameObject, 0f, UiStyle.Spacing);
            var line = new Line { Root = root.gameObject };
            line.Tip = UiTip.Set(root, null);
            line.Icon = UiStyle.CreateRect("Icon", root).gameObject.AddComponent<Image>();
            line.Icon.raycastTarget = false;
            line.Icon.preserveAspect = true;
            UiStyle.Size(line.Icon.gameObject, IconSize, IconSize);
            line.Label = UiStyle.CreateText("Label", root, UiStyle.SmallSize, UiStyle.CardInk);
            UiStyle.Size(line.Label.gameObject, -1f, IconSize).flexibleWidth = 1f;
            line.Count = UiStyle.CreateText("Count", root, UiStyle.SmallSize, UiStyle.CardInk, FontStyles.Bold);
            line.Count.alignment = TextAlignmentOptions.Right;
            line.Count.textWrappingMode = TextWrappingModes.NoWrap;
            return line;
        }

        private sealed class Line
        {
            public GameObject Root;
            public Image Icon;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Count;
            public UiTip Tip;
        }
    }
}
