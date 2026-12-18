using NUnit.Framework;
using SimWorldHost;

namespace SimWorldHost.Tests
{
    /// <summary>The soak's split of a frame: ticking, the host's scripts, and the engine's rest.</summary>
    public sealed class FrameSectionsTests
    {
        [Test]
        public void TheHostsScriptTimeLeavesOutTheTicking()
        {
            Assert.AreEqual(8f, FrameSections.HostScriptMs(30f, 2f, 24f), 1e-4f);
            Assert.AreEqual(0f, FrameSections.HostScriptMs(10f, 0f, 12f), "never below zero");
        }

        [Test]
        public void TheEnginesRestIsTheFrameLessEveryScript()
        {
            Assert.AreEqual(100f, FrameSections.EngineMs(150f, 45f, 5f), 1e-4f);
            Assert.AreEqual(0f, FrameSections.EngineMs(8f, 9f, 1f), "never below zero");
        }
    }
}
