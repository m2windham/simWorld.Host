using SimWorld.Map.View;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The settlement's standing levers (<see cref="MapViewSnapshot.CaptureLevers()"/>) as the panels read them:
    /// one capture shared by the bills, build and orders panels, taken again only when a panel asks after a
    /// command (<see cref="Invalidate"/>), when the settlement in focus or the view session changes, or when the game has moved on by
    /// <see cref="StaleAfterTicks"/>. The capture walks every bench, zone and area, so it is kept off the
    /// per-frame path the snapshot uses.
    /// </summary>
    public static class LeverReads
    {
        /// <summary>How many game ticks a capture stays good for (a few seconds at normal speed), so a bill the
        /// settlement queues itself still shows up without the player touching anything.</summary>
        public const int StaleAfterTicks = 250;

        private static SettlementLevers _levers;
        private static int _tile = int.MinValue;
        private static long _session = long.MinValue;
        private static DesignationsView _marks;
        private static int _marksTick;

        /// <summary>How many game ticks a designations read stays good for: short, as marks are placed and
        /// claimed by pawns as they work.</summary>
        public const int MarksStaleAfterTicks = 30;

        /// <summary>The levers of the settlement <paramref name="snapshot"/> shows, captured afresh when stale.</summary>
        public static SettlementLevers For(MapViewSnapshot snapshot)
        {
            int tile = snapshot.HasMap ? snapshot.Tile : -1;
            if (_levers == null || tile != _tile || snapshot.SessionId != _session
                || System.Math.Abs(snapshot.TicksGame - _levers.TicksGame) >= StaleAfterTicks)
            {
                _levers = MapViewSnapshot.CaptureLevers();
                _tile = tile;
                _session = snapshot.SessionId;
            }
            return _levers;
        }

        /// <summary>The designations on the settlement <paramref name="snapshot"/> shows
        /// (<see cref="MapViewSnapshot.DesignationsOf()"/>), read afresh when stale.</summary>
        public static DesignationsView Marks(MapViewSnapshot snapshot)
        {
            if (_marks == null || _marks.SessionId != snapshot.SessionId
                || System.Math.Abs(snapshot.TicksGame - _marksTick) >= MarksStaleAfterTicks)
            {
                _marks = MapViewSnapshot.DesignationsOf();
                _marksTick = snapshot.TicksGame;
            }
            return _marks;
        }

        /// <summary>Drops the captures, so the next read sees what a command just changed.</summary>
        public static void Invalidate()
        {
            _levers = null;
            _marks = null;
        }
    }
}
