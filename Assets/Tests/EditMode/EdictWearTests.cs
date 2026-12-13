using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// An edict that stands until rescinded says how long it has stood and, once its mood cost has grown with
    /// time in force, by how much (<see cref="EdictTerms"/>; feedback blueprint D, decisions C4).
    /// </summary>
    public sealed class EdictWearTests
    {
        [Test]
        public void AStandingEdictSaysHowLongItHasStood()
        {
            Assert.AreEqual("In force 40 days", EdictTerms.StandingText(true, null, 40, -6f, -6f));
            Assert.AreEqual("In force 1 day", EdictTerms.StandingText(true, null, 1, 0f, null));
        }

        [Test]
        public void OnceItsCostHasGrownTheRowSaysByHowMuch()
        {
            Assert.AreEqual("In force 466 days  ·  mood cost now 9, up from 6",
                EdictTerms.StandingText(true, null, 466, -9f, -6f));
        }

        [Test]
        public void AFixedCourseOrAnEdictNotInForceHasNoStandingLine()
        {
            Assert.IsNull(EdictTerms.StandingText(true, 3f, 2, -6f, -6f), "A fixed course has its own countdown.");
            Assert.IsNull(EdictTerms.StandingText(false, null, null, -6f, -6f));
            Assert.IsNull(EdictTerms.StandingText(true, null, null, -6f, -6f), "No days from the core, no line.");
        }

        [Test]
        public void AMeasurePeopleLikeDoesNotReadAsACostGrown()
        {
            Assert.AreEqual("In force 500 days", EdictTerms.StandingText(true, null, 500, 4f, 4f));
        }
    }
}
