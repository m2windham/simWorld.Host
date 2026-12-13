using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>The citizen card says why someone stands about, in the core's words, and only while they do.</summary>
    public sealed class IdleReasonTests
    {
        [Test]
        public void TheCoresReasonIsShownVerbatim()
        {
            Assert.AreEqual("Every kind of work is switched off for Kel.",
                SeamText.IdleText("Every kind of work is switched off for Kel."));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void ABusyPersonHasNoIdleLine(string why)
        {
            Assert.IsNull(SeamText.IdleText(why));
        }
    }
}
