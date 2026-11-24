using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The strip across the top of the screen: the few numbers a player glances at before choosing what to
    /// do next. Every field comes off <see cref="GodViewSnapshot"/> as the core wrote it; nothing here is
    /// derived from a rule the host would have to keep in step with the simulation.
    ///
    /// <para/>What each part is for, because §9 says an element that answers no question is decoration:
    /// <list type="bullet">
    /// <item><b>Place and population</b>: which settlement the god is attending (the read-back of focus,
    /// <see cref="GodViewSnapshot.FocusedSettlementTile"/>, never a host-side memory of it) and how many
    /// people the next decision affects.</item>
    /// <item><b>Food, mood, health</b>: the focused settlement's own means
    /// (<see cref="SettlementSummary.MeanFoodNeed"/> and its neighbours), the same place the name and the
    /// population beside them describe. These are what an edict is chosen to move, so they sit beside the
    /// edict panel's options. With no settlement in focus the bar names the civilization and shows its
    /// means instead.</item>
    /// <item><b>Era</b>: what gates half the edicts. A player reading "Needs the Agrarian era." needs to
    /// know which era they are in, and what would move them to the next: the era reached, the next one and
    /// how many of its gating projects are done (<see cref="GodViewSnapshot.Era"/>, not
    /// <c>CivilizationSummary.EraProgress</c>, which counts every project of the era). A click lists the
    /// missing gates, each with whether it can be started now or what it waits on.</item>
    /// <item><b>Date</b>: <see cref="GodViewSnapshot.DateTimeLabel"/> verbatim; it names the quadrum, so
    /// the season comes with it, and the hour, so the clock is seen to move within a day.</item>
    /// <item><b>Conditions</b>: a heat wave or cold snap in force, in the refusal colour, because it is the
    /// one thing on the bar that can demand a response now, each with how long it has left
    /// (<see cref="ConditionLine.TimeLeftLabel"/>, the core's own words).</item>
    /// </list>
    /// Resource counts are <see cref="StockReadout"/>'s, not the bar's.
    ///
    /// <para/>Driven by <see cref="UiShell"/>, which captures one snapshot per refresh and hands it to
    /// <see cref="Render"/>. The bar never captures on its own, so two panels never show two different ticks.
    /// </summary>
    public sealed class SettlementStatusBar : MonoBehaviour
    {
        public const float Height = 36f;

        private readonly StringBuilder _builder = new StringBuilder(128);

        private Text _place;
        private Text _needs;
        private Text _era;
        private Text _date;
        private Text _conditions;
        private Text _time;
        private Image _eraIcon;
        private GameObject _gates;
        private Text _gatesTitle;
        private Text _gatesText;
        private EraOutlook _lastEra;
        private readonly List<string> _shownGates = new List<string>();

        // Read-back of what is drawn, for a test assembly that does not reference UnityEngine.UI.
        public string ShownPlace => _place != null ? _place.text : null;
        public string ShownNeeds => _needs != null ? _needs.text : null;
        public string ShownDate => _date != null ? _date.text : null;
        public string ShownConditions => _conditions != null ? _conditions.text : null;
        public string ShownTime => _time != null ? _time.text : null;
        public string ShownEra => _era != null ? _era.text : null;

        /// <summary>The missing gates as listed when the era list is open; empty when it is closed.</summary>
        public IReadOnlyList<string> ShownGates => _shownGates;

        public bool GatesOpen => _gates != null && _gates.activeSelf;

        // ---- the era, in words ----

        /// <summary>The era readout: the era reached, the next and how many of its gates are done.</summary>
        public static string EraText(string reached, string frontier, int finished, int total)
        {
            string done = finished.ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture);
            if (frontier == null) return (reached ?? "No era reached") + "  ·  every era reached";
            if (reached == null) return "Toward " + frontier + "  " + done;
            return reached + "  ·  next " + frontier + " " + done;
        }

        /// <summary>One missing gate: its name and where it stands.</summary>
        public static string GateText(string label, bool isCurrent, bool canStartNow, float progress, IReadOnlyList<string> lockedBehind)
        {
            string pct = Mathf.RoundToInt(Mathf.Clamp01(progress) * 100f).ToString(CultureInfo.InvariantCulture) + "%";
            if (isCurrent) return label + ": being researched, " + pct;
            string state;
            if (canStartNow) state = "can start now";
            else if (lockedBehind != null && lockedBehind.Count > 0) state = "needs " + string.Join(", ", lockedBehind);
            else state = "cannot start yet";
            return progress > 0f ? label + ": " + state + " (" + pct + " done)" : label + ": " + state;
        }

        // Each value asks for its own width (the Text's preferred, one line) and may shrink to nothing: when the
        // bar is too narrow for all of them (a speed that falls behind adds "(at 61%)"), the run gives each the
        // same share of its own, so they shrink together and never run into one another. Only the time absorbs
        // spare width, holding it to the right edge.
        private static void Slot(Text text, bool absorbs)
        {
            // One line, cut where the slot ends: wrapping onto a second line that the bar's height truncates.
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            LayoutElement e = text.gameObject.AddComponent<LayoutElement>();
            e.minWidth = 0f;
            e.flexibleWidth = absorbs ? 1f : 0f;
        }

        /// <summary>Builds the bar's children inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_place != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: false);
            UiStyle.AddHorizontalRun(inner.gameObject, UiStyle.Padding * 1.5f, UiStyle.Padding);

            _place = UiStyle.CreateText("Place", inner, UiStyle.TitleSize, UiStyle.Ink, FontStyle.Bold);
            _needs = UiStyle.CreateText("Needs", inner, UiStyle.BodySize, UiStyle.Ink);
            _eraIcon = UiStyle.CreateRect("EraIcon", inner).gameObject.AddComponent<Image>();
            _eraIcon.raycastTarget = false;
            UiStyle.Size(_eraIcon.gameObject, 24f, 24f);
            _eraIcon.gameObject.SetActive(false);
            _era = UiStyle.CreateText("Era", inner, UiStyle.BodySize, UiStyle.MutedInk);
            // The era is a button: it opens the list of what is still missing.
            _era.raycastTarget = true;
            Button eraButton = _era.gameObject.AddComponent<Button>();
            eraButton.targetGraphic = _era;
            eraButton.transition = Selectable.Transition.None;
            UiLever.Tag(eraButton, Lever.ViewEra);
            eraButton.onClick.AddListener(ToggleGates);
            _date = UiStyle.CreateText("Date", inner, UiStyle.BodySize, UiStyle.Ink);
            _conditions = UiStyle.CreateText("Conditions", inner, UiStyle.BodySize, UiStyle.RefusalInk, FontStyle.Bold);
            _time = UiStyle.CreateText("Time", inner, UiStyle.BodySize, UiStyle.Ink, FontStyle.Bold);

            // Fixed slots: each value has its share of the bar whatever it says, so a long one ("Speed 5 (at
            // 60%)", a heat wave) is cut at its own slot's edge and never runs over its neighbour.
            Slot(_place, absorbs: false);
            Slot(_needs, absorbs: false);
            Slot(_era, absorbs: false);
            Slot(_date, absorbs: false);
            Slot(_conditions, absorbs: false);
            Slot(_time, absorbs: true);

            // The missing gates hang under the bar, outside its layout.
            RectTransform gates = UiStyle.CreateRect("EraGates", transform);
            gates.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            gates.anchorMin = new Vector2(0f, 0f);
            gates.anchorMax = new Vector2(0f, 0f);
            gates.pivot = new Vector2(0f, 1f);
            gates.sizeDelta = new Vector2(460f, 0f);
            // Its own sorting, so it hangs over the panels built after the bar (the left column, the alerts).
            Canvas over = gates.gameObject.AddComponent<Canvas>();
            over.overrideSorting = true;
            over.sortingOrder = 30;
            gates.gameObject.AddComponent<GraphicRaycaster>();
            RectTransform box = UiStyle.DecoratePanel(gates.gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(box.gameObject, UiStyle.Padding, 2f);
            _gatesTitle = UiStyle.CreateText("Title", box, UiStyle.BodySize, UiStyle.Ink, FontStyle.Bold);
            _gatesText = UiStyle.CreateText("Gates", box, UiStyle.SmallSize, UiStyle.Ink);
            _gates = gates.gameObject;
            _gates.SetActive(false);
        }

        /// <summary>Opens or closes the list of missing gates under the era.</summary>
        public void ToggleGates()
        {
            Build();
            _gates.SetActive(!_gates.activeSelf);
            _shownGates.Clear();
            if (_gates.activeSelf && _lastEra != null) ShowGates(_lastEra);
        }

        private void ShowGates(EraOutlook era)
        {
            _shownGates.Clear();
            // Under the era text, wherever the run put it.
            var eraRect = (RectTransform)_era.transform;
            Vector3 left = transform.InverseTransformPoint(eraRect.TransformPoint(new Vector3(eraRect.rect.xMin, 0f, 0f)));
            var selfRect = (RectTransform)transform;
            ((RectTransform)_gates.transform).anchoredPosition = new Vector2(Mathf.Max(0f, left.x - selfRect.rect.xMin), -UiStyle.Spacing);

            if (era.FrontierEraLabel == null)
            {
                _gatesTitle.text = "Every era of the ladder is reached.";
                _gatesText.text = string.Empty;
                return;
            }
            _gatesTitle.text = "To reach " + era.FrontierEraLabel + ": "
                + era.GatesFinished.ToString(CultureInfo.InvariantCulture) + " of "
                + era.GatesTotal.ToString(CultureInfo.InvariantCulture) + " gating projects done";
            _builder.Clear();
            foreach (EraGateLine g in era.MissingGates)
            {
                string line = GateText(g.Label, g.IsCurrent, g.CanStartNow, g.ProgressPercent, g.LockedBehind);
                _builder.Append(line).Append('\n');
                _shownGates.Add(line);
            }
            _builder.Append("Pick one in the Research register.");
            _gatesText.text = _builder.ToString();
        }

        /// <summary>The host's tick pacing (<see cref="TimeControls.StateLabel"/>), beside the date it moves.
        /// Not from the snapshot: whether the host is asking for ticks is the host's own state.</summary>
        public void ShowTime(string state)
        {
            Build();
            _time.text = state ?? string.Empty;
        }

        /// <summary>Shows <paramref name="snapshot"/>. Called at the shell's refresh rate, not per frame.</summary>
        public void Render(GodViewSnapshot snapshot)
        {
            Build();

            if (!snapshot.ContentLoaded)
            {
                // GodViewSnapshot.ContentLoaded's own doc: say so, rather than draw an empty civilization.
                _place.text = "Core content not loaded.";
                _place.color = UiStyle.RefusalInk;
                _needs.text = string.Empty;
                _era.text = string.Empty;
                _eraIcon.gameObject.SetActive(false);
                _gates.SetActive(false);
                _shownGates.Clear();
                _lastEra = null;
                _date.text = string.Empty;
                _conditions.text = string.Empty;
                return;
            }

            _place.color = UiStyle.Ink;
            _place.text = FormatPlace(snapshot);
            _needs.text = FormatNeeds(snapshot);
            EraOutlook era = snapshot.Era;
            _lastEra = era;
            _era.text = EraText(era.ReachedEraLabel, era.FrontierEraLabel, era.GatesFinished, era.GatesTotal);
            Sprite icon = UiArt.Icon(UiArt.Eras, era.ReachedEraDefName ?? era.FrontierEraDefName);
            _eraIcon.sprite = icon;
            _eraIcon.gameObject.SetActive(icon != null);
            if (_gates.activeSelf) ShowGates(era);
            _date.text = snapshot.DateTimeLabel;
            _conditions.text = FormatConditions(snapshot.Conditions);
        }

        private string FormatPlace(GodViewSnapshot s)
        {
            CivilizationSummary civ = s.Civilization;
            if (civ.SettlementCount == 0) return "No settlement founded";

            SettlementSummary focused = FindFocused(s);
            _builder.Clear();
            if (focused != null)
            {
                _builder.Append(focused.Name).Append("  ·  Population ")
                    .Append(focused.TotalPopulation.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                _builder.Append("Civilization  ·  ")
                    .Append(civ.SettlementCount.ToString(CultureInfo.InvariantCulture))
                    .Append(civ.SettlementCount == 1 ? " settlement  ·  Population " : " settlements  ·  Population ")
                    .Append(civ.TotalPopulation.ToString(CultureInfo.InvariantCulture));
            }
            return _builder.ToString();
        }

        private string FormatNeeds(GodViewSnapshot s)
        {
            // The same place FormatPlace names: the focused settlement, or the civilization with none.
            SettlementSummary focused = FindFocused(s);
            return focused != null
                ? FormatNeeds(focused.TotalPopulation, focused.MeanFoodNeed, focused.MeanMood, focused.MeanHealth)
                : FormatNeeds(s.Civilization.TotalPopulation, s.Civilization.MeanFoodNeed, s.Civilization.MeanMood,
                    s.Civilization.MeanHealth);
        }

        private string FormatNeeds(int population, float food, float mood, float health)
        {
            // A mean over nobody is not zero, it is nothing. Printing "Food 0%" for an empty place
            // would read as a famine.
            if (population == 0) return "Food —   Mood —   Health —";

            _builder.Clear();
            _builder.Append("Food ").Append(Percent(food))
                .Append("   Mood ").Append(Percent(mood))
                .Append("   Health ").Append(Percent(health));
            return _builder.ToString();
        }

        private string FormatConditions(IReadOnlyList<ConditionLine> conditions)
        {
            if (conditions.Count == 0) return string.Empty;

            _builder.Clear();
            for (int i = 0; i < conditions.Count; i++)
            {
                if (i > 0) _builder.Append(", ");
                _builder.Append(conditions[i].Label).Append(" (").Append(conditions[i].TimeLeftLabel).Append(')');
            }
            return _builder.ToString();
        }

        /// <summary>The settlement the god is attending, by the snapshot's own focus, or null with none.</summary>
        public static SettlementSummary FindFocused(GodViewSnapshot s)
        {
            if (!s.FocusedSettlementTile.HasValue) return null;

            int tile = s.FocusedSettlementTile.Value;
            for (int i = 0; i < s.Settlements.Count; i++)
            {
                if (s.Settlements[i].Tile == tile) return s.Settlements[i];
            }
            return null;
        }

        private static string Percent(float fraction) =>
            Mathf.RoundToInt(Mathf.Clamp01(fraction) * 100f).ToString(CultureInfo.InvariantCulture) + "%";
    }
}
