using System.Collections.Generic;
using System.Globalization;
using SimWorld.Alerts;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The alerts readout (RimWorld: the alerts at the right of the screen) as a strip under the status bar:
    /// one chip per alert up on the focused settlement (<see cref="GodViewSnapshot.Alerts"/>), in the core's
    /// order, which is highest priority first. Critical alerts are roof-tile red, high ones copper, the rest
    /// thatch. The label is the core's; a click opens its explanation, verbatim, under the strip, and a
    /// second click closes it. Chips that do not fit are counted in a last "+N more" chip. With no alert up
    /// the strip is not on screen at all. Each chip leads with its alert's icon
    /// (<c>Icons/Alerts/&lt;AlertView.DefName&gt;</c>) where there is one; the label alone where not.
    ///
    /// <para/><b>Nothing moves under the pointer.</b> While the pointer is over the strip or its open
    /// explanation, a refresh is held back (<see cref="Holding"/>) and drawn once the pointer leaves, so a chip
    /// cannot vanish or swap places as it is clicked. When the strip does go, a click in the place it was in
    /// the next <see cref="ClickGraceSeconds"/> is swallowed (<see cref="SwallowsClick"/>), not passed to the map.
    /// The explanation closes on Escape and on a click on the map (<see cref="Collapse"/>).
    ///
    /// <para/><b>Conditions lead the strip.</b> A drought or a heat wave in force
    /// (<see cref="GodViewSnapshot.Conditions"/>) is a chip of its own before the alerts, in plank brown, with
    /// how long it has left (<see cref="ConditionLine.TimeLeftLabel"/>); a click opens the core's description.
    /// They lived on the status bar until playtest 3, where a long one cut the date and the speed off it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AlertsStrip : MonoBehaviour
    {
        public const float Height = 30f;
        private const float ChipWidth = 170f;

        /// <summary>A condition's chip is wider: its label carries the time left ("Heat wave  ·  12.6 days").</summary>
        private const float ConditionChipWidth = 230f;
        private const float ChipIcon = 24f;

        /// <summary>The smallest a chip's label shrinks to so the whole of it shows.</summary>
        public const int MinLabelSize = 11;

        private readonly List<Chip> _chips = new List<Chip>();
        private readonly List<string> _shown = new List<string>();
        private readonly List<string> _shownIcons = new List<string>();

        /// <summary>For each chip on screen, its icon's sprite name or null for a text-only chip.</summary>
        public IReadOnlyList<string> ShownIcons => _shownIcons;
        private readonly List<AlertView> _current = new List<AlertView>();
        private readonly List<ConditionLine> _conditions = new List<ConditionLine>();
        private IReadOnlyList<ConditionLine> _heldConditions;

        /// <summary>A condition chip's handle, kept apart from alert defNames.</summary>
        public const string ConditionPrefix = "Condition:";
        private RectTransform _run;
        private GameObject _morePanel;
        private Text _more;
        private GameObject _detail;
        private Text _detailText;
        private string _expanded;
        private int? _tile;
        private RectTransform _culpritRun;
        private readonly List<Button> _culprits = new List<Button>();
        private readonly List<string> _shownCulprits = new List<string>();
        private readonly List<int> _culpritIds = new List<int>();
        private System.Action<int> _open;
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
            string left = c.Permanent ? "It does not end on its own." : "Time left: " + c.TimeLeftLabel + ".";
            return string.IsNullOrEmpty(c.Description) ? c.Label + ". " + left : c.Label + ": " + c.Description + "\n" + left;
        }

        /// <summary>Fill and ink for a chip of <paramref name="priority"/>.</summary>
        public static (Color fill, Color ink) Colours(AlertPriority priority)
        {
            switch (priority)
            {
                case AlertPriority.Critical: return (UiStyle.RoofTile, UiStyle.Plaster);
                case AlertPriority.High: return (UiStyle.Copper, UiStyle.Plaster);
                default: return (UiStyle.Thatch, UiStyle.TimberDark);
            }
        }

        /// <summary>How many chips of <see cref="ChipWidth"/> fit in <paramref name="width"/>, keeping room for
        /// the "+N more" chip when <paramref name="count"/> do not all fit.</summary>
        public static int Fitting(float width, int count)
        {
            int fit = Mathf.Max(1, Mathf.FloorToInt((width + UiStyle.Spacing) / (ChipWidth + UiStyle.Spacing)));
            return count <= fit ? count : Mathf.Max(0, fit - 1);
        }

        // ---- the strip ----

        public void Build()
        {
            if (_run != null) return;

            _run = UiStyle.CreateRect("Chips", transform);
            UiStyle.Stretch(_run, 0f);
            UiStyle.AddHorizontalRun(_run.gameObject, 0f, UiStyle.Spacing);

            RectTransform more = UiStyle.CreatePanel("More", _run, UiStyle.Plaster, out RectTransform moreOuter);
            UiStyle.Size(moreOuter.gameObject, ChipWidth * 0.5f, Height);
            _more = UiStyle.CreateText("Text", more, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Bold);
            _more.alignment = TextAnchor.MiddleCenter;
            UiStyle.Stretch((RectTransform)_more.transform, 0f);
            _morePanel = moreOuter.gameObject;
            _morePanel.SetActive(false);

            // The explanation hangs under the strip at the strip's width, as tall as its text.
            RectTransform detail = UiStyle.CreateRect("Explanation", transform);
            detail.anchorMin = new Vector2(0f, 0f);
            detail.anchorMax = new Vector2(1f, 0f);
            detail.pivot = new Vector2(0.5f, 1f);
            detail.anchoredPosition = new Vector2(0f, -UiStyle.Spacing);
            RectTransform inner = UiStyle.DecoratePanel(detail.gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, UiStyle.Padding, 0f);
            _detailText = UiStyle.CreateText("Text", inner, UiStyle.SmallSize, UiStyle.Ink);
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

            int total = _conditions.Count + _current.Count;
            gameObject.SetActive(total > 0);
            float width = ((RectTransform)transform).rect.width;
            // Fitting counts alert-sized chips; the wider condition chips take their extra off the width first.
            float extra = _conditions.Count * (ConditionChipWidth - ChipWidth);
            int shown = Fitting((width > 0f ? width : ChipWidth * 4f) - extra, total);

            while (_chips.Count < shown) _chips.Add(CreateChip());
            bool expandedStillUp = false;
            for (int i = 0; i < _chips.Count; i++)
            {
                Chip chip = _chips[i];
                chip.Root.SetActive(i < shown);
                if (i >= shown) continue;

                if (i < _conditions.Count)
                {
                    ConditionLine c = _conditions[i];
                    chip.DefName = ConditionPrefix + c.DefName;
                    chip.Label.text = ConditionChipText(c);
                    chip.Fill.color = UiStyle.Plank;
                    chip.Label.color = UiStyle.Plaster;
                    chip.Layout.preferredWidth = ConditionChipWidth;
                    chip.Icon.gameObject.SetActive(false);
                    ((RectTransform)chip.Label.transform).offsetMin = Vector2.zero;
                    _shown.Add(chip.Label.text);
                    _shownIcons.Add(null);
                    if (chip.DefName == _expanded)
                    {
                        expandedStillUp = true;
                        _detailText.text = ConditionExplanation(c);
                        ShowCulprits(null);
                    }
                    continue;
                }

                AlertView alert = _current[i - _conditions.Count];
                chip.Layout.preferredWidth = ChipWidth;
                chip.DefName = alert.DefName;
                chip.Label.text = alert.Label;
                (Color fill, Color ink) = Colours(alert.Priority);
                chip.Fill.color = fill;
                chip.Label.color = ink;
                Sprite icon = UiArt.Icon(UiArt.Alerts, alert.DefName);
                chip.Icon.sprite = icon;
                chip.Icon.gameObject.SetActive(icon != null);
                // The label makes room for the icon only when there is one.
                ((RectTransform)chip.Label.transform).offsetMin = new Vector2(icon != null ? ChipIcon + 6f : 0f, 0f);
                _shown.Add(alert.Label);
                _shownIcons.Add(icon != null ? icon.name : null);
                if (alert.DefName == _expanded)
                {
                    expandedStillUp = true;
                    _detailText.text = alert.Explanation;
                    ShowCulprits(alert);
                }
            }

            int rest = total - shown;
            _morePanel.SetActive(rest > 0);
            _morePanel.transform.SetAsLastSibling();
            if (rest > 0) _more.text = "+" + rest.ToString(CultureInfo.InvariantCulture) + " more";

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

        private Chip CreateChip()
        {
            var chip = new Chip();
            Button button = UiStyle.CreateButton("Alert", _run, UiStyle.Thatch, UiStyle.TimberDark, out chip.Label);
            chip.Root = button.gameObject;
            chip.Fill = (Image)button.targetGraphic;
            chip.Label.fontSize = UiStyle.SmallSize;
            chip.Label.verticalOverflow = VerticalWrapMode.Truncate;
            // A label too long for the chip shrinks (and wraps to two lines) rather than losing its last word:
            // "Citizen needs rescue" and "Citizen needs treatment" both read "Citizen needs" when cut.
            chip.Label.resizeTextForBestFit = true;
            chip.Label.resizeTextMinSize = MinLabelSize;
            chip.Label.resizeTextMaxSize = UiStyle.SmallSize;
            chip.Layout = UiStyle.Size(button.gameObject, ChipWidth, Height);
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
                    button.GetComponentInChildren<Text>().text = who.Name;
                    while (_culpritIds.Count <= shown) _culpritIds.Add(0);
                    _culpritIds[shown] = id;
                    _shownCulprits.Add(who.Name);
                    shown++;
                }
            }
            for (int i = 0; i < _culprits.Count; i++) _culprits[i].gameObject.SetActive(i < shown);
            _culpritRun.gameObject.SetActive(shown > 0);
        }

        private Button CreateCulprit()
        {
            Button button = UiStyle.CreateButton("Culprit", _culpritRun, UiStyle.Thatch, UiStyle.TimberDark, out Text label);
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
            public Image Icon;
            public Text Label;
            public string DefName;
        }
    }
}
