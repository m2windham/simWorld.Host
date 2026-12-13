using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>The citizen panel and the roster say how old someone is, in the core's years.</summary>
    public sealed class AgeTermsTests
    {
        [Test]
        public void ThePanelGivesTheYearsAndTheBirthWhenTheyPart()
        {
            Assert.AreEqual("34 years", AgeTerms.Panel(34, 34));
            Assert.AreEqual("1 year", AgeTerms.Panel(1, 1));
            Assert.AreEqual("under a year", AgeTerms.Panel(0, 0));
            Assert.AreEqual("34 years (born 61 years ago)", AgeTerms.Panel(34, 61));
            Assert.AreEqual("34 years", AgeTerms.Panel(34, null));
            Assert.IsNull(AgeTerms.Panel(null, 40), "A remembered view with no age says nothing.");
        }

        [Test]
        public void TheRosterHoverNamesTheStage()
        {
            Assert.AreEqual("Aged 7, a child", AgeTerms.RosterTip(7, "child"));
            Assert.AreEqual("Aged 34, an adult", AgeTerms.RosterTip(34, "adult"));
            Assert.AreEqual("Aged under a year, a baby", AgeTerms.RosterTip(0, "baby"));
            Assert.AreEqual("Aged 50", AgeTerms.RosterTip(50, null));
        }
    }
}
