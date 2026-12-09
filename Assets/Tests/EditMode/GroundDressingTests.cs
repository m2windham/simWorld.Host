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
            float tMinX = float.MaxValue, tMaxX = float.MinValue, tMinZ = float.MaxValue, tMaxZ = float.MinValue;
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
                    tMinX = Mathf.Min(tMinX, Mathf.Min(q.A.x, q.D.x)); tMaxX = Mathf.Max(tMaxX, Mathf.Max(q.A.x, q.D.x));
                    tMinZ = Mathf.Min(tMinZ, Mathf.Min(q.A.z, q.D.z)); tMaxZ = Mathf.Max(tMaxZ, Mathf.Max(q.A.z, q.D.z));
                }
            }
            Assert.AreEqual(4, earth);
            Assert.AreEqual(4, table, "the table is four strips round the plinth");
            // The strips together run at least TableReach past the map on every side, past any view the camera
            // allows. (Each strip alone is narrower: the south and north ones only span the plinth.)
            Assert.That(-tMinX, Is.GreaterThanOrEqualTo(DioramaBase.TableReach), "the table runs past any view to the west");
            Assert.That(tMaxX - sx, Is.GreaterThanOrEqualTo(DioramaBase.TableReach), "to the east");
            Assert.That(-tMinZ, Is.GreaterThanOrEqualTo(DioramaBase.TableReach), "to the south");
            Assert.That(tMaxZ - sz, Is.GreaterThanOrEqualTo(DioramaBase.TableReach), "to the north");
        }

        /// <summary>No table under the map, where it would only ever be hidden but still cost its pixels.</summary>
        [Test]
        public void The_table_does_not_run_under_the_map()
        {
            const int sx = 50, sz = 30;
            foreach (DioramaBase.Quad q in DioramaBase.Quads(sx, sz))
            {
                if (q.Part != DioramaBase.Table) continue;
                float xa = Mathf.Min(q.A.x, q.D.x), xb = Mathf.Max(q.A.x, q.D.x);
                float za = Mathf.Min(q.A.z, q.D.z), zb = Mathf.Max(q.A.z, q.D.z);
                bool overlapsMap = xa < sx && xb > 0f && za < sz && zb > 0f;
                Assert.IsFalse(overlapsMap, $"table strip {xa}..{xb} x {za}..{zb} runs under the map");
            }
        }

        [Test]
        public void Every_piece_of_the_base_has_something_in_it()
        {
            Mesh[] pieces = DioramaBase.BuildPieces(40, 40);
            try
            {
                Assert.AreEqual(DioramaBase.PieceCount, pieces.Length);
                foreach (Mesh m in pieces) Assert.That(m.vertexCount, Is.GreaterThan(0), m.name);
            }
            finally
            {
                foreach (Mesh m in pieces) UnityEngine.Object.DestroyImmediate(m);
            }
        }

        /// <summary>
        /// Close up over the middle of the map the edge is off screen, so nothing of the base is drawn (the
        /// first version drew all of it at every zoom, about 0.55 ms a frame); zoomed out over a corner, it is.
        /// The camera is set as IsoCamera sets it: orthographic, 30 degrees down, 500 back.
        /// </summary>
        [Test]
        public void The_base_is_culled_close_up_and_drawn_at_the_edge()
        {
            var go = new GameObject("TestCamera");
            var diorama = new DioramaBase();
            try
            {
                Camera cam = go.AddComponent<Camera>();
                cam.orthographic = true;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = 2000f;
                cam.aspect = 16f / 9f;
                diorama.SetMap(200, 200);

                Aim(cam, new Vector3(100f, 0f, 100f), 6f);
                Assert.AreEqual(0, diorama.VisibleMask(cam), "close up over the middle, nothing of the base is in view");
                Aim(cam, new Vector3(100f, 0f, 100f), 12f);
                Assert.AreEqual(0, diorama.VisibleMask(cam), "nor at ViewSize 12");

                Aim(cam, new Vector3(5f, 0f, 5f), 60f);
                int mask = diorama.VisibleMask(cam);
                Assert.That(mask & (1 << DioramaBase.West), Is.Not.EqualTo(0), "over the south-west corner the west side shows");
                Assert.That(mask & (1 << DioramaBase.South), Is.Not.EqualTo(0), "and the south side");
                Assert.That(mask & (1 << DioramaBase.North), Is.EqualTo(0), "but not the far north side");
            }
            finally
            {
                diorama.Dispose();
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static void Aim(Camera cam, Vector3 pivot, float viewSize)
        {
            cam.orthographicSize = viewSize;
            Quaternion rot = Quaternion.Euler(30f, 0f, 0f);
            cam.transform.rotation = rot;
            cam.transform.position = pivot - rot * Vector3.forward * 500f;
        }

        [Test]
        public void Roofed_meadow_is_drawn_as_trodden_earth_and_grows_nothing()
        {
            byte[] kinds = { (byte)GroundKind.Grass, (byte)GroundKind.LushGrass, (byte)GroundKind.Marsh, (byte)GroundKind.Sand, (byte)GroundKind.Grass };
            bool[] roofed = { true, true, true, true, false };
            byte[] codes = GroundKinds.Compose(kinds, roofed);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(GroundKinds.IsIndoor(codes[i]), $"cell {i} is a roofed floor");
                Assert.AreEqual(GroundKind.Dirt, GroundKinds.KindOfCode(codes[i]), "trodden earth");
                Assert.IsFalse(GroundKinds.Grows((GroundKind)codes[i]), "no tufts under a roof");
            }
            Assert.AreEqual((byte)GroundKind.Sand, codes[3], "sand under a roof stays sand");
            Assert.AreEqual((byte)GroundKind.Grass, codes[4], "open meadow stays meadow");
            CollectionAssert.AreEqual(kinds, GroundKinds.Compose(kinds, null), "with no roofs the kinds pass through");
        }

        [Test]
        public void A_burning_campfire_puts_down_one_pool_of_light_round_it()
        {
            var glow = new NightGlow();
            try
            {
                Assert.AreEqual(0, glow.InstanceCount);
                glow.SetChunkSources(3, new List<Vector4> { NightGlow.Source(10.5f, 20.5f, NightGlow.RadiusFor("Campfire"), 77) });
                Assert.AreEqual(1, glow.InstanceCount);
                Matrix4x4 m = glow.InstanceMatrix(0);
                Vector3 at = m.GetColumn(3);
                Assert.AreEqual(10.5f, at.x, 1e-4);
                Assert.AreEqual(20.5f, at.z, 1e-4);
                Assert.AreEqual(NightGlow.RadiusFor("Campfire") * 2f, m.lossyScale.x, 1e-3, "the pool is as wide as the light reaches");
                glow.SetChunkSources(3, null);
                Assert.AreEqual(0, glow.InstanceCount, "put out, the pool goes");
            }
            finally
            {
                glow.Dispose();
            }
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
            Assert.AreEqual(0, UnityEditor.ShaderUtil.GetShaderMessageCount(shader), $"'{shaderName}' compiles with warnings.");
        }
    }
}
