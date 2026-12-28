using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Which settlement the map shows, chosen only through <see cref="GodCommands.OpenSettlement"/>: the
    /// god's attention moves there and its interior is generated if it has none. The map view then follows
    /// on its own, because <c>MapRenderer</c> captures the focused settlement
    /// (<see cref="SimWorld.Map.View.MapViewSnapshot.Capture()"/>), never a tile the host remembered.
    ///
    /// <para/>The open settlement is read back from <see cref="GodViewSnapshot.FocusedSettlementTile"/> on
    /// every render, so a focus the simulation moved on its own (the town was destroyed) shows as it is.
    ///
    /// <para/><b>Shown only when there is a choice to make</b>: more than one settlement, or one with
    /// nobody attending it. A solo start with its one town open has nothing to pick, and a list of one
    /// answers no question (§9).
    /// </summary>
    public sealed class SettlementPicker : MonoBehaviour
    {
        private const float ButtonWidth = 72f;
        private const float ButtonHeight = 26f;

        private readonly List<Row> _rows = new List<Row>();

        private RectTransform _list;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        /// <summary>Whether <paramref name="snapshot"/> gives the player a settlement choice.</summary>
        public static bool HasChoice(GodViewSnapshot snapshot) =>
            snapshot.Settlements.Count > 1
            || (snapshot.Settlements.Count == 1 && !snapshot.FocusedSettlementTile.HasValue);

        public void Build()
        {
            if (_list != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, 0f, 0f);

            RectTransform header = UiStyle.CreateRect("Header", inner);
            UiStyle.AddFill(header.gameObject, UiStyle.Trim);
            UiStyle.AddHorizontalRun(header.gameObject, UiStyle.Padding, 0f);
            UiStyle.Size(header.gameObject, -1f, 30f);
            UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyles.Bold).text = Strings.Get("picker.title");

            _feedbackRow = UiStyle.CreateRect("FeedbackRow", inner).gameObject;
            UiStyle.AddVerticalStack(_feedbackRow, UiStyle.Padding, 0f);
            _feedback = UiStyle.CreateText("Feedback", _feedbackRow.transform, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic);
            _feedbackRow.SetActive(false);

            _list = UiStyle.CreateRect("Rows", inner);
            UiStyle.AddVerticalStack(_list.gameObject, UiStyle.Padding, UiStyle.Spacing);
        }

        public void Render(GodViewSnapshot snapshot)
        {
            Build();

            IReadOnlyList<SettlementSummary> settlements = snapshot.Settlements;
            while (_rows.Count < settlements.Count) _rows.Add(CreateRow(_list));

            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                bool used = i < settlements.Count;
                row.Root.SetActive(used);
                if (!used) continue;

                SettlementSummary s = settlements[i];
                bool open = snapshot.FocusedSettlementTile == s.Tile;
                row.Tile = s.Tile;
                row.Label.text = s.Name + "  ·  " + s.TotalPopulation.ToString(CultureInfo.InvariantCulture);
                row.State.gameObject.SetActive(open);
                row.Action.SetActive(!open);
            }
        }

        private Row CreateRow(Transform parent)
        {
            var row = new Row();

            RectTransform root = UiStyle.CreateRect("Settlement", parent);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(root.gameObject, 0f, UiStyle.Padding);
            run.childForceExpandWidth = false;
            row.Root = root.gameObject;

            row.Label = UiStyle.CreateText("Label", root, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            UiStyle.Size(row.Label.gameObject, -1f, ButtonHeight).flexibleWidth = 1f;

            row.State = UiStyle.CreateText("State", root, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            row.State.text = Strings.Get("picker.shown");
            UiStyle.Size(row.State.gameObject, ButtonWidth, ButtonHeight);

            Button button = UiStyle.CreateButton("Open", root, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI label);
            label.text = Strings.Get("picker.open");
            UiStyle.Size(button.gameObject, ButtonWidth, ButtonHeight);
            UiLever.Tag(button, Lever.OpenSettlement);
            button.onClick.AddListener(() => OnOpen(row));
            row.Action = button.gameObject;

            return row;
        }

        private void OnOpen(Row row)
        {
            // Verbatim, success or refusal: UnknownSettlement for a town gone since the last render says so.
            GodCommandResult result = GodCommands.OpenSettlement(row.Tile);
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done || result.Outcome == GodCommandOutcome.NoChange
                ? UiStyle.Ink
                : UiStyle.RefusalInk;
            Render(GodViewSnapshot.Capture());
        }

        private sealed class Row
        {
            public GameObject Root;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI State;
            public GameObject Action;
            public int Tile;
        }
    }
}
