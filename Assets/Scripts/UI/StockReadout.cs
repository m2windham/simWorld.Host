using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// What the focused settlement has in store, in the settlement register, down the left under the time
    /// and menu buttons. The question it answers is the one behind every build order and behind the choice
    /// between hunting and farming: is there wood, is there stone, is there food.
    ///
    /// <para/><b>Printed, not derived.</b> The lines are <see cref="SettlementSummary.Stock"/> in the core's
    /// own order (most important first), each its <see cref="StockLine.Label"/> and
    /// <see cref="StockLine.Count"/>, and the food figure is <see cref="SettlementSummary.StoredNutrition"/>
    /// as a number. The host adds nothing up and ranks nothing. Only the first <see cref="MaxLines"/> kinds
    /// are listed, so a rich settlement does not grow the panel down over the map; how many kinds are left
    /// out is said, with <see cref="SettlementSummary.StoredUnits"/> as the total across all of them.
    ///
    /// <para/>With no settlement in focus, or one that holds nothing, the panel is not on screen at all: an
    /// empty box would say "there is a store and it is empty" about a place that may have no store.
    /// </summary>
    public sealed class StockReadout : MonoBehaviour
    {
        /// <summary>Kinds listed before the rest are summarised in one line.</summary>
        public const int MaxLines = 6;

        private readonly StringBuilder _labels = new StringBuilder(128);
        private readonly StringBuilder _counts = new StringBuilder(64);
        private readonly List<string> _shown = new List<string>();

        private Text _labelColumn;
        private Text _countColumn;
        private Text _rest;

        /// <summary>The lines on screen, top to bottom, each "label count"; empty when the panel is hidden.</summary>
        public IReadOnlyList<string> ShownLines => _shown;

        /// <summary>The line under the list that accounts for the kinds not listed, or null when all are.</summary>
        public string ShownRest => _rest != null && _rest.gameObject.activeSelf ? _rest.text : null;

        /// <summary>Builds the panel inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_labelColumn != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, 0f, 0f);

            RectTransform header = UiStyle.CreateRect("Header", inner);
            UiStyle.AddFill(header.gameObject, UiStyle.Trim);
            UiStyle.AddHorizontalRun(header.gameObject, UiStyle.Padding, 0f);
            UiStyle.Size(header.gameObject, -1f, 26f);
            UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyle.Bold).text = "Stock";

            RectTransform body = UiStyle.CreateRect("Body", inner);
            UiStyle.AddVerticalStack(body.gameObject, UiStyle.Padding, 2f);

            // Two columns of one Text each: names on the left, counts against the right edge.
            RectTransform columns = UiStyle.CreateRect("Lines", body);
            UiStyle.AddHorizontalRun(columns.gameObject, 0f, UiStyle.Padding).childAlignment = TextAnchor.UpperLeft;
            _labelColumn = UiStyle.CreateText("Labels", columns, UiStyle.SmallSize, UiStyle.Ink);
            _labelColumn.alignment = TextAnchor.UpperLeft;
            UiStyle.Size(_labelColumn.gameObject, -1f, -1f).flexibleWidth = 1f;
            _countColumn = UiStyle.CreateText("Counts", columns, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Bold);
            _countColumn.alignment = TextAnchor.UpperRight;
            _countColumn.horizontalOverflow = HorizontalWrapMode.Overflow;

            _rest = UiStyle.CreateText("Rest", body, UiStyle.SmallSize, UiStyle.MutedInk, FontStyle.Italic);
        }

        /// <summary>Shows <paramref name="settlement"/>'s stock, or hides the panel when there is none to show.</summary>
        public void Render(SettlementSummary settlement)
        {
            Build();
            _shown.Clear();

            if (settlement == null || settlement.Stock.Count == 0)
            {
                gameObject.SetActive(false);
                return;
            }
            gameObject.SetActive(true);

            _labels.Clear();
            _counts.Clear();
            Add("Nutrition", settlement.StoredNutrition.ToString("0.#", CultureInfo.InvariantCulture));

            IReadOnlyList<StockLine> stock = settlement.Stock;
            int listed = Mathf.Min(MaxLines, stock.Count);
            for (int i = 0; i < listed; i++) Add(stock[i].Label, stock[i].Count.ToString(CultureInfo.InvariantCulture));

            _labelColumn.text = _labels.ToString();
            _countColumn.text = _counts.ToString();

            int unlisted = stock.Count - listed;
            _rest.gameObject.SetActive(unlisted > 0);
            if (unlisted > 0)
            {
                _rest.text = "and " + unlisted.ToString(CultureInfo.InvariantCulture)
                    + (unlisted == 1 ? " more kind; " : " more kinds; ")
                    + settlement.StoredUnits.ToString(CultureInfo.InvariantCulture) + " units in all";
            }
        }

        private void Add(string label, string count)
        {
            if (_shown.Count > 0)
            {
                _labels.Append('\n');
                _counts.Append('\n');
            }
            _labels.Append(label);
            _counts.Append(count);
            _shown.Add(label + " " + count);
        }
    }
}
