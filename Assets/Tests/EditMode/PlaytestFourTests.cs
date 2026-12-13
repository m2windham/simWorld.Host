using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.World;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// The fourth round: a letter's "Jump to" follows its subjects (<see cref="LetterView.LookTargetsNow"/>),
    /// and the host asks the era question through the view's door (<see cref="EraView"/>).
    /// </summary>
    public sealed class PlaytestFourTests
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

        // ---- Jump to ----

        [Test]
        public void WithNobodyToFollowJumpGoesWhereItHappened()
        {
            Assert.IsNull(LettersPanel.JumpSpotFor(new List<JumpSpot>(), null));
        }

        [Test]
        public void JumpGoesToTheSubjectNearestTheMiddleOfTheGroup()
        {
            var now = new List<JumpSpot>
            {
                new JumpSpot(7, 0, 0, true),
                new JumpSpot(7, 10, 0, true),
                new JumpSpot(7, 4, 1, true),
                new JumpSpot(9, 50, 50, true), // on another settlement: not part of the first one's group
            };
            JumpSpot? spot = LettersPanel.JumpSpotFor(now, null);
            Assert.IsTrue(spot.HasValue);
            Assert.AreEqual(7, spot.Value.Tile);
            Assert.AreEqual(new Vector2Int(4, 1), new Vector2Int(spot.Value.X, spot.Value.Z));
            Assert.IsTrue(spot.Value.Following);
        }

        [Test]
        public void ALoneSubjectIsJumpedToWhereItStands()
        {
            JumpSpot? spot = LettersPanel.JumpSpotFor(new List<JumpSpot> { new JumpSpot(3, 12, 30, true) }, null);
            Assert.AreEqual(new Vector2Int(12, 30), new Vector2Int(spot.Value.X, spot.Value.Z));
        }

        [TestCase("ThreatBig", false, true)]
        [TestCase("ThreatBig", true, false)]
        [TestCase("NeutralEvent", false, true)]
        [TestCase("Death", false, false)]
        public void ACardSaysWhereJumpGoesOnlyWhenItCannotFollowThem(string kind, bool following, bool note)
        {
            Assert.AreEqual(note, LettersPanel.JumpNote(kind, following) != null);
        }

        [Test]
        public void ARaidLettersJumpGoesWhereARaiderStandsNow()
        {
            UiShell shell = _world.StartedShell(out int tile);
            for (int i = 0; i < 60; i++) Find.TickManager.DoSingleTick();
            Settlement home = AttentionManager.SettlementAt(tile);
            var target = new CivilizationTarget(Find.Storyteller);
            target.SetSettlements(new[] { home });
            target.Map = home.InteriorMap;
            bool fired = DefDatabase<IncidentDef>.GetNamed("RaidEnemy").Worker
                .TryExecute(new IncidentParms { target = target, points = 300f, faction = Raiders() });
            if (!fired) Assert.Inconclusive("No raid could be sent at a new settlement.");

            LetterView raid = GodViewSnapshot.Capture().Letters.LastOrDefault(l => l.LookTargetsNow.Count > 0);
            Assert.IsNotNull(raid, "The raid letter carries its raiders.");
            JumpSpot? spot = LettersPanel.JumpSpotFor(raid);
            Assert.IsTrue(spot.HasValue && spot.Value.Following);
            Assert.IsTrue(raid.LookTargetsNow.Any(t => t.Cell.x == spot.Value.X && t.Cell.z == spot.Value.Z),
                "It goes to a cell a raider stands on.");

            shell.RegisterTabs.Click(RegisterTab.Letters);
            Assert.IsTrue(shell.Register.Letters.ClickJump(raid.LetterID));
            Assert.AreEqual(new Vector3Int(spot.Value.X, 0, spot.Value.Z), UiSelection.SelectedCell);
            string row = shell.Register.Letters.ShownRows.First(r => r.StartsWith(raid.Label));
            StringAssert.Contains("Jump to", row);
        }

        // ---- a long game's letters, a page at a time (soak 2026-12-07) ----

        [Test]
        public void TheLettersPageDrawsAPageOfCardsAndTheRestOnRequest()
        {
            UiShell shell = _world.StartedShell(out _);
            int extra = LettersPanel.PageSize + 5;
            for (int i = 0; i < extra; i++)
                Find.LetterStack.ReceiveLetter(new StandardLetter { def = LetterDefOf.NeutralEvent, label = "News " + i, text = "Item " + i });
            shell.RegisterTabs.Click(RegisterTab.Letters);
            shell.Refresh();
            int cards = LettersPanel.CardCount(GodViewSnapshot.Capture().Letters);
            Assume.That(cards, Is.GreaterThan(LettersPanel.PageSize));

            LettersPanel letters = shell.Register.Letters;
            Assert.AreEqual(LettersPanel.PageSize, letters.ShownRows.Count, "One page of cards, not one per letter ever sent.");
            StringAssert.StartsWith("News " + (extra - 1), letters.ShownRows[0], "Newest first.");
            Assert.AreEqual(LettersPanel.OlderText(cards - LettersPanel.PageSize), letters.ShownOlder);

            letters.ShowOlder();
            shell.Refresh();
            Assert.AreEqual(cards, letters.ShownRows.Count, "The older ones are a click away.");
            Assert.IsNull(letters.ShownOlder, "Nothing left behind the button.");

            shell.RegisterTabs.Click(RegisterTab.Letters);
            Assert.AreEqual(LettersPanel.PageSize, letters.Limit, "Closed, the page starts over at one page.");
        }

        // ---- research letters ----

        /// <summary>Finishes projects the game can start, as research work does (finish, then the letter), until
        /// one sends a letter of its own, and returns it. A project that opens nothing and ends no age only joins
        /// the season's dispatch (core #190), so the first startable project is not always news.</summary>
        internal static ResearchProjectDef FinishOneWithALetter()
        {
            for (int guard = 0; guard < 200; guard++)
            {
                ResearchProjectOption next = GodViewSnapshot.Capture().Research.Projects
                    .FirstOrDefault(p => !p.IsFinished && p.CanStartNow);
                if (next == null) return null;
                ResearchProjectDef def = DefDatabase<ResearchProjectDef>.GetNamed(next.DefName);
                int before = Find.LetterStack.LettersListForReading.Count;
                Find.ResearchManager.FinishProject(def);
                ResearchFinishedLetter.Send(def, null);
                if (Find.LetterStack.LettersListForReading.Count > before) return def;
            }
            return null;
        }

        [Test]
        public void ResearchLettersInOneSeasonShareOneQuietCard()
        {
            UiShell shell = _world.StartedShell(out _);
            shell.Refresh();
            var p = new ResearchProjectDef[3];
            p[0] = FinishOneWithALetter();
            p[1] = FinishOneWithALetter();
            Find.LetterStack.ReceiveLetter("Visitors", "Someone came.", LetterDefOf.NeutralEvent);
            p[2] = FinishOneWithALetter();
            Assert.IsNotNull(p[2], "A new game has three projects whose finish is news.");

            GodViewSnapshot god = GodViewSnapshot.Capture();
            List<List<LetterView>> cards = LettersPanel.Cards(god.Letters);
            List<LetterView> research = cards[0];
            Assert.AreEqual(3, research.Count, "Backlog 80: a season's research is one card, a visitor between them or not.");
            Assert.IsTrue(research.All(l => l.DefName == LettersPanel.ResearchFinished));
            Assert.AreEqual(p[0].LabelCap.ToString(), LettersPanel.ResearchName(research[0]), "Oldest first within the card.");
            Assert.AreEqual(1, cards.Count(c => c.Any(l => l.DefName == LettersPanel.ResearchFinished)));

            shell.RegisterTabs.Click(RegisterTab.Letters);
            string row = shell.Register.Letters.ShownRows.First(r => r.StartsWith("Research done: " + LettersPanel.ResearchName(research[0]) + ", "));
            StringAssert.DoesNotContain("Jump to", row);
            Assert.IsNotNull(LettersPanel.CardTip(research), "Each letter on the card, with its date, in the title's hover.");
            Assert.IsTrue(shell.Register.Letters.ClickDismiss(research[2].LetterID), "The folded card has one Dismiss.");
            Assert.IsFalse(GodViewSnapshot.Capture().Letters.Any(l => l.DefName == LettersPanel.ResearchFinished),
                "Its Dismiss dismisses every letter in it.");
        }

        [Test]
        public void LettersOfOneKindInOneSeasonShareACardAndADecisionStandsAlone()
        {
            UiShell shell = _world.StartedShell(out _);
            shell.Refresh();
            Find.LetterStack.ReceiveLetter("Caravan: Red Tribe", "Traders came.", LetterDefOf.NeutralEvent);
            Find.LetterStack.ReceiveLetter("Caravan: Ashfell", "Traders came.", LetterDefOf.NeutralEvent);
            Find.LetterStack.ReceiveLetter("Caravan: Red Tribe", "Traders came again.", LetterDefOf.NeutralEvent);
            Find.LetterStack.ReceiveLetter("Raid: the Ashfell", "They came.", LetterDefOf.ThreatBig);
            Find.LetterStack.ReceiveLetter("Raid: the Ashfell", "They came again.", LetterDefOf.ThreatBig);

            List<List<LetterView>> cards = LettersPanel.Cards(GodViewSnapshot.Capture().Letters);
            List<LetterView> caravans = cards.Single(c => c.Any(l => l.Label.StartsWith("Caravan")));
            Assert.AreEqual(3, caravans.Count);
            Assert.AreEqual("Caravan: Red Tribe ×2, Ashfell", LettersPanel.CardLabel(caravans));
            Assert.AreEqual("Traders came again.", caravans[caravans.Count - 1].Text, "The card reads as its newest letter.");
            Assert.AreEqual(2, cards.Count(c => c.Any(l => l.Label.StartsWith("Raid"))), "A threat always has its own card.");

            shell.RegisterTabs.Click(RegisterTab.Letters);
            Assert.IsTrue(shell.Register.Letters.ShownRows.Any(r => r.StartsWith("Caravan: Red Tribe ×2, Ashfell")));
        }

        [Test]
        public void ResearchLettersShowAsANoticeThatGathersTheRun()
        {
            UiShell shell = _world.StartedShell(out _);
            shell.Refresh();
            Assert.IsNull(shell.Notice.ShownNotice);
            var p = new ResearchProjectDef[2];
            p[0] = FinishOneWithALetter();
            shell.Refresh();
            Assert.AreEqual("Research done: " + p[0].LabelCap, shell.Notice.ShownNotice);
            p[1] = FinishOneWithALetter();
            shell.Refresh();
            Assert.AreEqual("Research done: " + p[0].LabelCap + ", " + p[1].LabelCap, shell.Notice.ShownNotice);
        }

        // A new game's own enemies may not raid yet (FactionRaidRules.CanRaidYet); the core's test brings its own.
        private static SimWorld.Factions.Faction Raiders() =>
            new SimWorld.Factions.Faction(DefDatabase<SimWorld.Factions.FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");

        // ---- the era question ----

        [Test]
        public void TheKeepListAsksTheEraThroughTheView()
        {
            foreach (string name in new[] { "Bronze", "WoodLog", "NoSuchThing", "" })
            {
                Assert.AreEqual(EraView.IsAvailableInCurrentEra(name), CellInspector.InCurrentEra(name), name);
            }
            string scripts = Path.Combine(Application.dataPath, "Scripts");
            foreach (string file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                foreach (string line in File.ReadAllLines(file))
                {
                    if (line.TrimStart().StartsWith("//")) continue;
                    StringAssert.DoesNotContain("Research.EraAvailability", line, file);
                }
            }
        }
    }
}
