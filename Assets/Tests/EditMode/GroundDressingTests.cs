using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The ground dressing (GroundDressing.cs and the files beside it): the ground kind each terrain is drawn
    /// as, the detail layers made in code, where grass tufts grow, the diorama base's shape and which things
    /// throw firelight. The look itself is judged on captures in the editor; this pins the rules under it.
    /// </summary>
    public sealed class GroundDressingTests
    {
        [TestCase("Soil", GroundKind.Grass)]
        [TestCase("SoilRich", GroundKind.LushGrass)]
        [TestCase("Sand", GroundKind.Sand)]
        [TestCase("Gravel", GroundKind.Gravel)]
        [TestCase("Mud", GroundKind.Mud)]
        [TestCase("MarshyTerrain", GroundKind.Marsh)]
        [TestCase("Marsh", GroundKind.Marsh)]
        [TestCase("Ice", GroundKind.Ice)]
        [TestCase("WaterShallow", GroundKind.Water)]
        [TestCase("WaterMovingChestDeep", GroundKind.Water)]
        [TestCase("StreetDirtPath", GroundKind.Dirt)]
        [TestCase("StreetStoneRoad", GroundKind.Paving)]
        [TestCase("StreetAncientAsphalt", GroundKind.Asphalt)]
        [TestCase("SoilSomethingNew", GroundKind.Grass)]
        [TestCase("SomethingUnknown", GroundKind.Dirt)]
        [TestCase(null, GroundKind.Dirt)]
        public void Each_terrain_is_drawn_as_the_ground_it_is_made_of(string defName, GroundKind expected)
        {
            Assert.AreEqual(expected, GroundKinds.KindOf(defName));
        }

        [Test]
        public void Only_meadow_and_marsh_grow_tufts()
        {
            foreach (GroundKind k in Enum.GetValues(typeof(GroundKind)))
                Assert.AreEqual(k == GroundKind.Grass || k == GroundKind.LushGrass || k == GroundKind.Marsh,
                    GroundKinds.Grows(k), k.ToString());
            Assert.AreEqual(Enum.GetValues(typeof(GroundKind)).Length, GroundKinds.Count, "one detail layer per kind");
        }

        [Test]
        public void CellKinds_reads_each_cell_through_the_palette_and_reuses_a_buffer_of_the_right_size()
        {
            var palette = new List<string> { "Soil", "WaterDeep", "StreetStoneRoad" };
            var cells = new List<int> { 0, 1, 2, 2, 1, 0 };
            byte[] kinds = GroundKinds.CellKinds(palette, cells);
            CollectionAssert.AreEqual(new byte[] { 1, 0, 9, 9, 0, 1 }, kinds);
            byte[] again = GroundKinds.CellKinds(palette, cells, kinds);
            Assert.AreSame(kinds, again);
        }

        [Test]
        public void A_detail_layer_is_the_same_bytes_every_time()
        {
            CollectionAssert.AreEqual(GroundDetailTextures.BuildLayer(GroundKind.Gravel), GroundDetailTextures.BuildLayer(GroundKind.Gravel));
        }

        [Test]
        public void Water_has_no_surface_detail_so_its_own_shader_alone_draws_it()
        {
            byte[] water = GroundDetailTextures.BuildLayer(GroundKind.Water);
            for (int i = 0; i < water.Length; i += 4)
                Assert.That(water[i], Is.InRange(126, 130), "water's value stays neutral");
        }

        /// <summary>
        /// The detail only adds light and dark; it must not brighten or darken a kind of ground as a whole, or
        /// it would change the palette colour the art direction picked (AGENTS.md section 3).
        /// </summary>
        [Test]
        public void Every_layer_averages_close_to_neutral_and_has_texture()
        {
            foreach (GroundKind k in Enum.GetValues(typeof(GroundKind)))
            {
                if (k == GroundKind.Water) continue;
                byte[] layer = GroundDetailTextures.BuildLayer(k);
                double sum = 0, sumSq = 0;
                int n = layer.Length / 4;
                for (int i = 0; i < layer.Length; i += 4) { sum += layer[i]; sumSq += layer[i] * (double)layer[i]; }
                double mean = sum / n, sd = Math.Sqrt(Math.Max(0, sumSq / n - mean * mean));
                Assert.That(mean, Is.InRange(100.0, 150.0), $"{k}: mean value {mean:0.0}");
                Assert.That(sd, Is.GreaterThan(4.0), $"{k}: a layer with no variation adds nothing");
            }
        }

        /// <summary>
        /// A layer tiles: the texel past its right edge is its left edge. So the step across the seam is no
        /// bigger than a step between neighbouring texels anywhere else.
        /// </summary>
        [Test]
        public void Every_layer_tiles_without_a_seam()
        {
            int s = GroundDetailTextures.Size;
            foreach (GroundKind k in Enum.GetValues(typeof(GroundKind)))
            {
                byte[] layer = GroundDetailTextures.BuildLayer(k);
                double seamX = 0, seamY = 0, inner = 0;
                for (int i = 0; i < s; i++)
                {
                    seamX += Math.Abs(layer[(i * s + s - 1) * 4] - layer[(i * s) * 4]);
                    seamY += Math.Abs(layer[((s - 1) * s + i) * 4] - layer[i * 4]);
                    inner += Math.Abs(layer[(i * s + s / 2) * 4] - layer[(i * s + s / 2 - 1) * 4]);
                }
                double limit = inner * 2.5 + s * 2.0;
                Assert.That(seamX, Is.LessThanOrEqualTo(limit), $"{k}: a seam down the tile's side");
                Assert.That(seamY, Is.LessThanOrEqualTo(limit), $"{k}: a seam across the tile's top");
            }
        }

        [Test]
        public void Tufts_are_the_same_on_every_run_and_stay_inside_their_cell()
        {
            var a = new List<TuftSpot>();
            var b = new List<TuftSpot>();
            for (int z = 0; z < 40; z++)
                for (int x = 0; x < 40; x++)
                {
                    TuftPlacement.Place(x, z, GroundKind.Grass, a);
                    TuftPlacement.Place(x, z, GroundKind.Grass, b);
                }
            Assert.AreEqual(a.Count, b.Count);
            Assert.That(a.Count, Is.GreaterThan(0));
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].X, b[i].X);
                Assert.AreEqual(a[i].Z, b[i].Z);
                Assert.AreEqual(a[i].Yaw, b[i].Yaw);
            }

            var one = new List<TuftSpot>();
            TuftPlacement.Place(7, 11, GroundKind.LushGrass, one);
            foreach (TuftSpot t in one)
            {
                Assert.That(t.X, Is.InRange(7f, 8f));
                Assert.That(t.Z, Is.InRange(11f, 12f));
            }
        }

        /// <summary>Real grass grows in clumps: across a meadow some cells are bare and some thick.</summary>
        [Test]
        public void A_meadow_has_bare_cells_and_thick_ones_and_lush_ground_is_thicker()
        {
            int bare = 0, thick = 0, grass = 0, lush = 0;
            for (int z = 0; z < 60; z++)
                for (int x = 0; x < 60; x++)
                {
                    int n = TuftPlacement.CountFor(x, z, GroundKind.Grass);
                    Assert.That(n, Is.InRange(0, TuftPlacement.MaxPerCell));
                    if (n == 0) bare++;
                    if (n == 2) thick++;
                    grass += n;
                    lush += TuftPlacement.CountFor(x, z, GroundKind.LushGrass);
                }
            Assert.That(bare, Is.GreaterThan(0), "no bare cells");
            Assert.That(thick, Is.GreaterThan(0), "no thick cells");
            Assert.That(lush, Is.GreaterThan(grass), "rich soil grows more");
        }

        [TestCase(GroundKind.Sand)]
        [TestCase(GroundKind.Water)]
        [TestCase(GroundKind.Paving)]
        [TestCase(GroundKind.Mud)]
        public void Nothing_grows_on_ground_that_is_not_meadow_or_marsh(GroundKind kind)
        {
            var spots = new List<TuftSpot>();
            for (int z = 0; z < 20; z++)
                for (int x = 0; x < 20; x++)
                    TuftPlacement.Place(x, z, kind, spots);
            Assert.AreEqual(0, spots.Count);
        }

        [Test]
        public void Reeds_stand_taller_than_grass()
        {
            var grass = new List<TuftSpot>();
            var reeds = new List<TuftSpot>();
            for (int z = 0; z < 30; z++)
                for (int x = 0; x < 30; x++)
                {
                    TuftPlacement.Place(x, z, GroundKind.Grass, grass);
                    TuftPlacement.Place(x, z, GroundKind.Marsh, reeds);
                }
            float tallestGrass = 0f, shortestReed = float.MaxValue;
            foreach (TuftSpot t in grass) tallestGrass = Math.Max(tallestGrass, t.Height);
            foreach (TuftSpot t in reeds) shortestReed = Math.Min(shortestReed, t.Height);
            Assert.That(reeds.Count, Is.GreaterThan(0));
            Assert.That(shortestReed, Is.GreaterThan(tallestGrass));
        }

        [Test]
        public void Tufts_fade_out_between_the_close_zooms_and_the_district_band()
        {
            Assert.AreEqual(1f, GrassTufts.FadeAt(6f));
            Assert.AreEqual(1f, GrassTufts.FadeAt(GrassTufts.FadeStartViewSize));
            Assert.AreEqual(0f, GrassTufts.FadeAt(GrassTufts.FadeEndViewSize));
            Assert.AreEqual(0f, GrassTufts.FadeAt(60f));
            float mid = GrassTufts.FadeAt((GrassTufts.FadeStartViewSize + GrassTufts.FadeEndViewSize) * 0.5f);
            Assert.That(mid, Is.InRange(0.4f, 0.6f));
        }

        [Test]
        public void Grass_does_not_grow_through_buildings_plants_or_building_sites()
        {
            Assert.IsTrue(GrassTufts.Blocks(SimWorld.Defs.ThingCategory.Building));
            Assert.IsTrue(GrassTufts.Blocks(SimWorld.Defs.ThingCategory.Plant));
            Assert.IsTrue(GrassTufts.Blocks(SimWorld.Defs.ThingCategory.Blueprint));
            Assert.IsTrue(GrassTufts.Blocks(SimWorld.Defs.ThingCategory.Frame));
            Assert.IsFalse(GrassTufts.Blocks(SimWorld.Defs.ThingCategory.Item));
            Assert.IsFalse(GrassTufts.Blocks(SimWorld.Defs.ThingCategory.Pawn));
            Assert.IsFalse(GrassTufts.Blocks(SimWorld.Defs.ThingCategory.Filth));
        }

        [Test]
        public void The_diorama_base_wraps_the_map_and_every_face_points_out_or_up()
        {
            const int sx = 50, sz = 30;
            List<DioramaBase.Quad> quads = DioramaBase.Quads(sx, sz);
            int earth = 0, table = 0;
            foreach (DioramaBase.Quad q in quads)
            {
                Vector3 plane = Vector3.Cross(q.C - q.A, q.B - q.A).normalized;
                Assert.AreEqual(1f, Mathf.Abs(Vector3.Dot(plane, q.Normal)), 1e-4, "a quad's normal is square to its face, so the mesh can wind it to face out");
                if (q.Part == DioramaBase.Earth)
                {
                    earth++;
                    Assert.AreEqual(0f, Mathf.Max(q.C.y, q.D.y), 1e-5, "the cut starts at the ground");
                    Assert.AreEqual(-DioramaBase.EarthDepth, Mathf.Min(q.A.y, q.B.y), 1e-5, "and goes down to the plinth");
                    Vector3 mid = (q.A + q.B + q.C + q.D) * 0.25f;
                    Vector3 centre = new Vector3(sx * 0.5f, mid.y, sz * 0.5f);
                    Assert.That(Vector3.Dot(q.Normal, mid - centre), Is.GreaterThan(0f), "an earth face looks away from the map");
                }
                if (q.Part == DioramaBase.Table)
                {
                    table++;
                    Assert.AreEqual(DioramaBase.TableY, q.A.y, 1e-5);
                    Assert.That(q.B.x - q.A.x, Is.GreaterThan(1000f), "the table runs past any view");
                }
            }
            Assert.AreEqual(4, earth);
            Assert.AreEqual(1, table);
        }

        [TestCase("Campfire", true)]
        [TestCase("Fire", true)]
        [TestCase("Smithy", true)]
        [TestCase("Bloomery", true)]
        [TestCase("SmeltingFurnace", true)]
        [TestCase("FueledStove", true)]
        [TestCase("WoodFiredGenerator", true)]
        [TestCase("Heater", false)]
        [TestCase("Wall", false)]
        public void Only_what_burns_throws_firelight(string defName, bool glows)
        {
            Assert.AreEqual(glows, NightGlow.RadiusFor(defName) > 0f);
        }

        [Test]
        public void A_campfire_lights_more_ground_than_a_stove()
        {
            Assert.That(NightGlow.RadiusFor("Campfire"), Is.GreaterThan(NightGlow.RadiusFor("FueledStove")));
        }

        [Test]
        public void Firelight_shows_at_night_and_not_in_the_afternoon()
        {
            Assert.AreEqual(0f, NightGlow.DarknessAt(TimeOfDay.BaselineHour), 1e-5, "the baseline afternoon has none");
            Assert.AreEqual(0f, NightGlow.DarknessAt(12f), 1e-5);
            Assert.That(NightGlow.DarknessAt(23f), Is.GreaterThan(0.8f));
            Assert.That(NightGlow.DarknessAt(2f), Is.GreaterThan(0.8f));
            Assert.That(NightGlow.DarknessAt(19f), Is.InRange(0.3f, 1f), "dusk brings it in");
            Assert.AreEqual(0f, NightGlow.Darkness(null), "with no clock the look is unchanged");
        }

        [TestCase(GrassTufts.ShaderName)]
        [TestCase(DioramaBase.ShaderName)]
        [TestCase(NightGlow.ShaderName)]
        [TestCase("SimWorld/FidelityTerrain")]
        public void Ground_shaders_are_found_by_name_and_compile(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            Assert.IsNotNull(shader, $"'{shaderName}' was not found.");
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(shader), $"'{shaderName}' has compile errors.");
        }
    }
}
