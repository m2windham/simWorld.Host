using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.Building;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Zones by drag: press on one corner, drag, let go on the other, and the core is asked once, on the
    /// release. The click-click way still works and still previews. Right click drops a rectangle without
    /// leaving the mode. A drag past the map's edge stops at the edge; a rectangle with no cell on the map
    /// is still the core's to refuse. <see cref="RectDrag"/> is tested on its own; the panel with no map
    /// (every command <see cref="MapCommandOutcome.NoMap"/>) and on a real one.
    /// </summary>
    public sealed class DragZoneTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            UiSelection.SelectedCell = null;
            UiSelection.Pending = null;
            UiSelection.PendingRect = null;
        }

        [TearDown]
        public void TearDown()
        {
            UiSelection.SelectedCell = null;
            UiSelection.Pending = null;
            UiSelection.PendingRect = null;
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        private static Vector3Int C(int x, int z) => new Vector3Int(x, 0, z);

        // ---- RectDrag on its own ----

        [Test]
        public void ADragIsFinishedOnTheRelease()
        {
            var drag = new RectDrag();
            drag.Press(C(1, 1));
            Assert.IsTrue(drag.InProgress);
            Assert.IsTrue(drag.Held);
            Assert.IsTrue(drag.Move(C(4, 3)));
            Assert.AreEqual((C(1, 1), C(4, 3)), drag.Rect.Value, "The rectangle follows the mouse while held.");

            var rect = drag.Release(C(4, 3));
            Assert.AreEqual((C(1, 1), C(4, 3)), rect.Value);
            Assert.IsFalse(drag.InProgress, "Each rectangle starts from a fresh first corner.");
            Assert.IsFalse(drag.Held);
        }

        [Test]
        public void TheReleaseCellWinsOverTheLastMove()
        {
            var drag = new RectDrag();
            drag.Press(C(0, 0));
            drag.Move(C(2, 2));
            Assert.AreEqual((C(0, 0), C(3, 5)), drag.Release(C(3, 5)).Value);
        }

        [Test]
        public void AClickWithoutADragArmsTheFirstCornerAndTheNextClickFinishes()
        {
            var drag = new RectDrag();
            drag.Press(C(2, 2));
            Assert.IsNull(drag.Release(C(2, 2)), "A click arms the first corner; nothing is finished.");
            Assert.AreEqual(C(2, 2), drag.Anchor);
            Assert.IsFalse(drag.Held);

            Assert.IsTrue(drag.Move(C(4, 6)), "Between the clicks the rectangle follows the mouse.");
            Assert.AreEqual((C(2, 2), C(4, 6)), drag.Rect.Value);

            drag.Press(C(5, 5));
            Assert.AreEqual((C(2, 2), C(5, 5)), drag.Release(C(5, 5)).Value);
            Assert.IsFalse(drag.InProgress);
        }

        [Test]
        public void TwoClicksOnOneCellAreAOneCellRectangle()
        {
            var drag = new RectDrag();
            drag.Press(C(3, 3));
            drag.Release(C(3, 3));
            drag.Press(C(3, 3));
            Assert.AreEqual((C(3, 3), C(3, 3)), drag.Release(C(3, 3)).Value);
        }

        [Test]
        public void ADragThatComesBackToItsStartIsAOneCellRectangleNotAClick()
        {
            var drag = new RectDrag();
            drag.Press(C(2, 2));
            drag.Move(C(3, 3));
            drag.Move(C(2, 2));
            Assert.AreEqual((C(2, 2), C(2, 2)), drag.Release(C(2, 2)).Value);
        }

        [Test]
        public void AReleaseWithNoPressFinishesNothing()
        {
            var drag = new RectDrag();
            Assert.IsNull(drag.Release(C(1, 1)));
            Assert.IsFalse(drag.InProgress);
            Assert.IsFalse(drag.Move(C(1, 1)), "With no rectangle, the mouse moves nothing.");
        }

        [Test]
        public void CancelDropsARectangleInProgressAndSaysWhetherThereWasOne()
        {
            var drag = new RectDrag();
            Assert.IsFalse(drag.Cancel());
            drag.Press(C(1, 1));
            drag.Move(C(5, 5));
            Assert.IsTrue(drag.Cancel());
            Assert.IsFalse(drag.InProgress);
            Assert.IsFalse(drag.Held);
            Assert.IsNull(drag.Release(C(5, 5)), "A cancelled drag's release is nobody's.");
        }

        [Test]
        public void OneGestureIsTrueOnlyForThePressThatSetTheFirstCorner()
        {
            var drag = new RectDrag();
            drag.Press(C(1, 1));
            Assert.IsTrue(drag.OneGesture);
            drag.Release(C(1, 1));
            drag.Press(C(4, 4));
            Assert.IsFalse(drag.OneGesture, "The second click of two is not a drag.");
        }

        [TestCase(0, 0, 0, 0, 1, 1)]
        [TestCase(2, 3, 5, 4, 4, 2)]
        [TestCase(5, 4, 2, 3, 4, 2)]
        public void SizeCountsBothCornersInclusive(int ax, int az, int bx, int bz, int w, int d)
        {
            Assert.AreEqual(new Vector2Int(w, d), RectDrag.SizeOf(C(ax, az), C(bx, bz)));
        }

        [TestCase(-3, -2, 4, 5, 0, 0, 4, 5)]
        [TestCase(8, 8, 12, 15, 8, 8, 9, 9)]
        [TestCase(12, -1, 5, 3, 9, 0, 5, 3)]
        [TestCase(1, 1, 3, 3, 1, 1, 3, 3)]
        public void ADragPastTheEdgeStopsAtTheEdge(int ax, int az, int bx, int bz, int eax, int eaz, int ebx, int ebz)
        {
            Vector3Int a = C(ax, az), b = C(bx, bz);
            Assert.IsTrue(RectDrag.ClampToMap(ref a, ref b, 10, 10));
            Assert.AreEqual((C(eax, eaz), C(ebx, ebz)), (a, b));
        }

        [TestCase(-5, -5, -1, -1)]
        [TestCase(10, 0, 14, 9)]
        [TestCase(0, 10, 9, 12)]
        public void ARectangleWithNoCellOnTheMapIsLeftForTheCoreToRefuse(int ax, int az, int bx, int bz)
        {
            Vector3Int a = C(ax, az), b = C(bx, bz);
            Assert.IsFalse(RectDrag.ClampToMap(ref a, ref b, 10, 10));
            Assert.AreEqual((C(ax, az), C(bx, bz)), (a, b), "Unchanged: no strip along the edge is invented.");
        }

        [Test]
        public void WhatIsShownWhileDrawingIsWhatTheReleaseSends()
        {
            var map = new Vector2Int(10, 10);
            Assert.AreEqual((C(9, 3), C(9, 9)), RectDrag.ClampedToMap(C(9, 3), C(9, 64), map),
                "A rectangle running off the far edge is cut there, not drawn 62 cells past it.");
            Assert.AreEqual((C(0, 0), C(2, 2)), RectDrag.ClampedToMap(C(-3, -3), C(2, 2), map));
            Assert.AreEqual((C(-5, -5), C(-1, -1)), RectDrag.ClampedToMap(C(-5, -5), C(-1, -1), map),
                "Wholly off the map: left as drawn, for the core to refuse on the release.");
            Assert.AreEqual((C(-3, 4), C(40, 4)), RectDrag.ClampedToMap(C(-3, 4), C(40, 4), null),
                "With no map size known there is no edge to stop at.");
        }

        // ---- the build panel, no map ----

        [Test]
        public void AZoneIsOnePressOneDragOneReleaseAndOneCommand()
        {
            BuildPanel panel = NewPanel();
            panel.BeginGrowingZone("Plant_Potato");
            string before = panel.ShownFeedback;

            Assert.IsNull(panel.PressCell(C(5, 5)), "The press asks nothing of the core.");
            Assert.IsTrue(panel.Dragging);
            Assert.AreEqual((C(5, 5), C(5, 5), false), UiSelection.PendingRect.Value);
            StringAssert.Contains("drag to the opposite corner", panel.ShownMode,
                "Letting go without moving arms the corner; the mode line does not promise a finish.");

            panel.Hover(C(8, 7));
            Assert.AreEqual((C(5, 5), C(8, 7), false), UiSelection.PendingRect.Value, "The preview follows the drag.");
            StringAssert.Contains("4 by 3, 12 cells", panel.ShownMode, "The size under way is on the mode line.");
            Assert.AreEqual(before, panel.ShownFeedback, "Nothing has been asked of the core yet.");

            MapCommandResult result = panel.ReleaseCell(C(8, 7));
            Assert.IsNotNull(result, "The release sends the one command.");
            Assert.AreEqual(MapCommandOutcome.NoMap, result.Outcome);
            Assert.AreEqual(result.Reason, panel.ShownFeedback, "The core's words, as written.");
            Assert.IsNull(panel.Corner);
            Assert.IsFalse(panel.Dragging);
            Assert.IsFalse(UiSelection.PendingRect.HasValue, "The preview goes with the rectangle.");
            Assert.AreEqual(BuildMode.GrowingZone, panel.Mode, "The player stays zoning, to draw the next one.");
        }

        [Test]
        public void AClickWithoutADragStillWaitsForTheOppositeCornerAndPreviewsMeanwhile()
        {
            BuildPanel panel = NewPanel();
            panel.BeginStockpile();

            panel.PressCell(C(2, 2));
            Assert.IsNull(panel.ReleaseCell(C(2, 2)), "A click arms the first corner.");
            Assert.AreEqual(C(2, 2), panel.Corner);

            panel.Hover(C(4, 3));
            Assert.AreEqual((C(2, 2), C(4, 3), false), UiSelection.PendingRect.Value);
            StringAssert.Contains("Click the opposite corner", panel.ShownMode);

            Assert.IsNotNull(panel.ClickCell(C(4, 3)));
            Assert.IsNull(panel.Corner);
        }

        [Test]
        public void RightClickDropsTheRectangleAndStaysInTheModeThenLeavesIt()
        {
            BuildPanel panel = NewPanel();
            panel.BeginStockpile();
            string before = panel.ShownFeedback;
            panel.PressCell(C(1, 1));
            panel.Hover(C(6, 6));

            Assert.IsTrue(panel.Back(), "The first right click is the rectangle's.");
            Assert.IsTrue(panel.Active);
            Assert.AreEqual(BuildMode.Stockpile, panel.Mode);
            Assert.IsNull(panel.Corner);
            Assert.IsFalse(panel.Dragging);
            Assert.IsFalse(UiSelection.PendingRect.HasValue);
            Assert.IsNull(panel.ReleaseCell(C(6, 6)), "The cancelled drag's release sends nothing.");
            Assert.AreEqual(before, panel.ShownFeedback, "Nothing was asked of the core.");

            Assert.IsFalse(panel.Back(), "With no rectangle, it leaves the mode.");
            Assert.IsFalse(panel.Active);
        }

        [Test]
        public void EscapeDropsTheRectangleBeforeItLeavesTheMode()
        {
            UiShell shell = NewComponent<UiShell>();
            shell.Build();
            shell.BuildPanel.BeginStockpile();
            shell.BuildPanel.PressCell(C(1, 1));

            shell.Escape();
            Assert.IsTrue(shell.BuildPanel.Active);
            Assert.IsNull(shell.BuildPanel.Corner);

            shell.Escape();
            Assert.IsFalse(shell.BuildPanel.Active);
        }

        [Test]
        public void TakingCellsAwayIsPreviewedAsRemoval()
        {
            BuildPanel panel = NewPanel();
            panel.BeginUnmarkZone();
            panel.PressCell(C(1, 1));
            Assert.IsTrue(UiSelection.PendingRect.Value.removing);

            panel.BeginHomeArea(false);
            panel.PressCell(C(1, 1));
            Assert.IsTrue(UiSelection.PendingRect.Value.removing);

            panel.BeginHomeArea(true);
            panel.PressCell(C(1, 1));
            Assert.IsFalse(UiSelection.PendingRect.Value.removing);
        }

        [Test]
        public void LeavingOrSwitchingModeDropsTheRectangle()
        {
            BuildPanel panel = NewPanel();
            panel.BeginStockpile();
            panel.PressCell(C(1, 1));
            panel.BeginGrowingZone("Plant_Potato");
            Assert.IsNull(panel.Corner, "A new mode starts with no corner.");
            Assert.IsFalse(UiSelection.PendingRect.HasValue);

            panel.PressCell(C(1, 1));
            panel.EndMode();
            Assert.IsFalse(UiSelection.PendingRect.HasValue);
            Assert.IsFalse(panel.Dragging);
        }

        [Test]
        public void PlacementStillActsOnThePressAndHasNoRectangle()
        {
            BuildPanel panel = NewPanel();
            panel.BeginPlacement("Bed");
            Assert.IsNotNull(panel.PressCell(C(3, 4)), "A blueprint is placed on the press, as on a click.");
            Assert.IsFalse(panel.Dragging);
            Assert.IsNull(panel.ReleaseCell(C(3, 4)), "A release in placement sends nothing more.");
            Assert.IsFalse(UiSelection.PendingRect.HasValue);
        }

        [Test]
        public void ThePreviewCoversEveryCellBetweenItsCornersInclusive()
        {
            Rect r = RectPreview.GroundRect(C(4, 5), C(2, 3));
            Assert.AreEqual(Rect.MinMaxRect(2f, 3f, 5f, 6f), r);
            List<Vector3[]> border = RectPreview.BorderOf(Rect.MinMaxRect(0f, 0f, 1f, 1f), 0.8f, 0f);
            Assert.AreEqual(4, border.Count);
            foreach (Vector3[] strip in border)
            {
                foreach (Vector3 v in strip)
                {
                    Assert.That(v.x, Is.InRange(0f, 1f), "A one-cell border stays inside its cell.");
                    Assert.That(v.z, Is.InRange(0f, 1f));
                }
            }
        }

        // ---- on a real map ----

        [Test]
        public void ADragPastTheEdgeMarksTheStockpileUpToTheEdgeAndOneWhollyOffIsRefused()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("DragZoneTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);
                SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;
                Assert.IsNull(map.zoneManager.ZoneAt(new IntVec3(0, 0, 0)), "Precondition: the corner is unzoned.");

                BuildPanel panel = NewPanel();
                panel.BeginStockpile();
                panel.PressCell(C(-3, -3));
                panel.Hover(C(2, 2));
                MapCommandResult marked = panel.ReleaseCell(C(2, 2));
                Assert.IsTrue(marked.Changed, marked.Reason);
                Zone zone = map.zoneManager.ZoneAt(new IntVec3(0, 0, 0));
                Assert.IsInstanceOf<Zone_Stockpile>(zone);
                Assert.AreSame(zone, map.zoneManager.ZoneAt(new IntVec3(2, 0, 2)));
                Assert.AreEqual(9, zone.CellCount, "The part on the map, and only that.");

                panel.PressCell(C(-6, -6));
                MapCommandResult off = panel.ReleaseCell(C(-2, -2));
                Assert.AreEqual(MapCommandOutcome.OffMap, off.Outcome, "Wholly off the map is the core's to refuse.");
                Assert.AreEqual(off.Reason, panel.ShownFeedback);
            }
            finally
            {
                Find.Reset();
            }
        }

        [Test]
        public void TwoClicksPastTheEdgeStopAtTheEdgeAsADragDoes()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("DragZoneTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);
                SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;
                int far = map.Size.x - 1, farZ = map.Size.z - 1;
                var corner = new IntVec3(far, 0, farZ);
                Assert.IsFalse(map.areaManager.Home[corner], "Precondition: the far corner is outside the town bounds.");

                BuildPanel panel = NewPanel();
                panel.BeginHomeArea(true);
                panel.ClickCell(C(far - 1, farZ - 1));
                MapCommandResult marked = panel.ClickCell(C(far + 3, farZ + 3));
                Assert.AreEqual(MapCommandOutcome.Done, marked.Outcome, marked.Reason);
                Assert.IsTrue(map.areaManager.Home[corner], "The part on the map is marked, up to the edge.");
                Assert.IsTrue(map.areaManager.Home[new IntVec3(far - 1, 0, farZ - 1)]);
            }
            finally
            {
                Find.Reset();
            }
        }

        [Test]
        public void ThePreviewStopsAtTheEdgeWhileDrawingByDragOrByTwoClicks()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("DragZoneTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);
                SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;
                int far = map.Size.x - 1, farZ = map.Size.z - 1;

                var corner = new IntVec3(far, 0, farZ);
                Assert.IsFalse(map.areaManager.Home[corner], "Precondition: the far corner is outside the town bounds.");

                BuildPanel panel = NewPanel();
                panel.BeginHomeArea(true);

                // A drag from off the near corner: the preview starts at the edge, and the size is the part on the map.
                panel.PressCell(C(-3, -3));
                panel.Hover(C(2, 2));
                Assert.AreEqual((C(0, 0), C(2, 2), false), UiSelection.PendingRect.Value);
                StringAssert.Contains("3 by 3, 9 cells", panel.ShownMode);
                Assert.IsTrue(panel.Back(), "Dropped; still in the mode.");

                // Two clicks: the first arms a corner one in from the far edge, then the mouse runs well past it.
                // Before, the preview drew the strip out to the mouse (1 by 62 seen in the editor) while the
                // release cut it to the edge.
                panel.ClickCell(C(far, farZ - 1));
                panel.Hover(C(far, farZ + 60));
                Assert.AreEqual((C(far, farZ - 1), C(far, farZ), false), UiSelection.PendingRect.Value,
                    "The preview stops at the edge, as the release will.");
                Assert.AreEqual(UiSelection.PendingRect.Value.a, panel.PendingRect.Value.a);
                StringAssert.Contains("1 by 2, 2 cells from " + far + ", " + (farZ - 1), panel.ShownMode);

                panel.Hover(C(far + 5, farZ + 5));
                Assert.AreEqual((C(far, farZ - 1), C(far, farZ), false), UiSelection.PendingRect.Value);
                MapCommandResult marked = panel.ClickCell(C(far + 5, farZ + 5));
                Assert.AreEqual(MapCommandOutcome.Done, marked.Outcome, marked.Reason);
                Assert.IsTrue(map.areaManager.Home[corner], "The release marked what the preview showed, up to the edge.");
                Assert.IsTrue(map.areaManager.Home[new IntVec3(far, 0, farZ - 1)]);
                Assert.IsFalse(UiSelection.PendingRect.HasValue);
            }
            finally
            {
                Find.Reset();
            }
        }

        private BuildPanel NewPanel()
        {
            var go = new GameObject("DragZoneTest.Panel", typeof(RectTransform));
            _created.Add(go);
            BuildPanel panel = go.AddComponent<BuildPanel>();
            panel.Build();
            return panel;
        }

        private T NewComponent<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name + "Test", typeof(RectTransform));
            _created.Add(go);
            return go.AddComponent<T>();
        }
    }
}
