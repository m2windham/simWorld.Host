using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Zones on the map (<see cref="ZoneOverlay"/>): a zone's border is each cell side with no zone cell
    /// beyond it, the overlay draws exactly the cells <see cref="SettlementLevers.Zones"/> carries, and what a
    /// stockpile "keeps" is filtered to the current era (<see cref="CellInspector.KeepsText(IReadOnlyList{DefOption})"/>).
    /// </summary>
    public sealed class ZoneOverlayTests
    {
        private PanelTestWorld _world;
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
            _world.Dispose();
        }

        private static List<IntVec3> Rect(int x0, int z0, int w, int h)
        {
            var cells = new List<IntVec3>();
            for (int z = z0; z < z0 + h; z++) for (int x = x0; x < x0 + w; x++) cells.Add(new IntVec3(x, 0, z));
            return cells;
        }

        [TestCase(1, 1, 4)]
        [TestCase(2, 2, 8)]
        [TestCase(3, 2, 10)]
        public void ARectanglesBorderIsItsPerimeter(int w, int h, int edges)
        {
            Assert.AreEqual(edges, ZoneOverlay.EdgesOf(Rect(5, 5, w, h)).Count);
        }

        [Test]
        public void AnInnerSideIsNoBorder()
        {
            // An L: (0,0) (1,0) (0,1). (0,0) borders the others on its east and north sides.
            var cells = new List<IntVec3> { new IntVec3(0, 0, 0), new IntVec3(1, 0, 0), new IntVec3(0, 0, 1) };
            List<ZoneOverlay.Edge> edges = ZoneOverlay.EdgesOf(cells);
            Assert.AreEqual(8, edges.Count);
            Assert.IsFalse(edges.Exists(e => e.Cell == Vector2Int.zero && (e.Side == 0 || e.Side == 1)));
            Assert.IsTrue(edges.Exists(e => e.Cell == Vector2Int.zero && e.Side == 2));
        }

        [Test]
        public void TheKeepsListLeavesOutWhatTheEraCannotHave()
        {
            var allowed = new List<DefOption>();
            foreach (string d in BuildPanel.GoodsFor("Food")) allowed.Add(MakeOption(d));
            allowed.Add(MakeOption("Bronze"));

            // Beer and bronze belong to later eras here: the food group is whole without beer, and bronze is not named.
            System.Func<string, bool> stoneAge = d => d != "Beer" && d != "Bronze";
            Assert.AreEqual("Food", CellInspector.KeepsText(allowed, stoneAge));
            Assert.AreEqual(allowed.Count - 2, CellInspector.InEra(allowed, stoneAge).Count);
            Assert.AreEqual("Nothing", CellInspector.KeepsText(new List<DefOption> { MakeOption("Bronze") }, stoneAge));
        }

        private static DefOption MakeOption(string defName)
        {
            // DefOption's constructor is the core's; a test builds one the way the seam fills it.
            return (DefOption)System.Activator.CreateInstance(typeof(DefOption),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
                null, new object[] { defName, defName }, null);
        }

        [Test]
        public void InAGameTheOverlayDrawsTheSeamsZoneCellsAndTheEraFilterHidesLaterGoods()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            _world.StartedShell(out _);

            var go = new GameObject("ZoneOverlay");
            _created.Add(go);
            ZoneOverlay overlay = go.AddComponent<ZoneOverlay>();
            overlay.Poll();
            int before = overlay.StockpileCells;

            SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;
            List<IntVec3> cells = null;
            for (int z = map.Size.z / 2; z < map.Size.z - 4 && cells == null; z++)
            {
                for (int x = map.Size.x / 2; x < map.Size.x - 4 && cells == null; x++)
                {
                    List<IntVec3> c = Rect(x, z, 3, 3);
                    if (c.TrueForAll(i => map.zoneManager.ZoneAt(i) == null && GenGrid.Standable(i, map))) cells = c;
                }
            }
            Assert.IsNotNull(cells, "A free 3x3 to mark.");
            MapCommandResult marked = MapCommands.MarkStockpile(cells);
            Assert.AreEqual(MapCommandOutcome.Done, marked.Outcome, marked.Reason);

            overlay.Poll();
            int seam = 0;
            foreach (ZoneView z in MapViewSnapshot.CaptureLevers().Zones) if (z.Kind == ZoneKind.Stockpile) seam += z.Cells.Count;
            Assert.AreEqual(seam, overlay.StockpileCells, "Every stockpile cell the seam carries is drawn.");
            Assert.AreEqual(before + 9, overlay.StockpileCells);

            // A new stockpile allows everything storable, bronze included; a Stone Age game's inspector does not say so.
            Assert.IsFalse(CellInspector.InCurrentEra("Bronze"), "Bronze is a later era's at the start.");
            ZoneView pile = null;
            foreach (ZoneView z in MapViewSnapshot.CaptureLevers().Zones)
            {
                if (z.Kind != ZoneKind.Stockpile) continue;
                foreach (IntVec3 c in z.Cells) if (c.x == cells[0].x && c.z == cells[0].z) pile = z;
            }
            Assert.IsNotNull(pile);
            Assert.IsTrue(HasBronze(pile.Allowed), "The seam's list is unfiltered.");
            StringAssert.DoesNotContain("ronze", CellInspector.KeepsText(pile.Allowed));
        }

        private static bool HasBronze(IReadOnlyList<DefOption> allowed)
        {
            foreach (DefOption d in allowed) if (d.DefName == "Bronze") return true;
            return false;
        }
    }
}
