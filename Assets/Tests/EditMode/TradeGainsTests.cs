using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>The trade screen says how much the negotiator and a treaty each better the prices.</summary>
    public sealed class TradeGainsTests
    {
        [Test]
        public void TheNegotiatorsGainIsNamed()
        {
            Assert.AreEqual("Negotiator: Ada, 8% better prices.", TradeTerms.Gains("Ada", 0.08f, 0f));
        }

        [Test]
        public void ATradePactAddsItsShare()
        {
            Assert.AreEqual("Negotiator: Ada, 8% better prices. Treaty: 5% more.", TradeTerms.Gains("Ada", 0.08f, 0.05f));
            Assert.AreEqual("Treaty: 5% better prices.", TradeTerms.Gains(null, 0f, 0.05f));
        }

        [Test]
        public void NothingToSayMeansNoLine()
        {
            Assert.AreEqual("Negotiator: Ada.", TradeTerms.Gains("Ada", 0f, 0f));
            Assert.IsNull(TradeTerms.Gains(null, 0f, 0f));
            Assert.AreEqual(1, TradeTerms.Percent(0.002f), "A gain is never shown as 0%.");
        }
    }
}
