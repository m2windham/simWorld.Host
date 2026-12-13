using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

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
    /// <para/><b>Sign treaty.</b> Under each civilization, per treaty in <see cref="TreatyCatalogue.Treaties"/>:
    /// a Sign button (<see cref="GodCommands.SignTreaty"/>) when that treaty's <see cref="TreatyOfferView.CanSign"/>
    /// holds, otherwise a line "Treaty: reason" with the offer's <see cref="TreatyOfferView.Reason"/> verbatim
    /// (at war, say, a trade agreement is refused while an alliance is offered).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DiplomacyPanel : MonoBehaviour
    {
        private const float ButtonHeight = 26f;
        private const float ButtonWidth = 120f;
        private const float SignWidth = 200f;
        private const float StripeWidth = 4f;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private TextMeshProUGUI _ideology;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;
        private TextMeshProUGUI _empty;
        private IReadOnlyList<TreatyOption> _treaties = System.Array.Empty<TreatyOption>();

        /// <summary>Rows as drawn: "name | kind | standing | treaties | control | treaty controls", the last
        /// "Sign A, Sign B" or the core's reason when no treaty can be signed.</summary>
        public IReadOnlyList<string> ShownRows => _shown;

        public string ShownIdeology => _ideology != null ? _ideology.text : null;

        /// <summary>The creed line's hover as set, or null.</summary>
        public string ShownIdeologyTip => _ideology != null ? UiTip.Of(_ideology) : null;

        public string ShownEmpty => _empty != null && _empty.gameObject.activeSelf ? _empty.text : null;

        public string ShownFeedback => _feedbackRow != null && _feedbackRow.activeSelf ? _feedback.text : null;

        public const string NoneKnown = "No other civilization is known yet.";
        public const string DeclareWarLabel = "Declare war";
        public const string MakePeaceLabel = "Make peace";

        // ---- the view model ----

        /// <summary>The creed line (<see cref="CreedTerms.Line"/>): its name and tenets, in the core's labels, or that
        /// none has formed.</summary>
        public static string IdeologyText(IdeologySummary ideology) =>
            ideology == null ? CreedTerms.NoneFormed : CreedTerms.Line(ideology.Name, ideology.Memes);

        /// <summary>The creed line's hover: its customs (<see cref="CreedTerms.Tip"/>), or null.</summary>
        public static string IdeologyTip(IdeologySummary ideology) =>
            ideology == null ? null : CreedTerms.Tip(ideology.Memes, ideology.Precepts);

        /// <summary>"hostile, goodwill -40, at war" — the seam's standing and numbers; "defeated" says so first.</summary>
        public static string StandingText(FactionRelationView c)
        {
            string text = c.Standing.ToString().ToLowerInvariant() + ", goodwill " + c.Goodwill.ToString(CultureInfo.InvariantCulture);
            if (c.AtWar) text += ", at war";
            return c.Defeated ? "defeated; " + text : text;
        }

        /// <summary>"Trade pact until Day 3 of Seedtide, 5500, 9h; Old pact (lapsed)", or "no treaty".</summary>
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

        public static string SignLabel(TreatyOption treaty) => "Sign " + treaty.Label;

        /// <summary>The seam's offer of <paramref name="treaty"/> to <paramref name="c"/>, or null if it lists none.</summary>
        public static TreatyOfferView OfferFor(FactionRelationView c, TreatyOption treaty)
        {
            foreach (TreatyOfferView o in c.TreatyOffers) if (o.DefName == treaty.DefName) return o;
            return null;
        }

        /// <summary>"Trade agreement: reason" — a refused offer, the core's reason verbatim.</summary>
        public static string RefusedText(TreatyOption treaty, TreatyOfferView offer) => treaty.Label + ": " + offer.Reason;

        /// <summary>What the treaty run offers, per treaty in catalogue order: "Sign X" when the core would sign
        /// it, "X: reason" when it would not.</summary>
        public static string TreatyControlsText(FactionRelationView c, IReadOnlyList<TreatyOption> treaties)
        {
            var parts = new List<string>(treaties.Count);
            foreach (TreatyOption t in treaties)
            {
                TreatyOfferView offer = OfferFor(c, t);
                if (offer == null) continue;
                parts.Add(offer.CanSign ? SignLabel(t) : RefusedText(t, offer));
            }
            return string.Join(", ", parts);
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
            _feedbackRow = UiStyle.CreateText("Feedback", top, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Italic).gameObject;
            _feedback = _feedbackRow.GetComponent<TextMeshProUGUI>();
            _feedbackRow.SetActive(false);

            _list = UiScroll.Create(transform, horizontal: false, padding: UiStyle.Padding, spacing: UiStyle.Spacing * 2f);
            _empty = UiStyle.CreateText("Empty", _list, UiStyle.SmallSize, UiStyle.MutedInk, FontStyles.Italic);
            _empty.text = NoneKnown;
        }

        public void Render(IReadOnlyList<FactionRelationView> civilizations, IdeologySummary ideology,
            IReadOnlyList<TreatyOption> treaties)
        {
            Build();
            _treaties = treaties;
            _shown.Clear();

            _ideology.text = IdeologyText(ideology);
            UiTip.Set(_ideology, IdeologyTip(ideology));
            _empty.gameObject.SetActive(civilizations.Count == 0);
            while (_rows.Count < civilizations.Count) _rows.Add(CreateRow());
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                row.Root.SetActive(i < civilizations.Count);
                if (i < civilizations.Count) Apply(row, civilizations[i], treaties);
            }
        }

        private void Apply(Row row, FactionRelationView c, IReadOnlyList<TreatyOption> treaties)
        {
            row.CivilizationId = c.CivilizationId;
            row.AtWar = c.AtWar;
            row.Name.text = c.Name;
            row.Kind.text = c.CivilizationLabel;
            row.Standing.text = StandingText(c);
            row.Standing.color = c.Standing == DiplomaticStanding.Hostile ? UiStyle.RefusalInk : UiStyle.Ink;
            row.Treaties.text = TreatiesText(c.Treaties);
            // What turned them against us, in the core's words ("Things soured when you refused their tribute,
            // 3 days ago."), only while there is something the core can name (FactionRelationView.Grievance).
            string grievance = SeamText.GrievanceText(c.Grievance);
            row.Grievance.gameObject.SetActive(grievance != null);
            row.Grievance.text = grievance ?? "";
            row.Stripe.color = c.AtWar ? UiStyle.RoofTile : c.Standing == DiplomaticStanding.Ally ? UiStyle.Copper : UiStyle.Thatch;

            string control = ControlFor(c);
            row.ActionLabel.text = control;
            ((Image)row.Action.targetGraphic).color = c.AtWar ? UiStyle.Thatch : UiStyle.RoofTile;
            row.ActionLabel.color = c.AtWar ? UiStyle.TimberDark : UiStyle.Plaster;
            UiLever.Tag(row.Action, c.AtWar ? Lever.MakePeace : Lever.DeclareWar);

            while (row.Signs.Count < treaties.Count) row.Signs.Add(CreateSign(row));
            var refused = new List<string>();
            for (int t = 0; t < row.Signs.Count; t++)
            {
                Sign sign = row.Signs[t];
                TreatyOfferView offer = t < treaties.Count ? OfferFor(c, treaties[t]) : null;
                sign.Button.gameObject.SetActive(offer != null && offer.CanSign);
                if (offer == null) continue;
                sign.TreatyDefName = treaties[t].DefName;
                sign.Label.text = SignLabel(treaties[t]);
                // What the seal commits us to: the treaty's own description, whether it stops war or opens trade,
                // and how long it binds.
                UiTip.Set(sign.Button, TreatyTerms.Tip(treaties[t], c.AtWar));
                if (!offer.CanSign) refused.Add(RefusedText(treaties[t], offer));
            }
            row.TreatyReason.gameObject.SetActive(refused.Count > 0);
            row.TreatyReason.text = string.Join("\n", refused);

            _shown.Add(c.Name + " | " + c.CivilizationLabel + " | " + row.Standing.text + " | " + row.Treaties.text + " | " + control
                + " | " + TreatyControlsText(c, treaties));
        }

        private Sign CreateSign(Row row)
        {
            var sign = new Sign();
            sign.Button = UiStyle.CreateButton("Sign", row.SignRun, UiStyle.Thatch, UiStyle.TimberDark, out sign.Label);
            sign.Label.fontSize = UiStyle.SmallSize;
            UiStyle.Size(sign.Button.gameObject, SignWidth, ButtonHeight);
            UiLever.Tag(sign.Button, Lever.SignTreaty);
            sign.Button.onClick.AddListener(() => Show(GodCommands.SignTreaty(row.CivilizationId, sign.TreatyDefName)));
            return sign;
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

            row.Name = UiStyle.CreateText("Name", top, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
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
            row.Grievance = UiStyle.CreateText("Grievance", root, UiStyle.SmallSize, UiStyle.RefusalInk, FontStyles.Italic);
            row.Grievance.gameObject.SetActive(false);

            // The treaties on offer as a run of buttons, then one line per treaty the core would refuse.
            RectTransform run = UiStyle.CreateRect("SignTreaty", root);
            UiStyle.AddHorizontalRun(run.gameObject, 0f, UiStyle.Spacing);
            row.SignRun = run;
            row.TreatyReason = UiStyle.CreateText("TreatyRefusals", root, UiStyle.SmallSize, UiStyle.RefusalInk);
            return row;
        }

        private void Show(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            UiCues.Answer(result.Outcome == GodCommandOutcome.Done);
            GodViewSnapshot after = GodViewSnapshot.Capture();
            Render(after.Civilizations, GodViewSnapshot.CurrentIdeology(), _treaties);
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

        /// <summary>Clicks the Sign for <paramref name="treatyDefName"/> on <paramref name="civilizationId"/>'s
        /// row, as a player would. False when that button is not on screen.</summary>
        public bool ClickSign(string civilizationId, string treatyDefName)
        {
            foreach (Row row in _rows)
            {
                if (!row.Root.activeSelf || row.CivilizationId != civilizationId) continue;
                foreach (Sign sign in row.Signs)
                {
                    if (!sign.Button.gameObject.activeSelf || sign.TreatyDefName != treatyDefName) continue;
                    sign.Button.onClick.Invoke();
                    return true;
                }
            }
            return false;
        }

        /// <summary>The grievance line under <paramref name="civilizationId"/>'s row, or null when it is hidden.</summary>
        public string ShownGrievance(string civilizationId)
        {
            foreach (Row row in _rows)
            {
                if (row.Root.activeSelf && row.CivilizationId == civilizationId)
                    return row.Grievance.gameObject.activeSelf ? row.Grievance.text : null;
            }
            return null;
        }

        /// <summary>The refused-treaty lines under <paramref name="civilizationId"/>'s row ("Treaty: reason", one
        /// per line), or null when every treaty can be signed.</summary>
        public string ShownTreatyReason(string civilizationId)
        {
            foreach (Row row in _rows)
            {
                if (row.Root.activeSelf && row.CivilizationId == civilizationId)
                    return row.TreatyReason.gameObject.activeSelf ? row.TreatyReason.text : null;
            }
            return null;
        }

        private sealed class Sign
        {
            public Button Button;
            public TextMeshProUGUI Label;
            public string TreatyDefName;
        }

        private sealed class Row
        {
            public GameObject Root;
            public Image Stripe;
            public TextMeshProUGUI Name;
            public TextMeshProUGUI Kind;
            public TextMeshProUGUI Standing;
            public TextMeshProUGUI Treaties;
            public TextMeshProUGUI Grievance;
            public Button Action;
            public TextMeshProUGUI ActionLabel;
            public string CivilizationId;
            public bool AtWar;
            public RectTransform SignRun;
            public TextMeshProUGUI TreatyReason;
            public readonly List<Sign> Signs = new List<Sign>();
        }
    }
}
