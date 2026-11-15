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
    /// know which era they are in.</item>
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

        // Read-back of what is drawn, for a test assembly that does not reference UnityEngine.UI.
        public string ShownPlace => _place != null ? _place.text : null;
        public string ShownNeeds => _needs != null ? _needs.text : null;
        public string ShownDate => _date != null ? _date.text : null;
        public string ShownConditions => _conditions != null ? _conditions.text : null;
        public string ShownTime => _time != null ? _time.text : null;

        /// <summary>Builds the bar's children inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_place != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: false);
            UiStyle.AddHorizontalRun(inner.gameObject, UiStyle.Padding * 1.5f, UiStyle.Padding * 3f);

            _place = UiStyle.CreateText("Place", inner, UiStyle.TitleSize, UiStyle.Ink, FontStyle.Bold);
            _needs = UiStyle.CreateText("Needs", inner, UiStyle.BodySize, UiStyle.Ink);
            _era = UiStyle.CreateText("Era", inner, UiStyle.BodySize, UiStyle.MutedInk);
            _date = UiStyle.CreateText("Date", inner, UiStyle.BodySize, UiStyle.Ink);
            _conditions = UiStyle.CreateText("Conditions", inner, UiStyle.BodySize, UiStyle.RefusalInk, FontStyle.Bold);
            _time = UiStyle.CreateText("Time", inner, UiStyle.BodySize, UiStyle.Ink, FontStyle.Bold);

            // Single-line strip: a value that does not fit is cut, never wrapped under the bar.
            _place.horizontalOverflow = HorizontalWrapMode.Overflow;
            _needs.horizontalOverflow = HorizontalWrapMode.Overflow;
            _era.horizontalOverflow = HorizontalWrapMode.Overflow;
            _date.horizontalOverflow = HorizontalWrapMode.Overflow;
            _conditions.horizontalOverflow = HorizontalWrapMode.Overflow;
            _time.horizontalOverflow = HorizontalWrapMode.Overflow;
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
                _date.text = string.Empty;
                _conditions.text = string.Empty;
                return;
            }

            _place.color = UiStyle.Ink;
            _place.text = FormatPlace(snapshot);
            _needs.text = FormatNeeds(snapshot);
            _era.text = snapshot.Civilization.EraLabel ?? "No era reached";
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
