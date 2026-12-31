using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The Research screen of the <see cref="RegisterWindow"/>: what the civilization studies now and how far
    /// along it is (<see cref="GodViewSnapshot.Research"/>), and every project it could study instead.
    /// A project the core says can start now (<see cref="ResearchProjectOption.CanStartNow"/>, not finished)
    /// has a Study button, which asks <see cref="GodCommands.SetResearchProject"/>; the core's answer is shown
    /// verbatim. A locked project has no control and names what it is locked behind, in the core's labels
    /// (<see cref="ResearchProjectOption.LockedBehind"/>). Finished projects are one line, counted.
    ///
    /// <para/><b>Layout</b> (the owner's playtest, 2026-12-30: "research looks messy"). Four groups, each under a
    /// small ruled heading (<see cref="UiPage"/>): <b>Studying</b>, one block with the project's age icon, its name, its
    /// mark, the percent and days left, a bar and what it is; <b>Next</b>, what can start now; <b>Locked (N)</b>, folded
    /// under a chevron until clicked; <b>Done (N)</b>, one line with the names on its hover. Every row is one line of
    /// fixed columns that line up down the page: the age icon, the name, the mark ("Era goal", "Next era"), what it
    /// takes or needs, and Study. Long words go on hover: the description and the points on the name, why it is
    /// marked on the mark, a long list of prerequisites on the state. Before, the current project showed twice (a
    /// line at the top and a row), each row wrapped to its own height, and the marks ran on inside the state text.
    ///
    /// <para/>Inside Next, the research the town's age waits on comes first
    /// (<see cref="ResearchProjectOption.AgeWaitsOn"/>), then the way into the next age
    /// (<see cref="ResearchProjectOption.OnWayToNextAge"/>), then the rest in the seam's order. A locked line is muted,
    /// not red: red is kept for a real refusal, the core's answer to a Study it would not take.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResearchPanel : MonoBehaviour
    {
        private const float ButtonHeight = 26f;
        private const float StudyWidth = 92f;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;
        private TextMeshProUGUI _finished;

        /// <summary>Rows as read: "label | state | control", control "Study" or empty, the study block first.</summary>
        public IReadOnlyList<string> ShownRows => _shown;

        /// <summary>The study block's line as drawn (<see cref="CurrentText"/>).</summary>
        public string ShownCurrent
        {
            get
            {
                if (_currentName == null || !_currentBlock.activeSelf) return null;
                return _currentPercent.gameObject.activeSelf
                    ? Strings.Format("research.researching", _currentName.text, _currentPercent.text)
                    : _currentName.text;
            }
        }

        /// <summary>The finished projects' names on the finished line's hover.</summary>
        public string ShownFinishedTip => ShownFinished != null ? UiTip.Of(_finished) : null;

        /// <summary>How many projects show a description on the page: only the one being studied.</summary>
        public int ShownDescriptions => _currentDef != null && _currentAbout.gameObject.activeSelf ? 1 : 0;

        public string ShownFinished => _finishedRoot != null && _finishedRoot.activeSelf ? _finished.text : null;

        /// <summary>The hover on <paramref name="defName"/>'s name as drawn, or null with no such row or no tip.</summary>
        public string ShownTip(string defName)
        {
            if (_currentDef == defName && _currentName != null) return UiTip.Of(_currentName);
            foreach (Row row in _rows)
                if (row.Root.activeSelf && row.DefName == defName) return UiTip.Of(row.Label);
            return null;
        }

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        // ---- the view model ----

        public enum Group
        {
            Current,
            Available,
            Locked,
            Finished,
        }

        /// <summary>Which group the core's flags put a project in. No judgement of the host's own.</summary>
        public static Group GroupOf(ResearchProjectOption p)
        {
            if (p.IsCurrent) return Group.Current;
            if (p.IsFinished) return Group.Finished;
            return p.CanStartNow ? Group.Available : Group.Locked;
        }

        /// <summary>The projects to list, current first, then those that can start, then the locked ones. Those
        /// that can start lead with what the age waits on (<see cref="Urgency"/>); otherwise each group keeps the
        /// seam's order. Finished projects are not rows.</summary>
        public static List<ResearchProjectOption> Ordered(IReadOnlyList<ResearchProjectOption> projects)
        {
            var list = new List<ResearchProjectOption>(projects.Count);
            foreach (ResearchProjectOption p in projects) if (GroupOf(p) == Group.Current) list.Add(p);
            for (int urgency = 0; urgency <= 2; urgency++)
            {
                foreach (ResearchProjectOption p in projects)
                    if (GroupOf(p) == Group.Available && Urgency(p) == urgency) list.Add(p);
            }
            foreach (ResearchProjectOption p in projects) if (GroupOf(p) == Group.Locked) list.Add(p);
            return list;
        }

        /// <summary>Where a project that can start sits in its group: 0 when the town's own age waits on it, 1 when
        /// it is on the way into the next age, 2 otherwise. The core's flags, no judgement of the host's own.</summary>
        public static int Urgency(ResearchProjectOption p) => p.AgeWaitsOn ? 0 : p.OnWayToNextAge ? 1 : 2;

        /// <summary>The rows drawn: <see cref="Ordered"/>, without the locked ones while their group is folded.</summary>
        public static List<ResearchProjectOption> Rows(IReadOnlyList<ResearchProjectOption> projects, bool lockedOpen)
        {
            List<ResearchProjectOption> list = Ordered(projects);
            if (!lockedOpen) list.RemoveAll(p => GroupOf(p) == Group.Locked);
            return list;
        }

        /// <summary>The heading over the project being studied.</summary>
        public static string CurrentHeading => Strings.Get("research.current");

        /// <summary>The heading over the projects that can start now.</summary>
        public static string AvailableHeading => Strings.Get("research.available");

        /// <summary>The locked group's heading, a fold with its chevron: "Locked (12)". Whether it is open shows in the
        /// chevron, and its hover says what a click does (<see cref="LockedTip"/>).</summary>
        public static string LockedHeading(int count, bool open) =>
            Strings.Format("research.locked", count.ToString(CultureInfo.InvariantCulture));

        /// <summary>The locked fold's hover: what a click does now.</summary>
        public static string LockedTip(bool open) => Strings.Get(open ? "research.lockedHideTip" : "research.lockedShowTip");

        /// <summary>How many projects are locked.</summary>
        public static int LockedCount(IReadOnlyList<ResearchProjectOption> projects)
        {
            int n = 0;
            foreach (ResearchProjectOption p in projects) if (GroupOf(p) == Group.Locked) n++;
            return n;
        }

        /// <summary>A share done as the player reads it. The seam's <c>ProgressPercent</c> is a 0-1 fraction
        /// (<c>ResearchManager.ProgressPercent</c>), despite its name; this panel once read it as 0-100 and showed
        /// 59% done as "1%" while the era list said 59%. Both now format through here.</summary>
        public static string Percent(float fraction) => ResearchTerms.Percent(fraction);

        /// <summary>The study block's line, as drawn: "Pottery  ·  40%", or "Nothing being studied".</summary>
        public static string CurrentText(ResearchOverview research)
        {
            if (research.CurrentProjectDefName == null) return Strings.Get("research.none");
            return Strings.Format("research.researching", CurrentLabel(research), Percent(research.CurrentProjectProgressPercent));
        }

        private static string CurrentLabel(ResearchOverview research)
        {
            ResearchProjectOption p = FindProject(research, research.CurrentProjectDefName);
            return p != null ? p.Label : SimWorld.Map.View.DefLabels.LabelOf(research.CurrentProjectDefName);
        }

        private static ResearchProjectOption FindProject(ResearchOverview research, string defName)
        {
            if (defName == null) return null;
            foreach (ResearchProjectOption p in research.Projects) if (p.DefName == defName) return p;
            return null;
        }

        /// <summary>The state of a row read across its columns: progress and the days left for one being studied, what
        /// it will take for one that can start, the core's prerequisites for a locked one, then the age's mark
        /// (<see cref="ResearchTerms.StateText"/>).</summary>
        public static string StateText(ResearchProjectOption p) => ResearchTerms.StateText(p);

        /// <summary>"12 finished", or null with none. The names are on its hover (<see cref="FinishedTip"/>): by the
        /// Industrial age the list ran to a paragraph under every row (UI round 2, batch 4).</summary>
        public static string FinishedText(IReadOnlyList<ResearchProjectOption> projects)
        {
            int n = 0;
            foreach (ResearchProjectOption p in projects) if (GroupOf(p) == Group.Finished) n++;
            return n == 0 ? null : Strings.Format("research.finished", n.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>How many finished names the hover lists before "and N more".</summary>
        public const int FinishedTipNames = 12;

        /// <summary>The finished projects' names for the hover on <see cref="FinishedText"/>: the last
        /// <see cref="FinishedTipNames"/> in the seam's order, joined so they wrap into a short paragraph, then
        /// "and N more". One name to a line ran to 68 lines by the Industrial age and the card was cut off at
        /// 1280x720 (DougPC, PR 65).</summary>
        public static string FinishedTip(IReadOnlyList<ResearchProjectOption> projects)
        {
            var labels = new List<string>();
            foreach (ResearchProjectOption p in projects) if (GroupOf(p) == Group.Finished) labels.Add(p.Label);
            if (labels.Count == 0) return null;
            int skip = Mathf.Max(0, labels.Count - FinishedTipNames);
            string names = Strings.List(labels.GetRange(skip, labels.Count - skip));
            return skip == 0 ? Strings.Format("research.finishedTip", names)
                : Strings.Format("research.finishedTipMore", names, skip.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Whether a row shows its description under it: only the one being studied, as a tech tree shows
        /// the detail of the one picked. Every other row's is on its name's hover (<see cref="RowTip"/>).</summary>
        public static bool DescribesInRow(ResearchProjectOption p) =>
            GroupOf(p) == Group.Current && !string.IsNullOrEmpty(p.Description);

        /// <summary>The hover on a row's name: the description, then what it costs and takes
        /// (<see cref="ResearchTerms.StudyTip"/>, the same words the Study pick in a notice shows).</summary>
        public static string RowTip(ResearchProjectOption p) =>
            ResearchTerms.StudyTip(GroupOf(p) == Group.Locked ? null : p.Description, p);

        // ---- the screen ----

        private const float NameWidth = 240f;
        private const float TagWidth = 84f;

        /// <summary>
        /// How the page's columns sit in their rows: centred on the line's own height (TMP's middle), which is the same
        /// for every name in a face and size. The midline the columns used centres the glyphs drawn, so a name with a
        /// "g" or a capital sat a pixel or two off its neighbours (DougPC check of PR 88).
        /// </summary>
        public const TextAlignmentOptions LineAlign = TextAlignmentOptions.Left;

        /// <summary>The mark's ink ("Era goal", "Next era"): the deep accent, which reads on the light page. The accent
        /// ink is made for the dark map cards and was hard to read here (DougPC check of PR 88).</summary>
        public static Color TagInk => UiStyle.Copper;
        private const float StudyIcon = 24f;

        /// <summary>The age's mark as a tag: "Era goal", "Next era", or null.</summary>
        public static string TagText(ResearchProjectOption p) => Strings.Capitalise(ResearchTerms.NeedMark(p));

        /// <summary>The state column, as drawn: <see cref="ResearchTerms.StateCore"/> with a capital, the mark in its own
        /// column.</summary>
        public static string StateColumn(ResearchProjectOption p) => Strings.Capitalise(ResearchTerms.StateCore(p));

        public void Build()
        {
            if (_list != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 0f);

            RectTransform top = UiStyle.CreateRect("Notes", transform);
            UiStyle.AddVerticalStack(top.gameObject, UiStyle.Padding, 2f);
            _feedbackRow = UiStyle.CreateText("Feedback", top, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic).gameObject;
            _feedback = _feedbackRow.GetComponent<TextMeshProUGUI>();
            _feedbackRow.SetActive(false);

            _list = UiScroll.Create(transform, horizontal: false, padding: UiStyle.Padding, spacing: 2f);

            // Studying: one block, the project, how far along, a bar, what it is.
            UiPage.Section(_list, "CurrentHeading", out _currentHead).text = CurrentHeading;
            RectTransform block = UiStyle.CreateRect("Studying", _list);
            UiStyle.AddVerticalStack(block.gameObject, 0f, 4f).padding.left = Mathf.RoundToInt(UiStyle.Padding * 0.5f);
            _currentBlock = block.gameObject;
            RectTransform head = UiPage.Row(block, "Head", 30f);
            _currentIcon = UiPage.Icon(head, "Era", StudyIcon);
            _currentName = UiPage.Column(head, "Name", -1f, UiStyle.TitleSize, UiStyle.Ink, FontStyles.Bold, LineAlign);
            _currentName.raycastTarget = true;
            _currentTag = UiPage.Column(head, "Tag", TagWidth, UiStyle.SmallSize, TagInk, FontStyles.Bold, TextAlignmentOptions.Right);
            _currentTag.raycastTarget = true;
            _currentPercent = UiPage.Column(head, "Percent", 56f, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold, TextAlignmentOptions.Right);
            _currentDays = UiPage.Column(head, "Days", 120f, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Normal, TextAlignmentOptions.Right);
            RectTransform barRow = UiStyle.CreateRect("Progress", block);
            UiStyle.AddVerticalStack(barRow.gameObject, 0f, 0f).padding.left = Mathf.RoundToInt(StudyIcon + UiStyle.Padding);
            UiStyle.Size(barRow.gameObject, -1f, 8f);
            _currentBar = AffairsUi.Bar(barRow, "Bar");
            _currentAbout = UiStyle.CreateText("Description", block, UiStyle.SmallSize, UiStyle.MutedInk);
            _currentAbout.margin = new Vector4(StudyIcon + UiStyle.Padding, 0f, 0f, 0f);

            // Next: what can start now, each a row of fixed columns.
            UiPage.Section(_list, "AvailableHeading", out _availableHead).text = AvailableHeading;

            // Locked: folded under its heading until clicked.
            _lockedHeading = UiPage.Fold(_list, "LockedHeading", Lever.ViewResearch, () =>
            {
                LockedOpen = !LockedOpen;
                if (_last != null) Render(_last);
            }, out _lockedLabel, out _lockedChevron);

            // Done: one line, the names on its hover.
            _finished = UiPage.Section(_list, "Finished", out _finishedRoot);
            _finished.raycastTarget = true;
        }

        private GameObject _currentHead;
        private GameObject _currentBlock;
        private Image _currentIcon;
        private TextMeshProUGUI _currentName;
        private TextMeshProUGUI _currentTag;
        private TextMeshProUGUI _currentPercent;
        private TextMeshProUGUI _currentDays;
        private RectTransform _currentBar;
        private TextMeshProUGUI _currentAbout;
        private string _currentDef;
        private GameObject _availableHead;
        private Button _lockedHeading;
        private TextMeshProUGUI _lockedLabel;
        private Image _lockedChevron;
        private GameObject _finishedRoot;
        private ResearchOverview _last;
        private float _answerAt;
        private readonly List<string> _shownHeadings = new List<string>();

        /// <summary>Whether the locked group is unfolded. Folded when the game starts; the player's choice holds
        /// while the game runs.</summary>
        public bool LockedOpen { get; set; }

        /// <summary>The headings as drawn, top to bottom, the locked one with its count.</summary>
        public IReadOnlyList<string> ShownHeadings => _shownHeadings;

        /// <summary>The locked fold's hover as it stands.</summary>
        public string ShownLockedTip => _lockedHeading != null ? UiTip.Of(_lockedHeading) : null;

        /// <summary>How many rows (the study block among them) show an icon.</summary>
        public int ShownIcons
        {
            get
            {
                int n = _currentBlock != null && _currentBlock.activeSelf && _currentIcon.sprite != null ? 1 : 0;
                foreach (Row row in _rows) if (row.Root.activeSelf && row.Icon.sprite != null) n++;
                return n;
            }
        }

        /// <summary>Clicks the locked group's heading, as a player would. False when it is not on screen.</summary>
        public bool ClickLockedHeading()
        {
            if (_lockedHeading == null || !_lockedHeading.gameObject.activeInHierarchy) return false;
            _lockedHeading.onClick.Invoke();
            return true;
        }

        private static void Place(Transform t, ref int at)
        {
            if (t.GetSiblingIndex() != at) t.SetSiblingIndex(at);
            at++;
        }

        public void Render(ResearchOverview research)
        {
            Build();
            _shown.Clear();
            // The answer to the last Study stands while that study does; once it is finished or replaced it was
            // the stale focus line the playtest found.
            if (_feedbackRow.activeSelf && _answerProject != research.CurrentProjectDefName) _feedbackRow.SetActive(false);

            _last = research;
            List<ResearchProjectOption> ordered = Rows(research.Projects, LockedOpen);
            ResearchProjectOption current = ordered.Count > 0 && GroupOf(ordered[0]) == Group.Current ? ordered[0] : null;
            RenderCurrent(research, current);

            int first = current != null ? 1 : 0;
            int count = ordered.Count - first;
            while (_rows.Count < count) _rows.Add(CreateRow());
            int available = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                bool on = i < count;
                row.Root.SetActive(on);
                if (!on) continue;
                ResearchProjectOption p = ordered[first + i];
                if (GroupOf(p) == Group.Available) available++;
                Apply(row, p);
            }

            int locked = LockedCount(research.Projects);
            _shownHeadings.Clear();
            _currentHead.SetActive(true);
            _shownHeadings.Add(CurrentHeading);
            _availableHead.SetActive(available > 0);
            if (available > 0) _shownHeadings.Add(AvailableHeading);
            Transform lockedRoot = _lockedHeading.transform.parent;
            lockedRoot.gameObject.SetActive(locked > 0);
            string lockedText = LockedHeading(locked, LockedOpen);
            if (_lockedLabel.text != lockedText) _lockedLabel.text = lockedText;
            UiPage.SetFold(_lockedChevron, LockedOpen);
            UiTip.Set(_lockedHeading, LockedTip(LockedOpen));
            if (locked > 0) _shownHeadings.Add(lockedText);

            int at = 0;
            Place(_currentHead.transform, ref at);
            Place(_currentBlock.transform, ref at);
            Place(_availableHead.transform, ref at);
            for (int i = 0; i < available; i++) Place(_rows[i].Root.transform, ref at);
            Place(lockedRoot, ref at);
            for (int i = available; i < count; i++) Place(_rows[i].Root.transform, ref at);

            // Last in the list, under every row.
            string finished = FinishedText(research.Projects);
            _finishedRoot.SetActive(finished != null);
            _finished.text = finished ?? "";
            UiTip.Set(_finished, FinishedTip(research.Projects));
            _finishedRoot.transform.SetAsLastSibling();
        }

        // The study block: the project being studied, or a line saying nothing is and where to pick one.
        private void RenderCurrent(ResearchOverview research, ResearchProjectOption p)
        {
            _currentBlock.SetActive(true);
            bool studying = research.CurrentProjectDefName != null;
            _currentDef = studying ? research.CurrentProjectDefName : null;
            _currentName.text = studying ? CurrentLabel(research) : Strings.Get("research.none");
            _currentName.color = studying ? UiStyle.Ink : UiStyle.MutedInk;
            _currentPercent.gameObject.SetActive(studying);
            _currentDays.gameObject.SetActive(studying && p != null && p.DaysLeftText != null);
            _currentBar.parent.gameObject.SetActive(studying);
            string tag = p != null ? TagText(p) : null;
            _currentTag.gameObject.SetActive(tag != null);
            if (tag != null)
            {
                _currentTag.text = tag;
                UiTip.Set(_currentTag, ResearchTerms.MarkTip(p));
            }
            UiPage.SetIcon(_currentIcon, p != null ? UiArt.Icon(UiArt.Eras, p.EraDefName) : null, Color.white);
            if (studying)
            {
                float done = p != null ? p.ProgressPercent : research.CurrentProjectProgressPercent;
                _currentPercent.text = Percent(done);
                AffairsUi.SetBar(_currentBar, done);
                if (p != null && p.DaysLeftText != null) _currentDays.text = Strings.Format("research.daysLeft", p.DaysLeftText);
            }
            UiTip.Set(_currentName, p != null ? RowTip(p) : null);

            // What it is, under it, as a tech tree shows the one picked; with nothing studied, where to pick one.
            string about = p != null && DescribesInRow(p) ? p.Description : studying ? null : Strings.Get("research.noneHint");
            _currentAbout.gameObject.SetActive(!string.IsNullOrEmpty(about));
            _currentAbout.text = about ?? "";
            if (p != null) _shown.Add(p.Label + " | " + StateText(p) + " | ");
        }

        private void Apply(Row row, ResearchProjectOption p)
        {
            Group group = GroupOf(p);
            bool study = group == Group.Available;
            row.DefName = p.DefName;
            row.Label.text = p.Label;
            row.Label.color = group == Group.Locked ? UiStyle.MutedInk : UiStyle.Ink;
            UiTip.Set(row.Label, RowTip(p));
            UiPage.SetIcon(row.Icon, UiArt.Icon(UiArt.Eras, p.EraDefName), group == Group.Locked ? new Color(1f, 1f, 1f, 0.45f) : Color.white);
            string tag = TagText(p);
            row.Tag.text = tag ?? "";
            UiTip.Set(row.Tag, tag != null ? ResearchTerms.MarkTip(p) : null);
            row.State.text = StateColumn(p);
            // A long list of prerequisites may be cut: the whole of it on hover.
            UiTip.Set(row.State, group == Group.Locked ? row.State.text : null);
            // Locked is a state, not a refusal: muted like the rest, red kept for the core's answer to a refused Study.
            row.State.color = UiStyle.MutedInk;
            row.Study.gameObject.SetActive(study);
            if (study) UiTip.Set(row.Study, ResearchTerms.StudyTip(null, p));

            _shown.Add(p.Label + " | " + StateText(p) + " | " + (study ? "Study" : "")); // not player text: a test readout
        }

        private Row CreateRow()
        {
            var row = new Row();
            RectTransform root = UiPage.Row(_list, "Project");
            row.Root = root.gameObject;
            root.GetComponent<HorizontalLayoutGroup>().padding.left = Mathf.RoundToInt(UiStyle.Padding * 0.5f);
            row.Icon = UiPage.Icon(root, "Era");
            row.Label = UiPage.Column(root, "Label", NameWidth, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold, LineAlign);
            row.Label.raycastTarget = true;
            row.Tag = UiPage.Column(root, "Tag", TagWidth, UiStyle.SmallSize, TagInk, FontStyles.Bold, LineAlign);
            row.Tag.raycastTarget = true;
            row.State = UiPage.Column(root, "State", -1f, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Normal, LineAlign);
            row.State.raycastTarget = true;

            row.Study = UiStyle.CreateButton("Study", root, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI study);
            study.text = Strings.Get("research.study");
            study.fontSize = UiStyle.SmallSize;
            UiStyle.SizeWithText(row.Study.gameObject, StudyWidth, ButtonHeight);
            UiLever.Tag(row.Study, Lever.SetResearchProject);
            row.Study.onClick.AddListener(() => Show(GodCommands.SetResearchProject(row.DefName)));
            return row;
        }

        private string _answerProject;

        private void Show(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            _answerAt = Time.unscaledTime;
            if (!(result.Outcome == GodCommandOutcome.Done)) UiCues.Play(Audio.UiCue.Refuse);
            ResearchOverview after = GodViewSnapshot.Capture().Research;
            _answerProject = after.CurrentProjectDefName;
            Render(after);
        }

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

        /// <summary>Clicks Study on <paramref name="defName"/>, as a player would. False when that project has
        /// no Study on screen.</summary>
        public bool ClickStudy(string defName)
        {
            foreach (Row row in _rows)
            {
                if (row.Root.activeSelf && row.DefName == defName && row.Study.gameObject.activeSelf)
                {
                    row.Study.onClick.Invoke();
                    return true;
                }
            }
            return false;
        }

        private sealed class Row
        {
            public GameObject Root;
            public Image Icon;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Tag;
            public TextMeshProUGUI State;
            public Button Study;
            public string DefName;
        }
    }
}
