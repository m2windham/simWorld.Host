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
        /// <summary>As many entries as the core itself keeps (<c>Storyteller.ChronicleCapacity</c>, 500): the page
        /// kept only the last 100, so by the Bronze age a long run's early story was gone from the screen while the
        /// core still held it. The screen draws them a page at a time (<see cref="ChroniclePanel.PageSize"/>).</summary>
        public const int Capacity = 500;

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
    /// it, newest first, each line with its short date (the long one on hover). Moments, the entries the core judged
    /// worth remembering, are in bold, and "Moments only" shows them alone: the run's story in its turning points.
    /// It keeps as many entries as the core does, a page of <see cref="PageSize"/> at a time. Read only while the screen is open, from where it left off (<see cref="ChronicleFeed"/>).
    /// A line whose kind has an icon (<see cref="UiArt.Chronicle"/>) shows the icon and the words after the kind's
    /// prefix, with the whole line a hover away; a line without one shows its words whole (text cleanup round 2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChroniclePanel : MonoBehaviour
    {
        // "15 Frosttide, 23h", the short date (LettersPanel.WhenText), on one line; the long form, with the year, is
        // the date's hover. The column was sized for the long form and left a gap a third of the row wide.
        private const float WhenWidth = 140f;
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

        /// <summary>Entries drawn at once, newest first; the rest are a click away (<see cref="ShowOlder"/>).</summary>
        public const int PageSize = 100;

        /// <summary>The empty line with "Moments only" on and no moment yet.</summary>
        public const string NoMoments = "No moments yet: the turning points of this story will gather here.";

        /// <summary>The filter button's face, off and on.</summary>
        public const string MomentsOffText = "Moments only";
        public const string MomentsOnText = "Show every entry";

        /// <summary>The filter button's hover.</summary>
        public const string MomentsTip =
            "Moments only: the turning points the chronicle keeps, such as an era reached, a comeback, a close call or the last founder.";

        private int _limit = PageSize;
        private bool _momentsOnly;
        private Button _moments;
        private TextMeshProUGUI _momentsLabel;
        private Button _older;
        private TextMeshProUGUI _olderLabel;

        /// <summary>Whether the page shows only the moments (<see cref="ChronicleLine.IsMoment"/>).</summary>
        public bool MomentsOnly
        {
            get => _momentsOnly;
            set
            {
                if (_momentsOnly == value) return;
                _momentsOnly = value;
                _limit = PageSize;
                if (_momentsLabel != null) _momentsLabel.text = value ? MomentsOnText : MomentsOffText;
                if (_list != null) Draw();
            }
        }

        /// <summary>Clicks the "Moments only" button, as a player would.</summary>
        public void ClickMomentsOnly() => _moments.onClick.Invoke();

        /// <summary>The older-entries button's face, or null when every entry is drawn.</summary>
        public string ShownOlder => _older != null && _older.gameObject.activeSelf ? _olderLabel.text : null;

        /// <summary>The button's face: "Earlier entries (40 more)".</summary>
        public static string OlderText(int more) => "Earlier entries (" + more.ToString(System.Globalization.CultureInfo.InvariantCulture) + " more)";

        /// <summary>Draws the next page of earlier entries.</summary>
        public void ShowOlder()
        {
            _limit += PageSize;
            if (_list != null) Draw();
        }

        /// <summary>Back to one page: the window does this when the page is left.</summary>
        public void FirstPage() => _limit = PageSize;

        /// <summary>The entries a page shows, newest first: all of them, or with <paramref name="momentsOnly"/> only
        /// the ones the core judged worth remembering.</summary>
        public static List<ChronicleEntryText> Visible(IReadOnlyList<ChronicleEntryText> entries, bool momentsOnly)
        {
            var list = new List<ChronicleEntryText>(entries.Count);
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                if (!momentsOnly || entries[i].IsMoment) list.Add(entries[i]);
            }
            return list;
        }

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

            // The filter, above the scroll with the toll, so it stays in reach however far down the page is read.
            RectTransform tools = UiStyle.CreateRect("Tools", transform);
            HorizontalLayoutGroup toolRun = UiStyle.AddHorizontalRun(tools.gameObject, UiStyle.Padding, UiStyle.Spacing);
            toolRun.childAlignment = TextAnchor.MiddleRight;
            toolRun.padding = new RectOffset(pad, pad, pad / 2, 0);
            RectTransform spacer = UiStyle.CreateRect("Spacer", tools);
            UiStyle.Size(spacer.gameObject, -1f, -1f).flexibleWidth = 1f;
            _moments = UiStyle.CreateButton("MomentsOnly", tools, UiStyle.Thatch, UiStyle.TimberDark, out _momentsLabel);
            _momentsLabel.text = MomentsOffText;
            _momentsLabel.fontSize = UiStyle.SmallSize;
            _momentsLabel.textWrappingMode = TextWrappingModes.NoWrap;
            UiStyle.Size(_moments.gameObject, 150f, 26f);
            UiTip.Set(_moments, MomentsTip);
            UiLever.Tag(_moments, Lever.ViewChronicle);
            _moments.onClick.AddListener(() => MomentsOnly = !MomentsOnly);

            _list = UiScroll.Create(transform, horizontal: false, padding: UiStyle.Padding, spacing: UiStyle.Spacing);
            _empty = UiStyle.CreateText("Empty", _list, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            _empty.text = "Nothing has been recorded yet.";

            _older = UiStyle.CreateButton("Older", _list, UiStyle.Daub, UiStyle.TimberDark, out _olderLabel);
            _olderLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(_older.gameObject, 240f, 26f);
            UiLever.Tag(_older, Lever.ViewChronicle);
            UiTip.Set(_older, "The entries before these, a page at a time.");
            _older.onClick.AddListener(ShowOlder);
            _older.gameObject.SetActive(false);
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
            List<ChronicleEntryText> entries = Visible(_feed.Entries, _momentsOnly);
            int shown = Mathf.Min(entries.Count, _limit);
            _empty.gameObject.SetActive(entries.Count == 0);
            string empty = _momentsOnly && _feed.Entries.Count > 0 ? NoMoments : "Nothing has been recorded yet.";
            if (_empty.text != empty) _empty.text = empty;
            while (_rows.Count < shown) _rows.Add(CreateRow());

            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                row.Root.SetActive(i < shown);
                if (i >= shown) continue;

                ChronicleEntryText entry = entries[i];
                if (row.Tick != entry.Tick || !ReferenceEquals(row.Source, entry.Text))
                {
                    row.Tick = entry.Tick;
                    row.Source = entry.Text;
                    row.When.text = LettersPanel.WhenText(entry.Tick);
                    UiTip.Set(row.When, LettersPanel.WhenFullText(entry.Tick));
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

            int more = entries.Count - shown;
            if (_older.gameObject.activeSelf != more > 0) _older.gameObject.SetActive(more > 0);
            if (more > 0)
            {
                string older = OlderText(more);
                if (_olderLabel.text != older) _olderLabel.text = older;
                // Under the entries, which are added after it as the page grows.
                if (_older.transform.GetSiblingIndex() != _older.transform.parent.childCount - 1) _older.transform.SetAsLastSibling();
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
            row.When.textWrappingMode = TextWrappingModes.NoWrap;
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
