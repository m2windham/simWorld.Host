namespace SimWorldHost.UI
{
    /// <summary>The building card's words (<see cref="BuildingCard"/>), from the string table: what kind of building,
    /// the age of its plan, finished or not, and its renewal. Pure, so a test reads them without a screen.</summary>
    public static class BuildingTerms
    {
        /// <summary>The families the core names (<c>BuildingView.Family</c>), each with its words and mark.</summary>
        public static readonly string[] Families = { "Forge", "Workshop", "Care", "Market", "Money", "Learning", "Hall", "Faith" };

        /// <summary>What kind of building, in a word ("Smithing"); the family's own name when the table has none.</summary>
        public static string FamilyWords(string family)
        {
            string key = "bcard.family." + family;
            return Strings.Has(key) ? Strings.Get(key) : family ?? "";
        }

        public static string FamilyTip(string family)
        {
            string key = "bcard.familyTip." + family;
            return Strings.Has(key) ? Strings.Get(key) : null;
        }

        /// <summary>The age of the plan ("Bronze Age"); the era's handle when the table has none.</summary>
        public static string EraWords(string eraDefName)
        {
            string key = "bcard.era." + eraDefName;
            return Strings.Has(key) ? Strings.Get(key) : eraDefName ?? "";
        }

        public static string EraTip(string eraDefName) => string.IsNullOrEmpty(eraDefName) ? null : Strings.Get("bcard.eraTip");

        public static string StateWords(bool complete) => Strings.Get(complete ? "insp.finished" : "insp.underConstruction");

        public static string StateTip(bool complete) => Strings.Get(complete ? "bcard.finishedTip" : "bcard.raisingTip");

        /// <summary>The renewal row: what replaces this building, else what it replaces, else null (no row). A label the
        /// view no longer lists reads as "a newer building" or "an older building".</summary>
        public static string RenewalWords(string replacedBy, bool isReplaced, string replaces, bool isReplacing)
        {
            if (isReplaced)
                return replacedBy != null ? Strings.Format("bcard.replacedBy", replacedBy) : Strings.Get("bcard.replacedByNewer");
            if (isReplacing)
                return replaces != null ? Strings.Format("bcard.replaces", replaces) : Strings.Get("bcard.replacesOlder");
            return null;
        }

        public static string RenewalTip(bool isReplaced) => Strings.Get(isReplaced ? "bcard.replacedByTip" : "bcard.replacesTip");
    }
}
