using System.Collections.Generic;
using System.Text;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The Work screen of the <see cref="RegisterWindow"/> (RimWorld's work tab): every work type a column,
    /// every citizen a row (<see cref="GodViewSnapshot.WorkPrioritiesOf"/>), and in each cell the priority the
    /// AI scans by. Clicking a cell asks <see cref="GodCommands.SetWorkPriority"/> for the next number,
    /// 1 to 4 then never, and a right-click steps back the other way (<see cref="PreviousPriority"/>), as RimWorld's
    /// work tab does, so one click too many is one right-click to undo rather than four more clicks round. The
    /// core's answer is shown verbatim.
    ///
    /// <para/><b>What outranks the grid is shown above it.</b> An edict in force asks for its work ahead of
    /// every priority here (see <see cref="WorkPriorityTable"/>), so each one is listed with the core's own
    /// reason. That reason is where the core says "nobody is allowed to do" an edict's work, so the player
    /// sees the stall beside the grid that can lift it.
    ///
    /// <para/><b>Work a citizen cannot do has no control.</b> Its cell is a dash, and the lines under the grid
    /// give the core's reason, verbatim, grouped by citizen and reason. A citizen whose work is only switched
    /// on and off (<see cref="WorkPriorityRow.ManualPriorities"/> off) has their numbers drawn muted: the core
    /// reads every enabled cell as 3 until a number is set.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorkPrioritiesPanel : MonoBehaviour
    {
        private const float NameWidth = 140f;
        // Wide enough for the longest order word, "Later", in the bold small type (naming round 3 replaced 1-4).
        private const float CellWidth = 50f;
        private const float CellHeight = 24f;
        private const float HeaderHeight = 40f;
        private const string Dash = "—";

        private readonly List<Line> _lines = new List<Line>();
        private readonly List<TextMeshProUGUI> _headers = new List<TextMeshProUGUI>();
        private readonly List<string> _shownRows = new List<string>();
        private readonly List<string> _shownBarred = new List<string>();
        private readonly List<string> _shownOrders = new List<string>();
        private readonly StringBuilder _text = new StringBuilder(256);

        private RectTransform _grid;
        private RectTransform _pinned;

        /// <summary>The names as the frozen column shows them, and how far it is slid down.</summary>
        public IEnumerable<string> ShownPinnedNames
        {
            get { foreach (Line l in _lines) if (l.Pinned.gameObject.activeSelf) yield return l.Pinned.text; }
        }

        public float PinnedOffset => _pinned != null ? _pinned.anchoredPosition.y : 0f;
        private RectTransform _headerRow;
        private TextMeshProUGUI _orders;
        private TextMeshProUGUI _legend;
        private TextMeshProUGUI _barred;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;
        private int? _tile;

        /// <summary>Rows as drawn: the name, then each cell's text, "|"-separated.</summary>
        public IReadOnlyList<string> ShownRows => _shownRows;

        /// <summary>The column headers as drawn.</summary>
        public IEnumerable<string> ShownColumns
        {
            get { foreach (TextMeshProUGUI t in _headers) if (t.gameObject.activeSelf) yield return t.text; }
        }

        public IReadOnlyList<string> ShownBarred => _shownBarred;

        public IReadOnlyList<string> ShownOrders => _shownOrders;

        public string ShownLegend => _legend != null ? _legend.text : null;

        /// <summary>The whole key, on the legend line's hover.</summary>
        public string ShownLegendTip => UiHelpLine.TipOf(_legend);

        /// <summary>The key as the line shows it: the order of the four words and what a blank cell means. The rest
        /// (<see cref="Legend"/>) is on its hover, read once (UI round 2, batch 4).</summary>
        public const string LegendShort = "First, then Soon, Later, Last. Blank: left alone.";

        /// <summary>The grid's key, in the core's words for <see cref="WorkPriorityRow.ManualPriorities"/>.</summary>
        public const string Legend =
            "First is taken up before Soon, Soon before Later, Later before Last; an empty cell is work they leave alone. "
            + "Grey: this citizen's work is only switched on or off, not put in order; choosing an order for one puts it in order. "
            + "Click a cell for the next order, right-click to step back.";

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        // ---- the view model ----

        /// <summary>What a click asks for next: 1, 2, 3, 4, then 0 (left alone), then 1 again.</summary>
        public static int NextPriority(int priority) => priority >= WorkPriorityTable.LowestPriority ? 0 : priority + 1;

        /// <summary>What a right-click asks for: the step before <see cref="NextPriority"/>'s, 1 to 0 (left alone),
        /// 0 to 4, then 3, 2, 1.</summary>
        public static int PreviousPriority(int priority) => priority <= 0 ? WorkPriorityTable.LowestPriority : priority - 1;

        public static string CellText(WorkPriorityCell cell)
        {
            if (cell.Disabled) return Dash;
            return PriorityText(cell.Priority);
        }

        /// <summary>A priority in the core's words (<see cref="WorkPriorityTable.PriorityWord"/>), capitalised:
        /// "First" for 1 through "Last" for 4, and empty for 0, the work left alone.</summary>
        public static string PriorityText(int priority)
        {
            if (priority <= 0) return "";
            string word = WorkPriorityTable.PriorityWord(priority);
            return char.ToUpperInvariant(word[0]) + word.Substring(1);
        }

        /// <summary>"Name cannot do A, B: reason" — one line per citizen and reason, in column order.</summary>
        public static List<string> BarredLines(WorkPriorityTable table)
        {
            var lines = new List<string>();
            var byReason = new List<(string reason, List<string> labels)>();
            foreach (WorkPriorityRow row in table.Rows)
            {
                byReason.Clear();
                for (int i = 0; i < row.Cells.Count; i++)
                {
                    WorkPriorityCell cell = row.Cells[i];
                    if (!cell.Disabled) continue;
                    string reason = cell.DisabledReason ?? "";
                    int at = byReason.FindIndex(x => x.reason == reason);
                    if (at < 0) { byReason.Add((reason, new List<string>())); at = byReason.Count - 1; }
                    byReason[at].labels.Add(table.WorkTypes[i].Label);
                }
                foreach ((string reason, List<string> labels) in byReason) lines.Add(BarredLine(row.Name, labels, reason));
            }
            return lines;
        }

        public static string BarredLine(string name, IReadOnlyList<string> workLabels, string reason)
        {
            string line = name + " cannot do " + string.Join(", ", workLabels);
            return string.IsNullOrEmpty(reason) ? line + "." : line + ": " + reason;
        }

        /// <summary>The edicts that stand above the grid: every one in force or suspended, with the core's reason.</summary>
        public static List<string> StandingOrders(IReadOnlyList<EdictOption> edicts)
        {
            var lines = new List<string>();
            foreach (EdictOption e in edicts)
            {
                if (e.Availability == EdictAvailability.Active || e.Availability == EdictAvailability.Suspended)
                    lines.Add(e.Label + ": " + e.Reason);
            }
            return lines;
        }

        // ---- the screen ----

        public void Build()
        {
            if (_grid != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 0f);

            RectTransform top = UiStyle.CreateRect("Notes", transform);
            UiStyle.AddVerticalStack(top.gameObject, UiStyle.Padding, 2f);
            _orders = UiStyle.CreateText("StandingOrders", top, UiStyle.SmallSize, UiStyle.Ink);
            _legend = UiHelpLine.Create("Legend", top, LegendShort, Legend, UiStyle.MutedInk, FontStyles.Italic);
            _feedbackRow = UiStyle.CreateText("Feedback", top, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic).gameObject;
            _feedback = _feedbackRow.GetComponent<TextMeshProUGUI>();
            _feedbackRow.SetActive(false);

            // The column names stay put while the citizens scroll under them: a clipped strip of their own
            // above the scrolling rows, slid sideways with the rows (FollowScroll) so each name keeps its column.
            RectTransform headerView = UiStyle.CreateRect("ColumnsView", transform);
            headerView.gameObject.AddComponent<RectMask2D>();
            UiStyle.Size(headerView.gameObject, -1f, HeaderHeight).flexibleWidth = 1f;
            _headerRow = Row("Columns", headerView);
            _headerRow.anchorMin = _headerRow.anchorMax = new Vector2(0f, 1f);
            _headerRow.pivot = new Vector2(0f, 1f);
            _headerRow.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            _headerRow.sizeDelta = new Vector2(0f, HeaderHeight);
            _headerRow.anchoredPosition = new Vector2(UiStyle.Padding, 0f);
            // Over the scrolling header, the corner above the frozen names.
            RectTransform cornerPin = UiStyle.CreateRect("CornerPinned", headerView);
            cornerPin.anchorMin = Vector2.zero;
            cornerPin.anchorMax = new Vector2(0f, 1f);
            cornerPin.pivot = new Vector2(0f, 1f);
            cornerPin.sizeDelta = new Vector2(UiStyle.Padding + NameWidth, 0f);
            UiStyle.AddFill(cornerPin.gameObject, UiStyle.PanelFill).raycastTarget = false;
            TextMeshProUGUI cornerText = UiStyle.CreateText("Text", cornerPin, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Bold);
            cornerText.text = "Citizen";
            cornerText.alignment = TextAlignmentOptions.BottomLeft;
            RectTransform ct = (RectTransform)cornerText.transform;
            ct.anchorMin = Vector2.zero;
            ct.anchorMax = Vector2.one;
            ct.offsetMin = new Vector2(UiStyle.Padding, 0f);
            ct.offsetMax = Vector2.zero;

            _grid = UiScroll.Create(transform, horizontal: true, padding: UiStyle.Padding, spacing: 1f);

            // The names stay put sideways too: a column of their own over the rows' left edge, drawn after the
            // rows so the cells pass under it, slid up and down with them (FollowScroll).
            var view = (RectTransform)_grid.parent;
            // The scroll clamps the rows in its own LateUpdate, which may run after this panel's: follow its
            // answer too, or the names keep a position the rows never reached (the round-4 capture).
            view.GetComponent<ScrollRect>().onValueChanged.AddListener(_ => FollowScroll());
            RectTransform pinned = UiStyle.CreateRect("NamesPinned", view);
            pinned.anchorMin = Vector2.zero;
            pinned.anchorMax = new Vector2(0f, 1f);
            pinned.pivot = new Vector2(0f, 1f);
            pinned.sizeDelta = new Vector2(UiStyle.Padding + NameWidth, 0f);
            pinned.anchoredPosition = Vector2.zero;
            UiStyle.AddFill(pinned.gameObject, UiStyle.PanelFill).raycastTarget = false;
            _pinned = UiStyle.CreateRect("Names", pinned);
            _pinned.anchorMin = new Vector2(0f, 1f);
            _pinned.anchorMax = Vector2.one;
            _pinned.pivot = new Vector2(0f, 1f);
            _pinned.sizeDelta = Vector2.zero;
            UiStyle.AddVerticalStack(_pinned.gameObject, UiStyle.Padding, 1f);
            _pinned.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            TextMeshProUGUI corner = UiStyle.CreateText("Corner", _headerRow, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Bold);
            corner.text = "Citizen";
            corner.alignment = TextAlignmentOptions.BottomLeft;
            UiStyle.Size(corner.gameObject, NameWidth, HeaderHeight);
            UiStyle.Size(_headerRow.gameObject, -1f, HeaderHeight);

            RectTransform bottom = UiStyle.CreateRect("Barred", transform);
            UiStyle.AddVerticalStack(bottom.gameObject, UiStyle.Padding, 0f);
            _barred = UiStyle.CreateText("Lines", bottom, UiStyle.SmallSize, UiStyle.RefusalInk);
        }

        /// <summary>Whether the column names are outside the scrolling rows, so they stay on screen.</summary>
        public bool HeadersFrozen => _headerRow != null && _grid != null && !_headerRow.IsChildOf(_grid);

        /// <summary>Where the column names sit sideways: the rows' own scroll, plus the rows' padding.</summary>
        public float HeaderOffset => _headerRow != null ? _headerRow.anchoredPosition.x : 0f;

        /// <summary>Slides the column names with the rows' sideways scroll. Every frame; no allocation.</summary>
        public void FollowScroll()
        {
            if (_headerRow == null) return;
            float x = UiStyle.Padding + _grid.anchoredPosition.x;
            if (!Mathf.Approximately(_headerRow.anchoredPosition.x, x)) _headerRow.anchoredPosition = new Vector2(x, 0f);
            float y = _grid.anchoredPosition.y;
            if (!Mathf.Approximately(_pinned.anchoredPosition.y, y)) _pinned.anchoredPosition = new Vector2(0f, y);
        }

        private void LateUpdate() => FollowScroll();

        private static RectTransform Row(string name, Transform parent)
        {
            RectTransform row = UiStyle.CreateRect(name, parent);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(row.gameObject, 0f, 2f);
            run.childAlignment = TextAnchor.MiddleLeft;
            return row;
        }

        /// <summary>Draws <paramref name="table"/> (null: no settlement open) and the edicts that outrank it.</summary>
        public void Render(int? tile, WorkPriorityTable table, IReadOnlyList<EdictOption> edicts)
        {
            Build();
            _tile = tile;
            _shownRows.Clear();
            _shownBarred.Clear();
            _shownOrders.Clear();

            _shownOrders.AddRange(StandingOrders(edicts));
            _orders.text = _shownOrders.Count == 0
                ? "No edict is in force; these priorities decide routine work."
                : "Edicts in force come before these priorities:\n" + string.Join("\n", _shownOrders);

            int columns = table != null ? table.WorkTypes.Count : 0;
            while (_headers.Count < columns)
            {
                TextMeshProUGUI header = UiStyle.CreateText("Column", _headerRow, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
                header.textWrappingMode = TextWrappingModes.NoWrap;
                UiStyle.Size(header.gameObject, CellWidth, HeaderHeight);
                _headers.Add(header);
            }
            for (int c = 0; c < _headers.Count; c++)
            {
                bool on = c < columns;
                _headers[c].gameObject.SetActive(on);
                if (!on) continue;
                _headers[c].text = table.WorkTypes[c].LabelShort;
                // Staggered, as RimWorld's work tab does, so short columns can carry longer names.
                // The first starts at its column's left edge: centred, a long name ran under the frozen corner ("ire watch").
                _headers[c].alignment = c == 0 ? TextAlignmentOptions.TopLeft : c % 2 == 0 ? TextAlignmentOptions.Top : TextAlignmentOptions.Bottom;
            }

            int rows = table != null ? table.Rows.Count : 0;
            while (_lines.Count < rows) _lines.Add(CreateLine());
            for (int r = 0; r < _lines.Count; r++)
            {
                Line line = _lines[r];
                line.Root.SetActive(r < rows);
                line.Pinned.gameObject.SetActive(r < rows);
                if (r < rows) Apply(line, table.Rows[r], table, columns);
            }

            _shownBarred.AddRange(table != null ? BarredLines(table) : new List<string>());
            _barred.text = table == null ? "No settlement is open." : string.Join("\n", _shownBarred);
            _barred.gameObject.SetActive(table == null || _shownBarred.Count > 0);
        }

        private void Apply(Line line, WorkPriorityRow row, WorkPriorityTable table, int columns)
        {
            line.ThingId = row.ThingId;
            // The name alone: an on/off citizen's numbers are grey, which the legend explains (playtest 3).
            line.Name.text = row.Name;
            line.Pinned.text = line.Name.text;
            while (line.Cells.Count < columns) line.Cells.Add(CreateCell(line));

            _text.Clear();
            _text.Append(row.Name);
            for (int c = 0; c < line.Cells.Count; c++)
            {
                Cell cell = line.Cells[c];
                bool on = c < columns;
                cell.Root.SetActive(on);
                if (!on) continue;

                WorkPriorityCell value = row.Cells[c];
                cell.WorkType = table.WorkTypes[c].DefName;
                cell.Priority = value.Priority;
                cell.Label.text = CellText(value);
                cell.Button.gameObject.SetActive(!value.Disabled);
                cell.Dash.gameObject.SetActive(value.Disabled);
                cell.Label.color = row.ManualPriorities ? UiStyle.TimberDark : UiStyle.MutedInk;
                cell.Fill.color = value.Priority == 0 ? UiStyle.Plaster : UiStyle.Thatch;
                _text.Append('|').Append(CellText(value));
            }
            _shownRows.Add(_text.ToString());
        }

        private Line CreateLine()
        {
            var line = new Line { Root = Row("Citizen", _grid).gameObject };
            UiStyle.Size(line.Root, -1f, CellHeight);
            line.Name = UiStyle.CreateText("Name", line.Root.transform, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
            line.Name.overflowMode = TextOverflowModes.Truncate;
            UiStyle.Size(line.Name.gameObject, NameWidth, CellHeight);
            line.Pinned = UiStyle.CreateText("Name", _pinned, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
            line.Pinned.overflowMode = TextOverflowModes.Truncate;
            line.Pinned.alignment = line.Name.alignment;
            line.Pinned.raycastTarget = false;
            UiStyle.Size(line.Pinned.gameObject, NameWidth, CellHeight);
            return line;
        }

        private Cell CreateCell(Line line)
        {
            var cell = new Cell();
            RectTransform root = UiStyle.CreateRect("Cell", line.Root.transform);
            UiStyle.Size(root.gameObject, CellWidth, CellHeight);
            cell.Root = root.gameObject;

            cell.Button = UiStyle.CreateButton("Set", root, UiStyle.Thatch, UiStyle.TimberDark, out cell.Label);
            UiStyle.Stretch((RectTransform)cell.Button.transform, 0f);
            cell.Label.fontSize = UiStyle.SmallSize;
            cell.Label.textWrappingMode = TextWrappingModes.NoWrap; // a word never breaks across two lines
            cell.Fill = (Image)cell.Button.targetGraphic;
            UiLever.Tag(cell.Button, Lever.SetWorkPriority);
            // One listener for the cell's lifetime; it reads whatever citizen and work the cell holds now.
            cell.Button.onClick.AddListener(() => OnClicked(line, cell));
            // The right button, which a Button ignores, steps the order back.
            UiRightClick.On(cell.Button.gameObject).Clicked = () => OnClicked(line, cell, back: true);

            cell.Dash = UiStyle.CreateText("Barred", root, UiStyle.SmallSize, UiStyle.MutedInk);
            cell.Dash.text = Dash;
            cell.Dash.alignment = TextAlignmentOptions.Center;
            UiStyle.Stretch((RectTransform)cell.Dash.transform, 0f);
            return cell;
        }

        private void OnClicked(Line line, Cell cell, bool back = false)
        {
            if (!cell.Button.gameObject.activeSelf || !cell.Button.interactable) return;
            int asked = back ? PreviousPriority(cell.Priority) : NextPriority(cell.Priority);
            GodCommandResult result = GodCommands.SetWorkPriority(line.ThingId, cell.WorkType, asked);
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            _answerAt = Time.unscaledTime;
            if (_tile.HasValue) Render(_tile, GodViewSnapshot.WorkPrioritiesOf(_tile.Value), GodViewSnapshot.Capture().Edicts);
        }

        private float _answerAt;

        // The answer to the last press goes after a few seconds and when the page is hidden (UiAnswerLine).
        private void Update()
        {
            if (_feedbackRow != null && _feedbackRow.activeSelf && UiAnswerLine.Expired(_answerAt, Time.unscaledTime))
                _feedbackRow.SetActive(false);
        }

        private void OnDisable() => ClearAnswer();

        /// <summary>Takes the answer to the last press off the page: the window does this when the page is left, as
        /// edit mode runs no <c>OnDisable</c>.</summary>
        public void ClearAnswer()
        {
            if (_feedbackRow != null && _feedbackRow.activeSelf) _feedbackRow.SetActive(false);
        }

        /// <summary>Right-clicks the cell for <paramref name="workTypeDefName"/> in the row of
        /// <paramref name="citizenThingId"/>, as a player would. False when there is no such control.</summary>
        public bool ClickBack(int citizenThingId, string workTypeDefName)
        {
            foreach (Line line in _lines)
            {
                if (!line.Root.activeSelf || line.ThingId != citizenThingId) continue;
                foreach (Cell cell in line.Cells)
                {
                    if (cell.Root.activeSelf && cell.WorkType == workTypeDefName && cell.Button.gameObject.activeSelf)
                    {
                        cell.Button.GetComponent<UiRightClick>().Clicked();
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Clicks the cell for <paramref name="workTypeDefName"/> in the row of
        /// <paramref name="citizenThingId"/>, as a player would. False when there is no such control.</summary>
        public bool Click(int citizenThingId, string workTypeDefName)
        {
            foreach (Line line in _lines)
            {
                if (!line.Root.activeSelf || line.ThingId != citizenThingId) continue;
                foreach (Cell cell in line.Cells)
                {
                    if (cell.Root.activeSelf && cell.WorkType == workTypeDefName && cell.Button.gameObject.activeSelf)
                    {
                        cell.Button.onClick.Invoke();
                        return true;
                    }
                }
            }
            return false;
        }

        private sealed class Line
        {
            public GameObject Root;
            public TextMeshProUGUI Name;
            public TextMeshProUGUI Pinned;
            public int ThingId;
            public readonly List<Cell> Cells = new List<Cell>();
        }

        private sealed class Cell
        {
            public GameObject Root;
            public Button Button;
            public Image Fill;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Dash;
            public string WorkType;
            public int Priority;
        }
    }
}
