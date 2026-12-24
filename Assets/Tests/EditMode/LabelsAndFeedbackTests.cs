using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.Health;
using SimWorldHost;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The labels-and-feedback pass of 2026-12-22: one word per idea, and an answer to every act before, at and after
    /// it, as the building games players know do. Each test pins one rule the pass set.
    /// </summary>
    public sealed class LabelsAndFeedbackTests
    {
        [TestCase("Agrarian", "The Agrarian era")]
        [TestCase("Bronze age", "The Bronze age")]
        [TestCase("Sticks and stones", "The Sticks and stones era")]
        [TestCase("The Exotic era", "The Exotic era")]
        public void AnEraNameNeverReadsAsAgeEra(string label, string heading)
        {
            Assert.AreEqual(heading, EraPanel.EraName(label));
            Assert.AreEqual(heading, EraPanel.TitleText(label));
        }

        [Test]
        public void TheGhostIsGreenWhereItFitsRedWhereItDoesNotAndItsOwnColourUntilKnown()
        {
            var own = new Color(1f, 1f, 1f, 0.5f);
            Assert.AreEqual(own, MapRenderer.GhostTint(own, null));
            Color fits = MapRenderer.GhostTint(own, true);
            Color blocked = MapRenderer.GhostTint(own, false);
            Assert.Greater(fits.g, fits.r, "Fits reads green.");
            Assert.Greater(blocked.r, blocked.g, "Blocked reads red.");
            Assert.GreaterOrEqual(blocked.a, own.a, "A refusal is never fainter than the ghost.");
        }

        [Test]
        public void AnAlertChipExplainsItselfOnHover()
        {
            Assert.AreEqual("Nobody tends the sick.\nClick for who and where.", AlertsStrip.HoverText("Nobody tends the sick."));
            Assert.AreEqual("Click for who and where.", AlertsStrip.HoverText(null));
        }

        [Test]
        public void MedicalCareReadsInPlainWordsLeastCareFirst()
        {
            var words = new List<string>();
            foreach (MedicalCareCategory c in BuildPanel.MedicalCareOptions) words.Add(BuildPanel.CareLabel(c));
            CollectionAssert.AreEqual(new[] { "No care", "No medicine", "Herbal only", "Normal or less", "Best medicine" }, words);
        }

        [Test]
        public void FoodInStoreIsWrittenInDaysNeverAbbreviated()
        {
            Assert.AreEqual("86 days", SettlementStatusBar.FoodStat(86.4f, 0f));
            Assert.AreEqual("1 day", SettlementStatusBar.FoodStat(1.2f, 0f));
            Assert.AreEqual("under a day", SettlementStatusBar.FoodStat(0.3f, 0f));
        }

        [Test]
        public void TheObjectiveSaysWhatTheRingSays()
        {
            // The card reads the era's progress as the ring and the era panel do, not a count of its own.
            Assert.AreEqual("Toward Classical: 43%", ObjectiveCard.ObjectiveText("Classical", 0.43f, null));
        }

        [Test]
        public void TheDockAndItsPagesUseOneWordEach()
        {
            Assert.AreEqual("People", RegisterWindow.TitleFor(RegisterTab.Citizens));
            Assert.AreEqual("Storyteller", RegisterWindow.TitleFor(RegisterTab.Story));
            Assert.AreEqual("Strikes", RegisterWindow.TitleFor(RegisterTab.Strike));
        }
    }
}
