using System.Collections.Generic;
using System.Globalization;
using SimWorld.God.View;

namespace SimWorldHost.UI
{
    /// <summary>How a term line reads against the rest: plain, or flagged good or bad for the player.</summary>
    public enum TermTone
    {
        Plain,
        Good,
        Bad,
    }

    /// <summary>One line of a quest offer's terms as drawn: "Asks" beside "140 silver from your treasury, ...".</summary>
    public readonly struct TermLine
    {
        public TermLine(string label, string value, TermTone tone = TermTone.Plain)
        {
            Label = label;
            Value = value;
            Tone = tone;
        }

        /// <summary>The English handle code and tests match on (<see cref="QuestTerms.From"/> and the rest); the player
        /// reads <see cref="ShownLabel"/>.</summary>
        public string Label { get; }
        public string Value { get; }
        public TermTone Tone { get; }

        /// <summary>The label as the player reads it, through <c>quest.label.&lt;Label without spaces&gt;</c>.</summary>
        public string ShownLabel => QuestTerms.LabelWords(Label);

        public override string ToString() => Strings.Format("quest.line", ShownLabel, Value);
    }

    /// <summary>
    /// The terms of a quest offer as the Letters screen lays them out (<see cref="QuestOfferView"/>): who sends it,
    /// what it asks and whether the treasury can meet it now, what it pays, what can go wrong, what refusing does
    /// and how long is left. A quest pauses the game as a decision; these are the lines the decision is made on,
    /// one fact to a line so the eye finds the one it wants.
    ///
    /// <para/>Every value is the core's own wording, only capitalised for the start of a line. The one thing
    /// composed here is the treasury line, which sets the two numbers the core gives side by side
    /// (<see cref="QuestOfferView.TreasurySilver"/> against <see cref="QuestOfferView.SilverAsked"/>).
    /// </summary>
    public static class QuestTerms
    {
        // The line labels are English handles, shown through quest.label.<label without spaces> (LabelWords).
        public const string From = "From";
        public const string Grievance = "Grievance";
        public const string Asks = "Asks";
        public const string Treasury = "Treasury";
        public const string Reward = "Reward";
        public const string Risk = "Risk";
        public const string IfRefused = "If you refuse"; // not player text: a line's handle (quest.label.*)
        public const string TimeLeft = "Time left"; // not player text: a line's handle (quest.label.*)

        /// <summary>Every line label, in reading order (the key test checks each has its <c>quest.label.*</c> line).</summary>
        public static readonly string[] LabelHandles = { From, Grievance, Asks, Treasury, Reward, Risk, IfRefused, TimeLeft };

        /// <summary>The table's words for a line label, or the label itself where the table has none.</summary>
        public static string LabelWords(string label)
        {
            if (string.IsNullOrEmpty(label)) return label;
            string key = "quest.label." + label.Replace(" ", string.Empty);
            return Strings.Has(key) ? Strings.Get(key) : label;
        }

        /// <summary>The lines for <paramref name="offer"/>, in reading order. A line with nothing to say (no sender,
        /// no silver asked, an offer that never lapses) is left out rather than drawn empty.</summary>
        public static List<TermLine> Lines(QuestOfferView offer) => Lines(offer, null, null);

        /// <summary>As <see cref="Lines(QuestOfferView)"/>; a question that is not a quest but still answers itself
        /// when its time runs out (an ally's call to arms, <see cref="PendingLetterView.TimeLeftText"/> in
        /// <paramref name="letterTimeLeft"/>) gets the one "Time left" line, so it reads as pressing as a quest
        /// does. An offer's own time wins: the two are the same clock.</summary>
        public static List<TermLine> Lines(QuestOfferView offer, string letterTimeLeft) => Lines(offer, letterTimeLeft, null);

