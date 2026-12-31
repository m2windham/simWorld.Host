using System;
using System.Collections.Generic;
using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The chronicle's family marks (UI round 2, batch 3): a small tinted glyph beside each line saying what kind of
    /// history it is (fighting, dealings with other peoples, births and weddings, deaths, food, progress, edicts, the
    /// season and the sky), so a long chronicle can be scanned for one kind of thing the way a family history or a
    /// campaign log is read. A family mark sits beside the whole line: unlike a mark for the exact category
    /// (<see cref="UiArt.Chronicle"/>), it cannot stand in for the category's word, since one family covers both
    /// "Wedding" and "Divorce".
    /// </summary>
    public static class ChronicleMarks
    {
        public const string Conflict = "Conflict";
        public const string Diplomacy = "Diplomacy";
        public const string Life = "Life";
        public const string Death = "Death";
        public const string Food = "Food";
        public const string Progress = "Progress";
        public const string Edict = "Edict";
        public const string Nature = "Nature";

        /// <summary>The icon folder the marks are drawn from (tools/art2d/glyphs.py).</summary>
        public const string Folder = "ChronicleMarks";

        /// <summary>Every family, in a stable order.</summary>
        public static readonly string[] Families = { Conflict, Diplomacy, Life, Death, Food, Progress, Edict, Nature };

        // The categories the core writes in its own words (the words before a line's first colon), by family.
        private static readonly Dictionary<string, string> ByCategory = Build(
            (Conflict, new[]
            {
                "Raid", "Raid ended", "Raiders settled", "War party sighted", "War party turned back", "War party lost", "Strike lost", // not player text: the core's category
                "War declared", "War out of reach", "Call to arms", "Send fighters", "Lay down arms", "Home from the war", // not player text: the core's category
                "Strike", "Strike called off", "Strike beaten off", "Feud", "Rivals", "Bad blood", "Maddened beasts", // not player text: the core's category
                "Captive died", // not player text: the core's category
            }),
            (Diplomacy, new[]
            {
                "Alliance", "Alliance broken", "Treaty", "Treaty signed", "Peace", "Tribute paid", "Tribute refused", // not player text: the core's category
                "Tribute lapsed", "Ransom paid", "Ransomed home", "Ransom not raised", "Paid our share", "Caravan", // not player text: the core's category
                "Refugees", "Wanderer", "Migration", "News from beyond", "Word reaches you late", "Quest offered", // not player text: the core's category
                "Quest reward", "Reward", "Rival civilizations", "Sold away", "Search party", // not player text: the core's category
            }),
            (Life, new[]
            {
                "Birth", "Wedding", "Romance", "Divorce", "Stillborn", "Longevity", "Accession", "Succession",
            }),
            (Death, new[] { "Death", "Deaths" }),
            (Food, new[]
            {
                "Hunger", "Starving", "Short harvest", "Harvest home", "Food short", "Dearth", "Stores nearly empty", // not player text: the core's category
                "The stores hold again", "The stores will hold", "Living hand to mouth", "Hand to mouth", "Stored", // not player text: the core's category
            }),
            (Progress, new[]
            {
                "Era reached", "Milestone", "Research finished", "Research done", "Path chosen", "Path confirmed", // not player text: the core's category
                "Founding", "Renown", "Comeback", "Recovery", "Pit dwellings", "Houses to learn", // not player text: the core's category
            }),
            (Edict, new[] { "Edict issued", "Edict rescinded", "Edict ran its course", "New edicts" }), // not player text: the core's category
            (Nature, new[]
            {
                "Winter", "Spring", "The rains", "The rains pass", "The polar night", "The sun returns", // not player text: the core's category
                "The hard months", "Eclipse", "The tracks dry", "Outbreak", "Spreading", "Lull", // not player text: the core's category
            }));

        // An incident's line carries its defName as its category; these words in it say the family.
        private static readonly (string Word, string Family)[] IncidentWords =
        {
            ("Raid", Conflict), ("Siege", Conflict), ("ManhunterPack", Conflict), ("Ambush", Conflict), ("Infestation", Conflict),
            ("Trader", Diplomacy), ("Caravan", Diplomacy), ("Visitor", Diplomacy), ("Wanderer", Diplomacy), ("Refugee", Diplomacy),
            ("Quest", Diplomacy),
            ("Eclipse", Nature), ("Flare", Nature), ("Aurora", Nature), ("ColdSnap", Nature), ("HeatWave", Nature),
            ("Fallout", Nature), ("Blight", Nature), ("Disease", Nature), ("Plague", Nature), ("Drought", Nature),
            ("Flood", Nature), ("Storm", Nature), ("Quake", Nature), ("Weather", Nature),
            ("Harvest", Food), ("Famine", Food),
            ("Birth", Life), ("Wedding", Life),
        };

        /// <summary>The family of a chronicle line by its category (<see cref="ChronicleEntryText.Category"/>), or
        /// null when it fits none: a line with no family shows no mark rather than a wrong one.</summary>
        public static string FamilyOf(string category)
        {
            if (string.IsNullOrEmpty(category)) return null;
            if (ByCategory.TryGetValue(category, out string family)) return family;
            // An incident's defName, as one word ("RaidEnemy", "ManhunterPack").
            if (category.IndexOf(' ') >= 0) return null;
            foreach ((string word, string f) in IncidentWords)
                if (category.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return f;
            return null;
        }

        /// <summary>The ink a family's mark is drawn in on the parchment page.</summary>
        public static Color InkOf(string family)
        {
            switch (family)
            {
                case Conflict: return UiStyle.RefusalInk;
                case Life: return UiStyle.GoodInk;
                case Death: return UiStyle.Ink;
                case Food: return UiStyle.Thatch;
                case Diplomacy:
                case Progress: return UiStyle.Copper;
                default: return UiStyle.MutedInk;
            }
        }

        /// <summary>The mark for <paramref name="family"/>, or null when there is no art for it.</summary>
        public static Sprite Mark(string family) => string.IsNullOrEmpty(family) ? null : UiArt.Icon(Folder, family);

        private static Dictionary<string, string> Build(params (string Family, string[] Categories)[] groups)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string family, string[] categories) in groups)
                foreach (string c in categories) map[c] = family;
            return map;
        }
    }
}
