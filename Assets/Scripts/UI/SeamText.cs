using System.Collections.Generic;
using SimWorld.God.View;

namespace SimWorldHost.UI
{
    /// <summary>
    /// How the panels turn the core's structured text into what is drawn (text cleanup round 2): an edict's effect
    /// lines marked by which way they cut, and a chronicle line's words after its kind. Pure, so it is tested
    /// outside the editor; the panels call through.
    /// </summary>
    public static class SeamText
    {
        /// <summary>
        /// The diplomacy row's grievance line: the core's own sentence for what turned a civilization against us
        /// (<c>FactionRelationView.Grievance</c>, "Things soured when you refused their tribute, 3 days ago."),
        /// verbatim, or null when the core can name nothing. Peoples remember a slight, and a player who can see the
        /// cause can mend it: a goodwill figure alone says how far things fell, not why.
        /// </summary>
        public static string GrievanceText(string grievance) =>
            string.IsNullOrWhiteSpace(grievance) ? null : grievance.Trim();

        /// <summary>Which way each of <paramref name="effects"/> cuts for the town (+1 a gain, -1 a cost, 0 either
        /// way), read from the core's <see cref="EdictOption.EffectLines"/>; null when those lines are missing or do not
        /// match the words line for line, so a stale or partial reading never inks the wrong line.</summary>
        public static int[] SidesOf(IReadOnlyList<string> effects, IReadOnlyList<EdictEffect> lines)
        {
            if (effects == null || lines == null || effects.Count == 0 || lines.Count != effects.Count) return null;
            var sides = new int[effects.Count];
            for (int i = 0; i < effects.Count; i++)
            {
                if (lines[i] == null || lines[i].Text != effects[i]) return null;
                sides[i] = (int)lines[i].Side;
            }
            return sides;
        }

        /// <summary>The mark for a side, the same as the era path page's: "+" a gain, "−" a cost, "•" either way.</summary>
        public static string Mark(int side) => side > 0 ? "+" : side < 0 ? "\u2212" : "\u2022";

        /// <summary>The effect lines as the panel reads them back: each with its <see cref="Mark"/>. Without sides,
        /// the plain <see cref="EffectsText"/>.</summary>
        public static string MarkedEffectsText(IReadOnlyList<string> effects, int[] sides)
        {
            if (sides == null) return EffectsText(effects);
            var b = new System.Text.StringBuilder(effects.Count * 48);
            for (int i = 0; i < effects.Count; i++)
            {
                if (i > 0) b.Append('\n');
                b.Append(Mark(sides[i])).Append("  ").Append(effects[i]);
            }
            return b.ToString();
        }

        /// <summary>The core's effect lines, one per line, each marked as a point.</summary>
        public static string EffectsText(IReadOnlyList<string> effects)
        {
            if (effects == null || effects.Count == 0) return string.Empty;
            var b = new System.Text.StringBuilder(effects.Count * 48);
            for (int i = 0; i < effects.Count; i++)
            {
                if (i > 0) b.Append('\n');
                b.Append("- ").Append(effects[i]);
            }
            return b.ToString();
        }

        /// <summary>The words a chronicle row shows for <paramref name="entry"/>: after a mark for its kind
        /// (<paramref name="marked"/>), only <see cref="ChronicleEntryText.MarkedText"/>; else the whole line.</summary>
        public static string LineText(ChronicleEntryText entry, bool marked) => marked ? entry.MarkedText : entry.Text;

        /// <summary>
        /// The citizen card's idle line: the core's own sentence for why this person is standing about
        /// (<c>CitizenView.WhyNotWorking</c>, "Every kind of work is switched off for Kel."), verbatim, or null when
        /// they are busy or accounted for. A person standing about reads as a bug unless someone says why, and the
        /// core already knows (feedback blueprint: put a fact the core computes in front of the player). Shown only
        /// while it applies, so a busy person's card carries no extra line.
        /// </summary>
        public static string IdleText(string whyNotWorking) =>
            string.IsNullOrWhiteSpace(whyNotWorking) ? null : whyNotWorking.Trim();
    }
}
