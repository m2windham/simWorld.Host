using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The citizen panel ends with what the town's chronicle records of the person, dated and oldest first (stories
    /// blueprint: open a person and see the raid they survived and the child they buried).
    /// </summary>
    public sealed class StoryTermsTests
    {
        private static ChronicleLine Entry(int tick, string text, ChronicleKind kind = ChronicleKind.Event) =>
            (ChronicleLine)Activator.CreateInstance(typeof(ChronicleLine), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[] { tick, text, false, kind, null, null, (IReadOnlyList<int>)new int[0], null },
                CultureInfo.InvariantCulture);

        private static string Day(int tick) => "Day " + (tick / 60000 + 1).ToString(CultureInfo.InvariantCulture);

        [Test]
        public void EachEntryIsDatedOldestFirstAndADeathIsDrawnAsALoss()
        {
            List<DetailLine> lines = StoryTerms.Lines(new[]
            {
                Entry(60000 * 11, "Birth: Senna, daughter of Ines and Holt."),
                Entry(60000 * 139, "Holt has died of infection.", ChronicleKind.Death),
            }, Day);
            CollectionAssert.AreEqual(
                new[] { StoryTerms.Heading, "Day 12: Birth: Senna, daughter of Ines and Holt.", "Day 140: Holt has died of infection." },
                lines.Select(l => l.ToString()).ToArray());
            Assert.AreEqual(DetailTone.Neutral, lines[1].Tone);
            Assert.AreEqual(DetailTone.Bad, lines[2].Tone);
            Assert.IsTrue(lines.Skip(1).All(l => l.Value == null), "Whole-row sentences, not label and value.");
        }

        [Test]
        public void OnlyTheLatestAreDrawnAndTheRestAreCounted()
        {
            var history = Enumerable.Range(0, StoryTerms.MaxShown + 3).Select(i => Entry(i * 60000, "Entry " + i)).ToList();
            List<DetailLine> lines = StoryTerms.Lines(history, Day);
            Assert.AreEqual(2 + StoryTerms.MaxShown, lines.Count);
            Assert.AreEqual("3 earlier entries are in the Chronicle.", lines[1].Label);
            Assert.AreEqual(DetailTone.Muted, lines[1].Tone);
            StringAssert.EndsWith("Entry 3", lines[2].Label);
            StringAssert.EndsWith("Entry " + (StoryTerms.MaxShown + 2), lines.Last().Label);
            Assert.AreEqual("1 earlier entry is in the Chronicle.", StoryTerms.EarlierText(1));
        }

        [Test]
        public void SomeoneTheChronicleHasNotNamedSaysSo()
        {
            List<DetailLine> lines = StoryTerms.Lines(new ChronicleLine[0], Day);
            Assert.AreEqual(2, lines.Count);
            Assert.AreEqual(StoryTerms.NoneYet, lines[1].Label);
            Assert.AreEqual(StoryTerms.NoneYet, StoryTerms.Lines(null, Day)[1].Label);
            Assert.AreEqual("Holt has died.", StoryTerms.Lines(new[] { Entry(0, "Holt has died.") }, null)[1].Label);
        }
    }
}
