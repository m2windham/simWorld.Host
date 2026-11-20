using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The Diplomacy screen (<see cref="DiplomacyPanel"/>): the creed line is the seam's ideology, the rows
    /// are the seam's civilizations in the seam's order, the one control follows the seam's war flag, and a
    /// click goes through <see cref="GodCommands.DeclareWar"/> or <see cref="GodCommands.MakePeace"/> with the
    /// core's answer shown verbatim. Rivals exist from time zero only in a populated start.
    /// </summary>
    public sealed class DiplomacyPanelTests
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
        public void ASoloStartKnowsNoOtherCivilizationAndSaysSo()
        {
            UiShell shell = _world.StartedShell(out int _);
            Assert.IsTrue(shell.RegisterTabs.Click(RegisterTab.Diplomacy));
            Assert.AreEqual("Diplomacy", shell.Register.ShownTitle);
            DiplomacyPanel panel = shell.Register.Diplomacy;

            Assert.AreEqual(DiplomacyPanel.IdeologyText(GodViewSnapshot.CurrentIdeology()), panel.ShownIdeology);
            if (GodViewSnapshot.Capture().Civilizations.Count > 0)
                Assert.Inconclusive("The solo start knew another civilization; the empty line was not exercised.");
            Assert.AreEqual(DiplomacyPanel.NoneKnown, panel.ShownEmpty);
            CollectionAssert.IsEmpty(panel.ShownRows);
        }

        [Test]
        public void TheRowsAreTheSeamsCivilizationsAndTheControlFollowsTheWarFlag()
        {
            UiShell shell = _world.StartedShell(out int _, solo: false);
            shell.RegisterTabs.Click(RegisterTab.Diplomacy);
            DiplomacyPanel panel = shell.Register.Diplomacy;

            IReadOnlyList<FactionRelationView> civs = GodViewSnapshot.Capture().Civilizations;
            IReadOnlyList<TreatyOption> treaties = TreatyCatalogue.Treaties();
            Assert.Greater(civs.Count, 0, "A populated start holds rivals, so this test proved nothing.");
            Assert.Greater(treaties.Count, 0, "Content holds treaties, so the Sign side proved nothing.");
            Assert.IsNull(panel.ShownEmpty);
            Assert.AreEqual(civs.Count, panel.ShownRows.Count);
            for (int i = 0; i < civs.Count; i++)
            {
                FactionRelationView c = civs[i];
                string signs = c.CanSignTreaty ? string.Join(", ", treaties.Select(t => "Sign " + t.Label)) : c.TreatyReason;
                Assert.AreEqual(
                    c.Name + " | " + c.CivilizationLabel + " | " + DiplomacyPanel.StandingText(c) + " | "
                    + DiplomacyPanel.TreatiesText(c.Treaties) + " | " + (c.AtWar ? "Make peace" : "Declare war") + " | " + signs,
                    panel.ShownRows[i], $"'{c.CivilizationId}' as the seam gave it.");
                Assert.AreEqual(c.CanSignTreaty ? null : c.TreatyReason, panel.ShownTreatyReason(c.CivilizationId),
                    "A civilization no treaty can be signed with shows the core's reason in place of the buttons.");
                if (!c.CanSignTreaty) Assert.IsFalse(panel.ClickSign(c.CivilizationId, treaties[0].DefName));
            }
        }

        [Test]
        public void SigningATreatyGoesThroughTheCoreAndTheRowShowsIt()
        {
            UiShell shell = _world.StartedShell(out int _, solo: false);
            shell.RegisterTabs.Click(RegisterTab.Diplomacy);
            DiplomacyPanel panel = shell.Register.Diplomacy;

            FactionRelationView target = GodViewSnapshot.Capture().Civilizations.FirstOrDefault(c => c.CanSignTreaty && !c.Defeated);
            Assert.IsNotNull(target, "Precondition: some rival will sign.");
            TreatyOption treaty = TreatyCatalogue.Treaties()[0];

            Assert.IsTrue(panel.ClickSign(target.CivilizationId, treaty.DefName));
            Assert.AreEqual(treaty.Label + " signed with " + target.Name + ".", panel.ShownFeedback, "The core's sentence, verbatim.");
            FactionRelationView after = GodViewSnapshot.Capture().Civilizations.First(c => c.CivilizationId == target.CivilizationId);
            Assert.IsTrue(after.Treaties.Any(t => t.DefName == treaty.DefName), "The click went through the core.");
            StringAssert.Contains(treaty.Label, panel.ShownRows.First(r => r.StartsWith(target.Name + " | ")), "The row re-read the seam.");
        }

        [Test]
        public void DeclaringWarAndMakingPeaceGoThroughTheCore()
        {
            UiShell shell = _world.StartedShell(out int _, solo: false);
            shell.RegisterTabs.Click(RegisterTab.Diplomacy);
            DiplomacyPanel panel = shell.Register.Diplomacy;

            FactionRelationView target = GodViewSnapshot.Capture().Civilizations.FirstOrDefault(c => !c.AtWar && !c.Defeated);
            Assert.IsNotNull(target, "Precondition: some rival is at peace with the player.");

            Assert.AreEqual(DiplomacyPanel.DeclareWarLabel, panel.Click(target.CivilizationId));
            FactionRelationView atWar = GodViewSnapshot.Capture().Civilizations.First(c => c.CivilizationId == target.CivilizationId);
            Assert.IsTrue(atWar.AtWar, "The click went through the core: " + panel.ShownFeedback);
            Assert.AreEqual("War declared on " + target.Name + ".", panel.ShownFeedback, "The core's sentence, verbatim.");
            StringAssert.Contains(" | Make peace | ", panel.ShownRows.First(r => r.StartsWith(target.Name + " | ")), "The row re-read the seam.");

            Assert.AreEqual(DiplomacyPanel.MakePeaceLabel, panel.Click(target.CivilizationId));
            GodCommandResult again = GodCommands.MakePeace(target.CivilizationId);
            bool peace = !GodViewSnapshot.Capture().Civilizations.First(c => c.CivilizationId == target.CivilizationId).AtWar;
            if (peace) Assert.AreEqual("Peace made with " + target.Name + ".", panel.ShownFeedback);
            else Assert.AreEqual(again.Reason, panel.ShownFeedback, "A refused peace shows the core's reason.");
        }

        [Test]
        public void AStaleRowShowsTheCoresAnswerNotTheHostsGuess()
        {
            UiShell shell = _world.StartedShell(out int _, solo: false);
            shell.RegisterTabs.Click(RegisterTab.Diplomacy);
            DiplomacyPanel panel = shell.Register.Diplomacy;

            FactionRelationView target = GodViewSnapshot.Capture().Civilizations.FirstOrDefault(c => !c.AtWar && !c.Defeated);
            Assert.IsNotNull(target, "Precondition: some rival is at peace with the player.");

            // War is declared elsewhere between the screen's read and the click: the row still offers war.
            Assert.AreEqual(GodCommandOutcome.Done, GodCommands.DeclareWar(target.CivilizationId).Outcome);
            GodCommandResult expected = GodCommands.DeclareWar(target.CivilizationId);
            Assert.AreNotEqual(GodCommandOutcome.Done, expected.Outcome);

            Assert.AreEqual(DiplomacyPanel.DeclareWarLabel, panel.Click(target.CivilizationId));
            Assert.AreEqual(expected.Reason, panel.ShownFeedback, "The core's reason, verbatim.");
        }
    }
}
