using System.Collections.Generic;

using NUnit.Framework;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// A dwelling is walls, a door and beds under a roof its builders lay, so the roof is what makes it read as a
    /// house from the play zoom. <see cref="RoofBlocks"/> turns the roof grid into blocks and the blocks into a roof
    /// on top of the walls; these pin the reading (built roofs only, one block per touching run of one roof) and the
    /// geometry (above the walls, facing out, covering the block).
    /// </summary>
    public sealed class RoofBlocksTests
    {
        private const int Unroofed = -1;

        // Palette: 0 a built roof, 1 a natural one (rock overhead), 2 an earthen roof.
        private static readonly bool[] Natural = { false, true, false };
        private static readonly bool[] Earthen = { false, false, true };

        private static int[] Grid(int sizeX, int sizeZ, params (int minX, int minZ, int maxX, int maxZ, int roof)[] rects)
        {
            var cells = new int[sizeX * sizeZ];
            for (int i = 0; i < cells.Length; i++) cells[i] = Unroofed;
            foreach ((int minX, int minZ, int maxX, int maxZ, int roof) in rects)
            {
                for (int z = minZ; z <= maxZ; z++)
                    for (int x = minX; x <= maxX; x++)
                        cells[z * sizeX + x] = roof;
            }
            return cells;
        }

        [Test]
        public void Built_roofs_become_blocks_and_natural_roof_does_not()
        {
            int[] cells = Grid(20, 20, (2, 2, 7, 7, 2), (10, 3, 16, 6, 0), (0, 15, 19, 19, 1));
            List<RoofBlocks.Block> blocks = RoofBlocks.Find(20, 20, cells, Natural);

            Assert.AreEqual(2, blocks.Count, "the pit house and the town house; the rock overhead is not a block");
            Assert.AreEqual(2, blocks[0].PaletteIndex);
            Assert.AreEqual((6, 6, 36), (blocks[0].Width, blocks[0].Depth, blocks[0].Cells.Count));
            Assert.IsTrue(blocks[0].IsRectangle);
            Assert.AreEqual((7, 4), (blocks[1].Width, blocks[1].Depth));
        }

        [Test]
        public void Two_roofs_that_touch_stay_two_blocks()
        {
            int[] cells = Grid(12, 6, (0, 0, 5, 5, 0), (6, 0, 11, 5, 2));
            Assert.AreEqual(2, RoofBlocks.Find(12, 6, cells, Natural).Count);
        }

        [Test]
        public void A_ragged_block_is_not_a_rectangle_and_still_gets_a_roof()
        {
            int[] cells = Grid(10, 10, (1, 1, 6, 3, 0), (1, 4, 3, 7, 0));
            List<RoofBlocks.Block> blocks = RoofBlocks.Find(10, 10, cells, Natural);
            Assert.AreEqual(1, blocks.Count);
            Assert.IsFalse(blocks[0].IsRectangle);

            Mesh mesh = RoofBlocks.BuildMesh(blocks, 10, Natural.Length, Earthen);
            Assert.Greater(mesh.GetTriangles(0).Length, 0);
            Object.DestroyImmediate(mesh);
        }

        [TestCase(0, TestName = "Gable over a constructed roof")]
        [TestCase(2, TestName = "Hip over an earthen roof")]
        public void A_pitched_roof_sits_on_the_walls_covers_the_block_and_faces_out(int roof)
        {
            int[] cells = Grid(20, 20, (3, 4, 9, 9, roof));
            List<RoofBlocks.Block> blocks = RoofBlocks.Find(20, 20, cells, Natural);
            Mesh mesh = RoofBlocks.BuildMesh(blocks, 20, Natural.Length, Earthen);
            try
            {
                Bounds b = mesh.bounds;
                float eave = RoofBlocks.EaveFor(roof == 2);
                Assert.AreEqual(eave - RoofBlocks.EaveThickness, b.min.y, 1e-4f, "nothing hangs below the eave");
                Assert.AreEqual(eave + RoofBlocks.Rise(6 + 2 * RoofBlocks.Overhang, roof == 2), b.max.y, 1e-4f);
                Assert.AreEqual(3 - RoofBlocks.Overhang, b.min.x, 1e-4f);
                Assert.AreEqual(10 + RoofBlocks.Overhang, b.max.x, 1e-4f);
                Assert.AreEqual(4 - RoofBlocks.Overhang, b.min.z, 1e-4f);
                Assert.AreEqual(10 + RoofBlocks.Overhang, b.max.z, 1e-4f);

                Vector3[] v = mesh.vertices;
                Vector3[] n = mesh.normals;
                int[] t = mesh.GetTriangles(roof);
                Assert.Greater(t.Length, 0, "the block draws in its own roof's submesh");
                var centre = new Vector3(6.5f, eave, 7f);
                for (int i = 0; i < t.Length; i += 3)
                {
                    // Unity's front face is clockwise seen from outside: the winding's cross product is the normal.
                    Vector3 wound = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (wound.sqrMagnitude < 1e-10f) continue;
                    Assert.Greater(Vector3.Dot(wound, n[t[i]]), 0f, $"triangle {i / 3} is wound against its normal");
                    Vector3 mid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                    Assert.Greater(Vector3.Dot(n[t[i]], mid - centre), 0f, $"triangle {i / 3} faces into the roof");
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>A pit house (an earthen block on a dwelling plot) is banked with earth down to the ground on its
        /// back and sides, and not in front, where its door is; a constructed roof, or an earthen one on no plot, is
        /// not banked.</summary>
        [TestCase(false, TestName = "Berm on a plot facing North leaves the low-z front open")]
        [TestCase(true, TestName = "Berm on a plot facing South leaves the high-z front open")]
        public void An_earthen_house_on_a_plot_is_banked_on_every_side_but_its_front(bool frontNorth)
        {
            int[] cells = Grid(20, 20, (3, 4, 9, 9, 2));
            List<RoofBlocks.Block> blocks = RoofBlocks.Find(20, 20, cells, Natural);
            var plots = new[] { new RoofBlocks.Plot(3, 4, 7, 6, frontNorth) };
            Mesh mesh = RoofBlocks.BuildMesh(blocks, 20, Natural.Length, Earthen, plots);
            try
            {
                Bounds b = mesh.bounds;
                float reach = RoofBlocks.Overhang + RoofBlocks.BermRun;
                Assert.AreEqual(0f, b.min.y, 1e-4f, "the bank reaches the ground");
                Assert.AreEqual(3 - reach, b.min.x, 1e-4f);
                Assert.AreEqual(10 + reach, b.max.x, 1e-4f);
                Assert.AreEqual(frontNorth ? 4 - reach : 4 - RoofBlocks.Overhang, b.min.z, 1e-4f);
                Assert.AreEqual(frontNorth ? 10 + RoofBlocks.Overhang : 10 + reach, b.max.z, 1e-4f);

                Vector3[] v = mesh.vertices;
                Vector3[] n = mesh.normals;
                int[] t = mesh.GetTriangles(2);
                var centre = new Vector3(6.5f, 0f, 7f);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 wound = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (wound.sqrMagnitude < 1e-10f) continue;
                    Assert.Greater(Vector3.Dot(wound, n[t[i]]), 0f, $"triangle {i / 3} is wound against its normal");
                    Vector3 mid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                    Assert.Greater(Vector3.Dot(n[t[i]], mid - centre), 0f, $"triangle {i / 3} faces into the house");
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }

            var town = new[] { new RoofBlocks.Plot(3, 4, 7, 6, frontNorth) };
            Mesh gable = RoofBlocks.BuildMesh(RoofBlocks.Find(20, 20, Grid(20, 20, (3, 4, 9, 9, 0)), Natural), 20, Natural.Length, Earthen, town);
            Mesh loose = RoofBlocks.BuildMesh(RoofBlocks.Find(20, 20, cells, Natural), 20, Natural.Length, Earthen);
            Assert.AreEqual(RoofBlocks.EaveHeight - RoofBlocks.EaveThickness, gable.bounds.min.y, 1e-4f, "a constructed roof is not banked");
            Assert.AreEqual(RoofBlocks.EarthEaveHeight - RoofBlocks.EaveThickness, loose.bounds.min.y, 1e-4f, "no plot, no bank");
            Object.DestroyImmediate(gable);
            Object.DestroyImmediate(loose);
        }

        /// <summary>The eaves rest on the walls: above the tallest wall model, and not so far above it that the
        /// roof floats. An earth bank has no model and draws as the 1.0 fallback cube, which sits under it too.</summary>
        [Test]
        public void The_eaves_rest_on_the_tallest_wall()
        {
            float tallest = 1f;
            foreach (string wall in new[] { "Wall", "WallGranite", "WallLimestone", "WallSandstone" })
            {
                GameObject prefab = VisualRegistry.Resolve(wall, 0);
                if (prefab == null) continue;
                MeshFilter filter = prefab.GetComponentInChildren<MeshRenderer>().GetComponent<MeshFilter>();
                Bounds local = filter.sharedMesh.bounds;
                Matrix4x4 m = filter.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? local.min.x : local.max.x, (i & 2) == 0 ? local.min.y : local.max.y,
                        (i & 4) == 0 ? local.min.z : local.max.z);
                    tallest = Mathf.Max(tallest, m.MultiplyPoint3x4(corner).y);
                }
            }
            Assert.GreaterOrEqual(RoofBlocks.EaveHeight, tallest, $"the tallest wall stands {tallest:F3} high");
            Assert.LessOrEqual(RoofBlocks.EaveHeight - tallest, 0.35f, $"the tallest wall stands {tallest:F3} high; the roof floats");
        }

        [Test]
        public void Built_roofs_are_drawn_in_palette_swatches()
        {
            Assert.IsTrue(DefColors.TryPalette(MapRenderer.RoofSwatches["RoofConstructed"], out Color thatch));
            Assert.IsTrue(DefColors.TryPalette(MapRenderer.EarthenRoofSwatch, out Color moss));
            Assert.AreEqual(Shaded(thatch), MapRenderer.RoofColour("RoofConstructed", earthen: false));
            Assert.AreEqual(Shaded(moss), MapRenderer.RoofColour("RoofEarth", earthen: true),
                "an earthen roof is sod by RoofView.IsEarthen, not by its defName");
            Assert.AreEqual(Shaded(moss), MapRenderer.RoofColour("RoofSodLater", earthen: true));
            Assert.IsFalse(MapRenderer.RoofSwatches.ContainsKey("RoofEarth"), "the host no longer names RoofEarth");
        }

        // ---- era roofs (graphics plan E1): a house's roof is its rung's ----

        [Test]
        public void Every_house_above_the_earth_roofs_has_its_own_style_and_others_keep_the_roof_defs()
        {
            foreach (string house in new[] { "House_Paleo", "House_Chalco", "House_Classical", "House_Medieval",
                         "House_Industrial", "House_Information", "House_Exotic" })
            {
                int style = RoofBlocks.StyleFor(house);
                Assert.Greater(style, 0, house);
                Assert.IsTrue(DefColors.TryPalette(RoofBlocks.Styles[style].Swatch, out _),
                    $"{house}'s swatch {RoofBlocks.Styles[style].Swatch} is not in the palette");
            }
            Assert.AreEqual(0, RoofBlocks.StyleFor("House_Meso"), "a pit house is roofed with earth");
            Assert.AreEqual(0, RoofBlocks.StyleFor("House_Neo"), "a longhouse is roofed with earth");
            Assert.AreEqual(0, RoofBlocks.StyleFor(null));
            Assert.AreEqual(0, RoofBlocks.StyleFor("Dormitory"));
        }

        [TestCase("House_Medieval", "House_Chalco", TestName = "A stone town house stands taller than a town house")]
        [TestCase("House_Industrial", "House_Information", TestName = "A terrace house stands taller than a suburban house")]
        public void A_house_roof_takes_its_styles_pitch_and_submesh(string steep, string low)
        {
            float steepTop = StyledRoofTop(steep, out Mesh steepMesh);
            float lowTop = StyledRoofTop(low, out Mesh lowMesh);
            try
            {
                Assert.Greater(steepTop, lowTop + 0.2f);
                int styled = RoofBlocks.SubmeshFor(0, RoofBlocks.StyleFor(steep), Natural.Length);
                Assert.AreEqual(RoofBlocks.SubmeshCount(Natural.Length), steepMesh.subMeshCount);
                Assert.Greater(steepMesh.GetTriangles(styled).Length, 0, "drawn in its style's submesh");
                Assert.AreEqual(0, steepMesh.GetTriangles(0).Length, "not in the roof def's");
            }
            finally
            {
                Object.DestroyImmediate(steepMesh);
                Object.DestroyImmediate(lowMesh);
            }
        }

        [Test]
        public void An_arcology_roof_is_flat_and_a_roof_off_any_plot_keeps_its_gable()
        {
            float flat = StyledRoofTop("House_Exotic", out Mesh flatMesh);
            Assert.AreEqual(RoofBlocks.EaveHeight, flat, 1e-4f);
            Object.DestroyImmediate(flatMesh);

            List<RoofBlocks.Block> blocks = RoofBlocks.Find(20, 20, Grid(20, 20, (3, 4, 9, 9, 0)), Natural);
            Mesh loose = RoofBlocks.BuildMesh(blocks, 20, Natural.Length, Earthen);
            Assert.Greater(loose.GetTriangles(0).Length, 0, "no plot: the roof def's own submesh");
            Assert.AreEqual(RoofBlocks.EaveHeight + RoofBlocks.Rise(6 + 2 * RoofBlocks.Overhang, false), loose.bounds.max.y, 1e-4f);
            Object.DestroyImmediate(loose);
        }

        [Test]
        public void A_style_with_no_swatch_falls_back_to_the_roof_defs_colour()
        {
            Color fallback = MapRenderer.RoofColour("RoofConstructed", earthen: false);
            Color medieval = MapRenderer.RoofStyleColour(RoofBlocks.StyleFor("House_Medieval"), fallback);
            Assert.AreNotEqual(fallback, medieval);
            Assert.AreEqual(fallback, MapRenderer.RoofStyleColour(0, fallback), "style 0 has no swatch");
        }

        private static float StyledRoofTop(string dwelling, out Mesh mesh)
        {
            List<RoofBlocks.Block> blocks = RoofBlocks.Find(20, 20, Grid(20, 20, (3, 4, 9, 9, 0)), Natural);
            var plots = new[] { new RoofBlocks.Plot(3, 4, 7, 6, false, RoofBlocks.StyleFor(dwelling)) };
            mesh = RoofBlocks.BuildMesh(blocks, 20, Natural.Length, Earthen, plots);
            return mesh.bounds.max.y;
        }

        private static Color Shaded(Color c) =>
            new Color(c.r * MapRenderer.RoofShade, c.g * MapRenderer.RoofShade, c.b * MapRenderer.RoofShade, 1f);
    }
}
