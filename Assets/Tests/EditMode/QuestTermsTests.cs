using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorldHost.UI;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// A quest that pauses the game shows its terms on the Letters screen (<see cref="QuestTerms"/>,
    /// <see cref="LettersPanel"/>): who sends it, what it asks, whether the treasury can meet it now, what it pays,
    /// the risk, what refusing does and the time left. Every value is the core's (<see cref="QuestOfferView"/>).
    /// </summary>
    public sealed class QuestTermsTests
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

        /// <summary>A <see cref="QuestOfferView"/> as the core would hand it; its constructor is internal.</summary>
        private static QuestOfferView Offer(
            string sender = "Varn Reach", DiplomaticStanding? standing = DiplomaticStanding.Hostile, int? goodwill = -40,
            string asks = "140 silver from your treasury, handed over 5 days after you accept", int silver = 140,
            int? treasury = 312, int? ticksLeft = 3 * 60000, bool? canPayNow = null) =>
            (QuestOfferView)Activator.CreateInstance(typeof(QuestOfferView), BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[]
                {
                    "Tribute demand", "A rival civilization demands tribute or threatens reprisal.", sender,
                    standing.HasValue ? "F_Varn" : null, standing, goodwill, asks, silver, treasury, "nothing",
                    "if your treasury is short when it falls due, none is paid and the same happens as if you had refused",
                    "goodwill with Varn Reach falls by 15, and being hostile they raid you 2 days later with a force sized to the demand; "
                    + "ignoring the offer counts as refusing; no offer like it comes for 30 days", ticksLeft,
                    canPayNow, // core #204: reflection fills no optional parameter; null reads the treasury as before
                    null, null, // core #214: days of food now and with them, for refugee offers only
                },
                CultureInfo.InvariantCulture);

        // ---- the words ----

        [Test]
        public void ATributeReadsSenderAsksTreasuryRewardRiskRefusalAndTimeInThatOrder()
        {
            List<TermLine> lines = QuestTerms.Lines(Offer());
            CollectionAssert.AreEqual(
                new[] { QuestTerms.From, QuestTerms.Asks, QuestTerms.Treasury, QuestTerms.Reward, QuestTerms.Risk, QuestTerms.IfRefused, QuestTerms.TimeLeft },
                lines.Select(l => l.Label).ToArray());
            Assert.AreEqual("Varn Reach (hostile, goodwill -40)", lines[0].Value);
            Assert.AreEqual(TermTone.Bad, lines[0].Tone, "A hostile sender reads in the bad tone.");
            Assert.AreEqual("140 silver from your treasury, handed over 5 days after you accept", lines[1].Value);
            Assert.AreEqual("312 silver now, enough", lines[2].Value);
            Assert.AreEqual(TermTone.Good, lines[2].Tone);
            Assert.AreEqual("Nothing", lines[3].Value);
            StringAssert.StartsWith("If your treasury is short", lines[4].Value);
            Assert.AreEqual("Goodwill with Varn Reach falls by 15, and being hostile they raid you 2 days later with a force "
                + "sized to the demand; ignoring the offer counts as refusing; no offer like it comes for 30 days", lines[5].Value,
                "What refusing a tribute costs, in the core's words.");
            Assert.AreEqual("3 days to answer", lines[6].Value);
        }

        [Test]
        public void AShortTreasurySaysByHowMuchInTheBadTone()
        {
            TermLine treasury = QuestTerms.Lines(Offer(treasury: 80)).Single(l => l.Label == QuestTerms.Treasury);
            Assert.AreEqual("80 silver now, 60 short, and too few goods to make it up", treasury.Value);
            Assert.AreEqual(TermTone.Bad, treasury.Tone);
        }

        [Test]
        public void AShortPurseTheGoodsCoverReadsAsPayable()
        {
            TermLine treasury = QuestTerms.Lines(Offer(treasury: 80, canPayNow: true)).Single(l => l.Label == QuestTerms.Treasury);
            Assert.AreEqual("80 silver now; goods make up the other 60", treasury.Value);
            Assert.AreEqual(TermTone.Good, treasury.Tone, "The core says the hand-over goes through.");
        }

        [Test]
        public void LinesWithNothingToSayAreLeftOut()
        {
            List<TermLine> lines = QuestTerms.Lines(Offer(sender: "", standing: null, goodwill: null, asks: "nothing",
                silver: 0, treasury: null, ticksLeft: null));
            CollectionAssert.AreEqual(
                new[] { QuestTerms.Asks, QuestTerms.Reward, QuestTerms.Risk, QuestTerms.IfRefused },
                lines.Select(l => l.Label).ToArray());
            Assert.AreEqual("Nothing", lines[0].Value);
            Assert.IsEmpty(QuestTerms.Lines(null));
        }

        [Test]
        public void ASenderWithNoStandingIsItsNameAlone()
        {
            Assert.AreEqual("An outlander civilization", QuestTerms.SenderValue("an outlander civilization", null, null));
            Assert.AreEqual("Varn Reach (ally, goodwill 80)", QuestTerms.SenderValue("Varn Reach", DiplomaticStanding.Ally, 80));
        }

        // ---- the screen ----

        [Test]
        public void ATributeOfferPausedOnShowsTheCoresTermsUnderItsSentence()
        {
            UiShell shell = _world.StartedShell(out _, solo: false);
            ChoiceLetter letter = OfferThroughTheIncident("Quest_Tribute");

            shell.Refresh();
            shell.RegisterTabs.Click(RegisterTab.Letters);
            shell.Register.Render(GodViewSnapshot.Capture());
            LettersPanel panel = shell.Register.Letters;

            PendingLetterView pending = GodViewSnapshot.Capture().PendingLetters.Single(p => p.LetterID == letter.letterID);
            Assert.IsNotNull(pending.Quest, "The core hands the offer's terms with the letter.");
            string[] expected = QuestTerms.Lines(pending.Quest).Select(l => l.ToString()).ToArray();
            CollectionAssert.IsSubsetOf(expected, panel.ShownTerms.ToArray());
            Assert.IsTrue(expected.Any(e => e.StartsWith(QuestTerms.From + ": ", StringComparison.Ordinal)), "A tribute names its sender.");
            Assert.Greater(pending.Quest.SilverAsked, 0, "A tribute asks for silver, and says how much.");
            // The reprisal is a goodwill drop, a raid, or both (a sworn enemy has no goodwill to lose).
            string refused = pending.Quest.IfRefused;
            Assert.IsTrue(refused.StartsWith("goodwill with ", StringComparison.Ordinal) || refused.StartsWith("they raid you ", StringComparison.Ordinal),
                "A tribute is demanded only by a rival who exists to enforce it, so refusing it costs something. Was: " + refused);
            StringAssert.Contains("ignoring the offer counts as refusing", pending.Quest.IfRefused);
            Assert.IsTrue(expected.Any(e => e.StartsWith(QuestTerms.Treasury + ": ", StringComparison.Ordinal)), "And whether the treasury can meet it.");
            Assert.IsTrue(panel.ShownRows.Any(r => r.StartsWith(letter.label + " | ", StringComparison.Ordinal) && r.Contains("Accept") && r.Contains("Reject")),
                "The choices are still on the card.");
        }

        [Test]
        public void ALetterThatIsNotAQuestShowsNoTerms()
        {
            UiShell shell = _world.StartedShell(out _);
            Find.LetterStack.ReceiveLetter(new ChoiceLetter { def = LetterDefOf.AcceptQuest, label = "A question", text = "Yes or no?" });
            Find.LetterStack.ReceiveLetter(new StandardLetter { def = LetterDefOf.NeutralEvent, label = "News", text = "Something." });

            shell.RegisterTabs.Click(RegisterTab.Letters);
            shell.Register.Render(GodViewSnapshot.Capture());
            Assert.IsEmpty(shell.Register.Letters.ShownTerms);
        }

        /// <summary>Offers <paramref name="script"/> through the real quest incident, so the letter is the one a game
        /// sends.</summary>
        private static ChoiceLetter OfferThroughTheIncident(string script)
        {
            QuestScriptDef wanted = DefDatabase<QuestScriptDef>.GetNamed(script);
            foreach (QuestScriptDef other in DefDatabase<QuestScriptDef>.AllDefsListForReading)
            {
                if (other != wanted) Find.QuestManager.Notify_QuestScriptFired(other, Find.TickManager.TicksGame);
            }
            IncidentDef give = DefDatabase<IncidentDef>.GetNamed("GiveQuest_Random");
            Assert.IsTrue(give.Worker.TryExecute(new IncidentParms { target = Find.CurrentGame.CivilizationTarget, points = 140f, forced = true }));
            ChoiceLetter letter = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Last();
            Assert.AreSame(wanted, letter.quest.root);
            return letter;
        }
    }
}
