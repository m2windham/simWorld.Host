using System.Collections.Generic;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// The built roofs of a map, read as blocks a player can see: each 4-connected run of cells under the same
    /// built (not natural) roof, and a mesh that puts a roof on top of it.
    ///
    /// <para/><b>Why the host reads houses off the roof grid.</b> A dwelling is no longer one thing with one model:
    /// the core raises it as real walls, a door and beds, and its builders then roof it
    /// (<c>AutoBuildRoofAreaSetter</c> marks the room and every wall round it). The view carries every one of those
    /// walls and beds, and the roof per cell (<see cref="SimWorld.Map.View.RoofLayer"/>), but not the dwelling's plot
    /// (<c>docs/requests/REQ_007_DWELLING_PLOTS_AND_ROOMS.md</c>). The roofed block is the part of a house the player
    /// reads it by, and the roof grid alone says where it is: a closed room and its walls under one roof. Until the
    /// seam carries plots, a block is "a building under a roof", not "the Smiths' longhouse".
    ///
    /// <para/><b>Shape.</b> A rectangular block gets a pitched roof over its walls, ridge along its longer side: a
    /// gable for a constructed roof, a low hip, closer to a mound, for an earthen one. Anything else (an L-shaped or
    /// ragged room) gets a flat slab at the same height, cell by cell, so it is still covered. Pure functions of the
    /// layer's numbers, so a test can build one without a map.
    /// </summary>
    public static class RoofBlocks
    {
        /// <summary>Where a roof's eaves sit: on top of the walls it covers. The tallest wall model
        /// (<c>WallGranite</c>/<c>WallLimestone</c>/<c>WallSandstone</c>/<c>Wall</c>, 1.02 on 2026-11-22) stands just
        /// under it; <c>RoofBlocksTests</c> holds it to the imported models.</summary>
        public const float EaveHeight = 1.05f;

        /// <summary>Where an earthen roof's eaves sit: on its earth banks, which have no model yet and draw as the
        /// 1.0 fallback cube. A pit house sits low, and reads lower than a town house beside it.</summary>
        public const float EarthEaveHeight = 1.0f;

        public static float EaveFor(bool earthen) => earthen ? EarthEaveHeight : EaveHeight;

        /// <summary>How far the eaves reach past the walls, so the roof reads as a lid and not as a cap.</summary>
        public const float Overhang = 0.2f;

        /// <summary>Thickness of the eave's edge, a strip of shade under the slope.</summary>
        public const float EaveThickness = 0.12f;

        /// <summary>A gable rises this much per unit of span, capped at <see cref="MaxGableRise"/>.</summary>
        public const float GablePitch = 0.32f;
        public const float MaxGableRise = 1.8f;

        /// <summary>An earthen roof is a low heap: a hip at this pitch, capped at <see cref="MaxHipRise"/>.</summary>
        public const float HipPitch = 0.2f;
        public const float MaxHipRise = 1.0f;

        /// <summary>One block: the cells of one built roof def that touch each other.</summary>
        public sealed class Block
        {
            public int PaletteIndex;
            public int MinX, MinZ, MaxX, MaxZ;
            public readonly List<int> Cells = new List<int>();

            public int Width => MaxX - MinX + 1;
            public int Depth => MaxZ - MinZ + 1;
            public bool IsRectangle => Cells.Count == Width * Depth;
            public bool Contains(int x, int z, int sizeX) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ && Cells.Contains(z * sizeX + x);
        }

        /// <summary>
        /// Every block of built roof. <paramref name="cells"/> is the layer's row-major palette index per cell
        /// (<see cref="SimWorld.Map.View.RoofLayer.Unroofed"/> for none) and <paramref name="naturalByPalette"/> says
        /// which palette entries are natural (rock overhead), which are never a block. Blocks come out in the order
        /// their first cell is met, row by row, so the result is the same on every machine.
        /// </summary>
        public static List<Block> Find(int sizeX, int sizeZ, IReadOnlyList<int> cells, IReadOnlyList<bool> naturalByPalette)
        {
            var blocks = new List<Block>();
            var seen = new bool[sizeX * sizeZ];
            var queue = new Queue<int>();
            for (int i = 0; i < seen.Length; i++)
            {
                if (seen[i] || !IsBuilt(cells[i], naturalByPalette)) continue;
                var block = new Block { PaletteIndex = cells[i], MinX = int.MaxValue, MinZ = int.MaxValue, MaxX = int.MinValue, MaxZ = int.MinValue };
                seen[i] = true;
                queue.Enqueue(i);
                while (queue.Count > 0)
                {
                    int c = queue.Dequeue();
                    int x = c % sizeX, z = c / sizeX;
                    block.Cells.Add(c);
                    block.MinX = Mathf.Min(block.MinX, x);
                    block.MaxX = Mathf.Max(block.MaxX, x);
                    block.MinZ = Mathf.Min(block.MinZ, z);
                    block.MaxZ = Mathf.Max(block.MaxZ, z);
                    Visit(x - 1, z);
                    Visit(x + 1, z);
                    Visit(x, z - 1);
                    Visit(x, z + 1);
                }
                block.Cells.Sort();
                blocks.Add(block);

                void Visit(int nx, int nz)
                {
                    if (nx < 0 || nz < 0 || nx >= sizeX || nz >= sizeZ) return;
                    int n = nz * sizeX + nx;
                    if (seen[n] || cells[n] != block.PaletteIndex) return;
                    seen[n] = true;
                    queue.Enqueue(n);
                }
            }
            return blocks;
        }

        private static bool IsBuilt(int paletteIndex, IReadOnlyList<bool> naturalByPalette) =>
            paletteIndex >= 0 && paletteIndex < naturalByPalette.Count && !naturalByPalette[paletteIndex];

        /// <summary>
        /// One mesh for every block, one submesh per palette entry (empty for natural ones), flat-shaded, so each
        /// roof def draws with its own material. <paramref name="earthenByPalette"/> picks the hip over the gable.
        /// Null when there is no block.
        /// </summary>
        public static Mesh BuildMesh(List<Block> blocks, int sizeX, int paletteCount, IReadOnlyList<bool> earthenByPalette)
        {
            if (blocks.Count == 0) return null;
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var tris = new List<int>[paletteCount];
            for (int i = 0; i < paletteCount; i++) tris[i] = new List<int>();

            foreach (Block b in blocks)
            {
                List<int> into = tris[b.PaletteIndex];
                bool earthen = b.PaletteIndex < earthenByPalette.Count && earthenByPalette[b.PaletteIndex];
                if (b.IsRectangle) AddPitched(b, earthen, verts, normals, into);
                else AddSlab(b, sizeX, EaveFor(earthen), verts, normals, into);
            }

            var mesh = new Mesh { name = "SimWorld/Roofs", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.subMeshCount = paletteCount;
            for (int i = 0; i < paletteCount; i++) mesh.SetTriangles(tris[i], i, false);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The ridge's height above the eaves for a roof spanning <paramref name="span"/> across.</summary>
        public static float Rise(float span, bool earthen) =>
            earthen ? Mathf.Min(span * HipPitch, MaxHipRise) : Mathf.Min(span * GablePitch, MaxGableRise);

        private static void AddPitched(Block b, bool earthen, List<Vector3> v, List<Vector3> n, List<int> t)
        {
            // Work in (u along the ridge, v across it), then map back: the ridge runs along the longer side.
            bool alongX = b.Width >= b.Depth;
            float u0 = (alongX ? b.MinX : b.MinZ) - Overhang;
            float u1 = (alongX ? b.MaxX : b.MaxZ) + 1 + Overhang;
            float v0 = (alongX ? b.MinZ : b.MinX) - Overhang;
            float v1 = (alongX ? b.MaxZ : b.MaxX) + 1 + Overhang;
            float vc = (v0 + v1) * 0.5f;
            float e = EaveFor(earthen);
            float top = e + Rise(v1 - v0, earthen);

            // A hip pulls the ridge's ends in by half the span, so every slope meets at the same pitch; on a
            // square block the ridge is a point.
            float inset = earthen ? Mathf.Min((v1 - v0) * 0.5f, (u1 - u0) * 0.5f) : 0f;
            float r0 = u0 + inset, r1 = u1 - inset;

            Vector3 P(float u, float y, float w) => alongX ? new Vector3(u, y, w) : new Vector3(w, y, u);
            Vector3 centre = P((u0 + u1) * 0.5f, e, vc);

            // The two long slopes.
            Face(v, n, t, centre, P(u0, e, v0), P(u1, e, v0), P(r1, top, vc), P(r0, top, vc));
            Face(v, n, t, centre, P(u1, e, v1), P(u0, e, v1), P(r0, top, vc), P(r1, top, vc));
            // The ends: a gable's upright triangle, or a hip's sloped one.
            Face(v, n, t, centre, P(u0, e, v1), P(u0, e, v0), P(r0, top, vc));
            Face(v, n, t, centre, P(u1, e, v0), P(u1, e, v1), P(r1, top, vc));

            // The eave's edge all round.
            float d = e - EaveThickness;
            Face(v, n, t, centre, P(u0, d, v0), P(u1, d, v0), P(u1, e, v0), P(u0, e, v0));
            Face(v, n, t, centre, P(u1, d, v1), P(u0, d, v1), P(u0, e, v1), P(u1, e, v1));
            Face(v, n, t, centre, P(u0, d, v1), P(u0, d, v0), P(u0, e, v0), P(u0, e, v1));
            Face(v, n, t, centre, P(u1, d, v0), P(u1, d, v1), P(u1, e, v1), P(u1, e, v0));
        }

        private static void AddSlab(Block b, int sizeX, float eave, List<Vector3> v, List<Vector3> n, List<int> t)
        {
            float e = eave + EaveThickness;
            float d = eave - EaveThickness;
            foreach (int c in b.Cells)
            {
                int x = c % sizeX, z = c / sizeX;
                var centre = new Vector3(x + 0.5f, d, z + 0.5f);
                Face(v, n, t, centre, new Vector3(x, e, z), new Vector3(x, e, z + 1), new Vector3(x + 1, e, z + 1), new Vector3(x + 1, e, z));
                if (!b.Contains(x - 1, z, sizeX)) Face(v, n, t, centre, new Vector3(x, d, z), new Vector3(x, d, z + 1), new Vector3(x, e, z + 1), new Vector3(x, e, z));
                if (!b.Contains(x + 1, z, sizeX)) Face(v, n, t, centre, new Vector3(x + 1, d, z), new Vector3(x + 1, d, z + 1), new Vector3(x + 1, e, z + 1), new Vector3(x + 1, e, z));
                if (!b.Contains(x, z - 1, sizeX)) Face(v, n, t, centre, new Vector3(x, d, z), new Vector3(x + 1, d, z), new Vector3(x + 1, e, z), new Vector3(x, e, z));
                if (!b.Contains(x, z + 1, sizeX)) Face(v, n, t, centre, new Vector3(x, d, z + 1), new Vector3(x + 1, d, z + 1), new Vector3(x + 1, e, z + 1), new Vector3(x, e, z + 1));
            }
        }

        /// <summary>A flat polygon (a triangle or a quad, in order round its edge) with its own vertices and normal,
        /// wound to face away from <paramref name="inside"/>, so the caller need not get the order right.</summary>
        private static void Face(List<Vector3> v, List<Vector3> n, List<int> t, Vector3 inside, params Vector3[] p)
        {
            Vector3 normal = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
            if (normal.sqrMagnitude < 1e-10f && p.Length > 3) normal = Vector3.Cross(p[2] - p[0], p[3] - p[0]);
            Vector3 mid = Vector3.zero;
            for (int i = 0; i < p.Length; i++) mid += p[i];
            mid /= p.Length;
            bool flip = Vector3.Dot(normal, mid - inside) < 0f;
            if (flip) normal = -normal;
            normal.Normalize();

            int start = v.Count;
            for (int i = 0; i < p.Length; i++)
            {
                v.Add(p[i]);
                n.Add(normal);
            }
            for (int i = 1; i + 1 < p.Length; i++)
            {
                if (flip) { t.Add(start); t.Add(start + i + 1); t.Add(start + i); }
                else { t.Add(start); t.Add(start + i); t.Add(start + i + 1); }
            }
        }
    }
}
