using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// "Unmark zone" and "Stockpile keeps": the goods groups are the content's own storable items, and on a
    /// real map a goods click changes exactly the stockpile clicked, a click off any stockpile is refused in
    /// the core's words, and an unmark rectangle removes the zone.
    /// </summary>
    public sealed class UiZoneToolsTests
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
        public void EveryGoodsDefIsAStorableItemAndNoneIsListedTwice()
        {
            var storable = new HashSet<string>(LeverCatalogue.StorableThings().Select(d => d.DefName));

            var seen = new HashSet<string>();
            foreach ((string name, string[] defNames) in BuildPanel.GoodsGroups)
            {
                Assert.IsNotEmpty(defNames, name);
                foreach (string defName in defNames)
                {
                    Assert.IsTrue(storable.Contains(defName), $"'{defName}' ({name}) is not in LeverCatalogue.StorableThings().");
                    Assert.IsTrue(seen.Add(defName), $"'{defName}' is in two groups.");
                }
            }
            CollectionAssert.AreEquivalent(seen, BuildPanel.GoodsFor(BuildPanel.AllGoods), "All goods is every group together.");
        }

        /// <summary>Every item the core's own default stockpile keeps is in some group, so "All goods" keeps no
        /// less than a new stockpile does. A new item in content fails this until it is given a group.</summary>
        [Test]
        public void EveryStorableItemInContentIsInAGroup()
        {
            var storable = new ThingFilter();
            storable.SetFromPreset(StorageSettingsPreset.DefaultStockpile);
            var grouped = new HashSet<string>(BuildPanel.GoodsFor(BuildPanel.AllGoods));

            List<string> missing = storable.AllowedThingDefs
                .Where(d => d.category == ThingCategory.Item && !grouped.Contains(d.defName))
                .Select(d => d.defName)
                .OrderBy(n => n)
                .ToList();
            Assert.IsEmpty(missing, "Storable items in no goods group: " + string.Join(", ", missing));
        }

        [Test]
        public void GoodsAndUnmarkWithNoMapShowTheCoresReason()
        {
            BuildPanel panel = NewComponent<BuildPanel>();
            panel.Build();

            panel.BeginStockpileGoods("Food");
            Assert.AreEqual(BuildMode.StockpileGoods, panel.Mode);
            MapCommandResult goods = panel.ClickCell(new Vector3Int(3, 0, 3));
            Assert.AreEqual(MapCommandOutcome.NoMap, goods.Outcome);
            Assert.AreEqual(goods.Reason, panel.ShownFeedback);

            panel.BeginUnmarkZone();
            Assert.IsNull(panel.ClickCell(new Vector3Int(1, 0, 1)), "The first corner asks nothing of the core.");
            MapCommandResult unmark = panel.ClickCell(new Vector3Int(2, 0, 2));
            Assert.AreEqual(MapCommandOutcome.NoMap, unmark.Outcome);
            Assert.AreEqual(unmark.Reason, panel.ShownFeedback);
        }

        [Test]
        public void GoodsAndUnmarkChangeTheStockpileClicked()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("ZoneToolsTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);
                SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;

                Vector3Int a = FreeSquare(map, 3);
                Vector3Int b = a + new Vector3Int(2, 0, 2);
                Vector3Int off = a + new Vector3Int(4, 0, 0);
                Assert.IsNull(map.zoneManager.ZoneAt(new IntVec3(off.x, 0, off.z)), "Precondition: the off cell is in no zone.");

                BuildPanel panel = NewComponent<BuildPanel>();
                panel.Build();
                panel.BeginStockpile();
                panel.ClickCell(a);
                MapCommandResult marked = panel.ClickCell(b);
                Assert.AreEqual(MapCommandOutcome.Done, marked.Outcome, marked.Reason);
                var stockpile = (Zone_Stockpile)map.zoneManager.ZoneAt(new IntVec3(a.x + 1, 0, a.z + 1));
                ThingDef rice = DefDatabase<ThingDef>.GetNamed("RawRice");
                ThingDef wood = DefDatabase<ThingDef>.GetNamed("WoodLog");
                Assert.IsTrue(stockpile.filter.Allows(wood), "Precondition: a new stockpile keeps wood.");

                panel.BeginStockpileGoods("Food");
                MapCommandResult food = panel.ClickCell(b);
                Assert.AreEqual(MapCommandOutcome.Done, food.Outcome, food.Reason);
                Assert.AreEqual(food.Reason, panel.ShownFeedback, "The core's words, verbatim.");
                Assert.IsTrue(stockpile.filter.Allows(rice));
                Assert.IsFalse(stockpile.filter.Allows(wood), "Food only: wood is no longer kept here.");
                ZoneView read = MapViewSnapshot.CaptureLevers().Zones
                    .Single(z => z.Kind == ZoneKind.Stockpile && z.Cells.Any(c => c.x == b.x && c.z == b.z));
                CollectionAssert.AreEquivalent(BuildPanel.GoodsFor("Food"), read.Allowed.Select(d => d.DefName).ToList(),
                    "The stockpile reads back exactly what the goods entry sent.");
                Assert.AreEqual("Food", CellInspector.KeepsText(read.Allowed), "The inspector names the group.");
                var lines = new List<InspectorLine>();
                CellInspector.DescribeLevers(MapViewSnapshot.CaptureLevers(), b.x, b.z, lines);
                Assert.IsTrue(lines.Any(l => l.Text.Contains("Keeps") && l.Text.Contains("Food")),
                    "Picking the stockpile's cell says what it keeps: " + string.Join(" | ", lines.Select(l => l.Text)));
                Assert.AreEqual(BuildMode.StockpileGoods, panel.Mode, "Goods mode stays on for the next stockpile.");

                // A second group adds to the first (food and wood here), and a group kept whole comes back out.
                panel.BeginStockpileGoods("Materials");
                panel.ClickCell(b);
                Assert.IsTrue(stockpile.filter.Allows(rice) && stockpile.filter.Allows(wood), "Food and materials both kept.");
                panel.BeginStockpileGoods("Food");
                panel.ClickCell(b);
                Assert.IsFalse(stockpile.filter.Allows(rice), "Food, kept whole, is taken out again.");
                Assert.IsTrue(stockpile.filter.Allows(wood), "Materials stay.");
                panel.BeginStockpileGoods("Food");
                panel.ClickCell(b);

                MapCommandResult offPile = panel.ClickCell(off);
                Assert.AreEqual(MapCommandOutcome.Refused, offPile.Outcome);
                Assert.AreEqual(offPile.Reason, panel.ShownFeedback, "The refusal, verbatim.");

                panel.BeginStockpileGoods(BuildPanel.AllGoods);
                panel.ClickCell(a);
                Assert.IsTrue(stockpile.filter.Allows(wood) && stockpile.filter.Allows(rice), "All goods keeps both again.");

                panel.BeginUnmarkZone();
                panel.ClickCell(a);
                MapCommandResult unmarked = panel.ClickCell(b);
                Assert.AreEqual(MapCommandOutcome.Done, unmarked.Outcome, unmarked.Reason);
                Assert.AreEqual(unmarked.Reason, panel.ShownFeedback);
                Assert.IsNull(map.zoneManager.ZoneAt(new IntVec3(a.x, 0, a.z)));
                Assert.IsFalse(map.zoneManager.AllZones.Contains(stockpile), "A zone left with no cells is gone.");

                panel.ClickCell(a);
                MapCommandResult again = panel.ClickCell(b);
                Assert.AreEqual(MapCommandOutcome.NoChange, again.Outcome, "Nothing left to unmark.");
                Assert.AreEqual(again.Reason, panel.ShownFeedback);
            }
            finally
            {
                Find.Reset();
            }
        }

        /// <summary>A <paramref name="n"/>-by-<paramref name="n"/> square plus a free cell two to its east, all
        /// in no zone, from the map's centre outward.</summary>
        private static Vector3Int FreeSquare(SimWorld.Map.Map map, int n)
        {
            for (int z = map.Size.z / 2; z < map.Size.z - n; z++)
            {
                for (int x = map.Size.x / 2; x < map.Size.x - n - 2; x++)
                {
                    bool free = true;
                    for (int dz = 0; dz < n && free; dz++)
                    {
                        for (int dx = 0; dx < n + 2 && free; dx++)
                        {
                            free = map.zoneManager.ZoneAt(new IntVec3(x + dx, 0, z + dz)) == null;
                        }
                    }
                    if (free) return new Vector3Int(x, 0, z);
                }
            }
            Assert.Fail("No free square.");
            return default;
        }

        private T NewComponent<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name + "Test", typeof(RectTransform));
            _created.Add(go);
            return go.AddComponent<T>();
        }
    }
}
