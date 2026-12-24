using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The usability pass of 2026-12-22, the shell's and the map's side: stockpiles keep more than one group, a pause
    /// the game makes says why, and the dock's pages open from the keyboard without taking a key the game already
    /// uses.
    /// </summary>
    public sealed class MapAndShellUsabilityTests
    {
        [Test]
        public void AGoodsGroupAddsToWhatAStockpileKeepsAndComesOutWhenKeptWhole()
        {
            List<string> food = BuildPanel.GoodsFor("Food");
            List<string> materials = BuildPanel.GoodsFor("Materials");
            List<string> all = BuildPanel.GoodsFor(BuildPanel.AllGoods);

            CollectionAssert.AreEquivalent(food, BuildPanel.ToggledGoods(all, "Food"),
                "On a pile that keeps everything a group still means 'only this', as before.");
            CollectionAssert.AreEquivalent(food.Concat(materials).ToList(), BuildPanel.ToggledGoods(food, "Materials"),
                "A second group adds to the first.");
            CollectionAssert.AreEquivalent(materials, BuildPanel.ToggledGoods(food.Concat(materials).ToList(), "Food"),
                "A group kept whole comes back out.");
            CollectionAssert.AreEquivalent(all, BuildPanel.ToggledGoods(food, BuildPanel.AllGoods), "All goods is always everything.");
            var half = new List<string> { food[0] };
            CollectionAssert.AreEquivalent(food, BuildPanel.ToggledGoods(half, "Food"), "Part of a group kept: the click fills it.");
            CollectionAssert.IsEmpty(BuildPanel.ToggledGoods(food, "Food"), "The last group out leaves nothing kept; the core says so.");
        }

        [Test]
        public void APauseTheGameMakesSaysWhyAndThePanelKeepsItsShortWord()
        {
            Assert.AreEqual("Paused", TimeControls.PausedText(null), "The player's own pause needs no reason.");
            string raid = TimeControls.PausedText(UiShell.PauseForRaid);
            Assert.AreEqual("Paused (Raid)", raid);
            Assert.AreEqual("Paused", raid.Substring(0, raid.IndexOf(TimeControls.BehindMarker, System.StringComparison.Ordinal)),
                "The narrow slot cuts at the bracket, so it still reads Paused.");
        }

        [Test]
        public void EveryDockPageHasItsOwnKeyAndNoneTakesAKeyTheGameUses()
        {
            var taken = new HashSet<KeyCode>
            {
                KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D, KeyCode.R, KeyCode.C, KeyCode.Space, KeyCode.Escape,
                KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.F5, KeyCode.F9, KeyCode.Home,
            };
            var seen = new HashSet<KeyCode>();
            foreach ((string label, RegisterTab _, Lever _) in RegisterTabs.Items)
            {
                KeyCode key = DockKeys.For(label);
                Assert.AreNotEqual(KeyCode.None, key, label + " has a key.");
                Assert.IsFalse(taken.Contains(key), label + "'s key is already the game's: " + key);
                Assert.IsTrue(seen.Add(key), label + " shares its key.");
                StringAssert.EndsWith("[" + key + "]", DockKeys.WithKey("Opens it.", label), "The tooltip names it.");
            }
        }

        [Test]
        public void TheGhostTakesTheCellsTheCoreWillBuildOnWhateverItsSizeAndFacing()
        {
            var sizes = new[] { (1, 1), (1, 2), (2, 2), (3, 2), (2, 3), (28, 12), (20, 8) };
            foreach ((int sx, int sz) in sizes)
            {
                for (int rot = 0; rot < 4; rot++)
                {
                    SimWorld.Map.CellRect core = SimWorld.Map.GenAdj.OccupiedRect(
                        new SimWorld.Map.IntVec3(40, 0, 30), new SimWorld.Map.Rot4(rot), new SimWorld.Map.IntVec2(sx, sz));
                    RectInt ghost = MapRenderer.GhostFootprint(new Vector3Int(40, 0, 30), rot, new Vector2Int(sx, sz));
                    string what = sx + "x" + sz + " facing " + rot;
                    Assert.AreEqual(core.minX, ghost.x, what);
                    Assert.AreEqual(core.minZ, ghost.y, what);
                    Assert.AreEqual(core.width, ghost.width, what);
                    Assert.AreEqual(core.height, ghost.height, what);
                    Vector3 centre = MapRenderer.GhostMatrix(new Vector3Int(40, 0, 30), rot, new Vector2Int(sx, sz)).GetColumn(3);
                    Assert.AreEqual(core.minX + core.width * 0.5f, centre.x, 1e-5f, what + ": the ghost stands on the footprint's centre.");
                    Assert.AreEqual(core.minZ + core.height * 0.5f, centre.z, 1e-5f, what);
                }
            }
        }

        [TestCase(1, "first")]
        [TestCase(2, "second")]
        [TestCase(3, "third")]
        [TestCase(4, "4th")]
        [TestCase(11, "11th")]
        [TestCase(21, "21st")]
        [TestCase(22, "22nd")]
        [TestCase(113, "113th")]
        public void AFinishedBuildingSaysWhichOfItsKindItIs(int n, string ordinal)
        {
            Assert.AreEqual(ordinal, BuildFinishedNotice.Ordinal(n));
            Assert.AreEqual("The settlement's " + ordinal + " granary.",
                BuildFinishedNotice.LineText(SimWorld.Map.View.BuildingRole.Store, "granary", n));
        }

        [Test]
        public void TheFinishedCardNamesWhatWasBuiltAndLeavesRoomsAndBenchesAlone()
        {
            Assert.AreEqual("The granary is finished.", BuildFinishedNotice.TitleText("granary"));
            Assert.AreEqual("The settlement's hall stands whole.",
                BuildFinishedNotice.LineText(SimWorld.Map.View.BuildingRole.Hall, "communal hall", 1));
            Assert.IsTrue(BuildFinishedNotice.Announces(SimWorld.Map.View.BuildingRole.House));
            Assert.IsTrue(BuildFinishedNotice.Announces(SimWorld.Map.View.BuildingRole.Store));
            Assert.IsFalse(BuildFinishedNotice.Announces(SimWorld.Map.View.BuildingRole.Room), "A room closing is not a build.");
            Assert.IsFalse(BuildFinishedNotice.Announces(SimWorld.Map.View.BuildingRole.Bench), "Benches are many and small.");
            Assert.AreEqual("2 more finished.", BuildFinishedNotice.MoreText(2));
        }

        [Test]
        public void TheMoodHoverSaysWhatWeighsOnThemMost()
        {
            Assert.AreEqual("Weighing on them most: stung by harsh words (-8 mood).", RosterPanel.WorstThoughtTip("Stung by harsh words", -7.6f));
            Assert.IsNull(RosterPanel.WorstThoughtTip(null, 0f), "Nothing weighs on them: no hover.");
        }

        [Test]
        public void TheFieldButtonsAreTheCoresFieldCropsAndSayWhenNobodyCanSowOne()
        {
            var world = new PanelTestWorld();
            try
            {
                world.StartedShell(out int _);
                IReadOnlyList<SimWorld.Map.View.SowableCrop> crops = SimWorld.Map.View.LeverCatalogue.SowableCrops();
                Assert.IsNotEmpty(crops, "A settlement is open, so the core lists its crops.");
                CollectionAssert.AreEqual(crops.Where(c => !c.IsTree).Select(c => c.DefName).ToList(), BuildPanel.Crops,
                    "Every field crop the core can sow has a button, in the core's order.");
                foreach (SimWorld.Map.View.SowableCrop c in crops.Where(c => !c.IsTree))
                    Assert.AreEqual(c.CanSowNow ? null : c.Reason, BuildPanel.CropTip(c.DefName, crops), c.DefName);
            }
            finally
            {
                world.Dispose();
            }
        }

        [Test]
        public void TheInspectorCallsAPlanAndASiteUnderConstructionByWhatCancellingThemDoes()
        {
            Assert.AreEqual("Cancel plan", CellInspector.CancelPlanLabel);
            Assert.AreEqual("Stop building", CellInspector.StopBuildingLabel);
            StringAssert.Contains("Materials go back on the ground", CellInspector.StopBuildingTip,
                "Stopping a site says what becomes of what was brought for it.");
        }
    }
}