        /// <summary>
        /// The lines for <paramref name="offer"/> with, under the sender, what the sender holds against us
        /// (<see cref="FactionRelationView.Grievance"/>, found in <paramref name="civilizations"/> by
        /// <see cref="QuestOfferView.SenderCivilizationId"/>): "Things soured when you refused their tribute, 3 days
        /// ago." A demand is read in light of the quarrel behind it, the way a court reads a claim beside the dispute
        /// that brought it (feedback blueprint D). Left out when the core names none. With no offer, only the letter's
        /// own "Time left" line, as <see cref="Lines(QuestOfferView, string)"/> says.
        /// </summary>
        public static List<TermLine> Lines(QuestOfferView offer, string letterTimeLeft, IReadOnlyList<FactionRelationView> civilizations)
        {
            var lines = new List<TermLine>(8);
            if (offer == null)
            {
                if (!string.IsNullOrEmpty(letterTimeLeft)) lines.Add(new TermLine(TimeLeft, Strings.Format("quest.toAnswer", letterTimeLeft)));
                return lines;
            }
            if (!string.IsNullOrEmpty(offer.Sender))
            {
                lines.Add(new TermLine(From, SenderValue(offer.Sender, offer.SenderStanding, offer.SenderGoodwill),
                    offer.SenderStanding == DiplomaticStanding.Hostile ? TermTone.Bad : TermTone.Plain));
                string grievance = GrievanceOf(offer.SenderCivilizationId, civilizations);
                if (!string.IsNullOrEmpty(grievance)) lines.Add(new TermLine(Grievance, Sentence(grievance), TermTone.Bad));
            }
            lines.Add(new TermLine(Asks, Sentence(offer.Asks)));
            if (offer.SilverAsked > 0 && offer.TreasurySilver.HasValue)
            {
                // Whether it can be paid is the core's (QuestOfferView.CanPayNow): a short purse is made up in goods,
                // as Danegeld was paid in plate and cloth as well as coin.
                bool enough = offer.CanPayNow ?? offer.TreasurySilver.Value >= offer.SilverAsked;
                lines.Add(new TermLine(Treasury, TreasuryValue(offer.TreasurySilver.Value, offer.SilverAsked, enough),
                    enough ? TermTone.Good : TermTone.Bad));
            }
            lines.Add(new TermLine(Reward, Sentence(offer.Reward)));
            lines.Add(new TermLine(Risk, Sentence(offer.Risk)));
            lines.Add(new TermLine(IfRefused, Sentence(offer.IfRefused)));
            if (offer.TimeLeftText != null) lines.Add(new TermLine(TimeLeft, Strings.Format("quest.toAnswer", offer.TimeLeftText)));
            return lines;
        }

        /// <summary>"Varn Reach (hostile, goodwill -40)"; the name alone when the sender is not a civilization in
        /// this world (no standing to read).</summary>
        public static string SenderValue(string sender, DiplomaticStanding? standing, int? goodwill)
        {
            if (!standing.HasValue || !goodwill.HasValue) return Sentence(sender);
            return Strings.Format("quest.sender", Sentence(sender), Strings.Get("quest.standing." + standing.Value),
                goodwill.Value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>The core's sentence for what the civilization <paramref name="civilizationId"/> holds against us,
        /// or null when it is not among <paramref name="civilizations"/> or holds nothing the core can name.</summary>
        public static string GrievanceOf(string civilizationId, IReadOnlyList<FactionRelationView> civilizations)
        {
            if (string.IsNullOrEmpty(civilizationId) || civilizations == null) return null;
            foreach (FactionRelationView c in civilizations)
            {
                if (c.CivilizationId == civilizationId) return c.Grievance;
            }
            return null;
        }

        /// <summary>"312 silver now, enough" or "80 silver now, 60 short", read from the silver alone.</summary>
        public static string TreasuryValue(int held, int asked) => TreasuryValue(held, asked, held >= asked);

        /// <summary>The treasury line with the core's word on whether the whole sum can be handed over
        /// (<paramref name="canPay"/>, <see cref="QuestOfferView.CanPayNow"/>), which counts the goods that make up a
        /// short purse: "312 silver now, enough", "80 silver now; goods make up the other 60", or "80 silver now, 60
        /// short, and too few goods to make it up".</summary>
        public static string TreasuryValue(int held, int asked, bool canPay)
        {
            string now = held.ToString(CultureInfo.InvariantCulture);
            if (held >= asked) return Strings.Format("quest.treasury.enough", now);
            string gap = (asked - held).ToString(CultureInfo.InvariantCulture);
            return Strings.Format(canPay ? "quest.treasury.goods" : "quest.treasury.short", now, gap);
        }

        /// <summary>The hover on an answer the core says cannot be given now
        /// (<see cref="PendingLetterChoiceView.Refusal"/>): "Not possible now: nobody fit to fight is at home." Null
        /// for an answer that can be given, which keeps no hover.</summary>
        public static string ClosedTip(string refusal)
        {
            if (string.IsNullOrEmpty(refusal)) return null;
            string text = Sentence(refusal.Trim());
            char last = text[text.Length - 1];
            if (last != '.' && last != '!' && last != '?') text += ".";
            return Strings.Format("quest.closed", text);
        }

        /// <summary>The words before a closed answer's reason (<c>quest.closed</c> with nothing in its slot).</summary>
        public static string ClosedHead => Strings.Format("quest.closed", string.Empty);

        /// <summary>The core's phrase as the start of a line: its first letter capitalised, nothing else changed.</summary>
        public static string Sentence(string phrase) =>
            string.IsNullOrEmpty(phrase) ? phrase : char.ToUpperInvariant(phrase[0]) + phrase.Substring(1);
    }
}
