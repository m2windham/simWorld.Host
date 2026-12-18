using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The era beside the status bar's place: the era the civilization is in, the next and how far toward it
    /// (<see cref="EraOutlook.Progress"/>), and on a click the era panel with the missing gates (whether each
    /// can start now), the conditions, what the era opened, renewal and rivals.
    /// </summary>
    public sealed class EraReadoutTests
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

        [TestCase("Sticks and stones", "Agrarian", 0.43f, "Sticks and stones  ·  toward Agrarian 43%")]
        [TestCase(null, "Sticks and stones", 0.25f, "Toward Sticks and stones  25%")]
        [TestCase("Exotic", null, 1f, "Exotic  ·  the last era")]
        [TestCase(null, null, 0f, "No era yet")]
        public void TheEraSaysWhereTheCivilizationIsAndHowFarToTheNext(string current, string next, float progress, string expected)
        {
            Assert.AreEqual(expected, SettlementStatusBar.EraText(current, next, progress));
        }

        [Test]
        public void AGateSaysWhetherItCanStartAndWhatItWaitsOn()
        {
            Assert.AreEqual("Pottery: can start now", SettlementStatusBar.GateText("Pottery", false, true, 0f, new string[0]));
            Assert.AreEqual("Pottery: being researched, 40%", SettlementStatusBar.GateText("Pottery", true, true, 0.4f, new string[0]));
            Assert.AreEqual("Smithing: needs Bronze working, Fire",
                SettlementStatusBar.GateText("Smithing", false, false, 0f, new[] { "Bronze working", "Fire" }));
            Assert.AreEqual("Weaving: can start now (25% done)", SettlementStatusBar.GateText("Weaving", false, true, 0.25f, new string[0]));
        }

        [Test]
        public void InAGameTheBarShowsTheSeamsEraAndItsMissingGates()
        {
            Assert.IsNull(Find.CurrentGame, "Precondition: no world in EditMode.");
            UiShell shell = _world.StartedShell(out _);
            EraOutlook era = GodViewSnapshot.Capture().Era;

            // The bar's own words, or their short form when it had to tighten to fit (this canvas's width decides).
            Assert.AreEqual(shell.StatusBar.Tightness >= 2
                    ? SettlementStatusBar.ShortEraText(era.CurrentEraLabel, era.NextEraLabel, era.Progress)
                    : SettlementStatusBar.EraText(era.CurrentEraLabel, era.NextEraLabel, era.Progress),
                shell.StatusBar.ShownEra);
            Assert.IsNotNull(era.NextEraLabel, "A new game has an era to work toward.");
            Assert.Greater(era.MissingGates.Count, 0, "A new game has gates still to research.");

            Assert.IsFalse(shell.StatusBar.GatesOpen);
            shell.StatusBar.ToggleGates();
            Assert.IsTrue(shell.StatusBar.GatesOpen);
            var expected = new List<string>();
            foreach (EraGateLine g in era.MissingGates)
            {
                expected.Add(SettlementStatusBar.GateText(g.Label, g.IsCurrent, g.CanStartNow, g.ProgressPercent, g.LockedBehind));
            }
            CollectionAssert.AreEqual(expected, shell.StatusBar.ShownGates);

            // The rest of the panel is the seam's era, as the core wrote it.
            EraPanel panel = shell.StatusBar.EraPanel;
            Assert.AreEqual(EraPanel.TitleText(era.CurrentEraLabel), panel.ShownTitle);
            Assert.AreEqual(Mathf.Clamp01(era.Progress), panel.ShownBar, 1e-4f);
            Assert.AreEqual(era.Conditions.Count, panel.ShownConditions.Count);
            for (int i = 0; i < era.Conditions.Count; i++)
            {
                EraConditionLine c = era.Conditions[i];
                Assert.AreEqual(EraPanel.ConditionText(c.Text, c.IsMet), panel.ShownConditions[i]);
                StringAssert.EndsWith(c.Text, panel.ShownConditions[i], "The core's own words, whole.");
                Assert.AreEqual(EraPanel.ConditionMark(c.IsMet), panel.ShownConditionMarks[i]);
            }
            StringAssert.StartsWith("Rebuilt in recent forms: ", panel.ShownRenewal);

            // What the era opened is counts on the panel and the names on the line's hover.
            string opened = EraPanel.OpenedText(era, GodViewSnapshot.Capture().Edicts);
            if (string.IsNullOrEmpty(opened)) Assert.IsNull(panel.ShownOpened);
            else
            {
                Assert.AreEqual(opened, panel.ShownOpened);
                StringAssert.DoesNotContain("\n", panel.ShownOpened, "One line: the names are behind the hover.");
                Assert.AreEqual(EraPanel.OpenedTip(era, GodViewSnapshot.Capture().Edicts), panel.ShownOpenedTip);
            }

            shell.StatusBar.ToggleGates();
            Assert.IsFalse(shell.StatusBar.GatesOpen);
            CollectionAssert.IsEmpty(shell.StatusBar.ShownGates);
        }
    }
}
