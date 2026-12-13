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

        public string Label { get; }
        public string Value { get; }
        public TermTone Tone { get; }

        public override string ToString() => Label + ": " + Value;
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
        public const string From = "From";
        public const string Asks = "Asks";
        public const string Treasury = "Treasury";
        public const string Reward = "Reward";
        public const string Risk = "Risk";
        public const string IfRefused = "If you refuse";
        public const string TimeLeft = "Time left";

        /// <summary>The lines for <paramref name="offer"/>, in reading order. A line with nothing to say (no sender,
        /// no silver asked, an offer that never lapses) is left out rather than drawn empty.</summary>
        public static List<TermLine> Lines(QuestOfferView offer) => Lines(offer, null);

        /// <summary>As <see cref="Lines(QuestOfferView)"/>; a question that is not a quest but still answers itself
        /// when its time runs out (an ally's call to arms, <see cref="PendingLetterView.TimeLeftText"/> in
        /// <paramref name="letterTimeLeft"/>) gets the one "Time left" line, so it reads as pressing as a quest
        /// does. An offer's own time wins: the two are the same clock.</summary>
        public static List<TermLine> Lines(QuestOfferView offer, string letterTimeLeft)
        {
            var lines = new List<TermLine>(7);
            if (offer == null)
            {
                if (!string.IsNullOrEmpty(letterTimeLeft)) lines.Add(new TermLine(TimeLeft, letterTimeLeft + " to answer"));
                return lines;
            }
            if (!string.IsNullOrEmpty(offer.Sender))
            {
                lines.Add(new TermLine(From, SenderValue(offer.Sender, offer.SenderStanding, offer.SenderGoodwill),
                    offer.SenderStanding == DiplomaticStanding.Hostile ? TermTone.Bad : TermTone.Plain));
            }
            lines.Add(new TermLine(Asks, Sentence(offer.Asks)));
            if (offer.SilverAsked > 0 && offer.TreasurySilver.HasValue)
            {
                bool enough = offer.TreasurySilver.Value >= offer.SilverAsked;
                lines.Add(new TermLine(Treasury, TreasuryValue(offer.TreasurySilver.Value, offer.SilverAsked),
                    enough ? TermTone.Good : TermTone.Bad));
            }
            lines.Add(new TermLine(Reward, Sentence(offer.Reward)));
            lines.Add(new TermLine(Risk, Sentence(offer.Risk)));
            lines.Add(new TermLine(IfRefused, Sentence(offer.IfRefused)));
            if (offer.TimeLeftText != null) lines.Add(new TermLine(TimeLeft, offer.TimeLeftText + " to answer"));
            return lines;
        }

        /// <summary>"Varn Reach (hostile, goodwill -40)"; the name alone when the sender is not a civilization in
        /// this world (no standing to read).</summary>
        public static string SenderValue(string sender, DiplomaticStanding? standing, int? goodwill)
        {
            if (!standing.HasValue || !goodwill.HasValue) return Sentence(sender);
            return Sentence(sender) + " (" + standing.Value.ToString().ToLowerInvariant() + ", goodwill "
                + goodwill.Value.ToString(CultureInfo.InvariantCulture) + ")";
        }

        /// <summary>"312 silver now, enough" or "80 silver now, 60 short".</summary>
        public static string TreasuryValue(int held, int asked)
        {
            string now = held.ToString(CultureInfo.InvariantCulture) + " silver now, ";
            return held >= asked ? now + "enough" : now + (asked - held).ToString(CultureInfo.InvariantCulture) + " short";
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
            return ClosedHead + text;
        }

        /// <summary>The words before a closed answer's reason.</summary>
        public const string ClosedHead = "Not possible now: ";

        /// <summary>The core's phrase as the start of a line: its first letter capitalised, nothing else changed.</summary>
        public static string Sentence(string phrase) =>
            string.IsNullOrEmpty(phrase) ? phrase : char.ToUpperInvariant(phrase[0]) + phrase.Substring(1);
    }
}
