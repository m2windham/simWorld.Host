using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The rectangle a zone, area or mark is laid over, as the player draws it with the mouse. Plain C#, no
    /// scene and no simulation, so every way of drawing one can be tested on its own.
    ///
    /// <para/>Two ways in, and both end in the same rectangle:
    /// <list type="bullet">
    /// <item><b>Drag.</b> Press on one corner, move, let go on the other. The rectangle is finished on the
    /// release, whichever cell it ends on, back on the first one included (a one-cell rectangle).</item>
    /// <item><b>Two clicks.</b> A press and a release on the same cell without moving arms that cell as the
    /// first corner, as before drag existed; the next press and release finishes the rectangle wherever it
    /// lands. Between the two, the rectangle follows the mouse, so it is previewed either way.</item>
    /// </list>
    /// <see cref="Cancel"/> drops a rectangle in progress and nothing else.
    /// </summary>
    public sealed class RectDrag
    {
        private Vector3Int? _anchor;
        private Vector3Int _current;
        private bool _held;
        private bool _moved;
        private bool _armedBeforePress;

        /// <summary>The first corner of a rectangle in progress, or null when none is.</summary>
        public Vector3Int? Anchor => _anchor;

        /// <summary>The corner that follows the mouse; meaningful only while <see cref="InProgress"/>.</summary>
        public Vector3Int Current => _current;

        /// <summary>True while the mouse button that started a drag is still down.</summary>
        public bool Held => _held;

        /// <summary>True when the button now down set the first corner itself: a release then finishes a
        /// drag, not a second click.</summary>
        public bool OneGesture => _held && !_armedBeforePress;

        /// <summary>True from the first corner until the rectangle is finished or cancelled.</summary>
        public bool InProgress => _anchor.HasValue;

        /// <summary>The rectangle as it stands, both corners inclusive, or null when none is in progress.</summary>
        public (Vector3Int a, Vector3Int b)? Rect => _anchor.HasValue ? (_anchor.Value, _current) : ((Vector3Int, Vector3Int)?)null;

        /// <summary>The button went down on <paramref name="cell"/>.</summary>
        public void Press(Vector3Int cell)
        {
            _armedBeforePress = _anchor.HasValue;
            if (!_anchor.HasValue) _anchor = cell;
            _current = cell;
            _held = true;
            _moved = false;
        }

        /// <summary>The mouse is over <paramref name="cell"/>. Returns true when the rectangle changed.</summary>
        public bool Move(Vector3Int cell)
        {
            if (!_anchor.HasValue || cell == _current) return false;
            _current = cell;
            if (_held) _moved = true;
            return true;
        }

        /// <summary>The button came up over <paramref name="cell"/>. Returns the finished rectangle, or null
        /// when the release only armed the first corner (a click without a drag) or no press preceded it.</summary>
        public (Vector3Int a, Vector3Int b)? Release(Vector3Int cell)
        {
            if (!_held || !_anchor.HasValue) return null;
            Move(cell);
            _held = false;
            if (!_armedBeforePress && !_moved && _current == _anchor.Value) return null;
            var rect = (_anchor.Value, _current);
            Reset();
            return rect;
        }

        /// <summary>Drops a rectangle in progress. Returns true if there was one.</summary>
        public bool Cancel()
        {
            bool had = _anchor.HasValue;
            Reset();
            return had;
        }

        private void Reset()
        {
            _anchor = null;
            _held = false;
            _moved = false;
            _armedBeforePress = false;
        }

        /// <summary>Width and depth in cells of the rectangle between <paramref name="a"/> and
        /// <paramref name="b"/>, both inclusive.</summary>
        public static Vector2Int SizeOf(Vector3Int a, Vector3Int b) =>
            new Vector2Int(Mathf.Abs(a.x - b.x) + 1, Mathf.Abs(a.z - b.z) + 1);

        /// <summary>
        /// The rectangle cut to a map <paramref name="sizeX"/> by <paramref name="sizeZ"/> cells, for a drag that
        /// ran past the edge: the part on the map is what the player meant. A rectangle with no cell on the map
        /// is returned unchanged, so the core still refuses it in its own words rather than the host inventing
        /// a strip along the edge. Returns false in that case.
        /// </summary>
        public static bool ClampToMap(ref Vector3Int a, ref Vector3Int b, int sizeX, int sizeZ)
        {
            if (sizeX <= 0 || sizeZ <= 0) return false;
            int minX = Mathf.Min(a.x, b.x), maxX = Mathf.Max(a.x, b.x);
            int minZ = Mathf.Min(a.z, b.z), maxZ = Mathf.Max(a.z, b.z);
            if (maxX < 0 || maxZ < 0 || minX >= sizeX || minZ >= sizeZ) return false;
            a = new Vector3Int(Mathf.Clamp(a.x, 0, sizeX - 1), 0, Mathf.Clamp(a.z, 0, sizeZ - 1));
            b = new Vector3Int(Mathf.Clamp(b.x, 0, sizeX - 1), 0, Mathf.Clamp(b.z, 0, sizeZ - 1));
            return true;
        }

        /// <summary>
        /// The rectangle between <paramref name="a"/> and <paramref name="b"/> as a release would send it: cut to
        /// a map of <paramref name="mapSize"/> (<see cref="ClampToMap"/>), or as drawn with no map size known or no
        /// cell of it on the map. The preview and the mode line go by this too, so what is shown while drawing is
        /// what the release asks for, and a rectangle running off the edge is never drawn past it.
        /// </summary>
        public static (Vector3Int a, Vector3Int b) ClampedToMap(Vector3Int a, Vector3Int b, Vector2Int? mapSize)
        {
            if (mapSize.HasValue) ClampToMap(ref a, ref b, mapSize.Value.x, mapSize.Value.y);
            return (a, b);
        }
    }
}
