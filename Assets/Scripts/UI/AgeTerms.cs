namespace SimWorldHost.UI
{
    /// <summary>
    /// How old someone is, in the citizen panel's and the roster's words (<see cref="SimWorld.God.View.CitizenView.AgeBiologicalYears"/>,
    /// <see cref="SimWorld.God.View.CitizenLine.LifeStageLabel"/>). A parish register gives every name an age; a town
    /// where children mind fires in a cold snap and elders feel the winter first should say who is a child and who is
    /// old, not leave the player to guess from a name. The years are the core's; this only words them.
    ///
    /// <para/>Pure, so the words are tested without the editor.
    /// </summary>
    public static class AgeTerms
    {
        public const string Label = "Age";

        /// <summary>"under a year", "1 year", "34 years".</summary>
        public static string Years(int years) =>
            years <= 0 ? "under a year" : years == 1 ? "1 year" : years + " years";

        /// <summary>The citizen panel's Age value: "34 years". When the body's age and the years since birth part (a
        /// body slowed or stopped), both: "34 years (born 61 years ago)". Null when the core does not know.</summary>
        public static string Panel(int? biological, int? chronological)
        {
            if (!biological.HasValue) return null;
            string text = Years(biological.Value);
            if (chronological.HasValue && chronological.Value > biological.Value)
                text += " (born " + Years(chronological.Value) + " ago)";
            return text;
        }

        /// <summary>The roster name's hover: "Aged 7, a child", "Aged 34, an adult"; the age alone when the core names
        /// no stage.</summary>
        public static string RosterTip(int years, string lifeStageLabel)
        {
            string text = "Aged " + (years <= 0 ? "under a year" : years.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (string.IsNullOrEmpty(lifeStageLabel)) return text;
            return text + ", " + Article(lifeStageLabel) + " " + lifeStageLabel;
        }

        private static string Article(string word) => "aeiouAEIOU".IndexOf(word[0]) >= 0 ? "an" : "a";
    }
}
