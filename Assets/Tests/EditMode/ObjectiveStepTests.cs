using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The pinned objective names an unmet condition by its label and keeps the core's whole line, with what holds
    /// it up and the lever that starts it, on the hover (<see cref="ObjectiveStep"/>). Engagement studies: goals C1
    /// ("name the lever and let the player pull it"), which the one-line card cut off with an ellipsis.
    /// </summary>
    public sealed class ObjectiveStepTests
    {
        [Test]
        public void AConditionShowsItsLabelAndKeepsTheWholeLineForTheHover()
        {
            const string text = "50 bronze cast: none yet; waits on Bronze research (not the research focus)";
            Assert.AreEqual("50 bronze cast", ObjectiveStep.Condition("50 bronze cast", text, out string tip));
            Assert.AreEqual(text, tip);
        }

        [Test]
        public void ALineThatSaysNoMoreThanItsLabelHasNoHover()
        {
            Assert.AreEqual("Twenty people", ObjectiveStep.Condition("Twenty people", "Twenty people", out string tip));
            Assert.IsNull(tip);
            Assert.AreEqual("Twenty people", ObjectiveStep.Condition("Twenty people", null, out tip));
            Assert.IsNull(tip);
        }

        [Test]
        public void ALineWithNoLabelIsShownWhole()
        {
            Assert.AreEqual("Everyone housed: 80% are", ObjectiveStep.Condition(null, "Everyone housed: 80% are", out string tip));
            Assert.IsNull(tip);
        }
    }
}
