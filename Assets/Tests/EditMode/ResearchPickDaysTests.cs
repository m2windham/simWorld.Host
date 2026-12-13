using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The research pick notice says how long the scholars' choice and each alternative will take and whether the
    /// age needs it, so the question can be answered without opening the research screen (onboarding blueprint C6:
    /// "Pit dwellings: about 1 day; needed to leave this age").
    /// </summary>
    public sealed class ResearchPickDaysTests
    {
        private static ResearchProjectOption Option(float? days = null, bool asks = false, bool gate = false)
        {
            ConstructorInfo ctor = typeof(ResearchProjectOption)
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(c => c.GetParameters().Length == 14);
            return (ResearchProjectOption)ctor.Invoke(new object[]
            {
                "PitDwellings", "Pit dwellings", "Dig in against the cold.", 250f, null, false, false, true, 0f,
                (IReadOnlyList<string>)new List<string>(), days, 1870f, asks, gate,
            });
        }

        [Test]
        public void ThePickLineSaysHowLongTheChoiceTakesAndThatTheAgeWaitsOnIt()
        {
            ResearchProjectOption p = Option(days: 4f, asks: true, gate: true);
            Assert.AreEqual(
                "The scholars have begun Pit dwellings, about " + p.DaysLeftText + "; the age waits on it. 5 hours to change course.",
                ResearchTerms.PickLine("Pit dwellings", p, "5 hours"));
        }

        [Test]
        public void ThePickLineNamesTheNextAgeAndLeavesOutDaysBeforeThereIsAPace()
        {
            Assert.AreEqual("The scholars have begun Pit dwellings; it leads to the next age.",
                ResearchTerms.PickLine("Pit dwellings", Option(gate: true), null));
            Assert.AreEqual("The scholars have begun Pit dwellings. 5 hours to change course.",
                ResearchTerms.PickLine("Pit dwellings", Option(), "5 hours"));
            Assert.AreEqual("The scholars have begun Pit dwellings. 5 hours to change course.",
                ResearchTerms.PickLine("Pit dwellings", null, "5 hours"));
        }

        [Test]
        public void AStudyButtonSaysTheDaysAndPutsThePointsAndTheReasonOnHover()
        {
            ResearchProjectOption p = Option(days: 2f, gate: true);
            Assert.AreEqual("Study Pit dwellings, about " + p.DaysLeftText + ", toward the next era",
                ResearchTerms.StudyText("Pit dwellings", true, p));
            Assert.AreEqual("Study Pit dwellings", ResearchTerms.StudyText("Pit dwellings", false, Option()));

            string tip = ResearchTerms.StudyTip(p.Description, p);
            StringAssert.StartsWith("Dig in against the cold.\n\n", tip);
            StringAssert.Contains("1870 points", tip);
            Assert.AreEqual("Dig in against the cold.", ResearchTerms.StudyTip("Dig in against the cold.", null));
        }
    }
}
