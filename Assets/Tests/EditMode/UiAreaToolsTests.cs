using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The home-area and snow-clear tools under the build panel's Areas list: two corners paint or unpaint
    /// exactly that rectangle of the core's own area, and the player reads the core's words either way.
    /// </summary>
    public sealed class UiAreaToolsTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            UiSelection.SelectedCell = null;
            UiSelection.Pending = null;
        }

        [TearDown]
        public void TearDown()
        {
            UiSelection.SelectedCell = null;
            UiSelection.Pending = null;
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        [Test]
        public void AnAreaEntryOpensTheAreasListAndWithNoMapShowsTheCoresReason()
        {
            BuildPanel panel = NewPanel();

            panel.BeginHomeArea(true);
            Assert.AreEqual(BuildSection.Areas, panel.Section, "An area mode shows the list its entry is in.");
            Assert.IsNull(panel.ClickCell(new Vector3Int(1, 0, 1)), "The first corner asks nothing of the core.");
            MapCommandResult home = panel.ClickCell(new Vector3Int(2, 0, 2));
            Assert.AreEqual(MapCommandOutcome.NoMap, home.Outcome);
            Assert.AreEqual(home.Reason, panel.ShownFeedback);

            panel.BeginSnowClearArea(false);
            panel.ClickCell(new Vector3Int(1, 0, 1));
            MapCommandResult snow = panel.ClickCell(new Vector3Int(2, 0, 2));
            Assert.AreEqual(MapCommandOutcome.NoMap, snow.Outcome);
            Assert.AreEqual(snow.Reason, panel.ShownFeedback);

            panel.ShowSection(BuildSection.Build);
            Assert.IsFalse(panel.Active, "Showing another list leaves a mode whose entry it hides.");
        }

        [Test]
        public void TwoCornersPaintAndUnpaintTheCoresOwnAreas()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("AreaToolsTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);
                SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;

                var a = new Vector3Int(3, 0, 4);
                var b = new Vector3Int(5, 0, 6);
                var inside = new IntVec3(4, 0, 5);
                var outside = new IntVec3(6, 0, 5);
                BuildPanel panel = NewPanel();
                int homeBefore = MapViewSnapshot.CaptureLevers().Home.TrueCount;

                panel.BeginHomeArea(true);
                panel.ClickCell(a);
                MapCommandResult added = panel.ClickCell(b);
                Assert.AreEqual(MapCommandOutcome.Done, added.Outcome, added.Reason);
                Assert.AreEqual(added.Reason, panel.ShownFeedback, "The core's words, verbatim.");
                StringAssert.Contains("9 cell(s)", added.Reason, "Both corners inclusive: a 3 by 3 square.");
                Assert.IsTrue(map.areaManager.Home[inside]);
                Assert.IsTrue(map.areaManager.Home[new IntVec3(a.x, 0, a.z)] && map.areaManager.Home[new IntVec3(b.x, 0, b.z)]);
                Assert.IsFalse(map.areaManager.Home[outside], "Only the rectangle.");
                SettlementLevers levers = MapViewSnapshot.CaptureLevers();
                Assert.IsTrue(levers.Home.Contains(inside.x, inside.z));
                int homeAfter = levers.Home.TrueCount;
                Assert.LessOrEqual(homeAfter, homeBefore + 9);
                Assert.Greater(homeAfter, homeBefore - 1);
                panel.EndMode();
                panel.ShowSection(BuildSection.Areas);
                StringAssert.StartsWith("Town bounds: " + homeAfter + " cell", panel.ShownMode, "The count, read back from the core.");

                panel.BeginHomeArea(false);
                panel.ClickCell(b);
                MapCommandResult removed = panel.ClickCell(a);
                Assert.AreEqual(MapCommandOutcome.Done, removed.Outcome, removed.Reason);
                Assert.IsFalse(map.areaManager.Home[inside]);

                panel.BeginSnowClearArea(true);
                panel.ClickCell(a);
                MapCommandResult snow = panel.ClickCell(b);
                Assert.AreEqual(MapCommandOutcome.Done, snow.Outcome, snow.Reason);
                Assert.AreEqual(snow.Reason, panel.ShownFeedback);
                Assert.IsTrue(map.areaManager.SnowClear[inside]);
                Assert.IsFalse(map.areaManager.Home[inside], "Snow shovelling paints its own area, not the town bounds.");

                panel.BeginSnowClearArea(false);
                panel.ClickCell(a);
                panel.ClickCell(b);
                Assert.IsFalse(map.areaManager.SnowClear[inside]);

                // Wholly off the edge is the core's refusal to make, in its words. (One that only runs past the
                // edge stops at it, clicked or dragged: DragZoneTests.)
                panel.BeginHomeArea(true);
                panel.ClickCell(new Vector3Int(-4, 0, -4));
                MapCommandResult off = panel.ClickCell(new Vector3Int(-1, 0, -1));
                Assert.AreEqual(MapCommandOutcome.OffMap, off.Outcome);
                Assert.AreEqual(off.Reason, panel.ShownFeedback);
            }
            finally
            {
                Find.Reset();
            }
        }

        private BuildPanel NewPanel()
        {
            var go = new GameObject("BuildPanelTest", typeof(RectTransform));
            _created.Add(go);
            BuildPanel panel = go.AddComponent<BuildPanel>();
            panel.Build();
            return panel;
        }
    }
}
