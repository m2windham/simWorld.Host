using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The Research screen (<see cref="ResearchPanel"/>): it lists the seam's projects as the seam flags them,
    /// offers Study only where the core says a project can start, sends a click through
    /// <see cref="GodCommands.SetResearchProject"/> and shows the core's answer verbatim.
    /// </summary>
    public sealed class ResearchPanelTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        [TestCase(0f, "0%")]
        [TestCase(0.334f, "33%")]
        [TestCase(0.59f, "59%")]
        [TestCase(1.4f, "100%")]
        public void APercentIsRoundedAndClamped(float value, string expected)
        {
            Assert.AreEqual(expected, ResearchPanel.Percent(value));
        }

        [Test]
        public void TheResearchTabOpensItsScreen()
        {
            UiShell shell = _world.NewShell();
            CollectionAssert.Contains(shell.RegisterTabs.ShownTabs, "Research");
            Assert.IsTrue(shell.RegisterTabs.Click(RegisterTab.Research));
            Assert.AreEqual("Research", shell.Register.ShownTitle);
            Assert.IsTrue(shell.Register.Research.gameObject.activeSelf);
        }

        [Test]
        public void TheScreenIsTheSeamsProjectsGroupedByTheSeamsFlags()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Research);
            ResearchPanel panel = shell.Register.Research;
            Assert.IsTrue(panel.ClickLockedHeading(), "The locked group folds by default; open it to see every row.");

            ResearchOverview research = GodViewSnapshot.Capture().Research;
            Assert.Greater(research.Projects.Count, 0, "Content holds research projects, so this test proved nothing.");
            List<ResearchProjectOption> ordered = ResearchPanel.Ordered(research.Projects);
            Assert.AreEqual(ordered.Count, panel.ShownRows.Count);
            Assert.AreEqual(ResearchPanel.CurrentText(research), panel.ShownCurrent);
            Assert.AreEqual(ResearchPanel.FinishedText(research.Projects), panel.ShownFinished);
            Assert.AreEqual(ResearchPanel.FinishedTip(research.Projects), panel.ShownFinishedTip);
            Assert.LessOrEqual(panel.ShownDescriptions, 1, "Only the project being studied describes itself in its row.");

            bool sawLocked = false;
            for (int i = 0; i < ordered.Count; i++)
            {
                ResearchProjectOption p = ordered[i];
                bool startable = p.CanStartNow && !p.IsFinished && !p.IsCurrent;
                Assert.AreEqual(p.Label + " | " + ResearchPanel.StateText(p) + " | " + (startable ? "Study" : ""), panel.ShownRows[i],
                    $"'{p.DefName}': the core's label, and Study exactly where the core would start it.");
                if (!p.CanStartNow && !p.IsFinished)
                {
                    sawLocked = true;
                    Assert.IsFalse(panel.ClickStudy(p.DefName), "A locked project has nothing to click.");
                    foreach (string prerequisite in p.LockedBehind) StringAssert.Contains(prerequisite, panel.ShownRows[i]);
                }
            }
            Assert.IsTrue(sawLocked, "No locked project at the start, so the refusal side proved nothing.");
        }

        [Test]
        public void StudyGoesThroughTheCoreAndItsAnswerIsShownVerbatim()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Research);
            ResearchPanel panel = shell.Register.Research;

            ResearchProjectOption pick = GodViewSnapshot.Capture().Research.Projects
                .First(p => p.CanStartNow && !p.IsFinished && !p.IsCurrent);
            Assert.IsTrue(panel.ClickStudy(pick.DefName));

            ResearchOverview after = GodViewSnapshot.Capture().Research;
            Assert.AreEqual(pick.DefName, after.CurrentProjectDefName, "The click went through the core.");
            Assert.AreEqual(pick.Label + " is now the civilization's research focus.", panel.ShownFeedback,
                "The core's sentence, character for character.");
            Assert.AreEqual(ResearchPanel.CurrentText(after), panel.ShownCurrent, "The screen re-read the seam at once.");
            Assert.IsFalse(panel.ClickStudy(pick.DefName), "The project being studied has no Study.");
        }

        [Test]
        public void AStaleRowShowsTheCoresRefusalNotTheHostsGuess()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Research);
            ResearchPanel panel = shell.Register.Research;

            ResearchProjectOption pick = GodViewSnapshot.Capture().Research.Projects
                .First(p => p.CanStartNow && !p.IsFinished && !p.IsCurrent);
            shell.Register.Render(GodViewSnapshot.Capture());

            // The world moves on between the screen's read and the click: the project is set elsewhere.
            Assert.AreEqual(GodCommandOutcome.Done, GodCommands.SetResearchProject(pick.DefName).Outcome);
            GodCommandResult expected = GodCommands.SetResearchProject(pick.DefName);
            Assert.AreNotEqual(GodCommandOutcome.Done, expected.Outcome, "Precondition: a second pick is not a change.");

            Assert.IsTrue(panel.ClickStudy(pick.DefName), "The stale row still offers Study.");
            Assert.AreEqual(expected.Reason, panel.ShownFeedback, "The core's reason, verbatim.");
        }
    }
}
