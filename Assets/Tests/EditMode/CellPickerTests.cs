using NUnit.Framework;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// A click lands on what is drawn under the cursor (<see cref="CellPicker"/>): the iso ray is marched
    /// through the map's heightfield, so a wall top, a tree or a roof picks its own cell and not the ground
    /// behind it, and flat ground picks exactly what the old ground-plane pick did.
    /// </summary>
    public sealed class CellPickerTests
    {
        private static Ray IsoRayThrough(Vector3 point)
        {
            Vector3 forward = Quaternion.Euler(IsoCamera.Pitch, IsoCamera.Yaw, 0f) * Vector3.forward;
            return new Ray(point - forward * IsoCamera.CameraDistance, forward);
        }

        [TestCase(12.3f, 40.9f)]
        [TestCase(0.2f, 0.7f)]
        [TestCase(63.9f, 5.5f)]
        public void OnFlatGroundThePickIsTheGroundPlanes(float x, float z)
        {
            Ray ray = IsoRayThrough(new Vector3(x, 0f, z));
            Assert.IsTrue(CellPicker.Pick(ray, 64, 64, (cx, cz) => 0f, out Vector2Int cell));
            Assert.IsTrue(CellInspector.TryGroundCellAt(ray, out Vector2Int ground));
            Assert.AreEqual(ground, cell);
        }

        [Test]
        public void AWallInFrontOfTheGroundPointTakesTheClick()
        {
            // The ray to ground (20.5, 20.5) passes height 1 over cell (19, 19): a wall there is what the
            // cursor is on, and the plane's pick (20, 20) is the cell behind it.
            Ray ray = IsoRayThrough(new Vector3(20.5f, 0f, 20.5f));
            Assert.IsTrue(CellPicker.Pick(ray, 64, 64, (x, z) => x == 19 && z == 19 ? 1f : 0f, out Vector2Int cell));
            Assert.AreEqual(new Vector2Int(19, 19), cell);
        }

        [Test]
        public void AClickOnAWallTopPicksTheWallNotTheGroundBehind()
        {
            var wall = new Vector2Int(30, 30);
            Ray ray = IsoRayThrough(new Vector3(wall.x + 0.5f, 1f, wall.y + 0.5f));
            Assert.IsTrue(CellPicker.Pick(ray, 64, 64, (x, z) => x == wall.x && z == wall.y ? 1f : 0f, out Vector2Int cell));
            Assert.AreEqual(wall, cell);
            Assert.IsTrue(CellInspector.TryGroundCellAt(ray, out Vector2Int ground));
            Assert.AreNotEqual(wall, ground, "Precondition: the flat pick lands behind the wall.");
        }

        [Test]
        public void ATallerColumnInFrontHidesTheOneBehind()
        {
            // Two walls on the line of sight: the nearer one is hit first.
            Ray ray = IsoRayThrough(new Vector3(30.5f, 1f, 30.5f));
            Assert.IsTrue(CellPicker.Pick(ray, 64, 64, (x, z) => (x == 30 && z == 30) || (x == 29 && z == 29) ? 1.6f : 0f, out Vector2Int cell));
            Assert.AreEqual(new Vector2Int(29, 29), cell);
        }

        [Test]
        public void ARayThatNeverComesDownPicksNothing()
        {
            Assert.IsFalse(CellPicker.Pick(new Ray(new Vector3(5f, 10f, 5f), Vector3.up), 64, 64, (x, z) => 0f, out _));
            Assert.IsFalse(CellPicker.Pick(new Ray(new Vector3(5f, 10f, 5f), Vector3.right), 64, 64, (x, z) => 0f, out _));
        }

        [Test]
        public void InAGameAClickOnAStructurePicksItsCell()
        {
            CoreContentBootstrap.EnsureLoaded();
            var world = new PanelTestWorld();
            try
            {
                world.StartedShell(out _);
                MapViewSnapshot s = MapViewSnapshot.Capture();
                float[] h = CellPicker.HeightsOf(s, roofsShown: true);
                Assert.IsNotNull(h);

                // A standing column with open ground on its camera side, so nothing in front hides it.
                Vector2Int? found = null;
                for (int z = 4; z < s.SizeZ - 1 && found == null; z++)
                {
                    for (int x = 4; x < s.SizeX - 1 && found == null; x++)
                    {
                        if (h[z * s.SizeX + x] < CellPicker.StructureHeight) continue;
                        bool open = true;
                        for (int d = 1; d <= 4 && open; d++)
                        {
                            open = h[(z - d) * s.SizeX + x - d] == 0f && h[(z - d) * s.SizeX + x] == 0f && h[z * s.SizeX + x - d] == 0f
                                && h[(z - d) * s.SizeX + x - d + 1] == 0f && h[(z - d + 1) * s.SizeX + x - d] == 0f;
                        }
                        if (open) found = new Vector2Int(x, z);
                    }
                }
                if (found == null) Assert.Inconclusive("No free-standing structure on this map.");

                Vector2Int target = found.Value;
                Ray ray = IsoRayThrough(new Vector3(target.x + 0.5f, CellPicker.StructureHeight, target.y + 0.5f));
                CellPicker.Invalidate();
                Assert.IsTrue(CellInspector.TryCellAt(ray, out Vector2Int cell));
                Assert.AreEqual(target, cell, "The click on the top of the structure picks the structure.");
                Assert.IsTrue(CellInspector.TryGroundCellAt(ray, out Vector2Int ground));
                Assert.AreNotEqual(target, ground, "The flat pick would have taken the cell behind it.");
            }
            finally
            {
                world.Dispose();
                CellPicker.Invalidate();
            }
        }
    }
}
