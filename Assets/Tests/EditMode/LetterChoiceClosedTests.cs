using System.Linq;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// A choice letter shows an answer the core would refuse now as closed, greyed with the core's reason on hover
    /// (<see cref="PendingLetterChoiceView.Refusal"/>), instead of letting the player press it to find out; and a
    /// question that answers itself when time runs out, quest or not, says how long is left
    /// (<see cref="PendingLetterView.TimeLeftText"/>). Engagement studies: decisions (an informed choice, its costs
    /// and limits seen before it is made) and tension (a call to arms is pressing).
    /// </summary>
    public sealed class LetterChoiceClosedTests
    {
        // ---- the words (pure) ----

        [Test]
        public void AnOpenAnswerHasNoHover()
        {
            Assert.IsNull(QuestTerms.ClosedTip(null));
            Assert.IsNull(QuestTerms.ClosedTip(""));
        }

        [Test]
        public void AClosedAnswerReadsTheCoresReasonAsASentence()
        {
            Assert.AreEqual(QuestTerms.ClosedHead + "The quest it would accept is gone.", QuestTerms.ClosedTip("the quest it would accept is gone"));
            Assert.AreEqual(QuestTerms.ClosedHead + "Nobody fit to fight is at home.", QuestTerms.ClosedTip("Nobody fit to fight is at home."));
        }

        [Test]
        public void AQuestionThatIsNotAQuestGetsOnlyTheTimeLeftLine()
        {
            Assert.IsEmpty(QuestTerms.Lines(null, null));
            Assert.IsEmpty(QuestTerms.Lines(null, ""));
            TermLine line = QuestTerms.Lines(null, "3 days").Single();
            Assert.AreEqual(QuestTerms.TimeLeft, line.Label);
            Assert.AreEqual("3 days to answer", line.Value);
        }

        // ---- the screen ----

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
        public void AnAnswerTheCoreWouldRefuseIsShownClosedWithItsReason()
        {
            UiShell shell = _world.StartedShell(out _);
            // An "Accept" whose quest is gone is refused by the core; "Ignore" never is.
            var letter = new ChoiceLetter { def = LetterDefOf.AcceptQuest, label = "A call", text = "Will you come?" };
            letter.choices.Add(new LetterChoice("Accept", () => { }, LetterChoiceKind.AcceptQuest));
            letter.choices.Add(new LetterChoice("Ignore", null, LetterChoiceKind.Dismiss));
            letter.SetTimeout(2 * GenDate.TicksPerDay, null);
            Find.LetterStack.ReceiveLetter(letter);

            shell.RegisterTabs.Click(RegisterTab.Letters);
            GodViewSnapshot snap = GodViewSnapshot.Capture();
            shell.Register.Render(snap);
            LettersPanel panel = shell.Register.Letters;

            PendingLetterView pending = snap.PendingLetters.Single(p => p.LetterID == letter.letterID);
            PendingLetterChoiceView accept = pending.Choices[0];
            Assert.IsFalse(accept.CanChooseNow, "The core refuses an accept with no quest behind it.");

            Assert.IsFalse(panel.ShownChoice(letter.letterID, "Accept", out string closedTip), "A refused answer is not pressable.");
            Assert.AreEqual(QuestTerms.ClosedTip(accept.Refusal), closedTip, "Its hover is the core's reason.");
            Assert.IsTrue(panel.ShownChoice(letter.letterID, "Ignore", out string openTip));
            Assert.IsNull(openTip);
            Assert.IsTrue(panel.ShownRows.Any(r => r.StartsWith("A call | ", System.StringComparison.Ordinal) && r.Contains("Accept (closed)")),
                "The closed answer is still on the card.");

            Assert.IsNotNull(pending.TimeLeftText);
            CollectionAssert.Contains(panel.ShownTerms.ToArray(), QuestTerms.TimeLeft + ": " + pending.TimeLeftText + " to answer");
        }
    }
}
