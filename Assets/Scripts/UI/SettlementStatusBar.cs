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
    /// know which era they are in, and what would move them to the next: the era they are in, the next one and
    /// how far toward it (<see cref="EraOutlook.Progress"/>: its research gates and its conditions together, not
    /// <c>CivilizationSummary.EraProgress</c>, which counts every project of the era). A click opens the
    /// <see cref="EraPanel"/>: the missing gates, the conditions, what the era opened, renewal and rivals.</item>
    /// <item><b>Date</b>: <see cref="GodViewSnapshot.DateTimeLabel"/> verbatim; it names the quadrum, so
    /// the season comes with it, and the hour, so the clock is seen to move within a day.</item>
    /// </list>
    /// Resource counts are <see cref="StockReadout"/>'s, not the bar's; conditions in force (a drought, a heat
    /// wave) are chips at the head of the <see cref="AlertsStrip"/>, where a long one cannot push the date off.
    ///
    /// <para/><b>Layout, in priority order</b>: settlement and population, food, mood and health, the era, the
    /// date, the speed. Each value is drawn whole, at its own width, left to right. When the line is longer
    /// than the bar (a long name, a speed falling behind, "(slowed to 61%)"), it tightens in steps
    /// (<see cref="Tightness"/>): first the smaller type for all but the name, then the era without
    /// "toward". Only if that is still too long are the speed and then the date cut at the bar's edge; the
    /// name, the means and the era never are.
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
        private Text _time;
        private LayoutElement[] _slots;
        private Text[] _texts;
        private string _eraFull, _eraShort;

        /// <summary>How far the bar had to tighten to fit its line: 0 not at all, 1 smaller type, 2 the short
        /// era as well, 3 the speed and the date cut too.</summary>
        public int Tightness { get; private set; }
        private Image _eraIcon;
        private GameObject _gates;
        private EraPanel _eraPanel;
        private GodViewSnapshot _lastSnapshot;
        private static readonly List<string> NoGates = new List<string>();

        // Read-back of what is drawn, for a test assembly that does not reference UnityEngine.UI.
        public string ShownPlace => _place != null ? _place.text : null;
        public string ShownNeeds => _needs != null ? _needs.text : null;
        public string ShownDate => _date != null ? _date.text : null;
        public string ShownTime => _time != null ? _time.text : null;
        public string ShownEra => _era != null ? _era.text : null;

        /// <summary>The missing gates as listed when the era panel is open; empty when it is closed.</summary>
        public IReadOnlyList<string> ShownGates => GatesOpen ? _eraPanel.ShownGates : NoGates;

        /// <summary>The era panel under the readout (shown while <see cref="GatesOpen"/>).</summary>
        public EraPanel EraPanel => _eraPanel;

        public bool GatesOpen => _gates != null && _gates.activeSelf;

        // ---- the era, in words ----

        /// <summary>The era readout: the era the civilization is in, the next and how far toward it
        /// (<see cref="EraOutlook.Progress"/>, 0-1).</summary>
        public static string EraText(string current, string next, float progress)
        {
            if (current == null) return next == null ? "No era yet" : "Toward " + next + "  " + EraPanel.Percent(progress);
            if (next == null) return current + "  ·  the last era";
            return current + "  ·  toward " + next + " " + EraPanel.Percent(progress);
        }

        /// <summary>The era readout when the bar is short of room: "Agrarian · Bronze age 43%".</summary>
        public static string ShortEraText(string current, string next, float progress)
        {
            if (current == null || next == null) return EraText(current, next, progress);
            return current + " · " + next + " " + EraPanel.Percent(progress);
        }

        /// <summary>
        /// How far a line of values must tighten to fit <paramref name="room"/> (see <see cref="Tightness"/>):
        /// <paramref name="full"/>, <paramref name="small"/> and <paramref name="shortEra"/> are its widths at
        /// each step. No room known yet (0 or less) is no tightening.
        /// </summary>
        public static int TightnessFor(float room, float full, float small, float shortEra)
        {
            if (room <= 0f || full <= room) return 0;
            if (small <= room) return 1;
            return shortEra <= room ? 2 : 3;
        }

        /// <summary>One missing gate: its name and where it stands.</summary>
        public static string GateText(string label, bool isCurrent, bool canStartNow, float progress, IReadOnlyList<string> lockedBehind)
        {
            string pct = ResearchPanel.Percent(progress);
            if (isCurrent) return label + ": being researched, " + pct;
            string state;
            if (canStartNow) state = "can start now";
            else if (lockedBehind != null && lockedBehind.Count > 0) state = "needs " + string.Join(", ", lockedBehind);
            else state = "cannot start yet";
            return progress > 0f ? label + ": " + state + " (" + pct + " done)" : label + ": " + state;
        }

        // Each value's slot is its own width, set by Fit; only the time absorbs spare width, holding it to the
        // right edge. Never wider than the slot: one line, cut where it ends.
        private static LayoutElement Slot(Text text, bool absorbs)
        {
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            LayoutElement e = text.gameObject.AddComponent<LayoutElement>();
            e.minWidth = 0f;
            e.flexibleWidth = absorbs ? 1f : 0f;
            return e;
        }

        private const float EraIconWidth = 24f;

        /// <summary>The width the values have once the run's padding, its gaps and the era icon are taken; 0
        /// before the bar has a size.</summary>
        private float Room()
        {
            var fill = (RectTransform)_place.transform.parent;
            float width = fill.rect.width;
            if (width <= 0f) return 0f;
            bool icon = _eraIcon.gameObject.activeSelf;
            int gaps = _texts.Length - 1 + (icon ? 1 : 0);
            return width - 3f * UiStyle.Padding - gaps * UiStyle.Padding - (icon ? EraIconWidth : 0f);
        }

        private float Wanted()
        {
            float sum = 0f;
            for (int i = 0; i < _texts.Length; i++) sum += _texts[i].preferredWidth;
            return sum;
        }

        // Everything but the place's name (index 0) takes the smaller type when the bar is short of room.
        private void SetType(int size)
        {
            for (int i = 1; i < _texts.Length; i++) _texts[i].fontSize = size;
        }

        /// <summary>Sizes every slot to its value, tightening the line until it fits (see <see cref="Tightness"/>).</summary>
        private void Fit()
        {
            string full = _eraFull ?? _era.text;
            _era.text = full;
            SetType(UiStyle.BodySize);
            float room = Room();
            float wantFull = Wanted(), wantSmall = wantFull, wantShort = wantFull;
            if (room > 0f && wantFull > room)
            {
                SetType(UiStyle.SmallSize);
                wantSmall = wantShort = Wanted();
                if (wantSmall > room && _eraShort != null)
                {
                    _era.text = _eraShort;
                    wantShort = Wanted();
                }
            }
            Tightness = TightnessFor(room, wantFull, wantSmall, wantShort);

            // The name, the means and the era are never cut. The speed gives way first, then the date.
            float left = room;
            for (int i = 0; i < 3; i++)
            {
                float w = _texts[i].preferredWidth;
                _slots[i].preferredWidth = w;
                _slots[i].minWidth = w;
                left -= w;
            }
            float date = _date.preferredWidth;
            _slots[3].preferredWidth = date;
            _slots[3].minWidth = room > 0f ? Mathf.Clamp(left, 0f, date) : date;
            _slots[4].preferredWidth = _time.preferredWidth;
            _slots[4].minWidth = 0f;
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
            _time = UiStyle.CreateText("Time", inner, UiStyle.BodySize, UiStyle.Ink, FontStyle.Bold);
            _time.alignment = TextAnchor.MiddleRight;

            // In priority order, which Fit's indices follow: place, needs, era, date, time.
            _texts = new[] { _place, _needs, _era, _date, _time };
            _slots = new[]
            {
                Slot(_place, absorbs: false), Slot(_needs, absorbs: false), Slot(_era, absorbs: false),
                Slot(_date, absorbs: false), Slot(_time, absorbs: true),
            };

            // The missing gates hang under the bar, outside its layout.
            RectTransform gates = UiStyle.CreateRect("EraGates", transform);
            gates.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            gates.anchorMin = new Vector2(0f, 0f);
            gates.anchorMax = new Vector2(0f, 0f);
            gates.pivot = new Vector2(0f, 1f);
            gates.sizeDelta = new Vector2(EraPanel.Width, 0f);
            // Its own sorting, so it hangs over the panels built after the bar (the left column, the alerts).
            Canvas over = gates.gameObject.AddComponent<Canvas>();
            over.overrideSorting = true;
            over.sortingOrder = 30;
            gates.gameObject.AddComponent<GraphicRaycaster>();
            RectTransform box = UiStyle.DecoratePanel(gates.gameObject, UiStyle.PanelFill, fitContent: true);
            _eraPanel = box.gameObject.AddComponent<EraPanel>();
            _eraPanel.Build();
            _gates = gates.gameObject;
            _gates.SetActive(false);
        }

        /// <summary>Opens or closes the era panel under the era readout.</summary>
        public void ToggleGates()
        {
            Build();
            _gates.SetActive(!_gates.activeSelf);
            if (_gates.activeSelf && _lastSnapshot != null) ShowGates(_lastSnapshot);
        }

        private void ShowGates(GodViewSnapshot snapshot)
        {
            // Under the era text, wherever the run put it, kept on the screen.
            var eraRect = (RectTransform)_era.transform;
            Vector3 left = transform.InverseTransformPoint(eraRect.TransformPoint(new Vector3(eraRect.rect.xMin, 0f, 0f)));
            var selfRect = (RectTransform)transform;
            float x = Mathf.Clamp(left.x - selfRect.rect.xMin, 0f, Mathf.Max(0f, selfRect.rect.width - EraPanel.Width));
            ((RectTransform)_gates.transform).anchoredPosition = new Vector2(x, -UiStyle.Spacing);
            _eraPanel.Render(snapshot.Era, snapshot.Edicts);
        }

        /// <summary>The host's tick pacing (<see cref="TimeControls.StateLabel"/>), beside the date it moves.
        /// Not from the snapshot: whether the host is asking for ticks is the host's own state.</summary>
        public void ShowTime(string state)
        {
            Build();
            string text = state ?? string.Empty;
            if (_time.text == text) return;
            _time.text = text;
            Fit();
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
                _lastSnapshot = null;
                _date.text = string.Empty;
                _eraFull = _eraShort = null;
                Fit();
                return;
            }

            _place.color = UiStyle.Ink;
            EraOutlook era = snapshot.Era;
            _lastSnapshot = snapshot;
            Sprite icon = UiArt.Icon(UiArt.Eras, era.CurrentEraDefName);
            _eraIcon.sprite = icon;
            _eraIcon.gameObject.SetActive(icon != null);
            if (_gates.activeSelf) ShowGates(snapshot);
            // The era is always the core's current one (EraOutlook.CurrentEraLabel), as the era panel and the
            // new-era card read it, so the three never name two eras at once.
            Show(FormatPlace(snapshot), FormatNeeds(snapshot),
                EraText(era.CurrentEraLabel, era.NextEraLabel, era.Progress),
                ShortEraText(era.CurrentEraLabel, era.NextEraLabel, era.Progress),
                snapshot.DateTimeLabel);
        }

        /// <summary>Lays the line out for these values (<see cref="Render"/>'s, or a test's longest ones).</summary>
        public void Show(string place, string needs, string era, string shortEra, string date)
        {
            Build();
            _place.text = place;
            _needs.text = needs;
            _eraFull = era;
            _eraShort = shortEra;
            _era.text = era;
            _date.text = date;
            Fit();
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
