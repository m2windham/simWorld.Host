using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The research list says what a project will take in days at the town's pace, or the points the town really
    /// pays, never the tree's base cost, and marks what the ages wait on (onboarding blueprint F2: the playtest's
    /// rusher picked "cost 250" as the cheapest when the frontier made it more than seven times that).
    /// </summary>
    public sealed class ResearchDaysTests
    {
        private static ResearchProjectOption Finished(string label)
        {
            ConstructorInfo ctor = typeof(ResearchProjectOption)
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(c => c.GetParameters().Length == 14);
            return (ResearchProjectOption)ctor.Invoke(new object[]
            {
                label, label, "", 250f, null, false, true, false, 1f,
                (IReadOnlyList<string>)new List<string>(), null, 250f, false, false,
            });
        }

        [Test]
        public void TheFinishedHoverStaysShortForALongList()
        {
            // DougPC, PR 65: 68 names one to a line made a card taller than a 1280x720 screen. The hover names the
            // last few and counts the rest, in one wrapping paragraph.
            var projects = new List<ResearchProjectOption>();
            for (int i = 0; i < 68; i++) projects.Add(Finished("Long project name number " + i));
            string tip = ResearchPanel.FinishedTip(projects);
            StringAssert.DoesNotContain("\n", tip);
            StringAssert.EndsWith("and " + (68 - ResearchPanel.FinishedTipNames) + " more.", tip);
            StringAssert.Contains("number 67", tip, "The last names in the list are the ones named.");
            StringAssert.DoesNotContain("number 0,", tip);
            Assert.LessOrEqual(tip.Length, 420, "About ten lines at the tooltip card's 300 px width.");

            var few = new List<ResearchProjectOption> { Finished("Fire"), Finished("Stone tools") };
            Assert.AreEqual("Fire, Stone tools.", ResearchPanel.FinishedTip(few));
            Assert.IsNull(ResearchPanel.FinishedTip(new List<ResearchProjectOption>()));
        }

        private static ResearchProjectOption Option(
            float cost = 250f, float? days = null, float priced = 1870f, bool asks = false, bool gate = false,
            bool current = false, bool finished = false, bool canStart = true, float progress = 0f)
        {
            ConstructorInfo ctor = typeof(ResearchProjectOption)
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(c => c.GetParameters().Length == 14);
            return (ResearchProjectOption)ctor.Invoke(new object[]
            {
                "Agriculture", "Agriculture", "Sow and reap.", cost, null, current, finished, canStart, progress,
                (IReadOnlyList<string>)new List<string>(), days, priced, asks, gate,
            });
        }

        [Test]
        public void BeforeTheTownHasAPaceTheRowShowsWhatTheTownReallyPays()
        {
            ResearchProjectOption p = Option();
            Assert.AreEqual("cost 1870", ResearchTerms.StateText(p));
            StringAssert.DoesNotContain("250", ResearchTerms.StateText(p), "The tree's base cost is not the town's price.");
        }

        [Test]
        public void WithAPaceTheRowShowsDays()
        {
            ResearchProjectOption p = Option(days: 4.2f);
            Assert.AreEqual(p.DaysLeftText, ResearchTerms.StateText(p));
            StringAssert.Contains("day", ResearchTerms.StateText(p));
        }

        [Test]
        public void TheProjectBeingStudiedSaysHowLongIsLeft()
        {
            ResearchProjectOption p = Option(days: 2f, current: true, progress: 0.4f);
            Assert.AreEqual("studying, 40%, " + p.DaysLeftText + " left", ResearchTerms.StateText(p));
        }

        [Test]
        public void WhatTheAgesWaitOnIsMarkedAndExplainedOnHover()
        {
            ResearchProjectOption asks = Option(asks: true, gate: true);
            ResearchProjectOption gate = Option(gate: true);
            ResearchProjectOption plain = Option();

            Assert.AreEqual("the era waits on it", ResearchTerms.NeedMark(asks), "The era's own ask comes before the next era.");
            Assert.AreEqual("next era", ResearchTerms.NeedMark(gate));
            Assert.IsNull(ResearchTerms.NeedMark(plain));
            StringAssert.EndsWith("  ·  next era", ResearchTerms.StateText(gate));

            StringAssert.StartsWith("The era we are in waits on this", ResearchTerms.NeedTip(asks));
            StringAssert.StartsWith("The way into the next era", ResearchTerms.NeedTip(gate));
            StringAssert.Contains("Costs the town 1870 points.", ResearchTerms.NeedTip(plain));
            Assert.IsNull(ResearchTerms.NeedTip(Option(finished: true, gate: true)));
        }

        [Test]
        public void TheScreensRowsCarryTheTipOnTheName()
        {
            CoreContentBootstrap.EnsureLoaded();
            var world = new PanelTestWorld();
            try
            {
                UiShell shell = world.StartedShell(out int _);
                shell.RegisterTabs.Click(RegisterTab.Research);
                ResearchPanel panel = shell.Register.Research;
                Assert.IsTrue(panel.ClickLockedHeading(), "The locked group folds by default; open it to see every row.");
                ResearchOverview research = GodViewSnapshot.Capture().Research;
                ResearchProjectOption open = research.Projects.First(p => !p.IsFinished);
                // The name's hover is the description, then the need (UI round 2, batch 4).
                Assert.AreEqual(ResearchPanel.RowTip(open), panel.ShownTip(open.DefName));
                StringAssert.EndsWith(ResearchTerms.NeedTip(open), panel.ShownTip(open.DefName));
            }
            finally
            {
                world.Dispose();
            }
        }
    }
}
