using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorldHost.UI;
using HostDecisionKind = SimWorldHost.UI.DecisionKind;

namespace SimWorldHost.Tests
{
    /// <summary>The research pick on finish (UX 2.2, core C3): the core's Research decision on the card, its button
    /// opening the notice with the scholars' choice under Keep and the alternatives, and both answers through
    /// <see cref="GodCommands.SetResearchProject"/>, against a real game.</summary>
    public sealed class ResearchPickTests
    {
        private PanelTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            CoreContentBootstrap.EnsureLoaded();
            _world = new PanelTestWorld();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        [Test]
        public void TheCardAndNoticeSayItInWords()
        {
            var d = new Decision(HostDecisionKind.Research, "research:Fire", "Pick the next research", "5 hours");
            Assert.AreEqual("Research  ·  5 hours left", DecisionChip.KickerText(d, 1));
            Assert.AreEqual("Pick research", DecisionChip.ButtonText(HostDecisionKind.Research));
            Assert.AreEqual("Researching Pottery  ·  5 hours to change", ResearchNotice.WindowText("Pottery", "5 hours"));
            Assert.AreEqual("Researching Pottery", ResearchNotice.WindowText("Pottery", null));
        }

        // Finishes what the scholars are on and lets them pick the next, as the works tick does.
        private static ResearchOverview OpenAPick()
        {
            ResearchProjectDef current = ResearchAgenda.EnsureProject();
            Assume.That(current, Is.Not.Null, "The start has something to research.");
            Find.ResearchManager.FinishProject(current);
            ResearchAgenda.EnsureProject();
            ResearchOverview research = GodViewSnapshot.Capture().Research;
            Assume.That(research.AwaitingResearchPick, "A finish opens the pick.");
            return research;
        }

        [Test]
        public void ByDefaultAPickOnlyWaitsOnTheCard()
        {
            using (new PausePrefsScope())
            {
                UiShell shell = _world.StartedShell(out int _);
                OpenAPick();
                shell.Refresh();
                Assert.IsFalse(shell.Notice.PickOpen, "The scholars pick within a day: nothing opens over the map.");
                Assert.IsTrue(shell.Decisions.Pending.Any(p => p.Kind == HostDecisionKind.Research), "The card names it.");
            }
        }

        [Test]
        public void APickOpensItsNoticeAndKeepConfirmsTheScholarsChoice()
        {
            using var prefs = new PausePrefsScope();
            HostOptions.SetPauseOn(PauseKind.Research, true);
            UiShell shell = _world.StartedShell(out int _);
            ResearchOverview research = OpenAPick();
            shell.Refresh();

            // A pick arriving opens its notice, as any arriving decision opens where it is answered.
            Assert.IsTrue(shell.Notice.PickOpen, "The pick's arrival opened the notice.");
            Assert.IsFalse(shell.Decisions.Pending.Any(p => p.Kind == HostDecisionKind.Research), "The notice answers it, not the card.");
            // The card's own way in (as after a load, where the pick is the baseline) opens it the same.
            shell.OpenDecision(new Decision(HostDecisionKind.Research, "research:" + research.SuggestedProjectDefName, "Pick the next research"));
            Assert.IsTrue(shell.Notice.PickOpen);
            StringAssert.StartsWith("Keep ", shell.Notice.ShownKeep);
            StringAssert.StartsWith(ResearchTerms.PickHead, shell.Notice.ShownWindow);
            foreach (string alt in shell.Notice.ShownPicks) StringAssert.StartsWith("Study ", alt);

            shell.Notice.Keep();
            ResearchOverview after = GodViewSnapshot.Capture().Research;
            Assert.IsTrue(after.ChosenByPlayer || !after.AwaitingResearchPick, "Keep answered the pick.");
            Assert.AreEqual(research.SuggestedProjectDefName, after.CurrentProjectDefName);
            Assert.IsFalse(shell.Notice.PickOpen, "The pick ends with the answer.");
        }

        [Test]
        public void ClosingThePickTakesItsKeepButtonWithIt()
        {
            // Review of the menu pass (2026-12-30): a closed pick left Keep switched on, so the next finished research
            // reopened the notice with a stale Keep that switched the study to the old suggestion.
            UiShell shell = _world.StartedShell(out int _);
            OpenAPick();
            Assert.IsTrue(shell.Notice.ShowPick(GodViewSnapshot.Capture(), 0f));
            Assert.IsTrue(shell.Notice.KeepButtonOn, "Precondition: the pick offers Keep.");
            shell.Notice.Close();
            Assert.IsFalse(shell.Notice.PickOpen);
            Assert.IsFalse(shell.Notice.KeepButtonOn, "Keep goes with the pick.");
        }

        [Test]
        public void AnAlternativeChangesCourse()
        {
            UiShell shell = _world.StartedShell(out int _);
            ResearchOverview research = OpenAPick();
            Assert.IsTrue(shell.Notice.ShowPick(GodViewSnapshot.Capture(), 0f));
            Assume.That(shell.Notice.ShownPicks.Count, Is.GreaterThan(0), "Something else can start now.");

            shell.Notice.Study(0);
            ResearchOverview after = GodViewSnapshot.Capture().Research;
            Assert.AreNotEqual(research.SuggestedProjectDefName, after.CurrentProjectDefName);
            Assert.IsFalse(shell.Notice.PickOpen);
        }
    }
}
