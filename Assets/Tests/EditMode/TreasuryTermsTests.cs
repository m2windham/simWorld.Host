using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>A tribute's treasury line goes by the core's word on whether the sum can be handed over, goods included
    /// (sim #204, backlog 130). Pure, so it runs without the editor.</summary>
    public sealed class TreasuryTermsTests
    {
        [Test]
        public void EnoughSilverIsEnough()
        {
            Assert.AreEqual("312 silver now, enough", QuestTerms.TreasuryValue(312, 140, true));
            Assert.AreEqual("312 silver now, enough", QuestTerms.TreasuryValue(312, 140));
        }

        [Test]
        public void AShortPurseSaysWhetherGoodsMakeUpTheRest()
        {
            Assert.AreEqual("80 silver now; goods make up the other 60", QuestTerms.TreasuryValue(80, 140, true));
            Assert.AreEqual("80 silver now, 60 short, and too few goods to make it up", QuestTerms.TreasuryValue(80, 140, false));
            Assert.AreEqual("80 silver now, 60 short, and too few goods to make it up", QuestTerms.TreasuryValue(80, 140));
        }
    }
}
