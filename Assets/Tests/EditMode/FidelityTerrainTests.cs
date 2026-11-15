using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.Things;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The logic behind the fidelity ground in <see cref="MapRenderer"/>: the terrain class FidelityTerrain
    /// reads from the cell texture's alpha, what darkens the ground, and the blur that spreads it. The
    /// pixels are judged on captures (docs/NOW.md, "Fidelity lane"); this pins the rules.
    /// </summary>
    public sealed class FidelityTerrainTests
    {
        [TestCase("WaterShallow", 0)]
        [TestCase("WaterMovingChestDeep", 0)]
        [TestCase("Soil", 255)]
        [TestCase("SoilRich", 255)]
        [TestCase("MarshyTerrain", 255)]
        [TestCase("Sand", 128)]
        [TestCase("Gravel", 128)]
        [TestCase("StreetDirtPath", 128)]
        [TestCase(null, 128)]
        public void TerrainClass_sorts_ground_into_water_bare_and_vegetated(string defName, int expected)
        {
            Assert.AreEqual(expected, MapRenderer.TerrainClass(defName));
        }

        [Test]
        public void A_grown_tree_darkens_fully_a_bush_a_little_and_items_floors_and_filth_not_at_all()
        {
            Assert.AreEqual(1f, MapRenderer.OcclusionWeight(ThingCategory.Plant, AltitudeLayer.Building, "Plant_TreePoplar", 1f), 1e-5);
            Assert.AreEqual(0.25f, MapRenderer.OcclusionWeight(ThingCategory.Plant, AltitudeLayer.Building, "Plant_TreePoplar", 0f), 1e-5);
            Assert.AreEqual(0.25f, MapRenderer.OcclusionWeight(ThingCategory.Plant, AltitudeLayer.Building, "WildPlant", 1f), 1e-5);
            Assert.AreEqual(0.9f, MapRenderer.OcclusionWeight(ThingCategory.Building, AltitudeLayer.Building, "Wall", 0f), 1e-5);
            Assert.AreEqual(0f, MapRenderer.OcclusionWeight(ThingCategory.Building, AltitudeLayer.Floor, "Floor", 0f));
            Assert.AreEqual(0f, MapRenderer.OcclusionWeight(ThingCategory.Item, AltitudeLayer.Item, "WoodLog", 0f));
            Assert.AreEqual(0f, MapRenderer.OcclusionWeight(ThingCategory.Filth, AltitudeLayer.Filth, "Filth_Dirt", 0f));
        }

        [Test]
        public void BlurAxis_spreads_one_cell_to_its_neighbours_and_keeps_the_total_inside_the_map()
        {
            // A 5x3 map with one lit cell in the middle row.
            const int w = 5, h = 3;
            var src = new float[w * h];
            src[1 * w + 2] = 1f;
            var rows = new float[w * h];
            var both = new float[w * h];
            MapRenderer.BlurAxis(src, rows, w, 1, w);
            MapRenderer.BlurAxis(rows, both, w, w, h);

            Assert.AreEqual(0.25f, both[1 * w + 2], 1e-6, "centre: 1/2 along each axis");
            Assert.AreEqual(0.125f, both[1 * w + 1], 1e-6, "row neighbour");
            Assert.AreEqual(0.125f, both[0 * w + 2], 1e-6, "column neighbour");
            Assert.AreEqual(0.0625f, both[0 * w + 1], 1e-6, "diagonal");
            Assert.AreEqual(0f, both[1 * w + 4], 1e-6, "two cells away along a row");
            float total = 0f;
            foreach (float v in both) total += v;
            Assert.AreEqual(1f, total, 1e-5, "a blur moves darkness around, it does not add any");
        }

        [Test]
        public void BlurAxis_does_not_wrap_rows_into_each_other()
        {
            const int w = 4, h = 2;
            var src = new float[w * h];
            src[w - 1] = 1f;   // last cell of row 0
            var dst = new float[w * h];
            MapRenderer.BlurAxis(src, dst, w, 1, w);
            Assert.AreEqual(0f, dst[w], "row 1's first cell must not see row 0's last");
        }

        [Test]
        public void The_ground_noise_wraps_without_a_seam_and_spans_most_of_its_range()
        {
            Texture2D tex = MapRenderer.BuildNoiseTexture();
            try
            {
                Assert.AreEqual(TextureWrapMode.Repeat, tex.wrapMode);
                Assert.Greater(tex.mipmapCount, 1, "Mipmapped, so far zooms average the fine noise instead of aliasing.");
                int p = MapRenderer.NoisePeriod;
                for (int seed = 0; seed < 3; seed++)
                    for (float t = 0f; t < p; t += 0.37f)
                    {
                        Assert.AreEqual(MapRenderer.TileNoise(0f, t, p, seed), MapRenderer.TileNoise(p, t, p, seed), 1e-5f);
                        Assert.AreEqual(MapRenderer.TileNoise(t, 0f, p, seed), MapRenderer.TileNoise(t, p, p, seed), 1e-5f);
                    }
                byte lo = 255, hi = 0;
                foreach (Color32 c in tex.GetPixels32()) { if (c.r < lo) lo = c.r; if (c.r > hi) hi = c.r; }
                Assert.Less(lo, 40);
                Assert.Greater(hi, 215);
            }
            finally { Object.DestroyImmediate(tex); }
        }

        [Test]
        public void The_fidelity_terrain_shader_resolves_by_name_and_compiles()
        {
            Shader shader = Shader.Find("SimWorld/FidelityTerrain");
            Assert.IsNotNull(shader, "MapRenderer would fall back to the old URP Lit ground.");
            Assert.IsTrue(shader.isSupported);
            Assert.AreEqual(0, UnityEditor.ShaderUtil.GetShaderMessageCount(shader));
        }
    }
}
