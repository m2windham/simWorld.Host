using System.Collections.Generic;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The Story screen of the <see cref="RegisterWindow"/>: who tells this civilization's story and at what
    /// difficulty (<see cref="GodViewSnapshot.Storyteller"/>), and every storyteller and difficulty content
    /// offers, in the core's catalogue order (<see cref="StorytellerCatalogue"/>), each with the core's
    /// description. Choose asks <see cref="GodCommands.SetStoryteller"/> or <see cref="GodCommands.SetDifficulty"/>
    /// for the running game; the answer is shown verbatim. The one in force has no Choose (the core would
    /// answer "already"). <see cref="GameMenu"/>'s New game keeps both choices for the new world.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StorytellerPanel : MonoBehaviour
    {
        private const float ButtonHeight = 26f;
        private const float ChooseWidth = 92f;
        private const float StripeWidth = 4f;

        private readonly List<Row> _storytellers = new List<Row>();
        private readonly List<Row> _difficulties = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private TextMeshProUGUI _current;
        private TextMeshProUGUI _storytellerHeading;
        private TextMeshProUGUI _difficultyHeading;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;

        /// <summary>Rows as drawn: "Storyteller|Difficulty | label | control", control "Choose" or "in force".</summary>
        public IReadOnlyList<string> ShownRows => _shown;

        public string ShownCurrent => _current != null ? _current.text : null;

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        public static string InForce => Strings.Get("teller.inForce");

        /// <summary>A row's button face where the option is not in force.</summary>
        public static string ChooseText => Strings.Get("teller.choose");

        // ---- the view model ----

        /// <summary>"Storyteller: The Annalist  ·  Medium" in the core's labels.</summary>
        public static string CurrentText(StorytellerView view)
        {
            string teller = view.Current != null ? Strings.Format("teller.current", view.Current.Label) : Strings.Get("teller.none");
            return view.CurrentDifficulty != null ? Strings.Format("teller.withDifficulty", teller, view.CurrentDifficulty.Label) : teller;
        }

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
            _storytellerHeading = Heading("Storyteller");
            _difficultyHeading = Heading("Difficulty");
        }

        private TextMeshProUGUI Heading(string text)
        {
            TextMeshProUGUI heading = UiStyle.CreateText(text + "Heading", _list, UiStyle.TitleSize, UiStyle.Ink, FontStyles.Bold);
            heading.text = text;
            return heading;
        }

        public void Render(StorytellerView view)
        {
            Build();
            _shown.Clear();
            _current.text = CurrentText(view);

            // Heading, its rows, the next heading, its rows: sibling order is set every render, as pools grow.
            int at = 0;
            _storytellerHeading.transform.SetSiblingIndex(at++);
            var tellers = new List<(string defName, string label, string description, bool current)>();
            foreach (StorytellerOption o in view.Storytellers)
                tellers.Add((o.DefName, o.Label, o.Description, view.Current != null && view.Current.DefName == o.DefName));
            at = Fill(_storytellers, tellers, false, at, "Storyteller");

            _difficultyHeading.transform.SetSiblingIndex(at++);
            var levels = new List<(string defName, string label, string description, bool current)>();
            foreach (DifficultyOption o in view.Difficulties)
                levels.Add((o.DefName, o.Label, o.Description, view.CurrentDifficulty != null && view.CurrentDifficulty.DefName == o.DefName));
            Fill(_difficulties, levels, true, at, "Difficulty");
        }

        private int Fill(List<Row> rows, List<(string defName, string label, string description, bool current)> options,
            bool difficulty, int at, string kind)
        {
            while (rows.Count < options.Count) rows.Add(CreateRow(difficulty));
            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];
                bool on = i < options.Count;
                row.Root.SetActive(on);
                row.Root.transform.SetSiblingIndex(at++);
                if (!on) continue;

                var o = options[i];
                row.DefName = o.defName;
                row.Label.text = o.label;
                row.Description.text = o.description;
                row.Description.gameObject.SetActive(!string.IsNullOrEmpty(o.description));
                row.Stripe.color = o.current ? UiStyle.Copper : UiStyle.Daub;
                row.Choose.gameObject.SetActive(!o.current);
                row.State.gameObject.SetActive(o.current);
                _shown.Add(kind + " | " + o.label + " | " + (o.current ? InForce : ChooseText));
            }
            return at;
        }

        private Row CreateRow(bool difficulty)
        {
            var row = new Row();
            RectTransform root = UiStyle.CreateRect(difficulty ? "Difficulty" : "Storyteller", _list);
            UiStyle.AddVerticalStack(root.gameObject, 0f, 0f);
            row.Root = root.gameObject;

            RectTransform top = UiStyle.CreateRect("Top", root);
            UiStyle.AddHorizontalRun(top.gameObject, 0f, UiStyle.Padding);

            RectTransform stripe = UiStyle.CreateRect("Stripe", top);
            row.Stripe = UiStyle.AddFill(stripe.gameObject, UiStyle.Daub);
            row.Stripe.raycastTarget = false;
            UiStyle.Size(stripe.gameObject, StripeWidth, ButtonHeight);

            row.Label = UiStyle.CreateText("Label", top, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            UiStyle.Size(row.Label.gameObject, -1f, -1f).flexibleWidth = 1f;

            row.State = UiStyle.CreateText("State", top, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            row.State.text = InForce;
            row.State.alignment = TextAlignmentOptions.Center;
            UiStyle.Size(row.State.gameObject, ChooseWidth, ButtonHeight);

            row.Choose = UiStyle.CreateButton("Choose", top, UiStyle.Thatch, UiStyle.TimberDark, out TextMeshProUGUI choose);
            choose.text = ChooseText;
            choose.fontSize = UiStyle.SmallSize;
            UiStyle.Size(row.Choose.gameObject, ChooseWidth, ButtonHeight);
            UiLever.Tag(row.Choose, difficulty ? Lever.SetDifficulty : Lever.SetStoryteller);
            row.Choose.onClick.AddListener(() =>
                Show(difficulty ? GodCommands.SetDifficulty(row.DefName) : GodCommands.SetStoryteller(row.DefName)));

            row.Description = UiStyle.CreateText("Description", root, UiStyle.SmallSize, UiStyle.MutedInk);
            return row;
        }

        private void Show(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            _answerAt = Time.unscaledTime;
            if (!(result.Outcome == GodCommandOutcome.Done)) UiCues.Play(Audio.UiCue.Refuse);
            Render(GodViewSnapshot.Capture().Storyteller);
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

        /// <summary>Clicks Choose on the storyteller (or, with <paramref name="difficulty"/>, the difficulty)
        /// <paramref name="defName"/>, as a player would. False when it has no Choose on screen.</summary>
        public bool Click(string defName, bool difficulty)
        {
            foreach (Row row in difficulty ? _difficulties : _storytellers)
            {
                if (row.Root.activeSelf && row.DefName == defName && row.Choose.gameObject.activeSelf)
                {
                    row.Choose.onClick.Invoke();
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
            public Button Choose;
            public string DefName;
        }
    }
}
