using System;

namespace SimWorldHost
{
    /// <summary>
    /// Which piece of fence a cell draws, and how it is turned, from which of its four neighbouring cells
    /// hold fence too. A real fence is one line, posts and rails running on from length to length, turning at
    /// a corner and stopping at a gate post; drawn one model per cell regardless of its neighbours it reads as
    /// a row of separate hurdles.
    ///
    /// <para/>So a fence family's four variants are not four looks of one piece but the four pieces a run is
    /// made of (simWorld.Model recipes/fences.py), each authored on its cell with its half-lengths reaching the
    /// cell's edge, unturned:
    /// <list type="bullet">
    /// <item><c>_a</c> <see cref="End"/>: one half-length reaching east (+x), a gate post or the end of a run.</item>
    /// <item><c>_b</c> <see cref="Straight"/>: a length running west to east; also a fence standing alone.</item>
    /// <item><c>_c</c> <see cref="Corner"/>: half-lengths reaching east and north (+z).</item>
    /// <item><c>_d</c> <see cref="Tee"/>: half-lengths reaching east, west and north; also where four meet.</item>
    /// </list>
    /// The same holds for anything else that runs as a line (<see cref="Links"/>): an irrigation channel is one cut
    /// between two banks and a power conduit one cable, so their families are pieces too. Those two also cross in a
    /// grid, so their families carry a fifth variant, <c>_e</c> <see cref="Cross"/>, reaching all four sides; a
    /// family with only four draws the tee where four meet, as a fence does. A channel also joins open water beside
    /// it (<see cref="JoinsWater"/>), so its mouth opens onto the river instead of being banked shut.
    /// <para/>A quarter turn is the renderer's own (<c>Quaternion.Euler(0, 90 * turns, 0)</c>), which carries east to
    /// south, south to west, west to north and north to east; the side bits below are in that order, so a turn
    /// is a rotation of the bits. Diagonal neighbours do not change the piece.
    ///
    /// <para/>Which look the pieces come from follows what the fence is built of first and the age second, as
    /// a stone wall built in the Middle Ages is still stone: <c>Fence</c> is wood, <c>Fence_Stony</c> stone and
    /// <c>Fence_Metallic</c> metal (the core's stuff categories), each with its own age looks
    /// (<c>Fence_Stony_Medieval</c>) found by <see cref="EraLooks"/>; see <see cref="MaterialFamily"/>. Pure,
    /// with no Unity type, so the whole table is tested without a scene.
    /// </summary>
    public static class FenceLinks
    {
        /// <summary>The fence's defName; its era looks (<c>Fence_Medieval</c>) are found by <see cref="EraLooks"/>.</summary>
        public const string DefName = "Fence";

        public const int East = 1, South = 2, West = 4, North = 8;

        public const int End = 0, Straight = 1, Corner = 2, Tee = 3, Cross = 4;

        /// <summary>The irrigation channel's defName (core <c>Buildings_Irrigation.xml</c>).</summary>
        public const string ChannelDefName = "IrrigationChannel";

        /// <summary>The power conduit's defName.</summary>
        public const string ConduitDefName = "PowerConduit";

        private static readonly int[] PieceSides = { East, East | West, East | North, East | West | North, East | South | West | North };

        /// <summary>Whether things of <paramref name="defName"/> join their neighbours rather than stand alone.</summary>
        public static bool Links(string defName) => defName == DefName || defName == ChannelDefName || defName == ConduitDefName;

        /// <summary>Whether things of <paramref name="defName"/> also join open water on a neighbouring cell, as a
        /// channel's mouth opens onto the river or the lake it is dug from.</summary>
        public static bool JoinsWater(string defName) => defName == ChannelDefName;

        /// <summary>
        /// The core stuff category a stuff belongs to, as the material looks are named: <c>Stony</c> for cut
        /// stone blocks, <c>Metallic</c> for the metals, null for wood and anything else, which wears the
        /// fence's own (wood) family. The view hands the host a stuff's defName, not its category, so the
        /// core's <c>stuffProps</c> categories are copied here, as <c>MapRenderer.StuffSwatchFor</c> copies its
        /// colours.
        /// </summary>
        public static string MaterialFor(string stuffDefName)
        {
            if (string.IsNullOrEmpty(stuffDefName)) return null;
            if (stuffDefName.StartsWith("Blocks", StringComparison.Ordinal)) return "Stony";
            switch (stuffDefName)
            {
                case "Bronze":
                case "Copper":
                case "Iron":
                case "Steel":
                    return "Metallic";
                default:
                    return null;
            }
        }

        /// <summary>
        /// The family a <paramref name="defName"/> fence built of <paramref name="stuffDefName"/> draws before its
        /// age is applied: <c>Fence_Stony</c> or <c>Fence_Metallic</c> where that material's art exists
        /// (<paramref name="hasArt"/>, the registry's <c>Has</c> in the game), otherwise the fence's own.
        /// </summary>
        public static string MaterialFamily(string defName, string stuffDefName, Func<string, bool> hasArt)
        {
            string material = MaterialFor(stuffDefName);
            if (material == null || hasArt == null) return defName;
            string family = defName + "_" + material;
            return hasArt(family) ? family : defName;
        }

        /// <summary>The sides <paramref name="sides"/> become after one quarter turn.</summary>
        public static int Turn(int sides) => ((sides << 1) | (sides >> 3)) & 15;

        /// <summary>The sides a piece reaches once turned <paramref name="quarterTurns"/> times.</summary>
        public static int SidesOf(int piece, int quarterTurns)
        {
            int sides = PieceSides[piece];
            for (int i = 0; i < (quarterTurns & 3); i++) sides = Turn(sides);
            return sides;
        }

        /// <summary>
        /// The piece (<see cref="End"/> to <see cref="Tee"/>, which is also its variant index) and quarter turns
        /// that reach exactly the neighbouring sides in <paramref name="neighbours"/>. A fence with no
        /// neighbour draws a straight length, unturned, and one with all four a tee: no piece reaches all four,
        /// and a fold, a ring with a gate gap, never has a crossing.
        /// </summary>
        public static void PieceFor(int neighbours, out int piece, out int quarterTurns) =>
            PieceFor(neighbours, false, out piece, out quarterTurns);

        /// <summary>
        /// As <see cref="PieceFor(int, out int, out int)"/>, but where all four neighbours hold the line and the
        /// family has a crossing piece (<paramref name="hasCross"/>, a fifth variant), that piece, unturned.
        /// </summary>
        public static void PieceFor(int neighbours, bool hasCross, out int piece, out int quarterTurns)
        {
            if ((neighbours & 15) == 15 && hasCross)
            {
                piece = Cross;
                quarterTurns = 0;
                return;
            }
            neighbours &= 15;
            piece = neighbours == 0 ? Straight : Tee;
            quarterTurns = 0;
            if (neighbours == 0 || neighbours == 15) return;

            for (int p = End; p <= Tee; p++)
            {
                for (int q = 0; q < 4; q++)
                {
                    if (SidesOf(p, q) != neighbours) continue;
                    piece = p;
                    quarterTurns = q;
                    return;
                }
            }
        }
    }
}
