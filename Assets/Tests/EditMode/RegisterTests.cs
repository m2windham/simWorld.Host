using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.Alerts;
using SimWorld.God.View;
using SimWorld.MindState;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The register screens (<see cref="RegisterWindow"/>): their view models turn the player seam's values
    /// into words without re-ranking or re-deriving them, the tabs open and close one screen at a time, and
    /// with a real game each screen shows exactly what the seam returned. This assembly does not reference
    /// UnityEngine.UI, so the screens are read back through their Shown* properties.
    /// </summary>
    public sealed class RegisterTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp() => CoreContentBootstrap.EnsureLoaded();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        // ---- roster view model ----

        [TestCase(0.62f, CitizenFidelity.Tracked, "62%")]
        [TestCase(0.62f, CitizenFidelity.Coarse, "~62%")]
        [TestCase(0.62f, CitizenFidelity.Sampled, "~62%")]
        [TestCase(1.4f, CitizenFidelity.Tracked, "100%")]
        [TestCase(-0.2f, CitizenFidelity.Tracked, "0%")]
        public void AMeasuredValueIsAPercentAndAnEstimateSaysSo(float fraction, CitizenFidelity fidelity, string expected)
        {
            Assert.AreEqual(expected, RosterPanel.Measured(fraction, fidelity));
        }

        [TestCase(0.5f, MentalBreakIntensity.None, CitizenFidelity.Tracked, "50%")]
        [TestCase(0.2f, MentalBreakIntensity.Minor, CitizenFidelity.Tracked, "20%, low spirits")]
        [TestCase(0.1f, MentalBreakIntensity.Extreme, CitizenFidelity.Coarse, "~10%, at breaking point")]
        [TestCase(0.5f, MentalBreakIntensity.None, CitizenFidelity.NotTracked, "—")]
        public void MoodIsTheLevelAndTheBreakRiskTheCoreReports(float level, MentalBreakIntensity band, CitizenFidelity fidelity, string expected)
        {
            Assert.AreEqual(expected, RosterPanel.MoodText(level, band, fidelity));
        }

        [Test]
        public void AMoodTheCoreDidNotMeasureIsADash()
        {
            Assert.AreEqual("—", RosterPanel.MoodText(null, null, CitizenFidelity.Tracked));
        }

        [TestCase(0.9f, CitizenFidelity.Tracked, false, false, false, "90%")]
        [TestCase(0.3f, CitizenFidelity.Tracked, true, false, true, "30%, down, sick")]
        [TestCase(0.3f, CitizenFidelity.Tracked, true, true, false, "dead")]
        [TestCase(0.3f, CitizenFidelity.NotTracked, false, false, true, "—, sick")]
        public void HealthIsTheFractionAndTheFlagsTheCoreSets(float fraction, CitizenFidelity fidelity, bool downed, bool dead, bool sick, string expected)
        {
            Assert.AreEqual(expected, RosterPanel.HealthText(fraction, fidelity, downed, dead, sick));
        }

        [TestCase("hauling wood", "HaulToCell", "hauling wood")]
        [TestCase("hauling.", "HaulToCell", "hauling")]
        [TestCase(null, "HaulToCell", "Haul")]
        [TestCase("", null, "—")]
        public void TheActivityIsTheCoresWords(string activity, string job, string expected)
        {
            Assert.AreEqual(expected, RosterPanel.JobText(activity, job));
        }

        [Test]
        public void UnlistedPeopleAreCountedNotHidden()
        {
            Assert.IsNull(RosterPanel.FooterText(0));
            Assert.AreEqual("and 7 more nobody is tracking individually", RosterPanel.FooterText(7));
        }

        // ---- work grid view model ----

        [TestCase(0, 1)]
        [TestCase(1, 2)]
        [TestCase(3, 4)]
        [TestCase(4, 0)]
        public void AClickAsksForTheNextPriorityThenNever(int now, int next)
        {
            Assert.AreEqual(WorkPriorityTable.LowestPriority, 4, "Precondition: the core ranks 1-4.");
            Assert.AreEqual(next, WorkPrioritiesPanel.NextPriority(now));
        }

        [Test]
        public void BarredWorkIsNamedWithTheCoresReasonVerbatim()
        {
            Assert.AreEqual("Ada cannot do Doctor, Art: Incapable of caring (trait).",
                WorkPrioritiesPanel.BarredLine("Ada", new[] { "Doctor", "Art" }, "Incapable of caring (trait)."));
            Assert.AreEqual("Ada cannot do Doctor.", WorkPrioritiesPanel.BarredLine("Ada", new[] { "Doctor" }, null));
        }

        [Test]
        public void WithNoEdictInForceNothingStandsAboveTheGrid()
        {
            CollectionAssert.IsEmpty(WorkPrioritiesPanel.StandingOrders(GodViewSnapshot.Capture().Edicts));
        }

        // ---- alerts ----

        // The chips stack down the right edge (2026-12-06): what fits is by height, a chip and its gap at a time.
        [TestCase(1000f, 3, 3)]
        [TestCase(102f, 3, 3)]
        [TestCase(102f, 4, 2)]
        [TestCase(20f, 2, 0)]
        public void ChipsThatDoNotFitAreCountedInAMoreChip(float height, int count, int shown)
        {
            Assert.AreEqual(shown, AlertsStrip.Fitting(height, count));
        }

        [Test]
        public void CriticalAlertsHaveARedDotHighOnesTheAccentTheRestMuted()
        {
            Assert.AreEqual(UiStyle.CardBad, AlertsStrip.Colours(AlertPriority.Critical).fill);
            Assert.AreEqual(UiStyle.Accent, AlertsStrip.Colours(AlertPriority.High).fill);
            Assert.AreEqual(UiStyle.CardMuted, AlertsStrip.Colours(AlertPriority.Medium).fill);
            Assert.AreEqual(UiStyle.CardInk, AlertsStrip.Colours(AlertPriority.Critical).ink, "Light ink on the dark chip.");
        }

        [Test]
        public void TheStripShowsTheFocusedSettlementsAlertsAsTheSeamGivesThem()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                UiShell shell = StartedShell(out int tile);
                List<AlertView> mine = AlertsStrip.ForSettlement(GodViewSnapshot.Capture().Alerts, tile);
                foreach (AlertView a in mine) Assert.AreEqual(tile, a.SettlementTile);

                var labels = new List<string>();
                foreach (AlertView a in mine) labels.Add(a.Label);
                Assert.AreEqual(mine.Count > 0, shell.Alerts.gameObject.activeSelf, "On screen exactly when an alert is up.");
                if (mine.Count == 0)
                {
                    Assert.Inconclusive("No alert was up on the new settlement; the chip path was not exercised.");
                }
                CollectionAssert.IsSubsetOf(shell.Alerts.ShownChips, labels);
                Assert.AreEqual(labels.GetRange(0, shell.Alerts.ShownChips.Count), shell.Alerts.ShownChips, "The core's labels, in the core's order.");

                Assert.IsTrue(shell.Alerts.Toggle(mine[0].DefName));
                Assert.AreEqual(mine[0].Explanation, shell.Alerts.ShownExplanation, "The explanation, verbatim.");
                shell.Alerts.Toggle(mine[0].DefName);
                Assert.IsNull(shell.Alerts.ShownExplanation);
            }
            finally
            {
                Find.Reset();
            }
        }

        [Test]
        public void UnderThePointerTheStripHoldsStillAndRedrawsWhenItLeaves()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                UiShell shell = StartedShell(out int tile);
                List<AlertView> mine = AlertsStrip.ForSettlement(GodViewSnapshot.Capture().Alerts, tile);
                if (mine.Count == 0) Assert.Inconclusive("No alert was up on the new settlement.");
                var before = new List<string>(shell.Alerts.ShownChips);
                Assert.IsTrue(shell.Alerts.Toggle(mine[0].DefName));

                shell.Alerts.Holding = true;
                shell.Alerts.Render(System.Array.Empty<AlertView>(), tile);
                Assert.AreEqual(before, shell.Alerts.ShownChips, "Held: the chips under the pointer stay put.");
                Assert.IsTrue(shell.Alerts.gameObject.activeSelf);

                shell.Alerts.TrackPointer(new Vector2(-10000f, -10000f));
                Assert.IsFalse(shell.Alerts.Holding);
                Assert.IsFalse(shell.Alerts.gameObject.activeSelf, "Pointer gone: the held refresh is drawn.");
                Assert.IsNull(shell.Alerts.ShownExplanation);
            }
            finally
            {
                Find.Reset();
            }
        }

        [Test]
        public void AClickWhereAStripJustWentIsSwallowedThenTheMapsAgain()
        {
            UiShell shell = NewShell();
            shell.Alerts.gameObject.SetActive(false);
            shell.Alerts.SetLastPlace(new Rect(100f, 600f, 400f, 30f), 10f);
            Assert.IsTrue(shell.Alerts.SwallowsClick(new Vector2(200f, 615f), 10.2f));
            Assert.IsFalse(shell.Alerts.SwallowsClick(new Vector2(200f, 615f), 10f + AlertsStrip.ClickGraceSeconds + 0.1f), "Later, the map's.");
            Assert.IsFalse(shell.Alerts.SwallowsClick(new Vector2(200f, 300f), 10.2f), "Elsewhere, the map's.");
        }

        [Test]
        public void EscapeClosesAnOpenExplanationFirst()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                UiShell shell = StartedShell(out int tile);
                List<AlertView> mine = AlertsStrip.ForSettlement(GodViewSnapshot.Capture().Alerts, tile);
                if (mine.Count == 0) Assert.Inconclusive("No alert was up on the new settlement.");
                shell.Alerts.Toggle(mine[0].DefName);
                shell.Escape();
                Assert.IsNull(shell.Alerts.ShownExplanation);
                Assert.IsFalse(shell.Alerts.Collapse(), "Nothing left to close.");
            }
            finally
            {
                Find.Reset();
            }
        }

        [TestCase(1280f, 720f)]
        [TestCase(1176f, 591f)]
        public void TheChipsStandDownTheRightAndTheWindowBetweenTheCardsAndTheDock(float screenWidth, float screenHeight)
        {
            UiShell shell = NewShell();
            RectTransform canvas = CanvasFor(shell, screenWidth, screenHeight);
            shell.Alerts.gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();

            Rect strip = RectIn(canvas, shell.Alerts.transform);
            Rect bar = RectIn(canvas, shell.StatusBar.transform);
            Assert.LessOrEqual(strip.yMax, bar.yMin, "The chips are under the top cards.");
            Assert.LessOrEqual(canvas.rect.xMax - strip.xMax, 8.5f, "The chips stand against the right edge.");
            Assert.Greater(strip.height, AlertsStrip.Height * 3f, "There is room for a few chips.");

            // Build opens its column against the right edge, and the chips step left of it.
            shell.SetBuildOpen(true);
            Canvas.ForceUpdateCanvases();
            Rect edicts = RectIn(canvas, shell.Edicts.transform);
            Rect moved = RectIn(canvas, shell.Alerts.transform);
            Assert.LessOrEqual(moved.xMax, edicts.xMin, "The chips are left of the build column.");
            shell.SetBuildOpen(false);

            shell.RegisterTabs.Click(RegisterTab.Citizens);
            Canvas.ForceUpdateCanvases();
            Rect window = RectIn(canvas, shell.Register.transform);
            Rect dock = RectIn(canvas, shell.RegisterTabs.transform);
            strip = RectIn(canvas, shell.Alerts.transform);
            Assert.LessOrEqual(window.yMax, bar.yMin, "The window starts under the top cards.");
            Assert.LessOrEqual(window.xMax, strip.xMin, "The window is left of the chips.");
            Assert.GreaterOrEqual(window.yMin, dock.yMax, "The window ends over the dock, which stays to switch pages.");
            Assert.GreaterOrEqual(window.xMin, canvas.rect.xMin, "The window starts on the screen.");
        }

        // ---- letters ----

        [TestCase(0, "Day 1, 0h")]
        [TestCase(2499, "Day 1, 0h")]
        [TestCase(60000 + 14 * 2500, "Day 2, 14h")]
        public void WithNoGameADayIsCountedFromTheStart(int tick, string expected)
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            Assert.AreEqual(expected, LettersPanel.WhenText(tick));
        }

        [Test]
        public void InAGameADateIsTheStatusBarsCalendar()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                UiShell shell = StartedShell(out int _);
                GodViewSnapshot snapshot = GodViewSnapshot.Capture();
                Assert.AreEqual(snapshot.DateShortLabel, LettersPanel.WhenText(snapshot.TicksGame), "Now, dated both ways, reads the same.");
                Assert.AreEqual(snapshot.DateTimeLabel, LettersPanel.WhenFullText(snapshot.TicksGame), "The long date is the card's tooltip.");
                Assert.AreEqual(shell.StatusBar.ShownDate, LettersPanel.WhenText(snapshot.TicksGame));
            }
            finally
            {
                Find.Reset();
            }
        }

        [Test]
        public void TheWorkGridSaysWhatOnOffMeans()
        {
            UiShell shell = NewShell();
            shell.RegisterTabs.Click(RegisterTab.Work);
            // The line says the order; the whole key, grey cells included, is on its hover (UI round 2, batch 4).
            Assert.AreEqual(WorkPrioritiesPanel.LegendShort, shell.Register.Work.ShownLegend);
            Assert.AreEqual(WorkPrioritiesPanel.Legend, shell.Register.Work.ShownLegendTip);
            StringAssert.Contains("Grey: this citizen's work is only switched on or off, not put in order", WorkPrioritiesPanel.Legend);
        }

        [TestCase(0, "")]
        [TestCase(1, "First")]
        [TestCase(2, "Soon")]
        [TestCase(3, "Later")]
        [TestCase(4, "Last")]
        public void APriorityIsDrawnAsAWordOfOrder(int priority, string expected)
        {
            Assert.AreEqual(WorkPriorityTable.LowestPriority, WorkPriorityTable.PriorityWords.Count, "A word for every priority the core ranks.");
            Assert.AreEqual(expected, WorkPrioritiesPanel.PriorityText(priority));
        }

        [Test]
        public void TheLettersTabCarriesTheCount()
        {
            UiShell shell = NewShell();
            shell.RegisterTabs.ShowLetterCount(3);
            CollectionAssert.Contains(shell.RegisterTabs.ShownTabs, "Letters 3");
            shell.RegisterTabs.ShowLetterCount(0);
            CollectionAssert.Contains(shell.RegisterTabs.ShownTabs, "Letters");
        }

        // ---- chronicle feed ----

        [Test]
        public void TheFeedAsksFromItsLastTickAndKeepsTheNewest()
        {
            var feed = new ChronicleFeed();
            Assert.AreEqual(-1, feed.LastTick, "A new feed asks for everything still held.");
            for (int i = 0; i < ChronicleFeed.Capacity + 5; i++) feed.Append(i * 10, "entry " + i, i % 7 == 0);
            Assert.AreEqual(ChronicleFeed.Capacity, feed.Entries.Count);
            Assert.AreEqual("entry 5", feed.Entries[0].Text, "The oldest fall off first.");
            Assert.AreEqual((ChronicleFeed.Capacity + 4) * 10, feed.LastTick);
        }

        [Test]
        public void AClockThatRunsBackwardsStartsTheFeedOver()
        {
            var feed = new ChronicleFeed();
            feed.Append(500, "a", false);
            feed.Follow(600);
            Assert.AreEqual(1, feed.Entries.Count, "Time moving on keeps the feed.");
            feed.Follow(100);
            Assert.AreEqual(0, feed.Entries.Count, "A new game or a load: another history.");
            Assert.AreEqual(-1, feed.LastTick);
        }

        // ---- tabs ----

        [Test]
        public void ATabOpensItsScreenAndClosesItAgainAndTheRightColumnMakesRoom()
        {
            UiShell shell = NewShell();
            GameObject right = shell.transform.Find("UiShellCanvas/RightColumn").gameObject;
            Assert.IsFalse(shell.Register.gameObject.activeSelf, "The register starts closed.");
            Assert.IsFalse(right.activeSelf, "No panel is open all the time: the build column waits for Build.");
            Assert.IsTrue(shell.RegisterTabs.ClickDock("Build"));
            Assert.IsTrue(right.activeSelf, "Build opens the build column.");

            Assert.IsTrue(shell.RegisterTabs.ClickDock("People"));
            Assert.AreEqual(RegisterTab.Citizens, shell.Register.Open);
            Assert.AreEqual("Citizens", shell.Register.ShownTitle);
            Assert.IsFalse(right.activeSelf, "The window takes the build column's room.");
            Assert.IsFalse(shell.BuildOpen);
            Assert.AreEqual("No settlement is open.", shell.Register.Roster.ShownFooter, "With no game there is no roster to read.");

            // People's page holds Roles too, a ledger tab on the frame; the dock's People closes either.
            CollectionAssert.AreEqual(new[] { "Citizens", "Roles" }, shell.Register.ShownLedgerTabs);
            Assert.IsTrue(shell.Register.ClickLedger(RegisterTab.Roles));
            Assert.AreEqual("Roles", shell.Register.ShownTitle);
            Assert.IsTrue(shell.RegisterTabs.ClickDock("People"));
            Assert.AreEqual(RegisterTab.None, shell.Register.Open);
            Assert.IsFalse(shell.Register.gameObject.activeSelf);
            Assert.IsFalse(right.activeSelf);
        }

        // ---- with a real game: each screen shows what the seam returned ----

        [Test]
        public void TheRosterListsTheSeamsCitizensInTheSeamsOrder()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                UiShell shell = StartedShell(out int tile);
                shell.RegisterTabs.Click(RegisterTab.Citizens);

                SettlementRoster roster = GodViewSnapshot.CitizensOf(tile);
                Assert.IsNotNull(roster);
                Assert.Greater(roster.Citizens.Count, 0, "The founders are citizens, so this test proved nothing.");

                var expected = new List<string>();
                foreach (CitizenLine c in roster.Citizens) expected.Add(RosterPanel.Describe(c).ToString());
                CollectionAssert.AreEqual(expected, shell.Register.Roster.ShownRows);
                StringAssert.StartsWith(roster.Citizens[0].Name + " | ", shell.Register.Roster.ShownRows[0], "Names verbatim.");
                Assert.AreEqual(RosterPanel.FooterText(roster.UnlistedCohortPopulation), shell.Register.Roster.ShownFooter);
            }
            finally
            {
                Find.Reset();
            }
        }

        [Test]
        public void TheWorkGridIsTheSeamsTableAndAClickGoesThroughSetWorkPriority()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                UiShell shell = StartedShell(out int tile);
                shell.RegisterTabs.Click(RegisterTab.Work);
                WorkPrioritiesPanel work = shell.Register.Work;

                WorkPriorityTable table = GodViewSnapshot.WorkPrioritiesOf(tile);
                Assert.IsNotNull(table);
                Assert.Greater(table.Rows.Count, 0);
                var columns = new List<string>();
                foreach (WorkTypeColumn c in table.WorkTypes) columns.Add(c.LabelShort);
                CollectionAssert.AreEqual(columns, work.ShownColumns, "The seam's columns, in the seam's order.");
                CollectionAssert.AreEqual(WorkPrioritiesPanel.BarredLines(table), work.ShownBarred);
                Assert.AreEqual(table.Rows.Count, work.ShownRows.Count);

                // The first cell the first citizen can do: one click asks the core for the next number.
                WorkPriorityRow row = table.Rows[0];
                int at = row.Cells.ToList().FindIndex(c => !c.Disabled);
                Assert.GreaterOrEqual(at, 0, "Precondition: the first citizen can do some work.");
                string workType = table.WorkTypes[at].DefName;
                int asked = WorkPrioritiesPanel.NextPriority(row.Cells[at].Priority);

                Assert.IsTrue(work.Click(row.ThingId, workType));
                Assert.IsNotEmpty(work.ShownFeedback, "The core's answer is shown.");
                WorkPriorityTable after = GodViewSnapshot.WorkPrioritiesOf(tile);
                Assert.AreEqual(asked, after.Rows[0].Cells[at].Priority, "The click went through the core.");
                StringAssert.Contains("|" + WorkPrioritiesPanel.CellText(after.Rows[0].Cells[at]), work.ShownRows[0]);
            }
            finally
            {
                Find.Reset();
            }
        }

        [Test]
        public void LettersAreTheSeamsFeedNewestFirstAndDismissGoesThroughTheCore()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                UiShell shell = StartedShell(out int _);
                shell.RegisterTabs.Click(RegisterTab.Letters);
                LettersPanel panel = shell.Register.Letters;

                GodViewSnapshot snapshot = GodViewSnapshot.Capture();
                // One card per letter, except that one season's letters of one kind share a card (backlog 80).
                List<List<LetterView>> cards = LettersPanel.Cards(snapshot.Letters);
                Assert.AreEqual(System.Math.Min(cards.Count, LettersPanel.PageSize), panel.ShownRows.Count);
                for (int i = 0; i < panel.ShownRows.Count; i++)
                {
                    LetterView newest = cards[i][cards[i].Count - 1];
                    StringAssert.StartsWith(LettersPanel.CardLabel(cards[i]) + " | " + LettersPanel.WhenText(newest) + " | ", panel.ShownRows[i]);
                    if (newest.IsChoice) Assert.IsFalse(panel.ClickDismiss(newest.LetterID), "A question has no Dismiss.");
                }

                List<LetterView> lone = cards.Take(panel.ShownRows.Count).FirstOrDefault(c => c.Count == 1 && !c[0].IsChoice);
                if (lone == null) Assert.Inconclusive("The new game had no plain letter on a card of its own; Dismiss was not exercised.");
                LetterView news = lone[0];
                Assert.IsTrue(panel.ClickDismiss(news.LetterID));
                Assert.IsNotEmpty(panel.ShownFeedback, "The core's answer is shown.");
                Assert.IsFalse(GodViewSnapshot.Capture().Letters.Any(l => l.LetterID == news.LetterID), "The core took it off the stack.");
                Assert.AreEqual(System.Math.Min(cards.Count - 1, LettersPanel.PageSize), panel.ShownRows.Count, "And the screen no longer shows it.");
            }
            finally
            {
                Find.Reset();
            }
        }

        [Test]
        public void TheChronicleIsTheSeamsHistoryNewestFirst()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                UiShell shell = StartedShell(out int _);
                shell.RegisterTabs.Click(RegisterTab.Chronicle);
                ChroniclePanel panel = shell.Register.Chronicle;

                IReadOnlyList<ChronicleLine> all = GodViewSnapshot.ChronicleSince(-1);
                if (all.Count == 0) Assert.Inconclusive("The new game had recorded nothing; the feed was not exercised.");
                int listed = System.Math.Min(all.Count, ChronicleFeed.Capacity);
                Assert.AreEqual(listed, panel.ShownRows.Count);
                ChronicleLine newest = all[all.Count - 1];
                Assert.AreEqual(LettersPanel.WhenText(newest.Tick) + " | " + newest.Text, panel.ShownRows[0], "Newest first, the core's words.");
                Assert.AreEqual(newest.Tick, panel.Feed.LastTick);

                shell.Register.Render(GodViewSnapshot.Capture());
                Assert.AreEqual(listed, panel.ShownRows.Count, "A second read with nothing new adds nothing.");
            }
            finally
            {
                Find.Reset();
            }
        }

        // ---- helpers ----

        /// <summary>As UiPlayableTests: the shell's canvas laid out for a screen of the given size.</summary>
        private static RectTransform CanvasFor(UiShell shell, float screenWidth, float screenHeight)
        {
            Canvas canvas = shell.GetComponentInChildren<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            Vector2 reference = UiStyle.ReferenceResolution;
            float scale = Mathf.Sqrt(screenWidth / reference.x * (screenHeight / reference.y));
            var rect = (RectTransform)canvas.transform;
            rect.sizeDelta = new Vector2(screenWidth, screenHeight) / scale;
            return rect;
        }

        private static Rect RectIn(RectTransform space, Transform panel)
        {
            var corners = new Vector3[4];
            ((RectTransform)panel).GetWorldCorners(corners);
            Vector3 min = space.InverseTransformPoint(corners[0]);
            Vector3 max = space.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private UiShell NewShell()
        {
            var go = new GameObject("RegisterTest", typeof(RectTransform));
            _created.Add(go);
            UiShell shell = go.AddComponent<UiShell>();
            shell.Build();
            return shell;
        }

        /// <summary>A real game with a settlement open, and a shell drawn from it.</summary>
        private UiShell StartedShell(out int tile)
        {
            var harnessGo = new GameObject("RegisterTest.Harness");
            _created.Add(harnessGo);
            SimHarness harness = harnessGo.AddComponent<SimHarness>();
            harness.StartGame();
            Assert.IsTrue(harness.Running, harness.Status);

            UiShell shell = NewShell();
            shell.Bind(null, null);
            shell.Refresh();

            GodViewSnapshot snapshot = GodViewSnapshot.Capture();
            Assert.IsTrue(snapshot.FocusedSettlementTile.HasValue, "Precondition: the harness opened a settlement.");
            tile = snapshot.FocusedSettlementTile.Value;
            return shell;
        }
    }
}
