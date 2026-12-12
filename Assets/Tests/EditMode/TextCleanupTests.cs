using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The text-cleanup pass (2026-12-12): where the art has an icon for a word, the icon stands in for it and the
    /// word moves to the tooltip; long forms (the year on every date, a sentence under an empty card) move to the
    /// tooltip too. Nothing the player needs is lost: each test checks the word is still on the hover.
    /// </summary>
    public sealed class TextCleanupTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
            _world.Dispose();
        }

        [Test]
        public void AStockLineWithAnIconPrintsNoWordAndTheWordIsItsTip()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            UiShell shell = _world.StartedShell(out _);
            Assert.Greater(shell.Stock.ShownLines.Count, 0, "Precondition: the stock shows.");

            Assert.AreEqual(shell.Stock.ShownLines.Count, shell.Stock.ShownLabelPrinted.Count);
            for (int i = 0; i < shell.Stock.ShownLines.Count; i++)
            {
                Assert.AreEqual(shell.Stock.ShownIcons[i] == null, shell.Stock.ShownLabelPrinted[i],
                    "The word is printed exactly where there is no icon: " + shell.Stock.ShownLines[i]);
            }
            Assert.IsFalse(shell.Stock.ShownLabelPrinted[0], "Food has its icon, so the card shows the icon and the days.");
            Assert.AreEqual("Granite blocks: 40", StockReadout.LineTip("Granite blocks", "40"));
        }

        [Test]
        public void TheFiguresShowTheirIconsWhereTheArtHasOneAndEachTipNamesItsFigure()
        {
            var go = new GameObject("StatusBarTest", typeof(RectTransform));
            _created.Add(go);
            SettlementStatusBar bar = go.AddComponent<SettlementStatusBar>();
            bar.Build();

            Assert.IsTrue(bar.ShownStatIcons[0], "People: the dock's People glyph.");
            Assert.IsTrue(bar.ShownStatIcons[1], "Food: the food need's glyph.");
            Assert.IsTrue(bar.ShownStatIcons[2], "Mood: the mood glyph.");
            Assert.IsFalse(bar.ShownStatIcons[3], "Health has no glyph yet, so its word stays.");
            string[] names = { "People", "Food", "Mood", "Health" };
            for (int i = 0; i < names.Length; i++)
                StringAssert.StartsWith(names[i] + ":", SettlementStatusBar.StatTips[i], "The tip names the figure the icon stands for.");
        }

        [Test]
        public void TheDateIsShortOnTheCardAndLongInItsTip()
        {
            GodViewSnapshot snapshot = GodViewSnapshot.Capture();
            var go = new GameObject("StatusBarTest", typeof(RectTransform));
            _created.Add(go);
            SettlementStatusBar bar = go.AddComponent<SettlementStatusBar>();
            bar.Render(snapshot);

            Assert.AreEqual(snapshot.DateShortLabel, bar.ShownDate);
            StringAssert.DoesNotContain("Day ", bar.ShownDate);
            StringAssert.Contains(snapshot.DateTimeLabel, bar.ShownDateTip, "The year is still a hover away.");
        }

        [Test]
        public void WithNobodyListedTheNeedsYouCardIsItsHeaderAndTheSentenceIsItsTip()
        {
            var go = new GameObject("NeedsYouTest", typeof(RectTransform));
            _created.Add(go);
            NeedsYou card = go.AddComponent<NeedsYou>();
            card.Render(new List<AttentionLine>(), 7);

            Assert.IsTrue(card.gameObject.activeSelf, "The card stays, so the player sees the count.");
            Assert.IsEmpty(card.ShownLines);
            Assert.AreEqual(NeedsYou.CountText(0, 7), card.ShownCount);
            Assert.AreEqual(NeedsYou.CalmTip, card.ShownHeadTip);
            Assert.IsNull(card.transform.Find("Calm"), "No sentence under the header.");
        }
    }
}
