using System.Collections.Generic;
using SimWorld.God.View;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>One chronicle entry as the screen keeps it: the tick, the core's words, and whether the core
    /// thought it worth remembering (<see cref="ChronicleLine.IsMoment"/>).</summary>
    public readonly struct ChronicleEntryText
    {
        public ChronicleEntryText(int tick, string text, bool isMoment, string category = null, string detail = null)
        {
            Tick = tick;
            Text = text;
            IsMoment = isMoment;
            Category = category;
            Detail = detail;
        }

        public int Tick { get; }
        public string Text { get; }
        public bool IsMoment { get; }

        /// <summary>The core's kind for the line (<see cref="ChronicleLine.Category"/>); null when not known.</summary>
        public string Category { get; }

        /// <summary>The words without the category's prefix (<see cref="ChronicleLine.Detail"/>); null when not known.</summary>
        public string Detail { get; }

        /// <summary>The words shown beside a mark for <see cref="Category"/>: the detail when there is one, else the
        /// whole line. Without a mark the row shows <see cref="Text"/>, prefix and all, so nothing is lost.</summary>
        public string MarkedText => string.IsNullOrEmpty(Detail) ? Text : Detail;
    }

    /// <summary>
    /// The chronicle as a feed (<see cref="GodViewSnapshot.ChronicleSince"/>): it remembers the last tick it
    /// took and asks only for what came after, keeping the newest <see cref="Capacity"/> entries. A clock that
    /// runs backwards (a new game, a load) starts the feed over, as does <see cref="Reset"/>.
    /// </summary>
    public sealed class ChronicleFeed
    {
        public const int Capacity = 100;

        private readonly List<ChronicleEntryText> _entries = new List<ChronicleEntryText>(Capacity);

        /// <summary>The tick of the newest entry taken, -1 for none: what <see cref="GodViewSnapshot.ChronicleSince"/> is asked with.</summary>
        public int LastTick { get; private set; } = -1;

        /// <summary>Oldest first.</summary>
        public IReadOnlyList<ChronicleEntryText> Entries => _entries;

        public void Reset()
        {
            _entries.Clear();
            LastTick = -1;
        }

        /// <summary>Starts over if the game's clock (<paramref name="ticksGame"/>) is behind the feed.</summary>
        public void Follow(int ticksGame)
        {
            if (ticksGame < LastTick) Reset();
        }

        public void Append(int tick, string text, bool isMoment, string category = null, string detail = null)
        {
            _entries.Add(new ChronicleEntryText(tick, text, isMoment, category, detail));
            if (tick > LastTick) LastTick = tick;
            if (_entries.Count > Capacity) _entries.RemoveRange(0, _entries.Count - Capacity);
        }

        public void Append(IReadOnlyList<ChronicleLine> lines)
        {
            foreach (ChronicleLine line in lines) Append(line.Tick, line.Text, line.IsMoment, line.Category, line.Detail);
        }
    }

    /// <summary>
    /// The Chronicle screen of the <see cref="RegisterWindow"/>: the civilization's history as the core wrote
    /// it, newest first, each line with its day. Moments, the entries the core judged worth remembering, are
    /// in bold. Read only while the screen is open, from where it left off (<see cref="ChronicleFeed"/>).
    /// A line whose kind has an icon (<see cref="UiArt.Chronicle"/>) shows the icon and the words after the kind's
    /// prefix, with the whole line a hover away; a line without one shows its words whole (text cleanup round 2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChroniclePanel : MonoBehaviour
    {
        private const float WhenWidth = 210f; // "Day 15 of Reaptide, 5500, 23h" on one line
        private const float MarkSize = 18f;

        private readonly ChronicleFeed _feed = new ChronicleFeed();
        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private TextMeshProUGUI _empty;
        private TextMeshProUGUI _losses;
        private GameObject _lossBand;

        public ChronicleFeed Feed => _feed;

        /// <summary>Rows as drawn, newest first: "when | text", the text as the row shows it.</summary>
        public IReadOnlyList<string> ShownRows => _shown;

        public void Build()
        {
            if (_list != null) return;
            UiStyle.AddVerticalStack(gameObject, 0f, 0f);
            // Above the scroll, so the town's toll stays in view however far back the entries go.
            RectTransform band = UiStyle.CreateRect("LossBand", transform);
            int pad = Mathf.RoundToInt(UiStyle.Padding);
            UiStyle.AddVerticalStack(band.gameObject, 0f, 0f).padding = new RectOffset(pad, pad, pad / 2, 0);
            _losses = UiStyle.CreateText("Losses", band, UiStyle.SmallSize, UiStyle.Ink);
            _losses.alignment = TextAlignmentOptions.TopLeft;
            _lossBand = band.gameObject;
            _lossBand.SetActive(false);
            _list = UiScroll.Create(transform, horizontal: false, padding: UiStyle.Padding, spacing: UiStyle.Spacing);
            _empty = UiStyle.CreateText("Empty", _list, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            _empty.text = "Nothing has been recorded yet.";
        }

        /// <summary>Takes what is new since the feed's last tick and draws the feed.</summary>
        public void Render(int ticksGame) => Render(ticksGame, null);

        /// <summary>As <see cref="Render(int)"/>, with the town's toll so far (<see cref="GodViewSnapshot.Losses"/>)
        /// above the entries: how many died and of what, and how many buildings were lost, with who and what took
        /// them on the hover (<see cref="LossTally"/>).</summary>
        public void Render(int ticksGame, LossSummary losses) => Render(ticksGame, losses, 0f);

        /// <summary>As <see cref="Render(int, LossSummary)"/>, with the food lost counted in days of the town's own
        /// eating (<paramref name="nutritionPerDay"/>; 0 leaves the food out).</summary>
        public void Render(int ticksGame, LossSummary losses, float nutritionPerDay)
        {
            Build();
            string tally = LossTally.Line(losses, nutritionPerDay);
            _lossBand.SetActive(tally != null);
            if (tally != null)
            {
                if (_losses.text != tally) _losses.text = tally;
                UiTip.Set(_losses, LossTally.Tip(losses, DefLabels.LabelOf, nutritionPerDay));
            }
            _feed.Follow(ticksGame);
            _feed.Append(GodViewSnapshot.ChronicleSince(_feed.LastTick));
            Draw();
        }

        public void Reset() => _feed.Reset();

        /// <summary>The tally of what the town has lost, as drawn above the entries; null when it is hidden.</summary>
        public string ShownLosses => _lossBand != null && _lossBand.activeSelf ? _losses.text : null;

        /// <summary>The hover on the tally: who and what took them; null when there is none.</summary>
        public string ShownLossesTip => _lossBand != null && _lossBand.activeSelf ? UiTip.Of(_losses) : null;

        private void Draw()
        {
            _shown.Clear();
            IReadOnlyList<ChronicleEntryText> entries = _feed.Entries;
            _empty.gameObject.SetActive(entries.Count == 0);
            while (_rows.Count < entries.Count) _rows.Add(CreateRow());

            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                row.Root.SetActive(i < entries.Count);
                if (i >= entries.Count) continue;

                ChronicleEntryText entry = entries[entries.Count - 1 - i];
                if (row.Tick != entry.Tick || !ReferenceEquals(row.Source, entry.Text))
                {
                    row.Tick = entry.Tick;
                    row.Source = entry.Text;
                    row.When.text = LettersPanel.WhenText(entry.Tick);
                    Sprite mark = UiArt.Icon(UiArt.Chronicle, entry.Category);
                    // No mark for the exact category: the family's mark, tinted, beside the whole line (UI round 2).
                    string family = mark == null ? ChronicleMarks.FamilyOf(entry.Category) : null;
                    Sprite familyMark = ChronicleMarks.Mark(family);
                    row.Mark.sprite = mark ?? familyMark;
                    row.Mark.color = familyMark != null && mark == null ? ChronicleMarks.InkOf(family) : Color.white;
                    row.Mark.gameObject.SetActive(row.Mark.sprite != null);
                    row.Family = familyMark != null && mark == null ? family : null;
                    row.Text.text = LineText(entry, mark != null);
                    string tip = mark != null && row.Text.text != entry.Text ? entry.Text : null;
                    if (tip != null || UiTip.Of(row.Text) != null) UiTip.Set(row.Text, tip);
                }
                row.Text.fontStyle = entry.IsMoment ? FontStyles.Bold : FontStyles.Normal;
                _shown.Add(row.When.text + " | " + row.Text.text);
            }
        }

        /// <summary>The words a row shows for <paramref name="entry"/>: after a mark for its kind
        /// (<paramref name="marked"/>), only <see cref="ChronicleEntryText.MarkedText"/>; else the whole line.</summary>
        public static string LineText(ChronicleEntryText entry, bool marked) => SeamText.LineText(entry, marked);

        private Row CreateRow()
        {
            var row = new Row { Tick = int.MinValue };
            RectTransform root = UiStyle.CreateRect("Entry", _list);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(root.gameObject, 0f, UiStyle.Padding);
            run.childAlignment = TextAnchor.UpperLeft;
            row.Root = root.gameObject;
            row.When = UiStyle.CreateText("When", root, UiStyle.SmallSize, UiStyle.MutedInk);
            row.When.alignment = TextAlignmentOptions.TopLeft;
            UiStyle.Size(row.When.gameObject, WhenWidth, -1f);
            RectTransform mark = UiStyle.CreateRect("Mark", root);
            row.Mark = mark.gameObject.AddComponent<Image>();
            row.Mark.raycastTarget = false;
            row.Mark.preserveAspect = true;
            UiStyle.Size(mark.gameObject, MarkSize, MarkSize);
            mark.gameObject.SetActive(false);
            row.Text = UiStyle.CreateText("Text", root, UiStyle.SmallSize, UiStyle.Ink);
            row.Text.alignment = TextAlignmentOptions.TopLeft;
            UiStyle.Size(row.Text.gameObject, -1f, -1f).flexibleWidth = 1f;
            return row;
        }

        /// <summary>Each shown row's family mark (<see cref="ChronicleMarks"/>), or null, newest first, for tests.</summary>
        public IReadOnlyList<string> ShownFamilies
        {
            get
            {
                var families = new List<string>();
                foreach (Row row in _rows) if (row.Root.activeSelf) families.Add(row.Family);
                return families;
            }
        }

        private sealed class Row
        {
            public GameObject Root;
            public string Family;
            public TextMeshProUGUI When;
            public Image Mark;
            public TextMeshProUGUI Text;
            public int Tick;
            public string Source;
        }
    }
}
