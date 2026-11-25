using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The third playtest's host findings: a status bar laid out in priority order with conditions on the alerts
    /// strip, roofs lifted at the play zoom and over the selected house, the inspector and the research notice
    /// clear of the panels they covered, plain names on the work grid, whole stock figures, an era panel that
    /// stops saying "pick one" when nothing is left, and repeated letters folded into one card.
    /// </summary>
    public sealed class PlaytestThreeLayoutTests
    {
        private PanelTestWorld _world;

        // The longest each value gets in play: a long name, every mean at 100%, the longest era pair, the widest
        // date, a speed falling behind.
        private const string LongPlace = "Blackthornwood  ·  Population 148";
        private const string LongNeeds = "Food 100%   Mood 100%   Health 100%";
        private const string LongDate = "Day 15 of Frosttide, 5501, 23h";
        private const string LongTime = "Speed 5 (at 61%)";
        private static readonly string LongEra = SettlementStatusBar.EraText("Sticks and stones", "Agrarian", 1f);
        private static readonly string LongShortEra = SettlementStatusBar.ShortEraText("Sticks and stones", "Agrarian", 1f);

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        // ---- the status bar ----

        [TestCase(0f, 900f, 800f, 700f, 0)]
        [TestCase(1000f, 900f, 800f, 700f, 0)]
        [TestCase(850f, 900f, 800f, 700f, 1)]
        [TestCase(750f, 900f, 800f, 700f, 2)]
        [TestCase(600f, 900f, 800f, 700f, 3)]
        public void TheBarTightensInSteps(float room, float full, float small, float shortEra, int expected)
        {
            Assert.AreEqual(expected, SettlementStatusBar.TightnessFor(room, full, small, shortEra));
        }

        [Test]
        public void TheShortEraDropsTowardOnly()
        {
            Assert.AreEqual("Agrarian · Bronze age 43%", SettlementStatusBar.ShortEraText("Agrarian", "Bronze age", 0.43f));
            Assert.AreEqual(SettlementStatusBar.EraText("Exotic", null, 0f), SettlementStatusBar.ShortEraText("Exotic", null, 0f));
        }

        // 1280x720 and 1920x1080 are both the 1280x720 reference canvas (CanvasScaler, match 0.5); 1280x1024 is
        // the narrowest common canvas, 1073 wide.
        [TestCase(1280f, 720f)]
        [TestCase(1073f, 858f)]
        public void TheLongestBarKeepsItsPriorityValuesWholeAndInOrder(float width, float height)
        {
            UiShell shell = _world.NewShell();
            RectTransform space = WorldCanvas(shell, width, height);
            SettlementStatusBar bar = shell.StatusBar;
            bar.ShowTime(LongTime);
            bar.Show(LongPlace, LongNeeds, LongEra, LongShortEra, LongDate);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)bar.transform);

            Text[] texts = bar.GetComponentsInChildren<Text>(true)
                .Where(t => t.transform.parent.name == "Fill" && t.gameObject.activeInHierarchy).ToArray();
            Assert.AreEqual(new[] { "Place", "Needs", "Era", "Date", "Time" }, texts.Select(t => t.name).ToArray(),
                "Settlement and population, the means, the era, the date, the speed: in that order.");
            for (int i = 1; i < texts.Length; i++)
            {
                Rect a = RectIn(space, texts[i - 1].transform), b = RectIn(space, texts[i].transform);
                Assert.LessOrEqual(a.xMax, b.xMin + 0.5f, $"'{texts[i - 1].name}' runs into '{texts[i].name}'.");
            }
            Rect fill = RectIn(space, texts[0].transform.parent);
            foreach (Text t in texts.Take(3))
            {
                Assert.GreaterOrEqual(RectIn(space, t.transform).width + 0.5f, t.preferredWidth, $"'{t.name}' is cut.");
                Assert.LessOrEqual(RectIn(space, t.transform).xMax, fill.xMax + 0.5f, $"'{t.name}' runs off the bar.");
            }
            if (width >= 1280f)
            {
                // The reference canvas has room for the whole line once it tightens.
                Assert.LessOrEqual(bar.Tightness, 2, "At 1280 wide the date and the speed are never cut.");
                Assert.AreEqual(LongDate, bar.ShownDate);
                Assert.GreaterOrEqual(RectIn(space, texts[3].transform).width + 0.5f, texts[3].preferredWidth, "The date is whole.");
                Assert.GreaterOrEqual(RectIn(space, texts[4].transform).width + 0.5f, texts[4].preferredWidth, "The speed is whole.");
            }
        }

        [Test]
        public void AShortLineIsNotTightened()
        {
            UiShell shell = _world.NewShell();
            WorldCanvas(shell, 1280f, 720f);
            shell.StatusBar.Show("Oak  ·  Population 3", "Food 50%   Mood 50%   Health 50%", "Agrarian  ·  toward Bronze age 4%",
                "Agrarian · Bronze age 4%", "Day 1 of Seedtide, 5500, 6h");
            Assert.AreEqual(0, shell.StatusBar.Tightness);
            Assert.AreEqual("Agrarian  ·  toward Bronze age 4%", shell.StatusBar.ShownEra);
        }

        // ---- the strip ----

        [Test]
        public void ConditionsLeadTheAlertsStripNotTheBar()
        {
            UiShell shell = _world.StartedShell(out _);
            SimWorld.World.World world = Find.World;
            var drought = SimWorld.Defs.DefDatabase<SimWorld.Conditions.GameConditionDef>.GetNamed("Drought");
            world.gameConditionManager.RegisterCondition(SimWorld.Conditions.GameConditionMaker.MakeConditionForDays(drought, 4.9f));
            shell.Refresh();

            ConditionLine line = GodViewSnapshot.Capture().Conditions.First(c => c.DefName == "Drought");
            Assert.AreEqual(AlertsStrip.ConditionChipText(line), shell.Alerts.ShownChips[0], "The condition is the strip's first chip.");
            StringAssert.Contains(line.TimeLeftLabel, shell.Alerts.ShownChips[0]);
            Assert.IsFalse(shell.StatusBar.GetComponentsInChildren<Text>(true).Any(t => t.text.Contains(line.Label)),
                "Nothing on the bar names it.");
            Assert.IsTrue(shell.Alerts.Toggle(AlertsStrip.ConditionPrefix + "Drought"));
            Assert.AreEqual(AlertsStrip.ConditionExplanation(line), shell.Alerts.ShownExplanation);
        }

        // ---- roofs ----

        [Test]
        public void RoofsLiftAtThePlayZoomAndOnTheKey()
        {
            Assert.Greater(MapRenderer.RoofHideViewSize, 12f, "The play zoom (the first camera band, 12) shows inside the houses.");
            Assert.IsFalse(MapRenderer.RoofsDrawnAt(13f), "Playtest 4: the middle zoom (12-13) still hid the houses' insides.");
            Assert.IsFalse(MapRenderer.RoofsDrawnAt(18f));
            Assert.IsTrue(MapRenderer.RoofsDrawnAt(MapRenderer.FarLodViewSize), "Back on where the village is the view.");
            Assert.IsTrue(MapRenderer.RoofsDrawnAt(30f));
            bool before = MapRenderer.RoofsHidden;
            try
            {
                MapRenderer.RoofsHidden = true;
                Assert.IsFalse(MapRenderer.RoofsDrawnAt(30f), "The toggle lifts them at any zoom.");
            }
            finally
            {
                MapRenderer.RoofsHidden = before;
            }
        }

        [Test]
        public void TheSelectedHousesRoofIsTheOneLifted()
        {
            var blocks = RoofBlocks.Find(10, 10, Roofed(10, 10, (1, 1, 3, 3), (6, 6, 3, 3)), new[] { false, false });
            Assert.AreEqual(2, blocks.Count);
            int cut = MapRenderer.RoofCutAt(blocks, new Vector2Int(7, 7), 10);
            Assert.GreaterOrEqual(cut, 0);
            Assert.IsTrue(blocks[cut].Contains(7, 7, 10));
            Assert.AreEqual(-1, MapRenderer.RoofCutAt(blocks, new Vector2Int(0, 9), 10), "Open ground lifts nothing.");
            Assert.AreEqual(-1, MapRenderer.RoofCutAt(blocks, null, 10), "Nothing selected lifts nothing.");
        }

        // A roof layer of palette entry 1 over each rectangle (x, z, w, d), unroofed elsewhere.
        private static int[] Roofed(int sizeX, int sizeZ, params (int x, int z, int w, int d)[] rects)
        {
            var cells = Enumerable.Repeat(SimWorld.Map.View.RoofLayer.Unroofed, sizeX * sizeZ).ToArray();
            foreach ((int x, int z, int w, int d) in rects)
            {
                for (int i = x; i < x + w; i++)
                {
                    for (int j = z; j < z + d; j++) cells[j * sizeX + i] = 1;
                }
            }
            return cells;
        }

        // ---- placement ----

        [Test]
        public void TheInspectorStandsBesideTheLeftColumnNotOverTheStock()
        {
            UiShell shell = _world.StartedShell(out _);
            RectTransform space = WorldCanvas(shell, 1280f, 720f);
            shell.Refresh();
            Assert.IsTrue(shell.Stock.gameObject.activeSelf, "Precondition: the stock shows.");
            shell.Inspector.gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();
            Rect stock = RectIn(space, shell.Stock.transform);
            Rect inspector = RectIn(space, shell.Inspector.transform);
            Assert.GreaterOrEqual(inspector.xMin, stock.xMax, "The inspector is right of the column, not over the stock.");
            Assert.Greater(shell.InspectorRoom(), 500f, "It may stand up to under the alerts strip.");
        }

        // ---- small fixes ----

        [TestCase(2302.8f, "2303")]
        [TestCase(0.4f, "0")]
        [TestCase(12f, "12")]
        public void StockFiguresAreWhole(float nutrition, string expected)
        {
            Assert.AreEqual(expected, StockReadout.NutritionText(nutrition));
        }

        [Test]
        public void TheEraPanelOnlySaysPickOneWhenOneCanStart()
        {
            Assert.AreEqual("The research is done.", EraPanel.ResearchDoneText(true));
            StringAssert.DoesNotContain("Pick", EraPanel.ResearchDoneText(false));
        }

        // ---- letters ----

        [Test]
        public void RepeatedLettersFoldIntoOneCard()
        {
            UiShell shell = _world.StartedShell(out _);
            int before = LettersPanel.CardCount(GodViewSnapshot.Capture().Letters);
            for (int i = 0; i < 6; i++) Find.LetterStack.ReceiveLetter("Maddened beasts", "A beast has gone mad.", SimWorld.Letters.LetterDefOf.NegativeEvent);
            Find.LetterStack.ReceiveLetter("Visitors", "Someone came.", SimWorld.Letters.LetterDefOf.NeutralEvent);

            List<List<LetterView>> cards = LettersPanel.Cards(GodViewSnapshot.Capture().Letters);
            Assert.AreEqual(before + 2, cards.Count, "Six beasts make one card; the visitors their own.");
            List<LetterView> beasts = cards.First(c => c[0].Label == "Maddened beasts");
            Assert.AreEqual(6, beasts.Count);
            Assert.AreEqual("Maddened beasts ×6", LettersPanel.FoldedLabel("Maddened beasts", beasts.Count));

            shell.Refresh();
            shell.RegisterTabs.Click(RegisterTab.Letters);
            Assert.IsTrue(shell.Register.Letters.ShownRows.Any(r => r.StartsWith("Maddened beasts ×6")));
            Assert.IsTrue(shell.Register.Letters.ClickDismiss(beasts[beasts.Count - 1].LetterID));
            Assert.IsFalse(GodViewSnapshot.Capture().Letters.Any(l => l.Label == "Maddened beasts"), "One Dismiss for the run.");
        }

        private static RectTransform WorldCanvas(UiShell shell, float width, float height)
        {
            Canvas canvas = shell.GetComponentInChildren<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var space = (RectTransform)canvas.transform;
            space.sizeDelta = new Vector2(width, height);
            return space;
        }

        private static Rect RectIn(RectTransform space, Transform panel)
        {
            var corners = new Vector3[4];
            ((RectTransform)panel).GetWorldCorners(corners);
            Vector3 min = space.InverseTransformPoint(corners[0]);
            Vector3 max = space.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
