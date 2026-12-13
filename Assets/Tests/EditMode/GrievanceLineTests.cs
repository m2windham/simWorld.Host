using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>The diplomacy row says what turned a people against us, in the core's words, and only when it can.</summary>
    public sealed class GrievanceLineTests
    {
        [Test]
        public void TheCoresSentenceIsShownVerbatim()
        {
            Assert.AreEqual("Things soured when you refused their tribute, 3 days ago.",
                SeamText.GrievanceText("Things soured when you refused their tribute, 3 days ago."));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ")]
        public void NothingNamedMeansNoLine(string grievance)
        {
            Assert.IsNull(SeamText.GrievanceText(grievance));
        }
    }
}
