using System.Collections.Generic;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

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
    /// The edict list in the settlement register. Same data path as <see cref="EdictPanel"/>: it reads
    /// <see cref="GodViewSnapshot.Edicts"/> and writes nothing but <see cref="GodCommands.IssueEdict"/> and
    /// <see cref="GodCommands.RescindEdict"/>, each with a defName.
    ///
    /// <para/><b>The lever test, row by row.</b> An option the simulation would refuse gets no control at
    /// all, not a greyed-out one: its row shows <see cref="EdictOption.Reason"/> verbatim in the refusal
    /// colour, and that is the whole row. A disabled button invites a click and a guess at why it failed;
    /// the reason is the answer, so it takes the button's place. <see cref="ControlFor"/> maps availability
    /// to a control and is the only place that decision is made.
    ///
    /// <para/><b>Why Rescind is offered when <see cref="EdictPanel"/> did not.</b> The core's own refusal for
    /// a full set of slots reads "No room — rescind another edict first." A panel that says that and offers no
    /// way to rescind leaves the player stuck on a sentence. <see cref="GodCommands.RescindEdict"/> is the
    /// simulation's own command for it, so it passes the lever test.
    ///
    /// <para/><b>Descriptions only where there is a decision.</b> An option the player can act on shows what
    /// it does; a refused one shows only why it is refused. Twelve full descriptions would push the list off
    /// the screen to explain options nobody can take yet.
    ///
    /// <para/><b>The panel fills the rect it is given; the rows scroll inside it.</b> The header and the
    /// last command's answer stay put, and the rows take what height is left. So a long list never grows
    /// the panel over whatever <see cref="UiShell"/> stacks beneath it; it scrolls (wheel or drag) instead.
    ///
    /// <para/>A command's result is shown under the header with <see cref="GodCommandResult.Reason"/>
    /// verbatim, then the panel re-reads the snapshot at once so the row reflects the new state without
    /// waiting for the shell's next refresh.
    /// </summary>
    public sealed class StyledEdictPanel : MonoBehaviour
    {
        public const float Width = 380f;

        private const float ButtonWidth = 92f;
        private const float ButtonHeight = 28f;
        private const float StripeWidth = 4f;

        /// <summary>Reference pixels the rows move per wheel notch: about one refused row.</summary>
        private const float WheelStep = 48f;

        /// <summary>The scrollbar down the rows' right edge, and the gap between it and the rows.</summary>
        private const float ScrollbarWidth = 6f;
        private const float ScrollbarGap = 4f;

        private readonly List<Row> _rows = new List<Row>();

        private RectTransform _list;
        private GameObject _feedbackRow;
        private Text _feedback;
        private Text _title;

        // ---- read-back: what is on screen right now, read off the components themselves. These let a test
        // (whose assembly does not reference UnityEngine.UI) check the drawn state rather than the inputs.

        /// <summary>The header as shown: "Edicts", with slots used of the limit once <see cref="ShowSlots"/> has them.</summary>
        public string ShownTitle => _title != null ? _title.text : null;

        /// <summary>The last command's <see cref="GodCommandResult.Reason"/> as shown, or null when none is.</summary>
        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        /// <summary>The reason text shown on the row for <paramref name="defName"/>, or null with no such row.</summary>
        public string ShownReason(string defName)
        {
            Row row = RowFor(defName);
            return row == null ? null : row.Reason.text;
        }

        /// <summary>The label of the clickable control on that row, or null when the row offers none.</summary>
        public string ShownControl(string defName)
        {
            Row row = RowFor(defName);
            if (row == null || !row.Action.activeInHierarchy) return null;
            return row.Action.GetComponent<Button>().interactable ? row.ActionLabel.text : null;
        }

        /// <summary>Clicks that row's control exactly as the EventSystem would. False when there is none.</summary>
        public bool Click(string defName)
        {
            Row row = RowFor(defName);
            if (row == null || !row.Action.activeInHierarchy) return false;
            row.Action.GetComponent<Button>().onClick.Invoke();
            return true;
        }

        private Row RowFor(string defName)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Root.activeSelf && _rows[i].DefName == defName) return _rows[i];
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
                default: return EdictControl.None;
            }
        }

        /// <summary>Builds the panel's frame inside this GameObject's rect. Idempotent.</summary>
        public void Build()
        {
            if (_list != null) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: false);
            UiStyle.AddVerticalStack(inner.gameObject, 0f, 0f);

            RectTransform header = UiStyle.CreateRect("Header", inner);
            UiStyle.AddFill(header.gameObject, UiStyle.Trim);
            UiStyle.AddHorizontalRun(header.gameObject, UiStyle.Padding, 0f);
            UiStyle.Size(header.gameObject, -1f, 30f);
            _title = UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyle.Bold);
            _title.text = "Edicts";

            // The last command's answer. Hidden until there is one; padded by its own holder because the stack
            // it sits in is unpadded (the header band runs edge to edge).
            _feedbackRow = UiStyle.CreateRect("FeedbackRow", inner).gameObject;
            UiStyle.AddVerticalStack(_feedbackRow, UiStyle.Padding, 0f);
            _feedback = UiStyle.CreateText("Feedback", _feedbackRow.transform, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Italic);
            _feedbackRow.SetActive(false);

            // The view takes the height the header and the answer leave, and clips the rows to it. It carries
            // its own fill because a ScrollRect only hears the wheel and a drag over a raycast target, and the
            // panel's fill is not one.
            RectTransform view = UiStyle.CreateRect("RowsView", inner);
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

            ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = _list;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped; // flat and angular: no elastic overshoot
            scroll.scrollSensitivity = WheelStep;
            scroll.verticalScrollbar = CreateScrollbar(view);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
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

        /// <summary>
        /// Puts the slots in the header, "Edicts 1/3": <see cref="GodViewSnapshot.EdictSlotsUsed"/> of
        /// <see cref="GodViewSnapshot.EdictSlotLimit"/>, so the cap is on screen before the player meets it as
        /// a refusal. The two numbers are the snapshot's; the same comparison decided every row under them.
        /// </summary>
        public void ShowSlots(int used, int limit)
        {
            Build();
            _title.text = "Edicts " + used.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "/" + limit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Shows <paramref name="edicts"/>. Rows are built once and reused by index; a refresh only rewrites
        /// text and colours, so the shell's periodic refresh does not churn GameObjects.
        /// </summary>
        public void Render(IReadOnlyList<EdictOption> edicts)
        {
            Build();
            // Last command's answer, only while it is still so ("issued" under an edict that has lapsed was stale).
            if (_feedbackRow.activeSelf && !AnswerStillTrue(_answerFor, _answerState, edicts))
            {
                _feedbackRow.SetActive(false);
                _answerFor = null;
            }

            while (_rows.Count < edicts.Count) _rows.Add(CreateRow(_list));

            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                if (i >= edicts.Count)
                {
                    row.Root.SetActive(false);
                    continue;
                }

                row.Root.SetActive(true);
                Apply(row, edicts[i]);
            }
        }

        private static void Apply(Row row, EdictOption edict)
        {
            EdictControl control = ControlFor(edict.Availability);

            if (row.DefName != edict.DefName)
            {
                row.DefName = edict.DefName;
                row.Root.name = "Edict_" + edict.DefName;
            }
            row.Control = control;

            row.Label.text = edict.Label;
            row.Label.color = control == EdictControl.None ? UiStyle.MutedInk : UiStyle.Ink;

            // Verbatim. The core composes this sentence and pins it to what IssueEdict would answer; any
            // rewording here is a second description of one rule, and two descriptions drift.
            row.Reason.text = edict.Reason;
            row.Reason.color = control == EdictControl.None ? UiStyle.RefusalInk : UiStyle.MutedInk;

            bool describe = control != EdictControl.None && !string.IsNullOrEmpty(edict.Description);
            row.Description.gameObject.SetActive(describe);
            if (describe) row.Description.text = edict.Description;

            switch (control)
            {
                case EdictControl.Issue:
                    row.Stripe.color = UiStyle.Thatch;
                    row.Action.SetActive(true);
                    row.ActionFill.color = UiStyle.Thatch;
                    row.ActionLabel.color = UiStyle.TimberDark;
                    row.ActionLabel.text = "Issue";
                    UiLever.Tag(row.Button, Lever.IssueEdict);
                    break;
                case EdictControl.Rescind:
                    row.Stripe.color = UiStyle.Copper;
                    row.Action.SetActive(true);
                    row.ActionFill.color = UiStyle.Plank;
                    row.ActionLabel.color = UiStyle.Plaster;
                    row.ActionLabel.text = "Rescind";
                    UiLever.Tag(row.Button, Lever.RescindEdict);
                    break;
                default:
                    row.Stripe.color = UiStyle.Daub;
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

            row.Label = UiStyle.CreateText("Label", top, UiStyle.BodySize, UiStyle.Ink, FontStyle.Bold);
            UiStyle.Size(row.Label.gameObject, -1f, -1f).flexibleWidth = 1f;

            Button button = UiStyle.CreateButton("Action", top, UiStyle.Thatch, UiStyle.TimberDark, out Text actionLabel);
            UiStyle.Size(button.gameObject, ButtonWidth, ButtonHeight);
            row.Action = button.gameObject;
            row.Button = button;
            UiLever.Tag(button, Lever.IssueEdict);
            row.ActionFill = (Image)button.targetGraphic;
            row.ActionLabel = actionLabel;

            // One listener per row for the row's lifetime; it reads whatever defName the row holds now, so a
            // refresh never re-subscribes.
            button.onClick.AddListener(() => OnClicked(row));

            row.Description = UiStyle.CreateText("Description", root, UiStyle.SmallSize, UiStyle.MutedInk);
            row.Reason = UiStyle.CreateText("Reason", root, UiStyle.SmallSize, UiStyle.MutedInk, FontStyle.Bold);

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
            foreach (EdictOption e in after.Edicts) if (e.DefName == row.DefName) _answerState = e.Availability;
            ShowSlots(after.EdictSlotsUsed, after.EdictSlotLimit);
            Render(after.Edicts);
        }

        private void ShowResult(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
        }

        private sealed class Row
        {
            public GameObject Root;
            public Image Stripe;
            public Text Label;
            public Text Description;
            public Text Reason;
            public GameObject Action;
            public Button Button;
            public Image ActionFill;
            public Text ActionLabel;
            public string DefName;
            public EdictControl Control;
        }
    }
}
