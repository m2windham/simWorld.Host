namespace SimWorldHost.UI
{
    /// <summary>
    /// One switch for the map's player marks: zone hatching, designations, the drag rectangle and event
    /// markers. The title screen turns it on so its backdrop is the settlement itself, not the player's
    /// plans over it, and off again when it closes. The overlays keep polling while hidden, so they are
    /// current the frame they come back.
    /// </summary>
    public static class MapOverlays
    {
        public static bool Hidden { get; set; }
    }
}
