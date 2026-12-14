using System;
using System.Collections.Generic;

namespace SimWorldHost
{
    /// <summary>
    /// Which model a long-lived thing wears for the age the town is in. A bed, a grave or a research bench
    /// stands from the Stone Age to the far future, and one model cannot be right at both ends: a sprung
    /// bed with a pillow in a pit-house village reads as wrong as a straw pallet in a suburb.
    ///
    /// <para/>An era look is a model family named <c>&lt;defName&gt;_&lt;EraDefName&gt;</c> under
    /// <c>Resources/Models</c>, for instance <c>Bed_SticksAndStones_a..d</c>. A look serves its own era and
    /// every later one up to the next look, so a ladder names only the eras where the thing really changed.
    /// Before a thing's first look, and where <see cref="BaseEra"/> says the base model takes over again,
    /// the thing keeps its own model. Adding a look is adding files; nothing here lists them.
    ///
    /// <para/>The era is the civilization's (<c>EraOutlook.CurrentEraDefName</c> from the god view), not the
    /// house's: people replace their beds long before they rebuild their houses.
    /// </summary>
    public static class EraLooks
    {
        /// <summary>
        /// The core's eight eras in order (<c>EraDefs</c>, <c>order</c> 0..7). The snapshot hands the host an
        /// era's defName, not the ladder, so the order is copied here; <c>EraLooksTests</c> holds it to the
        /// era icons the status bar already shows.
        /// </summary>
        public static readonly string[] Ladder =
        {
            "SticksAndStones", "Agrarian", "Bronze", "Classical", "Medieval", "Industrial", "Information", "Exotic",
        };

        /// <summary>
        /// Where a thing's own model belongs on the ladder, for things whose own model sits between two looks:
        /// the shipped plank bed is a Classical bed, the shipped iron range an Industrial stove, and the shipped
        /// lectern, trestle table, forge, loom, log storage hut and the butcher's and stonecutter's benches are
        /// Medieval, and the shipped electric heater, air conditioner, battery and buried charges are today's
        /// (Information), with an Industrial look before them and an Exotic one after. Walking back from the town's era, reaching this era means the own model is the newest look.
        /// A thing not listed keeps its own model only before its first look.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> BaseEra = new Dictionary<string, string>
        {
            { "Bed", "Classical" },
            { "ResearchBench", "Medieval" },
            { "DiningTable", "Medieval" },
            { "TableButcher", "Medieval" },
            { "TableTailor", "Medieval" },
            { "TableStonecutter", "Medieval" },
            { "Smithy", "Medieval" },
            { "FueledStove", "Industrial" },
            { "StorageHut", "Medieval" },
            { "Heater", "Information" },
            { "Cooler", "Information" },
            { "Battery", "Information" },
            { "TrapIED", "Information" },
            { "TrapIEDIncendiary", "Information" },
        };

        /// <summary>
        /// The model family to draw <paramref name="defName"/> as in <paramref name="eraDefName"/>, or null for
        /// the thing's own model. <paramref name="hasArt"/> answers whether a family has art (the registry's
        /// <c>Has</c> in the game); passed in so this stays a pure function a test can drive.
        /// </summary>
        public static string LookFor(string defName, string eraDefName, Func<string, bool> hasArt)
        {
            if (string.IsNullOrEmpty(defName) || string.IsNullOrEmpty(eraDefName) || hasArt == null) return null;
            int era = Array.IndexOf(Ladder, eraDefName);
            if (era < 0) return null;
            BaseEra.TryGetValue(defName, out string baseEra);
            for (int i = era; i >= 0; i--)
            {
                if (Ladder[i] == baseEra) return null;
                string look = defName + "_" + Ladder[i];
                if (hasArt(look)) return look;
            }
            return null;
        }

        private static string _cachedEra;
        private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();

        /// <summary>
        /// <see cref="LookFor"/> against the model registry, remembered per defName for the current era, so a
        /// chunk rebuild pays one dictionary read per thing rather than a string per era. Returns
        /// <paramref name="defName"/> itself when the thing keeps its own model.
        /// </summary>
        public static string FamilyFor(string defName, string eraDefName)
        {
            if (string.IsNullOrEmpty(defName)) return defName;
            // A wall or door wears the age it was built in, not the town's: WallLooks decides those.
            if (WallLooks.Handles(defName)) return defName;
            if (!string.Equals(eraDefName, _cachedEra, StringComparison.Ordinal))
            {
                Cache.Clear();
                _cachedEra = eraDefName;
            }
            if (Cache.TryGetValue(defName, out string family)) return family;
            family = LookFor(defName, eraDefName, VisualRegistry.Has) ?? defName;
            Cache[defName] = family;
            return family;
        }

        /// <summary>Forgets every remembered answer, for when the model registry is reloaded.</summary>
        public static void ClearCache()
        {
            Cache.Clear();
            _cachedEra = null;
        }
    }
}
