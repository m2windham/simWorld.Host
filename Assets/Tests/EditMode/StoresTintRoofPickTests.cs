using System.Collections.Generic;

using NUnit.Framework;

using SimWorld.Map.View;
using SimWorldHost.UI;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The 2026-11-25 storage round (core integ-r5 b8c1117): the seven era stores have art, a stuff-built wall's
    /// tint holds every metal inside a value and chroma band that renders as the metal under full sun, and a click
    /// on a roof meets the roof that is drawn (gable ridges stand up to 2.4 over the eaves), not a flat 1.3.
    /// </summary>
    public sealed class StoresTintRoofPickTests
    {
        private static readonly string[] Stores =
            { "Granary", "Storehouse", "Horreum", "TitheBarn", "Warehouse", "DistributionCentre", "AutomatedDepot" };

        private static readonly string[] Metals = { "Steel", "Iron", "Bronze", "Copper", "Tin" };

        // ---- the stores ----

        [Test]
        public void EveryStorageFormHasFourVariantsAndIsACoreThingDef()
        {
            CoreContentBootstrap.EnsureLoaded();
            VisualRegistry.Reload();
            foreach (string store in Stores)
            {
                Assert.IsNotNull(SimWorld.Defs.DefDatabase<SimWorld.Defs.ThingDef>.GetNamedSilentFail(store), store + " is a core ThingDef");
                Assert.AreEqual(4, VisualRegistry.VariantCount(store), store + " ships a..d");
            }
        }

        // ---- the stuff tint ----

        private static Color Toned(string stuff)
        {
            Assert.IsTrue(DefColors.TryPalette(MapRenderer.StuffSwatchFor(stuff), out Color swatch), stuff + " has a palette swatch");
            return MapRenderer.StuffTone(swatch.linear);
        }

        private static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        [Test]
        public void EveryStuffToneStaysInTheBandAndKeepsThePalettesHue()
        {
            foreach (string stuff in new[] { "Steel", "Iron", "Bronze", "Copper", "Tin", "BlocksGranite", "BlocksLimestone", "BlocksSandstone" })
            {
                Assert.IsTrue(DefColors.TryPalette(MapRenderer.StuffSwatchFor(stuff), out Color swatch));
                Color c = MapRenderer.StuffTone(swatch.linear);
                Assert.LessOrEqual(Mathf.Max(c.r, Mathf.Max(c.g, c.b)), MapRenderer.StuffMaxChannel + 1e-5f, stuff + " clips no channel");
                Assert.GreaterOrEqual(Lum(c), MapRenderer.StuffMinLuminance - 1e-5f, stuff + " is not black");
                Color.RGBToHSV(swatch.linear, out float hs, out float ss, out _);
                Color.RGBToHSV(c, out float ht, out float st, out _);
                if (ss > 0.05f) Assert.AreEqual(hs, ht, 0.01f, stuff + " keeps its swatch's hue");
                Assert.LessOrEqual(st, ss + 1e-4f, stuff + " is never more saturated than its swatch");
            }
        }

        [Test]
        public void EachMetalReadsAsItselfTinLightIronDarkCopperRedderThanBronze()
        {
            Color tin = Toned("Tin"), steel = Toned("Steel"), iron = Toned("Iron"), copper = Toned("Copper"), bronze = Toned("Bronze");
            Assert.Greater(Lum(tin), Lum(steel), "tin is the light grey metal");
            Assert.Greater(Lum(steel), Lum(iron), "iron is darker than steel");
            Assert.Less(Mathf.Max(tin.r, Mathf.Max(tin.g, tin.b)), 0.3f, "tin is not white (it clipped at 0.55 before)");
            Assert.Less(copper.g / copper.r, bronze.g / bronze.r, "copper is redder than bronze");
            foreach (string a in Metals)
                foreach (string b in Metals)
                    if (a != b) Assert.Greater(Vector4.Distance((Vector4)Toned(a), (Vector4)Toned(b)), 0.02f, $"{a} and {b} differ");
        }

        // ---- the roof pick ----

        private static readonly bool[] Natural = { false, true, false };
        private static readonly bool[] Earthen = { false, false, true };

        private static int[] Grid(int sizeX, int sizeZ, int minX, int minZ, int maxX, int maxZ, int roof)
        {
            var cells = new int[sizeX * sizeZ];
            for (int i = 0; i < cells.Length; i++) cells[i] = RoofLayer.Unroofed;
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                    cells[z * sizeX + x] = roof;
            return cells;
        }

        /// <summary>The highest point of <paramref name="mesh"/> straight above (x, z), or -1 where nothing is.</summary>
        private static float MeshTopAt(Mesh mesh, float x, float z)
        {
            Vector3[] v = mesh.vertices;
            float best = -1f;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                int[] t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                    float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(d) < 1e-8f) continue;   // upright face
                    float w0 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                    float w1 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                    float w2 = 1f - w0 - w1;
                    if (w0 < -1e-5f || w1 < -1e-5f || w2 < -1e-5f) continue;
                    best = Mathf.Max(best, w0 * a.y + w1 * b.y + w2 * c.y);
                }
            }
            return best;
        }

        private static IEnumerable<TestCaseData> Roofs()
        {
            // (palette entry, plot style): a thatch gable, an earthen hip, a stone town house's steep gable, a flat deck.
            yield return new TestCaseData(0, 0).SetName("RoofTopMatchesMesh_ConstructedGable");
            yield return new TestCaseData(2, 0).SetName("RoofTopMatchesMesh_EarthenHip");
            yield return new TestCaseData(0, RoofBlocks.StyleFor("House_Medieval")).SetName("RoofTopMatchesMesh_MedievalGable");
            yield return new TestCaseData(0, RoofBlocks.StyleFor("House_Classical")).SetName("RoofTopMatchesMesh_ClassicalHip");
            yield return new TestCaseData(0, RoofBlocks.StyleFor("House_Exotic")).SetName("RoofTopMatchesMesh_ExoticFlat");
        }

        [TestCaseSource(nameof(Roofs))]
        public void TheRoofTopThePickerUsesIsTheDrawnRoof(int palette, int style)
        {
            const int size = 20;
            int[] cells = Grid(size, size, 4, 5, 9, 8, palette);   // 6 wide, 4 deep
            List<RoofBlocks.Block> blocks = RoofBlocks.Find(size, size, cells, Natural);
            var plots = new List<RoofBlocks.Plot> { new RoofBlocks.Plot(4, 5, 6, 4, false, style) };
            Mesh mesh = RoofBlocks.BuildMesh(blocks, size, Natural.Length, Earthen, plots);
            RoofBlocks.Form form = RoofBlocks.FormOf(blocks[0], Earthen[palette], plots);
            try
            {
                for (float x = 3.85f; x <= 10.15f; x += 0.3f)
                    for (float z = 4.85f; z <= 9.15f; z += 0.3f)
                        Assert.AreEqual(MeshTopAt(mesh, x, z), RoofBlocks.TopAt(blocks[0], form, x, z), 2e-3f, $"at ({x}, {z})");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        private static Ray IsoRayThrough(Vector3 point)
        {
            Vector3 forward = Quaternion.Euler(IsoCamera.Pitch, IsoCamera.Yaw, 0f) * Vector3.forward;
            return new Ray(point - forward * IsoCamera.CameraDistance, forward);
        }

        /// <summary>The cell where a ray first meets the continuous roof surface (or the ground), stepped finely; the
        /// tolerance catches a ray that only grazes the ridge, which a click on a ridge cell's centre does.</summary>
        private static Vector2Int TruthCell(Ray ray, RoofBlocks.Block b, RoofBlocks.Form f, float top)
        {
            float t = (top + 0.1f - ray.origin.y) / ray.direction.y;
            for (int i = 0; i < 20000; i++, t += 0.002f)
            {
                Vector3 p = ray.GetPoint(t);
                if (p.y <= Mathf.Max(0f, RoofBlocks.TopAt(b, f, p.x, p.z)) + 0.01f) return new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z));
            }
            return new Vector2Int(-1, -1);
        }

        [Test]
        public void AClickOnATallRoofPicksTheCellUnderItWhereTheFlatRoofMissedByCells()
        {
            const int size = 40;
            int[] cells = Grid(size, size, 18, 18, 23, 22, 0);   // a 6 x 5 stone town house
            List<RoofBlocks.Block> blocks = RoofBlocks.Find(size, size, cells, Natural);
            RoofBlocks.Block b = blocks[0];
            var plots = new List<RoofBlocks.Plot> { new RoofBlocks.Plot(18, 18, 6, 5, false, RoofBlocks.StyleFor("House_Medieval")) };
            RoofBlocks.Form form = RoofBlocks.FormOf(b, false, plots);
            Assert.Greater(form.Eave + form.Rise, 3f, "Precondition: a steep gable, the ridge well over the old 2.0 ceiling.");

            var heights = new float[size * size];
            foreach (int c in b.Cells) heights[c] = RoofBlocks.TopAt(b, form, c % size + 0.5f, c / size + 0.5f);
            float top = form.Eave + form.Rise;

            int worstNew = 0, worstOld = 0;
            foreach (int c in b.Cells)
            {
                // Click on the drawn roof over the cell's centre, as a player does.
                float cx = c % size + 0.5f, cz = c / size + 0.5f;
                Ray ray = IsoRayThrough(new Vector3(cx, RoofBlocks.TopAt(b, form, cx, cz), cz));
                Vector2Int truth = TruthCell(ray, b, form, top);

                Assert.IsTrue(CellPicker.Pick(ray, size, size, (x, z) => heights[z * size + x], top, out Vector2Int picked));
                Assert.IsTrue(CellPicker.Pick(ray, size, size, (x, z) => b.Contains(x, z, size) ? 1.3f : 0f, out Vector2Int flat));
                worstNew = Mathf.Max(worstNew, Chebyshev(picked, truth));
                worstOld = Mathf.Max(worstOld, Chebyshev(flat, truth));
                Assert.IsTrue(b.Contains(picked.x, picked.y, size), $"a click on the roof at ({cx}, {cz}) stays on the house");
            }
            Assert.LessOrEqual(worstNew, 1, "the pick is the drawn roof's cell or its neighbour");
            Assert.GreaterOrEqual(worstOld, 2, "Precondition: the flat 1.3 roof missed by cells.");
        }

        private static int Chebyshev(Vector2Int a, Vector2Int b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));

        [Test]
        public void InAGameRoofedCellsStandAtTheirRoofAndTheSelectedHousesRoofIsLifted()
        {
            CoreContentBootstrap.EnsureLoaded();
            var world = new PanelTestWorld();
            Vector3Int? was = UiSelection.SelectedCell;
            try
            {
                world.StartedShell(out _);
                MapViewSnapshot s = MapViewSnapshot.Capture();
                float[] bare = CellPicker.HeightsOf(s, roofsShown: false);
                float[] roofed = CellPicker.HeightsOf(s, roofsShown: true);
                int roofCell = -1;
                for (int i = 0; i < roofed.Length && roofCell < 0; i++)
                    if (roofed[i] > bare[i] + 0.01f) roofCell = i;
                if (roofCell < 0) Assert.Inconclusive("No built roof on this map at the start.");
                Assert.GreaterOrEqual(roofed[roofCell], RoofBlocks.EaveFor(true), "a roofed cell stands at least at the eaves");

                // The roofed cell's own ground point: with its house selected the roof is lifted, so the ray goes down
                // to the walls and floor of that house, not onto the roof in front of the cell.
                int x = roofCell % s.SizeX, z = roofCell / s.SizeX;
                Ray ray = IsoRayThrough(new Vector3(x + 0.5f, 0f, z + 0.5f));
                UiSelection.SelectedCell = new Vector3Int(x, 0, z);
                CellPicker.Invalidate();
                Assert.IsTrue(CellPicker.TryCellAt(ray, null, out Vector2Int lifted));
                Assert.IsTrue(CellPicker.Pick(ray, s.SizeX, s.SizeZ, (cx, cz) => bare[cz * s.SizeX + cx], out Vector2Int bareCell));
                Assert.AreEqual(bareCell, lifted, "the selected house picks as if unroofed");
            }
            finally
            {
                UiSelection.SelectedCell = was;
                world.Dispose();
                CellPicker.Invalidate();
            }
        }
    }
}
