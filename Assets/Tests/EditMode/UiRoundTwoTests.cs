using System.Collections.Generic;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorldHost.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// UI round 2 (2026-12-14): the glyphs round 1 asked for (docs/requests/ui-text-cleanup-icons.md) take the words'
    /// place on the letter buttons, the pause button, "Needs you" and the Health figure, and every word they replace
    /// is still on the control's hover.
    /// </summary>
    public sealed class UiRoundTwoTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        [TestCase("Clear")]
        [TestCase("Fog")]
        [TestCase("Rain")]
        [TestCase("FoggyRain")]
        [TestCase("RainyThunderstorm")]
        [TestCase("SnowGentle")]
        [TestCase("SnowHard")]
        public void EveryWeatherHasAGlyph(string weatherDefName)
        {
            Assert.IsNotNull(UiArt.Icon(UiArt.Weather, weatherDefName), "Weather/" + weatherDefName + " should load as a sprite.");
        }

        [Test]
        public void TheWeatherLineDropsTheWordWhenTheGlyphSaysIt()
        {
            Assert.AreEqual("-4 °C  ·  Winter", SettlementStatusBar.WeatherLine("Winter", "Rain", -3.6f, true));
            Assert.AreEqual("-4 °C  ·  Rain  ·  Winter", SettlementStatusBar.WeatherLine("Winter", "Rain", -3.6f, false));
        }

        /// <summary>The clock card's weather line is narrow and cut at its end: the temperature leads, so a long
        /// season name ("Permanent summer") loses its letters and the air never does.</summary>
        [Test]
        public void TheWeatherLinePutsTheAirFirstSoALongSeasonCannotHideIt()
        {
            string line = SettlementStatusBar.WeatherLine("Permanent summer", "Clear", 31.4f, true);
            StringAssert.StartsWith("31 °C", line);
            StringAssert.EndsWith("Permanent summer", line);
            Assert.AreEqual("12 °C", SettlementStatusBar.WeatherLine(null, null, 12f, true));
        }

        [TestCase("JumpTo")]
        [TestCase("Dismiss")]
        [TestCase("Close")]
        [TestCase("Info")]
        [TestCase("Expand")]
        [TestCase("Collapse")]
        [TestCase("Check")]
        [TestCase("Pending")]
        public void TheActionGlyphsImportAsSprites(string handle)
        {
            Assert.IsNotNull(UiArt.Icon(UiArt.Actions, handle), "Actions/" + handle + " should load as a sprite.");
        }

        [Test]
        public void HealthHasADuskGlyph()
        {
            Assert.IsNotNull(UiArt.Icon(UiArt.Needs, "Health", true));
        }

        [Test]
        public void AGlyphHidesTheButtonsWordAndClearingItBringsTheWordBack()
        {
            var root = new GameObject("GlyphTest", typeof(RectTransform));
            _created.Add(root);
            Button button = UiStyle.CreateButton("B", root.transform, UiStyle.Plank, UiStyle.Plaster, out TextMeshProUGUI label);
            label.text = "Dismiss";
            Sprite cross = UiArt.Icon(UiArt.Actions, "Dismiss");

            UiGlyph.Set(button, label, cross, UiStyle.Plaster);
            Assert.AreEqual(cross, UiGlyph.Of(button));
            Assert.IsFalse(label.enabled, "The glyph stands in for the word.");
            Assert.AreEqual("Dismiss", label.text, "The word is kept for when there is no art.");

            UiGlyph.Set(button, label, null, UiStyle.Plaster);
            Assert.IsNull(UiGlyph.Of(button));
            Assert.IsTrue(label.enabled);
        }

        [Test]
        public void JumpToSaysWhereItGoesOnItsHoverNotOnTheCard()
        {
            Assert.AreEqual(LettersPanel.JumpTipText, LettersPanel.JumpTip(null));
            string note = LettersPanel.JumpNote("ThreatBig", following: false);
            Assert.IsNotNull(note);
            StringAssert.StartsWith(LettersPanel.JumpTipText, LettersPanel.JumpTip(note));
            StringAssert.EndsWith(note, LettersPanel.JumpTip(note));
            StringAssert.StartsWith("Dismiss", LettersPanel.DismissTip);
        }

        [Test]
        public void ThePauseButtonsHoverSaysWhatPressingItDoesNow()
        {
            StringAssert.StartsWith("Resume", TimeControls.PauseTip(paused: true));
            StringAssert.StartsWith("Pause", TimeControls.PauseTip(paused: false));
            StringAssert.Contains("[Space]", TimeControls.PauseTip(true));
        }

        [Test]
        public void NeedsYouSaysEachReasonInAFewWords()
        {
            foreach (AttentionReason reason in System.Enum.GetValues(typeof(AttentionReason)))
                Assert.LessOrEqual(NeedsYou.ReasonText(reason).Length, 24, reason.ToString());
        }

        // ---- batch 3 ----

        [Test]
        public void EveryChronicleFamilyHasAMark()
        {
            foreach (string family in ChronicleMarks.Families)
                Assert.IsNotNull(ChronicleMarks.Mark(family), "ChronicleMarks/" + family + " should load as a sprite.");
            Assert.IsNotNull(UiArt.Icon(UiArt.Actions, "Close"));
        }

        [TestCase("Raid", ChronicleMarks.Conflict)]
        [TestCase("War party sighted", ChronicleMarks.Conflict)]
        [TestCase("RaidEnemy", ChronicleMarks.Conflict)]
        [TestCase("ManhunterPack", ChronicleMarks.Conflict)]
        [TestCase("Treaty signed", ChronicleMarks.Diplomacy)]
        [TestCase("TraderCaravanArrival", ChronicleMarks.Diplomacy)]
        [TestCase("Birth", ChronicleMarks.Life)]
        [TestCase("Divorce", ChronicleMarks.Life)]
        [TestCase("Death", ChronicleMarks.Death)]
        [TestCase("Hunger", ChronicleMarks.Food)]
        [TestCase("Era reached", ChronicleMarks.Progress)]
        [TestCase("Edict issued", ChronicleMarks.Edict)]
        [TestCase("Eclipse", ChronicleMarks.Nature)]
        [TestCase("SolarFlare", ChronicleMarks.Nature)]
        public void AChronicleLineFindsItsFamily(string category, string family)
        {
            Assert.AreEqual(family, ChronicleMarks.FamilyOf(category));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("Something nobody files")]
        [TestCase("SelfTame")]
        public void ALineWithNoKnownFamilyGetsNoMarkRatherThanAWrongOne(string category)
        {
            Assert.IsNull(ChronicleMarks.FamilyOf(category));
        }

        [Test]
        public void AFamilyMarkKeepsTheLinesWholeWords()
        {
            // A family covers both "Wedding" and "Divorce", so its mark cannot stand in for the word: the row shows
            // the whole line. Only a mark for the exact category (UiArt.Chronicle) shortens it to the detail.
            var entry = new ChronicleEntryText(10, "Divorce: Ana and Bo part ways.", false, "Divorce", "Ana and Bo part ways.");
            Assert.AreEqual(entry.Text, ChroniclePanel.LineText(entry, marked: false));
        }

        [Test]
        public void TheStockFoldSaysWhatAClickDoesAndLeavesTheCountToTheMoreLine()
        {
            foreach (char c in StockReadout.AllText + StockReadout.FewerText) Assert.IsFalse(char.IsDigit(c));
            Assert.AreEqual("+18 more", StockReadout.RestText(18));
        }

        // ---- batch 4: help lines, the edict fold's chevron, the era goals' checklist ----

        [Test]
        public void AHelpLineShowsTheShortWordsWithItsMarkAndTheWholeOnHover()
        {
            var host = new GameObject("Host", typeof(RectTransform));
            _created.Add(host);
            TextMeshProUGUI line = UiHelpLine.Create("Help", host.transform, "Short.", "The whole story.", Color.black);
            Assert.AreEqual("Short.", line.text);
            Assert.AreEqual("The whole story.", UiHelpLine.TipOf(line));
            Assert.IsTrue(UiHelpLine.HasMark(line));
        }

        [Test]
        public void TheStandingExplanationsAreOneShortLineEach()
        {
            foreach (string s in new[] { WorkPrioritiesPanel.LegendShort, StrikeTerms.ExplainerShort })
            {
                Assert.LessOrEqual(s.Length, 60, s);
            }
            Assert.Less(WorkPrioritiesPanel.LegendShort.Length, WorkPrioritiesPanel.Legend.Length);
            Assert.Less(StrikeTerms.ExplainerShort.Length, StrikeTerms.Explainer.Length);
        }
    }
}
