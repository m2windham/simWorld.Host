using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Text cleanup round 2: an edict's gains and costs are marked and inked from the core's sides
    /// (<see cref="EdictOption.EffectLines"/>), and a chronicle line whose kind has a mark shows the words after the
    /// kind's prefix (<see cref="ChronicleLine.Category"/>, <see cref="ChronicleLine.Detail"/>). Pure: no scene.
    /// </summary>
    public class SeamTextDisplayTests
    {
        private static EdictEffect Effect(string text, EffectSide side) =>
            (EdictEffect)System.Activator.CreateInstance(typeof(EdictEffect), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[] { text, EdictEffectKind.Stat, side, null, null }, CultureInfo.InvariantCulture);

        // ---- edicts ----

        [Test]
        public void EachLineTakesTheCoresSide()
        {
            var words = new[] { "Research speed +25%.", "Mood -5 while in force.", "People eat only once very hungry." };
            var lines = new[] { Effect(words[0], EffectSide.Gain), Effect(words[1], EffectSide.Cost), Effect(words[2], EffectSide.Neutral) };
            CollectionAssert.AreEqual(new[] { 1, -1, 0 }, SeamText.SidesOf(words, lines));
        }

        [Test]
        public void LinesThatDoNotMatchTheWordsInkNothing()
        {
            var words = new[] { "Food eaten -20%" };
            Assert.IsNull(SeamText.SidesOf(words, new EdictEffect[0]), "No lines: no sides.");
            Assert.IsNull(SeamText.SidesOf(words, new[] { Effect("Food eaten -25%", EffectSide.Cost) }), "Other words: no sides.");
            Assert.IsNull(SeamText.SidesOf(words, null));
        }

        [Test]
        public void AGainReadsPlusACostMinusTheRestAPoint()
        {
            var words = new[] { "Research speed +25%.", "Mood -5 while in force.", "People eat only once very hungry." };
            Assert.AreEqual("+  Research speed +25%.\n−  Mood -5 while in force.\n•  People eat only once very hungry.",
                SeamText.MarkedEffectsText(words, new[] { 1, -1, 0 }));
        }

        [Test]
        public void WithoutSidesTheLinesStayPlainPoints()
        {
            Assert.AreEqual("- Food eaten -20%", SeamText.MarkedEffectsText(new[] { "Food eaten -20%" }, null));
        }

        // ---- chronicle ----

        [Test]
        public void AMarkedLineShowsTheWordsAfterItsKind()
        {
            var entry = new ChronicleEntryText(0, "Birth: Ada joins family 3.", false, "Birth", "Ada joins family 3.");
            Assert.AreEqual("Ada joins family 3.", SeamText.LineText(entry, marked: true));
            Assert.AreEqual("Birth: Ada joins family 3.", SeamText.LineText(entry, marked: false), "No mark: the whole line, prefix and all.");
        }

        [Test]
        public void ALineWithNoDetailShowsItsWholeWordsEvenMarked()
        {
            var entry = new ChronicleEntryText(0, "The first snow.", false, "The first snow.", null);
            Assert.AreEqual("The first snow.", SeamText.LineText(entry, marked: true));
        }

        [Test]
        public void TheFeedKeepsTheKindAndTheDetail()
        {
            var feed = new ChronicleFeed();
            feed.Append(5, "Edict issued: Break the Sod", false, "Edict issued", "Break the Sod");
            Assert.AreEqual("Edict issued", feed.Entries[0].Category);
            Assert.AreEqual("Break the Sod", feed.Entries[0].MarkedText);
        }
    }
}
