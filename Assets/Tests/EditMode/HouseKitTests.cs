using System.Collections.Generic;

using NUnit.Framework;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The house kit (<see cref="HouseKit"/>) lays pieces over the roofs <see cref="RoofBlocks"/> draws and on the
    /// walls of finished houses. These pin where a piece lands without any art: on the roof's own surface, never
    /// mirrored, covering the whole slope, and only where real houses of that era had the thing.
    /// </summary>
    public sealed class HouseKitTests
    {
        private static readonly bool[] Natural = { false, true, false };
        private static readonly bool[] Earthen = { false, false, true };

        private static RoofBlocks.Block Block(int minX, int minZ, int maxX, int maxZ, int palette, int sizeX = 20)
        {
            var cells = new int[sizeX * sizeX];
            for (int i = 0; i < cells.Length; i++) cells[i] = -1;
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                    cells[z * sizeX + x] = palette;
            return RoofBlocks.Find(sizeX, sizeX, cells, Natural)[0];
        }

        private static List<HouseKit.Placed> Roof(RoofBlocks.Block b, int style, bool earthen = false)
        {
            var plots = new List<RoofBlocks.Plot> { new RoofBlocks.Plot(b.MinX, b.MinZ, b.Width, b.Depth, false, style) };
            var into = new List<HouseKit.Placed>();
            HouseKit.PlaceRoof(b, RoofBlocks.FormOf(b, earthen, plots), style, earthen, into);
            return into;
        }

        private static int Style(string dwelling) => RoofBlocks.StyleFor(dwelling);

        [Test]
        public void Each_era_gets_the_covering_its_real_houses_had()
        {
            Assert.AreEqual(HouseKit.Covering.Thatch, HouseKit.CoveringFor(0, earthen: false), "a plain constructed roof is thatched");
            Assert.AreEqual(HouseKit.Covering.None, HouseKit.CoveringFor(0, earthen: true), "sod is not thatch");
            Assert.AreEqual(HouseKit.Covering.None, HouseKit.CoveringFor(Style("House_Paleo"), false), "a hut is roofed in hides");
            Assert.AreEqual(HouseKit.Covering.Tile, HouseKit.CoveringFor(Style("House_Classical"), false));
            Assert.AreEqual(HouseKit.Covering.Slate, HouseKit.CoveringFor(Style("House_Medieval"), false));
            Assert.AreEqual(HouseKit.Covering.Slate, HouseKit.CoveringFor(Style("House_Industrial"), false));
            Assert.IsFalse(HouseKit.ChimneyFor(Style("House_Classical")), "a Roman house had no chimney");
            Assert.IsTrue(HouseKit.ChimneyFor(Style("House_Medieval")));
            Assert.AreEqual(HouseKit.WindowKind.None, HouseKit.WindowsFor(Style("House_Paleo")));
            Assert.AreEqual(HouseKit.WindowKind.Shutter, HouseKit.WindowsFor(Style("House_Medieval")));
            Assert.AreEqual(HouseKit.WindowKind.Sash, HouseKit.WindowsFor(Style("House_Industrial")));
        }

        [Test]
        public void Every_styled_roof_with_a_covering_is_a_gable_the_kit_can_lay()
        {
            for (int style = 1; style < RoofBlocks.Styles.Length; style++)
            {
                if (HouseKit.CoveringFor(style, false) == HouseKit.Covering.None) continue;
                Assert.AreEqual(RoofBlocks.RoofShape.Gable, RoofBlocks.Styles[style].Shape, RoofBlocks.Styles[style].Dwelling);
            }
        }

        [TestCase(4, 5, 9, 8, TestName = "Kit over a roof whose ridge runs along x")]
        [TestCase(4, 5, 7, 11, TestName = "Kit over a roof whose ridge runs along z")]
        public void Slope_pieces_lie_on_the_roof_surface_unmirrored_and_cover_it(int minX, int minZ, int maxX, int maxZ)
        {
            RoofBlocks.Block b = Block(minX, minZ, maxX, maxZ, 0);
            int style = Style("House_Medieval");
            var plots = new List<RoofBlocks.Plot> { new RoofBlocks.Plot(b.MinX, b.MinZ, b.Width, b.Depth, false, style) };
            RoofBlocks.Form form = RoofBlocks.FormOf(b, false, plots);
            List<HouseKit.Placed> placed = Roof(b, style);

            float area = 0f;
            int slopes = 0;
            foreach (HouseKit.Placed p in placed)
            {
                Assert.Greater(p.Matrix.determinant, 0f, $"{p.Key} is mirrored");
                if (p.Key != HouseKit.SlateSlope) continue;
                slopes++;
                // The piece's own frame: x across the bay, z up the slope, y off the surface.
                foreach (Vector3 local in new[] { new Vector3(-0.49f, 0f, 0.01f), new Vector3(0.49f, 0f, 0.5f), new Vector3(0f, 0f, 0.99f), new Vector3(0.3f, 0f, 0.2f) })
                {
                    Vector3 w = p.Matrix.MultiplyPoint3x4(local);
                    Assert.AreEqual(RoofBlocks.TopAt(b, form, w.x, w.z), w.y, 1e-3f, $"{p.Key} off the roof at {local}");
                }
                Vector3 outward = p.Matrix.MultiplyVector(Vector3.up);
                Assert.Greater(outward.y, 0f, "a covering faces up and out, not into the house");
                area += Vector3.Cross(p.Matrix.MultiplyVector(Vector3.right), p.Matrix.MultiplyVector(Vector3.forward)).magnitude;
            }
            Assert.Greater(slopes, 0);

            // Two slopes, each the roof's length by the slope's length: no gaps and no doubling.
            bool alongX = b.Width >= b.Depth;
            float length = (alongX ? b.Width : b.Depth) + 2f * RoofBlocks.Overhang;
            float half = ((alongX ? b.Depth : b.Width) + 2f * RoofBlocks.Overhang) * 0.5f;
            float slopeLength = Mathf.Sqrt(half * half + form.Rise * form.Rise);
            Assert.AreEqual(2f * length * slopeLength, area, 1e-2f);
        }

        [Test]
        public void A_medieval_roof_has_a_ridge_gables_boards_and_a_chimney_that_clears_the_ridge()
        {
            RoofBlocks.Block b = Block(4, 5, 9, 8, 0);
            List<HouseKit.Placed> placed = Roof(b, Style("House_Medieval"));
            var counts = new Dictionary<string, int>();
            foreach (HouseKit.Placed p in placed) counts[p.Key] = counts.TryGetValue(p.Key, out int n) ? n + 1 : 1;

            Assert.AreEqual(Mathf.RoundToInt(b.Width + 2f * RoofBlocks.Overhang), counts[HouseKit.SlateRidge], "a ridge cap per bay");
            Assert.AreEqual(4, counts[HouseKit.Barge], "an edge board up both verges of both slopes");
            Assert.AreEqual(2, counts[HouseKit.GableDaub], "a timber-framed gable at each end");
            Assert.AreEqual(1, counts[HouseKit.Chimney]);

            var plots = new List<RoofBlocks.Plot> { new RoofBlocks.Plot(4, 5, 6, 4, false, Style("House_Medieval")) };
            RoofBlocks.Form form = RoofBlocks.FormOf(b, false, plots);
            foreach (HouseKit.Placed p in placed)
            {
                if (p.Key != HouseKit.Chimney) continue;
                float top = p.Matrix.MultiplyPoint3x4(new Vector3(0f, HouseKit.ChimneyModelHeight, 0f)).y;
                Assert.AreEqual(form.Eave + form.Rise + HouseKit.ChimneyClearance, top, 1e-3f);
            }
        }

        [Test]
        public void No_kit_over_an_earthen_hip_a_ragged_slab_or_a_hide_hut()
        {
            Assert.IsEmpty(Roof(Block(4, 5, 9, 8, 2), 0, earthen: true), "earthen");
            Assert.IsEmpty(Roof(Block(4, 5, 9, 8, 0), Style("House_Paleo")), "hide");
            Assert.IsEmpty(Roof(Block(4, 5, 9, 8, 0), Style("House_Exotic")), "flat");
            Assert.IsEmpty(Roof(Block(4, 5, 9, 8, 0), Style("House_Chalco")), "hip");
        }

        [Test]
        public void Windows_sit_on_the_outer_face_of_the_back_and_sides_never_the_front_or_a_corner()
        {
            // 6 wide, 5 deep, front on the low-z edge (FrontNorth false).
            var plot = new RoofBlocks.Plot(4, 5, 6, 5, false, Style("House_Medieval"));
            var placed = new List<HouseKit.Placed>();
            HouseKit.PlaceWalls(plot, placed);

            int windows = 0, posts = 0;
            foreach (HouseKit.Placed p in placed)
            {
                Assert.Greater(p.Matrix.determinant, 0f, $"{p.Key} is mirrored");
                Vector3 at = p.Matrix.GetColumn(3);
                Assert.AreEqual(0f, at.y, 1e-5f, "dressing stands on the ground with the wall");
                if (p.Key == HouseKit.CornerPost) { posts++; continue; }
                Assert.AreEqual(HouseKit.WindowShutter, p.Key);
                windows++;
                Assert.Greater(at.z, 5.5f, "no window on the front wall");
                Vector3 outward = p.Matrix.MultiplyVector(Vector3.forward);
                // On the face: half the wall model out from the wall cell's centre, facing away from the house.
                Vector3 centre = new Vector3(4f + 3f, 0f, 5f + 2.5f);
                Assert.Greater(Vector3.Dot(outward, at - centre), 0f, "a window faces out of the house");
                float x = at.x - outward.x * HouseKit.WallFace, z = at.z - outward.z * HouseKit.WallFace;
                bool corner = (Mathf.Approximately(x, 4.5f) || Mathf.Approximately(x, 9.5f)) && (Mathf.Approximately(z, 5.5f) || Mathf.Approximately(z, 9.5f));
                Assert.IsFalse(corner, "no window at a corner");
            }
            Assert.AreEqual(4, posts);
            Assert.AreEqual(2 + 2 + 2, windows, "two on the back, two on each side");
        }
    }
}
