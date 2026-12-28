namespace SimWorldHost.UI
{
    /// <summary>
    /// Words for a place an alert points at when nobody is standing there yet (<c>AlertView.Cells</c>): the middle of
    /// the edge a sighted war party will come in by. A town's watch said "from the west", and the defenders looked
    /// west; the button under the alert does the same. Pure, so it runs without the editor.
    /// </summary>
    public static class AlertPlaces
    {
        /// <summary>The map edge a cell lies on: "west" (x = 0), "east", "south" (z = 0) or "north", or null for a
        /// cell inside the map or a map of no size. The core's sides (<c>RaidForewarning.SideName</c>), read off the
        /// cell itself.</summary>
        public static string EdgeName(int x, int z, int sizeX, int sizeZ)
        {
            if (sizeX <= 0 || sizeZ <= 0) return null;
            if (x <= 0) return "west";
            if (x >= sizeX - 1) return "east";
            if (z <= 0) return "south";
            if (z >= sizeZ - 1) return "north";
            return null;
        }

        /// <summary>The button's words: "Look west", or "Look there" when the edge is not known.</summary>
        public static string LookLabel(string edge) => Strings.Get(string.IsNullOrEmpty(edge) ? "alert.lookThere" : "alert.look." + edge);

        /// <summary>The button's tip.</summary>
        public static string LookTip(string edge) =>
            string.IsNullOrEmpty(edge)
                ? Strings.Get("alert.lookThereTip")
                : Strings.Get("alert.lookTip." + edge);
    }
}
