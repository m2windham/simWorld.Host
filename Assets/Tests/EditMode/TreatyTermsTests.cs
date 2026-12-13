using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>The Sign button's hover says what the treaty commits us to, from the catalogue's own fields.</summary>
    public sealed class TreatyTermsTests
    {
        [Test]
        public void APactSaysItStopsWarAndHowLongItBinds()
        {
            Assert.AreEqual("Neither side will declare war on the other while this pact holds.\n"
                            + TreatyTerms.NoWar + "\nLasts 60 days once signed.",
                TreatyTerms.Tip("Neither side will declare war on the other while this pact holds.", true, false, 60, atWar: false));
        }

        [Test]
        public void SignedMidWarItSaysTheWarEnds()
        {
            string tip = TreatyTerms.Tip("", true, false, 60, atWar: true);
            StringAssert.StartsWith(TreatyTerms.EndsWar, tip);
        }

        [Test]
        public void AnAllianceSaysBothAndThatItNeverLapses()
        {
            string tip = TreatyTerms.Tip("A lasting pact.", true, true, 0, atWar: false);
            Assert.AreEqual("A lasting pact.\n" + TreatyTerms.NoWar + "\n" + TreatyTerms.BetterTrade + "\n" + TreatyTerms.NoLapse, tip);
            Assert.AreEqual("Lasts 1 day once signed.", TreatyTerms.LastsText(1));
        }
    }
}
