using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The era beside the status bar's place: the era reached, the next and its gates done
    /// (<see cref="GodViewSnapshot.Era"/>), and on a click the missing gates with whether each can start now.
    /// </summary>
    public sealed class EraReadoutTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        [TestCase("Sticks and stones", "Agrarian", 3, 7, "Sticks and stones  ·  next Agrarian 3/7")]
        [TestCase(null, "Sticks and stones", 1, 4, "Toward Sticks and stones  1/4")]
        [TestCase("Information", null, 0, 0, "Information  ·  every era reached")]
        public void TheEraSaysWhatIsReachedAndWhatIsNext(string reached, string frontier, int done, int total, string expected)
        {
            Assert.AreEqual(expected, SettlementStatusBar.EraText(reached, frontier, done, total));
        }

        [Test]
        public void AGateSaysWhetherItCanStartAndWhatItWaitsOn()
        {
            Assert.AreEqual("Pottery: can start now", SettlementStatusBar.GateText("Pottery", false, true, 0f, new string[0]));
            Assert.AreEqual("Pottery: being researched, 40%", SettlementStatusBar.GateText("Pottery", true, true, 0.4f, new string[0]));
            Assert.AreEqual("Smithing: needs Bronze working, Fire",
                SettlementStatusBar.GateText("Smithing", false, false, 0f, new[] { "Bronze working", "Fire" }));
            Assert.AreEqual("Weaving: can start now (25% done)", SettlementStatusBar.GateText("Weaving", false, true, 0.25f, new string[0]));
        }

        [Test]
        public void InAGameTheBarShowsTheSeamsEraAndItsMissingGates()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            UiShell shell = _world.StartedShell(out _);
            EraOutlook era = GodViewSnapshot.Capture().Era;

            Assert.AreEqual(SettlementStatusBar.EraText(era.ReachedEraLabel, era.FrontierEraLabel, era.GatesFinished, era.GatesTotal),
                shell.StatusBar.ShownEra);
            Assert.IsNotNull(era.FrontierEraLabel, "A new game has an era to work toward.");
            Assert.Greater(era.MissingGates.Count, 0, "A new game has gates still to research.");

            Assert.IsFalse(shell.StatusBar.GatesOpen);
            shell.StatusBar.ToggleGates();
            Assert.IsTrue(shell.StatusBar.GatesOpen);
            var expected = new List<string>();
            foreach (EraGateLine g in era.MissingGates)
            {
                expected.Add(SettlementStatusBar.GateText(g.Label, g.IsCurrent, g.CanStartNow, g.ProgressPercent, g.LockedBehind));
            }
            CollectionAssert.AreEqual(expected, shell.StatusBar.ShownGates);

            shell.StatusBar.ToggleGates();
            Assert.IsFalse(shell.StatusBar.GatesOpen);
        }
    }
}
