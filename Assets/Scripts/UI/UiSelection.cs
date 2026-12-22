using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The one cell the player has picked, for any lane that wants to show it (the renderer draws a tile
    /// over world x..x+1, z..z+1). Holds (cell x, 0, cell z), the core's <c>IntVec3</c> x and z with y always
    /// 0; null means nothing is selected. Written only by <see cref="UiShell"/>: set from a click on the map,
    /// cleared by a click off it, by Escape, or when the map under the UI becomes another one.
    ///
    /// <para/>This is a host-side choice of what to look at, not simulation state, so it is not a second
    /// notion of anything the simulation owns.
    /// </summary>
    public static class UiSelection
    {
        public static Vector3Int? SelectedCell { get; set; }

        /// <summary>
        /// What the player is about to place, for the renderer lane's ghost: the cell under the mouse in the
        /// same (x, 0, z) form, the facing as <c>Rot4.AsInt</c> (0 North, 1 East, 2 South, 3 West) and the
        /// defName exactly as it will be handed to <c>MapCommands.PlaceBlueprint</c>. Null outside placement
        /// mode. Written only by <see cref="BuildPanel"/>. The footprint for a facing is the core's
        /// (<c>GenAdj.OccupiedRect</c>), not drawn here; until a seam carries it the ghost can draw one cell.
        /// </summary>
        public static (Vector3Int cell, int rot, string defName)? Pending { get; set; }

        /// <summary>The unrotated footprint (x by z cells) of what <see cref="Pending"/> places, so the ghost stands where
        /// the core will build it (<see cref="MapRenderer.GhostFootprint"/>); 1x1 when unknown.</summary>
        public static Vector2Int PendingSize { get; set; } = new Vector2Int(1, 1);

        /// <summary>
        /// Whether <see cref="Pending"/> would be accepted where it stands, as the core answers before the click
        /// (<c>MapCommands.CheckPlacement</c>): true green, false red, null not known yet. The ghost is tinted from it, so
        /// the player sees whether a building fits before they click, as in every building game they know. Written only by
        /// <see cref="BuildPanel"/>.
        /// </summary>
        public static bool? PendingFits { get; set; }

        /// <summary>The core's reason when <see cref="PendingFits"/> is false, in its own words; null otherwise.</summary>
        public static string PendingWhyNot { get; set; }

        /// <summary>
        /// Whether <see cref="Pending"/> would be accepted where it stands, as the core answers before the click
        /// (<c>MapCommands.CheckPlacement</c>): true green, false red, null not known yet. The ghost is tinted from it, so
        /// the player sees whether a building fits before they click, as in every building game they know. Written only by
        /// <see cref="BuildPanel"/>.
        /// </summary>
        public static bool? PendingFits { get; set; }

        /// <summary>The core's reason when <see cref="PendingFits"/> is false, in its own words; null otherwise.</summary>
        public static string PendingWhyNot { get; set; }

        /// <summary>
        /// The rectangle a zone, area or mark is being drawn over, for <see cref="RectPreview"/>: both corners
        /// in the same (x, 0, z) form, inclusive and in either order, and whether the mode takes cells away
        /// (unmark, remove an area, cancel marks). Null when no rectangle is under way. Written only by
        /// <see cref="BuildPanel"/>; host-side, like <see cref="Pending"/>, never simulation state.
        /// </summary>
        public static (Vector3Int a, Vector3Int b, bool removing)? PendingRect { get; set; }
    }
}
