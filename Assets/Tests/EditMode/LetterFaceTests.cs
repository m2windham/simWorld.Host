using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Text cleanup round 2 on the Letters page: what happened on a card's face, the full account and its reason a
    /// hover away, and late news marked beside the date instead of opening every sentence.
    /// </summary>
    public sealed class LetterFaceTests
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

        private static LetterView ViewOf(Letter letter) =>
            GodViewSnapshot.Capture().Letters.Single(l => l.LetterID == letter.letterID);

        [Test]
        public void ARaidCardShowsItsHeadlineAndKeepsTheAccountAndTheReasonInTheHover()
        {
            UiShell shell = _world.StartedShell(out _);
            Letter raid = Find.LetterStack.ReceiveLetter("Raid: Oakvale",
                Letter.LatePrefix + "a band of 7 raiders from the Ashfell fell on Oakvale. The settlement held.\n\nThey came for grain.",
                LetterDefOf.ThreatBig);
            raid.reportedLate = true;
            raid.headline = "7 raiders from the Ashfell";
            raid.cause = "They came for grain.";

            LetterView view = ViewOf(raid);
            Assert.AreEqual("7 raiders from the Ashfell", LettersPanel.FaceText(view));
            Assert.AreEqual("A band of 7 raiders from the Ashfell fell on Oakvale. The settlement held.\n\nThey came for grain.",
                LettersPanel.FaceTip(view));
            StringAssert.EndsWith(" · " + LettersPanel.LateMark, LettersPanel.WhenText(view));
            StringAssert.EndsWith(LettersPanel.LateTip, LettersPanel.WhenFullText(view));

            shell.RegisterTabs.Click(RegisterTab.Letters);
            shell.Refresh();
            Assert.IsTrue(shell.Register.Letters.ShownRows.Any(r => r.StartsWith("Raid: Oakvale | " + LettersPanel.WhenText(view))));
        }

        [Test]
        public void ALetterWithOnlyAReasonShowsWhatHappenedAndHoversTheReason()
        {
            _world.StartedShell(out _);
            Letter letter = Find.LetterStack.ReceiveLetter("Border clash: Ashfell", "Two herders fought at the ford.\n\nThe ford has no marker.", LetterDefOf.NegativeEvent);
            letter.cause = "The ford has no marker.";
            LetterView view = ViewOf(letter);
            Assert.AreEqual("Two herders fought at the ford.", LettersPanel.FaceText(view));
            Assert.AreEqual("The ford has no marker.", LettersPanel.FaceTip(view));
        }

        [Test]
        public void APlainLetterReadsAsItAlwaysDid()
        {
            _world.StartedShell(out _);
            Letter letter = Find.LetterStack.ReceiveLetter("Caravan: Red Tribe", "Traders came.", LetterDefOf.NeutralEvent);
            LetterView view = ViewOf(letter);
            Assert.AreEqual("Traders came.", LettersPanel.FaceText(view));
            Assert.IsNull(LettersPanel.FaceTip(view));
            Assert.AreEqual(LettersPanel.WhenText(view.ArrivalTick), LettersPanel.WhenText(view), "No mark on news that came on time.");
        }
    }
}
