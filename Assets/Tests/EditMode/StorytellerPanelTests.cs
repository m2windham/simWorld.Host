using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The Story screen (<see cref="StorytellerPanel"/>) and New game: the screen lists the core's catalogue in
    /// its order with the one in force marked, Choose goes through <see cref="GodCommands.SetStoryteller"/> and
    /// <see cref="GodCommands.SetDifficulty"/> with the core's answer verbatim, and the <see cref="GameMenu"/>'s
    /// New game keeps both choices for the new world.
    /// </summary>
    public sealed class StorytellerPanelTests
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

        [Test]
        public void TheScreenIsTheCatalogueInItsOrderWithTheOneInForceMarked()
        {
            UiShell shell = _world.StartedShell(out int _);
            Assert.IsTrue(shell.RegisterTabs.Click(RegisterTab.Story));
            Assert.AreEqual("Storyteller", shell.Register.ShownTitle);
            StorytellerPanel panel = shell.Register.Story;

            StorytellerView view = GodViewSnapshot.Capture().Storyteller;
            Assert.Greater(view.Storytellers.Count, 1, "Content holds several storytellers, so this test proved nothing.");
            Assert.Greater(view.Difficulties.Count, 1);
            Assert.IsNotNull(view.Current, "Precondition: a new game has a storyteller.");
            Assert.AreEqual(StorytellerPanel.CurrentText(view), panel.ShownCurrent);
            StringAssert.Contains(view.Current.Label, panel.ShownCurrent);

            var expected = view.Storytellers.Select(o => "Storyteller | " + o.Label + " | " + (o.DefName == view.Current.DefName ? StorytellerPanel.InForce : "Choose"))
                .Concat(view.Difficulties.Select(o => "Difficulty | " + o.Label + " | "
                    + (view.CurrentDifficulty != null && o.DefName == view.CurrentDifficulty.DefName ? StorytellerPanel.InForce : "Choose")))
                .ToList();
            CollectionAssert.AreEqual(expected, panel.ShownRows);
            Assert.IsFalse(panel.Click(view.Current.DefName, difficulty: false), "The one in force has no Choose.");
        }

        [Test]
        public void ChooseGoesThroughTheCoreAndItsAnswerIsShownVerbatim()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Story);
            StorytellerPanel panel = shell.Register.Story;

            StorytellerView view = GodViewSnapshot.Capture().Storyteller;
            StorytellerOption teller = view.Storytellers.First(o => o.DefName != view.Current.DefName);
            Assert.IsTrue(panel.Click(teller.DefName, difficulty: false));
            Assert.AreEqual(teller.DefName, GodViewSnapshot.Capture().Storyteller.Current.DefName, "The click went through the core.");
            Assert.AreEqual(teller.Label + " is now telling this civilization's story.", panel.ShownFeedback);

            DifficultyOption level = view.Difficulties.First(o => view.CurrentDifficulty == null || o.DefName != view.CurrentDifficulty.DefName);
            Assert.IsTrue(panel.Click(level.DefName, difficulty: true));
            Assert.AreEqual(level.DefName, GodViewSnapshot.Capture().Storyteller.CurrentDifficulty.DefName);
            Assert.AreEqual("The story is now being told on " + level.Label + ".", panel.ShownFeedback);
            Assert.AreEqual(StorytellerPanel.CurrentText(GodViewSnapshot.Capture().Storyteller), panel.ShownCurrent, "Re-read at once.");
        }

        [Test]
        public void AStaleRowShowsTheCoresAnswerNotTheHostsGuess()
        {
            UiShell shell = _world.StartedShell(out int _);
            shell.RegisterTabs.Click(RegisterTab.Story);
            StorytellerPanel panel = shell.Register.Story;

            StorytellerView view = GodViewSnapshot.Capture().Storyteller;
            StorytellerOption teller = view.Storytellers.First(o => o.DefName != view.Current.DefName);
            Assert.AreEqual(GodCommandOutcome.Done, GodCommands.SetStoryteller(teller.DefName).Outcome, "Chosen elsewhere first.");
            GodCommandResult expected = GodCommands.SetStoryteller(teller.DefName);
            Assert.AreEqual(GodCommandOutcome.NoChange, expected.Outcome);

            Assert.IsTrue(panel.Click(teller.DefName, difficulty: false), "The stale row still offers Choose.");
            Assert.AreEqual(expected.Reason, panel.ShownFeedback, "The core's reason, verbatim.");
        }

        [Test]
        public void NewGameKeepsTheChosenStorytellerAndDifficulty()
        {
            UiShell shell = _world.StartedShell(out int _);
            StorytellerView view = GodViewSnapshot.Capture().Storyteller;
            StorytellerOption teller = view.Storytellers.First(o => o.DefName != view.Current.DefName);
            DifficultyOption level = view.Difficulties.First(o => view.CurrentDifficulty == null || o.DefName != view.CurrentDifficulty.DefName);
            Assert.AreEqual(GodCommandOutcome.Done, GodCommands.SetStoryteller(teller.DefName).Outcome);
            Assert.AreEqual(GodCommandOutcome.Done, GodCommands.SetDifficulty(level.DefName).Outcome);

            SimHarness harness = _world.Harness;
            GameMenu menu = shell.Menu;
            menu.Bind(harness);
            menu.Camera = null;
            menu.NewGame();
            Assert.IsTrue(harness.Running, harness.Status);

            StorytellerView after = GodViewSnapshot.Capture().Storyteller;
            Assert.AreEqual(teller.DefName, after.Current.DefName, "The new world is told by the chosen storyteller.");
            Assert.AreEqual(level.DefName, after.CurrentDifficulty.DefName, "At the chosen difficulty.");
            StringAssert.StartsWith(harness.Status, menu.ShownFeedback, "The harness's own report comes first.");
            StringAssert.Contains(teller.Label + " is now telling this civilization's story.", menu.ShownFeedback, "Then the core's words.");
        }
    }
}
