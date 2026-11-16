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
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LettersPanel : MonoBehaviour
    {
        private const float ButtonHeight = 26f;
        private const float DismissWidth = 92f;
        private const float StripeWidth = 4f;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private GameObject _feedbackRow;
        private Text _feedback;
        private Text _empty;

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
            row.Text.text = letter.Text;
            row.Stripe.color = letter.IsChoice ? UiStyle.Copper : UiStyle.Thatch;

            row.Dismiss.gameObject.SetActive(!letter.IsChoice);
            string controls = letter.IsChoice ? "" : "Dismiss";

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
            UiStyle.AddVerticalStack(root.gameObject, 0f, 2f);
            row.Root = root.gameObject;

            RectTransform top = UiStyle.CreateRect("Top", root);
            UiStyle.AddHorizontalRun(top.gameObject, 0f, UiStyle.Padding);

            RectTransform stripe = UiStyle.CreateRect("Stripe", top);
            row.Stripe = UiStyle.AddFill(stripe.gameObject, UiStyle.Thatch);
            row.Stripe.raycastTarget = false;
            UiStyle.Size(stripe.gameObject, StripeWidth, ButtonHeight);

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

        private sealed class Row
        {
            public GameObject Root;
            public Image Stripe;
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
