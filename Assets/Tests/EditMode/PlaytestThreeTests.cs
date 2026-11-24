using System.Linq;
using NUnit.Framework;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The third round's host fixes: orders only for those who can take them, no world-tile number in what the
    /// player reads, a fresh world on every new game, and walls cut away between the camera and the selected cell.
    /// </summary>
    public sealed class PlaytestThreeTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        // Focus cell (10, 10); the camera looks along +x+z, so walls to the south and west are in front of it.
        [TestCase(10.5f, 9.5f, true)]     // the wall south of the cell
        [TestCase(9.5f, 10.5f, true)]     // the wall west of it
        [TestCase(9.5f, 9.5f, true)]      // the corner between them
        [TestCase(10.5f, 10.5f, false)]   // the cell itself
        [TestCase(10.5f, 11.5f, false)]   // behind it, north
        [TestCase(11.5f, 10.5f, false)]   // behind it, east
        [TestCase(6.5f, 6.5f, false)]     // too far in front
        [TestCase(13.5f, 7.5f, false)]    // in front but far to the side
        public void WallsAreCutOnlyBetweenTheCameraAndTheSelectedCell(float x, float z, bool cut)
        {
            Assert.AreEqual(cut, MapRenderer.CutsAway(new Vector3(x, 0f, z), new Vector2Int(10, 10)));
        }

        [Test]
        public void SomeoneWhoCanTakeNoOrderIsToldSo()
        {
            StringAssert.Contains("cannot take orders", OrdersPanel.NoOrdersText("Wren"));
        }

        [Test]
        public void AnAdultIsOfferedTheCoresOrdersForThem()
        {
            UiShell shell = _world.StartedShell(out int _);
            MapViewSnapshot map = MapViewSnapshot.Capture();
            var citizens = SimWorld.God.View.GodViewSnapshot.CitizensOf(map.Tile).Citizens.Select(c => c.ThingId).ToList();
            // Alone on its cell, so the panel cannot pick someone else standing there.
            PawnView adult = map.Pawns.First(p => citizens.Contains(p.ThingId)
                && map.Pawns.Count(q => q.Position.x == p.Position.x && q.Position.z == p.Position.z) == 1);
            UiSelection.SelectedCell = new Vector3Int(adult.Position.x, 0, adult.Position.z);
            shell.RefreshInspector();
            var expected = LeverCatalogue.OrderableJobsFor(adult.ThingId).Select(j => j.DefName).ToList();
            CollectionAssert.AreEqual(expected, shell.Inspector.Orders.ShownJobs);
            Assert.Greater(expected.Count, 0, "A founding adult can take some order.");
            UiSelection.SelectedCell = null;
        }

        [Test]
        public void TheStatusNamesTheSettlementNotItsTile()
        {
            _world.StartedShell(out int tile);
            StringAssert.DoesNotContain("tile", _world.Harness.Status);
            StringAssert.DoesNotContain(tile.ToString(), _world.Harness.Status);
        }
    }
}
