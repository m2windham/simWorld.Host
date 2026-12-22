using System;

namespace SimWorldHost
{
    /// <summary>
    /// Which look a sown crop draws while it is young. The renderer grows a plant by scaling its one model, so a
    /// field sown yesterday showed the ripe crop in miniature: potato plants already in flower, rice already golden
    /// in the ear, cotton already open. A real field is bare hills with green shoots for weeks, then leafy and green,
    /// and only shows its harvest at the end. So a crop may carry two more families (simWorld.Model
    /// recipes/crop_stages.py): <c>&lt;Crop&gt;_Sprout</c> while it is under a quarter grown and
    /// <c>&lt;Crop&gt;_Growing</c> while under three fifths, by <see cref="MapRenderer.GrowthStage"/>, the same
    /// stages whose change already brings a chunk's redraw (MapRenderer.InPlaceSignature). A plant with no such art,
    /// a tree or wild undergrowth, keeps its own model at every stage. Pure, so it is tested without a scene.
    /// </summary>
    public static class CropStages
    {
        public const string SproutSuffix = "_Sprout";
        public const string GrowingSuffix = "_Growing";

        /// <summary>The suffix for a growth stage (0 sprout, 1 growing), or null for a grown plant.</summary>
        public static string SuffixFor(int growthStage)
        {
            switch (growthStage)
            {
                case 0: return SproutSuffix;
                case 1: return GrowingSuffix;
                default: return null;
            }
        }

        /// <summary>
        /// The family a plant drawn as <paramref name="family"/> takes at <paramref name="growthStage"/>: its young
        /// look where that art exists (<paramref name="hasArt"/>, the registry's <c>Has</c> in the game), otherwise
        /// <paramref name="family"/> itself.
        /// </summary>
        public static string FamilyFor(string family, int growthStage, Func<string, bool> hasArt)
        {
            string suffix = SuffixFor(growthStage);
            if (suffix == null || string.IsNullOrEmpty(family) || hasArt == null) return family;
            string young = family + suffix;
            return hasArt(young) ? young : family;
        }
    }
}
