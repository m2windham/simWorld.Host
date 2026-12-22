using System;

namespace SimWorldHost
{
    /// <summary>
    /// Which look wild undergrowth draws, from the ground it grows on. The core's <c>WildPlant</c> is undergrowth
    /// and scrub on every fertile cell, so it is the commonest thing on a map, and real undergrowth is set by its
    /// ground first: dry sand carries sparse grey scrub, bunchgrass and pads; stony gravel a low heath; ordinary
    /// soil the bramble, grass and saplings of a field edge; rich soil ferns and broad-leaved herbs; wet ground
    /// reeds, cattails and sedge. Each kind of ground but ordinary soil has its own family,
    /// <c>WildPlant_&lt;Kind&gt;</c> (simWorld.Model recipes/undergrowth.py); ordinary soil, and a ground with no
    /// family of its own, keeps <c>WildPlant</c>. Watered sand (irrigated) grows as soil does.
    ///
    /// <para/>By terrain defName, as <see cref="MapRenderer.TerrainClass"/> reads it, and pure, so the table is
    /// tested without a scene. The climate would sharpen this further (a tropical floor against a boreal one), but
    /// the map view carries no biome; that would be a request to the core.
    /// </summary>
    public static class GroundLooks
    {
        /// <summary>The wild undergrowth's defName.</summary>
        public const string DefName = "WildPlant";

        /// <summary>The kinds of ground with a family of their own, as the family suffixes are written.</summary>
        public static readonly string[] Kinds = { "Rich", "Sand", "Gravel", "Marsh" };

        /// <summary>Whether things of <paramref name="defName"/> take their look from the ground.</summary>
        public static bool Handles(string defName) => defName == DefName;

        /// <summary>The kind of ground a terrain is, as a family suffix, or null for ordinary soil and anything
        /// else that keeps the thing's own look.</summary>
        public static string KindFor(string terrainDefName)
        {
            switch (terrainDefName)
            {
                case "SoilRich": return "Rich";
                case "Sand": return "Sand";
                case "Gravel": return "Gravel";
                case "Marsh":
                case "MarshyTerrain":
                case "Mud":
                    return "Marsh";
                default:
                    return null;
            }
        }

        /// <summary>
        /// The family <paramref name="defName"/> draws on ground of <paramref name="kind"/>: its ground look where
        /// that art exists (<paramref name="hasArt"/>, the registry's <c>Has</c> in the game), otherwise its own.
        /// </summary>
        public static string FamilyFor(string defName, string kind, Func<string, bool> hasArt)
        {
            if (string.IsNullOrEmpty(kind) || hasArt == null || !Handles(defName)) return defName;
            string family = defName + "_" + kind;
            return hasArt(family) ? family : defName;
        }
    }
}
