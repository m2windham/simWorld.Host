using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Stock lines and alert chips lead with their icon (<see cref="UiArt.Icon"/>) where the art has one, and
    /// keep their text either way.
    /// </summary>
    public sealed class StockAndAlertIconTests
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

        [Test]
        public void EachStockLineCarriesItsIconOrNoneAndItsTextAlways()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            UiShell shell = _world.StartedShell(out _);
            SettlementSummary town = SettlementStatusBar.FindFocused(GodViewSnapshot.Capture());
            Assert.IsNotNull(town);
            Assert.Greater(town.Stock.Count, 0, "Precondition: the founders carry something.");

            Assert.AreEqual(shell.Stock.ShownLines.Count, shell.Stock.ShownIcons.Count);
            Assert.AreEqual("Nutrition", shell.Stock.ShownIcons[0], "Food leads with the nutrition icon.");
            int listed = Mathf.Min(StockReadout.MaxLines, town.Stock.Count);
            for (int i = 0; i < listed; i++)
            {
                Sprite expected = UiArt.Icon(UiArt.Things, town.Stock[i].DefName);
                Assert.AreEqual(expected != null ? expected.name : null, shell.Stock.ShownIcons[i + 1], town.Stock[i].DefName);
                StringAssert.StartsWith(town.Stock[i].Label + " ", shell.Stock.ShownLines[i + 1], "The text stays.");
            }
        }

        [Test]
        public void AnAlertWithArtGetsItsIcon()
        {
            Assert.IsNotNull(UiArt.Icon(UiArt.Alerts, "Alert_LowFood"), "Precondition: the art has the low-food icon.");
            Assert.IsNull(UiArt.Icon(UiArt.Alerts, "Alert_NoSuchThing"), "A missing icon is null, and the chip keeps its text.");
        }
    }
}
