using System.Collections.Generic;
using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Backlog 80: letters of one kind in one season share a card (<see cref="LetterFold"/>). Pure: no game, no
    /// scene, so these run outside the editor too.
    /// </summary>
    public class LetterSeasonFoldTests
    {
        private const int Day = 60000;

        private static FoldItem Item(string kind, int day, string label = null, int season = -1) =>
            new FoldItem(kind, day * Day, season >= 0 ? season : day / 15, label ?? kind);

        [Test]
        public void OneKindInOneSeasonIsOneCard()
        {
            // Newest first, as the Letters page reads them.
            var items = new List<FoldItem> { Item("Caravan", 14), Item("Heat wave", 9), Item("Caravan", 6), Item("Caravan", 1) };
            List<List<int>> cards = LetterFold.Group(items);
            Assert.AreEqual(2, cards.Count);
            CollectionAssert.AreEqual(new[] { 3, 2, 0 }, cards[0], "The caravans' card, oldest first.");
            CollectionAssert.AreEqual(new[] { 1 }, cards[1]);
        }

        [Test]
        public void ANewSeasonStartsANewCard()
        {
            var items = new List<FoldItem> { Item("Caravan", 25), Item("Caravan", 5) };
            Assert.AreEqual(2, LetterFold.Group(items).Count, "Ten days and a season's turn apart: two cards.");
        }

        [Test]
        public void ARunAcrossASeasonsTurnStaysTogether()
        {
            var items = new List<FoldItem> { Item("Maddened beasts", 16), Item("Maddened beasts", 15), Item("Maddened beasts", 14) };
            Assert.AreEqual(1, LetterFold.Group(items).Count, "A day apart across the turn: one card.");
        }

        [Test]
        public void ACardNeverCoversMoreThanASeason()
        {
            // A letter every second day for a year: one card per season or so, never one for the year.
            var items = new List<FoldItem>();
            for (int day = 120; day >= 0; day -= 2) items.Add(Item("Research finished", day, "Research finished: R" + day));
            List<List<int>> cards = LetterFold.Group(items);
            Assert.GreaterOrEqual(cards.Count, 8);
            foreach (List<int> card in cards)
                Assert.Less(items[card[card.Count - 1]].Tick - items[card[0]].Tick, LetterFold.SpanTicks);
        }

        [Test]
        public void ALetterWithNoKindAlwaysStandsAlone()
        {
            var items = new List<FoldItem> { Item(null, 3, "Raid: the Ashfell"), Item(null, 2, "Raid: the Ashfell"), Item("", 1, "Death: Ottilie") };
            Assert.AreEqual(3, LetterFold.Group(items).Count);
        }

        [Test]
        public void KindsDoNotMixAndKeepTheirOrder()
        {
            var items = new List<FoldItem> { Item("A wanderer joins", 10), Item("Caravan", 8), Item("A wanderer joins", 4), Item("Caravan", 2) };
            List<List<int>> cards = LetterFold.Group(items);
            Assert.AreEqual(2, cards.Count);
            CollectionAssert.AreEqual(new[] { 2, 0 }, cards[0], "The newest letter's card comes first.");
            CollectionAssert.AreEqual(new[] { 3, 1 }, cards[1]);
        }

        [TestCase(new[] { "Maddened beasts" }, "Maddened beasts", "Maddened beasts")]
        [TestCase(new[] { "Maddened beasts", "Maddened beasts", "Maddened beasts" }, "Maddened beasts", "Maddened beasts ×3")]
        [TestCase(new[] { "Caravan: Red Tribe", "Caravan: Ashfell", "Caravan: Red Tribe" }, "Caravan", "Caravan: Red Tribe ×2, Ashfell")]
        [TestCase(new[] { "A wanderer joins: Ottilie", "A wanderer joins: Bram" }, "A wanderer joins", "A wanderer joins: Ottilie, Bram")]
        [TestCase(new[] { "Caravan: A", "Caravan: B", "Caravan: C", "Caravan: D", "Caravan: E" }, "Caravan", "Caravan: A, B, C and 2 more")]
        [TestCase(new[] { "Heat wave", "Heat wave: again" }, "Heat wave", "Heat wave: again")]
        public void ACardsTitleNamesTheKindAndItsSubjects(string[] labels, string kind, string expected)
        {
            Assert.AreEqual(expected, LetterFold.CardLabel(labels, kind));
        }

        [TestCase("Caravan: Red Tribe", "Caravan", "Red Tribe")]
        [TestCase("Caravan", "Caravan", "")]
        [TestCase("Caravans arrive", "Caravan", "Caravans arrive")]
        [TestCase("Odd: news", null, "news")]
        public void ASubjectIsWhatFollowsTheKind(string label, string kind, string expected)
        {
            Assert.AreEqual(expected, LetterFold.Subject(label, kind));
        }

        [Test]
        public void TheTipListsEachLetterNewestFirstWithItsDate()
        {
            string tip = LetterFold.Tip(new[] { "Caravan: Red Tribe", "Caravan: Ashfell" }, new[] { "3 Aprimay", "9 Aprimay" });
            Assert.AreEqual("Caravan: Ashfell, 9 Aprimay\nCaravan: Red Tribe, 3 Aprimay", tip);
            Assert.IsNull(LetterFold.Tip(new[] { "Caravan: Red Tribe" }, new[] { "3 Aprimay" }), "One letter needs no tip.");
        }

        [Test]
        public void ALongTipCountsTheRest()
        {
            var labels = new List<string>();
            var dates = new List<string>();
            for (int i = 0; i < LetterFold.TipLines + 4; i++)
            {
                labels.Add("News " + i);
                dates.Add("day " + i);
            }
            string tip = LetterFold.Tip(labels, dates);
            string[] lines = tip.Split('\n');
            Assert.AreEqual(LetterFold.TipLines + 1, lines.Length);
            Assert.AreEqual("News " + (LetterFold.TipLines + 3) + ", day " + (LetterFold.TipLines + 3), lines[0]);
            Assert.AreEqual("and 4 earlier", lines[lines.Length - 1]);
        }
    }
}
