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
    /// the strip is not on screen at all.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AlertsStrip : MonoBehaviour
    {
        public const float Height = 30f;
        private const float ChipWidth = 170f;

        private readonly List<Chip> _chips = new List<Chip>();
        private readonly List<string> _shown = new List<string>();
        private readonly List<AlertView> _current = new List<AlertView>();
        private RectTransform _run;
        private GameObject _morePanel;
        private Text _more;
        private GameObject _detail;
        private Text _detailText;
        private string _expanded;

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
            _detail = detail.gameObject;
            _detail.SetActive(false);
        }

        public void Render(IReadOnlyList<AlertView> alerts, int? tile)
        {
            Build();
            _current.Clear();
            _current.AddRange(ForSettlement(alerts, tile));
            _shown.Clear();

            gameObject.SetActive(_current.Count > 0);
            float width = ((RectTransform)transform).rect.width;
            int shown = Fitting(width > 0f ? width : ChipWidth * 4f, _current.Count);

            while (_chips.Count < shown) _chips.Add(CreateChip());
            bool expandedStillUp = false;
            for (int i = 0; i < _chips.Count; i++)
            {
                Chip chip = _chips[i];
                chip.Root.SetActive(i < shown);
                if (i >= shown) continue;

                AlertView alert = _current[i];
                chip.DefName = alert.DefName;
                chip.Label.text = alert.Label;
                (Color fill, Color ink) = Colours(alert.Priority);
                chip.Fill.color = fill;
                chip.Label.color = ink;
                _shown.Add(alert.Label);
                if (alert.DefName == _expanded)
                {
                    expandedStillUp = true;
                    _detailText.text = alert.Explanation;
                }
            }

            int rest = _current.Count - shown;
            _morePanel.SetActive(rest > 0);
            _morePanel.transform.SetAsLastSibling();
            if (rest > 0) _more.text = "+" + rest.ToString(CultureInfo.InvariantCulture) + " more";

            // An alert that has cleared takes its explanation with it.
            if (!expandedStillUp) _expanded = null;
            _detail.SetActive(_expanded != null);
        }

        private Chip CreateChip()
        {
            var chip = new Chip();
            Button button = UiStyle.CreateButton("Alert", _run, UiStyle.Thatch, UiStyle.TimberDark, out chip.Label);
            chip.Root = button.gameObject;
            chip.Fill = (Image)button.targetGraphic;
            chip.Label.fontSize = UiStyle.SmallSize;
            chip.Label.verticalOverflow = VerticalWrapMode.Truncate;
            UiStyle.Size(button.gameObject, ChipWidth, Height);
            UiLever.Tag(button, Lever.ViewAlerts);
            button.onClick.AddListener(() => Toggle(chip.DefName));
            return chip;
        }

        /// <summary>Opens the explanation of the alert <paramref name="defName"/>, or closes it if open. False
        /// when no chip on screen is that alert.</summary>
        public bool Toggle(string defName)
        {
            AlertView alert = _current.Find(a => a.DefName == defName);
            if (alert == null) return false;
            _expanded = _expanded == defName ? null : defName;
            _detail.SetActive(_expanded != null);
            if (_expanded != null) _detailText.text = alert.Explanation;
            return true;
        }

        private sealed class Chip
        {
            public GameObject Root;
            public Image Fill;
            public Text Label;
            public string DefName;
        }
    }
}
