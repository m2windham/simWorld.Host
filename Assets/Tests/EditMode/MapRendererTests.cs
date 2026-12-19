using System;
using System.Collections.Generic;
using System.Reflection;

using NUnit.Framework;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Map.View;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Covers the parts of the renderer that are logic rather than pixels: the colour policy, the quad it
    /// draws terrain on, and — structurally — that nothing from the core leaks across the seam into it.
    /// Runs in EditMode; none of it needs a scene, a camera or a game.
    /// </summary>
    public sealed class MapRendererTests
    {
        // The colour tests pin the hashed fallback; the palette has its own tests in DefColorsPaletteTests.
        [SetUp] public void SetUp() => DefColors.LoadPaletteJson(null);
        [TearDown] public void TearDown() => DefColors.ReloadPalette();

        // ---------------------------------------------------------------- colour: stability

        /// <summary>
        /// The whole point of not using <c>string.GetHashCode</c>. Reimplemented here rather than compared
        /// against a magic number, so the test pins the algorithm and not a value nobody can source.
        /// </summary>
        [Test]
        public void HashIsFnv1a()
        {
            foreach (string s in new[] { "Sandstone", "Soil", "WaterShallow", "", "a", "Plant_Berry" })
            {
                uint expected = 2166136261u;
                unchecked
                {
                    for (int i = 0; i < s.Length; i++)
                    {
                        expected ^= s[i];
                        expected *= 16777619u;
                    }
                }

                Assert.AreEqual(expected, DefColors.Hash(s), $"FNV-1a mismatch for '{s}'");
            }
        }

        [Test]
        public void SameDefNameIsAlwaysTheSameColour()
        {
            Color first = DefColors.For("Sandstone");
            for (int i = 0; i < 50; i++)
            {
                Assert.AreEqual(first, DefColors.For("Sandstone"),
                    "A rock that changes colour between calls would change it between sessions too.");
            }
        }

        [Test]
        public void MissingDefNameIsTheReservedColour()
        {
            Assert.AreEqual(DefColors.Missing, DefColors.For(null));
            Assert.AreEqual(DefColors.Missing, DefColors.For(string.Empty));
        }

        // ---------------------------------------------------------------- colour: families

        [Test]
        public void WaterIsBlueSoilIsBrownPlantsAreGreen()
        {
            AssertHueNear("WaterShallow", 0.56f);
            AssertHueNear("WaterDeep", 0.56f);
            AssertHueNear("Soil", 0.07f);
            AssertHueNear("SoilRich", 0.07f);
            AssertHueNear("WildPlant", 0.28f);
            AssertHueNear("Plant_Berry", 0.28f);
        }

        /// <summary>
        /// The ordering trap the family table is written around: "Sandstone" contains both "stone" and
        /// "sand", and it is stone. Stone is near-grey, sand is not, so saturation tells them apart without
        /// asserting a colour literal.
        /// </summary>
        [Test]
        public void SandstoneIsStoneRatherThanSand()
        {
            float stoneSat = Saturation("Sandstone");
            float sandSat = Saturation("SandBeach");

            Assert.Less(stoneSat, 0.20f, "Stone should come out near-grey.");
            Assert.Greater(sandSat, 0.20f, "Sand should keep its colour.");
            Assert.Less(stoneSat, sandSat);
        }

        [Test]
        public void ChunkGraniteIsStoneToo()
        {
            Assert.Less(Saturation("ChunkGranite"), 0.20f);
            Assert.Less(Saturation("ChunkLimestone"), 0.20f);
        }

        [Test]
        public void TwoDefsInOneFamilyStillReadApart()
        {
            // The family sets the hue; the hash still has to move something, or every soil is one colour.
            Assert.AreNotEqual(DefColors.For("Soil"), DefColors.For("SoilRich"));
            Assert.AreNotEqual(DefColors.For("WildPlant"), DefColors.For("Plant_Berry"));
        }

        [Test]
        public void ADefNameInNoFamilyStillGetsAColour()
        {
            // Falls through to the hash, which has to stay good on its own rather than be a path nobody
            // looks at — a content pack whose stone def is not spelled "stone" lands here.
            Color c = DefColors.For("Zzyzx_Peculiar_Widget");
            Assert.AreNotEqual(DefColors.Missing, c);

            float h, s, v;
            Color.RGBToHSV(c, out h, out s, out v);
            Assert.Greater(v, 0.3f, "Nothing should come out black.");
            Assert.Greater(s, 0.2f, "An unfamilied def should still be distinguishable.");
        }

        // ---------------------------------------------------------------- the ground quad

        /// <summary>
        /// Wound both ways on purpose. The bug this removes is the tedious one: a quad that is simply
        /// invisible because its winding faced away from a camera that never rotates.
        /// </summary>
        [Test]
        public void GroundQuadIsDoubleSided()
        {
            Mesh mesh = MapRenderer.BuildUnitQuadDoubleSided();
            try
            {
                Assert.AreEqual(4, mesh.vertexCount, "Four corners is all a quad needs.");

                int[] tris = mesh.triangles;
                Assert.AreEqual(12, tris.Length, "Two triangles, each wound both ways.");

                // Every front-facing triangle must appear reversed among the back-facing ones.
                var front = new List<int[]> { new[] { tris[0], tris[1], tris[2] }, new[] { tris[3], tris[4], tris[5] } };
                var back = new List<int[]> { new[] { tris[6], tris[7], tris[8] }, new[] { tris[9], tris[10], tris[11] } };

                foreach (int[] f in front)
                {
                    bool mirrored = false;
                    foreach (int[] b in back)
                    {
                        if (SameTriangleOppositeWinding(f, b)) { mirrored = true; break; }
                    }
                    Assert.IsTrue(mirrored, $"Triangle ({f[0]},{f[1]},{f[2]}) has no reversed twin.");
                }

                Assert.AreEqual(new Vector3(1f, 0f, 1f), mesh.bounds.size,
                    "A unit quad in XZ, so one matrix scales it to any map size.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        // ---------------------------------------------------------------- chunk culling

        /// <summary>
        /// The culling predicate the renderer runs every frame, against a camera framed like the game's:
        /// orthographic, looking straight down at the origin, ten units half-height. A chunk under it is
        /// drawn; a chunk a hundred cells away is not.
        /// </summary>
        [Test]
        public void ChunkOutsideTheFrustumIsCulledAndOneUnderTheCameraIsKept()
        {
            var go = new GameObject("MapRendererTests.Camera");
            try
            {
                Camera cam = go.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 10f;
                cam.aspect = 1f;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = 100f;
                go.transform.SetPositionAndRotation(new Vector3(0f, 20f, 0f), Quaternion.Euler(90f, 0f, 0f));

                var planes = new Plane[6];
                GeometryUtility.CalculateFrustumPlanes(cam, planes);

                Assert.IsTrue(GeometryUtility.TestPlanesAABB(planes, MapRenderer.ChunkBounds(0, 0, 32, 32)),
                    "The chunk at the origin is under the camera and must draw.");
                Assert.IsFalse(GeometryUtility.TestPlanesAABB(planes, MapRenderer.ChunkBounds(96, 96, 32, 32)),
                    "A chunk a hundred cells away must be culled.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ---------------------------------------------------------------- construction, growth, selection

        /// <summary>A frame rises as it is built: a quarter of its height when unstarted, full at 1, and
        /// never lower at more progress. Out-of-range progress clamps rather than inverting or overshooting.</summary>
        [Test]
        public void FrameHeightRisesMonotonicallyFromAQuarterToFull()
        {
            Assert.AreEqual(0.25f, MapRenderer.FrameHeightScale(0f), 1e-6f);
            Assert.AreEqual(1f, MapRenderer.FrameHeightScale(1f), 1e-6f);
            Assert.AreEqual(0.25f, MapRenderer.FrameHeightScale(-1f), 1e-6f);
            Assert.AreEqual(1f, MapRenderer.FrameHeightScale(2f), 1e-6f);

            float previous = MapRenderer.FrameHeightScale(0f);
            for (int step = 1; step <= 20; step++)   // the 5% steps deltas deliver progress in
            {
                float h = MapRenderer.FrameHeightScale(step / 20f);
                Assert.GreaterOrEqual(h, previous, $"Frame height fell at progress {step / 20f:F2}.");
                previous = h;
            }
        }

        [TestCase(-1f, 0)]      // not a plant at all; never reaches the signature, but must not throw
        [TestCase(0f, 0)]
        [TestCase(0.2499f, 0)]
        [TestCase(0.25f, 1)]
        [TestCase(0.5999f, 1)]
        [TestCase(0.60f, 2)]
        [TestCase(1f, 2)]
        public void GrowthStageBucketsAtTwentyFiveAndSixtyPercent(float growth, int stage)
        {
            Assert.AreEqual(stage, MapRenderer.GrowthStage(growth));
        }

        /// <summary>No selection, no tile. The draw itself needs a camera; the decision it makes does not.</summary>
        [Test]
        public void SelectionTileIsOnlyPlacedWhenACellIsSelected()
        {
            Matrix4x4 m;
            Assert.IsFalse(MapRenderer.SelectionMatrix(null, out m), "Nothing selected must draw nothing.");

            Assert.IsTrue(MapRenderer.SelectionMatrix(new Vector3Int(7, 0, 3), out m));
            Vector3 at = m.GetColumn(3);
            Assert.AreEqual(7f, at.x, 1e-6f, "The tile sits on the selected cell's x.");
            Assert.AreEqual(3f, at.z, 1e-6f, "The tile sits on the selected cell's z.");
            Assert.Greater(at.y, 0f, "The tile floats just above the ground, not in it.");
            Assert.Less(at.y, 0.1f, "The tile hugs the ground; anything on the cell should still occlude it.");
        }

        /// <summary>Rot4 0..3 is North, East, South, West: the model's +Z forward turns to +Z, +X, -Z, -X.</summary>
        [TestCase(0, 0f, 1f)]
        [TestCase(1, 1f, 0f)]
        [TestCase(2, 0f, -1f)]
        [TestCase(3, -1f, 0f)]
        public void GhostMatrixSitsAtCellCentreAndTurnsByRot(int rot, float fx, float fz)
        {
            Matrix4x4 m = MapRenderer.GhostMatrix(new Vector3Int(100, 0, 40), rot);

            Vector3 at = m.GetColumn(3);
            Assert.AreEqual(100.5f, at.x, 1e-5f);
            Assert.AreEqual(0f, at.y, 1e-5f);
            Assert.AreEqual(40.5f, at.z, 1e-5f);

            Vector3 forward = m.MultiplyVector(Vector3.forward);
            Assert.AreEqual(fx, forward.x, 1e-5f);
            Assert.AreEqual(fz, forward.z, 1e-5f);
        }

        /// <summary>Nothing pending, nothing drawn; a pending placement draws at GhostMatrix.</summary>
        [Test]
        public void GhostIsOnlyPlacedWhenAPlacementIsPending()
        {
            Matrix4x4 m;
            Assert.IsFalse(MapRenderer.GhostPlacement(null, out m), "No pending placement must draw nothing.");
            Assert.IsFalse(MapRenderer.GhostPlacement((new Vector3Int(1, 0, 1), 0, ""), out m), "No defName, no ghost.");

            Assert.IsTrue(MapRenderer.GhostPlacement((new Vector3Int(5, 0, 6), 1, "Bed"), out m));
            Assert.AreEqual(MapRenderer.GhostMatrix(new Vector3Int(5, 0, 6), 1), m);
        }

        // ---------------------------------------------------------------- the lookup from key to art

        /// <summary>
        /// Drives the renderer's own path from a defName to what it draws, not <see cref="VisualRegistry"/>
        /// directly. The defect this pins: the batch key is the variant prefab's name, which the registry
        /// (keyed by defName) cannot resolve, so every rock fell back to the cube — and the single-variant
        /// models that did resolve drew their first MeshFilter, which is the collision hull.
        /// </summary>
        [Test]
        public void VariantModelsDrawTheirOwnMeshWithThePaletteMaterial()
        {
            VisualRegistry.Reload();
            string defName = FirstWithVariants("Granite", "Sandstone", "Limestone");
            if (defName == null) Assert.Ignore("No multi-variant rock art imported; the fallback path covers this case.");

            var go = new GameObject("MapRendererTests");
            try
            {
                MapRenderer renderer = go.AddComponent<MapRenderer>();
                var meshes = new HashSet<Mesh>();

                for (int thingId = 0; thingId < 8; thingId++)
                {
                    string key = (string)Invoke(renderer, "BatchKeyFor", defName, thingId);
                    Mesh mesh = (Mesh)Invoke(renderer, "MeshFor", key);
                    AssertIsVisualMesh(mesh, key);
                    meshes.Add(mesh);

                    var mat = (Material)Invoke(renderer, "MaterialFor", key);
                    if (mesh.uv.Length == 0 && mesh.colors32.Length > 0)
                    {
                        // Vertex colour and no UVs (the rocks since the 2026-12-06 art pass): the one shared material
                        // that draws a mesh in its own colours (CLAUDE.md §0).
                        Assert.AreEqual("M_VertexColour", mat.name, $"'{key}' should share M_VertexColour, not a flat colour.");
                    }
                    else
                    {
                        Texture baseMap = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
                        Assert.IsNotNull(baseMap, $"'{key}' should draw with the shared palette material, not a flat colour.");
                        Assert.AreEqual("Palette", baseMap.name, $"'{key}' should sample the palette atlas.");
                    }
                    Assert.IsTrue(mat.enableInstancing, $"'{key}' material must instance; the renderer draws ~13,000 at once.");
                }

                Assert.Greater(meshes.Count, 1, $"every {defName} thing id drew the same mesh; variants are not batching apart");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SingleVariantModelDrawsItsVisualMeshNotItsHull()
        {
            VisualRegistry.Reload();
            if (VisualRegistry.VariantCount("Wall") == 0) Assert.Ignore("No Wall art imported; the fallback path covers this case.");

            var go = new GameObject("MapRendererTests");
            try
            {
                MapRenderer renderer = go.AddComponent<MapRenderer>();
                string key = (string)Invoke(renderer, "BatchKeyFor", "Wall", 0);
                AssertIsVisualMesh((Mesh)Invoke(renderer, "MeshFor", key), key);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// A pawn draws through the same path a thing does once its race has art: the visual mesh, never the
        /// hull or the cube, with the shared palette material.
        /// </summary>
        [Test]
        public void HumanPawnModelDrawsItsVisualMeshWithThePaletteMaterial()
        {
            VisualRegistry.Reload();
            if (VisualRegistry.VariantCount("Human") == 0) Assert.Ignore("No Human art yet; pawns draw as capsules");

            var go = new GameObject("MapRendererTests");
            try
            {
                MapRenderer renderer = go.AddComponent<MapRenderer>();
                for (int pawnId = 0; pawnId < 8; pawnId++)
                {
                    string key = (string)Invoke(renderer, "BatchKeyFor", "Human", pawnId);
                    AssertIsVisualMesh((Mesh)Invoke(renderer, "MeshFor", key), key);

                    var mat = (Material)Invoke(renderer, "MaterialFor", key);
                    Texture baseMap = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
                    Assert.IsNotNull(baseMap, $"'{key}' should draw with the shared palette material, not a flat colour.");
                    Assert.AreEqual("Palette", baseMap.name, $"'{key}' should sample the palette atlas.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        /// <summary>A race with no art has no model key, so it keeps drawing the capsule, which must exist.</summary>
        [Test]
        public void PawnWithNoArtStaysACapsule()
        {
            var go = new GameObject("MapRendererTests");
            try
            {
                MapRenderer renderer = go.AddComponent<MapRenderer>();
                Assert.IsNull(Invoke(renderer, "ModelKeyFor", "Zzyzx_NoSuchRace", 0),
                    "A race with no art must not get a model key.");

                MethodInfo builtin = typeof(MapRenderer).GetMethod("BuiltinMesh", BindingFlags.Static | BindingFlags.NonPublic);
                Assert.IsNotNull(builtin, "MapRenderer.BuiltinMesh is where the capsule comes from; rename it here too.");
                Assert.IsNotNull(builtin.Invoke(null, new object[] { PrimitiveType.Capsule }), "No capsule mesh to fall back to.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ---------------------------------------------------------------- corpses

        [TestCase("Corpse_Human", "Human")]
        [TestCase("Corpse_Muffalo", "Muffalo")]
        [TestCase("Corpse_", null)]
        [TestCase("WallSandstone", null)]
        public void ACorpseNamesItsRace(string defName, string race)
        {
            Assert.AreEqual(race, MapRenderer.CorpseRace(defName));
        }

        [Test]
        public void ALyingBodyRestsOnItsBackOverItsCell()
        {
            // A one-unit upright box, feet at 0, facing -Z: lying, it is long along the ground and its back
            // (z = +0.2 in model space) touches y = 0.
            var upright = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(0.4f, 1f, 0.4f));
            Matrix4x4 m = MapRenderer.LyingMatrix(new Vector3(3.5f, 0f, 3.5f), 0f, 1f, 0.2f, Matrix4x4.identity);
            Bounds lying = Through(m, upright);
            Assert.Less(lying.size.y, lying.size.z, "Lying, not standing.");
            Assert.AreEqual(0f, lying.min.y, 1e-4f, "Its back on the ground, not sunk and not floating.");
            Assert.IsTrue(lying.min.z <= 3.5f && lying.max.z >= 3.5f, "It still covers its own cell.");
        }

        [Test]
        public void ACorpseDrawsItsRacesModelLyingDownNotACube()
        {
            VisualRegistry.Reload();
            if (VisualRegistry.VariantCount("Human") == 0) Assert.Ignore("No Human art yet; corpses draw as boxes");

            var map = new TestMap();
            map.Set(2, 2, "Corpse_Human", ThingCategory.Item);
            WithRenderer(map, renderer =>
            {
                FieldInfo field = typeof(MapRenderer).GetField("_chunkBatches", BindingFlags.Instance | BindingFlags.NonPublic);
                var chunks = (Dictionary<int, Dictionary<string, List<Matrix4x4>>>)field.GetValue(renderer);
                string drawn = null;
                Matrix4x4 matrix = Matrix4x4.identity;
                foreach (KeyValuePair<int, Dictionary<string, List<Matrix4x4>>> chunk in chunks)
                {
                    foreach (KeyValuePair<string, List<Matrix4x4>> batch in chunk.Value)
                    {
                        if (batch.Value.Count == 0) continue;
                        Assert.IsNull(drawn, "One corpse, one instance.");
                        drawn = batch.Key;
                        matrix = batch.Value[0];
                    }
                }
                Assert.AreEqual("Human", VisualRegistry.BaseNameOf(drawn), "The race's own model, not the corpse's cube.");
                Bounds body = Through(matrix, MeshOf(renderer, drawn).bounds);
                Assert.Less(body.size.y, Mathf.Max(body.size.x, body.size.z), "Lying down.");
                Assert.AreEqual(0f, body.min.y, 0.02f, "On the ground.");
                Assert.IsTrue(body.Intersects(new Bounds(new Vector3(2.5f, 0.1f, 2.5f), new Vector3(1f, 0.2f, 1f))), "On its own cell.");
            });
        }

        // ---------------------------------------------------------------- mass fields

        /// <summary>
        /// The interior of a rock field draws the <c>XMass</c> family and its rim draws the ordinary one.
        /// Driven through the renderer's own chunk path on a small map of real view values, then read back
        /// from what it batched, so the grid, the family choice and the batch key are all under test.
        /// </summary>
        [Test]
        public void ACellSurroundedOnAllFourSidesDrawsTheMassFamilyAndTheFieldsRimDoesNot()
        {
            RequireSandstoneMassArt();
            var map = new TestMap();
            map.Fill("Sandstone", 1, 1, 3, 3);   // a 3x3 field inside chunk 0

            WithRenderer(map, renderer =>
            {
                Assert.AreEqual("SandstoneMass", FamilyDrawnAt(renderer, 2, 2), "The one cell with rock on all four sides.");
                for (int z = 1; z <= 3; z++)
                {
                    for (int x = 1; x <= 3; x++)
                    {
                        if (x == 2 && z == 2) continue;
                        Assert.AreEqual("Sandstone", FamilyDrawnAt(renderer, x, z), $"({x}, {z}) is on the field's edge.");
                    }
                }
            });
        }

        /// <summary>Only the four orthogonal neighbours count: a missing diagonal changes nothing, a missing
        /// or different orthogonal one does.</summary>
        [Test]
        public void OnlyTheFourOrthogonalNeighboursOfTheSameDefNameCount()
        {
            RequireSandstoneMassArt();
            var map = new TestMap();
            map.Fill("Sandstone", 1, 1, 3, 3);

            map.Remove(1, 1);
            WithRenderer(map, renderer =>
                Assert.AreEqual("SandstoneMass", FamilyDrawnAt(renderer, 2, 2), "A diagonal neighbour is not one of the four."));

            map.Set(2, 3, "Granite");
            WithRenderer(map, renderer =>
            {
                Assert.AreEqual("Sandstone", FamilyDrawnAt(renderer, 2, 2), "A different rock to the north is not the same mass.");
                Assert.AreEqual("Granite", FamilyDrawnAt(renderer, 2, 3));
            });
        }

        /// <summary>A whole map of rock: the cells on the map's edge have no neighbour on one side, so they
        /// keep the boulder; every other cell is interior, including those that sit on a chunk border.</summary>
        [Test]
        public void CellsOnTheMapEdgeAreNeverSurroundedAndChunkBordersAreNotEdges()
        {
            RequireSandstoneMassArt();
            var map = new TestMap();
            map.Fill("Sandstone", 0, 0, TestMap.Size - 1, TestMap.Size - 1);

            WithRenderer(map, renderer =>
            {
                for (int z = 0; z < TestMap.Size; z++)
                {
                    for (int x = 0; x < TestMap.Size; x++)
                    {
                        bool mapEdge = x == 0 || z == 0 || x == TestMap.Size - 1 || z == TestMap.Size - 1;
                        Assert.AreEqual(mapEdge ? "Sandstone" : "SandstoneMass", FamilyDrawnAt(renderer, x, z), $"({x}, {z})");
                    }
                }
            });
        }

        /// <summary>The rule is the suffix, not a list of rocks: a defName with no <c>XMass</c> art keeps its
        /// own family however it is surrounded.</summary>
        [Test]
        public void ADefNameWithNoMassArtDrawsItsOrdinaryFamilyEvenWhenSurrounded()
        {
            VisualRegistry.Reload();
            Assert.IsFalse(VisualRegistry.Has("Wall" + MapRenderer.MassSuffix), "Precondition: there is no WallMass art.");
            var map = new TestMap();
            map.Fill("Wall", 1, 1, 3, 3);

            WithRenderer(map, renderer => Assert.AreEqual("Wall", FamilyDrawnAt(renderer, 2, 2)));
        }

        [Test]
        public void RemovingANeighbourFlipsTheCellBackToTheOrdinaryFamily()
        {
            RequireSandstoneMassArt();
            var map = new TestMap();
            map.Fill("Sandstone", 1, 1, 3, 3);

            WithRenderer(map, renderer =>
            {
                Assert.AreEqual("SandstoneMass", FamilyDrawnAt(renderer, 2, 2));

                map.Remove(2, 3);
                Rebuild(renderer, map, 0);
                Assert.AreEqual("Sandstone", FamilyDrawnAt(renderer, 2, 2), "Mined to the north: no longer surrounded.");
                Assert.IsNull(FamilyDrawnAt(renderer, 2, 3), "And the mined rock is gone.");

                map.Set(2, 3, "Sandstone");
                Rebuild(renderer, map, 0);
                Assert.AreEqual("SandstoneMass", FamilyDrawnAt(renderer, 2, 2), "Rock back: surrounded again.");
            });
        }

        /// <summary>
        /// The stale-edge defect a per-chunk rebuild invites. (3, 2) is in chunk 0 and its east neighbour
        /// (4, 2) is in chunk 1. Mining (4, 2) moves only chunk 1's version, so only chunk 1 arrives; chunk
        /// 0's cell must still go back to the boulder.
        /// </summary>
        [Test]
        public void RemovingANeighbourAcrossAChunkBorderFlipsTheCellInTheOtherChunk()
        {
            RequireSandstoneMassArt();
            var map = new TestMap();
            map.Fill("Sandstone", 2, 1, 5, 3);   // spans the border between chunk 0 (x 0..3) and chunk 1 (x 4..7)

            WithRenderer(map, renderer =>
            {
                Assert.AreEqual("SandstoneMass", FamilyDrawnAt(renderer, 3, 2), "Precondition: surrounded, across the border.");
                Assert.AreEqual("SandstoneMass", FamilyDrawnAt(renderer, 4, 2));

                map.Remove(4, 2);
                Rebuild(renderer, map, 1);   // chunk 1 only, as a delta would deliver it
                Assert.AreEqual("Sandstone", FamilyDrawnAt(renderer, 3, 2),
                    "Chunk 0 was not sent again, but its cell lost a neighbour in chunk 1 and must not keep a stale slab.");

                map.Set(4, 2, "Sandstone");
                Rebuild(renderer, map, 1);
                Assert.AreEqual("SandstoneMass", FamilyDrawnAt(renderer, 3, 2), "And back again when the rock returns.");
            });
        }

        // ---------------------------------------------------------------- fences

        /// <summary>
        /// A fold of fence reads as one line: each cell draws the piece (<see cref="FenceLinks"/>) reaching
        /// exactly its fence neighbours, turned to them, so corners turn, runs run on and the gate posts stop.
        /// A ring x 1..5, z 1..3 with a gate gap at (3, 1).
        /// </summary>
        [Test]
        public void A_fold_of_fence_draws_corners_runs_and_gate_posts_turned_to_their_neighbours()
        {
            RequireFenceArt();
            var map = new TestMap();
            map.Fill("Fence", 1, 1, 5, 3);
            for (int x = 2; x <= 4; x++) map.Remove(x, 2);
            map.Remove(3, 1);   // the gate

            WithRenderer(map, renderer =>
            {
                AssertFencePiece(renderer, 1, 1, FenceLinks.Corner, 0, "south-west corner: east and north");
                AssertFencePiece(renderer, 5, 1, FenceLinks.Corner, 3, "south-east corner: west and north");
                AssertFencePiece(renderer, 1, 3, FenceLinks.Corner, 1, "north-west corner: east and south");
                AssertFencePiece(renderer, 2, 3, FenceLinks.Straight, 0, "the back run, west to east");
                AssertFencePiece(renderer, 1, 2, FenceLinks.Straight, 1, "the west side, south to north");
                AssertFencePiece(renderer, 4, 1, FenceLinks.End, 0, "the gate post east of the gap reaches east");
                AssertFencePiece(renderer, 2, 1, FenceLinks.End, 2, "the gate post west of the gap reaches west");
            });
        }

        /// <summary>A neighbour taken away in the next chunk changes the piece in this one, as a rock field's
        /// slab does: (3, 1) is in chunk 0 and (4, 1) in chunk 1.</summary>
        [Test]
        public void A_fence_removed_across_a_chunk_border_turns_its_neighbour_into_an_end()
        {
            RequireFenceArt();
            var map = new TestMap();
            map.Fill("Fence", 2, 1, 5, 1);

            WithRenderer(map, renderer =>
            {
                AssertFencePiece(renderer, 3, 1, FenceLinks.Straight, 0, "Precondition: a run across the border.");

                map.Remove(4, 1);
                Rebuild(renderer, map, 1);
                AssertFencePiece(renderer, 3, 1, FenceLinks.End, 2,
                    "Chunk 0 was not sent again, but its cell lost the fence to its east and is now the run's end.");
            });
        }

        private static void RequireFenceArt()
        {
            VisualRegistry.Reload();
            if (VisualRegistry.VariantCount(FenceLinks.DefName) < 4) Assert.Ignore("No Fence art imported; there are no pieces to join.");
        }

        private static void AssertFencePiece(MapRenderer renderer, int x, int z, int piece, int turns, string why)
        {
            string key = KeyDrawnAt(renderer, x, z);
            Assert.AreEqual(VisualRegistry.Variant(FenceLinks.DefName, piece).name, key, $"({x}, {z}) {why}");
            Assert.AreEqual(turns, QuarterTurnsDrawnAt(renderer, x, z), $"({x}, {z}) {why}: turn");
        }

        /// <summary>Which slab a cell gets is a pure function of its thing id, the same path as every other
        /// variant: stable across rebuilds, and not one slab repeated.</summary>
        [Test]
        public void TheMassVariantIsChosenByThingIdAndIsStableAcrossRebuilds()
        {
            RequireSandstoneMassArt();
            var map = new TestMap();
            map.Fill("Sandstone", 0, 0, TestMap.Size - 1, TestMap.Size - 1);

            WithRenderer(map, renderer =>
            {
                var variants = new HashSet<string>();
                var first = new Dictionary<Vector2Int, string>();
                for (int z = 1; z < TestMap.Size - 1; z++)
                {
                    for (int x = 1; x < TestMap.Size - 1; x++)
                    {
                        string key = KeyDrawnAt(renderer, x, z);
                        Assert.AreEqual(VisualRegistry.Resolve("SandstoneMass", TestMap.ThingIdAt(x, z)).name, key,
                            $"({x}, {z}) should draw the variant its thing id selects.");
                        variants.Add(key);
                        first[new Vector2Int(x, z)] = key;
                    }
                }
                Assert.Greater(variants.Count, 1, "Every interior cell drew the same slab.");

                for (int index = 0; index < TestMap.ChunkCount; index++) Rebuild(renderer, map, index);
                foreach (KeyValuePair<Vector2Int, string> kv in first)
                {
                    Assert.AreEqual(kv.Value, KeyDrawnAt(renderer, kv.Key.x, kv.Key.y), $"{kv.Key} changed slab on a rebuild.");
                }
            });
        }

        /// <summary>
        /// The defect only the screen showed. An swm-built model (SandstoneMass, CollapsedRocks) keeps its
        /// unit and axis conversion on the prefab's child, a 100x scale and a quarter turn about X, where the
        /// original pipeline bakes it into the vertices. Drawing the bare mesh put every slab on the map at
        /// a hundredth of its size, so a field's interior drew as a hole. Whatever is drawn on a cell must
        /// stand on that cell, on the ground, at about a cell's size.
        /// </summary>
        [Test]
        public void ASlabAndABoulderEachStandOnTheirOwnCellAtCellSize()
        {
            RequireSandstoneMassArt();
            var map = new TestMap();
            map.Fill("Sandstone", 1, 1, 3, 3);

            WithRenderer(map, renderer =>
            {
                // (2, 2) is the slab; (1, 2) is a boulder on the rim.
                foreach (Vector2Int cell in new[] { new Vector2Int(2, 2), new Vector2Int(1, 2) })
                {
                    string what = $"{FamilyDrawnAt(renderer, cell.x, cell.y)} on ({cell.x}, {cell.y})";
                    Bounds b = BoundsDrawnAt(renderer, cell.x, cell.y);

                    Assert.AreEqual(cell.x + 0.5f, b.center.x, 0.1f, $"{what} is not centred on its cell in x.");
                    Assert.AreEqual(cell.y + 0.5f, b.center.z, 0.1f, $"{what} is not centred on its cell in z.");
                    Assert.AreEqual(0f, b.min.y, 0.02f, $"{what} does not rest on the ground.");
                    Assert.That(b.size.x, Is.InRange(0.6f, 1.02f), $"{what} is {b.size.x:F3} cells wide.");
                    Assert.That(b.size.z, Is.InRange(0.6f, 1.02f), $"{what} is {b.size.z:F3} cells deep.");
                    Assert.That(b.size.y, Is.InRange(0.5f, 1.1f), $"{what} is {b.size.y:F3} cells tall.");
                }
            });
        }

        /// <summary>
        /// The turn is a pure function of the thing id, as the variant is, and the two must not move
        /// together: every one of the sixteen variant and turn pairings has to turn up over a run of
        /// consecutive ids, or the turn adds nothing a variant did not already say.
        /// </summary>
        [Test]
        public void TheMassTurnIsAPureFunctionOfTheThingIdAndIndependentOfTheVariant()
        {
            RequireSandstoneMassArt();
            Assert.AreEqual(4, VisualRegistry.VariantCount("SandstoneMass"), "Precondition: four slab variants.");

            foreach (int id in new[] { 0, 1, 2, 1000, 12987, -1, int.MaxValue, int.MinValue })
            {
                int turn = MapRenderer.MassTurn(id);
                Assert.That(turn, Is.InRange(0, 3), $"Thing {id}: a turn is 0 to 3 quarter turns.");
                Assert.AreEqual(turn, MapRenderer.MassTurn(id), $"Thing {id} must always turn the same way.");
            }

            var pairings = new HashSet<string>();
            for (int id = 1000; id < 1256; id++)
            {
                pairings.Add(VisualRegistry.Resolve("SandstoneMass", id).name + " turned " + MapRenderer.MassTurn(id));
            }
            Assert.AreEqual(16, pairings.Count,
                "Over 256 consecutive ids every variant should appear at every turn; the turn is tied to the variant.");
        }

        /// <summary>A slab is drawn turned by its id; a boulder on the rim keeps the thing's own facing, and
        /// a rebuild turns nothing again.</summary>
        [Test]
        public void ASlabIsTurnedByItsThingIdAndABoulderIsNot()
        {
            RequireSandstoneMassArt();
            var map = new TestMap();
            map.Fill("Sandstone", 0, 0, TestMap.Size - 1, TestMap.Size - 1);

            WithRenderer(map, renderer =>
            {
                var turns = new HashSet<int>();
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int z = 0; z < TestMap.Size; z++)
                    {
                        for (int x = 0; x < TestMap.Size; x++)
                        {
                            bool slab = FamilyDrawnAt(renderer, x, z) == "SandstoneMass";
                            int expected = slab ? MapRenderer.MassTurn(TestMap.ThingIdAt(x, z)) : 0;
                            Assert.AreEqual(expected, QuarterTurnsDrawnAt(renderer, x, z),
                                $"({x}, {z}) is a {(slab ? "slab" : "boulder")}, pass {pass}.");
                            if (slab) turns.Add(expected);
                        }
                    }

                    for (int index = 0; index < TestMap.ChunkCount; index++) Rebuild(renderer, map, index);
                }
                Assert.Greater(turns.Count, 1, "Every slab was turned the same way.");
            });
        }

        // ---------------------------------------------------------------- filth, and things with no art

        /// <summary>
        /// Filth is a mark on the ground. It is known by the seam's category, whatever it is called, and it
        /// draws in the smudge batch: flat, well inside its cell, never the fallback cube that read as paving.
        /// Each mark is turned and sized by its thing id, the same way every time.
        /// </summary>
        [Test]
        public void FilthDrawsAsAFlatSmudgeInsideItsCellAndNeverAsTheCube()
        {
            var map = new TestMap();
            for (int x = 0; x < TestMap.Size; x++) map.Set(x, 2, x % 2 == 0 ? "Filth_Dirt" : "SomeOtherMess", ThingCategory.Filth);

            WithRenderer(map, renderer =>
            {
                var shapes = new HashSet<string>();
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int x = 0; x < TestMap.Size; x++)
                    {
                        Assert.AreEqual(MapRenderer.FilthKey, KeyDrawnAt(renderer, x, 2, out Matrix4x4 matrix), $"Filth on ({x}, 2).");
                        Assert.AreEqual(MapRenderer.FilthMatrix(x, 2, TestMap.ThingIdAt(x, 2)), matrix, "A pure function of the cell and the id.");

                        Bounds box = BoundsDrawnAt(renderer, x, 2);
                        Assert.Less(box.size.y, 1e-4f, "A smudge has no height.");
                        Assert.Greater(box.min.y, 0f, "It lies above the ground, not in it.");
                        Assert.Less(box.max.y, 0.03f, "And under the selection tile.");
                        Assert.Less(box.size.x, 0.95f, "It must not fill the cell: that is a floor.");
                        Assert.Less(box.size.z, 0.95f, "It must not fill the cell: that is a floor.");
                        Assert.Greater(Mathf.Max(box.size.x, box.size.z), 0.25f, "Too small to see is no information either.");
                        Assert.IsTrue(box.min.x >= x && box.max.x <= x + 1f && box.min.z >= 2f && box.max.z <= 3f, "Inside its own cell.");
                        shapes.Add(matrix.ToString("F3"));
                    }
                    for (int index = 0; index < TestMap.ChunkCount; index++) Rebuild(renderer, map, index);
                }
                Assert.AreEqual(TestMap.Size, shapes.Count, "Every mark should be turned or sized differently.");

                Mesh smudge = MeshOf(renderer, MapRenderer.FilthKey);
                Assert.AreNotSame(VisualRegistry.FallbackMesh, smudge, "Filth drew with the cube.");
                Assert.Less(smudge.bounds.size.y, 1e-6f);

                var material = (Material)Invoke(renderer, "MaterialFor", MapRenderer.FilthKey);
                Assert.IsTrue(material.enableInstancing, "Filth is instanced like everything else.");
                Assert.AreEqual((int)UnityEngine.Rendering.RenderQueue.Transparent, material.renderQueue, "Blended over the ground, so it darkens it.");
                Assert.Less(material.GetColor("_BaseColor").a, 0.8f, "The ground shows through.");
                Assert.Greater(material.GetColor("_BaseColor").a, 0.5f, "Too faint to tell the player the yard is dirty.");
            });
        }

        /// <summary>
        /// A blueprint or a frame with no stage art draws in the palette's stage swatch, not a hash of its
        /// name: hashed, Frame_StorageHut was magenta and read as a broken material.
        /// </summary>
        [TestCase("Blueprint_StorageHut", "blueprint")]
        [TestCase("Blueprint_NoArtForThis", "blueprint")]
        [TestCase("Frame_StorageHut", "plank")]
        [TestCase("Frame_NoArtForThis", "plank")]
        public void AStageWithNoArtDrawsInItsStageSwatch(string defName, string swatch)
        {
            DefColors.ReloadPalette(); // the delivered palette, not a fixture another test left loaded
            Assert.IsTrue(DefColors.TryPalette(swatch, out Color expected), $"Precondition: the palette has '{swatch}'.");
            Assert.AreEqual(expected, MapRenderer.FallbackColor(defName));
            Assert.AreEqual(MapRenderer.StableColor("NoArtForThisBuilding"), MapRenderer.FallbackColor("NoArtForThisBuilding"), "Anything else keeps the hash.");
        }

        // ---------------------------------------------------------------- motion: sway and water

        /// <summary>Open water glints; marsh, ice and dry ground do not.</summary>
        [TestCase("WaterShallow", true)]
        [TestCase("WaterDeep", true)]
        [TestCase("WaterMovingShallow", true)]
        [TestCase("WaterMovingChestDeep", true)]
        [TestCase("Marsh", false)]
        [TestCase("Ice", false)]
        [TestCase("Soil", false)]
        [TestCase(null, false)]
        public void OnlyOpenWaterGlints(string terrainDefName, bool glints)
        {
            Assert.AreEqual(glints, MapRenderer.IsWaterTerrain(terrainDefName));
        }

        /// <summary>Both motion shaders exist under the names the renderer finds them by, and compile.</summary>
        [TestCase(MapRenderer.SwayShaderName)]
        [TestCase(MapRenderer.WaterGlintShaderName)]
        [TestCase(MapRenderer.FidelitySwayShaderName)]
        public void MotionShaderCompiles(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            Assert.IsNotNull(shader, $"'{shaderName}' was not found.");
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(shader), $"'{shaderName}' has compile errors.");
        }

        /// <summary>
        /// A shader the renderer finds by name is only in a player build if an asset in the build uses it.
        /// Each is pinned by a material under Resources/BuildShaders rather than Always Included Shaders,
        /// which compiles every shader_feature variant; a material brings only the keywords it uses, so the
        /// sway material's keywords must stay those of M_Palette, which every plant's sway material copies.
        /// URP Unlit (roofs, selection, ghost, filth) is in no build asset of its own: without its pin a
        /// player throws on the first map.
        /// </summary>
        [TestCase("SimWorld/StylizedLit")]
        [TestCase(MapRenderer.SwayShaderName)]
        [TestCase(MapRenderer.WaterGlintShaderName)]
        [TestCase("Universal Render Pipeline/Unlit")]
        [TestCase(MapRenderer.FidelitySwayShaderName)]
        public void ShaderFoundByNameIsPinnedIntoTheBuild(string shaderName)
        {
            Material pin = Array.Find(Resources.LoadAll<Material>("BuildShaders"), m => m.shader.name == shaderName);
            Assert.IsNotNull(pin, $"No material under Resources/BuildShaders uses '{shaderName}'.");
            if (shaderName != MapRenderer.SwayShaderName) return;

            var palette = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Palette/M_Palette.mat");
            Assert.IsTrue(pin.enableInstancing, "Plants draw instanced.");
            CollectionAssert.AreEquivalent(palette.shaderKeywords, pin.shaderKeywords);
        }

        /// <summary>
        /// Roofs, the ghost and filth draw URP Unlit transparent, which is a different variant from the
        /// opaque selection tile; each needs a pin with its own keyword or the build strips it.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void UnlitIsPinnedOpaqueAndTransparent(bool transparent)
        {
            Material pin = Array.Find(Resources.LoadAll<Material>("BuildShaders"),
                m => m.shader.name == "Universal Render Pipeline/Unlit" && m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") == transparent);
            Assert.IsNotNull(pin, $"No {(transparent ? "transparent" : "opaque")} URP Unlit pin.");
            Assert.IsTrue(pin.enableInstancing, "Filth draws instanced.");
        }

        /// <summary>
        /// A textured or vertex-coloured plant sways in its own FidelityLit surface: the sway copy is on
        /// FidelitySway with the same textures and keywords (so _VERTEX_COLOR survives), instanced.
        /// </summary>
        [TestCase("FixtureVertexColour")]
        [TestCase("FixtureVertexColourNoUv")]
        [TestCase("FixtureTextured_a")]
        public void FidelityLitPlantSwaysWithItsOwnColours(string fixture)
        {
            var go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Tests/Fixtures/Models/" + fixture + ".fbx");
            Material still = go.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            Assert.AreEqual(MapRenderer.FidelityLitShaderName, still.shader.name, "Precondition: the fixture imports onto FidelityLit.");

            Material sway = MapRenderer.BuildSwayMaterial(still);
            try
            {
                Assert.IsNotNull(sway);
                Assert.AreEqual(MapRenderer.FidelitySwayShaderName, sway.shader.name);
                Assert.AreSame(still.GetTexture("_BaseMap"), sway.GetTexture("_BaseMap"));
                Assert.IsTrue(sway.enableInstancing);
                CollectionAssert.AreEquivalent(still.shaderKeywords, sway.shaderKeywords);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sway);
            }
        }

        /// <summary>
        /// FidelitySway is generated from FidelityLit (tools/make_fidelity_sway.py). If FidelityLit gains or
        /// loses a property and the script is not rerun, a swaying plant would silently lose that property.
        /// </summary>
        [Test]
        public void FidelitySwayIsInStepWithFidelityLit()
        {
            Shader lit = Shader.Find(MapRenderer.FidelityLitShaderName);
            Shader sway = Shader.Find(MapRenderer.FidelitySwayShaderName);
            var litNames = new List<string>();
            var swayNames = new List<string>();
            for (int i = 0; i < lit.GetPropertyCount(); i++) litNames.Add(lit.GetPropertyName(i));
            for (int i = 0; i < sway.GetPropertyCount(); i++) swayNames.Add(sway.GetPropertyName(i));
            CollectionAssert.AreEqual(litNames, swayNames, "Rerun tools/make_fidelity_sway.py.");
        }

        /// <summary>
        /// A plant's sway material is still the palette: the same atlas and keywords, instanced, so a swaying
        /// poplar draws the same colours in the same one call per batch as a still one.
        /// </summary>
        [Test]
        public void SwayMaterialKeepsThePaletteAtlas()
        {
            var still = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Palette/M_Palette.mat");
            Assert.IsNotNull(still, "Precondition: M_Palette exists.");

            Material sway = MapRenderer.BuildSwayMaterial(still);
            try
            {
                Assert.IsNotNull(sway);
                Assert.AreEqual(MapRenderer.SwayShaderName, sway.shader.name);
                Assert.AreSame(still.mainTexture, sway.mainTexture);
                Assert.IsNotNull(sway.mainTexture, "The atlas came across.");
                Assert.IsTrue(sway.enableInstancing);
                CollectionAssert.AreEquivalent(still.shaderKeywords, sway.shaderKeywords);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sway);
            }
        }

        /// <summary>
        /// Blood is filth that means something else: someone bled here. It draws in its own batch and its
        /// own red, the same smudge on the same matrix; dirt and filth with no colour of its own stay dark earth.
        /// </summary>
        [Test]
        public void BloodDrawsAsItsOwnRedSmudge()
        {
            var map = new TestMap();
            map.Set(1, 1, "Filth_Blood", ThingCategory.Filth);
            map.Set(3, 1, "Filth_Dirt", ThingCategory.Filth);
            map.Set(5, 1, "Filth_AnimalFilth", ThingCategory.Filth);

            WithRenderer(map, renderer =>
            {
                Assert.AreEqual(MapRenderer.BloodFilthKey, KeyDrawnAt(renderer, 1, 1, out Matrix4x4 blood));
                Assert.AreEqual(MapRenderer.FilthMatrix(1, 1, TestMap.ThingIdAt(1, 1)), blood);
                Assert.AreEqual(MapRenderer.FilthKey, KeyDrawnAt(renderer, 3, 1, out _));
                Assert.AreEqual(MapRenderer.AnimalFilthKey, KeyDrawnAt(renderer, 5, 1, out _));
                Assert.AreSame(MeshOf(renderer, MapRenderer.FilthKey), MeshOf(renderer, MapRenderer.BloodFilthKey), "One smudge mesh.");

                Color red = ((Material)Invoke(renderer, "MaterialFor", MapRenderer.BloodFilthKey)).GetColor("_BaseColor");
                Color dirt = ((Material)Invoke(renderer, "MaterialFor", MapRenderer.FilthKey)).GetColor("_BaseColor");
                Assert.Greater(red.r, red.g * 4f, "Blood is red.");
                Assert.Greater(red.r, dirt.r * 2f, "Blood is not dirt.");
                Assert.IsTrue(((Material)Invoke(renderer, "MaterialFor", MapRenderer.BloodFilthKey)).enableInstancing);
            });
        }

        /// <summary>
        /// With no art, size is the only thing the cube says. An item lying on the ground says "an object
        /// here", about a third of a cell, resting on the ground; a building, a blueprint and a frame still
        /// fill their cell, because how much ground they take is information.
        /// </summary>
        [Test]
        public void AnArtlessItemDrawsAtItemScaleAndAnArtlessBuildingStillFillsItsCell()
        {
            var map = new TestMap();
            map.Set(1, 1, "NoArtForThisItem", ThingCategory.Item);
            map.Set(3, 1, "NoArtForThisBuilding", ThingCategory.Building);
            map.Set(5, 1, "Blueprint_NoArtForThis", ThingCategory.Blueprint);
            map.Set(1, 5, "Frame_NoArtForThis", ThingCategory.Frame);

            WithRenderer(map, renderer =>
            {
                Assert.AreSame(VisualRegistry.FallbackMesh, MeshOf(renderer, "NoArtForThisItem"), "Precondition: no art, so the cube.");

                Bounds item = BoundsDrawnAt(renderer, 1, 1);
                Assert.AreEqual(MapRenderer.ItemFallbackSize, item.size.x, 1e-4f);
                Assert.AreEqual(MapRenderer.ItemFallbackSize, item.size.z, 1e-4f);
                Assert.AreEqual(0f, item.min.y, 1e-4f, "It rests on the ground.");
                Assert.LessOrEqual(item.size.y, 0.4f, "An object on the floor, not a pillar.");
                Assert.AreEqual(1.5f, item.center.x, 1e-4f);
                Assert.AreEqual(1.5f, item.center.z, 1e-4f);

                foreach ((int x, int z) in new[] { (3, 1), (5, 1), (1, 5) })
                {
                    Bounds full = BoundsDrawnAt(renderer, x, z);
                    Assert.AreEqual(1f, full.size.x, 1e-4f, $"({x}, {z}) should still fill its cell.");
                    Assert.AreEqual(1f, full.size.z, 1e-4f, $"({x}, {z}) should still fill its cell.");
                    Assert.AreEqual(0f, full.min.y, 1e-4f);
                }
            });
        }

        // ---------------------------------------------------------------- the child transform, on every path

        /// <summary>
        /// A pawn's model goes through the same child transform a thing's does. No race is swm-built today,
        /// so an swm-built rock stands in for one: standing, it is on its cell, on the ground, at size, not a
        /// hundredth of it; lying, its back rests on the ground. A baked model draws exactly as it did.
        /// </summary>
        [Test]
        public void APawnModelDrawsThroughItsPrefabChildsTransformStandingAndLying()
        {
            VisualRegistry.Reload();
            var go = new GameObject("MapRendererTests");
            try
            {
                MapRenderer renderer = go.AddComponent<MapRenderer>();
                string key = KeyWithAChildTransform(renderer);
                var pos = new Vector3(12.5f, 0f, 7.5f);

                Bounds standing = Through(PawnMatrix(renderer, key, pos, 90f, 1f, lying: false), MeshOf(renderer, key).bounds);
                Assert.AreEqual(pos.x, standing.center.x, 0.2f, $"'{key}' is not standing on its cell in x.");
                Assert.AreEqual(pos.z, standing.center.z, 0.2f, $"'{key}' is not standing on its cell in z.");
                Assert.AreEqual(0f, standing.min.y, 0.02f, $"'{key}' does not stand on the ground.");
                Assert.That(Mathf.Max(standing.size.x, standing.size.z), Is.InRange(0.3f, 1.2f),
                    $"'{key}' drew {standing.size} cells across: its child transform was not applied.");

                Bounds lying = Through(PawnMatrix(renderer, key, pos, 90f, 1f, lying: true), MeshOf(renderer, key).bounds);
                Assert.AreEqual(0f, lying.min.y, 0.02f, $"'{key}' lying down: its back must rest on the ground.");
                Assert.That(Mathf.Max(lying.size.x, lying.size.z), Is.InRange(0.3f, 1.2f), $"'{key}' lying drew {lying.size}.");

                // A model with its transform baked in: the matrix is what it was before the child transform
                // was applied at all, to the last bit.
                string baked = BakedKey(renderer);

                Quaternion yaw = Quaternion.Euler(0f, 90f, 0f);
                Assert.AreEqual(Matrix4x4.TRS(pos, yaw, Vector3.one * 1.5f), PawnMatrix(renderer, baked, pos, 90f, 1.5f, lying: false),
                    "A baked model standing must not move.");

                Vector3 down = pos - yaw * new Vector3(0f, 0f, 0.5f * 1.5f);
                down.y = MeshOf(renderer, baked).bounds.max.z * 1.5f;
                Assert.AreEqual(Matrix4x4.TRS(down, yaw * Quaternion.Euler(90f, 0f, 0f), Vector3.one * 1.5f),
                    PawnMatrix(renderer, baked, pos, 90f, 1.5f, lying: true), "A baked model lying must not move.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        /// <summary>The placement ghost likewise: an swm-built model on its cell at size, a baked one exactly
        /// where it was placed, and the fallback cube lifted half its height as before.</summary>
        [Test]
        public void AGhostDrawsThroughItsPrefabChildsTransform()
        {
            VisualRegistry.Reload();
            var go = new GameObject("MapRendererTests");
            try
            {
                MapRenderer renderer = go.AddComponent<MapRenderer>();
                string key = KeyWithAChildTransform(renderer);
                Matrix4x4 placement = MapRenderer.GhostMatrix(new Vector3Int(5, 0, 6), 1);

                Bounds ghost = Through((Matrix4x4)Invoke(renderer, "GhostMeshMatrix", placement, key, false), MeshOf(renderer, key).bounds);
                Assert.AreEqual(5.5f, ghost.center.x, 0.2f, $"'{key}' ghost is not on its cell in x.");
                Assert.AreEqual(6.5f, ghost.center.z, 0.2f, $"'{key}' ghost is not on its cell in z.");
                Assert.AreEqual(0f, ghost.min.y, 0.02f, $"'{key}' ghost does not stand on the ground.");
                Assert.That(Mathf.Max(ghost.size.x, ghost.size.z), Is.InRange(0.3f, 1.2f),
                    $"'{key}' ghost drew {ghost.size} cells across: its child transform was not applied.");

                Assert.AreEqual(placement * Matrix4x4.Translate(new Vector3(0f, 0.5f, 0f)),
                    (Matrix4x4)Invoke(renderer, "GhostMeshMatrix", placement, "Zzyzx_NoArt", true),
                    "The fallback cube is still lifted half its height.");

                string baked = BakedKey(renderer);
                Assert.AreEqual(placement, (Matrix4x4)Invoke(renderer, "GhostMeshMatrix", placement, baked, false),
                    "A baked model's ghost must not move.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ---------------------------------------------------------------- the seam, structurally

        /// <summary>
        /// The host's half of the rule the core already enforces from its side: bind to the View
        /// namespaces, hold nothing else. A field typed <c>ThingDef</c> or <c>Map</c> would mean the host
        /// had got hold of a live object, and no amount of care elsewhere would take it back.
        ///
        /// <para/>Enums are allowed through: <c>ThingCategory</c> is a number with names, carried by value
        /// on <c>ThingView</c>, and nothing reachable hangs off it.
        /// </summary>
        [Test]
        public void MapRendererHoldsNothingFromTheCoreOutsideTheViewNamespaces()
        {
            var offenders = new List<string>();
            var seen = new HashSet<Type>();
            Inspect(typeof(MapRenderer), offenders, seen);

            Assert.IsEmpty(offenders,
                "These fields reach past the seam:\n  " + string.Join("\n  ", offenders.ToArray()));
        }

        private static void Inspect(Type owner, List<string> offenders, HashSet<Type> seen)
        {
            if (!seen.Add(owner)) return;

            FieldInfo[] fields = owner.GetFields(
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            foreach (FieldInfo field in fields)
            {
                foreach (Type t in Flatten(field.FieldType))
                {
                    string ns = t.Namespace ?? string.Empty;

                    if (ns.StartsWith("SimWorldHost", StringComparison.Ordinal))
                    {
                        Inspect(t, offenders, seen);   // our own nested holders are fair game, so recurse
                        continue;
                    }

                    if (!ns.StartsWith("SimWorld", StringComparison.Ordinal)) continue;
                    if (t.IsEnum) continue;
                    if (ns == "SimWorld.Map.View" || ns == "SimWorld.God.View") continue;

                    offenders.Add($"{owner.Name}.{field.Name} : {t.FullName}");
                }
            }
        }

        private static IEnumerable<Type> Flatten(Type t)
        {
            yield return t;

            if (t.IsArray && t.GetElementType() != null)
            {
                foreach (Type inner in Flatten(t.GetElementType())) yield return inner;
            }

            if (t.IsGenericType)
            {
                foreach (Type arg in t.GetGenericArguments())
                {
                    foreach (Type inner in Flatten(arg)) yield return inner;
                }
            }
        }

        // ---------------------------------------------------------------- helpers

        private static void RequireSandstoneMassArt()
        {
            VisualRegistry.Reload();
            if (VisualRegistry.VariantCount("Sandstone") == 0 || VisualRegistry.VariantCount("Sandstone" + MapRenderer.MassSuffix) == 0)
            {
                Assert.Ignore("No Sandstone or SandstoneMass art imported; the mass rule has nothing to draw.");
            }
        }

        /// <summary>Builds every chunk of <paramref name="map"/> on a fresh renderer, in index order as the
        /// first capture does, then hands it to <paramref name="check"/>.</summary>
        private static void WithRenderer(TestMap map, Action<MapRenderer> check)
        {
            var go = new GameObject("MapRendererTests");
            try
            {
                MapRenderer renderer = go.AddComponent<MapRenderer>();
                Invoke(renderer, "SizeMassGrid", TestMap.Size, TestMap.Size, TestMap.ChunksX);
                for (int index = 0; index < TestMap.ChunkCount; index++) Rebuild(renderer, map, index);
                check(renderer);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static void Rebuild(MapRenderer renderer, TestMap map, int chunkIndex)
        {
            Invoke(renderer, "RebuildChunk", map.Chunk(chunkIndex));
        }

        /// <summary>The art family drawn on a cell (the batch key with its variant suffix stripped), or null
        /// when nothing is drawn there.</summary>
        private static string FamilyDrawnAt(MapRenderer renderer, int x, int z)
        {
            string key = KeyDrawnAt(renderer, x, z);
            return key == null ? null : VisualRegistry.BaseNameOf(key);
        }

        /// <summary>The batch key holding an instance centred on cell (x, z), read from what the renderer
        /// batched per chunk. Fails if the cell is drawn twice.</summary>
        private static string KeyDrawnAt(MapRenderer renderer, int x, int z)
        {
            return KeyDrawnAt(renderer, x, z, out _);
        }

        /// <summary>The world-space box of what is drawn on cell (x, z): its mesh's bounds through the
        /// instance matrix the renderer batched for it.</summary>
        private static Bounds BoundsDrawnAt(MapRenderer renderer, int x, int z)
        {
            string key = KeyDrawnAt(renderer, x, z, out Matrix4x4 matrix);
            Assert.IsNotNull(key, $"Nothing is drawn on ({x}, {z}).");
            return Through(matrix, MeshOf(renderer, key).bounds);
        }

        /// <summary>How many quarter turns about Y the model on cell (x, z) is drawn at, 0 to 3: the instance
        /// matrix with the model's own child transform taken back off, read by where it sends forward.</summary>
        private static int QuarterTurnsDrawnAt(MapRenderer renderer, int x, int z)
        {
            string key = KeyDrawnAt(renderer, x, z, out Matrix4x4 matrix);
            Assert.IsNotNull(key, $"Nothing is drawn on ({x}, {z}).");

            Matrix4x4 placed = matrix * ((Matrix4x4)Invoke(renderer, "ModelMatrixFor", key)).inverse;
            Vector3 forward = placed.MultiplyVector(Vector3.forward);
            float yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            Assert.AreEqual(0f, Mathf.DeltaAngle(yaw, Mathf.Round(yaw / 90f) * 90f), 0.01f, $"({x}, {z}) is turned {yaw} degrees, not a quarter turn.");
            return ((Mathf.RoundToInt(yaw / 90f) % 4) + 4) % 4;
        }

        private static Mesh MeshOf(MapRenderer renderer, string key) => (Mesh)Invoke(renderer, "MeshFor", key);

        /// <summary>The batch key of a model whose visual child is not at identity, which is how an swm-built
        /// FBX imports. Ignores the test when no such model is in the project.</summary>
        /// <summary>A model with its transform baked in (an identity child), to compare against. Sandstone was one
        /// until the 2026-12-06 art pass re-exported the rocks in centimetres (REQ_008), so the first baked one of a
        /// few is taken rather than a fixed name.</summary>
        private static string BakedKey(MapRenderer renderer)
        {
            foreach (string defName in new[] { "Sandstone", "ChunkGranite", "WoodLog" })
            {
                if (VisualRegistry.VariantCount(defName) == 0) continue;
                string key = (string)Invoke(renderer, "BatchKeyFor", defName, 0);
                if ((Matrix4x4)Invoke(renderer, "ModelMatrixFor", key) == Matrix4x4.identity) return key;
            }

            Assert.Ignore("No baked model imported to compare against.");
            return null;
        }

        private static string KeyWithAChildTransform(MapRenderer renderer)
        {
            foreach (string defName in new[] { "CollapsedRocks", "SandstoneMass" })
            {
                if (VisualRegistry.VariantCount(defName) == 0) continue;
                string key = (string)Invoke(renderer, "BatchKeyFor", defName, 0);
                if ((Matrix4x4)Invoke(renderer, "ModelMatrixFor", key) != Matrix4x4.identity) return key;
            }

            Assert.Ignore("No model with a transform on its visual child is imported; nothing to draw at the wrong size.");
            return null;
        }

        /// <summary>The instance matrix the pawn path batches for a model at <paramref name="pos"/>,
        /// through the renderer's own <c>AddPawnModel</c>.</summary>
        private static Matrix4x4 PawnMatrix(MapRenderer renderer, string key, Vector3 pos, float yaw, float bodySize, bool lying)
        {
            Type drawType = typeof(MapRenderer).GetNestedType("PawnDraw", BindingFlags.NonPublic);
            Assert.IsNotNull(drawType, "MapRenderer.PawnDraw is what the pawn path draws from; rename it here too.");
            object draw = Activator.CreateInstance(drawType, true);
            drawType.GetField("ModelKey").SetValue(draw, key);
            drawType.GetField("BodySize").SetValue(draw, bodySize);
            drawType.GetField("Yaw").SetValue(draw, yaw);
            drawType.GetField("Lying").SetValue(draw, lying);

            Invoke(renderer, "AddPawnModel", draw, pos, 1f, false);

            FieldInfo field = typeof(MapRenderer).GetField("_pawnModelBatches", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, "MapRenderer._pawnModelBatches is where pawn models are batched; rename it here too.");
            List<Matrix4x4> list = ((Dictionary<string, List<Matrix4x4>>)field.GetValue(renderer))[key];
            return list[list.Count - 1];
        }

        /// <summary>The world-space box of <paramref name="local"/> through <paramref name="matrix"/>.</summary>
        private static Bounds Through(Matrix4x4 matrix, Bounds local)
        {
            var world = new Bounds(matrix.MultiplyPoint3x4(local.min), Vector3.zero);
            for (int corner = 1; corner < 8; corner++)
            {
                world.Encapsulate(matrix.MultiplyPoint3x4(new Vector3(
                    (corner & 1) != 0 ? local.max.x : local.min.x,
                    (corner & 2) != 0 ? local.max.y : local.min.y,
                    (corner & 4) != 0 ? local.max.z : local.min.z)));
            }
            return world;
        }

        private static string KeyDrawnAt(MapRenderer renderer, int x, int z, out Matrix4x4 matrix)
        {
            matrix = Matrix4x4.identity;
            FieldInfo field = typeof(MapRenderer).GetField("_chunkBatches", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, "MapRenderer._chunkBatches is where a chunk's instances live; rename it here too.");
            var chunks = (Dictionary<int, Dictionary<string, List<Matrix4x4>>>)field.GetValue(renderer);

            string found = null;
            foreach (KeyValuePair<int, Dictionary<string, List<Matrix4x4>>> chunk in chunks)
            {
                foreach (KeyValuePair<string, List<Matrix4x4>> batch in chunk.Value)
                {
                    foreach (Matrix4x4 m in batch.Value)
                    {
                        Vector3 at = m.GetColumn(3);
                        if (Mathf.Abs(at.x - (x + 0.5f)) > 1e-4f || Mathf.Abs(at.z - (z + 0.5f)) > 1e-4f) continue;
                        Assert.IsNull(found, $"Cell ({x}, {z}) is drawn twice: '{found}' and '{batch.Key}'.");
                        found = batch.Key;
                        matrix = m;
                    }
                }
            }
            return found;
        }

        /// <summary>
        /// An 8x8 map in four 4x4 chunks, row-major like the tracker's: chunk 0 is x 0..3, z 0..3; chunk 1
        /// is x 4..7, z 0..3. One single-cell thing per cell at most. The view types have internal
        /// constructors, so they are built by reflection, matching parameters by name.
        /// </summary>
        private sealed class TestMap
        {
            public const int Size = 8;
            public const int Edge = 4;
            public const int ChunksX = Size / Edge;
            public const int ChunkCount = ChunksX * ChunksX;

            private readonly string[] _cells = new string[Size * Size];
            private readonly ThingCategory[] _categories = new ThingCategory[Size * Size];

            public static int ThingIdAt(int x, int z) => 1000 + z * Size + x;

            public void Set(int x, int z, string defName) => Set(x, z, defName, ThingCategory.Building);

            public void Set(int x, int z, string defName, ThingCategory category)
            {
                _cells[z * Size + x] = defName;
                _categories[z * Size + x] = category;
            }

            public void Remove(int x, int z) => _cells[z * Size + x] = null;

            public void Fill(string defName, int minX, int minZ, int maxX, int maxZ)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    for (int x = minX; x <= maxX; x++) Set(x, z, defName);
                }
            }

            public MapViewChunk Chunk(int index)
            {
                int minX = index % ChunksX * Edge;
                int minZ = index / ChunksX * Edge;

                var things = new List<ThingView>();
                for (int z = minZ; z < minZ + Edge; z++)
                {
                    for (int x = minX; x < minX + Edge; x++)
                    {
                        string defName = _cells[z * Size + x];
                        if (defName != null) things.Add(Thing(ThingIdAt(x, z), defName, x, z, _categories[z * Size + x]));
                    }
                }

                return (MapViewChunk)Construct(typeof(MapViewChunk), name =>
                {
                    switch (name)
                    {
                        case "index": return index;
                        case "rect": return new CellRect(minX, minZ, Edge, Edge);
                        case "things": return things;
                        default: return null;
                    }
                });
            }

            private static ThingView Thing(int thingId, string defName, int x, int z, ThingCategory category)
            {
                return (ThingView)Construct(typeof(ThingView), name =>
                {
                    switch (name)
                    {
                        case "thingId": return thingId;
                        case "defName": return defName;
                        case "position":
                        case "occupiedMin": return new IntVec3(x, 0, z);
                        case "occupiedSize": return new IntVec2(1, 1);
                        case "stackCount": return 1;
                        case "category": return category;
                        case "healthFraction":
                        case "buildProgress": return 1f;
                        default: return null;
                    }
                });
            }

            /// <summary>Calls <paramref name="type"/>'s one internal constructor; a parameter
            /// <paramref name="valueFor"/> does not name takes its type's default.</summary>
            private static object Construct(Type type, Func<string, object> valueFor)
            {
                ConstructorInfo[] ctors = type.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.AreEqual(1, ctors.Length, $"{type.Name} should have exactly one internal constructor.");

                ParameterInfo[] parameters = ctors[0].GetParameters();
                var args = new object[parameters.Length];
                for (int i = 0; i < parameters.Length; i++)
                {
                    Type t = parameters[i].ParameterType;
                    args[i] = valueFor(parameters[i].Name) ?? (t.IsValueType ? Activator.CreateInstance(t) : null);
                }
                return ctors[0].Invoke(args);
            }
        }

        /// <summary>The lookups are private on purpose; the test reaches them by name rather than widen them.</summary>
        private static object Invoke(MapRenderer renderer, string method, params object[] args)
        {
            MethodInfo m = typeof(MapRenderer).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(m, $"MapRenderer.{method} is the renderer's own lookup; rename it here too.");
            return m.Invoke(renderer, args);
        }

        private static string FirstWithVariants(params string[] defNames)
        {
            foreach (string defName in defNames)
            {
                if (VisualRegistry.VariantCount(defName) >= 2) return defName;
            }
            return null;
        }

        private static void AssertIsVisualMesh(Mesh mesh, string key)
        {
            Assert.IsNotNull(mesh, $"'{key}' drew nothing.");
            Assert.AreNotSame(VisualRegistry.FallbackMesh, mesh, $"'{key}' has art but drew the fallback cube.");
            Assert.IsFalse(mesh.name.StartsWith("UCX_") || mesh.name.StartsWith("UBX_"),
                $"'{key}' drew its collision hull '{mesh.name}' instead of its visual mesh.");
        }

        private static void AssertHueNear(string defName, float expected)
        {
            float h = Hue(defName);

            // The family sets the hue and the hash jitters it by +/-0.025, so this is a band, not a value.
            float delta = Mathf.Abs(Mathf.DeltaAngle(h * 360f, expected * 360f)) / 360f;
            Assert.Less(delta, 0.04f, $"'{defName}' hue {h:F3} is not in the family at {expected:F3}.");
        }

        // ---------------------------------------------------------------- far LOD

        /// <summary>
        /// A far LOD is drawn with the model's own instance matrices and material, so it is refused (and the
        /// model keeps its detailed mesh) unless it shares the child transform and the shader.
        /// </summary>
        [Test]
        public void A_far_LOD_stands_in_only_with_the_same_child_transform_and_shader()
        {
            var made = new List<UnityEngine.Object>();
            try
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
                Mesh mesh = new Mesh();
                made.Add(mesh);
                Material litMat = new Material(lit), unlitMat = new Material(unlit);
                made.Add(litMat);
                made.Add(unlitMat);

                MeshRenderer Model(Vector3 childScale, Material mat, Mesh m)
                {
                    var root = new GameObject("Model");
                    made.Add(root);
                    var child = new GameObject("Visual");
                    child.transform.SetParent(root.transform, false);
                    child.transform.localScale = childScale;
                    child.AddComponent<MeshFilter>().sharedMesh = m;
                    var r = child.AddComponent<MeshRenderer>();
                    r.sharedMaterial = mat;
                    return r;
                }

                MeshRenderer near = Model(Vector3.one * 100f, litMat, mesh);
                Assert.IsNull(MapRenderer.FarLodMismatch(near, Model(Vector3.one * 100f, litMat, mesh)));
                StringAssert.Contains("transform", MapRenderer.FarLodMismatch(near, Model(Vector3.one, litMat, mesh)));
                StringAssert.Contains("shader", MapRenderer.FarLodMismatch(near, Model(Vector3.one * 100f, unlitMat, mesh)));
                StringAssert.Contains("mesh", MapRenderer.FarLodMismatch(near, Model(Vector3.one * 100f, litMat, null)));
                StringAssert.Contains("renderer", MapRenderer.FarLodMismatch(null, near));
            }
            finally
            {
                foreach (UnityEngine.Object o in made) UnityEngine.Object.DestroyImmediate(o);
            }
        }

        private static float Hue(string defName)
        {
            float h, s, v;
            Color.RGBToHSV(DefColors.For(defName), out h, out s, out v);
            return h;
        }

        private static float Saturation(string defName)
        {
            float h, s, v;
            Color.RGBToHSV(DefColors.For(defName), out h, out s, out v);
            return s;
        }

        private static bool SameTriangleOppositeWinding(int[] a, int[] b)
        {
            return (a[0] == b[0] && a[1] == b[2] && a[2] == b[1])
                || (a[0] == b[1] && a[1] == b[0] && a[2] == b[2])
                || (a[0] == b[2] && a[1] == b[1] && a[2] == b[0]);
        }
    }
}
