using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>The creed line uses our own words (tenets on the line, customs on its hover), never another game's.</summary>
    public sealed class CreedWordsTests
    {
        [Test]
        public void TheLineNamesTheCreedAndItsTenets()
        {
            Assert.AreEqual("Our creed: Hearthway. Tenets: communal, ancestor reverence.",
                CreedTerms.Line("Hearthway", new[] { "communal", "ancestor reverence" }));
            Assert.AreEqual("Our creed: Hearthway.", CreedTerms.Line("Hearthway", new string[0]));
            Assert.AreEqual(CreedTerms.NoneFormed, CreedTerms.Line(null, null));
        }

        [Test]
        public void TheLineNeverSaysMemesOrPrecepts()
        {
            string line = CreedTerms.Line("Hearthway", new[] { "communal" });
            string tip = CreedTerms.Tip(new[] { "communal" }, new[] { "kindness celebrated" });
            foreach (string s in new[] { line, tip })
            {
                StringAssert.DoesNotContain("Meme", s);
                StringAssert.DoesNotContain("Precept", s);
            }
        }

        [Test]
        public void CustomsGoToTheHoverWithoutRepeatingATenet()
        {
            Assert.AreEqual("Customs: kindness celebrated, modesty required.",
                CreedTerms.Tip(new[] { "elders lead", "communal" },
                    new[] { "elders lead", "kindness celebrated", "modesty required", "Kindness celebrated" }));
            Assert.IsNull(CreedTerms.Tip(new[] { "elders lead" }, new[] { "elders lead" }));
            Assert.IsNull(CreedTerms.Tip(null, null));
        }
    }
}
