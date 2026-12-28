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
    /// a Sign button (<see cref="GodCommands.SignTreaty"/>), live when that treaty's <see cref="TreatyOfferView.CanSign"/>
    /// holds and greyed otherwise, with the offer's <see cref="TreatyOfferView.Reason"/> verbatim on its hover
    /// (<see cref="QuestTerms.ClosedTip"/>, as a letter's closed answer). A red line per refused treaty under every
    /// people made the page read as a wall of refusals; the greyed button keeps the offer in its place in the run.
    ///
    /// <para/><b>Declare war asks twice</b> (<see cref="UiConfirm"/>): it cannot be taken back by the same hand, since
    /// peace needs the other side's consent. Its hover says what it costs. The peoples are ordered by what needs the
    /// player most: those we are at war with, then allies, then the rest, the wiped-out last (<see cref="Rank"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DiplomacyPanel : MonoBehaviour
    {
        private const float ButtonHeight = 26f;
        private const float ButtonWidth = 170f;
        private const float SignWidth = 200f;
        private const float StripeWidth = 4f;

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<string> _shown = new List<string>();
        private RectTransform _list;
        private TextMeshProUGUI _ideology;
        private GameObject _feedbackRow;
        private TextMeshProUGUI _feedback;
        private float _answerAt;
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

        public static string NoneKnown => Strings.Get("diplo.noneKnown");
        public static string DeclareWarLabel => Strings.Get("diplo.declareWar");
        public static string MakePeaceLabel => Strings.Get("diplo.makePeace");

        /// <summary>Declare war's face after the first press.</summary>
        public static string DeclareWarConfirm => UiConfirm.ConfirmText(Strings.Get("confirm.declareWar"));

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
            string text = Strings.Format(c.AtWar ? "diplo.standingAtWar" : "diplo.standing", Strings.Get("diplo.standing." + c.Standing),
                c.Goodwill.ToString(CultureInfo.InvariantCulture));
            return c.Defeated ? Strings.Format("diplo.defeated", text) : text;
        }

        /// <summary>"Trade pact until Day 3 of Seedtide, 5500, 9h; Old pact (lapsed)", or "no treaty".</summary>
        public static string TreatiesText(IReadOnlyList<TreatyView> treaties)
        {
            if (treaties.Count == 0) return Strings.Get("diplo.noTreaty");
            var parts = new List<string>(treaties.Count);
            foreach (TreatyView t in treaties)
            {
                if (!t.Active) parts.Add(Strings.Format("diplo.lapsed", t.Label));
                else if (t.ExpiresAtTick.HasValue) parts.Add(Strings.Format("diplo.until", t.Label, LettersPanel.WhenText(t.ExpiresAtTick.Value)));
                else parts.Add(t.Label);
            }
            string joined = null;
            foreach (string part in parts) joined = joined == null ? part : Strings.Format("diplo.treatyPair", joined, part);
            return joined;
        }

        public static string SignLabel(TreatyOption treaty) => Strings.Format("diplo.sign", treaty.Label);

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

        /// <summary>Where a people stands in the list: 0 at war with us, 1 allied, 2 anyone else, 3 wiped out. A war
        /// and an ally are what the player acts on; a people that is gone can neither threaten nor help.</summary>
        public static int Rank(bool atWar, DiplomaticStanding standing, bool defeated)
        {
            if (defeated) return 3;
            if (atWar) return 0;
            return standing == DiplomaticStanding.Ally ? 1 : 2;
        }

        /// <summary><paramref name="civilizations"/> by <see cref="Rank"/>, the seam's order kept within a rank.</summary>
        public static List<FactionRelationView> Ordered(IReadOnlyList<FactionRelationView> civilizations)
        {
            var ordered = new List<FactionRelationView>(civilizations.Count);
            for (int rank = 0; rank <= 3; rank++)
                foreach (FactionRelationView c in civilizations)
                    if (Rank(c.AtWar, c.Standing, c.Defeated) == rank) ordered.Add(c);
            return ordered;
        }

        /// <summary>The labels of the treaties in force with a people, for <see cref="DeclareWarTip"/>.</summary>
        public static List<string> ActiveTreatyLabels(IReadOnlyList<TreatyView> treaties)
        {
            var labels = new List<string>();
            foreach (TreatyView t in treaties) if (t.Active) labels.Add(t.Label);
            return labels;
        }

        /// <summary>
        /// Declare war's hover: what it costs. A declaration drops goodwill to the floor (the core's
        /// <c>Faction.WarDeclarationGoodwillChange</c> is -200 on a -100..100 scale), their caravans refuse to trade
        /// while it lasts (the trade screen's trust line), and peace needs their consent. Treaties in force with them
        /// are named: a trade agreement with a people we are fighting buys nothing. A pact that forbids war is the
        /// core's to refuse, in its words, when pressed.
        /// </summary>
        public static string DeclareWarTip(string name, IReadOnlyList<string> activeTreaties)
        {
            string text = Strings.Format("diplo.declareWarTip", name);
            if (activeTreaties != null && activeTreaties.Count > 0)
                text += "\n" + Strings.Format("diplo.voided", Strings.List(activeTreaties));
            return text;
        }

        /// <summary>Make peace's hover.</summary>
        public static string MakePeaceTip => Strings.Get("diplo.makePeaceTip");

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
            civilizations = Ordered(civilizations);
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
            UiTip.Set(row.Action, c.AtWar ? MakePeaceTip : DeclareWarTip(c.Name, ActiveTreatyLabels(c.Treaties)));
            // The subject is the people and the move: a row reused for another people, or turned from war to peace,
            // drops a confirm meant for the old one.
            row.Confirm.Describe(c.CivilizationId + "|" + control, control, c.AtWar ? null : DeclareWarConfirm);

            while (row.Signs.Count < treaties.Count) row.Signs.Add(CreateSign(row));
            var refused = new List<string>();
            for (int t = 0; t < row.Signs.Count; t++)
            {
                Sign sign = row.Signs[t];
                TreatyOfferView offer = t < treaties.Count ? OfferFor(c, treaties[t]) : null;
                sign.Button.gameObject.SetActive(offer != null);
                if (offer == null) continue;
                sign.TreatyDefName = treaties[t].DefName;
                sign.Label.text = SignLabel(treaties[t]);
                sign.Button.interactable = offer.CanSign;
                sign.Label.color = offer.CanSign ? UiStyle.TimberDark : UiStyle.MutedInk;
                // What the seal commits us to: the treaty's own description, whether it stops war or opens trade,
                // and how long it binds; a refused one leads with the core's reason, as a letter's closed answer does.
                string terms = TreatyTerms.Tip(treaties[t], c.AtWar);
                UiTip.Set(sign.Button, offer.CanSign ? terms : JoinTip(QuestTerms.ClosedTip(offer.Reason), terms));
                if (!offer.CanSign) refused.Add(RefusedText(treaties[t], offer));
            }
            row.RefusedLines = refused.Count == 0 ? null : string.Join("\n", refused);

            _shown.Add(c.Name + " | " + c.CivilizationLabel + " | " + row.Standing.text + " | " + row.Treaties.text + " | " + control
                + " | " + TreatyControlsText(c, treaties));
        }

        private static string JoinTip(string first, string second)
        {
            if (string.IsNullOrEmpty(first)) return second;
            return string.IsNullOrEmpty(second) ? first : first + "\n\n" + second;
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
            // One confirm for the row's lifetime; it reads which move the row offers now. War asks twice, peace once,
            // and both ignore the tail of a double-click that lands on the button the first half turned it into.
            row.Confirm = UiConfirm.Attach(row.Action, row.ActionLabel, () =>
                Show(row.AtWar ? GodCommands.MakePeace(row.CivilizationId) : GodCommands.DeclareWar(row.CivilizationId)));

            row.Treaties = UiStyle.CreateText("Treaties", root, UiStyle.SmallSize, UiStyle.MutedInk);
            row.Grievance = UiStyle.CreateText("Grievance", root, UiStyle.SmallSize, UiStyle.RefusalInk, FontStyles.Italic);
            row.Grievance.gameObject.SetActive(false);

            // The treaties as a run of buttons, a refused one greyed with its reason on the hover.
            RectTransform run = UiStyle.CreateRect("SignTreaty", root);
            UiStyle.AddHorizontalRun(run.gameObject, 0f, UiStyle.Spacing);
            row.SignRun = run;
            return row;
        }

        private void Show(GodCommandResult result)
        {
            _feedbackRow.SetActive(true);
            _feedback.text = result.Reason;
            _answerAt = Time.unscaledTime;
            _feedback.color = result.Outcome == GodCommandOutcome.Done ? UiStyle.Ink : UiStyle.RefusalInk;
            UiCues.Answer(result.Outcome == GodCommandOutcome.Done);
            GodViewSnapshot after = GodViewSnapshot.Capture();
            Render(after.Civilizations, GodViewSnapshot.CurrentIdeology(), _treaties);
        }

        // The answer to the last press goes after a few seconds and when the page is hidden (UiAnswerLine).
        private void Update()
        {
            if (_feedbackRow != null && _feedbackRow.activeSelf && UiAnswerLine.Expired(_answerAt, Time.unscaledTime))
                _feedbackRow.SetActive(false);
        }

        private void OnDisable()
        {
            if (_feedbackRow != null) _feedbackRow.SetActive(false);
        }

        /// <summary>Clicks the row's one control for <paramref name="civilizationId"/> as a player who means it would
        /// (pressing again to confirm a war), and returns the label it carried; null when there is no such row.</summary>
        public string Click(string civilizationId)
        {
            foreach (Row row in _rows)
            {
                if (!row.Root.activeSelf || row.CivilizationId != civilizationId) continue;
                string label = row.ActionLabel.text;
                row.Confirm.PressAndConfirm();
                return label;
            }
            return null;
        }

        /// <summary>One press of the row's control, as the EventSystem would make it: the first of war's two arms it.
        /// Returns the label it shows after; null when there is no such row.</summary>
        public string PressOnce(string civilizationId)
        {
            foreach (Row row in _rows)
            {
                if (!row.Root.activeSelf || row.CivilizationId != civilizationId) continue;
                row.Action.onClick.Invoke();
                return row.ActionLabel.text;
            }
            return null;
        }

        /// <summary>The hover on the row's control, or null when there is no such row.</summary>
        public string ShownActionTip(string civilizationId)
        {
            foreach (Row row in _rows)
                if (row.Root.activeSelf && row.CivilizationId == civilizationId) return UiTip.Of(row.Action);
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
                    if (!sign.Button.gameObject.activeSelf || !sign.Button.interactable || sign.TreatyDefName != treatyDefName) continue;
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

        /// <summary>The treaties <paramref name="civilizationId"/>'s row shows greyed, with the core's reason for each
        /// ("Treaty: reason", one per line, the reason being what its hover says), or null when every treaty can be
        /// signed.</summary>
        public string ShownTreatyReason(string civilizationId)
        {
            foreach (Row row in _rows)
            {
                if (row.Root.activeSelf && row.CivilizationId == civilizationId) return row.RefusedLines;
            }
            return null;
        }

        /// <summary>The hover on <paramref name="civilizationId"/>'s Sign for <paramref name="treatyDefName"/>, and
        /// whether that button is live; null when it is not on screen.</summary>
        public string ShownSignTip(string civilizationId, string treatyDefName, out bool live)
        {
            live = false;
            foreach (Row row in _rows)
            {
                if (!row.Root.activeSelf || row.CivilizationId != civilizationId) continue;
                foreach (Sign sign in row.Signs)
                {
                    if (!sign.Button.gameObject.activeSelf || sign.TreatyDefName != treatyDefName) continue;
                    live = sign.Button.interactable;
                    return UiTip.Of(sign.Button);
                }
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
            public UiConfirm Confirm;
            public string CivilizationId;
            public bool AtWar;
            public RectTransform SignRun;
            public string RefusedLines;
            public readonly List<Sign> Signs = new List<Sign>();
        }
    }
}
