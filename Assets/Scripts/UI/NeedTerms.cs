using System.Collections.Generic;
using System.Text;

namespace SimWorldHost.UI
{
    /// <summary>
    /// A citizen's needs that hurt now, in the roster's words (<see cref="SimWorld.God.View.CitizenLine.CriticalNeedDefNames"/>):
    /// food at urgent hunger or starving, rest at exhaustion, leisure run out. The core decides which needs are at
    /// that level by each need's own bands; this only puts them into a word the roster can print beside health,
    /// as a ward nurse writes "hungry, exhausted" on the chart beside the pulse, and a sentence for the hover.
    ///
    /// <para/>Hunger is the one that makes a row urgent: a starving worker is a household's first call, where a
    /// tired one will go to bed on their own. Pure, so the words are tested without the editor.
    /// </summary>
    public static class NeedTerms
    {
        public const string Food = "Food";
        public const string Rest = "Rest";
        public const string Joy = "Joy";

        /// <summary>The short word for a need at a level that hurts: "hungry", "exhausted", "no leisure". A need
        /// this does not know reads as its own name in lower case, so a new one still shows.</summary>
        public static string Word(string defName)
        {
            switch (defName)
            {
                case Food: return "hungry";
                case Rest: return "exhausted";
                case Joy: return "no leisure";
                default: return string.IsNullOrEmpty(defName) ? null : defName.ToLowerInvariant();
            }
        }

        /// <summary>The roster's health cell with the hurting needs after it: "64%, sick, hungry, exhausted". The
        /// dead carry none.</summary>
        public static string Health(string health, IReadOnlyList<string> critical, bool dead)
        {
            if (dead || critical == null || critical.Count == 0) return health;
            var text = new StringBuilder(health);
            foreach (string defName in critical)
            {
                string word = Word(defName);
                if (word != null) text.Append(", ").Append(word);
            }
            return text.ToString();
        }

        /// <summary>The health cell as the roster prints it, short enough for its column: the health, then the most
        /// pressing hurting need (hunger first), then "+N" for the rest: "100%, hungry +1". The full list is on the
        /// cell's hover (<see cref="Tip"/>), so nothing is lost by the cut. The dead carry none.</summary>
        public static string ShortHealth(string health, IReadOnlyList<string> critical, bool dead)
        {
            if (dead || critical == null || critical.Count == 0) return health;
            string first = null;
            int words = 0;
            foreach (string defName in critical)
            {
                string word = Word(defName);
                if (word == null) continue;
                words++;
                if (first == null || defName == Food) first = word;
            }
            if (first == null) return health;
            string text = health + ", " + first;
            return words > 1 ? text + " +" + (words - 1) : text;
        }

        /// <summary>Whether a hurting need makes the row urgent: hunger does.</summary>
        public static bool Urgent(IReadOnlyList<string> critical, bool dead)
        {
            if (dead || critical == null) return false;
            foreach (string defName in critical)
                if (defName == Food) return true;
            return false;
        }

        /// <summary>The hover on the health cell, one sentence a need; null when none hurts.</summary>
        public static string Tip(IReadOnlyList<string> critical, bool dead)
        {
            if (dead || critical == null || critical.Count == 0) return null;
            var text = new StringBuilder();
            foreach (string defName in critical)
            {
                string line = Sentence(defName);
                if (line == null) continue;
                if (text.Length > 0) text.Append('\n');
                text.Append(line);
            }
            return text.Length > 0 ? text.ToString() : null;
        }

        private static string Sentence(string defName)
        {
            switch (defName)
            {
                case Food: return "Hungry: they need a meal soon, and will weaken without one.";
                case Rest: return "Exhausted: they need a bed and a night's sleep.";
                case Joy: return "No leisure: worked without a break for too long, and their mood suffers for it.";
                default:
                    string word = Word(defName);
                    return word == null ? null : char.ToUpperInvariant(word[0]) + word.Substring(1) + ": this need is running out.";
            }
        }
    }
}
