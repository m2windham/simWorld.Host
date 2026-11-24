using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using SimWorld.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The Letters screen of the <see cref="RegisterWindow"/>: every letter on the stack
    /// (<see cref="GodViewSnapshot.Letters"/>), newest first, with its label, the day it came and the core's
    /// text. A letter that is only news has a Dismiss (<see cref="GodCommands.DismissLetter"/>); a letter that
    /// asks a question has no Dismiss, because the core refuses to drop a decision unmade, and offers its
    /// choices instead (<see cref="GodCommands.ResolveLetterChoice"/>, labels from
    /// <see cref="GodViewSnapshot.PendingLetters"/>). The core's answer to either is shown verbatim.
    ///
    /// <para/><b>Cards.</b> Each letter is drawn on the 2D lane's <c>LetterCard</c>, with its kind's stripe
    /// (<see cref="StripeSwatch"/>) and icon (<c>Icons/Letters/&lt;LetterDef&gt;</c>) in the card's well. A
    /// letter that happened somewhere (<see cref="LetterView.Location"/> with a cell) has "Jump to", which
    /// pans the camera there, opening that settlement first if another is open. Without the art the card is
    /// a flat plaster row with a thin stripe, as before.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LettersPanel : MonoBehaviour
    {
        private const float ButtonHeight = 26f;
        private const float DismissWidth = 92f;
        private const float StripeWidth = 4f;
        private const float JumpWidth = 84f;

        // The card's icon well and text start, in reference pixels from its top left (docs/2d-asset-audit §5).
        private const float SlotX = 9f;
        private const float SlotY = 5f;
        private const float SlotSize = 28f;
        private const float TextStart = 41f;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private GameObject _feedbackRow;
        private Text _feedback;
        private Text _empty;
        private System.Func<EventLocationView, bool> _jump;

        /// <summary>What "Jump to" does: the shell opens the place and pans the camera to it.</summary>
        public void Bind(System.Func<EventLocationView, bool> jump) => _jump = jump;

        /// <summary>Rows as drawn: "label | when | controls", controls "Dismiss" or the choice labels.</summary>
        public IReadOnlyList<string> ShownRows => _shown;

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        // ---- the view model ----

        /// <summary>When <paramref name="tick"/> (a TicksGame value) was, in the status bar's calendar form,
        /// "Day 1 of Aprimay, 5500, 9h" (<see cref="SimHarness.DateTimeLabelAt"/>); with no game to date it
        /// against, <see cref="DayText"/>.</summary>
        public static string WhenText(int tick) => SimHarness.DateTimeLabelAt(tick) ?? DayText(tick);

        /// <summary>"Day 3, 14h": the game day counted from the start, and the hour.</summary>
        public static string DayText(int tick)
        {
            if (tick < 0) tick = 0;
            int day = tick / GenDate.TicksPerDay + 1;
            int hour = tick % GenDate.TicksPerDay / GenDate.TicksPerHour;
            return "Day " + day.ToString(CultureInfo.InvariantCulture) + ", " + hour.ToString(CultureInfo.InvariantCulture) + "h";
        }

        /// <summary>The letters newest first: the feed is oldest first, and the newest is what the player came for.</summary>
        public static List<LetterView> NewestFirst(IReadOnlyList<LetterView> letters)
        {
            var list = new List<LetterView>(letters);
            list.Reverse();
            return list;
        }

        /// <summary>The choices on offer for <paramref name="letterID"/>, or none.</summary>
        public static IReadOnlyList<PendingLetterChoiceView> ChoicesFor(string letterID, IReadOnlyList<PendingLetterView> pending)
        {
            foreach (PendingLetterView p in pending) if (p.LetterID == letterID) return p.Choices;
            return System.Array.Empty<PendingLetterChoiceView>();
        }

        /// <summary>The palette swatch of a letter kind's stripe (docs/2d-asset-audit §5), or null for a kind
        /// with none, which keeps the thatch stripe.</summary>
        public static string StripeSwatch(string letterDefName)
        {
            switch (letterDefName)
            {
                case "ThreatBig":
                case "ThreatSmall": return "roof_tile";
                case "NegativeEvent": return "copper";
                case "NeutralEvent": return "daub";
                case "PositiveEvent": return "leaf";
                case "Death": return "timber_dark";
                case "EraReached": return "thatch";
                case "AcceptQuest": return "blueprint";
                case "EndlessAgeOpened": return "tunic";
                default: return null;
            }
        }

        /// <summary>The stripe colour for a letter kind: its palette swatch, or the panel's own fallbacks.</summary>
        /// <summary>
        /// What "Jump to" shows, said on the card where it is not the obvious: for a threat or a visitor, the
        /// place is where they arrived, and they will have moved since (the view carries the event's place,
        /// not its pawns). Null where the place is the event itself (a quake, a death).
        /// </summary>
        public static string JumpNote(string letterDefName)
        {
            switch (letterDefName)
            {
                case "ThreatBig":
                case "ThreatSmall":
                case "NeutralEvent":
                case "PositiveEvent":
                    return "Jump to shows where they arrived; they may have moved since.";
                default:
                    return null;
            }
        }

        public static Color StripeColour(string letterDefName, bool isChoice)
        {
            string swatch = StripeSwatch(letterDefName);
            if (swatch != null && DefColors.TryPalette(swatch, out Color c)) return c;
            if (letterDefName == "ThreatBig" || letterDefName == "ThreatSmall") return UiStyle.RoofTile;
            return isChoice ? UiStyle.Copper : UiStyle.Thatch;
        }

        /// <summary>Whether a letter can be jumped to: it names a cell somewhere.</summary>
        public static bool CanJump(EventLocationView where) => where != null && where.Cell.HasValue;

        // ---- the screen ----

        public void Build()
        {
            if (_list != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 0f);

            _feedbackRow = UiStyle.CreateRect("FeedbackRow", transform).gameObject;
            UiStyle.AddVerticalStack(_feedbackRow, UiStyle.Padding, 0f);
            _feedback = UiStyle.CreateText("Feedback", _feedbackRow.transform, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Italic);
            _feedbackRow.SetActive(false);

            _list = UiScroll.Create(transform, horizontal: false, padding: UiStyle.Padding, spacing: UiStyle.Spacing * 3f);
            _empty = UiStyle.CreateText("Empty", _list, UiStyle.SmallSize, UiStyle.MutedInk, FontStyle.Italic);
            _empty.text = "No letters.";
        }

        public void Render(IReadOnlyList<LetterView> letters, IReadOnlyList<PendingLetterView> pending)
        {
            Build();
            _shown.Clear();

            List<LetterView> ordered = NewestFirst(letters);
            _empty.gameObject.SetActive(ordered.Count == 0);
            while (_rows.Count < ordered.Count) _rows.Add(CreateRow());

            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                row.Root.SetActive(i < ordered.Count);
                if (i < ordered.Count) Apply(row, ordered[i], ChoicesFor(ordered[i].LetterID, pending));
            }
        }

        private void Apply(Row row, LetterView letter, IReadOnlyList<PendingLetterChoiceView> choices)
        {
            row.LetterID = letter.LetterID;
            row.Label.text = letter.Label;
            row.When.text = WhenText(letter.ArrivalTick);
            string note = CanJump(letter.Location) ? JumpNote(letter.DefName) : null;
            row.Text.text = note == null ? letter.Text : letter.Text + "\n" + note;
            row.Stripe.color = StripeColour(letter.DefName, letter.IsChoice);
            Sprite icon = UiArt.Icon(UiArt.Letters, letter.DefName);
            row.Icon.sprite = icon;
            row.Icon.gameObject.SetActive(icon != null);

            row.Location = letter.Location;
            bool jump = CanJump(letter.Location);
            row.Jump.gameObject.SetActive(jump);
            row.Dismiss.gameObject.SetActive(!letter.IsChoice);
            string controls = jump ? "Jump to" : "";
            if (!letter.IsChoice) controls += (controls.Length > 0 ? ", " : "") + "Dismiss";

            int count = letter.IsChoice ? choices.Count : 0;
            while (row.Choices.Count < count) row.Choices.Add(CreateChoice(row));
            for (int c = 0; c < row.Choices.Count; c++)
            {
                Choice choice = row.Choices[c];
                choice.Button.gameObject.SetActive(c < count);
                if (c >= count) continue;
                choice.Index = choices[c].Index;
                choice.Label.text = choices[c].Label;
                controls += (controls.Length > 0 ? ", " : "") + choices[c].Label;
            }
            row.ChoiceRun.SetActive(count > 0);
            _shown.Add(letter.Label + " | " + row.When.text + " | " + controls);
        }

        private Row CreateRow()
        {
            var row = new Row();
            RectTransform root = UiStyle.CreateRect("Letter", _list);
            VerticalLayoutGroup stack = UiStyle.AddVerticalStack(root.gameObject, 0f, 2f);
            row.Root = root.gameObject;

            // The card: the frame under everything, its kind stripe over it, the icon in the well.
            Sprite card = UiArt.Frame("LetterCard");
            Sprite stripeArt = UiArt.Frame("LetterCard_Stripe");
            Image back = UiStyle.AddFill(root.gameObject, card != null ? Color.white : UiStyle.PanelFill);
            back.raycastTarget = false;
            RectTransform stripe = UiStyle.CreateRect("Stripe", root);
            stripe.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            row.Stripe = UiStyle.AddFill(stripe.gameObject, UiStyle.Thatch);
            row.Stripe.raycastTarget = false;
            if (card != null && stripeArt != null)
            {
                back.sprite = card;
                back.type = Image.Type.Sliced;
                row.Stripe.sprite = stripeArt;
                row.Stripe.type = Image.Type.Sliced;
                UiStyle.Stretch(stripe, 0f);
            }
            else
            {
                stripe.anchorMin = Vector2.zero;
                stripe.anchorMax = new Vector2(0f, 1f);
                stripe.pivot = new Vector2(0f, 0.5f);
                stripe.sizeDelta = new Vector2(StripeWidth, 0f);
                stripe.anchoredPosition = Vector2.zero;
            }
            RectTransform slot = UiStyle.CreateRect("Icon", root);
            slot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            slot.anchorMin = slot.anchorMax = new Vector2(0f, 1f);
            slot.pivot = new Vector2(0f, 1f);
            slot.anchoredPosition = new Vector2(SlotX, -SlotY);
            slot.sizeDelta = new Vector2(SlotSize, SlotSize);
            row.Icon = slot.gameObject.AddComponent<Image>();
            row.Icon.raycastTarget = false;
            row.Icon.preserveAspect = true;
            int pad = Mathf.RoundToInt(UiStyle.Padding);
            stack.padding = new RectOffset(Mathf.RoundToInt(TextStart), pad, Mathf.RoundToInt(SlotY), pad);

            RectTransform top = UiStyle.CreateRect("Top", root);
            UiStyle.AddHorizontalRun(top.gameObject, 0f, UiStyle.Padding);

            row.Label = UiStyle.CreateText("Label", top, UiStyle.BodySize, UiStyle.Ink, FontStyle.Bold);
            UiStyle.Size(row.Label.gameObject, -1f, -1f).flexibleWidth = 1f;
            row.When = UiStyle.CreateText("When", top, UiStyle.SmallSize, UiStyle.MutedInk);
            row.When.horizontalOverflow = HorizontalWrapMode.Overflow;

            row.Dismiss = UiStyle.CreateButton("Dismiss", top, UiStyle.Plank, UiStyle.Plaster, out Text dismiss);
            dismiss.text = "Dismiss";
            dismiss.fontSize = UiStyle.SmallSize;
            UiStyle.Size(row.Dismiss.gameObject, DismissWidth, ButtonHeight);
            UiLever.Tag(row.Dismiss, Lever.DismissLetter);
            row.Dismiss.onClick.AddListener(() => Show(GodCommands.DismissLetter(row.LetterID)));

            row.Jump = UiStyle.CreateButton("JumpTo", top, UiStyle.Thatch, UiStyle.TimberDark, out Text jump);
            jump.text = "Jump to";
            jump.fontSize = UiStyle.SmallSize;
            UiStyle.Size(row.Jump.gameObject, JumpWidth, ButtonHeight);
            UiLever.Tag(row.Jump, Lever.JumpToEvent);
            row.Jump.onClick.AddListener(() => _jump?.Invoke(row.Location));
            row.Jump.transform.SetSiblingIndex(row.Dismiss.transform.GetSiblingIndex());

            row.Text = UiStyle.CreateText("Text", root, UiStyle.SmallSize, UiStyle.Ink);

            RectTransform run = UiStyle.CreateRect("Choices", root);
            UiStyle.AddHorizontalRun(run.gameObject, 0f, UiStyle.Spacing);
            row.ChoiceRun = run.gameObject;
            return row;
        }

        private Choice CreateChoice(Row row)
        {
            var choice = new Choice();
            choice.Button = UiStyle.CreateButton("Choice", row.ChoiceRun.transform, UiStyle.Thatch, UiStyle.TimberDark, out choice.Label);
            choice.Label.fontSize = UiStyle.SmallSize;
            choice.Label.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiStyle.Size(choice.Button.gameObject, 150f, ButtonHeight);
            UiLever.Tag(choice.Button, Lever.ResolveLetterChoice);
            choice.Button.onClick.AddListener(() => Show(GodCommands.ResolveLetterChoice(row.LetterID, choice.Index)));
            return choice;
        }

        private void Show(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            GodViewSnapshot after = GodViewSnapshot.Capture();
            Render(after.Letters, after.PendingLetters);
        }

        /// <summary>Clicks Dismiss on the letter <paramref name="letterID"/>, as a player would. False when
        /// that letter has no Dismiss on screen.</summary>
        public bool ClickDismiss(string letterID)
        {
            foreach (Row row in _rows)
            {
                if (row.Root.activeSelf && row.LetterID == letterID && row.Dismiss.gameObject.activeSelf)
                {
                    row.Dismiss.onClick.Invoke();
                    return true;
                }
            }
            return false;
        }

        /// <summary>Clicks "Jump to" on the letter <paramref name="letterID"/>, as a player would. False when
        /// that letter has none on screen or the jump went nowhere.</summary>
        public bool ClickJump(string letterID)
        {
            foreach (Row row in _rows)
            {
                if (row.Root.activeSelf && row.LetterID == letterID && row.Jump.gameObject.activeSelf)
                {
                    return _jump != null && _jump(row.Location);
                }
            }
            return false;
        }

        private sealed class Row
        {
            public GameObject Root;
            public Image Stripe;
            public Image Icon;
            public Button Jump;
            public EventLocationView Location;
            public Text Label;
            public Text When;
            public Text Text;
            public Button Dismiss;
            public GameObject ChoiceRun;
            public readonly List<Choice> Choices = new List<Choice>();
            public string LetterID;
        }

        private sealed class Choice
        {
            public Button Button;
            public Text Label;
            public int Index;
        }
    }
}
