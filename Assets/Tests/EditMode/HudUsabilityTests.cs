using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.Alerts;
using SimWorld.God.View;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The HUD's usability round of 2026-12-22: critical alerts first and marked, alert labels that wrap rather than
    /// shrink past 14 px, an objective card that reads progress as the era panel does and holds a refusal long enough
    /// to read, event marks that do not age while the game is paused, a needs row that says every reason, a stock card
    /// that scrolls rather than running off the screen, and dock tooltips that name their key.
    /// </summary>
    public sealed class HudUsabilityTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp() => _world = new PanelTestWorld();

        [TearDown]
        public void TearDown() => _world.Dispose();

        // ---- the alerts strip ----

        [Test]
        public void CriticalThenHighThenConditionsThenTheRest()
        {
            var alerts = new[] { AlertPriority.Medium, AlertPriority.Critical, AlertPriority.High, AlertPriority.Medium, AlertPriority.Critical };
            var expected = new List<(bool condition, int index)>
            {
                (false, 1), (false, 4),   // critical, in the core's order
                (false, 2),               // high
                (true, 0), (true, 1),     // the drought and the heat wave
                (false, 0), (false, 3),   // the rest
            };
            CollectionAssert.AreEqual(expected, AlertsStrip.ChipOrder(alerts, 2));
        }

        [Test]
        public void WithNoConditionsTheCoresOrderStands()
        {
            var alerts = new[] { AlertPriority.Critical, AlertPriority.High, AlertPriority.Medium };
            CollectionAssert.AreEqual(new List<(bool, int)> { (false, 0), (false, 1), (false, 2) }, AlertsStrip.ChipOrder(alerts, 0));
            CollectionAssert.AreEqual(new List<(bool, int)> { (true, 0) }, AlertsStrip.ChipOrder(new AlertPriority[0], 1));
        }

        [Test]
        public void ACriticalChipIsTintedTowardDanger()
        {
            Color fill = AlertsStrip.CriticalFill;
            Assert.AreNotEqual(UiStyle.CardFill, fill);
            Assert.Less(ColourDistance(fill, UiStyle.CardBad), ColourDistance(UiStyle.CardFill, UiStyle.CardBad),
                "Nearer the danger colour than the plain chip is.");
        }

        [Test]
        public void ALongLabelWrapsRatherThanShrinkingPastFourteen()
        {
            float room = AlertsStrip.LabelRoom;
            Assert.AreEqual((UiStyle.SmallSize, false), AlertsStrip.LabelFit(room - 1f, room), "Fits: full size, one line.");
            Assert.AreEqual((AlertsStrip.MinLabelSize, false), AlertsStrip.LabelFit(room * 1.1f, room), "A little long: 14 px, one line.");
            Assert.AreEqual((AlertsStrip.MinLabelSize, true), AlertsStrip.LabelFit(room * 2f, room), "Long: 14 px, two lines.");
            Assert.GreaterOrEqual(AlertsStrip.MinLabelSize, 14);
            Assert.Greater(AlertsStrip.TallHeight, AlertsStrip.Height);
        }

        [Test]
        public void TallChipsGiveWayToTheMoreChip()
        {
            float h = AlertsStrip.Height, tall = AlertsStrip.TallHeight, gap = UiStyle.Spacing;
            Assert.AreEqual(3, AlertsStrip.FittingHeights(3 * h + 2 * gap, new[] { h, h, h }, 3), "All fit: all drawn.");
            // Three tall chips do not fit where three short ones did: two, and the "+1 more" chip under them.
            Assert.AreEqual(2, AlertsStrip.FittingHeights(h + 2 * tall + 2 * gap + 1f, new[] { tall, tall, tall }, 3));
            // More to show than measured: room is kept for the "+N more" chip even when the measured ones fit.
            Assert.AreEqual(2, AlertsStrip.FittingHeights(3 * h + 2 * gap, new[] { h, h, h }, 5));
            Assert.AreEqual(1, AlertsStrip.FittingHeights(1f, new[] { tall }, 4), "Never none.");
        }

        // ---- the objective card ----

        [Test]
        public void TheObjectiveHeadIsTheEraPanelsHead()
        {
            foreach (float progress in new[] { 0f, 0.43f, 0.999f, 1f })
            {
                string head = ObjectiveCard.ObjectiveText("Bronze age", progress, null);
                StringAssert.StartsWith(head + "  ·  ", EraPanel.ProgressText("Bronze age", progress, 6, 7, 0, 2),
                    "The card and the era panel read the same progress the same way.");
            }
        }

        [Test]
        public void TheObjectiveCardAndTheEraPanelAgreeInAGame()
        {
            UiShell shell = _world.StartedShell(out int _);
            EraOutlook era = GodViewSnapshot.Capture().Era;
            Assume.That(era.NextEraLabel, Is.Not.Null, "The start era has a next one.");
            Assume.That(shell.Objective.gameObject.activeSelf, "The objective shows over the map.");

            shell.StatusBar.ToggleGates();
            string panel = shell.StatusBar.EraPanel.ShownProgress;
            string tip = shell.Objective.ShownTip;
            Assert.AreEqual(panel, tip.Split('\n')[0], "The card's hover is the era panel's line, word for word.");
            string head = shell.Objective.ShownLine.Split(new[] { "  ·  " }, System.StringSplitOptions.None)[0];
            StringAssert.StartsWith(head, panel, "The card's head is the panel's.");
            StringAssert.EndsWith(ObjectiveCard.ClickHint, tip, "The hover says what a click does.");
        }

        [Test]
        public void ARefusalStaysUpLongEnoughToRead()
        {
            UiShell shell = _world.StartedShell(out int _);
            EraOutlook era = GodViewSnapshot.Capture().Era;
            Assume.That(era.NextEraLabel, Is.Not.Null, "The start era has a next one.");
            ObjectiveCard card = shell.Objective;
            float now = 100f;
            card.Clock = () => now;

            card.ShowRefusal("Nobody can study that yet.");
            now += 0.5f;
            card.Render(era);
            StringAssert.EndsWith("Nobody can study that yet.", card.ShownLine, "The next refresh keeps it.");
            now += ObjectiveCard.RefusalSeconds - 1f;
            card.Render(era);
            StringAssert.EndsWith("Nobody can study that yet.", card.ShownLine);
            now += 1f;
            card.Render(era);
            StringAssert.DoesNotEndWith("Nobody can study that yet.", card.ShownLine, "Gone once its time is up.");

            Assert.IsTrue(ObjectiveCard.HoldsRefusal(10f, 10f + ObjectiveCard.RefusalSeconds - 0.01f));
            Assert.IsFalse(ObjectiveCard.HoldsRefusal(10f, 10f + ObjectiveCard.RefusalSeconds));
        }

        [Test]
        public void AClickOnTheCardClearsTheRefusalAndAsksForTheEraPanel()
        {
            UiShell shell = _world.StartedShell(out int _);
            EraOutlook era = GodViewSnapshot.Capture().Era;
            Assume.That(era.NextEraLabel, Is.Not.Null, "The start era has a next one.");
            ObjectiveCard card = shell.Objective;
            int opened = 0;
            card.Opened += () => opened++;
            card.Clock = () => 5f;

            card.ShowRefusal("Nobody can study that yet.");
            card.Open();
            card.Render(era);
            Assert.AreEqual(1, opened, "Opened is raised once.");
            StringAssert.DoesNotEndWith("Nobody can study that yet.", card.ShownLine, "The click put the step back.");
            Assert.IsNotNull(card.GetComponent<UnityEngine.UI.Button>(), "The card's body is a button.");
        }

        // ---- event marks ----

        [Test]
        public void MarksDoNotAgeWhileTheGameIsPaused()
        {
            float clock = 0f;
            int tick = 1000;
            clock = EventMarkers.RunClock(clock, 0.5f, int.MinValue, tick);
            Assert.AreEqual(0f, clock, "The first poll only sets where the tick stands.");

            // Paused for two real minutes: the tick stands still, and so does the marks' clock.
            for (int i = 0; i < 240; i++) clock = EventMarkers.RunClock(clock, 0.5f, tick, tick);
            Assert.AreEqual(0f, clock);
            Assert.IsTrue(EventMarkers.Live(tick, tick, 0f, clock), "A mark seen at the pause is still up after it.");

            // Running, it ages in real seconds whatever the speed.
            for (int i = 0; i < 100; i++)
            {
                clock = EventMarkers.RunClock(clock, 0.5f, tick, tick + 60);
                tick += 60;
            }
            Assert.AreEqual(50f, clock, 0.001f);
            Assert.IsFalse(EventMarkers.Live(1000, 1000 + 60, 0f, clock), "Past LifeSeconds of running it is gone.");

            Assert.AreEqual(clock, EventMarkers.RunClock(clock, 0.5f, tick, tick - 5000), "A load taking the tick back does not age them.");
        }

        // ---- needs you ----

        [Test]
        public void ANeedsRowSaysEveryReason()
        {
            var reasons = new[] { AttentionReason.Starving, AttentionReason.Sick, AttentionReason.Hungry };
            Assert.AreEqual("Tam is starving.\nAlso: Sick  ·  Very hungry", NeedsYou.RowTip("Tam is starving.", reasons));
            Assert.AreEqual("Tam is sick.", NeedsYou.RowTip("Tam is sick.", new[] { AttentionReason.Sick }), "One reason: the sentence alone.");
            Assert.Greater(NeedsYou.Width - NeedsYou.NameMinWidth - NeedsYou.ReasonMinWidth, 60f, "Room left over for a long name.");
        }

        // ---- stock ----

        [Test]
        public void TheOpenedStockScrollsWithinTenLines()
        {
            Assert.AreEqual(StockReadout.ViewHeight(StockReadout.VisibleLines), StockReadout.ViewHeight(StockReadout.FullLines + 1),
                "Opened out, the card is no taller than its visible lines.");
            Assert.Less(StockReadout.ViewHeight(StockReadout.FullLines + 1), UiStyle.ReferenceResolution.y * 0.4f,
                "It leaves the right edge to the alerts.");
            Assert.AreEqual(5 * StockReadout.IconSize + 4f, StockReadout.ViewHeight(5), 0.01f, "Folded, every line shows.");
            Assert.AreEqual(0f, StockReadout.ViewHeight(0));
        }

        // ---- the dock ----

        [Test]
        public void TheDockSaysItsKeysAndItsCountIsReadable()
        {
            foreach (var (label, _, _) in RegisterTabs.Items)
            {
                string key = DockKeys.Name(label);
                Assert.IsNotNull(key, label);
                StringAssert.EndsWith("[" + key + "]", RegisterTabs.TooltipFor(label), label);
                StringAssert.StartsWith(RegisterTabs.TipFor(label), RegisterTabs.TooltipFor(label), label);
            }
            Assert.GreaterOrEqual(RegisterTabs.CountSize, 14);
        }

        private static float ColourDistance(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
    }
}
