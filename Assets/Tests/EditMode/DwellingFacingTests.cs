using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using NUnit.Framework;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Map.View;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// A dwelling's door must face its street. Three repositories have to agree for that: the Model pipeline
    /// authors every dwelling, finished or framed, with its front toward Unity -Z (simWorld.Model 9b33de6);
    /// the core turns a dwelling North on the north side of the street and South on the south side
    /// (SettlementCompound.DwellingPlots), which puts a -Z front onto the street; and MapRenderer turns the
    /// model by the thing's Rot4. These tests pin the two host-side links: where each model's front is, read
    /// from its geometry, and which way the renderer's own instance matrix sends that front.
    /// </summary>
    public sealed class DwellingFacingTests
    {
        // Frame_House_Paleo is a hoop dome with no doorway yet, so it has no front to read; the blueprints are
        // bars in the air. Neither is listed.
        private static readonly string[] Families =
        {
            "House_Paleo", "House_Meso", "House_Neo", "House_Chalco",
            "Frame_House_Meso", "Frame_House_Neo", "Frame_House_Chalco",
        };

        /// <summary>
        /// Every variant whose front its geometry shows fronts -Z, not +Z, and every family has at least one
        /// such variant. A finished dwelling's step, porch, ladder or plinth reaches further out of its front
        /// than anything reaches out of its back, so its box is deeper toward its front; a frame's walls stop
        /// at the doorway, so rays at door height pass deep into its front where they stop on the walls behind.
        /// A variant built symmetric front to back shows neither and is not judged; the pipeline turns a family
        /// as one, so a judged sibling stands for it. This catches a half turn, the defect that happened (the
        /// generators built the front at Blender -Y until simWorld.Model 9b33de6); a quarter turn would leave
        /// most variants unjudged and fail the family only if all of them were.
        /// </summary>
        [TestCaseSource(nameof(Families))]
        public void EveryDwellingModelFrontsMinusZ(string family)
        {
            GameObject[] variants = Resources.LoadAll<GameObject>(VisualRegistry.ResourceFolder)
                .Where(g => VisualRegistry.BaseNameOf(g.name) == family).ToArray();
            if (variants.Length == 0) Assert.Ignore($"No {family} art imported.");

            bool frame = family.StartsWith("Frame_", StringComparison.Ordinal);
            var judged = new List<string>();
            var unjudged = new List<string>();
            foreach (GameObject prefab in variants)
            {
                // Positive toward -Z: how much further the front reaches, or how many more door-height rays get in.
                float lean = frame ? DoorwayLean(prefab) : DepthLean(prefab);
                string line = $"{prefab.name} {lean:+0.00;-0.00}";
                if (Mathf.Abs(lean) < (frame ? 3f : 0.1f)) { unjudged.Add(line); continue; }
                Assert.Greater(lean, 0f, $"{prefab.name} fronts +Z ({lean}); the core turns a dwelling so that -Z meets its street.");
                judged.Add(line);
            }
            Assert.IsNotEmpty(judged, $"No {family} variant shows its front: {string.Join("; ", unjudged)}");
            Debug.Log($"{family}: fronts -Z: {string.Join(", ", judged)}; not judged: {(unjudged.Count == 0 ? "none" : string.Join(", ", unjudged))}");
        }

        /// <summary>The renderer's instance matrix for a 4x5 dwelling turned North sends the model's -Z front
        /// south (the street is south of a North-turned dwelling), and turned South sends it north.</summary>
        [TestCase(0, 0f, -1f)]
        [TestCase(2, 0f, 1f)]
        public void TheRendererTurnsADwellingsFrontOntoItsStreet(int rot, float streetX, float streetZ)
        {
            VisualRegistry.Reload();
            if (VisualRegistry.VariantCount("House_Paleo") == 0) Assert.Ignore("No House_Paleo art imported.");

            const int size = 16, thingId = 7;
            var thing = (ThingView)Construct(typeof(ThingView), name => name switch
            {
                "thingId" => thingId,
                "defName" => "House_Paleo",
                "position" => new IntVec3(6, 0, 7),
                "rotation" => new Rot4(rot),
                "occupiedMin" => new IntVec3(5, 0, 5),
                "occupiedSize" => new IntVec2(4, 5),
                "stackCount" => 1,
                "category" => ThingCategory.Building,
                "healthFraction" => 1f,
                "buildProgress" => 1f,
                _ => null,
            });
            var chunk = (MapViewChunk)Construct(typeof(MapViewChunk), name => name switch
            {
                "index" => 0,
                "rect" => new CellRect(0, 0, size, size),
                "things" => new List<ThingView> { thing },
                _ => null,
            });

            var go = new GameObject("DwellingFacingTests");
            try
            {
                MapRenderer renderer = go.AddComponent<MapRenderer>();
                Invoke(renderer, "SizeMassGrid", size, size, 1);
                Invoke(renderer, "RebuildChunk", chunk);

                var chunks = (Dictionary<int, Dictionary<string, List<Matrix4x4>>>)typeof(MapRenderer)
                    .GetField("_chunkBatches", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(renderer);
                KeyValuePair<string, List<Matrix4x4>> batch = chunks[0].Single(b => b.Value.Count > 0);
                Assert.AreEqual(1, batch.Value.Count, "One dwelling, one instance.");

                // The instance matrix ends in the model's own child transform; take it off to get the turn
                // the renderer gave the prefab, whose space the fronts above are read in.
                GameObject prefab = VisualRegistry.Resolve("House_Paleo", thingId);
                Matrix4x4 child = prefab.GetComponentInChildren<MeshRenderer>().transform.localToWorldMatrix;
                Matrix4x4 placed = batch.Value[0] * child.inverse;

                Vector3 front = placed.MultiplyVector(Vector3.back).normalized;
                Assert.AreEqual(streetX, front.x, 1e-4f, $"Turned {new Rot4(rot)}, the front faces {front}.");
                Assert.AreEqual(streetZ, front.z, 1e-4f, $"Turned {new Rot4(rot)}, the front faces {front}.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        /// <summary>How much further the model's box reaches toward -Z than toward +Z, in its prefab's space.</summary>
        private static float DepthLean(GameObject prefab)
        {
            Mesh mesh = PrefabSpaceMesh(prefab);
            Bounds box = mesh.bounds;
            UnityEngine.Object.DestroyImmediate(mesh);
            return -box.min.z - box.max.z;
        }

        /// <summary>
        /// How many more horizontal rays across the middle of the -Z side (half a unit either side of the
        /// centre, every 0.1, at three heights up to door height) get into the model than across the +Z side.
        /// A ray gets in when it misses, or stops more than a unit deeper than the median of the side's own
        /// flank rays (0.8 and more from the centre); a height whose flanks mostly miss is skipped.
        /// </summary>
        private static float DoorwayLean(GameObject prefab)
        {
            Mesh mesh = PrefabSpaceMesh(prefab);
            Bounds box = mesh.bounds;
            var go = new GameObject("DwellingFacingProbe");
            bool backfaces = Physics.queriesHitBackfaces;
            try
            {
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                Physics.SyncTransforms();
                Physics.queriesHitBackfaces = true;

                int Into(Vector3 side)
                {
                    float reach = box.extents.z + 1f;
                    int count = 0;
                    foreach (float h in new[] { 0.15f, 0.6f, 1.0f })
                    {
                        var flank = new List<float>();
                        var middle = new List<float>();
                        for (float x = -box.extents.x + 0.3f; x <= box.extents.x - 0.3f + 1e-4f; x += 0.1f)
                        {
                            var origin = new Vector3(box.center.x + x, h, box.center.z + side.z * reach);
                            float depth = Physics.Raycast(origin, -side, out RaycastHit hit, 2f * reach) ? hit.distance : float.PositiveInfinity;
                            if (Mathf.Abs(x) <= 0.5f) middle.Add(depth);
                            else if (Mathf.Abs(x) >= 0.8f) flank.Add(depth);
                        }
                        flank.Sort();
                        float wall = flank.Count > 0 ? flank[flank.Count / 2] : float.PositiveInfinity;
                        if (!float.IsInfinity(wall)) count += middle.Count(d => d > wall + 1f);
                    }
                    return count;
                }

                return Into(Vector3.back) - Into(Vector3.forward);
            }
            finally
            {
                Physics.queriesHitBackfaces = backfaces;
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>A copy of the model's visual mesh with its child transform applied: the prefab's own space,
        /// which is the space the renderer's instance matrix turns.</summary>
        private static Mesh PrefabSpaceMesh(GameObject prefab)
        {
            MeshRenderer visual = prefab.GetComponentInChildren<MeshRenderer>();
            Mesh mesh = visual.GetComponent<MeshFilter>().sharedMesh;
            Matrix4x4 child = visual.transform.localToWorldMatrix;
            var baked = new Mesh { indexFormat = mesh.indexFormat };
            baked.vertices = mesh.vertices.Select(v => child.MultiplyPoint3x4(v)).ToArray();
            baked.triangles = mesh.triangles;
            baked.RecalculateBounds();
            return baked;
        }

        private static object Invoke(MapRenderer renderer, string method, params object[] args)
        {
            MethodInfo m = typeof(MapRenderer).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(m, $"MapRenderer.{method} is the renderer's own path; rename it here too.");
            return m.Invoke(renderer, args);
        }

        /// <summary>Calls the type's one internal constructor, by parameter name; anything unnamed is default.</summary>
        private static object Construct(Type type, Func<string, object> valueFor)
        {
            ConstructorInfo ctor = type.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
            object[] args = ctor.GetParameters()
                .Select(p => valueFor(p.Name) ?? (p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null))
                .ToArray();
            return ctor.Invoke(args);
        }
    }
}
