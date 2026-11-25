using System;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;
using SimWorld.Map.View;
using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Which cell a click lands on, against what is drawn there rather than the flat ground. A ray from the
    /// iso camera meets the y = 0 plane well behind anything that stands up, so a click on a wall top, a
    /// cliff, a tree or a roof picked the cell behind it (the playtest once placed a hut about 20 cells off).
    /// This marches the ray through a heightfield of the map, cell by cell from where it comes down into
    /// the tallest layer to where it reaches the ground, and takes the first cell whose column it passes
    /// below the top of.
    ///
    /// <para/><b>The heightfield</b> is built from a <see cref="MapViewSnapshot"/>: a standing building
    /// (walls, rock, a frame) is <see cref="StructureHeight"/>, a tree its grown share of
    /// <see cref="TreeHeight"/>, a built roof <see cref="RoofHeight"/> while roofs are drawn (they lift off
    /// below <see cref="MapRenderer.RoofHideViewSize"/>), everything else the ground. It is an approximation
    /// of the models' tops, close enough to put a click on the thing under the cursor. Every
    /// <see cref="RebuildSeconds"/> it asks the core what changed (<see cref="MapViewSnapshot.CaptureChanges"/>,
    /// cheap in the steady state) and refills the same array from a whole-map read only when a chunk or the
    /// roofs moved; at once when the map or the roof visibility changes.
    ///
    /// <para/>Every map pick goes through here: selection, the build panel's clicks and hover, and the orders
    /// panel's target (all via <see cref="CellInspector.TryCellAt"/>).
    /// </summary>
    public static class CellPicker
    {
        public const float StructureHeight = 1f;
        public const float TreeHeight = 1.6f;
        public const float RoofHeight = 1.3f;
        public const float MaxHeight = 2f;
        public const float RebuildSeconds = 2f;

        private static float[] _heights;
        private static int _sizeX;
        private static int _sizeZ;
        private static long _session = long.MinValue;
        private static MapViewVersions _versions;
        private static bool _roofs;
        private static float _builtAt = float.NegativeInfinity;
        private static bool _read;
        private static object _game;
        private static Func<int, int, float> _heightAt = (x, z) => 0f;
        private static readonly Func<int, int, float> Flat = (x, z) => 0f;

        /// <summary>
        /// The cell <paramref name="ray"/> first meets on a map of <paramref name="sizeX"/> by
        /// <paramref name="sizeZ"/> whose column heights <paramref name="heightAt"/> gives. Off the map the
        /// ground is flat, so a ray that clears every column lands where the flat-plane pick would, which may
        /// be off the map (bounds are the caller's to check). False only for a ray that never comes down.
        /// </summary>
        public static bool Pick(Ray ray, int sizeX, int sizeZ, Func<int, int, float> heightAt, out Vector2Int cell)
        {
            cell = default;
            Vector3 dir = ray.direction;
            if (dir.y >= -1e-6f) return false;

            // The segment from where the ray comes down to the tallest column's height, to the ground.
            float tTop = ray.origin.y > MaxHeight ? (MaxHeight - ray.origin.y) / dir.y : 0f;
            float tGround = -ray.origin.y / dir.y;
            if (tGround < 0f) return false;
            Vector3 p0 = ray.GetPoint(tTop);
            Vector3 p1 = ray.GetPoint(tGround);

            float ax = p0.x, az = p0.z, dx = p1.x - p0.x, dz = p1.z - p0.z;
            int x = Mathf.FloorToInt(ax), z = Mathf.FloorToInt(az);
            int endX = Mathf.FloorToInt(p1.x), endZ = Mathf.FloorToInt(p1.z);
            int stepX = dx > 0f ? 1 : -1;
            int stepZ = dz > 0f ? 1 : -1;
            float tDeltaX = Mathf.Abs(dx) > 1e-9f ? Mathf.Abs(1f / dx) : float.PositiveInfinity;
            float tDeltaZ = Mathf.Abs(dz) > 1e-9f ? Mathf.Abs(1f / dz) : float.PositiveInfinity;
            float tMaxX = Mathf.Abs(dx) > 1e-9f ? (dx > 0f ? x + 1 - ax : ax - x) * tDeltaX : float.PositiveInfinity;
            float tMaxZ = Mathf.Abs(dz) > 1e-9f ? (dz > 0f ? z + 1 - az : az - z) * tDeltaZ : float.PositiveInfinity;

            int guard = Mathf.Abs(endX - x) + Mathf.Abs(endZ - z) + 2;
            for (int i = 0; i <= guard; i++)
            {
                bool last = x == endX && z == endZ;
                float tExit = last ? 1f : Mathf.Min(1f, Mathf.Min(tMaxX, tMaxZ));
                float yExit = Mathf.Lerp(p0.y, p1.y, tExit);
                bool inside = x >= 0 && z >= 0 && x < sizeX && z < sizeZ;
                // The ray is below this column's top somewhere inside it: it came in through the top or the side.
                if (last || (inside && heightAt(x, z) >= yExit - 1e-4f))
                {
                    cell = new Vector2Int(x, z);
                    return true;
                }
                if (tMaxX < tMaxZ)
                {
                    x += stepX;
                    tMaxX += tDeltaX;
                }
                else
                {
                    z += stepZ;
                    tMaxZ += tDeltaZ;
                }
            }
            cell = new Vector2Int(endX, endZ);
            return true;
        }

        /// <summary>The column heights of <paramref name="s"/>'s map, row-major (z * SizeX + x); null with no map.</summary>
        public static float[] HeightsOf(MapViewSnapshot s, bool roofsShown) => HeightsOf(s, roofsShown, null);

        /// <summary><see cref="HeightsOf(MapViewSnapshot, bool)"/> into <paramref name="reuse"/> when it is the
        /// right length, so a re-read of the same map allocates no new array.</summary>
        public static float[] HeightsOf(MapViewSnapshot s, bool roofsShown, float[] reuse)
        {
            if (!s.HasMap) return null;
            float[] heights = reuse != null && reuse.Length == s.SizeX * s.SizeZ ? reuse : new float[s.SizeX * s.SizeZ];
            if (heights == reuse) Array.Clear(heights, 0, heights.Length);
            foreach (ThingView t in s.AllThings())
            {
                float h = HeightOf(t);
                if (h <= 0f) continue;
                int sx = Mathf.Max(1, t.OccupiedSize.x);
                int sz = Mathf.Max(1, t.OccupiedSize.z);
                for (int z = t.OccupiedMin.z; z < t.OccupiedMin.z + sz; z++)
                {
                    for (int x = t.OccupiedMin.x; x < t.OccupiedMin.x + sx; x++)
                    {
                        if (x < 0 || z < 0 || x >= s.SizeX || z >= s.SizeZ) continue;
                        int i = z * s.SizeX + x;
                        if (h > heights[i]) heights[i] = h;
                    }
                }
            }
            RoofLayer roofs = s.Roofs;
            if (roofsShown && roofs != null && roofs.SizeX == s.SizeX && roofs.SizeZ == s.SizeZ)
            {
                for (int i = 0; i < heights.Length; i++)
                {
                    int r = roofs.Cells[i];
                    if (r != RoofLayer.Unroofed && !roofs.Palette[r].IsNatural && heights[i] < RoofHeight) heights[i] = RoofHeight;
                }
            }
            return heights;
        }

        /// <summary>How tall a thing's column stands for picking.</summary>
        public static float HeightOf(ThingView t)
        {
            switch (t.Category)
            {
                case ThingCategory.Building:
                    return t.Altitude == AltitudeLayer.Floor || t.Altitude == AltitudeLayer.FloorEmplacement ? 0f : StructureHeight;
                case ThingCategory.Plant:
                    return t.DefName != null && t.DefName.IndexOf("Tree", StringComparison.Ordinal) >= 0
                        ? TreeHeight * (0.25f + 0.75f * Mathf.Clamp01(t.PlantGrowth))
                        : 0f;
                default:
                    return 0f;
            }
        }

        /// <summary>Forgets the heightfield; the next pick reads the map again.</summary>
        public static void Invalidate()
        {
            _heights = null;
            _read = false;
            _versions = null;
            _builtAt = float.NegativeInfinity;
        }

        /// <summary>
        /// The cell under <paramref name="ray"/> on the open map, against its heightfield, read again when it
        /// is stale. With no map open, the flat ground plane.
        /// </summary>
        public static bool TryCellAt(Ray ray, Camera cam, out Vector2Int cell)
        {
            bool roofsShown = cam == null || cam.orthographicSize >= MapRenderer.RoofHideViewSize;
            float now = Time.unscaledTime;
            // A new game or a load is a new map whatever the clock says.
            object game = SimWorld.Sim.Find.CurrentGame;
            bool reread = !_read || roofsShown != _roofs || !ReferenceEquals(game, _game);
            if (!reread && now - _builtAt >= RebuildSeconds)
            {
                _builtAt = now;
                MapViewDelta d = MapViewSnapshot.CaptureChanges(_versions);
                _versions = d.Versions;
                reread = d.FullResync || !d.HasMap || d.ChangedChunks.Count > 0 || d.Roofs != null;
            }
            if (reread)
            {
                _game = game;
                MapViewSnapshot s = MapViewSnapshot.Capture();
                float[] was = _heights;
                int wasX = _sizeX;
                _heights = HeightsOf(s, roofsShown, _heights);
                _versions = s.Versions;
                _sizeX = s.HasMap ? s.SizeX : 0;
                _sizeZ = s.HasMap ? s.SizeZ : 0;
                _session = s.SessionId;
                _roofs = roofsShown;
                _builtAt = now;
                _read = true;
                // One delegate per new array, not per read or pick: hover picks every frame.
                if (_heights != was || _sizeX != wasX)
                {
                    float[] heights = _heights;
                    int sizeX = _sizeX;
                    _heightAt = heights == null ? Flat : (x, z) => heights[z * sizeX + x];
                }
            }
            return Pick(ray, _sizeX, _sizeZ, _heightAt, out cell);
        }

        /// <summary>The map-view session the heightfield was read from, for a caller that changed maps.</summary>
        public static long Session => _session;
    }
}
