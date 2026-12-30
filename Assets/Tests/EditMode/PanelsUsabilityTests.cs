using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The register pages' usability pass (UX review, 2026-12-22): letters that wait on an answer first and the news
    /// cleared in one press; answer buttons as wide as their words; the whole chronicle, and its moments alone; the
    /// research list grouped with the locked part folded; a way out of the register; a work cell stepped back; the
    /// era panel's way to the Research page; and an answer to a press that does not outstay its moment.
    /// </summary>
    public sealed class PanelsUsabilityTests
    {
        // ---- letters ----

        private static LetterView Letter(string id, int tick, bool choice, string foldKind = null)
        {
            ConstructorInfo ctor = typeof(LetterView)
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(c => c.GetParameters().Length == 15);
            return (LetterView)ctor.Invoke(new object[]
            {
                id, choice ? "AcceptQuest" : "NeutralEvent", "Letter " + id, "Text " + id, tick,
                (IReadOnlyList<int>)new List<int>(), choice, null, (IReadOnlyList<LookTargetNow>)new List<LookTargetNow>(),
                foldKind, false, null, null, null, null,
            });
        }

        [Test]
        public void LettersWaitingOnAnAnswerComeFirstNewestFirstThenTheNews()
        {
            // The feed is oldest first, as the core keeps it.
            var letters = new List<LetterView>
            {
                Letter("offer-old", 100, choice: true),
                Letter("news-a", 200, choice: false),
                Letter("offer-new", 300, choice: true),
                Letter("news-b", 400, choice: false),
            };

            List<List<LetterView>> cards = LettersPanel.Cards(letters);
            CollectionAssert.AreEqual(new[] { "offer-new", "offer-old", "news-b", "news-a" },
                cards.Select(c => c[c.Count - 1].LetterID).ToArray(),
                "Questions first, then news, each newest first.");
            Assert.AreEqual(2, LettersPanel.AnswerCount(cards));
            Assert.AreEqual(4, LettersPanel.CardCount(letters), "Ordering changes no count.");
        }

        [Test]
        public void DismissAllNewsNamesOnlyTheNews()
        {
            var letters = new List<LetterView>
            {
                Letter("offer", 100, choice: true),
                Letter("news-a", 200, choice: false),
                Letter("news-b", 300, choice: false),
            };
            CollectionAssert.AreEqual(new[] { "news-a", "news-b" }, LettersPanel.NewsIDs(letters),
                "A question is never put away unanswered: the core refuses it.");
            Assert.IsEmpty(LettersPanel.NewsIDs(null));

            Assert.AreEqual("Cleared 1 letter", LettersPanel.DismissAllText(1, null));
            Assert.AreEqual("Cleared 12 letters", LettersPanel.DismissAllText(12, null));
            Assert.AreEqual("No news to clear", LettersPanel.DismissAllText(0, null));
            Assert.AreEqual("No letter.", LettersPanel.DismissAllText(0, "No letter."), "A refusal in the core's words.");
            StringAssert.EndsWith("No letter.", LettersPanel.DismissAllText(3, "No letter."));
        }

        [Test]
        public void AnAnswerButtonIsAsWideAsItsWordsAndWrapsPastTheWidest()
        {
            // A short word keeps a comfortable target.
            Vector2 yes = LettersPanel.ChoiceSize(24f, 0f);
            Assert.AreEqual(LettersPanel.ChoiceMinWidth, yes.x);
            Assert.IsFalse(LettersPanel.ChoiceWraps(24f));

            // A middling label gets its own width and room either side: never cut off into the next button.
            Vector2 mid = LettersPanel.ChoiceSize(150f, 0f);
            Assert.AreEqual(150f + 2f * LettersPanel.ChoicePad, mid.x);
            Assert.Greater(mid.x, 150f, "Wider than the label, so the label fits inside.");
            Assert.AreEqual(yes.y, mid.y, "One line tall, like its neighbours.");

            // A long one stops at the widest and wraps, taller to hold the lines.
            float longText = LettersPanel.ChoiceMaxWidth * 1.6f;
            Assert.IsTrue(LettersPanel.ChoiceWraps(longText));
            Vector2 wrapped = LettersPanel.ChoiceSize(longText, 40f);
            Assert.AreEqual(LettersPanel.ChoiceMaxWidth, wrapped.x);
            Assert.GreaterOrEqual(wrapped.y, 40f, "Tall enough for the wrapped lines.");
            Assert.Greater(wrapped.y, yes.y);
        }

        // ---- chronicle ----

        [Test]
        public void TheChronicleKeepsAsMuchAsTheCoreAndFiltersToItsMoments()
        {
            Assert.AreEqual(SimWorld.Director.Storyteller.ChronicleCapacity, ChronicleFeed.Capacity,
                "The page keeps every entry the core still holds.");

            var feed = new ChronicleFeed();
            for (int i = 0; i < 10; i++) feed.Append(i * 10, "entry " + i, isMoment: i % 3 == 0);

            List<ChronicleEntryText> all = ChroniclePanel.Visible(feed.Entries, momentsOnly: false);
            Assert.AreEqual(10, all.Count);
            Assert.AreEqual("entry 9", all[0].Text, "Newest first.");

            List<ChronicleEntryText> moments = ChroniclePanel.Visible(feed.Entries, momentsOnly: true);
            CollectionAssert.AreEqual(new[] { "entry 9", "entry 6", "entry 3", "entry 0" }, moments.Select(m => m.Text).ToArray());
            Assert.IsTrue(moments.All(m => m.IsMoment));

            Assert.AreEqual("Earlier entries (40 more)", ChroniclePanel.OlderText(40));
        }

        // ---- research ----

        private static ResearchProjectOption Project(string name, bool current = false, bool canStart = false,
            bool finished = false, bool ageWaits = false, bool nextAge = false)
        {
            ConstructorInfo ctor = typeof(ResearchProjectOption)
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(c => c.GetParameters().Length == 14);
            return (ResearchProjectOption)ctor.Invoke(new object[]
            {
                name, name, "", 250f, null, current, finished, canStart, 0f,
                (IReadOnlyList<string>)new List<string>(), null, 250f, ageWaits, nextAge,
            });
        }

        [Test]
        public void ResearchListsWhatTheAgeWaitsOnFirstAndFoldsTheLocked()
        {
            var projects = new List<ResearchProjectOption>
            {
                Project("Locked A"),
                Project("Plain", canStart: true),
                Project("Next age", canStart: true, nextAge: true),
                Project("Studying", current: true, canStart: true),
                Project("Age waits", canStart: true, ageWaits: true),
                Project("Done", finished: true),
                Project("Locked B"),
            };

            CollectionAssert.AreEqual(
                new[] { "Studying", "Age waits", "Next age", "Plain", "Locked A", "Locked B" },
                ResearchPanel.Ordered(projects).Select(p => p.DefName).ToArray(),
                "Researching, then what can start (what the age waits on first), then locked; finished is not a row.");

            CollectionAssert.AreEqual(
                new[] { "Studying", "Age waits", "Next age", "Plain" },
                ResearchPanel.Rows(projects, lockedOpen: false).Select(p => p.DefName).ToArray(),
                "Folded, the locked group is its heading alone.");
            Assert.AreEqual(6, ResearchPanel.Rows(projects, lockedOpen: true).Count);

            Assert.AreEqual(2, ResearchPanel.LockedCount(projects));
            Assert.AreEqual("Locked (2)", ResearchPanel.LockedHeading(2, open: false));
            Assert.AreEqual("Locked (2)", ResearchPanel.LockedHeading(2, open: true), "The chevron says open or folded; the words stay put.");
            Assert.AreNotEqual(ResearchPanel.LockedTip(false), ResearchPanel.LockedTip(true), "Its hover says what a click does now.");
        }

        // ---- work ----

        [Test]
        public void ARightClickStepsBackWhatAClickSteppedForward()
        {
            for (int p = 0; p <= WorkPriorityTable.LowestPriority; p++)
            {
                Assert.AreEqual(p, WorkPrioritiesPanel.PreviousPriority(WorkPrioritiesPanel.NextPriority(p)), "back undoes forward at " + p);
                Assert.AreEqual(p, WorkPrioritiesPanel.NextPriority(WorkPrioritiesPanel.PreviousPriority(p)), "forward undoes back at " + p);
            }
            Assert.AreEqual(WorkPriorityTable.LowestPriority, WorkPrioritiesPanel.PreviousPriority(0), "From left alone, back to the last order.");
            Assert.AreEqual(0, WorkPrioritiesPanel.PreviousPriority(1), "From first, back to left alone.");
        }

        // ---- era panel and answers ----

        [Test]
        public void TheEraPanelOffersTheResearchPageOnlyWhereItSaysToPickOne()
        {
            Assert.IsTrue(EraPanel.OffersResearch(EraPanel.PickText));
            Assert.IsFalse(EraPanel.OffersResearch(null), "A gate under way: nothing to pick.");
            Assert.IsFalse(EraPanel.OffersResearch(EraPanel.NoneStartableText));
        }

        [Test]
        public void AnAnswerToAPressGoesAfterAFewSeconds()
        {
            Assert.IsFalse(UiAnswerLine.Expired(10f, 10f));
            Assert.IsFalse(UiAnswerLine.Expired(10f, 10f + UiAnswerLine.Seconds - 0.1f));
            Assert.IsTrue(UiAnswerLine.Expired(10f, 10f + UiAnswerLine.Seconds));
        }

        // ---- in a running game ----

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
        public void DismissAllNewsPutsAwayEveryNewsLetterThroughTheCoreAndKeepsTheQuestions()
        {
            UiShell shell = _world.StartedShell(out _);
            Find.LetterStack.ReceiveLetter("Traders pass", "A caravan passed by.", LetterDefOf.NeutralEvent);
            Find.LetterStack.ReceiveLetter("A good harvest", "The fields gave well.", LetterDefOf.PositiveEvent);
            int questions = GodViewSnapshot.Capture().Letters.Count(l => l.IsChoice);

            shell.RegisterTabs.Click(RegisterTab.Letters);
            LettersPanel panel = shell.Register.Letters;
            CollectionAssert.Contains(panel.ShownHeadings, LettersPanel.NewsHeading);
            Assert.IsTrue(panel.ClickDismissAll());

            IReadOnlyList<LetterView> after = GodViewSnapshot.Capture().Letters;
            Assert.IsFalse(after.Any(l => !l.IsChoice), "Every news letter went.");
            Assert.AreEqual(questions, after.Count(l => l.IsChoice), "No question was dropped unanswered.");
            StringAssert.StartsWith("Cleared ", panel.ShownFeedback, "The line says how many letters went.");
            Assert.IsFalse(panel.ShownDismissAll, "With no news left there is nothing to clear.");
        }

        [Test]
        public void TheRegistersCloseCrossDoesWhatEscapeDoes()
        {
            UiShell shell = _world.StartedShell(out _);
            shell.RegisterTabs.Click(RegisterTab.Chronicle);
            Assert.AreEqual(RegisterTab.Chronicle, shell.Register.Open);

            Assert.IsTrue(shell.Register.ClickClose());
            Assert.AreEqual(RegisterTab.None, shell.Register.Open);
            Assert.IsNull(shell.Register.ShownTitle, "The window is off screen.");
            Assert.IsFalse(shell.Register.ClickClose(), "A closed window has no cross to click.");
        }

        [Test]
        public void TheResearchPageFoldsTheLockedGroupUntilItsHeadingIsClicked()
        {
            UiShell shell = _world.StartedShell(out _);
            shell.RegisterTabs.Click(RegisterTab.Research);
            ResearchPanel panel = shell.Register.Research;
            ResearchOverview research = GodViewSnapshot.Capture().Research;
            int locked = ResearchPanel.LockedCount(research.Projects);
            if (locked == 0) Assert.Inconclusive("Nothing was locked at the start; the fold was not exercised.");

            Assert.IsFalse(panel.LockedOpen);
            Assert.AreEqual(ResearchPanel.Rows(research.Projects, false).Count, panel.ShownRows.Count);
            CollectionAssert.Contains(panel.ShownHeadings, ResearchPanel.LockedHeading(locked, false));

            Assert.IsTrue(panel.ClickLockedHeading());
            Assert.IsTrue(panel.LockedOpen);
            Assert.AreEqual(ResearchPanel.Ordered(research.Projects).Count, panel.ShownRows.Count);
            CollectionAssert.Contains(panel.ShownHeadings, ResearchPanel.LockedHeading(locked, true));
        }

        [Test]
        public void ARightClickOnAWorkCellAsksTheCoreForTheOrderBefore()
        {
            UiShell shell = _world.StartedShell(out int tile);
            shell.RegisterTabs.Click(RegisterTab.Work);
            WorkPrioritiesPanel work = shell.Register.Work;

            WorkPriorityTable table = GodViewSnapshot.WorkPrioritiesOf(tile);
            WorkPriorityRow row = table.Rows[0];
            int at = row.Cells.ToList().FindIndex(c => !c.Disabled);
            Assert.GreaterOrEqual(at, 0, "Precondition: the first citizen can do some work.");
            string workType = table.WorkTypes[at].DefName;
            int asked = WorkPrioritiesPanel.PreviousPriority(row.Cells[at].Priority);

            Assert.IsTrue(work.ClickBack(row.ThingId, workType));
            Assert.IsNotEmpty(work.ShownFeedback, "The core's answer is shown.");
            Assert.AreEqual(asked, GodViewSnapshot.WorkPrioritiesOf(tile).Rows[0].Cells[at].Priority, "The right-click went through the core.");
        }

        [Test]
        public void AnAnswerGoesWhenItsPageIsHidden()
        {
            UiShell shell = _world.StartedShell(out int tile);
            shell.RegisterTabs.Click(RegisterTab.Work);
            WorkPrioritiesPanel work = shell.Register.Work;
            WorkPriorityTable table = GodViewSnapshot.WorkPrioritiesOf(tile);
            int at = table.Rows[0].Cells.ToList().FindIndex(c => !c.Disabled);
            Assert.GreaterOrEqual(at, 0);
            Assert.IsTrue(work.Click(table.Rows[0].ThingId, table.WorkTypes[at].DefName));
            Assert.IsNotNull(work.ShownFeedback);

            shell.RegisterTabs.Click(RegisterTab.Work); // closes the register
            shell.RegisterTabs.Click(RegisterTab.Work); // and opens it again
            Assert.IsNull(work.ShownFeedback, "The answer to a press made before the page was left is gone.");
        }
    }
}
