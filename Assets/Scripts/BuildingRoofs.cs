using SimWorld.Map.View;

namespace SimWorldHost
{
    /// <summary>
    /// The roof a public building or a dense home is drawn with, by its age and what it is for, as one of the house
    /// roof styles (<see cref="RoofBlocks.Styles"/>), so it costs no new material.
    ///
    /// <para/><b>Real life is the blueprint.</b> Thatch over the humble buildings of the first farming villages and the
    /// Bronze Age: a shrine, a smith's or a craftsman's shop, a scribes' school, a chief's hall (a great thatched
    /// longhouse). The Bronze Age temple is the exception: the first stone temples were roofed in fired clay tile, with
    /// the finials the kit sets at the ridge's ends. Clay tile on every Classical public building, as on Roman ones.
    /// Steep slate on the medieval stone buildings: church, guildhall, hospital, counting house. Slate on the
    /// Victorian town hall, bank, school, hospital and works. Flat roofs from the Information age on. A dense home takes
    /// its age's house roof, except the apartment block, which is flat as modern blocks are.
    /// </summary>
    public static class BuildingRoofs
    {
        private static int Era(string eraDefName) => System.Array.IndexOf(EraLooks.Ladder, eraDefName);

        private static readonly int Bronze = Era("Bronze");
        private static readonly int Classical = Era("Classical");
        private static readonly int Medieval = Era("Medieval");
        private static readonly int Industrial = Era("Industrial");
        private static readonly int Information = Era("Information");

        /// <summary>The style index of a public building of <paramref name="family"/> and the era of its form; 0 (the
        /// roof def's own look, under thatch) for the humble buildings of the first ages and an era the host does not
        /// know.</summary>
        public static int ForPublic(string family, string eraDefName)
        {
            int era = Era(eraDefName);
            if (era >= Information) return RoofBlocks.StyleFor("House_Exotic");           // flat
            if (era >= Industrial) return RoofBlocks.StyleFor("House_Industrial");        // slate
            if (era >= Medieval) return RoofBlocks.StyleFor("House_Medieval");            // steep slate
            if (era >= Classical) return RoofBlocks.StyleFor("House_Classical");          // clay tile
            if (era == Bronze && family == "Faith") return RoofBlocks.StyleFor("House_Classical"); // the temple, in tile
            return 0;                                                                     // thatch
        }

        /// <summary>The style index of a home of <paramref name="dwellingDefName"/>: the house's own style where
        /// <see cref="RoofBlocks.StyleFor"/> names it, else (a dense home) its age's house style; flat for an
        /// Information-age block.</summary>
        public static int ForDwelling(string dwellingDefName, string eraDefName)
        {
            int own = RoofBlocks.StyleFor(dwellingDefName);
            if (own > 0 || IsPlainHouse(dwellingDefName)) return own;
            int era = Era(eraDefName);
            if (era >= Information) return RoofBlocks.StyleFor("House_Exotic");
            if (era >= Industrial) return RoofBlocks.StyleFor("House_Industrial");
            if (era >= Medieval) return RoofBlocks.StyleFor("House_Medieval");
            if (era >= Classical) return RoofBlocks.StyleFor("House_Classical");
            if (era >= Bronze) return RoofBlocks.StyleFor("House_Chalco");
            return 0;
        }

        /// <summary>A house of the ladder that keeps the roof def's own look on purpose (the pit house and the
        /// longhouse, whose roofs are earth, and the early huts): never given an era style.</summary>
        private static bool IsPlainHouse(string dwellingDefName) =>
            dwellingDefName != null && dwellingDefName.StartsWith("House_", System.StringComparison.Ordinal);

        /// <summary>A public building as the roof mesh reads it: its footprint, its front, its roof style and its floors,
        /// marked public so the house kit lays no chimney or windows of a house on it. False for anything that is not a
        /// public building with a footprint.</summary>
        public static bool TryPlot(BuildingView b, out RoofBlocks.Plot plot)
        {
            plot = default;
            if (b == null || b.Role != BuildingRole.Public || b.BoundsSize.x < 1 || b.BoundsSize.z < 1) return false;
            plot = new RoofBlocks.Plot(b.BoundsMin.x, b.BoundsMin.z, b.BoundsSize.x, b.BoundsSize.z, frontNorth: b.Facing == "South",
                style: ForPublic(b.Family, b.EraDefName), storeys: Storeys.Clamp(b.Storeys), isPublic: true);
            return true;
        }

        /// <summary>A public building's plot from the kit's own site (<see cref="BuildingKit.Site"/>), the same answer
        /// <see cref="TryPlot"/> gives for the view it was read from.</summary>
        public static RoofBlocks.Plot PlotOf(BuildingKit.Site s) =>
            new RoofBlocks.Plot(s.MinX, s.MinZ, s.SizeX, s.SizeZ, frontNorth: s.Facing == BuildingKit.Facing.South,
                style: ForPublic(s.Family, s.EraDefName), storeys: Storeys.Clamp(s.Storeys), isPublic: true);
    }
}
