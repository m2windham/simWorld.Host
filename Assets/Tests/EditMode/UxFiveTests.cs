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

        [Test]
        public void AClickOnAHallsRoofNamesTheHallNotWhatStandsUnderIt()
        {
            _world.StartedShell(out int _);
            Map map = Find.God.Attention.FocusedSettlement.InteriorMap;
            MapViewSnapshot s = MapViewSnapshot.Capture();
            PawnView founder = s.Pawns.FirstOrDefault(p => CellInspector.DwellingAt(s, p.Position.x, p.Position.z) == null);
            if (founder == null) Assert.Inconclusive("Every founder stands in a house's plot.");
            IntVec3 at = founder.Position;

            // A 5 x 5 built roof round the founder, with a bed beside them: a hall that is no house.
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    var c = new IntVec3(at.x + dx, 0, at.z + dz);
                    if (GenGrid.InBounds(c, map)) map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
                }
            }
            var bedCell = new IntVec3(at.x + 1, 0, at.z);
            SimWorld.Things.GenSpawn.Spawn(SimWorld.Things.ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Bed")), bedCell, map);

            MapViewSnapshot after = MapViewSnapshot.Capture();
            var lines = new List<InspectorLine>();
            CellInspector.Describe(after, at.x, at.z, lines);
            Assert.AreEqual("Sleeping hall", CellInspector.PlaceTitle(lines), string.Join(" | ", lines.Select(l => l.Label + ":" + l.Value)));
            Assert.IsTrue(lines.Any(l => l.Heading && l.Value == founder.Label), "Who stands there is still described under it.");
            Assert.IsFalse(lines.Any(l => l.Label == "Category"), "Playtest 4: 'Category: Building' was a developer's word.");
        }

        [TestCase(0, "Roofed building")]
        [TestCase(1, "Sleeping hall")]
        [TestCase(23, "Sleeping hall")]
        public void AHallIsNamedByItsBeds(int beds, string name)
        {
            Assert.AreEqual(name, CellInspector.RoofedBlockName(beds));
        }

        [Test]
        public void SolidRockSaysNoGround()
        {
            _world.StartedShell(out int _);
            MapViewSnapshot s = MapViewSnapshot.Capture();
            RoofLayer roofs = s.Roofs;
            foreach (ThingView t in s.AllThings())
            {
                if (t.Category != ThingCategory.Building || !string.IsNullOrEmpty(t.StuffDefName)) continue;
                int x = t.Position.x, z = t.Position.z;
                if (!roofs.IsRoofed(x, z) || !roofs.Palette[roofs.Cells[z * roofs.SizeX + x]].IsNatural) continue;
                var lines = new List<InspectorLine>();
                CellInspector.Describe(s, x, z, lines);
                Assert.IsFalse(lines.Any(l => l.Label == "Ground"), "Under a cliff the terrain kept under it means nothing.");
                return;
            }
            Assert.Inconclusive("No rock under a natural roof on this map.");
        }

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
            Rect menu = ScreenRect((RectTransform)shell.Menu.transform);
            Assert.IsTrue(shell.Stock.gameObject.activeSelf, "Precondition: the stock is on screen.");
            Assert.AreEqual(menu.yMax, notice.yMax, 0.5f, $"Over the game menu: notice {notice}, menu {menu}.");
            Assert.AreEqual(menu.xMin, notice.xMin, 0.5f, "In the left column.");
            Assert.Greater(notice.yMax, stock.yMax, "Not at the column's foot over the stock.");
        }

        [Test]
        public void TheFirstStepsCardOffersOnlyLeversAndClosesForGood()
        {
            bool before = HostOptions.FirstStepsDone;
            try
            {
                HostOptions.FirstStepsDone = false;
                UiShell shell = _world.StartedShell(out int _);
                shell.Refresh();
                Assert.IsTrue(shell.FirstSteps.gameObject.activeSelf, "Shown in a new player's first game.");
                foreach (UnityEngine.UI.Button b in shell.FirstSteps.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                {
                    Assert.IsNotNull(b.GetComponent<UiLever>(), b.name + " is a lever.");
                }

                shell.FirstSteps.Click(0);
                Assert.IsTrue(shell.Edicts.IsOpen, "Edicts opens the drawer.");
                shell.FirstSteps.Click(1);
                Assert.AreEqual(RegisterTab.Research, shell.Register.Open, "Research opens the Research screen.");
                Assert.IsFalse(shell.FirstSteps.gameObject.activeSelf, "Not over a register screen.");
                shell.Register.Show(RegisterTab.None);
                shell.Refresh();
                Assert.IsTrue(shell.FirstSteps.gameObject.activeSelf, "Back with the map.");
                shell.FirstSteps.Click(2);
                Assert.IsTrue(shell.StatusBar.GatesOpen, "Next era opens the era panel.");

                shell.FirstSteps.Close();
                shell.Refresh();
                Assert.IsFalse(shell.FirstSteps.gameObject.activeSelf);
                Assert.IsTrue(HostOptions.FirstStepsDone, "Not shown again.");
            }
            finally
            {
                HostOptions.FirstStepsDone = before;
            }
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
