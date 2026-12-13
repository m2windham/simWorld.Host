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
    /// The citizen panel names who a person is bound to, closest first, in the core's own words (stories blueprint:
    /// a death means little when the player cannot see who it leaves behind).
    /// </summary>
    public sealed class KinTermsTests
    {
        private static RelationshipLine Tie(string def, string label, string name, int id = 7) =>
            (RelationshipLine)Activator.CreateInstance(typeof(RelationshipLine), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[] { def, label, id, name }, CultureInfo.InvariantCulture);

        [Test]
        public void TiesAreListedClosestFirstWithTheCoresWord()
        {
            List<DetailLine> lines = KinTerms.Lines(new[]
            {
                Tie("Rival", "rival", "Corrin"),
                Tie("Child", "child", "Senna"),
                Tie("Spouse", "spouse", "Holt"),
                Tie("Child", "child", "Bram"),
                Tie("Friend", "friend", "Ada"),
            });
            CollectionAssert.AreEqual(
                new[] { KinTerms.Heading, "Holt | spouse", "Senna | child", "Bram | child", "Ada | friend", "Corrin | rival" },
                lines.Select(l => l.ToString()).ToArray());
            Assert.AreEqual(DetailTone.Heading, lines[0].Tone);
            Assert.AreEqual(DetailTone.Bad, lines.Last().Tone, "A rival weighs on them.");
            Assert.AreEqual(DetailTone.Neutral, lines[1].Tone);
        }

        [Test]
        public void SomeoneWithNoLiveRecordIsNotDrawnNameless()
        {
            List<DetailLine> lines = KinTerms.Lines(new[] { Tie("Parent", "parent", null) });
            Assert.AreEqual(KinTerms.Gone + " | parent", lines[1].ToString());
        }

        [Test]
        public void ALonePersonSaysSoRatherThanTheSectionVanishing()
        {
            foreach (IReadOnlyList<RelationshipLine> none in new[] { null, (IReadOnlyList<RelationshipLine>)new RelationshipLine[0] })
            {
                List<DetailLine> lines = KinTerms.Lines(none);
                Assert.AreEqual(2, lines.Count);
                Assert.AreEqual(KinTerms.NoneHere, lines[1].Label);
                Assert.AreEqual(DetailTone.Muted, lines[1].Tone);
            }
        }
    }
}
