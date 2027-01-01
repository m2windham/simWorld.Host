using System.Collections.Generic;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// The built roofs of a map, read as blocks a player can see: each 4-connected run of cells under the same
    /// built (not natural) roof, and a mesh that puts a roof on top of it.
    ///
    /// <para/><b>Why the roof is read off the roof grid.</b> A dwelling is no longer one thing with one model: the
    /// core raises it as real walls, a door and beds, and its builders then roof it (<c>AutoBuildRoofAreaSetter</c>
    /// marks the room and every wall round it). The roof grid (<see cref="SimWorld.Map.View.RoofLayer"/>) says where
    /// roof is actually laid, house or not (a dormitory too), so it decides where a roof is drawn. The dwelling plots
    /// (<see cref="SimWorld.Map.View.DwellingView"/>, REQ 007) add what the grid cannot say: which side is a house's
    /// front, so the earth banked against a pit house's walls (<see cref="Plot"/>) leaves its door open.
    ///
    /// <para/><b>Shape.</b> A rectangular block gets a pitched roof over its walls, ridge along its longer side: a
    /// gable for a constructed roof, a low hip, closer to a mound, for an earthen one. Anything else (an L-shaped or
    /// ragged room) gets a flat slab at the same height, cell by cell, so it is still covered. Pure functions of the
    /// layer's numbers, so a test can build one without a map.
    ///
    /// <para/><b>Era roofs</b> (graphics plan E1). A constructed roof over a house's plot takes the house's own style
    /// (<see cref="StyleFor"/>): a low hide roof on a windbreak hut, plaster on a town house, tile on a courtyard
    /// house, a steep slate gable on a stone town house, and so on up the ladder, each its own shape and swatch, so
    /// the rung a town has reached shows from the top. A roof on no plot (a dormitory, a workshop) and every earthen
    /// roof keep the look of their roof def. The styles are built here, from the same gable, hip and slab the roofs
    /// always used; over a gable, <see cref="HouseKit"/> lays kit pieces (thatch, tile, slate) on top. A public
    /// building and a dense home are plots too, with the style of their age and family (<see cref="BuildingRoofs"/>),
    /// so a bank is not thatched; and a plot of more than one floor lifts its roof to the top of its walls
    /// (<see cref="SimWorldHost.Storeys"/>).
    /// </summary>
    public static class RoofBlocks
    {
        /// <summary>The shape a roof style lays over a rectangular block.</summary>
        public enum RoofShape
        {
            /// <summary>Two slopes meeting at a ridge along the long side, upright triangles at the ends.</summary>
            Gable,

            /// <summary>Four slopes: the ridge pulled in from the ends.</summary>
            Hip,

            /// <summary>A flat deck at the eaves.</summary>
            Flat,
        }

        /// <summary>How a house's roof looks: its palette swatch (darkened by <see cref="Shade"/>), shape and pitch.</summary>
        public readonly struct RoofStyle
        {
            public RoofStyle(string dwelling, string swatch, float shade, RoofShape shape, float pitch, float maxRise)
            {
                Dwelling = dwelling;
                Swatch = swatch;
                Shade = shade;
                Shape = shape;
                Pitch = pitch;
                MaxRise = maxRise;
            }

            /// <summary>The <c>DwellingDef</c> defName the style is for.</summary>
            public string Dwelling { get; }
            public string Swatch { get; }
            public float Shade { get; }
            public RoofShape Shape { get; }
            public float Pitch { get; }
            public float MaxRise { get; }

            /// <summary>The ridge's height above the eaves over a span of <paramref name="span"/>.</summary>
            public float Rise(float span) => Shape == RoofShape.Flat ? 0f : Mathf.Min(span * Pitch, MaxRise);
        }

        /// <summary>
        /// The house styles, by rung. Index 0 is no style: the roof def's own look (<see cref="StyleFor"/> answers
        /// it for a house this table does not name, which is the pit house and the longhouse, whose roofs are earth).
        /// The swatches are palette.toml's; a swatch the palette lacks falls back to the roof def's colour.
        /// </summary>
        public static readonly RoofStyle[] Styles =
        {
            default,
            new RoofStyle("House_Paleo", "hide", 0.85f, RoofShape.Gable, 0.22f, 0.9f),
            new RoofStyle("House_Chalco", "plaster", 0.78f, RoofShape.Hip, 0.10f, 0.45f),
            // A gable, not a hip: the clay-tile courses of the house kit (HouseKit) lay over a gable, as on the
            // pitched tile roofs of Roman and Mediterranean houses.
            new RoofStyle("House_Classical", "roof_tile", 0.85f, RoofShape.Gable, 0.22f, 1.0f),
            new RoofStyle("House_Medieval", "granite", 0.8f, RoofShape.Gable, 0.55f, 2.4f),
            new RoofStyle("House_Industrial", "iron", 1.5f, RoofShape.Gable, 0.38f, 1.8f),
            new RoofStyle("House_Information", "street_asphalt", 0.9f, RoofShape.Hip, 0.12f, 0.5f),
            new RoofStyle("House_Exotic", "plaster", 0.95f, RoofShape.Flat, 0f, 0f),
        };

        /// <summary>The style index for a house of <paramref name="dwellingDefName"/>: its entry in
        /// <see cref="Styles"/>, or 0 (the roof def's own look) for any other.</summary>
        public static int StyleFor(string dwellingDefName)
        {
            if (string.IsNullOrEmpty(dwellingDefName)) return 0;
            for (int i = 1; i < Styles.Length; i++)
            {
                if (Styles[i].Dwelling == dwellingDefName) return i;
            }
            return 0;
        }

        /// <summary>The submesh a block of roof palette entry <paramref name="paletteIndex"/> under style
        /// <paramref name="style"/> draws in: its palette entry's with no style, else one per style after them.</summary>
        public static int SubmeshFor(int paletteIndex, int style, int paletteCount) =>
            style > 0 ? paletteCount + style - 1 : paletteIndex;

        /// <summary>Submeshes a mesh of <paramref name="paletteCount"/> roof defs carries: one per def, one per style.</summary>
        public static int SubmeshCount(int paletteCount) => paletteCount + Styles.Length - 1;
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

        /// <summary>How far the earth banked round an earthen house runs out from under its eaves to the ground.</summary>
        public const float BermRun = 1.0f;

        /// <summary>A dwelling plot as the mesh needs it: the cells it covers and which edge is its front (the door
        /// side). A plan is laid facing North (front on its low-z edge) or South (front on its high-z edge) only.</summary>
        public readonly struct Plot
        {
            public Plot(int minX, int minZ, int width, int depth, bool frontNorth, int style = 0, int storeys = 1,
                bool isPublic = false)
            {
                MinX = minX;
                MinZ = minZ;
                Width = width;
                Depth = depth;
                FrontNorth = frontNorth;
                Style = style;
                Storeys = storeys < 1 ? 1 : storeys;
                IsPublic = isPublic;
            }

            /// <summary>The house's roof style, an index into <see cref="Styles"/>; 0 for the roof def's own look.</summary>
            public int Style { get; }

            /// <summary>How many floors it is drawn with (<see cref="SimWorldHost.Storeys"/>): its walls and roof rise by
            /// the rest. 1 for a house.</summary>
            public int Storeys { get; }

            /// <summary>A public building's footprint (<see cref="BuildingRoofs"/>), not a home: the house kit gives it
            /// no chimney, windows or timber posts of a house; the building kit dresses it.</summary>
            public bool IsPublic { get; }

            /// <summary>The same plot under roof style <paramref name="style"/>.</summary>
            public Plot WithStyle(int style) => new Plot(MinX, MinZ, Width, Depth, FrontNorth, style, Storeys, IsPublic);

            public int MinX { get; }
            public int MinZ { get; }
            public int Width { get; }
            public int Depth { get; }

            /// <summary>True when the front is the high-z edge (a plan turned South); false for the low-z edge.</summary>
            public bool FrontNorth { get; }

            public bool Overlaps(Block b) =>
                MinX <= b.MaxX && MinX + Width - 1 >= b.MinX && MinZ <= b.MaxZ && MinZ + Depth - 1 >= b.MinZ;
        }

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
        /// One mesh for every block, one submesh per palette entry (empty for natural ones) and one per house style
        /// (<see cref="SubmeshCount"/>), flat-shaded, so each roof def and each style draws with its own material.
        /// <paramref name="earthenByPalette"/> picks the hip over the gable. A rectangular constructed block that a
        /// plot with a style overlaps takes that style's shape, pitch and submesh (<see cref="SubmeshFor"/>). A
        /// rectangular earthen block that a dwelling plot in <paramref name="plots"/> overlaps is a pit house: its
        /// walls are banked with earth (<see cref="AddBerm"/>) on every side but its front, in the roof's own
        /// submesh. Null when there is no block.
        /// </summary>
        public static Mesh BuildMesh(List<Block> blocks, int sizeX, int paletteCount, IReadOnlyList<bool> earthenByPalette,
            IReadOnlyList<Plot> plots = null)
        {
            if (blocks.Count == 0) return null;
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            int submeshes = SubmeshCount(paletteCount);
            var tris = new List<int>[submeshes];
            for (int i = 0; i < submeshes; i++) tris[i] = new List<int>();

            foreach (Block b in blocks)
            {
                bool earthen = b.PaletteIndex < earthenByPalette.Count && earthenByPalette[b.PaletteIndex];
                int style = earthen || !b.IsRectangle ? 0 : StyleOver(b, plots);
                List<int> into = tris[SubmeshFor(b.PaletteIndex, style, paletteCount)];
                Form f = FormOf(b, earthen, plots);
                if (f.Slab) AddSlab(b, sizeX, f.Eave, verts, normals, into);
                else AddPitched(b, f.Eave, f.Rise, f.Hip, verts, normals, into);
                if (!earthen || !b.IsRectangle || plots == null) continue;
                for (int i = 0; i < plots.Count; i++)
                {
                    if (!plots[i].Overlaps(b)) continue;
                    AddBerm(b, plots[i].FrontNorth, verts, normals, into);
                    break;
                }
            }

            var mesh = new Mesh { name = "SimWorld/Roofs", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.subMeshCount = submeshes;
            for (int i = 0; i < submeshes; i++) mesh.SetTriangles(tris[i], i, false);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The ridge's height above the eaves for a roof spanning <paramref name="span"/> across.</summary>
        public static float Rise(float span, bool earthen) =>
            earthen ? Mathf.Min(span * HipPitch, MaxHipRise) : Mathf.Min(span * GablePitch, MaxGableRise);

        /// <summary>The style of the first plot in <paramref name="plots"/> that overlaps <paramref name="b"/>, or 0.</summary>
        public static int StyleOver(Block b, IReadOnlyList<Plot> plots) => PlotOver(b, plots, out Plot p) ? p.Style : 0;

        /// <summary>The first plot in <paramref name="plots"/> that overlaps <paramref name="b"/>: the one whose style and
        /// floors its roof takes. False for none.</summary>
        public static bool PlotOver(Block b, IReadOnlyList<Plot> plots, out Plot plot)
        {
            plot = default;
            if (plots == null) return false;
            for (int i = 0; i < plots.Count; i++)
            {
                if (!plots[i].Overlaps(b)) continue;
                plot = plots[i];
                return true;
            }
            return false;
        }

        /// <summary>The floors a constructed roof over <paramref name="b"/> stands on: its plot's, or 1. An earthen roof
        /// is always on the ground floor.</summary>
        public static int StoreysOver(Block b, bool earthen, IReadOnlyList<Plot> plots) =>
            !earthen && PlotOver(b, plots, out Plot p) ? SimWorldHost.Storeys.Clamp(p.Storeys) : 1;

        /// <summary>The form a block's roof is drawn in: a slab at the eaves, or a pitched roof of a rise over them.</summary>
        public readonly struct Form
        {
            public Form(bool slab, float eave, float rise, bool hip)
            {
                Slab = slab;
                Eave = eave;
                Rise = rise;
                Hip = hip;
            }

            /// <summary>A ragged block's flat slab, cell by cell; otherwise a pitched roof over the rectangle.</summary>
            public bool Slab { get; }
            public float Eave { get; }
            /// <summary>The ridge's height above <see cref="Eave"/>; 0 for a slab or a flat style.</summary>
            public float Rise { get; }
            public bool Hip { get; }
        }

        /// <summary>
        /// The form <see cref="BuildMesh"/> draws block <paramref name="b"/> in: a slab when it is not a rectangle; the
        /// style of a house plot over it (constructed roofs only); else the roof def's own look, a gable or, for earth,
        /// a low hip. On a plot of more than one floor the eaves are lifted by the floors above the ground
        /// (<see cref="SimWorldHost.Storeys.Lift"/>). One answer for the mesh and the cell picker, so a click meets the
        /// roof that is drawn.
        /// </summary>
        public static Form FormOf(Block b, bool earthen, IReadOnlyList<Plot> plots)
        {
            float lift = SimWorldHost.Storeys.Lift(StoreysOver(b, earthen, plots));
            if (!b.IsRectangle) return new Form(true, EaveFor(earthen) + lift, 0f, false);
            int style = earthen ? 0 : StyleOver(b, plots);
            if (style > 0)
            {
                RoofStyle rs = Styles[style];
                float span = Mathf.Min(b.Width, b.Depth) + 2f * Overhang;
                return new Form(false, EaveHeight + lift, rs.Rise(span), rs.Shape == RoofShape.Hip);
            }
            bool alongX = b.Width >= b.Depth;
            float ownSpan = (alongX ? b.Depth : b.Width) + 2f * Overhang;
            return new Form(false, EaveFor(earthen) + lift, Rise(ownSpan, earthen), earthen);
        }

        /// <summary>
        /// The height of the top of block <paramref name="b"/>'s roof, drawn in form <paramref name="f"/>, over the
        /// point (<paramref name="x"/>, <paramref name="z"/>): the slab's top, or the pitched surface (the eaves at the
        /// overhang's edge, the ridge along the middle, a hip's ends falling at the same pitch); 0 off the roof.
        /// </summary>
        public static float TopAt(Block b, Form f, float x, float z)
        {
            if (f.Slab) return f.Eave + EaveThickness;
            bool alongX = b.Width >= b.Depth;
            float u0 = (alongX ? b.MinX : b.MinZ) - Overhang;
            float u1 = (alongX ? b.MaxX : b.MaxZ) + 1 + Overhang;
            float v0 = (alongX ? b.MinZ : b.MinX) - Overhang;
            float v1 = (alongX ? b.MaxZ : b.MaxX) + 1 + Overhang;
            float u = alongX ? x : z;
            float v = alongX ? z : x;
            if (u < u0 || u > u1 || v < v0 || v > v1) return 0f;
            float half = (v1 - v0) * 0.5f;
            float up = 1f - Mathf.Abs(v - (v0 + v1) * 0.5f) / half;
            if (f.Hip)
            {
                float inset = Mathf.Min(half, (u1 - u0) * 0.5f);
                up = Mathf.Min(up, Mathf.Min(u - u0, u1 - u) / inset);
            }
            return f.Eave + f.Rise * Mathf.Clamp01(up);
        }

        private static void AddPitched(Block b, float e, float rise, bool hip, List<Vector3> v, List<Vector3> n, List<int> t)
        {
            // Work in (u along the ridge, v across it), then map back: the ridge runs along the longer side.
            bool alongX = b.Width >= b.Depth;
            float u0 = (alongX ? b.MinX : b.MinZ) - Overhang;
            float u1 = (alongX ? b.MaxX : b.MaxZ) + 1 + Overhang;
            float v0 = (alongX ? b.MinZ : b.MinX) - Overhang;
            float v1 = (alongX ? b.MaxZ : b.MaxX) + 1 + Overhang;
            float vc = (v0 + v1) * 0.5f;
            float top = e + rise;

            // A hip pulls the ridge's ends in by half the span, so every slope meets at the same pitch; on a
            // square block the ridge is a point.
            float inset = hip ? Mathf.Min((v1 - v0) * 0.5f, (u1 - u0) * 0.5f) : 0f;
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

        /// <summary>
        /// Earth banked against a pit house's walls: from just under the eave's edge down to the ground
        /// <see cref="BermRun"/> further out, on the back and both sides, a hip-like frustum with its front cut off
        /// square so the door and the walls beside it stay in view. Before REQ 007 the host could not tell which
        /// side a house's door was on, so it could not bank one without burying the door.
        /// </summary>
        private static void AddBerm(Block b, bool frontNorth, List<Vector3> v, List<Vector3> n, List<int> t)
        {
            float top = EaveFor(true) - EaveThickness;
            float ax0 = b.MinX - Overhang, ax1 = b.MaxX + 1 + Overhang;
            float az0 = b.MinZ - Overhang, az1 = b.MaxZ + 1 + Overhang;
            float bx0 = ax0 - BermRun, bx1 = ax1 + BermRun;
            float bz0 = az0 - BermRun, bz1 = az1 + BermRun;
            var centre = new Vector3((ax0 + ax1) * 0.5f, 0f, (az0 + az1) * 0.5f);

            // The back: a full trapezoid, its ends meeting the sides on the diagonal.
            if (frontNorth) Face(v, n, t, centre, new Vector3(ax0, top, az0), new Vector3(ax1, top, az0), new Vector3(bx1, 0f, bz0), new Vector3(bx0, 0f, bz0));
            else Face(v, n, t, centre, new Vector3(ax0, top, az1), new Vector3(ax1, top, az1), new Vector3(bx1, 0f, bz1), new Vector3(bx0, 0f, bz1));

            // The sides: diagonal at the back, square at the front, where an upright triangle closes the end.
            float front = frontNorth ? az1 : az0;
            float zs = frontNorth ? bz0 : az0;
            float zn = frontNorth ? az1 : bz1;
            Face(v, n, t, centre, new Vector3(ax0, top, az0), new Vector3(ax0, top, az1), new Vector3(bx0, 0f, zn), new Vector3(bx0, 0f, zs));
            Face(v, n, t, centre, new Vector3(ax1, top, az0), new Vector3(ax1, top, az1), new Vector3(bx1, 0f, zn), new Vector3(bx1, 0f, zs));
            Face(v, n, t, centre, new Vector3(ax0, top, front), new Vector3(ax0, 0f, front), new Vector3(bx0, 0f, front));
            Face(v, n, t, centre, new Vector3(ax1, top, front), new Vector3(ax1, 0f, front), new Vector3(bx1, 0f, front));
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
