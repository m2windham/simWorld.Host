using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorldHost.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// A workbench's bills in the inspector: the recipe lists are the content's own, every control names a
    /// <see cref="MapCommands"/> member, and on a real map a queued bill lands on the bench, a suspend reaches
    /// that bill, and every reason the player reads is the core's.
    /// </summary>
    public sealed class UiBillsTests
    {
        private const string ButtonTypeName = "UnityEngine.UI.Button";

        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            UiSelection.SelectedCell = null;
        }

        [TearDown]
        public void TearDown()
        {
            UiSelection.SelectedCell = null;
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        [Test]
        public void TheBenchTableIsEveryBillGiverInContentWithItsOwnRecipes()
        {
            var billGivers = DefDatabase<ThingDef>.AllDefs
                .Where(d => d.comps != null && d.comps.Any(c => c is CompProperties_BillGiver))
                .Select(d => d.defName)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();
            CollectionAssert.AreEqual(billGivers, BenchBillsPanel.BenchRecipes.Keys.OrderBy(n => n, StringComparer.Ordinal).ToList(),
                "Every bench with a bill-giver comp, and nothing else.");

            foreach (KeyValuePair<string, string[]> pair in BenchBillsPanel.BenchRecipes)
            {
                ThingDef bench = DefDatabase<ThingDef>.GetNamed(pair.Key);
                CollectionAssert.AreEquivalent(bench.AllRecipes.Select(r => r.defName).ToList(), pair.Value,
                    $"{pair.Key}'s recipes are its recipeUsers in content.");
            }
        }

        [Test]
        public void EveryBillsButtonNamesAMapCommandsMember()
        {
            BenchBillsPanel panel = NewComponent<BenchBillsPanel>();
            panel.Build();

            int buttons = 0;
            foreach (Component c in panel.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c.GetType().FullName != ButtonTypeName) continue;
                buttons++;
                UiLever tag = c.GetComponent<UiLever>();
                Assert.IsTrue(tag != null, $"Button '{c.name}' carries no lever.");
                (Type type, string member) = UiLever.Target(tag.Lever);
                Assert.AreEqual(typeof(MapCommands), type);
                Assert.IsNotEmpty(type.GetMember(member, BindingFlags.Public | BindingFlags.Static), $"MapCommands.{member} does not exist.");
            }
            int recipes = BenchBillsPanel.BenchRecipes.Values.SelectMany(r => r).Distinct().Count();
            Assert.AreEqual(recipes + 2 * BenchBillsPanel.BillSlots, buttons);
        }

        [Test]
        public void WithNoMapThereIsNoBenchAndNoBillsPanel()
        {
            CellInspector inspector = NewComponent<CellInspector>();
            inspector.Render(MapViewSnapshot.Capture(), 2, 2);
            Assert.IsFalse(inspector.Bills.gameObject.activeSelf);
            Assert.IsNull(inspector.Bills.ShownBench);
        }

        /// <summary>
        /// The whole path on a real map: a stove stands on a cell, selecting it shows exactly the stove's
        /// recipes, Queue puts a Forever bill for that recipe on the stove's own bill stack, Suspend and Resume
        /// reach that bill, and a number with no bill is refused in the core's words.
        /// </summary>
        [Test]
        public void QueueAndSuspendReachTheBenchsOwnBills()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                var harnessGo = new GameObject("BillsTest.Harness");
                _created.Add(harnessGo);
                SimHarness harness = harnessGo.AddComponent<SimHarness>();
                harness.StartGame();
                Assert.IsTrue(harness.Running, harness.Status);

                SimWorld.Map.Map map = Find.God.Attention.FocusedSettlement.InteriorMap;
                ThingDef stoveDef = DefDatabase<ThingDef>.GetNamed("FueledStove");
                IntVec3 cell = FreeCellFor(stoveDef, map);
                var stove = (ThingWithComps)GenSpawn.Spawn(ThingMaker.MakeThing(stoveDef), cell, map);
                BillStack bills = stove.GetComp<CompBillGiver>().BillStack;
                Assert.AreEqual(0, bills.Count, "Precondition: a new stove has no bills.");

                CellInspector inspector = NewComponent<CellInspector>();
                inspector.Render(MapViewSnapshot.Capture(), cell.x, cell.z);
                BenchBillsPanel panel = inspector.Bills;
                Assert.IsTrue(panel.gameObject.activeSelf, "A built bench on the cell shows its bills.");
                Assert.AreEqual("FueledStove", panel.ShownBench);
                CollectionAssert.AreEqual(BenchBillsPanel.BenchRecipes["FueledStove"], panel.ShownRecipes());

                MapCommandResult queued = ClickNamed(panel, "Queue CookMealFine");
                Assert.AreEqual(MapCommandOutcome.Done, queued.Outcome, queued.Reason);
                Assert.AreEqual(queued.Reason, panel.ShownFeedback, "The core's words, verbatim.");
                Assert.AreEqual(1, bills.Count);
                var bill = (Bill_Production)bills[0];
                Assert.AreEqual("CookMealFine", bill.recipe.defName);
                Assert.AreEqual(BillRepeatMode.Forever, bill.repeatMode);

                MapCommandResult suspended = ClickNamed(panel, "Suspend 0");
                Assert.AreEqual(MapCommandOutcome.Done, suspended.Outcome, suspended.Reason);
                Assert.IsTrue(bill.suspended, "Suspend 0 reached the stove's first bill.");
                Assert.AreEqual(suspended.Reason, panel.ShownFeedback);

                MapCommandResult resumed = ClickNamed(panel, "Resume 0");
                Assert.AreEqual(MapCommandOutcome.Done, resumed.Outcome, resumed.Reason);
                Assert.IsFalse(bill.suspended);

                MapCommandResult none = ClickNamed(panel, "Suspend 2");
                Assert.AreEqual(MapCommandOutcome.Refused, none.Outcome, "Bill 2 does not exist.");
                Assert.AreEqual(none.Reason, panel.ShownFeedback, "The refusal, verbatim.");

                // Inspecting a cell with no bench takes the panel away.
                IntVec3 other = FreeCellFor(stoveDef, map);
                inspector.Render(MapViewSnapshot.Capture(), other.x, other.z);
                Assert.IsFalse(panel.gameObject.activeSelf);
            }
            finally
            {
                Find.Reset();
            }
        }

        /// <summary>The first cell, scanning from the map's centre outward by rows, that could take
        /// <paramref name="def"/>: standable ground, nothing built, no plan.</summary>
        private static IntVec3 FreeCellFor(ThingDef def, SimWorld.Map.Map map)
        {
            for (int z = map.Size.z / 2; z < map.Size.z; z++)
            {
                for (int x = map.Size.x / 2; x < map.Size.x; x++)
                {
                    var c = new IntVec3(x, 0, z);
                    if (map.thingGrid.ThingsListAt(c).Count == 0 && GenConstruct.CanPlaceBlueprintAt(def, c, map, out _)) return c;
                }
            }
            Assert.Fail("No free cell for " + def.defName);
            return default;
        }

        /// <summary>Clicks the tagged button named <paramref name="name"/>, as a player would, and returns the
        /// result that click produced.</summary>
        private static MapCommandResult ClickNamed(BenchBillsPanel panel, string name)
        {
            UiLever tag = panel.GetComponentsInChildren<UiLever>(true).FirstOrDefault(t => t.gameObject.name == name);
            Assert.IsTrue(tag != null, $"No button named '{name}'.");
            Assert.IsTrue(tag.gameObject.activeInHierarchy, $"'{name}' is not on screen.");

            Component button = Array.Find(tag.GetComponents<Component>(), c => c.GetType().FullName == ButtonTypeName);
            object onClick = button.GetType().GetProperty("onClick").GetValue(button);
            onClick.GetType().GetMethod("Invoke", Type.EmptyTypes).Invoke(onClick, null);
            return panel.LastResult;
        }

        private T NewComponent<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name + "Test", typeof(RectTransform));
            _created.Add(go);
            return go.AddComponent<T>();
        }
    }
}
