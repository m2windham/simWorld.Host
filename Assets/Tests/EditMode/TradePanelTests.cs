using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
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

        [TestCase(0, "under an hour")]
        [TestCase(2500 * 5, "5 hours")]
        [TestCase(60000 * 2 + 2500 * 3, "2 days 3 hours")]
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
            Assert.IsNull(trader.FactionGoodwill, "Precondition: a caravan of no civilization.");
            Assert.AreEqual(new[] { TradePanel.Title(trader) + " / " + TradePanel.Details(trader) + " / " + TradePanel.TrustText(trader) },
                panel.ShownHeaders, "No civilization: no gift line, and trade is allowed.");
            StringAssert.Contains(trader.SettlementName, panel.ShownHeaders[0]);
            StringAssert.Contains(trader.TraderKindLabel, panel.ShownHeaders[0]);
            StringAssert.Contains("Trust: " + trader.TrustTier, panel.ShownHeaders[0]);

            Assert.AreEqual(trader.Goods.Count, panel.ShownRows.Count);
            for (int i = 0; i < trader.Goods.Count; i++)
            {
                TradeLineView g = trader.Goods[i];
                Assert.AreEqual(
                    trader.SettlementName + " | " + g.Label + " | " + g.CountTraderHas + " | " + g.CountSettlementHas + " | "
                    + TradePanel.Price(g.UnitBuyPrice) + " | " + TradePanel.Price(g.UnitSellPrice) + " | "
                    + TradePanel.GiftAllText(trader, g) + " | " + string.Join(", ", TradePanel.Controls(trader, g)),
                    panel.ShownRows[i], $"'{g.DefName}' as the seam gave it: the seam's unit prices, never re-factored.");
                StringAssert.DoesNotContain("Gift", panel.ShownRows[i], "A caravan of no civilization has nobody to give to.");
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
            StringAssert.StartsWith(trader.SettlementName + " sold 1 " + DefDatabase<ThingDef>.GetNamed(held.DefName).LabelFor(1) + " for ", panel.ShownFeedback, "The core's sentence.");

            TradeLineView after = GodViewSnapshot.Capture().VisitingTraders[0].Goods.First(g => g.DefName == held.DefName);
            Assert.AreEqual(held.CountSettlementHas - 1, after.CountSettlementHas, "The click went through the core.");
            int row = GodViewSnapshot.Capture().VisitingTraders[0].Goods.ToList().FindIndex(g => g.DefName == held.DefName);
            StringAssert.Contains(" | " + after.CountSettlementHas + " | ", panel.ShownRows[row], "The screen re-read the seam.");
        }

        [TestCase(1f, 1f, "Normal prices")]
        [TestCase(1.15f, 1f / 1.15f, "Buy +15%, sell -13%")]
        [TestCase(0.9f, 1f / 0.9f, "Buy -10%, sell +11%")]
        public void ThePriceEffectIsTheTwoFactorsInWords(float buy, float sell, string expected)
        {
            Assert.AreEqual(expected, TradePanel.PriceEffect(buy, sell));
        }

        [Test]
        public void ACivilizationsCaravanShowsTrustAndAGiftGoesThroughTheCore()
        {
            UiShell shell = _world.StartedShell(out int tile, solo: false);
            Faction rival = PeacefulRival();
            LandCaravan(tile, rival);
            shell.RegisterTabs.Click(RegisterTab.Trade);
            TradePanel panel = shell.Register.Trade;

            VisitingTraderView trader = GodViewSnapshot.Capture().VisitingTraders.Single();
            Assert.IsNotNull(trader.FactionGoodwill, "Precondition: the caravan has a civilization.");
            StringAssert.Contains(TradePanel.TrustText(trader), panel.ShownHeaders[0]);
            StringAssert.Contains("goodwill " + trader.FactionGoodwill.Value, panel.ShownHeaders[0]);
            // The price effect sits on the trust line's hover; the columns already carry it (UI round 2, batch 5).
            StringAssert.EndsWith(TradePanel.PriceEffect(trader.TrustBuyPriceFactor, trader.TrustSellPriceFactor), panel.ShownTrustTip);

            TradeLineView held = trader.Goods.FirstOrDefault(g => g.CountSettlementHas > 0);
            Assert.IsNotNull(held, "Precondition: the settlement holds something to give.");
            StringAssert.Contains(" | +" + held.GoodwillIfAllGifted + " | ", panel.ShownRows[trader.Goods.ToList().IndexOf(held)],
                "The goodwill giving all of it would win, as the seam computed it.");

            Assert.IsTrue(panel.Click(tile, held.DefName, TradePanel.Move.Gift, 1));
            StringAssert.StartsWith(trader.SettlementName + " gave 1 " + DefDatabase<ThingDef>.GetNamed(held.DefName).LabelFor(1) + " (worth ", panel.ShownFeedback, "The core's sentence.");
            StringAssert.Contains(" to " + rival.name + ".", panel.ShownFeedback);
            TradeLineView after = GodViewSnapshot.Capture().VisitingTraders.Single().Goods.First(g => g.DefName == held.DefName);
            Assert.AreEqual(held.CountSettlementHas - 1, after.CountSettlementHas, "The gift went through the core.");
        }

        [Test]
        public void AtWarTradeIsNotOfferedTheGiftIsAndAStaleBuyShowsTheCoresRefusal()
        {
            UiShell shell = _world.StartedShell(out int tile, solo: false);
            Faction rival = PeacefulRival();
            LandCaravan(tile, rival);
            shell.RegisterTabs.Click(RegisterTab.Trade);
            TradePanel panel = shell.Register.Trade;
            Assert.IsTrue(GodViewSnapshot.Capture().VisitingTraders.Single().TrustAllowsTrade, "Precondition: trade at peace.");

            // War is declared elsewhere; the screen still shows the peaceful read, so Buy is still on screen.
            Assert.AreEqual(GodCommandOutcome.Done, GodCommands.DeclareWar(rival.loadID).Outcome);
            GodCommandResult expected = GodCommands.BuyFromTrader(tile, "WoodLog", 1);
            Assert.AreEqual(GodCommandOutcome.Refused, expected.Outcome);
            Assert.IsTrue(panel.Click(tile, "WoodLog", TradePanel.Move.Buy, 1));
            Assert.AreEqual(expected.Reason, panel.ShownFeedback, "The core's refusal, verbatim.");

            // The click re-read the seam: at war there is no Buy or Sell, the core's own sentence says why, and
            // Gift stays.
            VisitingTraderView trader = GodViewSnapshot.Capture().VisitingTraders.Single();
            Assert.IsFalse(trader.TrustAllowsTrade);
            Assert.AreEqual(trader.TrustReason, TradePanel.NoTradeText(trader), "The seam's sentence, verbatim.");
            Assert.AreEqual(rival.name + " will not trade with us: we are at war.", trader.TrustReason);
            Assert.IsTrue(panel.ShownHeaders[0].Split(new[] { " / " }, System.StringSplitOptions.None).Contains(expected.Reason),
                "The screen says what the command refuses with, as its own line.");
            Assert.IsFalse(panel.Click(tile, "WoodLog", TradePanel.Move.Buy, 1), "No Buy at war.");
            foreach (string row in panel.ShownRows)
            {
                StringAssert.DoesNotContain("Buy ", row);
                StringAssert.DoesNotContain("Sell ", row);
            }
            Assert.IsTrue(panel.ShownRows.Any(r => r.Contains("Gift 1")), "A gift is still accepted at war.");
        }

        [Test]
        public void GivingSilverGoesThroughTheCore()
        {
            UiShell shell = _world.StartedShell(out int tile, solo: false);
            Faction rival = PeacefulRival();
            LandCaravan(tile, rival);
            shell.RegisterTabs.Click(RegisterTab.Trade);
            TradePanel panel = shell.Register.Trade;

            // Earn some silver first, through the panel, so there is some to give.
            VisitingTraderView trader = GodViewSnapshot.Capture().VisitingTraders.Single();
            TradeLineView held = trader.Goods.FirstOrDefault(g => g.CountSettlementHas >= 10 && g.UnitSellPrice > 1f);
            if (held != null) panel.Click(tile, held.DefName, TradePanel.Move.Sell, 10);
            trader = GodViewSnapshot.Capture().VisitingTraders.Single();
            if (TradePanel.SilverGiftText(trader) == null) Assert.Inconclusive("The settlement held no silver to give.");
            StringAssert.Contains(TradePanel.SilverGiftText(trader), panel.ShownHeaders[0]);

            Assert.IsTrue(panel.ClickGiftSilver(tile, TradePanel.SilverSteps[0]));
            int step = TradePanel.SilverSteps[0];
            if (trader.SettlementSilver >= step)
            {
                StringAssert.StartsWith(trader.SettlementName + " gave " + step + " " + DefDatabase<ThingDef>.GetNamed("Silver").LabelFor(step), panel.ShownFeedback, "The core's sentence.");
                Assert.AreEqual(trader.SettlementSilver - step, GodViewSnapshot.Capture().VisitingTraders.Single().SettlementSilver);
            }
            else
            {
                StringAssert.Contains("holds only " + trader.SettlementSilver, panel.ShownFeedback, "The core's refusal.");
            }
        }

        /// <summary>A rival civilization at peace with the player and not a permanent enemy.</summary>
        private static Faction PeacefulRival()
        {
            Faction player = Find.FactionManager.OfPlayer;
            Faction rival = Find.FactionManager.AllFactionsListForReading
                .FirstOrDefault(f => f != player && !f.defeated && !f.def.permanentEnemy && !player.WarWith(f)
                    && GodViewSnapshot.Capture().Civilizations.Any(c => c.CivilizationId == f.loadID && c.Standing != DiplomaticStanding.Hostile));
            Assert.IsNotNull(rival, "Precondition: a populated start holds a peaceful rival.");
            return rival;
        }

        /// <summary>A caravan on <paramref name="tile"/> with a fixed stock: a little wood and a purse.</summary>
        private static void LandCaravan(int tile, Faction faction = null)
        {
            SimWorld.World.Settlement host = AttentionManager.SettlementAt(tile);
            Assert.IsNotNull(host);
            var stock = new List<(ThingDef def, int count)>
            {
                (DefDatabase<ThingDef>.GetNamed("WoodLog"), WoodInCaravan),
                (DefDatabase<ThingDef>.GetNamed("Silver"), 2000),
            };
            TraderCaravan caravan = TraderArrival.Land(
                host, DefDatabase<TraderKindDef>.GetNamed("Caravan_Tribal_BulkGoods"), faction, stock, new RandomStream(4242));
            Assert.IsNotNull(caravan, "The caravan landed.");
        }
    }
}
