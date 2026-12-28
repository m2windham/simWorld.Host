using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>What a row offers the player. Decided by <see cref="StyledEdictPanel.ControlFor"/> alone.</summary>
    public enum EdictControl
    {
        /// <summary>The simulation would refuse; the row shows why and offers nothing to click.</summary>
        None,

        /// <summary><see cref="GodCommands.IssueEdict"/>.</summary>
        Issue,

        /// <summary><see cref="GodCommands.RescindEdict"/>.</summary>
        Rescind,
    }

    /// <summary>
    /// The edicts, as a drawer down the right edge. Same data path as <see cref="EdictPanel"/>: it reads
    /// <see cref="GodViewSnapshot.Edicts"/> and writes nothing but <see cref="GodCommands.IssueEdict"/> and
    /// <see cref="GodCommands.RescindEdict"/>, each with a defName.
    ///
    /// <para/><b>A drawer, not a column</b> (UX plan 2.3). Closed, it is one header, "Edicts 1/3", and the map has
    /// the room the column took. It opens on a click, and by itself on news: an edict an era has just opened, one
    /// whose rest is over, one that lapsed or that the core retired. What counts as news is
    /// <see cref="IsNews"/>; the player's own Issue and Rescind are not news.
    ///
    /// <para/><b>The lever test, row by row.</b> An option the simulation would refuse gets no control at
    /// all, not a greyed-out one: its row shows <see cref="EdictOption.Reason"/> verbatim in the refusal
    /// colour. <see cref="ControlFor"/> maps availability to a control and is the only place that decision is made.
    ///
    /// <para/><b>What an edict does and how long it runs.</b> An edict of this era shows the core's
    /// <see cref="EdictOption.Effects"/> line by line, and a bar for the time it has: the days left in force
    /// (<see cref="EdictOption.DaysRemaining"/> of <see cref="EdictOption.DurationDays"/>) or the rest still to run
    /// (<see cref="EdictOption.CooldownDaysLeft"/> of <see cref="EdictOption.CooldownDays"/>). Edicts of another era
    /// (not reached yet, or left behind) fold under one line, each with only its reason: twelve descriptions of
    /// options nobody can take yet pushed the list off the screen.
    ///
    /// <para/>A command's result is shown under the header with <see cref="GodCommandResult.Reason"/>
    /// verbatim, then the panel re-reads the snapshot at once so the row reflects the new state. The answer goes
    /// after <see cref="UiAnswerLine.Seconds"/> and when the drawer closes.
    ///
    /// <para/><b>Rescind asks twice</b> (<see cref="UiConfirm"/>): it starts the edict's rest, so it cannot be issued
    /// again at once. Issue asks once. Both ignore a press within <see cref="ClickGuard.Seconds"/> of the button turning
    /// from one into the other under the pointer, so a double-click on Issue does not land on Rescind.
    /// </summary>
    public sealed class StyledEdictPanel : MonoBehaviour
    {
        public const float Width = 380f;

        /// <summary>The header's height: all the drawer stands when closed.</summary>
        public const float HeaderHeight = 30f;

        private const float ButtonWidth = 128f;

        public const string IssueLabel = "Issue";
        public const string RescindLabel = "Rescind";

        /// <summary>Rescind's face after the first press.</summary>
        public static string RescindConfirm => UiConfirm.ConfirmText(Strings.Get("confirm.rescind"));
        private const float ButtonHeight = 28f;
        private const float StripeWidth = 4f;
        private const float BarHeight = 4f;

        /// <summary>Reference pixels the rows move per wheel notch: about one refused row.</summary>
        private const float WheelStep = 48f;

        /// <summary>The scrollbar down the rows' right edge, and the gap between it and the rows.</summary>
        private const float ScrollbarWidth = 6f;
        private const float ScrollbarGap = 4f;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<Row> _otherRows = new List<Row>();
        private readonly List<EdictOption> _current = new List<EdictOption>();
        private readonly List<EdictOption> _other = new List<EdictOption>();
        private readonly Dictionary<string, EdictAvailability> _lastSeen = new Dictionary<string, EdictAvailability>();
        private readonly HashSet<string> _news = new HashSet<string>();

        private RectTransform _list;
        private RectTransform _currentList;
        private RectTransform _otherList;
        private GameObject _view;
        private GameObject _feedbackRow;
        private ScrollRect _scroll;
        private TextMeshProUGUI _feedback;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _newsText;
        private TextMeshProUGUI _toggleText;
        private Button _foldButton;
        private TextMeshProUGUI _foldText;
        private Image _foldMark;
        private const float FoldMarkSize = 12f;
        private LayoutElement _size;
        private LayoutElement _spacer;
        private bool _open;
        private bool _otherOpen;
        private bool _hasAnswer;
        private float _answerAt;
        private bool _baselined;

        // ---- read-back: what is on screen right now, read off the components themselves. These let a test
        // (whose assembly does not reference UnityEngine.UI) check the drawn state rather than the inputs.

        /// <summary>The header as shown: "Edicts", with slots used of the limit once <see cref="ShowSlots"/> has them.</summary>
        public string ShownTitle => _title != null ? _title.text : null;

        /// <summary>The header's news mark ("2 new"), or null when there is none.</summary>
        public string ShownNews => _newsText != null && _newsText.gameObject.activeSelf ? _newsText.text : null;

        /// <summary>The last command's <see cref="GodCommandResult.Reason"/>, or null when none stands.</summary>
        public string ShownFeedback => _hasAnswer ? _feedback.text : null;

        /// <summary>Whether the drawer is open (its rows on screen).</summary>
        public bool IsOpen => _open;

        /// <summary>Whether the edicts of other eras are unfolded.</summary>
        public bool OtherErasShown => _otherOpen;

        /// <summary>The fold line's text ("Later eras (4)"), or null when there is nothing to fold.</summary>
        /// <summary>The fold line's hover and the name of the chevron beside it, or null.</summary>
        public string ShownFoldTip => ShownFold != null ? UiTip.Of(_foldButton) : null;

        public string ShownFoldGlyph => ShownFold != null && _foldMark.sprite != null ? _foldMark.sprite.name : null;

        public string ShownFold => _foldButton != null && _foldButton.gameObject.activeSelf ? _foldText.text : null;

        /// <summary>The reason text shown on the row for <paramref name="defName"/>; null with no such row, or when the
        /// row shows none because its live Issue button says it (<see cref="ReasonIsTheButton"/>).</summary>
        public string ShownReason(string defName)
        {
            Row row = RowFor(defName);
            return row == null || !row.Reason.gameObject.activeSelf ? null : row.Reason.text;
        }

        /// <summary>The hover on the row's action button: the core's "Ready to issue." where the row hides it.</summary>
        public string ShownActionTip(string defName)
        {
            Row row = RowFor(defName);
            return row == null ? null : UiTip.Of(row.Action.GetComponent<Button>());
        }

        /// <summary>Whether the core's reason for an edict in <paramref name="availability"/> only says what its live
        /// button says ("Ready to issue."), so the row leaves it to the button's hover.</summary>
        public static bool ReasonIsTheButton(EdictAvailability availability) => availability == EdictAvailability.Available;

        /// <summary>The effect lines on the row for <paramref name="defName"/> as the player reads them, marks and
        /// words without the colour tags; empty when it shows none.</summary>
        public string ShownEffects(string defName)
        {
            Row row = RowFor(defName);
            return row == null || !row.Effects.gameObject.activeSelf ? string.Empty : row.EffectsShown;
        }

        /// <summary>The time line on the row ("6.5 days left in force"), or null when it shows none.</summary>
        public string ShownTime(string defName)
        {
            Row row = RowFor(defName);
            return row == null || !row.Time.gameObject.activeSelf ? null : row.Time.text;
        }

        /// <summary>The share of the row's time bar that is filled, or -1 when it shows none.</summary>
        public float ShownBar(string defName)
        {
            Row row = RowFor(defName);
            return row == null || !row.Bar.activeSelf ? -1f : row.BarFill.anchorMax.x;
        }

        /// <summary>Whether the row for <paramref name="defName"/> sits under the fold (another era's).</summary>
        public bool IsFolded(string defName)
        {
            for (int i = 0; i < _otherRows.Count; i++)
            {
                if (_otherRows[i].Root.activeSelf && _otherRows[i].DefName == defName) return true;
            }
            return false;
        }

        /// <summary>The label of the clickable control on that row, or null when the row offers none.</summary>
        public string ShownControl(string defName)
        {
            Row row = RowFor(defName);
            if (row == null || !row.Action.activeInHierarchy) return null;
            return row.Action.GetComponent<Button>().interactable ? row.ActionLabel.text : null;
        }

        /// <summary>Clicks that row's control as a player who means it would, confirming a Rescind. False when there
        /// is none on screen (the drawer closed, or the row refused).</summary>
        public bool Click(string defName)
        {
            Row row = RowFor(defName);
            if (row == null || !row.Action.activeInHierarchy) return false;
            row.Confirm.PressAndConfirm();
            return true;
        }

        /// <summary>One press of that row's control exactly as the EventSystem would make it (a Rescind arms); the
        /// label it shows after, or null when there is none on screen.</summary>
        public string PressOnce(string defName)
        {
            Row row = RowFor(defName);
            if (row == null || !row.Action.activeInHierarchy) return null;
            row.Button.onClick.Invoke();
            return row.ActionLabel.text;
        }

        private Row RowFor(string defName)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Root.activeSelf && _rows[i].DefName == defName) return _rows[i];
            }
            for (int i = 0; i < _otherRows.Count; i++)
            {
                if (_otherRows[i].Root.activeSelf && _otherRows[i].DefName == defName) return _otherRows[i];
            }
            return null;
        }

        /// <summary>
        /// The single place a row's control is decided. Only an option the simulation would accept as-is gets
        /// a control; every other availability is a refusal and gets none.
        /// </summary>
        public static EdictControl ControlFor(EdictAvailability availability)
        {
            switch (availability)
            {
                case EdictAvailability.Available: return EdictControl.Issue;
                case EdictAvailability.Active: return EdictControl.Rescind;
                // Issued and holding its slot though out of force; rescinding frees the slot.
                case EdictAvailability.Suspended: return EdictControl.Rescind;
                // Resting after it ran: the reason carries the days, and nothing can be done but wait.
                case EdictAvailability.Cooldown: return EdictControl.None;
                default: return EdictControl.None;
            }
        }

        /// <summary>Whether an edict in <paramref name="availability"/> belongs to the era the civilization is
        /// in. One that needs a later era, or that an era has left behind, folds away.</summary>
        public static bool IsOfThisEra(EdictAvailability availability) =>
            availability != EdictAvailability.RequiresLaterEra && availability != EdictAvailability.Obsolete;

        /// <summary>
        /// Whether a change from <paramref name="before"/> to <paramref name="now"/> is worth opening the drawer
        /// for: an era opened it (it needed a later era and now does not), its rest ran out, or it stopped being in
        /// force by itself (it lapsed, or the core retired it). Anything else, the slot count moving included, is
        /// either the player's own doing or no decision.
        /// </summary>
        public static bool IsNews(EdictAvailability before, EdictAvailability now)
        {
            if (before == now) return false;
            if (before == EdictAvailability.RequiresLaterEra && IsOfThisEra(now)) return true;
            if (before == EdictAvailability.Cooldown && now == EdictAvailability.Available) return true;
            bool wasIssued = before == EdictAvailability.Active || before == EdictAvailability.Suspended;
            bool isIssued = now == EdictAvailability.Active || now == EdictAvailability.Suspended;
            return wasIssued && !isIssued;
        }

        /// <summary>The fold line for <paramref name="later"/> edicts of eras not reached and
        /// <paramref name="past"/> of eras left behind; null with none.</summary>
        public static string FoldText(int later, int past, bool open)
        {
            int n = later + past;
            if (n == 0) return null;
            string what = Strings.Get(past == 0 ? "edict.fold.later" : later == 0 ? "edict.fold.past" : "edict.fold.other");
            // The chevron beside it says open or shut, as a file tree's does, so the words only name the fold
            // (UI round 2, batch 4); what a click does is on the hover (FoldTip).
            return Strings.Format("edict.fold", what, n.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>The fold line's hover: what a click on it does.</summary>
        public static string FoldTip(int later, int past, bool open)
        {
            if (later + past == 0) return null;
            if (open) return Strings.Get("edict.foldTip.hide");
            if (past == 0) return Strings.Get("edict.foldTip.later");
            if (later == 0) return Strings.Get("edict.foldTip.past");
            return Strings.Get("edict.foldTip.other");
        }

        /// <summary>The chevron beside the fold line: across while shut, down while open.</summary>
        public static string FoldGlyph(bool open) => open ? "Collapse" : "Expand";

        /// <summary>A count of days with no unit: "2", "4.5", rounded up as <see cref="Days"/> rounds.</summary>
        public static string Number(float days)
        {
            float d = Mathf.Ceil(days * 10f - 1e-4f) / 10f;
            return d.ToString("0.#", CultureInfo.InvariantCulture);
        }

        /// <summary>"1 day", "4.5 days": the core's own way of writing days (<c>EdictOption.Days</c>), rounded
        /// up to a tenth so a countdown never reads 0 before it ends.</summary>
        public static string Days(float days)
        {
            float d = Mathf.Ceil(days * 10f - 1e-4f) / 10f;
            return d == 1f ? Strings.Get("edict.oneDay") : Strings.Format("edict.days", d.ToString("0.#", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// The row's time line: the days an issued edict has left in force, the days of rest still to run, or for
        /// one that stands until rescinded, how long it has stood (<see cref="EdictTerms.StandingText(EdictOption)"/>);
        /// null for one not issued and not resting.
        /// The rest is also in the core's reason ("Can be issued again in ..."), so the line only adds the
        /// length of the whole rest it is counting down.
        /// </summary>
        public static string TimeText(EdictOption e)
        {
            if ((e.Availability == EdictAvailability.Active || e.Availability == EdictAvailability.Suspended)
                && e.DaysRemaining.HasValue)
            {
                // "2 of 5 days left": the bar under it shows the same share (UI round 2, batch 4).
                return Strings.Format("edict.left", Number(e.DaysRemaining.Value), Days(e.DurationDays));
            }
            if (e.Availability == EdictAvailability.Cooldown && e.CooldownDaysLeft > 0f)
            {
                return Strings.Format("edict.cooldownLeft", Number(e.CooldownDaysLeft), Days(e.CooldownDays));
            }
            // An edict that stands until rescinded: how long it has stood and what its cost has grown to
            // (EdictTerms, feedback D).
            return EdictTerms.StandingText(e);
        }

        /// <summary>The share of the row's bar to fill: time left in force over the whole term, or rest left over
        /// the whole rest; -1 for no bar.</summary>
        public static float TimeFraction(EdictOption e)
        {
            if ((e.Availability == EdictAvailability.Active || e.Availability == EdictAvailability.Suspended)
                && e.DaysRemaining.HasValue && e.DurationDays > 0f)
            {
                return Mathf.Clamp01(e.DaysRemaining.Value / e.DurationDays);
            }
            if (e.Availability == EdictAvailability.Cooldown && e.CooldownDays > 0f)
            {
                return Mathf.Clamp01(e.CooldownDaysLeft / e.CooldownDays);
            }
            return -1f;
        }

        /// <summary><see cref="SeamText.SidesOf"/>: the core's side for each effect line, or null.</summary>
        public static int[] SidesOf(IReadOnlyList<string> effects, IReadOnlyList<EdictEffect> lines) => SeamText.SidesOf(effects, lines);

        /// <summary><see cref="SeamText.MarkedEffectsText"/>: the lines as the panel reads them back.</summary>
        public static string MarkedEffectsText(IReadOnlyList<string> effects, int[] sides) => SeamText.MarkedEffectsText(effects, sides);

        /// <summary>The core's effect lines, one per line, each marked as a point.</summary>
        public static string EffectsText(IReadOnlyList<string> effects) => SeamText.EffectsText(effects);

        /// <summary>Builds the panel's frame inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_list != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: false);
            UiStyle.AddVerticalStack(inner.gameObject, 0f, 0f);
            _size = UiStyle.Size(gameObject, -1f, -1f);

            // The header is the drawer's handle: a click opens or closes it.
            RectTransform header = UiStyle.CreateRect("Header", inner);
            Image headerFill = UiStyle.AddFill(header.gameObject, UiStyle.Trim);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(header.gameObject, UiStyle.Padding, UiStyle.Padding);
            run.childForceExpandWidth = false;
            UiStyle.Size(header.gameObject, -1f, HeaderHeight);
            _title = UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyles.Bold);
            _title.text = Strings.Get("edict.title");
            UiStyle.Size(_title.gameObject, -1f, -1f).flexibleWidth = 1f;
            _newsText = UiStyle.CreateText("News", header, UiStyle.SmallSize, UiStyle.Thatch, FontStyles.Bold);
            _newsText.gameObject.SetActive(false);
            _toggleText = UiStyle.CreateText("Toggle", header, UiStyle.SmallSize, UiStyle.HeaderInk);
            Button toggle = header.gameObject.AddComponent<Button>();
            UiStyle.Voice(toggle);
            UiStyle.HoverTint(toggle, headerFill);
            UiLever.Tag(toggle, Lever.ShowEdicts);
            toggle.onClick.AddListener(ToggleOpen);

            // The last command's answer. Hidden until there is one; padded by its own holder because the stack
            // it sits in is unpadded (the header band runs edge to edge).
            _feedbackRow = UiStyle.CreateRect("FeedbackRow", inner).gameObject;
            UiStyle.AddVerticalStack(_feedbackRow, UiStyle.Padding, 0f);
            _feedback = UiStyle.CreateText("Feedback", _feedbackRow.transform, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic);
            _feedbackRow.SetActive(false);

            // The view takes the height the header and the answer leave, and clips the rows to it. It carries
            // its own fill because a ScrollRect only hears the wheel and a drag over a raycast target, and the
            // panel's fill is not one.
            RectTransform view = UiStyle.CreateRect("RowsView", inner);
            _view = view.gameObject;
            UiStyle.AddFill(view.gameObject, UiStyle.PanelFill);
            view.gameObject.AddComponent<RectMask2D>();
            UiStyle.Size(view.gameObject, -1f, -1f).flexibleHeight = 1f;

            // The rows hang from the top of the view at their own height, however tall that is.
            _list = UiStyle.CreateRect("Rows", view);
            _list.anchorMin = new Vector2(0f, 1f);
            _list.anchorMax = Vector2.one;
            _list.pivot = new Vector2(0.5f, 1f);
            _list.sizeDelta = Vector2.zero;
            _list.offsetMax = new Vector2(-(ScrollbarWidth + ScrollbarGap), 0f); // the bar's lane, kept clear
            UiStyle.AddVerticalStack(_list.gameObject, UiStyle.Padding, UiStyle.Spacing * 2f);
            _list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _currentList = UiStyle.CreateRect("ThisEra", _list);
            UiStyle.AddVerticalStack(_currentList.gameObject, 0f, UiStyle.Spacing * 2f);

            _foldButton = UiStyle.CreateButton("Fold", _list, UiStyle.Daub, UiStyle.Ink, out _foldText);
            _foldText.fontSize = UiStyle.SmallSize;
            _foldText.alignment = TextAlignmentOptions.Left;
            // Room on the left for the chevron: the label's own rect starts after it.
            _foldText.rectTransform.offsetMin = new Vector2(_foldText.rectTransform.offsetMin.x + FoldMarkSize + 10f,
                _foldText.rectTransform.offsetMin.y);
            UiStyle.Size(_foldButton.gameObject, -1f, 24f);
            RectTransform chevron = UiStyle.CreateRect("Chevron", _foldText.transform.parent);
            chevron.anchorMin = new Vector2(0f, 0.5f);
            chevron.anchorMax = new Vector2(0f, 0.5f);
            chevron.pivot = new Vector2(0f, 0.5f);
            chevron.sizeDelta = new Vector2(FoldMarkSize, FoldMarkSize);
            chevron.anchoredPosition = new Vector2(6f, 0f);
            _foldMark = chevron.gameObject.AddComponent<Image>();
            _foldMark.raycastTarget = false;
            _foldMark.preserveAspect = true;
            _foldMark.color = UiStyle.Ink;
            UiLever.Tag(_foldButton, Lever.ShowOtherEraEdicts);
            _foldButton.onClick.AddListener(ToggleOtherEras);
            _foldButton.gameObject.SetActive(false);

            _otherList = UiStyle.CreateRect("OtherEras", _list);
            UiStyle.AddVerticalStack(_otherList.gameObject, 0f, UiStyle.Spacing * 2f);
            _otherList.gameObject.SetActive(false);

            ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();
            _scroll = scroll;
            scroll.content = _list;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped; // flat and angular: no elastic overshoot
            scroll.scrollSensitivity = WheelStep;
            scroll.verticalScrollbar = CreateScrollbar(view);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            ApplyOpen();
        }

        /// <summary>
        /// A slim bar down the right edge of the rows: a daub track with a dark handle whose length is the
        /// share of the rows in view. It is there only while rows are clipped, which is what it is for: a
        /// list cut off at a row boundary otherwise looks complete. Flat, like everything else here.
        /// </summary>
        private static Scrollbar CreateScrollbar(RectTransform view)
        {
            RectTransform track = UiStyle.CreateRect("Scrollbar", view);
            track.anchorMin = new Vector2(1f, 0f);
            track.anchorMax = Vector2.one;
            track.pivot = new Vector2(1f, 0.5f);
            track.sizeDelta = new Vector2(ScrollbarWidth, 0f);
            track.anchoredPosition = Vector2.zero;
            UiStyle.AddFill(track.gameObject, UiStyle.Daub);

            RectTransform handle = UiStyle.CreateRect("Handle", track);
            handle.offsetMin = Vector2.zero;
            handle.offsetMax = Vector2.zero;
            Image fill = UiStyle.AddFill(handle.gameObject, UiStyle.Trim);

            Scrollbar bar = track.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = handle;
            bar.targetGraphic = fill;
            bar.transition = Selectable.Transition.None;
            return bar;
        }

        /// <summary>A layout element that takes the room the drawer gives up when closed, so the closed header
        /// stays at the top of its column (<see cref="UiShell"/> puts one between the drawer and Build).</summary>
        public void BindSpacer(LayoutElement spacer)
        {
            _spacer = spacer;
            ApplyOpen();
        }

        /// <summary>Opens or closes the drawer (its header, or a test).</summary>
        public void ToggleOpen() => SetOpen(!_open);

        public void SetOpen(bool open)
        {
            Build();
            if (open == _open) return;
            _open = open;
            // Closed: the answer was about a click on that look at the drawer, and is not news when it opens again.
            if (!open) DropAnswer();
            // Opened: the player has seen what was new.
            if (open) _news.Clear();
            ApplyOpen();
        }

        /// <summary>Unfolds or folds the edicts of other eras.</summary>
        public void ToggleOtherEras() => ShowOtherEras(!_otherOpen);

        public void ShowOtherEras(bool show)
        {
            Build();
            _otherOpen = show;
            _otherList.gameObject.SetActive(show);
            RefreshFold();
        }

        private void ApplyOpen()
        {
            _view.SetActive(_open);
            _feedbackRow.SetActive(_open && _hasAnswer);
            _toggleText.text = _open ? "Close" : "Open";
            // Open, the drawer takes the column's height; closed, its header alone, and the spacer the rest.
            _size.flexibleHeight = _open ? 1f : 0f;
            _size.preferredHeight = _open ? -1f : HeaderHeight + 2f * UiStyle.TrimWidth;
            _size.minHeight = _open ? -1f : HeaderHeight + 2f * UiStyle.TrimWidth;
            if (_spacer != null) _spacer.flexibleHeight = _open ? 0f : 1f;
            ShowNews();
        }

        private void ShowNews()
        {
            bool any = _news.Count > 0;
            _newsText.gameObject.SetActive(any);
            if (any) _newsText.text = Strings.Format("edict.news", _news.Count.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Puts the slots in the header, "Edicts 1/3": <see cref="GodViewSnapshot.EdictSlotsUsed"/> of
        /// <see cref="GodViewSnapshot.EdictSlotLimit"/>, so the cap is on screen before the player meets it as
        /// a refusal. The two numbers are the snapshot's; the same comparison decided every row under them.
        /// </summary>
        public void ShowSlots(int used, int limit)
        {
            Build();
            _title.text = Strings.Format("edict.titleSlots", used.ToString(CultureInfo.InvariantCulture),
                limit.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>A new game or a load: the next read sets the baseline again, so nothing in it is news.</summary>
        public void Forget()
        {
            _baselined = false;
            _lastSeen.Clear();
            _news.Clear();
            if (_newsText != null) ShowNews();
        }

        /// <summary>
        /// Shows <paramref name="edicts"/>. Rows are built once and reused by index; a refresh only rewrites
        /// text and colours, so the shell's periodic refresh does not churn GameObjects. News since the last read
        /// opens the drawer.
        /// </summary>
        public void Render(IReadOnlyList<EdictOption> edicts)
        {
            Build();
            // Last command's answer, only while it is still so ("issued" under an edict that has lapsed was stale).
            if (_hasAnswer && !AnswerStillTrue(_answerFor, _answerState, edicts))
            {
                _hasAnswer = false;
                _feedbackRow.SetActive(false);
                _answerFor = null;
            }

            if (Watch(edicts))
            {
                bool wasOpen = _open;
                SetOpen(true);
                // Opened by the news: keep the marks until the player has had the drawer once.
                if (!wasOpen) _pendingNews.UnionWith(_freshNews);
            }
            _news.UnionWith(_pendingNews);
            _pendingNews.Clear();
            ShowNews();

            _current.Clear();
            _other.Clear();
            int later = 0, past = 0;
            for (int i = 0; i < edicts.Count; i++)
            {
                EdictOption e = edicts[i];
                if (IsOfThisEra(e.Availability)) { _current.Add(e); continue; }
                _other.Add(e);
                if (e.Availability == EdictAvailability.Obsolete) past++;
                else later++;
            }
            Fill(_rows, _currentList, _current, folded: false);
            Fill(_otherRows, _otherList, _other, folded: true);
            _later = later;
            _past = past;
            RefreshFold();
        }

        private readonly HashSet<string> _freshNews = new HashSet<string>();
        private readonly HashSet<string> _pendingNews = new HashSet<string>();
        private int _later;
        private int _past;

        /// <summary>Compares this read with the last; true when any edict changed in a way <see cref="IsNews"/>
        /// calls news. The first read of a game is only the baseline.</summary>
        private bool Watch(IReadOnlyList<EdictOption> edicts)
        {
            _freshNews.Clear();
            for (int i = 0; i < edicts.Count; i++)
            {
                EdictOption e = edicts[i];
                if (_baselined && _lastSeen.TryGetValue(e.DefName, out EdictAvailability before) && IsNews(before, e.Availability))
                {
                    _freshNews.Add(e.DefName);
                }
                _lastSeen[e.DefName] = e.Availability;
            }
            _baselined = true;
            return _freshNews.Count > 0;
        }

        private void RefreshFold()
        {
            string fold = FoldText(_later, _past, _otherOpen);
            _foldButton.gameObject.SetActive(fold != null);
            if (fold == null) return;
            _foldText.text = fold;
            _foldMark.sprite = UiArt.Icon(UiArt.Actions, FoldGlyph(_otherOpen));
            _foldMark.enabled = _foldMark.sprite != null;
            UiTip.Set(_foldButton, FoldTip(_later, _past, _otherOpen));
        }

        private void Fill(List<Row> rows, RectTransform parent, List<EdictOption> edicts, bool folded)
        {
            while (rows.Count < edicts.Count) rows.Add(CreateRow(parent));
            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];
                if (i >= edicts.Count)
                {
                    row.Root.SetActive(false);
                    continue;
                }
                row.Root.SetActive(true);
                Apply(row, edicts[i], folded, _news.Contains(edicts[i].DefName));
            }
        }

        private static void Apply(Row row, EdictOption edict, bool folded, bool isNew)
        {
            EdictControl control = ControlFor(edict.Availability);

            if (row.DefName != edict.DefName)
            {
                row.DefName = edict.DefName;
                row.Root.name = "Edict_" + edict.DefName;
            }
            row.Control = control;

            row.Label.text = isNew ? Strings.Format("edict.labelNew", edict.Label) : edict.Label;
            row.Label.color = control == EdictControl.None ? UiStyle.MutedInk : UiStyle.Ink;

            // Verbatim. The core composes this sentence and pins it to what IssueEdict would answer; any
            // rewording here is a second description of one rule, and two descriptions drift.
            // An edict that can be issued now says only "Ready to issue.": the live Issue button says the same, so
            // the sentence moves to the button's hover (text cleanup, plan item 6). Refusals and "In force" stay on
            // the row in full.
            bool ready = ReasonIsTheButton(edict.Availability);
            row.Reason.gameObject.SetActive(!ready);
            row.Reason.text = edict.Reason;
            row.Reason.color = control == EdictControl.None ? UiStyle.RefusalInk : UiStyle.MutedInk;
            if (ready || UiTip.Of(row.Action.GetComponent<Button>()) != null) UiTip.Set(row.Action.GetComponent<Button>(), ready ? edict.Reason : null);

            bool describe = control != EdictControl.None && !string.IsNullOrEmpty(edict.Description);
            row.Description.gameObject.SetActive(describe);
            if (describe) row.Description.text = edict.Description;

            // What it does: for every edict of this era, the ones that cannot be issued yet included, so the
            // player knows what a rest or a vacant seat is keeping from them. Not under the fold.
            // Gains in green with "+", costs in red with "−" (text cleanup round 2), so the trade is seen before
            // it is read; the words stay the core's. A line the core gave no side for keeps the plain point.
            int[] sides = folded ? null : SidesOf(edict.Effects, edict.EffectLines);
            string effects = folded ? string.Empty : MarkedEffectsText(edict.Effects, sides);
            row.Effects.gameObject.SetActive(effects.Length > 0);
            row.EffectsShown = effects;
            if (effects.Length > 0)
                row.Effects.text = sides == null ? effects
                    : EraPathPage.EffectText(edict.Effects, sides, UiStyle.Ink, UiStyle.GoodInk, UiStyle.RefusalInk);

            string time = folded ? null : TimeText(edict);
            row.Time.gameObject.SetActive(time != null);
            if (time != null) row.Time.text = time;
            float fraction = folded ? -1f : TimeFraction(edict);
            row.Bar.SetActive(fraction >= 0f);
            if (fraction >= 0f)
            {
                row.BarFill.anchorMax = new Vector2(fraction, 1f);
                row.BarFillImage.color = edict.Availability == EdictAvailability.Cooldown ? UiStyle.Daub : UiStyle.Copper;
            }

            switch (control)
            {
                case EdictControl.Issue:
                    row.Stripe.color = isNew ? UiStyle.Copper : UiStyle.Thatch;
                    row.Action.SetActive(true);
                    row.ActionFill.color = UiStyle.Thatch;
                    row.ActionLabel.color = UiStyle.TimberDark;
                    row.ActionLabel.text = IssueLabel;
                    UiLever.Tag(row.Button, Lever.IssueEdict);
                    row.Confirm.Describe(edict.DefName + "|" + IssueLabel, IssueLabel, null);
                    break;
                case EdictControl.Rescind:
                    row.Stripe.color = UiStyle.Copper;
                    row.Action.SetActive(true);
                    row.ActionFill.color = UiStyle.Plank;
                    row.ActionLabel.color = UiStyle.Plaster;
                    row.ActionLabel.text = RescindLabel;
                    UiLever.Tag(row.Button, Lever.RescindEdict);
                    UiTip.Set(row.Button, RescindTip(edict.CooldownDays));
                    row.Confirm.Describe(edict.DefName + "|" + RescindLabel, RescindLabel, RescindConfirm);
                    break;
                default:
                    row.Stripe.color = isNew ? UiStyle.Copper : UiStyle.Daub;
                    row.Action.SetActive(false);
                    break;
            }
        }

        private Row CreateRow(Transform parent)
        {
            var row = new Row();

            RectTransform root = UiStyle.CreateRect("Edict", parent);
            UiStyle.AddVerticalStack(root.gameObject, 0f, 2f);
            row.Root = root.gameObject;

            RectTransform top = UiStyle.CreateRect("Top", root);
            HorizontalLayoutGroup topLayout = UiStyle.AddHorizontalRun(top.gameObject, 0f, UiStyle.Padding);
            topLayout.childForceExpandWidth = false;

            RectTransform stripe = UiStyle.CreateRect("Stripe", top);
            row.Stripe = UiStyle.AddFill(stripe.gameObject, UiStyle.Daub);
            row.Stripe.raycastTarget = false;
            UiStyle.Size(stripe.gameObject, StripeWidth, ButtonHeight);

            row.Label = UiStyle.CreateText("Label", top, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            UiStyle.Size(row.Label.gameObject, -1f, -1f).flexibleWidth = 1f;

            Button button = UiStyle.CreateButton("Action", top, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI actionLabel);
            UiStyle.Size(button.gameObject, ButtonWidth, ButtonHeight);
            row.Action = button.gameObject;
            row.Button = button;
            UiLever.Tag(button, Lever.IssueEdict);
            row.ActionFill = (Image)button.targetGraphic;
            row.ActionLabel = actionLabel;

            // One confirm per row for the row's lifetime; it reads whatever defName the row holds now, so a
            // refresh never re-subscribes.
            row.Confirm = UiConfirm.Attach(button, actionLabel, () => OnClicked(row));

            row.Description = UiStyle.CreateText("Description", root, UiStyle.SmallSize, UiStyle.MutedInk);
            row.Effects = UiStyle.CreateText("Effects", root, UiStyle.SmallSize, UiStyle.Ink);
            row.Effects.richText = true;
            row.Reason = UiStyle.CreateText("Reason", root, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Bold);
            row.Time = UiStyle.CreateText("Time", root, UiStyle.SmallSize, UiStyle.MutedInk);

            // The time bar: a daub track, filled from the left by what is left.
            RectTransform bar = UiStyle.CreateRect("TimeBar", root);
            UiStyle.AddFill(bar.gameObject, UiStyle.Plaster).raycastTarget = false;
            UiStyle.Size(bar.gameObject, -1f, BarHeight);
            RectTransform fill = UiStyle.CreateRect("Left", bar);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            row.BarFillImage = UiStyle.AddFill(fill.gameObject, UiStyle.Copper);
            row.BarFillImage.raycastTarget = false;
            row.Bar = bar.gameObject;
            row.BarFill = fill;

            return row;
        }

        // The edict the shown answer is about, and its state just after: the answer stands while that holds.
        private string _answerFor;
        private EdictAvailability _answerState;

        /// <summary>Whether an answer about edict <paramref name="defName"/>, given when it stood at
        /// <paramref name="then"/>, still describes it: not once it has expired, been rescinded or become
        /// issuable since. An edict gone from the list makes it stale too.</summary>
        public static bool AnswerStillTrue(string defName, EdictAvailability then, IReadOnlyList<EdictOption> edicts)
        {
            if (defName == null) return true;
            foreach (EdictOption e in edicts) if (e.DefName == defName) return e.Availability == then;
            return false;
        }

        private void OnClicked(Row row)
        {
            GodCommandResult result;
            switch (row.Control)
            {
                case EdictControl.Issue: result = GodCommands.IssueEdict(row.DefName); break;
                case EdictControl.Rescind: result = GodCommands.RescindEdict(row.DefName); break;
                default: return; // no control is shown for these; nothing to do if one is somehow clicked
            }

            ShowResult(result);
            GodViewSnapshot after = GodViewSnapshot.Capture();
            _answerFor = row.DefName;
            // The player's own change is not news: take the new state as the baseline before rendering it.
            foreach (EdictOption e in after.Edicts)
            {
                if (e.DefName == row.DefName) _answerState = e.Availability;
                _lastSeen[e.DefName] = e.Availability;
            }
            ShowSlots(after.EdictSlotsUsed, after.EdictSlotLimit);
            Render(after.Edicts);
            ScrollToAnswered();
        }

        /// <summary>
        /// Brings the edict just acted on to the top of the rows, under its answer. The answer's line opening above
        /// the rows used to leave them where they were, so the row above's last line ("Ready to issue.") showed cut
        /// in half under the answer (playtest 4, shot 068).
        /// </summary>
        private void ScrollToAnswered()
        {
            Row answered = RowFor(_answerFor);
            if (answered == null || !_open) return;

            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)transform);
            var corners = new Vector3[4];
            ((RectTransform)answered.Root.transform).GetWorldCorners(corners);
            float rowTop = -_list.InverseTransformPoint(corners[1]).y;
            float viewHeight = ((RectTransform)_view.transform).rect.height;
            _scroll.StopMovement();
            _list.anchoredPosition = new Vector2(_list.anchoredPosition.x, ScrollTo(rowTop, _list.rect.height, viewHeight, UiStyle.Padding));
        }

        /// <summary>How far down to scroll rows <paramref name="contentHeight"/> tall in a view
        /// <paramref name="viewHeight"/> tall so the row whose top is <paramref name="rowTop"/> below the first sits
        /// <paramref name="pad"/> under the view's top: clamped, so the rows never scroll past either end.</summary>
        public static float ScrollTo(float rowTop, float contentHeight, float viewHeight, float pad) =>
            Mathf.Clamp(rowTop - pad, 0f, Mathf.Max(0f, contentHeight - viewHeight));

        /// <summary>Rescind's hover: it ends the edict now, and starts its rest (the core's <c>cooldownDays</c>, run from
        /// a rescind as from a lapse).</summary>
        public static string RescindTip(float cooldownDays) =>
            cooldownDays > 0f
                ? Strings.Format("edict.rescindTipCooldown", Days(cooldownDays))
                : Strings.Get("edict.rescindTip");

        // The answer to the last press goes after a few seconds (UiAnswerLine), and when the drawer closes.
        private void Update()
        {
            if (_hasAnswer && UiAnswerLine.Expired(_answerAt, Time.unscaledTime)) DropAnswer();
        }

        private void OnDisable() => DropAnswer();

        private void DropAnswer()
        {
            _hasAnswer = false;
            _answerFor = null;
            if (_feedbackRow != null) _feedbackRow.SetActive(false);
        }

        private void ShowResult(GodCommandResult result)
        {
            _hasAnswer = true;
            _answerAt = Time.unscaledTime;
            _feedbackRow.SetActive(_open);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            UiCues.Answer(result.Outcome == GodCommandOutcome.Done);
        }

        private sealed class Row
        {
            public GameObject Root;
            public Image Stripe;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Description;
            public TextMeshProUGUI Effects;
            public string EffectsShown = string.Empty;
            public TextMeshProUGUI Reason;
            public TextMeshProUGUI Time;
            public GameObject Bar;
            public RectTransform BarFill;
            public Image BarFillImage;
            public GameObject Action;
            public Button Button;
            public UiConfirm Confirm;
            public Image ActionFill;
            public TextMeshProUGUI ActionLabel;
            public string DefName;
            public EdictControl Control;
        }
    }
}
