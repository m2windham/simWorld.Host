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
    /// <para/>Groups, each under its heading: the project being studied ("Researching"), then what can start now
    /// ("Can start"), then what is locked ("Locked (N)"). The player's question is "what do we learn next", so the
    /// choices come first, and inside them the research the town's age waits on
    /// (<see cref="ResearchProjectOption.AgeWaitsOn"/>), then the way into the next age
    /// (<see cref="ResearchProjectOption.OnWayToNextAge"/>), then the rest in the seam's order. The locked group is
    /// folded to its heading until clicked, as a tech tree greys out what is far off: by the Bronze age it was most
    /// of the page, every line in refusal red, burying the few that could start (UX review, 2026-12-22). A locked
    /// line is muted, not red: red is kept for a real refusal, the core's answer to a Study it would not take.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResearchPanel : MonoBehaviour
    {
        private const float ButtonHeight = 26f;
        private const float StudyWidth = 92f;
        private const float StripeWidth = 4f;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private TextMeshProUGUI _current;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;
        private TextMeshProUGUI _finished;

        /// <summary>Rows as drawn: "label | state | control", control "Study" or empty.</summary>
        public IReadOnlyList<string> ShownRows => _shown;

        public string ShownCurrent => _current != null ? _current.text : null;

        /// <summary>The finished projects' names on the finished line's hover.</summary>
        public string ShownFinishedTip => ShownFinished != null ? UiTip.Of(_finished) : null;

        /// <summary>How many rows show a description under them.</summary>
        public int ShownDescriptions
        {
            get
            {
                int n = 0;
                foreach (Row row in _rows) if (row.Root.activeSelf && row.Description.gameObject.activeSelf) n++;
                return n;
            }
        }

        public string ShownFinished => _finished != null && _finished.gameObject.activeSelf ? _finished.text : null;

        /// <summary>The hover on <paramref name="defName"/>'s name as drawn, or null with no such row or no tip.</summary>
        public string ShownTip(string defName)
        {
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

        /// <summary>The locked group's heading, a button that folds it: "Locked (12): show" while folded,
        /// "Locked (12): hide" while open.</summary>
        public static string LockedHeading(int count, bool open) =>
            Strings.Format(open ? "research.lockedHide" : "research.lockedShow", count.ToString(CultureInfo.InvariantCulture));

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

        public static string CostText(float cost) => Strings.Format("research.cost", Mathf.RoundToInt(cost).ToString(CultureInfo.InvariantCulture));

        /// <summary>See <see cref="ResearchTerms.TakesText"/>.</summary>
        public static string TakesText(ResearchProjectOption p) => ResearchTerms.TakesText(p);

        /// <summary>See <see cref="ResearchTerms.NeedMark"/>.</summary>
        public static string NeedMark(ResearchProjectOption p) => ResearchTerms.NeedMark(p);

        /// <summary>See <see cref="ResearchTerms.NeedTip"/>.</summary>
        public static string NeedTip(ResearchProjectOption p) => ResearchTerms.NeedTip(p);

        /// <summary>The line under the header: what is being studied and how far along, by the seam's numbers.</summary>
        public static string CurrentText(ResearchOverview research)
        {
            if (research.CurrentProjectDefName == null) return Strings.Get("research.none");
            foreach (ResearchProjectOption p in research.Projects)
            {
                if (p.DefName == research.CurrentProjectDefName)
                    return Strings.Format("research.researching", p.Label, Percent(research.CurrentProjectProgressPercent));
            }
            return Strings.Format("research.researching", SimWorld.Map.View.DefLabels.LabelOf(research.CurrentProjectDefName),
                Percent(research.CurrentProjectProgressPercent));
        }

        /// <summary>The state column: progress and the days left for one being studied, what it will take for
        /// one that can start (<see cref="ResearchTerms.StateText"/>), the core's prerequisites for a locked one.</summary>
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

        public void Build()
        {
            if (_list != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 0f);

            RectTransform top = UiStyle.CreateRect("Notes", transform);
            UiStyle.AddVerticalStack(top.gameObject, UiStyle.Padding, 2f);
            _current = UiStyle.CreateText("Current", top, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            _feedbackRow = UiStyle.CreateText("Feedback", top, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic).gameObject;
            _feedback = _feedbackRow.GetComponent<TextMeshProUGUI>();
            _feedbackRow.SetActive(false);

            _list = UiScroll.Create(transform, horizontal: false, padding: UiStyle.Padding, spacing: UiStyle.Spacing);
            _finished = UiStyle.CreateText("Finished", _list, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            _currentHeading = Heading("CurrentHeading", CurrentHeading);
            _availableHeading = Heading("AvailableHeading", AvailableHeading);

            _lockedHeading = UiStyle.CreateButton("LockedHeading", _list, UiStyle.Daub, UiStyle.TimberDark, out _lockedLabel);
            _lockedLabel.fontSize = UiStyle.SmallSize;
            _lockedLabel.alignment = TextAlignmentOptions.MidlineLeft;
            ((RectTransform)_lockedLabel.transform).offsetMin = new Vector2(UiStyle.Padding, 2f);
            UiStyle.Size(_lockedHeading.gameObject, 220f, ButtonHeight);
            UiTip.Set(_lockedHeading, Strings.Get("research.lockedTip"));
            UiLever.Tag(_lockedHeading, Lever.ViewResearch);
            _lockedHeading.onClick.AddListener(() =>
            {
                LockedOpen = !LockedOpen;
                if (_last != null) Render(_last);
            });
        }

        private TextMeshProUGUI Heading(string name, string text)
        {
            TextMeshProUGUI heading = UiStyle.CreateText(name, _list, UiStyle.BodySize, UiStyle.MutedInk, FontStyles.Bold);
            heading.text = text;
            return heading;
        }

        private TextMeshProUGUI _currentHeading;
        private TextMeshProUGUI _availableHeading;
        private Button _lockedHeading;
        private TextMeshProUGUI _lockedLabel;
        private ResearchOverview _last;
        private float _answerAt;
        private readonly List<string> _shownHeadings = new List<string>();

        /// <summary>Whether the locked group is unfolded. Folded when the game starts; the player's choice holds
        /// while the game runs.</summary>
        public bool LockedOpen { get; set; }

        /// <summary>The headings as drawn, top to bottom, the locked one with its count and fold word.</summary>
        public IReadOnlyList<string> ShownHeadings => _shownHeadings;

        /// <summary>Clicks the locked group's heading, as a player would. False when it is not on screen.</summary>
        public bool ClickLockedHeading()
        {
            if (_lockedHeading == null || !_lockedHeading.gameObject.activeSelf) return false;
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
            _current.text = CurrentText(research);
            List<ResearchProjectOption> ordered = Rows(research.Projects, LockedOpen);
            while (_rows.Count < ordered.Count) _rows.Add(CreateRow());
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                row.Root.SetActive(i < ordered.Count);
                if (i < ordered.Count) Apply(row, ordered[i]);
            }

            // Each group under its heading; a heading shows only over rows, the locked one whenever any is locked.
            int current = 0, available = 0;
            foreach (ResearchProjectOption p in ordered)
            {
                if (GroupOf(p) == Group.Current) current++;
                else if (GroupOf(p) == Group.Available) available++;
            }
            int locked = LockedCount(research.Projects);
            _shownHeadings.Clear();
            _currentHeading.gameObject.SetActive(current > 0);
            _availableHeading.gameObject.SetActive(available > 0);
            _lockedHeading.gameObject.SetActive(locked > 0);
            string lockedText = LockedHeading(locked, LockedOpen);
            if (_lockedLabel.text != lockedText) _lockedLabel.text = lockedText;
            if (current > 0) _shownHeadings.Add(CurrentHeading);
            if (available > 0) _shownHeadings.Add(AvailableHeading);
            if (locked > 0) _shownHeadings.Add(lockedText);
            int at = 0;
            Place(_currentHeading.transform, ref at);
            for (int i = 0; i < current; i++) Place(_rows[i].Root.transform, ref at);
            Place(_availableHeading.transform, ref at);
            for (int i = current; i < current + available; i++) Place(_rows[i].Root.transform, ref at);
            Place(_lockedHeading.transform, ref at);
            for (int i = current + available; i < ordered.Count; i++) Place(_rows[i].Root.transform, ref at);

            // Last in the list, under every row.
            string finished = FinishedText(research.Projects);
            _finished.gameObject.SetActive(finished != null);
            _finished.text = finished ?? "";
            UiTip.Set(_finished, FinishedTip(research.Projects));
            _finished.transform.SetAsLastSibling();
        }

        private void Apply(Row row, ResearchProjectOption p)
        {
            Group group = GroupOf(p);
            bool study = group == Group.Available;
            row.DefName = p.DefName;
            row.Label.text = p.Label;
            row.Label.color = group == Group.Locked ? UiStyle.MutedInk : UiStyle.Ink;
            UiTip.Set(row.Label, RowTip(p));
            row.State.text = StateText(p);
            // Locked is a state, not a refusal: muted like the rest, red kept for the core's answer to a refused Study.
            row.State.color = UiStyle.MutedInk;
            row.Stripe.color = group == Group.Current ? UiStyle.Copper : group == Group.Available ? UiStyle.Thatch : UiStyle.Daub;
            row.Study.gameObject.SetActive(study);

            // A locked project's description is noise beside what it waits on; the one being studied keeps its
            // text in the row, and the rest carry it on their name's hover (UI round 2, batch 4).
            bool describe = DescribesInRow(p);
            row.Description.gameObject.SetActive(describe);
            if (describe) row.Description.text = p.Description;

            _shown.Add(p.Label + " | " + row.State.text + " | " + (study ? "Study" : ""));
        }

        private Row CreateRow()
        {
            var row = new Row();
            RectTransform root = UiStyle.CreateRect("Project", _list);
            UiStyle.AddVerticalStack(root.gameObject, 0f, 0f);
            row.Root = root.gameObject;

            RectTransform top = UiStyle.CreateRect("Top", root);
            UiStyle.AddHorizontalRun(top.gameObject, 0f, UiStyle.Padding);

            RectTransform stripe = UiStyle.CreateRect("Stripe", top);
            row.Stripe = UiStyle.AddFill(stripe.gameObject, UiStyle.Thatch);
            row.Stripe.raycastTarget = false;
            UiStyle.Size(stripe.gameObject, StripeWidth, ButtonHeight);

            row.Label = UiStyle.CreateText("Label", top, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            UiStyle.Size(row.Label.gameObject, 260f, -1f);
            row.State = UiStyle.CreateText("State", top, UiStyle.SmallSize, UiStyle.MutedInk);
            UiStyle.Size(row.State.gameObject, -1f, -1f).flexibleWidth = 1f;

            row.Study = UiStyle.CreateButton("Study", top, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI study);
            study.text = Strings.Get("research.study");
            study.fontSize = UiStyle.SmallSize;
            UiStyle.Size(row.Study.gameObject, StudyWidth, ButtonHeight);
            UiLever.Tag(row.Study, Lever.SetResearchProject);
            row.Study.onClick.AddListener(() => Show(GodCommands.SetResearchProject(row.DefName)));

            row.Description = UiStyle.CreateText("Description", root, UiStyle.SmallSize, UiStyle.MutedInk);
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
            public Image Stripe;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI State;
            public TextMeshProUGUI Description;
            public Button Study;
            public string DefName;
        }
    }
}
