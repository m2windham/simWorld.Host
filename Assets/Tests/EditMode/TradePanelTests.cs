using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The Trade screen (<see cref="TradePanel"/>): with no caravan it says so; with one it lists exactly the
    /// seam's goods and counts and prices, and its Buy and Sell go through <see cref="GodCommands.BuyFromTrader"/>
    /// and <see cref="GodCommands.SellToTrader"/> with the core's answer shown verbatim.
    ///
    /// <para/>The shipped start is solo, and no caravan comes for days, so the test lands one through the
    /// core's own <see cref="TraderArrival.Land"/>, as the core's trade tests do. That is fixture setup; the
    /// screen itself only reads the seam.
    /// </summary>
    public sealed class TradePanelTests
    {
        private const int WoodInCaravan = 5;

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

        [TestCase(0, "0 h")]
        [TestCase(2500 * 5, "5 h")]
        [TestCase(60000 * 2 + 2500 * 3, "2 d 3 h")]
        public void ADurationIsDaysAndHours(int ticks, string expected)
        {
            Assert.AreEqual(expected, TradePanel.Duration(ticks));
        }

        [Test]
        public void WithNoCaravanTheScreenSaysSo()
        {
            UiShell shell = _world.StartedShell(out int _);
            Assert.AreEqual(0, GodViewSnapshot.Capture().VisitingTraders.Count, "Precondition: the solo start has no caravan.");
            Assert.IsTrue(shell.RegisterTabs.Click(RegisterTab.Trade));
            Assert.AreEqual("Trade", shell.Register.ShownTitle);
            Assert.AreEqual(TradePanel.NoCaravan, shell.Register.Trade.ShownEmpty);
            CollectionAssert.IsEmpty(shell.Register.Trade.ShownRows);
        }

        [Test]
        public void ACaravansLinesAreTheSeamsGoodsCountsAndPrices()
        {
            UiShell shell = _world.StartedShell(out int tile);
            LandCaravan(tile);
            shell.RegisterTabs.Click(RegisterTab.Trade);
            TradePanel panel = shell.Register.Trade;

            IReadOnlyList<VisitingTraderView> traders = GodViewSnapshot.Capture().VisitingTraders;
            Assert.AreEqual(1, traders.Count);
            VisitingTraderView trader = traders[0];
            Assert.IsNull(panel.ShownEmpty);
            Assert.AreEqual(new[] { TradePanel.Title(trader) + " / " + TradePanel.Details(trader) }, panel.ShownHeaders);
            StringAssert.Contains(trader.SettlementName, panel.ShownHeaders[0]);
            StringAssert.Contains(trader.TraderKindLabel, panel.ShownHeaders[0]);

            Assert.AreEqual(trader.Goods.Count, panel.ShownRows.Count);
            for (int i = 0; i < trader.Goods.Count; i++)
            {
                TradeLineView g = trader.Goods[i];
                Assert.AreEqual(
                    trader.SettlementName + " | " + g.Label + " | " + g.CountTraderHas + " | " + g.CountSettlementHas + " | "
                    + TradePanel.Price(g.UnitBuyPrice) + " | " + TradePanel.Price(g.UnitSellPrice) + " | "
                    + string.Join(", ", TradePanel.Controls(g)),
                    panel.ShownRows[i], $"'{g.DefName}' as the seam gave it.");
                if (g.CountTraderHas == 0) Assert.IsFalse(panel.Click(tile, g.DefName, buy: true, step: 1), "Nothing to buy, no Buy.");
                if (g.CountSettlementHas == 0) Assert.IsFalse(panel.Click(tile, g.DefName, buy: false, step: 1), "Nothing held, no Sell.");
            }
            Assert.IsTrue(trader.Goods.Any(g => g.DefName == "WoodLog" && g.CountTraderHas == WoodInCaravan));
        }

        [Test]
        public void BuyingMoreThanTheCaravanCarriesShowsTheCoresRefusal()
        {
            UiShell shell = _world.StartedShell(out int tile);
            LandCaravan(tile);
            shell.RegisterTabs.Click(RegisterTab.Trade);
            TradePanel panel = shell.Register.Trade;

            Assert.IsTrue(panel.Click(tile, "WoodLog", buy: true, step: 10));
            GodCommandResult expected = GodCommands.BuyFromTrader(tile, "WoodLog", 10);
            Assert.AreEqual(GodCommandOutcome.Refused, expected.Outcome, "Precondition: the caravan carries fewer than 10.");
            Assert.AreEqual(expected.Reason, panel.ShownFeedback, "The core's reason, verbatim.");
            StringAssert.Contains("carries only " + WoodInCaravan, panel.ShownFeedback);
        }

        [Test]
        public void SellingGoesThroughTheCoreAndTheScreenReReads()
        {
            UiShell shell = _world.StartedShell(out int tile);
            LandCaravan(tile);
            shell.RegisterTabs.Click(RegisterTab.Trade);
            TradePanel panel = shell.Register.Trade;

            VisitingTraderView trader = GodViewSnapshot.Capture().VisitingTraders[0];
            TradeLineView held = trader.Goods.FirstOrDefault(g => g.CountSettlementHas > 0 && g.UnitSellPrice <= trader.TraderSilver);
            if (held == null) Assert.Inconclusive("The new settlement held nothing the caravan could pay for; Sell was not exercised.");

            Assert.IsTrue(panel.Click(tile, held.DefName, buy: false, step: 1));
            StringAssert.StartsWith(trader.SettlementName + " sold 1 " + held.Label + " for ", panel.ShownFeedback, "The core's sentence.");

            TradeLineView after = GodViewSnapshot.Capture().VisitingTraders[0].Goods.First(g => g.DefName == held.DefName);
            Assert.AreEqual(held.CountSettlementHas - 1, after.CountSettlementHas, "The click went through the core.");
            int row = GodViewSnapshot.Capture().VisitingTraders[0].Goods.ToList().FindIndex(g => g.DefName == held.DefName);
            StringAssert.Contains(" | " + after.CountSettlementHas + " | ", panel.ShownRows[row], "The screen re-read the seam.");
        }

        /// <summary>A caravan on <paramref name="tile"/> with a fixed stock: a little wood and a purse.</summary>
        private static void LandCaravan(int tile)
        {
            SimWorld.World.Settlement host = AttentionManager.SettlementAt(tile);
            Assert.IsNotNull(host);
            var stock = new List<(ThingDef def, int count)>
            {
                (DefDatabase<ThingDef>.GetNamed("WoodLog"), WoodInCaravan),
                (DefDatabase<ThingDef>.GetNamed("Silver"), 2000),
            };
            TraderCaravan caravan = TraderArrival.Land(
                host, DefDatabase<TraderKindDef>.GetNamed("Caravan_Tribal_BulkGoods"), null, stock, new RandomStream(4242));
            Assert.IsNotNull(caravan, "The caravan landed.");
        }
    }
}
