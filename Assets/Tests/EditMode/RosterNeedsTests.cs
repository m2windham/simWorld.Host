using NUnit.Framework;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>The roster's health cell names the needs that hurt now, and hunger makes the row urgent.</summary>
    public sealed class RosterNeedsTests
    {
        [Test]
        public void HurtingNeedsFollowHealthInTheCoresOrder()
        {
            Assert.AreEqual("64%, sick, hungry, exhausted",
                NeedTerms.Health("64%, sick", new[] { NeedTerms.Food, NeedTerms.Rest }, dead: false));
            Assert.AreEqual("~80%, no leisure", NeedTerms.Health("~80%", new[] { NeedTerms.Joy }, dead: false));
            Assert.AreEqual("80%", NeedTerms.Health("80%", new string[0], dead: false));
            Assert.AreEqual("dead", NeedTerms.Health("dead", new[] { NeedTerms.Food }, dead: true));
        }

        [Test]
        public void OnlyHungerMakesTheRowUrgent()
        {
            Assert.IsTrue(NeedTerms.Urgent(new[] { NeedTerms.Rest, NeedTerms.Food }, dead: false));
            Assert.IsFalse(NeedTerms.Urgent(new[] { NeedTerms.Rest, NeedTerms.Joy }, dead: false));
            Assert.IsFalse(NeedTerms.Urgent(null, dead: false));
            Assert.IsFalse(NeedTerms.Urgent(new[] { NeedTerms.Food }, dead: true));
        }

        [Test]
        public void TheHoverSaysWhatEachNeedAsksFor()
        {
            Assert.AreEqual("Hungry: they need a meal soon, and will weaken without one.\nExhausted: they need a bed and a night's sleep.",
                NeedTerms.Tip(new[] { NeedTerms.Food, NeedTerms.Rest }, dead: false));
            Assert.IsNull(NeedTerms.Tip(new string[0], dead: false));
            Assert.AreEqual("Warmth: this need is running out.", NeedTerms.Tip(new[] { "Warmth" }, dead: false));
            Assert.AreEqual("warmth", NeedTerms.Word("Warmth"));
        }

        [Test]
        public void TheCellNamesHungerFirstAndCountsTheRest()
        {
            Assert.AreEqual("100%, hungry +1", NeedTerms.ShortHealth("100%", new[] { NeedTerms.Rest, NeedTerms.Food }, dead: false));
            Assert.AreEqual("64%, sick, exhausted", NeedTerms.ShortHealth("64%, sick", new[] { NeedTerms.Rest }, dead: false));
            Assert.AreEqual("80%", NeedTerms.ShortHealth("80%", new string[0], dead: false));
            Assert.AreEqual("dead", NeedTerms.ShortHealth("dead", new[] { NeedTerms.Food }, dead: true));
        }

        [Test]
        public void ALongActivityIsWholeOnTheHover()
        {
            Assert.AreEqual("Hauling to a construction site.", RosterPanel.JobTip("hauling to a construction site"));
            Assert.IsNull(RosterPanel.JobTip("sleeping"));
            Assert.IsNull(RosterPanel.JobTip(null));
        }
    }
}
