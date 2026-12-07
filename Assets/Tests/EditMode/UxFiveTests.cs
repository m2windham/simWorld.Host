using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The fifth UX round, from playtest 4: the autosave's real-time floor, the fast speeds' pacing, the roofs'
    /// middle-zoom cutaway and a roof's click naming its building, and the far map's legend, blur and night.
    /// </summary>
    public sealed class UxFiveTests
    {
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

        // ---- autosave cadence ----

        [TestCase(false, 1000f, 0f, false)]
        [TestCase(true, 36f, 0f, false)]
        [TestCase(true, 299f, 0f, false)]
        [TestCase(true, 300f, 0f, true)]
        [TestCase(true, 900f, 650f, false)]
        [TestCase(true, 950f, 650f, true)]
        public void AnAutosaveWaitsForTheGameDayAndFiveRealMinutes(bool due, float now, float lastWrite, bool write)
        {
            Assert.AreEqual(write, SimHarness.AutosaveReady(due, now, lastWrite));
        }

        [Test]
        public void AnAutosaveCalledTooSoonWaitsAndIsNotLost()
        {
            _world.StartedShell(out int _);
            SimHarness harness = _world.Harness;
            Find.CurrentGame.AutosaveIntervalTicks = 1;
            Find.TickManager.DoSingleTick();
            Find.TickManager.DoSingleTick();
            Assert.IsTrue(harness.AutosavePending);
            Assert.IsFalse(SimHarness.AutosaveReady(harness.AutosavePending, 10f, 0f), "Too soon: not written.");
            Assert.IsTrue(harness.AutosavePending, "Still pending, for when the five minutes are up.");
            Assert.GreaterOrEqual(SimHarness.AutosaveMinRealSeconds, 180f, "Playtest 4: 7 MB every 36 s.");
        }

        // ---- the fast speeds ----

        [TestCase(30f, 12f, 12f)]
        [TestCase(180f, 12f, 12f)]
        [TestCase(1000f, 12f, TickPacing.FastBudgetMs)]
        [TestCase(3000f, 12f, TickPacing.FastBudgetMs)]
        [TestCase(3000f, 0f, 0f)]
        public void TheFastSpeedsTickForLongerEachFrame(float ticksPerSecond, float baseBudget, float budget)
        {
            Assert.AreEqual(budget, TickPacing.BudgetFor(ticksPerSecond, baseBudget), 1e-4f);
        }

        [TestCase(1, 0f)]
        [TestCase(5, 0f)]
        [TestCase(MapRenderer.FastPumpTicks, MapRenderer.FastPumpSeconds)]
        [TestCase(80, MapRenderer.FastPumpSeconds)]
        public void TheMapIsReadEveryFrameUnlessTheSimRunsFast(int ticks, float delay)
        {
            Assert.AreEqual(delay, MapRenderer.PumpDelayAfter(ticks), 1e-6f);
        }

        [Test]
        public void AChangedChunkWaitsOnceAtItsNewestView()
        {
            _world.StartedShell(out int _);
            IReadOnlyList<MapViewChunk> first = MapViewSnapshot.Capture().Chunks;
            IReadOnlyList<MapViewChunk> again = MapViewSnapshot.Capture().Chunks;
            Assert.GreaterOrEqual(first.Count, 2);

            var pending = new Dictionary<int, MapViewChunk>();
            var order = new List<int>();
            MapRenderer.QueueChunk(pending, order, first[1]);
            MapRenderer.QueueChunk(pending, order, first[0]);
            MapRenderer.QueueChunk(pending, order, again[1]);
            CollectionAssert.AreEqual(new[] { first[1].Index, first[0].Index }, order, "Queued once, where it first came in.");
            Assert.AreSame(again[1], pending[first[1].Index], "At its newest view.");
        }

        // ---- roofs ----

        [Test]
        public void TheMiddleZoomLiftsTheRoofs()
        {
            Assert.IsFalse(MapRenderer.RoofsDrawnAt(12f));
            Assert.IsFalse(MapRenderer.RoofsDrawnAt(13f));
            Assert.IsFalse(MapRenderer.RoofsDrawnAt(19.9f));
            Assert.IsTrue(MapRenderer.RoofsDrawnAt(20f));
        }

        // A click on a building and on rock: see CoreViewsTests (BuildingAt and ThingView.IsNaturalRock replaced the
        // roofed-block and solid-rock readings this round tested).

        // ---- far map ----

        [Test]
        public void TheLegendShowsWithTheMarksAndExplainsEachColour()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.ShowLegend(PawnMarks.MarkViewSize - 1f);
            Assert.IsFalse(shell.Legend.gameObject.activeSelf, "Close up there are no marks to explain.");
            shell.ShowLegend(PawnMarks.MarkViewSize + 10f);
            Assert.IsTrue(shell.Legend.gameObject.activeSelf);
            shell.Inspector.gameObject.SetActive(true);
            shell.ShowLegend(PawnMarks.MarkViewSize + 10f);
            Assert.IsFalse(shell.Legend.gameObject.activeSelf, "Not over the inspector.");
            shell.Inspector.gameObject.SetActive(false);
            shell.ShowLegend(PawnMarks.MarkViewSize + 10f);
            Assert.AreEqual(MarkLegend.Entries.Length, shell.Legend.ShownWords.Count);
            CollectionAssert.AreEquivalent(
                new[] { PawnMark.Citizen, PawnMark.Hostile, PawnMark.Downed, PawnMark.Dead },
                MarkLegend.Entries.Select(e => e.mark), "Every mark the renderer draws.");
        }

        [Test]
        public void AFarNightIsLighterAndADayIsUntouched()
        {
            TimeOfDay.DayLight night = TimeOfDay.LightAt(1f, 35f, 25f);
            TimeOfDay.DayLight farNight = TimeOfDay.FarLifted(night, 1f);
            Assert.AreEqual(night.Intensity, TimeOfDay.FarLifted(night, 0f).Intensity, 1e-6f, "Close up, the night as it was.");
            Assert.GreaterOrEqual(farNight.Intensity, TimeOfDay.FarNightIntensity - 1e-6f);
            Assert.Greater(farNight.Ambient.grayscale, night.Ambient.grayscale);

            TimeOfDay.DayLight day = TimeOfDay.LightAt(14f, 35f, 25f);
            TimeOfDay.DayLight farDay = TimeOfDay.FarLifted(day, 1f);
            Assert.AreEqual(day.Intensity, farDay.Intensity, 1e-6f);
            Assert.AreEqual(day.Ambient, farDay.Ambient);
        }

        // ---- panels ----

        [Test]
        public void TheStockSaysFoodAndHowManyMorePlainly()
        {
            Assert.AreEqual("+2 more", StockReadout.RestText(2));
            StringAssert.DoesNotContain("Nutrition", StockReadout.FoodLabel);
        }

        [TestCase(0f, 1000f, 400f, 0f)]
        [TestCase(300f, 1000f, 400f, 292f)]
        [TestCase(900f, 1000f, 400f, 600f)]
        [TestCase(100f, 300f, 400f, 0f)]
        public void TheAnsweredEdictIsScrolledToTheTop(float rowTop, float content, float view, float scroll)
        {
            Assert.AreEqual(scroll, StyledEdictPanel.ScrollTo(rowTop, content, view, 8f), 1e-4f);
        }

        [Test]
        public void TheResearchNoticeLeavesTheStockClearWhileARegisterScreenIsOpen()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.Bind(_world.Harness);
            shell.Refresh();
            shell.OpenTab(RegisterTab.Citizens);
            Canvas.ForceUpdateCanvases();
            Rect notice = ScreenRect((RectTransform)shell.Notice.transform);
            Rect stock = ScreenRect((RectTransform)shell.Stock.transform);
            Rect dock = ScreenRect((RectTransform)shell.RegisterTabs.transform);
            Rect page = ScreenRect((RectTransform)shell.Register.transform);
            Assert.IsTrue(shell.Stock.gameObject.activeSelf, "Precondition: the stock is on screen.");
            // Bottom left over the page's last rows: never its headers, never the stock (bottom right) or the dock.
            Assert.Less(notice.xMax, stock.xMin, $"Clear of the stock: notice {notice}, stock {stock}.");
            Assert.GreaterOrEqual(notice.yMin, dock.yMax - 0.5f, "Over the dock, not on it.");
            Assert.Less(notice.yMin, page.center.y, "In the page's lower half, away from its headers.");
        }

        [Test]
        public void TheGuideWalksTheFirstStepsAndClosesForGood()
        {
            bool before = HostOptions.FirstStepsDone;
            int step = HostOptions.GuideStep;
            try
            {
                HostOptions.FirstStepsDone = false;
                HostOptions.GuideStep = 0;
                UiShell shell = _world.StartedShell(out int _);
                shell.Refresh();
                Assert.IsTrue(shell.FirstSteps.gameObject.activeSelf, "Shown in a new player's first game.");
                foreach (UnityEngine.UI.Button b in shell.FirstSteps.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                {
                    Assert.IsNotNull(b.GetComponent<UiLever>(), b.name + " is a lever.");
                }

                // Each step's button does the step, and the guide ticks it off and moves on.
                Assert.AreEqual(0, shell.FirstSteps.Step);
                shell.FirstSteps.Click(0);
                Assert.IsTrue(shell.CitizenCard.CitizenId.HasValue, "Show me pins one of our people.");
                shell.Refresh();
                Assert.AreEqual(1, shell.FirstSteps.Step, "Selecting someone did step one.");
                shell.CitizenCard.Close();
                shell.FirstSteps.Click(1);
                shell.Refresh();
                Assert.AreEqual(2, shell.FirstSteps.Step, "Build opened.");
                Assert.AreEqual(BuildMode.None, shell.BuildPanel.Mode);
                shell.FirstSteps.Click(2);
                Assert.AreEqual(BuildMode.Stockpile, shell.BuildPanel.Mode, "Stockpile starts the zone.");
                shell.FirstSteps.SkipStep();
                Assert.AreEqual(3, shell.FirstSteps.Step, "Skip step moves on.");
                Assert.AreEqual(3, HostOptions.GuideStep, "Where it got to is kept.");
                shell.SetBuildOpen(false);
                shell.FirstSteps.Click(3);
                Assert.AreEqual(RegisterTab.Research, shell.Register.Open, "Research opens the Research screen.");
                Assert.IsFalse(shell.FirstSteps.gameObject.activeSelf, "Not over a register screen.");
                shell.Register.Show(RegisterTab.None);
                shell.Refresh();
                Assert.IsTrue(shell.FirstSteps.gameObject.activeSelf, "Back with the map.");

                shell.FirstSteps.Close();
                shell.Refresh();
                Assert.IsFalse(shell.FirstSteps.gameObject.activeSelf);
                Assert.IsTrue(HostOptions.FirstStepsDone, "Not shown again.");
            }
            finally
            {
                HostOptions.FirstStepsDone = before;
                HostOptions.GuideStep = step;
            }
        }

        [TestCase(0, true, false, 0, null, false, true)]
        [TestCase(1, false, false, 0, null, false, false)]
        [TestCase(2, false, true, 1, null, false, false)]
        [TestCase(2, false, true, 2, null, false, true)]
        [TestCase(3, false, false, 0, "Fire", false, false)]
        [TestCase(3, false, false, 0, "Pottery", false, true)]
        [TestCase(4, false, false, 0, null, true, true)]
        public void AGuideStepIsDoneByDoingIt(int step, bool citizen, bool build, int zones, string research, bool running, bool done)
        {
            var state = new FirstSteps.State
            {
                CitizenSelected = citizen,
                BuildOpen = build,
                ZonesMarked = zones,
                ResearchProject = research,
                Running = running,
            };
            Assert.AreEqual(done, FirstSteps.IsDone(step, state, 1, "Fire"));
        }

        [Test]
        public void TheFarMapIsHardlyBlurred()
        {
            Assert.LessOrEqual(IsoCamera.TiltShiftAtFull, 0.4f);
        }

        private static Rect ScreenRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return new Rect(corners[0].x, corners[0].y, corners[2].x - corners[0].x, corners[2].y - corners[0].y);
        }
    }
}
