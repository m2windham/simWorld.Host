using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.MindState;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The register screens (<see cref="RegisterWindow"/>): their view models turn the player seam's values
    /// into words without re-ranking or re-deriving them, the tabs open and close one screen at a time, and
    /// with a real game each screen shows exactly what the seam returned. This assembly does not reference
    /// UnityEngine.UI, so the screens are read back through their Shown* properties.
    /// </summary>
    public sealed class RegisterTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp() => CoreContentBootstrap.EnsureLoaded();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        // ---- roster view model ----

        [TestCase(0.62f, CitizenFidelity.Tracked, "62%")]
        [TestCase(0.62f, CitizenFidelity.Coarse, "~62%")]
        [TestCase(0.62f, CitizenFidelity.Sampled, "~62%")]
        [TestCase(1.4f, CitizenFidelity.Tracked, "100%")]
        [TestCase(-0.2f, CitizenFidelity.Tracked, "0%")]
        public void AMeasuredValueIsAPercentAndAnEstimateSaysSo(float fraction, CitizenFidelity fidelity, string expected)
        {
            Assert.AreEqual(expected, RosterPanel.Measured(fraction, fidelity));
        }

        [TestCase(0.5f, MentalBreakIntensity.None, CitizenFidelity.Tracked, "50%")]
        [TestCase(0.2f, MentalBreakIntensity.Minor, CitizenFidelity.Tracked, "20%, minor break risk")]
        [TestCase(0.1f, MentalBreakIntensity.Extreme, CitizenFidelity.Coarse, "~10%, extreme break risk")]
        [TestCase(0.5f, MentalBreakIntensity.None, CitizenFidelity.NotTracked, "—")]
        public void MoodIsTheLevelAndTheBreakRiskTheCoreReports(float level, MentalBreakIntensity band, CitizenFidelity fidelity, string expected)
        {
            Assert.AreEqual(expected, RosterPanel.MoodText(level, band, fidelity));
        }

        [Test]
        public void AMoodTheCoreDidNotMeasureIsADash()
        {
            Assert.AreEqual("—", RosterPanel.MoodText(null, null, CitizenFidelity.Tracked));
        }

        [TestCase(0.9f, CitizenFidelity.Tracked, false, false, false, "90%")]
        [TestCase(0.3f, CitizenFidelity.Tracked, true, false, true, "30%, down, sick")]
        [TestCase(0.3f, CitizenFidelity.Tracked, true, true, false, "dead")]
        [TestCase(0.3f, CitizenFidelity.NotTracked, false, false, true, "—, sick")]
        public void HealthIsTheFractionAndTheFlagsTheCoreSets(float fraction, CitizenFidelity fidelity, bool downed, bool dead, bool sick, string expected)
        {
            Assert.AreEqual(expected, RosterPanel.HealthText(fraction, fidelity, downed, dead, sick));
        }

        [TestCase("hauling wood", "HaulToCell", "hauling wood")]
        [TestCase(null, "HaulToCell", "HaulToCell")]
        [TestCase("", null, "—")]
        public void TheActivityIsTheCoresWords(string activity, string job, string expected)
        {
            Assert.AreEqual(expected, RosterPanel.JobText(activity, job));
        }

        [Test]
        public void UnlistedPeopleAreCountedNotHidden()
        {
            Assert.IsNull(RosterPanel.FooterText(0));
            Assert.AreEqual("and 7 more nobody is tracking individually", RosterPanel.FooterText(7));
        }

        // ---- tabs ----

        [Test]
        public void ATabOpensItsScreenAndClosesItAgainAndTheRightColumnMakesRoom()
        {
            UiShell shell = NewShell();
            GameObject right = shell.transform.Find("UiShellCanvas/RightColumn").gameObject;
            Assert.IsFalse(shell.Register.gameObject.activeSelf, "The register starts closed.");
            Assert.IsTrue(right.activeSelf);

            Assert.IsTrue(shell.RegisterTabs.Click(RegisterTab.Citizens));
            Assert.AreEqual(RegisterTab.Citizens, shell.Register.Open);
            Assert.AreEqual("Citizens", shell.Register.ShownTitle);
            Assert.IsFalse(right.activeSelf, "The window takes the right column's room.");
            Assert.AreEqual("No settlement is open.", shell.Register.Roster.ShownFooter, "With no game there is no roster to read.");

            shell.RegisterTabs.Click(RegisterTab.Citizens);
            Assert.AreEqual(RegisterTab.None, shell.Register.Open);
            Assert.IsFalse(shell.Register.gameObject.activeSelf);
            Assert.IsTrue(right.activeSelf);
        }

        // ---- with a real game: each screen shows what the seam returned ----

        [Test]
        public void TheRosterListsTheSeamsCitizensInTheSeamsOrder()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            try
            {
                UiShell shell = StartedShell(out int tile);
                shell.RegisterTabs.Click(RegisterTab.Citizens);

                SettlementRoster roster = GodViewSnapshot.CitizensOf(tile);
                Assert.IsNotNull(roster);
                Assert.Greater(roster.Citizens.Count, 0, "The founders are citizens, so this test proved nothing.");

                var expected = new List<string>();
                foreach (CitizenLine c in roster.Citizens) expected.Add(RosterPanel.Describe(c).ToString());
                CollectionAssert.AreEqual(expected, shell.Register.Roster.ShownRows);
                StringAssert.StartsWith(roster.Citizens[0].Name + " | ", shell.Register.Roster.ShownRows[0], "Names verbatim.");
                Assert.AreEqual(RosterPanel.FooterText(roster.UnlistedCohortPopulation), shell.Register.Roster.ShownFooter);
            }
            finally
            {
                Find.Reset();
            }
        }

        // ---- helpers ----

        private UiShell NewShell()
        {
            var go = new GameObject("RegisterTest", typeof(RectTransform));
            _created.Add(go);
            UiShell shell = go.AddComponent<UiShell>();
            shell.Build();
            return shell;
        }

        /// <summary>A real game with a settlement open, and a shell drawn from it.</summary>
        private UiShell StartedShell(out int tile)
        {
            var harnessGo = new GameObject("RegisterTest.Harness");
            _created.Add(harnessGo);
            SimHarness harness = harnessGo.AddComponent<SimHarness>();
            harness.StartGame();
            Assert.IsTrue(harness.Running, harness.Status);

            UiShell shell = NewShell();
            shell.Bind(null, null);
            shell.Refresh();

            GodViewSnapshot snapshot = GodViewSnapshot.Capture();
            Assert.IsTrue(snapshot.FocusedSettlementTile.HasValue, "Precondition: the harness opened a settlement.");
            tile = snapshot.FocusedSettlementTile.Value;
            return shell;
        }
    }
}
