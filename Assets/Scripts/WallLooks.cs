using System;
using System.Collections.Generic;

namespace SimWorldHost
{
    /// <summary>
    /// Which model a wall or a door wears. Unlike a bed (<see cref="EraLooks"/>), a wall is not replaced when the
    /// town enters a new age: a wattle hut still stands in wattle in an Industrial town, and only what is built
    /// now goes up in the new way. So a wall or door that belongs to a house wears the look of the age its house
    /// was built for (<c>DwellingView.EraDefName</c>), and only a wall standing on its own wears the town's age.
    ///
    /// <para/>The looks are the families <c>Wall_&lt;EraDefName&gt;</c> and <c>Door_&lt;EraDefName&gt;</c>, walked
    /// along the ladder as <see cref="EraLooks.LookFor"/> walks it. Stuff still decides first: a wall of stone
    /// blocks wears the stone wall's own model (<c>MapRenderer.StuffModelFor</c>), and outside a house a wall or
    /// door of metal keeps its own model and the metal's colour, since a steel wall is a steel wall in any age.
    /// Inside a house the house's look stands for its material, as the plan chose it.
    /// </summary>
    public static class WallLooks
    {
        /// <summary>A house's plot as this needs it: the cells it covers, walls on its edge, and its age.</summary>
        public readonly struct HousePlot
        {
            public readonly int MinX, MinZ, Width, Depth, BuiltTick;
            public readonly string Era;

            public HousePlot(int minX, int minZ, int width, int depth, string era, int builtTick)
            {
                MinX = minX; MinZ = minZ; Width = width; Depth = depth; Era = era; BuiltTick = builtTick;
            }

            public bool Contains(int x, int z) => x >= MinX && x < MinX + Width && z >= MinZ && z < MinZ + Depth;
        }

        /// <summary>The defNames that wear a wall look.</summary>
        public static bool Handles(string defName) => defName == "Wall" || defName == "Door";

        /// <summary>
        /// The age a wall or door at (<paramref name="x"/>, <paramref name="z"/>) was built in: the age of the
        /// house whose plot holds it, or null outside every house (the caller then uses the town's age). Where
        /// a house is being rebuilt on its old plot both plots hold the cell, and the older house wins: the
        /// walls standing are its walls until the new ones go up, and the new ones are new things.
        /// </summary>
        public static string HouseEraAt(IReadOnlyList<HousePlot> plots, int x, int z, out bool inHouse)
        {
            inHouse = false;
            string era = null;
            int built = int.MaxValue;
            if (plots == null) return null;
            for (int i = 0; i < plots.Count; i++)
            {
                HousePlot p = plots[i];
                if (!p.Contains(x, z)) continue;
                if (inHouse && p.BuiltTick >= built) continue;
                inHouse = true;
                built = p.BuiltTick;
                era = p.Era;
            }
            return era;
        }

        /// <summary>
        /// Whether a wall or door of <paramref name="stuffDefName"/> wears an age's look. In a house, always.
        /// On its own, when it is of wood or of stone blocks (or of no stuff): what a builder of that age would
        /// have made of them. A wall of stone blocks never gets here; it wears the stone wall's model first.
        /// </summary>
        public static bool WearsLook(string stuffDefName, bool inHouse)
        {
            if (inHouse || string.IsNullOrEmpty(stuffDefName)) return true;
            return stuffDefName == "WoodLog" || stuffDefName.StartsWith("Blocks", StringComparison.Ordinal);
        }

        /// <summary>
        /// The family to draw a wall or door as, or <paramref name="defName"/> itself for its own model. Pure, for
        /// the tests: <paramref name="hasArt"/> answers whether a family has art.
        /// </summary>
        public static string LookFor(string defName, string stuffDefName, string houseEra, bool inHouse, string townEra,
            Func<string, bool> hasArt)
        {
            if (!Handles(defName) || !WearsLook(stuffDefName, inHouse)) return defName;
            string era = inHouse && !string.IsNullOrEmpty(houseEra) ? houseEra : townEra;
            return EraLooks.LookFor(defName, era, hasArt) ?? defName;
        }

        private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();

        /// <summary><see cref="LookFor"/> against the model registry, remembered per defName and age, so a chunk of
        /// walls pays one dictionary read per wall.</summary>
        public static string FamilyFor(string defName, string stuffDefName, string houseEra, bool inHouse, string townEra)
        {
            if (!Handles(defName) || !WearsLook(stuffDefName, inHouse)) return defName;
            string era = inHouse && !string.IsNullOrEmpty(houseEra) ? houseEra : townEra;
            if (string.IsNullOrEmpty(era)) return defName;
            string key = defName == "Wall" ? era : "Door|" + era;
            if (Cache.TryGetValue(key, out string family)) return family;
            family = EraLooks.LookFor(defName, era, VisualRegistry.Has) ?? defName;
            Cache[key] = family;
            return family;
        }

        /// <summary>Forgets every remembered answer, for when the model registry is reloaded.</summary>
        public static void ClearCache() => Cache.Clear();
    }
}
