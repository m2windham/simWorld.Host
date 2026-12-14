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

        [TestCase("JumpTo")]
        [TestCase("Dismiss")]
        [TestCase("Close")]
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
            StringAssert.StartsWith("Run", TimeControls.PauseTip(paused: true));
            StringAssert.StartsWith("Pause", TimeControls.PauseTip(paused: false));
            StringAssert.Contains("Space", TimeControls.PauseTip(true));
        }

        [Test]
        public void NeedsYouSaysEachReasonInAFewWords()
        {
            foreach (AttentionReason reason in System.Enum.GetValues(typeof(AttentionReason)))
                Assert.LessOrEqual(NeedsYou.ReasonText(reason).Length, 24, reason.ToString());
        }
    }
}
