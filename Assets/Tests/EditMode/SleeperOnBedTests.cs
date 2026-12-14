using System;
using System.Collections.Generic;
using System.Reflection;

using NUnit.Framework;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Map.View;

using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// A sleeper lies in a bed as a person does: along it, on their back, head on the pillow at the bed's
    /// head end, whichever way they walked in. The simulation puts a sleeper on the bed's sleeping slot (the
    /// back of its footprint) and never turns them to fit the bed, so before this the body pointed the way the
    /// pawn last walked and covered only the slot cell: half the time head at the foot, on every bed.
    /// </summary>
    public sealed class SleeperOnBedTests
    {
        private const float Mattress = 0.45f;
        private const float Back = 0.2f;

        private static readonly IntVec2 BedSize = new IntVec2(1, 2);

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void A_sleeper_lies_along_the_bed_with_the_head_on_the_pillow_at_the_sleeping_slot(int turns)
        {
            var position = new IntVec3(4, 0, 4);
            var rot = new Rot4(turns);
            CellRect rect = GenAdj.OccupiedRect(position, rot, BedSize);
            IntVec3 slot = BedUtility.GetSleepingSlotPos(0, position, rot, BedSize);
            Assert.AreEqual(position, slot, "Precondition: the simulation lays a sleeper on the bed's own cell.");

            Vector2 centre = new Vector2(rect.minX + rect.Width * 0.5f, rect.minZ + rect.Height * 0.5f);
            float length = turns % 2 == 0 ? rect.Height : rect.Width;
            Assert.AreEqual(2f, length, "Precondition: a bed is two cells long.");

            var cell = new Vector3(slot.x + 0.5f, Mattress, slot.z + 0.5f);
            Matrix4x4 m = MapRenderer.SleeperMatrix(cell, turns, centre, length, 1f, Back, Matrix4x4.identity);

            // A one-unit body, feet at the origin, crown at (0, 1, 0), standing in model space.
            Vector3 crown = m.MultiplyPoint3x4(new Vector3(0f, 1f, 0f));
            Vector3 feet = m.MultiplyPoint3x4(Vector3.zero);

            Assert.AreEqual(Mattress + Back, crown.y, 1e-4f, "Lying on its back on the mattress.");
            Assert.AreEqual(Mattress + Back, feet.y, 1e-4f, "Flat, not tipped up at either end.");

            // The head is on the sleeping slot's cell, the pillow end, just in from the bed's head edge.
            Assert.AreEqual(slot.x, Mathf.FloorToInt(crown.x), "The head lies on the sleeping slot (x).");
            Assert.AreEqual(slot.z, Mathf.FloorToInt(crown.z), "The head lies on the sleeping slot (z).");
            Vector3 head = MapRenderer.BedHeadDirection(turns);
            var middle = new Vector3(centre.x, 0f, centre.y);
            float crownAlong = Vector3.Dot(Flat(crown) - middle, head);
            Assert.AreEqual(0.5f * length - MapRenderer.SleeperHeadInset, crownAlong, 1e-4f, "The head on the pillow, not in the headboard.");

            // The body runs along the bed toward its foot and stays on it.
            Vector3 headToFeet = Flat(feet - crown);
            Assert.AreEqual(1f, headToFeet.magnitude, 1e-4f, "Lying full length.");
            Assert.AreEqual(-1f, Vector3.Dot(headToFeet.normalized, head), 1e-4f, "Feet toward the foot of the bed.");
            Assert.IsTrue(Inside(rect, feet), "The feet stay on the bed.");
            Assert.IsTrue(Inside(rect, crown), "The head stays on the bed.");
        }

        [Test]
        public void The_bed_not_the_way_the_sleeper_walked_in_decides_the_direction()
        {
            // The signature takes no pawn facing at all: four sleepers on four beds of one facing lie alike.
            var cell = new Vector3(4.5f, Mattress, 4.5f);
            Matrix4x4 a = MapRenderer.SleeperMatrix(cell, 0, new Vector2(4.5f, 5f), 2f, 1f, Back, Matrix4x4.identity);
            Matrix4x4 b = MapRenderer.SleeperMatrix(cell, 0, new Vector2(4.5f, 5f), 2f, 1f, Back, Matrix4x4.identity);
            Assert.AreEqual(a, b);
            Assert.AreEqual(180f, MapRenderer.SleeperYaw(0), 1e-4f, "A north-facing bed's head is at its south end.");
        }

        [Test]
        public void Across_a_wider_bed_each_sleeper_keeps_their_own_column()
        {
            // A two-wide bed facing north: two slots side by side. Each body moves along the bed, never across it.
            var centre = new Vector2(5f, 5f);
            for (int x = 4; x <= 5; x++)
            {
                var cell = new Vector3(x + 0.5f, Mattress, 4.5f);
                Vector3 middle = MapRenderer.SleeperMiddle(cell, 0, centre, 2f, 1f);
                Assert.AreEqual(x + 0.5f, middle.x, 1e-4f, "Sleeper on column " + x + " stays on it.");
            }
        }

        [Test]
        public void The_renderer_knows_the_bed_under_both_of_its_cells_and_not_beside_it()
        {
            var position = new IntVec3(1, 0, 1);
            var rot = Rot4.East;
            CellRect rect = GenAdj.OccupiedRect(position, rot, BedSize);
            var things = new List<ThingView>
            {
                Thing(1, "Bed", position, rot, rect, 1f),
                // A bed still being built is not lain in.
                Thing(2, "Bed", new IntVec3(1, 0, 3), Rot4.North, GenAdj.OccupiedRect(new IntVec3(1, 0, 3), Rot4.North, BedSize), 0.5f),
            };

            var go = new GameObject("SleeperOnBedTests");
            try
            {
                MapRenderer renderer = go.AddComponent<MapRenderer>();
                Invoke(renderer, "SizeMassGrid", 8, 8, 2);
                Invoke(renderer, "WriteRestGrid", Chunk(0, things));

                foreach (IntVec3 c in rect.Cells)
                {
                    Assert.IsTrue(renderer.TryBedUnder(c.x, c.z, out int turns, out Vector2 centre, out float length), "A bed under " + c);
                    Assert.AreEqual(rot.AsInt, turns);
                    Assert.AreEqual(new Vector2(rect.minX + rect.Width * 0.5f, rect.minZ + rect.Height * 0.5f), centre);
                    Assert.AreEqual(2f, length, "Two cells long, along x when it faces east.");
                }
                Assert.IsFalse(renderer.TryBedUnder(rect.maxX + 1, position.z, out _, out _, out _), "No bed beside it.");
                Assert.IsFalse(renderer.TryBedUnder(1, 3, out _, out _, out _), "An unfinished bed is not lain in.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static bool Inside(CellRect rect, Vector3 p) =>
            p.x >= rect.minX - 1e-4f && p.x <= rect.maxX + 1f + 1e-4f && p.z >= rect.minZ - 1e-4f && p.z <= rect.maxZ + 1f + 1e-4f;

        private static void Invoke(MapRenderer renderer, string method, params object[] args)
        {
            MethodInfo m = typeof(MapRenderer).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(m, $"MapRenderer.{method} is the renderer's own; rename it here too.");
            m.Invoke(renderer, args);
        }

        private static MapViewChunk Chunk(int index, List<ThingView> things)
        {
            return (MapViewChunk)Construct(typeof(MapViewChunk), name =>
            {
                switch (name)
                {
                    case "index": return index;
                    case "rect": return new CellRect(0, 0, 4, 4);
                    case "things": return things;
                    default: return null;
                }
            });
        }

        private static ThingView Thing(int id, string defName, IntVec3 position, Rot4 rot, CellRect rect, float built)
        {
            return (ThingView)Construct(typeof(ThingView), name =>
            {
                switch (name)
                {
                    case "thingId": return id;
                    case "defName": return defName;
                    case "position": return position;
                    case "rotation": return rot;
                    case "occupiedMin": return new IntVec3(rect.minX, 0, rect.minZ);
                    case "occupiedSize": return new IntVec2(rect.Width, rect.Height);
                    case "stackCount": return 1;
                    case "category": return ThingCategory.Building;
                    case "healthFraction": return 1f;
                    case "plantGrowth": return -1f;
                    case "buildProgress": return built;
                    default: return null;
                }
            });
        }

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
}
