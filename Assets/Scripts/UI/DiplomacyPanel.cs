using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The Diplomacy screen of the <see cref="RegisterWindow"/>: the civilization's own creed
    /// (<see cref="GodViewSnapshot.CurrentIdeology"/>) and every other civilization it knows
    /// (<see cref="GodViewSnapshot.Civilizations"/>) with its standing, goodwill and treaties. Each one has
    /// Declare war (<see cref="GodCommands.DeclareWar"/>) while at peace and Make peace
    /// (<see cref="GodCommands.MakePeace"/>) while at war, by the seam's <see cref="FactionRelationView.AtWar"/>.
    /// Whether the move is allowed (a pact that forbids war, a permanent enemy) is the core's to say: its
    /// answer is shown verbatim.
    ///
    /// <para/><b>No Sign treaty yet.</b> <see cref="GodCommands.SignTreaty"/> takes a treaty defName, and the
    /// seam lists only treaties already signed, so the host has no honest list to offer. Asked for in
    /// <c>docs/requests/REQ_004_TREATY_AND_ROLE_CATALOGUES.md</c>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DiplomacyPanel : MonoBehaviour
    {
        private const float ButtonHeight = 26f;
        private const float ButtonWidth = 120f;
        private const float StripeWidth = 4f;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private Text _ideology;
        private GameObject _feedbackRow;
        private Text _feedback;
        private Text _empty;

        /// <summary>Rows as drawn: "name | kind | standing | treaties | control".</summary>
        public IReadOnlyList<string> ShownRows => _shown;

        public string ShownIdeology => _ideology != null ? _ideology.text : null;

        public string ShownEmpty => _empty != null && _empty.gameObject.activeSelf ? _empty.text : null;

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        public const string NoneKnown = "No other civilization is known yet.";
        public const string DeclareWarLabel = "Declare war";
        public const string MakePeaceLabel = "Make peace";

        // ---- the view model ----

        /// <summary>"Our creed: Name. Memes: A, B. Precepts: C, D." in the core's labels, or that none has formed.</summary>
        public static string IdeologyText(IdeologySummary ideology)
        {
            if (ideology == null) return "Our creed: none has formed.";
            string text = "Our creed: " + ideology.Name + ".";
            if (ideology.Memes.Count > 0) text += " Memes: " + string.Join(", ", ideology.Memes) + ".";
            if (ideology.Precepts.Count > 0) text += " Precepts: " + string.Join(", ", ideology.Precepts) + ".";
            return text;
        }

        /// <summary>"hostile, goodwill -40, at war" — the seam's standing and numbers; "defeated" says so first.</summary>
        public static string StandingText(FactionRelationView c)
        {
            string text = c.Standing.ToString().ToLowerInvariant() + ", goodwill " + c.Goodwill.ToString(CultureInfo.InvariantCulture);
            if (c.AtWar) text += ", at war";
            return c.Defeated ? "defeated; " + text : text;
        }

        /// <summary>"Trade pact until Day 3 of Aprimay, 5500, 9h; Old pact (lapsed)", or "no treaty".</summary>
        public static string TreatiesText(IReadOnlyList<TreatyView> treaties)
        {
            if (treaties.Count == 0) return "no treaty";
            var parts = new List<string>(treaties.Count);
            foreach (TreatyView t in treaties)
            {
                if (!t.Active) parts.Add(t.Label + " (lapsed)");
                else if (t.ExpiresAtTick.HasValue) parts.Add(t.Label + " until " + LettersPanel.WhenText(t.ExpiresAtTick.Value));
                else parts.Add(t.Label);
            }
            return string.Join("; ", parts);
        }

        /// <summary>The one move the seam's war flag leaves: peace while at war, war otherwise.</summary>
        public static string ControlFor(FactionRelationView c) => c.AtWar ? MakePeaceLabel : DeclareWarLabel;

        // ---- the screen ----

        public void Build()
        {
            if (_list != null) return;

            UiStyle.AddVerticalStack(gameObject, 0f, 0f);

            RectTransform top = UiStyle.CreateRect("Notes", transform);
            UiStyle.AddVerticalStack(top.gameObject, UiStyle.Padding, 2f);
            _ideology = UiStyle.CreateText("Ideology", top, UiStyle.SmallSize, UiStyle.Ink);
            _feedbackRow = UiStyle.CreateText("Feedback", top, UiStyle.SmallSize, UiStyle.Ink, FontStyle.Italic).gameObject;
            _feedback = _feedbackRow.GetComponent<Text>();
            _feedbackRow.SetActive(false);

            _list = UiScroll.Create(transform, horizontal: false, padding: UiStyle.Padding, spacing: UiStyle.Spacing * 2f);
            _empty = UiStyle.CreateText("Empty", _list, UiStyle.SmallSize, UiStyle.MutedInk, FontStyle.Italic);
            _empty.text = NoneKnown;
        }

        public void Render(IReadOnlyList<FactionRelationView> civilizations, IdeologySummary ideology)
        {
            Build();
            _shown.Clear();

            _ideology.text = IdeologyText(ideology);
            _empty.gameObject.SetActive(civilizations.Count == 0);
            while (_rows.Count < civilizations.Count) _rows.Add(CreateRow());
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                row.Root.SetActive(i < civilizations.Count);
                if (i < civilizations.Count) Apply(row, civilizations[i]);
            }
        }

        private void Apply(Row row, FactionRelationView c)
        {
            row.CivilizationId = c.CivilizationId;
            row.AtWar = c.AtWar;
            row.Name.text = c.Name;
            row.Kind.text = c.CivilizationLabel;
            row.Standing.text = StandingText(c);
            row.Standing.color = c.Standing == DiplomaticStanding.Hostile ? UiStyle.RefusalInk : UiStyle.Ink;
            row.Treaties.text = TreatiesText(c.Treaties);
            row.Stripe.color = c.AtWar ? UiStyle.RoofTile : c.Standing == DiplomaticStanding.Ally ? UiStyle.Copper : UiStyle.Thatch;

            string control = ControlFor(c);
            row.ActionLabel.text = control;
            ((Image)row.Action.targetGraphic).color = c.AtWar ? UiStyle.Thatch : UiStyle.RoofTile;
            row.ActionLabel.color = c.AtWar ? UiStyle.TimberDark : UiStyle.Plaster;
            UiLever.Tag(row.Action, c.AtWar ? Lever.MakePeace : Lever.DeclareWar);

            _shown.Add(c.Name + " | " + c.CivilizationLabel + " | " + row.Standing.text + " | " + row.Treaties.text + " | " + control);
        }

        private Row CreateRow()
        {
            var row = new Row();
            RectTransform root = UiStyle.CreateRect("Civilization", _list);
            UiStyle.AddVerticalStack(root.gameObject, 0f, 0f);
            row.Root = root.gameObject;

            RectTransform top = UiStyle.CreateRect("Top", root);
            UiStyle.AddHorizontalRun(top.gameObject, 0f, UiStyle.Padding);

            RectTransform stripe = UiStyle.CreateRect("Stripe", top);
            row.Stripe = UiStyle.AddFill(stripe.gameObject, UiStyle.Thatch);
            row.Stripe.raycastTarget = false;
            UiStyle.Size(stripe.gameObject, StripeWidth, ButtonHeight);

            row.Name = UiStyle.CreateText("Name", top, UiStyle.BodySize, UiStyle.Ink, FontStyle.Bold);
            UiStyle.Size(row.Name.gameObject, 220f, -1f);
            row.Kind = UiStyle.CreateText("Kind", top, UiStyle.SmallSize, UiStyle.MutedInk);
            UiStyle.Size(row.Kind.gameObject, 180f, -1f);
            row.Standing = UiStyle.CreateText("Standing", top, UiStyle.SmallSize, UiStyle.Ink);
            UiStyle.Size(row.Standing.gameObject, -1f, -1f).flexibleWidth = 1f;

            row.Action = UiStyle.CreateButton("Action", top, UiStyle.RoofTile, UiStyle.Plaster, out row.ActionLabel);
            row.ActionLabel.fontSize = UiStyle.SmallSize;
            UiStyle.Size(row.Action.gameObject, ButtonWidth, ButtonHeight);
            UiLever.Tag(row.Action, Lever.DeclareWar);
            // One listener for the row's lifetime; it reads which move the row offers now.
            row.Action.onClick.AddListener(() =>
                Show(row.AtWar ? GodCommands.MakePeace(row.CivilizationId) : GodCommands.DeclareWar(row.CivilizationId)));

            row.Treaties = UiStyle.CreateText("Treaties", root, UiStyle.SmallSize, UiStyle.MutedInk);
            return row;
        }

        private void Show(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            GodViewSnapshot after = GodViewSnapshot.Capture();
            Render(after.Civilizations, GodViewSnapshot.CurrentIdeology());
        }

        /// <summary>Clicks the row's one control for <paramref name="civilizationId"/>, as a player would, and
        /// returns the label it carried; null when there is no such row.</summary>
        public string Click(string civilizationId)
        {
            foreach (Row row in _rows)
            {
                if (!row.Root.activeSelf || row.CivilizationId != civilizationId) continue;
                string label = row.ActionLabel.text;
                row.Action.onClick.Invoke();
                return label;
            }
            return null;
        }

        private sealed class Row
        {
            public GameObject Root;
            public Image Stripe;
            public Text Name;
            public Text Kind;
            public Text Standing;
            public Text Treaties;
            public Button Action;
            public Text ActionLabel;
            public string CivilizationId;
            public bool AtWar;
        }
    }
}
